using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Threading;
using NUnit.Framework;
using OpenSquare.Core.Terrain.Import;

namespace OpenSquare.Tests.EditMode
{
    /// <summary>
    /// What cutting a map's surroundings out of a Geofabrik extract costs
    /// (issue #1099): time, memory held at the peak and kept afterwards, on a
    /// generated extract of a 3° square region (no downloads), and how long
    /// a second build of the same place takes from the cut kept on disk.
    /// A seeded generator, so the file is the same on every run. Set
    /// <see cref="RealFileVariable"/> to a real <c>.osm.pbf</c> and
    /// <see cref="RealBoxVariable"/> to "west,south,east,north" to measure
    /// a real extract instead (<see cref="ARealExtract"/>, explicit only).
    /// </summary>
    [Category(Benchmark.Category)]
    public class GeofabrikCutBenchmarks
    {
        public const string RealFileVariable = "OPENSQUARE_PBF_FILE";
        public const string RealBoxVariable = "OPENSQUARE_PBF_BOX";

        // The region: 3° square, like a small country's extract.
        const double RegionWest = -9.5, RegionSouth = 37.5, RegionSide = 3.0;

        // The map and its margin: 0.3° square in the middle.
        const double CutWest = -8.15, CutSouth = 38.85, CutEast = -7.85, CutNorth = 39.15;

        string m_Folder;
        string m_Pbf;

        [OneTimeSetUp]
        public void Generate()
        {
            m_Folder = Path.Combine(Path.GetTempPath(), "opensquare-cutbench-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(m_Folder);
            m_Pbf = Region(150_000).Write(Path.Combine(m_Folder, "region.osm.pbf"));
        }

        [OneTimeTearDown]
        public void Clean()
        {
            if (Directory.Exists(m_Folder)) Directory.Delete(m_Folder, true);
        }

        /// <summary>
        /// A region of <paramref name="streets"/> streets of 4 to 12 nodes
        /// about 100 m apart, in 8 000-element blocks as Geofabrik writes
        /// them; a node in twenty is a tagged point; a few hundred routes and
        /// areas; a country whose border rings the region.
        /// </summary>
        internal static OsmPbfFixture Region(int streets)
        {
            var random = new Benchmark.Seeded(1099);
            var f = new OsmPbfFixture { BlockSize = 8000 };
            long node = 1, way = 1;
            const double step = 0.001;
            string[] kinds = { "residential", "service", "tertiary", "secondary", "footway", "track" };
            for (int s = 0; s < streets; s++)
            {
                double lat = RegionSouth + RegionSide * random.Range(1_000_000) / 1e6;
                double lon = RegionWest + RegionSide * random.Range(1_000_000) / 1e6;
                int count = random.Range(4, 13);
                var refs = new long[count];
                for (int i = 0; i < count; i++)
                {
                    refs[i] = node;
                    if (random.Range(20) == 0) f.Node(node++, lat, lon, "highway=crossing", "crossing=marked", "source=survey");
                    else f.Node(node++, lat, lon);
                    lat += step * (random.Range(200) - 100) / 100.0;
                    lon += step * (random.Range(200) - 100) / 100.0;
                }

                f.Way(way++, refs, "highway=" + kinds[random.Range(kinds.Length)], "name=Street " + s.ToString(CultureInfo.InvariantCulture),
                    "maxspeed=50", "source=survey", "surface=asphalt");
            }

            // The border: 40 ways of 100 nodes round the region.
            var border = new List<string>();
            for (int side = 0; side < 4; side++)
            {
                for (int part = 0; part < 10; part++)
                {
                    var refs = new long[101];
                    for (int i = 0; i <= 100; i++)
                    {
                        double t = (part * 100 + i) / 1000.0;
                        double lat = side == 0 ? RegionSouth : side == 1 ? RegionSouth + RegionSide * t : side == 2 ? RegionSouth + RegionSide : RegionSouth + RegionSide * (1 - t);
                        double lon = side == 0 ? RegionWest + RegionSide * t : side == 1 ? RegionWest + RegionSide : side == 2 ? RegionWest + RegionSide * (1 - t) : RegionWest;
                        if (i == 0 && border.Count > 0) refs[i] = node - 1;
                        else f.Node(refs[i] = node++, lat, lon);
                    }

                    f.Way(way, refs, "boundary=administrative", "admin_level=2");
                    border.Add("w" + (way++).ToString(CultureInfo.InvariantCulture) + ":outer");
                }
            }

            long relation = 1;
            f.Relation(relation++, border.ToArray(), "type=boundary", "boundary=administrative", "admin_level=2", "name=Region");

            // Bus routes of 10 streets, and areas of one.
            for (int r = 0; r < 300; r++)
            {
                var members = new List<string>();
                for (int i = 0; i < 10; i++) members.Add("w" + (1 + random.Range(streets)).ToString(CultureInfo.InvariantCulture));
                f.Relation(relation++, members.ToArray(), "type=route", "route=bus", "ref=" + r.ToString(CultureInfo.InvariantCulture));
            }

            for (int r = 0; r < 300; r++)
            {
                f.Relation(relation++, new[] { "w" + (1 + random.Range(streets)).ToString(CultureInfo.InvariantCulture) + ":outer" },
                    "type=multipolygon", "landuse=residential");
            }

            return f;
        }

        /// <summary>Runs <paramref name="run"/>, reporting the time and the managed memory at the peak and kept after it.</summary>
        internal static T Measure<T>(string name, Func<T> run)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            long before = GC.GetTotalMemory(true);
            long peak = before;
            bool done = false;
            var watch = new Thread(() =>
            {
                while (!Volatile.Read(ref done))
                {
                    long now = GC.GetTotalMemory(false);
                    if (now > Interlocked.Read(ref peak)) Interlocked.Exchange(ref peak, now);
                    Thread.Sleep(2);
                }
            }) { IsBackground = true };
            watch.Start();
            var clock = Stopwatch.StartNew();
            T result = run();
            clock.Stop();
            Volatile.Write(ref done, true);
            watch.Join();
            long kept = GC.GetTotalMemory(true) - before;
            GC.KeepAlive(result);
            TestContext.Out.WriteLine(string.Format(CultureInfo.InvariantCulture,
                "[benchmark] {0}: {1:0} ms, peak {2:0.0} MB above the start, {3:0.0} MB kept",
                name, clock.Elapsed.TotalMilliseconds, (Interlocked.Read(ref peak) - before) / 1048576.0, kept / 1048576.0));
            return result;
        }

