using System.Collections.Generic;
using System.Numerics;
using NUnit.Framework;
using OpenSquare.Core.Underground;

namespace OpenSquare.Tests
{
    /// <summary>Where trains can change tracks in a tunnel, and which part runs on one track while the other is closed (#1679).</summary>
    public class TunnelCrossoversTests
    {
        static TunnelCrossover Both(float at) => new TunnelCrossover { At = at, ToRight = true, ToLeft = true };

        [Test]
        public void AClosedBoreLeavesTheOtherOpenBetweenTheCrossoversOnEachSide()
        {
            // The Channel Tunnel: about 50 km, crossovers at about a third and two thirds, and one outside each end.
            var places = new List<TunnelCrossover> { Both(-500f), Both(17000f), Both(35000f), Both(50900f) };
            Assert.That(TunnelCrossovers.Section(places, 20000f, out float from, out float to), Is.True);
            Assert.That(from, Is.EqualTo(17000f));
            Assert.That(to, Is.EqualTo(35000f));
            Assert.That(TunnelCrossovers.Section(places, 100f, out from, out to), Is.True);
            Assert.That(from, Is.EqualTo(-500f));
            Assert.That(to, Is.EqualTo(17000f));
        }

        [Test]
        public void WithoutACrossoverOnBothSidesAClosureStopsBothTracks()
        {
            Assert.That(TunnelCrossovers.Section(new List<TunnelCrossover>(), 100f, out _, out _), Is.False);
            Assert.That(TunnelCrossovers.Section(new List<TunnelCrossover> { Both(500f) }, 100f, out _, out _), Is.False);
            Assert.That(TunnelCrossovers.Section(new List<TunnelCrossover> { Both(50f) }, 100f, out _, out _), Is.False);
        }

        [Test]
        public void ASingleDiagonalServesOnlyOneTrack()
        {
            var places = new List<TunnelCrossover> { new TunnelCrossover { At = 0f, ToRight = true }, new TunnelCrossover { At = 900f, ToLeft = true } };
            Assert.That(TunnelCrossovers.Section(places, 400f, leftClosed: true, out _, out _), Is.True, "off the left track, and back onto it");
            Assert.That(TunnelCrossovers.Section(places, 400f, leftClosed: false, out _, out _), Is.False);
        }

        [Test]
        public void TwoDiagonalsOneAfterTheOtherWorkAsOne()
        {
            var places = new List<TunnelCrossover> { new TunnelCrossover { At = 1200f, ToLeft = true }, new TunnelCrossover { At = 1000f, ToRight = true }, Both(5000f) };
            TunnelCrossovers.Order(places);
            Assert.That(places.Count, Is.EqualTo(2));
            Assert.That(places[0].Both, Is.True);
            Assert.That(places[0].At, Is.EqualTo(1100f));
        }

        [Test]
        public void ItsCavernSpansBothBoresAndCostsTheGroundBetweenThem()
        {
            var bores = new TunnelSection { Shape = TunnelShape.Circular, Bores = 2, OuterWidth = 8.6f, OuterHeight = 8.6f, BoreSpacing = 14f, CentreAbove = 2.5f };
            JunctionChamber cavern = TunnelCrossovers.Chamber(new Vector3(100f, -40f, 0f), Vector2.UnitX, 116f, bores, false, 1000f);
            Assert.That(cavern.Kind, Is.EqualTo(ChamberKind.Cavern));
            Assert.That(cavern.Length, Is.EqualTo(136f), "the Channel Tunnel's undersea crossover is about 160 m long");
            Assert.That(cavern.Width, Is.EqualTo(22.6f).Within(0.01f), "and about 21 m wide");
            Assert.That(cavern.Reach, Is.EqualTo(new[] { 68f, 68f }));
            ChamberPrice price = TunnelCrossovers.Price(cavern, bores, DigClass.SoftRock, 60f);
            Assert.That(price.CostCents, Is.GreaterThan(0));
            Assert.That(price.Days, Is.GreaterThan(0));

            bores.Bores = 1;
            Assert.That(TunnelCrossovers.Chamber(default, Vector2.UnitX, 116f, bores, false, 1000f).Exists, Is.False, "two tracks in one bore have the room already");
        }
    }
}
