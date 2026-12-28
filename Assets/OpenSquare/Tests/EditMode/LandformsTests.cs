using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using OpenSquare.Core.Disasters;
using OpenSquare.Core.Geology;
using OpenSquare.Core.Sky;
using OpenSquare.Core.Terrain;

namespace OpenSquare.Tests
{
    /// <summary>The shapes of the ground by climate and rock (issue #961): their files, which a map takes, and each shape on made-up ground. Unity-free.</summary>
    public class LandformsTests
    {
        const int N = 193;
        const float Cell = 64f, Side = (N - 1) * Cell; // 12,3 km

        static LandformCatalog Shipped(out List<string> errors)
        {
            string folder = null;
            foreach (string begin in new[] { TestContext.CurrentContext.TestDirectory, Directory.GetCurrentDirectory() })
            {
                for (string d = Path.GetFullPath(begin); d != null && folder == null; d = Path.GetDirectoryName(d))
                {
                    string candidate = Path.Combine(d, "Assets", "StreamingAssets", "Packages", "core.landforms", "landforms");
                    if (Directory.Exists(candidate)) folder = candidate;
                }
            }

            Assert.That(folder, Is.Not.Null, "core.landforms not found");
            errors = new List<string>();
            var catalog = new LandformCatalog();
            string[] files = Directory.GetFiles(folder, "*.toml");
            Array.Sort(files, StringComparer.Ordinal);
            foreach (string file in files)
            {
                Landform f = Landform.Parse(Path.GetFileName(file), File.ReadAllText(file), errors);
                if (f != null) Assert.That(f.Id, Is.EqualTo(Path.GetFileNameWithoutExtension(file)), "the file is named for its id");
                catalog.Add(f);
            }

            return catalog;
        }

        static LandformSet SetOf(CoverClimate climate, params Landform[] forms) => new LandformSet
        {
            Forms = forms, Annual = climate.MeanTemperature, Warmest = climate.WarmestMonth, Rain = climate.Precipitation, StationHeight = climate.StationHeight, WindX = 1f,
        };

        static readonly CoverClimate Desert = new CoverClimate(26f, 36f, 100f, 0f), Wet = new CoverClimate(27f, 29f, 1600f, 0f), Mild = new CoverClimate(12f, 19f, 900f, 0f);

        // A map made as ProceduralHeightSource makes one: the shapes on the noise, the wearing, the drainage, the shapes on the worn ground.
        static LandformField Make(LandformSet set, Func<float, float, float> ground, GeologyUnit unit, uint seed, out TerrainDrainage drainage, out float[] before)
        {
            var raw = new float[N * N];
            for (int j = 0; j < N; j++)
            for (int i = 0; i < N; i++) raw[j * N + i] = ground(i * Cell, j * Cell);
            before = (float[])raw.Clone();
            var field = new LandformField(set, seed, 0f, 0f, 0f, Side, Side, N, N, Cell, raw, (x, z) => unit);
            for (int j = 0; j < N; j++)
            for (int i = 0; i < N; i++) raw[j * N + i] = field.Before(i * Cell, j * Cell, raw[j * N + i]);
            drainage = TerrainDrainage.Build(N, N, Cell, 0f, raw, DrainageOptions.For(0.5f), new DrainageInputs { Shaper = field });
            field.Finish(drainage);
            return field;
        }

        // Dry, nearly level land well above the sea, falling gently to the east.
        static float Plain(float x, float z) => 80f - 0.001f * x + 2f * (float)GeoNoise.Fractal(5u, x / 900.0, z / 900.0);

        static float Hills(float x, float z) => 60f + 500f * (float)GeoNoise.Fractal(9u, x / 3000.0, z / 3000.0);

        static float After(LandformField f, TerrainDrainage d, int cell) => f.After(cell % N * Cell, cell / N * Cell, d.Ground[cell]);

        // ---- The files ----

