using System;
using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;

namespace OpenSquare.Core.Transit
{
    /// <summary>
    /// What a street stop check needs to know about the street it is drawn along (#1401), Unity-free: its cross-section,
    /// the ways traffic and trams keep to, its length along the centre line (<see cref="Roads.ArcLength"/>) and how far a
    /// stop keeps off each end (the junctions' trims), its speed limit and its steepest grade.
    /// <c>Simulation.Transport.StreetStopQueries.Site</c> builds one from a built segment.
    /// </summary>
    public sealed class StreetStopSite
    {
        public CrossSection Section;
        public TrafficSide Road = TrafficSide.Right;
        public TrafficSide Tram = TrafficSide.Right;

        /// <summary>The street's length along its centre line, m.</summary>
        public float Length;

        /// <summary>Metres from each end a stop keeps clear of: the junction there (its trim).</summary>
        public float StartClear, EndClear;

        public float SpeedKmh;

        /// <summary>The steepest grade along the street, a fraction (0.03 = 3 %); 0 when unknown.</summary>
        public float Grade;

        /// <summary>
        /// A junction (three or more streets) is at the street's start or end: a stop keeps
        /// <see cref="StreetStopRules.StopLineDistance"/> from its stop line there (#1403, C7). False at a bend or a dead end.
        /// </summary>
        public bool StartJunction, EndJunction;
    }

    /// <summary>What the player draws (#1401): for buses or trams, the stretch along the street and where across it the pointer is.</summary>
    public struct StreetStopRequest
    {
        /// <summary>Buses or trams: the tool's mode.</summary>
        public StreetStopServes Serves;

        /// <summary>The stretch, metres along the street from its start (either order).</summary>
        public float From, To;

        /// <summary>Where across the street the pointer is, metres from the centre line, positive to the right.</summary>
        public float Across;

        /// <summary>The longest vehicle that calls, m (0: <see cref="StreetStopPlan.DefaultBusMetres"/> or <see cref="StreetStopPlan.DefaultTramMetres"/>).</summary>
        public float LongestVehicle;

        /// <summary>Another stop uses the other side of the median the stop stands on (C10: a median used from both sides).</summary>
        public bool OtherSideUsed;

        /// <summary>A shelter instead of a plain pole.</summary>
        public bool Shelter;

        /// <summary>Ticket validators on the stop, one a berth (#1557).</summary>
        public bool Validators;

        /// <summary>
        /// Step-free boarding at a kerbside stop or a cape (#1403, C1, C9): a raised kerb or platform with a ramp beyond each
        /// end of the boarding, and at a kerbside tram stop with traffic lanes before the track the road raised to it.
        /// False: a plain kerb, not step-free.
        /// </summary>
        public bool StepFree;

        /// <summary>The player took the parking lane beside a kerbside stop whose pavement is too narrow for its ramps and a clear footway (#1403, C9).</summary>
        public bool TakeParking;

        /// <summary>The raised kerb's height, mm: one of the region's heights for the kind (0: the one nearest <see cref="VehicleFloorsMm"/>, else the region's first).</summary>
        public int HeightMm;

        /// <summary>The floors of the vehicles that call, mm (null: none known), for the height (#1403).</summary>
        public IReadOnlyList<int> VehicleFloorsMm;
    }

    /// <summary>One line of a stop's road markings (#1401): from <see cref="From"/> to <see cref="To"/> along the street at <see cref="Across"/>, or a bar across a lane at <see cref="From"/> from <see cref="Across"/> to <see cref="AcrossTo"/>.</summary>
    public readonly struct StreetStopMarking
    {
        public readonly float From, To, Across, AcrossTo;
        public readonly bool Dashed;

        public StreetStopMarking(float from, float to, float across, float acrossTo, bool dashed)
        {
            From = from;
            To = to;
            Across = across;
            AcrossTo = acrossTo;
            Dashed = dashed;
        }

        /// <summary>A bar across the street (from one side of a lane to the other) rather than a line along it.</summary>
        public bool IsBar => Math.Abs(To - From) < 1e-4f;
    }

