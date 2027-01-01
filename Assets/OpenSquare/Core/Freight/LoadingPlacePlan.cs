using System;
using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Zoning;
using Unity.Mathematics;

namespace OpenSquare.Core.Freight
{
    /// <summary>A loading place as drawn (#1363): a stretch of track or platform, or a rectangle on the ground.</summary>
    public struct LoadingPlaceRequest
    {
        /// <summary>The place's own id when it is there already (a resize): its own site does not count against it; 0 for a new one.</summary>
        public long Id;
        public LoadingPlaceKind Kind;
        public PlaceFlags Flags;
        public TankProduct Product;
        public LoadingHost Host;

        /// <summary>Beside a track or on a platform: metres along the segment, the side (1 right, -1 left, 0 both), and the width.</summary>
        public float From, To;
        public sbyte Side;
        public float Width;

        /// <summary>On the ground: its rectangle, <see cref="Rect2.Forward"/> to the road.</summary>
        public Rect2 Ground;

        /// <summary>For the distances it keeps: the UN classes it can hold (<see cref="FreightPlaceRules.ClassesOf(LoadingPlaceKind, PlaceFlags, TankProduct, IReadOnlyList{Economy.GoodDef})"/>), whether it handles food, and the terminal it would join (0: a new one).</summary>
        public uint Classes;
        public bool Food;
        public long Terminal;

        /// <summary>A timetabled line uses the segment: the dearer markup (S6).</summary>
        public bool LiveLine;
    }

    /// <summary>A loading place as it would be built: what is said of each stretch, its positions and its price. The tool and the command both make it.</summary>
    public sealed class LoadingPlacePlan
    {
        public LoadingPlaceRequest Request;
        public int Positions;
        public bool Allowed = true;

        /// <summary>The persistent id of the building on whose lot it lies, whose siding it is or would be; 0 for a place of a public terminal.</summary>
        public long FirmBuilding;

        /// <summary>The numbers of the terminals it makes one (#2123), the one that stays first; empty when it makes none so.</summary>
        public int[] Joined = Array.Empty<int>();

        /// <summary>Why it is refused, or warned about; English, translated when shown; empty when nothing is said.</summary>
        public string Reason = string.Empty;

        /// <summary>All it is warned about, each once: <see cref="Reason"/> is only the first. Wires over a crane say nothing of the trains it holds up.</summary>
        public readonly List<string> Warnings = new List<string>();

        /// <summary>The stretches along the track or front, metres, with what is said of each (E3: green, amber, red).</summary>
        public readonly List<(float from, float to, Judgement judgement)> Stretches = new List<(float, float, Judgement)>();

        /// <summary>Its price with the markup, its upkeep a year without.</summary>
        public long CostCents, UpkeepCentsPerYear;

        LimitVerdict m_Worst;

        public bool Warns => m_Worst == LimitVerdict.Warn;

        internal void Say(in Judgement j)
        {
            if (j.Verdict == LimitVerdict.Warn && !Warnings.Contains(j.Reason)) Warnings.Add(j.Reason);
            if (j.Verdict <= m_Worst) return;
            m_Worst = j.Verdict;
            Reason = j.Reason;
            Allowed = j.Verdict != LimitVerdict.Refuse;
        }

        /// <summary>Said of the whole place: every stretch shows at least this.</summary>
        internal void SayAll(in Judgement j)
        {
            Say(j);
            for (int i = 0; i < Stretches.Count; i++) Stretches[i] = (Stretches[i].from, Stretches[i].to, Judgement.Worst(Stretches[i].judgement, j));
        }

        /// <summary>Says something of one stretch (<see cref="Stretches"/>), which the simulation found out: what stands too near dangerous goods there.</summary>
        public void SayOn(int stretch, in Judgement j)
        {
            Say(j);
            Stretches[stretch] = (Stretches[stretch].from, Stretches[stretch].to, Judgement.Worst(Stretches[stretch].judgement, j));
        }

        /// <summary>Refuses the whole place for what stands around it, which the simulation asks.</summary>
        public LoadingPlacePlan Refuse(string reason)
        {
            SayAll(new Judgement(LimitVerdict.Refuse, reason, 0f, 0f));
            return this;
        }

        /// <summary>Warns of the whole place, for what the simulation finds out.</summary>
        public void Warn(string reason) => SayAll(new Judgement(LimitVerdict.Warn, reason, 0f, 0f));

