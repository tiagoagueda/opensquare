using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Osm;
using OpenSquare.Core.Terrain;
using OpenSquare.Simulation.Roads;
using Unity.Entities;
using NVector2 = System.Numerics.Vector2;

namespace OpenSquare.Tests
{
    /// <summary>
    /// How fast the existing city's streets are imported (issue #1100), on a real OpenStreetMap file given by
    /// <see cref="OsmVariable"/> (an Overpass "out geom" XML file, or a folder whose .osm files are merged as a
    /// map's are): reading, then the streets built through <see cref="ImportStreetsCommand"/> in batches as
    /// <c>CityImport</c> sends them, with the time and the streets a second at 1 000, 2 000, 5 000, 10 000 ...
    /// pieces, so the growth shows. Skipped when the variable is not set. See docs/PERFORMANCE.md.
    /// </summary>
    public class CityImportBenchmarks
    {
        /// <summary>The OSM file or folder to import.</summary>
        public const string OsmVariable = "OPENSQUARE_BENCH_OSM";

        /// <summary>Optional: the map's centre, "latitude,longitude" (default 38.725,-9.15, central Lisbon).</summary>
        public const string CentreVariable = "OPENSQUARE_BENCH_CENTRE";

        /// <summary>Optional: the flat map's side, metres (default 12 000).</summary>
        public const string SizeVariable = "OPENSQUARE_BENCH_MAP_METRES";

        /// <summary>Optional: stop after this many pieces, or after this many minutes of building (default 60).</summary>
        public const string PiecesVariable = "OPENSQUARE_BENCH_PIECES", MinutesVariable = "OPENSQUARE_BENCH_MINUTES";

        /// <summary>
        /// Optional: 1 imports as before #1100, for comparison: no batch holds, the lanes are built again after every
        /// batch, and batches halve when that takes over 100 ms (the old <c>CityImport</c> rule).
        /// </summary>
        public const string BeforeVariable = "OPENSQUARE_BENCH_BEFORE_1100";

        static void Say(string line)
        {
            TestContext.Progress.WriteLine("[city import] " + line);
            UnityEngine.Debug.Log("[city import] " + line);
        }

        static double Number(string variable, double fallback) =>
            double.TryParse(Environment.GetEnvironmentVariable(variable), NumberStyles.Float, CultureInfo.InvariantCulture, out double v) ? v : fallback;

