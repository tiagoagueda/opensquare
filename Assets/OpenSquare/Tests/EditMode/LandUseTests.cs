using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Terrain.Import;
using OpenSquare.Core.Terrain.Layers;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    public class LandUseTests
    {
        static MapDefinition Map()
        {
            MapDefinition d = MapDefinition.Create(4000f, 2000f, 8f);
            d.CentreLatitude = 38.7;
            d.CentreLongitude = -9.1;
            return d;
        }

        static float2[] Corners(float2 centre, float half) =>
            new[] { centre + new float2(-half, -half), centre + new float2(half, -half), centre + new float2(half, half), centre + new float2(-half, half), centre + new float2(-half, -half) };

        static string Square(MapDefinition d, float2 centre, float half, string tags) =>
            "<way id=\"1\">" + Nodes(d, Corners(centre, half)) + tags + "</way>";

        static string Nodes(MapDefinition d, params float2[] points)
        {
            string text = string.Empty;
            foreach (float2 p in points)
            {
                double lat = d.CentreLatitude + p.y / GeoElevationSource.MetresPerDegree;
                double lon = d.CentreLongitude + p.x / (GeoElevationSource.MetresPerDegree * Math.Cos(lat * Math.PI / 180.0));
                text += $"<nd lat=\"{lat.ToString("R", System.Globalization.CultureInfo.InvariantCulture)}\" lon=\"{lon.ToString("R", System.Globalization.CultureInfo.InvariantCulture)}\"/>";
            }

            return text;
        }

        static LandUseFeatures Load(MapDefinition d, string body, bool cover = false)
        {
            string path = Path.Combine(Path.GetTempPath(), "os_landuse_" + Guid.NewGuid().ToString("N") + ".osm");
            File.WriteAllText(path, "<?xml version=\"1.0\"?><osm>" + body + "</osm>");
            try { return cover ? LandUseFeatures.LoadCover(path, d) : LandUseFeatures.LoadOsm(path, d); }
            finally { File.Delete(path); }
        }

        [Test]
        public void ClassifiesOsmTags()
        {
            Assert.That(LandUseFeatures.Classify(new Dictionary<string, string> { { "landuse", "residential" } }), Is.EqualTo(LandUse.Residential));
            Assert.That(LandUseFeatures.Classify(new Dictionary<string, string> { { "landuse", "landfill" } }), Is.EqualTo(LandUse.IndustrialHeavy));
            Assert.That(LandUseFeatures.Classify(new Dictionary<string, string> { { "natural", "wood" } }), Is.EqualTo(LandUse.Natural));
            Assert.That(LandUseFeatures.Classify(new Dictionary<string, string> { { "leisure", "park" } }), Is.EqualTo(LandUse.Park));
            Assert.That(LandUseFeatures.Classify(new Dictionary<string, string> { { "boundary", "protected_area" }, { "landuse", "forest" } }), Is.EqualTo(LandUse.Protected));
            Assert.That(LandUseFeatures.Classify(new Dictionary<string, string> { { "natural", "dune" } }), Is.EqualTo(LandUse.Natural), "#1628");
            Assert.That(LandUseFeatures.Classify(new Dictionary<string, string> { { "natural", "beach" } }), Is.EqualTo(LandUse.Natural));
            Assert.That(LandUseFeatures.Classify(new Dictionary<string, string> { { "highway", "primary" } }), Is.Null);
        }

        [Test]
        public void ClassifiesWhatCoversTheLand()
        {
            // Issue #956: a real map's cover layer, drawn as woods, heath, marsh and rock.
            Assert.That(LandUseFeatures.ClassifyCover(new Dictionary<string, string> { { "landuse", "forest" } }), Is.EqualTo(LandCoverKind.Woods));
            Assert.That(LandUseFeatures.ClassifyCover(new Dictionary<string, string> { { "natural", "wood" } }), Is.EqualTo(LandCoverKind.Woods));
            Assert.That(LandUseFeatures.ClassifyCover(new Dictionary<string, string> { { "natural", "heath" } }), Is.EqualTo(LandCoverKind.Heath));
            Assert.That(LandUseFeatures.ClassifyCover(new Dictionary<string, string> { { "natural", "scrub" } }), Is.EqualTo(LandCoverKind.Heath));
            Assert.That(LandUseFeatures.ClassifyCover(new Dictionary<string, string> { { "natural", "wetland" } }), Is.EqualTo(LandCoverKind.Wetland));
            Assert.That(LandUseFeatures.ClassifyCover(new Dictionary<string, string> { { "natural", "scree" } }), Is.EqualTo(LandCoverKind.Rock));
            Assert.That(LandUseFeatures.ClassifyCover(new Dictionary<string, string> { { "natural", "grassland" } }), Is.EqualTo(LandCoverKind.Open));
            Assert.That(LandUseFeatures.ClassifyCover(new Dictionary<string, string> { { "landuse", "residential" } }), Is.Null);
            Assert.That(LandCover.LayerName, Is.EqualTo("cover"));
        }

        [Test]
        public void SmallerAreasWinAndProtectedAreasWinOverAll()
        {
            MapDefinition d = Map();
            LandUseFeatures features = Load(d,
                Square(d, float2.zero, 600f, "<tag k=\"landuse\" v=\"residential\"/>") +
                Square(d, float2.zero, 100f, "<tag k=\"leisure\" v=\"park\"/>") +
                Square(d, new float2(400f, 0f), 150f, "<tag k=\"leisure\" v=\"nature_reserve\"/>"));

            var plan = new CategoryLayer(LandUsePlan.LayerName, d, LandUsePlan.CellFactor, features);
            Assert.That((LandUse)plan.At(new float2(-300f, 0f)), Is.EqualTo(LandUse.Residential));
            Assert.That((LandUse)plan.At(float2.zero), Is.EqualTo(LandUse.Park));
            Assert.That((LandUse)plan.At(new float2(400f, 0f)), Is.EqualTo(LandUse.Protected));
            Assert.That((LandUse)plan.At(new float2(1500f, 800f)), Is.EqualTo(LandUse.Unplanned));
        }

        [Test]
        public void ADuneFieldInAForestIsSandWithoutTrees()
        {
            // Issue #1628: dunes mapped as a relation, the outline in two ways and a wooded hole in the middle, in a forest; a pebble beach apart (#1652).
            MapDefinition d = Map();
            float2[] outer = Corners(float2.zero, 300f), inner = Corners(float2.zero, 100f);
            string body = Square(d, float2.zero, 800f, "<tag k=\"landuse\" v=\"forest\"/>") +
                "<relation id=\"2\">" +
                "<member type=\"way\" ref=\"3\" role=\"outer\">" + Nodes(d, outer[0], outer[1], outer[2]) + "</member>" +
                "<member type=\"way\" ref=\"4\" role=\"outer\">" + Nodes(d, outer[2], outer[3], outer[4]) + "</member>" +
                "<member type=\"way\" ref=\"5\" role=\"inner\">" + Nodes(d, inner) + "</member>" +
                "<tag k=\"type\" v=\"multipolygon\"/><tag k=\"natural\" v=\"dune\"/></relation>" +
                Square(d, new float2(1400f, 0f), 200f, "<tag k=\"natural\" v=\"beach\"/><tag k=\"surface\" v=\"pebbles\"/>");
            using var plan = new CategoryLayer(LandUsePlan.LayerName, d, LandUsePlan.CellFactor, Load(d, body));
            using var cover = new CategoryLayer(LandCover.LayerName, d, LandUsePlan.CellFactor, Load(d, body, cover: true));

            float2 dunes = new float2(200f, 0f), hole = float2.zero, forest = new float2(500f, 0f), pebbles = new float2(1400f, 0f), beyond = new float2(1100f, 0f);
            Assert.That(cover.At(dunes), Is.EqualTo((byte)LandCoverKind.Sand + 1));
            Assert.That(cover.At(hole), Is.EqualTo((byte)LandCoverKind.Woods + 1));
            Assert.That(cover.At(forest), Is.EqualTo((byte)LandCoverKind.Woods + 1));
            Assert.That(LandCover.KindOf(cover.At(pebbles)), Is.EqualTo(LandCoverKind.Rock));
            Assert.That(cover.At(beyond), Is.EqualTo(0));

            foreach (float2 p in new[] { dunes, hole, forest, pebbles }) Assert.That((LandUse)plan.At(p), Is.EqualTo(LandUse.Natural), "not building land");
            Assert.That(TerrainMap.TreePlanAt(plan, cover, dunes), Is.EqualTo((byte)LandUse.Unplanned), "no stand of trees on the sand");
            Assert.That(TerrainMap.TreePlanAt(plan, cover, pebbles), Is.EqualTo((byte)LandUse.Unplanned), "nor on the pebbles");
            Assert.That(TerrainMap.TreePlanAt(plan, cover, hole), Is.EqualTo((byte)LandUse.Natural));
            Assert.That(TerrainMap.TreePlanAt(plan, cover, beyond), Is.EqualTo((byte)LandUse.Unplanned));
            Assert.That(TerrainMap.TreePlanAt(plan, null, dunes), Is.EqualTo((byte)LandUse.Natural), "a map imported without the layer stays as it was");
        }

        [Test]
        public void GrasslandIsNotWoodsUnlessThePlayerPlansIt()
        {
            // Issue #1824: a steppe, and a hay meadow (farmland by the plan) the player leaves to nature later.
            MapDefinition d = Map();
            float2 steppe = float2.zero, meadow = new float2(900f, 0f);
            string body = Square(d, steppe, 300f, "<tag k=\"natural\" v=\"grassland\"/>") + Square(d, meadow, 300f, "<tag k=\"landuse\" v=\"meadow\"/>");
            using var plan = new CategoryLayer(LandUsePlan.LayerName, d, LandUsePlan.CellFactor, Load(d, body));
            using var cover = new CategoryLayer(LandCover.LayerName, d, LandUsePlan.CellFactor, Load(d, body, cover: true));
            Assert.That((LandUse)plan.At(steppe), Is.EqualTo(LandUse.Natural));
            Assert.That(TerrainMap.TreePlanAt(plan, cover, steppe), Is.EqualTo(LandCover.Grassland));
            Assert.That(TerrainMap.StandPlanAt(plan, cover, steppe, false), Is.EqualTo(Core.Forestry.ForestStands.LandTreeless));
            plan.Paint(meadow, 100f, (byte)LandUse.Natural);
            Assert.That(TerrainMap.TreePlanAt(plan, cover, meadow), Is.EqualTo((byte)LandUse.Natural));

            var stands = new Core.Forestry.ForestStands(d.Min.x, d.Min.y, d.Width, d.Length);
            stands.Sync((x, z) => TerrainMap.StandPlanAt(plan, cover, new float2(x, z), false), null, null);
            Assert.That(stands.TryGetAt(steppe.x, steppe.y, out _), Is.False);
            Assert.That(stands.TryGetAt(meadow.x, meadow.y, out _), Is.True);
        }

        [Test]
        public void ScreeMappedAsARelationIsRock()
        {
            // Issue #1652: a slope of scree mapped as a relation, with a wood in the hole. Its stands stay, as on scree mapped as a way.
            MapDefinition d = Map();
            string body = "<relation id=\"2\">" +
                "<member type=\"way\" ref=\"3\" role=\"outer\">" + Nodes(d, Corners(float2.zero, 300f)) + "</member>" +
                "<member type=\"way\" ref=\"5\" role=\"inner\">" + Nodes(d, Corners(float2.zero, 100f)) + "</member>" +
                "<tag k=\"type\" v=\"multipolygon\"/><tag k=\"natural\" v=\"scree\"/></relation>" +
                Square(d, float2.zero, 100f, "<tag k=\"natural\" v=\"wood\"/>");
            using var plan = new CategoryLayer(LandUsePlan.LayerName, d, LandUsePlan.CellFactor, Load(d, body));
            using var cover = new CategoryLayer(LandCover.LayerName, d, LandUsePlan.CellFactor, Load(d, body, cover: true));
            float2 scree = new float2(200f, 0f);
            Assert.That(cover.At(scree), Is.EqualTo((byte)LandCoverKind.Rock + 1));
            Assert.That(cover.At(float2.zero), Is.EqualTo((byte)LandCoverKind.Woods + 1));
            Assert.That(TerrainMap.TreePlanAt(plan, cover, scree), Is.EqualTo((byte)LandUse.Natural));
        }

        [Test]
        public void OfTwoAreasWithOneOutlineTheCoverDoesNotDependOnTheirOrder()
        {
            // Issue #1628: dunes and a wood, or dunes and grass, drawn on the same outline as two elements.
            MapDefinition d = Map();
            string dune = Square(d, float2.zero, 300f, "<tag k=\"natural\" v=\"dune\"/>");
            string forest = Square(d, float2.zero, 300f, "<tag k=\"landuse\" v=\"forest\"/>");
            string grass = Square(d, float2.zero, 300f, "<tag k=\"natural\" v=\"grassland\"/>");
            foreach ((string body, LandCoverKind kind) in new[]
            {
                (dune + forest, LandCoverKind.Woods), (forest + dune, LandCoverKind.Woods),
                (dune + grass, LandCoverKind.Sand), (grass + dune, LandCoverKind.Sand),
            })
            {
                using var cover = new CategoryLayer(LandCover.LayerName, d, LandUsePlan.CellFactor, Load(d, body, cover: true));
                Assert.That(cover.At(float2.zero), Is.EqualTo((byte)kind + 1));
            }
        }

        [Test]
        public void PaintingIsKeptApartAndCanBeUndone()
        {
            var map = new TerrainMap(MapDefinition.Create(2048f, 2048f, 8f), new FlatHeightSource(5f));
            CategoryLayer plan = map.LandUsePlan;
            Assert.That((LandUse)plan.At(float2.zero), Is.EqualTo(LandUse.Unplanned));

            Assert.That(plan.Paint(float2.zero, 50f, (byte)LandUse.IndustrialHeavy), Is.GreaterThan(0));
            Assert.That((LandUse)plan.At(float2.zero), Is.EqualTo(LandUse.IndustrialHeavy));
            Assert.That((LandUse)plan.Original(0, plan.CellsX(0) / 2, plan.CellsZ(0) / 2), Is.EqualTo(LandUse.Unplanned));
            Assert.That(plan.OverrideTileCount, Is.EqualTo(1));

            var stream = new MemoryStream();
            MapStorage.WriteLayerChanges(plan, new BinaryWriter(stream));
            stream.Position = 0;
            var other = new TerrainMap(MapDefinition.Create(2048f, 2048f, 8f), new FlatHeightSource(5f));
            MapStorage.ReadLayerChanges(other, new BinaryReader(stream));
            Assert.That((LandUse)other.LandUsePlan.At(float2.zero), Is.EqualTo(LandUse.IndustrialHeavy));

            plan.Paint(float2.zero, 60f, (byte)LandUse.Unplanned);
            Assert.That((LandUse)plan.At(float2.zero), Is.EqualTo(LandUse.Unplanned));
            Assert.That(LandUsePlan.AllowsPollutingIndustry(LandUse.Protected), Is.False);
        }

        [Test]
        public void ThePlanIsSavedWithTheMap()
        {
            string folder = Path.Combine(Path.GetTempPath(), "os_planmap_" + Guid.NewGuid().ToString("N"));
            try
            {
                MapDefinition d = Map();
                LandUseFeatures features = Load(d, Square(d, float2.zero, 300f, "<tag k=\"landuse\" v=\"industrial\"/>"));
                MapStorage.WriteTiles(folder, "Plan", d, new FlatHeightSource(10f));
                using (var plan = new CategoryLayer(LandUsePlan.LayerName, d, LandUsePlan.CellFactor, features))
                {
                    MapStorage.WriteCategoryLayer(folder, plan, LandUseFeatures.Attribution);
                }

                using (var cover = new CategoryLayer(LandCover.LayerName, d, LandUsePlan.CellFactor,
                    Load(d, Square(d, new float2(1000f, 500f), 200f, "<tag k=\"natural\" v=\"beach\"/>"), cover: true)))
                {
                    MapStorage.WriteCategoryLayer(folder, cover, LandUseFeatures.Attribution, skipEmpty: true);
                }

                TerrainMap map = MapStorage.Load(folder, out _);
                Assert.That(map.ImportedCover.At(new float2(1000f, 500f)), Is.EqualTo((byte)LandCoverKind.Sand + 1), "the beach (#1628)");
                Assert.That(map.ImportedCover.At(float2.zero), Is.EqualTo(0));
                Assert.That((LandUse)map.LandUsePlan.At(float2.zero), Is.EqualTo(LandUse.IndustrialLight));
                Assert.That((LandUse)map.LandUsePlan.At(new float2(1000f, 0f)), Is.EqualTo(LandUse.Unplanned));
                // Coarse levels are point samples of the same cells.
                Assert.That((LandUse)map.LandUsePlan.At(new float2(0f, 0f), 3), Is.EqualTo(LandUse.IndustrialLight));
            }
            finally
            {
                if (Directory.Exists(folder)) Directory.Delete(folder, true);
            }
        }
    }
}
