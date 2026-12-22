using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Xml.Linq;
using NUnit.Framework;
using OpenSquare.Core.Roads.Osm;
using OpenSquare.Core.Terrain.Import;

namespace OpenSquare.Tests.JunctionFixtures
{
    /// <summary>
    /// The road-class filter (<c>-osrealmaphighways</c>) on a clip of every highway way (Tools/osm/class_clips.tsv, #1238).
    /// At Lesquin (A1, Nord) a motorway link (way 1306215068) runs on into another (34389383) through 15 m of
    /// <c>primary_link</c> (638615466) at a junction of the M655. With <c>motorway,trunk</c> the primary_link was left out
    /// with the primaries: the slip road broke off and the ground showed in the gap (round 15, junctions 6, 13, 17, 20).
    /// </summary>
    [TestFixture]
    public class OsmClassFilterFixtureTests
    {
        const string Clip = "joining-link-a1-lesquin";
        const double Latitude = 50.585, Longitude = 3.1;
        const long SlipRoad = 1306215068, JoiningLink = 638615466, SlipRoadOn = 34389383;

        /// <summary>A primary_link of 71 m from the M655 alone to the second slip road: one end on no kept road.</summary>
        const long LinkFromThePrimary = 34389346;

        /// <summary>The M655 (primary), its bridges over the A1 among them.</summary>
        static readonly long[] Primaries = { 34389294, 34389295, 34389355, 34389991, 638615470, 1306215066, 1306215067 };

        static string PathOf => Path.Combine(AppContext.BaseDirectory, "Fixtures", "Classes", Clip + ".osm");

        static RealMapHighways MotorwaysAndTrunks()
        {
            Assert.That(RealMapHighways.TryParse("motorway,trunk", out RealMapHighways h, out string error), Is.True, error);
            return h;
        }

        static OsmStreetNetwork Load(RealMapHighways highways) =>
            OsmStreetNetwork.Load(PathOf, Latitude, Longitude, new Vector2(-1500, -1500), new Vector2(1500, 1500), false,
                new OsmStreetOptions { Highways = highways });

        [Test]
        public void AShortLinkOfAClassLeftOutThatJoinsTwoKeptRoadsIsKept()
        {
            OsmStreetNetwork net = Load(MotorwaysAndTrunks());
            var ways = new HashSet<long>(net.Pieces.Select(p => p.WayId));
            Assert.That(ways, Does.Contain(SlipRoad).And.Contain(SlipRoadOn));
            Assert.That(ways, Does.Contain(JoiningLink), "the 15 m primary_link joins the two motorway links");
            Assert.That(ways, Does.Not.Contain(LinkFromThePrimary), "a link with an end on no kept road is left out");
            Assert.That(ways.Intersect(Primaries), Is.Empty, "the primaries are left out");
            Assert.That(net.Pieces.Where(p => p.WayId == JoiningLink).All(p => p.Profile.Highway == "primary_link"), Is.True);

            // One road on from the first slip road to the second: the link's ends are theirs.
            Vector2 from = Ends(net, JoiningLink).First(), to = Ends(net, JoiningLink).Last();
            Assert.That(Ends(net, SlipRoad).Min(e => Vector2.Distance(e, from)), Is.LessThan(0.5f), "the link starts where the first slip road ends");
            Assert.That(Ends(net, SlipRoadOn).Min(e => Vector2.Distance(e, to)), Is.LessThan(0.5f), "and ends where the second starts");

            OsmStreetNetwork every = Load(null);
            Assert.That(every.Pieces.Select(p => p.WayId), Does.Contain(LinkFromThePrimary).And.Contain(Primaries[0]), "no filter: every class");
        }

        [Test]
        public void MergingWithAFilterKeepsTheJoiningLinkToo()
        {
            string folder = Path.Combine(Path.GetTempPath(), "os-class-filter-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                string merged = Path.Combine(folder, "merged.osm");
                OsmStreetNetwork.Merge(new[] { PathOf }, merged, MotorwaysAndTrunks());
                var ways = new HashSet<long>(XDocument.Load(merged).Root.Elements("way").Select(w => (long)w.Attribute("id")));
                Assert.That(ways, Does.Contain(SlipRoad).And.Contain(SlipRoadOn).And.Contain(JoiningLink));
                Assert.That(ways, Does.Not.Contain(LinkFromThePrimary));
                Assert.That(ways.Intersect(Primaries), Is.Empty);
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [Test]
        public void TheFilteredQueryAsksForTheOtherClassesLinksInAFileOfItsOwn()
        {
            RealMapHighways h = MotorwaysAndTrunks();
            Assert.That(h.JoiningLinksPattern, Is.EqualTo("primary_link|secondary_link|tertiary_link"));
            Assert.That(h.MayJoin("primary_link"), Is.True);
            Assert.That(h.MayJoin("motorway_link"), Is.False, "kept anyway");
            Assert.That(h.MayJoin("primary"), Is.False);
            string query = OsmStreetNetwork.StreetsAndRailsQuery(3.05, 50.55, 3.1, 50.6, h);
            Assert.That(query, Does.Contain("way[\"highway\"~\"^(motorway|motorway_link|trunk|trunk_link)$\"]"));
            Assert.That(query, Does.Contain("way[\"highway\"~\"^(primary_link|secondary_link|tertiary_link)$\"]"));
            Assert.That(OsmStreetNetwork.StreetsAndRailsQuery(3.05, 50.55, 3.1, 50.6), Does.Not.Contain("~\"^(primary_link|"), "no filter: one statement for every class");
            Assert.That(OsmStreetNetwork.StreetsAndRailsFileName(3.05, 50.55, h), Does.Contain("_hw2-motorway-trunk"), "a square cached before had no links");
            Assert.That(RealMapHighways.Joins(1, 2, RealMapHighways.JoiningLinkMost + 1, new HashSet<long> { 1, 2 }), Is.False, "too long: a road of its own");
            Assert.That(RealMapHighways.Joins(1, 2, 15, new HashSet<long> { 1 }), Is.False);
            Assert.That(RealMapHighways.Joins(1, 2, 15, new HashSet<long> { 1, 2 }), Is.True);
        }

        static IEnumerable<Vector2> Ends(OsmStreetNetwork net, long way)
        {
            List<OsmStreetPiece> pieces = net.Pieces.Where(p => p.WayId == way).ToList();
            Assert.That(pieces, Is.Not.Empty, $"way {way} is built");
            foreach (OsmStreetPiece p in pieces)
            {
                yield return p.A;
                yield return p.D;
            }
        }
    }
}