        internal LoadingPlacePlan Refuse(string reason, float from, float to)
        {
            var j = new Judgement(LimitVerdict.Refuse, reason, 0f, 0f);
            Say(j);
            Stretches.Clear();
            Stretches.Add((from, to, j));
            return this;
        }
    }

    /// <summary>
    /// Whether a loading place may stand where it is drawn (#1363), as far as its own geometry, the rules and the
    /// dangerous sites around it say. What else stands there (platforms, other places, buildings, roads) is the
    /// simulation's to ask.
    /// </summary>
    public static class LoadingPlaceChecks
    {
        /// <summary>Metres of track judged at a time, so the tool can colour the stretch that is wrong.</summary>
        public const float StretchLength = 5f;

        /// <summary>Track that bends no tighter than this counts as straight for places that need it, metres.</summary>
        public const float StraightRadius = 3_000f;

        /// <summary>A lorry ramp stands this near the end of its track, metres.</summary>
        public const float EndReach = 1f;

        static LoadingPlacePlan Start(in LoadingPlaceRequest r, FreightPlaceRules places, LoadingHost host, out PlaceRule rule, out string refusal)
        {
            var plan = new LoadingPlacePlan { Request = r };
            rule = LoadingPlaceKinds.IsValid(r.Kind) ? places.Of(r.Kind) : null;
            refusal = rule == null || !rule.Enabled || rule.Host != host ? NotHere : (r.Flags & ~(places.FlagsOf(r.Kind) | s_OwnFlags)) != 0 ? NotHere : null;
            if (refusal != null) return plan;
            bool tank = r.Kind == LoadingPlaceKind.TankRack, gas = r.Kind == LoadingPlaceKind.GasRack;
            bool product = tank ? r.Product == TankProduct.Oil || r.Product == TankProduct.Chemicals || r.Product == TankProduct.Food
                : gas ? r.Product == TankProduct.Gas : r.Product == TankProduct.None;
            if (!product) refusal = NoProduct;
            return plan;
        }

        // What the game sets itself, not the player.
        const PlaceFlags s_OwnFlags = PlaceFlags.Exempt | PlaceFlags.Legacy | PlaceFlags.FirmOwned;

        static bool Finite(float f) => !float.IsNaN(f) && !float.IsInfinity(f);

