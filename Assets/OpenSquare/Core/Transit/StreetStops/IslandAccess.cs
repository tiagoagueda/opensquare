using System;
using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Roads.Markings;

namespace OpenSquare.Core.Transit
{
    /// <summary>How riders cross the street to an island or median stop (#1402, C3, C4). Saved as a byte: append only.</summary>
    public enum IslandCrossingKind : byte
    {
        /// <summary>None found (not an island stop, or refused).</summary>
        None,
        /// <summary>The crossing of a signalled junction (or light-controlled crossing) near the island's end (C3).</summary>
        Junction,
        /// <summary>A new signalled crossing between the junctions, on a node the road is split at (C3, C6).</summary>
        Signals,
        /// <summary>A new plain zebra, where the region or a slow street allows one (C4).</summary>
        Zebra,
    }

    /// <summary>What the street's two ends offer an island stop's crossing (#1402), from the game: which have signals and a crossing over this street, and where a new crossing may not split the street.</summary>
    public sealed class IslandStreetEnds
    {
        /// <summary>The junction at the street's start (its end) is signalled and has a crossing over this street.</summary>
        public bool StartSignalled, EndSignalled;

        /// <summary>The shortest piece a split leaves on each side of a new crossing, m (<c>RoadSpec.MinSegmentLength</c>).</summary>
        public float MinPiece = 8f;

        /// <summary>Stretches, metres along the street, a new crossing may not split: other drawn stops with their ramps, and platforms on it.</summary>
        public readonly List<(float from, float to)> Keep = new List<(float, float)>();

        /// <summary>Nothing signalled at either end, nothing kept.</summary>
        public static IslandStreetEnds None => new IslandStreetEnds();
    }

    /// <summary>
    /// The way onto an island or median stop (#1402, T2): its crossing (C3, C4), its ramps at both ends with a dropped kerb
    /// where the crossing meets each pavement, its height, whether that makes it step-free, and the signal times of a new
    /// signalled crossing (C3: pedestrians green right after the vehicle leaves, never waiting longer than
    /// <see cref="StreetStopRules.PedestrianMaxWait"/>, cleared at the region's walking speed). Worked out by
    /// <see cref="IslandAccesses.Plan"/>.
    /// </summary>
    public sealed class IslandAccess
    {
        public IslandCrossingKind Crossing;

        /// <summary>The island's end the crossing is at: −1 its start (lower metres along the street), +1 its end.</summary>
        public int End;

        /// <summary>A new crossing's middle, metres along the street (Signals, Zebra); the junction's edge for Junction.</summary>
        public float CrossingAt;

        /// <summary>From the foot of the island's ramp to the junction's edge, m (Junction).</summary>
        public float JunctionDistance;

        /// <summary>The road the crossing goes over, kerb to kerb, m.</summary>
        public float CrossingMetres;

        /// <summary>The crossing goes over tram track, over traffic lanes (C6: signals over each strip it crosses).</summary>
        public bool CrossesTrack, CrossesLanes;

        /// <summary>The island's height above the road, mm (<see cref="StreetStopPlan.HeightFor"/>); its ramps are as long as it needs.</summary>
        public int HeightMm;

        /// <summary>Each ramp's length, m: one at each end, beyond the boarding length.</summary>
        public float RampMetres;

        /// <summary>Both ramps fit between the junctions.</summary>
        public bool Ramps;

        /// <summary>Pavements the new crossing lands on: a dropped kerb each.</summary>
        public int DroppedKerbs;

        /// <summary>The green of the traffic and trams, and of the people, at a new signalled crossing, ms (its stages).</summary>
        public int VehicleGreenMs, PedestrianGreenMs;

        /// <summary>The longest a pedestrian waits there for green, ms.</summary>
        public int MaxWaitMs;

        /// <summary>Raised, with ramps and a crossing: the stop is step-free (<see cref="StreetStopFlags.StepFreeBoarding"/>).</summary>
        public bool StepFree => HeightMm > 0 && Ramps && Crossing != IslandCrossingKind.None;

        /// <summary>A new crossing is built with the stop (not a junction's).</summary>
        public bool NewCrossing => Crossing == IslandCrossingKind.Signals || Crossing == IslandCrossingKind.Zebra;
    }

