using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Traffic;
using Unity.Mathematics;
using Vector3 = System.Numerics.Vector3;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Switches where single tram track opens into double track (#1279), and the movable blades of guided
    /// trams' switches (#1284), in the lane network and the traffic built from it. Free of Unity's engine.
    /// </summary>
    public class TramLoopSwitchTests
    {
        static CrossSection Guided(string preset) => RoadPresets.Get(preset).WithTrackGauge(CentralRail.GaugeMm);

        static CrossSection LightRail(int tracks, int gauge = 1435) =>
            RailSections.FromRail(RailPresets.Compose(RailKind.LightRail, tracks, Electrification.Overhead, RailRules.Current, gauge));

        /// <summary>A straight line of pieces 100 m long along x, node i at x = 100 i.</summary>
        static NetworkInput Line(params CrossSection[] sections)
        {
            var input = new NetworkInput();
            for (int i = 0; i <= sections.Length; i++) input.Nodes.Add(new NetworkInput.Node { Position = new float3(100f * i, 0f, 0f) });
            for (int i = 0; i < sections.Length; i++) Piece(input, i, i + 1, sections[i]);
            input.ShapeJunctions();
            return input;
        }

        static void Piece(NetworkInput input, int from, int to, CrossSection section) => input.Segments.Add(new NetworkInput.Segment
        {
            Key = (ulong)(input.Segments.Count + 1), Start = from, End = to,
            Curve = Bezier3.Line(input.Nodes[from].Position, input.Nodes[to].Position), Section = section,
        });

        /// <summary>Double tram track that branches: straight on and 30 degrees to the left.</summary>
        static NetworkInput Branch(CrossSection section)
        {
            var input = new NetworkInput();
            foreach (float3 p in new[] { new float3(-100f, 0f, 0f), new float3(0f, 0f, 0f), new float3(100f, 0f, 0f), new float3(87f, 0f, 50f) })
            {
                input.Nodes.Add(new NetworkInput.Node { Position = p });
            }

            Piece(input, 0, 1, section);
            Piece(input, 1, 2, section);
            Piece(input, 1, 3, section);
            input.ShapeJunctions();
            return input;
        }

        static IEnumerable<NetTurn> TrackTurns(LaneNetwork n, int junction) =>
            n.Turns.Where(t => t.Junction == junction && t.Type != TurnType.UTurn && n.Lanes[t.From].Type.IsTrack() && n.Lanes[t.To].Type.IsTrack());

        static IEnumerable<TestCaseData> Forms()
        {
            yield return new TestCaseData(RoadPresets.Get(RoadPresets.TramSingleTrack), RoadPresets.Get(RoadPresets.TramTrack)).SetName("tram track");
            yield return new TestCaseData(LightRail(1), LightRail(2)).SetName("light rail");
            yield return new TestCaseData(RoadPresets.Get(RoadPresets.TramSingleTrack), LightRail(2)).SetName("tram track into light rail");
            yield return new TestCaseData(Guided(RoadPresets.TramSingleTrack), Guided(RoadPresets.TramTrack)).SetName("central rail");
            yield return new TestCaseData(LightRail(1, CentralRail.GaugeMm), LightRail(2, CentralRail.GaugeMm)).SetName("central rail of its own");
        }

        [TestCaseSource(nameof(Forms))]
        public void EachEndOfALoopIsASwitchWithRoomForItsCurves(CrossSection single, CrossSection loop)
        {
            NetworkInput input = Line(single, loop, single);
            LaneNetwork n = LaneNetworkBuilder.Build(input);
            foreach (int node in new[] { 1, 2 })
            {
                List<NetTurn> turns = TrackTurns(n, node).ToList();
                Assert.That(turns.Count, Is.EqualTo(2));
                foreach (NetTurn t in turns)
                {
                    Assert.That(RailSwitches.Of(t.SwitchSize)?.Tram, Is.True);
                    Assert.That(t.Diverging, Is.False, "both bend alike");
                    Assert.That(RailSections.MinRadius(t.Curve, 16), Is.GreaterThanOrEqualTo(24f), "a curve a tram can take");
                    Assert.That(t.SpeedLimit, Is.GreaterThan(3f), "and not at a crawl");
                }

                TrackSwitch s = TrackSwitches.Find(n).Single(x => n.Turns[x.Diverging].Junction == node);
                Assert.That(s.Loop, Is.True);
                TrackSwitches.Roads(n, s, out List<Vector3> a, out List<Vector3> b);
                Assert.That(Vector3.Distance(a[0], b[0]), Is.LessThan(0.05f), "one toe");
                Assert.That(Vector3.Distance(a[a.Count - 1], b[b.Count - 1]), Is.GreaterThan(2f), "two tracks");

                int gauge = n.Lanes[n.Turns[s.Diverging].From].GaugeMm;
                List<SwitchPart> parts = SwitchParts.Of(s.Size, gauge, a, b, s.Loop);
                Assert.That(parts.Count(p => p.Kind == SwitchPartKind.PointMachine), Is.EqualTo(1));
                Assert.That(parts.Any(p => p.Kind == SwitchPartKind.Blade), Is.True);
                SwitchPart? frog = parts.Where(p => p.Kind == SwitchPartKind.Frog).Select(p => (SwitchPart?)p).FirstOrDefault();
                Assert.That(frog.HasValue, Is.EqualTo(!CentralRail.Is(gauge)));
                if (frog.HasValue)
                {
                    Assert.That(frog.Value.Centre.Z, Is.EqualTo(0f).Within(0.1f), "where the inner rails cross, between the roads");
                    Assert.That(frog.Value.Size.X, Is.LessThan(0.5f), "the two rails meet there");
                }
            }

            // No arm gave more than its share, and the points lie one way only, the side trams keep to.
            Assert.That(input.Segments.All(x => x.StartTrim + x.EndTrim < 50f), Is.True);
            TrafficNetwork traffic = TrafficNetworkAdapter.Build(n).Network;
            List<(int lane, PointsLie lie)> ends = TrackSwitches.FacingLoopEnds(n, traffic);
            Assert.That(ends.Count, Is.EqualTo(2));
            Assert.That(ends.All(e => e.lie == PointsLie.Right), Is.True, "right-hand running");
            Assert.That(ends.Select(e => e.lane).Distinct().Count(), Is.EqualTo(2));
        }

        /// <summary>A commuter or main line's passing loop (#1324): a switch at each end, sized for the line, and room for its curves.</summary>
        [TestCase(RailKind.Commuter)]
        [TestCase(RailKind.Heavy)]
        public void ARailwaysLoopHasItsSwitchesToo(RailKind kind)
        {
            CrossSection Track(int tracks) => RailSections.FromRail(RailPresets.Compose(kind, tracks, Electrification.Overhead, RailRules.Current, 1435));
            NetworkInput Pieces(float metres)
            {
                var input = new NetworkInput();
                for (int i = 0; i <= 3; i++) input.Nodes.Add(new NetworkInput.Node { Position = new float3(metres * i, 0f, 0f) });
                for (int i = 0; i < 3; i++) Piece(input, i, i + 1, Track(i == 1 ? 2 : 1));
                input.ShapeJunctions();
                return input;
            }

            LaneNetwork n = LaneNetworkBuilder.Build(Pieces(600f));
            foreach (int node in new[] { 1, 2 })
            {
                TrackSwitch s = TrackSwitches.Find(n).Single(x => n.Turns[x.Diverging].Junction == node);
                Assert.That(s.Loop, Is.True);
                SwitchSize size = RailSwitches.Of(s.Size).Value;
                Assert.That(size.Tram, Is.False, "no tram switch on a railway");
                Assert.That(s.Size, Is.EqualTo(RailSwitches.ForLine(kind, Track(2).SpeedLimit)), "the line's size: " + size.Name);
                foreach (NetTurn t in TrackTurns(n, node))
                {
                    Assert.That(RailBends.WideEnough(RailSections.MinRadius(t.Curve, 16), size.Radius), Is.True, "curves as wide as the switch's");
                }

                TrackSwitches.Roads(n, s, out List<Vector3> a, out List<Vector3> b);
                Assert.That(SwitchParts.Of(s.Size, 1435, a, b, s.Loop).Any(p => p.Kind == SwitchPartKind.Blade), Is.True);
            }

            Assert.That(TrackSwitches.FacingLoopEnds(n, TrafficNetworkAdapter.Build(n).Network), Is.Empty, "a railway has signals, no tram indicator");

            // Short pieces: the largest that fits, and no arm gives more than its share.
            NetworkInput tight = Pieces(100f);
            LaneNetwork small = LaneNetworkBuilder.Build(tight);
            Assert.That(TrackSwitches.Find(small).Count, Is.EqualTo(2));
            Assert.That(tight.Segments.All(x => x.StartTrim + x.EndTrim < 91f), Is.True);
        }

        [Test]
        public void SingleTrackRunningOnIsNoSwitchAndItsJointStaysAPoint()
        {
            CrossSection single = RoadPresets.Get(RoadPresets.TramSingleTrack);
            NetworkInput input = Line(single, single);
            LaneNetwork n = LaneNetworkBuilder.Build(input);
            Assert.That(TrackTurns(n, 1).Any(t => t.SwitchSize > 0), Is.False);
            Assert.That(TrackSwitches.Find(n), Is.Empty);
            Assert.That(input.Segments[0].EndTrim, Is.Zero.Within(1e-3f));
            Assert.That(SwitchBlades.Find(n), Is.Empty);
        }

        [Test]
        public void SteelSwitchesHaveNoMovableCentralBlade() => Assert.That(SwitchBlades.Find(LaneNetworkBuilder.Build(Branch(RoadPresets.Get(RoadPresets.TramTrack)))), Is.Empty);

        sealed class Trams : IBladeSource
        {
            public readonly HashSet<int> On = new HashSet<int>();
            public readonly Dictionary<int, BladeLie> Points = new Dictionary<int, BladeLie>();
            public BladeLie PointsAt(int lane) => Points.TryGetValue(lane, out BladeLie lie) ? lie : default;
            public bool TramTakes(int turn) => On.Contains(turn);
        }

        [Test]
        public void ABladeLiesWhereTheTrafficsPointsDo()
        {
            LaneNetwork n = LaneNetworkBuilder.Build(Branch(Guided(RoadPresets.TramTrack)));
            TrafficNetwork traffic = TrafficNetworkAdapter.Build(n).Network;
            List<SwitchBlade> blades = SwitchBlades.Find(n);
            SwitchBlades.Link(blades, n, traffic);
            SwitchBlade blade = blades.Single(b => b.Roads.Count == 2 && b.Roads.All(r => r.Facing) && n.Lanes[b.Lane].Segment == 0);
            Assert.That(blade.TrafficLane, Is.GreaterThanOrEqualTo(0));
            Assert.That(blade.Roads.All(r => r.Turns.Count == 1 && traffic.Turns[r.Turns[0]].FromLane == blade.TrafficLane), Is.True);
            Assert.That(blade.Roads[blade.To].Diverging, Is.False, "for the straight road until a tram comes");

            int straight = blade.To, branch = 1 - blade.To;
            Vector3 Tip() => blade.Parts().Last().Centre;
            Vector3 before = Tip();
            var trams = new Trams();
            Assert.That(blade.Follow(trams, 1f), Is.False, "nobody asks, nothing moves");
            trams.Points[blade.TrafficLane] = new BladeLie(true, blade.Roads[branch].Turns[0], blade.Roads[straight].Turns[0], 0.5f);
            Assert.That(blade.Follow(trams, 0.1f), Is.True);
            Vector3 half = Tip();
            trams.Points[blade.TrafficLane] = new BladeLie(true, blade.Roads[branch].Turns[0], blade.Roads[straight].Turns[0], 1f);
            Assert.That(blade.Follow(trams, 0.1f), Is.True);
            Vector3 thrown = Tip();
            Assert.That(blade.To, Is.EqualTo(branch));
            Assert.That(Vector3.Distance(half, (before + thrown) * 0.5f), Is.LessThan(0.02f), "half way between");
            Assert.That(Vector3.Distance(before, thrown), Is.GreaterThan(0.1f));
            Assert.That(blade.Parts().First().Centre.X, Is.LessThan(thrown.X), "from the toe on");
            Assert.That(blade.Follow(trams, 0.1f), Is.False, "at rest");
        }

        [Test]
        public void WithoutPointsTheBladeIsSetOverByTheTramThatPassesAndStaysSo()
        {
            LaneNetwork n = LaneNetworkBuilder.Build(Branch(Guided(RoadPresets.TramTrack)));
            TrafficNetwork traffic = TrafficNetworkAdapter.Build(n).Network;
            List<SwitchBlade> blades = SwitchBlades.Find(n);
            SwitchBlades.Link(blades, n, traffic);

            // The trailing switch: two tracks join into the one back to node 0.
            SwitchBlade blade = blades.Single(b => b.Roads.All(r => !r.Facing) && n.Lanes[b.Lane].Segment == 0);
            int other = 1 - blade.To;
            var trams = new Trams();
            trams.On.Add(blade.Roads[other].Turns[0]);
            Assert.That(blade.Follow(trams, 0.1f), Is.True);
            Assert.That((blade.To, blade.Thrown), Is.EqualTo((other, 0f)), "begins to move");
            trams.On.Clear();
            Assert.That(blade.Follow(trams, SwitchBlade.MoveSeconds * 0.5f), Is.True);
            Assert.That(blade.Thrown, Is.EqualTo(0.5f).Within(1e-3f));
            blade.Follow(trams, 10f);
            Assert.That(blade.Thrown, Is.EqualTo(1f));
            Assert.That(blade.Follow(trams, 10f), Is.False);
            Assert.That(blade.To, Is.EqualTo(other), "stays as the last tram left it");

            // A tram on each road: the blade keeps to the one it lies for.
            trams.On.UnionWith(blade.Roads.SelectMany(r => r.Turns));
            Assert.That(blade.Follow(trams, 1f), Is.False);
        }

        [Test]
        public void TheBladesOfALoopFollowTheTramsInAndOut()
        {
            LaneNetwork n = LaneNetworkBuilder.Build(Line(Guided(RoadPresets.TramSingleTrack), Guided(RoadPresets.TramTrack), Guided(RoadPresets.TramSingleTrack)));
            TrafficNetwork traffic = TrafficNetworkAdapter.Build(n).Network;
            List<SwitchBlade> blades = SwitchBlades.Find(n);
            SwitchBlades.Link(blades, n, traffic);
            Assert.That(blades.Count, Is.EqualTo(2));
            foreach (SwitchBlade blade in blades)
            {
                Assert.That(blade.Roads.Count, Is.EqualTo(2));
                Assert.That(blade.Roads.Select(r => r.Turns.Count), Is.All.EqualTo(1));
                Assert.That(blade.Roads[blade.To].Facing, Is.True, "for the tram coming up the single track");
                SwitchBlade.Road back = blade.Roads.Single(r => !r.Facing);
                var trams = new Trams();
                trams.On.Add(back.Turns[0]);
                Assert.That(blade.Follow(trams, 0.1f), Is.True, "a tram comes out of the loop");
                Assert.That(blade.Roads[blade.To], Is.SameAs(back));
            }

            // An edit elsewhere keeps the blades as they lie; a fixed rail stops where the blade is.
            List<SwitchBlade> again = SwitchBlades.Find(n);
            SwitchBlades.Keep(blades, n, again, n);
            Assert.That(again.Select(b => b.Roads[b.To].Facing), Is.All.False);
            for (int t = 0; t < n.Turns.Length; t++)
            {
                if (n.Turns[t].SwitchSize == 0) continue;
                SwitchBlades.AtBlades(n, t, out bool atStart, out bool atEnd);
                Assert.That(atStart != atEnd, Is.True, "one toe: where it meets the single track");
                (float from, float to) = CentralRail.FixedRail(n.Turns[t].Curve.Length(), SwitchBlades.LengthOf(n.Turns[t]), atStart, atEnd, false);
                Assert.That((to - from) * n.Turns[t].Curve.Length(), Is.EqualTo(n.Turns[t].Curve.Length() - again[0].Length).Within(0.05f), "rail and blade meet");
            }
        }
    }
}
