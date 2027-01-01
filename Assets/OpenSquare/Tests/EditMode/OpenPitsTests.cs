using System;
using NUnit.Framework;
using OpenSquare.Core.Geology;
using OpenSquare.Core.Terrain;

namespace OpenSquare.Tests
{
    /// <summary>The shape of open pits and restoring them (issues #135 and #1811, <see cref="OpenPits"/>).</summary>
    public class OpenPitsTests
    {
        [Test]
        public void TheWallsStepDownInBenches()
        {
            Assert.That(OpenPits.WallDepth("aggregates", 0f), Is.EqualTo(0f), "nothing at the rim");
            Assert.That(OpenPits.WallDepth("aggregates", 5f), Is.EqualTo(10f).Within(1e-4f), "a face rises over half the bench");
            Assert.That(OpenPits.WallDepth("aggregates", 8f), Is.EqualTo(10f).Within(1e-4f), "then the bench is flat");
            Assert.That(OpenPits.WallDepth("aggregates", 40f), Is.EqualTo(40f).Within(1e-3f), "1:1 overall");
            Assert.That(OpenPits.WallDepth("clay", 40f), Is.EqualTo(20f).Within(1e-3f), "clay stands at 2:1");
            float last = 0f;
            for (float inset = 0f; inset < 100f; inset += 0.7f)
            {
                float d = OpenPits.WallDepth("aggregates", inset);
                Assert.That(d, Is.GreaterThanOrEqualTo(last));
                last = d;
            }

            Assert.That(OpenPits.IsOpenPit("aggregates") && OpenPits.IsOpenPit("clay"));
            Assert.That(OpenPits.IsOpenPit("metal_ore") || OpenPits.IsOpenPit("oil_gas"), Is.False, "mines and wells leave the ground alone");
        }

        /// <summary>A round bowl dug by a pit, 1:1 walls, 60 m deep at most.</summary>
        static FlatGround Bowl(out Func<int, int, float> everDug, float cx = 400f, float cz = 400f, float radius = 100f)
        {
            var g = new FlatGround(101, 8f);
            var ever = new float[101 * 101];
            for (int j = 0; j < 101; j++)
            {
                for (int i = 0; i < 101; i++)
                {
                    float dx = i * 8f - cx, dz = j * 8f - cz;
                    float depth = Math.Min(60f, radius - (float)Math.Sqrt(dx * dx + dz * dz));
                    if (depth <= 0f) continue;
                    g.SetDelta(i, j, -depth);
                    ever[j * 101 + i] = depth;
                }
            }

            everDug = (i, j) => ever[j * 101 + i];
            return g;
        }

        [Test]
        public void AWorkedOutPitIsFilledLandscapedOrFlooded()
        {
            const float cx = 400f, cz = 400f, search = 50f;
            Assert.That(OpenPits.PlanRestoration(new FlatGround(101, 8f), (i, j) => 0f, cx, cz, search, PitRestoration.Fill, float.NaN).Refusal, Is.Not.Null, "nothing was dug");

            FlatGround fill = Bowl(out Func<int, int, float> ever);
            double dug = fill.Dug();
            PitRestorationPlan plan = OpenPits.PlanRestoration(fill, ever, cx + 120f, cz, search, PitRestoration.Fill, float.NaN);
            Assert.That(plan.Refusal, Is.Null, "the pit is found from just outside it");
            Assert.That(plan.FillCubicMetres, Is.EqualTo(dug).Within(1.0), "all of it, not only what lies within the search");
            Assert.That(plan.CostCents, Is.GreaterThan(OpenPits.RestorationSetUpCents + (long)(dug * OpenPits.FillCentsPerCubicMetre) - 100));
            Assert.That(OpenPits.PlanRestoration(fill, ever, cx, cz, search, PitRestoration.Fill, float.NaN, free: true).CostCents, Is.EqualTo(0L));
            OpenPits.ApplyRestoration(fill, plan);
            Assert.That(fill.Dug(), Is.EqualTo(0.0), "back to the original ground");
            Assert.That(OpenPits.Outline(fill, ever, cx, cz, search), Is.Empty, "a pit filled back is none any more");

            FlatGround landscape = Bowl(out ever);
            PitRestorationPlan soft = OpenPits.PlanRestoration(landscape, ever, cx, cz, search, PitRestoration.Landscape, float.NaN);
            Assert.That(soft.FillCubicMetres, Is.GreaterThan(0.0).And.LessThan(dug));
            Assert.That(soft.CostCents, Is.LessThan(plan.CostCents), "cheaper than backfilling");
            OpenPits.ApplyRestoration(landscape, soft);
            Assert.That(landscape.Dug(), Is.GreaterThan(0.0), "a hollow is left");
            Assert.That(-landscape.Lowest(), Is.LessThanOrEqualTo(108f / OpenPits.RestoredBatter), "walls at 1:3");

            FlatGround lake = Bowl(out ever);
            const float floor = FlatGround.Y - 60f;
            Assert.That(OpenPits.PlanRestoration(lake, ever, cx, cz, search, PitRestoration.Lake, floor - 5f).Refusal, Is.Not.Null, "a pit above the water table stays dry");
            PitRestorationPlan wet = OpenPits.PlanRestoration(lake, ever, cx, cz, search, PitRestoration.Lake, floor + 10f);
            Assert.That(wet.Refusal, Is.Null);
            Assert.That(wet.LakeLevel, Is.EqualTo(floor + 10f));
            Assert.That(OpenPits.PlanRestoration(lake, ever, cx, cz, search, PitRestoration.Lake, FlatGround.Y + 50f).LakeLevel,
                Is.EqualTo(FlatGround.Y - OpenPits.LakeFreeboard), "it never overtops the rim");
            int id = OpenPits.ApplyRestoration(lake, wet);
            Assert.That(id, Is.GreaterThan(0));
            Assert.That(lake.Water.Get(id).Kind, Is.EqualTo(WaterBodyKind.Basin));
            Assert.That(lake.Water.SurfaceAt(50, 50), Is.EqualTo(floor + 10f).Within(1e-3f), "the pit floods to the table");
        }

