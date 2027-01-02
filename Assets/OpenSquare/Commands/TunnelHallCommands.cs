using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transport;
using OpenSquare.Core.Underground;
using OpenSquare.Core.Undo;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Underground;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    /// <summary>
    /// Widens the tunnel nearest a point for platforms (#1679): a bus station or tram stop on a road below ground, which the city
    /// pays, or a pair of rescue platforms in a very long railway tunnel, which the line's owner does. Addressed by
    /// position so replays do not depend on entity ids.
    /// </summary>
    public sealed class BuildTunnelPlatformsCommand : ISimCommand, IWorldGovernedCommand, IPlacedCommand, IIssuedCommand, IValidatedCommand, IOwnedCommand
    {
        public readonly float3 Point;
        public readonly TunnelHallKind Kind;

        /// <summary>Metres of platform for a stop; 0 for the usual. Rescue platforms are as long as the rules say.</summary>
        public readonly float Length;

        /// <summary>The kind of stop on them (a facility's id); null or empty for the usual shelter.</summary>
        public readonly string StopType;

        [Net.RulesOnly(TerraformContext.Game)] public readonly TerraformContext Context;

        [Net.NotSent] public bool Built { get; private set; }

        [Net.NotSent] public long CostCents { get; private set; }

        /// <summary>What was built, for its undo; null before.</summary>
        [Net.NotSent] public TunnelHallEditor.Site Done { get; private set; }

        /// <summary>Why it was not built, in English, or null.</summary>
        [Net.NotSent] public string Reason { get; private set; }

        [Net.NotSent] public int Issuer { get; set; } = GovernanceActors.LocalPlayer;

        public BuildTunnelPlatformsCommand(float3 point, TunnelHallKind kind, float length = 0f, string stopType = null) : this(point, kind, length, stopType, GameSession.TerraformContext)
        {
        }

        public BuildTunnelPlatformsCommand(float3 point, TunnelHallKind kind, float length, string stopType, TerraformContext context)
        {
            Point = point;
            Kind = kind;
            Length = length;
            StopType = stopType ?? string.Empty;
            Context = context;
        }

        public string Validate() => CommandLimits.First(
            CommandLimits.Range("Kind", (int)Kind, 0, (int)TunnelHallKind.Rescue),
            math.isfinite(Length) && Length >= 0f && Length <= 1_000f ? null : "Length is out of range",
            StopType == null || StopType.Length <= 60 ? null : "StopType is too long");

        /// <summary>What it would build, and why not.</summary>
        public static TunnelHallEditor.Site PlanAt(EntityManager em, float3 point, TunnelHallKind kind, float length, string stopType, TerraformContext context) =>
            kind == TunnelHallKind.Rescue ? TunnelHallEditor.PlanRescue(em, point)
            : TunnelHallEditor.PlanStop(em, point, kind, length, string.IsNullOrEmpty(stopType) ? null : TransportCatalog.Type(stopType), context == TerraformContext.ScenarioEditor);

        public string PermissionIn(EntityManager em) => Kind == TunnelHallKind.Rescue
            ? TunnelOwner.PermissionOn(em, RescuedIn(em), RoadCharges.PermissionAt(em, Point, TunnelHallEditor.Reach, Permissions.RoadsBuild))
            : Permissions.RoadsBuild;

        /// <summary>The company whose railway tunnel rescue platforms go in (<see cref="TunnelOwner"/>), if one's.</summary>
        public IReadOnlyList<string> OwnersIn(EntityManager em) => CommandOwners.Infrastructure(em, RescuedIn(em));

        Entity RescuedIn(EntityManager em) => Kind == TunnelHallKind.Rescue ? TunnelHallEditor.PlanRescue(em, Point).Segment : Entity.Null;

        public IEnumerable<float2> PlacesIn(EntityManager em) => TunnelOwner.PlacesOn(em, RescuedIn(em), Point);

        public void Apply(EntityManager em, ulong tick)
        {
            Built = false;
            Reason = Validate();
            if (Reason != null) return;
            TunnelHallEditor.Site site = PlanAt(em, Point, Kind, Length, StopType, Context);
            bool rescue = Kind == TunnelHallKind.Rescue;
            TunnelOwner owner = TunnelOwner.Of(em, rescue ? site.Segment : Entity.Null);
            Reason = (Context == TerraformContext.ScenarioEditor ? null : owner.Refusal(Issuer)) ?? site.Problem;
            if (Reason != null || !site.Valid) return;
            long cents = Context == TerraformContext.ScenarioEditor ? 0 : site.TotalCents;
            string poor = rescue ? owner.CannotPay(cents) : RoadCharges.CanAfford(TransportOwner.Municipal, cents) ? null : Translations.Mark("The city cannot pay for that.");
            if (poor != null)
            {
                Reason = RoadCharges.Refuse(em, Issuer, poor);
                return;
            }

            Built = TunnelHallEditor.Build(em, site, Context) != Entity.Null;
            if (!Built) return;
            Done = site;
            CostCents = cents;
            if (rescue) owner.Pay(em, cents, RoadCharges.SiteAt(site.Middle));
            else RoadCharges.Pay(TransportOwner.Municipal, cents, site.Section, RoadCharges.SiteAt(site.Middle));
        }
    }

    /// <summary>
    /// Fills in a stop or a pair of rescue platforms again within the undo minute (#1679), with its stops, its works and what it
    /// cost. Refused once a line calls there. Only for its builder, proved by the ledger (<see cref="UndoLedger"/>).
    /// </summary>
    public sealed class UndoTunnelPlatformsCommand : IUndoCommand, IValidatedCommand, IWorldGovernedCommand, IPlacedCommand, IIssuedCommand, IOwnedCommand
    {
        public readonly ulong BuiltTick;

        /// <summary>Calendar time it was built: works begun then are its own.</summary>
        public readonly long BuiltMs;

        public readonly float3 At;
        public readonly TunnelHallKind Kind;
        public readonly long PaidCents, UpkeepPerYearCents;
        public readonly float LoadKw;

        [Net.NotSent] public bool Undone { get; private set; }

        /// <summary>Why nothing was undone, marked for translation; null otherwise.</summary>
        [Net.NotSent] public string Reason { get; private set; }

        [Net.NotSent] public int Issuer { get; set; } = GovernanceActors.LocalPlayer;

        /// <summary>What becomes of the player's step (#2006).</summary>
        [Net.NotSent] public UndoAnswer Answer { get; private set; }

        public UndoTunnelPlatformsCommand(float3 at, TunnelHallKind kind, long builtMs, ulong builtTick, long paidCents, long upkeepPerYearCents, float loadKw)
        {
            At = at;
            Kind = kind;
            BuiltMs = builtMs;
            BuiltTick = builtTick;
            PaidCents = paidCents;
            UpkeepPerYearCents = upkeepPerYearCents;
            LoadKw = loadKw;
        }

        /// <summary>The undo of <see cref="BuildTunnelPlatformsCommand"/>, kept by <see cref="BuildUndo"/>; null for any other.</summary>
        public static UndoEntry<ISimCommand> EntryFor(ISimCommand command, long builtMs, ulong builtTick, double now) =>
            command is BuildTunnelPlatformsCommand build && build.Built
                ? new UndoEntry<ISimCommand>(UndoKind.TunnelPlatforms, 1, now, build.CostCents,
                    new UndoTunnelPlatformsCommand(build.Done.Middle, build.Kind, builtMs, builtTick, build.CostCents, build.Done.Plan.UpkeepPerYearCents, build.Done.Plan.LoadKw))
                : null;

        public string Validate() => CommandLimits.First(
            CommandLimits.Range("Kind", (int)Kind, 0, (int)TunnelHallKind.Rescue),
            CommandLimits.Range("PaidCents", PaidCents, 0L, long.MaxValue),
            CommandLimits.Range("UpkeepPerYearCents", UpkeepPerYearCents, 0L, long.MaxValue),
            math.isfinite(LoadKw) && LoadKw >= 0f ? null : "LoadKw is out of range");

        public string PermissionIn(EntityManager em) => Kind == TunnelHallKind.Rescue
            ? TunnelOwner.PermissionOn(em, RescuedIn(em), RoadCharges.PermissionAt(em, At, TunnelHallEditor.Reach, Permissions.RoadsBuild))
            : Permissions.RoadsBuild;

        /// <summary>The company whose railway tunnel the rescue platforms are in, if one's.</summary>
        public IReadOnlyList<string> OwnersIn(EntityManager em) => CommandOwners.Infrastructure(em, RescuedIn(em));

        Entity RescuedIn(EntityManager em)
        {
            Entity hall = Kind == TunnelHallKind.Rescue ? TunnelHallEditor.HallAt(em, At, Kind) : Entity.Null;
            return hall == Entity.Null ? Entity.Null : TunnelHallEditor.SegmentOf(em, hall);
        }

        public IEnumerable<float2> PlacesIn(EntityManager em) => TunnelOwner.PlacesOn(em, RescuedIn(em), At);

        public void Apply(EntityManager em, ulong tick)
        {
            Undone = false;
            Reason = null;
            Answer = UndoAnswer.Gone;
            if (Validate() != null) return;
            Entity hall = TunnelHallEditor.HallAt(em, At, Kind);
            Entity segment = hall == Entity.Null ? Entity.Null : TunnelHallEditor.SegmentOf(em, hall);
            if (segment == Entity.Null)
            {
                Reason = Translations.Mark("Nothing of it is left to undo.");
                return;
            }

            Reason = TunnelJunctionUndo.Refusal(em, this, Issuer, BuiltTick, tick, out UndoProof proof);
            if (Reason != null) return;
            foreach (Entity stop in TunnelHallEditor.StopsIn(em, hall))
            {
                if (!TransportFacilityUndo.LinesUse(em, stop)) continue;
                Reason = Translations.Mark("A line uses it now: remove the line first.");
                Answer = UndoAnswer.Refused;
                return;
            }

            TunnelHallEditor.TakeBack(em, hall, segment, UpkeepPerYearCents, LoadKw, BuiltMs);
            Undone = true;
            Answer = UndoAnswer.Applied;
            UndoLedger.Use(em, proof);
            if (Kind == TunnelHallKind.Rescue) TunnelOwner.Of(em, segment).Pay(em, -PaidCents);
            else RoadCharges.Pay(TransportOwner.Municipal, -PaidCents, SegmentCrossSection.Read(em, segment));
        }
    }
}
