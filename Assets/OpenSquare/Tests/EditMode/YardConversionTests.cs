using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Modding;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Core.Undo;
using OpenSquare.Simulation.Freight;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Transport;
using OpenSquare.UI;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Old freight yards made into terminals of parts (#1363): what is built works as the old yard did, is what the card said
    /// before, and keeps the yard's key, gate and train; refused whole or not at all. And the ready-made terminals.
    /// </summary>
    public class YardConversionTests
    {
        const string Sidings = "rail.freight.sidings", Shed = "rail.goods.shed";
        static readonly float3 YardAt = new float3(400f, 0f, 300f);

        World m_World;
        bool m_Editor;
        ModPackage m_Stock;
        AssetCatalog m_OldCatalog;

        EntityManager Em => m_World.EntityManager;

        [SetUp]
        public void SetUp()
        {
            m_World = new World("yard conversion");
            Entity clock = Em.CreateEntity(typeof(Core.SimClock));
            Em.SetComponentData(clock, Core.SimClock.Create(1, GameCalendar.DefaultStartMs));
            m_Editor = Core.GameSession.IsScenarioEditor;
            Core.GameSession.IsScenarioEditor = false;
            FreightFixtures.ResetRules();
            EconomySession.Prepare(FreightFixtures.Goods, new FixedFiscalRules());
            m_OldCatalog = AssetCatalog.Current;
            AssetCatalog.Current = new AssetCatalog();
            FreightTrains.Clear();
        }

        [TearDown]
        public void TearDown()
        {
            Core.GameSession.IsScenarioEditor = m_Editor;
            EconomySession.Reset();
            AssetCatalog.Current = m_OldCatalog;
            FreightTrains.Clear();
            m_Stock?.Dispose();
            m_Stock = null;
            m_World.Dispose();
        }

        // Locomotives and wagons to buy, as in the game.
        void RollingStock()
        {
            m_Stock = ModPackage.Open(Path.Combine(FreightFixtures.Packages, "core.vehicles-germany"));
            var errors = new List<string>();
            AssetCatalog.Current = AssetCatalog.Build(new[] { m_Stock }, errors);
            Assert.That(errors, Is.Empty);
        }

        // The terminal with the trains the game gives it: its goods go by their wagons too.
        TerminalModel WithTrains(TerminalModel model)
        {
            Entity terminal = Only<FreightTerminal>();
            string choice = Em.HasComponent<FreightTerminalTrain>(terminal) ? Em.GetComponentData<FreightTerminalTrain>(terminal).Train.ToString() : null;
            model.Wagons = TerminalTrains.Of(AssetCatalog.Current, YardTrack.Unwired(RailRules.Current), model, choice, FreightTrackRules.Current,
                TerminalTrains.YearStart(GameCalendar.DefaultStartMs)).Classes;
            return model;
        }

        static void SaysWhatStops(ConversionPreview said, TerminalModel now)
        {
            foreach (GoodDef g in FreightFixtures.Goods.Goods)
            {
                if (g.IsService) continue;
                bool takes = now.Takes(g, FreightDirection.Export) || now.Takes(g, FreightDirection.Import);
                if (StockClasses.Of(g, false) != StockClass.None) Assert.That(said.GoodsThatStop.Contains(g.Id), Is.EqualTo(!takes), g.Id);
            }
        }

        Entity Yard(string type, float yaw = 0.4f)
        {
            TransportEditor.GetOrCreateNetworks(Em);
            Entity e = Em.CreateEntity(typeof(TransportFacility));
            Em.SetComponentData(e, new TransportFacility { Type = new FixedString64Bytes(type), Position = YardAt, Yaw = yaw, CostCents = 5_000_00 });
            PersistentIds.Assign(Em, e);
            return e;
        }

        Entity Track(float3 a, float3 b)
        {
            Assert.That(RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(a, b), FreightQueries.YardSection(), TerraformContext.ScenarioEditor, out _), Is.GreaterThan(0));
            return RoadNetworkEditor.FindSegment(Em, (a + b) * 0.5f, RoadSpec.SnapRadius, out _);
        }

        T Do<T>(T command) where T : ISimCommand
        {
            Assert.That((command as IValidatedCommand)?.Validate(), Is.Null);
            command.Apply(Em, 1);
            return command;
        }

        Entity Only<T>() where T : unmanaged, IComponentData
        {
            List<Entity> all = FreightQueries.All<T>(Em);
            Assert.That(all.Count, Is.EqualTo(1), typeof(T).Name);
            return all[0];
        }

        TerminalModel Model()
        {
            Assert.That(FreightQueries.TryModel(Em, Only<FreightTerminal>(), out TerminalModel model), Is.True);
            return model;
        }

        static List<string> Sorted(IEnumerable<string> lines) => lines.OrderBy(s => s, System.StringComparer.Ordinal).ToList();

        [TestCase(Sidings)]
        [TestCase(Shed)]
        public void AConvertedYardWorksAsTheOldOneAndAsItsCardSaid(string id)
        {
            RollingStock();
            Entity yard = Yard(id);
            TransportFacility before = Em.GetComponentData<TransportFacility>(yard);
            TransportFacilityType type = TransportCatalog.Type(id);
            float2 at = before.LorryGate(type);
            var gate = new MapPoint((int)math.round(at.x), (int)math.round(at.y));
            FreightYard old = FreightYard.Of(type, gate);
            ConversionPreview said = YardConversion.Preview(Em, yard, out string reason);
            Assert.That(said, Is.Not.Null, reason);
            Assert.That(FreightQueries.Any(Em), Is.False, "asking changes nothing");
            Assert.That(FreightQueries.All<RoadSegment>(Em), Is.Empty);

            ConvertYardCommand command = Do(new ConvertYardCommand(YardAt));
            Assert.That(command.Reason, Is.Null);
            Assert.That(command.CostCents, Is.Zero);
            TerminalModel now = WithTrains(Model());
            Assert.That(now.Key, Is.EqualTo((long)PersistentIds.Of(Em, yard)), "the goods that wait know it by this");
            Assert.That(now.Gate, Is.EqualTo(old.Gate));
            Assert.That(now.LegacyAccess, Is.True);
            Assert.That(now.Missing, Is.Null, "it stays open");
            Assert.That(now.LorryDocks, Is.EqualTo(old.LorryGates));
            Assert.That(now.Holds(null, RailFreight.Train.LengthMetres), Is.EqualTo(old.TrainsHeld));

            TerminalModel declared = TerminalLayouts.Model(type, gate, now.Key, FreightFixtures.Goods.Goods);
            Assert.That(Sorted(now.Places.Select(p => $"{p.Kind} {p.Product} {p.Positions}")), Is.EqualTo(Sorted(declared.Places.Select(p => $"{p.Kind} {p.Product} {p.Positions}"))));
            Assert.That(Sorted(now.Stores.Select(s => $"{s.Kind} {s.Product} {s.CapKg}")), Is.EqualTo(Sorted(declared.Stores.Select(s => $"{s.Kind} {s.Product} {s.CapKg}"))));
            Assert.That(now.Tracks.Count, Is.EqualTo(declared.Tracks.Count));
            foreach (TerminalTrack t in now.Tracks)
            {
                Assert.That(t.Length, Is.EqualTo(type.SidingMetres).Within(0.1f));
                Assert.That(t.HasPlace, Is.True);
            }

            Assert.That((now.Connection, now.GateLanes), Is.EqualTo((declared.Connection, declared.GateLanes)));

            foreach ((StockClass stock, long capKg) in said.Caps) Assert.That(now.CapKg(stock, null), Is.EqualTo(capKg), stock.ToString());
            Assert.That(said.Caps, Is.Not.Empty);
            Assert.That(FreightRouting.TrainsOf(now, TerminalServiceKind.Goods, FreightTrackRules.Current), Is.EqualTo(said.Trains));
            Assert.That(now.Figures(null, RailFreight.LocoMetres, RailFreight.WagonMetres).Wagons, Is.EqualTo(said.Wagons));
            Assert.That(TerminalBudget.Posts(now, null), Is.EqualTo(said.Posts).Within(1e-3f));
            SaysWhatStops(said, now);
            Assert.That(said.GoodsThatStop.Any(g => FreightFixtures.Good(g).Cargo == CargoClass.Gas), Is.True, "no gas at either any more");
            Assert.That(said.GoodsThatStop.Any(g => FreightFixtures.Good(g).Cargo == CargoClass.Bulk), Is.EqualTo(id == Shed));
        }

        [Test]
        public void ItsCardCountsOnlyTheTrainsThereAre()
        {
            // Nothing for sale but the game's own container train.
            Entity yard = Yard(Sidings);
            ConversionPreview boxes = YardConversion.Preview(Em, yard, out string reason);
            Assert.That(boxes, Is.Not.Null, reason);
            Assert.That(boxes.GoodsThatStop, Does.Contain("grain"));
            Assert.That(boxes.Caps.Select(c => c.stock), Is.EqualTo(new[] { StockClass.Box }));

            // The player's wagon is sold but not the locomotive: the game's trains run, for every class, not only for that wagon's.
            RollingStock();
            List<string> stops = YardConversion.Preview(Em, yard, out _).GoodsThatStop;
            Assert.That(stops, Does.Not.Contain("grain"));
            CatalogAsset wagon = FreightTrains.WagonFor(AssetCatalog.Current, YardTrack.Unwired(RailRules.Current), StockClass.Box);
            Assert.That(wagon, Is.Not.Null);
            Em.AddComponentData(yard, new FreightYardTrain { Locomotive = "a/loco", Wagons = wagon.FullId });
            ConversionPreview said = YardConversion.Preview(Em, yard, out _);
            Assert.That(said.GoodsThatStop, Is.EqualTo(stops));
            Do(new ConvertYardCommand(YardAt));
            SaysWhatStops(said, WithTrains(Model()));
        }

        [TestCase(Sidings)]
        [TestCase(Shed)]
        public void ItsPartsAreWorthTheirPriceAndNobodyPaid(string id)
        {
            Entity yard = Yard(id);
            Do(new ConvertYardCommand(YardAt));
            TransportFacilityType type = TransportCatalog.Type(id);
            long value = FreightQueries.All<LoadingPlace>(Em).Sum(e => Em.GetComponentData<LoadingPlace>(e).ValueCents) +
                         FreightQueries.All<FreightStorage>(Em).Sum(e => Em.GetComponentData<FreightStorage>(e).ValueCents) + Em.GetComponentData<TerminalPart>(Only<TerminalPart>()).ValueCents;
            Assert.That(value, Is.EqualTo(TerminalLayouts.Of(type).Where(p => !p.IsTrack).Sum(p => TerminalLayouts.ValueCents(p, FreightPlaceRules.Current, FreightPartCosts.Current))));
            Assert.That(Em.GetComponentData<TransportFacility>(yard).CostCents, Is.Zero);
            foreach (Entity e in FreightQueries.All<LoadingPlace>(Em))
            {
                LoadingPlace p = Em.GetComponentData<LoadingPlace>(e);
                Assert.That(p.PaidCents, Is.Zero);
                Assert.That(p.Flags & (PlaceFlags.Exempt | PlaceFlags.Legacy), Is.EqualTo(PlaceFlags.Exempt | PlaceFlags.Legacy));
            }

            foreach (Entity e in FreightQueries.All<FreightTrack>(Em)) Assert.That(Em.GetComponentData<RoadBuilt>(e).PaidCents, Is.Zero, "bulldozing its tracks gives nothing back");

            // A park is worth the cars it holds, not its squeezed ground.
            FreightStorage park = FreightQueries.All<FreightStorage>(Em).Select(e => Em.GetComponentData<FreightStorage>(e)).Single(s => s.Kind == FreightStorageKind.CarPark);
            float area = park.CapTonnes * 1_000f / FreightPlaceRules.Current.Of(FreightStorageKind.CarPark).KgPerSquareMetre;
            Assert.That(park.ValueCents, Is.EqualTo(FreightPartCosts.Current.StorageCents(FreightStorageKind.CarPark, area, 0, TankProduct.None)));
        }

        [Test]
        public void ThePlayersTrainIsKept()
        {
            Entity yard = Yard(Sidings);
            Em.AddComponentData(yard, new FreightYardTrain { Locomotive = "a/loco", Wagons = "a/wagon" });
            Do(new ConvertYardCommand(YardAt));
            FreightTerminalTrain train = Em.GetComponentData<FreightTerminalTrain>(Only<FreightTerminal>());
            Assert.That(train.Automatic, Is.Zero);
            Assert.That(train.Train.ToString(), Is.EqualTo("a/loco|a/wagon"));

            // Stock nobody sells any more: the hours can change, another such train cannot be chosen.
            int number = Em.GetComponentData<FreightTerminal>(Only<FreightTerminal>()).Number;
            Assert.That(Do(new SetTerminalTrainCommand(number, "a/loco", "a/wagon", 0, 1_440, 127)).Reason, Is.Null);
            Assert.That((int)Em.GetComponentData<FreightTerminal>(Only<FreightTerminal>()).CloseMinute, Is.EqualTo(1_440));
            Assert.That(Do(new SetTerminalTrainCommand(number, "a/other", "a/wagon", 0, 1_440, 127)).Reason, Is.Not.Null);
        }

        [Test]
        public void AnOldYardsCardTurnsIntoItsTerminals()
        {
            Entity yard = Yard(Shed);
            var target = new InspectTarget(yard);
            FreightYardInspector card = FreightYardInspector.Instance;
            Assert.That(card.Exists(Em, target), Is.True);
            Assert.That(card.Became(Em, target, out _, out _), Is.False);
            Do(new ConvertYardCommand(YardAt));
            Assert.That(card.Exists(Em, target), Is.False, "its facility stays, but nothing on the old card works any more");
            Assert.That(card.Became(Em, target, out IInspector next, out InspectTarget became), Is.True);
            Assert.That(next, Is.SameAs(FreightTerminalInspector.Instance));
            Assert.That(became.Entity, Is.EqualTo(Only<FreightTerminal>()));
            Assert.That(next.Exists(Em, became), Is.True);
        }

        [Test]
        public void AYardWithSomethingElseOnItsGroundStaysAsItIs()
        {
            Entity yard = Yard(Sidings, 0f);
            Track(YardAt + new float3(20f, 0f, -60f), YardAt + new float3(20f, 0f, 60f));
            Assert.That(YardConversion.CanConvert(Em, yard), Is.True);
            Assert.That(YardConversion.Preview(Em, yard, out string said), Is.Null);
            ConvertYardCommand command = Do(new ConvertYardCommand(YardAt));
            Assert.That(command.Reason, Is.Not.Null.And.EqualTo(said));
            Assert.That(FreightQueries.Any(Em), Is.False);
            Assert.That(FreightQueries.All<RoadSegment>(Em).Count, Is.EqualTo(1), "nothing half done");
            Assert.That(Em.GetComponentData<TransportFacility>(yard).CostCents, Is.EqualTo(5_000_00));
        }

        [Test]
        public void AYardIsConvertedOnce()
        {
            Entity yard = Yard(Shed);
            Do(new ConvertYardCommand(YardAt));
            Assert.That(YardConversion.CanConvert(Em, yard), Is.False);
            Assert.That(YardConversion.ConvertedFacilities(Em), Is.EquivalentTo(new[] { yard }));
            Assert.That(Do(new ConvertYardCommand(YardAt)).Reason, Is.EqualTo(YardConversion.NoOldYard));
            Only<FreightTerminal>();
        }

        /// <summary>An older terminal that it becomes one with (#2123) takes the old yard over: its trains still reach it by that, and its goods know it by it.</summary>
        [Test]
        public void JoinedToAnOlderTerminalItKeepsTheOldYard()
        {
            Entity older = FreightEditor.NewTerminal(Em, 0);
            Entity park = FreightEditor.AddStorage(Em, new FreightStorage { Kind = FreightStorageKind.LorryPark, Terminal = older, Centre = new float2(900f, 900f), Size = new float2(20f, 20f) });
            Entity yard = Yard(Shed);
            Do(new ConvertYardCommand(YardAt));
            Entity converted = FreightQueries.All<FreightTerminal>(Em)[1];
            FreightTerminal was = Em.GetComponentData<FreightTerminal>(converted);
            Assert.That(was.Facility, Is.EqualTo(yard));

            byte[] kept = FreightEditor.Join(Em, new List<Entity> { older, converted });
            FreightTerminal one = Em.GetComponentData<FreightTerminal>(Only<FreightTerminal>());
            Assert.That((one.Number, one.Facility, one.LegacyAccess, one.GateX, one.GateZ), Is.EqualTo((1, yard, was.LegacyAccess, was.GateX, was.GateZ)));

            FreightEditor.TakeApart(Em, kept);
            List<Entity> two = FreightQueries.All<FreightTerminal>(Em);
            Assert.That(two.Count, Is.EqualTo(2));
            Assert.That(Em.GetComponentData<FreightTerminal>(older).Facility, Is.EqualTo(Entity.Null));
            Assert.That(Em.GetComponentData<FreightTerminal>(older).LegacyAccess, Is.EqualTo(0));
            FreightTerminal back = Em.GetComponentData<FreightTerminal>(two[1]);
            Assert.That((back.Number, back.Facility, back.LegacyAccess, back.GateX, back.GateZ), Is.EqualTo((was.Number, yard, was.LegacyAccess, was.GateX, was.GateZ)));
            Assert.That(FreightQueries.TerminalOf(Em, park), Is.EqualTo(older));
            Assert.That(FreightQueries.TerminalOf(Em, Only<TerminalPart>()), Is.EqualTo(two[1]));
        }

        /// <summary>The gauge and train the player gave an old yard that went with its terminal are there again after the undo.</summary>
        [Test]
        public void AnOldYardThatWentComesBackAsThePlayerSetIt()
        {
            Entity first = Yard(Shed);
            Do(new ConvertYardCommand(YardAt));
            Entity older = Only<FreightTerminal>();
            Entity second = Em.CreateEntity(typeof(TransportFacility));
            Em.SetComponentData(second, new TransportFacility { Type = new FixedString64Bytes(Shed), Position = YardAt + new float3(0f, 0f, 900f), Yaw = 0.4f });
            PersistentIds.Assign(Em, second);
            Do(new ConvertYardCommand(YardAt + new float3(0f, 0f, 900f)));
            Entity younger = FreightQueries.All<FreightTerminal>(Em)[1];
            ulong id = PersistentIds.Of(Em, second);
            Em.AddComponentData(second, new FreightYardTrack { GaugeMm = 1_668, ThirdRail = true });
            Em.AddComponentData(second, new FreightYardTrain { Locomotive = "a:loco", Wagons = "a:wagon" });

            byte[] kept = FreightEditor.Join(Em, new List<Entity> { older, younger });
            Assert.That(Em.Exists(second), Is.False);
            FreightEditor.TakeApart(Em, kept);
            Entity back = FreightQueries.ById<TransportFacility>(Em, (long)id);
            Assert.That(back, Is.Not.EqualTo(Entity.Null));
            FreightYardTrack track = Em.GetComponentData<FreightYardTrack>(back);
            FreightYardTrain train = Em.GetComponentData<FreightYardTrain>(back);
            Assert.That((track.GaugeMm, track.Wired, track.ThirdRail), Is.EqualTo((1_668, false, true)));
            Assert.That((train.Locomotive.ToString(), train.Wagons.ToString()), Is.EqualTo(("a:loco", "a:wagon")));
            Assert.That(Em.GetComponentData<FreightTerminal>(older).Facility, Is.EqualTo(first));
        }

        /// <summary>Two joins undone out of turn: the old yard goes back to the terminal made from it, and the one between does not get it too.</summary>
        [Test]
        public void NoTwoTerminalsHaveOneOldYard()
        {
            Entity Lone(float x)
            {
                Entity e = FreightEditor.NewTerminal(Em, 0);
                FreightEditor.AddStorage(Em, new FreightStorage { Kind = FreightStorageKind.LorryPark, Terminal = e, Centre = new float2(x, 900f), Size = new float2(20f, 20f) });
                return e;
            }

            Entity oldest = Lone(900f), middle = Lone(1_100f);
            Entity yard = Yard(Shed);
            Do(new ConvertYardCommand(YardAt));
            Entity converted = FreightQueries.All<FreightTerminal>(Em)[2];
            byte[] one = FreightEditor.Join(Em, new List<Entity> { middle, converted });
            byte[] two = FreightEditor.Join(Em, new List<Entity> { oldest, middle });
            FreightEditor.TakeApart(Em, one);
            FreightEditor.TakeApart(Em, two);

            List<Entity> all = FreightQueries.All<FreightTerminal>(Em);
            Assert.That(all.Select(e => Em.GetComponentData<FreightTerminal>(e).Number), Is.EqualTo(new[] { 1, 2, 3 }));
            Assert.That(all.Select(e => Em.GetComponentData<FreightTerminal>(e).Facility), Is.EqualTo(new[] { Entity.Null, Entity.Null, yard }));
        }

        [Test]
        public void ItsLastPartTakesTheOldYardAlong()
        {
            Entity yard = Yard(Shed);
            Do(new ConvertYardCommand(YardAt));
            foreach (Entity e in FreightQueries.All<LoadingPlace>(Em)) FreightEditor.Remove(Em, e);
            foreach (Entity e in FreightQueries.All<FreightStorage>(Em)) FreightEditor.Remove(Em, e);
            Assert.That(Em.Exists(yard), Is.True);
            FreightEditor.Remove(Em, Only<TerminalPart>());
            Assert.That(FreightQueries.Any(Em), Is.False);
            Assert.That(Em.Exists(yard), Is.False, "else it would be an old yard again");
        }

        [Test]
        public void AYardTakenAwayTakesItsPartsAndLeavesWhatWasDrawnSince()
        {
            Entity yard = Yard(Shed);
            Do(new ConvertYardCommand(YardAt));
            Entity terminal = Only<FreightTerminal>();
            Entity drawn = FreightEditor.AddStorage(Em, new FreightStorage { Kind = FreightStorageKind.Stockpile, Terminal = terminal, Centre = YardAt.xz + 60f, Size = new float2(20f, 20f) });
            uint roads = uint.MaxValue, transport = uint.MaxValue;
            int terminals = -1;
            ulong tracks = 0;
            FreightTerminalSystem.Follow(Em, ref roads, ref transport, ref terminals, ref tracks);
            Assert.That(FreightQueries.All<LoadingPlace>(Em), Is.Not.Empty);

            TransportEditor.Remove(Em, yard);
            FreightTerminalSystem.Follow(Em, ref roads, ref transport, ref terminals, ref tracks);
            Assert.That(FreightQueries.All<LoadingPlace>(Em), Is.Empty);
            Assert.That(Only<FreightStorage>(), Is.EqualTo(drawn));
            Assert.That(Em.GetComponentData<FreightTerminal>(terminal).Facility, Is.EqualTo(Entity.Null));
            Assert.That(Em.GetComponentData<FreightTerminal>(terminal).LegacyAccess, Is.Zero);
        }

        // ---- ready-made terminals ---------------------------------------------------------------

        void RoadInFront() => Assert.That(RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(YardAt + new float3(-250f, 0f, -110f), YardAt + new float3(250f, 0f, -110f)), TerraformContext.ScenarioEditor, out _), Is.GreaterThan(0));

        [TestCase(Sidings)]
        [TestCase(Shed)]
        public void AReadyMadeTerminalCostsWhatItShowedAndIsOneUndo(string id)
        {
            RoadInFront();
            // The shed is shallower than the sidings: nearer the road.
            float2 at = YardAt.xz - (id == Shed ? new float2(0f, 35f) : float2.zero);
            PresetOffer offer = FreightQueries.CheckPreset(Em, id, at, 0f, TerraformContext.Game);
            Assert.That(offer.Allowed, Is.True, offer.Reason);
            IReadOnlyList<DeclaredPart> parts = TerminalLayouts.Preset(TransportCatalog.Type(id));
            FreightPlaceRules rules = FreightPlaceRules.Current;
            Assert.That(offer.Parts.Count, Is.EqualTo(parts.Count(p => p.IsGate || rules.Of(p.Place)?.Enabled == true || rules.Of(p.Store)?.Enabled == true)), "all but the kinds not in the game yet");

            MunicipalBudget budget = EconomySession.Start(42, GameCalendar.DefaultStartMs, false).Budget;
            budget.Receive("grants:test", offer.CostCents * 2);
            long had = budget.BalanceCents;
            int roads = FreightQueries.All<RoadSegment>(Em).Count;
            PlaceTerminalPresetCommand command = Do(new PlaceTerminalPresetCommand(id, at, 0f, false));
            Assert.That(command.Reason, Is.Null);
            Assert.That(command.CostCents, Is.EqualTo(offer.CostCents));
            Assert.That(budget.BalanceCents, Is.EqualTo(had - offer.CostCents));
            Assert.That(FreightQueries.All<LoadingPlace>(Em).Count + FreightQueries.All<FreightStorage>(Em).Count + 1, Is.EqualTo(offer.Parts.Count));
            Assert.That(FreightQueries.All<FreightTrack>(Em).Count, Is.EqualTo(offer.Tracks.Plan.Tracks.Count));
            Assert.That(command.Pieces, Is.EqualTo(offer.Parts.Count + offer.Tracks.Plan.Tracks.Count));
            Assert.That(Em.GetComponentData<FreightTerminal>(Only<FreightTerminal>()).Connection, Is.EqualTo(YardConnection.None), "joining the line is the player's");
            Assert.That(Model().NeedsConnection, Is.True);
            Assert.That(Model().Missing, Is.Not.Null, "not open until it is paid for");
            foreach (Entity e in FreightQueries.All<LoadingPlace>(Em))
            {
                LoadingPlace p = Em.GetComponentData<LoadingPlace>(e);
                Assert.That(p.Flags, Is.EqualTo(rules.FlagsOf(p.Kind)), $"{p.Kind}: every mark it can have, dangerous goods too (#1728)");
            }

            foreach (Entity e in FreightQueries.All<FreightStorage>(Em))
            {
                FreightStorage s = Em.GetComponentData<FreightStorage>(e);
                Assert.That(s.Flags, Is.EqualTo(rules.FlagsOf(s.Kind)), s.Kind.ToString());
            }

            using (EntityQuery q = Em.CreateEntityQuery(typeof(Core.SimClock)))
            {
                UndoEntry<ISimCommand> entry = BuildUndo.EntryOf(command, q.GetSingleton<Core.SimClock>().CalendarMs, 1, 0.0);
                Assert.That(entry?.Kind, Is.EqualTo(UndoKind.TerminalPreset));
                Assert.That(entry.Count, Is.EqualTo(command.Pieces));
                Do((UndoBuildCommand)entry.Inverse);
            }

            Assert.That(FreightQueries.Any(Em), Is.False);
            Assert.That(FreightQueries.All<RoadSegment>(Em).Count, Is.EqualTo(roads));
            Assert.That(budget.BalanceCents, Is.EqualTo(had), "all of the price comes back");
        }

        // A good of a mod: its pads and stacks get a zone. One with a house in it goes without the mark, the others keep theirs (#2128).
        [Test]
        public void APartOfAReadyMadeTerminalBesideAHouseGoesWithoutTheDangerousMark()
        {
            RoadInFront();
            GoodsCatalog goods = FreightFixtures.ReadGoods();
            goods.Add(FreightFixtures.Made("batteries", CargoClass.General, UnClass.C9, boxed: true));
            EconomySession.Prepare(goods, null);
            PresetOffer offer = FreightQueries.CheckPreset(Em, Sidings, YardAt.xz, 0f, TerraformContext.Game);
            Assert.That(offer.Allowed, Is.True, offer.Reason);
            PresetOffer.Part stack = offer.Parts.Single(p => p.Declared.Store == FreightStorageKind.ContainerStack), shed = offer.Parts.Single(p => p.Declared.Store == FreightStorageKind.Shed);
            Assert.That(stack.Flags & PlaceFlags.DangerousGoods, Is.Not.EqualTo(PlaceFlags.None));
            Assert.That(stack.Site.Classes, Is.Not.Zero, "the tool draws its zone");
            Assert.That(shed.Flags & PlaceFlags.DangerousGoods, Is.EqualTo(PlaceFlags.None), "it stands at its dock");

            Entity house = Em.CreateEntity(typeof(Core.Zoning.Building));
            float4 b = stack.Ground.Bounds();
            var at = new Core.Zoning.Rect2(new float2(b.x - 3f - 5f, (b.y + b.w) / 2f), new float2(0f, 1f), new float2(5f, 5f));
            Em.SetComponentData(house, new Core.Zoning.Building { Plot = at, Footprint = at, Floors = 2, GroundFloorHeight = 3f, UpperFloorHeight = 3f });
            offer = FreightQueries.CheckPreset(Em, Sidings, YardAt.xz, 0f, TerraformContext.Game);
            Assert.That(offer.Allowed, Is.True, offer.Reason);
            Assert.That(offer.Unmarked, Is.EqualTo(new[] { FreightStorageKinds.Name(FreightStorageKind.ContainerStack) }));
            PresetOffer.Part Of(FreightStorageKind kind) => offer.Parts.Single(p => p.Declared.Store == kind);
            Assert.That(Of(FreightStorageKind.ContainerStack).Flags & PlaceFlags.DangerousGoods, Is.EqualTo(PlaceFlags.None));
            Assert.That(offer.Parts.Single(p => p.Declared.Place == LoadingPlaceKind.ContainerPad).Flags & PlaceFlags.DangerousGoods, Is.Not.EqualTo(PlaceFlags.None));
            Assert.That(Do(new PlaceTerminalPresetCommand(Sidings, YardAt.xz, 0f, false)).Reason, Is.Null);
            foreach (Entity e in FreightQueries.All<FreightStorage>(Em))
            {
                FreightStorage built = Em.GetComponentData<FreightStorage>(e);
                Assert.That(built.Flags, Is.EqualTo(offer.Parts.Single(p => p.Declared.Store == built.Kind && p.Declared.Product == built.Product).Flags), $"{built.Kind} {built.Product}: what the tool showed");
            }
        }

        // A tank wagon rack is for dangerous goods with or without a mark: it is refused, and named.
        [Test]
        public void AHouseByTheTankRackRefusesAReadyMadeTerminalAndSaysWhichPart()
        {
            RoadInFront();
            PresetOffer.Part rack = FreightQueries.CheckPreset(Em, Sidings, YardAt.xz, 0f, TerraformContext.Game).Parts.First(p => p.Declared.Place == LoadingPlaceKind.TankRack);
            float4 b = rack.Ground.Bounds();
            Entity house = Em.CreateEntity(typeof(Core.Zoning.Building));
            var at = new Core.Zoning.Rect2(new float2(b.x - 3f - 5f, (b.y + b.w) / 2f), new float2(0f, 1f), new float2(5f, 2f));
            Em.SetComponentData(house, new Core.Zoning.Building { Plot = at, Footprint = at, Floors = 2, GroundFloorHeight = 3f, UpperFloorHeight = 3f });
            PresetOffer offer = FreightQueries.CheckPreset(Em, Sidings, YardAt.xz, 0f, TerraformContext.Game);
            Assert.That((offer.Allowed, offer.Reason, offer.About), Is.EqualTo((false, FreightPlaceRules.TooNearOthers, LoadingPlaceKinds.Name(LoadingPlaceKind.TankRack))));
            Assert.That(offer.Parts.Count(p => p.Verdict == LimitVerdict.Refuse), Is.LessThanOrEqualTo(2), "only the rack and its tank are red");
            Assert.That(Do(new PlaceTerminalPresetCommand(Sidings, YardAt.xz, 0f, false)).Reason, Is.EqualTo(offer.Reason), "the click says the same");
        }

        [Test]
        public void AReadyMadeTerminalNeedsARoadAndRoom()
        {
            PresetOffer offer = FreightQueries.CheckPreset(Em, Shed, YardAt.xz, 0f, TerraformContext.Game);
            Assert.That(offer.Allowed, Is.False, "no road at its gate");
            Assert.That(offer.Reason, Is.EqualTo(FreightQueries.PresetNeedsRoad));
            Assert.That(Do(new PlaceTerminalPresetCommand(Shed, YardAt.xz, 0f, false)).Reason, Is.EqualTo(offer.Reason));
            Assert.That(FreightQueries.Any(Em), Is.False);

            RoadInFront();
            Track(YardAt + new float3(0f, 0f, -60f), YardAt + new float3(0f, 0f, 60f));
            offer = FreightQueries.CheckPreset(Em, Shed, YardAt.xz - new float2(0f, 35f), 0f, TerraformContext.Game);
            Assert.That(offer.Allowed, Is.False, "a track runs through it");
            Assert.That(offer.About, Is.EqualTo(FreightTrackRoles.Name(FreightTrackRole.Loading)), "its track is what meets it");
            Assert.That(FreightQueries.CheckPreset(Em, "bus.depot", YardAt.xz, 0f, TerraformContext.Game).Allowed, Is.False, "not a yard");
        }

        // ---- what the old yard's commands and records do after ------------------------------------

        [Test]
        public void TheOldBuildingIsNotUndoneOnceConverted()
        {
            Entity yard = Yard(Shed);
            NetworkBuilt.Stamp(Em, yard, 5_000_00);
            NetworkBuilt built = NetworkBuilt.Of(Em, yard);
            Do(new ConvertYardCommand(YardAt));
            MunicipalBudget budget = EconomySession.Start(42, GameCalendar.DefaultStartMs, false).Budget;
            long had = budget.BalanceCents;
            UndoBuildCommand undo = Do(UndoBuildCommand.ForPlaces(UndoKind.TransportFacility, built.CalendarMs, 1, new[] { YardAt }));
            Assert.That(undo.Undone, Is.Zero);
            Assert.That(budget.BalanceCents, Is.EqualTo(had), "its price is in its tracks and parts now");
            Assert.That(Em.Exists(yard), Is.True);
            Only<FreightTerminal>();
        }

        [Test]
        public void TheOldYardsCommandsDoNotFindAConvertedOne()
        {
            Entity yard = Yard(Shed);
            Do(new ConvertYardCommand(YardAt));
            Assert.That(Do(new SetFreightYardTrainCommand(YardAt.xz, "a/loco", "a/wagon")).Reason, Is.Not.Null);
            Assert.That(Em.HasComponent<FreightYardTrain>(yard), Is.False);
            Assert.That(Do(new SetFreightYardTrackCommand(YardAt.xz, true, 0, false, false)).Reason, Is.Not.Null);
            RemoveTransportFacilityCommand remove = Do(new RemoveTransportFacilityCommand(YardAt));
            Assert.That(remove.Removed, Is.Null);
            Assert.That(remove.Remake, Is.Null, "nothing to put back as an old yard");
            Assert.That(Em.Exists(yard), Is.True);
            Only<FreightTerminal>();
        }

        [TestCase(Sidings)]
        [TestCase(Shed)]
        public void TheGoodsThatWaitStay(string id)
        {
            const int line = RailFreight.LineNumberBase + 5;
            const long edge = -(1L << 40) - line;
            Entity yard = Yard(id);
            float2 at = Em.GetComponentData<TransportFacility>(yard).LorryGate(TransportCatalog.Type(id));
            var gate = new MapPoint((int)math.round(at.x), (int)math.round(at.y));
            long key = (long)PersistentIds.Of(Em, yard);
            FreightRoute Route(long yardKey, MapPoint yardGate) => new FreightRoute { Line = line, YardKey = yardKey, Yard = yardGate, EdgeKey = edge, Edge = new MapPoint(-4_990, 12), Trains = 2 };
            var book = new RailFreightBook();
            book.SetRoutes(new[] { Route(key, gate) });
            foreach ((string good, StockClass stock, long kg) in new[] { ("textiles", StockClass.Box, 40_000L), ("grain", StockClass.Bulk, 30_000L) })
            {
                book.Consign(new Consignment { Shipment = kg, MassKg = kg, Good = good, Stock = stock, ToFirm = -1, LinkId = 1 << 20, Yard = gate, Line = line, BoardKey = key, AlightKey = edge });
            }

            Do(new ConvertYardCommand(YardAt));
            TerminalModel now = Model();
            book.SetRoutes(new[] { Route(now.Key, now.Gate) });
            Assert.That(book.Waiting.Count, Is.EqualTo(2));
            Assert.That(book.WaitingKg(line, now.Key, StockClass.Box), Is.EqualTo(40_000));
            Assert.That(book.WaitingKg(line, now.Key, StockClass.Bulk), Is.EqualTo(30_000));
        }

        [TestCase(Sidings)]
        [TestCase(Shed)]
        public void ItsBillIsTheOldYardsAndThatOfWhatIsBuilt(string id)
        {
            Entity yard = Yard(id);
            ConversionPreview said = YardConversion.Preview(Em, yard, out string reason);
            Assert.That(said, Is.Not.Null, reason);
            TransportFacility f = Em.GetComponentData<TransportFacility>(yard);
            Assert.That(said.YearlyBillBefore, Is.EqualTo(TransportRules.Current.MonthlyUpkeepCents(TransportCatalog.Type(id), f.Levels) * 12));
            Do(new ConvertYardCommand(YardAt));

            FreightTerminalStaff.Clear();
            try
            {
                FreightTerminalStaff.Refresh(Em, null);
                FreightStaffEntry entry = FreightTerminalStaff.Of(Only<FreightTerminal>());
                Assert.That(entry, Is.Not.Null);
                // The laid track may be a centimetre off the declared one: a cent a part at most.
                Assert.That(entry.UpkeepCentsPerYear, Is.EqualTo(said.YearlyBillAfter).Within(TerminalLayouts.Of(TransportCatalog.Type(id)).Count), "what it said is what is charged");
                Assert.That(entry.UpkeepCentsPerYear, Is.GreaterThan(0));
                Assert.That(FreightTerminalStaff.ReplacedMonthlyCents(Em) * 12, Is.EqualTo(said.YearlyBillBefore), "in place of the old flat sum");
            }
            finally
            {
                FreightTerminalStaff.Clear();
            }
        }

        [TestCase(Sidings)]
        [TestCase(Shed)]
        public void ItsTrainsStopOnTheOldLineUntilItsOwnTracksReachOne(string id)
        {
            // A running line along its front, in reach of the yard's middle, where the yard's trains stopped.
            Yard(id, 0f);
            float at = YardAt.z + 16f;
            Assert.That(at - YardAt.z, Is.LessThan(BusService.StopReach));
            Track(new float3(YardAt.x - 300f, 0f, at), new float3(YardAt.x + 300f, 0f, at));
            Do(new ConvertYardCommand(YardAt));
            TerminalModel now = Model();
            Assert.That(now.HasStop, Is.True);
            Assert.That(now.StopZ, Is.EqualTo(at).Within(0.02f), "on the line, not on its own new sidings, which are nearer and lead nowhere");
            Assert.That(now.StopX, Is.EqualTo(YardAt.x).Within(0.5f));
        }
    }
}
