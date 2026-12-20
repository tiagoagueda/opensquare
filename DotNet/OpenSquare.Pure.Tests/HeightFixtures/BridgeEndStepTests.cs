using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Osm;
using OpenSquare.Core.Terrain;
using OpenSquare.Tests.JunctionFixtures;
using Unity.Mathematics;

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

        /// <summary>As far as a road's embankments reach (Terraformer.MaxEmbankmentWidth), metres.</summary>
        const float Slopes = 45f;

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

        /// <summary>The fixture's ground once all its roads' beds are graded into it, kept from each other or not.</summary>
        static Ground Graded(string name, double half, bool kept, out ImportHeightPlan plan, out List<KeptBeds.Strip> roads)
        {
            var fixture = new HeightFixture(name);
            Assert.That(ImportHeightPlan.PlanWhole(fixture.Streets.Pieces, fixture.Rules), Is.GreaterThan(0));
            plan = ImportHeightPlan.Make(fixture.Streets.Pieces, fixture.Rules);
            roads = plan.Beds.Select(b => new KeptBeds.Strip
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
            foreach (KeptBeds.Strip road in roads) ground.Grade(road, kept ? Beside(road, road, roads) : null);
            return ground;
        }

        /// <summary>What grading <paramref name="own"/> leaves alone: all roads but <paramref name="self"/>.</summary>
        static KeptBeds Beside(KeptBeds.Strip own, KeptBeds.Strip self, List<KeptBeds.Strip> roads, float slopes = 0f)
        {
            var keep = new KeptBeds(own, slopes);
            foreach (KeptBeds.Strip other in roads.Where(r => r != self)) keep.Add(other);
            return keep;
        }

        /// <summary>The steps at the fixture's structure ends, worst first, its roads' ground kept from each other or not.</summary>
        static List<(double Step, string Where)> Steps(string name, double half, bool kept)
        {
            Ground ground = Graded(name, half, kept, out ImportHeightPlan plan, out List<KeptBeds.Strip> roads);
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

        /// <summary>A road's edge may be this far off its middle's height, metres: a curve on a slope, read between samples 2 m apart.</summary>
        const double MostAtAnEdge = 0.8;

        /// <summary>
        /// How far below or above its own line each road on the ground is drawn at its two edges (<see cref="MotorwayRibbons"/>),
        /// worst first: near a fork a road is laid aside, and beside a bridge's abutment the ground falls away there. Aside: drawn
        /// past the bed along its own line. Alone: no other road's bed within a sample of the ground there.
        /// </summary>
        static List<(double Drop, string Where, bool Aside, bool Alone)> EdgeDrops(string name, double half, bool drawnBeds)
        {
            Ground ground = Graded(name, half, kept: true, out ImportHeightPlan plan, out List<KeptBeds.Strip> roads);
            ImportedJunction junction = ImportedJunction.Of("../Heights/" + name);
            MotorwayRibbons ribbons = MotorwayRibbonFixtureTests.Lay(junction, out int[] pieceOf);
            var bedOf = new int[ribbons.Pieces.Count];
            var wayOf = new long[ribbons.Pieces.Count];
            for (int i = 0; i < pieceOf.Length; i++)
            {
                if (pieceOf[i] < 0) continue;
                OsmStreetPiece piece = junction.SegmentPiece[i];
                wayOf[pieceOf[i]] = piece.WayId;
                bedOf[pieceOf[i]] = plan.Beds.ToList().FindIndex(b => b.Piece.WayId == piece.WayId && b.Piece.Edge == piece.Edge && b.Piece.Index == piece.Index);
            }

            if (drawnBeds)
            {
                // As RoadNetworkEditor.GradeDrawnBeds does once the import's last road stands.
                var drawn = new List<(KeptBeds.Strip Strip, KeptBeds.Strip Self)>();
                foreach (MotorwayRibbons.DrawnBed bed in ribbons.DrawnBeds())
                {
                    if (bedOf[bed.Piece] < 0 || !bed.Middle.All(m => ground.Holds(m.x, m.y))) continue;
                    KeptBeds.Strip self = roads[bedOf[bed.Piece]];
                    drawn.Add((bed.Strip((x, z) => (float)ground.At(x, z), self.Link), self));
                }

                foreach ((KeptBeds.Strip strip, KeptBeds.Strip self) in drawn)
                {
                    KeptBeds keep = Beside(strip, self, roads, Slopes);
                    foreach ((KeptBeds.Strip other, KeptBeds.Strip of) in drawn.Where(d => d.Self != self)) keep.Add(other);
                    ground.Grade(strip, keep);
                }
            }

            var drops = new List<(double, string, bool, bool)>();
            for (int p = 0; p < ribbons.Pieces.Count; p++)
            {
                MotorwayRibbons.Ribbon ribbon = ribbons.Ribbons[p];
                if (ribbon == null || bedOf[p] < 0 || ribbons.Pieces[p].OffGround) continue;
                for (int k = 0; k < ribbon.From.Length; k++)
                {
                    float2 own = ribbon.From[k];
                    if (!ground.Holds(own.x, own.y)) continue;
                    foreach (int side in new[] { -1, 1 })
                    {
                        float2 edge = ribbon.Lay(own + ribbon.FromRight[k] * (side * ribbons.Pieces[p].Section.HalfWidth));
                        if (ribbon.Cuts.Any(c => c.Beyond(edge) < 0f)) continue;
                        bool aside = side * math.dot(edge - own, ribbon.FromRight[k]) > ribbons.Pieces[p].Section.HalfWidth + MotorwayRibbons.BedSlack;
                        bool alone = roads.All(r => r == roads[bedOf[p]] || Distance(r, edge) > r.HalfWidth + KeptBeds.Margin + Cell * 1.5);
                        drops.Add((ground.At(edge.x, edge.y) - ground.At(own.x, own.y), $"way {wayOf[p]} at ({own.x:0}, {own.y:0}), drawn to ({edge.x:0.0}, {edge.y:0.0})", aside, alone));
                    }
                }
            }

            return drops.OrderByDescending(d => Math.Abs(d.Item1)).ToList();
        }

        /// <summary>How far a place is from a road's line.</summary>
        static double Distance(KeptBeds.Strip road, float2 p)
        {
            double best = double.MaxValue;
            for (int k = 1; k < road.X.Length; k++)
            {
                float2 a = new float2(road.X[k - 1], road.Z[k - 1]), d = new float2(road.X[k], road.Z[k]) - a;
                float t = math.saturate(math.dot(p - a, d) / math.max(1e-6f, math.lengthsq(d)));
                best = Math.Min(best, math.distance(p, a + d * t));
            }

            return best;
        }

        [TestCase("ends-sacavem-ic2", 350)]
        [TestCase("ends-almada-ponte", 350)]
        [TestCase("steep-a1-alverca", 400)]
        public void ARoadLaidAsideAtAForkStaysOnItsBed(string name, double half)
        {
            // An edge near another road's bed may lie on that road's ground instead: left out here, but there are no more of those than before.
            var before = EdgeDrops(name, half, drawnBeds: false);
            var after = EdgeDrops(name, half, drawnBeds: true);
            TestContext.WriteLine($"{name}: worst edge on its own beds' ground {before.First(Judged).Drop:0.00} m, {before.First(Judged).Where}; on the beds as drawn {after.First(Judged).Drop:0.00} m, {after.First(Judged).Where}");
            TestContext.WriteLine($"all edges over a metre off: {before.Count(d => Math.Abs(d.Drop) > 1)}, then {after.Count(d => Math.Abs(d.Drop) > 1)} of {after.Count}");
            Assert.That(Math.Abs(before.First(Judged).Drop), Is.GreaterThan(1.5), "the clip has a road that hangs down an embankment or lies in its side");
            Assert.That(after.Where(Judged).Where(d => Math.Abs(d.Drop) > MostAtAnEdge).Select(d => $"{d.Drop:0.00} m: {d.Where}"), Is.Empty);
            Assert.That(after.Count(d => Math.Abs(d.Drop) > 1), Is.LessThan(before.Count(d => Math.Abs(d.Drop) > 1)));

            static bool Judged((double Drop, string Where, bool Aside, bool Alone) d) => d.Aside && d.Alone;
        }
    }
}
