using NUnit.Framework;
using OpenSquare.Core.Rendering;

namespace OpenSquare.Tests
{
    /// <summary>The tick log switch's figures (issues #1031, #1013, #816).</summary>
    public class TickLogTests
    {
        [Test]
        public void TheSwitchIsAskedByName()
        {
            Assert.IsTrue(TickLog.Asked(new[] { "game.exe", "-osticklog" }));
            Assert.IsFalse(TickLog.Asked(new[] { "game.exe" }));
            Assert.IsFalse(TickLog.Asked(null));
        }

        [Test]
        public void TheLineHasTheTicksTheFramesAndTheSlowOnes()
        {
            var log = new TickLog();
            log.RecordTick(0.010);
            log.RecordTick(0.040);
            log.RecordTick(double.NaN);
            log.RecordFrame(0.020);
            log.RecordFrame(0.0);
            Assert.AreEqual(2, log.Ticks);
            Assert.AreEqual(1, log.Frames);
            string line = log.TakeLine(1, 0.5);
            StringAssert.StartsWith(TickLog.Prefix, line);
            StringAssert.Contains("speed 1x asked, 0.50x reached", line);
            StringAssert.Contains("ticks 2:", line);
            StringAssert.Contains("1 over 33 ms", line);
            StringAssert.Contains("frames 1:", line);
            StringAssert.Contains("50.0 fps", line);
            Assert.AreEqual(0, log.Ticks);
        }

        [Test]
        public void NoReachedSpeedIsUnknown()
        {
            StringAssert.Contains("unknown reached", new TickLog().TakeLine(0, null));
        }
    }
}
