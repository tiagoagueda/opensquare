using System;
using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Zoning;
using Unity.Mathematics;

namespace OpenSquare.Core.Freight
{
    /// <summary>A store as drawn (#1363).</summary>
    public struct StorageRequest
    {
        public FreightStorageKind Kind;
        public PlaceFlags Flags;
        public TankProduct Product;

        /// <summary>A silo's tonnes or a tank's cubic metres, one of <see cref="StorageRule.Steps"/>; not read for a drawn store.</summary>
        public int Step;

        /// <summary>Its ground; a silo's or tank's is as big as its size makes it, whatever is drawn (<see cref="FreightPartChecks.GroundOf"/>).</summary>
        public Rect2 Ground;

        /// <summary>For the distances dangerous goods keep, as <see cref="LoadingPlaceRequest"/> has them.</summary>
        public uint Classes;
        public bool Food;
        public long Terminal;
    }

    /// <summary>A store or a gate as it would be built: whether it may stand there and its price. The tool and the command both make it.</summary>
    public sealed class FreightPartPlan
    {
        public LimitVerdict Verdict;

        /// <summary>Why it is refused, or warned about; English, translated when shown; empty when nothing is said.</summary>
        public string Reason = string.Empty;

        /// <summary>The ground it takes.</summary>
        public Rect2 Ground;

        /// <summary>Its price with the markup, and its worth and its upkeep a year without.</summary>
        public long CostCents, ValueCents, UpkeepCentsPerYear;

        /// <summary>The numbers of the terminals it makes one (#2123), the one that stays first; empty when it makes none so.</summary>
        public int[] Joined = Array.Empty<int>();

        public bool Allowed => Verdict != LimitVerdict.Refuse;
        public bool Warns => Verdict == LimitVerdict.Warn;

        public FreightPartPlan Say(in Judgement j)
        {
            if (j.Verdict <= Verdict) return this;
            Verdict = j.Verdict;
            Reason = j.Reason;
            return this;
        }

        public FreightPartPlan Refuse(string reason) => Say(new Judgement(LimitVerdict.Refuse, reason, 0f, 0f));
    }

    /// <summary>
    /// Whether a store or a gate may stand where it is drawn (#1363), as far as its own size, the rules and the dangerous
    /// sites around it say, as <see cref="LoadingPlaceChecks"/> does for a loading place; and what joining the line and
    /// giving roles cost.
    /// </summary>
    public static class FreightPartChecks
    {
        /// <summary>The least a drawn store measures each way, metres.</summary>
        public const float LeastStore = 5f;

        /// <summary>A gate's lane, metres across, and the gate's depth along the way in.</summary>
        public const float LaneWidth = 4f, GateDepth = 6f;

        /// <summary>The most lanes one gate has.</summary>
        public const int MaxLanes = 32;

        /// <summary>How near a terminal's parts a new one joins it, metres.</summary>
        public const float JoinReach = 40f;

        /// <summary>
        /// The side of the square a silo or tank takes, metres: 14 for a tank of 1 000 m³, 9 for a silo of 1 000 t; bigger
        /// ones grow alike in every direction.
        /// </summary>
        public static float StepSide(FreightStorageKind kind, int step) =>
            (float)(Math.Round((kind == FreightStorageKind.Silo ? 9.0 : 14.0) * Math.Pow(Math.Max(0, step) / 1_000.0, 1.0 / 3.0) * 2.0) / 2.0);

        /// <summary>The ground a store takes: as drawn, or its own for a silo or tank.</summary>
        public static Rect2 GroundOf(FreightStorageKind kind, int step, in Rect2 drawn) =>
            FreightStorageKinds.IsStepped(kind) ? new Rect2(drawn.Centre, drawn.Forward, new float2(StepSide(kind, step), StepSide(kind, step)) / 2f) : drawn;

        public static Rect2 GateGround(float2 centre, float2 forward, int lanes) =>
            new Rect2(centre, forward, new float2(LaneWidth * math.clamp(lanes, 1, MaxLanes), GateDepth) / 2f);

        static bool Finite(float2 v) => math.isfinite(v.x) && math.isfinite(v.y);

        static bool Finite(in Rect2 r) => Finite(r.Centre) && Finite(r.Forward) && Finite(r.HalfSize);

