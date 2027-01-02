using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;
using OpenSquare.Core.Sky;
using OpenSquare.Core.Terrain;
using UnityEngine;
using UnityEngine.TestTools;

namespace OpenSquare.Tests
{
    /// <summary>Climate files and time zones kept with a map folder (issue #341). Unity only: MapStorage uses JsonUtility.</summary>
    public class MapClimateStorageTests
    {
        string m_Folder;

        [SetUp]
        public void SetUp() => m_Folder = Path.Combine(Path.GetTempPath(), "OpenSquareClimateTest_" + System.Guid.NewGuid().ToString("N"));

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(m_Folder))
            {
                Directory.Delete(m_Folder, true);
            }
        }

        [Test]
        public void ARealMapKeepsItsZoneAndItsNearestStationsClimate()
        {
            MapDefinition d = MapDefinition.Create(1024f, 1024f, 8f);
            d.CentreLatitude = 41.80;
            d.CentreLongitude = -6.73;
            MapStorage.WriteTiles(m_Folder, "Bragança", d, new FlatHeightSource(700f));

            Assert.That(File.Exists(Path.Combine(m_Folder, ClimateFile.FileName)), Is.True);
            Assert.That(File.ReadAllText(Path.Combine(m_Folder, MapStorage.MapFileName)), Does.Contain("\"TimeZone\": \"Europe/Lisbon\""));

            TerrainMap map = MapStorage.Load(m_Folder, out _);
            Assert.That(map.TimeZoneId, Is.EqualTo("Europe/Lisbon"));
            Assert.That(map.Climate, Is.Not.Null);
            Assert.That(map.Climate.Name, Is.EqualTo("Bragança"));
            Assert.That(map.Climate.MeanTemperature, Is.EqualTo(ClimateCatalog.Named("Bragança").MeanTemperature));
        }

        [Test]
        public void ARealMapFarFromTheStationsHasItsPlacesClimateAtItsHeight()
        {
            MapDefinition d = MapDefinition.Create(1024f, 1024f, 8f);
            d.CentreLatitude = -1.29;
            d.CentreLongitude = 36.82;
            MapStorage.WriteTiles(m_Folder, "Nairobi", d, new FlatHeightSource(1700f));
            TerrainMap map = MapStorage.Load(m_Folder, out _);
            Assert.That(map.TimeZoneId, Is.EqualTo("Africa/Nairobi"));
            Assert.That(map.Climate.StationHeight, Is.EqualTo(1700f).Within(1f));
            Assert.That(map.Climate.AnnualMeanTemperature, Is.EqualTo(19f).Within(2f));
            Assert.That(File.ReadAllText(Path.Combine(m_Folder, ClimateFile.FileName)), Does.Contain("CRU TS"));
        }

        [Test]
        public void AMapMadeBeforeTheWorldGridGetsItsPlacesClimateAndClock()
        {
            MapDefinition d = MapDefinition.Create(1024f, 1024f, 8f);
            d.CentreLatitude = 19.08;
            d.CentreLongitude = 72.88;
            MapStorage.WriteTiles(m_Folder, "Mumbai", d, new FlatHeightSource(10f));
            string file = Path.Combine(m_Folder, ClimateFile.FileName), json = Path.Combine(m_Folder, MapStorage.MapFileName);
            MapStorage.WriteClimate(m_Folder, ClimateCatalog.Generic(19.08), ClimateCatalog.GenericSource);
            File.WriteAllText(json, File.ReadAllText(json).Replace("Asia/Kolkata", "Etc/GMT-5"));
            string before = File.ReadAllText(file);

            TerrainMap map = MapStorage.Load(m_Folder, out _);
            Assert.That(map.Climate.Precipitation[6], Is.GreaterThan(500f), "the monsoon");
            Assert.That(map.TimeZoneId, Is.EqualTo("Asia/Kolkata"));
            Assert.That(File.ReadAllText(file), Is.EqualTo(before), "the file stays as it was");

            // One a player changed is the player's, though its source still says the game's.
            Climate edited = ClimateCatalog.Generic(19.08);
            edited.Precipitation[6] = 77f;
            MapStorage.WriteClimate(m_Folder, edited, ClimateCatalog.GenericSource);
            Assert.That(MapStorage.Load(m_Folder, out _).Climate.Precipitation[6], Is.EqualTo(77f).Within(1e-3f));

            // The same numbers from anywhere else are the player's.
            MapStorage.WriteClimate(m_Folder, ClimateCatalog.Generic(19.08), "edited");
            Assert.That(MapStorage.Load(m_Folder, out _).Climate.Precipitation[6], Is.EqualTo(ClimateCatalog.Generic(19.08).Precipitation[6]).Within(1e-3f));
        }

        [Test]
        public void AnInventedMapKeepsItsHazards()
        {
            MapDefinition d = MapDefinition.Create(2048f, 2048f, 8f);
            var invented = new TerrainMap(d, new ProceduralHeightSource(ProceduralSettings.Default(5))) { HazardsId = "earthquakes" };
            Assert.That(MapStorage.FromDescription(MapStorage.Describe(invented, "Invented"), null, out _).HazardsId, Is.EqualTo("earthquakes"));
            invented.HazardsId = null;
            Assert.That(MapStorage.FromDescription(MapStorage.Describe(invented, "Invented"), null, out _).HazardsId, Is.Null);
        }

        [Test]
        [Category(TestCategories.Slow)]
        public void AMapTheFirstReleaseWouldPlayDifferentlyHasAVersionItRefuses()
        {
            // 0.1.0-rc.1 reads map.json up to version 5 and looks at neither the generator nor the hazards.
            MapDefinition d = MapDefinition.Create(2048f, 2048f, 8f);
            foreach (int shape in new[] { 0, 3, ProceduralSettings.CurrentShape })
            foreach (string hazards in new[] { null, "usual", "earthquakes" })
            {
                ProceduralSettings s = ProceduralSettings.Default(5);
                s.Shape = shape;
                using var map = new TerrainMap(d, new ProceduralHeightSource(s)) { HazardsId = hazards };
                string json = MapStorage.Describe(map, "Invented");
                bool same = shape <= 3 && hazards != "earthquakes";
                Assert.That(json, Does.Contain(!same ? "\"Version\": 6" : shape == 3 ? "\"Version\": 4" : "\"Version\": 1"), $"generator {shape}, hazards {hazards}");
                using TerrainMap read = MapStorage.FromDescription(json, null, out _);
                Assert.That(((ProceduralHeightSource)read.Source).Settings.Shape, Is.EqualTo(shape));
                Assert.That(read.HazardsId, Is.EqualTo(hazards));
            }

            // Whatever its ground is kept as; and a kind this game does not have is never played as the usual ones.
            using var flat = new TerrainMap(d, new FlatHeightSource(10f)) { HazardsId = "quiet" };
            string plain = MapStorage.Describe(flat, "Flat");
            Assert.That(plain, Does.Contain("\"Version\": 6"));
            Assert.Throws<InvalidDataException>(() => MapStorage.FromDescription(plain.Replace("\"quiet\"", "\"dragons\""), null, out _));
        }

        [Test]
        public void AHandEditedClimateFileIsUsedAndABrokenOneFallsBack()
        {
            MapDefinition d = MapDefinition.Create(1024f, 1024f, 8f);
            d.CentreLatitude = 38.72;
            d.CentreLongitude = -9.14;
            MapStorage.WriteTiles(m_Folder, "Lisboa", d, new FlatHeightSource(50f));

            Climate wetter = ClimateCatalog.Lisbon;
            wetter.Name = "Wetter Lisbon";
            wetter.Precipitation[0] = 300f;
            MapStorage.WriteClimate(m_Folder, wetter, "edited");
            Assert.That(MapStorage.Load(m_Folder, out _).Climate.Precipitation[0], Is.EqualTo(300f));

            File.WriteAllText(Path.Combine(m_Folder, ClimateFile.FileName), "{ \"Name\": \"half\" }");
            LogAssert.Expect(LogType.Warning, new Regex("climate comes from the stations"));
            Assert.That(MapStorage.Load(m_Folder, out _).Climate, Is.Null);
        }

        [Test]
        public void AGeneratedMapKeepsItsChosenClimateInTheFolderAndInSaves()
        {
            MapDefinition d = MapDefinition.Create(2048f, 2048f, 8f);
            MapStorage.WriteProcedural(m_Folder, "Invented", d, ProceduralSettings.Default(5), "Funchal");
            TerrainMap map = MapStorage.Load(m_Folder, out _);
            Assert.That(map.ClimateName, Is.EqualTo("Funchal"));
            Assert.That(map.Climate.Name, Is.EqualTo("Funchal"));
            Assert.That(map.TimeZoneId, Is.EqualTo(TimeZones.DefaultId));

            // A generated map with no folder is rebuilt from its description in a save.
            var invented = new TerrainMap(d, new ProceduralHeightSource(ProceduralSettings.Default(5))) { ClimateName = "Porto", TimeZoneId = "Europe/Lisbon" };
            TerrainMap rebuilt = MapStorage.FromDescription(MapStorage.Describe(invented, "Invented"), null, out _);
            Assert.That(rebuilt.ClimateName, Is.EqualTo("Porto"));
            Assert.That(rebuilt.TimeZoneId, Is.EqualTo("Europe/Lisbon"));
        }

        [Test]
        public void OlderMapsWithoutZoneOrClimateStillOpen()
        {
            Directory.CreateDirectory(m_Folder);
            MapDefinition d = MapDefinition.Create(1024f, 1024f, 8f);
            // map.json as written before #341: no TimeZone, no Climate.
            string json = JsonUtility.ToJson(new OldMapFile { Version = 1, Name = "Old", Definition = d, Source = "flat", FlatHeight = 3f });
            File.WriteAllText(Path.Combine(m_Folder, MapStorage.MapFileName), json);
            TerrainMap map = MapStorage.Load(m_Folder, out string name);
            Assert.That(name, Is.EqualTo("Old"));
            Assert.That(map.TimeZoneId, Is.Null);
            Assert.That(map.ClimateName, Is.Null);
            Assert.That(map.Climate, Is.Null);
            Assert.That(ClimateCatalog.ForMap(map.Climate, map.ClimateName, double.NaN, double.NaN).Name, Is.EqualTo("Lisboa"));
        }

        [System.Serializable]
        class OldMapFile
        {
            public int Version;
            public string Name;
            public MapDefinition Definition;
            public string Source;
            public float FlatHeight;
        }
    }
}