        /// <summary>
        /// A place beside track: the kind of track and its role (<paramref name="onFirmLot"/>: it lies on a firm's land, so a
        /// siding of its own), the stretch, the width, the curve and the grade, wires over a crane, and the distances
        /// dangerous goods keep.
        /// </summary>
        public static LoadingPlacePlan OnTrack(in LoadingPlaceRequest r, PlatformTrack track, FreightTrackRole role, bool onFirmLot, IReadOnlyList<HazardSite> sites,
            FreightPlaceRules places, FreightTrackRules tracks, FreightPartCosts costs)
        {
            places ??= FreightPlaceRules.Current;
            tracks ??= FreightTrackRules.Current;
            costs ??= FreightPartCosts.Current;
            LoadingPlacePlan plan = Start(r, places, LoadingHost.Track, out PlaceRule rule, out string refusal);
            float from = r.From, to = r.To;
            if (refusal != null) return plan.Refuse(refusal, from, to);
            RailCrossSection rail = track == null || track.Beam ? null : RailSections.RailOf(track.Section);
            if (rail == null || (rail.Kind != RailKind.Heavy && rail.Kind != RailKind.Commuter)) return plan.Refuse(NotFreightTrack, from, to);
            if (onFirmLot ? !LoadingPlaceKinds.AtFirms(r.Kind) : role == FreightTrackRole.Siding) return plan.Refuse(onFirmLot ? NotAtFirms : OtherUse, from, to);
            if (role != FreightTrackRole.None && role != FreightTrackRole.Loading && role != FreightTrackRole.Siding) return plan.Refuse(OtherUse, from, to);
            if (r.Side < -1 || r.Side > 1 || (r.Side == 0) != LoadingPlaceKinds.BothSides(r.Kind)) return plan.Refuse(NotHere, from, to);
            if (!Finite(from) || !Finite(to) || !Finite(r.Width) || from < -0.01f || to > track.Length + 0.01f || to <= from) return plan.Refuse(OffTrack, from, to);

            float length = to - from;
            plan.Positions = rule.Positions(length);
            plan.CostCents = FreightPartCosts.Marked(costs.PlaceCents(r.Kind, length, r.Width, plan.Positions), r.LiveLine);
            plan.UpkeepCentsPerYear = costs.PlaceUpkeepCents(r.Kind, length, r.Width, plan.Positions);

            Limit radius = tracks.Radius(FreightTrackRole.Loading, rail.Kind);
            Limit grade = tracks.Grade(FreightTrackRole.Loading, rail.Kind);
            int pieces = math.max(1, (int)math.ceil(length / StretchLength));
            for (int i = 0; i < pieces; i++)
            {
                float a = math.lerp(from, to, i / (float)pieces), b = math.lerp(from, to, (i + 1) / (float)pieces);
                float ta = track.Arc.TAt(a), tb = track.Arc.TAt(b);
                float bend = tb > ta ? RailSections.MinRadius(track.Curve.Sub(ta, tb), 8) : float.PositiveInfinity;
                float slope = PlatformPlan.GradeBetween(track.Curve, ta, tb);
                Judgement j = radius.Judge(bend, FreightTrackRules.TighterThanPreferred, FreightTrackRules.TooTight);
                if (rule.Straight && bend < StraightRadius) j = Judgement.Worst(j, new Judgement(LimitVerdict.Refuse, FreightPlaceRules.NeedsStraight, bend, StraightRadius));
                j = Judgement.Worst(j, grade.Judge(slope, FreightTrackRules.SteeperThanPreferred, FreightTrackRules.TooSteep));
                if (!rule.Grade.IsNone) j = Judgement.Worst(j, rule.Grade.Judge(slope, FreightTrackRules.SteeperThanPreferred, FreightTrackRules.TooSteep));
                if (a < (track.StartJunction ? track.StartClear : 0f) - 0.01f || b > track.Length - (track.EndJunction ? track.EndClear : 0f) + 0.01f)
                    j = Judgement.Worst(j, new Judgement(LimitVerdict.Refuse, OverPoints, a, 0f));
                j = Judgement.Worst(j, HazardZones.Site(SiteOf(r, StretchOf(track, ta, tb, r.Side, r.Width)), sites));
                plan.Stretches.Add((a, b, j));
                plan.Say(j);
            }

            if (length < rule.MinLength - 0.01f) plan.SayAll(new Judgement(LimitVerdict.Refuse, FreightPlaceRules.TooShort, length, rule.MinLength));
            plan.SayAll(Width(rule, r.Width));
            if (r.Kind == LoadingPlaceKind.RollingRoadRamp && !AtDeadEnd(track, from, to))
                plan.SayAll(new Judgement(LimitVerdict.Refuse, NeedsEnd, 0f, 0f));
            if (rail.Electrification == Electrification.Overhead && LoadingPlaceKinds.LiftsOver(r.Kind)) plan.SayAll(new Judgement(LimitVerdict.Warn, UnderWires, 0f, 0f));
            return plan;
        }

        /// <summary>Whether a stretch reaches an end of its track where nothing goes on: the only place for a lorry ramp.</summary>
        public static bool AtDeadEnd(PlatformTrack track, float from, float to) =>
            (track.StartDeadEnd && from <= EndReach) || (track.EndDeadEnd && to >= track.Length - EndReach);

        static Judgement Width(PlaceRule rule, float width) => width > rule.WidestWidth + 0.01f
            ? new Judgement(LimitVerdict.Refuse, FreightPlaceRules.TooWide, width, rule.WidestWidth)
            : rule.Width.Judge(width + 0.001f, FreightPlaceRules.NarrowerThanPreferred, FreightPlaceRules.TooNarrow);

        /// <summary>A stretch of a place, or a ground place, as its neighbours see it.</summary>
        public static HazardSite SiteOf(in LoadingPlaceRequest r, in Rect2 footprint) => new HazardSite
        {
            Kind = r.Kind == LoadingPlaceKind.TankRack || r.Kind == LoadingPlaceKind.GasRack ? HazardSiteKind.Rack : HazardSiteKind.Place,
            Id = r.Id, Terminal = r.Terminal, Footprint = footprint, Classes = r.Classes, Food = r.Food, Product = r.Product,
        };

        /// <summary>The ground a stretch of a place covers beside its track: from the track's edge out, or on both sides of it.</summary>
        public static Rect2 StretchOf(PlatformTrack track, float ta, float tb, int side, float width) =>
            StretchOf(track, ta, tb, side, width, side == 0 || track.Section == null ? float.NaN : PlatformGeometry.EdgeOffset(track.Section, side));