        [Test, Category(Benchmark.Category)]
        public void StreetImportOfARealPlace()
        {
            string given = Environment.GetEnvironmentVariable(OsmVariable);
            if (string.IsNullOrEmpty(given) || (!File.Exists(given) && !Directory.Exists(given)))
            {
                Assert.Ignore($"Set {OsmVariable} to an OpenStreetMap file (Overpass out geom XML) or a folder of them to run this benchmark.");
            }

            double latitude = 38.725, longitude = -9.15;
            string centre = Environment.GetEnvironmentVariable(CentreVariable);
            if (!string.IsNullOrEmpty(centre))
            {
                string[] parts = centre.Split(',');
                latitude = double.Parse(parts[0], CultureInfo.InvariantCulture);
                longitude = double.Parse(parts[1], CultureInfo.InvariantCulture);
            }

            float size = (float)Number(SizeVariable, 12_000);
            int most = (int)Number(PiecesVariable, int.MaxValue);
            double minutes = Number(MinutesVariable, 60);
            bool before = Environment.GetEnvironmentVariable(BeforeVariable) == "1";

            string path = given, merged = null;
            var total = Stopwatch.StartNew();
            if (Directory.Exists(given))
            {
                merged = Path.Combine(Path.GetTempPath(), "opensquare-bench-streets.osm");
                var clock = Stopwatch.StartNew();
                int ways = OsmStreetNetwork.Merge(Directory.GetFiles(given, "*.osm"), merged);
                Say($"merged {ways} ways of {given} in {clock.Elapsed.TotalSeconds:0.00} s");
                path = merged;
            }

            var map = new TerrainMap(MapDefinition.Create(size, size, 16f), new FlatHeightSource(20f));
            MapSession.Open(map, "City import benchmark");
            var world = new World("City import benchmark");
            try
            {
                // Reading: parse, merge tracks and carriageways, split into pieces (OsmStreetNetwork.Timings).
                var read = Stopwatch.StartNew();
                OsmStreetNetwork network = OsmStreetNetwork.Load(path, latitude, longitude,
                    new NVector2(map.Definition.Min.x, map.Definition.Min.y), new NVector2(map.Definition.Max.x, map.Definition.Max.y), false);
                Say($"read {network.Pieces.Count} pieces ({network.Ways} ways, {network.MergedJunctions} junctions merged) in {read.Elapsed.TotalSeconds:0.00} s");
                foreach (KeyValuePair<string, double> step in network.Timings) Say($"  reading, {step.Key}: {step.Value:0} ms");

                Build(world.EntityManager, network.Pieces, Math.Min(most, network.Pieces.Count), minutes, before);
                Say($"total {total.Elapsed.TotalSeconds:0.0} s{(before ? " (as before #1100)" : "")}");
            }
            finally
            {
                world.Dispose();
                MapSession.Close();
                RoadNetworkEditor.ForgetSpatialIndex();
                if (merged != null && File.Exists(merged)) File.Delete(merged);
            }
        }

        static void Build(EntityManager em, IReadOnlyList<OsmStreetPiece> pieces, int most, double minutes, bool before)
        {
            int next = 0, batch = ImportBatches.First, batches = 0, built = 0, refused = 0, segments = 0;
            double placing = 0, lanesBetween = 0, lastPlacing = 0;
            int lastAt = 0, checkpoint = 0;
            int[] marks = { 1_000, 2_000, 5_000 };
            int Mark(int k) => k < marks.Length ? marks[k] : (k - marks.Length + 1) * 10_000; // 1k, 2k, 5k, 10k, 20k, 30k ...
            ulong tick = 1;
            var budget = Stopwatch.StartNew();
            while (next < most)
            {
                int count = OsmStreetNetwork.NextBatch(pieces, next, Math.Min(batch, most - next));
                if (count == 0) break;
                var list = new List<OsmStreetPiece>(count);
                for (int i = 0; i < count; i++) list.Add(pieces[next + i]);
                next += count;
                bool more = next < most && budget.Elapsed.TotalMinutes < minutes;
                var command = new ImportStreetsCommand(list, moreToCome: more && !before);
                var clock = Stopwatch.StartNew();
                command.Apply(em, tick++);
                double seconds = clock.Elapsed.TotalSeconds;
                placing += seconds;
                batches++;
                built += command.Built;
                refused += command.Refused;
                segments += command.Segments;

                if (before)
                {
                    // As before #1100: the lanes after every batch, and the old rule for the next batch's size.
                    var lanes = Stopwatch.StartNew();
                    LaneNetworkSystem.Rebuild(em);
                    double laneSeconds = lanes.Elapsed.TotalSeconds;
                    lanesBetween += laneSeconds;
                    double frame = seconds + laneSeconds;
                    batch = frame > 0.1 ? batch / 2 : frame < 0.04 ? batch + batch / 2 : batch;
                    batch = Math.Max(10, Math.Min(2000, batch));
                }
                else
                {
                    batch = ImportBatches.Next(batch, command.ApplySeconds);
                }

                if (next >= Mark(checkpoint) || !more)
                {
                    double interval = placing - lastPlacing;
                    Say(string.Format(CultureInfo.InvariantCulture,
                        "{0} pieces: building {1:0.0} s ({2:0} pieces/s over the last {3}){4}, {5} built, {6} refused, {7} segments, {8} batches, next batch {9}",
                        next, placing, interval > 0 ? (next - lastAt) / interval : 0, next - lastAt,
                        before ? $", lanes between batches {lanesBetween:0.0} s" : "", built, refused, segments, batches, batch));
                    if (!before && next <= 20_000)
                    {
                        // What every batch cost before #1100, at this size: the whole lane network built again.
                        var lanes = Stopwatch.StartNew();
                        LaneNetworkSystem.Rebuild(em);
                        Say($"  lane network at this size: {lanes.Elapsed.TotalMilliseconds:0} ms (before #1100 this followed every batch)");
                    }

                    lastAt = next;
                    lastPlacing = placing;
                    while (next >= Mark(checkpoint)) checkpoint++;
                }

                if (!more) break;
            }

            Assert.That(RoadImport.Holding(em), Is.False, "the last batch releases the hold");
            var final = Stopwatch.StartNew();
            LaneNetworkSystem.Rebuild(em);
            LaneNetworkSingleton singleton = LaneNetworkSystem.Get(em);
            Say(string.Format(CultureInfo.InvariantCulture,
                "lane network once at the end (every junction's lanes, turns and signals): {0:0.0} s, {1} lanes, {2} junctions, {3} turns",
                final.Elapsed.TotalSeconds, singleton.Network.Lanes.Length, singleton.Network.Junctions.Length, singleton.Network.Turns.Length));
            Say(string.Format(CultureInfo.InvariantCulture, "{0} pieces built in {1:0.0} s: {2:0} pieces/s, {3} batches",
                next, placing, placing > 0 ? next / placing : 0, batches));
            Assert.That(built, Is.GreaterThan(0), "streets were built");
        }
    }
}
