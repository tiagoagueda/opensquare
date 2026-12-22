using NUnit.Framework;
using OpenSquare.Core.Rendering;

namespace OpenSquare.Tests
{
    /// <summary>Overhead wires and third rail built once per road edit, after the lanes follow it (issue #1124).</summary>
    public class LaneLagTests
    {
        [Test]
        public void NothingChangedBuildsNothing()
        {
            Assert.IsFalse(new LaneLag().ShouldBuild(false, false, false, 1));
        }

        [Test]
        public void ARoadEditWaitsForItsLanesThenBuildsOnce()
        {
            var lag = new LaneLag();
            Assert.IsFalse(lag.ShouldBuild(roadsChanged: true, lanesChanged: false, lanesBehind: true, frame: 10));
            Assert.IsTrue(lag.Waiting);
            Assert.IsFalse(lag.ShouldBuild(true, false, true, 11));
            Assert.IsTrue(lag.ShouldBuild(true, true, false, 12), "the lanes came: build now, with them");
            Assert.IsFalse(lag.Waiting);
            Assert.IsFalse(lag.ShouldBuild(false, false, false, 13), "and not again");
        }

        [Test]
        public void LanesThatNeverComeAreNotWaitedForLong()
        {
            var lag = new LaneLag();
            for (int f = 0; f < LaneLag.MaxFrames; f++) Assert.IsFalse(lag.ShouldBuild(true, false, true, 100 + f));
            Assert.IsTrue(lag.ShouldBuild(true, false, true, 100 + LaneLag.MaxFrames));
        }

        [Test]
        public void ARoadChangeWithLanesUpToDateBuildsAtOnce()
        {
            Assert.IsTrue(new LaneLag().ShouldBuild(true, false, false, 5), "no lanes to wait for (none built, or already built from these roads)");
        }

        [Test]
        public void NewLanesAloneBuildAtOnce()
        {
            Assert.IsTrue(new LaneLag().ShouldBuild(false, true, false, 5), "a lane control or ban changed the lanes, not the roads");
        }
    }
}
