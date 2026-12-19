using NUnit.Framework;
using OpenSquare.Core.Setup;

namespace OpenSquare.Tests.EditMode
{
    /// <summary>Texture quality, texture filtering and shadow quality (issue #1268): the preset table, clamping and first-launch choices.</summary>
    public class GraphicsQualityTests
    {
        [TestCase("Very Low", 1, 0, 0)]
        [TestCase("Low", 0, 0, 0)]
        [TestCase("Medium", 0, 1, 1)]
        [TestCase("High", 0, 1, 1)]
        [TestCase("Very High", 0, 2, 2)]
        [TestCase("Ultra", 0, 2, 2)]
        [TestCase("Nonsense", 0, 1, 1)]
        public void PresetsStandForTheirValues(string preset, int texture, int filtering, int shadow)
        {
            GraphicsQuality.Values v = GraphicsQuality.ForPreset(preset);
            Assert.That(v.Texture, Is.EqualTo(texture));
            Assert.That(v.Filtering, Is.EqualTo(filtering));
            Assert.That(v.Shadow, Is.EqualTo(shadow));
        }

        [TestCase("Very Low", 0)]
        [TestCase("Low", 0)]
        [TestCase("Medium", 1)]
        [TestCase("High", 1)]
        [TestCase("Very High", 2)]
        [TestCase("Ultra", 3)]
        public void PresetsStandForTheirObjectDetail(string preset, int detail)
        {
            Assert.That(GraphicsQuality.ForPreset(preset).Detail, Is.EqualTo(detail));
        }

        [Test]
        public void ObjectDetailStepsMapToLodBiasAndMeshThreshold()
        {
            Assert.That(GraphicsQuality.LodBias(0), Is.EqualTo(0.5f));
            Assert.That(GraphicsQuality.LodBias(3), Is.EqualTo(2f));
            Assert.That(GraphicsQuality.LodBias(GraphicsQuality.Unset), Is.EqualTo(1f));
            Assert.That(GraphicsQuality.LodBias(9), Is.EqualTo(2f));
            Assert.That(GraphicsQuality.MeshLodThreshold(0), Is.EqualTo(2f));
            Assert.That(GraphicsQuality.MeshLodThreshold(3), Is.EqualTo(0.25f));
            Assert.That(GraphicsQuality.ClampDetail(GraphicsQuality.Unset), Is.EqualTo(GraphicsQuality.Unset));
            Assert.That(GraphicsQuality.ClampDetail(7), Is.EqualTo(3));
        }

        [TestCase(0.3f, 0)]
        [TestCase(0.7f, 0)]
        [TestCase(1f, 1)]
        [TestCase(1.5f, 2)]
        [TestCase(2f, 3)]
        public void NearestDetailFollowsTheLevelsLodBias(float lodBias, int step)
        {
            Assert.That(GraphicsQuality.NearestDetail(lodBias), Is.EqualTo(step));
        }

        [Test]
        public void FirstLaunchObjectDetailFollowsTheTier()
        {
            var light = GraphicsPresets.For(new GraphicsMachine { DeviceName = "Intel(R) UHD Graphics", Vendor = "Intel", GraphicsMemoryMB = 4096 });
            var middle = GraphicsPresets.For(new GraphicsMachine { DeviceName = "NVIDIA GeForce GTX 1660", Vendor = "NVIDIA", GraphicsMemoryMB = 4096 });
            var strong = GraphicsPresets.For(new GraphicsMachine { DeviceName = "NVIDIA GeForce RTX 4070", Vendor = "NVIDIA", GraphicsMemoryMB = 12288 });
            Assert.That(light.Detail, Is.EqualTo(GraphicsQuality.DetailNear));
            Assert.That(middle.Detail, Is.EqualTo(GraphicsQuality.DetailMedium));
            Assert.That(strong.Detail, Is.EqualTo(GraphicsQuality.DetailVeryFar));
        }

