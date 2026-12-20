using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Roads.Osm;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Guided trams on a central rail (#1261) in the game's cross-sections: a street's tram track takes the
    /// central rail as its gauge (the gauge menus' "Central rail"), and the city import builds a street that a
    /// guided tram way runs along with it. The rules themselves are in <see cref="GuidedTramTests"/> (Unity-free).
    /// </summary>
    public class GuidedTramSectionTests
    {
        [Test]
        public void AStreetsTramTrackTakesTheCentralRailAsItsGauge()
        {
            CrossSection street = RoadPresets.Get(RoadPresets.TramStreet);
            Assert.That(street, Is.Not.Null);
            CrossSection guided = street.WithTrackGauge(CentralRail.GaugeMm);
            Assert.That(guided.TrackGaugeMm, Is.EqualTo(CentralRail.GaugeMm));
            Assert.That(RoadSupplements.TramGaugeMm(guided), Is.EqualTo(CentralRail.GaugeMm));
            Assert.That(RoadSupplements.WithTramGauge(guided, 1435).TrackGaugeMm, Is.EqualTo(1435), "back to rails");
            Assert.That(guided.Lanes.Count(l => l.Type == LaneType.LightRail), Is.EqualTo(street.Lanes.Count(l => l.Type == LaneType.LightRail)));
        }

        [Test]
        public void TheImportBuildsAGuidedStreetWithCentralRailTrack()
        {
            var tags = new Dictionary<string, string> { ["highway"] = "tertiary", ["railway"] = "tram", ["guide_rail"] = "centre" };
            OsmStreetProfile guided = OsmStreetTags.Read(tags, false);
            Assert.That(OsmStreetSections.Make(guided).TrackGaugeMm, Is.EqualTo(CentralRail.GaugeMm));
            tags.Remove("guide_rail");
            OsmStreetProfile rails = OsmStreetTags.Read(tags, false);
            Assert.That(CentralRail.Is(OsmStreetSections.Make(rails).TrackGaugeMm), Is.False);
            Assert.That(OsmStreetSections.Make(rails).Has(LaneType.LightRail), Is.True);
        }
    }
}
