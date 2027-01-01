using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Presentation.Terrain;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>Where the camera looks first in a game that opens with a town (#1793).</summary>
    public sealed class OpeningViewTests
    {
        [Test]
        public void TheCameraOpensOnTheTownNotOnAFarBuilding()
        {
            var places = new List<float2> { new float2(1000, 500), new float2(1010, 510), new float2(1020, 490), new float2(1030, 505), new float2(-3000, -3000) };
            Assert.That(MapBootstrap.TryMiddle(places, out float2 middle), Is.True);
            Assert.That(math.distance(middle, new float2(1010, 500)), Is.LessThan(30f));
            Assert.That(places, Does.Contain(middle), "a place that has a building");
        }

        [Test]
        public void AnEmptyMapHasNoTownToLookAt() =>
            Assert.That(MapBootstrap.TryMiddle(new List<float2>(), out _), Is.False);
    }
}