        /// <summary>As above with the platform edge's distance from the track known (NaN: the usual one): reads no rules, so it may run on a worker.</summary>
        public static Rect2 StretchOf(PlatformTrack track, float ta, float tb, int side, float width, float edge)
        {
            float3 a = track.Curve.Position(ta), b = track.Curve.Position(tb);
            float2 along = b.xz - a.xz;
            float length = math.length(along);
            float2 forward = length > 1e-4f ? along / length : track.Curve.Direction(ta).xz;
            float2 right = new float2(forward.y, -forward.x);
            float across = side == 0 ? 0f : side * ((float.IsNaN(edge) ? PlatformGeometry.TrackToEdge : edge) + width / 2f);
            return new Rect2((a.xz + b.xz) / 2f + right * across, forward, new float2(width / 2f, math.max(length, 0.01f) / 2f));
        }

        /// <summary>A place on the ground (the lorries' docks): a road along its front, its length along the road, its depth from it, its grade and the distances dangerous goods keep.</summary>
        public static LoadingPlacePlan OnGround(in LoadingPlaceRequest r, bool facesRoad, float grade, IReadOnlyList<HazardSite> sites,
            FreightPlaceRules places, FreightPartCosts costs)
        {
            places ??= FreightPlaceRules.Current;
            costs ??= FreightPartCosts.Current;
            LoadingPlacePlan plan = Start(r, places, LoadingHost.Ground, out PlaceRule rule, out string refusal);
            float length = r.Ground.HalfSize.x * 2f, depth = r.Ground.HalfSize.y * 2f;
            if (refusal != null) return plan.Refuse(refusal, 0f, length);
            if (!Finite(length) || !Finite(depth) || !Finite(r.Ground.Centre.x) || !Finite(r.Ground.Centre.y) || length <= 0f || depth <= 0f) return plan.Refuse(FreightPlaceRules.TooShort, 0f, 0f);
            plan.Positions = rule.Positions(length);
            plan.CostCents = FreightPartCosts.Marked(costs.PlaceCents(r.Kind, length, depth, plan.Positions), r.LiveLine);
            plan.UpkeepCentsPerYear = costs.PlaceUpkeepCents(r.Kind, length, depth, plan.Positions);
            plan.Stretches.Add((0f, length, Judgement.Ok));
            if (!facesRoad) plan.SayAll(new Judgement(LimitVerdict.Refuse, NoRoad, 0f, 0f));
            if (length < rule.MinLength - 0.01f) plan.SayAll(new Judgement(LimitVerdict.Refuse, FreightPlaceRules.TooShort, length, rule.MinLength));
            plan.SayAll(Width(rule, depth));
            plan.SayAll(rule.Grade.Judge(grade, SlopesMuch, TooSloping));
            plan.SayAll(HazardZones.Site(SiteOf(r, r.Ground), sites));
            return plan;
        }

        /// <summary>
        /// A parcel platform: <see cref="LoadingPlaceRequest.From"/> to <see cref="LoadingPlaceRequest.To"/> on a drawn
        /// platform's stretch, as wide as the platform. Refused on an old platform (<paramref name="legacy"/>) and off the
        /// ground; passenger lines that call there only warn.
        /// </summary>
        public static LoadingPlacePlan OnPlatform(in LoadingPlaceRequest r, float platformFrom, float platformTo, float platformWidth, RailKind track, bool legacy, bool onGround, bool passengerLines,
            FreightPlaceRules places, FreightPartCosts costs)
        {
            places ??= FreightPlaceRules.Current;
            costs ??= FreightPartCosts.Current;
            LoadingPlacePlan plan = Start(r, places, LoadingHost.Platform, out PlaceRule rule, out string refusal);
            if (refusal != null) return plan.Refuse(refusal, r.From, r.To);
            if (track != RailKind.Heavy && track != RailKind.Commuter) return plan.Refuse(NotFreightTrack, r.From, r.To);
            if (legacy) return plan.Refuse(OldPlatform, r.From, r.To);
            if (!onGround) return plan.Refuse(NotOnGround, r.From, r.To);
            if (!Finite(r.From) || !Finite(r.To) || r.To <= r.From || r.From < platformFrom - 0.01f || r.To > platformTo + 0.01f) return plan.Refuse(OffPlatform, r.From, r.To);
            float length = r.To - r.From;
            plan.Positions = rule.Positions(length);
            plan.CostCents = FreightPartCosts.Marked(costs.PlaceCents(r.Kind, length, platformWidth, plan.Positions), r.LiveLine);
            plan.UpkeepCentsPerYear = costs.PlaceUpkeepCents(r.Kind, length, platformWidth, plan.Positions);
            plan.Stretches.Add((r.From, r.To, Judgement.Ok));
            if (length < rule.MinLength - 0.01f) plan.SayAll(new Judgement(LimitVerdict.Refuse, FreightPlaceRules.TooShort, length, rule.MinLength));
            // The platform's width is what it is: only too narrow a one counts.
            plan.SayAll(rule.Width.Judge(platformWidth + 0.001f, FreightPlaceRules.NarrowerThanPreferred, FreightPlaceRules.TooNarrow));
            if (passengerLines) plan.SayAll(new Judgement(LimitVerdict.Warn, PassengersCall, 0f, 0f));
            return plan;
        }