    /// <summary>
    /// A street stop as it would be drawn, and what the rules say of it (#1401, C2, C7, C8, C10, A15): its layout (kerbside,
    /// cape, island or median), the lane or track its vehicles stand in, where its boarding is across the street, its
    /// stretch (kept off the junctions), its berths (C8: length ÷ (longest vehicle + gap), at least one; further vehicles
    /// queue behind), its road markings, its price from <c>street_stop_costs</c>, and each judgement (ok, a warning, or a
    /// refusal with the reason, E3). The street stop tool previews it and the draw command builds what it says, so both
    /// agree. Unity-free.
    /// </summary>
    public sealed partial class StreetStopPlan
    {
        /// <summary>A bus when nobody longer calls yet (a 12 m single-deck bus), m.</summary>
        public const float DefaultBusMetres = 12f;

        /// <summary>A tram when nobody longer calls yet (as long as today's street platforms, #1322), m.</summary>
        public const float DefaultTramMetres = TramStops.PlatformMetres;

        /// <summary>The shortest stop drawn, m: a pole and a little room.</summary>
        public const float MinMetres = 5f;

        public StreetStopServes Serves;
        public StreetStopLayout Layout;

        /// <summary>The tram stop's form and layout across the street (#1262; trams only, else null): what the street's lanes are built round (#1286).</summary>
        public TramStopLayout Tram;

        /// <summary>The strip vehicles stand in: the bus lane, or the tram track (-1 when refused before one was found).</summary>
        public int Strip = -1;

        /// <summary>Which side of <see cref="Strip"/> the boarding is: +1 right, −1 left (looking from the street's start).</summary>
        public int Side = 1;

        /// <summary>Where the boarding stands across the street, metres from the centre line (+ right): the kerb, or the middle of the cape, island or median.</summary>
        public float Across;

        /// <summary>The boarding platform's width: the pavement at a kerbside stop, else the cape, island or median, m.</summary>
        public float PlatformWidth;

        /// <summary>The stretch along the street, metres from its start, <see cref="From"/> &lt; <see cref="To"/>.</summary>
        public float From, To;

        public float Length => To - From;

        /// <summary>The longest vehicle the berths are counted for, m.</summary>
        public float VehicleMetres;

        /// <summary>Vehicles that stand at once (C8).</summary>
        public int Berths = 1;

        /// <summary>Which way vehicles in <see cref="Strip"/> run: +1 from the street's start to its end, −1 back, 0 both ways (single track).</summary>
        public int Runs;

        /// <summary>Where the first vehicle's front stands, metres along: the stop's far end the way vehicles run (its middle for track used both ways).</summary>
        public float Front => Runs > 0 ? To : Runs < 0 ? From : (From + To) * 0.5f;

        /// <summary>An island or median stop's way on: its crossing, ramps and signal times (#1402, <see cref="IslandAccesses.Refine"/>); null for other layouts or before it is worked out.</summary>
        public IslandAccess Island;

        public readonly List<StreetStopMarking> Markings = new List<StreetStopMarking>();

        /// <summary>Its parts and what each costs, cents (keys of <c>street_stop_costs</c>).</summary>
        public readonly List<(string key, long cents)> Costs = new List<(string, long)>();

        public long CostCents
        {
            get
            {
                long total = 0;
                foreach ((string _, long c) in Costs) total += c;
                return total;
            }
        }

        public readonly List<Judgement> Judgements = new List<Judgement>();

        public Judgement Worst
        {
            get
            {
                Judgement worst = Judgement.Ok;
                foreach (Judgement j in Judgements) worst = Judgement.Worst(worst, j);
                return worst;
            }
        }

        public bool Allowed => !Worst.IsRefused;

        /// <summary>The first refusal's reason, else the first warning's, else null (English, marked).</summary>
        public string Reason
        {
            get
            {
                Judgement w = Worst;
                return w.IsOk ? null : w.Reason;
            }
        }

        /// <summary>The platform kind it is judged as (A15).</summary>
        public PlatformKind Kind => StreetStopLayouts.KindOf(Serves);

        // ---- reasons (English, marked for translation) ----------------------------------------------------------

