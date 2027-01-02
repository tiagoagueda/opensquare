using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transport;
using OpenSquare.Core.Undo;
using OpenSquare.Simulation.Roads;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    /// <summary>
    /// Builds a scissors crossover in the railway tunnel nearest a point (#1679), with a cavern when its tracks run in two
    /// bores: trains can then change tracks there, and one bore stays open while the other is closed between two
    /// crossovers. The line's owner pays. Addressed by position so replays do not depend on entity ids.
    /// </summary>
    public sealed class BuildTunnelCrossoverCommand : ISimCommand, IWorldGovernedCommand, IPlacedCommand, IIssuedCommand, IOwnedCommand
    {
        public readonly float3 Point;
        [Net.RulesOnly(TerraformContext.Game)] public readonly TerraformContext Context;

        [Net.NotSent] public bool Built { get; private set; }

        /// <summary>What was planned, and why it was refused if it was.</summary>
        [Net.NotSent] public TunnelCrossoverPlan Plan { get; private set; }

        [Net.NotSent] public long CostCents { get; private set; }

        /// <summary>Why it was not built, in English, or null.</summary>
        [Net.NotSent] public string Reason { get; private set; }

        [Net.NotSent] public int Issuer { get; set; } = GovernanceActors.LocalPlayer;

        public BuildTunnelCrossoverCommand(float3 point) : this(point, GameSession.TerraformContext)
        {
        }

        public BuildTunnelCrossoverCommand(float3 point, TerraformContext context)
        {
            Point = point;
            Context = context;
        }

        public string PermissionIn(EntityManager em)
        {
            TunnelCrossoverPlan plan = RoadNetworkEditor.PlanTunnelCrossover(em, Point);
            return TunnelOwner.PermissionOn(em, plan.Segment, RoadCosts.PermissionFor(plan.Section, Permissions.RoadsBuild));
        }

        public IReadOnlyList<string> OwnersIn(EntityManager em) => CommandOwners.Infrastructure(em, RoadNetworkEditor.PlanTunnelCrossover(em, Point).Segment);

        public IEnumerable<float2> PlacesIn(EntityManager em) => TunnelOwner.PlacesOn(em, RoadNetworkEditor.PlanTunnelCrossover(em, Point).Segment, Point);

        public void Apply(EntityManager em, ulong tick)
        {
            Plan = RoadNetworkEditor.PlanTunnelCrossover(em, Point);
            TunnelOwner owner = TunnelOwner.Of(em, Plan.Segment);
            Reason = (Context == TerraformContext.ScenarioEditor ? null : owner.Refusal(Issuer)) ?? Plan.Problem;
            if (Reason != null || !Plan.Valid) return;
            long cents = Context == TerraformContext.ScenarioEditor ? 0 : Plan.TotalCents;
            if (owner.CannotPay(cents, Translations.Mark("The city cannot afford this crossover.")) is string poor)
            {
                Reason = RoadCharges.Refuse(em, Issuer, poor);
                return;
            }

            Built = RoadNetworkEditor.BuildTunnelCrossover(em, Point, Context, out TunnelCrossoverPlan plan);
            Plan = plan;
            Reason = plan.Problem;
            if (!Built) return;
            CostCents = cents;
            RoadCharges.RecordPaid(em, plan.Segment, cents, add: true);
            owner.Pay(em, cents, RoadCharges.SiteAt(Point));
        }
    }

    /// <summary>The undo of roundabouts below ground and of crossovers in tunnels (#1679), kept by <see cref="BuildUndo"/>.</summary>
    public static class TunnelJunctionUndo
    {
        public static UndoEntry<ISimCommand> EntryFor(ISimCommand command, long builtMs, ulong builtTick, double now)
        {
            if (command is SetJunctionRoundaboutCommand junction) command = junction.Build;
            switch (command)
            {
                // A ring that took another's place is not undone: what stood there is gone.
                case BuildRoundaboutCommand ring when ring.Built && ring.Plan is { Below: true, Replaces: null }:
                    return new UndoEntry<ISimCommand>(UndoKind.Road, ring.Plan.RingSegments.Count, now, ring.StatePays ? 0 : ring.CostCents,
                        new UndoRoundaboutBelowCommand(ring.Plan, builtTick, ring.StatePays ? 0 : ring.CostCents));
                case BuildTunnelCrossoverCommand crossover when crossover.Built:
                    return new UndoEntry<ISimCommand>(UndoKind.Road, 1, now, crossover.CostCents,
                        new UndoTunnelCrossoverCommand(crossover.Plan.At, builtTick, crossover.CostCents, crossover.Plan.Cavern.EquipmentCents));
                default:
                    return null;
            }
        }

        /// <summary>Why an undo sent at <paramref name="tick"/> does not apply, or null; its proof (#1070) is for the undo to use up once it is done.</summary>
        internal static string Refusal(EntityManager em, ISimCommand undo, int issuer, ulong builtTick, ulong tick, out UndoProof proof)
        {
            proof = default;
            if (tick < builtTick || tick - builtTick > UndoBuildCommand.MaxTicks) return Translations.Mark("Too late to undo: it was built too long ago.");
            return UndoLedger.Holds(em, issuer, tick, undo, out proof) ? null : UndoLedger.NotYours;
        }
    }

    /// <summary>
    /// Takes a roundabout below ground away again within the undo minute and lays the tunnels it cut as they were (#1679),
    /// giving back what it cost. Only for its builder, proved by the ledger (<see cref="UndoLedger"/>); nothing happens when
    /// the ring or its tunnels have changed since.
    /// </summary>
    public sealed class UndoRoundaboutBelowCommand : IUndoCommand, IValidatedCommand, IWorldGovernedCommand, IPlacedCommand, IIssuedCommand
    {
        public readonly ulong BuiltTick;
        public readonly float3 Centre;
        public readonly RoundaboutSize Size;
        public readonly CrossSection Ring;
        public readonly RoundaboutCutRoad[] Roads;
        public readonly CrossSection[] Sections;
        public readonly long PaidCents;

        [Net.NotSent] public bool Undone { get; private set; }

        /// <summary>Why nothing was undone, marked for translation; null otherwise.</summary>
        [Net.NotSent] public string Reason { get; private set; }

        [Net.NotSent] public int Issuer { get; set; } = GovernanceActors.LocalPlayer;

        /// <summary>What becomes of the player's step (#2006).</summary>
        [Net.NotSent] public UndoAnswer Answer { get; private set; }

        /// <summary>The number of the command it takes back, for the wood that one felled (<see cref="Simulation.Zoning.WoodlandWorks.LastFelling"/>, #1823).</summary>
        public long Felling { get; set; } = Simulation.Zoning.WoodlandWorks.LastFelling;

        public UndoRoundaboutBelowCommand(RoundaboutPlan plan, ulong builtTick, long paidCents)
        {
            BuiltTick = builtTick;
            Centre = plan.Centre;
            Size = plan.Size;
            Ring = plan.Ring;
            Roads = plan.CutRoads.ToArray();
            Sections = plan.CutSections.ToArray();
            PaidCents = paidCents;
        }

        public string Validate() => CommandLimits.First(
            CommandLimits.Given("Ring", Ring),
            CommandLimits.Given("Roads", Roads),
            Roads?.Length <= 64 && Sections?.Length == Roads?.Length ? null : "The roads and their cross-sections do not match",
            CommandLimits.Range("PaidCents", PaidCents, 0L, long.MaxValue));

        public string PermissionIn(EntityManager em)
        {
            foreach (CrossSection section in Sections ?? System.Array.Empty<CrossSection>())
            {
                if (section != null && RoadCosts.IsState(section)) return RoadCosts.StatePermission(section);
            }

            return Ring != null && RoadCosts.IsState(Ring) ? RoadCosts.StatePermission(Ring) : Permissions.RoadsBuild;
        }

        public IEnumerable<float2> PlacesIn(EntityManager em)
        {
            yield return Centre.xz;
        }

        public void Apply(EntityManager em, ulong tick)
        {
            Undone = false;
            Reason = null;
            Answer = UndoAnswer.Gone;
            if (Validate() != null) return;
            Reason = TunnelJunctionUndo.Refusal(em, this, Issuer, BuiltTick, tick, out UndoProof proof);
            if (Reason != null) return;
            Simulation.Zoning.WoodlandWorks.TakeBack(em, Issuer, Felling, () => Undone = RoadNetworkEditor.UndoRoundaboutBelow(em, Centre, Size, Roads, Sections), () => Undone); // #1823
            if (!Undone)
            {
                // TRANSLATORS: why an undo did nothing
                Reason = Translations.Mark("The roundabout has changed since it was built.");
                Answer = UndoAnswer.Refused;
                return;
            }

            Answer = UndoAnswer.Applied;
            UndoLedger.Use(em, proof);
            RoadCharges.Pay(RoadCosts.OwnerOf(Ring), -PaidCents, Ring);
        }
    }

    /// <summary>Takes a crossover in a tunnel away again within the undo minute (#1679), giving back what it cost; the tunnel stays cut where it was. Proved as <see cref="UndoRoundaboutBelowCommand"/>.</summary>
    public sealed class UndoTunnelCrossoverCommand : IUndoCommand, IValidatedCommand, IWorldGovernedCommand, IPlacedCommand, IIssuedCommand, IOwnedCommand
    {
        public readonly ulong BuiltTick;
        public readonly float3 At;
        public readonly long PaidCents, EquipmentCents;

        [Net.NotSent] public bool Undone { get; private set; }

        /// <summary>Why nothing was undone, marked for translation; null otherwise.</summary>
        [Net.NotSent] public string Reason { get; private set; }

        [Net.NotSent] public int Issuer { get; set; } = GovernanceActors.LocalPlayer;

        /// <summary>What becomes of the player's step (#2006).</summary>
        [Net.NotSent] public UndoAnswer Answer { get; private set; }

        public UndoTunnelCrossoverCommand(float3 at, ulong builtTick, long paidCents, long equipmentCents)
        {
            At = at;
            BuiltTick = builtTick;
            PaidCents = paidCents;
            EquipmentCents = equipmentCents;
        }

        public string Validate() => CommandLimits.First(
            CommandLimits.Range("PaidCents", PaidCents, 0L, long.MaxValue),
            CommandLimits.Range("EquipmentCents", EquipmentCents, 0L, long.MaxValue));

        public string PermissionIn(EntityManager em)
        {
            TunnelCrossoverPlan plan = RoadNetworkEditor.PlanTunnelCrossover(em, At);
            return TunnelOwner.PermissionOn(em, plan.Segment, RoadCosts.PermissionFor(plan.Section, Permissions.RoadsBuild));
        }

        public IReadOnlyList<string> OwnersIn(EntityManager em) => CommandOwners.Infrastructure(em, RoadNetworkEditor.PlanTunnelCrossover(em, At).Segment);

        public IEnumerable<float2> PlacesIn(EntityManager em) => TunnelOwner.PlacesOn(em, RoadNetworkEditor.PlanTunnelCrossover(em, At).Segment, At);

        public void Apply(EntityManager em, ulong tick)
        {
            Undone = false;
            Reason = null;
            Answer = UndoAnswer.Gone;
            if (Validate() != null) return;
            Reason = TunnelJunctionUndo.Refusal(em, this, Issuer, BuiltTick, tick, out UndoProof proof);
            if (Reason != null) return;
            Entity segment = RoadNetworkEditor.RemoveTunnelCrossover(em, At, EquipmentCents);
            if (segment == Entity.Null)
            {
                Reason = Translations.Mark("Nothing of it is left to undo.");
                return;
            }

            Undone = true;
            Answer = UndoAnswer.Applied;
            UndoLedger.Use(em, proof);
            long paid = RoadCharges.PaidCents(em, segment);
            if (paid >= 0) RoadCharges.RecordPaid(em, segment, math.max(0L, paid - PaidCents));
            TunnelOwner.Of(em, segment).Pay(em, -PaidCents);
        }
    }
}