        [Test]
        public void ClampingKeepsUnsetAndBringsOthersInRange()
        {
            Assert.That(GraphicsQuality.ClampTexture(GraphicsQuality.Unset), Is.EqualTo(GraphicsQuality.Unset));
            Assert.That(GraphicsQuality.ClampTexture(9), Is.EqualTo(2));
            Assert.That(GraphicsQuality.ClampTexture(-5), Is.EqualTo(0));
            Assert.That(GraphicsQuality.ClampFiltering(7), Is.EqualTo(2));
            Assert.That(GraphicsQuality.ClampShadow(100), Is.EqualTo(3));
            Assert.That(GraphicsQuality.ClampShadow(0), Is.EqualTo(0));
        }

        [Test]
        public void ShadowStepsAreTheDocumentedMapSizes()
        {
            Assert.That(GraphicsQuality.ShadowResolution(0), Is.EqualTo(1024));
            Assert.That(GraphicsQuality.ShadowResolution(1), Is.EqualTo(2048));
            Assert.That(GraphicsQuality.ShadowResolution(2), Is.EqualTo(4096));
            Assert.That(GraphicsQuality.ShadowResolution(3), Is.EqualTo(8192));
            Assert.That(GraphicsQuality.ShadowResolution(GraphicsQuality.Unset), Is.EqualTo(2048));
            Assert.That(GraphicsQuality.ShadowResolution(99), Is.EqualTo(8192));
        }

        [TestCase(512, 0)]
        [TestCase(2048, 1)]
        [TestCase(3500, 2)]
        [TestCase(16384, 3)]
        public void NearestShadowStepIsFoundForTheProjectsAsset(int resolution, int step)
        {
            Assert.That(GraphicsQuality.NearestShadow(resolution), Is.EqualTo(step));
        }

        [Test]
        public void ALightFirstLaunchGetsSmallShadowMapsAndKeepsTexturesFull()
        {
            GraphicsChoice c = GraphicsPresets.For(new GraphicsMachine { DeviceName = "Intel(R) UHD Graphics 620", Vendor = "Intel", GraphicsMemoryMB = 4096, ScreenWidth = 1920, ScreenHeight = 1080 });
            Assert.That(c.Shadow, Is.EqualTo(GraphicsQuality.ShadowLow));
            Assert.That(c.Texture, Is.EqualTo(GraphicsQuality.TextureFull));
        }

        [Test]
        public void ALowMemoryCardGetsHalfTextures()
        {
            GraphicsChoice c = GraphicsPresets.For(new GraphicsMachine { DeviceName = "Some card", Vendor = "X", GraphicsMemoryMB = 1024, ScreenWidth = 1920, ScreenHeight = 1080 });
            Assert.That(c.Texture, Is.EqualTo(GraphicsQuality.TextureHalf));
        }

        [Test]
        public void AnUnknownCardGetsFullTexturesButLightShadows()
        {
            GraphicsChoice c = GraphicsPresets.For(new GraphicsMachine { GraphicsMemoryMB = 0 });
            Assert.That(c.Texture, Is.EqualTo(GraphicsQuality.TextureFull));
            Assert.That(c.Shadow, Is.EqualTo(GraphicsQuality.ShadowLow));
        }

        [Test]
        public void StrongerCardsFollowTheirPreset()
        {
            var middle = GraphicsPresets.For(new GraphicsMachine { DeviceName = "NVIDIA GeForce GTX 1660", Vendor = "NVIDIA", GraphicsMemoryMB = 4096, ScreenWidth = 1920, ScreenHeight = 1080 });
            var strong = GraphicsPresets.For(new GraphicsMachine { DeviceName = "NVIDIA GeForce RTX 4070", Vendor = "NVIDIA", GraphicsMemoryMB = 12288, ScreenWidth = 2560, ScreenHeight = 1440 });
            Assert.That(middle.Shadow, Is.EqualTo(GraphicsQuality.ForPreset(GraphicsPresets.High).Shadow));
            Assert.That(strong.Filtering, Is.EqualTo(GraphicsQuality.FilteringForced));
            Assert.That(strong.Shadow, Is.EqualTo(GraphicsQuality.ShadowHigh));
        }
    }
}