        [Test]
        public void ARoadCuttingAndACanalBesideAPitAreNotFilled()
        {
            FlatGround g = Bowl(out Func<int, int, float> ever);
            for (int j = 0; j < 101; j++)
            {
                g.SetDelta(64, j, -6f);   // a road cutting right beside the pit
                g.SetDelta(36, j, -4f);   // and a canal on the other side
            }

            PitRestorationPlan plan = OpenPits.PlanRestoration(g, ever, 400f, 400f, 50f, PitRestoration.Fill, float.NaN);
            OpenPits.ApplyRestoration(g, plan);
            Assert.That(g.Delta(50, 50), Is.EqualTo(0f));
            Assert.That(g.Delta(64, 50), Is.EqualTo(-6f), "the road keeps its cutting");
            Assert.That(g.Delta(36, 50), Is.EqualTo(-4f), "the canal keeps its bed");
            Assert.That(OpenPits.PlanRestoration(g, ever, 512f, 400f, 50f, PitRestoration.Fill, float.NaN).Refusal, Is.Not.Null, "a cutting is no pit");
        }

        [Test]
        public void WhatStandsInAPitKeepsItsGround()
        {
            FlatGround g = Bowl(out Func<int, int, float> ever);
            bool Road(float x, float z) => Math.Abs(x - 400f) < 5f;
            PitRestorationPlan plan = OpenPits.PlanRestoration(g, ever, 400f, 400f, 50f, PitRestoration.Fill, float.NaN, stands: Road);
            OpenPits.ApplyRestoration(g, plan);
            Assert.That(g.Delta(50, 50), Is.EqualTo(-60f), "the ground under the road stays");
            Assert.That(g.Delta(54, 50), Is.EqualTo(0f), "beside it the pit is filled");
            Assert.That(OpenPits.PlanRestoration(Bowl(out ever), ever, 400f, 400f, 50f, PitRestoration.Lake, FlatGround.Y, stands: Road).Refusal, Is.Not.Null, "no road is flooded");
            Assert.That(OpenPits.PlanRestoration(Bowl(out ever), ever, 400f, 400f, 50f, PitRestoration.Fill, float.NaN, stands: (x, z) => true).Refusal, Is.Not.Null);
        }

        [Test]
        public void APitAtTheMapsEdgeIsFilledWhole()
        {
            FlatGround g = Bowl(out Func<int, int, float> ever, 0f, 0f);
            foreach (PitRestoration method in new[] { PitRestoration.Lake, PitRestoration.Fill })
            {
                PitRestorationPlan plan = OpenPits.PlanRestoration(g, ever, 10f, 10f, 50f, method, FlatGround.Y);
                Assert.That(plan.Refusal, Is.Null);
                if (method == PitRestoration.Fill) OpenPits.ApplyRestoration(g, plan);
            }

            Assert.That(g.Dug(), Is.EqualTo(0.0));
        }
    }
}
