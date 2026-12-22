using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using OpenSquare.Core.Terrain;
using UnityEngine;

namespace OpenSquare.Tests
{
    /// <summary>
    /// core.nature (issue #956, Tools/assets/nature.py): its biomes read, every climate of the game finds the one
    /// meant for it, and every model a biome names is in the package.
    /// </summary>
    public class NaturePackTests
    {
        static string Package => Path.Combine(Application.streamingAssetsPath, "Packages", "core.nature");

        static VegetationCatalog Catalog()
        {
            var errors = new List<string>();
            var catalog = new VegetationCatalog();
            foreach (string file in Directory.GetFiles(Path.Combine(Package, "vegetation"), "*.toml"))
            {
                catalog.Add(Biome.Parse(file, File.ReadAllText(file), errors));
            }

            Assert.That(errors, Is.Empty);
            return catalog;
        }

        [Test]
        public void EveryBiomeReadsAndNamesOnlyModelsOfThePackage()
        {
            VegetationCatalog catalog = Catalog();
            Assert.That(catalog.Count, Is.EqualTo(7));
            foreach (Biome biome in catalog.All)
            {
                for (int role = 0; role <= (int)WildRole.Rock; role++)
                {
                    Assert.That(biome.Models((WildRole)role), Is.Not.Empty, $"{biome.Id} draws its {(WildRole)role}");
                    foreach (string id in biome.Models((WildRole)role))
                    {
                        Assert.That(id, Does.StartWith("core.nature/"));
                        Assert.That(File.Exists(Path.Combine(Package, "assets", id.Substring("core.nature/".Length), "asset.toml")), Is.True, id);
                    }
                }
            }
        }

        [TestCase(15.0f, 1200f, "temperate")]      // Porto
        [TestCase(17.5f, 750f, "mediterranean")]   // Lisbon
        [TestCase(19.5f, 600f, "subtropical")]     // Funchal
        [TestCase(8.5f, 550f, "temperate")]        // Warsaw
        [TestCase(3.0f, 500f, "boreal")]           // Oulu
        [TestCase(28.5f, 1800f, "tropical")]       // Bangkok
        [TestCase(26.0f, 100f, "desert")]          // Riyadh
        [TestCase(25.0f, 600f, "savanna")]
        public void EachClimateFindsItsWoods(float annualMean, float rain, string biome)
        {
            Assert.That(Catalog().For(annualMean, rain).Id, Is.EqualTo(biome));
        }
    }
}
