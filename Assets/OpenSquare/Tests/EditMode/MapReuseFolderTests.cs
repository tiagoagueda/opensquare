using System.Globalization;
using System.IO;
using NUnit.Framework;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Terrain.Import;
using OpenSquare.UI;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The new-game screen's real place reads the maps folder to decide
    /// whether the map under its name is this place (issue #1222).
    /// </summary>
    public class MapReuseFolderTests
    {
        string m_Maps;

        [SetUp]
        public void SetUp()
        {
            m_Maps = Path.Combine(Path.GetTempPath(), "os-mapreuse-" + System.Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(m_Maps);
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(m_Maps)) Directory.Delete(m_Maps, recursive: true);
        }

        static RealPlaceRequest Lisbon(double latitude = 38.72) =>
            RealPlaceRequest.FromMenu(latitude, -9.14, 12_000f, 8_000f, 8f, true, true);

        // A finished real map's map.json, as the builder writes it, with or without its layers.
        void WriteMap(string folderName, double latitude, string source = "tiles", string layers = null)
        {
            string folder = Path.Combine(m_Maps, folderName);
            Directory.CreateDirectory(folder);
            string json = string.Format(CultureInfo.InvariantCulture,
                "{{\"Version\":1,\"Name\":\"{0}\",\"Definition\":{{\"Width\":12000.0,\"Length\":8000.0,\"CellSize\":8.0,\"SeaLevel\":0.0," +
                "\"CentreLatitude\":{1},\"CentreLongitude\":-9.14,\"HeightOffset\":-500.0,\"HeightStep\":0.1}},\"Source\":\"{2}\"}}",
                folderName, latitude.ToString("R", CultureInfo.InvariantCulture), source);
            File.WriteAllText(Path.Combine(folder, MapStorage.MapFileName), json);
            if (layers != null) MapStorage.RecordLayers(folder, layers);
        }

        [Test]
        public void TheSamePlaceOpensItsMap()
        {
            WriteMap("Lisboa", 38.72, layers: RealMapLayers.All.ToString());
            Assert.That(MapCreation.CheckRealPlace("Lisboa", Lisbon(), m_Maps).Verdict, Is.EqualTo(MapReuseVerdict.Reuse));
        }

        [Test]
        public void ANewBoxUnderTheOldNameIsRefusedWithANumberedName()
        {
            WriteMap("Lisboa", 38.72, layers: RealMapLayers.All.ToString());
            MapReuseCheck check = MapCreation.CheckRealPlace("Lisboa", Lisbon(38.80), m_Maps);
            Assert.That(check.Verdict, Is.EqualTo(MapReuseVerdict.OtherPlace));
            Assert.That(check.FreeName, Is.EqualTo("Lisboa 2"));
        }

        [Test]
        public void RecordedLayersAreRead()
        {
            WriteMap("Lisboa", 38.72, layers: "water");
            RecordedPlace place = MapCreation.ReadPlace(Path.Combine(m_Maps, "Lisboa"));
            Assert.That(place.IsRealPlace);
            Assert.That(place.Layers, Is.EqualTo("water"));
            Assert.That(MapCreation.CheckRealPlace("Lisboa", Lisbon(), m_Maps).Difference, Is.EqualTo(PlaceDifference.Layers));
        }

        [Test]
        public void AnOldMapWithoutLayersIsComparedOnTheRest()
        {
            WriteMap("Lisboa", 38.72);
            Assert.That(MapCreation.ReadPlace(Path.Combine(m_Maps, "Lisboa")).Layers, Is.Null);
            Assert.That(MapCreation.CheckRealPlace("Lisboa", Lisbon(), m_Maps).Verdict, Is.EqualTo(MapReuseVerdict.Reuse));
            Assert.That(MapCreation.CheckRealPlace("Lisboa", Lisbon(38.80), m_Maps).Verdict, Is.EqualTo(MapReuseVerdict.OtherPlace));
        }

        [Test]
        public void AnInventedMapUnderTheNameIsNotThisPlace()
        {
            WriteMap("Lisboa", 38.72, source: "procedural"); // same box, but not a real place
            Assert.That(MapCreation.CheckRealPlace("Lisboa", Lisbon(), m_Maps).Difference, Is.EqualTo(PlaceDifference.NotARealPlace));
        }

        [Test]
        public void AFolderWithoutAFinishedMapIsBuilt()
        {
            Directory.CreateDirectory(Path.Combine(m_Maps, "Lisboa"));
            Assert.That(MapCreation.CheckRealPlace("Lisboa", Lisbon(), m_Maps).Verdict, Is.EqualTo(MapReuseVerdict.Build));
        }
    }
}