        [Test]
        public void EveryShippedLandformReadsAndEveryShapeHasOne()
        {
            LandformCatalog catalog = Shipped(out List<string> errors);
            Assert.That(errors, Is.Empty, string.Join("\n", errors));
            for (int form = 0; form < Landform.FormWords.Length; form++)
            {
                bool any = false;
                foreach (Landform f in catalog.All) any |= (int)f.Form == form;
                Assert.That(any, Is.True, Landform.FormWords[form]);
            }

            Assert.That(Enum.GetValues(typeof(LandformForm)).Length, Is.EqualTo(Landform.FormWords.Length), "a word for each shape");
        }

        [Test]
        public void AClimateTakesTheLandformsThatFitIt()
        {
            LandformCatalog catalog = Shipped(out _);
            LandformSet desert = LandformSet.For(catalog, ClimateCatalog.OfType("desert"));
            foreach (LandformForm form in new[] { LandformForm.Dunes, LandformForm.Mesas, LandformForm.Wadis, LandformForm.SaltFlats, LandformForm.Cones })
                Assert.That(desert.Of(form), Is.Not.Null, $"desert: {form}");
            foreach (LandformForm form in new[] { LandformForm.Karst, LandformForm.Meanders, LandformForm.Swamps, LandformForm.Weathering, LandformForm.Glacial })
                Assert.That(desert.Of(form), Is.Null, $"desert: no {form}");

            LandformSet tropical = LandformSet.For(catalog, ClimateCatalog.OfType("tropical"));
            foreach (LandformForm form in new[] { LandformForm.Meanders, LandformForm.Swamps, LandformForm.Weathering, LandformForm.Karst })
                Assert.That(tropical.Of(form), Is.Not.Null, $"tropical: {form}");
            foreach (LandformForm form in new[] { LandformForm.Dunes, LandformForm.Wadis, LandformForm.SaltFlats, LandformForm.Glacial })
                Assert.That(tropical.Of(form), Is.Null, $"tropical: no {form}");

            foreach (string type in new[] { "temperate", "continental", "subarctic" })
            {
                LandformSet set = LandformSet.For(catalog, ClimateCatalog.OfType(type));
                Assert.That(set.Of(LandformForm.Glacial), Is.Not.Null, $"{type}: its mountains may have been under ice");
                Assert.That(set.Of(LandformForm.Wadis), Is.Null, $"{type}: its rivers run");
            }

            Assert.That(Math.Abs(desert.WindZ), Is.GreaterThan(0.5f), "Riyadh's wind is from the north");
            Assert.That(desert.Rain, Is.EqualTo(99f).Within(0.1f));
        }

        [Test]
        public void TheHigherPriorityWinsAndALaterPackageReplacesTheSameId()
        {
            Landform Dunes(string id, int priority, float height, float rainMax = 250f)
            {
                var errors = new List<string>();
                Landform f = Landform.Parse(id, $"id = \"{id}\"\nname = \"Dunes\"\nform = \"dunes\"\npriority = {priority}\nrain = [0, {(int)rainMax}]\nshare = 0.5\nsize = 200\nheight = {(int)height}\n", errors);
                Assert.That(errors, Is.Empty);
                return f;
            }

            Climate dry = ClimateCatalog.OfType("desert");
            var catalog = new LandformCatalog();
            catalog.Add(Dunes("a", 0, 10f));
            catalog.Add(Dunes("b", 5, 30f));
            catalog.Add(Dunes("c", 9, 60f, 50f)); // too dry a land for this climate
            Assert.That(LandformSet.For(catalog, dry).Of(LandformForm.Dunes).Height, Is.EqualTo(30f), "the highest priority that fits");
            catalog.Add(Dunes("b", -5, 40f));
            Assert.That(catalog.Count, Is.EqualTo(3), "replaced, not added");
            Assert.That(LandformSet.For(catalog, dry).Of(LandformForm.Dunes).Height, Is.EqualTo(10f));
            Assert.That(LandformSet.For(new LandformCatalog(), dry), Is.Null, "no landforms, no set");
        }

