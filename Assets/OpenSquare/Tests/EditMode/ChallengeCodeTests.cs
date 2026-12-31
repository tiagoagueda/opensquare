using System;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Goals;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;

namespace OpenSquare.Tests
{
    /// <summary>The text that starts the same city elsewhere (issue #658). Unity-free.</summary>
    public class ChallengeCodeTests
    {
        static ChallengeCode Full()
        {
            ProceduralSettings ground = ProceduralSettings.Fresh(77);
            ground.Layout = MapLayout.Sides;
            ground.North = SideKind.Sea;
            ground.West = SideKind.Mountains;
            ground.Middle = MiddleKind.Lake;
            ground.SeaShare = 0.33f;
            ground.HillHeight = 123.456f;
            ground.FeatureSize = 2_512.5f;
            ground.Coast = CoastKind.Cliffs;
            ground.Rivers = RiverSize.Wide;
            return new ChallengeCode
            {
                GameVersion = "0.1.0", Packages = 0xDEADBEEF, Years = 25, HasMap = true, Width = 8_000f, Length = 12_000f, CellSize = 8f,
                Ground = ground, Climate = "oceanic",
                Setup = new GameSetup
                {
                    Mode = GameMode.Sandbox, RulesetId = "core.portugal/pt", Seed = 77, StartCalendarMs = GameCalendar.ToMilliseconds(1985, 1, 1),
                    Pace = CalendarPace.MonthPerHour, ConstructionSpeed = ConstructionSpeed.Brisk, StartMoneyPercent = 50, DemandPercent = 75, UpkeepPercent = 125,
                    TrafficSides = new TrafficSides { Road = TrafficSide.Left, Metro = TrafficSide.Left },
                    Disasters = DisasterSetting.On, DisasterFrequency = 2.5f, DisasterKinds = new[] { "flood=200" },
                    ClimateChange = true, Challenges = true, Career = true, ChosenRegions = new[] { "asia" },
                    Modifiers = new[] { "island", "peça/ação:x" }, Cheats = Cheats.UnlimitedMoney,
                },
            };
        }

        [Test]
        public void ACodeCarriesTheMapsHazards()
        {
            ChallengeCode made = Full();
            string usual = made.ToString();
            Assert.That(ChallengeCode.Read(usual, out _).Hazards, Is.Empty, "the usual ones, as in codes made before #1819");
            made.Hazards = "earthquakes";
            Assert.That(ChallengeCode.Read(made.ToString(), out string error)?.Hazards, Is.EqualTo("earthquakes"), error);
            made.Hazards = string.Empty;
            Assert.That(made.ToString(), Is.EqualTo(usual));
        }

        [Test]
        public void ACodeCarriesEveryChoiceThere()
        {
            ChallengeCode made = Full();
            string text = made.ToString();
            Assert.That(text, Does.StartWith(ChallengeCode.Prefix));
            Assert.That(text.Skip(4).All(c => c >= '0' && c <= '9' || c >= 'A' && c <= 'Z'), Is.True, text);
            Assert.That(text.Length, Is.LessThan(400), "short enough for a message");
            ChallengeCode read = ChallengeCode.Read(text, out string error);
            Assert.That(read, Is.Not.Null, error);
            Assert.That(error, Is.Null);
            Assert.That(read.ToString(), Is.EqualTo(text), "the same again");
            Assert.That((read.GameVersion, read.Packages, read.Years, read.HasMap), Is.EqualTo(("0.1.0", 0xDEADBEEFu, 25, true)));
            Assert.That((read.Width, read.Length, read.CellSize, read.Climate), Is.EqualTo((8_000f, 12_000f, 8f, "oceanic")));
            ProceduralSettings a = made.Ground, b = read.Ground;
            Assert.That((b.Seed, b.Shape, b.Layout, b.North, b.East, b.South, b.West, b.Middle), Is.EqualTo((a.Seed, a.Shape, a.Layout, a.North, a.East, a.South, a.West, a.Middle)));
            Assert.That((b.SeaShare, b.HillHeight, b.MountainHeight, b.FeatureSize, b.BaseElevation, b.Coast, b.Rivers, b.Woods, b.Reserves),
                Is.EqualTo((a.SeaShare, a.HillHeight, a.MountainHeight, a.FeatureSize, a.BaseElevation, a.Coast, a.Rivers, a.Woods, a.Reserves)));

            var setup = new GameSetup { Cheats = Cheats.UnlimitedMoney, ImportExistingCity = true };
            read.CopyTo(setup);
            GameSetup s = made.Setup;
            Assert.That((setup.Mode, setup.RulesetId, setup.Seed, setup.StartCalendarMs, setup.Pace, setup.ConstructionSpeed),
                Is.EqualTo((s.Mode, s.RulesetId, s.Seed, s.StartCalendarMs, s.Pace, s.ConstructionSpeed)));
            Assert.That((setup.StartMoneyPercent, setup.DemandPercent, setup.UpkeepPercent), Is.EqualTo((50, 75, 125)));
            Assert.That(setup.TrafficSides, Is.EqualTo(s.TrafficSides));
            Assert.That((setup.Disasters, setup.DisasterFrequency), Is.EqualTo((DisasterSetting.On, 2.5f)));
            Assert.That(setup.DisasterKinds, Is.EqualTo(s.DisasterKinds));
            Assert.That((setup.ClimateChange, setup.Challenges, setup.Career, setup.AllRegions), Is.EqualTo((true, true, true, false)));
            Assert.That(setup.ChosenRegions, Is.EqualTo(s.ChosenRegions));
            Assert.That(setup.Modifiers, Is.EqualTo(s.Modifiers));
            Assert.That(setup.ChallengeYears, Is.EqualTo(25));
            Assert.That(setup.Cheats, Is.EqualTo(Cheats.None), "never shared");
            Assert.That(setup.ImportExistingCity, Is.False);
        }

