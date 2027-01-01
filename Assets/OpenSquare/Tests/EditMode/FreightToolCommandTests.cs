using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Presentation.Transport;
using OpenSquare.Simulation.Freight;
using OpenSquare.Simulation.Roads;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The freight tools (#1363): what the cursor showed is what the command charges, a refusal sends nothing, and drags end
    /// where they snap.
    /// </summary>
    public class FreightToolCommandTests
    {
        const long Rich = 1_000_000_000_00;

        World m_World;
        bool m_Editor;
        MunicipalBudget m_Budget;
        FreightToolDraft m_Draft;

        EntityManager Em => m_World.EntityManager;

        [SetUp]
        public void SetUp()
        {
            m_World = new World("freight tools");
            Entity clock = Em.CreateEntity(typeof(Core.SimClock));
            Em.SetComponentData(clock, Core.SimClock.Create(1, GameCalendar.DefaultStartMs));
            m_Editor = Core.GameSession.IsScenarioEditor;
            Core.GameSession.IsScenarioEditor = false;
            FreightFixtures.ResetRules();
            EconomySession.Prepare(FreightFixtures.Goods, new FixedFiscalRules());
            m_Budget = EconomySession.Start(42, GameCalendar.DefaultStartMs, false).Budget;
            m_Budget.Receive("grants:test", Rich);
            m_Draft = new FreightToolDraft();
        }

        [TearDown]
        public void TearDown()
        {
            Core.GameSession.IsScenarioEditor = m_Editor;
            EconomySession.Reset();
            m_World.Dispose();
        }

        Entity Track(float z = 0f)
        {
            CrossSection section = RoadPresets.Get(RailPresets.Compose(RailKind.Heavy, 1, Electrification.None, RailRules.Current).Id).Clone();
            section.SpeedLimit = 40f / 3.6f;
            Assert.That(RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(0f, 0f, z), new float3(600f, 0f, z)), section, TerraformContext.ScenarioEditor, out _), Is.GreaterThan(0));
            return RoadNetworkEditor.FindSegment(Em, new float3(375f, 0f, z), RoadSpec.SnapRadius, out _);
        }

        void Street(float z = 340f, float to = 400f) => Assert.That(RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(0f, 0f, z), new float3(to, 0f, z)),
            RoadPresets.Get(RoadPresets.LocalStreet), TerraformContext.ScenarioEditor, out _), Is.GreaterThan(0));

        static float3 At(float x, float z) => new float3(x, 0f, z);

        ISimCommand Drag(float3 from, float3 to)
        {
            Assert.That(m_Draft.Press(Em, from, out string refused), Is.Null, refused);
            m_Draft.Look(Em, to);
            return m_Draft.Release(Em, to, out _);
        }

        // Applies what the tool sent and checks the budget paid what the cursor showed.
        T Paid<T>(ISimCommand sent) where T : class, ISimCommand
        {
            FreightToolOffer offer = m_Draft.Offer;
            Assert.That(offer, Is.Not.Null);
            Assert.That(offer.Allowed, Is.True, offer.Reason);
            Assert.That(sent, Is.TypeOf<T>());
            Assert.That((sent as IValidatedCommand)?.Validate(), Is.Null);
            long before = m_Budget.BalanceCents;
            sent.Apply(Em, 1);
            Assert.That(before - m_Budget.BalanceCents, Is.EqualTo(offer.CostCents), "what the cursor showed");
            return (T)sent;
        }

        LoadingPlace DrawPad(float from = 300f, float to = 440f)
        {
            m_Draft.SetMode(FreightToolMode.Place);
            m_Draft.Kind = LoadingPlaceKind.ContainerPad;
            Assert.That(Paid<DrawLoadingPlaceCommand>(Drag(At(from, 12f), At(to, 12f))).Reason, Is.Null);
            return Em.GetComponentData<LoadingPlace>(Only<LoadingPlace>());
        }

        Entity Only<T>() where T : unmanaged, IComponentData
        {
            List<Entity> all = FreightQueries.All<T>(Em);
            Assert.That(all.Count, Is.EqualTo(1), typeof(T).Name);
            return all[0];
        }

        /// <summary>A terminal at the end of an electrified single track, and a second one beside that track nearer the map's edge, which every train of the first passes.</summary>
        [Test]
        public void ThePointerSaysThatTrainsWaitUnderWiresToo()
        {
            MapSession.Open(new TerrainMap(MapDefinition.Create(8000f, 8000f, 8f), new FlatHeightSource(0f)), "A single track to the edge");
            try
            {
                Lay(Bezier3.Line(At(0f, -3992f), At(0f, -2500f)));
                Lay(Bezier3.Line(At(0f, -2500f), At(0f, -450f)));
                Lay(Bezier3.FromQuadratic(At(0f, -1400f), At(12f, -1292f), At(12f, -1232f)));
                Lay(Bezier3.Line(At(12f, -1232f), At(12f, -450f)));
                m_Draft.SetMode(FreightToolMode.Place);
                m_Draft.Kind = LoadingPlaceKind.ContainerPad;
                Assert.That(Paid<DrawLoadingPlaceCommand>(Drag(At(-9f, -560f), At(-9f, -470f))).Reason, Is.Null);
                Assert.That(Paid<DrawLoadingPlaceCommand>(Drag(At(21f, -560f), At(21f, -470f))).Reason, Is.Null);
                Assert.That(FreightQueries.TryModel(Em, Only<FreightTerminal>(), out TerminalModel first), Is.True);
                Assert.That(first.BlocksLine, Is.False, "each stands beside the other's way");

                m_Draft.Look(Em, At(-9f, -3500f));
                Assert.That(m_Draft.Offer.Allowed, Is.True, m_Draft.Offer.Reason);
                Assert.That(m_Draft.Offer.Said().Split('\n'), Is.EqualTo(new[] { LoadingPlaceChecks.UnderWires, LoadingPlaceChecks.OnRunningLine }), "both, by the pointer");
                ISimCommand pad = Drag(At(-9f, -3550f), At(-9f, -3450f));
                Assert.That(m_Draft.Offer.Said(), Does.Contain(LoadingPlaceChecks.OnRunningLine), "and as it is drawn");
                Assert.That(Paid<DrawLoadingPlaceCommand>(pad).Reason, Is.Null);
                List<Entity> terminals = FreightQueries.All<FreightTerminal>(Em);
                Assert.That(terminals.Count, Is.EqualTo(2));
                foreach (Entity t in terminals)
                {
                    Assert.That(FreightQueries.TryModel(Em, t, out TerminalModel model), Is.True);
                    Assert.That(model.BlocksLine, Is.EqualTo(model.Number == 2), $"the card of terminal {model.Number}");
                }
            }
            finally
            {
                MapSession.Close();
            }

            void Lay(Bezier3 curve) => Assert.That(RoadNetworkEditor.BuildRoad(Em, curve, RoadPresets.Get(RailPresets.Compose(RailKind.Commuter, 1, Electrification.Overhead, RailRules.Current).Id),
                TerraformContext.ScenarioEditor, out _), Is.GreaterThan(0));
        }

        /// <summary>A part within reach of two terminals makes them one (#2123), and the cursor names the one that stays.</summary>
        [Test]
        public void ThePointerSaysWhichTerminalsBecomeOne()
        {
            foreach (float z in new[] { 100f, 180f })
            {
                var park = new PlaceFreightStorageCommand(new float2(300f, z), new float2(20f, 20f), 0f, FreightStorageKind.LorryPark, 0, TankProduct.None, PlaceFlags.None);
                park.Apply(Em, 1);
                Assert.That(park.Reason, Is.Null);
            }

            List<Entity> terminals = FreightQueries.All<FreightTerminal>(Em);
            Assert.That(terminals.Count, Is.EqualTo(2));
            m_Draft.SetMode(FreightToolMode.Storage);
            m_Draft.Store = FreightStorageKind.LorryPark;
            string note = FreightToolText.Joins(2, FreightQueries.NameOf(Em.GetComponentData<FreightTerminal>(terminals[0])));
            m_Draft.Look(Em, At(300f, 30f));
            Assert.That(m_Draft.Offer.Note.Contains(note), Is.False, "near one only");
            ISimCommand between = Drag(At(292f, 132f), At(308f, 148f));
            Assert.That(m_Draft.Offer.Note, Does.Contain(note));
            Assert.That(Paid<PlaceFreightStorageCommand>(between).Reason, Is.Null);
            Only<FreightTerminal>();
        }

        [Test]
        public void AYardCostsWhatTheCursorShowed()
        {
            m_Draft.SetMode(FreightToolMode.Yard);
            m_Draft.SetTracks(3);
            LayYardCommand laid = Paid<LayYardCommand>(Drag(At(0f, 0f), At(500f, 0f)));
            Assert.That(laid.Reason, Is.Null);
            Assert.That(laid.CostCents, Is.GreaterThan(0));
            Assert.That(FreightQueries.All<FreightTrack>(Em).Count, Is.EqualTo(3));
            Assert.That(m_Draft.Busy, Is.False);
        }

        [Test]
        public void ABentYardWaitsForItsThirdClick()
        {
            m_Draft.SetMode(FreightToolMode.Yard);
            m_Draft.Curved = true;
            Assert.That(Drag(At(0f, 0f), At(500f, 0f)), Is.Null);
            Assert.That(m_Draft.Bending, Is.True);
            ISimCommand sent = m_Draft.Press(Em, At(250f, 40f), out _);
            Assert.That(Paid<LayYardCommand>(sent).Reason, Is.Null);
            Assert.That(m_Draft.Bending, Is.False);
        }

        [Test]
        public void ARoleCostsWhatTheCursorShowed()
        {
            Entity segment = Track();
            m_Draft.SetMode(FreightToolMode.Role);
            m_Draft.Role = FreightTrackRole.Loading;
            Assert.That(Paid<SetTrackRoleCommand>(Drag(At(375f, 1f), At(376f, 1f))).Reason, Is.Null);
            Assert.That(FreightQueries.RoleOf(Em, segment), Is.EqualTo(FreightTrackRole.Loading));
            Assert.That(Drag(At(375f, 1f), At(376f, 1f)), Is.Null, "it has that role: the command would refuse");
            Assert.That(m_Draft.Offer.Allowed, Is.True);
        }

        [Test]
        public void ALoadingPlaceCostsWhatTheCursorShowed()
        {
            Track();
            LoadingPlace p = DrawPad();
            Assert.That(p.Kind, Is.EqualTo(LoadingPlaceKind.ContainerPad));
            Assert.That(p.To, Is.GreaterThan(p.From));
        }

        [Test]
        public void AClickBuildsTheGhostShown()
        {
            Track();
            m_Draft.SetMode(FreightToolMode.Place);
            m_Draft.Look(Em, At(375f, 12f));
            var shown = (DrawLoadingPlaceCommand)m_Draft.Command;
            DrawLoadingPlaceCommand sent = Paid<DrawLoadingPlaceCommand>(Drag(At(375f, 12f), At(375f, 12f)));
            Assert.That(sent.Request.From, Is.EqualTo(shown.Request.From).Within(0.01f));
            Assert.That(sent.Request.To, Is.EqualTo(shown.Request.To).Within(0.01f));
        }

        [Test]
        public void AnEndIsDraggedFurther()
        {
            Track();
            LoadingPlace before = DrawPad();
            ISimCommand sent = Drag(At(before.To, 12f), At(before.To + 60f, 12f));
            Assert.That(Paid<ResizeLoadingPlaceCommand>(sent).Reason, Is.Null);
            LoadingPlace after = Em.GetComponentData<LoadingPlace>(Only<LoadingPlace>());
            Assert.That(after.To, Is.GreaterThan(before.To + 1f));
            Assert.That(after.From, Is.EqualTo(before.From).Within(0.05f));
        }

        [Test]
        public void ADockLiesBehindItsStreet()
        {
            Street();
            m_Draft.SetMode(FreightToolMode.Place);
            m_Draft.Kind = LoadingPlaceKind.GoodsDockRoad;
            Assert.That(Paid<DrawLoadingPlaceCommand>(Drag(At(200f, 300f), At(200f, 300f))).Reason, Is.Null);
            LoadingPlace p = Em.GetComponentData<LoadingPlace>(Only<LoadingPlace>());
            Assert.That(p.Centre.y + p.Size.y / 2f, Is.LessThan(340f), "clear of the street");
        }

        [Test]
        public void AStoreAndAGateCostWhatTheCursorShowed()
        {
            Track();
            DrawPad();
            m_Draft.SetMode(FreightToolMode.Storage);
            m_Draft.Store = FreightStorageKind.ContainerStack;
            Assert.That(Paid<PlaceFreightStorageCommand>(Drag(At(320f, 50f), At(360f, 80f))).Reason, Is.Null);
            Only<FreightStorage>();

            m_Draft.SetMode(FreightToolMode.Gate);
            m_Draft.Lanes = 3;
            Assert.That(m_Draft.Press(Em, At(390f, 75f), out string refused), Is.Null, "no road for the lorries");
            Assert.That(refused, Is.Not.Null.And.Not.Empty);
            Street(100f, 600f);
            Assert.That(Paid<PlaceTerminalPartCommand>(m_Draft.Press(Em, At(390f, 75f), out _)).Reason, Is.Null);
            Only<TerminalPart>();
            Assert.That(m_Draft.Terminal, Is.EqualTo(1), "whose points the options change");
            m_Draft.SetMode(FreightToolMode.None);
            Assert.That(m_Draft.Terminal, Is.Zero, "put down, it forgets");
        }

        [Test]
        public void AReadyMadeTerminalCostsWhatTheCursorShowed([Values("rail.freight.sidings", "rail.goods.shed")] string type)
        {
            // Along its lorry gate, 80 m south of the middle at the sidings and 43.5 m at the shed.
            Street(type == "rail.goods.shed" ? 440f : 403f, 900f);
            m_Draft.SetMode(FreightToolMode.Preset);
            m_Draft.Preset = type;
            Assert.That(Paid<PlaceTerminalPresetCommand>(m_Draft.Press(Em, At(500f, 500f), out _)).Reason, Is.Null);
            Only<FreightTerminal>();
            Assert.That(FreightQueries.All<FreightTrack>(Em), Is.Not.Empty);
        }

        [Test]
        public void TheRemoverTakesWhatIsPointedAt()
        {
            Track();
            LoadingPlace p = DrawPad();
            m_Draft.SetMode(FreightToolMode.Remove);
            ISimCommand sent = m_Draft.Press(Em, At((p.From + p.To) / 2f, 12f), out _);
            Assert.That(sent, Is.TypeOf<RemoveLoadingPlaceCommand>());
            sent.Apply(Em, 1);
            Assert.That(FreightQueries.All<LoadingPlace>(Em), Is.Empty);
        }

        [Test]
        public void ARackCostsWhatTheCursorShowedAndHasItsZone([Values(TankProduct.Oil, TankProduct.Chemicals, TankProduct.Food, TankProduct.Gas)] TankProduct product)
        {
            Track();
            m_Draft.SetMode(FreightToolMode.Place);
            m_Draft.Kind = product == TankProduct.Gas ? LoadingPlaceKind.GasRack : LoadingPlaceKind.TankRack;
            if (product != TankProduct.Gas) m_Draft.Tank = product;
            float z = 1.5f + m_Draft.Width / 2f + 1f;
            m_Draft.Look(Em, At(375f, z));
            Assert.That(m_Draft.Zones, Is.Not.Empty, "one for each stretch it is judged by");
            Assert.That(m_Draft.Zones.All(s => s.Classes != 0 == (product != TankProduct.Food)), Is.True, "milk is no danger");
            Assert.That(Paid<DrawLoadingPlaceCommand>(Drag(At(375f, z), At(375f, z))).Reason, Is.Null);
            LoadingPlace p = Em.GetComponentData<LoadingPlace>(Only<LoadingPlace>());
            Assert.That(p.Product, Is.EqualTo(product));
            Assert.That(p.Flags & PlaceFlags.DangerousGoods, Is.EqualTo(PlaceFlags.None), "a rack needs no mark");
        }

        [Test]
        public void ATankCostsWhatTheCursorShowedAndHasItsZone([Values(TankProduct.Oil, TankProduct.Food, TankProduct.Gas)] TankProduct product, [Values(0, 1)] int size)
        {
            m_Draft.SetMode(FreightToolMode.Storage);
            m_Draft.Store = product == TankProduct.Gas ? FreightStorageKind.GasTank : FreightStorageKind.Tank;
            if (product != TankProduct.Gas) m_Draft.Tank = product;
            m_Draft.Step = m_Draft.Steps[size];
            Assert.That(m_Draft.Press(Em, At(300f, 100f), out string refused), Is.Null, refused);
            m_Draft.Look(Em, At(300f, 100f));
            Assert.That(m_Draft.Zones.Count, Is.EqualTo(1));
            Assert.That(m_Draft.Zones[0].Classes != 0, Is.EqualTo(product != TankProduct.Food));
            Assert.That(m_Draft.Zones[0].Kind, Is.EqualTo(HazardSiteKind.Tank));
            Assert.That(Paid<PlaceFreightStorageCommand>(m_Draft.Release(Em, At(300f, 100f), out _)).Reason, Is.Null);
            FreightStorage s = Em.GetComponentData<FreightStorage>(Only<FreightStorage>());
            Assert.That(s.Product, Is.EqualTo(product));
            Assert.That(s.Step, Is.EqualTo(m_Draft.Steps[size]));
        }

        [Test]
        public void TheDangerousMarkIsDrawnWithThePlace()
        {
            Track();
            m_Draft.Set(PlaceFlags.DangerousGoods, true);
            m_Draft.Set(PlaceFlags.DangerousGoods, true);
            Assert.That(DrawPad().Flags & PlaceFlags.DangerousGoods, Is.EqualTo(PlaceFlags.DangerousGoods), "set, not switched");
            int looks = m_Draft.Looks;
            m_Draft.SetMode(FreightToolMode.None);
            Assert.That(m_Draft.Looks, Is.GreaterThan(looks));
            Assert.That(m_Draft.Zones, Is.Empty, "nothing in hand, no zone");
        }

        [Test]
        public void ARefusalSendsNothingAndSaysWhy()
        {
            Track();
            m_Draft.SetMode(FreightToolMode.Storage);
            m_Draft.Store = FreightStorageKind.ContainerStack;
            Assert.That(m_Draft.Press(Em, At(370f, 0f), out _), Is.Null);
            Assert.That(m_Draft.Release(Em, At(370f, 0f), out string refused), Is.Null, "on the track");
            Assert.That(refused, Is.Not.Null.And.Not.Empty);
        }

        [Test]
        public void AYardRunsOnFromAFreeEnd()
        {
            Track();
            RailSnap end = FreightQueries.SnapRail(Em, At(603f, 2f), 5f);
            Assert.That(end.Any && end.FreeEnd, Is.True);
            Assert.That(math.distance(end.At, new float2(600f, 0f)), Is.LessThan(0.1f));
            Assert.That(end.Way.x, Is.GreaterThan(0.99f), "onwards");
        }
    }
}