        [Test]
        public void ABrokenFileIsRefusedWithItsReason()
        {
            const string Good = "id = \"x\"\nname = \"X\"\nform = \"karst\"\n";
            var errors = new List<string>();
            Assert.That(Landform.Parse("good", Good, errors), Is.Not.Null);
            Assert.That(errors, Is.Empty);
            foreach (string bad in new[]
                     {
                         "name = \"X\"\nform = \"karst\"\n", "id = \"x\"\nform = \"karst\"\n", "id = \"x\"\nname = \"X\"\nform = \"fjord\"\n",
                         Good + "colour = 3\n", Good + "rain = [500, 100]\n", Good + "share = 2\n", Good + "units = [\"cheese\"]\n", Good + "height = 9000\n", Good + "priority = 1.5\n",
                     })
            {
                errors.Clear();
                Assert.That(Landform.Parse("bad", bad, errors), Is.Null, bad);
                Assert.That(errors.Count, Is.EqualTo(1), bad);
                Assert.That(errors[0], Does.StartWith("bad: "));
            }

            Assert.That(Landform.UnitOf("marl-basin"), Is.EqualTo(GeologyUnit.MarlBasin));
            Assert.That(Landform.UnitOf("unknown"), Is.EqualTo(GeologyUnit.Unknown));
        }

        [Test]
        public void ASetFromAFileIsBroughtWithinItsRanges()
        {
            var read = new LandformSet
            {
                Forms = new[]
                {
                    new Landform { Id = "a", Form = LandformForm.Dunes, Share = 7f, Size = float.NaN, Height = 14.03f },
                    new Landform { Id = "b", Form = (LandformForm)99 }, null, new Landform { Id = "c", Form = LandformForm.Dunes, Share = 0.1f },
                },
                Annual = float.NaN, Rain = 1e9f, WindX = 3f,
            };
            LandformSet clean = LandformSet.Clean(read);
            Assert.That(clean.Forms.Length, Is.EqualTo(1), "one of a shape, and only known shapes");
            Assert.That((clean.Forms[0].Share, clean.Forms[0].Size), Is.EqualTo((1f, 0f)));
            Assert.That(clean.Rain, Is.EqualTo(20000f));
            Assert.That(clean.WindX, Is.EqualTo(1f));
            Assert.That(float.IsNaN(clean.Annual), Is.False);
            Assert.That(LandformSet.Clean(clean).Forms[0].Height, Is.EqualTo(clean.Forms[0].Height), "cleaning twice changes nothing more");
            Assert.That(LandformSet.Clean(new LandformSet()), Is.Null);
            Assert.That(LandformSet.Clean(null), Is.Null);
        }

        [Test]
        public void ANewMapTakesNoneWhenSwitchedOff()
        {
            LandformCatalog catalog = Shipped(out _);
            ProceduralSettings s = ProceduralSettings.Fresh(3);
            Assert.That(s.Landforms, Is.EqualTo(LandformsChoice.On), "on for a new map");
            Assert.That(ProceduralSettings.Default(3).Landforms, Is.EqualTo(LandformsChoice.Off), "a map made before has none");
            Assert.That(LandformSet.ForNewMap(s, "desert", catalog).Of(LandformForm.Dunes), Is.Not.Null);
            s.Landforms = LandformsChoice.Off;
            Assert.That(LandformSet.ForNewMap(s, "desert", catalog), Is.Null);
        }

        // ---- The shapes ----

        [Test]
        public void TheSameMapGetsTheSameBytes()
        {
            LandformCatalog catalog = Shipped(out _);
            foreach (string type in new[] { "desert", "tropical", "subarctic" })
            {
                LandformSet set = LandformSet.For(catalog, ClimateCatalog.OfType(type));
                LandformField a = Make(set, Hills, GeologyUnit.Limestone, 5, out TerrainDrainage da, out _), b = Make(set, Hills, GeologyUnit.Limestone, 5, out TerrainDrainage db, out _);
                Assert.That(db.Ground, Is.EqualTo(da.Ground), type);
                Assert.That(db.LakeOf, Is.EqualTo(da.LakeOf), type);
                Assert.That(db.SinkOf, Is.EqualTo(da.SinkOf), type);
                for (int c = 0; c < N * N; c += 37) Assert.That(After(b, db, c), Is.EqualTo(After(a, da, c)), type);
            }
        }