    /// <summary>
    /// Island and median stops' crossings, ramps and signal times (#1402, C3, C4, C6), Unity-free. The street stop tool
    /// previews them and the draw command builds them (<c>Simulation.Transport.TransportEditor.PlanIslandAccess</c>).
    /// </summary>
    public static class IslandAccesses
    {
        /// <summary>From the foot of an island's ramp to the middle of its new crossing, m: half a crossing's width and a little.</summary>
        public const float CrossingGap = 2.5f;

        /// <summary>A new crossing keeps at least this far inside a junction's edge, m (its trim).</summary>
        public const float JunctionEdgeGap = 2f;

        /// <summary>Amber and all-red after each stage, ms (as the lane network's signals, <c>LaneNetworkBuilder.AmberMs</c> and <c>AllRedMs</c>).</summary>
        public const int AmberMs = 3_000, AllRedMs = 2_000;

        /// <summary>Shortest green the junction settings take, ms (<c>JunctionSettings.MinGreenMs</c>).</summary>
        public const int MinStageGreenMs = 5_000;

        public static readonly string NoCrossingHere = Translations.Mark("Nobody may cross this road on foot to reach an island");
        public static readonly string NoRoomForCrossing = Translations.Mark("No room for a crossing to the island between the junctions");
        public static readonly string NoRoomForRamps = Translations.Mark("No room for the island's ramps: it is not step-free");

        /// <summary>
        /// Plans a stop drawn on <paramref name="site"/> as <paramref name="request"/> asks (<see cref="StreetStopPlan.Check"/>)
        /// with the way onto it when it is an island or a median (<see cref="StreetStopLayouts.InTheCarriageway"/>): the
        /// boarding stretch is shortened to leave room for its ramps where it was drawn up to a junction, and
        /// <see cref="Refine"/> adds the crossing, the ramps and their prices.
        /// </summary>
        public static StreetStopPlan Plan(StreetStopSite site, StreetStopRequest request, IslandStreetEnds ends, PlatformRules rules = null,
            StreetStopCosts costs = null, PriceFactors factors = null)
        {
            rules ??= PlatformRules.Current;
            StreetStopPlan plan = StreetStopPlan.Check(site, request, rules, costs, factors);
            if (!plan.Allowed || !StreetStopLayouts.InTheCarriageway(plan.Layout)) return plan;
            int height = StreetStopPlan.HeightFor(request, rules.Kind(plan.Kind));
            float ramp = RampFor(height, rules);
            float start = Math.Max(0f, site.StartClear), end = site.Length - Math.Max(0f, site.EndClear);
            float from = Math.Max(plan.From, start + ramp), to = Math.Min(plan.To, end - ramp);
            if ((from > plan.From + 1e-3f || to < plan.To - 1e-3f) && to - from >= StreetStopPlan.MinMetres)
            {
                bool forward = request.From <= request.To;
                request.From = forward ? from : to;
                request.To = forward ? to : from;
                plan = StreetStopPlan.Check(site, request, rules, costs, factors);
                if (!plan.Allowed) return plan;
            }

            Refine(plan, site, ends, rules, costs, factors, height);
            return plan;
        }

