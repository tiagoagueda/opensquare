using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Terrain.Import;

namespace OpenSquare.Tests
{
    /// <summary>Which of OpenStreetMap's rivers and lakes are dry ground in a dry land (issue #1819). Unity-free.</summary>
    public class SeasonalWaterTests
    {
        static Dictionary<string, string> Tags(string text)
        {
            var tags = new Dictionary<string, string>();
            foreach (string pair in text.Split(' ')) tags[pair.Split('=')[0]] = pair.Split('=')[1];
            return tags;
        }

        [TestCase("waterway=river intermittent=yes", true)]
        [TestCase("waterway=stream intermittent=yes", true)]
        [TestCase("waterway=stream seasonal=yes", true)]
        [TestCase("waterway=river seasonal=winter", true)]
        [TestCase("waterway=river seasonal=no", false)]
        [TestCase("waterway=river intermittent=no", false)]
        [TestCase("waterway=river", false)]
        [TestCase("waterway=canal intermittent=yes", false)]
        [TestCase("waterway=ditch intermittent=yes", false)]
        [TestCase("natural=water intermittent=yes", false)]
        public void Beds(string tags, bool dry) => Assert.That(SeasonalWater.IsDryBed(Tags(tags)), Is.EqualTo(dry));

        [TestCase("natural=water water=lake intermittent=yes", LandCoverKind.Sand)]
        [TestCase("natural=water water=lake intermittent=yes salt=yes", LandCoverKind.Salt)]
        [TestCase("natural=water seasonal=wet_season", LandCoverKind.Sand)]
        [TestCase("waterway=riverbank intermittent=yes", LandCoverKind.Sand)]
        [TestCase("natural=water water=lake", null)]
        [TestCase("natural=water water=lake salt=yes", null)]
        [TestCase("natural=water water=reservoir intermittent=yes", null)]
        [TestCase("landuse=reservoir intermittent=yes", null)]
        [TestCase("landuse=basin seasonal=yes", null)]
        public void Lakes(string tags, LandCoverKind? cover)
        {
            Assert.That(SeasonalWater.CoverOf(Tags(tags)), Is.EqualTo(cover));
            Assert.That(SeasonalWater.IsDryArea(Tags(tags)), Is.EqualTo(cover.HasValue));
        }
    }
}
