using System;
using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Blueprints;
using OpenSquare.Core.Modding;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The ground of a blueprint (#1656; docs/design/BLUEPRINTS.md section 7.2): the section in its file, and the
    /// height each kind of patch gives a point of the map. Pure: runs in .NET too.
    /// </summary>
    public class BlueprintGroundTests
    {
        const string Pad = @"{""id"": ""pad"", ""mode"": ""level"", ""outline"": [[-50, -40], [50, -40], [50, 40], [-50, 40]], ""blend_m"": 10}";

        static string File(string ground, string requires = "\"landmark\", \"units\", \"ground\"") => @"{
  ""format"": 3, ""requires"": [" + requires + @"], ""name"": ""Hall"",
  ""landmark"": {""real_name"": ""Hall"", ""location"": {""latitude"": 40.0, ""longitude"": -8.0}},
  ""units"": [{""id"": ""hall"", ""asset"": ""test.halls/hall"", ""x"": 0, ""z"": 0, ""yaw"": 30}],
  ""ground"": [" + ground + "]\n}";

        static Blueprint Read(string text, List<string> problems, bool fromPackage = true) => Blueprint.Parse(text, problems, fromPackage);

        static Blueprint Read(string text)
        {
            var problems = new List<string>();
            Blueprint b = Read(text, problems);
            Assert.That(problems, Is.Empty);
            return b;
        }

        static string Base64(params float[] heights) => Convert.ToBase64String(GroundPatch.Encode(heights));

        static string Grid(string more, params float[] heights) =>
            @"{""mode"": ""shape"", ""datum"": ""sea"", ""x"": -2, ""z"": -2, ""spacing_m"": 4, ""columns"": 2, ""rows"": 2, ""blend_m"": 0, ""heights"": """ + Base64(heights) + "\"" + more + "}";

        // ---------- The file ----------

        [Test]
        public void EveryKindOfPatchComesBackFromItsFile()
        {
            Blueprint b = Read(File(Pad + ", " + Grid(", \"absolute\": true, \"reclaim\": true", 1f, 2f, 3f, float.NaN) +
                @", {""id"": ""terraces"", ""mode"": ""offset"", ""file"": ""hall.terraces.ground.bin"", ""x"": 1.5, ""z"": 2, ""yaw"": 15, ""spacing_m"": 0.5, ""columns"": 300, ""rows"": 200}"));
            Assert.That(b.Ground, Has.Count.EqualTo(3));
            Assert.That(b.Requires(), Is.EqualTo(new[] { "landmark", "units", "ground" }));

            GroundPatch pad = b.Ground[0], shape = b.Ground[1], offset = b.Ground[2];
            Assert.That(pad.Mode, Is.EqualTo(GroundMode.Level));
            Assert.That(pad.Id, Is.EqualTo("pad"));
            Assert.That(pad.Outline, Is.EqualTo(new double[] { -50, -40, 50, -40, 50, 40, -50, 40 }));
            Assert.That(pad.Blend, Is.EqualTo(10));
            Assert.That(shape.Heights, Is.EqualTo(new[] { 1f, 2f, 3f, float.NaN }));
            Assert.That(shape.Absolute && shape.Reclaim, Is.True);
            Assert.That(shape.Outline, Is.EqualTo(new double[] { -2, -2, 2, -2, 2, 2, -2, 2 }), "without an outline the whole grid");
            Assert.That(offset.File, Is.EqualTo("hall.terraces.ground.bin"));
            Assert.That(offset.Heights, Is.Null, "read by the catalogue");
            Assert.That(offset.Blend, Is.EqualTo(Blueprint.DefaultBlend));

            string json = b.ToJson();
            Assert.That(b.Format, Is.EqualTo(3));
            StringAssert.Contains("\"requires\": [\"landmark\", \"units\", \"ground\"]", json);
            Assert.That(Read(json).ToJson(), Is.EqualTo(json), "a second round trip changes nothing");
        }

        [Test]
        public void AHillAtOneHeightNeedsNoGrid()
        {
            const string Hill = @"{""id"": ""hill"", ""mode"": ""shape"", ""datum"": ""sea"", ""absolute"": true, ""height_m"": 704, ""outline"": [[-60, -50], [60, -50], [60, 50], [-60, 50]], ""blend_m"": 20}";
            Blueprint b = Read(File(Hill));
            Assert.That(b.Ground[0].Flat, Is.EqualTo(704));
            Assert.That(b.TiedToItsPlace, Is.True);
            string json = b.ToJson();
            StringAssert.Contains("\"height_m\": 704", json);
            Assert.That(Read(json).ToJson(), Is.EqualTo(json));

            var field = new GroundField(b.Ground[0], new GroundFrame(0, 0, 1, 0, 0, 1), (x, z) => 600);
            Assert.That(field.At(0, 0, 600), Is.EqualTo(704).Within(1e-6), "at its own height");
            Assert.That(field.At(39, 0, 600), Is.EqualTo(704).Within(1e-6), "as far as the band");
            Assert.That(field.At(50, 0, 600), Is.EqualTo(652).Within(1e-6), "half way down it");
            Assert.That(field.At(61, 0, 600), Is.EqualTo(600), "and the ground beyond");
        }

        [Test]
        public void ASmallPatchIsMadeOnlyOnceItIs()
        {
            Blueprint b = Read(File(Grid(", \"absolute\": true", 0f, 0f, 0f, 0f))); // 4 m across, with no band
            var field = new GroundField(b.Ground[0], new GroundFrame(0, 0, 1, 0, 0, 1), (x, z) => 20);
            Assert.That(field.IsMade((x, z) => 20), Is.False);
            Assert.That(field.IsMade((x, z) => 0.05), Is.True, "to the step a map keeps heights in");
        }

        [Test]
        public void ABlueprintNotOfferedSaysSo()
        {
            Blueprint b = Read(File(Pad));
            Assert.That(b.Offered, Is.True);
            b.Offered = false;
            Assert.That(Read(b.ToJson()).Offered, Is.False);
        }

        [TestCase(@"{""mode"": ""shape"", ""datum"": ""sea"", ""height_m"": 9, ""heights"": """", ""outline"": [[0, 0], [9, 0], [9, 9]]}", "one of a file, heights or height_m")]
        [TestCase(@"{""mode"": ""shape"", ""datum"": ""sea"", ""height_m"": 99999, ""outline"": [[0, 0], [9, 0], [9, 9]]}", "not a height within")]
        [TestCase(@"{""mode"": ""shape"", ""datum"": ""sea"", ""height_m"": 9}", "no outline")]
        [TestCase(@"{""mode"": ""level"", ""height_m"": 9, ""outline"": [[0, 0], [9, 0], [9, 9]]}", "has no height_m")]
        [TestCase(@"{""mode"": ""flat"", ""outline"": [[0, 0], [9, 0], [9, 9]]}", "not level, shape or offset")]
        [TestCase(@"{""mode"": ""level""}", "no outline")]
        [TestCase(@"{""mode"": ""level"", ""outline"": [[0, 0], [9, 0]]}", "3 to 512 corners")]
        [TestCase(@"{""mode"": ""level"", ""outline"": [[0, 0], [9, 0], [18, 0]]}", "holds no ground")]
        [TestCase(@"{""mode"": ""level"", ""outline"": [[0, 0], [9000, 0], [9, 9]]}", "wider than")]
        [TestCase(@"{""mode"": ""level"", ""outline"": [[0, 0], [9, 0], [9, 9]], ""blend_m"": -1}", "blend_m")]
        [TestCase(@"{""mode"": ""level"", ""outline"": [[0, 0], [9, 0], [9, 9]], ""blend_m"": 0}", "1 or more")]
        [TestCase(@"{""mode"": ""level"", ""outline"": [[0, 0], [9, 0], [9, 9]], ""datum"": ""sea""}", "has no datum")]
        [TestCase(@"{""mode"": ""level"", ""outline"": [[0, 0], [9, 0], [9, 9]], ""absolute"": true}", "has no absolute")]
        [TestCase(@"{""mode"": ""shape"", ""x"": 0, ""z"": 0, ""spacing_m"": 1, ""columns"": 2, ""rows"": 2, ""file"": ""a.ground.bin""}", "sea or origin")]
        [TestCase(@"{""mode"": ""offset"", ""x"": 0, ""z"": 0, ""spacing_m"": 3, ""columns"": 2, ""rows"": 2, ""file"": ""a.ground.bin""}", "spacing_m")]
        [TestCase(@"{""mode"": ""offset"", ""x"": 0, ""z"": 0, ""spacing_m"": 1, ""columns"": 4000, ""rows"": 4000, ""file"": ""a.ground.bin""}", "columns and rows")]
        [TestCase(@"{""mode"": ""offset"", ""x"": 0, ""z"": 0, ""spacing_m"": 1, ""columns"": 2, ""rows"": 2}", "either a file or heights")]
        [TestCase(@"{""mode"": ""offset"", ""x"": 0, ""z"": 0, ""spacing_m"": 1, ""columns"": 2, ""rows"": 2, ""file"": ""../a.ground.bin""}", "beside the blueprint")]
        [TestCase(@"{""mode"": ""offset"", ""x"": 0, ""z"": 0, ""spacing_m"": 1, ""columns"": 2, ""rows"": 2, ""heights"": ""AAAA""}", "3 bytes, not 16")]
        [TestCase(@"{""mode"": ""offset"", ""x"": 0, ""z"": 0, ""spacing_m"": 1, ""columns"": 2, ""rows"": 2, ""heights"": ""*""}", "base64")]
        [TestCase(@"{""mode"": ""offset"", ""x"": 0, ""z"": 0, ""spacing_m"": 1, ""columns"": 65, ""rows"": 65, ""heights"": ""AAAA""}", "in a file beside it")]
        public void APatchThatCannotBeReadIsLeftOutAndSaid(string patch, string why)
        {
            var problems = new List<string>();
            Blueprint b = Read(File(patch), problems);
            Assert.That(b, Is.Not.Null, "its units stay");
            Assert.That(b.Ground, Is.Empty);
            Assert.That(string.Join("; ", problems), Does.Contain("ground 1 is left out").And.Contain(why));
        }

        [Test]
        public void PastedTextHoldsNoGround()
        {
            var problems = new List<string>();
            Read(File(Pad), problems, fromPackage: false);
            Assert.That(string.Join("; ", problems), Does.Contain("ground is left out"));
        }

        [Test]
        public void TheHeightsBesideAFileAreReadAndAWrongFileIsSaid()
        {
            const string patch = @"{""mode"": ""offset"", ""x"": 0, ""z"": 0, ""spacing_m"": 1, ""columns"": 2, ""rows"": 1000, ""file"": ""FILE""}";
            var files = new Dictionary<string, string>
            {
                ["blueprints/good.json"] = File(patch.Replace("FILE", "good.ground.bin")),
                ["blueprints/good.ground.bin"] = new string('\0', 8000),
                ["blueprints/short.json"] = File(patch.Replace("FILE", "short.ground.bin")),
                ["blueprints/short.ground.bin"] = "abc",
                ["blueprints/missing.json"] = File(patch.Replace("FILE", "missing.ground.bin")),
            };
            using ModPackage package = ModPackage.FromMemory("id = \"test.halls\"\nname = \"Halls\"\nversion = \"1.0.0\"\nblueprints = [\"blueprints\"]\n", files);
            var errors = new List<string>();
            BlueprintCatalog catalog = BlueprintCatalog.Load(new[] { package }, errors);
            Assert.That(catalog.Find("test.halls/blueprints/good").Blueprint.Ground[0].Heights, Has.Length.EqualTo(2000).And.All.EqualTo(0f));
            Assert.That(catalog.Find("test.halls/blueprints/short").Blueprint.Ground, Is.Empty);
            Assert.That(catalog.Find("test.halls/blueprints/missing").Blueprint.Ground, Is.Empty);
            Assert.That(errors, Has.Count.EqualTo(2), string.Join("\n", errors));
            Assert.That(string.Join("\n", errors), Does.Contain("3 bytes, not 8000").And.Contain("not in the package"));
        }

        // ---------- On a map ----------

        static GroundPatch LevelPad => Read(File(Pad)).Ground[0];

        [Test]
        public void APadIsFlatAtTheHeightRoundItAndFadesOutInsideItsOutline()
        {
            // Ground at 100 m, rising 10 % eastwards, with a tower in the height data over the pad's middle.
            double Ground(double x, double z) => 100 + 0.1 * x + (Math.Abs(x) < 20 && Math.Abs(z) < 20 ? 60 : 0);
            var field = new GroundField(LevelPad, GroundFrame.At(0, 0, 0), Ground);
            Assert.That(field.Height, Is.EqualTo(100).Within(0.05), "half cut, half fill, and nothing of the tower");
            Assert.That(field.OutlineChange, Is.EqualTo(5).Within(0.1), "the outline alone: the tower inside is cut whatever its height");
            Assert.That(field.TooSteep, Is.False);
            Assert.That(field.At(0, 0, Ground(0, 0)), Is.EqualTo(field.Height));
            Assert.That(field.At(40, 30, Ground(40, 30)), Is.EqualTo(field.Height), "flat to the band");
            Assert.That(field.At(45, 0, Ground(45, 0)), Is.EqualTo((field.Height + 104.5) / 2).Within(1e-6), "halfway in the band");
            Assert.That(field.At(50, 0, 105), Is.EqualTo(105), "nothing on the outline");
            Assert.That(field.At(51, 0, 105.1), Is.EqualTo(105.1));
        }

        [Test]
        public void OneCliffDoesNotMoveAPad()
        {
            // A quarter of the outline hangs over a 300 m drop.
            var field = new GroundField(LevelPad, GroundFrame.At(0, 0, 0), (x, z) => x > 30 ? -200 : 100);
            Assert.That(field.Height, Is.EqualTo(100));
            Assert.That(field.TooSteep, Is.True, "but a quarter is too much for a flat pad");
            var corner = new GroundField(LevelPad, GroundFrame.At(0, 0, 0), (x, z) => x > 40 && z > 30 ? 180 : 100);
            Assert.That(corner.TooSteep, Is.False, "a neighbour's roof at one corner");
        }

        [Test]
        public void APadFadesToTheGroundThatMustStay()
        {
            var field = new GroundField(LevelPad, GroundFrame.At(0, 0, 0), (x, z) => 100);
            Assert.That(field.At(0, 0, 90, 0), Is.EqualTo(90));
            Assert.That(field.At(0, 0, 90, 5), Is.EqualTo(95), "half its band away");
            Assert.That(field.At(0, 0, 90, 10), Is.EqualTo(100));
        }

        [Test]
        public void AShapeWithoutADatumTakesTheBlueprints()
        {
            string shape = Grid(string.Empty, 1f, 1f, 1f, 1f).Replace("\"datum\": \"sea\", ", string.Empty);
            var problems = new List<string>();
            Assert.That(Read(File(shape), problems).Ground, Is.Empty, "the ground under each point means nothing here");
            Assert.That(string.Join("; ", problems), Does.Contain("sea or origin"));
            Blueprint b = Read(File(shape).Replace("\"name\": \"Hall\"", "\"name\": \"Hall\", \"datum\": \"origin\""));
            Assert.That(b.Ground[0].Datum, Is.EqualTo(BlueprintDatum.Origin));
        }

        [Test]
        public void ObstaclesTellHowFarTheyAre()
        {
            var standing = new PropObstacles();
            standing.AddRect(0f, 0f, 0f, 5f, 10f, PropBlock.Building);
            Assert.That(standing.Distance(2f, 3f, 50f), Is.Zero);
            Assert.That(standing.Distance(8f, 0f, 50f), Is.EqualTo(3f).Within(1e-4f));
            Assert.That(standing.Distance(8f, 14f, 50f), Is.EqualTo(5f).Within(1e-4f));
            Assert.That(standing.Distance(90f, 0f, 50f), Is.EqualTo(50f), "none nearer");
        }

        [Test]
        public void APadGoesByDryGroundAlone()
        {
            var half = new GroundField(LevelPad, GroundFrame.At(0, 0, 0), (x, z) => x > -10 ? double.NaN : 12.346);
            Assert.That(half.Valid, Is.True);
            Assert.That(half.Height, Is.EqualTo(12.35), "to the centimetre");
            var none = new GroundField(LevelPad, GroundFrame.At(0, 0, 0), (x, z) => double.NaN);
            Assert.That(none.Valid, Is.False);
            Assert.That(none.At(0, 0, 7), Is.EqualTo(7));
        }

        [Test]
        public void APadTurnsWithItsBlueprint()
        {
            // 100 by 80 m turned a quarter: 80 across, 100 along.
            var field = new GroundField(LevelPad, GroundFrame.At(1000, 2000, 90), (x, z) => 5);
            Assert.That(field.MaxX - field.MinX, Is.EqualTo(80).Within(1e-6));
            Assert.That(field.MaxZ - field.MinZ, Is.EqualTo(100).Within(1e-6));
            GroundFrame frame = GroundFrame.At(1000, 2000, 30);
            (double x, double z) = frame.ToMap(12, 34);
            (double lx, double lz) = frame.ToLocal(x, z);
            Assert.That(lx, Is.EqualTo(12).Within(1e-9));
            Assert.That(lz, Is.EqualTo(34).Within(1e-9));
            (double nx, double nz) = GroundFrame.At(0, 0, 90).ToMap(0, 1);
            Assert.That(nx, Is.EqualTo(1).Within(1e-9), "north turned clockwise points east, as a unit does");
            Assert.That(nz, Is.EqualTo(0).Within(1e-9));
        }

        [Test]
        public void AShapeMeetsTheGroundRoundItUnlessItIsAbsolute()
        {
            GroundPatch moved = Read(File(Grid(string.Empty, 10f, 10f, 14f, 14f))).Ground[0];
            var field = new GroundField(moved, GroundFrame.At(0, 0, 0), (x, z) => 50);
            Assert.That(field.Height, Is.EqualTo(38).Within(0.01), "the median of 40 in the south and 36 in the north");
            Assert.That(field.At(0, 0, 50), Is.EqualTo(50).Within(0.02));
            Assert.That(field.At(0, 1, 50), Is.EqualTo(51).Within(0.02), "a slope of 1 in 1");

            GroundPatch kept = Read(File(Grid(", \"absolute\": true", 10f, 10f, 14f, 14f))).Ground[0];
            Assert.That(new GroundField(kept, GroundFrame.At(0, 0, 0), (x, z) => 50).At(0, 0, 50), Is.EqualTo(12).Within(1e-4));

            GroundPatch hole = Read(File(Grid(", \"absolute\": true", 10f, 10f, 14f, float.NaN))).Ground[0];
            Assert.That(new GroundField(hole, GroundFrame.At(0, 0, 0), (x, z) => 50).At(0, 0, 50), Is.EqualTo(50), "beside a height that says nothing the ground stays");
        }

        [Test]
        public void AnOffsetIsAddedToTheGround()
        {
            string text = File(@"{""mode"": ""offset"", ""x"": -2, ""z"": -2, ""spacing_m"": 4, ""columns"": 2, ""rows"": 2, ""blend_m"": 0, ""heights"": """ + Base64(-3f, -3f, -3f, -3f) + "\"}");
            var field = new GroundField(Read(text).Ground[0], GroundFrame.At(0, 0, 0), (x, z) => 20 + x);
            Assert.That(field.At(1, 1, 21), Is.EqualTo(18).Within(1e-6));
        }

        [Test]
        public void OnARealMapThePadLiesWhereItsUnitsDo()
        {
            Blueprint b = Read(File(Pad));
            // A map centred 20 km away: its north is not the landmark's.
            const double lat = 40.1, lon = -8.2;
            GroundFrame frame = b.FrameOnMap(b.Ground[0], lat, lon).Value;
            foreach ((float x, float z) in new[] { (0f, 0f), (50f, -40f), (-50f, 40f) })
            {
                (double ux, double uz) = b.LocationOf(new Blueprint.Unit { X = x, Z = z }).ToMap(lat, lon);
                (double px, double pz) = frame.ToMap(x, z);
                Assert.That(px, Is.EqualTo(ux).Within(0.01));
                Assert.That(pz, Is.EqualTo(uz).Within(0.01));
            }

            b.Landmark.Latitude = null;
            Assert.That(b.FrameOnMap(b.Ground[0], lat, lon), Is.Null);
        }

        [Test]
        public void AUnitThatHangsOverItsPadIsSaid()
        {
            AssetCatalog Hall(double width)
            {
                string toml = FormattableString.Invariant($"id = \"hall\"\ntype = \"landmark\"\nmodel = \"model.glb\"\nwidth_m = {width:0.0}\ndepth_m = 30.0\nheight_m = 20.0\n");
                using ModPackage p = ModPackage.FromMemory("id = \"test.halls\"\nname = \"Halls\"\nversion = \"1.0.0\"\n",
                    new Dictionary<string, string> { ["assets/hall/asset.toml"] = toml, ["assets/hall/model.glb"] = "glb" });
                return AssetCatalog.Build(new[] { p }, new List<string>());
            }

            Blueprint b = Read(File(Pad));
            Assert.That(b.GroundProblems(Hall(50)), Is.Empty);
            Assert.That(b.GroundProblems(Hall(110)), Has.Count.EqualTo(1));
            Assert.That(b.GroundProblems(Hall(110))[0], Does.Contain("hall").And.Contain("pad"));
        }
    }
}
