using System;
using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Air;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Sky;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Terrain.Layers;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Simulation.Utilities;
using Unity.Entities;
using Unity.Mathematics;
using Rect2 = OpenSquare.Core.Zoning.Rect2;

namespace OpenSquare.Simulation.Transport
{
    /// <summary>
    /// The seaplane bases on the map's own water, in its airspace and beside its airports (issues
    /// #1437, #1438 and #1439): the depth at low water and now, the waves and the current from
    /// the weather, the tide and the rivers; the airport a base lies in; the bases as sites of the
    /// airspace checks and as sources of the noise contours; and parts added by hand. The rules
    /// are Core's (<see cref="SeaplaneWater"/>, <see cref="SeaplaneAirspace"/>, <see cref="SeaplaneParts"/>).
    /// </summary>
    public sealed partial class SeaplaneSystem
    {
        // ---------------------------------------------------------------- the water's level

        /// <summary>Metres from a river's edge within which its current is the base's.</summary>
        const float RiverReachM = 50f;

        static float DepthOver(float x, float z, float tidalChange, float lakeChange)
        {
            if (!MapSession.HasMap) return 0f;
            TerrainMap map = MapSession.Current;
            var at = new float2(x, z);
            float surface = map.WaterSurfaceAt(at);
            if (float.IsNaN(surface)) return 0f;
            surface += map.Definition.IsTidal(surface) ? tidalChange : lakeChange;
            return math.max(0f, surface - map.HeightAt(at));
        }

        /// <summary>The water's depth at low water: the lowest tide, or a lake or river in a dry season (<see cref="SeaplaneRules.LakeFallM"/>).</summary>
        public static float LowDepthAt(float x, float z) => MapSession.HasMap ? DepthOver(x, z, -MapSession.Current.Definition.Tide.MaxRise, -SeaplaneRules.Current.LakeFallM) : 0f;

        /// <summary>The water's depth at a moment, with its tide (a reservoir's level is already the map's).</summary>
        public static Func<float, float, float> DepthNow(long calendarMs)
        {
            float tide = MapSession.HasMap ? MapSession.Current.Definition.Tide.Offset(calendarMs / 3_600_000.0) : 0f;
            return (x, z) => DepthOver(x, z, tide, 0f);
        }

        static bool OnMap(float x, float z) => MapSession.Current.Definition.Contains(new float2(x, z));

        /// <summary>Where the base's water is looked at: the middle of its longest waterlane.</summary>
        static bool WaterPoint(SeaplaneBase b, out float x, out float z)
        {
            AirportPart lane = SeaplaneAirspace.LongestLane(b);
            AirportRunway rw = lane == null ? default : SeaplaneAirspace.RunwayOf(lane);
            x = rw.CentreX;
            z = rw.CentreZ;
            return lane != null && MapSession.HasMap;
        }

        /// <summary>The river's current at a point, knots: at its flow now, or its yearly mean; 0 beside no river.</summary>
        static double RiverKt(float x, float z, bool now)
        {
            RiverFlow flow = RiverFlowSession.Current;
            int reach = flow?.ReachAt(x, z, RiverReachM) ?? -1;
            if (reach < 0) return 0;
            RiverReach r = flow.Reach(reach);
            return SeaplaneWater.RiverCurrentKt(now ? r.FlowM3s : r.YearlyMeanM3s, r.Width, DepthAt(x, z));
        }

