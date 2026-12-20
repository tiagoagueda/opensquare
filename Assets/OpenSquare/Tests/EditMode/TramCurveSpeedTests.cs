using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Traffic;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// A tram's speed follows the radius of its curve (#1308): one rule for a street that bends and
    /// for a turn through a junction, slower only on the curve itself, with braking before it and the
    /// tram's whole length off it before it speeds up. Free of Unity.
    /// </summary>
    public class TramCurveSpeedTests
    {
        const float Kmh = 1f / 3.6f;

        /// <summary>A quarter circle of <paramref name="radius"/> metres.</summary>
        static Bezier3 Quarter(float radius)
        {
            float h = radius * 4f / 3f * math.tan(math.PI / 8f);
            return new Bezier3(new float3(0, 0, 0), new float3(h, 0, 0), new float3(radius, 0, radius - h), new float3(radius, 0, radius));
        }

        // ---------------------------------------------------------------- the rule

        [Test]
        public void TheTighterTheCurveTheSlowerTheTram()
        {
            float line = 50f * Kmh, before = 0f;
            foreach (float radius in new[] { 14f, 18f, 25f, 50f, 100f, 200f })
            {
                float speed = TramCurves.CurveSpeed(radius, 1435, line);
                Assert.That(speed, Is.GreaterThan(before), $"{radius} m is faster than a tighter curve");
                before = speed;
            }

            // Real street curves: about 10 to 15 km/h round 12 to 25 m.
            Assert.That(TramCurves.CurveSpeed(25f, 1435, line) / Kmh, Is.EqualTo(14.6f).Within(0.2f));
            Assert.That(TramCurves.CurveSpeed(18f, 1435, line) / Kmh, Is.EqualTo(12.4f).Within(0.2f));
            Assert.That(TramCurves.CurveSpeed(12f, RailRules.LisbonGaugeMm, line) / Kmh, Is.EqualTo(10.1f).Within(0.2f));
            Assert.That(TramCurves.CurveSpeed(CentralRail.TightestCurveMetres, CentralRail.GaugeMm, line), Is.EqualTo(TramCurves.CreepSpeed), "never under 10 km/h");
            Assert.That(TramCurves.CurveSpeed(1000f, 1435, line), Is.EqualTo(line), "a gentle curve: the street's speed");
            Assert.That(TramCurves.CurveSpeed(float.PositiveInfinity, 1435, line), Is.EqualTo(line));
            Assert.That(TramCurves.CurveSpeed(12f, 1435, 2f), Is.EqualTo(2f), "never over a slower street's");
        }

        [Test]
        public void TheSameRadiusGivesTheSameSpeedOnEveryGauge()
        {
            foreach (int gauge in new[] { RailRules.LisbonGaugeMm, RailRules.MetreGaugeMm, RailRules.IberianGaugeMm, CentralRail.GaugeMm })
            {
                Assert.That(TramCurves.CurveSpeed(30f, gauge, 20f), Is.EqualTo(TramCurves.CurveSpeed(30f, 1435, 20f)), $"{gauge} mm: the push on passengers is what limits it");
            }
        }

        // ---------------------------------------------------------------- the radius

        [Test]
        public void ACurvesRadiusIsItsOwnAndAKinksIsWiderThanDrawn()
        {
            foreach (float radius in new[] { 12f, 18f, 25f, 60f, 200f })
            {
                Assert.That(TramTrackCurves.Radius(Quarter(radius)), Is.EqualTo(radius).Within(radius * 0.03f));
                Assert.That(TramTrackCurves.Radius(Quarter(radius).Reversed()), Is.EqualTo(radius).Within(radius * 0.03f));
            }

            Assert.That(TramTrackCurves.Radius(Bezier3.Line(new float3(40000, 0, -30000), new float3(40100, 0, -29900))), Is.GreaterThan(5000f), "straight, far from the map's centre");

            // Two pieces of street meeting at 10° with 0.6 m between them: no 3 m curve, but what a car with its bogies 6 m apart makes of it.
            float a = math.radians(10f);
            var kink = new Bezier3(new float3(0, 0, 0), new float3(0.2f, 0, 0), new float3(0.6f - 0.2f * math.cos(a), 0, 0.1f - 0.2f * math.sin(a)), new float3(0.6f, 0, 0.1f));
            Assert.That(TramTrackCurves.Radius(kink), Is.GreaterThan(25f));
        }

        // ---------------------------------------------------------------- the lanes

        /// <summary>A tram street along <paramref name="curve"/>, 120 m of straight street before and after it.</summary>
        static TrafficNetwork Bend(Bezier3 curve)
        {
            CrossSection street = RoadPresets.Get(RoadPresets.TramStreet);
            float3 into = curve.Direction(0f), outOf = curve.Direction(1f);
            var input = new NetworkInput();
            float3[] at = { curve.A - into * 120f, curve.A, curve.D, curve.D + outOf * 120f };
            foreach (float3 p in at) input.Nodes.Add(new NetworkInput.Node { Position = p });
            for (int i = 0; i < 3; i++)
            {
                input.Segments.Add(new NetworkInput.Segment
                {
                    Key = (ulong)(i + 1), Start = i, End = i + 1, Curve = i == 1 ? curve : Bezier3.Line(at[i], at[i + 1]), Section = street,
                });
            }

            input.ShapeJunctions();
            return TrafficNetworkAdapter.Build(LaneNetworkBuilder.Build(input)).Network;
        }

        [Test]
        public void AStreetsBendSlowsTramsOnTheBendOnly()
        {
            TrafficNetwork network = Bend(Quarter(60f));
            Lane[] trams = network.Lanes.Where(l => l.Kind == LaneKind.Tram).ToArray();
            Assert.That(trams, Is.Not.Empty);
            float line = trams.Max(l => l.SpeedLimit);
            Assert.That(trams.All(l => l.SpeedLimit == line), Is.True, "no lane is slowed as a whole");

            foreach (Lane lane in trams)
            {
                bool straight = math.abs(math.distance(lane.Path.Start, lane.Path.End) - lane.Length) < 0.1f;
                if (straight)
                {
                    Assert.That(lane.Curves, Is.Null, "a straight street is as it was");
                    continue;
                }

                float radius = math.distance(lane.Path.Start.xz, lane.Path.End.xz) / math.sqrt(2f);
                Assert.That(lane.Curves, Is.Not.Null);
                Assert.That(lane.Curves.Min(c => c.Speed), Is.EqualTo(TramCurves.CurveSpeed(radius, lane.GaugeMm, line)).Within(0.2f), $"the speed of its {radius:0} m curve");
                Assert.That(lane.Curves.All(c => c.From >= 0f && c.To <= lane.Length + 0.1f && c.To > c.From), Is.True);
            }

            Assert.That(network.Lanes.Where(l => l.Kind != LaneKind.Tram).All(l => l.Curves == null), Is.True);
        }

        [Test]
        public void ABendInTheMiddleOfALongStreetLeavesItsEndsFast()
        {
            // 200 m of one street, its bend in the middle: the ends run at the street's speed.
            var curve = new Bezier3(new float3(0, 0, 0), new float3(110, 0, 0), new float3(110, 0, 0), new float3(110, 0, 110));
            SpeedStretch[] slow = TramTrackCurves.Stretches(curve, curve.Length(), 1435, 50f * Kmh);
            Assert.That(slow, Is.Not.Null);
            float length = curve.Length();
            Assert.That(slow[0].From, Is.GreaterThan(5f));
            Assert.That(slow[^1].To, Is.LessThan(length - 5f));
            for (int i = 1; i < slow.Length; i++) Assert.That(slow[i].From, Is.GreaterThanOrEqualTo(slow[i - 1].To - 1e-3f), "in order, not over each other");
            SpeedStretch[] back = TramTrackCurves.Stretches(curve.Reversed(), length, 1435, 50f * Kmh);
            Assert.That(back[0].From, Is.EqualTo(length - slow[^1].To).Within(2.5f), "the same curve the other way");
            Assert.That(back.Min(s => s.Speed), Is.EqualTo(slow.Min(s => s.Speed)).Within(0.2f));
        }

        [Test]
        public void ACornerAndABendOfOneRadiusGiveOneSpeed()
        {
            // Two tram streets meeting at right angles: the corner's turn, at the speed of the curve it was laid on.
            CrossSection street = RoadPresets.Get(RoadPresets.TramStreet);
            var input = new NetworkInput();
            float3[] at = { new float3(-150, 0, 0), new float3(0, 0, 0), new float3(0, 0, 150) };
            foreach (float3 p in at) input.Nodes.Add(new NetworkInput.Node { Position = p });
            for (int i = 0; i < 2; i++)
            {
                input.Segments.Add(new NetworkInput.Segment { Key = (ulong)(i + 1), Start = i, End = i + 1, Curve = Bezier3.Line(at[i], at[i + 1]), Section = street });
            }

            input.ShapeJunctions();
            LaneNetwork lanes = LaneNetworkBuilder.Build(input);
            NetTurn[] corner = lanes.Turns.Where(t => t.Junction == 1 && lanes.Lanes[t.From].Type == LaneType.LightRail && t.Type != TurnType.UTurn).ToArray();
            Assert.That(corner, Is.Not.Empty);
            foreach (NetTurn turn in corner)
            {
                float radius = TramTrackCurves.Radius(turn.Curve);
                Assert.That(radius, Is.InRange(15f, 40f));
                SpeedStretch[] bend = TramTrackCurves.Stretches(Quarter(radius), radius * math.PI / 2f, lanes.Lanes[turn.From].GaugeMm, street.SpeedLimit);
                Assert.That(turn.SpeedLimit, Is.EqualTo(bend.Min(s => s.Speed)).Within(0.1f));
            }
        }

        // ---------------------------------------------------------------- the run

        [Test]
        public void ATramBrakesBeforeACurveAndSpeedsUpOnceItsTailIsOffIt()
        {
            const float length = 30f, decel = 1.2f;
            float free = 50f * Kmh, slow = 15f * Kmh;
            var curve = new[] { new SpeedStretch(200f, 220f, slow) };
            Assert.That(SpeedStretches.Allowed(curve, 50f, length, decel, free), Is.EqualTo(free), "far before it");
            Assert.That(SpeedStretches.Allowed(curve, 190f, length, decel, free), Is.EqualTo(RailBraking.ApproachSpeed(slow, 10f, decel)), "braking");
            foreach (float front in new[] { 200f, 210f, 220f, 235f, 249.9f })
            {
                Assert.That(SpeedStretches.Allowed(curve, front, length, decel, free), Is.EqualTo(slow), $"some of it is on the curve at {front} m");
            }

            Assert.That(SpeedStretches.Allowed(curve, 250f, length, decel, free), Is.EqualTo(free), "its tail is off");
            Assert.That(SpeedStretches.Allowed(null, 10f, length, decel, free), Is.EqualTo(free));

            // Moved by events: as long as the run takes, no slower over a lane with no curve.
            float mean = SpeedStretches.MeanSpeed(curve, 0f, 400f, length, decel, free);
            float seconds = 400f / mean, least = 350f / free + 50f / slow;
            Assert.That(seconds, Is.InRange(least, least + 10f));
            Assert.That(SpeedStretches.MeanSpeed(new SpeedStretch[0], 0f, 400f, length, decel, free), Is.EqualTo(free).Within(1e-3f));
        }
    }
}