        public static readonly string NoTramTrack = Translations.Mark("There is no tram track in this street");
        public static readonly string NoRoad = Translations.Mark("A stop is drawn along a street");
        public static readonly string NotABusLane = Translations.Mark("Buses do not drive in this lane");
        public static readonly string NotAtKerb = Translations.Mark("A bus stops at the kerb lane or beside a boarding platform");
        public static readonly string NoPavement = Translations.Mark("There is no pavement on this side to wait on");
        public static readonly string TooShort = Translations.Mark("Too short for a stop");
        public static readonly string NoRoom = Translations.Mark("No room for a stop between the junctions");
        public static readonly string ShorterThanVehicle = Translations.Mark("Shorter than the longest vehicle: its last doors stay shut");
        public static readonly string NarrowerThanPreferred = Translations.Mark("Narrower than a stop's preferred waiting room");
        public static readonly string TooNarrow = Translations.Mark("Too narrow to wait on");
        public static readonly string MedianTooNarrow = Translations.Mark("A median used from both sides is too narrow for a stop");
        public static readonly string SteeperThanPreferred = Translations.Mark("Steeper than a stop should be");
        public static readonly string TooSteep = Translations.Mark("Too steep for a stop");
        public static readonly string Overlaps = Translations.Mark("There is a stop here already.");

        // ---- the check ----------------------------------------------------------------------------------------

        /// <summary>
        /// The plan of a stop drawn on <paramref name="site"/> as <paramref name="request"/> asks, judged by
        /// <paramref name="rules"/> and priced by <paramref name="costs"/> in the region of <paramref name="factors"/> (the
        /// current ones when null).
        /// <list type="bullet">
        /// <item>Trams: the form under the pointer (#1262, <see cref="TramStops.Layout(CrossSection, TrafficSide, TrafficSide, float, out TramStopLayout)"/>):
        /// at the kerb, a cape, an island beside the track or a platform between the tracks; refused in a street without track.</item>
        /// <item>Buses (C7): in the lane under the pointer (the kerb lane when the pointer is on the pavement), only a lane buses
        /// drive in, and only the kerb lane on its side (any lane between it and the kerb is parking, a cycle lane or a
        /// buffer) or a lane beside a median it boards from; the left kerb of a one-way street too.</item>
        /// <item>Both: the stretch kept off the junctions; the waiting room's width against the kind's (A15; C10: a median used
        /// from both sides at least <see cref="StreetStopRules.MedianMinWidth"/>), the street's grade, and the length against
        /// the longest vehicle (a warning: its last doors stay shut).</item>
        /// </list>
        /// </summary>
        public static StreetStopPlan Check(StreetStopSite site, in StreetStopRequest request, PlatformRules rules = null, StreetStopCosts costs = null,
            PriceFactors factors = null)
        {
            rules ??= PlatformRules.Current;
            costs ??= StreetStopCosts.Current;
            factors ??= PriceFactors.Current;
            var plan = new StreetStopPlan
            {
                Serves = (request.Serves & StreetStopServes.Trams) != 0 ? StreetStopServes.Trams : StreetStopServes.Buses,
            };

            float lo = Math.Min(request.From, request.To), hi = Math.Max(request.From, request.To);
            plan.From = lo;
            plan.To = hi;
            if (site?.Section == null || site.Section.Lanes.Count == 0)
            {
                plan.Refuse(NoRoad);
                return plan;
            }

            CrossSection section = site.Section;
            bool placed = plan.Serves == StreetStopServes.Trams ? plan.PlaceTram(site, request.Across) : plan.PlaceBus(site, request, rules);
            if (!placed) return plan;
            // #1558: buses call at a tram island or cape too, in the track lane.
            if (plan.Serves == StreetStopServes.Trams && StreetStopBuses.Both(request.Serves) && !plan.AddBuses(site)) return plan;

            // Kept off the junctions: the stretch clipped to the street between them.
            float start = Math.Max(0f, site.StartClear), end = Math.Max(start, site.Length - Math.Max(0f, site.EndClear));
            // #1403: and its stop lines (C7); its ramps may lie in that distance, not in the junction (C9).
            float trimStart = start, trimEnd = end;
            KeepOffStopLines(site, rules, ref start, ref end);
            plan.From = Clamp(lo, start, end);
            plan.To = Clamp(hi, start, end);
            if (end - start < MinMetres)
            {
                plan.Refuse(NoRoom);
                return plan;
            }

            plan.Raise(site, request, rules, trimStart, trimEnd); // #1403: raised boarding, its ramps, the stop signal (C1, C9)
            if (plan.Length < MinMetres) plan.Refuse(TooShort);
            plan.VehicleMetres = request.LongestVehicle > 0f ? request.LongestVehicle
                : (plan.Serves & StreetStopServes.Trams) != 0 ? DefaultTramMetres : DefaultBusMetres;
            if (plan.Length < plan.VehicleMetres - 1e-3f)
            {
                plan.Judgements.Add(new Judgement(LimitVerdict.Warn, ShorterThanVehicle, plan.Length, plan.VehicleMetres));
            }

            plan.Berths = rules.StreetStops.Berths(plan.Length, plan.VehicleMetres);
            plan.Runs = RunsOf(section, plan.Strip, site.Road, site.Tram);

            // The waiting room (A15, C10).
            plan.Judgements.Add(WidthLimit(plan.Layout, plan.Kind, request.OtherSideUsed || plan.BothSides, rules)
                .Judge(plan.PlatformWidth, NarrowerThanPreferred, plan.Layout == StreetStopLayout.Median && (request.OtherSideUsed || plan.BothSides) ? MedianTooNarrow : TooNarrow));
            if (site.Grade > 0f)
            {
                plan.Judgements.Add(rules.Kind(plan.Kind).GradeLimit(onStreet: true).Judge(site.Grade, SteeperThanPreferred, TooSteep));
            }

            plan.AddMarkings(section);
            plan.Price(request.Shelter, costs, factors);
            plan.FitValidators(request.Validators, costs, factors); // #1557
            return plan;
        }

