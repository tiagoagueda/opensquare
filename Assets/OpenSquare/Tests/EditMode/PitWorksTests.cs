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
            public long Money = 1_000_000_00, Paid;

            public bool FrameOf(MapPoint at, out PitFrame frame)
            {
                frame = Frame;
                return true;
            }

            public Func<float, float, bool> FreeLand(MapPoint at, float minX, float minZ, float maxX, float maxZ, float depthM) => Unknown ? null : Free;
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

            public Pit(int permitM = 300, float halfWidth = 40f, float halfDepth = 50f, float yard = 30f)
            {
                Deposits = new ResourceDeposits(new GeologyModel(3, 0f, (x, z) => GeologyUnit.Limestone, (x, z) => FlatGround.Y), new NumberLayerSet(0f, 0f, Size, Size, 8f));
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
