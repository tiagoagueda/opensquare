using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core.Air;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Chronicle;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Modding;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Roads.Osm;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Underground;
using OpenSquare.Core.Undo;
using OpenSquare.Simulation.Chronicle;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;
using NVector2 = System.Numerics.Vector2;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Airports in a city, from the first click to a working cargo area (issue #1703): every ready-made airport with a
    /// terminal is placed beside a road by its command and takes an apron, a cargo shed, a freighter stand, truck docks, a
    /// lorry yard and a bonded zone once its own height limits are on the map. Also the roads that keep off what an airport
    /// takes, what the instant-construction cheat opens at once, and when the ribbon is cut.
    /// </summary>
    public class AirportBuildTests
    {
        const float Ground = 20f;
        const long Rich = 100_000_000_000_00;
        const string InTheWay = "An airport's runway, taxiway or building is in the way.";

        World m_World;
        bool m_Editor;
        GameSetup m_Setup;
        AssetCatalog m_Catalog;
        ModPackage m_Package;

        EntityManager Em => m_World.EntityManager;

        [SetUp]
        public void SetUp()
        {
            AerodromeRules.Set(null, null);
            m_Setup = GameSetup.Current;
            GameSetup.Current = new GameSetup();
            m_Editor = Core.GameSession.IsScenarioEditor;
            Core.GameSession.IsScenarioEditor = false;
            m_Catalog = AssetCatalog.Current;
            m_Package = ModPackage.Open(EuropeAirportsPackTests.PackageFolder());
            AssetCatalog.Current = AssetCatalog.Build(new[] { m_Package });   // the buildings' heights
            NewCity();
        }

        [TearDown]
        public void TearDown()
        {
            m_World.Dispose();
            MapSession.Close();
            EconomySession.Reset();
            AssetCatalog.Current = m_Catalog;
            m_Package.Dispose();
            Core.GameSession.IsScenarioEditor = m_Editor;
            GameSetup.Current = m_Setup;
            AerodromeRules.Set(null, null);
        }

        /// <summary>A flat, empty map and a rich city.</summary>
        void NewCity()
        {
            if (m_World is { IsCreated: true }) m_World.Dispose();   // the last test's is gone already
            m_World = new World("airport building");
            Entity clock = Em.CreateEntity(typeof(Core.SimClock));
            Em.SetComponentData(clock, Core.SimClock.Create(1, GameCalendar.DefaultStartMs));
            MapSession.Open(new TerrainMap(MapDefinition.Create(10_240f, 10_240f, 32f), new FlatHeightSource(Ground)), "Flat");
            m_World.CreateSystemManaged<AirportSystem>();
            m_World.CreateSystemManaged<HeliShuttleSystem>();
            m_World.CreateSystemManaged<SeaplaneSystem>();
            EconomySession.Prepare(new GoodsCatalog(), new FixedFiscalRules());
            MunicipalBudget budget = EconomySession.Start(42, GameCalendar.DefaultStartMs, false).Budget;
            budget.Receive("grants:test", Rich);
        }

        long Today
        {
            get
            {
                using EntityQuery q = Em.CreateEntityQuery(typeof(Core.SimClock));
                return q.GetSingleton<Core.SimClock>().DayNumber;
            }
        }

        T Do<T>(T command) where T : ISimCommand
        {
            Assert.That((command as IValidatedCommand)?.Validate(), Is.Null);
            command.Apply(Em, 1);
            return command;
        }

        static Bezier3 Line(((float x, float z) from, (float x, float z) to) l) => Line(l.from.x, l.from.z, l.to.x, l.to.z);

        static Bezier3 Line(float x0, float z0, float x1, float z1) => Bezier3.Line(new float3(x0, Ground, z0), new float3(x1, Ground, z1));

        void Road(((float x, float z) from, (float x, float z) to) line, string what)
        {
            BuildRoadCommand road = Do(new BuildRoadCommand(Line(line), TerraformContext.Game));
            Assert.That(road.SegmentsCreated, Is.GreaterThan(0), $"{what}: {road.Reason}");
        }

        /// <summary>A ready-made airport by its command, on open ground with a road at its forecourt, and its height limits on the map.</summary>
        Airport Place(string preset, int length = 0, int side = 1, float heading = 90f)
        {
            AirportPreset p = AirportPresets.Find(preset);
            if (length == 0) length = p.DefaultRunwayM;
            // The road stands before the airport does, so the same airport is worked out first.
            var runway = new AirportRunway(0f, 0f, heading, AirportPresets.ClampRunway(p, length), 45f, Ground, Ground);
            var drawn = new Airport { TypeId = p.TypeId, Runway = runway, Side = side, Plan = AirportPresets.Build(p, runway, side) };
            Road(new AirportCargoSite(drawn).ForecourtRoad(), $"{preset}: the road at its forecourt");
            PlaceAirportPresetCommand place = Do(new PlaceAirportPresetCommand(preset, float2.zero, heading, length, side, false));
            Assert.That(place.Reason, Is.Null, $"{preset} {length} m side {side}");
            Airport a = AirportEditor.Book(Em).Find(place.Placed);
            LimitsOnTheMap();
            return a;
        }

        void LimitsOnTheMap()
        {
            m_World.GetExistingSystemManaged<AirportSystem>().Update();
            Assert.That(MapSession.Current.HeightLimits.IsEmpty, Is.False);
        }

        // ---------------------------------------------------------------- every ready-made airport, then its cargo

        [Test]
        [Category(TestCategories.Slow)]
        public void EveryReadyMadeAirportIsPlacedAndThenTakesItsCargoPartByPart()
        {
            // Open at once, so that its cones are there and every part counts.
            GameSetup.Current.Cheats |= Cheats.InstantConstruction;
            bool ownConesMatter = false;
            foreach ((string preset, int length, int side) in AirportCargoSite.Presets())
            {
                NewCity();
                string at = $"{preset} {length} m side {side}";
                Airport a = Place(preset, length, side);
                ownConesMatter |= AirportEditor.HeightRefusal(a.WholeLayout) != null;
                Assert.That(AirportEditor.HeightRefusal(a.WholeLayout, a), Is.Null, $"{at}: against itself");

                var site = new AirportCargoSite(a);
                AirportPart Add(AirportPart part, string what)
                {
                    Assert.That(AirportEditor.CheckPart(Em, a, part, false), Is.Null, $"{at}: {what}, before the click");
                    AddAirportPartCommand add = Do(new AddAirportPartCommand(a.Number, part, false));
                    Assert.That(add.Reason, Is.Null, $"{at}: {what}");
                    LimitsOnTheMap();
                    return a.Plan.Find(add.Added);
                }

                Add(site.Apron(), "an apron");
                AirportPart shed = Add(site.Shed(), "a cargo shed");
                Add(site.Stand(AirportPresets.Find(preset).Letter), "a freighter stand");
                Road(site.CargoRoad(), $"{at}: the lorries' road");
                Add(site.Docks(shed), "truck docks");
                Add(site.Yard(), "a lorry yard");
                SetAirportCargoRoomCommand room = Do(new SetAirportCargoRoomCommand(a.Number, shed.Id, AirportPartKind.BondedZone, 300, false));
                Assert.That(room.Reason, Is.Null, $"{at}: a bonded zone");
                Assert.That(AirportCargo.LacksOf(a.Plan, shed, Today), Is.EqualTo(CargoLack.None), $"{at}: the shed works");
            }

            Assert.That(ownConesMatter, Is.True, "their own cones would have refused some of what stands there");
        }

        [Test]
        public void AnotherAirportsConesStillCount()
        {
            GameSetup.Current.Cheats |= Cheats.InstantConstruction;
            Airport a = Place("regional");
            AirportPart shed = new AirportCargoSite(a).Shed();
            Do(new AddAirportPartCommand(a.Number, new AirportCargoSite(a).Apron(), false));
            Assert.That(AirportEditor.CheckPart(Em, a, shed, false), Is.Null);
            // A neighbour's runway in line with the shed: nothing may stand there.
            (float x, float z) = shed.At;
            MapSession.Current.HeightLimits.SetRunway(99, 0, Core.Terrain.Layers.AerodromeClass.International, Ground, x - 1_500f, z, x + 1_500f, z);
            Assert.That(AirportEditor.CheckPart(Em, a, shed, false), Is.Not.Null);
        }

        [Test]
        public void ARoadTakenUpAtTheForecourtStopsNoOtherWorks()
        {
            GameSetup.Current.Cheats |= Cheats.InstantConstruction;
            Airport a = Place("regional");
            using (EntityQuery roads = Em.CreateEntityQuery(typeof(RoadSegment))) Em.DestroyEntity(roads);
            Assert.That(AirportEditor.CheckPart(Em, a, new AirportCargoSite(a).Apron(), false), Is.Null);
        }

        [Test]
        public void ARoadOverWhereAPartWouldStandRefusesThatPart()
        {
            GameSetup.Current.Cheats |= Cheats.InstantConstruction;
            Airport a = Place("regional");
            var site = new AirportCargoSite(a);
            AirportPart apron = site.Apron();
            Road(site.RoadOverApron(), "a road over empty ground inside the outline");
            Assert.That(AirportEditor.CheckPart(Em, a, apron, false), Is.EqualTo("A road or railway runs through it."));
        }

        // ---------------------------------------------------------------- roads

        string RoadRefusal(Bezier3 curve)
        {
            RoadPlan plan = RoadNetworkEditor.Plan(Em, curve, null, RoadVerticalMode.FollowTerrain, TerraformContext.Game);
            BuildRoadCommand road = new BuildRoadCommand(curve, TerraformContext.Game);
            string shown = plan.Valid ? null : plan.PlatformReason;
            if (shown == null) return null;
            Do(road);
            Assert.That(road.SegmentsCreated, Is.Zero, "the command says what the tool said");
            Assert.That(road.Reason, Is.EqualTo(shown));
            return shown;
        }

        static Bezier3 Across((float x, float z) p) => Line(p.x - 40f, p.z, p.x + 40f, p.z);

        [Test]
        public void ARoadIsRefusedOnWhatAnAirportTakes()
        {
            Airport a = Place("regional");
            Assert.That(RoadRefusal(Line(0f, -400f, 0f, 400f)), Is.EqualTo(InTheWay), "over the runway");
            Assert.That(RoadRefusal(Line(-300f, 100f, 300f, 100f)), Is.EqualTo(InTheWay), "along its strip");
            var kinds = new[]
            {
                AirportPartKind.Taxiway, AirportPartKind.Terminal, AirportPartKind.ProcessorHall, AirportPartKind.Tower, AirportPartKind.FireStation,
            };
            foreach (AirportPart p in a.Plan.Parts.Where(p => kinds.Contains(p.Kind)))
            {
                Assert.That(RoadRefusal(Across(p.At)), Is.EqualTo(InTheWay), p.Kind.ToString());
            }
        }

        [Test]
        public void ARoadMayCrossApronsStandsApronRoadsAndCarParks()
        {
            // Issue #1728. Each kind at the first ready-made airport with room for a whole road over it, each in a city of its own.
            var left = new HashSet<AirportPartKind> { AirportPartKind.Apron, AirportPartKind.Stand, AirportPartKind.ServiceRoad, AirportPartKind.CarPark };
            foreach (AirportPreset p in AirportPresets.All)
            {
                if (left.Count == 0) break;
                if (AirportCargoSite.Presets().All(q => q.preset != p.Id)) continue;
                NewCity();
                Airport a = Place(p.Id);
                bool crossed = false;
                foreach (AirportPart part in a.Plan.Parts.ToList())
                {
                    if (!left.Contains(part.Kind) || AirportCargoSite.RoadOver(a, part) is not { } over) continue;
                    if (crossed)
                    {
                        NewCity();   // without the last kind's road
                        a = Place(p.Id);
                    }

                    Assert.That(RoadNetworkEditor.Plan(Em, Line(over), null, RoadVerticalMode.FollowTerrain, TerraformContext.Game).Valid, Is.True, $"{p.Id}: {part.Kind}");
                    Assert.That(RoadNetworkEditor.AirportRefusal(Em, Line(over), 7f, false), Is.Null, $"{p.Id}: laid again over {part.Kind}");
                    Road(over, $"{p.Id}: {part.Kind}");
                    left.Remove(part.Kind);
                    crossed = true;
                }
            }

            Assert.That(left, Is.Empty);
        }

        [Test]
        public void APartIsStillRefusedOnARoadThatCrossesTheApron()
        {
            GameSetup.Current.Cheats |= Cheats.InstantConstruction;
            Airport a = Place("regional");
            var site = new AirportCargoSite(a);
            Assert.That(Do(new AddAirportPartCommand(a.Number, site.Apron(), false)).Reason, Is.Null);
            AirportPart stand = site.Stand(AirportPresets.Find("regional").Letter);
            Assert.That(AirportEditor.CheckPart(Em, a, stand, false), Is.Null);
            ((float x, float z) from, (float x, float z) to) = site.RoadOverApron();
            float across = stand.At.z - (from.z + to.z) * 0.5f;
            Road(((from.x, from.z + across), (to.x, to.z + across)), "a road across the apron");
            Assert.That(AirportEditor.CheckPart(Em, a, stand, false), Is.EqualTo("A road or railway runs through it."), "the other way round it stays refused");
        }

        [Test]
        public void ARoadIsRefusedOnTruckDocksAndMayCrossALorryYard()
        {
            GameSetup.Current.Cheats |= Cheats.InstantConstruction;
            Airport a = Place("regional");
            var site = new AirportCargoSite(a);
            Do(new AddAirportPartCommand(a.Number, site.Apron(), false));
            AirportPart shed = a.Plan.Find(Do(new AddAirportPartCommand(a.Number, site.Shed(), false)).Added);
            Road(site.CargoRoad(), "the lorries' road");
            AirportPart docks = a.Plan.Find(Do(new AddAirportPartCommand(a.Number, site.Docks(shed), false)).Added);
            AirportPart yard = a.Plan.Find(Do(new AddAirportPartCommand(a.Number, site.Yard(), false)).Added);
            foreach (AirportPart p in new[] { shed, docks }) Assert.That(RoadRefusal(Across(p.At)), Is.EqualTo(InTheWay), p.Kind.ToString());
            Assert.That(AirportCargoSite.RoadOver(a, yard), Is.Not.Null);
            Assert.That(RoadNetworkEditor.AirportRefusal(Em, Line(AirportCargoSite.RoadOver(a, yard).Value), 7f, false), Is.Null);
        }

        [Test]
        public void ARoadMayCrossEmptyGroundInsideTheOutline()
        {
            Airport a = Place("regional", 3_000);
            AirportPart hall = AirportTerminals.MainBuilding(a.Plan);
            float x = -a.Runway.LengthM * 0.5f + 20f;
            Assert.That(a.WholeLayout.Area.Contains(x, hall.At.z, 0f), Is.True);
            Road(((x - 50f, hall.At.z), (x + 50f, hall.At.z)), "level with the terminal, at the runway's end");
        }

        [Test]
        public void AnOldAirportKeepsRoadsOffToo()
        {
            AirportEditor.Book(Em).Add(new Airport { TypeId = "airport.regional", Runway = new AirportRunway(0f, 0f, 90f, 2_500, 45f, Ground, Ground), Side = 1 });
            Assert.That(RoadRefusal(Line(0f, -300f, 0f, 300f)), Is.EqualTo(InTheWay));
        }

        [Test]
        public void ARoadBesideAnAirportIsNotMadeWiderOnToIt([Values(RoadVerticalMode.FollowTerrain, RoadVerticalMode.ConstantSlopeElevated, RoadVerticalMode.ConstantSlopeTunnel)] RoadVerticalMode mode)
        {
            Airport a = Place("regional");
            CrossSection narrow = RoadPresets.Get(RoadPresets.LocalStreet), wide = RoadPresets.Get(RoadPresets.Avenue);
            Assert.That(wide.HalfWidth, Is.GreaterThan(narrow.HalfWidth + 1f));
            // Along the strip, half a metre off it, on the side without buildings.
            TakenGround strip = a.Taken.First(g => g.Use == GroundUse.Runway);
            float z = AirportTerminals.MainBuilding(a.Plan).At.z < 0f ? strip.MaxZ + narrow.HalfWidth + 0.5f : strip.MinZ - narrow.HalfWidth - 0.5f;
            var built = new List<Entity>();
            RoadNetworkEditor.BuildRoad(Em, Line(-200f, z, 200f, z), narrow, mode, TerraformContext.Game, out _, out _, null, TunnelLayout.Auto, default, built);
            Assert.That(built, Is.Not.Empty);
            Assert.That(RoadNetworkEditor.AirportWideningRefusal(Em, built[0], wide), Is.EqualTo(InTheWay));
            Assert.That(RoadNetworkEditor.SetCrossSection(Em, built[0], wide, TerraformContext.Game, out _), Is.False);
        }

        [Test]
        public void AYardsTightTrackIsHeldToAnAirportAndAnImportedOneIsNot()
        {
            Place("regional");
            RoadPlan Planned() => RoadNetworkEditor.Plan(Em, Line(0f, -300f, 0f, 60f), null, RoadVerticalMode.FollowTerrain, TerraformContext.Game);
            Assert.That(RoadNetworkEditor.WithYardCurve(100f, Planned).PlatformReason, Is.EqualTo(InTheWay));
            Assert.That(RoadNetworkEditor.WithImportRailCurve(100f, false, Planned).PlatformReason, Is.Null);
        }

        [Test]
        public void AnAirportUnderConstructionAlreadyKeepsTheSkyOverItsRunwayClear()
        {
            Airport a = Place("regional");
            Assert.That(a.IsOpenOn(Today), Is.False);
            Assert.That(MapSession.Current.HeightLimits.LimitAt(0f, 0f), Is.LessThan(Ground + 1f));
        }

        [Test]
        public void ADeepTunnelPassesUnderAndABridgeDeckOverheadIsLeftToTheHeightLimits()
        {
            Place("regional");
            Bezier3 At(float y) => Bezier3.Line(new float3(0f, y, -300f), new float3(0f, y, 300f));
            Assert.That(RoadNetworkEditor.AirportRefusal(Em, At(Ground), 6f, false), Is.EqualTo(InTheWay));
            Assert.That(RoadNetworkEditor.AirportRefusal(Em, At(Ground), 6f, true), Is.EqualTo(InTheWay), "one that comes up there is on the ground");
            Assert.That(RoadNetworkEditor.AirportRefusal(Em, At(Ground - 25f), 6f, true), Is.Null, "25 m under the runway");
        }

        [Test]
        public void ACityImportLosesNoRoadToAnAirport()
        {
            Place("regional");
            var positions = new Dictionary<long, NVector2> { [1] = new NVector2(0, -400), [2] = new NVector2(0, 400) };
            OsmStreetProfile street = OsmStreetTags.Read(new Dictionary<string, string> { ["highway"] = "secondary" });
            var ways = new List<(long, OsmStreetProfile, long[])> { (10, street, new long[] { 1, 2 }) };
            var import = new ImportStreetsCommand(OsmStreetNetwork.FromWays(ways, positions, new NVector2(-1000, -1000), new NVector2(1000, 1000)));
            import.Apply(Em, 0);
            Assert.That(import.Refused, Is.Zero);
            Assert.That(import.Segments, Is.GreaterThan(0));
            Assert.That(RoadRefusal(Line(200f, -400f, 200f, 400f)), Is.EqualTo(InTheWay), "the player's tool keeps its rules");
        }

        // ---------------------------------------------------------------- instant construction

        [Test]
        public void WithoutTheCheatAnAirportTakesItsTimeAndWithItOpensAtOnce()
        {
            Airport slow = Place("regional");
            Assert.That(slow.IsOpenOn(Today), Is.False);
            GameSetup.Current.Cheats |= Cheats.InstantConstruction;
            m_World.GetExistingSystemManaged<AirportSystem>().Update();
            Assert.That(slow.IsOpenOn(Today), Is.True, "turned on mid-game it finishes what is under way");

            NewCity();
            Airport fast = Place("regional");
            Assert.That((fast.OpensDay, fast.Plan.LastOpensDay), Is.EqualTo((long.MinValue, long.MinValue)));
            Assert.That(fast.CostCents, Is.GreaterThan(0), "at once, not for nothing");
        }

        [Test]
        public void AHeliportOpensAtOnceWithTheCheat()
        {
            GameSetup.Current.Cheats |= Cheats.InstantConstruction;
            PlaceHeliportCommand place = Do(new PlaceHeliportCommand(AirportPresets.Heliports.First().Id, float2.zero, 0f, false));
            Assert.That(place.Reason, Is.Null);
            Assert.That(m_World.GetExistingSystemManaged<HeliShuttleSystem>().Heliports.Find(place.Placed).OpensDay, Is.EqualTo(long.MinValue));
        }

        [Test]
        public void ACargoPartOpenAtOnceIsStillUndoneForItsPrice()
        {
            GameSetup.Current.Cheats |= Cheats.InstantConstruction;
            Airport a = Place("regional");
            var site = new AirportCargoSite(a);
            Do(new AddAirportPartCommand(a.Number, site.Apron(), false));
            long before = EconomySession.Current.Budget.BalanceCents;
            AddAirportPartCommand add = Do(new AddAirportPartCommand(a.Number, site.Shed(), false));
            Assert.That(add.Reason, Is.Null);
            Assert.That(a.Plan.Find(add.Added).OpensDay, Is.EqualTo(long.MinValue));
            Assert.That(EconomySession.Current.Budget.BalanceCents, Is.LessThan(before));
            Do((UndoBuildCommand)BuildUndo.EntryOf(add, GameCalendar.DefaultStartMs, 1, 0.0).Inverse);
            Assert.That(a.Plan.Find(add.Added), Is.Null);
            Assert.That(EconomySession.Current.Budget.BalanceCents, Is.EqualTo(before));
        }

        // ---------------------------------------------------------------- the ribbon

        [Test]
        public void TheRibbonIsCutWhenTheAirportOpens()
        {
            ProjectSite built = default;
            void Note(MunicipalBudget budget, long cents, string tag, ProjectSite site)
            {
                if (tag == ProjectTags.Transport) built = site;
            }

            MunicipalBudget.ProjectReported += Note;
            try
            {
                Airport a = Place("regional");
                var opening = new ProjectOpening { PaidMs = GameCalendar.DefaultStartMs, Tag = ProjectTags.Transport, Name = built.Name, X = built.X, Z = built.Z };
                Assert.That(ChronicleSystem.AirportOpen(Em, opening, Today), Is.False, "ordered today");
                Assert.That(ChronicleSystem.AirportOpen(Em, opening, a.OpensDay - 1), Is.False);
                Assert.That(ChronicleSystem.AirportOpen(Em, opening, a.OpensDay), Is.True, "its first day");
                AirportEditor.Book(Em).Remove(a.Number);
                Assert.That(ChronicleSystem.AirportOpen(Em, opening, Today), Is.Null, "taken down: nothing to open");

                PlaceHeliportCommand heliport = Do(new PlaceHeliportCommand(AirportPresets.Heliports.First().Id, new float2(3_000f, 3_000f), 0f, false));
                Assert.That(heliport.Reason, Is.Null);
                Heliport h = m_World.GetExistingSystemManaged<HeliShuttleSystem>().Heliports.Find(heliport.Placed);
                opening = new ProjectOpening { Tag = ProjectTags.Transport, Name = built.Name, X = built.X, Z = built.Z };
                Assert.That(ChronicleSystem.AirportOpen(Em, opening, Today), Is.False, "a heliport too");
                Assert.That(ChronicleSystem.AirportOpen(Em, opening, h.OpensDay), Is.True);
            }
            finally
            {
                MunicipalBudget.ProjectReported -= Note;
            }
        }

        [Test]
        public void ASeaplaneBaseIsFoundByItsFirstWaterlane()
        {
            var b = new SeaplaneBase();
            b.Plan.Add(new AirportPart { Kind = AirportPartKind.Waterlane, OpensDay = Today + 30, Points = { (-500f, 100f), (500f, 100f) } });
            m_World.GetExistingSystemManaged<SeaplaneSystem>().Book.Add(b, out _);
            var opening = new ProjectOpening { Tag = ProjectTags.Transport, X = 0f, Z = 100f };
            Assert.That(ChronicleSystem.AirportOpen(Em, opening, Today), Is.False);
            Assert.That(ChronicleSystem.AirportOpen(Em, opening, Today + 30), Is.True);
            opening.Tag = ProjectTags.Roads;
            Assert.That(ChronicleSystem.AirportOpen(Em, opening, Today), Is.Null, "a road there is its own project");
        }
    }
}
