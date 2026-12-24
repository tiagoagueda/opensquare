using System;
using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Regions;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Zoning;

namespace OpenSquare.Tests
{
    /// <summary>
    /// What a game's regions decide (#962): the looks assets are drawn in and the kit whose signs and
    /// markings stand follow its home regions, never the ones a sandbox player adds to the menus.
    /// </summary>
    public class GameRegionsTests
    {
        TerrainMap m_Map;
        RegionKitCatalog m_Kits;
        IReadOnlyList<string> m_RulesetRegions;
        string m_RulesetCountry;

        [SetUp]
        public void AnInventedMap()
        {
            m_Map = new TerrainMap(MapDefinition.Create(2048f, 2048f, 8f), new FlatHeightSource(0f));
            m_Kits = RegionKitCatalog.Current;
            m_RulesetRegions = ActiveRegions.RulesetRegions;
            m_RulesetCountry = BuildingStyles.RulesetCountry;
            var kits = new RegionKitCatalog();
            kits.Add(RegionKit.Parse("asia", "id = \"east-asia\"\nname = \"East Asia\"\nregion = \"east-asia\"\n", null));
            kits.Add(RegionKit.Parse("europe", "id = \"europe\"\nname = \"Europe\"\nregion = \"europe\"\n", null));
            RegionKitCatalog.Use(kits);
            BuildingStyles.RulesetCountry = string.Empty;
        }

        [TearDown]
        public void PutBack()
        {
            GameRegions.Apply(null);
            RegionKitCatalog.Use(m_Kits);
            ActiveRegions.RulesetRegions = m_RulesetRegions;
            BuildingStyles.RulesetCountry = m_RulesetCountry;
            m_Map.Dispose();
        }

        [Test]
        public void ASandboxPlayersExtraRegionsChangeNoLookAndNoKit()
        {
            ActiveRegions.RulesetRegions = new[] { "east-asia" };
            var setup = new GameSetup { Mode = GameMode.Sandbox, ChosenRegions = new[] { "europe" } };
            GameRegions.Choose(setup, m_Map);
            GameRegions.Apply(setup, m_Map);
            Assert.That(ActiveRegions.IsActive("europe"), Is.True, "the menus show both");
            Assert.That(ActiveRegions.IsActive("east-asia"), Is.True);
            Assert.That(RegionLooks.Home, Is.EqualTo(new[] { "east-asia" }));
            Assert.That(RegionKitCatalog.InForce?.Id, Is.EqualTo("east-asia"));
        }

        [Test]
        public void AMapWhereEveryRegionIsHomeHasNoLooksAndNoKit()
        {
            ActiveRegions.RulesetRegions = Array.Empty<string>();
            var setup = new GameSetup { Mode = GameMode.Sandbox };
            GameRegions.Choose(setup, m_Map);
            GameRegions.Apply(setup, m_Map);
            Assert.That(setup.Regions, Has.Length.EqualTo(WorldRegions.Count));
            Assert.That(RegionKitCatalog.RealPlace, Is.False);
            Assert.That(RegionLooks.Home, Is.Empty);
            Assert.That(RegionKitCatalog.InForce, Is.Null);
        }

        [Test]
        public void LeavingTheGameClearsThem()
        {
            ActiveRegions.RulesetRegions = new[] { "east-asia" };
            var setup = new GameSetup();
            GameRegions.Choose(setup, m_Map);
            GameRegions.Apply(setup, m_Map);
            Assert.That(RegionLooks.Home, Is.Not.Empty);
            GameRegions.Apply(null);
            Assert.That(RegionLooks.Home, Is.Empty);
            Assert.That(RegionKitCatalog.InForce, Is.Null);
        }
    }
}
