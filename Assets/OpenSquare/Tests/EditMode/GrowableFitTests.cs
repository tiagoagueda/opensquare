using System;
using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Zoning;

namespace OpenSquare.Tests
{
    /// <summary>Whether a chosen building fits a plot, and why not (issue #707). Plain .NET.</summary>
    public class GrowableFitTests
    {
        // A plot of 16 by 30 m in a zone of houses: 3 m to each side, 5 m in front, 6 m behind.
        static readonly GrowableFit.Room House = new GrowableFit.Room(10f, 19f, 10f, 480f, 0.4f, 0.6f);

        static GrowableRefusal Size(float width, float depth, float height, int storeys) =>
            GrowableFit.Size(width, depth, height, storeys, House, 0.25f);

        [Test]
        public void AHouseThatFitsIsNotRefused()
        {
            Assert.That(Size(9f, 10f, 7f, 2), Is.EqualTo(GrowableRefusal.None));
            Assert.That(Size(10.005f, 10f, 7f, 2), Is.EqualTo(GrowableRefusal.None), "rounding is not too wide");
        }

        [Test]
        public void EachLimitGivesItsOwnReason()
        {
            Assert.That(Size(0f, 10f, 7f, 2), Is.EqualTo(GrowableRefusal.NotGrowable));
            Assert.That(Size(float.NaN, 10f, 7f, 2), Is.EqualTo(GrowableRefusal.NotGrowable));
            Assert.That(Size(12f, 10f, 7f, 2), Is.EqualTo(GrowableRefusal.TooWide));
            Assert.That(Size(9f, 20f, 7f, 1), Is.EqualTo(GrowableRefusal.TooDeep));
            Assert.That(Size(9f, 10f, 14f, 3), Is.EqualTo(GrowableRefusal.TooTall));
            Assert.That(GrowableFit.Size(10f, 19f, 5f, 1, new GrowableFit.Room(10f, 19f, 10f, 400f, 0.4f, 0.6f), 0.25f), Is.EqualTo(GrowableRefusal.CoversTooMuch), "190 of 160 m2");
            Assert.That(Size(10f, 15f, 9f, 3), Is.EqualTo(GrowableRefusal.TooMuchFloor), "450 of 288 m2");
            Assert.That(Size(6f, 10f, 4f, 1), Is.EqualTo(GrowableRefusal.TooLittleFloor), "60 of 288 m2 is under a quarter");
        }

        [Test]
        public void TheMixOfUsesIsTheZones()
        {
            // Homes 85 to 100 %, shops up to 15 %, nothing else.
            float[] least = { 0.85f, 0f, 0f }, most = { 1f, 0.15f, 0f };
            Assert.That(GrowableFit.Uses(new[] { 180f, 0f, 0f }, 180f, least, most), Is.EqualTo(GrowableRefusal.None));
            Assert.That(GrowableFit.Uses(new[] { 155f, 25f, 0f }, 180f, least, most), Is.EqualTo(GrowableRefusal.None));
            Assert.That(GrowableFit.Uses(new[] { 90f, 90f, 0f }, 180f, least, most), Is.EqualTo(GrowableRefusal.WrongUses));
            Assert.That(GrowableFit.Uses(new[] { 170f, 0f, 10f }, 180f, least, most), Is.EqualTo(GrowableRefusal.WrongUses), "no offices here");
        }

        [Test]
        public void EveryRefusalSaysSomethingOfItsOwn()
        {
            var said = new HashSet<string>();
            foreach (GrowableRefusal refusal in Enum.GetValues(typeof(GrowableRefusal)))
            {
                string text = GrowableFit.Text(refusal);
                if (refusal == GrowableRefusal.None) Assert.That(text, Is.Null);
                else Assert.That(said.Add(text ?? string.Empty) && !string.IsNullOrEmpty(text), Is.True, refusal.ToString());
            }
        }
    }
}