        /// <summary>
        /// Adds to an island or median stop's plan the way onto it (<see cref="StreetStopPlan.Island"/>): its ramps (one at
        /// each end, beyond the boarding length, a warning when they do not fit: not step-free), and its crossing —
        /// a signalled junction within <see cref="StreetStopRules.JunctionCrossingDistance"/> of the island's end, else a
        /// new crossing at the end vehicles leave by (the other where that has no room), a plain zebra where
        /// <see cref="ZebraAllowed"/>, else signals; refused where no crossing fits or the road takes none (a motorway or
        /// trunk road). Prices the ramps, the dropped kerbs and a new crossing. Other layouts are left as they are.
        /// The platform is <paramref name="heightMm"/> high (0: the kind's default height).
        /// </summary>
        public static void Refine(StreetStopPlan plan, StreetStopSite site, IslandStreetEnds ends, PlatformRules rules = null, StreetStopCosts costs = null,
            PriceFactors factors = null, int heightMm = 0)
        {
            if (plan == null || !plan.Allowed || !StreetStopLayouts.InTheCarriageway(plan.Layout) || site?.Section == null) return;
            rules ??= PlatformRules.Current;
            costs ??= StreetStopCosts.Current;
            factors ??= PriceFactors.Current;
            ends ??= IslandStreetEnds.None;
            StreetStopRules street = rules.StreetStops;
            CrossSection section = site.Section;
            if (heightMm <= 0) heightMm = rules.Kind(plan.Kind).DefaultHeight();
            var access = new IslandAccess
            {
                HeightMm = heightMm,
                RampMetres = RampFor(heightMm, rules),
                CrossingMetres = CrossingMetres(section, out bool track, out bool lanes, out int pavements),
                CrossesTrack = track,
                CrossesLanes = lanes,
            };
            plan.Island = access;
            if (CrossingRules.NoCrossing(section.Class))
            {
                plan.Refuse(NoCrossingHere);
                return;
            }

            float start = Math.Max(0f, site.StartClear), end = site.Length - Math.Max(0f, site.EndClear);
            float low = plan.From - access.RampMetres, high = plan.To + access.RampMetres;
            access.Ramps = low >= start - 1e-3f && high <= end + 1e-3f;
            if (!access.Ramps)
            {
                plan.Judgements.Add(new Judgement(LimitVerdict.Warn, NoRoomForRamps, 0f, access.RampMetres));
                low = plan.From;
                high = plan.To;
            }

            // A signalled junction near either end (C3), the nearer first.
            float toStart = low - start, toEnd = end - high;
            int junction = 0;
            float best = float.PositiveInfinity;
            if (ends.StartSignalled && toStart <= street.JunctionCrossingDistance && toStart < best)
            {
                junction = -1;
                best = toStart;
            }

            if (ends.EndSignalled && toEnd <= street.JunctionCrossingDistance && toEnd < best)
            {
                junction = 1;
                best = toEnd;
            }

            if (junction != 0)
            {
                access.Crossing = IslandCrossingKind.Junction;
                access.End = junction;
                access.JunctionDistance = Math.Max(0f, best);
                access.CrossingAt = junction < 0 ? start : end;
            }
            else
            {
                // A new crossing at the end vehicles leave by (C3: pedestrians cross right after they go), else the other.
                int first = plan.Runs != 0 ? plan.Runs : toEnd >= toStart ? 1 : -1;
                float lowest = Math.Max(start + JunctionEdgeGap, ends.MinPiece), highest = Math.Min(end - JunctionEdgeGap, site.Length - ends.MinPiece);
                foreach (int side in new[] { first, -first })
                {
                    float at = side > 0 ? high + CrossingGap : low - CrossingGap;
                    if (at < lowest || at > highest || Kept(ends, at)) continue;
                    access.End = side;
                    access.CrossingAt = at;
                    access.Crossing = ZebraAllowed(street, SpeedKmh(site)) ? IslandCrossingKind.Zebra : IslandCrossingKind.Signals;
                    break;
                }

                if (access.Crossing == IslandCrossingKind.None)
                {
                    plan.Refuse(NoRoomForCrossing);
                    return;
                }

                access.DroppedKerbs = pavements;
                if (access.Crossing == IslandCrossingKind.Signals)
                {
                    (access.VehicleGreenMs, access.PedestrianGreenMs) = Timing(access.CrossingMetres, street);
                    access.MaxWaitMs = MaxWaitMs(access.VehicleGreenMs);
                }
            }

            Price(plan, access, costs, factors);
        }

        static bool Kept(IslandStreetEnds ends, float at)
        {
            // Just beyond a stretch is free, whatever a road split did to the last digits: two stops on one median end alike.
            const float slack = 0.01f;
            foreach ((float from, float to) in ends.Keep)
            {
                if (at > Math.Min(from, to) - CrossingGap + slack && at < Math.Max(from, to) + CrossingGap - slack) return true;
            }

            return false;
        }

        static void Price(StreetStopPlan plan, IslandAccess access, StreetStopCosts costs, PriceFactors factors)
        {
            void Add(string key, int count)
            {
                if (count <= 0 || !costs.Has(key)) return;
                long cents = costs.Part(key).PriceCents(PartMeasure.One, factors) * count;
                if (cents > 0) plan.Costs.Add((key, cents));
            }

            if (access.Ramps) Add(StreetStopKeys.Ramp, 2);
            if (access.Crossing == IslandCrossingKind.Signals) Add(StreetStopKeys.SignalledCrossing, 1);
            if (access.Crossing == IslandCrossingKind.Zebra) Add(StreetStopKeys.Zebra, 1);
            if (access.NewCrossing) Add(StreetStopKeys.DroppedKerb, access.DroppedKerbs);
        }