        [Test]
        public void AScenarioWithItsOwnMapNeedsOnlyItsId()
        {
            var made = new ChallengeCode { Setup = new GameSetup { Mode = GameMode.Scenario, ScenarioId = "core.scenarios/river-town" } };
            ChallengeCode read = ChallengeCode.Read(made.ToString(), out string error);
            Assert.That(read, Is.Not.Null, error);
            Assert.That(read.HasMap, Is.False);
            Assert.That((read.Setup.Mode, read.Setup.ScenarioId), Is.EqualTo((GameMode.Scenario, "core.scenarios/river-town")));

            var nothing = new ChallengeCode { Setup = new GameSetup { Mode = GameMode.Sandbox } };
            Assert.That(ChallengeCode.Read(nothing.ToString(), out _), Is.Null, "neither a map nor a scenario");
        }

        [Test]
        public void TypingItByHandIsForgiven()
        {
            string text = Full().ToString();
            string typed = "  " + string.Join("-", Enumerable.Range(0, (text.Length + 4) / 5).Select(k => text.Substring(k * 5, System.Math.Min(5, text.Length - k * 5)))).ToLowerInvariant().Replace('0', 'o').Replace('1', 'l') + "\r\n";
            Assert.That(ChallengeCode.Read(typed, out string error)?.ToString(), Is.EqualTo(text), error);
        }

        [Test]
        public void AWrongLetterAnywhereIsRefused()
        {
            string text = Full().ToString();
            for (int k = ChallengeCode.Prefix.Length; k < text.Length - 1; k++)
            {
                char other = text[k] == '7' ? '8' : '7';
                string bad = text.Substring(0, k) + other + text.Substring(k + 1);
                Assert.That(ChallengeCode.Read(bad, out string error), Is.Null, "letter " + k);
                Assert.That(error, Is.Not.Null);
            }

            Assert.That(ChallengeCode.Read(text.Substring(0, text.Length - 4), out _), Is.Null, "cut short");
        }

        // Every choice of the ground, by its field: one added later and left out of the code fails here (issue #1822).
        [Test]
        public void ACodeCarriesEveryFieldOfTheGround()
        {
            foreach (FieldInfo field in typeof(ProceduralSettings).GetFields(BindingFlags.Public | BindingFlags.Instance))
            {
                if (field.FieldType == typeof(MapLayout)) continue; // sides, as the others need it; "any" is tested below
                ChallengeCode made = Full();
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
                made.Setup.Seed = made.Ground.Seed;
                ChallengeCode read = ChallengeCode.Read(made.ToString(), out string error);
                Assert.That(read, Is.Not.Null, field.Name + ": " + error);
                Assert.That(field.GetValue(read.Ground), Is.EqualTo(other), field.Name);
            }
        }

        // The bytes of a code: base 32 after the prefix.
        static int FormatOf(ChallengeCode code)
        {
            string letters = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";
            string text = code.ToString().Substring(ChallengeCode.Prefix.Length).Replace("-", string.Empty);
            return (letters.IndexOf(text[0]) << 3) | (letters.IndexOf(text[1]) >> 2);
        }

        [Test]
        public void OnlyAMapOfTheNewGeneratorIsRefusedByAnOlderGame()
        {
            // 0.1.0-rc.1 reads format 1 and says of a higher one that a newer version made it; it never looks at the generator.
            ChallengeCode made = Full();
            Assert.That(made.Ground.Shape, Is.EqualTo(ProceduralSettings.CurrentShape));
            Assert.That(FormatOf(made), Is.EqualTo(2));
            made.Ground.Shape = 3;
            Assert.That(FormatOf(made), Is.EqualTo(1), "a released game's map is a code it reads");
            Assert.That(ChallengeCode.Read(made.ToString(), out string error)?.Ground.Shape, Is.EqualTo(3), error);
            Assert.That(FormatOf(new ChallengeCode { Setup = new GameSetup { Mode = GameMode.Scenario, ScenarioId = "core.scenarios/river-town" } }), Is.EqualTo(1));

            made.Ground.Shape = ProceduralSettings.CurrentShape + 1;
            Assert.That(ChallengeCode.Read(made.ToString(), out error), Is.Null, "a generator this game does not have");
            Assert.That(error, Does.Contain("newer version"));
        }