        /// <summary>The base's water over the year, from the map's climate, tide and rivers.</summary>
        public static SeaplaneClimate ClimateAt(SeaplaneBase b)
        {
            if (!WaterPoint(b, out float x, out float z)) return default;
            TerrainMap map = MapSession.Current;
            double mean = 0, worst = 0;
            Climate climate = WeatherReport.Climate;
            if (climate != null)
            {
                float lastFrom = float.NaN;
                double fetch = 0, depth = 0;
                for (int m = 0; m < 12; m++)
                {
                    if (climate.WindFrom[m] != lastFrom)
                    {
                        lastFrom = climate.WindFrom[m];
                        fetch = SeaplaneWater.Fetch(x, z, lastFrom, DepthAt, OnMap, SeaplaneRules.Current.OpenFetchM, out depth);
                    }

                    double wave = SeaplaneWater.WaveHeight(climate.WindSpeed[m], fetch, depth);
                    mean += wave / 12;
                    worst = Math.Max(worst, wave);
                }
            }

            double current = RiverKt(x, z, false);
            if (map.Definition.IsTidal(map.WaterSurfaceAt(new float2(x, z)))) current = Math.Max(current, SeaplaneWater.PeakTideCurrentKt(map.Definition.Tide.TypicalSpringRange * 0.5, DepthAt(x, z)));
            return new SeaplaneClimate(mean, worst, current);
        }

        /// <summary>The waves and the current at a base in a weather and at a moment.</summary>
        public static SeaplaneSea SeaAt(SeaplaneBase b, in WeatherState weather, long calendarMs)
        {
            if (!WaterPoint(b, out float x, out float z)) return default;
            TerrainMap map = MapSession.Current;
            double wave = SeaplaneWater.WaveAt(x, z, weather.WindSpeed, weather.WindFrom, DepthAt, OnMap);
            double current = RiverKt(x, z, true);
            if (map.Definition.IsTidal(map.WaterSurfaceAt(new float2(x, z))))
            {
                double hours = calendarMs / 3_600_000.0;
                double rise = map.Definition.Tide.Offset(hours + 0.5) - map.Definition.Tide.Offset(hours - 0.5);
                current = Math.Max(current, SeaplaneWater.TideCurrentKt(rise, DepthAt(x, z)));
            }

            return new SeaplaneSea(wave, current);
        }

        /// <summary>What stops each line's craft at each base this hour: each base's water is worked out once.</summary>
        Func<SeaplaneBase, SeaplaneServiceType, SeaplaneShut> HourAt(long calendarMs, long today)
        {
            WeatherState weather = SystemAPI.TryGetSingleton(out WeatherNow now) && now.State.Visibility > 0f ? now.State : default;
            AtcWeather sky = weather.Visibility > 0f ? AtcWeather.From(weather) : AtcWeather.Fine;
            Func<float, float, float> depth = DepthNow(calendarMs);
            var seas = new Dictionary<int, (SeaplaneSea sea, bool flyable)>();
            return (b, type) =>
            {
                if (!seas.TryGetValue(b.Id, out (SeaplaneSea sea, bool flyable) at))
                {
                    seas[b.Id] = at = (SeaAt(b, weather, calendarMs), SeaplaneAirspace.Flyable(SeaplaneAirspace.Control(b, today), sky));
                }

                return SeaplaneWater.Now(b, NeedsOf(type), today, depth, at.sea, at.flyable);
            };
        }

        /// <summary>What stops a base's design seaplane there now, with the waves and current, its air traffic control and whether it is built (<paramref name="open"/>), for the base's card. A base for no seaplane in particular is asked the rules' own limits.</summary>
        public static SeaplaneShut WaterNow(EntityManager em, SeaplaneBase b, out SeaplaneSea sea, out AtcStatus control, out bool open)
        {
            long today = Today(em, out long ms);
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<WeatherNow>());
            WeatherState weather = q.TryGetSingleton(out WeatherNow now) && now.State.Visibility > 0f ? now.State : default;
            sea = SeaAt(b, weather, Math.Max(0, ms));
            control = SeaplaneAirspace.Control(b, today);
            bool flyable = weather.Visibility <= 0f || SeaplaneAirspace.Flyable(control, AtcWeather.From(weather));
            SeaplaneNeeds needs = NeedsOfAsset(b.DesignAircraft);
            if (!needs.IsWaterAircraft) needs = new SeaplaneNeeds(1, 0, 0, true);
            // What refuses it over any depth is not the water: no lane or berth for it is finished.
            open = b.IsOpenOn(today) && SeaplaneReview.Refusal(b, needs, today, (x, z) => 1_000f) == null;
            return SeaplaneWater.Now(b, needs, today, DepthNow(Math.Max(0, ms)), sea, flyable);
        }