        [Test]
        public void DunesStandOnDryPlainsAndNotInTheMiddle()
        {
            LandformSet set = SetOf(Desert, new Landform { Id = "d", Form = LandformForm.Dunes, Share = 1f, Size = 220f, Height = 14f });
            LandformField f = Make(set, Plain, GeologyUnit.MarlBasin, 3, out TerrainDrainage d, out _);
            float high = 0f;
            int sand = 0, n = 0;
            for (float z = 100f; z < Side; z += 90f)
            for (float x = 100f; x < Side; x += 90f)
            {
                float rise = f.After(x, z, 50f) - 50f;
                Assert.That(rise, Is.InRange(0f, 14.01f));
                high = Math.Max(high, rise);
                n++;
                if (f.CoverAt(x, z, 50f, 0f, 5000f, LandCoverKind.Heath) != LandCoverKind.Sand) continue;
                sand++;
                Assert.That(f.UnitAt(x, z, 50f, GeologyUnit.MarlBasin), Is.EqualTo(GeologyUnit.DuneSand), "sand below as well as on top");
            }

            Assert.That(high, Is.GreaterThan(7f));
            Assert.That(sand, Is.GreaterThan(n / 4));
            Assert.That(f.After(0.5f * Side, 0.5f * Side, 50f), Is.EqualTo(50f), "none where the town starts");
            Assert.That(f.DunesAt(0.5f * Side, 0.5f * Side), Is.EqualTo(0f));

            set.Forms[0].Units = new[] { (int)GeologyUnit.Sandstone };
            LandformField hard = Make(set, Plain, GeologyUnit.Granite, 3, out _, out _);
            Assert.That(hard.After(1000f, 1000f, 50f), Is.EqualTo(50f), "not on rock the file does not name");
        }

        [Test]
        public void MesasRiseToAFlatTop()
        {
            LandformSet set = SetOf(Desert, new Landform { Id = "m", Form = LandformForm.Mesas, Share = 0.3f, Size = 1500f, Height = 90f });
            LandformField f = Make(set, (x, z) => 50f, GeologyUnit.Sandstone, 4, out _, out _);
            int tops = 0, low = 0, n = 0;
            for (float z = 50f; z < Side; z += 70f)
            for (float x = 50f; x < Side; x += 70f)
            {
                float h = f.Before(x, z, 50f);
                Assert.That(h, Is.InRange(50f, 140.01f));
                n++;
                if (h > 139.5f) tops++;
                if (h < 50.5f) low++;
            }

            Assert.That(tops, Is.InRange(n / 20, n / 2), "flat tops at one height");
            Assert.That(low, Is.GreaterThan(n / 4), "with the plain between them");
            Assert.That(f.Before(0.5f * Side, 0.5f * Side, 50f), Is.EqualTo(50f), "the middle is kept");
            Assert.That(f.Before(1000f, 1000f, -5f), Is.EqualTo(-5f), "the sea floor is kept");
        }

