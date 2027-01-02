using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Forestry;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Terrain.Layers;
using OpenSquare.Core.Transport;
using OpenSquare.Core.Undo;
using OpenSquare.Core.Zoning;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Transport;
using OpenSquare.Simulation.Zoning;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The commands that build in a wood (issue #1823), on a flat map wooded from edge to edge: the price shown is the
    /// price paid, above a hectare the state is asked, and an undo gives back the wood and the money.
    /// The stands' own rules are tested in .NET (<see cref="BuiltOverWoodsDaysTests"/>).
    /// </summary>
    public class BuildingInWoodsTests
    {
        const int Player = 0;
        static readonly long Start = GameCalendar.ToMilliseconds(2026, 1, 1);

        World m_World;
        EntityManager m_Em;
        TerrainMap m_Map;
        bool m_Editor;
        double m_Roads, m_State, m_Ground;

        [SetUp]
        public void SetUp()
        {
            m_Editor = GameSession.IsScenarioEditor;
            GameSession.IsScenarioEditor = false;
            m_Roads = GameSession.RoadSpent;
            m_State = GameSession.StateRoadSpent;
            m_Ground = GameSession.TerraformSpent;
            m_World = new World("woods");
            m_Em = m_World.EntityManager;
            Entity clock = m_Em.CreateEntity(typeof(SimClock));
            m_Em.SetComponentData(clock, SimClock.Create(1, Start));
            m_Map = new TerrainMap(MapDefinition.Create(2048f, 2048f, 8f), new FlatHeightSource(10f));
            MapSession.Open(m_Map, "Woods");
            LandUsePlanning.Change(m_Map, float2.zero, 3_000f, LandUse.Natural, PlanAuthority.Politics, false);
            Economy(logsCents: 80_00);
            ForestrySession.Reset();
            ForestrySession.Sync(m_Em, editor: false);
            WoodlandWorks.Reconcile(m_Em, m_Map, ForestrySession.Current, free: false);
            Assert.That(ForestrySession.Current.BuiltKnown, Is.True);
            Assert.That(ForestrySession.Current.StandsAt(0f, 0f, out _), Is.True);
        }

        [TearDown]
        public void TearDown()
        {
            GovernanceSession.EndGame();
            PoliticsSession.EndGame();
            EconomySession.Reset();
            EconomySession.Prepare(null, null);
            ForestrySession.Reset();
            MapSession.Close();
            m_World.Dispose();
            GameSession.IsScenarioEditor = m_Editor;
            GameSession.RoadSpent = m_Roads;
            GameSession.StateRoadSpent = m_State;
            GameSession.TerraformSpent = m_Ground;
        }

        static void Economy(long logsCents)
        {
            var goods = new GoodsCatalog();
            // Without the good, timber sells for nothing (a good's price cannot be zero).
            if (logsCents > 0) goods.Add(new GoodDef { Id = WoodlandFelling.Good, Name = "Logs", WorldPriceCents = logsCents });
            EconomySession.Reset();
            EconomySession.Prepare(goods, new FixedFiscalRules());
            EconomySession.Start(42, Start, false);
            EconomySession.Current.Budget.Receive("test", 1_000_000_000_00);
        }

        static long Money => EconomySession.Current.Budget.BalanceCents;

        static BuildRoadCommand Street(float length, float z = 0f) =>
            new BuildRoadCommand(Bezier3.Line(new float3(-length * 0.5f, 10f, z), new float3(length * 0.5f, 10f, z)), TerraformContext.Game, RoadPresets.Get(RoadPresets.LocalStreet));

        /// <summary>As ApplyCommandsSystem applies it, with the felling noted for its undo.</summary>
        T Apply<T>(T command, ulong tick) where T : ISimCommand
        {
            using EntityQuery q = m_Em.CreateEntityQuery(typeof(SimClock));
            SimClock clock = q.GetSingleton<SimClock>();
            clock.Tick = tick;
            q.SetSingleton(clock);
            ForestStands noted = WoodlandWorks.BeginCommand(Player, clock);
            try
            {
                command.Apply(m_Em, tick);
            }
            finally
            {
                WoodlandWorks.EndCommand(noted);
            }

            return command;
        }

        long Now
        {
            get
            {
                using EntityQuery q = m_Em.CreateEntityQuery(typeof(SimClock));
                return q.GetSingleton<SimClock>().CalendarMs;
            }
        }

        [Test]
        public void TheRoadsPriceShownIsThePricePaid()
        {
            Economy(logsCents: 0); // the timber's money is not part of the price
            BuildRoadCommand street = Street(300f);
            long shown = RoadBills.RoadCents(m_Em, street.Curve, street.Section, street.Vertical, street.Context, out ForestStands.Felling wood);
            Assert.That(wood.Hectares, Is.GreaterThan(0.2).And.LessThan(1.0));
            Assert.That(shown, Is.GreaterThan(WoodlandWorks.FeeCents(wood)));
            long before = Money;
            Apply(street, 100);
            Assert.That(street.SegmentsCreated, Is.GreaterThan(0), street.Reason);
            Assert.That(before - Money, Is.EqualTo(shown).Within(2), "to the cent, but for rounding the ground's works");
            Assert.That(ForestrySession.Current.StandsAt(4f, 4f, out _), Is.False);
        }

        [Test]
        public void ARoadAndItsUndoLeaveTheMoneyAndTheWoodAsTheyWere()
        {
            long money = Money;
            double felled = ForestrySession.Current.FelledTonnes;
            ForestrySession.Current.Totals(out double hectares, out double timber, out _);
            BuildRoadCommand street = Apply(Street(300f), 100);
            Assert.That(street.SegmentsCreated, Is.GreaterThan(0), street.Reason);
            ForestrySession.Current.Totals(out double left, out _, out _);
            Assert.That(left, Is.LessThan(hectares));

            UndoBuildCommand undo = BuildUndo.EntryFor(street, Now, 100, 0.0).Inverse;
            undo.Issuer = Player;
            Apply(undo, 200);
            Assert.That(undo.Undone, Is.EqualTo(street.SegmentsCreated), undo.Reason);
            Assert.That(Money, Is.EqualTo(money).Within((long)math.round(street.Grading.Cost * 100.0) + 1), "only the ground's works stay paid, as for any undo");
            ForestrySession.Current.Totals(out double back, out double timberBack, out _);
            Assert.That(back, Is.EqualTo(hectares).Within(1e-9));
            Assert.That(timberBack, Is.EqualTo(timber).Within(1e-6), "the same trees, not young ones");
            Assert.That(ForestrySession.Current.FelledTonnes, Is.EqualTo(felled).Within(1e-9));
        }

        [Test]
        public void ADepotsPriceHoldsItsWood()
        {
            Economy(logsCents: 0);
            Apply(Street(600f), 100);
            RoadWorksSystem.FinishAll(m_Em);
            TransportFacilityType type = TransportCatalog.Type("bus.depot");
            var at = new float3(0f, 10f, 60f);
            ForestStands.Felling wood = WoodlandWorks.OfTransport(type, at.xz, math.PI);
            Assert.That(wood.Any, Is.True);
            long shown = TransportEditor.CostCents(m_Em, type, at, math.PI, 0) + WoodlandWorks.FeeCents(wood); // as the tool quotes it
            long before = Money;
            PlaceTransportFacilityCommand depot = Apply(new PlaceTransportFacilityCommand("bus.depot", at, math.PI, 0, editor: false), 200);
            Assert.That(depot.Placed, Is.Not.EqualTo(Entity.Null), depot.Reason);
            Assert.That(before - Money, Is.EqualTo(shown));

            long paid = Money;
            WoodlandWorks.Reconcile(m_Em, m_Map, ForestrySession.Current, free: false);
            Assert.That(Money, Is.EqualTo(paid), "the daily bill finds nothing left to fell");
        }

        [Test]
        public void TheUndoWindowIsTheSameForTheWoodAsForTheBuild() =>
            Assert.That(WoodlandWorks.UndoTicks, Is.EqualTo(UndoBuildCommand.MaxTicks));

        static GovernanceDefinition Town()
        {
            IReadOnlyDictionary<string, object> Map(params (string key, object value)[] e) => e.ToDictionary(x => x.key, x => x.value);
            IReadOnlyList<object> List(params object[] items) => items;
            return GovernanceReader.Read(new DataTable(Map(
                ("id", "town"),
                ("levels", List(Map(("id", "town"), ("kind", "municipality")))),
                ("bodies", List(Map(("id", "council"), ("level", "town")))),
                ("offices", List(
                    Map(("id", "mayor"), ("level", "town"), ("head", true), ("playable", true), ("body", "council"), ("elected_by", "council"),
                        ("permissions", List("politics.*", "roads.*", "finance.*"))),
                    Map(("id", "councillor"), ("level", "town"), ("body", "council"), ("elected_by", "council"), ("playable", true), ("max_holders", 9.0),
                        ("permissions", List("politics.vote"))))),
                ("opposition_office", "councillor")), "test"), "test");
        }

        [Test]
        public void AboveAHectareTheStateIsAskedAndItsPermitServesOnce()
        {
            PoliticsSession.Start(new SimpleRules(), 42, Start);
            GovernanceSession.Start(Town(), VacancyPolicy.AppointerActs, Start);
            Assert.That(GovernanceSession.Allows(Player, Permissions.StateOversight), Is.False);
            float2[] asked = null;
            void Note(int issuer, float2[] stands) => asked = stands;
            FellingPermit.Refused += Note;
            try
            {
                BuildRoadCommand refused = Apply(Street(1_200f), 100);
                Assert.That(refused.SegmentsCreated, Is.EqualTo(0));
                Assert.That(refused.Reason, Is.EqualTo("It would fell more than a hectare of wood: that needs a permit from the state."));
                Assert.That(asked, Is.Not.Null.And.Not.Empty, "the tool can offer to ask for these stands");
                Assert.That(FellingPermit.Waits(asked), Is.True);

                var allow = new StateAllowFellingCommand(asked);
                allow.Apply(m_Em, 101);
                Assert.That(allow.Allowed, Is.EqualTo(asked.Length));
                Assert.That(FellingPermit.Waits(asked), Is.False);
                WoodlandWorks.Reconcile(m_Em, m_Map, ForestrySession.Current, free: false); // it lasts until it is used
                Assert.That(ForestrySession.Current.PermitCount, Is.EqualTo(asked.Length));

                BuildRoadCommand built = Apply(Street(1_200f), 200);
                Assert.That(built.SegmentsCreated, Is.GreaterThan(0), built.Reason);
                Assert.That(ForestrySession.Current.PermitCount, Is.EqualTo(0), "used");
                BuildRoadCommand beside = Apply(Street(1_200f, 200f), 300);
                Assert.That(beside.SegmentsCreated, Is.EqualTo(0), "another road needs its own");
            }
            finally
            {
                FellingPermit.Refused -= Note;
            }
        }

        /// <summary>Applies it, refused without a permit; the state allows what it asked for; applied again it must get past the permit.</summary>
        T AskedAndAllowed<T>(System.Func<T> order, System.Func<T, string> reason) where T : ISimCommand
        {
            PoliticsSession.Start(new SimpleRules(), 42, Start);
            GovernanceSession.Start(Town(), VacancyPolicy.AppointerActs, Start);
            float2[] asked = null;
            void Note(int issuer, float2[] stands) => asked = stands;
            FellingPermit.Refused += Note;
            try
            {
                long before = Money;
                T refused = Apply(order(), 1_000);
                Assert.That(reason(refused), Is.EqualTo("It would fell more than a hectare of wood: that needs a permit from the state."));
                Assert.That(asked, Is.Not.Null.And.Not.Empty, "the tool can offer to ask for these stands");
                Assert.That(Money, Is.EqualTo(before));
                new StateAllowFellingCommand(asked).Apply(m_Em, 1_001);
                Assert.That(ForestrySession.Current.PermitCount, Is.EqualTo(asked.Length));
                return Apply(order(), 1_002);
            }
            finally
            {
                FellingPermit.Refused -= Note;
            }
        }

        [Test]
        public void APowerStationNeedsThePermitToo()
        {
            var at = new float3(200f, 10f, 200f);
            ForestStands.Felling wood = WoodlandWorks.OfUtility(Core.Utilities.UtilityCatalog.Facility("power.gas_ccgt"), at.xz, 0f);
            Assert.That(wood.Hectares, Is.GreaterThan(WoodlandFelling.PermitHectares));
            PlaceUtilityFacilityCommand built = AskedAndAllowed(() => new PlaceUtilityFacilityCommand("power.gas_ccgt", at, 0f, editor: false, approved: true), c => c.Reason);
            Assert.That(built.Placed, Is.Not.EqualTo(Entity.Null), built.Reason);
            Assert.That(ForestrySession.Current.PermitCount, Is.EqualTo(0), "used");
            Assert.That(ForestrySession.Current.StandsAt(at.x, at.z, out _), Is.False);
        }

        [Test]
        public void ACompanysConverterStationFellsItsOwnWood()
        {
            // #1756: the company has the permit and the timber, so neither the order nor the daily bill costs the city anything.
            IReadOnlyDictionary<string, object> Entry(params (string key, object value)[] entries) => entries.ToDictionary(e => e.key, e => e.value);
            IReadOnlyList<object> List(params object[] items) => items;
            GovernanceSession.Start(GovernanceReader.Read(new DataTable(Entry(
                ("id", "town"),
                ("levels", List(Entry(("id", "nation"), ("kind", "state")), Entry(("id", "town"), ("kind", "municipality"), ("parent", "nation")))),
                ("bodies", List(Entry(("id", "council"), ("level", "town")))),
                ("offices", List(Entry(("id", "mayor"), ("level", "town"), ("head", true), ("playable", true), ("body", "council"), ("elected_by", "council"), ("permissions", List("politics.*"))))),
                ("organisations", List(Entry(("id", "strait_link"), ("name", "Strait Link"), ("capital", 1_000_000_000.0), ("owns", List("power_link:strait")),
                    ("offices", List(Entry(("id", "ceo"), ("playable", true), ("permissions", List("utilities.build"))))))))), "test"), "test"), VacancyPolicy.AppointerActs, Start);
            try
            {
                var at = new float3(200f, 10f, 200f);
                Assert.That(ForestrySession.Current.StandsAt(at.x, at.z, out _), Is.True);
                long before = Money;
                PlacePowerLinkStationCommand built = Apply(new PlacePowerLinkStationCommand("strait", "power.converter_vsc", at), 100);
                Assert.That(built.Placed, Is.Not.EqualTo(Entity.Null), built.Reason);
                Assert.That(ForestrySession.Current.StandsAt(at.x, at.z, out _), Is.False);
                WoodlandWorks.Reconcile(m_Em, m_Map, ForestrySession.Current, free: false);
                Assert.That(Money, Is.EqualTo(before));
            }
            finally
            {
                CompanyAccounts.Reset();
            }
        }

        [Test]
        public void ASolarFarmFellsItsWholeOutline()
        {
            Economy(logsCents: 0);
            Apply(Street(500f, 15f), 100); // its service building needs a road
            RoadWorksSystem.FinishAll(m_Em);
            var outline = new[] { new float2(-200f, -200f), new float2(0f, -200f), new float2(0f, 0f), new float2(-200f, 0f) };
            ForestStands.Felling wood = WoodlandWorks.OfSolar(outline);
            Assert.That(wood.Hectares, Is.EqualTo(4.0).Within(0.3));
            BuildSolarPlantCommand built = AskedAndAllowed(() => new BuildSolarPlantCommand(outline, null, editor: false, approved: true), c => c.Reason);
            Assert.That(built.Built, Is.Not.EqualTo(Entity.Null), built.Reason);
            Assert.That(ForestrySession.Current.StandsAt(-100f, -100f, out _), Is.False, "between the panels too");
            long paid = Money;
            WoodlandWorks.Reconcile(m_Em, m_Map, ForestrySession.Current, free: false);
            Assert.That(Money, Is.EqualTo(paid), "the daily bill finds nothing left to fell");
        }

        [Test]
        public void AWholeStreetWidenedIsOneWork()
        {
            // Blocks of a street through a wood: each takes under a hectare more, all of them together over it.
            var pieces = new List<SetCrossSectionCommand>();
            CrossSection wide = RoadPresets.Get(RoadPresets.Avenue);
            for (int i = 0; i < 6; i++)
            {
                BuildRoadCommand block = Apply(Street(300f, i * 150f - 400f), (ulong)(100 + i));
                Assert.That(block.SegmentsCreated, Is.GreaterThan(0), block.Reason);
                pieces.Add(new SetCrossSectionCommand(new float3(20f, 10f, i * 150f - 400f), wide));
            }

            RoadWorksSystem.FinishAll(m_Em);
            ForestStands.Felling[] wood = RebuildStreetCommand.WoodOf(m_Em, pieces);
            Assert.That(wood.Length, Is.EqualTo(6));
            Assert.That(wood.Max(w => w.Hectares), Is.LessThan(WoodlandFelling.PermitHectares));
            Assert.That(wood.Sum(w => w.Hectares), Is.GreaterThan(WoodlandFelling.PermitHectares));
            RebuildStreetCommand built = AskedAndAllowed(() => RebuildStreetCommand.Of(pieces).Single(), c => c.Reason);
            Assert.That(built.Changed, Is.EqualTo(6), built.Reason);
        }

        [Test]
        public void TwoRoadsOrderedInOneTickAreUndoneEachAlone()
        {
            BuildRoadCommand first = Apply(Street(300f), 100);
            long afterFirst = WoodlandWorks.UndoCents(Player, WoodlandWorks.LastFelling);
            BuildRoadCommand second = Apply(Street(200f, 200f), 100);
            Assert.That(WoodlandWorks.UndoCents(Player, WoodlandWorks.LastFelling), Is.Not.EqualTo(0).And.Not.EqualTo(afterFirst), "the button shows its own amount");
            UndoBuildCommand undo = BuildUndo.EntryFor(second, Now, 100, 0.0).Inverse;
            undo.Issuer = Player;
            Apply(undo, 200);
            Assert.That(undo.Undone, Is.EqualTo(second.SegmentsCreated), undo.Reason);
            Assert.That(ForestrySession.Current.StandsAt(4f, 204f, out _), Is.True);
            Assert.That(ForestrySession.Current.StandsAt(4f, 4f, out _), Is.False, "the other road stands");
            Assert.That(first.SegmentsCreated, Is.GreaterThan(0));
        }

        [Test]
        public void ARefusedUndoLeavesTheFellingForAnotherTry() // #2006
        {
            long money = Money;
            BuildRoadCommand street = Apply(Street(300f), 100);
            long felling = WoodlandWorks.LastFelling, wood = WoodlandWorks.UndoCents(Player, felling), paid = Money;
            Assert.That(wood, Is.Not.Zero);
            Assert.That(WoodlandWorks.TakeBack(m_Em, Player, felling, () => { }, () => false), Is.Zero);
            Assert.That(Money, Is.EqualTo(paid));
            Assert.That(WoodlandWorks.UndoCents(Player, felling), Is.EqualTo(wood));
            Assert.That(ForestrySession.Current.StandsAt(4f, 4f, out _), Is.False);

            // What was in its way is gone: the same undo brings the wood and its money back, once.
            UndoBuildCommand undo = BuildUndo.EntryFor(street, Now, 100, 0.0).Inverse;
            undo.Issuer = Player;
            Apply(undo, 200);
            Assert.That(undo.Undone, Is.EqualTo(street.SegmentsCreated), undo.Reason);
            Assert.That(undo.Answer, Is.EqualTo(UndoAnswer.Applied));
            Assert.That(ForestrySession.Current.StandsAt(4f, 4f, out _), Is.True);
            long after = Money;
            Assert.That(after, Is.EqualTo(money).Within((long)math.round(street.Grading.Cost * 100.0) + 1));
            Apply(undo, 300);
            Assert.That(undo.Answer, Is.EqualTo(UndoAnswer.Gone));
            Assert.That(Money, Is.EqualTo(after));
        }

        [Test]
        public void ARefusedUndoDoesNotPayForAWorkTakenAwayOtherwise() // #2006
        {
            Apply(Street(300f), 100);
            long felling = WoodlandWorks.LastFelling, paid = Money;
            WoodlandWorks.TakeBack(m_Em, Player, felling, () => { }, () => false);

            // Another undo is under way as the street goes: the street's felling was not taken up, so it is not part of that one.
            Entity street = RoadNetworkEditor.FindSegment(m_Em, new float3(0f, 10f, 0f), 5f, out _);
            Assert.That(WoodlandWorks.TakeBack(m_Em, Player + 1, 0, () => RoadNetworkEditor.Bulldoze(m_Em, street)), Is.Zero);
            Assert.That(Money, Is.EqualTo(paid));
            Assert.That(ForestrySession.Current.StandsAt(4f, 4f, out _), Is.False);
        }

        [Test]
        public void ABlueprintIsOneWork()
        {
            PoliticsSession.Start(new SimpleRules(), 42, Start);
            GovernanceSession.Start(Town(), VacancyPolicy.AppointerActs, Start);
            // Three streets under a hectare each, over it together.
            var streets = new[] { Street(400f), Street(400f, 150f), Street(400f, 300f) };
            foreach (BuildRoadCommand s in streets)
            {
                RoadBills.RoadCents(m_Em, s.Curve, s.Section, s.Vertical, s.Context, out ForestStands.Felling wood);
                Assert.That(FellingPermit.Refusal(Player, wood), Is.Null);
            }

            var paste = new PasteBlueprintCommand(streets, null, null, null, null);
            Assert.That(paste.PermitRefusal(m_Em, Player), Is.Not.Null, "said before the click");
            Apply(paste, 100);
            Assert.That(paste.NeedsPermit, Is.Not.Null);
            Assert.That(paste.Built, Is.EqualTo(0));
            Assert.That(paste.Skipped, Is.EqualTo(3));
            Assert.That(paste.Reason, Is.EqualTo(paste.NeedsPermit));
        }

        [Test]
        public void TheDailyBillComesOnce()
        {
            // A road that came without a bill of its own (a scenario's script): the city pays its wood the next day, once.
            RoadNetworkEditor.BuildRoad(m_Em, Street(300f).Curve, TerraformContext.ScenarioEditor, out _);
            ForestrySession.Reset();
            ForestrySession.Sync(m_Em, editor: false);
            ForestStands stands = ForestrySession.Current;
            stands.Reconcile(new GroundClearing()); // stands that know of nothing built
            long before = Money;
            WoodlandWorks.Reconcile(m_Em, m_Map, stands, free: false);
            long after = Money;
            Assert.That(after, Is.Not.EqualTo(before));
            uint revision = stands.Revision;
            ulong version = WoodlandWorks.BuiltVersion(m_Em, m_Map, stands);
            WoodlandWorks.Reconcile(m_Em, m_Map, stands, free: false);
            Assert.That(Money, Is.EqualTo(after));
            Assert.That(stands.Revision, Is.EqualTo(revision));
            Assert.That(WoodlandWorks.BuiltVersion(m_Em, m_Map, stands), Is.EqualTo(version), "a second pass changes nothing it reads");
        }

        [Test]
        public void ChangedGroundIsLookedAtAgain()
        {
            // The hill over a tunnel decides whether woods stand on it.
            ulong version = WoodlandWorks.BuiltVersion(m_Em, m_Map, ForestrySession.Current);
            m_Map.SetDelta(10, 10, 5f);
            m_Map.CommitDeltas(float4.zero);
            Assert.That(WoodlandWorks.BuiltVersion(m_Em, m_Map, ForestrySession.Current), Is.Not.EqualTo(version));
        }

        [Test]
        public void WoodsPaintedOnGrasslandStayWoodsInAnExportedMap()
        {
            string folder = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "os_painted_" + System.Guid.NewGuid().ToString("N"));
            string real = folder + "_real";
            try
            {
                // A map with a cover that is open everywhere, as an import writes it.
                MapStorage.WriteEdited(real, m_Map, "Real", null);
                using (var open = new CategoryLayer(LandCover.LayerName, m_Map.Definition, 1, new Open())) MapStorage.WriteCategoryLayer(real, open);
                System.IO.Directory.Delete(System.IO.Path.Combine(real, "layers", LandUsePlan.LayerName), true);
                using TerrainMap map = MapStorage.Load(real, out _);
                var painted = new float2(100f, 100f);
                LandUsePlanning.Change(map, painted, 60f, LandUse.Natural, PlanAuthority.Politics, false);
                Assert.That(TerrainMap.TreePlanAt(map.LandUsePlan, map.CoverForTrees, painted), Is.EqualTo((byte)LandUse.Natural));

                MapStorage.WriteEdited(folder, map, "Exported", real);
                using TerrainMap opened = MapStorage.Load(folder, out _);
                Assert.That(TerrainMap.TreePlanAt(opened.LandUsePlan, opened.CoverForTrees, painted), Is.EqualTo((byte)LandUse.Natural), "not grass again");
                Assert.That(LandCover.KindOf(opened.ImportedCover.At(new float2(-500f, -500f))), Is.EqualTo(LandCoverKind.Open));
            }
            finally
            {
                if (System.IO.Directory.Exists(folder)) System.IO.Directory.Delete(folder, true);
                if (System.IO.Directory.Exists(real)) System.IO.Directory.Delete(real, true);
            }
        }

        sealed class Open : ICategorySource
        {
            public void FillTile(CategoryLayer layer, TileKey key, byte[] cells) => System.Array.Fill(cells, (byte)((byte)LandCoverKind.Open + 1));

            public void Dispose()
            {
            }
        }
    }
}