        // TRANSLATORS: why a loading place of a railway goods terminal cannot be drawn: this kind does not go there.
        public static readonly string NotHere = Translations.Mark("This kind of place cannot be built here");
        // TRANSLATORS: why a rack for tank wagons cannot be drawn: the player has not said what it is for (oil, chemicals, food, gas).
        static readonly string NoProduct = Translations.Mark("Choose what the rack is for");
        // TRANSLATORS: why a loading place cannot be drawn beside this track: freight trains do not run on it (a metro, a tram...).
        static readonly string NotFreightTrack = Translations.Mark("Freight trains do not run on this track");
        // TRANSLATORS: why a loading place cannot be drawn beside this track: the player has marked the track for something else, such as sorting wagons.
        public static readonly string OtherUse = Translations.Mark("This track is for something else");
        // TRANSLATORS: why a loading place cannot be drawn on a firm's own land: this kind is only for public goods terminals.
        public static readonly string NotAtFirms = Translations.Mark("This kind of place is only for goods terminals, not for a firm's siding");
        // TRANSLATORS: why a loading place cannot be drawn: it runs past the end of the track.
        static readonly string OffTrack = Translations.Mark("It runs off the track");
        // TRANSLATORS: why a loading place cannot be drawn: it lies over railway points (where tracks part).
        static readonly string OverPoints = Translations.Mark("Too close to points");
        // TRANSLATORS: why the ramp for lorries cannot be drawn: it must stand where the track ends.
        public static readonly string NeedsEnd = Translations.Mark("The ramp must stand at the end of a track");
        // TRANSLATORS: warning while drawing a loading place beside a railway line that has no way round it, and on the terminal's card: a train that is being loaded stands on the line.
        public static readonly string OnRunningLine = Translations.Mark("Other trains wait while one is loaded here: this track is the only way through");
        // TRANSLATORS: warning while drawing a loading place: cranes and lifting vehicles work under the railway's electric wires.
        public static readonly string UnderWires = Translations.Mark("Overhead wires are in the way of the lifting");
        // TRANSLATORS: why lorry docks cannot be drawn: no road runs along their front.
        internal static readonly string NoRoad = Translations.Mark("Its front must face a road");
        // TRANSLATORS: warning while drawing lorry docks: the ground slopes.
        internal static readonly string SlopesMuch = Translations.Mark("The ground slopes more than it should");
        // TRANSLATORS: why lorry docks cannot be drawn: the ground slopes too much.
        internal static readonly string TooSloping = Translations.Mark("The ground slopes too much");
        // TRANSLATORS: why parcels cannot be loaded at a platform: it belongs to an old station, which the player can convert to a new one first.
        static readonly string OldPlatform = Translations.Mark("Convert the station first");
        // TRANSLATORS: why parcels cannot be loaded at a platform: it is not at ground level.
        static readonly string NotOnGround = Translations.Mark("Only platforms at ground level take parcels");
        // TRANSLATORS: why parcels cannot be loaded at a platform: the stretch drawn is longer than the platform.
        static readonly string OffPlatform = Translations.Mark("It runs off the platform");
        // TRANSLATORS: warning while drawing a place for parcels on a platform: passenger trains also stop there and will have to wait for the parcel train.
        static readonly string PassengersCall = Translations.Mark("Passenger trains call here and will wait for the parcel train");
    }
}