        /// <summary>
        /// The width a stop's waiting room must have (A15, C10): the kind's side platform at the kerb, on a cape or an island
        /// (one face); on a median the side minimum, or <see cref="StreetStopRules.MedianMinWidth"/> when it is used from
        /// <paramref name="bothSides"/> (tram and bus medians only, not rail islands), the kind's island width preferred.
        /// </summary>
        public static Limit WidthLimit(StreetStopLayout layout, PlatformKind kind, bool bothSides, PlatformRules rules = null)
        {
            rules ??= PlatformRules.Current;
            PlatformKindRules k = rules.Kind(kind);
            if (layout == StreetStopLayout.Median && bothSides)
            {
                return Limit.AtLeast(Math.Max(k.IslandPreferredWidth, rules.StreetStops.MedianMinWidth), rules.StreetStops.MedianMinWidth);
            }

            return Limit.AtLeast(k.SidePreferredWidth, k.SideMinWidth);
        }

        /// <summary>A tram central platform serves both tracks: its median is used from both sides.</summary>
        bool BothSides => Tram != null && Tram.Form == TramStopForm.CentralPlatform;

        /// <summary>Refuses the plan for <paramref name="reason"/>: what the game adds to the plan's own checks (another stop in the way).</summary>
        public void Refuse(string reason) => Judgements.Add(new Judgement(LimitVerdict.Refuse, reason, 0f, 0f));

        static float Clamp(float x, float a, float b) => x < a ? a : x > b ? b : x;

        bool PlaceTram(StreetStopSite site, float across)
        {
            if (!site.Section.Has(LaneType.LightRail) || !TramStops.Layout(site.Section, site.Road, site.Tram, across, out TramStopLayout layout))
            {
                Refuse(NoTramTrack);
                return false;
            }

            Tram = layout;
            Layout = StreetStopLayouts.Of(layout.Form);
            Strip = layout.Track;
            Across = layout.Offset;
            float middle = site.Section.LaneOffset(Strip);
            if (Layout == StreetStopLayout.Kerbside)
            {
                Side = layout.Offset >= middle ? 1 : -1;
                PlatformWidth = PavementBeyond(site.Section, Side > 0 ? LastCarriageway(site.Section) : FirstCarriageway(site.Section), Side, out bool any);
                if (!any)
                {
                    Refuse(NoPavement);
                    return false;
                }
            }
            else
            {
                Side = (layout.Near + layout.Far) * 0.5f >= middle ? 1 : -1;
                PlatformWidth = Math.Abs(layout.Far - layout.Near);
            }

            return true;
        }

