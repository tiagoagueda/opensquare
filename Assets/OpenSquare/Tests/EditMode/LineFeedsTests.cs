using NUnit.Framework;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Utilities;

namespace OpenSquare.Tests
{
    /// <summary>Lines without electricity are told of once (#1338). Free of Unity.</summary>
    public class LineFeedsTests
    {
        GameSetup m_Setup;

        [SetUp]
        public void SetUp()
        {
            m_Setup = GameSetup.Current;
            GameSetup.Current = new GameSetup();
        }

        [TearDown]
        public void TearDown() => GameSetup.Current = m_Setup;

        static int Told(FeedWatch watch, int line, bool stands, int checks)
        {
            int told = 0;
            for (int i = 0; i < checks; i++)
            {
                if (watch.Check(line, stands)) told++;
            }

            return told;
        }

        [Test]
        public void ALineWithoutPowerIsToldOfOnceAfterAFewChecks()
        {
            var watch = new FeedWatch();
            Assert.That(Told(watch, 7, true, FeedWatch.ChecksBeforeNotice - 1), Is.Zero, "its depot may be connected any moment");
            Assert.That(watch.Check(7, true), Is.True);
            Assert.That(Told(watch, 7, true, 1000), Is.Zero, "once");
            Assert.That(Told(watch, 8, true, 10), Is.EqualTo(1), "each line for itself");
        }

        [Test]
        public void AGridThatComesAndGoesDoesNotRepeatIt()
        {
            var watch = new FeedWatch();
            Assert.That(Told(watch, 7, true, 10), Is.EqualTo(1));
            for (int i = 0; i < 20; i++)
            {
                Assert.That(Told(watch, 7, false, 5), Is.Zero);
                Assert.That(Told(watch, 7, true, 5), Is.Zero);
            }

            Assert.That(Told(watch, 7, false, FeedWatch.ChecksBeforeForgetting), Is.Zero);
            Assert.That(Told(watch, 7, true, 10), Is.EqualTo(1), "it ran for a while: this is news again");
        }

        [Test]
        public void ALineWithPowerIsNotToldOfAndOneGoneIsForgotten()
        {
            var watch = new FeedWatch();
            Assert.That(Told(watch, 7, true, FeedWatch.ChecksBeforeNotice - 1), Is.Zero);
            Assert.That(watch.Check(7, false), Is.False);
            Assert.That(Told(watch, 7, true, FeedWatch.ChecksBeforeNotice - 1), Is.Zero, "the count starts again");

            Told(watch, 8, true, 10);
            watch.Keep(new[] { 7 });
            Assert.That(Told(watch, 8, true, 10), Is.EqualTo(1), "another line with its number");
            watch.Clear();
            Assert.That(Told(watch, 8, true, 10), Is.EqualTo(1), "another city's line with its number");
        }

        [Test]
        public void TheWordsNameTheLinesTheCauseAndWhatToDo()
        {
            Assert.That(LineFeeds.Standing("trams"), Is.EqualTo("No electricity: its trams stand."));
            string one = LineFeeds.NoticeBody(new[] { "12 Harbour" }, PowerService.NotConnected, 150);
            Assert.That(one, Does.StartWith("The vehicles of line 12 Harbour stand. Its depot is not connected"));
            Assert.That(one, Does.Contain("150 m"));
            Assert.That(LineFeeds.NoticeBody(new[] { "4", "9" }, PowerService.NotConnected, 150), Does.Contain("4, 9."));
            Assert.That(LineFeeds.Cause(PowerService.Shed, 150), Does.Contain("not enough electricity"));
            Assert.That(LineFeeds.Cause(PowerService.Tripped, 150), Does.Contain("overloaded"));
        }
    }
}
