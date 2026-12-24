using NUnit.Framework;
using OpenSquare.Core;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Transit;
using static OpenSquare.Tests.FreightFixtures;

namespace OpenSquare.Tests
{
    /// <summary>The running line is held four minutes for each train in and out of a terminal worked by a ground frame (#1363, <see cref="GroundFrame"/>).</summary>
    public class GroundFrameTests
    {
        [TearDown]
        public void TearDown()
        {
            SignallingCosts.Current = null;
            ResetRules();
        }

        static TerminalModel Joined(YardConnection by)
        {
            TerminalModel t = Terminal(1, new MapPoint(0, 0), 300f, Place(LoadingPlaceKind.ContainerPad));
            t.Connection = by;
            return t;
        }

        [Test]
        public void OnlyAGroundFrameHoldsTheLine()
        {
            Assert.That(GroundFrame.HoldTicks, Is.EqualTo(240UL * (ulong)SimConstants.TicksPerSecond));
            Assert.That(GroundFrame.Holds(Joined(YardConnection.GroundFrame)), Is.True);
            Assert.That(GroundFrame.Holds(Joined(YardConnection.Signalled)), Is.False);
            Assert.That(GroundFrame.Holds(Joined(YardConnection.None)), Is.False);
            Assert.That(GroundFrame.Holds(null), Is.False, "an old yard holds nothing");
        }

        [Test]
        public void ARulesetMayTakeTheHoldAway()
        {
            SignallingCosts.Current = new SignallingCosts { GroundFrameHoldSeconds = 0f };
            Assert.That(GroundFrame.Holds(Joined(YardConnection.GroundFrame)), Is.False);
        }

        [Test]
        public void TheHoldInAndTheHoldOutAreToldApartByTheirTicks()
        {
            const ulong arrived = 1_000;
            ulong hold = GroundFrame.HoldTicks;
            Assert.That(GroundFrame.OnTheWayIn(arrived + hold, arrived), Is.True);
            Assert.That(GroundFrame.OnTheWayIn(arrived + hold + 1, arrived), Is.False, "one that leaves was held later");
            Assert.That(GroundFrame.OnTheWayIn(0, arrived), Is.False);
        }
    }
}