        /// <summary>A store: its kind, its flags and product, its size, the slope of its ground and the distances dangerous goods keep.</summary>
        public static FreightPartPlan Storage(in StorageRequest r, float grade, IReadOnlyList<HazardSite> sites, FreightPlaceRules places, FreightPartCosts costs)
        {
            places ??= FreightPlaceRules.Current;
            costs ??= FreightPartCosts.Current;
            var plan = new FreightPartPlan { Ground = r.Ground };
            StorageRule rule = FreightStorageKinds.IsValid(r.Kind) ? places.Of(r.Kind) : null;
            if (rule == null || !rule.Enabled || (r.Flags & ~places.FlagsOf(r.Kind)) != 0 || !Finite(r.Ground)) return plan.Refuse(NotHere);
            bool product = r.Kind == FreightStorageKind.Tank ? r.Product == TankProduct.Oil || r.Product == TankProduct.Chemicals || r.Product == TankProduct.Food
                : r.Kind == FreightStorageKind.GasTank ? r.Product == TankProduct.Gas : r.Product == TankProduct.None;
            if (!product) return plan.Refuse(NoProduct);
            bool stepped = FreightStorageKinds.IsStepped(r.Kind);
            if (stepped && Array.IndexOf(rule.Steps, r.Step) < 0) return plan.Refuse(NoSuchSize);
            int size = stepped ? r.Step : 0;
            plan.Ground = GroundOf(r.Kind, size, r.Ground);
            if (!stepped && math.min(plan.Ground.HalfSize.x, plan.Ground.HalfSize.y) * 2f < LeastStore - 0.01f) plan.Refuse(TooSmall);
            if (r.Kind == FreightStorageKind.LorryPark && places.LorryBays(plan.Ground.Area) < 1) plan.Refuse(TooSmall);
            plan.Say(Slope(grade, places));
            plan.Say(HazardZones.Site(SiteOf(r, plan.Ground), sites));
            plan.ValueCents = costs.StorageCents(r.Kind, plan.Ground.Area, size, r.Product);
            plan.CostCents = FreightPartCosts.Marked(plan.ValueCents, false);
            plan.UpkeepCentsPerYear = costs.StorageUpkeepCents(r.Kind, plan.Ground.Area, size, r.Product);
            return plan;
        }

        /// <summary>A store as its neighbours see it.</summary>
        public static HazardSite SiteOf(in StorageRequest r, in Rect2 ground) => new HazardSite
        {
            Kind = r.Kind == FreightStorageKind.Tank || r.Kind == FreightStorageKind.GasTank ? HazardSiteKind.Tank : HazardSiteKind.Other,
            Terminal = r.Terminal, Footprint = ground, Classes = r.Classes, Food = r.Food, Product = r.Product,
        };

        /// <summary>A lorry gate: its lanes, a road in front of it and the slope of its ground.</summary>
        public static FreightPartPlan Gate(float2 centre, float2 forward, int lanes, bool facesRoad, float grade, FreightPlaceRules places, FreightPartCosts costs)
        {
            places ??= FreightPlaceRules.Current;
            costs ??= FreightPartCosts.Current;
            var plan = new FreightPartPlan { Ground = GateGround(centre, forward, lanes) };
            if (lanes < 1 || lanes > MaxLanes || !Finite(plan.Ground)) return plan.Refuse(NotHere);
            if (!facesRoad) plan.Refuse(LoadingPlaceChecks.NoRoad);
            plan.Say(Slope(grade, places));
            plan.ValueCents = costs.GateCents(lanes);
            plan.CostCents = FreightPartCosts.Marked(plan.ValueCents, false);
            plan.UpkeepCentsPerYear = costs.Part(FreightPartKeys.GateLane).UpkeepCentsPerYear(plan.ValueCents);
            return plan;
        }

        /// <summary>The slope of ground lorries drive on: no more than their yard at the docks.</summary>
        public static Judgement Slope(float grade, FreightPlaceRules places) =>
            places.Of(LoadingPlaceKind.GoodsDockRoad).Grade.Judge(grade, LoadingPlaceChecks.SlopesMuch, LoadingPlaceChecks.TooSloping);

        // ---- the points to the line -------------------------------------------------------

        /// <summary>
        /// What joining the line costs, cents with the markup [S2]: a ground frame, or for the signalled way the points' end
        /// at the signal box, trap points that keep a runaway wagon off the line, and a shunting signal. The turnout itself
        /// is track.
        /// </summary>
        public static long ConnectionCents(YardConnection connection)
        {
            SignallingCosts s = SignallingCosts.Current;
            long One(string key) => s.ItemCents(key, PartMeasure.One, false);
            return connection switch
            {
                YardConnection.GroundFrame => One(SignallingKeys.GroundFrame),
                YardConnection.Signalled => One(SignallingKeys.PointEnd) + One(SignallingKeys.TrapPoint) + One(SignallingKeys.ShuntingSignal),
                _ => 0,
            };
        }

