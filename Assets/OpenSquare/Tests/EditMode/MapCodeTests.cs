using System;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using OpenSquare.Core.Terrain;

namespace OpenSquare.Tests
{
    /// <summary>An invented map as a text to share (issue #1822). Unity-free.</summary>
    public class MapCodeTests
    {
        static MapCode Made()
        {
            ProceduralSettings ground = ProceduralSettings.Fresh(77);
            ground.Layout = MapLayout.Sides;
            ground.North = SideKind.Sea;
            ground.SeaShare = 0.4f;
            return new MapCode { Width = 12_345f, Length = 9_000f, CellSize = 16f, Ground = ground, Climate = Core.Sky.ClimateCatalog.Types.Last().Id };
        }

        [Test]
        public void ACodeMakesTheSameMap()
        {
            MapCode made = Made(), read = MapCode.Read("  " + made + "\n");
            Assert.That(read, Is.Not.Null, made.ToString());
            Assert.That((read.Width, read.Length, read.CellSize, read.Climate), Is.EqualTo((made.Width, made.Length, made.CellSize, made.Climate)));
            Assert.That(read.Ground, Is.EqualTo(made.Ground));
            Assert.That(read.ToString(), Is.EqualTo(made.ToString()));
        }

        [Test]
        public void ACodeCarriesTheHazardsWhenTheyAreNotTheUsual()
        {
            MapCode made = Made();
            string usual = made.ToString();
            Assert.That(usual.Split(',').Length, Is.EqualTo(18), "as codes were before the choice (issue #1819)");
            Assert.That(MapCode.Read(usual).Hazards, Is.EqualTo("usual"));
            made.Hazards = "tornadoes";
            Assert.That(made.ToString(), Is.EqualTo(usual + ",tornadoes"));
            Assert.That(MapCode.Read(made.ToString()).Hazards, Is.EqualTo("tornadoes"));
            Assert.That(MapCode.Read(usual + ",dragons"), Is.Null);
            Assert.That(MapCode.Read(usual + ",tornadoes,"), Is.Null);
        }

        [Test]
        public void AGeneratorAndHazardsStandSideBySideInACode()
        {
            foreach (int shape in new[] { 1, 3, ProceduralSettings.CurrentShape })
            foreach (string hazards in new[] { null, "usual", "earthquakes" })
            {
                MapCode made = Made();
                made.Ground.Shape = shape;
                made.Hazards = hazards;
                MapCode read = MapCode.Read(made.ToString());
                Assert.That(read.Ground, Is.EqualTo(made.Ground));
                Assert.That(read.Hazards, Is.EqualTo(hazards ?? "usual"));

                // The same text after -osnewmap.
                string[] parts = made.ToString().Split(',');
                int generator = ProceduralSettings.CurrentShape;
                Assert.That(MapLayoutSpec.TryParseShape(parts, 3, ref generator, out string error), Is.True, error);
                Assert.That(MapLayoutSpec.TryParseHazards(parts, 3, out string kind, out error), Is.True, error);
                Assert.That(generator, Is.EqualTo(shape));
                Assert.That(kind ?? "usual", Is.EqualTo(hazards ?? "usual"));
            }

            // After -osnewmap the generator may be left empty before the hazards: then it is the newest.
            string[] open = (Made() + ",tornadoes").Split(',');
            open[open.Length - 2] = string.Empty;
            int newest = ProceduralSettings.CurrentShape;
            Assert.That(MapLayoutSpec.TryParseShape(open, 3, ref newest, out _), Is.True);
            Assert.That(newest, Is.EqualTo(ProceduralSettings.CurrentShape));
            Assert.That(MapLayoutSpec.TryParseHazards(open, 3, out string left, out _), Is.True);
            Assert.That(left, Is.EqualTo("tornadoes"));
            Assert.That(MapCode.Read(string.Join(",", open)), Is.Null, "a code always says its generator");
        }

        [Test]
        public void ACodeCarriesEveryFieldOfTheGround()
        {
            foreach (FieldInfo field in typeof(ProceduralSettings).GetFields(BindingFlags.Public | BindingFlags.Instance))
            {
                if (field.FieldType == typeof(MapLayout)) continue;
                MapCode made = Made();
                object ground = made.Ground;
                object was = field.GetValue(ground);
                object other = was switch
                {
                    uint seed => seed + 1u,
                    int shape => shape - 1,
                    float number => number + 1f / 16f,
                    _ => Enum.GetValues(field.FieldType).Cast<object>().First(v => !v.Equals(was)),
                };
                field.SetValue(ground, other);
                made.Ground = (ProceduralSettings)ground;
                Assert.That(field.GetValue(MapCode.Read(made.ToString()).Ground), Is.EqualTo(other), field.Name);
            }
        }

