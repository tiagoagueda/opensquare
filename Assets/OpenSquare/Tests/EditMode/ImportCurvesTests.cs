using System;
using System.Collections.Generic;
using System.Numerics;
using NUnit.Framework;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Audit;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Roads.Osm;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The curve limits a city import keeps to (issue #1123): radii read over a length of road, ramps at
    /// their own speed, a little too tight signed slower, and measures that read the same far from the map's centre.
    /// </summary>
    public class ImportCurvesTests
    {
        [TearDown]
        public void TearDown() => RoadCurves.Reset();

        /// <summary>Points every <paramref name="step"/> metres round an arc of <paramref name="radius"/> through <paramref name="degrees"/>, from (x0, z0).</summary>
        static List<Vector2> Arc(float radius, float degrees, float step, float x0 = 0f, float z0 = 0f)
        {
            var line = new List<Vector2>();
            double sweep = degrees * Math.PI / 180.0;
            int n = Math.Max(2, (int)Math.Ceiling(radius * sweep / step));
            for (int i = 0; i <= n; i++)
            {
                double a = sweep * i / n;
                line.Add(new Vector2(x0 + (float)(radius * Math.Sin(a)), z0 + (float)(radius * (1 - Math.Cos(a)))));
            }

            return line;
        }

        static float Length(List<Vector2> line)
        {
            float length = 0f;
            for (int i = 1; i < line.Count; i++) length += Vector2.Distance(line[i - 1], line[i]);
            return length;
        }

        [Test]
        public void ATrueArcReadsItsOwnRadiusOverALengthOfRoad()
        {
            foreach (float radius in new[] { 30f, 60f, 200f })
            {
                List<Vector2> arc = Arc(radius, 120f, 8f);
                Assert.That(ImportCurves.RoadRadius(arc, 0f, Length(arc)), Is.EqualTo(radius).Within(radius * 0.03f), radius + " m");
            }
        }

        [Test]
        public void AKinkBetweenCloseOsmPointsReadsAsTheCurveItsRoadMakes()
        {
            // A straight road with a 10 degree kink at a node, the next point 9 m on: the curve
            // between the two points would read a few tens of metres; over 40 m of road, about 115 m.
            var line = new List<Vector2> { new Vector2(-100, 0), new Vector2(0, 0) };
            double turn = 10 * Math.PI / 180.0;
            line.Add(new Vector2((float)(100 * Math.Cos(turn)), (float)(100 * Math.Sin(turn))));
            float radius = ImportCurves.RoadRadius(line, 0f, 200f);
            Assert.That(radius, Is.EqualTo(20f / (2f * (float)Math.Sin(turn / 2))).Within(1f));
            Assert.That(ImportCurves.RoadRadius(new List<Vector2> { new Vector2(0, 0), new Vector2(50, 0), new Vector2(100, 0) }, 0f, 100f),
                Is.EqualTo(float.PositiveInfinity), "straight");
        }

        [Test]
        public void TheRadiusIsTheSameFarFromTheMapsCentre()
        {
            List<Vector2> near = Arc(80f, 90f, 10f), far = Arc(80f, 90f, 10f, 30_000f, -30_000f);
            Assert.That(ImportCurves.RoadRadius(far, 0f, Length(far)), Is.EqualTo(ImportCurves.RoadRadius(near, 0f, Length(near))).Within(1f));

            // A straight piece 30 km out (the 78 km Lisbon map): no curve at all, as at the centre.
            Vector2 a = new Vector2(24123.3f, -14812.6f), d = new Vector2(24124.1f, -14757.2f);
            Assert.That(ImportCurves.BezierRadius(a, Vector2.Lerp(a, d, 1f / 3f), Vector2.Lerp(a, d, 2f / 3f), d), Is.GreaterThan(10_000f));
        }

        [Test]
        public void TheAuditReadsAStraightLineFarOutAsStraight()
        {
            // Measured in absolute floats, this line read a radius of about 130 m (#1123).
            var a = new AuditVec(-440.3f, 0f, -9881.2f);
            var d = new AuditVec(-451.1f, 0f, -9872.4f);
            Assert.That(AuditGeometry.MinRadius(AuditCurve.Line(a, d)), Is.GreaterThan(10_000f));
            var a2 = new AuditVec(30000.3f, 0f, 30000.7f);
            var d2 = new AuditVec(30010.1f, 0f, 30015.2f);
            Assert.That(AuditGeometry.MinRadius(AuditCurve.Line(a2, d2)), Is.GreaterThan(10_000f));
        }

        [Test]
        public void ARampKeepsToItsOwnSpeedNotTheMainRoads()
        {
            // A motorway ramp signed 40 km/h: 55 m or so, not the motorway's least radius scaled to 40 km/h (77 m).
            float ramp = ImportCurves.LeastRadius(RoadClass.Motorway, 40f, ramp: true);
            Assert.That(ramp, Is.EqualTo(RoadCurves.RadiusFor(40f)));
            Assert.That(ramp, Is.LessThan(ImportCurves.LeastRadius(RoadClass.Motorway, 40f, ramp: false)));
            Assert.That(ImportCurves.Refuses(RoadClass.Motorway, 60f, 40f, ramp: true), Is.False);
            Assert.That(ImportCurves.Refuses(RoadClass.Motorway, 60f, 40f, ramp: false), Is.True);
        }

        [Test]
        public void ARoadALittleTooTightIsSignedSlowerNotRefused()
        {
            // A trunk road at 90 km/h on a 120 m curve: signed at the fastest 5 km/h step the curve allows.
            float fitted = ImportCurves.FittedLimitKmh(RoadClass.Trunk, 90f, 120f, ramp: false);
            Assert.That(fitted, Is.GreaterThan(0f).And.LessThan(90f));
            Assert.That(fitted % ImportCurves.SpeedStepKmh, Is.EqualTo(0f));
            Assert.That(ImportCurves.Refuses(RoadClass.Trunk, 120f, fitted, ramp: false), Is.False, "fits at its new limit");
            Assert.That(ImportCurves.Refuses(RoadClass.Trunk, 120f, fitted + ImportCurves.SpeedStepKmh, ramp: false), Is.True, "the fastest that fits");

            // A 35 m motorway loop: about 30 km/h. Its own limit when the curve allows it; urban streets never change.
            Assert.That(ImportCurves.FittedLimitKmh(RoadClass.Motorway, 60f, 35f, ramp: true), Is.EqualTo(30f));
            Assert.That(ImportCurves.FittedLimitKmh(RoadClass.Motorway, 120f, 2000f, ramp: false), Is.EqualTo(120f));
            Assert.That(ImportCurves.FittedLimitKmh(RoadClass.Local, 50f, 10f, ramp: false), Is.EqualTo(50f));

            // Tighter than any car turns at walking pace: refused (0).
            Assert.That(ImportCurves.FittedLimitKmh(RoadClass.Motorway, 60f, 3f, ramp: true), Is.EqualTo(0f));
        }

        [Test]
        public void EachPieceReadsTheCurveOfItsWholeStreet()
        {
            // A ramp: 90 degrees of a 50 m loop, mapped every 8 m. Each piece, however short, reads about 50 m.
            List<Vector2> arc = Arc(50f, 90f, 8f);
            var positions = new Dictionary<long, Vector2>();
            var nodes = new long[arc.Count];
            for (int i = 0; i < arc.Count; i++)
            {
                positions[i + 1] = arc[i];
                nodes[i] = i + 1;
            }

            var tags = new Dictionary<string, string> { ["highway"] = "motorway_link", ["oneway"] = "yes" };
            OsmStreetNetwork network = OsmStreetNetwork.FromWays(new[] { (5L, OsmStreetTags.Read(tags), nodes) }, positions,
                new Vector2(-1000, -1000), new Vector2(1000, 1000));
            Assert.That(network.Pieces.Count, Is.GreaterThan(1));
            float[] radii = OsmStreetNetwork.RoadRadii(network.Pieces);
            foreach (float radius in radii) Assert.That(radius, Is.EqualTo(50f).Within(5f));
        }

        [Test]
        public void ASlowerProfileKeepsItsLanesAtOrUnderItsLimit()
        {
            var tags = new Dictionary<string, string> { ["highway"] = "trunk", ["maxspeed"] = "90", ["maxspeed:lanes"] = "90|80" , ["lanes"] = "2", ["oneway"] = "yes" };
            OsmStreetProfile profile = OsmStreetTags.Read(tags);
            OsmStreetProfile slower = OsmStreetNetwork.WithSpeedLimit(profile, 60f / 3.6f);
            Assert.That(slower.SpeedLimit * 3.6f, Is.EqualTo(60f).Within(0.01f));
            Assert.That(profile.SpeedLimit * 3.6f, Is.EqualTo(90f).Within(0.01f), "the street's own is untouched");
            foreach (OsmLane lane in slower.Lanes) Assert.That(lane.SpeedLimit, Is.LessThanOrEqualTo(60f / 3.6f + 1e-4f));
            Assert.That(slower.ToString(), Is.Not.EqualTo(profile.ToString()), "its own cross-section");
        }
    }
}