        [Test]
        public void DunesPansAndFreshLavaOfANewMapBearNoTrees()
        {
            // Issue #1651: the simulation's trees see the cover that is drawn, on maps made from now on.
            var dunes = new Landform { Id = "d", Form = LandformForm.Dunes, Share = 1f, Size = 220f, Height = 14f };
            var salt = new Landform { Id = "s", Form = LandformForm.SaltFlats, Share = 1f, Size = 900f, Height = 9f };
            var lava = new Landform { Id = "l", Form = LandformForm.LavaPlains, Share = 1f, Size = 2600f, Height = 4f };
            foreach ((Landform form, GeologyUnit unit, LandCoverKind kind) in new[]
            {
                (dunes, GeologyUnit.MarlBasin, LandCoverKind.Sand), (salt, GeologyUnit.MarlBasin, LandCoverKind.Salt), (lava, GeologyUnit.Volcanic, LandCoverKind.Rock),
            })
            {
                LandformSet old = SetOf(Desert, form), made = SetOf(Desert, form);
                made.TreelessGround = true;
                LandformField before = Make(old, Plain, unit, 8, out TerrainDrainage d, out _), now = Make(made, Plain, unit, 8, out _, out _);
                Assert.That(now.HasBareGround, Is.True, form.Id);

                int bare = 0, wooded = 0;
                for (int c = 0; c < N * N; c += 3)
                {
                    float x = c % N * Cell, z = c / N * Cell, h = After(now, d, c);
                    bool drawnBare = now.CoverAt(x, z, h, 0f, 5000f, LandCoverKind.Woods) == kind;
                    byte cell = now.BareCell(x, z, h);
                    now.CoverAt(x, z, h, 0f, 5000f, LandCoverKind.Woods, out byte found);
                    Assert.That(found, Is.EqualTo(cell), "found with the cover or on its own");
                    now.CoverAt(x, z, h, 0f, 5000f, LandCoverKind.Water, out byte wet);
                    Assert.That(wet, Is.EqualTo(0));
                    Assert.That(LandCover.TreePlan(6, cell), Is.EqualTo(drawnBare ? 0 : 6), $"{form.Id} at {x}, {z}");
                    Assert.That(LandCover.TreePlan(7, cell), Is.EqualTo(drawnBare ? 0 : 7), "in a reserve too");
                    Assert.That(LandCover.TreePlan(1, cell), Is.EqualTo(1), "what the plan gives the land to stays");
                    Assert.That(before.BareCell(x, z, h), Is.EqualTo(0), "a map made before keeps its woods");
                    Assert.That(before.CoverAt(x, z, h, 0f, 5000f, LandCoverKind.Woods), Is.EqualTo(now.CoverAt(x, z, h, 0f, 5000f, LandCoverKind.Woods)), "and its look");
                    if (drawnBare) bare++;
                    else wooded++;
                }

                Assert.That(bare, Is.GreaterThan(20), form.Id);
                Assert.That(wooded, Is.GreaterThan(20), form.Id);
            }

            LandformField none = Make(SetOf(Mild, new Landform { Id = "k", Form = LandformForm.Karst, Share = 1f, Size = 420f, Height = 16f }), Plain, GeologyUnit.Limestone, 8, out _, out _);
            Assert.That(none.HasBareGround, Is.False, "hollows of limestone are no salt pans");
        }

        [Test]
        public void OnlyMapsMadeFromNowOnHaveBareGroundWithoutTrees()
        {
            LandformSet made = LandformSet.For(Shipped(out _), ClimateCatalog.OfType("desert"));
            Assert.That(made.TreelessGround, Is.True);
            Assert.That(LandformSet.Clean(made).TreelessGround, Is.True, "kept when the map is opened again");
            made.TreelessGround = false; // as map.json gives it back when it does not say
            Assert.That(LandformSet.Clean(made).TreelessGround, Is.False, "a map made before stays as it was");
        }

        [Test]
        public void HollowsOfDryLandAreFlatPansOfSaltWithNoLake()
        {
            LandformSet set = SetOf(Desert, new Landform { Id = "s", Form = LandformForm.SaltFlats, Share = 1f, Size = 900f, Height = 9f });
            LandformField f = Make(set, Plain, GeologyUnit.MarlBasin, 8, out TerrainDrainage d, out _);
            Assert.That(d.SinkFloors.Count, Is.GreaterThan(0));
            int pans = 0;
            for (int c = 0; c < N * N; c++)
            {
                if (d.SinkOf[c] < 0) continue;
                Assert.That(d.LakeOf[c], Is.EqualTo(-1), "no lake in it");
                float x = c % N * Cell, z = c / N * Cell, h = After(f, d, c);
                Assert.That(h, Is.GreaterThanOrEqualTo(f.PanLevelAt(x, z)), "level, not a hole");
                if (!f.IsPan(x, z, h)) continue;
                pans++;
                Assert.That(f.UnitAt(x, z, h, GeologyUnit.MarlBasin), Is.EqualTo(GeologyUnit.SaltFlat));
                Assert.That(f.CoverAt(x, z, h, 0f, 5000f, LandCoverKind.Open), Is.EqualTo(LandCoverKind.Salt));
            }

            Assert.That(f.Pans().Count, Is.EqualTo(d.SinkFloors.Count));
            Assert.That(pans, Is.GreaterThan(20), "a pan covers a good part of its hollow");
            foreach (DrainageRiver r in d.Rivers)
            {
                if (r.End == DrainageEnd.Sink) Assert.That(r.Into, Is.InRange(0, d.SinkFloors.Count - 1));
            }
        }