        [Test]
        [Category(TestCategories.Slow)]
        public void CuttingAMapOutOfARegion()
        {
            OsmExtract.Clip(new[] { m_Pbf }, CutWest, CutSouth, CutEast, CutNorth); // warm up
            Measure("Geofabrik cut, 0.3° of a 3° region, one thread", () => OsmExtract.Clip(new[] { m_Pbf }, CutWest, CutSouth, CutEast, CutNorth, 1));
            OsmExtract data = Measure("Geofabrik cut, 0.3° of a 3° region", () => OsmExtract.Clip(new[] { m_Pbf }, CutWest, CutSouth, CutEast, CutNorth));
            Assert.That(data.Ways.Count, Is.GreaterThan(0));
            Benchmark.Measure("Geofabrik cut, 0.3° of a 3° region", 400, 0, 3, () => OsmExtract.Clip(new[] { m_Pbf }, CutWest, CutSouth, CutEast, CutNorth));
        }

        [Test]
        [Category(TestCategories.Slow)]
        public void CuttingMostOfARegion()
        {
            Measure("Geofabrik cut, 2.4° of a 3° region, one thread", () => OsmExtract.Clip(new[] { m_Pbf }, -9.2, 37.8, -6.8, 40.2, 1));
            OsmExtract data = Measure("Geofabrik cut, 2.4° of a 3° region", () => OsmExtract.Clip(new[] { m_Pbf }, -9.2, 37.8, -6.8, 40.2));
            Assert.That(data.Ways.Count, Is.GreaterThan(0));

            // A second build of the place: the cut kept on disk.
            string kept = Path.Combine(m_Folder, "cut.bin");
            Measure("Geofabrik cut kept on disk, written", () =>
            {
                data.Save(kept, "k");
                return kept;
            });
            TestContext.Out.WriteLine(string.Format(CultureInfo.InvariantCulture, "[benchmark] the cut kept: {0:0.0} MB on disk, the region's file {1:0.0} MB",
                new FileInfo(kept).Length / 1048576.0, new FileInfo(m_Pbf).Length / 1048576.0));
            OsmExtract back = Measure("Geofabrik cut kept on disk, read", () => OsmExtract.Load(kept, "k"));
            Assert.That(back, Is.Not.Null);
            Benchmark.Measure("Geofabrik cut kept on disk, read", 800, 0, 3, () => OsmExtract.Load(kept, "k"));
        }

        /// <summary>A real extract (no network: a file already on disk); see <see cref="RealFileVariable"/>.</summary>
        [Test, Explicit("Reads a real extract named by an environment variable")]
        public void ARealExtract()
        {
            string file = Environment.GetEnvironmentVariable(RealFileVariable);
            string box = Environment.GetEnvironmentVariable(RealBoxVariable);
            if (string.IsNullOrEmpty(file) || string.IsNullOrEmpty(box)) Assert.Ignore($"Set {RealFileVariable} and {RealBoxVariable}.");
            string[] p = box.Split(',');
            double w = double.Parse(p[0], CultureInfo.InvariantCulture), s = double.Parse(p[1], CultureInfo.InvariantCulture);
            double e = double.Parse(p[2], CultureInfo.InvariantCulture), n = double.Parse(p[3], CultureInfo.InvariantCulture);
            OsmExtract data = Measure("Geofabrik cut, real extract " + box, () => OsmExtract.Clip(new[] { file }, w, s, e, n));
            TestContext.Out.WriteLine($"[benchmark] {data.NodeCount} nodes, {data.Ways.Count} ways, {data.Relations.Count} relations");
            TestContext.Out.WriteLine($"[benchmark] peak working set {Process.GetCurrentProcess().PeakWorkingSet64 / 1048576.0:0} MB");
            string kept = Path.Combine(m_Folder, "real-cut.bin");
            data.Save(kept, "k");
            data = null;
            OsmExtract back = Measure("Geofabrik cut kept on disk, real extract " + box, () => OsmExtract.Load(kept, "k"));
            TestContext.Out.WriteLine($"[benchmark] the cut kept: {new FileInfo(kept).Length / 1048576.0:0.0} MB on disk, {back.NodeCount} nodes");
            TestContext.Out.WriteLine($"[benchmark] peak working set {Process.GetCurrentProcess().PeakWorkingSet64 / 1048576.0:0} MB");
        }
    }
}
