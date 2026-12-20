using NUnit.Framework;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;

namespace OpenSquare.Tests
{
    /// <summary>Gauge changers between two gauges as road presets (#1151): found by id, priced and owned as railway, the pair on the section.</summary>
    public class GaugeChangerSectionTests
    {
        [Test]
        public void ThePresetOfAPairOfGaugesIsFoundByItsId()
        {
            string id = GaugeChangers.Id(1435, 1520);
            CrossSection section = RoadPresets.Get(id);
            Assert.That(section, Is.Not.Null);
            Assert.That(section.Id, Is.EqualTo(id));
            Assert.That(section.TrackGaugeMm, Is.EqualTo(1435), "its first gauge");
            Assert.That(section.Name, Does.Contain("1435/1520"));
            Assert.That(RailSections.IsGaugeChanger(section), Is.True);
            Assert.That(RoadCosts.IsRail(section), Is.True);
            Assert.That(RoadCosts.Build(section, 100).Total, Is.EqualTo(RoadCosts.Build(RailSections.GaugeChanger(), 100).Total), "priced as the plain one");
            Assert.That(RoadPresets.Get(id, new OpenSquare.Core.Setup.TrafficSides()), Is.Not.Null);
        }

        [Test]
        public void AnIdThatIsNotAPairIsNoPreset()
        {
            Assert.That(RoadPresets.Get("core.rail.gauge-changer.1435-1435"), Is.Null);
            Assert.That(RoadPresets.Get("core.rail.gauge-changer.9-9999"), Is.Null);
            Assert.That(RailSections.GaugeChanger(1435, 1435), Is.Null);
            Assert.That(RoadPresets.Get(RailSections.GaugeChangerId).TrackGaugeMm, Is.EqualTo(1435), "the plain one as before");
        }
    }
}