        // ---------------------------------------------------------------- airports and airspace

        /// <summary>The airport a base lies in (one of its parts within the airport's boundary), or null.</summary>
        public static Airport AirportOf(World world, SeaplaneBase b)
        {
            AirportBook airports = AirportSystem.Of(world)?.Book;
            if (airports == null) return null;
            foreach (AirportPart p in b.Plan.Parts)
            {
                // The shore side only: a waterlane or a channel may run past an airport it has nothing to do with.
                if (p.Kind == AirportPartKind.Waterlane || p.Kind == AirportPartKind.TaxiChannel) continue;
                if (airports.FindAt(p.At.x, p.At.z) is Airport a) return a;
            }

            return null;
        }

        /// <summary>A base as the lines see it on a day: with the passengers of the airport it lies in and its air traffic control's cap.</summary>
        public static SeaplaneStop StopOf(World world, SeaplaneBase b, long today)
        {
            Airport airport = AirportOf(world, b);
            if (airport != null && !airport.IsOpenOn(today)) airport = null;   // still being built: no flights to change to
            int passengers = airport == null ? 0 : airport.Capacity.PassengersPerDay;
            if (airport != null && passengers <= 0) passengers = HeliShuttleSystem.DefaultAirportPassengersPerDay;
            return new SeaplaneStop(b, passengers, SeaplaneAirspace.Control(b, today).TierCap);
        }

        /// <summary>The way a line flies between two bases now, round the restricted areas.</summary>
        public static HeliRoute RouteOf(World world, in HeliPad a, in HeliPad b) => SeaplaneAirspace.Route(a, b, AirportSystem.Of(world)?.Restricted.All);

        /// <summary>Adds every base to the sites of the airspace checks and the overlay, but those lying in <paramref name="except"/> (an airport is not checked against its own base).</summary>
        public static void AddAirspaceSites(World world, List<AtcAirspace.Site> into, Airport except = null)
        {
            SeaplaneSystem system = Of(world);
            if (system == null) return;
            foreach (SeaplaneBase b in system.Book.Bases)
            {
                if (except != null && AirportOf(world, b) == except) continue;
                if (SeaplaneAirspace.SiteOf(b, out AtcAirspace.Site site)) into.Add(site);
            }
        }

        /// <summary>
        /// The airspace checks of a base (<see cref="AtcAirspace.Check"/>): against the airports, but the one it
        /// lies in, the restricted areas, and the other bases, where crossing finals only warn (both fly by sight).
        /// </summary>
        static void CheckAirspace(EntityManager em, SeaplaneBase b, List<AirportFinding> found)
        {
            if (!SeaplaneAirspace.SiteOf(b, out AtcAirspace.Site site)) return;
            AirportSystem airports = AirportSystem.Of(em.World);
            var others = new List<AtcAirspace.Site>();
            Airport own = AirportOf(em.World, b);
            if (airports != null)
            {
                foreach (Airport a in airports.Book.All)
                {
                    if (a != own) others.Add(new AtcAirspace.Site(a.Number, a.Runway));
                }
            }

            AtcAirspace.Check(site, others, airports?.Restricted, found);
            others.Clear();
            AddAirspaceSites(em.World, others);
            others.RemoveAll(o => o.Id == site.Id);
            var bases = new List<AirportFinding>();
            AtcAirspace.Check(site, others, null, bases);
            foreach (AirportFinding f in bases) found.Add(new AirportFinding(FindingLevel.Warn, f.Message, f.PartId, f.Args));
        }

