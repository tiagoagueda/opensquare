using System;
using System.Collections.Generic;
using System.IO;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Disasters;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Notifications;
using OpenSquare.Core.People;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Utilities;
using OpenSquare.Simulation.Disasters;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Utilities
{
    /// <summary>
    /// River floods in the game in progress (issue #344, <see cref="RiverFloods"/>):
    /// stepped by the utility solve after the dams and before the waterworks
    /// (<see cref="Step"/>), so the rivers go over their banks after heavy
    /// rain, the flood walls and levees are checked against the water the
    /// same solve, and floods from upstream (<see cref="Trigger"/>, the
    /// <see cref="RiverFloodDisaster"/>) go into the rivers' next step
    /// (<see cref="AddExchanges"/>). Posts the warning, the flood, the gates
    /// closed and opened, and the end. Saved by <see cref="RiverFloodSaveSection"/>.
    /// Without river lines (invented maps) nothing floods. Main thread.
    /// </summary>
    public static class RiverFloodSession
    {
        static RiverFloods s_Floods;
        static TerrainMap s_Map;
        static long s_NowMs = long.MinValue;
        static readonly RiverFloodNews s_News = new RiverFloodNews();
        static long s_LookedHour = long.MinValue;

        /// <summary>The river floods on the open map; null without a map.</summary>
        public static RiverFloods Current
        {
            get
            {
                TerrainMap map = MapSession.Current;
                if (map == null) return null;
                if (s_Floods == null || s_Map != map)
                {
                    s_Floods = new RiverFloods();
                    s_Map = map;
                    s_News.Clear();
                    s_LookedHour = long.MinValue;
                }

                return s_Floods;
            }
        }

        /// <summary>A flood stands or is warned of now.</summary>
        public static bool Active => s_Floods != null && s_Floods.Active;

        /// <summary>A flood warning stands somewhere (or a river is over its banks).</summary>
        public static bool Warning
        {
            get
            {
                if (s_Floods == null) return false;
                foreach (RiverFloodReach r in s_Floods.Reaches)
                {
                    if (r.Stage != RiverFloodStage.Normal) return true;
                }

                return false;
            }
        }

        /// <summary>The map's own water surface at a point (rivers, lakes, the sea; not play-time water), NaN where dry.</summary>
        static float FixedSurfaceAt(TerrainMap map, float x, float z)
        {
            MapDefinition d = map.Definition;
            float2 g = (d.Clamp(new float2(x, z)) - d.Min) / d.CellSize;
            return map.FixedWaterSample(0, (int)math.round(g.x), (int)math.round(g.y));
        }

        /// <summary>Moves the floods on once the rivers have (from the utility solve, after the dams); posts the notices.</summary>
        public static void Step(EntityManager em, long nowMs)
        {
            s_NowMs = nowMs;
            RiverFloods floods = Current;
            TerrainMap map = MapSession.Current;
            if (floods == null || map == null) return;
            floods.Step(RiverFlowSession.Current, nowMs, map.PlayWater, (x, z) => FixedSurfaceAt(map, x, z), (i, j) => map.Sample(0, i, j),
                WaterworksSession.Current, RiverFlowSession.Ahead);
            Notify(em, nowMs, floods.TakeEvents());
        }

        /// <summary>The water of floods coming down from upstream, for the rivers' next step (from the utility solve's exchanges).</summary>
        public static void AddExchanges(List<RiverExchange> exchanges)
        {
            if (s_Floods == null || s_NowMs == long.MinValue) return;
            s_Floods.AddExchanges(exchanges, s_NowMs);
        }

        /// <summary>
        /// Sends a flood down a river from beyond the map: into the stretch
        /// nearest (x, z) within 1 km (NaN, or none near: where the most water
        /// comes onto the map), the flood of <paramref name="years"/> there,
        /// over <paramref name="hours"/>. Null without rivers.
        /// </summary>
        public static RiverFloodSurge Trigger(float x, float z, int years, double hours, long nowMs)
        {
            RiverFloods floods = Current;
            RiverFlow flow = RiverFlowSession.Current;
            if (floods == null || flow == null) return null;
            int reach = float.IsNaN(x) || float.IsNaN(z) ? -1 : flow.ReachAt(x, z, 1000f);
            RiverFloodSurge surge = floods.Trigger(flow, reach, years, hours, nowMs);
            if (s_NowMs == long.MinValue) s_NowMs = nowMs;
            Notify(default, nowMs, floods.TakeEvents());
            return surge;
        }

        /// <summary>Whether the gates of the flood walls and levees are closed on a flood warning.</summary>
        public static bool CloseGates
        {
            get => Current?.CloseGates ?? true;
            set
            {
                RiverFloods floods = Current;
                if (floods != null) floods.CloseGates = value;
            }
        }

        /// <summary>The river gauges' warning is the city's warning of a flood coming from upstream (<see cref="RiverFloodDisaster"/>): <see cref="DisasterScheduler.Warn"/>.</summary>
        static void WarnDisasters(long nowMs)
        {
            DisasterScheduler scheduler = OpenSquare.Simulation.Disasters.DisasterSession.Scheduler;
            if (scheduler == null) return;
            var coming = new List<Disaster>();
            foreach (Disaster d in scheduler.Active)
            {
                if (d.KindId == DisasterIds.RiverFlood && !d.Warned) coming.Add(d);
            }

            foreach (Disaster d in coming) scheduler.Warn(d, nowMs);
        }

        static int Hours(double hours) => (int)Math.Max(1, Math.Round(Math.Min(1_000, hours)));

        /// <summary>Where the city's buildings and roads stand, read once for all the stretches of a look.</summary>
        sealed class City
        {
            public float3[] Buildings, Roads;
        }

        static City CityOf(EntityManager em)
        {
            var city = new City();
            using (EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<UtilityConsumer>()))
            using (NativeArray<UtilityConsumer> buildings = query.ToComponentDataArray<UtilityConsumer>(Allocator.Temp))
            {
                city.Buildings = new float3[buildings.Length];
                for (int k = 0; k < buildings.Length; k++) city.Buildings[k] = buildings[k].Position;
            }

            using (EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<RoadSegment>()))
            using (NativeArray<RoadSegment> roads = query.ToComponentDataArray<RoadSegment>(Allocator.Temp))
            {
                city.Roads = new float3[roads.Length];
                for (int k = 0; k < roads.Length; k++) city.Roads[k] = roads[k].Curve.Position(0.5f);
            }

            return city;
        }

        /// <summary>What a stretch's flood reaches, or could: the measure of how loud it is told (<see cref="RiverFloodNews"/>).</summary>
        static FloodStake StakeOf(City city, int r)
        {
            RiverFlow flow = RiverFlowSession.Current;
            TerrainMap map = MapSession.Current;
            RiverFloodReach reach = Current?.Of(r);
            if (city == null || flow == null || map == null || reach == null || r >= flow.Count) return FloodStake.Buildings;   // not known: told as if somebody lived there

            // The box round this river's own water and its plain: most of the city lies outside it.
            PlayWater water = map.PlayWater;
            EvacuationZone plain = FloodPeopleSystem.PlainOf(map, flow.Reach(r), reach, 0);
            var bodies = new HashSet<int>();
            float2 min = float.MaxValue, max = float.MinValue;
            foreach (RiverFloodStation st in reach.Stations)
            {
                WaterBody body = st.BodyId != 0 ? water.Get(st.BodyId) : null;
                if (body == null) continue;
                bodies.Add(st.BodyId);
                var origin = new float2(water.OriginX, water.OriginZ);
                min = math.min(min, origin + new float2(body.MinI - 1, body.MinJ - 1) * water.CellSize);
                max = math.max(max, origin + new float2(body.MaxI + 1, body.MaxJ + 1) * water.CellSize);
            }

            if (plain != null)
            {
                foreach (EvacuationCircle c in plain.Circles)
                {
                    min = math.min(min, new float2(c.X, c.Z) - c.RadiusM);
                    max = math.max(max, new float2(c.X, c.Z) + c.RadiusM);
                }
            }

            bool Outside(float3 at) => at.x < min.x || at.x > max.x || at.z < min.y || at.z > max.y;

            var stake = FloodStake.None;
            foreach (float3 at in city.Buildings)
            {
                if (Outside(at)) continue;
                if (bodies.Count > 0)
                {
                    // This river's own water, not the rain in the street before the door.
                    int i = water.CellX(at.x), j = water.CellZ(at.z);
                    if (bodies.Contains(water.BodyAt(i, j)) && water.SurfaceAt(i, j) > at.y) return FloodStake.Reached;
                }

                if (stake == FloodStake.None && Within(plain, at)) stake = FloodStake.Buildings;
            }

            if (stake != FloodStake.None) return stake;
            foreach (float3 at in city.Roads)
            {
                if (!Outside(at) && Within(plain, at) && math.abs(at.y - map.HeightAt(at.xz)) < OnGroundM) return FloodStake.Roads;   // not a bridge over the river, or a tunnel under it
            }

            return FloodStake.None;
        }

        /// <summary>A road this close to the ground's height lies on it, metres.</summary>
        const float OnGroundM = 1.5f;

        static bool Within(EvacuationZone plain, float3 at)
        {
            if (plain == null) return false;
            foreach (EvacuationCircle c in plain.Circles)
            {
                if (c.Contains(at.x, at.z)) return true;
            }

            return false;
        }

        static void Notify(EntityManager em, long nowMs, List<RiverFloodEvent> events)
        {
            RiverFloods floods = Current;
            foreach (RiverFloodEvent e in events)
            {
                if (e.Kind == RiverFloodEventKind.Warning || e.Kind == RiverFloodEventKind.Flooding) WarnDisasters(nowMs);
            }

            // The water rises on after the first hour: looked at again every hour of a flood.
            long hour = GameCalendar.FloorDiv(nowMs, GameCalendar.MsPerHour);
            bool look = em != default && floods.Flooding > 0 && hour != s_LookedHour;
            if (look) s_LookedHour = hour;
            if (events.Count == 0 && !look) return;

            City city = null;
            var stakes = new Dictionary<int, FloodStake>();
            FloodStake Stake(int r)
            {
                if (city == null && em != default) city = CityOf(em);
                if (!stakes.TryGetValue(r, out FloodStake stake)) stakes[r] = stake = StakeOf(city, r);
                return stake;
            }

            bool warned = s_News.Warned >= FloodStake.Buildings;
            foreach ((RiverFloodEvent e, RiverFloodSay say) in s_News.Sort(events, floods.Reaches, look, Stake))
            {
                var where = new float3(e.X, 0f, e.Z);
                int hours = Hours(e.LeadHours);
                string height = Core.Setup.DisplayUnits.Height(e.RiseM);
                AlertKind alert = !warned && say != RiverFloodSay.Plain && say != RiverFloodSay.Over && Stake(e.Reach) >= FloodStake.Buildings ? AlertKind.DisasterWarning : AlertKind.None;
                switch (say)
                {
                    case RiverFloodSay.Warning:
                        warned |= alert != AlertKind.None;
                        if (e.Dry)
                        {
                            // TRANSLATORS: A text in the river flood session. Short text: keep the translation short too
                            NotificationFeed.Post(nowMs, NotificationArea.Utilities, Importance.Warning, Translations.T("Flash flood warning"),
                                // TRANSLATORS: A text in the river flood session: a wadi, a river bed with no water but after storms. {0} is the hours
                                Translations.N(hours, "A storm is filling a dry river bed: it is expected to run in about {0} hour. Keep out of it; roads under water will close.",
                                    "A storm is filling a dry river bed: it is expected to run in about {0} hours. Keep out of it; roads under water will close."), where, alert: alert);
                            break;
                        }

                        // TRANSLATORS: A text in the river flood session. Short text: keep the translation short too
                        NotificationFeed.Post(nowMs, NotificationArea.Utilities, Importance.Warning, Translations.T("Flood warning"),
                            // TRANSLATORS: A text in the river flood session. {0} is the hours
                            Translations.N(hours, "The river is rising and is expected to burst its banks in about {0} hour. Keep away from the riverside; roads under water will close.",
                                "The river is rising and is expected to burst its banks in about {0} hours. Keep away from the riverside; roads under water will close."), where, alert: alert);
                        break;
                    case RiverFloodSay.Alarm:
                        if (e.Dry)
                        {
                            // TRANSLATORS: A text in the river flood session. Short text: keep the translation short too
                            NotificationFeed.Post(nowMs, NotificationArea.Utilities, Importance.Critical, Translations.T("Flash flood"),
                                // TRANSLATORS: A text in the river flood session: a wadi, a river bed with no water but after storms. {0} is a height
                                Translations.T("A dry river bed is running after the storm, {0} deep. Roads under water are closed; buildings in the water are damaged.", height),
                                where, alert: alert);
                            break;
                        }

                        // TRANSLATORS: A text in the river flood session. Short text: keep the translation short too
                        NotificationFeed.Post(nowMs, NotificationArea.Utilities, Importance.Critical, Translations.T("River flood"),
                            // TRANSLATORS: A text in the river flood session. {0} is a height
                            Translations.T("The river has burst its banks and is flooding the plain, {0} above them. Roads under water are closed; buildings in the water are damaged.",
                                height), where, alert: alert);
                        break;
                    case RiverFloodSay.Road:
                    case RiverFloodSay.Near:
                        // TRANSLATORS: A title in the news: a river has risen over its banks, but its water is at no building. Short text: keep the translation short too
                        NotificationFeed.Post(nowMs, NotificationArea.Utilities, Importance.Warning, Translations.T("River over its banks"),
                            // TRANSLATORS: A text in the news under "River over its banks". {0} is a height, such as 0.3 m
                            Translations.T("The water stands {0} above the banks. It has reached no building so far. Roads under water are closed.", height), where, alert: alert);
                        break;
                    case RiverFloodSay.Note:
                        NotificationFeed.Post(nowMs, NotificationArea.Utilities, Importance.Notable, Translations.T("River over its banks"),
                            // TRANSLATORS: A text in the news under "River over its banks". {0} is a height, such as 0.3 m
                            Translations.T("The water stands {0} above the banks, where there are no buildings and no roads. Keep away from it.", height), where);
                        break;
                    case RiverFloodSay.Over:
                        string over = e.Count > 0
                            // TRANSLATORS: A text in the river flood session. {0} is a number; {1} is a height
                            ? Translations.N(e.Count, "The rivers are back within their banks. {0} stretch went over them, the water at most {1} above them.",
                                "The rivers are back within their banks. {0} stretches went over them, the water at most {1} above them.", height)
                            : Translations.T("The rivers stayed within their banks; the warning is lifted.");
                        if (StreetWater.DepthsUm.Count > 0)
                        {
                            // TRANSLATORS: A sentence added when a river flood is over, or did not come, but there is still water in the streets
                            over += " " + Translations.T("The water still in the streets is rain that the drains could not take.");
                        }

                        NotificationFeed.Post(nowMs, NotificationArea.Utilities, Importance.Info, Translations.T("The river flood is over"), over, where);
                        break;
                    case RiverFloodSay.Plain when e.Kind == RiverFloodEventKind.Surge:
                        NotificationFeed.Post(nowMs, NotificationArea.Utilities, Importance.Warning, Translations.T("Flood coming down the river"),
                            // TRANSLATORS: A text in the river flood session. {0} is the hours
                            Translations.N(hours, "Heavy rain upstream is sending a flood down the river: it reaches the map's edge and peaks in about {0} hour.",
                                "Heavy rain upstream is sending a flood down the river: it reaches the map's edge and peaks in about {0} hours."), where);
                        break;
                    case RiverFloodSay.Plain when e.Kind == RiverFloodEventKind.GatesClosed:
                        NotificationFeed.Post(nowMs, NotificationArea.Utilities, Importance.Info, Translations.T("Flood gates closed"),
                            // TRANSLATORS: A text in the river flood session. {0} is a number
                            Translations.N(e.Count, "{0} flood gate in the flood walls and levees was closed against the coming flood.",
                                "{0} flood gates in the flood walls and levees were closed against the coming flood."), where);
                        break;
                    case RiverFloodSay.Plain when e.Kind == RiverFloodEventKind.GatesOpened:
                        NotificationFeed.Post(nowMs, NotificationArea.Utilities, Importance.Info, Translations.T("Flood gates opened"),
                            // TRANSLATORS: A text in the river flood session. {0} is a number
                            Translations.N(e.Count, "The flood is over: {0} flood gate was opened again.", "The flood is over: {0} flood gates were opened again."));
                        break;
                }
            }
        }

        /// <summary>The floods in words, for the console: the flood now, then each stretch warned of or over its banks. Only reads: the console is one player's.</summary>
        public static string Describe()
        {
            RiverFloods floods = Current;
            RiverFlow flow = RiverFlowSession.Current;
            if (floods == null) return Translations.T("No map is open.");
            if (flow == null) return Translations.T("This map has no rivers.");
            string text = floods.Active
                // TRANSLATORS: A text in the river flood session. {0} is a number; {1} is a number; {2} is a height
                ? Translations.T("A river flood: {0} stretches over their banks now, {1} in this flood, the water at most {2} above them.",
                    Core.Setup.DisplayUnits.Count(floods.Flooding), Core.Setup.DisplayUnits.Count(floods.ReachesFlooded), Core.Setup.DisplayUnits.Height(floods.PeakRiseM))
                : Translations.T("The rivers are within their banks.");
            text += " " + (floods.CloseGates
                ? Translations.T("Flood gates close on a warning.")
                : Translations.T("Flood gates are left as they are on a warning."));
            foreach (RiverFloodReach r in floods.Reaches)
            {
                if (r.Stage == RiverFloodStage.Normal || r.Reach >= flow.Count) continue;
                RiverReach reach = flow.Reach(r.Reach);
                text += "\n" + (r.Stage == RiverFloodStage.Flooding
                    // TRANSLATORS: A text in the river flood session. {0} is the to string; {1} is a flow; {2} is a flow; {3} is a height
                    ? Translations.T("Stretch {0}: {1}, bankfull {2}; {3} above the banks.", r.Reach.ToString(Translations.Culture),
                        Core.Setup.DisplayUnits.Flow(reach.FlowM3s), Core.Setup.DisplayUnits.Flow(r.BankfullM3s), Core.Setup.DisplayUnits.Height(r.RiseM))
                    // TRANSLATORS: A text in the river flood session. {0} is the to string; {1} is a flow; {2} is a flow
                    : Translations.T("Stretch {0}: {1}, bankfull {2}; flood warning.", r.Reach.ToString(Translations.Culture),
                        Core.Setup.DisplayUnits.Flow(reach.FlowM3s), Core.Setup.DisplayUnits.Flow(r.BankfullM3s)));
            }

            foreach (RiverFloodSurge s in floods.Surges)
            {
                // TRANSLATORS: A text in the river flood session. {0} is the to string; {1} is a flow
                text += "\n" + Translations.T("A flood from upstream into stretch {0}: {1} more at its peak.", s.Reach.ToString(Translations.Culture),
                    Core.Setup.DisplayUnits.Flow(s.PeakM3s, "#,0"));
            }

            return text;
        }

        // ------------------------------------------------------------------ saving

        public static void Write(BinaryWriter w)
        {
            RiverFloods floods = Current ?? new RiverFloods();
            floods.Write(w, RiverFlowSession.Current);
            w.Write((byte)s_News.Warned);
            w.Write((byte)s_News.Told);   // version 2; a bool, a flood told of, before
            w.Write(s_LookedHour);
        }

        public static void Read(BinaryReader r, int version)
        {
            Reset();
            RiverFloods floods = Current ?? new RiverFloods();
            floods.Read(r, RiverFlowSession.Current);
            byte warned = r.ReadByte();
            s_News.Warned = version >= 2 ? (FloodStake)warned : warned != 0 ? FloodStake.Buildings : FloodStake.None;
            byte told = r.ReadByte();
            s_News.Told = version >= 2 ? (RiverFloodSay)told : told != 0 ? RiverFloodSay.Alarm : RiverFloodSay.Plain;
            if (version >= 2) s_LookedHour = r.ReadInt64();
        }

        /// <summary>No floods (a save without them): flood bodies of ours left in the water would be orphans, but a save without the section has none.</summary>
        public static void Reset()
        {
            s_Floods = null;
            s_Map = null;
            s_NowMs = long.MinValue;
            s_News.Clear();
            s_LookedHour = long.MinValue;
        }

        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Reset();
    }

    /// <summary>
    /// River floods (issue #344, <see cref="RiverFloodSession"/>,
    /// <see cref="RiverFloods.Write"/>): each stretch's flood state and
    /// stations, the flood now, the floods coming from upstream and the gates
    /// closed for it. The flood bodies are in <c>core.play-water</c>. After
    /// the rivers and the dams. A save without it has no floods.
    /// </summary>
    [SaveSection]
    public sealed class RiverFloodSaveSection : SaveSection
    {
        public override string Id => "utilities.river-floods";
        public override int Version => 2;

        /// <summary>After the rivers (157), the dams (158) and their safety (159).</summary>
        public override int Order => 160;

        public override void Write(SaveWriter w) => RiverFloodSession.Write(w.Out);

        public override void Read(SaveReader r) => RiverFloodSession.Read(r.In, r.Version);

        public override void ReadMissing(SaveReader r) => RiverFloodSession.Reset();
    }

    /// <summary>
    /// The river flood as a disaster (issue #344 through the scheduler,
    /// #342): a flood coming down from beyond the map after heavy rain on the
    /// land upstream (<see cref="RiverFloodSession.Trigger"/>), at the
    /// stretch nearest its place, the 1 in 10 year flood at the least
    /// severity to the 1 in 1 000 at the worst. The river gauges upstream see
    /// it coming: the city is warned at once, and the warning phase lasts
    /// while the water rises to its peak; it strikes while it passes and
    /// the plain drains. Rivers also flood from the rain on the map itself,
    /// without the scheduler (<see cref="RiverFloods"/>). Its intensity is the
    /// flood depth raster (2 m of water or more: 1); its toll the flood
    /// damage charged meanwhile (#241).
    /// </summary>
    public sealed class RiverFloodDisaster : DisasterKind
    {
        public override string Id => DisasterIds.RiverFlood;

        // TRANSLATORS: A name or label in the river flood disaster. Short text: keep the translation short too
        public override string Name => Translations.Mark("River flood");

        public override DisasterHazard Hazards => DisasterHazard.Water;

        /// <summary>A flood from beyond the map worth calling a disaster: about once in ten years where there is a river.</summary>
        public override double YearlyRate => 0.1;

        public override IReadOnlyList<string> Needs => new[] { DisasterFeatures.River };

        /// <summary>The rarity of the flood for a severity: 10 years at 0, 100 at 0.5, 1 000 at 1.</summary>
        public static int ReturnYears(double severity) => (int)Math.Round(10 * Math.Pow(100, Unit01(severity)));

        /// <summary>How long the flood from upstream lasts, hours: one to three days.</summary>
        public static double Hours(double severity) => 24 + 48 * Unit01(severity);

        /// <summary>The water rises to its peak: 40 % of the flood.</summary>
        public override long LeadTimeMs(double severity) => (long)(0.4 * Hours(severity) * DisasterTime.Hour);

        /// <summary>The peak passes, the river goes down and the plain drains (two days more).</summary>
        public override long ImpactMs(double severity) => (long)((0.6 * Hours(severity) + 48) * DisasterTime.Hour);

        public override long AftermathMs(double severity) => 7 * DisasterTime.Day;

        public override float RadiusM(double severity) => (float)(1_000 + 4_000 * Unit01(severity));

        public override bool PostsOwnNotices => true;

        /// <summary>The people in deep or fast flood water are drawn from the households (issue #580, <c>FloodPeopleSystem</c>).</summary>
        public override bool CountsOwnCasualties => true;

        /// <summary>The flood's depth where it stands, a metre of water half, two metres or more all.</summary>
        public override float IntensityAt(Disaster d, float x, float z, long nowMs)
        {
            if (d == null || d.Phase == DisasterPhase.Over) return 0f;
            return math.saturate(FloodDepthSession.DepthAt(x, z) / 2f);
        }

        sealed class Data
        {
            public int Reach = -1;
            public long SeenCents;
            public int SeenBuildings;
        }

        public override void OnScheduled(Disaster d, DisasterContext ctx)
        {
            RiverFloodSurge surge = RiverFloodSession.Trigger(d.Place.X, d.Place.Z, ReturnYears(d.Severity), Hours(d.Severity), ctx.NowMs);
            var data = new Data { Reach = surge?.Reach ?? -1, SeenCents = FloodDamageSession.Total.TotalCents, SeenBuildings = FloodDamageSession.Total.Buildings };
            d.Data = data;

            // Where the flood comes in.
            RiverFlow flow = RiverFlowSession.Current;
            if (surge != null && flow != null && surge.Reach < flow.Count)
            {
                RiverReach reach = flow.Reach(surge.Reach);
                d.Place.X = reach.StartX;
                d.Place.Z = reach.StartZ;
                d.Place.TargetId = surge.Reach;
            }
        }

        /// <summary>What the flood damage charged since the last step is this flood's toll.</summary>
        public override void OnStep(Disaster d, DisasterContext ctx)
        {
            if (!(d.Data is Data data)) d.Data = data = new Data { SeenCents = FloodDamageSession.Total.TotalCents, SeenBuildings = FloodDamageSession.Total.Buildings };
            long cents = FloodDamageSession.Total.TotalCents;
            int buildings = FloodDamageSession.Total.Buildings;
            var toll = new DisasterToll { CostCents = Math.Max(0, cents - data.SeenCents), Damaged = Math.Max(0, buildings - data.SeenBuildings) };
            data.SeenCents = cents;
            data.SeenBuildings = buildings;
            ctx.Scheduler.Report(d, toll, ctx.NowMs);
        }

        public override void WriteData(Disaster d, BinaryWriter w)
        {
            var data = d.Data as Data ?? new Data();
            w.Write(data.Reach);
            w.Write(data.SeenCents);
            w.Write(data.SeenBuildings);
        }

        public override void ReadData(Disaster d, BinaryReader r, int length)
        {
            d.Data = new Data { Reach = r.ReadInt32(), SeenCents = r.ReadInt64(), SeenBuildings = r.ReadInt32() };
        }

        static double Unit01(double v) => v < 0 ? 0 : v > 1 ? 1 : double.IsNaN(v) ? 0 : v;
    }
}
