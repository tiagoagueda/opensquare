using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Roads.Osm;
using OpenSquare.Core.Terrain;

namespace OpenSquare.Tests.HeightFixtures
{
    /// <summary>
    /// The step between a road on the ground and the bridge, viaduct or tunnel it leads to (#1207), over every height
    /// fixture: all its roads are planned at once and their beds graded one after the other into a 2 m grid of ground, as
    /// the import grades them (<see cref="CorridorShape"/>, <see cref="KeptBeds"/>), then the ground is measured at each
    /// structure's end against the height the structure starts at. A road on the ground is drawn on that ground.
    /// </summary>
    public class BridgeEndStepTests
    {
        const double Cell = 2.0, Most = 0.2;

        sealed class Ground
        {
            readonly double m_Half;
            readonly int m_Side;
            readonly float[] m_Height;

            public Ground(HeightFixture fixture, double half)
            {
                m_Half = half;
                m_Side = (int)(2 * half / Cell) + 1;
                m_Height = new float[m_Side * m_Side];
                for (int j = 0; j < m_Side; j++)
                {
                    for (int i = 0; i < m_Side; i++) m_Height[j * m_Side + i] = (float)fixture.Ground(i * Cell - half, j * Cell - half);
                }
            }

            public bool Holds(double x, double z) => Math.Abs(x) < m_Half - 20 && Math.Abs(z) < m_Half - 20;

            public double At(double x, double z)
            {
                double u = (x + m_Half) / Cell, v = (z + m_Half) / Cell;
                int i = (int)u, j = (int)v;
                double fu = u - i, fv = v - j;
                int k = j * m_Side + i;
                return (m_Height[k] * (1 - fu) + m_Height[k + 1] * fu) * (1 - fv) + (m_Height[k + m_Side] * (1 - fu) + m_Height[k + m_Side + 1] * fu) * fv;
            }

            /// <summary>As Terraformer.GradeRoadBed grades a road on the ground into the detail layer.</summary>
            public void Grade(KeptBeds.Strip road, KeptBeds keep)
            {
                float flat = road.HalfWidth + 1f;
                double reach = flat + 45;
                var nearest = new Dictionary<int, (float Distance, float Past, float Across, float Level)>();
                int last = road.X.Length - 1;
                for (int k = 1; k <= last; k++)
                {
                    int i0 = Index(Math.Min(road.X[k - 1], road.X[k]) - reach), i1 = Index(Math.Max(road.X[k - 1], road.X[k]) + reach);
                    int j0 = Index(Math.Min(road.Z[k - 1], road.Z[k]) - reach), j1 = Index(Math.Max(road.Z[k - 1], road.Z[k]) + reach);
                    for (int j = j0; j <= j1; j++)
                    {
                        for (int i = i0; i <= i1; i++)
                        {
                            float d = CorridorShape.Locate((float)(i * Cell - m_Half), (float)(j * Cell - m_Half), road.X[k - 1], road.Z[k - 1], road.X[k], road.Z[k],
                                k == 1, k == last, out float t, out float past, out float across);
                            int at = j * m_Side + i;
                            if (d > reach || (nearest.TryGetValue(at, out var best) && best.Distance <= d)) continue;
                            nearest[at] = (d, past, across, road.Y[k - 1] + (road.Y[k] - road.Y[k - 1]) * t);
                        }
                    }
                }

                foreach (KeyValuePair<int, (float Distance, float Past, float Across, float Level)> cell in nearest)
                {
                    (float distance, float past, float across, float level) = cell.Value;
                    float ground = m_Height[cell.Key];
                    float graded = CorridorShape.Height(ground, level, CorridorShape.Slack(distance, across, past, flat), false, 0f);
                    float x = (float)(cell.Key % m_Side * Cell - m_Half), z = (float)(cell.Key / m_Side * Cell - m_Half);
                    if (keep != null) graded = keep.Height(x, z, ground, graded, past > KeptBeds.Seam ? float.MaxValue : past > 0f ? across : distance);
                    m_Height[cell.Key] = graded;
                }
            }

