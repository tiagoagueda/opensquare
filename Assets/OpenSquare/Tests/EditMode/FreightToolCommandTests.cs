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

        // Ground that rises to the east, so many metres a metre.
        sealed class Rising : IHeightSource
        {
            readonly float m_Grade;

            public Rising(float grade) => m_Grade = grade;

            public void FillTile(in MapDefinition map, TileKey key, float[] heights)
            {
                int step = 1 << key.Level;
                for (int j = 0; j < HeightTile.Size; j++)
                {
                    for (int i = 0; i < HeightTile.Size; i++)
                        heights[(j << HeightTile.Shift) + i] = 50f + m_Grade * (map.Min.x + math.min(((key.X << HeightTile.Shift) + i) * step, map.SamplesX - 1) * map.CellSize);
                }
            }

            public void Dispose()
            {
            }
        }

        void Road(float2 from, float2 to, string preset = RoadPresets.LocalStreet, float2 bow = default)
        {
            float2 a = math.lerp(from, to, 1f / 3f) + bow, b = math.lerp(from, to, 2f / 3f) + bow;
            float3 Ground(float2 p) => new float3(p.x, MapSession.GroundHeight(p.x, p.y), p.y);
            Assert.That(RoadNetworkEditor.BuildRoad(Em, new Bezier3(Ground(from), Ground(a), Ground(b), Ground(to)), RoadPresets.Get(preset), TerraformContext.ScenarioEditor, out _), Is.GreaterThan(0));
        }

        // Puts a ready-made terminal down with one click, and takes it away again.
        PlaceTerminalPresetCommand Click(string type, float2 at, string why)
        {
            m_Draft.SetMode(FreightToolMode.Preset);
            m_Draft.Preset = type;
            ISimCommand sent = m_Draft.Press(Em, At(at.x, at.y), out _);
            Assert.That(m_Draft.Offer.Allowed, Is.True, $"{type} {why}, pointed at {at}: {m_Draft.Offer.Said()}");
            return Paid<PlaceTerminalPresetCommand>(sent);
        }

        void Shown(string type, float2 at, string why)
        {
            m_Draft.SetMode(FreightToolMode.Preset);
            m_Draft.Preset = type;
            m_Draft.Look(Em, At(at.x, at.y));
            Assert.That(m_Draft.Offer.Allowed, Is.True, $"{type} {why}, pointed at {at}: {m_Draft.Offer.Said()}");
        }

        static float DepthOf(string type) => type == "rail.goods.shed" ? 46.5f : 83f;

        // North and south of a street that runs east, east and west of one that runs north, narrow and wide (#2128).
        [Test]
        public void AReadyMadeTerminalTurnsItsGateToTheStreet([Values("rail.freight.sidings", "rail.goods.shed")] string type, [Values(0, 90, 180, 270)] int bearing,
            [Values(RoadPresets.LocalStreet, RoadPresets.Avenue)] string street)
        {
            float2 away = math.round(new float2(math.sin(math.radians(bearing)), math.cos(math.radians(bearing)))), along = new float2(away.y, -away.x), middle = new float2(2000f, 2000f);
            Road(middle - along * 500f, middle + along * 500f, street);
            foreach (float2 off in new[] { float2.zero, new float2(0f, 55f), new float2(0f, -40f), new float2(55f, 0f), new float2(-40f, 40f) })
                Shown(type, middle + away * (DepthOf(type) + 10f + off.y) + along * off.x, $"{bearing} degrees off {street}");
            PlaceTerminalPresetCommand built = Click(type, middle + away * (DepthOf(type) + 30f), "once more");
            Assert.That(built.Reason, Is.Null);
            Assert.That(math.dot(built.At - middle, away), Is.InRange(DepthOf(type), DepthOf(type) + 40f));
        }

        [Test]
        public void AReadyMadeTerminalStandsOffABendAndAtAStreetsEnd([Values("rail.freight.sidings", "rail.goods.shed")] string type, [Values(-60f, 60f)] float bow)
        {
            Road(new float2(1700f, 2000f), new float2(2300f, 2000f), bow: new float2(0f, bow));
            Shown(type, new float2(2000f, 2000f + bow * 0.75f + DepthOf(type) + 20f), "at a bend");
            Shown(type, new float2(2340f, 2000f + DepthOf(type)), "at its end");
            Assert.That(Click(type, new float2(2000f, 2000f + bow * 0.75f - DepthOf(type) - 20f), "on the other side of it").Reason, Is.Null);
        }

        [Test]
        public void AReadyMadeTerminalRunsOnFromATrackWhereItsGateHasARoad([Values("rail.freight.sidings", "rail.goods.shed")] string type)
        {
            // The first track of each, 10 m further off the street than the terminal would stand by itself.
            float half = type == "rail.goods.shed" ? 65f : 165f, z = type == "rail.goods.shed" ? 40f : 60f;
            Street(0f, 2000f);
            Track(DepthOf(type) + 20f + z);   // ends at x = 600
            PlaceTerminalPresetCommand built = Click(type, new float2(600f + half + 20f, DepthOf(type) + 40f), "at a track's end");
            Assert.That(built.Reason, Is.Null);
            Assert.That(FreightQueries.SnapRail(Em, At(600f, DepthOf(type) + 20f + z), 5f).FreeEnd, Is.False, "it runs on from there");
        }

        [Test]
        public void AReadyMadeTerminalStandsOnAGentleSlope([Values("rail.freight.sidings", "rail.goods.shed")] string type, [Values(0f, 90f)] float bearing)
        {
            MapSession.Open(new TerrainMap(MapDefinition.Create(8000f, 8000f, 8f), new Rising(0.005f)), "A slope");
            try
            {
                float2 along = bearing == 0f ? new float2(1f, 0f) : new float2(0f, 1f), away = new float2(-along.y, along.x);
                Road(-500f * along, 500f * along);
                Shown(type, away * (DepthOf(type) + 40f), "above a street");
                Shown(type, -away * (DepthOf(type) + 40f), "below it");
            }
            finally
            {
                MapSession.Close();
            }
        }

        [Test]
        public void AReadyMadeTerminalBesideAnotherStaysOneOfItsOwn([Values("rail.freight.sidings", "rail.goods.shed")] string type)
        {
            Street(0f, 3000f);
            float wide = type == "rail.goods.shed" ? 160f : 330f;
            Assert.That(Click(type, new float2(1000f, DepthOf(type) + 10f), "first").Reason, Is.Null);
            Assert.That(Click(type, new float2(1000f + wide - 20f, DepthOf(type) + 10f), "beside it").Reason, Is.Null);
            Assert.That(FreightQueries.All<FreightTerminal>(Em).Count, Is.EqualTo(2), "each has all it needs");
            Assert.That(m_Draft.Offer.Note, Does.Not.Contain("into one"));
        }

        [Test]
        public void TheTurnKeyTurnsAReadyMadeTerminalFromTheStreet()
        {
            Street(0f, 2000f);
            m_Draft.SetMode(FreightToolMode.Preset);
            m_Draft.Preset = "rail.goods.shed";
            (float2 _, float yaw) = FreightQueries.PresetAt(Em, m_Draft.Preset, new float2(1000f, 80f));
            m_Draft.Rotate(1);
            var at = new float2(1000f, 80f);
            m_Draft.Look(Em, At(at.x, at.y));
            var turned = (PlaceTerminalPresetCommand)m_Draft.Command;
            Assert.That(turned.Yaw, Is.EqualTo(yaw + FreightToolDraft.TurnStep).Within(0.1f));
            Assert.That(turned.At, Is.EqualTo(at), "where the pointer is");
            for (int i = 1; i < 12; i++) m_Draft.Rotate(1);
            m_Draft.Look(Em, At(at.x, at.y));
            Assert.That(m_Draft.Offer.Allowed, Is.False, "its gate looks away from the street");
            Assert.That(m_Draft.Offer.Reason, Is.EqualTo(FreightQueries.PresetNeedsRoad));
        }

        /// <summary>Turned it does not swing with the pointer: a street that runs the other way comes near, and it keeps its bearing.</summary>
        [Test]
        public void ATurnedTerminalKeepsItsBearing()
        {
            Street(0f, 2000f);
            Road(new float2(1400f, 100f), new float2(1400f, 900f));
            m_Draft.SetMode(FreightToolMode.Preset);
            m_Draft.Preset = "rail.goods.shed";
            PlaceTerminalPresetCommand Look(float x, float z)
            {
                m_Draft.Look(Em, At(x, z));
                return (PlaceTerminalPresetCommand)m_Draft.Command;
            }

            PlaceTerminalPresetCommand shown = Look(1000f, 90f);
            m_Draft.Rotate(1);
            PlaceTerminalPresetCommand turned = Look(1000f, 90f);
            Assert.That(turned.At, Is.EqualTo(shown.At), "it turns where it stands");
            Assert.That(turned.Yaw, Is.EqualTo(shown.Yaw + FreightToolDraft.TurnStep).Within(0.1f));
            PlaceTerminalPresetCommand moved = Look(1330f, 500f);
            Assert.That(moved.At, Is.EqualTo(new float2(1330f, 500f)), "where the pointer is");
            Assert.That(moved.Yaw, Is.EqualTo(turned.Yaw));
            Assert.That(Look(1000f, 90f).At, Is.EqualTo(new float2(1000f, 90f)), "and not back");
            m_Draft.Rotate(-1);
            Assert.That(Look(1330f, 500f).Yaw, Is.Not.EqualTo(shown.Yaw).Within(1f), "its gate to the other street again");
        }

        /// <summary>Lorries do not drive on paths: they turn no gate to them, are in the way, and a gate before one has no road.</summary>
        [Test]
        public void APathIsNoRoadForAGate([Values(RoadPresets.Footpath, RoadPresets.PedestrianStreet, RoadPresets.CycleTrack)] string path)
        {
            Road(new float2(500f, 1000f), new float2(1500f, 1000f), path);
            m_Draft.SetMode(FreightToolMode.Preset);
            m_Draft.Preset = "rail.goods.shed";
            m_Draft.Look(Em, At(1000f, 1000f + DepthOf(m_Draft.Preset) + 10f));
            Assert.That(m_Draft.Offer.Reason, Is.EqualTo(FreightQueries.PresetNeedsRoad));
            Assert.That(FreightQueries.CheckGate(Em, new float2(1000f, 1015f), 180f, 2).Reason, Is.EqualTo(LoadingPlaceChecks.NoRoad));
            Assert.That(FreightQueries.FrontAt(Em, new float2(1000f, 1015f), out _), Is.False);

            // With a street on the other side of the path the gate is still served, and the ready-made one comes to stand beside the street.
            Road(new float2(500f, 980f), new float2(1500f, 980f));
            Assert.That(FreightQueries.CheckGate(Em, new float2(1000f, 1015f), 180f, 2).Reason, Is.Not.EqualTo(LoadingPlaceChecks.NoRoad));
            Shown(m_Draft.Preset, new float2(1000f, 980f - DepthOf(m_Draft.Preset) - 10f), "on the street's side");
        }

        /// <summary>A track's end attracts it only if a yard's track may run on from there: of its gauge and a kind its trains run on, with or without wires.</summary>
        [Test]
        public void OnlyATrackItCanRunOnFromAttractsIt([Values("its own", "wires", "metre gauge", "maglev")] string what)
        {
            const string type = "rail.goods.shed";
            RailKind kind = what == "maglev" ? RailKind.Maglev : RailKind.Heavy;
            Electrification power = what == "its own" || what == "metre gauge" ? Electrification.None : Electrification.Overhead;
            RailCrossSection rail = what == "maglev" ? RailPresets.Get(RailPresets.DefaultId(kind, 1, Electrification.None, RailRules.Current))
                : RailPresets.Compose(kind, 1, power, RailRules.Current, what == "metre gauge" ? 1_000 : TrackGauges.Unset);
            float z = DepthOf(type) + 60f;
            Street(0f, 2000f);
            Assert.That(RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(0f, 0f, z), new float3(600f, 0f, z)), RoadPresets.Get(rail.Id).Clone(), TerraformContext.ScenarioEditor, out _), Is.GreaterThan(0));
            m_Draft.SetMode(FreightToolMode.Preset);
            m_Draft.Preset = type;
            m_Draft.Look(Em, At(685f, DepthOf(type) + 40f));
            bool runsOn = false;
            foreach (YardTrackPlan t in FreightQueries.CheckPreset(Em, type, ((PlaceTerminalPresetCommand)m_Draft.Command).At, ((PlaceTerminalPresetCommand)m_Draft.Command).Yaw, TerraformContext.ScenarioEditor).Tracks.Plan.Tracks)
            {
                runsOn |= math.min(math.distance(t.Curve.A.xz, new float2(600f, z)), math.distance(t.Curve.D.xz, new float2(600f, z))) < 1f;
            }

            Assert.That(runsOn, Is.EqualTo(what == "its own" || what == "wires"));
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
