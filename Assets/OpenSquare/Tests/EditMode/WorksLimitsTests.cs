using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Geology;
using OpenSquare.Core.Terrain;

namespace OpenSquare.Tests
{
    /// <summary>The bounds of walls and canals (issue #1810, <see cref="WorksLimits"/>).</summary>
    public class WorksLimitsTests
    {
        static readonly (float x, float z)[] Line = { (0f, 0f), (200f, 0f) };

        [Test]
        public void AWallTheToolsCanDrawPassesAndABandWideAsTheMapDoesNot()
        {
            Assert.That(WorksLimits.Wall(Line, float.NaN, float.NaN, float.NaN), Is.Null, "the usual heights and band");
            Assert.That(WorksLimits.Wall(Line, 12f, 3f, 24f), Is.Null);
            Assert.That(WorksLimits.Wall(Line, 12f, 3f, 1e9f), Does.Contain("Band"));
            Assert.That(WorksLimits.Wall(Line, 12f, 3f, -1f), Does.Contain("Band"));
            Assert.That(WorksLimits.Wall(Line, 12f, 3f, float.PositiveInfinity), Does.Contain("Band"));
            Assert.That(WorksLimits.Wall(Line, 1e30f, 3f, 24f), Does.Contain("Top"));
            Assert.That(WorksLimits.Wall(Line, 12f, float.NegativeInfinity, 24f), Does.Contain("Foot"));
        }

        [Test]
        public void ALineTooLongTooFarOrOfTooManyPointsIsRefused()
        {
            Assert.That(WorksLimits.Wall(null, 1f, 1f, 1f), Does.Contain("missing"));
            Assert.That(WorksLimits.Wall(new[] { (0f, 0f), (30_000f, 0f) }, 1f, 1f, 1f), Does.Contain("Length"));
            Assert.That(WorksLimits.Canal(new[] { (0f, 0f), (30_000f, 0f) }, null, null), Is.Null, "a canal may be 50 km");
            Assert.That(WorksLimits.Canal(new[] { (0f, 0f), (60_000f, 0f) }, null, null), Does.Contain("Length"));
            Assert.That(WorksLimits.Wall(new[] { (0f, 0f), (float.NaN, 0f) }, 1f, 1f, 1f), Does.Contain("off any map"));
            Assert.That(WorksLimits.Wall(new[] { (1e9f, 0f), (1e9f, 1f) }, 1f, 1f, 1f), Does.Contain("off any map"));
            var many = Enumerable.Range(0, WaterworksDesign.MaxPoints + 1).Select(k => ((float)k, 0f)).ToArray();
            Assert.That(WorksLimits.Wall(many, 1f, 1f, 1f), Does.Contain("points"));
        }

        [Test]
        public void ACanalsWidthsAndDepthsKeepToItsLimits()
        {
            Assert.That(WorksLimits.Canal(Line, new[] { 10f }, new[] { 2f }), Is.Null);
            Assert.That(WorksLimits.Canal(Line, new[] { 5_000f }, new[] { 2f }), Does.Contain("Width"));
            Assert.That(WorksLimits.Canal(Line, new[] { 10f }, new[] { float.NaN }), Does.Contain("Depth"));
            Assert.That(WorksLimits.Canal(Line, new float[WaterworksDesign.MaxPoints + 1], null), Does.Contain("Width"));
        }

        [Test]
        public void ThePlacesAskedAboutAreTheLineAndBothItsEdges()
        {
            List<(float x, float z)> places = WorksLimits.Places(Line, (x, z) => 24f, (x, z) => 0f).ToList();
            Assert.That(places, Has.Member((0f, 0f)));
            Assert.That(places, Has.Member((200f, 0f)));
            Assert.That(places, Has.Member((100f, 0f)), "between the points too");
            Assert.That(places, Has.Member((0f, 24f)), "the left edge");
            Assert.That(places, Has.Member((200f, 24f)), "at the last point too");
            Assert.That(places.Any(p => p.z < 0f), Is.False, "the right side is left as it is");
            Assert.That(WorksLimits.Places(new[] { (0f, 0f), (float.NaN, 1f) }, null, null), Is.Empty);
        }

        /// <summary>Flat ground of 8 m samples.</summary>
        sealed class Flat : IPitGround
        {
            readonly Dictionary<(int, int), float> m_Delta = new Dictionary<(int, int), float>();
            public Flat(int samples) => SamplesX = SamplesZ = samples;
            public int SamplesX { get; }
            public int SamplesZ { get; }
            public float MinX => 0f;
            public float MinZ => 0f;
            public float CellSize { get; set; } = 8f;
            public float OriginalY(int i, int j) => 5f;
            public float Delta(int i, int j) => m_Delta.TryGetValue((i, j), out float d) ? d : 0f;
            public void SetDelta(int i, int j, float value) => m_Delta[(i, j)] = value;
            public void Commit(float minX, float minZ, float maxX, float maxZ) { }
            public PlayWater Water => null;
        }

        [Test]
        public void APlanOfAMapWideBandIsRefusedBeforeItWalksTheGround()
        {
            var g = new Flat(4096);
            WallPlan plan = Waterworks.PlanWall(g, null, WallKind.Retaining, null, new[] { 0f, 200f }, new[] { 800f, 800f }, 7f, 5f, true, 1e9f);
            Assert.That(plan.Reason, Does.Contain("too much ground"));
            Assert.That(plan.Changes, Is.Empty);
            g.CellSize = 0.5f;
            CanalPlan canal = Waterworks.PlanCanal(g, null, new[] { 0f, 4_000f }, new[] { 100f, 100f }, new[] { 200f }, new[] { 2f }, CanalBank.Earth, CanalUse.Drainage);
            Assert.That(canal.Reason, Does.Contain("too much ground"));
        }

        [Test]
        public void ASlantedLineTouchesTheSamplesWithinItsReachAndNoOthers()
        {
            // The row's narrowed walk (issue #1810) finds just what the whole box did.
            foreach ((float x, float z) end in new[] { (310f, 170f), (310f, 41f), (40f, 300f), (44f, 40.5f), (10f, 260f) })
            {
                float[] xs = { 40f, end.x }, zs = { 40f, end.z };
                var g = new Flat(64);
                WallPlan plan = Waterworks.PlanWall(g, null, WallKind.Retaining, RetainingType.Cantilever, xs, zs, 7f, 4f, true, 20f);
                if (Math.Abs(end.x - 40f) + Math.Abs(end.z - 40f) < 6f) continue; // shorter than a wall may be
                Assert.That(plan.Reason, Is.Null);
                var want = new List<(int, int)>();
                for (int j = 0; j < 64; j++)
                for (int i = 0; i < 64; i++)
                {
                    double dx = end.x - 40.0, dz = end.z - 40.0, px = i * 8.0 - 40.0, pz = j * 8.0 - 40.0;
                    double t = Math.Clamp((px * dx + pz * dz) / (dx * dx + dz * dz), 0.0, 1.0);
                    if (Math.Sqrt((px - t * dx) * (px - t * dx) + (pz - t * dz) * (pz - t * dz)) <= 20.0) want.Add((i, j));
                }

                Assert.That(plan.Changes.Select(c => (c.i, c.j)), Is.EqualTo(want), $"to {end}");
            }
        }
    }
}
