using NUnit.Framework;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Transit;

namespace OpenSquare.Tests
{
    /// <summary>A line that stops for its power system says which system (wave 5 follow-up).</summary>
    public class PowerStopsTests
    {
        [Test]
        public void TheFirstSystemATrainCannotUseIsTheReason()
        {
            var train = new[] { PowerSystem.Ac25kV50Hz };
            var route = new[] { PowerSystem.Ac25kV50Hz, PowerSystem.Dc3kV, PowerSystem.Dc1500V };
            Assert.That(PowerStops.FirstMisfit(train, route), Is.EqualTo(PowerSystem.Dc3kV));
        }

        [Test]
        public void ARouteItsTrainsCanUseHasNoReason()
        {
            Assert.That(PowerStops.FirstMisfit(new[] { PowerSystem.Dc3kV, PowerSystem.Ac25kV50Hz }, new[] { PowerSystem.Dc3kV, PowerSystem.Ac25kV50Hz }).IsNone, Is.True);
            // A train that names no system, and track of none, fit any (as before power systems).
            Assert.That(PowerStops.FirstMisfit(new PowerSystem[0], new[] { PowerSystem.Dc3kV }).IsNone, Is.True);
            Assert.That(PowerStops.FirstMisfit(new[] { PowerSystem.Dc3kV }, new[] { default(PowerSystem) }).IsNone, Is.True);
            Assert.That(PowerStops.FirstMisfit(new[] { PowerSystem.Dc3kV }, null).IsNone, Is.True);
        }

        [Test]
        public void TheReasonNamesTheSystem()
        {
            Assert.That(PowerStops.Reason("trains", PowerSystem.Dc3kV), Is.EqualTo("Its trains cannot run on 3kV DC"));
        }

        [Test]
        public void TheNoticeListsTheFirstLinesOnly()
        {
            Assert.That(PowerStops.NoticeBody(new[] { 4, 9 }), Does.Contain("4, 9."));
            Assert.That(PowerStops.NoticeBody(new[] { 1, 2, 3, 4, 5, 6, 7 }), Does.Contain("1, 2, 3, 4, 5..."));
        }
    }
}
