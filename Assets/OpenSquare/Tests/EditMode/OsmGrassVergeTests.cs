using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Roads.Osm;

namespace OpenSquare.Tests
{
    /// <summary>
    /// A sidewalk mapped as grass beside an imported road (<c>sidewalk:surface=grass</c>) is a grass verge, not a strip
    /// of bare earth: drawn brown, it ran along the carriageway's edge as a brown strip (issue #1209, the Avenida
    /// Paulo VI in Lisbon). Grass under wheels still wears to earth.
    /// </summary>
    public class OsmGrassVergeTests
    {
        static OsmStreetProfile Street(params string[] tags)
        {
            var dictionary = new Dictionary<string, string>();
            for (int i = 0; i < tags.Length; i += 2) dictionary[tags[i]] = tags[i + 1];
            return OsmStreetTags.Read(dictionary);
        }

        static List<OsmLane> Sidewalks(OsmStreetProfile p) => p.Lanes.FindAll(l => l.Type == LaneType.Sidewalk);

        [Test]
        public void AGrassSidewalkIsAGrassVerge()
        {
            OsmStreetProfile p = Street("highway", "trunk", "lanes", "4", "oneway", "yes", "foot", "no",
                "sidewalk", "right", "sidewalk:surface", "grass", "surface", "asphalt");
            List<OsmLane> walks = Sidewalks(p);
            Assert.That(walks.Count, Is.EqualTo(1));
            Assert.That(walks[0].Surface, Is.EqualTo(Surface.Grass));
        }

        [Test]
        public void AGrassSidewalkOnOneSideIsAGrassVerge()
        {
            OsmStreetProfile p = Street("highway", "residential", "sidewalk", "both", "sidewalk:left:surface", "grass");
            List<OsmLane> walks = Sidewalks(p);
            Assert.That(walks.Count, Is.EqualTo(2));
            Assert.That(walks.FindAll(l => l.Surface == Surface.Grass).Count, Is.EqualTo(1));
            Assert.That(walks.FindAll(l => l.Surface == LaneType.Sidewalk.DefaultSurface()).Count, Is.EqualTo(1));
        }

        [Test]
        public void OtherSidewalkSurfacesAreAsBefore()
        {
            Assert.That(Sidewalks(Street("highway", "residential", "sidewalk", "right", "sidewalk:surface", "dirt"))[0].Surface, Is.EqualTo(Surface.Dirt));
            Assert.That(Sidewalks(Street("highway", "residential", "sidewalk", "right", "sidewalk:surface", "gravel"))[0].Surface, Is.EqualTo(Surface.Gravel));
            Assert.That(Sidewalks(Street("highway", "residential", "sidewalk", "right"))[0].Surface, Is.EqualTo(LaneType.Sidewalk.DefaultSurface()));
        }

        [Test]
        public void AGrassRoadStillWearsToEarth()
        {
            Assert.That(OsmStreetTags.SurfaceOf("grass", Surface.Asphalt), Is.EqualTo(Surface.Dirt));
            Assert.That(OsmStreetTags.VergeSurfaceOf("grass", Surface.Pavers), Is.EqualTo(Surface.Grass));
            Assert.That(OsmStreetTags.VergeSurfaceOf(null, Surface.Pavers), Is.EqualTo(Surface.Pavers));
            Assert.That(OsmStreetTags.VergeSurfaceOf("asphalt", Surface.Pavers), Is.EqualTo(Surface.Asphalt));
        }
    }
}
