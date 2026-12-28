using System.Collections.Generic;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Transport;
using OpenSquare.Core.Underground;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Underground;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    /// <summary>
    /// Plans the renewal of the equipment (lights, fans, pumps, signals) of the tunnel nearest a point (#1679), in
    /// <see cref="InDays"/>, or cancels it (<see cref="Cancel"/>). Its owner pays when the works start, and the tunnel closes for
    /// them, one bore at a time where it can. The roads department's; the state's on its own.
    /// </summary>
    public sealed class PlanTunnelRenewalCommand : ISimCommand, IWorldGovernedCommand, IOwnedCommand, IIssuedCommand, IValidatedCommand
    {
        public const int Cancel = -1, MaxDays = 36_500;

        /// <summary>The limits its constructor keeps to, checked again for a peer's copy, which none made (issue #500).</summary>
        public string Validate() => CommandLimits.Range("InDays", InDays, Cancel, MaxDays);

        public readonly float3 Point;
        public readonly int InDays;

        public bool Applied { get; private set; }

        /// <summary>Why the command did nothing, in English for the UI to translate; null when applied.</summary>
        public string Refusal { get; private set; }

        /// <summary>Who ordered it: only its company's team does in a company's tunnel (<see cref="TunnelOwner"/>).</summary>
        [Net.NotSent] public int Issuer { get; set; } = GovernanceActors.LocalPlayer;

        public PlanTunnelRenewalCommand(float3 point, int inDays)
        {
            Point = point;
            InDays = math.clamp(inDays, Cancel, MaxDays);
        }

        public IReadOnlyList<string> OwnersIn(EntityManager em) => TunnelOwner.OwnersAt(em, Point);

        public string PermissionIn(EntityManager em) => TunnelOwner.PermissionAt(em, Point, Permissions.RoadsBuild);

        public void Apply(EntityManager em, ulong tick)
        {
            Applied = false;
            TunnelOperationsSystem.Tunnel tunnel = TunnelCommandRules.FindAny(em, Point, out string refusal);
            Refusal = refusal;
            if (tunnel == null) return;
            Refusal = TunnelOwner.Of(em, tunnel).Refusal(Issuer);
            if (Refusal != null) return;
            long day = GameCalendar.DayNumber(TunnelCommandRules.NowMs(em)) + InDays;
            TunnelOperationsSystem.PlanRenewal(em, tunnel, InDays < 0 ? 0 : day == 0 ? 1 : day); // 0 says none is planned
            Applied = true;
        }
    }

    /// <summary>
    /// Builds another entrance, or a hood, on the finished tunnel whose entrance is nearest a point (#1679). Paid now by the
    /// owner; trains and cars run on, and it is there when the works end. A <see cref="Hood"/> of 0 metres: as long as
    /// the line's speed needs.
    /// </summary>
    public sealed class SetTunnelEntranceCommand : ISimCommand, IWorldGovernedCommand, IOwnedCommand, IIssuedCommand
    {
        public readonly float3 Point;
        public readonly TunnelPortalKind Kind;
        public readonly float Hood;

        public bool Applied { get; private set; }

        /// <summary>Why the command did nothing, in English for the UI to translate; null when applied.</summary>
        public string Refusal { get; private set; }

        /// <summary>Who ordered it: only its company's team does in a company's tunnel (<see cref="TunnelOwner"/>).</summary>
        [Net.NotSent] public int Issuer { get; set; } = GovernanceActors.LocalPlayer;

        public SetTunnelEntranceCommand(float3 point, TunnelPortalKind kind, float hood = 0f)
        {
            Point = point;
            Kind = kind;
            Hood = hood;
        }

        public IReadOnlyList<string> OwnersIn(EntityManager em) => CommandOwners.Infrastructure(em, SegmentIn(em));

        public string PermissionIn(EntityManager em) => TunnelOwner.PermissionOn(em, SegmentIn(em), RoadCharges.PermissionAt(em, Point, TunnelCommandRules.Radius, Permissions.RoadsBuild));

        /// <summary>The piece of tunnel behind the entrance.</summary>
        Entity SegmentIn(EntityManager em) =>
            TunnelOperationsSystem.FindEntrance(em, Point, TunnelCommandRules.Radius, TunnelRules.Current, out TunnelOperationsSystem.Entrance e) ? e.Segment : Entity.Null;

        public void Apply(EntityManager em, ulong tick)
        {
            Applied = false;
            TunnelRules rules = TunnelRules.Current;
            if (!TunnelOperationsSystem.FindEntrance(em, Point, TunnelCommandRules.Radius, rules, out TunnelOperationsSystem.Entrance entrance))
            {
                Refusal = Translations.Mark("There is no tunnel entrance there.");
                return;
            }

            TunnelOwner owner = TunnelOwner.Of(em, entrance.Segment);
            Refusal = owner.Refusal(Issuer);
            if (Refusal != null) return;
            TunnelPortalKind kind = Kind;
            float hood = math.isfinite(Hood) ? Hood : 0f;
            Refusal = TunnelOperationsSystem.PriceEntrance(em, entrance, rules, ref kind, ref hood, out long cents, out int days);
            if (Refusal != null) return;
            Refusal = owner.CannotPay(cents);
            if (Refusal != null) return;

            owner.Pay(em, cents, RoadCharges.SiteAt(entrance.At));
            if (TunnelOperationsSystem.ChangeEntrance(em, entrance, kind, hood, days, rules))
            {
                RoadNetworkEditor.Touch(em, em.GetComponentData<RoadSegment>(entrance.Segment).Start);
            }

            Applied = true;
        }
    }

    /// <summary>
    /// Changes how the road or railway comes to the entrance of a finished tunnel nearest a point (#1763): in a cutting, or straight
    /// into the hillside; <see cref="MouthApproach.Auto"/> for what the game picks for the ground. Paid now by the owner, a company
    /// in its own tunnel (<see cref="TunnelOwner"/>); traffic runs on, and the tunnel is longer or shorter when the works end.
    /// </summary>
    public sealed class SetTunnelMouthCommand : ISimCommand, IWorldGovernedCommand, IOwnedCommand, IIssuedCommand
    {
        public readonly float3 Point;
        public readonly MouthApproach Approach;

        public bool Applied { get; private set; }

        /// <summary>Why the command did nothing, in English for the UI to translate; null when applied.</summary>
        public string Refusal { get; private set; }

        /// <summary>Who ordered it: only its company's team does in a company's tunnel (<see cref="TunnelOwner"/>).</summary>
        [Net.NotSent] public int Issuer { get; set; } = GovernanceActors.LocalPlayer;

        public SetTunnelMouthCommand(float3 point, MouthApproach approach)
        {
            Point = point;
            Approach = approach <= MouthApproach.Straight ? approach : MouthApproach.Auto;
        }

        public IReadOnlyList<string> OwnersIn(EntityManager em) => CommandOwners.Infrastructure(em, SegmentIn(em));

        public string PermissionIn(EntityManager em) => TunnelOwner.PermissionOn(em, SegmentIn(em), RoadCharges.PermissionAt(em, Point, TunnelCommandRules.Radius, Permissions.RoadsBuild));

        /// <summary>The piece of tunnel behind the entrance.</summary>
        Entity SegmentIn(EntityManager em) =>
            TunnelOperationsSystem.FindEntrance(em, Point, TunnelCommandRules.Radius, TunnelRules.Current, out TunnelOperationsSystem.Entrance e) ? e.Segment : Entity.Null;

        public void Apply(EntityManager em, ulong tick)
        {
            Applied = false;
            TunnelRules rules = TunnelRules.Current;
            if (!TunnelOperationsSystem.FindEntrance(em, Point, TunnelCommandRules.Radius, rules, out TunnelOperationsSystem.Entrance entrance))
            {
                Refusal = Translations.Mark("There is no tunnel entrance there.");
                return;
            }

            TunnelOwner owner = TunnelOwner.Of(em, entrance.Segment);
            Refusal = owner.Refusal(Issuer);
            if (Refusal != null) return;
            TunnelMouthChange change = RoadNetworkEditor.PlanMouthChange(em, entrance.Segment, entrance.AtEnd, Approach, rules);
            Refusal = change.Problem;
            if (Refusal != null) return;
            Refusal = owner.CannotPay(change.Cents);
            if (Refusal != null) return;

            owner.Pay(em, change.Cents, RoadCharges.SiteAt(entrance.At));
            TunnelOperationsSystem.ChangeApproach(em, change, rules, change.Cents);
            Applied = true;
        }
    }

    /// <summary>
    /// Fits relief ducts between the bores, or cooling, to the railway tunnel nearest a point (#1679): paid now by its owner,
    /// done in the nights beside its trains.
    /// </summary>
    public sealed class FitTunnelCommand : ISimCommand, IWorldGovernedCommand, IOwnedCommand, IIssuedCommand
    {
        public readonly float3 Point;
        public readonly TunnelFittings Fittings;

        public bool Applied { get; private set; }

        /// <summary>Why the command did nothing, in English for the UI to translate; null when applied.</summary>
        public string Refusal { get; private set; }

        /// <summary>Who ordered it: only its company's team does in a company's tunnel (<see cref="TunnelOwner"/>).</summary>
        [Net.NotSent] public int Issuer { get; set; } = GovernanceActors.LocalPlayer;

        public FitTunnelCommand(float3 point, TunnelFittings fittings)
        {
            Point = point;
            Fittings = fittings & (TunnelFittings.ReliefDucts | TunnelFittings.Cooling);
        }

        public IReadOnlyList<string> OwnersIn(EntityManager em) => TunnelOwner.OwnersAt(em, Point);

        public string PermissionIn(EntityManager em) => TunnelOwner.PermissionAt(em, Point, Permissions.RoadsBuild);

        public void Apply(EntityManager em, ulong tick)
        {
            Applied = false;
            TunnelOperationsSystem.Tunnel tunnel = TunnelCommandRules.FindAny(em, Point, out string refusal);
            Refusal = refusal;
            if (tunnel == null) return;
            TunnelOwner owner = TunnelOwner.Of(em, tunnel);
            Refusal = owner.Refusal(Issuer);
            if (Refusal != null) return;
            TunnelRules rules = TunnelRules.Current;
            TunnelFittings wanted = Fittings & (TunnelFittings.ReliefDucts | TunnelFittings.Cooling);
            Refusal = TunnelOperationsSystem.PriceFittings(em, tunnel, wanted, rules, out long cents, out int days);
            if (Refusal != null) return;
            Refusal = owner.CannotPay(cents);
            if (Refusal != null) return;

            owner.Pay(em, cents, RoadCharges.SiteAt(tunnel.At));
            TunnelOperationsSystem.Fit(em, tunnel, wanted, days, rules);
            Applied = true;
        }
    }
}