        [Test]
        public void LimestoneHollowsDrainUndergroundAndRiseAgain()
        {
            var karst = new Landform { Id = "k", Form = LandformForm.Karst, Share = 1f, Size = 420f, Height = 16f, Units = new[] { (int)GeologyUnit.Limestone } };
            LandformField f = Make(SetOf(Mild, karst), Plain, GeologyUnit.Limestone, 6, out TerrainDrainage d, out _);
            Assert.That(d.SinkFloors.Count, Is.GreaterThan(2), "hollows with no way out");
            foreach (int spring in d.Springs)
            {
                Assert.That(d.SinkOf[spring], Is.EqualTo(-1), "it rises outside the hollows");
                Assert.That(d.Receiver[spring], Is.GreaterThanOrEqualTo(0));
            }

            // Dolines: small, shallow, in many places, and nothing raised.
            int holes = 0;
            for (float z = 30f; z < Side; z += 45f)
            for (float x = 30f; x < Side; x += 45f)
            {
                float drop = 50f - f.After(x, z, 50f);
                Assert.That(drop, Is.InRange(0f, 12f));
                if (drop > 1f) holes++;
            }

            Assert.That(holes, Is.GreaterThan(100));
            Assert.That(f.CutAt(N * 20 + 20), Is.GreaterThan(1.5f), "its rivers cut deeper");

            Make(SetOf(Mild, karst), Plain, GeologyUnit.Granite, 6, out TerrainDrainage hard, out _);
            Assert.That(hard.SinkFloors, Is.Empty, "none in granite");
        }

        [Test]
        public void VolcanoesStandAwayFromTheMiddleWithACrater()
        {
            LandformSet set = SetOf(Mild, new Landform { Id = "v", Form = LandformForm.Cones, Share = 1f, Size = 2200f, Height = 520f, Units = new[] { (int)GeologyUnit.Volcanic } });
            int cones = 0;
            for (uint seed = 1; seed <= 4; seed++)
            {
                LandformField f = Make(set, (x, z) => 60f, GeologyUnit.Volcanic, seed, out TerrainDrainage d, out _);
                foreach (LandformCone cone in f.Cones)
                {
                    cones++;
                    float dx = cone.X - 0.5f * Side, dz = cone.Z - 0.5f * Side;
                    Assert.That(Math.Sqrt(dx * dx + dz * dz), Is.GreaterThan(cone.Radius), "not over the town");
                    float middle = f.Before(cone.X, cone.Z, 60f), rim = 0f;
                    for (int k = 0; k < 16; k++)
                    {
                        double a = k * Math.PI / 8.0;
                        rim = Math.Max(rim, f.Before(cone.X + cone.Crater * (float)Math.Cos(a), cone.Z + cone.Crater * (float)Math.Sin(a), 60f));
                    }

                    Assert.That(rim, Is.GreaterThan(middle + 2f), "a crater in its top");
                    Assert.That(middle, Is.GreaterThan(60f), "over the land around");
                    Assert.That(f.UnitAt(cone.X, cone.Z, middle, GeologyUnit.Granite), Is.EqualTo(GeologyUnit.Volcanic));
                    Assert.That(f.LavaAt(cone.X, cone.Z), Is.EqualTo(1f));
                    Assert.That(VolcanoVents.OnACone(f.Cones, cone.X + 0.5f * cone.Radius, cone.Z), Is.True);
                }

                Assert.That(VolcanoVents.OnACone(f.Cones, 0.5f * Side, 0.5f * Side), Is.False);
            }

            Assert.That(cones, Is.GreaterThan(2));
            Assert.That(Make(set, (x, z) => 60f, GeologyUnit.Granite, 1, out _, out _).Cones, Is.Empty, "only where the rock is volcanic");
            Assert.That(VolcanoVents.OnACone(null, 0f, 0f), Is.False);
        }

