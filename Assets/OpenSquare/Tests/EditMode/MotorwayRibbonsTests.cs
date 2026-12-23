using System;
using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Audit;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Roads.Osm;
using OpenSquare.Core.Setup;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Imported motorways and trunk roads laid as ribbons (#1250, #1251, <see cref="MotorwayRibbons"/>), without Unity:
    /// the pieces at a fork, a lane drop and a jog of the map's line end on the same points, the slip road keeps off the
    /// carriageway's lanes however short the pieces are, left-hand traffic is the mirror image, and other nodes keep
    /// their plates.
    /// </summary>
    public class MotorwayRibbonsTests
    {
        const float Lane = 3.5f;

        /// <summary>Two roads' edges count as one where they are this near, metres.</summary>
        const float Same = 0.01f;

        static CrossSection Road(int lanes, bool link = false, float shoulder = 2.5f)
        {
            var strips = new List<LaneSpec>();
            if (!link) strips.Add(new LaneSpec(LaneType.Shoulder, LaneDirection.Both, 1f));
            for (int i = 0; i < lanes; i++) strips.Add(new LaneSpec(LaneType.Driving, LaneDirection.Forward, Lane));
            strips.Add(new LaneSpec(LaneType.Shoulder, LaneDirection.Both, link ? 1.5f : shoulder));
            return new CrossSection(OsmStreetSections.Id, "test", RoadClass.Motorway, (link ? 60f : 120f) / 3.6f, strips) { Link = link };
        }

        /// <summary>Builds a network of one-way pieces; <c>Left</c> mirrors it all (east for west) for left-hand traffic.</summary>
        sealed class Net
        {
            public readonly MotorwayRibbons Ribbons = new MotorwayRibbons();
            readonly bool m_Left;

            public Net(bool left = false)
            {
                m_Left = left;
                Ribbons.Side = left ? TrafficSide.Left : TrafficSide.Right;
            }

            public int Node(float x, float z, int others = 0)
            {
                Ribbons.Nodes.Add(new MotorwayRibbons.Node { Position = new float3(m_Left ? -x : x, 0f, z), Others = others });
                return Ribbons.Nodes.Count - 1;
            }

            public int Piece(int from, int to, CrossSection section)
            {
                Bezier3 curve = Bezier3.Line(Ribbons.Nodes[from].Position, Ribbons.Nodes[to].Position);
                Ribbons.Pieces.Add(new MotorwayRibbons.Piece { Start = from, End = to, Curve = curve, Length = curve.Length(), Section = m_Left ? section.Mirrored() : section });
                return Ribbons.Pieces.Count - 1;
            }
        }

        /// <summary>A piece's driving edges at one end as laid: left and right looking along it.</summary>
        static (float2 left, float2 right) EndEdges(MotorwayRibbons ribbons, int piece, bool atStart)
        {
            MotorwayRibbons.Ribbon r = ribbons.Ribbons[piece];
            CrossSection section = ribbons.Pieces[piece].Section;
            LaneTaper taper = atStart ? r.StartTaper : r.EndTaper;
            float low = float.MaxValue, high = float.MinValue;
            for (int i = 0; i < section.Lanes.Count; i++)
            {
                if (!LaneTaper.Moving(section.Lanes[i].Type)) continue;
                float2 e = taper != null ? taper.Target[i] : section.LaneEdges(i);
                low = math.min(low, e.x);
                high = math.max(high, e.y);
            }

            int k = atStart ? 0 : r.To.Length - 1;
            return (r.To[k] + r.ToRight[k] * low, r.To[k] + r.ToRight[k] * high);
        }

        /// <summary>Four lanes come up from the south; three go on and one leaves to the kerb side. The first pieces after the node are <paramref name="first"/> metres long.</summary>
        static Net Diverge(float first, out int stem, out int main, out int link, bool left = false)
        {
            var net = new Net(left);
            int south = net.Node(0f, -300f), node = net.Node(0f, 0f);
            stem = net.Piece(south, node, Road(4));
            int mainEnd = net.Node(0f, first), linkEnd = net.Node(first * 0.05f, first);
            main = net.Piece(node, mainEnd, Road(3));
            link = net.Piece(node, linkEnd, Road(1, link: true));
            int north = net.Node(0f, 400f), east = net.Node(20f, 300f);
            net.Piece(mainEnd, north, Road(3));
            net.Piece(linkEnd, east, Road(1, link: true));
            net.Ribbons.Solve();
            return net;
        }

        [TestCase(150f)]
        [TestCase(12f)]
        [TestCase(6f)]
        public void AtADivergeTheThreeRoadsShareTheirEdgesHoweverShortTheFirstPiecesAre(float first)
        {
            MotorwayRibbons ribbons = Diverge(first, out int stem, out int main, out int link).Ribbons;
            Assert.That(ribbons.Open[1], Is.True, "no plate");
            Assert.That(ribbons.Forks[1], Is.Not.Null);
            (float2 stemLeft, float2 stemRight) = EndEdges(ribbons, stem, false);
            (float2 mainLeft, float2 mainRight) = EndEdges(ribbons, main, true);
            (float2 linkLeft, float2 linkRight) = EndEdges(ribbons, link, true);
            Assert.That(math.distance(stemLeft, mainLeft), Is.LessThan(Same), "the edge away from the slip road runs on");
            Assert.That(math.distance(stemRight, linkRight), Is.LessThan(Same), "the slip road's outer edge starts on the single carriageway's");
            Assert.That(math.distance(mainRight, linkLeft), Is.LessThan(Same), "the slip road lies against the carriageway");
        }

        [TestCase(150f)]
        [TestCase(12f)]
        public void TheSlipRoadIsNotLaidOverTheCarriagewaysLanes(float first)
        {
            MotorwayRibbons ribbons = Diverge(first, out _, out int main, out int link).Ribbons;
            for (int piece = link; piece < ribbons.Pieces.Count; piece++)
            {
                if (!ribbons.Pieces[piece].Section.Link) continue;
                MotorwayRibbons.Ribbon r = ribbons.Ribbons[piece];
                for (int k = 0; k < r.To.Length; k++)
                {
                    if (r.To[k].y > first) break;
                    // Straight main along x = its laid centre: its right driving edge.
                    float2 at = r.To[k] - r.ToRight[k] * Lane * 0.5f;
                    float edge = EndEdges(ribbons, main, r.To[k].y < first * 0.5f).right.x;
                    if (at.x < edge - 0.05f) Assert.That(r.Cuts, Is.Not.Empty, "what would lie over a lane is cut away");
                }
            }

            foreach (MotorwayRibbons.Cut cut in ribbons.Ribbons[link].Cuts)
            {
                float2 edge = EndEdges(ribbons, main, true).right;
                Assert.That(cut.Beyond(edge + new float2(-1f, 1f)), Is.LessThan(0f), "over the carriageway: cut");
                Assert.That(cut.Beyond(edge + new float2(1f, 1f)), Is.GreaterThan(0f), "beside it: kept");
            }
        }

        [Test]
        public void TheSlipRoadEmergesFromTheEdgeWhereTheCarriagewayHasNoLaneForIt()
        {
            // Three lanes into three and a slip road: it starts at nothing and only ever goes outwards.
            var net = new Net();
            int south = net.Node(0f, -300f), node = net.Node(0f, 0f), north = net.Node(0f, 300f), east = net.Node(25f, 250f);
            net.Piece(south, node, Road(3));
            net.Piece(node, north, Road(3));
            int link = net.Piece(node, east, Road(1, link: true));
            net.Ribbons.Solve();
            MotorwayRibbons.Ribbon r = net.Ribbons.Ribbons[link];
            float last = float.MinValue;
            for (int k = 0; k < r.To.Length; k++)
            {
                float outer = (r.To[k] + r.ToRight[k] * Lane * 0.5f).x;
                Assert.That(outer, Is.GreaterThanOrEqualTo(math.max(last, Lane * 1.5f) - 0.03f));
                last = outer;
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ASlipRoadThatTurnsOffSharplySwingsOutWithoutANotch(bool left)
        {
            // 17 degrees off the carriageway right from the node, as where the turning lanes start at Sacavem (#1238).
            var net = new Net(left);
            int south = net.Node(0f, -300f), node = net.Node(0f, 0f);
            net.Piece(south, node, Road(3));
            net.Piece(node, net.Node(0f, 300f), Road(3));
            int link = net.Piece(node, net.Node(60f, 200f), Road(1, link: true));
            net.Ribbons.Solve();
            MotorwayRibbons.Ribbon r = net.Ribbons.Ribbons[link];
            float side = left ? -1f : 1f, heading = 0f;
            float2 last = r.To[0] + r.ToRight[0] * (side * Lane * 0.5f);
            for (int k = 1; k < r.To.Length; k++)
            {
                float2 outer = r.To[k] + r.ToRight[k] * (side * Lane * 0.5f), along = outer - last;
                float now = math.degrees(math.atan2(along.x * side, along.y));
                Assert.That(math.abs(now - heading), Is.LessThan(6.5f), $"the outer edge turns gently, {outer.y:0} m on");
                heading = now;
                last = outer;
            }

            int end = r.To.Length - 1;
            Assert.That(math.distance(r.To[end / 2], r.From[end / 2]), Is.LessThan(0.1f), "back on its own line");
        }

        [Test]
        public void AtAMergeTheEdgesMeetToo()
        {
            var net = new Net();
            int south = net.Node(0f, -300f), node = net.Node(0f, 0f), north = net.Node(0f, 300f), east = net.Node(20f, -250f);
            int main = net.Piece(south, node, Road(2)), stem = net.Piece(node, north, Road(3)), link = net.Piece(east, node, Road(1, link: true));
            net.Ribbons.Solve();
            (float2 stemLeft, float2 stemRight) = EndEdges(net.Ribbons, stem, true);
            (float2 mainLeft, float2 mainRight) = EndEdges(net.Ribbons, main, false);
            (float2 linkLeft, float2 linkRight) = EndEdges(net.Ribbons, link, false);
            Assert.That(math.distance(stemLeft, mainLeft), Is.LessThan(Same));
            Assert.That(math.distance(stemRight, linkRight), Is.LessThan(Same));
            Assert.That(math.distance(mainRight, linkLeft), Is.LessThan(Same));
            Assert.That(net.Ribbons.Forks[node].Diverge, Is.False);
        }

        [Test]
        public void ADroppedLaneEndsOnTheNextPiecesEdgesEvenBesideOtherStrips()
        {
            // The narrower piece has a pavement the wider one lacks: there was no taper at all, only bare asphalt.
            CrossSection one = Road(1, link: true);
            one.Lanes.Add(new LaneSpec(LaneType.Sidewalk, LaneDirection.Both, 2f));
            var net = new Net();
            int a = net.Node(0f, 0f), b = net.Node(0f, 70f), c = net.Node(0f, 200f);
            int wide = net.Piece(a, b, Road(3, link: true)), narrow = net.Piece(b, c, one);
            net.Ribbons.Solve();
            Assert.That(net.Ribbons.Open[b], Is.True);
            Assert.That(net.Ribbons.Ribbons[wide].EndTaper, Is.Not.Null);
            (float2 wideLeft, float2 wideRight) = EndEdges(net.Ribbons, wide, false);
            (float2 narrowLeft, float2 narrowRight) = EndEdges(net.Ribbons, narrow, true);
            Assert.That(math.distance(wideLeft, narrowLeft), Is.LessThan(Same));
            Assert.That(math.distance(wideRight, narrowRight), Is.LessThan(Same));
            float2[] pavement = net.Ribbons.Ribbons[narrow].StartTaper.Target;
            Assert.That(pavement[pavement.Length - 1].y - pavement[pavement.Length - 1].x, Is.EqualTo(0f).Within(1e-4f), "the pavement runs out to nothing");
        }

        [Test]
        public void AJogOfTheMapsLineIsSpreadOut()
        {
            // 2 m aside over 10 m, as maps have it where the lanes change.
            var net = new Net();
            int a = net.Node(0f, -200f), b = net.Node(0f, 0f), c = net.Node(2f, 10f), d = net.Node(2f, 210f);
            int[] run = { net.Piece(a, b, Road(4)), net.Piece(b, c, Road(4)), net.Piece(c, d, Road(4)) };
            net.Ribbons.Solve();
            float steepest = 0f, furthest = 0f;
            foreach (int piece in run)
            {
                MotorwayRibbons.Ribbon r = net.Ribbons.Ribbons[piece];
                for (int k = 1; k < r.To.Length; k++)
                {
                    float2 step = r.To[k] - r.To[k - 1];
                    steepest = math.max(steepest, math.abs(step.x / step.y));
                    furthest = math.max(furthest, math.distance(r.To[k], r.From[k]));
                }
            }

            Assert.That(steepest, Is.LessThan(0.06f), "1 in 5 on the map");
            Assert.That(furthest, Is.LessThan(1.2f), "and it stays near the map's line");
            Assert.That(net.Ribbons.Ribbons[run[0]].To[0].x, Is.EqualTo(0f).Within(1e-3f));
        }

        [Test]
        public void ARealBendStaysWhereItIs()
        {
            // A loop of 50 m radius in pieces of a quarter circle.
            var net = new Net();
            const float R = 50f, K = 0.5523f * R;
            int a = net.Node(0f, -100f), b = net.Node(0f, 0f), c = net.Node(R, R), d = net.Node(R + 100f, R);
            net.Piece(a, b, Road(1, link: true));
            int bend = net.Piece(b, c, Road(1, link: true));
            net.Piece(c, d, Road(1, link: true));
            MotorwayRibbons.Piece p = net.Ribbons.Pieces[bend];
            p.Curve = new Bezier3(new float3(0f, 0f, 0f), new float3(0f, 0f, K), new float3(R - K, 0f, R), new float3(R, 0f, R));
            p.Length = p.Curve.Length();
            net.Ribbons.Solve();
            MotorwayRibbons.Ribbon r = net.Ribbons.Ribbons[bend];
            for (int k = 0; k < r.To.Length; k++) Assert.That(math.distance(r.To[k], r.From[k]), Is.LessThan(0.8f));
        }

        [Test]
        public void LeftHandTrafficIsTheMirrorImage()
        {
            MotorwayRibbons right = Diverge(12f, out _, out _, out _).Ribbons, left = Diverge(12f, out _, out _, out _, left: true).Ribbons;
            Assert.That(left.Forks[1].Side, Is.EqualTo(-right.Forks[1].Side));
            for (int i = 0; i < right.Pieces.Count; i++)
            {
                MotorwayRibbons.Ribbon r = right.Ribbons[i], l = left.Ribbons[i];
                for (int k = 0; k < r.To.Length; k++)
                {
                    Assert.That(l.To[k].x, Is.EqualTo(-r.To[k].x).Within(2e-3f));
                    Assert.That(l.To[k].y, Is.EqualTo(r.To[k].y).Within(2e-3f));
                }
            }
        }

        [Test]
        public void APointOfTheEndsLineAcrossIsLaidOnTheLaidEnd()
        {
            MotorwayRibbons ribbons = Diverge(12f, out int stem, out int main, out _).Ribbons;
            foreach ((int piece, bool atStart) in new[] { (stem, false), (main, true), (main, false) })
            {
                MotorwayRibbons.Ribbon r = ribbons.Ribbons[piece];
                int k = atStart ? 0 : r.From.Length - 1;
                foreach (float across in new[] { -8f, -2f, 0f, 5f, 9f })
                {
                    Assert.That(math.distance(r.Lay(r.From[k] + r.FromRight[k] * across), r.To[k] + r.ToRight[k] * across), Is.LessThan(2e-3f));
                }
            }
        }

        [Test]
        public void NodesOfOneCrossroadsAreOneSurface()
        {
            var net = new Net();
            int a = net.Node(0f, 0f), b = net.Node(14f, 0f), far = net.Node(100f, 0f);
            int scrap = net.Piece(a, b, Road(2));
            net.Piece(b, far, Road(2));
            foreach (float x in new[] { 0f, 14f })
            {
                int at = x == 0f ? a : b;
                net.Piece(net.Node(x, -90f), at, Road(2));
                net.Piece(at, net.Node(x, 90f), Road(2));
            }

            net.Ribbons.Solve();
            Assert.That(net.Ribbons.Open[a] || net.Ribbons.Open[b], Is.False);
            Assert.That(net.Ribbons.Crossroads[a], Is.EqualTo(a));
            Assert.That(net.Ribbons.Crossroads[b], Is.EqualTo(a));
            Assert.That(net.Ribbons.Within(scrap), Is.True);
            Assert.That(net.Ribbons.Within(scrap + 1), Is.False);
            Assert.That(net.Ribbons.Crossroads[far], Is.EqualTo(-1));
        }

        [Test]
        public void ACrossroadsSurfaceIsNotLaidOverAVergeBesideTheRoad()
        {
            // Lumiar (#1238): the avenue has a 2 m grass verge on its right; the crossroads' surface covered it and stood out past the road's edge.
            var strips = new List<LaneSpec> { new LaneSpec(LaneType.Shoulder, LaneDirection.Both, 0.75f) };
            for (int i = 0; i < 4; i++) strips.Add(new LaneSpec(LaneType.Driving, LaneDirection.Forward, Lane));
            strips.Add(new LaneSpec(LaneType.Shoulder, LaneDirection.Both, 1.5f));
            strips.Add(new LaneSpec(LaneType.Sidewalk, LaneDirection.Both, 2f));
            var avenue = new CrossSection(OsmStreetSections.Id, "test", RoadClass.Trunk, 50f / 3.6f, strips);
            var net = new Net();
            int a = net.Node(0f, 0f), b = net.Node(14f, 0f);
            net.Piece(a, b, Road(2, link: true));
            net.Piece(net.Node(-100f, 0f), a, Road(2, link: true));
            net.Piece(net.Node(0f, 90f), a, Road(3));
            net.Piece(a, net.Node(0f, -90f), Road(3));
            net.Piece(net.Node(14f, -90f), b, avenue);
            net.Piece(b, net.Node(14f, 90f), avenue);
            net.Ribbons.Solve();
            Assert.That(net.Ribbons.Crossroads[b], Is.EqualTo(net.Ribbons.Crossroads[a]).And.Not.EqualTo(-1));
            float paved = 14f + avenue.CarriagewayEdges().y, most = float.MinValue;
            foreach (System.Numerics.Vector2 p in net.Ribbons.CrossroadsOutline(net.Ribbons.Crossroads[a])) most = math.max(most, p.X);
            Assert.That(most, Is.EqualTo(paved).Within(0.05f), "out to the paved edge, not over the verge");
        }

        [Test]
        public void TheCarriagewaysThroughACrossroadsKeepTheirLinesAcrossIt()
        {
            // Lumiar (#1238): a slip road crosses an avenue's two carriageways to the far one; the one surface over them had no paint.
            var net = new Net();
            int a = net.Node(0f, 0f), b = net.Node(14f, 0f);
            net.Piece(a, b, Road(2, link: true));
            net.Piece(net.Node(-100f, 0f), a, Road(2, link: true));
            int[] ways =
            {
                net.Piece(net.Node(0f, 90f), a, Road(3)), net.Piece(a, net.Node(0f, -90f), Road(3)),
                net.Piece(net.Node(14f, -90f), b, Road(4)), net.Piece(b, net.Node(14f, 90f), Road(4)),
            };
            // The junctions' trims, as the road editor sets them.
            foreach (int w in ways) net.Ribbons.Pieces[w].StartTrim = net.Ribbons.Pieces[w].EndTrim = 9f;
            net.Ribbons.Solve();
            int group = net.Ribbons.Crossroads[a];
            Assert.That(group, Is.Not.EqualTo(-1));
            List<MotorwayRibbons.CrossLine> lines = net.Ribbons.CrossroadsLines(group);
            Assert.That(lines.Count, Is.EqualTo(4 + 5), "each carriageway's edges and lane lines; nothing for the slip road across them");
            float2 edges = LaneTaper.DrivingEdges(Road(4));
            int solid = 0;
            foreach (MotorwayRibbons.CrossLine line in lines)
            {
                bool north = line.A.z > line.B.z; // the road at x = 0 runs south
                Assert.That(math.abs(line.A.x - line.B.x), Is.LessThan(0.01f), "straight on across");
                Assert.That(north ? line.A.z > 0f && line.B.z < 0f : line.A.z < 0f && line.B.z > 0f, Is.True, "from the road's end to where it goes on, over the surface");
                if (!line.Dashed) solid++;
                if (line.A.x > 7f) Assert.That(line.A.x, Is.GreaterThan(14f + edges.x - 0.01f).And.LessThan(14f + edges.y + 0.01f));
            }

            Assert.That(solid, Is.EqualTo(4), "the edge lines solid, the lines between lanes dashed");
        }

        [Test]
        public void ACarriagewayTurningThroughACrossroadsKeepsItsEdgesRoundTheTurn()
        {
            // Sacavem (#1238): a dual carriageway turns a hard corner from the east to the south past a little turning loop, all one surface;
            // its lane lines stopped at the surface's edge, then the surface stood out in a point past the turn and the turning loop's
            // edges ran across the carriageway. Now the carriageway's edges run round the turn, the surface follows them, and the other
            // road's paint stops at them.
            var net = new Net();
            int a = net.Node(0f, 0f), b = net.Node(-14.5f, 5.4f), c = net.Node(-14f, -8.3f);
            int west = net.Piece(net.Node(100f, 10f), a, Road(3));
            net.Piece(a, b, Road(3));
            net.Piece(b, c, Road(2));
            int south = net.Piece(c, net.Node(-10f, -110f), Road(2));
            net.Piece(c, a, Road(2));
            int north = net.Piece(net.Node(2f, -100f), a, Road(2));
            int east = net.Piece(a, net.Node(100f, -20f), Road(2));
            net.Ribbons.Solve();
            int group = net.Ribbons.Crossroads[a];
            Assert.That(group, Is.Not.EqualTo(-1));
            List<MotorwayRibbons.CrossLine> lines = net.Ribbons.CrossroadsLines(group);

            float2 Edge(int piece, bool atStart, bool left)
            {
                MotorwayRibbons.Piece p = net.Ribbons.Pieces[piece];
                float t = atStart ? 0f : 1f;
                float2 at = p.Curve.Position(t).xz, right = math.normalizesafe(p.Curve.Right(t).xz), edges = LaneTaper.DrivingEdges(p.Section);
                return at + right * (left ? edges.x : edges.y);
            }

            // The carriageway with the most lanes keeps both its edges round the turn, unbroken.
            var chains = new List<List<float2>>();
            foreach (bool left in new[] { true, false })
            {
                float2 start = Edge(west, false, left), end = Edge(south, true, left);
                var chain = new List<float2> { start };
                float2 at = start;
                for (int hops = 0; hops < 200; hops++)
                {
                    int next = lines.FindIndex(l => math.distance(l.A.xz, at) < 0.01f);
                    if (next < 0) break;
                    Assert.That(lines[next].Dashed, Is.False, "an edge line is solid");
                    at = lines[next].B.xz;
                    chain.Add(at);
                }

                Assert.That(math.distance(at, end), Is.LessThan(0.01f), $"the {(left ? "left" : "right")} edge runs on round the turn from {start} to {end}, but stops at {at}");
                chains.Add(chain);
            }

            // No other road's paint lies over its lanes: the one from the south turning east stops at its edge.
            var band = new List<float2>(chains[0]);
            for (int k = chains[1].Count - 1; k >= 0; k--) band.Add(chains[1][k]);
            bool InBand(float2 p)
            {
                bool inside = false;
                for (int i = 0, j = band.Count - 1; i < band.Count; j = i++)
                {
                    float2 u = band[i], v = band[j];
                    if (u.y > p.y != v.y > p.y && p.x < (v.x - u.x) * (p.y - u.y) / (v.y - u.y) + u.x) inside = !inside;
                }

                return inside;
            }

            bool OnChain(float2 p) => chains.Exists(chain => chain.Exists(q => math.distance(p, q) < 0.01f));
            int over = lines.FindAll(l => !(OnChain(l.A.xz) && OnChain(l.B.xz)) && InBand((l.A.xz + l.B.xz) * 0.5f)).Count;
            Assert.That(over, Is.EqualTo(0), "no line across the turning carriageway");
            Assert.That(lines.Exists(l => math.distance(l.A.xz, Edge(north, false, false)) < 0.01f), Is.True, "the road from the south keeps its outer edge round its own turn");

            // The surface is round on the outside of the turn, along its paved edge: it does not stand out in a point at the map's corner.
            float2 shoulder = new float2(1f, 2.5f);
            foreach (System.Numerics.Vector2 p in net.Ribbons.CrossroadsOutline(group))
            {
                var q = new float2(p.X, p.Y);
                if (q.x > -6f || q.y < -6f) continue;
                float near = float.MaxValue;
                foreach (List<float2> chain in chains)
                {
                    foreach (float2 point in chain) near = math.min(near, math.distance(point, q));
                }

                Assert.That(near, Is.LessThan(shoulder.y + 0.6f), $"the outline at {q} is no further out than the shoulder beyond the turn's edge");
            }

            Assert.That(lines.TrueForAll(l => !l.Dashed), Is.True, "no lane lines round a turn");
        }

        [Test]
        public void TheOutsideOfABendThroughACrossroadsIsRoundedNotCutOff()
        {
            // As at Sacavem (#1238): the road from the east goes through three nodes metres apart and away to the south; the outside
            // was cut straight from the one road's end to the other's, inside the corner where the road runs.
            var net = new Net();
            int a = net.Node(0f, 0f), b = net.Node(-14.5f, 5.4f), c = net.Node(-14f, -8.3f);
            net.Piece(net.Node(100f, 10f), a, Road(3));
            int first = net.Piece(a, b, Road(3)), second = net.Piece(b, c, Road(2));
            net.Piece(c, net.Node(-10f, -110f), Road(2));
            net.Piece(c, a, Road(2));
            net.Piece(net.Node(2f, -100f), a, Road(2));
            net.Piece(a, net.Node(100f, -20f), Road(2));
            net.Ribbons.Solve();
            Assert.That(net.Ribbons.Crossroads[b], Is.EqualTo(a));
            Assert.That(net.Ribbons.Within(first) && net.Ribbons.Within(second), Is.True);
            List<System.Numerics.Vector2> ring = net.Ribbons.CrossroadsOutline(a);
            // The middle node may lie off the surface: the carriageway turning through goes round one arc from the road in to the road
            // out, and the surface with it (ACarriagewayTurningThroughACrossroadsKeepsItsEdgesRoundTheTurn), cutting the map's sharp corner.
            for (int i = 0; i < ring.Count; i++)
            {
                System.Numerics.Vector2 p = ring[i], q = ring[(i + 1) % ring.Count], o = ring[(i + 2) % ring.Count], d = q - p, e = o - q;
                if (q.X > -8f || q.Y < -8f) continue;
                float turn = math.degrees(math.atan2(d.X * e.Y - d.Y * e.X, d.X * e.X + d.Y * e.Y));
                Assert.That(turn, Is.LessThan(45f), $"a rounded corner at {q.X:0},{q.Y:0}");
            }
        }

        /// <summary>How wide a piece's driving lanes are at a share of its length, tapers and all.</summary>
        static float WidthAt(MotorwayRibbons ribbons, int piece, float t)
        {
            MotorwayRibbons.Piece p = ribbons.Pieces[piece];
            MotorwayRibbons.Ribbon r = ribbons.Ribbons[piece];
            float s = t * p.Length, low = float.MaxValue, high = float.MinValue;
            for (int i = 0; i < p.Section.Lanes.Count; i++)
            {
                if (!LaneTaper.Moving(p.Section.Lanes[i].Type)) continue;
                float2 e = p.Section.LaneEdges(i);
                if (r.StartTaper != null && s <= r.StartTaperLength) e = r.StartTaper.At(i, e, s, r.StartTaperLength);
                else if (r.EndTaper != null && p.Length - s <= r.EndTaperLength) e = r.EndTaper.At(i, e, p.Length - s, r.EndTaperLength);
                low = math.min(low, e.x);
                high = math.max(high, e.y);
            }

            return high - low;
        }

        [TestCase(40f, false)]
        [TestCase(400f, true)]
        public void AnExtraLaneOverAShortStretchIsNotOpened(float length, bool opens)
        {
            var net = new Net();
            int a = net.Node(0f, -200f), b = net.Node(0f, 0f), c = net.Node(0f, length * 0.5f), d = net.Node(0f, length), e = net.Node(0f, length + 200f);
            net.Piece(a, b, Road(2));
            int first = net.Piece(b, c, Road(3)), second = net.Piece(c, d, Road(3));
            net.Piece(d, e, Road(2));
            net.Ribbons.Solve();
            float widest = 0f;
            for (int k = 0; k <= 20; k++) widest = math.max(widest, math.max(WidthAt(net.Ribbons, first, k / 20f), WidthAt(net.Ribbons, second, k / 20f)));
            Assert.That(widest, Is.EqualTo(opens ? 3f * Lane : 2f * Lane).Within(0.01f));
            Assert.That(WidthAt(net.Ribbons, first, 1f), Is.EqualTo(WidthAt(net.Ribbons, second, 0f)).Within(0.01f), "the same width on both sides of the node between");
        }

        [Test]
        public void ATaperRunsOnOverTheNextPieceWhereItsOwnIsShort()
        {
            var net = new Net();
            int a = net.Node(0f, -200f), b = net.Node(0f, 0f), c = net.Node(0f, 10f), d = net.Node(0f, 300f);
            net.Piece(a, b, Road(2));
            int first = net.Piece(b, c, Road(3)), second = net.Piece(c, d, Road(3));
            net.Ribbons.Solve();
            Assert.That(WidthAt(net.Ribbons, first, 0f), Is.EqualTo(2f * Lane).Within(0.01f));
            Assert.That(WidthAt(net.Ribbons, first, 1f), Is.LessThan(2.6f * Lane), "not a whole lane over ten metres");
            Assert.That(WidthAt(net.Ribbons, second, 0f), Is.EqualTo(WidthAt(net.Ribbons, first, 1f)).Within(0.01f));
            Assert.That(WidthAt(net.Ribbons, second, 1f), Is.EqualTo(3f * Lane).Within(0.01f));
        }

        [Test]
        public void TwoPiecesThatMeetAtACornerAreLaidRoundACurve()
        {
            var net = new Net();
            int a = net.Node(0f, -80f), b = net.Node(0f, 0f), c = net.Node(80f, 0f);
            int first = net.Piece(a, b, Road(1, link: true)), second = net.Piece(b, c, Road(1, link: true));
            net.Ribbons.Solve();
            Assert.That(net.Ribbons.Open[b], Is.True, "no plate");
            var line = new List<float2>(net.Ribbons.Ribbons[first].To);
            for (int k = 1; k < net.Ribbons.Ribbons[second].To.Length; k++) line.Add(net.Ribbons.Ribbons[second].To[k]);
            for (int k = 1; k < line.Count - 1; k++)
            {
                float2 u = math.normalize(line[k] - line[k - 1]), v = math.normalize(line[k + 1] - line[k]);
                float radius = math.distance(line[k - 1], line[k + 1]) * 0.5f / math.max(1e-4f, math.acos(math.clamp(math.dot(u, v), -1f, 1f)));
                Assert.That(radius, Is.GreaterThan(4f), $"a curve, not a corner, at {line[k]}");
            }

            Assert.That(math.distance(EndEdges(net.Ribbons, first, false).left, EndEdges(net.Ribbons, second, true).left), Is.LessThan(Same));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void OnlyASlipRoadTurnsBackOnItselfRoundACurve(bool link)
        {
            // 160 degrees off straight on: a slip road that turns back, or two carriageways side by side that end together.
            var net = new Net();
            float turn = math.radians(20f);
            int a = net.Node(0f, -80f), b = net.Node(0f, 0f), c = net.Node(80f * math.sin(turn), -80f * math.cos(turn));
            net.Piece(a, b, Road(1, link: link));
            net.Piece(b, c, Road(1, link: link));
            net.Ribbons.Solve();
            Assert.That(net.Ribbons.Open[b], Is.EqualTo(link));
        }

        [Test]
        public void ATightLoopOfShortPiecesStaysWhereTheMapHasIt()
        {
            // Three quarters of a circle of 22 m radius: looked at over 80 m it ended up pointing the way it began, was taken for
            // a straight road and smoothed metres off its line.
            var net = new Net();
            int last = net.Node(22f, -60f);
            var pieces = new List<int>();
            for (int k = 0; k <= 9; k++)
            {
                float turn = k * math.PI / 6f;
                int next = net.Node(22f * math.cos(turn), 22f * math.sin(turn));
                pieces.Add(net.Piece(last, next, Road(1, link: true)));
                last = next;
            }

            net.Ribbons.Solve();
            foreach (int piece in pieces)
            {
                MotorwayRibbons.Ribbon r = net.Ribbons.Ribbons[piece];
                if (r == null) continue;
                for (int k = 0; k < r.To.Length; k++) Assert.That(math.distance(r.To[k], r.From[k]), Is.LessThan(2f), $"piece {piece} at {r.From[k]}");
            }
        }

        static CrossSection BothWays() => new CrossSection(OsmStreetSections.Id, "test", RoadClass.Trunk, 60f / 3.6f, new List<LaneSpec>
        {
            new LaneSpec(LaneType.Shoulder, LaneDirection.Both, 1.5f), new LaneSpec(LaneType.Driving, LaneDirection.Backward, Lane),
            new LaneSpec(LaneType.Driving, LaneDirection.Forward, Lane), new LaneSpec(LaneType.Shoulder, LaneDirection.Both, 1.5f),
        }) { Link = true };

        [Test]
        public void OneWayRoadsRunIntoTheirOwnHalvesOfATwoWayRoad()
        {
            var net = new Net();
            int node = net.Node(0f, 0f), north = net.Node(0f, 150f), west = net.Node(-40f, -100f), east = net.Node(40f, -100f);
            int two = net.Piece(node, north, BothWays()), into = net.Piece(east, node, Road(1, link: true)), from = net.Piece(node, west, Road(1, link: true));
            net.Ribbons.Solve();
            Assert.That(MotorwayRibbons.IsTwoWay(BothWays()), Is.True);
            Assert.That(net.Ribbons.Open[node], Is.True, "no plate");
            (float2 left, float2 right) = EndEdges(net.Ribbons, two, true);
            Assert.That(math.distance(EndEdges(net.Ribbons, into, false).right, right), Is.LessThan(Same), "the road in on the lane that goes on");
            Assert.That(math.distance(EndEdges(net.Ribbons, from, true).right, left), Is.LessThan(Same), "the road out from the other lane");
        }

        [TestCase(false)]
        [TestCase(true)]
        public void AOneWayRoadWithMoreLanesThanItsHalfRunsIntoItWithoutAPlate(bool left)
        {
            // Strood (#1238): one lane each way splits into a one-lane road in and a two-lane road out onto a roundabout. The road
            // out opens from the half that leaves the node, beside the other half, and its extra lane from the kerb side of that.
            var net = new Net(left);
            int node = net.Node(0f, 0f), north = net.Node(0f, 150f), west = net.Node(-40f, -100f), east = net.Node(40f, -100f);
            int two = net.Piece(node, north, BothWays()), into = net.Piece(east, node, Road(1, link: true)), from = net.Piece(node, west, Road(2, link: true));
            net.Ribbons.Solve();
            MotorwayRibbons ribbons = net.Ribbons;
            Assert.That(ribbons.Open[node], Is.True, "no plate");
            (float2 twoLeft, float2 twoRight) = EndEdges(ribbons, two, true);
            float2 middle = (twoLeft + twoRight) * 0.5f;
            (float2 fromLeft, float2 fromRight) = EndEdges(ribbons, from, true);
            (float2 _, float2 intoRight) = EndEdges(ribbons, into, false);
            if (!left)
            {
                Assert.That(math.distance(intoRight, twoRight), Is.LessThan(Same), "the road in on the lane that goes on");
                Assert.That(math.distance(fromRight, twoLeft), Is.LessThan(Same), "the road out from the kerb of the other lane");
                Assert.That(math.distance(fromLeft, middle), Is.LessThan(Same), "and no wider than it at the node");
            }
            else
            {
                Assert.That(math.distance(fromLeft, twoRight), Is.LessThan(Same), "the road out from the kerb of the other lane");
                Assert.That(math.distance(fromRight, middle), Is.LessThan(Same), "and no wider than it at the node");
            }

            LaneTaper taper = ribbons.Ribbons[from].StartTaper;
            Assert.That(taper, Is.Not.Null);
            float wide = 0f;
            CrossSection laid = ribbons.Pieces[from].Section;
            for (int i = 0; i < laid.Lanes.Count; i++)
            {
                if (laid.Lanes[i].Type == LaneType.Driving) wide += taper.Target[i].y - taper.Target[i].x;
            }

            Assert.That(wide, Is.EqualTo(Lane).Within(Same), "two lanes in the width of one");
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ARingThatTurnsAwayFromAnExitGoingStraightOnIsAFork(bool left)
        {
            // The teardrop roundabout at Strood (#1238): the ring leaves the node 45 degrees left of the road in and curves on round,
            // in pieces of 13 m, where its exit goes straight on.
            var net = new Net(left);
            int south = net.Node(0f, -100f), node = net.Node(0f, 0f);
            int stem = net.Piece(south, node, Road(3, shoulder: 1f));
            const float radius = 25f;
            float2 centre = new float2(-1f, -1f) * (radius * 0.70710678f);
            int at = node, ring = -1;
            for (int i = 1; i <= 4; i++)
            {
                float angle = math.radians(45f + 30f * i);
                int next = net.Node(centre.x + radius * math.cos(angle), centre.y + radius * math.sin(angle));
                int piece = net.Piece(at, next, Road(2, shoulder: 1f));
                if (ring < 0) ring = piece;
                at = next;
            }

            int exit = net.Piece(node, net.Node(5f, 150f), Road(1, link: true));
            net.Ribbons.Solve();
            MotorwayRibbons ribbons = net.Ribbons;
            Assert.That(ribbons.Open[node], Is.True, "no plate");
            Assert.That(ribbons.Forks[node], Is.Not.Null);
            Assert.That(ribbons.Forks[node].MainPiece, Is.EqualTo(ring));
            Assert.That(ribbons.Forks[node].LinkPiece, Is.EqualTo(exit));
            (float2 stemLeft, float2 stemRight) = EndEdges(ribbons, stem, false);
            (float2 ringLeft, float2 ringRight) = EndEdges(ribbons, ring, true);
            (float2 exitLeft, float2 exitRight) = EndEdges(ribbons, exit, true);
            if (left) (stemLeft, stemRight, ringLeft, ringRight, exitLeft, exitRight) = (stemRight, stemLeft, ringRight, ringLeft, exitRight, exitLeft);
            Assert.That(math.distance(stemLeft, ringLeft), Is.LessThan(Same), "the ring's outer edge runs on");
            // Where the node's line across is oblique to the road in, the slip road is laid up to half a metre in from the edge
            // (as at Lumiar), and what lies over the ring's lanes is cut away.
            Assert.That(math.distance(ringRight, exitLeft), Is.LessThan(0.5f), "the exit beside the ring");
            float outwards = math.dot(exitRight - stemRight, math.normalizesafe(stemRight - stemLeft));
            Assert.That(outwards, Is.LessThan(Same), "the exit's outer edge starts no further out than the road's");
            Assert.That(outwards, Is.GreaterThan(-0.5f), "and at most a little within it");
        }

        [TestCase(false)]
        [TestCase(true)]
        public void OneWayRoadsSideBySideRunIntoOneWithoutAPlate(bool left)
        {
            // Lille (#1238): two, two and one lanes come up side by side into five.
            var net = new Net(left);
            int node = net.Node(0f, 0f), north = net.Node(0f, 300f);
            int stem = net.Piece(node, north, Road(5));
            int a = net.Piece(net.Node(-20f, -300f), node, Road(2)), b = net.Piece(net.Node(0f, -300f), node, Road(2)), c = net.Piece(net.Node(30f, -280f), node, Road(1, link: true));
            net.Ribbons.Solve();
            MotorwayRibbons ribbons = net.Ribbons;
            Assert.That(ribbons.Open[node], Is.True, "no plate");
            (float2 stemLeft, float2 stemRight) = EndEdges(ribbons, stem, true);
            (float2 aLeft, float2 aRight) = EndEdges(ribbons, a, false);
            (float2 bLeft, float2 bRight) = EndEdges(ribbons, b, false);
            (float2 cLeft, float2 cRight) = EndEdges(ribbons, c, false);
            if (left) (a, c, aLeft, aRight, cLeft, cRight) = (c, a, cLeft, cRight, aLeft, aRight);
            Assert.That(math.distance(aLeft, stemLeft), Is.LessThan(Same), "the leftmost road on the left edge");
            Assert.That(math.distance(aRight, bLeft), Is.LessThan(Same), "side by side");
            Assert.That(math.distance(bRight, cLeft), Is.LessThan(Same), "side by side");
            Assert.That(math.distance(cRight, stemRight), Is.LessThan(Same), "the rightmost road on the right edge");
        }

        /// <summary>A landmark's deck as the motorway viaduct has it: three lanes each way, a reserve between, its own lanes and not the import's.</summary>
        static CrossSection LandmarkDeck()
        {
            var strips = new List<LaneSpec> { new LaneSpec(LaneType.Shoulder, LaneDirection.Both, 2.2f) };
            for (int i = 0; i < 3; i++) strips.Add(new LaneSpec(LaneType.Driving, LaneDirection.Backward, Lane));
            strips.Add(new LaneSpec(LaneType.Shoulder, LaneDirection.Both, 0.5f));
            strips.Add(new LaneSpec(LaneType.Median, LaneDirection.Both, 2.6f));
            strips.Add(new LaneSpec(LaneType.Shoulder, LaneDirection.Both, 0.5f));
            for (int i = 0; i < 3; i++) strips.Add(new LaneSpec(LaneType.Driving, LaneDirection.Forward, Lane));
            strips.Add(new LaneSpec(LaneType.Shoulder, LaneDirection.Both, 2.2f));
            return new CrossSection("test.landmark", "test", RoadClass.Motorway, 120f / 3.6f, strips);
        }

        [TestCase(3, true, 0f)]
        [TestCase(3, false, 0f)]
        [TestCase(4, true, 0f)]
        [TestCase(2, true, 0f)]
        [TestCase(3, true, 25f)]
        [TestCase(3, false, 25f)]
        public void EachCarriagewayRunsOnToItsOwnHalfOfALandmarksDeck(int lanes, bool deckStartsHere, float aside)
        {
            // Both carriageways end at the one node where the bridge's deck begins; the deck is a model and stays where it is.
            var net = new Net();
            int node = net.Node(0f, 0f), far = net.Node(0f, 300f), west = net.Node(aside - 12f, -150f), east = net.Node(aside + 12f, -150f);
            CrossSection section = LandmarkDeck();
            int deck = deckStartsHere ? net.Piece(node, far, section) : net.Piece(far, node, section);
            net.Ribbons.Pieces[deck].Fixed = net.Ribbons.Pieces[deck].Deck = net.Ribbons.Pieces[deck].OffGround = true;
            int north = net.Piece(east, node, Road(lanes)), south = net.Piece(node, west, Road(lanes));
            net.Ribbons.Solve();

            Assert.That(net.Ribbons.Open[node], Is.True, "no plate narrowing onto the deck");
            MotorwayRibbons.Ribbon still = net.Ribbons.Ribbons[deck];
            if (still != null)
            {
                Assert.That(still.StartTaper, Is.Null, "the deck's lanes are its model's");
                Assert.That(still.EndTaper, Is.Null);
                for (int k = 0; k < still.To.Length; k++) Assert.That(math.distance(still.To[k], still.From[k]), Is.LessThan(0.01f), "the deck stays");
            }

            // On the deck, going north: its right half's lanes from 1.8 m to 1.8 m + three lanes east of the middle, the other half's the same west of it.
            float inner = 1.3f + 0.5f, outer = inner + 3f * Lane, off = 0.5f * (lanes - 3) * Lane;
            (float2 left, float2 right) = EndEdges(net.Ribbons, north, false);
            Assert.That(math.distance(left, new float2(inner - off, 0f)), Is.LessThan(Same), $"northbound, inner edge: {left}");
            Assert.That(math.distance(right, new float2(outer + off, 0f)), Is.LessThan(Same), $"northbound, outer edge: {right}");
            (left, right) = EndEdges(net.Ribbons, south, true);
            Assert.That(math.distance(left, new float2(-inner + off, 0f)), Is.LessThan(Same), $"southbound, inner edge: {left}");
            Assert.That(math.distance(right, new float2(-outer - off, 0f)), Is.LessThan(Same), $"southbound, outer edge: {right}");
        }

        [Test]
        public void ASlipRoadLeavingBesideItsCarriagewayAtALandmarksDeckOpensOutOfItsEdge()
        {
            // Sacavem: the bridge the deck stands for has the slip road leave on it, so the import starts it at the deck's end beside
            // the carriageway. The node had four roads and kept a plate with a notch in it; now the slip road opens out of the edge.
            var net = new Net();
            int node = net.Node(0f, 0f), far = net.Node(0f, 300f), west = net.Node(-8f, -200f), east = net.Node(8f, -200f), loop = net.Node(-60f, -150f);
            int deck = net.Piece(node, far, LandmarkDeck());
            net.Ribbons.Pieces[deck].Fixed = net.Ribbons.Pieces[deck].Deck = net.Ribbons.Pieces[deck].OffGround = true;
            int north = net.Piece(east, node, Road(3)), south = net.Piece(node, west, Road(3)), slip = net.Piece(node, loop, Road(1, link: true));
            net.Ribbons.Solve();

            Assert.That(net.Ribbons.Open[node], Is.True, "no plate");
            (float2 left, float2 right) = EndEdges(net.Ribbons, south, true);
            float inner = 1.3f + 0.5f, outer = inner + 3f * Lane;
            Assert.That(math.distance(right, new float2(-outer, 0f)), Is.LessThan(Same), $"the carriageway on its half: {right}");
            (float2 slipLeft, float2 slipRight) = EndEdges(net.Ribbons, slip, true);
            Assert.That(math.distance(slipLeft, right), Is.LessThan(Same), $"the slip road starts on the carriageway's outer edge: {slipLeft}");
            Assert.That(math.distance(slipRight, right), Is.LessThan(Same), $"and as wide as nothing: {slipRight}");
            MotorwayRibbons.Ribbon r = net.Ribbons.Ribbons[slip];
            for (int k = 1; k < r.To.Length; k++) Assert.That(r.To[k].x, Is.LessThan(-outer + 0.3f), $"the slip road never lies over the carriageway, at {r.To[k]}");
        }

        [TestCase(false, false)]
        [TestCase(true, false)]
        [TestCase(false, true)]
        [TestCase(true, true)]
        public void SlipRoadsThatComeTogetherOnALandmarksDeckEachOpenOutOfTheCarriagewaysEdge(bool left, bool leaving)
        {
            // Sacavem, the Vasco da Gama Bridge's north viaduct: two slip roads come up to one collector lane on the bridge, which
            // joins the carriageway further on. The deck has no such lane, so the import ends both at the deck's end beside the
            // carriageway: five roads at one node. The second slip road was taken for no join at all, and the node kept a plate with
            // jagged edges and no markings on it.
            var net = new Net(left);
            int node = net.Node(0f, 0f), far = net.Node(0f, 300f), west = net.Node(-8f, -200f), east = net.Node(8f, -200f);
            float side = leaving ? -1f : 1f;
            int loop = net.Node(side * 45f, -160f), ramp = net.Node(side * 110f, -140f);
            int deck = net.Piece(node, far, LandmarkDeck());
            net.Ribbons.Pieces[deck].Fixed = net.Ribbons.Pieces[deck].Deck = net.Ribbons.Pieces[deck].OffGround = true;
            int north = net.Piece(east, node, Road(3)), south = net.Piece(node, west, Road(3));
            int first = leaving ? net.Piece(node, loop, Road(1, link: true)) : net.Piece(loop, node, Road(1, link: true));
            int second = leaving ? net.Piece(node, ramp, Road(1, link: true)) : net.Piece(ramp, node, Road(1, link: true));
            net.Ribbons.Solve();

            Assert.That(net.Ribbons.Open[node], Is.True, "no plate");
            float X(float2 p) => left ? -p.x : p.x;
            float inner = 1.3f + 0.5f, outer = inner + 3f * Lane;
            (float2 l, float2 r) = EndEdges(net.Ribbons, leaving ? south : north, leaving);
            float2 edge = left ? l : r;   // the carriageway's outer edge: its right looking along it, its left where traffic keeps left
            Assert.That(X(edge) * side, Is.EqualTo(outer).Within(Same), $"the carriageway on its half of the deck: {edge}");
            foreach (int slip in new[] { first, second })
            {
                (float2 slipLeft, float2 slipRight) = EndEdges(net.Ribbons, slip, leaving);
                Assert.That(math.distance(slipLeft, edge), Is.LessThan(Same), $"slip road {slip} begins on the carriageway's outer edge: {slipLeft}");
                Assert.That(math.distance(slipRight, edge), Is.LessThan(Same), $"and as wide as nothing: {slipRight}");
                MotorwayRibbons.Ribbon ribbon = net.Ribbons.Ribbons[slip];
                for (int k = 0; k < ribbon.To.Length; k++)
                {
                    if (math.length(ribbon.To[k]) < 0.5f) continue;
                    Assert.That(X(ribbon.To[k]) * side, Is.GreaterThan(outer - 0.3f), $"slip road {slip} never lies over the carriageway, at {ribbon.To[k]}");
                }
            }

            // The two part as the map has them: 40 m from the deck they are a lane and its shoulders apart.
            MotorwayRibbons.Ribbon a = net.Ribbons.Ribbons[first], b = net.Ribbons.Ribbons[second];
            float least = float.MaxValue;
            foreach (float2 p in a.To)
            {
                if (math.length(p) < 40f) continue;
                foreach (float2 q in b.To) least = math.min(least, math.distance(p, q));
            }

            Assert.That(least, Is.GreaterThan(Lane + 3f), "the slip roads lie apart");
        }

        [Test]
        public void ACarriagewayGoesStraightOntoALandmarksDeckWithoutWindingInToTheMiddleFirst()
        {
            // The import bends the last piece over from the map's line, 8 m east of the deck's middle, to the node in the middle. Led out
            // over 28 m only, it swung in towards the middle and out again; now it sags by 1.4 m at most, from the smoothing of the line before.
            var net = new Net();
            int node = net.Node(0f, 0f), far = net.Node(0f, 300f), before = net.Node(8f, -86f), south = net.Node(8f, -300f);
            int deck = net.Piece(node, far, LandmarkDeck());
            net.Ribbons.Pieces[deck].Fixed = net.Ribbons.Pieces[deck].Deck = net.Ribbons.Pieces[deck].OffGround = true;
            int last = net.Piece(before, node, Road(3)), first = net.Piece(south, before, Road(3));
            var bent = new Bezier3(new float3(8f, 0f, -86f), new float3(8f, 0f, -57f), new float3(0f, 0f, -29f), float3.zero);
            net.Ribbons.Pieces[last].Curve = bent;
            net.Ribbons.Pieces[last].Length = bent.Length();
            net.Ribbons.Solve();

            foreach (int piece in new[] { first, last })
            {
                MotorwayRibbons.Ribbon r = net.Ribbons.Ribbons[piece];
                (float2 left, float2 right) = EndEdges(net.Ribbons, last, false);
                float aim = 0.5f * (left.x + right.x);
                float2 driving = LaneTaper.DrivingEdges(net.Ribbons.Pieces[piece].Section);
                for (int k = 0; k < r.To.Length; k++)
                {
                    float middle = (r.To[k] + r.ToRight[k] * (0.5f * (driving.x + driving.y))).x;
                    Assert.That(middle, Is.GreaterThan(aim - 2f).And.LessThan(8f + 1.3f), $"piece {piece} at {r.To[k].y}");
                }
            }
        }

        [TestCase(40f)]
        [TestCase(70f)]
        public void ACarriagewayGoesStraightOntoALandmarksDeckWhereASlipRoadJoinsItShortlyBefore(float before)
        {
            // Sacavem: a slip road joins the carriageway 40 m before the deck. The import bends that last piece over from the map's line,
            // 8 m east of the deck's middle, to the node in the middle; led out over 0.6 of it, as next to any fork, it swung in to the
            // middle and out again, a V in its outer edge where the deck begins.
            var net = new Net();
            int node = net.Node(0f, 0f), far = net.Node(0f, 300f), merge = net.Node(8f, -before), south = net.Node(8f, -300f), loop = net.Node(40f, -before - 150f);
            int deck = net.Piece(node, far, LandmarkDeck());
            net.Ribbons.Pieces[deck].Fixed = net.Ribbons.Pieces[deck].Deck = net.Ribbons.Pieces[deck].OffGround = true;
            int last = net.Piece(merge, node, Road(3));
            net.Piece(south, merge, Road(3));
            net.Piece(loop, merge, Road(1, link: true));
            var bent = new Bezier3(new float3(8f, 0f, -before), new float3(8f, 0f, -before * 2f / 3f), new float3(0f, 0f, -before / 3f), float3.zero);
            net.Ribbons.Pieces[last].Curve = bent;
            net.Ribbons.Pieces[last].Length = bent.Length();
            net.Ribbons.Solve();

            Assert.That(net.Ribbons.Open[node], Is.True, "no plate at the deck");
            // From the fork, the carriageway goes on out to its half of the deck; it does not first turn in towards the deck's middle.
            MotorwayRibbons.Ribbon r = net.Ribbons.Ribbons[last];
            float2 driving = LaneTaper.DrivingEdges(net.Ribbons.Pieces[last].Section);
            float Middle(int k) => (r.To[k] + r.ToRight[k] * (0.5f * (driving.x + driving.y))).x;
            float atFork = Middle(0);
            for (int k = 1; k < r.To.Length; k++) Assert.That(Middle(k), Is.GreaterThan(atFork - 1f), $"no V: the carriageway winds in at {r.To[k]}");
            (float2 left, float2 right) = EndEdges(net.Ribbons, last, false);
            Assert.That(right.x, Is.EqualTo(1.8f + 3f * Lane).Within(Same), "and it ends on its half of the deck");
        }

        /// <summary>A piece's outer edges (all its strips) at one point as laid: offsets left and right of its own line, and that line.</summary>
        static (float2 at, float2 right, float left, float rightEdge) Laid(MotorwayRibbons ribbons, int piece, float z)
        {
            MotorwayRibbons.Piece p = ribbons.Pieces[piece];
            float low = float.MaxValue, high = float.MinValue;
            for (int i = 0; i < p.Section.Lanes.Count; i++)
            {
                float2 e = p.Section.LaneEdges(i);
                low = math.min(low, e.x);
                high = math.max(high, e.y);
            }

            MotorwayRibbons.Ribbon r = ribbons.Ribbons[piece];
            if (r == null) return (p.Curve.Position(math.unlerp(p.Curve.A.z, p.Curve.D.z, z)).xz, new float2(1f, 0f), low, high);
            int best = 0;
            for (int k = 1; k < r.To.Length; k++) if (math.abs(r.To[k].y - z) < math.abs(r.To[best].y - z)) best = k;
            return (r.To[best], r.ToRight[best], low, high);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ASlipRoadBesideACarriagewayIsKeptClearOfItButNotMovedOntoARampOnItsOtherSide(bool ramp)
        {
            // Lumiar: a slip road on the ground runs beside a carriageway, meeting it nowhere near, laid a metre over its edge; its wall
            // stood in the carriageway's roadway. It is moved aside, eased in and out, to leave a gap between their edges; but not onto
            // a ramp beside it on its other side, where there is no room.
            var net = new Net();
            CrossSection main = Road(3), slip = Road(2, link: true);
            float overlap = 1f;
            float apart = -LeftEdge(slip) + RightEdge(main) - overlap;
            int south = net.Node(0f, -300f, others: 1), middle = net.Node(0f, 0f), north = net.Node(0f, 300f, others: 1);
            int carriageway = net.Piece(south, middle, main);
            net.Piece(middle, north, main);
            int s0 = net.Node(apart, -150f, others: 1), s1 = net.Node(apart, 0f), s2 = net.Node(apart, 150f, others: 1);
            int slipRoad = net.Piece(s0, s1, slip);
            net.Piece(s1, s2, slip);
            int other = -1;
            float rampAt = apart + RightEdge(slip) + 0.6f - LeftEdge(slip);
            if (ramp)
            {
                int r0 = net.Node(rampAt, -250f, others: 1), r1 = net.Node(rampAt, 250f, others: 1);
                other = net.Piece(r0, r1, slip);
            }

            net.Ribbons.Solve();

            // Halfway along the slip road's first piece, 75 m from its start: well clear of the carriageway, or as far as the ramp lets it.
            var cw = Laid(net.Ribbons, carriageway, -75f);
            var s = Laid(net.Ribbons, slipRoad, -75f);
            float gap = (s.at.x + s.left) - (cw.at.x + cw.rightEdge);
            if (!ramp)
            {
                Assert.That(gap, Is.GreaterThanOrEqualTo(0.45f), "a gap between the slip road's edge and the carriageway's");
                return;
            }

            var o = Laid(net.Ribbons, other, -75f);
            float room = (o.at.x + o.left) - (s.at.x + s.rightEdge);
            Assert.That(room, Is.GreaterThanOrEqualTo(0.5f - Same), "moved towards the ramp beside it no nearer than the gap kept");
            Assert.That(gap, Is.GreaterThan(-overlap + 0.05f), "but moved aside as far as the room lets it");

            float LeftEdge(CrossSection section)
            {
                float low = float.MaxValue;
                for (int i = 0; i < section.Lanes.Count; i++) low = math.min(low, section.LaneEdges(i).x);
                return low;
            }

            float RightEdge(CrossSection section)
            {
                float high = float.MinValue;
                for (int i = 0; i < section.Lanes.Count; i++) high = math.max(high, section.LaneEdges(i).y);
                return high;
            }
        }

        [Test]
        public void ASlipRoadsShortLastPieceDoesNotPutItOnTheWrongSide()
        {
            // The stem turns left after the merge and the slip road's last piece is ten metres long: across the stem, the
            // carriageway's point 30 m back lay further right than the slip road's 10 m back, though the slip road is on the right.
            float2 Away(float degrees) => new float2(math.sin(math.radians(degrees)), math.cos(math.radians(degrees)));
            MotorwayForks.Arm Arm(float degrees, float ahead, CrossSection section) => new MotorwayForks.Arm { Direction = Away(degrees), Ahead = Away(degrees) * ahead, Section = section };
            var arms = new[]
            {
                Arm(180f, 30f, Road(3).Reversed()), Arm(170f, 10f, Road(1, link: true).Reversed()), Arm(-25f, 30f, Road(4)),
            };
            MotorwayForks.Fork fork = MotorwayForks.Classify(arms, TrafficSide.Right);
            Assert.That(fork.Kind, Is.EqualTo(MotorwayForks.ForkKind.Merge));
            Assert.That(fork.LinkOnRight, Is.True);
        }

        [Test]
        public void ANodeWithAnotherRoadKeepsItsPlateAndItsPlace()
        {
            var net = new Net();
            int a = net.Node(0f, -100f), b = net.Node(0f, 0f, others: 1), c = net.Node(0f, 100f);
            int before = net.Piece(a, b, Road(3));
            net.Piece(b, c, Road(2));
            net.Ribbons.Solve();
            Assert.That(net.Ribbons.Open[b], Is.False);
            Assert.That(net.Ribbons.Ribbons[before], Is.Null, "drawn as it is");
        }

        [Test]
        public void TheJunctionPassKnowsAFork()
        {
            int motorway = (int)RoadClass.Motorway;
            var diverge = new[] { new JunctionArm(4, 0, motorway), new JunctionArm(0, 3, motorway), new JunctionArm(0, 1, motorway, link: true) };
            Assert.That(JunctionCoverage.IsMotorwayFork(diverge), Is.True);
            var merge = new[] { new JunctionArm(0, 3, motorway), new JunctionArm(2, 0, motorway), new JunctionArm(1, 0, motorway, link: true) };
            Assert.That(JunctionCoverage.IsMotorwayFork(merge), Is.True);

            // A carriageway splitting (no slip road), a player's junction, an avenue's slip road.
            Assert.That(JunctionCoverage.IsMotorwayFork(new[] { new JunctionArm(4, 0, motorway), new JunctionArm(0, 3, motorway), new JunctionArm(0, 1, motorway) }), Is.False);
            Assert.That(JunctionCoverage.IsMotorwayFork(new[] { new JunctionArm(1, 1, motorway), new JunctionArm(1, 1, motorway), new JunctionArm(0, 1, motorway, link: true) }), Is.False);
            int arterial = (int)RoadClass.Arterial;
            Assert.That(JunctionCoverage.IsMotorwayFork(new[] { new JunctionArm(4, 0, arterial), new JunctionArm(0, 3, arterial), new JunctionArm(0, 1, arterial, link: true) }), Is.False);
        }
    }
}