        bool PlaceBus(StreetStopSite site, in StreetStopRequest request, PlatformRules rules)
        {
            CrossSection section = site.Section;
            int at = StripAt(section, request.Across);
            int first = FirstCarriageway(section), last = LastCarriageway(section);
            if (first < 0)
            {
                Refuse(NotABusLane);
                return false;
            }

            // On the pavement or verge: the kerb lane on that side.
            if (at < first || at > last)
            {
                int side = at > last ? 1 : -1;
                at = KerbLane(section, side);
                if (at < 0)
                {
                    Refuse(NotABusLane);
                    return false;
                }
            }

            if (!CarriesBuses(section, at))
            {
                Strip = at;
                Refuse(NotABusLane);
                return false;
            }

            Strip = at;
            float middle = section.LaneOffset(at);
            int towards = request.Across >= middle ? 1 : -1;
            // Beside a boarding platform (C7): a median next to the lane, on the pointer's side first.
            foreach (int s in new[] { towards, -towards })
            {
                int next = at + s;
                if (next < 0 || next >= section.Lanes.Count || section.Lanes[next].Type != LaneType.Median) continue;
                // Only when the pointer is towards it, or the lane is not a kerb lane at all.
                if (s != towards && KerbSideOf(section, at) != 0) break;
                Layout = StreetStopLayout.Median;
                Side = s;
                Across = section.LaneOffset(next);
                PlatformWidth = section.Lanes[next].Width;
                return true;
            }

            int kerb = KerbSideOf(section, at);
            if (kerb == 0)
            {
                Refuse(NotAtKerb);
                return false;
            }

            Layout = StreetStopLayout.Kerbside;
            Side = kerb;
            PlatformWidth = PavementBeyond(section, kerb > 0 ? last : first, kerb, out bool any);
            Across = kerb > 0 ? section.LaneEdges(last).y : section.LaneEdges(first).x;
            if (!any)
            {
                Refuse(NoPavement);
                return false;
            }

            return true;
        }

        /// <summary>The strip under an offset from the centre line (the outermost beyond the edges).</summary>
        public static int StripAt(CrossSection section, float across)
        {
            int n = section.Lanes.Count;
            for (int i = 0; i < n; i++)
            {
                if (across <= section.LaneEdges(i).y) return i;
            }

            return n - 1;
        }

        /// <summary>Whether buses drive in a strip: a general or bus lane they may use.</summary>
        public static bool CarriesBuses(CrossSection section, int strip) =>
            strip >= 0 && strip < section.Lanes.Count && (section.Lanes[strip].Type == LaneType.Driving || section.Lanes[strip].Type == LaneType.Bus) &&
            (section.LaneVehiclesOf(strip) & LaneVehicles.Bus) != 0;

        /// <summary>
        /// Which kerb a bus lane is the kerb lane of (C7): +1 right, −1 left, 0 none. Between it and the kerb only parking, a
        /// cycle lane, a buffer or planting: no lane that traffic or trams drive in.
        /// </summary>
        public static int KerbSideOf(CrossSection section, int strip)
        {
            if (!CarriesBuses(section, strip)) return 0;
            int n = section.Lanes.Count;
            foreach (int side in new[] { 1, -1 })
            {
                bool clear = true;
                bool kerb = false;
                for (int i = strip + side; i >= 0 && i < n; i += side)
                {
                    LaneType t = section.Lanes[i].Type;
                    if (t.IsWalkable())
                    {
                        kerb = true;
                        break;
                    }

                    if (t == LaneType.Driving || t == LaneType.Bus || t == LaneType.SharedLeftTurn || t == LaneType.LightRail || t == LaneType.Rail ||
                        t == LaneType.Median || t == LaneType.Construction)
                    {
                        clear = false;
                        break;
                    }
                }

                if (clear && kerb) return side;
            }

            return 0;
        }

        /// <summary>The kerb lane buses drive in on one side (+1 right, −1 left), −1 when none.</summary>
        public static int KerbLane(CrossSection section, int side)
        {
            int n = section.Lanes.Count;
            for (int k = 0; k < n; k++)
            {
                int i = side > 0 ? n - 1 - k : k;
                if (CarriesBuses(section, i)) return KerbSideOf(section, i) == side ? i : -1;
                LaneType t = section.Lanes[i].Type;
                if (t == LaneType.LightRail || t == LaneType.SharedLeftTurn || t == LaneType.Median) return -1;
            }

            return -1;
        }