            int Index(double v) => Math.Max(0, Math.Min(m_Side - 1, (int)Math.Round((v + m_Half) / Cell)));
        }

        /// <summary>The steps at the fixture's structure ends, worst first, its roads' ground kept from each other or not.</summary>
        static List<(double Step, string Where)> Steps(string name, double half, bool kept)
        {
            var fixture = new HeightFixture(name);
            Assert.That(ImportHeightPlan.PlanWhole(fixture.Streets.Pieces, fixture.Rules), Is.GreaterThan(0));
            ImportHeightPlan plan = ImportHeightPlan.Make(fixture.Streets.Pieces, fixture.Rules);
            List<KeptBeds.Strip> roads = plan.Beds.Select(b => new KeptBeds.Strip
            {
                X = Array.ConvertAll(b.X, v => (float)v),
                Y = Array.ConvertAll(b.Height, v => (float)v),
                Z = Array.ConvertAll(b.Z, v => (float)v),
                HalfWidth = fixture.HalfWidth(b.Piece),
                Link = fixture.IsLink(b.Piece),
                StructureAtStart = b.StructureAtStart,
                StructureAtEnd = b.StructureAtEnd,
            }).ToList();

            var ground = new Ground(fixture, half);
            foreach (KeptBeds.Strip road in roads)
            {
                KeptBeds keep = null;
                if (kept)
                {
                    keep = new KeptBeds(road);
                    foreach (KeptBeds.Strip other in roads.Where(r => r != road)) keep.Add(other);
                }

                ground.Grade(road, keep);
            }

            var steps = new List<(double, string)>();
            for (int b = 0; b < roads.Count; b++)
            {
                KeptBeds.Strip road = roads[b];
                int last = road.X.Length - 1;
                if (road.StructureAtStart) Measure(0);
                if (road.StructureAtEnd) Measure(last);

                void Measure(int k)
                {
                    if (!ground.Holds(road.X[k], road.Z[k])) return;
                    steps.Add((Math.Abs(ground.At(road.X[k], road.Z[k]) - road.Y[k]), $"way {plan.Beds[b].Piece.WayId} at ({road.X[k]:0}, {road.Z[k]:0})"));
                }
            }

            return steps.OrderByDescending(s => s.Item1).ToList();
        }

        [TestCase("ends-sacavem-ic2", 350, 8)]
        [TestCase("ends-almada-ponte", 350, 8)]
        [TestCase("steep-a1-alverca", 400, 4)]
        public void NoRoadMeetsItsBridgeWithAStep(string name, double half, int least)
        {
            List<(double Step, string Where)> steps = Steps(name, half, kept: true);
            TestContext.WriteLine($"{name}: {steps.Count} ends, worst {steps[0].Step:0.00} m, {steps[0].Where}");
            Assert.That(steps, Has.Count.GreaterThanOrEqualTo(least), "the clip has structure ends");
            Assert.That(steps.Where(s => s.Step > Most).Select(s => $"{s.Step:0.00} m: {s.Where}"), Is.Empty);
        }

        [TestCase("ends-sacavem-ic2", 350)]
        [TestCase("ends-almada-ponte", 350)]
        public void WithoutKeptBedsALaterRoadDigsAnothersAway(string name, double half)
        {
            // What the fixtures are for: graded as before #1207, metres are missing at some of their bridges.
            List<(double Step, string Where)> steps = Steps(name, half, kept: false);
            TestContext.WriteLine($"{name}: {steps.Count(s => s.Step > Most)} of {steps.Count} ends over {Most} m, worst {steps[0].Step:0.00} m, {steps[0].Where}");
            Assert.That(steps[0].Step, Is.GreaterThan(2.0));
        }
    }
}
