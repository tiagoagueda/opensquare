using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Simulation.Roads;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>Roads take time to build and roadworks close lanes, all or half at a time (#152).</summary>
    public class RoadWorksTests
    {
        static readonly long Start = GameCalendar.ToMilliseconds(2027, 3, 1, 8);

        World m_World;
        GameSetup m_Setup;
        EntityManager Em => m_World.EntityManager;

        [SetUp]
        public void SetUp()
        {
            m_Setup = GameSetup.Current;
            GameSetup.Current = new GameSetup();
            m_World = new World("Road Works Test World");
            Entity clock = Em.CreateEntity(typeof(SimClock));
            Em.SetComponentData(clock, SimClock.Create(7, Start));
        }

        [TearDown]
        public void TearDown()
        {
            m_World.Dispose();
            GameSetup.Current = m_Setup;
        }

        Entity Street(TerraformContext context, string preset = null)
        {
            CrossSection section = RoadPresets.Get(preset ?? RoadPresets.LocalStreet);
            RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(-150, 0, 0), new float3(150, 0, 0)), section,
                RoadVerticalMode.FollowTerrain, context, out _, out _);
            return RoadNetworkEditor.FindSegment(Em, float3.zero, 5f, out _);
        }

        /// <summary>How many lanes of a type the segment has in the lane network now.</summary>
        int Lanes(Entity segment, LaneType type)
        {
            LaneNetworkSingleton lanes = LaneNetworkSystem.Rebuild(Em);
            int index = System.Array.IndexOf(lanes.Segments, segment), n = 0;
            foreach (NetLane lane in lanes.Network.Lanes)
            {
                if (lane.Segment == index && lane.Type == type) n++;
            }

            return n;
        }

        [Test]
        public void ANewRoadIsClosedUntilItIsBuilt()
        {
            Entity road = Street(TerraformContext.Game);
            Assert.That(Em.HasComponent<RoadWorks>(road), Is.True);
            RoadWorks works = Em.GetComponentData<RoadWorks>(road);
            Assert.That(works.Kind, Is.EqualTo(RoadWorksKind.Construction));
            Assert.That(works.StartMs, Is.EqualTo(Start));
            var q = new RoadBuildQuantities { Class = RoadPresets.Get(RoadPresets.LocalStreet).Class, Length = Em.GetComponentData<RoadSegment>(road).Length, Width = RoadPresets.Get(RoadPresets.LocalStreet).TotalWidth, DigCostBp = 10_000 };
            Assert.That(works.Days, Is.EqualTo(RoadWorksRules.Current.BuildDays(q)), "by its length and kind");
            Assert.That(works.Phased, Is.False);
            Assert.That(RoadWorksSystem.Closures(Em).ContainsKey(road), Is.True);
            Assert.That(Lanes(road, LaneType.Driving), Is.EqualTo(0), "no traffic while it is built");
            Assert.That(Lanes(road, LaneType.Construction), Is.GreaterThan(0));

            Assert.That(RoadWorksSystem.Run(Em, works.EndMs - 1), Is.EqualTo(0));
            uint version = RoadNetworkEditor.GetVersion(Em);
            Assert.That(RoadWorksSystem.Run(Em, works.EndMs), Is.EqualTo(1));
            Assert.That(RoadNetworkEditor.GetVersion(Em), Is.GreaterThan(version), "the lanes are rebuilt");
            Assert.That(Em.HasComponent<RoadWorks>(road), Is.False);
            Assert.That(RoadWorksSystem.Closures(Em), Is.Empty);
            Assert.That(Lanes(road, LaneType.Driving), Is.GreaterThan(0));
        }

        [Test]
        public void TheScenarioEditorAndTheCheatBuildAtOnce()
        {
            Assert.That(Em.HasComponent<RoadWorks>(Street(TerraformContext.ScenarioEditor)), Is.False);
            GameSetup.Current = new GameSetup { Cheats = Cheats.InstantConstruction };
            RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(-150, 0, 300), new float3(150, 0, 300)), null,
                RoadVerticalMode.FollowTerrain, TerraformContext.Game, out _, out _);
            Assert.That(Em.HasComponent<RoadWorks>(RoadNetworkEditor.FindSegment(Em, new float3(0, 0, 300), 5f, out _)), Is.False);
        }

        [Test]
        public void TheConstructionSpeedShortensWorksAndCanBeChangedMidway()
        {
            GameSetup.Current = new GameSetup { ConstructionSpeed = ConstructionSpeed.Fast };
            Entity road = Street(TerraformContext.Game);
            int fast = Em.GetComponentData<RoadWorks>(road).Days;
            Assert.That(fast, Is.EqualTo(1), "a short street takes under 50 realistic days");

            // A building site a quarter done, then back to realistic time (#714).
            long day = GameCalendar.MsPerDay;
            Entity site = Em.CreateEntity(typeof(Core.Zoning.UnderConstruction));
            Em.SetComponentData(site, new Core.Zoning.UnderConstruction { StartMs = Start - day, EndMs = Start + 3 * day });
            new Commands.SetConstructionSpeedCommand(ConstructionSpeed.Realistic).Apply(Em, 0);

            Assert.That(GameSetup.Current.ConstructionSpeed, Is.EqualTo(ConstructionSpeed.Realistic));
            Core.Zoning.UnderConstruction after = Em.GetComponentData<Core.Zoning.UnderConstruction>(site);
            Assert.That(after.StartMs, Is.EqualTo(Start - 50 * day));
            Assert.That(after.EndMs, Is.EqualTo(Start + 150 * day));
            Assert.That(Em.GetComponentData<RoadWorks>(road).Days, Is.EqualTo(50 * fast));
            Assert.That(new Commands.SetConstructionSpeedCommand((ConstructionSpeed)9).Validate(), Is.Not.Null);
        }

        [TestCase(RoadWorksKind.BridgeWidening, 50)]
        [TestCase(RoadWorksKind.BridgeReplacement, 50)]
        [TestCase(RoadWorksKind.BridgeLines, 50)]
        [TestCase(RoadWorksKind.BridgeInspection, 1)]
        [TestCase(RoadWorksKind.BridgeRenewal, 1)]
        public void WorksThatBuildOnABridgeFollowAChangeOfTheConstructionSpeed(RoadWorksKind kind, int times)
        {
            GameSetup.Current = new GameSetup { ConstructionSpeed = ConstructionSpeed.Fast };
            Entity road = Street(TerraformContext.ScenarioEditor);
            Em.AddComponentData(road, new RoadWorks { Kind = kind, StartMs = Start, Days = 4 });
            new Commands.SetConstructionSpeedCommand(ConstructionSpeed.Realistic).Apply(Em, 0);
            Assert.That(Em.GetComponentData<RoadWorks>(road).Days, Is.EqualTo(4 * times));
        }

        [Test]
        public void ChangingTheConstructionSpeedMovesTheAllDayPartOfNightWorksWithTheRebuild()
        {
            // A rebuild of ten days that night works of 21 nights joined: closed all day for the ten, at night only after.
            Entity road = Street(TerraformContext.ScenarioEditor);
            long day = GameCalendar.MsPerDay, hour = GameCalendar.MsPerHour;
            Em.AddComponentData(road, new RoadWorks { Kind = RoadWorksKind.Rebuild, StartMs = Start, Days = 31, NightFrom = 22 * 60, NightTo = 5 * 60, DayUntilMs = Start + 10 * day });

            // A fifth of the time: seven days in all, two of them all day. At noon of the third day the road is open.
            new Commands.SetConstructionSpeedCommand(ConstructionSpeed.Brisk).Apply(Em, 0);
            RoadWorks works = Em.GetComponentData<RoadWorks>(road);
            Assert.That((works.StartMs, works.Days), Is.EqualTo((Start, 7)));
            Assert.That(works.DayUntilMs, Is.EqualTo(Start + 2 * day), "it moves with the works");
            Assert.That(works.OpenAt(Start + day + 4 * hour, true), Is.False, "noon of the second day: the rebuild");
            Assert.That(works.OpenAt(Start + 2 * day + 4 * hour, true), Is.True, "noon of the third: night works");
            Assert.That(works.OpenAt(Start + 2 * day + 15 * hour, true), Is.False, "eleven at night");

            // And back: the rebuild's part is ten days again.
            new Commands.SetConstructionSpeedCommand(ConstructionSpeed.Realistic).Apply(Em, 0);
            works = Em.GetComponentData<RoadWorks>(road);
            Assert.That(works.DayUntilMs, Is.EqualTo(Start + 10 * day));
            Assert.That(works.DayUntilMs, Is.LessThan(works.EndMs));
            Assert.That(works.OpenAt(Start + 9 * day + 4 * hour, true), Is.False, "the rebuild is still running");

            // Works that close the road all day have no such time, and none is made up.
            Em.SetComponentData(road, new RoadWorks { Kind = RoadWorksKind.Rebuild, StartMs = Start, Days = 10 });
            new Commands.SetConstructionSpeedCommand(ConstructionSpeed.Brisk).Apply(Em, 0);
            Assert.That(Em.GetComponentData<RoadWorks>(road).DayUntilMs, Is.EqualTo(0));
        }

        [Test]
        public void ChangingTheConstructionSpeedMovesATunnelsWideningAsARebuildAndLeavesMaintenanceItsDays()
        {
            // A widening gives its kind to a rebuild it joins, which must still follow the speed (#1758).
            Entity road = Street(TerraformContext.ScenarioEditor);
            Em.AddComponentData(road, new RoadWorks { Kind = RoadWorksKind.TunnelWidening, StartMs = Start, Days = 30 });
            new Commands.SetConstructionSpeedCommand(ConstructionSpeed.Brisk).Apply(Em, 0);
            Assert.That(Em.GetComponentData<RoadWorks>(road).Days, Is.EqualTo(6));

            Em.SetComponentData(road, new RoadWorks { Kind = RoadWorksKind.TunnelMaintenance, StartMs = Start, Days = 30 });
            new Commands.SetConstructionSpeedCommand(ConstructionSpeed.Realistic).Apply(Em, 0);
            Assert.That(Em.GetComponentData<RoadWorks>(road).Days, Is.EqualTo(30));
        }

        [Test]
        public void TheConstructionSpeedIsSavedAndOlderSavesAreRealistic()
        {
            GameSetup.Current = new GameSetup { ConstructionSpeed = ConstructionSpeed.Brisk };
            var sections = new SaveSection[] { new GameSaveSection() };
            List<SaveChunk> chunks = WorldSaver.Capture(Em, sections, new List<string>());
            GameSetup.Current = new GameSetup();
            WorldSaver.Restore(Em, chunks, sections, new List<string>());
            Assert.That(GameSetup.Current.ConstructionSpeed, Is.EqualTo(ConstructionSpeed.Brisk));

            // Version 3 ended before the speed's byte and what came after it (version 5: the empty city name, one byte; version 6: the difficulty's three integers).
            int at = chunks.FindIndex(c => c.Id == sections[0].Id);
            SaveChunk game = chunks[at];
            byte[] old = new byte[game.Data.Length - 14];
            System.Array.Copy(game.Data, old, old.Length);
            var older = new List<SaveChunk>(chunks);
            older[at] = new SaveChunk(game.Id, 3, old);
            WorldSaver.Restore(Em, older, sections, new List<string>());
            Assert.That(GameSetup.Current.ConstructionSpeed, Is.EqualTo(ConstructionSpeed.Realistic));
        }

        [Test]
        public void TheDifficultyIsSavedAndOlderSavesAreUsual()
        {
            GameSetup.Current = new GameSetup { StartMoneyPercent = 50, DemandPercent = 75, UpkeepPercent = 125 };
            var sections = new SaveSection[] { new GameSaveSection() };
            List<SaveChunk> chunks = WorldSaver.Capture(Em, sections, new List<string>());
            GameSetup.Current = new GameSetup();
            WorldSaver.Restore(Em, chunks, sections, new List<string>());
            Assert.That(GameSetup.Current.StartMoneyPercent, Is.EqualTo(50));
            Assert.That(GameSetup.Current.DemandPercent, Is.EqualTo(75));
            Assert.That(GameSetup.Current.UpkeepPercent, Is.EqualTo(125));

            // Version 5 ended before the difficulty's three integers.
            int at = chunks.FindIndex(c => c.Id == sections[0].Id);
            SaveChunk game = chunks[at];
            byte[] old = new byte[game.Data.Length - 12];
            System.Array.Copy(game.Data, old, old.Length);
            var older = new List<SaveChunk>(chunks);
            older[at] = new SaveChunk(game.Id, 5, old);
            WorldSaver.Restore(Em, older, sections, new List<string>());
            Assert.That(GameSetup.Current.StartMoneyPercent, Is.EqualTo(100));
            Assert.That(GameSetup.Current.UpkeepPercent, Is.EqualTo(100));
        }

        [Test]
        public void ARoadSplitByAJunctionKeepsItsWorks()
        {
            Entity road = Street(TerraformContext.Game);
            RoadWorks works = Em.GetComponentData<RoadWorks>(road);
            RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(0, 0, -100), new float3(0, 0, 100)));
            using EntityQuery q = Em.CreateEntityQuery(typeof(RoadSegment), typeof(RoadWorks));
            using NativeArray<RoadWorks> after = q.ToComponentDataArray<RoadWorks>(Allocator.Temp);
            Assert.That(after.Length, Is.EqualTo(2), "both halves of the street, not the side road built at once");
            foreach (RoadWorks w in after)
            {
                Assert.That(w.EndMs, Is.EqualTo(works.EndMs));
            }
        }

        [Test]
        public void RebuildingARoadClosesHalfOfItAtATime()
        {
            Entity road = Street(TerraformContext.ScenarioEditor, RoadPresets.LocalStreetParking);
            int driving = Lanes(road, LaneType.Driving);
            CrossSection wider = SegmentCrossSection.Read(Em, road).WithBikeLanes(RoadSide.Both, true);
            Assert.That(RoadNetworkEditor.SetCrossSection(Em, road, wider, TerraformContext.Game, out _), Is.True);
            RoadWorks works = Em.GetComponentData<RoadWorks>(road);
            Assert.That(works.Kind, Is.EqualTo(RoadWorksKind.Rebuild));
            Assert.That(works.Phased, Is.True);

            Dictionary<Entity, bool[]> closures = RoadWorksSystem.Closures(Em);
            Assert.That(closures[road], Is.Not.Null, "phased: some strips only");
            int open = Lanes(road, LaneType.Driving);
            Assert.That(open, Is.GreaterThan(0), "a lane stays open");
            Assert.That(open, Is.LessThan(driving), "and the others are closed");
            Assert.That(Lanes(road, LaneType.Construction), Is.GreaterThan(0));

            // Halfway the works move to the other half; the lanes are rebuilt.
            long half = works.StartMs + (works.Days * GameCalendar.MsPerDay + 1) / 2;
            uint version = RoadNetworkEditor.GetVersion(Em);
            Assert.That(RoadWorksSystem.Run(Em, half), Is.EqualTo(0));
            Assert.That(Em.GetComponentData<RoadWorks>(road).Phase, Is.EqualTo(1));
            Assert.That(RoadNetworkEditor.GetVersion(Em), Is.GreaterThan(version));
            Assert.That(RoadWorksSystem.Closures(Em)[road], Is.Not.EqualTo(closures[road]));

            // Changing only the speed limit takes no works.
            Entity other = RoadNetworkEditor.FindSegment(Em, float3.zero, 5f, out _);
            RoadWorksSystem.FinishAll(Em);
            CrossSection slower = SegmentCrossSection.Read(Em, other).WithSpeedLimit(30f / 3.6f);
            Assert.That(RoadNetworkEditor.SetCrossSection(Em, other, slower, TerraformContext.Game, out _), Is.True);
            Assert.That(Em.HasComponent<RoadWorks>(other), Is.False);
        }

        [Test]
        public void WorksUnderWaySurviveSaveAndLoad()
        {
            Entity road = Street(TerraformContext.Game);
            RoadWorks works = Em.GetComponentData<RoadWorks>(road);
            var sections = new SaveSection[] { new RoadSaveSection(), new RoadWorksSaveSection() };
            List<SaveChunk> chunks = WorldSaver.Capture(Em, sections, new List<string>());
            using var other = new World("Road Works Load World");
            var warnings = new List<string>();
            WorldSaver.Restore(other.EntityManager, chunks, sections, warnings);
            Assert.That(warnings, Is.Empty);
            using EntityQuery loaded = other.EntityManager.CreateEntityQuery(typeof(RoadSegment), typeof(RoadWorks));
            using NativeArray<RoadWorks> after = loaded.ToComponentDataArray<RoadWorks>(Allocator.Temp);
            Assert.That(after.Length, Is.EqualTo(1));
            Assert.That(after[0].Kind, Is.EqualTo(works.Kind));
            Assert.That(after[0].StartMs, Is.EqualTo(works.StartMs));
            Assert.That(after[0].Days, Is.EqualTo(works.Days));
            Assert.That(after[0].Phased, Is.EqualTo(works.Phased));
        }

        [Test]
        public void NightWorksCloseARoadAtNightOnlyAndAreSaved()
        {
            Entity road = Street(TerraformContext.ScenarioEditor);
            Assert.That(Em.HasComponent<RoadWorks>(road), Is.False, "built at once");
            long hour = GameCalendar.MsPerHour, day = GameCalendar.MsPerDay;
            int from = 22 * 60, to = 5 * 60;

            // Started at eight in the morning: open until ten at night.
            Assert.That(RoadWorksSystem.Start(Em, road, RoadWorksKind.Repair, 10, false, TerraformContext.Game, from, to), Is.True);
            RoadWorks works = Em.GetComponentData<RoadWorks>(road);
            Assert.That(works.Night, Is.True);
            Assert.That(works.Open, Is.True);
            Assert.That(works.Days, Is.EqualTo(10));
            Assert.That(RoadWorksSystem.Closures(Em).ContainsKey(road), Is.False, "open by day");
            Assert.That(Lanes(road, LaneType.Construction), Is.EqualTo(0));
            RoadWorksSystem.Run(Em, Start + 14 * hour);
            Assert.That(Em.GetComponentData<RoadWorks>(road).Open, Is.False);
            Assert.That(RoadWorksSystem.Closures(Em).ContainsKey(road), Is.True, "closed at night");
            Assert.That(Lanes(road, LaneType.Construction), Is.GreaterThan(0));
            RoadWorksSystem.Run(Em, Start + 21 * hour);
            Assert.That(RoadWorksSystem.Closures(Em).ContainsKey(road), Is.False, "five in the morning");
            // Where the streets have no night they close nothing.
            RoadWorksSystem.Run(Em, Start + 16 * hour, nights: false);
            Assert.That(RoadWorksSystem.Closures(Em).ContainsKey(road), Is.False);

            // Works that close it all day join them: closed all day for their two days, then at night only, to the later end.
            Assert.That(RoadWorksSystem.Start(Em, road, RoadWorksKind.Repair, 2, false, TerraformContext.Game), Is.True);
            works = Em.GetComponentData<RoadWorks>(road);
            Assert.That(works.Night, Is.True);
            Assert.That(works.DayUntilMs, Is.EqualTo(Start + 2 * day));
            Assert.That(works.Days, Is.EqualTo(10));
            Assert.That(works.Open, Is.False);
            RoadWorksSystem.Run(Em, Start + day + 4 * hour);
            Assert.That(RoadWorksSystem.Closures(Em).ContainsKey(road), Is.True, "noon, but the other works go on");
            RoadWorksSystem.Run(Em, Start + 2 * day + 4 * hour);
            Assert.That(RoadWorksSystem.Closures(Em).ContainsKey(road), Is.False, "noon, and they are over");

            // Saved with the works.
            works = Em.GetComponentData<RoadWorks>(road);
            var sections = new SaveSection[] { new RoadSaveSection(), new RoadWorksSaveSection() };
            using (var other = new World("Road Works Load World"))
            {
                WorldSaver.Restore(other.EntityManager, WorldSaver.Capture(Em, sections, new List<string>()), sections, new List<string>());
                using EntityQuery loaded = other.EntityManager.CreateEntityQuery(typeof(RoadSegment), typeof(RoadWorks));
                using NativeArray<RoadWorks> after = loaded.ToComponentDataArray<RoadWorks>(Allocator.Temp);
                Assert.That(after.Length, Is.EqualTo(1));
                Assert.That(after[0].NightFrom, Is.EqualTo(works.NightFrom));
                Assert.That(after[0].NightTo, Is.EqualTo(works.NightTo));
                Assert.That(after[0].DayUntilMs, Is.EqualTo(works.DayUntilMs));
                Assert.That(after[0].Open, Is.EqualTo(works.Open));
            }

            // The works end like any other.
            Assert.That(RoadWorksSystem.Run(Em, Start + 10 * day), Is.EqualTo(1));
            Assert.That(Em.HasComponent<RoadWorks>(road), Is.False);
        }

        [Test]
        public void NightWorksThatJoinWorksClosingARoadAllDayWaitForThemToEnd()
        {
            Entity road = Street(TerraformContext.ScenarioEditor);
            long hour = GameCalendar.MsPerHour, day = GameCalendar.MsPerDay;
            Assert.That(RoadWorksSystem.Start(Em, road, RoadWorksKind.Repair, 3, false, TerraformContext.Game), Is.True);
            Assert.That(Em.GetComponentData<RoadWorks>(road).Night, Is.False);
            Assert.That(RoadWorksSystem.Closures(Em).ContainsKey(road), Is.True);

            Assert.That(RoadWorksSystem.Start(Em, road, RoadWorksKind.Repair, 8, false, TerraformContext.Game, 22 * 60, 5 * 60), Is.True);
            RoadWorks works = Em.GetComponentData<RoadWorks>(road);
            Assert.That(works.Night, Is.True);
            Assert.That(works.DayUntilMs, Is.EqualTo(Start + 3 * day), "all day until the first works end");
            Assert.That(works.Days, Is.EqualTo(8));
            Assert.That(works.Open, Is.False);
            RoadWorksSystem.Run(Em, Start + 2 * day + 4 * hour);
            Assert.That(RoadWorksSystem.Closures(Em).ContainsKey(road), Is.True, "noon of the third day");
            RoadWorksSystem.Run(Em, Start + 3 * day + 4 * hour);
            Assert.That(RoadWorksSystem.Closures(Em).ContainsKey(road), Is.False, "noon of the fourth: night works only");
            RoadWorksSystem.Run(Em, Start + 3 * day + 15 * hour);
            Assert.That(RoadWorksSystem.Closures(Em).ContainsKey(road), Is.True, "eleven at night");
        }

        [Test]
        public void WorksThatFollowNightWorksCloseTheRoadAllDayForTheirOwnDaysOnly()
        {
            Entity road = Street(TerraformContext.ScenarioEditor);
            long hour = GameCalendar.MsPerHour, day = GameCalendar.MsPerDay;
            var roads = new[] { road };
            Assert.That(RoadWorksSystem.Start(Em, road, RoadWorksKind.TunnelMaintenance, 60, false, TerraformContext.Game, 22 * 60, 5 * 60), Is.True);

            // Twenty days of works that close it all day, ordered to follow them (#1758): all day for those twenty, then the sixty nights.
            Assert.That(RoadWorksSystem.StartAfter(Em, roads, RoadWorksKind.TunnelWidening, 20, false, TerraformContext.Game), Is.True);
            RoadWorks works = Em.GetComponentData<RoadWorks>(road);
            Assert.That(works.Night, Is.True, "the night works go on");
            Assert.That(works.DayUntilMs, Is.EqualTo(Start + 20 * day), "closed all day for the widening's days, not for the nights' as well");
            Assert.That(works.EndMs, Is.EqualTo(Start + 80 * day), "the nights end that much later");
            Assert.That(works.Kind, Is.EqualTo(RoadWorksKind.TunnelWidening), "a widening is under way, whatever it joined");
            RoadWorksSystem.Run(Em, Start + 19 * day + 4 * hour);
            Assert.That(RoadWorksSystem.Closures(Em).ContainsKey(road), Is.True, "noon of the twentieth day");
            RoadWorksSystem.Run(Em, Start + 20 * day + 4 * hour);
            Assert.That(RoadWorksSystem.Closures(Em).ContainsKey(road), Is.False, "noon of the day after: the nights only");
            RoadWorksSystem.Run(Em, Start + 20 * day + 15 * hour);
            Assert.That(RoadWorksSystem.Closures(Em).ContainsKey(road), Is.True, "eleven at night");

            // More works that close it all day follow the days of the first, and push the nights' end again.
            Assert.That(RoadWorksSystem.StartAfter(Em, roads, RoadWorksKind.TunnelRenewal, 10, false, TerraformContext.Game), Is.True);
            works = Em.GetComponentData<RoadWorks>(road);
            Assert.That(works.Night, Is.True);
            Assert.That(works.DayUntilMs, Is.EqualTo(Start + 30 * day));
            Assert.That(works.EndMs, Is.EqualTo(Start + 90 * day));
            Assert.That(works.Kind, Is.EqualTo(RoadWorksKind.TunnelWidening), "the widening keeps its kind");
        }

        [Test]
        public void WorksThatFollowWorksClosingARoadAllDayAddTheirDays()
        {
            Entity road = Street(TerraformContext.ScenarioEditor);
            long day = GameCalendar.MsPerDay;
            var roads = new[] { road };

            // Nothing under way: their own days. In the scenario editor works take no time.
            Assert.That(RoadWorksSystem.StartAfter(Em, roads, RoadWorksKind.TunnelRenewal, 5, false, TerraformContext.ScenarioEditor), Is.False);
            Assert.That(Em.HasComponent<RoadWorks>(road), Is.False);
            Assert.That(RoadWorksSystem.StartAfter(Em, roads, RoadWorksKind.TunnelMaintenance, 10, false, TerraformContext.Game), Is.True);
            Assert.That(Em.GetComponentData<RoadWorks>(road).EndMs, Is.EqualTo(Start + 10 * day));

            // Works under way that close it all day go on first, and these follow.
            Assert.That(RoadWorksSystem.StartAfter(Em, roads, RoadWorksKind.TunnelRenewal, 5, false, TerraformContext.Game), Is.True);
            RoadWorks works = Em.GetComponentData<RoadWorks>(road);
            Assert.That(works.Night, Is.False);
            Assert.That(works.EndMs, Is.EqualTo(Start + 15 * day));
            Assert.That(works.Kind, Is.EqualTo(RoadWorksKind.TunnelMaintenance), "works that only fit a tunnel out are not a widening");
            Assert.That(RoadWorksSystem.StartAfter(Em, roads, RoadWorksKind.TunnelWidening, 20, false, TerraformContext.Game), Is.True);
            works = Em.GetComponentData<RoadWorks>(road);
            Assert.That(works.EndMs, Is.EqualTo(Start + 35 * day));
            Assert.That(works.Kind, Is.EqualTo(RoadWorksKind.TunnelWidening));
        }

        [Test]
        public void ClosingTheRoadForARebuildIsSoonerAndNeedsNoTrafficManagement()
        {
            Entity road = Street(TerraformContext.ScenarioEditor, RoadPresets.LocalStreetParking);
            CrossSection old = SegmentCrossSection.Read(Em, road), becomes = old.WithBikeLanes(RoadSide.Both, true);
            long open = Commands.RoadBills.RebuildCents(Em, road, becomes, TerraformContext.Game, false);
            long shut = Commands.RoadBills.RebuildCents(Em, road, becomes, TerraformContext.Game, false, closeRoad: true);
            long traffic = Commands.RoadBills.TrafficManagementCents(Em, old, becomes, RoadCosts.Upgrade(old, becomes, Em.GetComponentData<RoadSegment>(road).Length).Total, TerraformContext.Game, false);
            Assert.That(traffic, Is.GreaterThan(0));
            Assert.That(open - shut, Is.EqualTo(traffic));

            var command = new Commands.SetCrossSectionCommand(float3.zero, becomes, TerraformContext.Game) { CloseRoad = true };
            command.Apply(Em, 1);
            Assert.That(command.Applied, Is.True, command.Reason);
            RoadWorks works = Em.GetComponentData<RoadWorks>(road);
            Assert.That(works.Phased, Is.False);
            Assert.That(Lanes(road, LaneType.Driving), Is.EqualTo(0), "no traffic until it is done");
            float reworked = RoadWorksSystem.ReworkedWidth(old, becomes), length = Em.GetComponentData<RoadSegment>(road).Length;
            Assert.That(works.Days, Is.EqualTo(RoadWorksRules.Current.RebuildDays(becomes.Class, length, reworked, false)));
        }
    }
}
