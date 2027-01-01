using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core.Blueprints;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Undo;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Stations;
using OpenSquare.Simulation.Transport;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// A station preset is put down whole or not at all (#1595): refused, for its platforms or for the money, it leaves the
    /// city as it was: no track of its own, no transport facility, no cutting or embankment, nothing paid, nothing to undo.
    /// </summary>
    public class StationPresetWholeTests
    {
        /// <summary>Flat ground at 20 m with a 12 m hill centred on the origin.</summary>
        sealed class Hill : IHeightSource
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
                    heights[(j << HeightTile.Shift) + i] = 20f + 12f * math.exp(-math.lengthsq(p) / (80f * 80f));
                }
            }

            public void Dispose()
            {
            }
        }

        World m_World;
        GameSetup m_Setup;
        EntityManager Em => m_World.EntityManager;

        [SetUp]
        public void SetUp()
        {
            m_Setup = GameSetup.Current;
            GameSetup.Current = new GameSetup();
            m_World = new World("Whole Presets");
            Entity clock = Em.CreateEntity(typeof(Core.SimClock));
            Em.SetComponentData(clock, Core.SimClock.Create(1, GameCalendar.DefaultStartMs));
            MapSession.Open(new TerrainMap(MapDefinition.Create(2048f, 2048f, 8f), new Hill()), "Hill");
        }

        [TearDown]
        public void TearDown()
        {
            EconomySession.Reset();
            MapSession.Close();
            m_World.Dispose();
            GameSetup.Current = m_Setup;
        }

        static MunicipalBudget BudgetOf(long cents)
        {
            EconomySession.Prepare(new GoodsCatalog(), new FixedFiscalRules());
            MunicipalBudget budget = EconomySession.Start(42, GameCalendar.DefaultStartMs, false).Budget;
            long over = budget.BalanceCents - cents;
            if (over > 0) budget.Pay("construction:roads", over);
            else if (over < 0) budget.Receive("grants:test", -over);
            return budget;
        }

        static CrossSection TrackSection()
        {
            CrossSection section = RoadPresets.Get(RailPresets.Compose(RailKind.Heavy, 2, Electrification.Overhead, RailRules.Current).Id).Clone();
            section.SpeedLimit = 80f / 3.6f;
            return section;
        }

        /// <summary>600 m of its own track at 20 m over the hill, so it lies in a cutting there.</summary>
        static PasteBlueprintCommand OwnTrack() => new PasteBlueprintCommand(new[]
        {
            new BuildRoadCommand(Bezier3.Line(new float3(-300f, 20f, 0f), new float3(300f, 20f, 0f)), TerraformContext.Game, TrackSection(), RoadVerticalMode.ConstantSlopeGraded),
        }, null, null, null, null);

        /// <summary>One platform of 100 m whose track line lies at <paramref name="z"/>.</summary>
        static PresetPlatformOrder[] Platform(float z) => new[]
        {
            new PresetPlatformOrder { A = new float3(150f, 20f, z), B = new float3(250f, 20f, z), Side = 1 },
        };

        static PlacePresetCommand Preset(PasteBlueprintCommand pieces, PlaceTransportFacilityCommand[] transport, float platformZ) =>
            new PlacePresetCommand(string.Empty, pieces, transport, Platform(platformZ), null, new[] { string.Empty }, exempt: false, editor: false);

        int Count<T>() where T : struct, IComponentData
        {
            using EntityQuery q = Em.CreateEntityQuery(ComponentType.ReadOnly<T>());
            return q.CalculateEntityCount();
        }

        static List<float> Heights()
        {
            var list = new List<float>();
            for (float x = -320f; x <= 320f; x += 10f)
            {
                for (float z = -60f; z <= 60f; z += 5f) list.Add(MapSession.GroundHeight(x, z));
            }

            return list;
        }

        void AssertNothingLeft(PlacePresetCommand place, MunicipalBudget budget, long balance, List<float> ground, double terraform)
        {
            Assert.That(Count<RoadSegment>(), Is.Zero, "its own track is gone");
            Assert.That(Count<TransportFacility>(), Is.Zero, "its transport facility is gone");
            Assert.That(Count<Simulation.Stations.Platform>(), Is.Zero);
            Assert.That(budget.BalanceCents, Is.EqualTo(balance), "nothing was paid");
            Assert.That(Core.GameSession.TerraformSpent, Is.EqualTo(terraform), "nor owed for its earthworks");
            Assert.That(Heights(), Is.EqualTo(ground).Within(1e-4f), "the ground is as it was");
            Assert.That(place.CostCents, Is.Zero);
            Assert.That(StationPresetUndo.EntryFor(place, GameCalendar.DefaultStartMs, 1, 0.0), Is.Null, "nothing to undo");
        }

        static PlaceTransportFacilityCommand Depot() => new PlaceTransportFacilityCommand("bus.depot", new float3(200f, 20f, 200f), 0f, 0, editor: false);

        [Test]
        public void ItsOwnTrackAndFacilitiesGoWhenItsPlatformsAreRefused()
        {
            MunicipalBudget budget = BudgetOf(100_000_000_00L);
            long balance = budget.BalanceCents;
            double terraform = Core.GameSession.TerraformSpent;
            List<float> ground = Heights();
            PlacePresetCommand place = Preset(OwnTrack(), new[] { Depot() }, platformZ: 150f); // no track there
            Assert.That(place.Validate(), Is.Null);
            place.Apply(Em, 1);
            Assert.That(place.Reason, Is.EqualTo(StationPresets.NoTrackToFit));
            AssertNothingLeft(place, budget, balance, ground, terraform);
        }

        [Test]
        public void AShortPieceBetweenTwoOfItsOwnCrossingsGoesToo()
        {
            MunicipalBudget budget = BudgetOf(100_000_000_00L);
            long balance = budget.BalanceCents;
            double terraform = Core.GameSession.TerraformSpent;
            List<float> ground = Heights();

            // Two streets over its track near its end: the piece between them holds none of the undo's three points.
            BuildRoadCommand Street(float x) => new BuildRoadCommand(Bezier3.Line(new float3(x, 20f, -50f), new float3(x, 20f, 50f)), TerraformContext.Game);
            BuildRoadCommand track = OwnTrack().Roads[0], first = Street(-260f), second = Street(-225f);
            PlacePresetCommand place = Preset(new PasteBlueprintCommand(new[] { track, first, second }, null, null, null, null), null, platformZ: 150f);
            place.Apply(Em, 1);
            Assert.That(place.Reason, Is.EqualTo(StationPresets.NoTrackToFit));
            Assert.That((track.SegmentsCreated > 0, first.SegmentsCreated > 0, second.SegmentsCreated > 0), Is.EqualTo((true, true, true)), "all three were laid first");
            AssertNothingLeft(place, budget, balance, ground, terraform);
        }

        [Test]
        public void WithMoneyForItsTrackButNotItsPlatformsNothingIsBuilt()
        {
            // What the whole costs with money enough, taken in a city of its own.
            MunicipalBudget rich = BudgetOf(100_000_000_00L);
            long before = rich.BalanceCents;
            PlacePresetCommand whole = Preset(OwnTrack(), null, platformZ: 0f);
            whole.Apply(Em, 1);
            Assert.That(whole.Reason, Is.Null);
            Assert.That(Count<Simulation.Stations.Platform>(), Is.EqualTo(1));
            Assert.That(whole.CostCents, Is.GreaterThan(1));
            long cost = before - rich.BalanceCents;
            TearDown();
            SetUp();

            MunicipalBudget budget = BudgetOf(cost - 1); // a cent short once its track is paid
            double terraform = Core.GameSession.TerraformSpent;
            List<float> ground = Heights();
            PlacePresetCommand place = Preset(OwnTrack(), null, platformZ: 0f);
            place.Apply(Em, 1);
            Assert.That(place.Reason, Is.EqualTo("The city cannot afford it."));
            AssertNothingLeft(place, budget, cost - 1, ground, terraform);
        }

        [Test]
        public void OntoTrackThatIsThereARefusedPresetBuildsNoFacility()
        {
            RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(100f, 20f, 0f), new float3(500f, 20f, 0f)), TrackSection(), TerraformContext.ScenarioEditor, out _);
            int tracks = Count<RoadSegment>();
            MunicipalBudget budget = BudgetOf(100_000_000_00L);
            long balance = budget.BalanceCents;
            PlacePresetCommand place = Preset(null, new[] { Depot() }, platformZ: 150f);
            place.Apply(Em, 1);
            Assert.That(place.Reason, Is.EqualTo(StationPresets.NoTrackToFit));
            Assert.That(Count<TransportFacility>(), Is.Zero);
            Assert.That(Count<RoadSegment>(), Is.EqualTo(tracks), "the track that was there stays");
            Assert.That(budget.BalanceCents, Is.EqualTo(balance));
        }

        // ---- what carries its platforms (#1537) ----

        /// <summary>Track at <paramref name="y"/> from x = -300 to 300, away from the hill at z = 600 (the ground is 20 m).</summary>
        void TrackAt(float y, RoadVerticalMode mode)
        {
            int built = RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(-300f, y, 600f), new float3(300f, y, 600f)), TrackSection(), mode, TerraformContext.ScenarioEditor,
                out _, out _, null, Core.Underground.TunnelLayout.Auto, new RoadShape(Core.Roads.Bridges.BridgeStyle.Viaduct, y - 20f, y - 20f));
            Assert.That(built, Is.GreaterThan(0), "the track was laid");
        }

        PlacePresetCommand TwoSides()
        {
            var a = new float3(-50f, 20f, 600f);
            var b = new float3(50f, 20f, 600f);
            var platforms = new[] { new PresetPlatformOrder { A = a, B = b, Side = 1 }, new PresetPlatformOrder { A = a, B = b, Side = -1 } };
            return new PlacePresetCommand(string.Empty, null, null, platforms, null, new[] { string.Empty }, exempt: false, editor: false);
        }

        [Test]
        public void OnAViaductItsDeckIsWidenedAndDeepDownACavernIsMined()
        {
            foreach ((float y, RoadVerticalMode mode, PlatformCarrier carrier) in new[]
                     {
                         (32f, RoadVerticalMode.ConstantSlopeElevated, PlatformCarrier.Viaduct),
                         (2f, RoadVerticalMode.ConstantSlopeTunnel, PlatformCarrier.Box),
                         (-20f, RoadVerticalMode.ConstantSlopeTunnel, PlatformCarrier.Cavern),
                     })
            {
                TearDown(); // a city of its own for each
                SetUp();
                TrackAt(y, mode);
                PlacePresetCommand place = TwoSides();
                place.Apply(Em, 1);
                Assert.That(place.Reason, Is.Null, carrier.ToString());
                long platforms = 0, carriers = 0;
                foreach (Entity e in StationQueries.Platforms(Em))
                {
                    Assert.That(PlatformSites.CarrierOf(Em, e), Is.EqualTo(carrier));
                    platforms += Em.GetComponentData<Simulation.Stations.Platform>(e).CostCents;
                    carriers += Em.GetComponentData<PlatformStructure>(e).CostCents;
                    Entity box = StationBoxes.BoxOf(Em, e);
                    if (carrier == PlatformCarrier.Viaduct) Assert.That(box, Is.EqualTo(Entity.Null));
                    else Assert.That(Em.GetComponentData<StationPart>(box).Kind, Is.EqualTo(carrier == PlatformCarrier.Cavern ? StationPartKind.Cavern : StationPartKind.StationBox));
                }

                Assert.That(carriers, Is.GreaterThan(0));
                Assert.That(place.CostCents, Is.EqualTo(platforms), "what it paid is what its platforms are worth");
            }
        }

        /// <summary>A shipped preset with a station building put down on the track at z = 600 (#1708).</summary>
        PlacePresetCommand Shipped(string preset)
        {
            string file = Path.Combine(UnityEngine.Application.streamingAssetsPath, "Packages", StationPresetIds.Package, "presets", preset + Blueprint.Extension);
            Blueprint b = Blueprint.Parse(File.ReadAllText(file), new List<string>());
            Assert.That(b, Is.Not.Null, preset);
            PresetPose pose = StationPresets.PoseAt(Em, b, new float2(0f, 600f), 90f, false);
            return new PlacePresetCommand(string.Empty, null, null, StationPresets.Platforms(b, pose), StationPresets.Parts(b, pose), b.StationNames.ToArray(), exempt: false, editor: false);
        }

        [Test]
        public void OffTheGroundAPresetBringsItsWaysPaidWithItAndTakenBackWithIt()
        {
            foreach (string preset in new[] { "ordinary", "main", "high-speed" })
            foreach ((float y, RoadVerticalMode mode, StationLevel level) in new[]
                     {
                         (32f, RoadVerticalMode.ConstantSlopeElevated, StationLevel.Elevated),
                         (2f, RoadVerticalMode.ConstantSlopeTunnel, StationLevel.Underground),
                     })
            {
                TearDown(); // a city of its own for each
                SetUp();
                TrackAt(y, mode);
                string what = preset + ", " + level;
                PlacePresetCommand place = Shipped(preset);
                place.Apply(Em, 1);
                Assert.That(place.Reason, Is.Null, what);
                List<Entity> platforms = StationQueries.Platforms(Em);
                Entity station = StationQueries.StationOf(Em, platforms[0]);
                Assert.That(StationPartPlacer.IsOpen(Em, station), Is.True, what);
                StationWalk walk = StationWalks.Build(Em, station);
                for (int p = 0; p < walk.PlatformCount; p++) Assert.That(walk.StepFreeRoute(p), Is.True, what + ", platform " + p);

                long worth = 0;
                foreach (Entity e in platforms)
                {
                    Assert.That(StationPartPlacer.LevelOf(Em, e), Is.EqualTo(level), what);
                    worth += Em.GetComponentData<Simulation.Stations.Platform>(e).CostCents;
                }

                int escalators = 0;
                foreach (Entity e in StationQueries.PartsOf(Em, station))
                {
                    StationPart part = Em.GetComponentData<StationPart>(e);
                    if (StationPartKinds.IsEnvelope(part.Kind)) continue; // paid with its platforms
                    worth += part.CostCents;
                    if (part.Kind != StationPartKind.Escalator && part.Kind != StationPartKind.Stairs) continue;
                    escalators++;
                    Assert.That(math.abs(math.sin(part.Yaw)), Is.EqualTo(1f).Within(0.01f), what + ": along the track, which runs east");
                }

                Assert.That(escalators, Is.GreaterThanOrEqualTo(2), what);
                Assert.That(place.CostCents, Is.EqualTo(worth), what + ": what it paid is what its platforms and parts are worth");

                StationPresets.Remove(Em, place.Built.Platforms, place.Built.Parts); // what the preset's undo calls
                Assert.That(StationQueries.Platforms(Em), Is.Empty, what);
                Assert.That(Count<StationPart>(), Is.Zero, what + ": every way went with it");
            }
        }

        [Test]
        public void ABuildingItsEscalatorsCannotReachRefusesThePreset()
        {
            TrackAt(-32f, RoadVerticalMode.ConstantSlopeTunnel); // 52 m down: a cavern, and escalators about 100 m long for a 160 m platform
            PlacePresetCommand place = Shipped("ordinary");
            place.Apply(Em, 1);
            Assert.That(place.Reason, Is.EqualTo(PresetHallWays.OutOfReach));
            Assert.That(StationQueries.Platforms(Em), Is.Empty);
        }

        [Test]
        public void APlatformStandingThereRefusesItAndASlopeIsCutBackForIt()
        {
            TrackAt(2f, RoadVerticalMode.ConstantSlopeTunnel);
            PlacePresetCommand first = TwoSides();
            first.Apply(Em, 1);
            Assert.That(first.Reason, Is.Null);
            PlacePresetCommand again = TwoSides();
            again.Apply(Em, 2);
            Assert.That(again.Reason, Is.EqualTo(PlatformBuilds.Overlaps), "one platform on another is refused, as the station tool does");
            Assert.That(StationQueries.Platforms(Em).Count, Is.EqualTo(2));

            TearDown();
            SetUp();
            // Through the 12 m hill at the ground's level, graded: the ground behind its platforms stands far above the rails.
            int built = RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(-300f, 20f, 0f), new float3(300f, 20f, 0f)), TrackSection(), RoadVerticalMode.ConstantSlopeGraded,
                TerraformContext.ScenarioEditor, out _, out _);
            Assert.That(built, Is.GreaterThan(0));
            var middle = new[] { new PresetPlatformOrder { A = new float3(-50f, 20f, 0f), B = new float3(50f, 20f, 0f), Side = 1, Width = 8f } };
            var cut = new PlacePresetCommand(string.Empty, null, null, middle, null, new[] { string.Empty }, exempt: false, editor: false);
            List<float> before = Heights();
            cut.Apply(Em, 1);
            Assert.That(cut.Reason, Is.Null);
            Assert.That(PlatformSites.CarrierOf(Em, StationQueries.Platforms(Em)[0]), Is.EqualTo(PlatformCarrier.Cutting));
            Assert.That(Heights(), Is.Not.EqualTo(before), "the slope beside it is cut back");
        }

        [Test]
        public void UndoingItPutsBackTheGroundBothItsPlatformsCut()
        {
            BudgetOf(100_000_000_00L);
            int built = RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(-300f, 20f, 0f), new float3(300f, 20f, 0f)), TrackSection(), RoadVerticalMode.ConstantSlopeGraded,
                TerraformContext.ScenarioEditor, out _, out _);
            Assert.That(built, Is.GreaterThan(0));
            var a = new float3(-50f, 20f, 0f);
            var b = new float3(50f, 20f, 0f);
            // Wider than the bed the track was graded, so each has a slope to cut back.
            var sides = new[] { new PresetPlatformOrder { A = a, B = b, Side = 1, Width = 8f }, new PresetPlatformOrder { A = a, B = b, Side = -1, Width = 8f } };
            var cut = new PlacePresetCommand(string.Empty, null, null, sides, null, new[] { string.Empty }, exempt: false, editor: false);
            List<float> before = Heights();
            cut.Apply(Em, 1);
            Assert.That(cut.Reason, Is.Null);
            List<Entity> platforms = StationQueries.Platforms(Em);
            Assert.That(platforms.Count, Is.EqualTo(2));
            foreach (Entity e in platforms)
            {
                Assert.That(PlatformSites.CarrierOf(Em, e), Is.EqualTo(PlatformCarrier.Cutting));
                Assert.That(Em.GetBuffer<PlatformCutSample>(e, true).Length, Is.GreaterThan(0), "what each dug is kept, the first one's too");
            }

            Assert.That(Heights(), Is.Not.EqualTo(before));
            StationPresets.Remove(Em, cut.Built.Platforms, null); // what the preset's undo calls
            Assert.That(StationQueries.Platforms(Em), Is.Empty);
            Assert.That(Heights(), Is.EqualTo(before).Within(1e-3f), "the ground is as it was");
        }
    }
}
