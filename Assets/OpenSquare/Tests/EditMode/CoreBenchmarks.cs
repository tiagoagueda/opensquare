using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Transport;
using OpenSquare.Core.Utilities;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Benchmarks of the Unity-free hot paths (issue #378): the utility
    /// solvers, an economy day, and saving and loading the economy through the
    /// save file. Fixed seeded scenarios at the M2 targets of
    /// docs/PERFORMANCE.md; the budgets are that page's. They run in .NET and
    /// in Unity, and fail only far over budget unless OPENSQUARE_BENCH_STRICT=1.
    /// </summary>
    [Category(Benchmark.Category)]
    public class CoreBenchmarks
    {
        // ------------------------------------------------------------ utilities

        const long KW = 1_000;
        const long Ls = 1_000; // a litre per second, in millilitres per second

        /// <summary>
        /// A town's low-voltage grid: <paramref name="side"/> by <paramref name="side"/>
        /// street corners 100 m apart, cabled to their neighbours, a transformer
        /// kiosk in the middle of every 5 by 5 block of corners and every corner
        /// serving the buildings around it.
        /// </summary>
        static UtilityGraph PowerTown(int side, ulong seed)
        {
            var random = new Benchmark.Seeded(seed);
            var g = new UtilityGraph(UtilityKind.Power);
            for (int i = 0; i < side * side; i++)
            {
                g.AddNode(0);
            }

            for (int x = 0; x < side; x++)
            {
                for (int z = 0; z < side; z++)
                {
                    int n = x * side + z;
                    if (x + 1 < side) g.AddLine(n, n + side, 400 * KW, 100);
                    if (z + 1 < side) g.AddLine(n, n + 1, 400 * KW, 100);
                    g.AddConsumer(n, random.Range(5, 40) * KW, priority: random.Range(3));
                }
            }

            for (int x = 2; x < side; x += 5)
            {
                for (int z = 2; z < side; z += 5)
                {
                    g.AddSource(x * side + z, 900 * KW);
                }
            }

            return g;
        }

        /// <summary>The same streets as water mains on rolling ground, fed from two works on a hill.</summary>
        static UtilityGraph WaterTown(int side, ulong seed)
        {
            var random = new Benchmark.Seeded(seed);
            var g = new UtilityGraph(UtilityKind.Water);
            LineType main = UtilityCatalog.Line("water.pipe_300");
            for (int i = 0; i < side * side; i++)
            {
                g.AddNode(random.Range(5_000, 35_000));
            }

            for (int x = 0; x < side; x++)
            {
                for (int z = 0; z < side; z++)
                {
                    int n = x * side + z;
                    if (x + 1 < side) g.AddLine(n, n + side, main.Capacity, 100, main.LossMmPerKmAtCapacity);
                    if (z + 1 < side) g.AddLine(n, n + 1, main.Capacity, 100, main.LossMmPerKmAtCapacity);
                    g.AddConsumer(n, random.Range(50, 400), minPressureKpa: 150, maxPressureKpa: 800);
                }
            }

            g.AddSource(0, 400 * Ls, 85_000);
            g.AddSource(side * side - 1, 400 * Ls, 85_000);
            return g;
        }

        [Test]
        public void PowerSolveOfATown()
        {
            UtilityGraph g = PowerTown(50, 378);
            PowerResult r = null;
            Benchmark.Measure("utility solve, power, 2 500 corners", 8.0, 2, 15, () => r = PowerSolver.Solve(g));
            Assert.That(r.Count(PowerService.On), Is.GreaterThan(g.Consumers.Count / 2), "the scenario powers most of the town");
        }

        [Test]
        public void WaterSolveOfATown()
        {
            UtilityGraph g = WaterTown(50, 378);
            WaterResult r = null;
            Benchmark.Measure("utility solve, water, 2 500 corners", 16.0, 2, 15, () => r = WaterSolver.Solve(g));
            Assert.That(r.Consumer.Count(c => c != WaterService.NotConnected), Is.EqualTo(g.Consumers.Count), "every corner is on the mains");
        }

        // ------------------------------------------------------------ economy

        static readonly long Start = GameCalendar.ToMilliseconds(2026, 1, 1);
        const long Hour = EconomyMath.MsPerHour;

        /// <summary>A small chain (grain, bread, shops, offices) like the economy model tests', with more retail and services.</summary>
        static GoodsCatalog Catalog()
        {
            var c = new GoodsCatalog();
            c.Add(new GoodDef { Id = "grain", Sector = GoodSector.Primary, Cargo = CargoClass.Bulk, WorldPriceCents = 230_00 });
            c.Add(new GoodDef { Id = "bread", Cargo = CargoClass.General, WorldPriceCents = 3000_00, HouseholdMicroPerPersonDay = 1000, IncomeElasticityMilli = 300, Necessity = 5 });
            c.Add(new GoodDef { Id = "advice", Sector = GoodSector.Service, Cargo = CargoClass.None, Unit = "h", WorldPriceCents = 60_00 });
            c.Add(new GoodDef { Id = "clothes", Cargo = CargoClass.General, WorldPriceCents = 9000_00, HouseholdMicroPerPersonDay = 150, IncomeElasticityMilli = 900, Necessity = 3 });
            var farm = new IndustryDef { Id = "farm", LandUse = "agricultural", SkillMixMilli = new[] { 1000, 0, 0, 0 }, StartWorkers = 2 };
            farm.Outputs.Add(new GoodRate(0, 1000));
            c.Add(farm);
            var bakery = new IndustryDef { Id = "bakery", SkillMixMilli = new[] { 500, 500, 0, 0 }, StartWorkers = 4 };
            bakery.Inputs.Add(new GoodRate(0, 400));
            bakery.Inputs.Add(new GoodRate(2, 100));
            bakery.Outputs.Add(new GoodRate(1, 250));
            c.Add(bakery);
            var tailor = new IndustryDef { Id = "tailor", SkillMixMilli = new[] { 300, 700, 0, 0 }, StartWorkers = 3 };
            tailor.Inputs.Add(new GoodRate(2, 50));
            tailor.Outputs.Add(new GoodRate(3, 40));
            c.Add(tailor);
            var shop = new IndustryDef { Id = "shop", Kind = IndustryKind.Retail, LandUse = "commercial", SkillMixMilli = new[] { 1000, 0, 0, 0 }, SalesCentsPerWorkerDay = 600_00, StartWorkers = 3 };
            shop.Sells.Add(1);
            shop.Sells.Add(3);
            c.Add(shop);
            var office = new IndustryDef { Id = "office", Kind = IndustryKind.Office, LandUse = "commercial", SkillMixMilli = new[] { 0, 0, 1000, 0 }, StartWorkers = 2 };
            office.Outputs.Add(new GoodRate(2, 3500));
            c.Add(office);
            return c;
        }

        /// <summary>
        /// The M2 town: 8 000 stand-in households within 3 km, one road link
        /// out, 240 firms opened at seeded places, run for a month first.
        /// </summary>
        static EconomyWorld Town(GoodsCatalog catalog)
        {
            var connections = new FixedConnections();
            connections.Set(new[] { new ExternalLinkView { Id = 1, Mode = TransportMode.Road, Position = new MapPoint(-5000, 0), RegionId = 0 } });
            var services = new EconomyServices
            {
                Households = new SyntheticHouseholds(8000, new MapPoint(0, 0), 3000, 378),
                Sites = new VirtualSites(),
                Connections = connections,
            };
            var world = new EconomyWorld(catalog, new FixedFiscalRules(), services, 378, Start);
            var sites = (VirtualSites)services.Sites;
            var random = new Benchmark.Seeded(378);
            foreach ((string id, int count) in new[] { ("farm", 20), ("bakery", 40), ("tailor", 30), ("shop", 100), ("office", 50) })
            {
                IndustryDef industry = catalog.Industry(id);
                for (int i = 0; i < count; i++)
                {
                    var near = new MapPoint(random.Range(-3000, 3000), random.Range(-3000, 3000));
                    if (sites.TryFindSite(industry.LandUse, 0, 100, null, near, out FirmSite site))
                    {
                        world.Found(industry, site);
                    }
                }
            }

            RunHours(world, 24 * 31);
            return world;
        }

        static void RunHours(EconomyWorld w, long hours)
        {
            long now = w.NowMs;
            for (long h = 0; h < hours; h++) w.Step(now += Hour);
        }

        [Test]
        [Category(TestCategories.Slow)]
        public void EconomyDayOfATown()
        {
            EconomyWorld world = Town(Catalog());
            Assert.That(world.ActiveFirms.Count(), Is.GreaterThan(0), "the town has firms after a month");
            Benchmark.Measure($"economy day, 8 000 households, {world.ActiveFirms.Count()} firms", 48.0, 1, 10, () => RunHours(world, 24));
        }

        /// <summary>The repository's own packages folder, or null when the tests run where it cannot be reached.</summary>
        static string ShippedPackages()
        {
            for (string d = Path.GetFullPath(TestContext.CurrentContext.TestDirectory); d != null; d = Path.GetDirectoryName(d))
            {
                string packages = Path.Combine(d, "Assets", "StreamingAssets", "Packages");
                if (Directory.Exists(packages) && Directory.Exists(Path.Combine(d, "Assets", "OpenSquare"))) return packages;
            }

            return null;
        }

        /// <summary>
        /// The asset catalogue of the game's own packages (#1030): every
        /// asset.toml read and parsed, as each game start did; then read with
        /// the parsed files kept on disk, as the next launch does; then the
        /// same packages again, which a game start with the same packages now
        /// takes as they are.
        /// </summary>
        [Test]
        [Category(TestCategories.Slow)]
        public void AssetCatalogueOfTheShippedPackages()
        {
            string folder = ShippedPackages();
            if (folder == null) Assert.Ignore("the repository's packages are not reachable from here");
            var packages = new List<OpenSquare.Core.Modding.ModPackage>();
            foreach (string p in Directory.GetDirectories(folder).OrderBy(x => x, System.StringComparer.Ordinal))
            {
                if (File.Exists(Path.Combine(p, OpenSquare.Core.Modding.ModManifest.FileName))) packages.Add(OpenSquare.Core.Modding.ModPackage.Open(p));
            }

            try
            {
                int assets = 0;
                Benchmark.Measure($"asset catalogue, {packages.Count} shipped packages, read and parsed", 1000.0, 1, 3, () =>
                {
                    assets = OpenSquare.Core.Assets.AssetCatalog.Build(packages, new List<string>()).All.Count;
                });
                Assert.That(assets, Is.GreaterThan(500), "the shipped assets are read");

                // The next launch: the files read again, their parsed tables from the cache on disk.
                string cache = Path.Combine(Path.GetTempPath(), "os-bench-assetcache-" + System.Guid.NewGuid().ToString("N"));
                OpenSquare.Core.Assets.ParsedAssetCache.Folder = cache;
                try
                {
                    OpenSquare.Core.Assets.AssetCatalog.Build(packages, new List<string>());
                    Benchmark.Measure("asset catalogue, read with the parsed files kept on disk", 500.0, 1, 3, () =>
                    {
                        Assert.That(OpenSquare.Core.Assets.AssetCatalog.Build(packages, new List<string>()).All.Count, Is.EqualTo(assets));
                    });
                }
                finally
                {
                    OpenSquare.Core.Assets.ParsedAssetCache.Folder = null;
                    if (Directory.Exists(cache)) Directory.Delete(cache, true);
                }

                OpenSquare.Core.Assets.AssetCatalog.BuildOrReuse(packages, new List<string>());
                Benchmark.Measure("asset catalogue, the same packages again", 1.0, 1, 3, () =>
                {
                    OpenSquare.Core.Assets.AssetCatalog.BuildOrReuse(packages, new List<string>());
                });
            }
            finally
            {
                packages.ForEach(p => p.Dispose());
            }
        }

        /// <summary>
        /// The same town's hours one by one (#814): the worst is what a player
        /// feels as a hitch, so the day's work must not all land at midnight.
        /// Prints each hour's median over the runs.
        /// </summary>
        [Test]
        [Category(TestCategories.Slow)]
        public void EconomyWorstHourOfATown()
        {
            EconomyWorld world = Town(Catalog());
            const int Days = 5;
            var times = new double[Days, 24];
            var watch = new System.Diagnostics.Stopwatch();
            RunHours(world, 24); // warm-up
            for (int d = 0; d < Days; d++)
            {
                for (int h = 0; h < 24; h++)
                {
                    watch.Restart();
                    world.Step(world.NowMs + Hour);
                    times[d, h] = watch.Elapsed.TotalMilliseconds;
                }
            }

            var medians = new double[24];
            for (int h = 0; h < 24; h++)
            {
                var hour = new double[Days];
                for (int d = 0; d < Days; d++) hour[d] = times[d, h];
                System.Array.Sort(hour);
                medians[h] = hour[Days / 2];
            }

            int worst = System.Array.IndexOf(medians, medians.Max());
            TestContext.Progress.WriteLine($"[benchmark] economy hours, 8 000 households: {string.Join(" ", medians.Select(m => m.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)))} ms; worst hour {worst}");
            Assert.That(medians.Max(), Is.LessThan(16.0 * Benchmark.Slack), "the worst hour of the economy's day");
        }

        /// <summary>
        /// Straight-line commutes that count how often they are asked, with the
        /// east of the town (x above <see cref="RiverX"/>) across a river with no
        /// bridge: no way between the two sides. Each call stands for a route search.
        /// </summary>
        sealed class CountingTravel : ITravelTimes, ICommutesTo
        {
            public const int RiverX = 1500;
            public long Calls, Batches;
            readonly StraightLineTravel m_Plain = new StraightLineTravel();

            public int CommuteSeconds(MapPoint from, MapPoint to)
            {
                Calls++;
                return Time(from, to);
            }

            int Time(MapPoint from, MapPoint to) => (from.X > RiverX) != (to.X > RiverX) ? -1 : m_Plain.CommuteSeconds(from, to);

            /// <summary>One search for many (issue #550): counted once.</summary>
            public void CommuteSecondsTo(MapPoint to, IReadOnlyList<MapPoint> froms, int maxSeconds, int[] seconds)
            {
                Batches++;
                for (int i = 0; i < froms.Count; i++) seconds[i] = Time(froms[i], to);
            }
        }

        /// <summary>
        /// The first hour of a new town (issue #441): 8 000 households, every
        /// working-age resident looking for work, 240 firms just opened, and the
        /// east of town unreachable from the west, so vacancies there cannot be
        /// filled from most of the town. Until #814 the hour hired the whole town
        /// at once; now each firm hires in its own hour of the day, so the first
        /// hour takes about a 24th of it, and the day all of it.
        /// </summary>
        [Test]
        public void EconomyFirstHourOfATown()
        {
            GoodsCatalog catalog = Catalog();
            const int Runs = 3;
            var worlds = new EconomyWorld[Runs + 1];
            var travels = new CountingTravel[Runs + 1];
            for (int k = 0; k < worlds.Length; k++)
            {
                travels[k] = new CountingTravel();
                worlds[k] = NewTown(catalog, travels[k]);
            }

            int next = 0;
            Benchmark.Measure("economy first hour, 8 000 households all looking for work", 16.0, 1, Runs, () =>
            {
                EconomyWorld w = worlds[next++];
                w.Step(w.NowMs + Hour);
            });

            EconomyWorld first = worlds[0];
            long firstHourCalls = travels[0].Calls;
            RunHours(first, 23); // the rest of the first day
            long hired = 0;
            for (int s = 0; s < GoodDef.SkillCount; s++) hired += first.Labour[s].Employed;
            // Who works where, as one number, to compare runs of different code.
            long check = 0;
            foreach (Firm f in first.Firms)
            {
                foreach (Employee e in f.Employees) check = unchecked(check * 31 + f.Id * 1_000_003L + e.PersonId);
            }

            TestContext.Out.WriteLine($"[benchmark] economy first day: {firstHourCalls} commute queries in the first hour, {travels[0].Calls} in the day, and {travels[0].Batches} searches for many for {hired} residents hired (staff check {check})");
            Assert.That(hired, Is.GreaterThan(500), "the first day hires the town's firms' staff");
        }

        /// <summary>The steps of Pathfinder.CongestionSteps (Unity-side), copied: the commute cache's congestion counts in them (issue #550).</summary>
        static readonly float[] Steps = { 1f, 0.89f, 0.79f, 0.7f, 0.63f, 0.56f, 0.5f, 0.44f, 0.39f, 0.35f, 0.31f, 0.28f, 0.25f, 0.22f, 0.2f };

        static float Stepped(float share)
        {
            for (int i = 0; i < Steps.Length - 1; i++)
            {
                if (share * share >= Steps[i] * Steps[i + 1]) return Steps[i];
            }

            return Steps[Steps.Length - 1];
        }

        /// <summary>
        /// Issue #550: does the expected congestion in steps still change every
        /// day in a large city? 20 000 lanes, a weekday's traffic (night empty,
        /// two peaks; a fifth of the lanes queue at the peaks) with noise, folded
        /// every 5 minutes as the traffic does, for five days. Prints how many lanes
        /// change step between one midnight and the next (when the economy hires),
        /// and how many folds a day change some lane's step (when the drive cache,
        /// which mode choice also uses, empties).
        /// </summary>
        [Test]
        [Category(TestCategories.Slow)]
        public void ExpectedCongestionInStepsOverDaysOfTraffic()
        {
            const int Lanes = 20_000, Days = 5, FoldsADay = 24 * 60 / 5;
            var live = new OpenSquare.Core.Traffic.LaneCongestion(Lanes);
            var typical = new OpenSquare.Core.Traffic.LaneCongestion(Lanes);
            var random = new Benchmark.Seeded(550);
            var peakShare = new float[Lanes];
            var busy = new int[Lanes];
            for (int l = 0; l < Lanes; l++)
            {
                bool queues = random.Range(0, 5) == 0;
                peakShare[l] = queues ? 0.25f + random.Range(0, 50) / 100f : 0.8f + random.Range(0, 20) / 100f;
                busy[l] = 1 + random.Range(0, 8);
            }

            var stepped = new float[Lanes];
            var lastMidnight = new float[Lanes];
            for (int l = 0; l < Lanes; l++) stepped[l] = lastMidnight[l] = 1f;
            var changedAtMidnight = new List<int>();
            var foldsChanging = new List<int>();
            ulong tick = 0;
            for (int day = 0; day < Days; day++)
            {
                int folds = 0;
                for (int f = 0; f < FoldsADay; f++)
                {
                    double hour = f * 5 / 60.0;
                    // Traffic by the hour: none at night, peaks at 8:00 and 18:00.
                    double load = hour < 6 || hour >= 23 ? 0 : 0.3 + 0.7 * System.Math.Max(System.Math.Exp(-(hour - 8) * (hour - 8) / 2), System.Math.Exp(-(hour - 18) * (hour - 18) / 2));
                    live.Begin();
                    for (int l = 0; l < Lanes; l++)
                    {
                        int vehicles = (int)System.Math.Round(busy[l] * load);
                        float share = (float)(1 - (1 - peakShare[l]) * load * load);
                        for (int v = 0; v < vehicles; v++) live.Add(l, 14f * System.Math.Clamp(share + (random.Range(0, 21) - 10) / 100f, 0.05f, 1f), 14f);
                    }

                    tick += (ulong)OpenSquare.Core.Traffic.TypicalCongestion.FoldTicks;
                    live.End(tick);
                    OpenSquare.Core.Traffic.TypicalCongestion.Fold(typical, live);
                    bool any = false;
                    for (int l = 0; l < Lanes; l++)
                    {
                        float s = Stepped(typical.ShareOf(l));
                        if (s != stepped[l])
                        {
                            stepped[l] = s;
                            any = true;
                        }
                    }

                    if (any) folds++;
                }

                int changed = 0;
                for (int l = 0; l < Lanes; l++)
                {
                    if (stepped[l] != lastMidnight[l]) changed++;
                    lastMidnight[l] = stepped[l];
                }

                changedAtMidnight.Add(changed);
                foldsChanging.Add(folds);
            }

            TestContext.Out.WriteLine($"[benchmark] expected congestion in steps, {Lanes} lanes: lanes changing step between midnights by day {string.Join(", ", changedAtMidnight)}; folds a day changing a step {string.Join(", ", foldsChanging)} of {FoldsADay}");
            Assert.That(changedAtMidnight[0], Is.GreaterThan(0), "the first day learns the traffic");
        }

        /// <summary>The town of <see cref="Town"/> with its firms just opened: nothing has run yet.</summary>
        static EconomyWorld NewTown(GoodsCatalog catalog, ITravelTimes travel)
        {
            var connections = new FixedConnections();
            connections.Set(new[] { new ExternalLinkView { Id = 1, Mode = TransportMode.Road, Position = new MapPoint(-5000, 0), RegionId = 0 } });
            var services = new EconomyServices
            {
                Households = new SyntheticHouseholds(8000, new MapPoint(0, 0), 3000, 378),
                Sites = new VirtualSites(),
                Connections = connections,
                Travel = travel,
            };
            var world = new EconomyWorld(catalog, new FixedFiscalRules(), services, 378, Start);
            var sites = (VirtualSites)services.Sites;
            var random = new Benchmark.Seeded(378);
            foreach ((string id, int count) in new[] { ("farm", 20), ("bakery", 40), ("tailor", 30), ("shop", 100), ("office", 50) })
            {
                IndustryDef industry = catalog.Industry(id);
                for (int i = 0; i < count; i++)
                {
                    var near = new MapPoint(random.Range(-3000, 3000), random.Range(-3000, 3000));
                    if (sites.TryFindSite(industry.LandUse, 0, 100, null, near, out FirmSite site))
                    {
                        world.Found(industry, site);
                    }
                }
            }

            return world;
        }

        [Test]
        [Category(TestCategories.Slow)]
        public void EconomySavesAndLoadsThroughTheSaveFile()
        {
            GoodsCatalog catalog = Catalog();
            EconomyWorld world = Town(catalog);
            byte[] file = null;
            Benchmark.Measure("save, economy of 8 000 households into a save file", 150.0, 1, 5, () =>
            {
                using var chunk = new MemoryStream();
                using (var w = new BinaryWriter(chunk, System.Text.Encoding.UTF8, true)) world.Write(w);
                var save = new SaveFile();
                save.Set(new SaveChunk("economy", EconomyWorld.SaveVersion, chunk.ToArray()));
                using var stream = new MemoryStream();
                save.Write(stream);
                file = stream.ToArray();
            });

            EconomyWorld loaded = null;
            Benchmark.Measure("load, economy of 8 000 households from a save file", 150.0, 1, 5, () =>
            {
                SaveFile save = SaveFile.Read(new MemoryStream(file));
                loaded = new EconomyWorld(catalog, new FixedFiscalRules(), new EconomyServices(), world.Seed, 0);
                using var r = new BinaryReader(new MemoryStream(save.Find("economy").Data));
                loaded.Read(r);
            });
            Assert.That(loaded.Firms.Count, Is.EqualTo(world.Firms.Count), "the economy came back whole");
        }
    }
}