        /// <summary>What changing it costs: the difference to a dearer one; a cheaper one gives nothing back.</summary>
        public static long ConnectionChangeCents(YardConnection from, YardConnection to) => Math.Max(0, ConnectionCents(to) - ConnectionCents(from));

        /// <summary>The connection a terminal gets by itself: a ground frame for one loading track, signals for more.</summary>
        public static YardConnection DefaultConnection(int loadingTracks) => loadingTracks > 1 ? YardConnection.Signalled : YardConnection.GroundFrame;

        // ---- roles --------------------------------------------------------------------------

        /// <summary>Whether a track may have a role, by its curve and its grade; ordinary track always may.</summary>
        public static Judgement Role(in Bezier3 curve, FreightTrackRole role, RailKind kind, FreightTrackRules rules)
        {
            if (role == FreightTrackRole.None) return Judgement.Ok;
            rules ??= FreightTrackRules.Current;
            return Judgement.Worst(
                rules.Radius(role, kind).Judge(RailSections.MinRadius(curve, 32), FreightTrackRules.TighterThanPreferred, FreightTrackRules.TooTight),
                rules.Grade(role, kind).Judge(PlatformPlan.GradeBetween(curve, 0f, 1f), FreightTrackRules.SteeperThanPreferred,
                    role == FreightTrackRole.Hump ? FreightTrackRules.HumpTooSteep : FreightTrackRules.TooSteep));
        }

        /// <summary>
        /// What giving roles costs, cents with the markup: the machines of the hump and the sorting tracks there are more of
        /// than before, once a track. Fewer give nothing back.
        /// </summary>
        public static long RoleChangeCents(YardTracks before, YardTracks after, FreightPartCosts costs)
        {
            costs ??= FreightPartCosts.Current;
            long cents = 0;
            foreach (FreightTrackRole role in FreightTrackRoles.All)
            {
                long each = costs.RoleCents(role);
                if (each > 0) cents += each * Math.Max(0, after.Tracks(role) - before.Tracks(role));
            }

            return FreightPartCosts.Marked(cents, false);
        }

        /// <summary>
        /// Prices the roles of a yard's tracks with the tracks there are: <see cref="YardPlanner"/> counts each track as one of
        /// its own, but one that runs on from a track of the same role has its machines already.
        /// </summary>
        /// <param name="laid">The planned tracks, in their order, between the nodes they would join.</param>
        public static void PriceRoles(YardPlan plan, YardTracks there, IReadOnlyList<YardArc> laid, FreightPartCosts costs)
        {
            costs ??= FreightPartCosts.Current;
            var arcs = new List<YardArc>(there.Arcs);
            arcs.AddRange(laid);
            var after = new YardTracks(arcs);
            long metres = 0, upkeep = 0;
            foreach (YardTrackPlan t in plan.Tracks)
            {
                float length = t.Curve.Length();
                metres += costs.YardTrackCents(length);
                upkeep += costs.TrackUpkeepCents(FreightTrackRole.None, length);
            }

            foreach (FreightTrackRole role in FreightTrackRoles.All) upkeep += costs.RoleUpkeepCents(role) * Math.Max(0, after.Tracks(role) - there.Tracks(role));
            plan.CostCents = FreightPartCosts.Marked(metres, false) + RoleChangeCents(there, after, costs);
            plan.UpkeepCentsPerYear = upkeep;
        }

        // TRANSLATORS: why a store of a railway goods terminal cannot be built: this kind does not go there.
        public static readonly string NotHere = Translations.Mark("This cannot be built here");
        // TRANSLATORS: why a storage tank cannot be built: the player has not said what it is for (oil, chemicals, food, gas).
        static readonly string NoProduct = Translations.Mark("Choose what the tank is for");
        // TRANSLATORS: why a silo or a tank cannot be built: it only comes in a few sizes.
        static readonly string NoSuchSize = Translations.Mark("Choose one of the sizes it is built in");
        // TRANSLATORS: why a store of a railway goods terminal cannot be drawn: its area is too small.
        static readonly string TooSmall = Translations.Mark("Too small for a store");
    }
}
