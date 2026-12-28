using NUnit.Framework;
using OpenSquare.Core.Geology;
using OpenSquare.Core.Sky;
using OpenSquare.Core.Terrain;

namespace OpenSquare.Tests
{
    /// <summary>The bare ground of a climate and its rock, and the height of lasting snow (issue #961), Unity-free.</summary>
    public class GroundLookTests
    {
        static CoverClimate Of(string type) => CoverClimate.From(ClimateCatalog.OfType(type));

        // The mean share of the grass hidden, 0 to 1.
        static float Shown(CoverClimate climate, GeologyUnit unit, float height = 20f, float lava = 0f)
        {
            float sum = 0f;
            int n = 0;
            for (float z = 0f; z < 4000f; z += 170f)
            for (float x = 0f; x < 4000f; x += 170f)
            {
                sum += GroundLook.At(x, z, 7, climate, unit, height, lava).A / 255f;
                n++;
            }

            return sum / n;
        }

        [Test]
        public void OnlyDryLandIsBare()
        {
            CoverClimate desert = Of("desert");
            Assert.That(GroundLook.Bareness(desert, desert.StationHeight), Is.EqualTo(1f), "Riyadh");
            foreach (string type in new[] { "temperate", "mediterranean", "continental", "subarctic", "tropical" })
            {
                CoverClimate c = Of(type);
                Assert.That(GroundLook.Bareness(c, c.StationHeight), Is.EqualTo(0f), type);
                Assert.That(Shown(c, GeologyUnit.MarlBasin), Is.EqualTo(0f), type);
            }

            Assert.That(GroundLook.Bareness(new CoverClimate(18f, 26f, 280f, 0f), 0f), Is.InRange(0.2f, 0.95f), "steppe lies between");
            Assert.That(Shown(desert, GeologyUnit.Limestone, 600f), Is.GreaterThan(0.7f));
            Assert.That(Shown(desert, GeologyUnit.Alluvium, 600f), Is.LessThan(Shown(desert, GeologyUnit.Limestone, 600f)), "green along the wadis");
        }

        [Test]
        public void SaltSandLavaAndRedEarthShowTheirColours()
        {
            CoverClimate desert = Of("desert"), wet = Of("tropical");
            GroundLook.Tone salt = GroundLook.At(5f, 5f, 1, wet, GeologyUnit.SaltFlat, 20f, 0f);
            Assert.That((salt.R, salt.G, salt.B), Is.EqualTo((GroundLook.Salt.R, GroundLook.Salt.G, GroundLook.Salt.B)));
            Assert.That(salt.A, Is.GreaterThan(220));
            Assert.That(Shown(desert, GeologyUnit.DuneSand, 600f), Is.EqualTo(1f), "open sand");
            Assert.That(Shown(wet, GeologyUnit.DuneSand), Is.InRange(0.3f, 0.7f), "dunes by a wet coast are half grown over");
            Assert.That(Shown(wet, GeologyUnit.Laterite), Is.InRange(0.2f, 0.7f));
            Assert.That(Shown(desert, GeologyUnit.Volcanic, 600f, 1f), Is.GreaterThan(Shown(wet, GeologyUnit.Volcanic, 20f, 1f)), "lava greens over in the wet");
            Assert.That(GroundLook.At(5f, 5f, 1, desert, GeologyUnit.DuneSand, -3f, 0f, dry: false).A, Is.EqualTo(0), "nothing under the sea");
            Assert.That(Shown(desert, GeologyUnit.Limestone, -85f), Is.GreaterThan(0.7f), "Death Valley is as bare as any desert (#1820)");
        }

        [Test]
        public void TheSnowLineFollowsTheClimate()
        {
            Assert.That(GroundLook.PerennialSnow(Of("temperate")), Is.InRange(2600f, 3300f), "as the Pyrenees");
            Assert.That(GroundLook.PerennialSnow(Of("subarctic")), Is.InRange(500f, 1600f), "as Lapland");
            Assert.That(GroundLook.PerennialSnow(Of("tropical")), Is.InRange(4300f, 5600f), "as Kilimanjaro and the Andes");
            Assert.That(GroundLook.PerennialSnow(new CoverClimate(-15f, 2f, 100f, 0f)), Is.EqualTo(1f), "polar: down to the sea, and never 0");
        }
    }
}
