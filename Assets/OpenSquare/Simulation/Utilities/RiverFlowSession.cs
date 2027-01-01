using System;
using System.Collections.Generic;
using System.IO;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Sky;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Terrain.Import;
using OpenSquare.Core.Terrain.Layers;
using OpenSquare.Core.Utilities;
using OpenSquare.Simulation.Zoning;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Utilities
{
    /// <summary>
    /// The rivers of the game in progress (issue #393): the
    /// <see cref="RiverFlow"/> network over the open map's river lines,
    /// worked out the first time it is asked for after a map opens. The
    /// utility system adds up the weather every solve
    /// (<see cref="AddWeather"/>) and the rivers move on every
    /// <see cref="StepHours"/> game hours; the land's sealing and tree cover
    /// are read again each calendar month. Without river lines (invented
    /// maps, tests) <see cref="Current"/> is null and river producers keep
    /// the seasonal curve of the map's climate (<see cref="RiverRegime"/>).
    /// Saved by <see cref="RiverFlowSaveSection"/>. Main thread.
    /// </summary>
    public static class RiverFlowSession
    {
        /// <summary>Game hours between steps of the rivers.</summary>
        public const double StepHours = 3d;

        static RiverFlow s_Flow;
        static TerrainMap s_Map;
        static bool s_Built;
        static bool s_Started;
        static RiverWeather s_Pending;
        static long s_CoverMonth = long.MinValue;
        static readonly List<RiverExchange> s_Exchanges = new List<RiverExchange>();

        // By stretch, litres since the rivers last moved on: what outfalls, basins and works let in, and the rain drains took off its land (#1814).
        static long[] s_Put = Array.Empty<long>(), s_Drained = Array.Empty<long>();

        // By stretch, what the towns' water intakes take until the next solve, m³/s: irrigation leaves it to them (#1813).
        static double[] s_Town = Array.Empty<double>();

        /// <summary>What the towns' water intakes take from a stretch, m³/s, as of the last solve.</summary>
        public static double TownTakeM3s(int reach) => reach >= 0 && reach < s_Town.Length ? s_Town[reach] : 0d;

        /// <summary>Sets what the towns' water intakes take from each stretch until the next solve, m³/s.</summary>
        public static void SetTownTakes(double[] m3s) => s_Town = m3s ?? Array.Empty<double>();

        /// <summary>The rivers over the open map; null without a map or river lines.</summary>
        public static RiverFlow Current
        {
            get
            {
                TerrainMap map = MapSession.Current;
                if (map == null) return null;
                if (!s_Built || s_Map != map)
                {
                    Build(map);
                }

                // Always the map's own, whoever asks first (the console, a disaster, the first solve after a load).
                if (s_Flow != null) s_Flow.RunoffMmPerYear = RunoffMm();

                return s_Flow;
            }
        }

        static void Build(TerrainMap map)
        {
            s_Map = map;
            s_Built = true;
            s_Started = false;
            s_Pending = default;
            s_CoverMonth = long.MinValue;
            s_Exchanges.Clear();
            s_Put = s_Drained = Array.Empty<long>();
            s_Town = Array.Empty<double>();

            var lines = new List<RiverLine>(map.WaterLines.Count);
            foreach (WaterLine line in map.WaterLines)
            {
                if (line.Points == null || line.Points.Length < 2) continue;
                var xs = new float[line.Points.Length];
                var zs = new float[line.Points.Length];
                for (int p = 0; p < xs.Length; p++)
                {
                    xs[p] = line.Points[p].x;
                    zs[p] = line.Points[p].y;
                }

                lines.Add(new RiverLine(line.Width, xs, zs, line.IsDry));
            }

            if (lines.Count == 0)
            {
                s_Flow = null;
                return;
            }

            MapDefinition d = map.Definition;
            // The map's real mean flows replace the width estimate of rivers coming in from beyond it (#581); the same files give the same network everywhere.
            // Rivers into a lake carry on down the river that leaves it, where the water knows its lakes (#958).
            Func<float, float, int> lakeAt = null;
            if (map.WaterSource is ILakeSource lakes) lakeAt = (x, z) => lakes.LakeAt(d, new float2(x, z));
            s_Flow = new RiverFlow(lines, d.Min.x, d.Min.y, d.Width, d.Length, d.SeaLevel, (x, z) => map.BaseHeightAt(new float2(x, z)), map.RiverMeans, lakeAt);
        }

        /// <summary>
        /// Adds the weather of the last <paramref name="elapsedMs"/> and, once
        /// <see cref="StepHours"/> have gathered, moves the rivers on with the
        /// exchanges last set. <paramref name="waterMmPerHour"/> is rain and
        /// melting snow reaching the ground. <paramref name="foresee"/>: look at the
        /// weather to come too (<see cref="Ahead"/>).
        /// </summary>
        public static void AddWeather(EntityManager em, long nowMs, long elapsedMs, double waterMmPerHour, double temperatureC, bool foresee = false)
        {
            RiverFlow flow = Current;
            Ahead = null;
            if (flow == null) return;
            if (!s_Started)
            {
                flow.WarmStart(RiverRegime.Permille(SkySession.Climate, nowMs), RunoffMm());
                s_Started = true;
            }

            long month = GameCalendar.MonthNumber(nowMs);
            if (month != s_CoverMonth)
            {
                s_CoverMonth = month;
                RefreshCover(em, flow);
            }

            s_Pending.Add(elapsedMs / (double)GameCalendar.MsPerHour, waterMmPerHour, temperatureC);
            if (s_Pending.Hours >= StepHours)
            {
                flow.Step(s_Pending, EdgePermille(nowMs), s_Exchanges, GameCalendar.YearOf(nowMs), s_Put, s_Drained);
                Array.Clear(s_Put, 0, s_Put.Length);
                Array.Clear(s_Drained, 0, s_Drained.Length);
                s_Pending = default;
                Ahead = foresee ? LookAhead(em, flow, nowMs) : null;
            }
        }

        /// <summary>
        /// What the weather to come brings the rivers until tomorrow is over, for the warnings: set in the solve the rivers
        /// have just moved on in, null in every other. Worked out from what is saved (the rivers, the weather and the
        /// seed), so a game loaded sees what it would have seen; never saved.
        /// </summary>
        public static RiverAhead Ahead { get; private set; }

        /// <summary>The first step of <see cref="Ahead"/> that lies in tomorrow.</summary>
        public static int AheadTomorrow { get; private set; }

        /// <summary>Rain and melting snow reaching the ground in this weather, mm an hour.</summary>
        public static float WaterMmPerHour(in WeatherState s)
        {
            float rain = s.PrecipitationKind == PrecipitationKind.Snow ? 0f : math.max(0f, s.PrecipitationRate);
            float melt = s.SnowWater > 0f && s.Temperature > 0f ? math.min(s.SnowWater, 0.15f * s.Temperature) : 0f;
            return rain + melt;
        }

        /// <summary>What the map's land runs off in a year, mm: its climate's, at least the dry one the rivers' numbers were made for.</summary>
        static double RunoffMm() => Math.Max(RiverFlow.WarmStartRunoffMmPerYear, RiverRegime.RunoffMmPerYear(SkySession.Climate));

        static RiverAhead LookAhead(EntityManager em, RiverFlow flow, long nowMs)
        {
            if (em == default || SkySession.Climate == null) return null;
            using EntityQuery weather = em.CreateEntityQuery(ComponentType.ReadOnly<WeatherNow>());
            using EntityQuery clocks = em.CreateEntityQuery(ComponentType.ReadOnly<OpenSquare.Core.SimClock>());
            if (!weather.TryGetSingleton(out WeatherNow w) || !clocks.TryGetSingleton(out OpenSquare.Core.SimClock clock)) return null;

            long hour = GameCalendar.FloorDiv(nowMs, GameCalendar.MsPerHour), tomorrow = (GameCalendar.DayNumber(nowMs) + 1) * 24;
            WeatherState s = w.State;
            var steps = new List<RiverWeather>();
            var step = new RiverWeather();
            bool wet = false;
            AheadTomorrow = 0;
            for (long h = hour + 1; h <= tomorrow + 24; h++)
            {
                WeatherModel.AdvanceTo(ref s, SkySession.Climate, clock.WorldSeed, h, SkySession.Settings);
                float water = WaterMmPerHour(s);
                wet |= water > 0f;
                step.Add(1, water, s.Temperature);
                if (step.Hours < StepHours && h < tomorrow + 24) continue;
                if (h <= tomorrow) AheadTomorrow = steps.Count + 1;
                steps.Add(step);
                step = default;
            }

            return wet ? flow.Ahead(steps, EdgePermille(nowMs), s_Exchanges) : null;   // nothing rises in dry weather
        }

        /// <summary>
        /// What rivers bring in from beyond the map, thousandths of their
        /// mean: the season in the map's climate (<see cref="RiverRegime"/>),
        /// less in a drought, whose land upstream is as dry (issue #351,
        /// <see cref="OpenSquare.Core.Disasters.Drought.EdgePermille"/>).
        /// </summary>
        public static int EdgePermille(long nowMs) =>
            (int)((long)RiverRegime.Permille(SkySession.Climate, nowMs) * OpenSquare.Core.Disasters.DroughtSession.Current.EdgePermille / 1000);

        /// <summary>Sealing from the heat island layer (its sealed-ground warming), tree cover from the tree cover layer.</summary>
        static void RefreshCover(EntityManager em, RiverFlow flow)
        {
            TerrainMap map = MapSession.Current;
            NumberLayer heat = HeatIslandSession.Layer(em);
            NumberLayer trees = GreenCover.TreeCover(map.NumberLayers);
            flow.RefreshCover((x, z) =>
            {
                float sealedShare = heat == null || heat.IsEmpty ? 0f : heat.Sample(x, z) / HeatIsland.SealedHere;
                float treeShare = trees == null || trees.IsEmpty ? 0f : trees.Sample(x, z);
                return (sealedShare, treeShare);
            });
        }

        /// <summary>What intakes take and outfalls put into the rivers, for the next step (replaces the last set).</summary>
        public static void SetExchanges(IEnumerable<RiverExchange> exchanges)
        {
            s_Exchanges.Clear();
            if (exchanges != null) s_Exchanges.AddRange(exchanges);
        }

        /// <summary>Adds what a works, storm outfall or basin let into a stretch over a solve, for the next step.</summary>
        public static void AddPut(int reach, long mlPerS, long elapsedMs) => Add(ref s_Put, reach, mlPerS, elapsedMs);

        /// <summary>Adds the rain storm drains and combined sewers took off a stretch's own land over a solve: the next step does not run it off again (issue #1814).</summary>
        public static void AddDrained(int reach, long mlPerS, long elapsedMs) => Add(ref s_Drained, reach, mlPerS, elapsedMs);

        static void Add(ref long[] litres, int reach, long mlPerS, long elapsedMs)
        {
            int count = Current?.Count ?? 0;
            if (reach < 0 || reach >= count || mlPerS <= 0 || elapsedMs <= 0) return;
            if (litres.Length != count) litres = new long[count];
            litres[reach] += mlPerS * (elapsedMs / 1000) / 1000;
        }

        static void WriteLitres(BinaryWriter w, long[] litres)
        {
            w.Write(litres.Length);
            foreach (long l in litres) w.Write(l);
        }

        static long[] ReadLitres(BinaryReader r)
        {
            var litres = new long[global::OpenSquare.Core.Saving.BoundedRead.Count(r, 8, what: "the rivers' storm water")];
            for (int i = 0; i < litres.Length; i++) litres[i] = r.ReadInt64();
            return litres;
        }

        /// <summary>The flow of the river nearest a point, m³/s; false without rivers or none within <paramref name="maxDistance"/>.</summary>
        public static bool TryFlowAt(float x, float z, float maxDistance, out double m3s)
        {
            RiverFlow flow = Current;
            m3s = 0d;
            return flow != null && flow.TryFlowAt(x, z, maxDistance, out m3s);
        }

        /// <summary>The stretch nearest a point, or -1.</summary>
        public static int ReachAt(float x, float z, float maxDistance) => Current?.ReachAt(x, z, maxDistance) ?? -1;

        /// <summary>Writes whether the rivers have started, the weather gathered, the month the cover was read, the exchanges and the water account.</summary>
        public static void Write(BinaryWriter w)
        {
            RiverFlow flow = Current;
            w.Write(flow != null);
            if (flow == null) return;
            w.Write(s_Started);
            s_Pending.Write(w);
            w.Write(s_CoverMonth);
            w.Write(s_Exchanges.Count);
            foreach (RiverExchange e in s_Exchanges)
            {
                w.Write(e.Reach);
                w.Write(e.M3PerS);
            }

            WriteLitres(w, s_Put);
            WriteLitres(w, s_Drained);
            w.Write(s_Town.Length);
            foreach (double m3s in s_Town) w.Write(m3s);
            flow.Write(w);
        }

        /// <summary>Reads what <see cref="Write"/> wrote in layout <paramref name="version"/>; false when it was for other rivers (they start afresh).</summary>
        public static bool Read(BinaryReader r, int version)
        {
            Reset();
            RiverFlow flow = Current;
            if (!r.ReadBoolean()) return true;

            bool started = r.ReadBoolean();
            RiverWeather pending = RiverWeather.Read(r);
            long coverMonth = r.ReadInt64();
            int count = global::OpenSquare.Core.Saving.BoundedRead.Count(r, 12, what: "the river exchanges");
            var exchanges = new List<RiverExchange>(count);
            for (int i = 0; i < count; i++)
            {
                exchanges.Add(new RiverExchange(r.ReadInt32(), r.ReadDouble()));
            }

            long[] put = version >= 3 ? ReadLitres(r) : Array.Empty<long>();
            long[] drained = version >= 3 ? ReadLitres(r) : Array.Empty<long>();
            double[] town = Array.Empty<double>();
            if (version >= 3)
            {
                town = new double[global::OpenSquare.Core.Saving.BoundedRead.Count(r, 8, what: "the towns' water takes")];
                for (int i = 0; i < town.Length; i++) town[i] = r.ReadDouble();
            }

            if (flow == null)
            {
                RiverFlow.Skip(r);
                return false;
            }

            if (!flow.Read(r)) return false;
            s_Started = started;
            s_Pending = pending;
            s_CoverMonth = coverMonth;
            s_Exchanges.AddRange(exchanges);
            s_Put = put;
            s_Drained = drained;
            s_Town = town;
            return true;
        }

        /// <summary>Forget the rivers (a new game, tests); worked out again when next asked for.</summary>
        public static void Reset()
        {
            s_Flow = null;
            s_Map = null;
            s_Built = false;
            s_Started = false;
            s_Pending = default;
            s_CoverMonth = long.MinValue;
            s_Exchanges.Clear();
            s_Put = s_Drained = Array.Empty<long>();
            s_Town = Array.Empty<double>();
        }

        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Reset();
    }
}