        [Test]
        public void ACodeOfTheFirstReleaseGivesItsGroundAndTheUsualHazards()
        {
            // Written by the code of 0.1.0-rc.1.
            const string text = "OSQ-055002HG5RRJWC1DE9HJWCFFQTPXW68GCDQQ4S9EE1QQ4X3NCXGPRBVGEH6G0000002FPDVE000007G0CG068034001000108000007T8M080ET600000G8341SPRV3D5HP62TV55GR2WCSK5GP2RB1C5GP76VVDCMP6CSBQ5HQPW2BMCNPQ0SBJC5T6AMR0BVFG";
            ChallengeCode read = ChallengeCode.Read(text, out string error);
            Assert.That(read, Is.Not.Null, error);
            Assert.That(read.Ground.Shape, Is.EqualTo(3), "its generator, not today's");
            Assert.That(read.Hazards, Is.Empty);
            Assert.That(Core.Disasters.PlaceHazards.OfType(read.Hazards), Is.Null, "the disasters' own figures, as then");
            Assert.That(read.ToString(), Is.EqualTo(text), "shared again it is still one that game reads");
        }

        [Test]
        public void WhatTheFirstReleaseWouldPlayDifferentlyHasAFormatItRefuses()
        {
            foreach (int shape in new[] { 1, 3, ProceduralSettings.CurrentShape })
            foreach (string hazards in new[] { string.Empty, "usual", "quiet", "earthquakes" })
            {
                bool usual = Core.Disasters.PlaceHazards.IsUsual(hazards);
                ChallengeCode made = Full();
                made.Ground.Shape = shape;
                made.Hazards = hazards;
                Assert.That(FormatOf(made), Is.EqualTo(shape <= 3 && usual ? 1 : 2), $"generator {shape}, hazards '{hazards}'");
                ChallengeCode read = ChallengeCode.Read(made.ToString(), out string error);
                Assert.That(read, Is.Not.Null, error);
                Assert.That(read.Ground, Is.EqualTo(made.Ground));
                Assert.That(read.Hazards, Is.EqualTo(usual ? string.Empty : hazards));
            }

            ChallengeCode unknown = Full();
            unknown.Hazards = "dragons";
            Assert.That(ChallengeCode.Read(unknown.ToString(), out string why), Is.Null, "never the usual ones in their place");
            Assert.That(why, Does.Contain("newer version"));
        }

        [Test]
        public void ACodeSharedBeforeTheLandformsMeansNone()
        {
            ProceduralSettings ground = ProceduralSettings.Default(4);
            Assert.That(MapLayoutSpec.TryParse("lsll,,,,,,,cliffs,,some,few".Split(','), 0, ref ground, out string error), Is.True, error);
            Assert.That(ground.Landforms, Is.EqualTo(LandformsChoice.Off));
            Assert.That(MapLayoutSpec.Format(ground), Is.EqualTo("lsll,,,,,,,cliffs,,some,few"), "and is written as it was");
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("hello there")]
        [TestCase("OSQ-")]
        [TestCase("OSQ-!!!!!!!!!!!!")]
        [TestCase("OSQ-0000000000000000")]
        public void AnythingElseIsNoCode(string text)
        {
            Assert.That(ChallengeCode.Read(text, out string error), Is.Null);
            Assert.That(error, Is.Not.Empty);
        }

        [Test]
        public void AFingerprintIsOfThePackagesNotTheirOrder()
        {
            Assert.That(ChallengeCode.Fingerprint(new[] { "a 1.0.0", "b 2.0.0" }), Is.EqualTo(ChallengeCode.Fingerprint(new[] { "b 2.0.0", "a 1.0.0" })));
            Assert.That(ChallengeCode.Fingerprint(new[] { "a 1.0.0" }), Is.Not.EqualTo(ChallengeCode.Fingerprint(new[] { "a 1.0.1" })));
        }

        [Test]
        public void AGroundWrittenAsTextReadsBack()
        {
            ProceduralSettings plain = ProceduralSettings.Default(4);
            Assert.That(MapLayoutSpec.Format(plain), Is.EqualTo("any"));
            ProceduralSettings back = ProceduralSettings.Default(4);
            Assert.That(MapLayoutSpec.TryParse(MapLayoutSpec.Format(Full().Ground).Split(','), 0, ref back, out string error), Is.True, error);
            Assert.That(back.HillHeight, Is.EqualTo(123.456f));
            Assert.That(back.West, Is.EqualTo(SideKind.Mountains));
        }
    }
}