        /// <summary>Every check of a base on the map as it is: its parts at low water, the shipping channels, its waves and current, and the airspace.</summary>
        public static List<AirportFinding> Findings(EntityManager em, SeaplaneBase b)
        {
            List<AirportFinding> found = SeaplaneReview.CheckAll(b, DepthAt, LowDepthAt, Channels(), ClimateAt(b), NeedsOfAsset(b.DesignAircraft));
            CheckAirspace(em, b, found);
            return found;
        }

        /// <summary>Why a line of a type may not open between two bases on the map as it is (untranslated), or null: beyond <see cref="SeaplaneLineSet.Refusal"/>, the year's waves and current against the type's limits, and the way through the airspace.</summary>
        public static string LineRefusal(EntityManager em, SeaplaneBase from, SeaplaneBase to, SeaplaneServiceType type, long today)
        {
            if (Of(em.World)?.Lines.TakenRefusal(type.Id, from.Id, to.Id) is string taken) return taken;
            SeaplaneNeeds needs = NeedsOf(type);
            SeaplaneStop a = StopOf(em.World, from, today), b = StopOf(em.World, to, today);
            string why = SeaplaneLineSet.Refusal(a, b, type, needs, today, DepthAt);
            if (why != null) return why;
            foreach (SeaplaneBase s in new[] { from, to })
            {
                var found = new List<AirportFinding>();
                SeaplaneWater.Check(ClimateAt(s), needs, found);
                if (AirportReview.Refuses(found, out string rough)) return rough;
            }

            HeliRoute route = RouteOf(em.World, a.Pad, b.Pad);
            return route.Ok ? null : route.Refusal;
        }

        // ---------------------------------------------------------------- noise

        string m_NoiseStamp = string.Empty;
        uint m_NoiseRevision = uint.MaxValue, m_NoiseLines = uint.MaxValue;

        /// <summary>Whether a base or a line was built, changed or taken away since the contours last followed them.</summary>
        bool NoiseMoved => Book.Revision != m_NoiseRevision || Lines.Version != m_NoiseLines;

        /// <summary>
        /// Has the contours built again when the bases changed or what they hear of the lines did
        /// (<see cref="SeaplaneLineSet.NoiseStamp"/>), so they are always what a loaded game builds.
        /// </summary>
        void FollowNoise()
        {
            string now = Lines.NoiseStamp(Book.Bases, TypeOf);
            bool same = now == m_NoiseStamp && (Book.Revision == m_NoiseRevision || now.Length == 0);
            m_NoiseStamp = now;
            m_NoiseRevision = Book.Revision;
            m_NoiseLines = Lines.Version;
            if (same) return;
            AirportNoiseSession.MarkDirty();
            Traffic.NoiseSession.Stale = true;
        }

        /// <summary>Adds the seaplanes of every base to the airport noise contours (issue #1438), as their lines flew on their last day.</summary>
        public static void AddNoiseSources(World world, List<AirportNoiseSource> into)
        {
            SeaplaneSystem system = Of(world);
            if (system == null) return;
            foreach (SeaplaneBase b in system.Book.Bases)
            {
                foreach (KeyValuePair<string, double[]> t in system.Lines.HourlyAt(b.Id, TypeOf, id => system.Book.Find(id)?.NightOps ?? false, stepped: true))
                {
                    SeaplaneServiceType type = TypeOf(t.Key);
                    AssetDefinition craft = string.IsNullOrEmpty(type?.VehicleAsset) ? null : AssetCatalog.Current?.Find(type.VehicleAsset)?.Definition;
                    AirportNoiseSource source = SeaplaneAirspace.NoiseOf(b, type, t.Value, craft?.WidthMetres ?? 0, craft?.DepthMetres ?? 0);
                    if (source != null) into.Add(source);
                }
            }
        }

