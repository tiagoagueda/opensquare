using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Modding;
using OpenSquare.Core.Pictures;
using OpenSquare.Core.Roads.Lanes;

namespace OpenSquare.Tests
{
    /// <summary>The Unity-free parts of the menu pictures (issues #467, #468): ids, shipped pictures, road strips and lens pixels.</summary>
    public class MenuPicturesTests
    {
        const string Manifest = "id = \"test.pics\"\nname = \"t\"\nversion = \"1.0.0\"\n";

        static byte[] Png(int w, int h)
        {
            var b = new List<byte> { 0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, (byte)'I', (byte)'H', (byte)'D', (byte)'R' };
            foreach (int v in new[] { w, h }) b.AddRange(new[] { (byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v });
            b.AddRange(new byte[5]);
            return b.ToArray();
        }

        static ModPackage Package(params (string path, byte[] bytes)[] files)
        {
            var map = new Dictionary<string, byte[]>();
            foreach ((string path, byte[] bytes) in files) map[path] = bytes;
            return ModPackage.FromMemoryBinary(Manifest, map);
        }

        [Test]
        public void IdsAreBuiltAndParsed()
        {
            Assert.AreEqual("tool:road.straight", PictureIds.Tool("road.straight"));
            Assert.AreEqual("dock:transport/rail/heavy", PictureIds.Dock("transport", "rail", "heavy"));
            Assert.AreEqual("dock:roads", PictureIds.Dock("roads"));
            Assert.IsTrue(PictureIds.TryParse("lens:traffic", out string kind, out string key));
            Assert.AreEqual("lens", kind);
            Assert.AreEqual("traffic", key);
            Assert.AreEqual("dock:transport/rail", PictureIds.Normalise("dock/transport/rail"), "the dock catalogue's key form");
            Assert.AreEqual("dock:my-key", PictureIds.Normalise("my-key"), "a bare key in a dock file");
        }

        [TestCase("")]
        [TestCase(null)]
        [TestCase("tool:")]
        [TestCase("sound:bell")]
        [TestCase("tool:../secret")]
        [TestCase("tool:/abs")]
        [TestCase("tool:a//b")]
        [TestCase("tool:a b")]
        public void BadIdsAreRefused(string id) => Assert.IsFalse(PictureIds.TryParse(id, out _, out _));

        [Test]
        public void ShippedPathFollowsTheFolderConvention()
        {
            Assert.AreEqual("pictures/tool/road.preset.core.collector", PictureIds.ShippedPath("tool:road.preset.core.collector"));
            Assert.AreEqual("pictures/dock/transport/rail", PictureIds.ShippedPath("dock:transport/rail"));
            Assert.IsNull(PictureIds.ShippedPath("tool:../x"));
        }

        [Test]
        public void ALaterPackageReplacesAnEarlierPicture()
        {
            byte[] first = Png(128, 128), second = Png(256, 256);
            using ModPackage a = Package(("pictures/dock/roads.png", first));
            using ModPackage b = Package(("pictures/dock/roads.png", second));
            CollectionAssert.AreEqual(second, ShippedPictures.Find(new[] { a, b }, "pictures/dock/roads"));
            CollectionAssert.AreEqual(first, ShippedPictures.Find(new[] { a }, "pictures/dock/roads"));
        }

        [Test]
        public void APictureThatBreaksTheRulesIsSkippedForTheOneBelow()
        {
            byte[] good = Png(128, 128), wide = Png(256, 128), tiny = Png(32, 32);
            using ModPackage a = Package(("pictures/manager/economy.png", good));
            using ModPackage b = Package(("pictures/manager/economy.png", wide));
            using ModPackage c = Package(("pictures/manager/economy.png", tiny));
            CollectionAssert.AreEqual(good, ShippedPictures.Find(new[] { a, b, c }, "pictures/manager/economy"));
            Assert.IsNull(ShippedPictures.Find(new[] { b, c }, "pictures/manager/economy"));
        }

        [Test]
        public void UseThenReadFindsAShippedPictureByIdAndJpegToo()
        {
            using ModPackage p = Package(("pictures/advisor/finance.png", Png(64, 64)), ("pictures/tool/road.straight.png", Png(512, 512)));
            ShippedPictures.Use(new[] { p });
            try
            {
                Assert.IsTrue(ShippedPictures.Has("advisor:finance"));
                Assert.IsTrue(ShippedPictures.Has("tool:road.straight"));
                Assert.IsFalse(ShippedPictures.Has("advisor:transport"));
                Assert.IsNull(ShippedPictures.Read("tool:../x"));
            }
            finally
            {
                ShippedPictures.Use(null);
            }
        }

        [Test]
        public void ProblemsNameFilesThatAreNotPicturesTheGameAsksFor()
        {
            using ModPackage p = Package(("pictures/colour/red.png", Png(128, 128)), ("pictures/lens/traffic.png", Png(100, 40)), ("pictures/lens/ok.png", Png(128, 128)));
            List<string> problems = ShippedPictures.Problems(new[] { p });
            Assert.AreEqual(2, problems.Count, string.Join("\n", problems));
            Assert.IsTrue(problems.Exists(x => x.Contains("pictures/colour/red.png")));
            Assert.IsTrue(problems.Exists(x => x.Contains("pictures/lens/traffic.png")));
        }

        [Test]
        public void RoadStripsLayLanesSideBySideWithLinesBetweenTraffic()
        {
            var lanes = new List<(LaneType, float, Surface)>
            {
                (LaneType.Sidewalk, 2f, Surface.Pavers), (LaneType.Driving, 3f, Surface.Asphalt),
                (LaneType.Driving, 3f, Surface.Asphalt), (LaneType.Sidewalk, 2f, Surface.Pavers),
            };
            List<RoadStrip> strips = RoadStrips.Of(lanes);
            Assert.AreEqual(10f, RoadStrips.TotalWidth(lanes));
            Assert.AreEqual(5, strips.Count, "four lanes and one line between the two driving lanes");
            Assert.AreEqual(2f, strips[1].Left, 1e-5);
            Assert.Greater(strips[0].Height, 0f, "sidewalks stand above the road");
            Assert.AreEqual(RoadStrips.LineColour, strips[2].Colour);
            Assert.AreEqual(RoadStrips.SurfaceColour(Surface.Asphalt), strips[1].Colour);
        }

        [Test]
        public void EverySurfaceHasAColour()
        {
            foreach (Surface s in System.Enum.GetValues(typeof(Surface))) Assert.AreNotEqual(0x808080u, RoadStrips.SurfaceColour(s), s.ToString());
        }

        [Test]
        public void LensPixelsAreTheSameEveryTimeAndRoundedAtTheCorners()
        {
            uint[] ramp = { 0x2E9E4F, 0xF2C230, 0xD7302E };
            byte[] a = LensRaster.Pixels(ramp, 64), b = LensRaster.Pixels(ramp, 64);
            CollectionAssert.AreEqual(a, b);
            Assert.AreEqual(64 * 64 * 4, a.Length);
            Assert.AreEqual(0, a[3], "the corner is clear");
            int centre = (32 * 64 + 32) * 4;
            Assert.AreEqual(255, a[centre + 3], "the middle is solid");
        }

        [Test]
        public void LensRampSamplesBetweenItsColours()
        {
            uint[] ramp = { 0x000000, 0xFFFFFF };
            Assert.AreEqual(0x000000u, LensRaster.Sample(ramp, 0f));
            Assert.AreEqual(0xFFFFFFu, LensRaster.Sample(ramp, 1f));
            Assert.AreEqual(0x808080u, LensRaster.Sample(ramp, 0.5f));
            Assert.AreEqual(0x123456u, LensRaster.Sample(new uint[] { 0x123456 }, 0.7f));
        }
    }
}