        [Test]
        public void IceCutsTheValleysOfColdMountainsOnly()
        {
            var glacial = new Landform { Id = "g", Form = LandformForm.Glacial, Share = 0.5f, Size = 700f, Height = 130f, Cooling = 6f };
            var cold = new CoverClimate(0f, 14f, 700f, 0f);
            LandformField f = Make(SetOf(cold, glacial), Hills, GeologyUnit.Granite, 7, out TerrainDrainage d, out float[] raw);
            TerrainDrainage plain = TerrainDrainage.Build(N, N, Cell, 0f, raw, DrainageOptions.For(0.5f));
            Assert.That(f.IceLine, Is.LessThan(0f), "ice down to the sea");
            float deepest = 0f, highest = 0f;
            for (int c = 0; c < N * N; c++)
            {
                deepest = Math.Max(deepest, plain.Ground[c] - d.Ground[c]);
                highest = Math.Max(highest, d.Ground[c] - plain.Ground[c]);
                if (plain.Ground[c] > 0f) Assert.That(d.Ground[c], Is.GreaterThan(0f), "land stays land");
            }

            Assert.That(deepest, Is.GreaterThan(20f), "valleys cut down");
            Assert.That(highest, Is.LessThan(26f), "moraines, not mountains");
            Assert.That(d.LakeLevels.Count, Is.GreaterThan(plain.LakeLevels.Count), "lakes in the cirques and behind the sills");

            Make(SetOf(cold, glacial), (x, z) => 60f + 20f * (float)GeoNoise.Fractal(9u, x / 3000.0, z / 3000.0), GeologyUnit.Granite, 7, out TerrainDrainage flat, out float[] flatRaw);
            TerrainDrainage flatPlain = TerrainDrainage.Build(N, N, Cell, 0f, flatRaw, DrainageOptions.For(0.5f));
            Assert.That(flat.Ground, Is.EqualTo(flatPlain.Ground), "ice over a plain cuts no trench in it");

            LandformField mild = Make(SetOf(new CoverClimate(15f, 21f, 1100f, 0f), glacial), Hills, GeologyUnit.Granite, 7, out TerrainDrainage low, out _);
            Assert.That(mild.IceLine, Is.EqualTo(10f / 0.0065f).Within(1f), "in a mild land only above 1,500 m");
            Assert.That(low.Ground, Is.EqualTo(plain.Ground), "these hills never had ice");
        }

        [Test]
        public void TheShippedIceReachesOnlyTheHighMountainsOfATemperateMap()
        {
            // The highest mountains the New game page offers are 2,000 m: the ice line lies under them, 6 °C colder than now.
            LandformSet set = LandformSet.For(Shipped(out _), ClimateCatalog.OfType("temperate"));
            var field = new LandformField(set, 1, 0f, 0f, 0f, 640f, 640f, 11, 11, 64f, new float[121], (x, z) => GeologyUnit.Granite);
            Assert.That(field.IceLine, Is.EqualTo(1640f).Within(20f));
        }

