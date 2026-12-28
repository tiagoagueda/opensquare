using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Modding;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Rules;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Scripting;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The five short scenarios of #652, and River town: each loads with its ruleset, map,
    /// starting city and picture, and runs its first month without ending; the
    /// second flood comes; <c>trigger_disaster</c> is the rules' only; and a
    /// locked <c>tool.bridge</c> refuses a road over water.
    /// </summary>
    public class ShippedScenariosTests
    {
        static string PackagesFolder => Path.Combine(Application.streamingAssetsPath, "Packages");

        static SimClock Clock() => SimClock.Create(42, GameCalendar.ToMilliseconds(2026, 1, 1, 6));

        /// <summary>A clock whose last tick crossed midnight into the given day.</summary>
        static SimClock DayStart(int year, int month, int day)
        {
            SimClock c = SimClock.Create(42, GameCalendar.ToMilliseconds(year, month, day) - 500);
            c.Advance();
            return c;
        }

        [TearDown]
        public void TearDown()
        {
            RuleStats.Clear();
            RulesQueries.Reset();
            Rules.Clear();
            Scenarios.Clear();
            CommandQueue.Clear();
            MapSession.Close();
        }

        static Scenario Load(string id)
        {
            using ModPackage package = ModPackage.Open(Path.Combine(PackagesFolder, ScenarioTowns.PackageId));
            return Scenario.FromSource(package.Id, package.ReadText("scenarios/" + id + ".lua"), id + ".lua", Clock());
        }

        /// <summary>
        /// Towns with a plan whose files the scripted builder has not made yet: their scenarios must not name them.
        /// Take a town out of here in the commit that adds its files.
        /// </summary>
        static readonly string[] s_NotBuiltYet = { "river-town" };

        [Test]
        public void EveryNewScenarioLoadsWithItsRulesetMapCityAndPicture()
        {
            var errors = new List<string>();
            List<ModPackage> packages = ModPackage.OpenFolder(PackagesFolder, errors);
            Assert.That(errors, Is.Empty);
            try
            {
                ModResolution resolution = ModResolver.Resolve(packages, packages.Select(p => new ModRequest(p.Id)));
                Assert.That(resolution.Success, Is.True, string.Join("; ", resolution.Errors));
                List<Ruleset> rulesets = Ruleset.LoadAll(resolution.LoadOrder, Clock());
                List<Scenario> scenarios = Scenario.LoadAll(resolution.LoadOrder, Clock(), errors);
                try
                {
                    Assert.That(errors, Is.Empty, "every shipped scenario loads, its map and city found");
                    ModPackage own = packages.Single(p => p.Id == ScenarioTowns.PackageId);
                    foreach (ScenarioTownPlan plan in ScenarioTowns.All)
                    {
                        Scenario s = scenarios.SingleOrDefault(x => x.FullId == ScenarioTowns.PackageId + "/" + plan.Id);
                        Assert.That(s, Is.Not.Null, plan.Id);
                        Assert.That(s.RulesetId, Is.EqualTo(plan.RulesetId), plan.Id + " is built under its own ruleset");
                        Assert.That(rulesets.Select(r => r.FullId), Has.Member(s.RulesetId), plan.Id);
                        long built = GameCalendar.ToMilliseconds(plan.SaveYear, plan.SaveMonth, 1, GameCalendar.NewGameStartHour);
                        Assert.That(s.StartCalendarMs, Is.EqualTo(built), plan.Id + " begins on the day its town is saved on");
                        if (s_NotBuiltYet.Contains(plan.Id))
                        {
                            Assert.That((s.MapPath, s.CityPath, s.PicturePath), Is.EqualTo(((string)null, (string)null, (string)null)), plan.Id + " names no file that does not exist");
                            Assert.That(own.Exists(plan.CityPath), Is.False, plan.Id + " is built: take it out of s_NotBuiltYet and name its files");
                        }
                        else
                        {
                            Assert.That(s.MapPath, Is.EqualTo(plan.MapPath), plan.Id);
                            Assert.That(s.CityPath, Is.EqualTo(plan.CityPath), plan.Id);
                            Assert.That(s.PicturePath, Is.EqualTo(plan.PicturePath), plan.Id);
                            Assert.That(own.Exists(s.PicturePath), Is.True, plan.Id + " has its picture");
                        }

                        Assert.That(s.Region, Is.Not.Empty, plan.Id);
                        Assert.That(s.LatestDeadlineMs, Is.Not.Null, plan.Id + " has a deadline, so the card shows its length");
                        double? hours = ScenarioLength.Rounded(ScenarioLength.HoursAtCardSpeed(s.StartCalendarMs, s.LatestDeadlineMs, s.Pace));
                        Assert.That(hours, Is.InRange(1.0, plan.Id == "river-town" ? 12.0 : 6.0), plan.Id + " is a short scenario; River town takes ten years");
                        Assert.That(s.Objectives.Count(o => !o.Optional), Is.GreaterThan(0), plan.Id);
                    }
                }
                finally
                {
                    rulesets.ForEach(r => r.Dispose());
                    scenarios.ForEach(s => s.Dispose());
                }
            }
            finally
            {
                packages.ForEach(p => p.Dispose());
            }
        }

        /// <summary>The city's date wins over the scenario's when the game starts: a town saved on another day than the scenario begins must be built again (#1793).</summary>
        [Test]
        public void EveryStartingCityIsSavedOnTheDayItsScenarioBegins()
        {
            using ModPackage own = ModPackage.Open(Path.Combine(PackagesFolder, ScenarioTowns.PackageId));
            foreach (ScenarioTownPlan plan in ScenarioTowns.All)
            {
                if (s_NotBuiltYet.Contains(plan.Id)) continue;
                using var city = new MemoryStream(own.ReadBytes(plan.CityPath));
                Core.Saving.SaveFile save = Core.Saving.SaveFile.Read(city);
                CalendarDate day = GameCalendar.ToDate(save.Header.CalendarMs);
                Assert.That((day.Year, day.Month, day.Day), Is.EqualTo((plan.SaveYear, plan.SaveMonth, 1)), plan.Id);
            }
        }

        /// <summary>Statistics like those of the starting towns: none of the scenarios is won or lost on them.</summary>
        static void StartingTown(int residents)
        {
            RuleStats.Register("population", () => residents);
            RuleStats.Register("approval", () => 4_000);
            RuleStats.Register("unemployment_rate", () => 2_000);
            RuleStats.Register("water_supplied", () => 9_000);
            RuleStats.Register("commute_minutes", () => 35);
            RuleStats.Register("damaged_buildings", () => 300);
            RuleStats.Register("abandoned_buildings", () => 120);
            RuleStats.Register("money", () => 100_000_000);
        }

        [Test]
        public void EachScenarioRunsItsFirstThirtyDaysWithoutEnding()
        {
            foreach (ScenarioTownPlan plan in ScenarioTowns.All)
            {
                RuleStats.Clear();
                StartingTown(plan.Residents);
                var unlocked = new HashSet<string>();
                RulesQueries.IsUnlocked = unlocked.Contains;
                using Scenario s = Load(plan.Id);
                long start = GameCalendar.ToMilliseconds(plan.SaveYear, plan.SaveMonth, 1);
                for (int day = 0; day < 30; day++)
                {
                    CalendarDate d = GameCalendar.ToDate(start + day * GameCalendar.MsPerDay);
                    List<ISimCommand> commands = s.Evaluate(DayStart(d.Year, d.Month, d.Day), _ => null);
                    Assert.That(commands.OfType<ObjectiveResultCommand>(), Is.Empty, $"{plan.Id} on {d.Year}-{d.Month}-{d.Day}");
                    Assert.That(commands.OfType<TriggerDisasterCommand>(), Is.Empty, plan.Id);
                    unlocked.UnionWith(commands.OfType<UnlockFeatureCommand>().Select(c => c.FeatureId));
                }
            }
        }

        [Test]
        public void TheSecondFloodComesInMarchOfTheSecondYear()
        {
            StartingTown(4000);
            RulesQueries.IsUnlocked = _ => false;
            using Scenario s = Load("after-the-flood");
            Assert.That(s.Evaluate(DayStart(2027, 2, 1), _ => null).OfType<TriggerDisasterCommand>(), Is.Empty);
            TriggerDisasterCommand flood = s.Evaluate(DayStart(2027, 3, 1), _ => null).OfType<TriggerDisasterCommand>().Single();
            Assert.That(flood.KindId, Is.EqualTo(Core.Disasters.HazardKinds.RiverFlood));
            Assert.That(flood.Severity, Is.EqualTo(0.6).Within(1e-9));
            Assert.That(flood.Scripted, Is.True, "it comes even with disasters switched off");
        }

        [Test]
        public void TheIslandsBridgeOpensAtEightThousandResidents()
        {
            long residents = 1500;
            RuleStats.Register("population", () => residents);
            var unlocked = new HashSet<string>();
            RulesQueries.IsUnlocked = unlocked.Contains;
            using Scenario s = Load("the-island");
            Assert.That(s.LockedFeatures, Has.Member(Features.Bridge));
            Assert.That(s.Evaluate(DayStart(2026, 2, 1), _ => null).OfType<UnlockFeatureCommand>().Select(c => c.FeatureId), Has.No.Member(Features.Bridge));
            residents = 8000;
            Assert.That(s.Evaluate(DayStart(2026, 2, 2), _ => null).OfType<UnlockFeatureCommand>().Select(c => c.FeatureId), Has.Member(Features.Bridge));
        }

        [Test]
        public void TriggerDisasterIsForRulesetsAndScenariosOnly()
        {
            Assert.That(ScriptCommands.UseOf("trigger_disaster"), Is.EqualTo(ScriptCommandUse.RulesOnly));
            Assert.That(ScriptCommands.NamesFor(ScriptCaller.Plugin), Has.No.Member("trigger_disaster"));

            var commands = new List<ISimCommand>();
            using var s = new LuaSandbox("test.mod") { CommandSink = commands.Add };
            s.Enter(Clock());
            s.Run("game.command('trigger_disaster', { kind = 'flood.river', severity = 0.25, at = { x = 10, z = -20 }, radius = 300 })", "ok");
            var flood = (TriggerDisasterCommand)commands.Single();
            Assert.That((flood.KindId, flood.Severity, flood.RadiusM, flood.Scripted), Is.EqualTo(("flood.river", 0.25, 300f, true)));
            Assert.That(flood.At, Is.EqualTo((float2?)new float2(10f, -20f)));

            var e = Assert.Throws<ScriptException>(() => s.Run("game.command('trigger_disaster', { kind = 'not a kind' })", "bad kind"));
            Assert.That(e.Message, Does.Contain("not a disaster"));
            e = Assert.Throws<ScriptException>(() => s.Run("game.command('trigger_disaster', { kind = 'flood.river', severity = 2 })", "too strong"));
            Assert.That(e.Message, Does.Contain("severity"));
        }

        [TestCase("pictures/card.jpg")]
        [TestCase("other.pkg:pictures/card.png")]
        public void APictureIsAPngOfTheScenariosOwnPackage(string picture)
        {
            var e = Assert.Throws<ScriptException>(() =>
                Scenario.FromSource("my.scenarios", "return { id = 'x', name = 'X', ruleset = 'core.rules/default', picture = '" + picture + "' }", "x.lua", Clock()));
            Assert.That(e.Message, Does.Contain("picture"));
        }

        [Test]
        public void ARegionIsAWordOrTwo()
        {
            using (Scenario s = Scenario.FromSource("my.scenarios", "return { id = 'x', name = 'X', ruleset = 'core.rules/default', region = ' Azores ', challenges = true }", "x.lua", Clock()))
            {
                Assert.That((s.Region, s.Challenges, s.PicturePath), Is.EqualTo(("Azores", true, (string)null)));
            }

            Assert.Throws<ScriptException>(() =>
                Scenario.FromSource("my.scenarios", "return { id = 'x', name = 'X', ruleset = 'core.rules/default', region = '" + new string('a', 41) + "' }", "x.lua", Clock()));
        }

        /// <summary>Land 5 m up, with a river bed 10 m down where |z| is under 100 m.</summary>
        sealed class River : IHeightSource
        {
            public void FillTile(in MapDefinition map, TileKey key, float[] heights)
            {
                int step = 1 << key.Level;
                for (int j = 0; j < HeightTile.Size; j++)
                for (int i = 0; i < HeightTile.Size; i++)
                {
                    int gi = math.min(((key.X << HeightTile.Shift) + i) * step, map.SamplesX - 1);
                    int gj = math.min(((key.Z << HeightTile.Shift) + j) * step, map.SamplesZ - 1);
                    float2 p = map.Min + new float2(gi, gj) * map.CellSize;
                    heights[(j << HeightTile.Shift) + i] = math.abs(p.y) < 100f ? -10f : 5f;
                }
            }

            public void Dispose()
            {
            }
        }

        [Test]
        public void ALockedBridgeRefusesARoadOverWaterAndNothingElse()
        {
            using var world = new World("ShippedScenariosTests");
            EntityManager em = world.EntityManager;
            MapSession.Open(new TerrainMap(MapDefinition.Create(2048f, 2048f, 8f), new River()), "River");
            Assert.That(MapSession.Current.IsWater(new float2(0f, 0f)), Is.True, "the river bed is under water");

            Bezier3 across = Bezier3.Line(new float3(0f, 5f, -300f), new float3(0f, 5f, 300f));
            Bezier3 along = Bezier3.Line(new float3(-300f, 5f, 300f), new float3(300f, 5f, 300f));
            Assert.That(BuildRoadCommand.BridgeRefusal(em, across, false), Is.Null, "no rules: everything open");

            Entity e = RulesStateAccess.GetOrCreate(em);
            em.SetComponentData(e, new RulesState { Mode = UnlockMode.ScenarioUnlocks });
            em.GetBuffer<LockedFeature>(e).Add(new LockedFeature { Id = new FixedString64Bytes(Features.Bridge) });

            Assert.That(BuildRoadCommand.BridgeRefusal(em, across, false), Does.Contain("Bridges"));
            Assert.That(BuildRoadCommand.BridgeRefusal(em, along, false), Is.Null, "a road along the bank");
            Assert.That(BuildRoadCommand.BridgeRefusal(em, across, true), Is.Null, "the scenario editor builds anything");

            var command = new BuildRoadCommand(across, TerraformContext.Game);
            command.Apply(em, 0);
            Assert.That(command.Reason, Does.Contain("Bridges"), "the command refuses as the tool does");

            em.GetBuffer<UnlockedFeature>(e).Add(new UnlockedFeature { Id = new FixedString64Bytes(Features.Bridge) });
            Assert.That(BuildRoadCommand.BridgeRefusal(em, across, false), Is.Null, "unlocked by the scenario");
        }
    }
}