        /// <summary>The street's speed, km/h: the site's, else its cross-section's limit.</summary>
        static float SpeedKmh(StreetStopSite site) => site.SpeedKmh > 0f ? site.SpeedKmh : site.Section.SpeedLimit * 3.6f;

        /// <summary>
        /// Whether a plain zebra may lead to an island (C4): lights by default; a zebra where the region allows one
        /// (<see cref="StreetStopRules.Zebras"/>) or on a street no faster than <see cref="StreetStopRules.ZebraMaxSpeedKmh"/>.
        /// </summary>
        public static bool ZebraAllowed(StreetStopRules rules, float speedKmh) =>
            rules.Zebras || (speedKmh > 0f && speedKmh <= rules.ZebraMaxSpeedKmh + 0.5f);

        /// <summary>The length of each of an island's ramps for a kind's default height, m (<see cref="RampRules.Length"/>).</summary>
        public static float RampMetres(PlatformKind kind, PlatformRules rules = null)
        {
            rules ??= PlatformRules.Current;
            return RampFor(rules.Kind(kind).DefaultHeight(), rules);
        }

        /// <summary>The length of each ramp up to a platform <paramref name="heightMm"/> high, m.</summary>
        public static float RampFor(int heightMm, PlatformRules rules = null) => (rules ?? PlatformRules.Current).Ramp.Length(Math.Max(0, heightMm) / 1000f);

        /// <summary>
        /// The signal times of a new crossing to an island (C3): people's green the shortest walk green
        /// (<see cref="StreetStopRules.PedestrianMinGreen"/>) and the time to clear <paramref name="crossingMetres"/> at
        /// the region's walking speed (<see cref="StreetStopRules.ClearanceWalkSpeed"/>); the traffic's and trams' green
        /// planned so that its longest (twice it, as actuated signals run) leaves nobody waiting longer than
        /// <see cref="StreetStopRules.PedestrianMaxWait"/>, amber and all-red of both stages included.
        /// </summary>
        public static (int vehicleGreenMs, int pedestrianGreenMs) Timing(float crossingMetres, StreetStopRules rules)
        {
            float speed = Math.Max(0.1f, rules.ClearanceWalkSpeed);
            int people = (int)Math.Ceiling((Math.Max(0f, rules.PedestrianMinGreen) + Math.Max(0f, crossingMetres) / speed) * 1000f);
            int waitMs = (int)Math.Round(Math.Max(0f, rules.PedestrianMaxWait) * 1000f);
            int vehicles = (waitMs - 2 * (AmberMs + AllRedMs)) / 2;
            return (Math.Max(MinStageGreenMs, vehicles), Math.Max(MinStageGreenMs, people));
        }

        /// <summary>The longest a pedestrian waits for green with a traffic stage of <paramref name="vehicleGreenMs"/> (run actuated: at most twice it), ms.</summary>
        public static int MaxWaitMs(int vehicleGreenMs) => 2 * vehicleGreenMs + 2 * (AmberMs + AllRedMs);

        /// <summary>
        /// The road a crossing over the whole street goes over, kerb to kerb (the outer edges of its outermost lanes, track,
        /// parking and medians), m; whether it crosses tram track and traffic lanes, and how many pavements it lands on.
        /// </summary>
        public static float CrossingMetres(CrossSection section, out bool track, out bool lanes, out int pavements)
        {
            track = lanes = false;
            pavements = 0;
            int n = section.Lanes.Count, first = -1, last = -1;
            for (int i = 0; i < n; i++)
            {
                LaneType t = section.Lanes[i].Type;
                if (!IsCarriageway(t)) continue;
                if (first < 0) first = i;
                last = i;
                track |= t == LaneType.LightRail || t == LaneType.Rail;
                lanes |= t == LaneType.Driving || t == LaneType.Bus || t == LaneType.SharedLeftTurn;
            }

            if (first < 0) return 0f;
            for (int i = 0; i < first; i++)
            {
                if (section.Lanes[i].Type == LaneType.Sidewalk)
                {
                    pavements++;
                    break;
                }
            }

            for (int i = last + 1; i < n; i++)
            {
                if (section.Lanes[i].Type == LaneType.Sidewalk)
                {
                    pavements++;
                    break;
                }
            }

            return section.LaneEdges(last).y - section.LaneEdges(first).x;
        }

