using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using NUnit.Framework;
using OpenSquare.Core.Roads.Osm;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Two imported streets meeting end to end run on without a kink (issue #1208): where OSM splits a
    /// motorway (its lanes change), each piece's end took its own line's direction, and the road was
    /// drawn notched at the node. Free of Unity.
    /// </summary>
    public class OsmImportSmoothJoinTests
    {
        static readonly Vector2 Min = new Vector2(-1000f, -1000f), Max = new Vector2(1000f, 1000f);

        static OsmStreetProfile Street(params string[] tags)
        {
            var d = new Dictionary<string, string>();
            for (int i = 0; i < tags.Length; i += 2) d[tags[i]] = tags[i + 1];
            return OsmStreetTags.Read(d);
        }

        /// <summary>A one-way motorway of three lanes from (-300, 0) to the node at the origin, then two lanes on, turning by <paramref name="degrees"/>.</summary>
        static OsmStreetNetwork Split(float degrees)
        {
            double a = degrees * Math.PI / 180.0;
            var positions = new Dictionary<long, Vector2>
            {
                [1] = new Vector2(-300f, 0f),
                [2] = new Vector2(0f, 0f),
                [3] = new Vector2((float)(300.0 * Math.Cos(a)), (float)(300.0 * Math.Sin(a))),
            };
            OsmStreetProfile three = Street("highway", "motorway", "oneway", "yes", "lanes", "3");
            OsmStreetProfile two = Street("highway", "motorway", "oneway", "yes", "lanes", "2");
            return OsmStreetNetwork.FromWays(new[] { (10L, three, new long[] { 1, 2 }), (11L, two, new long[] { 2, 3 }) }, positions, Min, Max);
        }

        /// <summary>The direction the road arrives at the origin on way 10, and leaves it on way 11.</summary>
        static void AtTheNode(OsmStreetNetwork n, out Vector2 arriving, out Vector2 leaving)
        {
            // Near the origin: the junction moves with the lanes' placement (#1252).
            OsmStreetPiece into = n.Pieces.Where(p => p.WayId == 10).First(p => p.D.Length() < 3f || p.A.Length() < 3f);
            OsmStreetPiece outOf = n.Pieces.Where(p => p.WayId == 11).First(p => p.A.Length() < 3f || p.D.Length() < 3f);
            arriving = Vector2.Normalize(into.D.Length() < 3f ? into.D - into.C : into.B - into.A);
            leaving = Vector2.Normalize(outOf.A.Length() < 3f ? outOf.B - outOf.A : outOf.C - outOf.D);
        }

        [Test]
        public void AMotorwaySplitWhereItsLanesChangeRunsOnWithoutAKink()
        {
            OsmStreetNetwork n = Split(20f);
            AtTheNode(n, out Vector2 arriving, out Vector2 leaving);
            Assert.That(Vector2.Dot(arriving, leaving), Is.GreaterThan(0.9999f), "both ends laid in one direction");
            Assert.That(n.JoinsSmoothed, Is.EqualTo(1));
        }

        [Test]
        public void ARealCornerKeepsIt()
        {
            OsmStreetNetwork n = Split(90f);
            AtTheNode(n, out Vector2 arriving, out Vector2 leaving);
            Assert.That(Vector2.Dot(arriving, leaving), Is.LessThan(0.1f), "a right angle is a corner");
            Assert.That(n.JoinsSmoothed, Is.EqualTo(0));
        }

        [Test]
        public void TheJoinedDirectionIsTheMeanOfTheTwo()
        {
            float least = (float)Math.Cos(OsmStreetNetwork.JoinDegrees * Math.PI / 180.0);
            // Arriving eastwards (so leaving the node westwards), leaving 30 degrees north of east: laid 15 degrees north of east.
            Vector2 west = new Vector2(-1f, 0f), on = new Vector2((float)Math.Cos(Math.PI / 6), (float)Math.Sin(Math.PI / 6));
            Vector2? through = OsmStreetNetwork.JoinedOn(west, on, least);
            Assert.That(through.HasValue, Is.True);
            Assert.That(Math.Atan2(through.Value.Y, through.Value.X) * 180.0 / Math.PI, Is.EqualTo(15.0).Within(1e-3));
            Assert.That(OsmStreetNetwork.JoinedOn(west, new Vector2(1f, 0f), least), Is.Null, "already straight");
            Assert.That(OsmStreetNetwork.JoinedOn(west, new Vector2(0f, 1f), least), Is.Null, "a corner");
            Assert.That(OsmStreetNetwork.JoinedOn(Vector2.Zero, on, least), Is.Null);
        }
    }
}
