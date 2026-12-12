using NUnit.Framework;
using OpenSquare.Core.Setup;

namespace OpenSquare.Tests.EditMode
{
    /// <summary>
    /// The graphics a first launch starts from (issue #1013): a laptop with
    /// integrated graphics gets light settings, a strong card today's.
    /// </summary>
    public class GraphicsPresetsTests
    {
        static GraphicsMachine Machine(string name, string vendor, int memoryMB, int width = 1920, int height = 1080) =>
            new GraphicsMachine { DeviceName = name, Vendor = vendor, GraphicsMemoryMB = memoryMB, ScreenWidth = width, ScreenHeight = height };

        [TestCase("Intel(R) UHD Graphics 620", "Intel")]
        [TestCase("Intel(R) Iris(R) Xe Graphics", "Intel Corporation")]
        [TestCase("AMD Radeon(TM) Graphics", "ATI Technologies Inc.")]
        [TestCase("AMD Radeon Vega 8 Graphics", "ATI")]
        [TestCase("AMD Radeon 780M", "ATI")]
        [TestCase("Apple M1", "Apple")]
        [TestCase("llvmpipe (LLVM 15.0.7, 256 bits)", "Mesa")]
        [TestCase("Microsoft Basic Render Driver", "Microsoft")]
        public void IntegratedGraphicsAreKnownByName(string name, string vendor)
        {
            Assert.That(GraphicsPresets.IsIntegrated(name, vendor), Is.True);
        }

        [TestCase("NVIDIA GeForce RTX 3060", "NVIDIA")]
        [TestCase("AMD Radeon RX 6700 XT", "ATI")]
        [TestCase("AMD Radeon RX 7600M XT", "ATI")]
        [TestCase("AMD Radeon RX Vega 56", "ATI")]
        [TestCase("Intel(R) Arc(TM) A770 Graphics", "Intel")]
        [TestCase("", "")]
        public void DiscreteCardsAreNot(string name, string vendor)
        {
            Assert.That(GraphicsPresets.IsIntegrated(name, vendor), Is.False);
        }

        [Test]
        public void ALaptopWithIntegratedGraphicsStartsLight()
        {
            // Integrated graphics report shared memory, often plenty: the name decides.
            GraphicsChoice c = GraphicsPresets.For(Machine("Intel(R) Iris(R) Xe Graphics", "Intel", 8192));
            Assert.That(c.Quality, Is.EqualTo(GraphicsPresets.Medium));
            Assert.That(c.Msaa, Is.EqualTo(1));
            Assert.That(c.ShadowDistance, Is.EqualTo(500f));
            Assert.That(c.ShadowCascades, Is.EqualTo(2));
            Assert.That(c.RenderScale, Is.EqualTo(1f), "1080p keeps the full scale");

            c = GraphicsPresets.For(Machine("Intel(R) Iris(R) Xe Graphics", "Intel", 8192, 2560, 1600));
            Assert.That(c.RenderScale, Is.EqualTo(0.8f), "above 1080p it draws at 80 %");
        }

        [Test]
        public void TheCardsMemoryChoosesForTheRest()
        {
            Assert.That(GraphicsPresets.For(Machine("NVIDIA GeForce GTX 1050", "NVIDIA", 2048)).Quality, Is.EqualTo(GraphicsPresets.Medium));
            GraphicsChoice middle = GraphicsPresets.For(Machine("NVIDIA GeForce GTX 1650", "NVIDIA", 4096));
            Assert.That(middle.Quality, Is.EqualTo(GraphicsPresets.High));
            Assert.That(middle.Msaa, Is.EqualTo(2));
            Assert.That(middle.ShadowDistance, Is.EqualTo(1000f));

            GraphicsChoice strong = GraphicsPresets.For(Machine("NVIDIA GeForce RTX 3060", "NVIDIA", 12288, 3840, 2160));
            Assert.That(strong.Quality, Is.EqualTo(GraphicsPresets.Ultra));
            Assert.That(strong.Msaa, Is.EqualTo(4));
            Assert.That(strong.ShadowDistance, Is.EqualTo(1500f));
            Assert.That(strong.ShadowCascades, Is.EqualTo(4));
            Assert.That(strong.RenderScale, Is.EqualTo(1f));

            Assert.That(GraphicsPresets.For(Machine("Unknown", "", 0)).Quality, Is.EqualTo(GraphicsPresets.Medium), "nothing known: light");
        }

        [Test]
        public void TheShortShadowsNeedTwoCascades()
        {
            Assert.That(GraphicsPresets.CascadesFor(500f), Is.EqualTo(2));
            Assert.That(GraphicsPresets.CascadesFor(1000f), Is.EqualTo(4));
            Assert.That(GraphicsPresets.CascadesFor(3000f), Is.EqualTo(4));
        }
    }
}