        /// <summary>Which way a strip's vehicles run along the street: +1 from start to end, −1 back, 0 both (trams keep to their own side, as the lane network runs them).</summary>
        public static int RunsOf(CrossSection section, int strip, TrafficSide road, TrafficSide tram)
        {
            if (strip < 0 || strip >= section.Lanes.Count) return 0;
            LaneSpec lane = section.Lanes[strip];
            LaneDirection way = lane.Direction;
            if (way == LaneDirection.Both) return 0;
            if (lane.Type == LaneType.LightRail && tram != road) way = way == LaneDirection.Forward ? LaneDirection.Backward : LaneDirection.Forward;
            return way == LaneDirection.Forward ? 1 : -1;
        }

        static int FirstCarriageway(CrossSection section)
        {
            for (int i = 0; i < section.Lanes.Count; i++)
            {
                if (IsCarriageway(section.Lanes[i].Type)) return i;
            }

            return -1;
        }

        static int LastCarriageway(CrossSection section)
        {
            for (int i = section.Lanes.Count - 1; i >= 0; i--)
            {
                if (IsCarriageway(section.Lanes[i].Type)) return i;
            }

            return -1;
        }

        static bool IsCarriageway(LaneType t) =>
            t == LaneType.Driving || t == LaneType.Bus || t == LaneType.Biking || t == LaneType.Parking || t == LaneType.SharedLeftTurn ||
            t == LaneType.LightRail || t == LaneType.Construction;

        /// <summary>The pavement beyond the carriageway's outer strip <paramref name="edge"/> on a side: the first walkway's width (0 and false for none).</summary>
        static float PavementBeyond(CrossSection section, int edge, int side, out bool any)
        {
            any = false;
            for (int i = edge + side; i >= 0 && i < section.Lanes.Count; i += side)
            {
                if (!section.Lanes[i].Type.IsWalkable()) continue;
                any = true;
                return section.Lanes[i].Width;
            }

            return 0f;
        }

        // ---- markings and price -------------------------------------------------------------------------------

        /// <summary>
        /// A bus stop's road markings (#1401): its box on the lane, a bar across it at each end and a dashed line along its
        /// traffic side, the length of the stop. Trams stop where their track is; their stops have none (the kerbside
        /// stop's road signal is T3's part).
        /// </summary>
        void AddMarkings(CrossSection section)
        {
            Markings.Clear();
            if (Serves != StreetStopServes.Buses || Strip < 0 || Strip >= section.Lanes.Count) return;
            Markings.AddRange(MarkingsOf(section, Strip, Side, From, To));
        }

        /// <summary>A bus stop's markings from its record alone, for what is drawn of a built one (#1550).</summary>
        public static StreetStopMarking[] MarkingsOf(CrossSection section, int strip, int side, float from, float to)
        {
            Unity.Mathematics.float2 edges = section.LaneEdges(strip);
            float near = side > 0 ? edges.y : edges.x, far = side > 0 ? edges.x : edges.y;
            return new[]
            {
                new StreetStopMarking(from, from, near, far, false),
                new StreetStopMarking(to, to, near, far, false),
                new StreetStopMarking(from, to, far, far, true),
            };
        }

        /// <summary>The metres of paint the markings take, for their price.</summary>
        public float MarkingMetres
        {
            get
            {
                double metres = 0;
                foreach (StreetStopMarking m in Markings) metres += m.IsBar ? Math.Abs(m.AcrossTo - m.Across) : Math.Abs(m.To - m.From);
                return (float)metres;
            }
        }

        void Price(bool shelter, StreetStopCosts costs, PriceFactors factors)
        {
            Costs.Clear();
            void Add(string key, PartMeasure m)
            {
                if (!costs.Has(key)) return;
                long cents = costs.Part(key).PriceCents(m, factors);
                if (cents > 0) Costs.Add((key, cents));
            }

            Add(shelter ? StreetStopKeys.Shelter : StreetStopKeys.Pole, PartMeasure.One);
            if (Markings.Count > 0) Add(StreetStopKeys.Markings, new PartMeasure(MarkingMetres));
            if (Layout != StreetStopLayout.Kerbside)
            {
                // A platform in the carriageway (a cape, an island, a median's): its edge and deck.
                Add(StreetStopKeys.TramPlatform, new PartMeasure(Length, Length * PlatformWidth));
                if (Layout == StreetStopLayout.Island) Add(StreetStopKeys.IslandExtra, new PartMeasure(Length));
            }

            PriceRaised(costs, factors); // #1403
        }
    }
}
