using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Terrain;

namespace OpenSquare.Tests
{
    /// <summary>Where the contour lines' heights are written (#413).</summary>
    public class ContourLabelPlacesTests
    {
        [Test]
        public void TheMajorIntervalIsEveryFifthLine()
        {
            Assert.That(ContourLabelPlaces.Major(10f), Is.EqualTo(50f));
            Assert.That(ContourLabelPlaces.Major(0.5f), Is.EqualTo(2.5f));
        }

        [Test]
        public void ALabelWalksUphillOntoTheNearestMajorLine()
        {
            // Rises 1 m every metre east: the 50 m line is at x = 50.
            bool found = ContourLabelPlaces.TryFind((x, z) => x, 42f, 7f, 50f, 100f, out float atX, out float atZ, out float value);
            Assert.That(found, Is.True);
            Assert.That(value, Is.EqualTo(50f));
            Assert.That(atX, Is.EqualTo(50f).Within(0.05f));
            Assert.That(atZ, Is.EqualTo(7f).Within(0.05f));
        }

        [Test]
        public void ALabelWalksDownhillWhenTheLineIsBelow()
        {
            // Falls 2 m every metre north; at z = 6 the ground is 88 m, the 100 m line is nearer than 50, at z = 0.
            bool found = ContourLabelPlaces.TryFind((x, z) => 100f - 2f * z, 3f, 6f, 50f, 40f, out float atX, out float atZ, out float value);
            Assert.That(found, Is.True);
            Assert.That(value, Is.EqualTo(100f));
            Assert.That(atZ, Is.EqualTo(0f).Within(0.05f));
            Assert.That(atX, Is.EqualTo(3f).Within(0.05f));
        }

        [Test]
        public void LinesUnderTheSeaAreFoundToo()
        {
            bool found = ContourLabelPlaces.TryFind((x, z) => -x, 12f, 0f, 10f, 30f, out float atX, out _, out float value);
            Assert.That(found, Is.True);
            Assert.That(value, Is.EqualTo(-10f));
            Assert.That(atX, Is.EqualTo(10f).Within(0.05f));
        }

        [Test]
        public void FlatGroundOrNoLineWithinReachGivesNoLabel()
        {
            Assert.That(ContourLabelPlaces.TryFind((x, z) => 12f, 0f, 0f, 50f, 100f, out _, out _, out _), Is.False);
            // Gentle slope: the nearest line is 20 m away but the reach is 5 m.
            Assert.That(ContourLabelPlaces.TryFind((x, z) => x, 30f, 0f, 50f, 5f, out _, out _, out _), Is.False);
            Assert.That(ContourLabelPlaces.TryFind((x, z) => x, 30f, 0f, 0f, 5f, out _, out _, out _), Is.False);
            Assert.That(ContourLabelPlaces.TryFind(null, 30f, 0f, 50f, 5f, out _, out _, out _), Is.False);
        }

        [Test]
        public void LabelsStayApart()
        {
            var placed = new List<(float x, float z)> { (0f, 0f), (200f, 0f) };
            Assert.That(ContourLabelPlaces.FarFromAll(placed, 50f, 50f, 100f), Is.False);
            Assert.That(ContourLabelPlaces.FarFromAll(placed, 100f, 120f, 100f), Is.True);
            Assert.That(ContourLabelPlaces.FarFromAll(new List<(float x, float z)>(), 0f, 0f, 100f), Is.True);
        }
    }
}
