using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Terrain.Import;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    public class WaterTests
    {
        /// <summary>Ground that falls 1 m per 100 m towards +X, 50 m high at the centre.</summary>
        sealed class Slope : IElevation
        {
            public float HeightAt(in MapDefinition map, float2 xz) => 50f - xz.x * 0.01f;
        }

        static MapDefinition Map()
        {
            MapDefinition d = MapDefinition.Create(4000f, 2000f, 8f);
            d.CentreLatitude = 38.7;
            d.CentreLongitude = -9.1;
            return d;
        }

        static string Osm(string body) =>
            "<?xml version=\"1.0\"?><osm version=\"0.6\">" + body + "</osm>";

        /// <summary>A way from (x0, z0) to (x1, z1) in map metres, written as OSM lon/lat.</summary>
        static string Way(MapDefinition d, string tags, params float2[] points)
        {
            var text = "<way id=\"1\">";
            foreach (float2 p in points)
            {
                double lat = d.CentreLatitude + p.y / GeoElevationSource.MetresPerDegree;
                double lon = d.CentreLongitude + p.x / (GeoElevationSource.MetresPerDegree * Math.Cos(lat * Math.PI / 180.0));
                text += $"<nd lat=\"{lat.ToString("R", System.Globalization.CultureInfo.InvariantCulture)}\" lon=\"{lon.ToString("R", System.Globalization.CultureInfo.InvariantCulture)}\"/>";
            }

            return text + tags + "</way>";
        }

        static WaterFeatures Load(MapDefinition d, string osm, bool dryLand = false)
        {
            string path = Path.Combine(Path.GetTempPath(), "os_water_" + Guid.NewGuid().ToString("N") + ".osm");
            File.WriteAllText(path, osm);
            try
            {
                WaterFeatures features = WaterFeatures.LoadOsm(path, d, dryLand);
                features.ComputeLevels(new Slope(), d);
                return features;
            }
            finally
            {
                File.Delete(path);
            }
        }

        static (float ground, float surface) At(WaterFeatures features, float2 p)
        {
            var lines = new List<WaterLine>();
            var areas = new List<WaterArea>();
            features.Gather(new float4(p - 1f, p + 1f), lines, areas);
            float ground = new Slope().HeightAt(default, p);
            WaterFeatures.Evaluate(p, ref ground, out float surface, lines, areas);
            return (ground, surface);
        }

        [Test]
        public void RiverIsCarvedAtItsRealWidthAndFlowsDownhill()
        {
            MapDefinition d = Map();
            WaterFeatures features = Load(d, Osm(Way(d, "<tag k=\"waterway\" v=\"river\"/><tag k=\"width\" v=\"30\"/>",
                new float2(-1500f, 0f), new float2(1500f, 0f))));

            Assert.That(features.Lines.Count, Is.EqualTo(1));
            Assert.That(features.Lines[0].Width, Is.EqualTo(30f));

            (float ground, float surface) middle = At(features, new float2(0f, 0f));
            Assert.That(float.IsNaN(middle.surface), Is.False, "the river centre is wet");
            Assert.That(middle.ground, Is.LessThan(middle.surface - 1f), "the bed is below the water");

            // 14 m from the centre is inside a 30 m river; 16 m is the bank.
            Assert.That(float.IsNaN(At(features, new float2(0f, 14f)).surface), Is.False);
            Assert.That(float.IsNaN(At(features, new float2(0f, 16f)).surface), Is.True);
            Assert.That(float.IsNaN(At(features, new float2(0f, 300f)).surface), Is.True);

            // Downstream (+X, downhill) the water is lower.
            Assert.That(At(features, new float2(1000f, 0f)).surface, Is.LessThan(At(features, new float2(-1000f, 0f)).surface));
        }

        [Test]
        public void ARiverOfTheRainsIsADryBedOnDryLandAndWaterElsewhere()
        {
            MapDefinition d = Map();
            string osm = Osm(Way(d, "<tag k=\"waterway\" v=\"river\"/><tag k=\"width\" v=\"30\"/><tag k=\"name\" v=\"Oued\"/><tag k=\"intermittent\" v=\"yes\"/>",
                new float2(-1500f, 0f), new float2(1500f, 0f)));

            WaterLine bed = Load(d, osm, dryLand: true).Lines[0];
            Assert.That(bed.IsDry, Is.True);
            Assert.That(bed.Name, Is.EqualTo("Oued"));
            Assert.That(bed.Width, Is.EqualTo(30f));
            Assert.That(bed.Depth, Is.LessThanOrEqualTo(1.6f));
            WaterFeatures wet = Load(d, osm);
            Assert.That(wet.Lines[0].IsDry, Is.False);
            Assert.That(float.IsNaN(At(wet, new float2(0f, 0f)).surface), Is.False);

            // One that flows all year keeps its water in a desert.
            Assert.That(Load(d, osm.Replace("v=\"yes\"", "v=\"no\""), dryLand: true).Lines[0].IsDry, Is.False);
        }

        [Test]
        public void ALakeOfTheRainsIsASaltPanOnDryLandAndWaterElsewhere()
        {
            MapDefinition d = Map();
            string osm = Osm(Way(d, "<tag k=\"natural\" v=\"water\"/><tag k=\"water\" v=\"lake\"/><tag k=\"salt\" v=\"yes\"/><tag k=\"intermittent\" v=\"yes\"/>",
                new float2(-300f, -300f), new float2(300f, -300f), new float2(300f, 300f), new float2(-300f, 300f), new float2(-300f, -300f)));
            Assert.That(Load(d, osm).Areas.Count, Is.EqualTo(1));
            Assert.That(Load(d, osm, dryLand: true).Areas.Count, Is.EqualTo(0));

            string path = Path.Combine(Path.GetTempPath(), "os_pan_" + Guid.NewGuid().ToString("N") + ".osm");
            File.WriteAllText(path, osm);
            try
            {
                LandUseFeatures cover = LandUseFeatures.LoadCover(path, d);
                Assert.That(cover.AreaCount, Is.EqualTo(0));
                cover.AddDryBeds(Load(d, osm, dryLand: true), d);
                Assert.That(cover.AreaCount, Is.EqualTo(1));
            }
            finally
            {
                File.Delete(path);
            }
        }

        [TestCase(true, false, true)]
        [TestCase(false, true, false)]
        public void ARiversLineDecidesWhetherItsSurfaceIsDry(bool drySurface, bool dryLine, bool water)
        {
            MapDefinition d = Map();
            string Seasonal(bool on) => on ? "<tag k=\"intermittent\" v=\"yes\"/>" : string.Empty;
            string surface = Way(d, "<tag k=\"natural\" v=\"water\"/><tag k=\"water\" v=\"river\"/>" + Seasonal(drySurface),
                new float2(-900f, -40f), new float2(900f, -40f), new float2(900f, 40f), new float2(-900f, 40f), new float2(-900f, -40f));
            string line = Way(d, "<tag k=\"waterway\" v=\"river\"/>" + Seasonal(dryLine), new float2(-1500f, 0f), new float2(0f, 0f), new float2(1500f, 0f));
            foreach (string osm in new[] { Osm(surface + line), Osm(line + surface) })
            {
                WaterFeatures features = Load(d, osm, dryLand: true);
                Assert.That(features.Lines[0].IsDry, Is.EqualTo(dryLine));
                Assert.That(features.Areas.Count, Is.EqualTo(water ? 1 : 0));
                Assert.That(features.DryAreas.Count, Is.EqualTo(water ? 0 : 1));
                Assert.That(float.IsNaN(At(features, new float2(100f, 0f)).surface), Is.EqualTo(!water));
            }
        }

        [Test]
        public void ARiverDrawnUphillStaysFlatRatherThanClimbing()
        {
            MapDefinition d = Map();
            // OSM direction is the flow direction; drawn against the slope, the level may not rise.
            WaterFeatures features = Load(d, Osm(Way(d, "<tag k=\"waterway\" v=\"stream\"/>",
                new float2(1500f, 0f), new float2(-1500f, 0f))));
            float[] surface = features.Lines[0].Surface;
            for (int i = 1; i < surface.Length; i++)
            {
                Assert.That(surface[i], Is.LessThanOrEqualTo(surface[i - 1]));
            }
        }

        [Test]
        public void OnlyTaggedLakesWiderThanAPondAreKeptAsLakes()
        {
            MapDefinition d = Map();
            string Area(string tags, float x, float side) => Way(d, "<tag k=\"natural\" v=\"water\"/>" + tags,
                new float2(x, 0f), new float2(x + side, 0f), new float2(x + side, side), new float2(x, side), new float2(x, 0f));
            WaterFeatures features = Load(d, Osm(Area("<tag k=\"water\" v=\"lake\"/>", -1500f, 400f) + Area("<tag k=\"landuse\" v=\"reservoir\"/>", -1000f, 200f)
                + Area("<tag k=\"water\" v=\"river\"/>", -500f, 300f) + Area("", 0f, 300f) + Area("<tag k=\"water\" v=\"pond\"/>", 500f, 50f)));
            Assert.That(features.Areas.Count, Is.EqualTo(5));
            List<WaterPond> lakes = features.Lakes();
            Assert.That(lakes.Count, Is.EqualTo(2), "not a river's area, water without a kind, or a pond");
            Assert.That(lakes[0].Contains(-1300f, 200f), Is.True);
            Assert.That(lakes[1].Contains(-900f, 100f), Is.True);
            Assert.That(features.Ponds().Count, Is.EqualTo(1));
        }

        [Test]
        public void LakeIsFlatAndUndergroundWaterIsIgnored()
        {
            MapDefinition d = Map();
            string lake = Way(d, "<tag k=\"natural\" v=\"water\"/><tag k=\"water\" v=\"reservoir\"/>",
                new float2(-100f, -100f), new float2(100f, -100f), new float2(100f, 100f), new float2(-100f, 100f), new float2(-100f, -100f));
            string culvert = Way(d, "<tag k=\"waterway\" v=\"stream\"/><tag k=\"tunnel\" v=\"culvert\"/>",
                new float2(500f, -500f), new float2(500f, 500f));
            string fountain = Way(d, "<tag k=\"natural\" v=\"water\"/><tag k=\"water\" v=\"fountain\"/>",
                new float2(800f, 0f), new float2(810f, 0f), new float2(810f, 10f), new float2(800f, 0f));
            WaterFeatures features = Load(d, Osm(lake + culvert + fountain));

            Assert.That(features.Areas.Count, Is.EqualTo(1));
            Assert.That(features.Lines.Count, Is.EqualTo(0));

            float west = At(features, new float2(-90f, 0f)).surface;
            float east = At(features, new float2(90f, 0f)).surface;
            Assert.That(west, Is.EqualTo(east), "a lake is level");
            Assert.That(At(features, new float2(0f, 0f)).ground, Is.LessThan(west));
        }

        [Test]
        public void NarrowStreamsAreCarvedButLeftOutOfTheRaster()
        {
            MapDefinition d = Map();
            WaterFeatures features = Load(d, Osm(Way(d, "<tag k=\"waterway\" v=\"stream\"/>",
                new float2(-1500f, 0f), new float2(1500f, 0f))));
            Assert.That(features.Lines[0].Width, Is.LessThan(WaterFeatures.RibbonBelowWidth(8f)));

            (float ground, float surface) centre = At(features, new float2(0f, 0f));
            Assert.That(float.IsNaN(centre.surface), Is.True, "drawn as a ribbon, not wet samples");
            Assert.That(centre.ground, Is.LessThan(features.Lines[0].Surface[features.Lines[0].Surface.Length / 2]));

            // A sample 4 m away, between grid points, is still dipped under the water.
            Assert.That(At(features, new float2(0f, 4f)).ground, Is.LessThan(At(features, new float2(0f, 60f)).ground - 0.5f));
        }

        [Test]
        public void TheTideRisesAndFallsTwiceADayAndSwellsAtSpringTides()
        {
            Tide tide = Tide.WithRange(4f);
            Assert.That(tide.Offset(0.0), Is.EqualTo(2f).Within(1e-3f), "spring high water at hour 0");
            Assert.That(tide.Offset(Tide.LunarPeriodHours / 2), Is.EqualTo(-2f).Within(0.01f), "low water half a period later");
            Assert.That(tide.Offset(Tide.LunarPeriodHours), Is.EqualTo(2f).Within(0.02f));

            // A week later (neaps), high water only reaches about half as high.
            double neapHigh = Math.Round(Tide.SpringNeapPeriodHours / 2 / Tide.LunarPeriodHours) * Tide.LunarPeriodHours;
            Assert.That(tide.Offset(neapHigh), Is.EqualTo(1f).Within(0.1f));
            Assert.That(Tide.None.Offset(5.0), Is.EqualTo(0f));
        }

        [Test]
        public void HarmonicTidesFollowTheMoon()
        {
            var m2 = new Tide { M2Amplitude = 1f };
            Assert.That(m2.IsHarmonic, Is.True);
            Assert.That(m2.MaxRise, Is.EqualTo(1f));

            // Find a high water, then check it comes back one M2 period later and is low half way.
            double start = 24.0 * 365 * 56; // some time in 2026
            double best = start;
            for (double t = start; t < start + 13; t += 0.01)
                if (m2.Offset(t) > m2.Offset(best)) best = t;
            Assert.That(m2.Offset(best), Is.EqualTo(1f).Within(0.01f));
            Assert.That(m2.Offset(best + 12.4206), Is.EqualTo(1f).Within(0.01f));
            Assert.That(m2.Offset(best + 6.2103), Is.EqualTo(-1f).Within(0.01f));

            // M2 plus S2: springs and neaps about a week apart.
            var both = new Tide { M2Amplitude = 1f, S2Amplitude = 0.4f };
            float maxDay(double t0) { float m = 0f; for (double t = t0; t < t0 + 25; t += 0.05) m = System.Math.Max(m, both.Offset(t)); return m; }
            float a = maxDay(start), b = maxDay(start + 24 * 7.4);
            Assert.That(System.Math.Abs(a - b), Is.GreaterThan(0.4f), "spring and neap high waters differ by about 2 x S2");
        }

        [Test]
        public void TheShippedTableKnowsLisbonAndNotTheSahara()
        {
            TideTable table = TideTable.Shipped;
            Assert.That(table, Is.Not.Null);
            Assert.That(table.Count, Is.GreaterThan(10_000));

            Assert.That(table.TryGet(38.72, -9.14, 150, out Tide lisbon, out _), Is.True);
            Assert.That(lisbon.M2Amplitude, Is.InRange(0.7f, 1.4f));
            Assert.That(lisbon.TypicalSpringRange, Is.InRange(2f, 4.5f));

            Assert.That(table.TryGet(23.0, 10.0, 150, out _, out _), Is.False, "the middle of the Sahara has no tide");
        }

        /// <summary>Sea in the west (x below -1000), a low marsh beside it, and a low hollow behind a ridge.</summary>
        sealed class Coast : IElevation
        {
            public float HeightAt(in MapDefinition map, float2 p)
            {
                if (p.x < -1000f) return -5f;               // sea
                if (p.x < -500f) return 1f;                 // marsh, open to the sea, below high water
                if (p.x < -300f) return 10f;                // ridge
                if (p.x < 0f) return 0.8f;                  // hollow behind the ridge, also below high water
                return 15f;
            }
        }

        [Test]
        public void HighWaterFloodsLowLandOpenToTheSeaButNotHollowsBehindRidges()
        {
            MapDefinition d = Map();
            d.Tide = Tide.WithRange(3f);
            TidalMask mask = TidalMask.Build(new Coast(), d);
            Assert.That(mask.Reaches(new float2(-1500f, 0f)), Is.True);
            Assert.That(mask.Reaches(new float2(-750f, 0f)), Is.True, "marsh");
            Assert.That(mask.Reaches(new float2(-150f, 0f)), Is.False, "hollow");
            Assert.That(mask.Reaches(new float2(500f, 0f)), Is.False);
        }

        [Test]
        public void TheSeaFollowsTheTideAndIntertidalLandIsNotBuildable()
        {
            string folder = Path.Combine(Path.GetTempPath(), "os_tide_" + Guid.NewGuid().ToString("N"));
            try
            {
                MapDefinition d = Map();
                d.Tide = Tide.WithRange(3f);
                using (var terrain = new ImportedTerrain(new Coast(), new WaterFeatures()))
                {
                    terrain.PrepareTide(d);
                    MapStorage.WriteTiles(folder, "Coast", d, terrain, "test", null, terrain);
                }

                TerrainMap map = MapStorage.Load(folder, out _);
                Assert.That(map.Definition.Tide.SpringRange, Is.EqualTo(3f));
                Assert.That(map.Definition.IsTidal(map.WaterSurfaceAt(new float2(-1500f, 0f))), Is.True);
                Assert.That(map.IsWater(new float2(-750f, 0f)), Is.True, "the marsh floods at high water");
                Assert.That(map.IsWater(new float2(-150f, 0f)), Is.False, "the hollow stays dry");
                Assert.That(map.IsWater(new float2(500f, 0f)), Is.False);
            }
            finally
            {
                if (Directory.Exists(folder)) Directory.Delete(folder, true);
            }
        }

        [Test]
        public void ACoastlineSetsTheShoreWhereOsmDrawsIt()
        {
            MapDefinition d = Map();
            d.Tide = Tide.WithRange(2f);
            // Running north along x = 0: land on the left (west), sea on the right (east).
            WaterFeatures features = Load(d, Osm(Way(d, "<tag k=\"natural\" v=\"coastline\"/>",
                new float2(0f, -900f), new float2(0f, 900f))));
            Assert.That(features.Coastlines.Count, Is.EqualTo(1));
            features.SeaLevel = 0f;
            features.TideRise = 1f;

            // Flat ground at 0.5 m everywhere: the elevation data cannot tell land from sea.
            const int size = 16;
            var ground = new float[size * size];
            var surface = new float[size * size];
            for (int k = 0; k < ground.Length; k++) ground[k] = 0.5f;
            float2 origin = new float2(-64f, 0f);
            features.FillTile(origin, 8f, size, ground, surface, (i, j) => origin + new float2(i, j) * 8f, 8f);

            float west = ground[2 * size + 4];   // x = -32
            float east = ground[2 * size + 12];  // x = +32
            Assert.That(west, Is.GreaterThan(1f), "land side is above high water");
            Assert.That(east, Is.LessThan(1f), "sea side is below high water");
        }

        // ---------------------------------------------------------------- water below sea level (issue #1820)

        /// <summary>Ground that knows its sea and where it has data, from two functions.</summary>
        sealed class Known : IElevation, ISeaMask
        {
            public Func<float2, float> Ground = p => 0f;
            public Func<float2, bool> Sea = p => false;
            public Func<float2, bool> Data = p => true;

            public float HeightAt(in MapDefinition map, float2 p) => IsSea(map, p) ? -4f : Ground(p);
            public bool IsSea(in MapDefinition map, float2 p) => !Data(p) || Sea(p);
            public bool HasData(in MapDefinition map, float2 p) => Data(p);
        }

        static WaterFeatures LoadOn(MapDefinition d, IElevation ground, string osm)
        {
            string path = Path.Combine(Path.GetTempPath(), "os_water_" + Guid.NewGuid().ToString("N") + ".osm");
            File.WriteAllText(path, osm);
            try
            {
                WaterFeatures features = WaterFeatures.LoadOsm(path, d);
                features.ComputeLevels(ground, d);
                return features;
            }
            finally
            {
                File.Delete(path);
            }
        }

        /// <summary>The ground and water a map imported from this gets at a point.</summary>
        static (float ground, float surface) Imported(MapDefinition d, IElevation ground, WaterFeatures features, float2 at)
        {
            var terrain = new ImportedTerrain(ground, features);
            terrain.PrepareTide(d);
            int2 g = (int2)math.round((at - d.Min) / d.CellSize);
            var key = new TileKey(0, g.x >> HeightTile.Shift, g.y >> HeightTile.Shift);
            float[] heights = new float[HeightTile.Size * HeightTile.Size], surface = new float[heights.Length];
            terrain.FillTile(d, key, heights);
            terrain.FillTile(new TerrainMap(d, new FlatHeightSource(0f)), key, surface);
            int k = ((g.y & HeightTile.Mask) << HeightTile.Shift) + (g.x & HeightTile.Mask);
            return (heights[k], surface[k]);
        }

        [Test]
        public void APoldersCanalStaysBelowTheSeaAndIsNotTidal()
        {
            MapDefinition d = Map();
            d.Tide = Tide.WithRange(3f);
            // The sea in the west, a dyke, a polder at -4 m.
            var ground = new Known { Ground = p => p.x < -900f ? 6f : -4f, Sea = p => p.x < -1000f };
            WaterFeatures features = LoadOn(d, ground, Osm(Way(d, "<tag k=\"waterway\" v=\"canal\"/><tag k=\"width\" v=\"30\"/>",
                new float2(-500f, 0f), new float2(1500f, 0f))));

            (float bed, float surface) = Imported(d, ground, features, float2.zero);
            Assert.That(surface, Is.InRange(-6f, -4f), "under the polder's ground");
            Assert.That(bed, Is.LessThan(surface - 1f), "a bed is cut");
            Assert.That(d.IsTidal(surface), Is.False);
            Assert.That(float.IsNaN(Imported(d, ground, features, new float2(0f, 200f)).surface), Is.True, "the polder is dry");
            Assert.That(Imported(d, ground, features, new float2(-1500f, 0f)).surface, Is.EqualTo(0f), "the sea is the sea");
        }

        [Test]
        public void TheDeadSeaStandsAtItsOwnLevel()
        {
            MapDefinition d = Map();
            var ground = new Known { Ground = p => p.x > 0f ? -430f : -425f };
            WaterFeatures features = LoadOn(d, ground, Osm(Way(d, "<tag k=\"natural\" v=\"water\"/>",
                new float2(0f, -900f), new float2(1900f, -900f), new float2(1900f, 900f), new float2(0f, 900f), new float2(0f, -900f))));
            Assert.That(Imported(d, ground, features, new float2(1000f, 0f)).surface, Is.EqualTo(-430f));
        }

        [Test]
        public void AGreatLakePastTheTilesKeepsItsLevelAndIsNoPit()
        {
            MapDefinition d = Map();
            // 4 km of map, ground known 5 km round it, 40 km of lake to the east.
            var ground = new Known { Ground = p => p.x > 0f ? 176f : 180f, Data = p => math.all(math.abs(p) < 5000f) };
            WaterFeatures features = LoadOn(d, ground, Osm(Way(d, "<tag k=\"natural\" v=\"water\"/>",
                new float2(0f, -20000f), new float2(40000f, -20000f), new float2(40000f, 20000f), new float2(0f, 20000f), new float2(0f, -20000f))));
            (float bed, float surface) = Imported(d, ground, features, new float2(1000f, 0f));
            Assert.That(surface, Is.EqualTo(176f));
            Assert.That(bed, Is.EqualTo(174f));
        }

        [Test]
        public void TheCaspiansCoastlineRaisesNoBankAndItsWaterIsThere()
        {
            MapDefinition d = Map();
            d.Tide = Tide.WithRange(0.5f);
            // Running north along x = 0: land on the left (west), rising from the shore; the Caspian on the right.
            var ground = new Known { Ground = p => p.x < 0f ? -27.5f - p.x * 0.02f : -28f };
            WaterFeatures features = LoadOn(d, ground, Osm(Way(d, "<tag k=\"natural\" v=\"coastline\"/>",
                new float2(0f, -1200f), new float2(0f, 1200f))));
            Assert.That(features.InlandSea, Is.Not.Null);

            (float shore, float dry) = Imported(d, ground, features, new float2(-24f, 0f));
            Assert.That(shore, Is.EqualTo(-27.02f).Within(0.01f), "no bank up to high water");
            Assert.That(float.IsNaN(dry), Is.True);
            (float bed, float surface) = Imported(d, ground, features, new float2(1000f, 500f));
            Assert.That(surface, Is.EqualTo(-28f));
            Assert.That(bed, Is.EqualTo(-30f));
        }

        [Test]
        public void TheOpenSeasCoastlineStillSetsTheShore()
        {
            MapDefinition d = Map();
            d.Tide = Tide.WithRange(2f);
            var ground = new Known { Ground = p => p.x < 0f ? 0.5f : 0f, Sea = p => p.x >= 0f };
            WaterFeatures features = LoadOn(d, ground, Osm(Way(d, "<tag k=\"natural\" v=\"coastline\"/>",
                new float2(0f, -1200f), new float2(0f, 1200f))));
            Assert.That(features.Coastlines.Count, Is.EqualTo(1));
            Assert.That(features.InlandSea, Is.Null);
            Assert.That(Imported(d, ground, features, new float2(-24f, 0f)).ground, Is.GreaterThan(1f), "the land is above high water");
        }

        [Test]
        public void InventedMapsHaveTheSeaWhereTheGroundIsBelowIt()
        {
            var map = new TerrainMap(MapDefinition.Create(2048f, 2048f, 8f), new FlatHeightSource(-3f));
            Assert.That(map.WaterSurfaceAt(float2.zero), Is.EqualTo(0f));
            Assert.That(map.IsWater(float2.zero), Is.True);

            var dry = new TerrainMap(MapDefinition.Create(2048f, 2048f, 8f), new FlatHeightSource(5f));
            Assert.That(float.IsNaN(dry.WaterSurfaceAt(float2.zero)), Is.True);
            Assert.That(dry.IsWater(float2.zero), Is.False);
        }

        [Test]
        public void PlayTimeWaterWinsOverTheMapsWater()
        {
            // Issue #392: a basin over dry ground, then over the sea.
            var dry = new TerrainMap(MapDefinition.Create(2048f, 2048f, 8f), new FlatHeightSource(5f));
            var redraws = new List<float4>();
            dry.WaterChanged += redraws.Add;
            uint revision = dry.WaterRevision;
            WaterBody basin = dry.PlayWater.Add(WaterBodyKind.Basin, 128, 128, 120, 120, 136, 136, fullLevel: 8f, level: 6f);
            Assert.That(dry.WaterSurfaceAt(float2.zero), Is.EqualTo(6f));
            Assert.That(dry.WaterSample(0, 128, 128), Is.EqualTo(6f));
            Assert.That(dry.IsWater(float2.zero), Is.True);
            Assert.That(dry.WaterDepthAt(float2.zero), Is.EqualTo(1f).Within(1e-4f));
            Assert.That(dry.IsWater(new float2(200f, 0f)), Is.False, "outside its extent");
            Assert.That(redraws.Count, Is.EqualTo(1));
            Assert.That(dry.WaterRevision, Is.Not.EqualTo(revision));

            dry.PlayWater.SetLevel(basin.Id, 4f);
            Assert.That(dry.IsWater(float2.zero), Is.False, "drawn down to the bottom");
            Assert.That(dry.BankSample(0, 128, 128), Is.GreaterThan(0f), "bare bank where it was");

            var sea = new TerrainMap(MapDefinition.Create(2048f, 2048f, 8f), new FlatHeightSource(-3f));
            sea.PlayWater.Add(WaterBodyKind.Flood, 128, 128, 120, 120, 136, 136, 2f, 1.5f);
            Assert.That(sea.WaterSurfaceAt(float2.zero), Is.EqualTo(1.5f), "the play-time level wins");
            Assert.That(sea.FixedWaterSample(0, 128, 128), Is.EqualTo(0f), "the map's water is still there under it");
            Assert.That(sea.WaterSurfaceAt(new float2(400f, 0f)), Is.EqualTo(0f));
            Assert.That(sea.BankSample(0, 128, 128), Is.EqualTo(0f));
        }

        [Test]
        public void ImportedWaterIsSavedAndLoaded()
        {
            string folder = Path.Combine(Path.GetTempPath(), "os_watermap_" + Guid.NewGuid().ToString("N"));
            try
            {
                MapDefinition d = Map();
                WaterFeatures features = Load(d, Osm(Way(d, "<tag k=\"waterway\" v=\"river\"/>",
                    new float2(-1500f, 0f), new float2(1500f, 0f))));
                using (var terrain = new ImportedTerrain(new Slope(), features))
                {
                    MapStorage.WriteTiles(folder, "River", d, terrain, "test", null, terrain);
                }

                MapStorage.WriteWaterLines(folder, features.Lines);
                TerrainMap map = MapStorage.Load(folder, out _);
                Assert.That(map.WaterLines.Count, Is.EqualTo(1));
                Assert.That(map.WaterLines[0].Width, Is.EqualTo(25f));
                Assert.That(map.IsWater(new float2(0f, 0f)), Is.True);
                Assert.That(map.IsWater(new float2(0f, 200f)), Is.False);
                Assert.That(map.WaterSurfaceAt(new float2(0f, 0f)), Is.EqualTo(At(features, float2.zero).surface).Within(0.1f));
            }
            finally
            {
                if (Directory.Exists(folder)) Directory.Delete(folder, true);
            }
        }

        // ---------------------------------------------------------------- hostile answers (issue #1073)

        static string RawWay(string tags, params (string lon, string lat)[] nodes)
        {
            var text = "<way id=\"1\">";
            foreach ((string lon, string lat) in nodes) text += $"<nd lat=\"{lat}\" lon=\"{lon}\"/>";
            return text + tags + "</way>";
        }

        [Test, Timeout(30000)]
        public void AWaterAreaAtACoordinateOffTheEarthIsDroppedNotSampledForEver()
        {
            MapDefinition d = Map();
            // Four nodes at latitude 3e33: z about 3e38, where adding a step changes nothing.
            string far = RawWay("<tag k=\"natural\" v=\"water\"/>", ("-9.1", "3e33"), ("-9.0", "3e33"), ("-9.0", "3.1e33"), ("-9.1", "3.1e33"), ("-9.1", "3e33"));
            WaterFeatures features = Load(d, Osm(far));

            Assert.That(features.Areas, Is.Empty);
            Assert.That(features.Lines, Is.Empty);
        }

        [Test, Timeout(30000)]
        public void AWaterAreaOnTheOtherSideOfTheWorldIsLeftOut()
        {
            MapDefinition d = Map();
            string far = RawWay("<tag k=\"natural\" v=\"water\"/>", ("170", "80"), ("171", "80"), ("171", "81"), ("170", "81"), ("170", "80"));
            Assert.That(Load(d, Osm(far)).Areas, Is.Empty, "it is nowhere near the map");
        }

        [Test, Timeout(30000)]
        public void AnAreaAsBigAsTheWorldIsSampledInAFewThousandPointsAtMost()
        {
            MapDefinition d = Map();
            string huge = RawWay("<tag k=\"natural\" v=\"water\"/>", ("-180", "-89"), ("180", "-89"), ("180", "89"), ("-180", "89"), ("-180", "-89"));
            WaterFeatures features = Load(d, Osm(huge));

            Assert.That(features.Areas.Count, Is.EqualTo(1), "it covers the map");
            Assert.That(WaterFeatures.SampleCount(4e7f, 1f), Is.LessThanOrEqualTo(1000));
        }

        [Test]
        public void ACoordinateMustBeAPlaceOnEarth()
        {
            Assert.That(WaterFeatures.TryCoordinate("-9.1", "38.7", out double2 ok), Is.True);
            Assert.That(ok, Is.EqualTo(new double2(-9.1, 38.7)));
            foreach ((string lon, string lat) in new[] { ("0", "3e33"), ("1e5", "38"), ("-181", "0"), ("0", "90.5"), ("NaN", "0"), ("0", "Infinity"), ("x", "1"), ("", "1") })
            {
                Assert.That(WaterFeatures.TryCoordinate(lon, lat, out _), Is.False, lon + "," + lat);
            }
        }

        [Test]
        public void ARiverWhoseEndsAreAWorldApartIsDensifiedOnlyWhereItCrossesTheMap()
        {
            MapDefinition d = Map();
            string river = RawWay("<tag k=\"waterway\" v=\"river\"/>", ("-180", "38.7"), ("180", "38.7"));
            WaterFeatures features = Load(d, Osm(river));

            Assert.That(features.Lines.Count, Is.EqualTo(1));
            // About 4.4 km of map and margin at 12 m a piece: a few hundred points, not hundreds of millions.
            Assert.That(features.Lines[0].Points.Length, Is.LessThan(WaterFeatures.MaxPiecesPerSegment + 10));
            Assert.That(features.Lines[0].Surface.Length, Is.EqualTo(features.Lines[0].Points.Length));
        }

        [Test]
        public void ADensifiedLineStillRunsThroughItsOwnNodes()
        {
            MapDefinition d = Map();
            var line = new WaterLine { Points = new[] { new float2(-1500f, 0f), new float2(1500f, 0f) } };

            WaterFeatures.Densify(line, 12f, d);

            Assert.That(line.Points[0], Is.EqualTo(new float2(-1500f, 0f)));
            Assert.That(line.Points[line.Points.Length - 1], Is.EqualTo(new float2(1500f, 0f)));
            Assert.That(line.Points.Length, Is.EqualTo(251).Within(2), "a point every 12 m, as before");
            for (int i = 1; i < line.Points.Length; i++) Assert.That(line.Points[i].x, Is.GreaterThan(line.Points[i - 1].x));
        }

        [Test]
        public void AStreamIsCutAtTheMapEdgeAndNotDrawnIntoTheVoid()
        {
            MapDefinition d = Map();
            string stream = Way(d, "<tag k=\"waterway\" v=\"stream\"/>", new float2(-1500f, 0f), new float2(3000f, 0f));
            WaterFeatures features = Load(d, Osm(stream));

            Assert.That(features.Lines.Count, Is.EqualTo(1));
            WaterLine line = features.Lines[0];
            foreach (float2 p in line.Points)
            {
                Assert.That(p.x, Is.GreaterThanOrEqualTo(d.Min.x - 1.5f).And.LessThanOrEqualTo(d.Max.x + 1.5f), "no point past the map");
            }

            Assert.That(line.Surface.Length, Is.EqualTo(line.Points.Length));
        }

        [Test]
        public void AStreamThatLeavesAndComesBackIsSplitNotDrawnAcrossTheOutside()
        {
            MapDefinition d = Map();
            float edge = d.Max.x;
            string stream = Way(d, "<tag k=\"waterway\" v=\"stream\"/>",
                new float2(edge - 100f, 0f), new float2(edge + 300f, 0f), new float2(edge + 300f, 200f), new float2(edge - 100f, 200f));
            WaterFeatures features = Load(d, Osm(stream));

            Assert.That(features.Lines.Count, Is.EqualTo(2), "one piece for each time it is inside the map");
            foreach (WaterLine line in features.Lines)
            {
                foreach (float2 p in line.Points) Assert.That(p.x, Is.LessThanOrEqualTo(edge + 1.5f));
            }
        }

        [Test]
        public void AStreamEntirelyOffTheMapIsDropped()
        {
            MapDefinition d = Map();
            string stream = Way(d, "<tag k=\"waterway\" v=\"stream\"/>", new float2(d.Max.x + 500f, 0f), new float2(d.Max.x + 900f, 100f));
            WaterFeatures features = Load(d, Osm(stream));

            Assert.That(features.Lines.Count, Is.EqualTo(0));
        }

        [Test]
        public void APondOnAHillsideIsLevelAtItsLowestRimAndNotAboveTheGroundBelow()
        {
            MapDefinition d = Map();
            // 40 m across on ground that falls 1 m per 100 m towards +X: the downhill rim is 0.4 m below the uphill one.
            string pond = Way(d, "<tag k=\"natural\" v=\"water\"/>",
                new float2(-20f, -20f), new float2(20f, -20f), new float2(20f, 20f), new float2(-20f, 20f), new float2(-20f, -20f));
            WaterFeatures features = Load(d, Osm(pond));

            Assert.That(features.Areas.Count, Is.EqualTo(1));
            float lowestGround = new Slope().HeightAt(d, new float2(20f, 0f));
            Assert.That(features.Areas[0].Surface, Is.LessThanOrEqualTo(lowestGround + 0.001f), "level with the downhill rim");
            Assert.That(features.Areas[0].Surface, Is.GreaterThan(lowestGround - 0.5f));
        }

        [Test]
        public void APondIsKeptWithItsOutlineAndLevelAndABigLakeIsNot()
        {
            MapDefinition d = Map();
            string pond = Way(d, "<tag k=\"natural\" v=\"water\"/>",
                new float2(-20f, -20f), new float2(20f, -20f), new float2(20f, 20f), new float2(-20f, 20f), new float2(-20f, -20f));
            string lake = Way(d, "<tag k=\"natural\" v=\"water\"/>",
                new float2(300f, -200f), new float2(700f, -200f), new float2(700f, 200f), new float2(300f, 200f), new float2(300f, -200f));
            WaterFeatures features = Load(d, Osm(pond + lake));
            Assert.That(features.Areas.Count, Is.EqualTo(2));

            List<WaterPond> ponds = features.Ponds();
            Assert.That(ponds.Count, Is.EqualTo(1), "only the pond, 40 m across");
            Assert.That(ponds[0].Surface, Is.EqualTo(features.Areas[0].Surface));
            Assert.That(ponds[0].Contains(0f, 0f), Is.True);
            Assert.That(ponds[0].Contains(30f, 0f), Is.False, "the outline, not the grid, is the edge");
            Assert.That(ponds[0].OuterArea, Is.EqualTo(1600f).Within(1f));
        }
    }
}