        [Test]
        public void TheTextWorksAfterOsnewmap()
        {
            // -osnewmap starts from the newest ground without woods, reserves or landforms.
            foreach (LandformsChoice landforms in new[] { LandformsChoice.Off, LandformsChoice.On })
            {
                MapCode made = Made();
                made.Ground.Landforms = landforms;
                string[] parts = made.ToString().Split(',');
                ProceduralSettings ground = ProceduralSettings.Fresh(77);
                ground.Woods = WoodsAmount.Bare;
                ground.Reserves = ReserveAmount.None;
                ground.Landforms = LandformsChoice.Off;
                float grid = 8f;
                Assert.That(MapLayoutSpec.TryParse(parts, 3, ref ground, out string error), Is.True, error);
                Assert.That(MapLayoutSpec.TryParseCell(parts, 3, ref grid, out error), Is.True, error);
                Assert.That(ground, Is.EqualTo(made.Ground));
                Assert.That(grid, Is.EqualTo(16f));
            }
        }

        [Test]
        public void TheGeneratorOfACodeIsKeptAfterOsnewmapAndAnUnknownOneRefused()
        {
            MapCode made = Made();
            made.Ground.Shape = 1; // an older game's map
            string[] parts = made.ToString().Split(',');
            int shape = ProceduralSettings.CurrentShape;
            Assert.That(MapLayoutSpec.TryParseShape(parts, 3, ref shape, out string error), Is.True, error);
            Assert.That(shape, Is.EqualTo(1));
            ProceduralSettings ground = ProceduralSettings.Fresh(77);
            ground.Shape = shape;
            Assert.That(MapLayoutSpec.TryParse(parts, 3, ref ground, out error), Is.True, error);
            Assert.That(ground, Is.EqualTo(made.Ground));

            foreach (string unknown in new[] { (ProceduralSettings.CurrentShape + 1).ToString(), "-1", "new" })
            {
                parts[parts.Length - 1] = unknown;
                Assert.That(MapLayoutSpec.TryParseShape(parts, 3, ref shape, out error), Is.False, unknown);
                Assert.That(error, Does.Contain(unknown));
                Assert.That(shape, Is.EqualTo(1), "as it was");
            }

            Assert.That(MapLayoutSpec.TryParseShape("8000,8000,7,any".Split(','), 3, ref shape, out error), Is.True, "left out");
            Assert.That(shape, Is.EqualTo(1));
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("hello there")]
        [TestCase("OSQ-0000000000000000")]
        [TestCase("8000,8000,7")]
        public void AnythingElseIsNoCode(string text) => Assert.That(MapCode.Read(text), Is.Null);

        [Test]
        public void AMapThisGameDoesNotMakeIsNoCode()
        {
            string text = Made().ToString();
            string With(int at, string part)
            {
                string[] parts = text.Split(',');
                parts[at] = part;
                return string.Join(",", parts);
            }

            Assert.That(MapCode.Read(With(2, "5")), Is.Not.Null);
            foreach ((int at, string part) in new[]
                     {
                         (0, "1"), (0, "900000"), (0, "NaN"), (1, "-8000"), (2, "-1"), (2, "x"), (4, "volcano"), (15, "moon"), (16, "7"), (17, "99"), (17, "-1"), (17, ""),
                     })
            {
                Assert.That(MapCode.Read(With(at, part)), Is.Null, part + " at " + at);
            }
        }

        [Test]
        public void ARememberedSizeIsBroughtWithinWhatAMapMayHave()
        {
            Assert.That(MapCode.CleanSide(12_000f, 8_000f), Is.EqualTo(12_000f));
            Assert.That(MapCode.CleanSide(0f, 8_000f), Is.EqualTo(8_000f));
            Assert.That(MapCode.CleanSide(float.NaN, 8_000f), Is.EqualTo(8_000f));
            Assert.That(MapCode.CleanSide(5f, 8_000f), Is.EqualTo(MapCode.MinSide));
            Assert.That(MapCode.CleanSide(1e9f, 8_000f), Is.EqualTo(MapCode.MaxSide));
        }
    }
}