        /// <summary>A strip of the carriageway: something drives, parks or runs on it (medians between them are crossed too, not counted as its edge).</summary>
        static bool IsCarriageway(LaneType t) =>
            t == LaneType.Driving || t == LaneType.Bus || t == LaneType.Biking || t == LaneType.Parking || t == LaneType.SharedLeftTurn ||
            t == LaneType.LightRail || t == LaneType.Rail || t == LaneType.Construction;
    }

    /// <summary>
    /// Whether the crossing an island or median stop relies on is still there, and so whether the stop is still step-free
    /// (#1559): it is step-free only by its crossing, which the player may take away later (the junction panel's crossing
    /// or signals, the in-line node). Unity-free; the game reads the node, its control and the arm's crossing and asks
    /// here (<c>Simulation.Transport.TransportEditor.RecheckIslandAccess</c>).
    /// </summary>
    public static class IslandCrossings
    {
        public static readonly string CrossingGone = Translations.Mark("Not step-free: nobody can cross the road to this island any more");
        // TRANSLATORS: shown on the card of a tram or bus stop in the middle of the road, reached by the crossing at a junction that has since moved away.
        public static readonly string CrossingTooFar = Translations.Mark("Not step-free: the junction's crossing is too far from this island now");

        /// <summary>How much further than the rule a junction's crossing may be before it counts as too far, metres: what road edits do to the last digits.</summary>
        const float DistanceSlack = 0.5f;

        /// <summary>
        /// From the foot of an island's ramp to the edge of the junction whose crossing serves it, metres, as
        /// <see cref="IslandAccesses.Refine"/> measures it: the island along <paramref name="from"/>–<paramref name="to"/> of a
        /// street <paramref name="length"/> metres long, cut back at its ends by <paramref name="startTrim"/> and
        /// <paramref name="endTrim"/>, the junction at its start (<paramref name="end"/> below 0) or its end.
        /// </summary>
        public static float DistanceTo(int end, float from, float to, float rampMetres, float length, float startTrim, float endTrim)
        {
            float ramp = Math.Max(0f, rampMetres);
            float metres = end < 0 ? from - ramp - Math.Max(0f, startTrim) : length - Math.Max(0f, endTrim) - to - ramp;
            return Math.Max(0f, metres);
        }

        /// <summary>
        /// Whether a crossing of <paramref name="kind"/> still lies close enough (#1570): a junction's within
        /// <see cref="StreetStopRules.JunctionCrossingDistance"/> of the island's ramp, as when it was drawn. A new crossing
        /// was built for the island and stays its own.
        /// </summary>
        public static bool Near(IslandCrossingKind kind, float distance, StreetStopRules rules) =>
            kind != IslandCrossingKind.Junction || distance <= rules.JunctionCrossingDistance + DistanceSlack;

        /// <summary>
        /// Whether a crossing of <paramref name="kind"/> still serves the island, from what the game has at the crossing's
        /// node: its <paramref name="control"/>, the <paramref name="rule"/> of the arm on the island's street and the
        /// <paramref name="streets"/> meeting there. A junction's crossing and a new signalled one need signals in force
        /// and a crossing over the street (as <see cref="IslandAccesses.Refine"/> found it); a new zebra needs a marked or
        /// unmarked crossing, or signals; an arm left to the game crosses only at a junction of three streets or more.
        /// </summary>
        public static bool Holds(IslandCrossingKind kind, IntersectionControl control, CrossingRule rule, int streets)
        {
            if (kind == IslandCrossingKind.None || rule == CrossingRule.None) return false;
            switch (kind)
            {
                case IslandCrossingKind.Junction:
                case IslandCrossingKind.Signals:
                    return control == IntersectionControl.Signal;
                case IslandCrossingKind.Zebra:
                    return control == IntersectionControl.Signal || rule != CrossingRule.Auto || streets >= 3;
                default:
                    return false;
            }
        }

        /// <summary>
        /// Whether the stop has step-free boarding now: its ramps were fitted (<paramref name="rampMetres"/> above 0), it was
        /// built with a crossing (<paramref name="kind"/> not none: a crossing that could not be built never gave it
        /// step-free) and that crossing still <paramref name="holds"/>. It comes back with the crossing.
        /// </summary>
        public static bool StepFreeNow(float rampMetres, IslandCrossingKind kind, bool holds) =>
            rampMetres > 0f && kind != IslandCrossingKind.None && holds;
    }
}
