using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Geology;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Terrain.Layers;
using OpenSquare.Core.Zoning;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>A flat map's layer 1 on a plain grid, like the terrain's.</summary>
    sealed class FlatGround : IPitGround
    {
        public const float Y = 120f;

        readonly float[] m_Delta;
        public int Commits;

        public FlatGround(int samples, float cell)
        {
            SamplesX = SamplesZ = samples;
            CellSize = cell;
            m_Delta = new float[samples * samples];
            Water = new PlayWater(samples, samples, 0f, 0f, cell, (i, j) => OriginalY(i, j) + Delta(i, j));
        }

        public int SamplesX { get; }
        public int SamplesZ { get; }
        public float MinX => 0f;
        public float MinZ => 0f;
        public float CellSize { get; }
        public float OriginalY(int i, int j) => Y;
        public float Delta(int i, int j) => m_Delta[Math.Clamp(j, 0, SamplesZ - 1) * SamplesX + Math.Clamp(i, 0, SamplesX - 1)];
        public void SetDelta(int i, int j, float value) => m_Delta[j * SamplesX + i] = value;

        public void Commit(float minX, float minZ, float maxX, float maxZ)
        {
            Commits++;
            Water.GroundChanged(minX, minZ, maxX, maxZ);
        }

        public PlayWater Water { get; }

        /// <summary>Earth taken out below the original ground, cubic metres.</summary>
        public double Dug()
        {
            double v = 0;
            foreach (float d in m_Delta) v += Math.Max(0f, -d);
            return v * CellSize * CellSize;
        }

        public float Lowest()
        {
            float low = 0f;
            foreach (float d in m_Delta) low = Math.Min(low, d);
            return low;
        }
    }

    /// <summary>Quarries and clay pits dig their permit area and nothing else (issue #1811, <see cref="PitWorks"/>).</summary>
    public class PitWorksTests
    {
        const float Size = 8_000f;
        const string Rock = "aggregates";
        static readonly SiteOutput Quarry = new SiteOutput(43_800, 876_000);

        /// <summary>A quarry's plot with a yard to the street at +z, and a town drawn by a test.</summary>
        sealed class Town : IPitSurroundings
        {
            public PitFrame Frame;
            public Func<float, float, bool> Free = (x, z) => true;
            public bool Unknown;
            public int Asked;
            public long Money = 1_000_000_00, Paid;

            public bool FrameOf(MapPoint at, out PitFrame frame)
            {
                frame = Frame;
                return true;
            }

            public Func<float, float, bool> FreeLand(MapPoint at, float minX, float minZ, float maxX, float maxZ, float depthM) => Unknown ? null : (x, z) =>
            {
                Asked++;
                return Free(x, z);
            };
            public long LandMoney(string resource, MapPoint at) => Money;

            public void BuyLand(string resource, MapPoint at, long cents)
            {
                Paid += cents;
                Money -= cents;
            }
        }

        sealed class Pit
        {
            public ResourceDeposits Deposits;
            public FlatGround Ground = new FlatGround(1001, 8f);
            public ExtractionPermits Permits = new ExtractionPermits();
            public PitBook Book = new PitBook();
            public Town Town = new Town();
            public MapPoint At;

            /// <param name="rock">Where there is limestone; salt and clay elsewhere. Null: everywhere.</param>
            public Pit(int permitM = 300, float halfWidth = 40f, float halfDepth = 50f, float yard = 30f, Func<float, float, bool> rock = null)
            {
                Deposits = new ResourceDeposits(new GeologyModel(3, 0f, (x, z) => rock == null || rock(x, z) ? GeologyUnit.Limestone : GeologyUnit.SaltFlat, (x, z) => FlatGround.Y), new NumberLayerSet(0f, 0f, Size, Size, 8f));
                At = new MapPoint(4_000, 4_000);
                Town.Frame = new PitFrame(new Rect2(new float2(At.X, At.Z), new float2(0f, 1f), new float2(halfWidth, halfDepth)), yard);
                if (permitM > 0) Permits.Grant(Rock, At, permitM, 0);
            }

            public PitWorks Works => new PitWorks(Deposits, Ground, Permits, Book, Town);

            /// <summary>Works some days, each day's haul as ExtractOutputs asks for it.</summary>
            public double Work(int days, double tonnes, SiteOutput? output = null)
            {
                double got = 0;
                PitWorks works = Works;
                for (int day = 0; day < days; day++)
                {
                    if (works.Remaining(Rock, At, 8_000, output ?? Quarry) > 0) got += works.Haulage(Rock, At, 8_000, tonnes, output ?? Quarry);
                }

                return got;
            }

            public double Taken()
            {
                double sum = 0;
                foreach (ResourceKind kind in ResourceDeposits.ForIndustryResource(Rock))
                {
                    NumberLayer layer = Deposits.Extracted(kind);
                    if (layer.IsEmpty) continue;
                    for (int j = 0; j < layer.CellsZ; j++)
                    for (int i = 0; i < layer.CellsX; i++)
                        sum += layer.Get(i, j);
                }

                return sum;
            }

            /// <summary>Every sample of the ground.</summary>
            public void Each(Action<float, float> sample)
            {
                for (int j = 0; j < 1001; j++)
                for (int i = 0; i < 1001; i++)
                    sample(i * 8f, j * 8f);
            }

            /// <summary>Surveys the ground round the quarry, with this much doubt.</summary>
            public void Survey(float radius, int uncertaintyPermille)
            {
                foreach (ResourceKind kind in ResourceDeposits.ForIndustryResource(Rock))
                {
                    foreach ((int i, int j) in Deposits.CellsAround(At.X, At.Z, radius)) Deposits.RecordSurvey(kind, i, j, uncertaintyPermille);
                }
            }

            public void EachDug(Action<float, float, float> dug)
            {
                for (int j = 0; j < 1001; j++)
                for (int i = 0; i < 1001; i++)
                    if (Ground.Delta(i, j) < 0f) dug(i * 8f, j * 8f, -Ground.Delta(i, j));
            }
        }

        [Test]
        public void TheDistanceFieldIsExact()
        {
            var random = new System.Random(7);
            const int w = 23, h = 17;
            var marked = new bool[w * h];
            for (int n = 0; n < marked.Length; n++) marked[n] = random.Next(12) == 0;
            float[] field = DistanceField.To(marked, w, h, 2f);
            for (int n = 0; n < marked.Length; n++)
            {
                double best = double.PositiveInfinity;
                for (int m = 0; m < marked.Length; m++)
                {
                    if (!marked[m]) continue;
                    double dx = n % w - m % w, dz = n / w - m / w;
                    best = Math.Min(best, Math.Sqrt(dx * dx + dz * dz) * 2.0);
                }

                Assert.That(field[n], Is.EqualTo(best).Within(1e-4), $"at {n % w}, {n / w}");
            }

            Assert.That(DistanceField.To(new bool[4], 2, 2, 1f), Is.All.EqualTo(float.PositiveInfinity));
        }

        [Test]
        public void AQuarryGrowsOverItsPermitAndBuysTheLand()
        {
            var pit = new Pit();
            double got = pit.Work(200, 2_000.0);
            Assert.That(got, Is.EqualTo(400_000.0).Within(1.0), "it has work for years");
            Assert.That(pit.Town.Paid, Is.GreaterThan(0L), "the land it spread to is bought");
            PitSite site = pit.Book.Find(Rock, pit.At);
            Assert.That(site.ReachM, Is.GreaterThan(0f));
            float farthest = 0f, strip = PitWorks.SafetyStripM;
            pit.EachDug((x, z, depth) =>
            {
                Assert.That(pit.Town.Frame.InYard(x, z), Is.False, "the yard stays level");
                float r = math.distance(new float2(x, z), new float2(pit.At.X, pit.At.Z));
                Assert.That(r, Is.LessThan(300f - strip), "a strip stays along the permit's edge");
                Assert.That(depth, Is.LessThanOrEqualTo(80f));
                Assert.That(site.Holds(x, z), Is.True, "only land it holds");
                farthest = Math.Max(farthest, r);
            });
            Assert.That(farthest, Is.GreaterThan(70f), "past its own plot");
        }

        [Test]
        public void WhatComesOutIsWhatTheHoleHeld()
        {
            var pit = new Pit();
            pit.Work(120, 2_000.0);
            PitSite site = pit.Book.Find(Rock, pit.At);
            Assert.That(pit.Taken(), Is.EqualTo(240_000.0 + site.LooseTonnes).Within(50.0), "the deposits lost what was hauled and what lies loose");
            Assert.That(pit.Taken(), Is.LessThanOrEqualTo(pit.Ground.Dug() * 2.6 + 1.0), "no more than the hole's volume of the heaviest stone");
        }

        [Test]
        public void ItNeverDigsUnderARoadNorBeyondIt()
        {
            var pit = new Pit();
            pit.Town.Free = (x, z) => Math.Abs(x - 4_080f) > 6f;   // a road across the permit
            pit.Work(3_000, 2_000.0);
            bool any = false;
            pit.EachDug((x, z, depth) =>
            {
                any = true;
                Assert.That(x, Is.LessThan(4_080f - 6f - PitWorks.SafetyStripM), "the road keeps its strip, and the land beyond it is not reached");
            });
            Assert.That(any, Is.True);
        }

        [TestCase(120f, 20f, TestName = "AWidePlotKeepsToItsLand")]
        [TestCase(18f, 110f, TestName = "ADeepPlotKeepsToItsLand")]
        [TestCase(25f, 25f, TestName = "ACornerPlotKeepsToItsLand")]
        public void PlotsOfEveryShapeKeepToTheirLand(float halfWidth, float halfDepth)
        {
            var pit = new Pit(halfWidth: halfWidth, halfDepth: halfDepth, yard: 15f);
            var plot = new Rect2(pit.Town.Frame.Plot.Centre, new float2(0f, 1f), pit.Town.Frame.Plot.HalfSize);
            // Streets on the plot's front and one side, and houses all round but at the back.
            pit.Town.Free = (x, z) => plot.Contains(new float2(x, z)) || z < 4_000f - halfDepth;
            pit.Work(400, 500.0);
            pit.EachDug((x, z, depth) => Assert.That(plot.Contains(new float2(x, z)) || z < 4_000f - halfDepth, Is.True));
            Assert.That(pit.Ground.Dug(), Is.GreaterThan(0.0), "it still finds room behind");
        }

        [Test]
        public void WithoutAPermitOrKnowledgeOfTheTownItStaysOnItsPlot()
        {
            foreach (bool unknown in new[] { false, true })
            {
                var pit = new Pit(permitM: unknown ? 300 : 0, halfWidth: 60f, halfDepth: 80f);
                pit.Town.Unknown = unknown;
                pit.Work(400, 500.0);
                pit.EachDug((x, z, depth) => Assert.That(pit.Town.Frame.Plot.Contains(new float2(x, z)), Is.True));
                Assert.That(pit.Ground.Dug(), Is.GreaterThan(0.0));
                Assert.That(pit.Town.Paid, Is.EqualTo(0L));
            }
        }

        [Test]
        public void WithoutMoneyItDoesNotSpread()
        {
            var pit = new Pit(halfWidth: 60f, halfDepth: 80f);
            pit.Town.Money = 0;
            pit.Work(400, 1_000.0);
            Assert.That(pit.Book.Find(Rock, pit.At).ReachM, Is.EqualTo(0f));
        }

        [Test]
        public void AWorkedOutPitIsKnownToBeSoAndDoesNotOpenAgain()
        {
            var small = new SiteOutput(20_000, 20_000);
            var pit = new Pit(permitM: 100);
            foreach (ResourceKind kind in ResourceDeposits.ForIndustryResource(Rock))
            {
                foreach ((int i, int j) in pit.Deposits.CellsAround(pit.At.X, pit.At.Z, 500f)) pit.Deposits.RecordSurvey(kind, i, j, 500);
            }

            Assert.That(pit.Works.Shows(Rock, pit.At, 8_000, 1_000.0), Is.True);
            pit.Work(3_000, 500.0, small);
            Assert.That(pit.Works.Remaining(Rock, pit.At, 8_000, small), Is.LessThan(20_000.0));
            Assert.That(pit.Works.Shows(Rock, pit.At, 8_000, 5 * small.StartYearTonnes), Is.False);
            pit.Deposits.CellOf(pit.At.X, pit.At.Z, out int ci, out int cj);
            Assert.That(pit.Deposits.UncertaintyAt(ResourceKind.Limestone, ci, cj), Is.EqualTo(0), "the pit saw the truth");
        }

        [Test]
        public void GroundFilledBackIsDugAsFillAndHoldsNoStone()
        {
            var pit = new Pit(permitM: 100);
            pit.Work(3_000, 500.0);
            double taken = pit.Taken();
            NumberLayer ever = PitBook.EverDug(pit.Deposits.Layers);
            PitRestorationPlan plan = OpenPits.PlanRestoration(pit.Ground, (i, j) => ever.Get(i, j), pit.At.X, pit.At.Z, 100f, PitRestoration.Fill, float.NaN);
            Assert.That(plan.Refusal, Is.Null);
            OpenPits.ApplyRestoration(pit.Ground, plan);
            Assert.That(pit.Ground.Dug(), Is.EqualTo(0.0));

            pit.Book.CloseIdle(null);
            Assert.That(pit.Book.Sites, Is.Empty, "its firm is gone, and the land with it");
            pit.Work(100, 500.0);
            Assert.That(pit.Taken(), Is.LessThan(taken * 1.02 + 1_000.0), "the stone does not come back with the fill");
        }

        [Test]
        public void AFullQuarryWithRockToSpareNeverSlowsBetweenBlasts()
        {
            var pit = new Pit(permitM: 800);
            pit.Town.Money = 100_000_000_00;
            // As large as makes the first look just enough for its year: farther out there is much more.
            double seen = new Pit(permitM: 800).Works.Remaining(Rock, pit.At, 8_000, new SiteOutput(1, 1));
            var quarry = new SiteOutput(seen / 20.0, seen / 1.01);
            PitWorks works = pit.Works;
            double day = quarry.FullYearTonnes / 365.0;
            for (int n = 0; n < 3 * PitWorks.BlastDays; n++)
            {
                Assert.That(works.Remaining(Rock, pit.At, 8_000, quarry), Is.GreaterThanOrEqualTo(quarry.FullYearTonnes), $"day {n}: a year of output is left");
                Assert.That(works.Haulage(Rock, pit.At, 8_000, day, quarry), Is.EqualTo(day).Within(1e-6));
            }
        }

        [Test]
        public void TheStampOfTheHolesFollowsTheGroundAlone()
        {
            var pit = new Pit(permitM: 100);
            NumberLayer ever = PitBook.EverDug(pit.Deposits.Layers);
            ulong Stamp() => PitBook.HolesStamp(ever, pit.Ground.Delta);
            Assert.That(Stamp(), Is.EqualTo(0UL));
            pit.Work(300, 500.0);
            ulong dug = Stamp();
            Assert.That(dug, Is.Not.EqualTo(0UL));

            pit.Ground.SetDelta(5, 5, -4f);
            Assert.That(Stamp(), Is.EqualTo(dug), "a ditch elsewhere is no pit");
            (int i, int j) = (-1, -1);
            for (int n = 0; n < 1001 * 1001 && i < 0; n++)
                if (PitBook.IsHole(ever.Get(n % 1001, n / 1001), pit.Ground.Delta(n % 1001, n / 1001))) (i, j) = (n % 1001, n / 1001);
            float was = pit.Ground.Delta(i, j);
            pit.Ground.SetDelta(i, j, was - 1f);
            Assert.That(Stamp(), Is.EqualTo(dug), "deeper is as much a hole");
            pit.Ground.SetDelta(i, j, 0f);
            Assert.That(Stamp(), Is.Not.EqualTo(dug), "one sample filled back");
            pit.Ground.SetDelta(i, j, was);
            Assert.That(Stamp(), Is.EqualTo(dug), "and open again");

            PitRestorationPlan plan = OpenPits.PlanRestoration(pit.Ground, (a, b) => ever.Get(a, b), pit.At.X, pit.At.Z, 100f, PitRestoration.Fill, float.NaN);
            OpenPits.ApplyRestoration(pit.Ground, plan);
            Assert.That(Stamp(), Is.EqualTo(0UL), "all filled back");
        }

        [Test]
        public void ASavedPitGoesOnExactlyAsItWas()
        {
            Pit Half()
            {
                var p = new Pit();
                p.Work(100, 1_500.0);
                return p;
            }

            Pit whole = Half(), saved = Half();
            using (var stream = new MemoryStream())
            {
                var w = new BinaryWriter(stream);
                saved.Book.Write(w);
                w.Flush();
                stream.Position = 0;
                saved.Book = PitBook.Read(new BinaryReader(stream));
                Assert.That(stream.Position, Is.EqualTo(stream.Length));
            }

            whole.Work(100, 1_500.0);
            saved.Work(100, 1_500.0);
            for (int j = 440; j < 560; j++)
            for (int i = 440; i < 560; i++)
                Assert.That(saved.Ground.Delta(i, j), Is.EqualTo(whole.Ground.Delta(i, j)));
            Assert.That(saved.Town.Paid, Is.EqualTo(whole.Town.Paid));
        }

        [Test]
        public void AnOldSavesPitIsFoundAndARoadCuttingIsNot()
        {
            var pit = new Pit();
            pit.Deposits.CellOf(4_000f, 4_000f, out int ci, out int cj);
            pit.Deposits.Extracted(ResourceKind.Limestone).Set(ci, cj, 50_000f);
            pit.Ground.SetDelta(500, 500, -20f);
            pit.Ground.SetDelta(510, 500, -5f);   // 80 m away
            PitBook book = PitBook.FromOlderSave();
            Assert.That(book.MigratePending, Is.True);
            book.Migrate(pit.Ground, pit.Deposits);
            Assert.That(book.MigratePending, Is.False);
            NumberLayer ever = PitBook.EverDug(pit.Deposits.Layers);
            Assert.That(ever.Get(500, 500), Is.EqualTo(20f));
            Assert.That(ever.Get(510, 500), Is.EqualTo(0f));
        }

        [Test]
        public void OnlyTheLandItBoughtIsHeld()
        {
            var pit = new Pit();
            Rect2 plot = pit.Town.Frame.Plot;
            bool Street(float x, float z) => Math.Abs(z - 4_070f) <= 8f;   // from edge to edge of the permit, past the gate
            pit.Town.Free = (x, z) => !Street(x, z);
            pit.Town.Money = 100_000_000_00;
            pit.Work(1_000, 2_500.0);
            PitSite site = pit.Book.Find(Rock, pit.At);
            Assert.That(site.ReachM, Is.GreaterThan(60f), "it has spread well past the street's distance");
            int held = 0;
            pit.Each((x, z) =>
            {
                if (!site.Holds(x, z) || plot.Contains(new float2(x, z))) return;
                held++;
                Assert.That(math.distance(new float2(x, z), new float2(pit.At.X, pit.At.Z)), Is.LessThanOrEqualTo(300f), "nothing outside the permit");
                Assert.That(z, Is.LessThan(4_062f), "neither the street nor the land across it");
            });
            Assert.That(site.Land.Count, Is.EqualTo(held));
            Assert.That(pit.Town.Paid, Is.EqualTo(held * 64L * PitWorks.LandCentsPerM2), "every square metre it holds is paid, once");
            pit.EachDug((x, z, depth) => Assert.That(site.Holds(x, z), Is.True));
        }

        [Test]
        public void AWorkingQuarryCarriesOnWhenItsPermitIsGivenUp()
        {
            Pit Quarry(bool givenUp)
            {
                var p = new Pit();
                p.Work(200, 2_000.0);
                if (givenUp)
                {
                    foreach (ExtractionPermit permit in new List<ExtractionPermit>(p.Permits.All)) p.Permits.Revoke(permit.Id);
                    using var stream = new MemoryStream();   // and it still knows after loading
                    p.Book.Write(new BinaryWriter(stream));
                    stream.Position = 0;
                    p.Book = PitBook.Read(new BinaryReader(stream));
                }

                return p;
            }

            Pit kept = Quarry(false), given = Quarry(true);
            Assert.That(kept.Book.Find(Rock, kept.At).Land.Count, Is.GreaterThan(0), "it had spread before");
            Assert.That(given.Work(400, 2_000.0), Is.EqualTo(kept.Work(400, 2_000.0)));
            Assert.That(given.Town.Paid, Is.EqualTo(kept.Town.Paid), "over the same land");
            Assert.That(given.Ground.Dug(), Is.EqualTo(kept.Ground.Dug()));

            Assert.That(new ExtractionSites(given.Deposits, given.Ground, given.Permits, given.Book, given.Town).Reaches(Rock, given.At, 8_000), Is.False, "but no new one opens");
        }

        [Test]
        public void AWiderPermitGivenLaterIsWorkedTooAlsoOnTheNearSide()
        {
            var pit = new Pit(permitM: 0);
            pit.Permits.Grant(Rock, new MapPoint(3_850, 4_000), 200, 0);   // to the west only
            pit.Town.Money = 100_000_000_00;
            pit.Work(1_500, 2_500.0);
            PitSite site = pit.Book.Find(Rock, pit.At);
            Assert.That(site.Holds(4_072f, 3_960f), Is.False);
            Assert.That(site.ReachM, Is.GreaterThan(100f));
            pit.Permits.Grant(Rock, new MapPoint(4_100, 4_000), 300, 1);
            pit.Work(1_500, 2_500.0);
            Assert.That(site.Holds(4_072f, 3_960f), Is.True, "nearer than it had reached on the other side, and bought now");
        }

        [Test]
        [Category(TestCategories.Slow)]
        public void NoLandIsBoughtForNothing()
        {
            bool HasRock(float x, float z) => x < 4_064f;
            var pit = new Pit(rock: HasRock);
            pit.Deposits.CellOf(4_200f, 4_000f, out int ci, out int cj);
            foreach (ResourceKind kind in ResourceDeposits.ForIndustryResource(Rock)) Assert.That(pit.Deposits.Original(kind, ci, cj), Is.EqualTo(0.0), "no stone in the east");
            pit.Town.Money = 1_000_000_000_00;
            pit.Work(12_000, 5_000.0);
            Assert.That(pit.Works.Remaining(Rock, pit.At, 8_000, Quarry), Is.LessThan(Quarry.StartYearTonnes), "worked out");
            PitSite site = pit.Book.Find(Rock, pit.At);
            float farthest = 0f;
            pit.Each((x, z) =>
            {
                if (site.Holds(x, z)) farthest = Math.Max(farthest, x);
            });
            Assert.That(farthest, Is.LessThan(4_064f + 60f), "the land without stone stays its owner's");
            long paid = pit.Town.Paid;
            pit.Work(200, 5_000.0);
            Assert.That(pit.Town.Paid, Is.LessThan(paid + 1_000_000_00), "and it does not spend itself bankrupt at the end");
        }

        [Test]
        public void AHugePermitIsNotLookedOverAllAtOnce()
        {
            var bare = new Pit(permitM: 3_000);
            Assert.That(bare.Works.Shows(Rock, bare.At, 8_000, 200_000.0), Is.False, "nothing surveyed");
            Assert.That(bare.Town.Asked, Is.EqualTo(0), "so nobody is asked about the town");

            // Hardly any rock under it: the plan is as wide as plans get.
            var pit = new Pit(permitM: 3_000, rock: (x, z) => math.distance(new float2(x, z), new float2(4_000f, 4_000f)) < 60f);
            var clock = System.Diagnostics.Stopwatch.StartNew();
            pit.Works.Remaining(Rock, pit.At, 8_000, new SiteOutput(1e9, 1e9));
            TestContext.WriteLine($"{pit.Town.Asked} questions, {clock.ElapsedMilliseconds} ms");
            Assert.That(pit.Town.Asked, Is.LessThan(500_000), "of the 1.8 million for the whole permit");

            var walled = new Pit(permitM: 3_000);
            walled.Town.Free = (x, z) => walled.Town.Frame.Plot.Contains(new float2(x, z), 20f);
            walled.Works.Remaining(Rock, walled.At, 8_000, new SiteOutput(1e9, 1e9));
            Assert.That(walled.Town.Asked, Is.LessThan(5_000), "a town beyond its street costs nothing");
        }

        [Test]
        public void ASurveyThatPromisedTooMuchDoesNotReopenAQuarry()
        {
            // The same ground surveyed with doubt gives some estimates above the truth and some below: take a place where it is above.
            var small = new SiteOutput(20_000, 20_000);
            for (int shift = 0; ; shift++)
            {
                Assert.That(shift, Is.LessThan(40), "somewhere a survey promises too much");
                var pit = new Pit(permitM: 100);
                pit.At = new MapPoint(4_000 - 64 * shift, 4_000);
                pit.Town.Frame = new PitFrame(new Rect2(new float2(pit.At.X, pit.At.Z), new float2(0f, 1f), pit.Town.Frame.Plot.HalfSize), 30f);
                pit.Permits.Grant(Rock, pit.At, 100, 0);
                pit.Survey(200f, 500);
                double shown = 0, there = 0;
                foreach (ResourceKind kind in ResourceDeposits.ForIndustryResource(Rock))
                {
                    foreach ((int i, int j) in pit.Deposits.CellsAround(pit.At.X, pit.At.Z, 90f))
                    {
                        shown += pit.Deposits.KnownOriginal(kind, i, j);
                        there += pit.Deposits.Original(kind, i, j);
                    }
                }

                if (shown < there * 1.1) continue;
                pit.Work(4_000, 500.0, small);
                Assert.That(pit.Works.Remaining(Rock, pit.At, 8_000, small), Is.LessThan(small.StartYearTonnes));
                pit.Book.CloseIdle(null);
                Assert.That(pit.Works.Shows(Rock, pit.At, 8_000, 5 * small.StartYearTonnes), Is.False);
                return;
            }
        }

        [Test]
        public void TwoPitsDoNotShareLand()
        {
            var pit = new Pit(permitM: 600);
            pit.Work(100, 3_000.0);
            var other = new MapPoint(4_160, 4_000);
            Rect2 plot = pit.Town.Frame.Plot;
            plot.Centre = new float2(other.X, other.Z);
            pit.Town.Frame = new PitFrame(plot, 30f);
            PitSite first = pit.Book.Find(Rock, pit.At);
            float reach = first.ReachM;
            var before = new Dictionary<(float, float), float>();
            pit.EachDug((x, z, d) => before[(x, z)] = d);
            for (int day = 0; day < 100; day++) pit.Works.Haulage(Rock, other, 8_000, 2_000.0, Quarry);
            pit.EachDug((x, z, d) =>
            {
                if (first.Holds(x, z)) Assert.That(before.TryGetValue((x, z), out float was) && was == d, Is.True, "the second leaves the first one's land alone");
            });
            Assert.That(first.ReachM, Is.EqualTo(reach));
        }
    }
}