        [Test]
        public void AKarstHollowNeverHoldsARoundPond()
        {
            // Limestone in a strip: a hollow on its border would not drain, so there is none.
            var karst = new Landform { Id = "k", Form = LandformForm.Karst, Share = 1f, Size = 420f, Height = 16f, Units = new[] { (int)GeologyUnit.Limestone } };
            var raw = new float[N * N];
            for (int j = 0; j < N; j++)
            for (int i = 0; i < N; i++) raw[j * N + i] = 80f - 0.064f * i;
            var plain = (float[])raw.Clone();
            var field = new LandformField(SetOf(Mild, karst), 6, 0f, 0f, 0f, Side, Side, N, N, Cell, raw, (x, z) => x < 0.4f * Side ? GeologyUnit.Limestone : GeologyUnit.Granite);
            TerrainDrainage d = TerrainDrainage.Build(N, N, Cell, 0f, raw, DrainageOptions.For(0.5f), new DrainageInputs { Shaper = field });
            Assert.That(d.SinkFloors.Count, Is.GreaterThan(0));
            Assert.That(d.LakeLevels.Count, Is.EqualTo(TerrainDrainage.Build(N, N, Cell, 0f, plain, DrainageOptions.For(0.5f)).LakeLevels.Count));
        }

        [Test]
        public void HotWetLandHasRedEarthAndSwampsByTheWater()
        {
            LandformSet set = SetOf(Wet,
                new Landform { Id = "r", Form = LandformForm.Weathering, Share = 0.7f, Size = 3000f, Units = new[] { (int)GeologyUnit.Granite } },
                new Landform { Id = "w", Form = LandformForm.Swamps, Share = 0.6f, Size = 600f, Height = 9f });
            LandformField f = Make(set, Plain, GeologyUnit.Granite, 2, out _, out _);
            int red = 0, swamp = 0, n = 0;
            for (float z = 100f; z < Side; z += 150f)
            for (float x = 100f; x < Side; x += 150f)
            {
                n++;
                if (f.UnitAt(x, z, 40f, GeologyUnit.Granite) == GeologyUnit.Laterite) red++;
                Assert.That(f.UnitAt(x, z, 40f, GeologyUnit.Alluvium), Is.EqualTo(GeologyUnit.Alluvium), "river silts stay");
                if (f.CoverAt(x, z, 4f, 0.01f, 80f, LandCoverKind.Woods) == LandCoverKind.Wetland) swamp++;
                Assert.That(f.CoverAt(x, z, 60f, 0.01f, 80f, LandCoverKind.Woods), Is.EqualTo(LandCoverKind.Woods), "not up the hill");
                Assert.That(f.CoverAt(x, z, 4f, 0.01f, 80f, LandCoverKind.Water), Is.EqualTo(LandCoverKind.Water));
            }

            Assert.That(red, Is.InRange(n / 3, n));
            Assert.That(swamp, Is.InRange(n / 5, 4 * n / 5));
            Assert.That(f.DriesRivers, Is.False);
            Assert.That(new LandformField(SetOf(Desert, new Landform { Id = "w", Form = LandformForm.Wadis }), 1, 0f, 0f, 0f, 640f, 640f, 11, 11, 64f, new float[121], (x, z) => GeologyUnit.Granite).DriesRivers, Is.True);
        }

        [Test]
        public void LavaPlainsLevelTheGround()
        {
            LandformSet set = SetOf(Mild, new Landform { Id = "l", Form = LandformForm.LavaPlains, Share = 1f, Size = 2600f, Height = 4f });
            LandformField f = Make(set, Hills, GeologyUnit.Volcanic, 2, out _, out float[] raw);
            double was = 0, now = 0;
            int n = 0;
            for (int j = 2; j < 40; j++)
            for (int i = 2; i < N - 2; i++)
            {
                float x = i * Cell, z = j * Cell;
                was += Math.Abs(raw[j * N + i + 1] - raw[j * N + i]);
                now += Math.Abs(f.Before(x + Cell, z, raw[j * N + i + 1]) - f.Before(x, z, raw[j * N + i]));
                n++;
            }

            Assert.That(now / n, Is.LessThan(was / n), $"gentler slopes ({was / n:0.0} m a cell before, {now / n:0.0} after)");
            Assert.That(f.LavaAt(1500f, 1500f), Is.GreaterThan(0.5f));
        }
    }
}