        static SeaplaneServiceType TypeOf(string id) => TransportContent.Current.SeaplaneServices.Find(id);

        // ---------------------------------------------------------------- parts by hand (issue #1437)

        /// <summary>The calendar day, or <see cref="long.MinValue"/> before the clock runs; and the moment, or -1.</summary>
        static long Today(EntityManager em, out long calendarMs)
        {
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<SimClock>());
            bool any = q.TryGetSingleton(out SimClock clock);
            calendarMs = any ? clock.CalendarMs : -1;
            return any ? clock.DayNumber : long.MinValue;
        }

        /// <summary>Why a building of a base may not stand on its ground (untranslated), or null: protected land, a road, a building, a utility, a heliport or something of an airport is there. The parts on the water take none.</summary>
        static string ShoreRefusal(EntityManager em, AirportPart part, bool editor)
        {
            if (SeaplanePartCatalog.IsWaterPart(part.Kind) || part.Points.Count == 0) return null;
            if (ProtectedAreas.BuildingRefusal(MapSession.Current, new float2(part.At.x, part.At.z), ProtectedBuilding.Transport, editor) is string kept) return kept;
            Rect2 footprint = AirportEditor.FootprintOf(part);
            if (AirportEditor.OverlapsSurfaceRoad(em, footprint)) return Translations.Mark("A road or railway runs through it.");
            if (TransportEditor.OverlapsBuilding(em, footprint)) return Translations.Mark("Buildings are in the way.");
            if (TransportEditor.OverlapsUtility(em, footprint) || HeliportEditor.OverlapsPart(em, footprint)) return Translations.Mark("Something else stands here.");
            if (Freight.FreightZones.BuildingRefusal(em, footprint) is string goods) return goods; // #1363
            foreach (Airport a in AirportEditor.Book(em).All)
            {
                if (a.WholeLayout is AirportLayout layout && SeaplaneParts.OnField(AirportEditor.PlanOf(layout), part)) return Translations.Mark("Something else stands here.");
            }

            return null;
        }

        /// <summary>The ground a base's parts on the shore stand on.</summary>
        public static IEnumerable<Rect2> GroundsOf(IEnumerable<AirportPart> parts)
        {
            foreach (AirportPart p in parts)
            {
                if (!SeaplanePartCatalog.IsWaterPart(p.Kind) && p.Points.Count > 0) yield return AirportEditor.FootprintOf(p);
            }
        }

        /// <summary>What felling the wood under some parts costs the city, cents (#1823).</summary>
        public static long WoodCents(params AirportPart[] parts) => Zoning.WoodlandWorks.FeeCents(Zoning.WoodlandWorks.OfRects(GroundsOf(parts)));

        /// <summary>Whether a footprint is on a shore building of a seaplane base.</summary>
        internal static bool OverlapsShore(EntityManager em, in Rect2 footprint)
        {
            SeaplaneSystem system = Of(em.World);
            if (system == null) return false;
            foreach (SeaplaneBase b in system.Book.Bases)
            {
                foreach (AirportPart p in b.Plan.Parts)
                {
                    if (!SeaplanePartCatalog.IsWaterPart(p.Kind) && p.Points.Count > 0 && Rect2.Overlap(footprint, AirportEditor.FootprintOf(p))) return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Why a part may not be built there (untranslated), or null; <paramref name="owner"/> is the base it
        /// joins: <paramref name="number"/>'s, or the one near it (0), or, for a waterlane near none, a new
        /// one for <paramref name="design"/>. <paramref name="finding"/> is the check that refused, with its numbers.
        /// </summary>
        public static string CheckPart(EntityManager em, AirportPart part, int number, string design, bool editor, out SeaplaneBase owner, out AirportFinding finding)
        {
            owner = null;
            finding = default;
            SeaplaneSystem system = Of(em.World);
            if (system == null || !MapSession.HasMap) return Translations.Mark("No city is open.");
            if (Core.Rules.FeatureGate.Refusal(em, Core.Rules.Features.Airport, editor) is string locked) return locked;
            if (SeaplaneParts.Problem(part) != null) return Translations.Mark("There is no such part.");
            foreach ((float x, float z) in part.Points)
            {
                if (!OnMap(x, z)) return Translations.Mark("Outside the map.");
            }

            owner = number > 0 ? system.Book.Find(number) : SeaplaneParts.BaseFor(system.Book, part.Points);
            if (owner == null && number > 0) return Translations.Mark("There is no seaplane base there.");
            if (owner == null)
            {
                // TRANSLATORS: Refusal of the seaplane base tools: a berth, a ramp or another part was drawn far from any base.
                if (part.Kind != AirportPartKind.Waterlane) return Translations.Mark("Draw a waterlane first: this part is near no seaplane base.");
                if (system.Book.FullRefusal is string full) return full;
                owner = new SeaplaneBase { DesignAircraft = design ?? string.Empty, NightOps = SeaplaneRules.Current.NightOps };
            }

            if (ShoreRefusal(em, part, editor) is string taken) return taken;
            return SeaplaneParts.Refusal(owner, part, b => Findings(em, b), out finding);
        }

        /// <summary>Builds a part, opening it when its works end; its base, or null and why not (untranslated).</summary>
        public static SeaplaneBase AddPart(EntityManager em, AirportPart part, int number, string design, bool editor, out int partId, out string reason, out long costCents)
        {
            partId = 0;
            costCents = 0;
            reason = CheckPart(em, part, number, design, editor, out SeaplaneBase b, out AirportFinding finding);
            if (reason != null)
            {
                if (finding.Message != null) reason = finding.English;
                return null;
            }

            SeaplaneSystem system = Of(em.World);
            if (b.Id == 0)
            {
                b = system.Book.Add(b, out reason);
                if (b == null) return null;
            }

            long today = Today(em, out long ms);
            part.OpensDay = Core.Setup.ConstructionSpeeds.OpensDay(today, SeaplanePartCatalog.BuildDays(part), editor);
            costCents = editor ? 0 : SeaplanePartCatalog.PriceCents(part);
            part.CostCents = costCents;
            partId = b.Plan.Add(part).Id;
            if (ms >= 0) system.Book.Note(new SeaplaneBuild(SeaplaneBuildKind.Part, b.Id, partId, ms, costCents, part.At.x, part.At.z));
            system.Book.Touch();
            Zoning.WoodlandWorks.FellForCity(Zoning.WoodlandWorks.OfRects(GroundsOf(new[] { part })), editor); // #1823
            return b;
        }

        /// <summary>Takes a part of a base down; the base goes with its last part, and its lines with the base.</summary>
        public static bool RemovePart(World world, int number, int partId)
        {
            SeaplaneSystem system = Of(world);
            SeaplaneBase b = system?.Book.Find(number);
            if (b == null || !b.Plan.Remove(partId)) return false;
            if (b.Plan.Parts.Count == 0) RemoveBase(world, number);
            else system.Book.Touch();
            return true;
        }

        /// <summary>Takes a base down with the lines that touch it.</summary>
        public static bool RemoveBase(World world, int number)
        {
            SeaplaneSystem system = Of(world);
            if (system == null || !system.Book.Remove(number)) return false;
            system.Lines.RemoveBase(number);
            return true;
        }

        /// <summary>Notes a base or a line built now, for undo, with where it stands (a line's two bases).</summary>
        public static void NoteBuilt(EntityManager em, SeaplaneBuildKind kind, int number, long paidCents, (float x, float z) at, (float x, float z) to = default)
        {
            Today(em, out long ms);
            if (ms >= 0) Of(em.World)?.Book.Note(new SeaplaneBuild(kind, number, 0, ms, paidCents, at.x, at.z, to.x, to.z));
        }
    }
}
