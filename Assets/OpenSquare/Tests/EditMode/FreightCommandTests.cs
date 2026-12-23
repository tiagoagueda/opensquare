using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Undo;
using OpenSquare.Simulation.Freight;
using OpenSquare.Simulation.Roads;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The freight terminal commands (#1363): each charges what the cursor showed and nothing in the scenario editor, is one
    /// undo that gives the price back, and a role is paid once a track. What is drawn near a terminal joins it.
    /// </summary>
    public class FreightCommandTests
    {
        const long Rich = 1_000_000_000_00;
        static readonly float3 OnTrack = new float3(375f, 0f, 0f);

        World m_World;
        bool m_Editor;

        EntityManager Em => m_World.EntityManager;

        [SetUp]
        public void SetUp()
        {
            m_World = new World("freight commands");
            Entity clock = Em.CreateEntity(typeof(Core.SimClock));
            Em.SetComponentData(clock, Core.SimClock.Create(1, GameCalendar.DefaultStartMs));
            m_Editor = Core.GameSession.IsScenarioEditor;
            Core.GameSession.IsScenarioEditor = false;
            FreightFixtures.ResetRules();
        }

        [TearDown]
        public void TearDown()
        {
            Core.GameSession.IsScenarioEditor = m_Editor;
            EconomySession.Reset();
            m_World.Dispose();
        }

        long Now
        {
            get
            {
                using EntityQuery q = Em.CreateEntityQuery(typeof(Core.SimClock));
                return q.GetSingleton<Core.SimClock>().CalendarMs;
            }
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

        Entity Track(float z = 0f)
        {
            CrossSection section = RoadPresets.Get(RailPresets.Compose(RailKind.Heavy, 1, Electrification.None, RailRules.Current).Id).Clone();
            section.SpeedLimit = 40f / 3.6f;
            Assert.That(RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(0f, 0f, z), new float3(600f, 0f, z)), section, TerraformContext.ScenarioEditor, out _), Is.GreaterThan(0));
            return RoadNetworkEditor.FindSegment(Em, new float3(375f, 0f, z), RoadSpec.SnapRadius, out _);
        }

        static DrawLoadingPlaceCommand Pad(sbyte side = -1, float from = 300f, float to = 450f, float width = 20f) =>
            new DrawLoadingPlaceCommand(OnTrack, from, to, side, width, LoadingPlaceKind.ContainerPad, PlaceFlags.None, TankProduct.None);

        T Do<T>(T command) where T : ISimCommand
        {
            Assert.That((command as IValidatedCommand)?.Validate(), Is.Null);
            command.Apply(Em, 1);
            return command;
        }

        UndoBuildCommand Undo(ISimCommand command, UndoKind kind)
        {
            UndoEntry<ISimCommand> entry = BuildUndo.EntryOf(command, Now, 1, 0.0);
            Assert.That(entry, Is.Not.Null, "it can be undone");
            Assert.That(entry.Kind, Is.EqualTo(kind));
            return Do((UndoBuildCommand)entry.Inverse);
        }

        Entity Only<T>() where T : unmanaged, IComponentData
        {
            List<Entity> all = FreightQueries.All<T>(Em);
            Assert.That(all.Count, Is.EqualTo(1), typeof(T).Name);
            return all[0];
        }

        [Test]
        public void ALoadingPlaceCostsWhatTheCursorShowedAndMakesATerminal()
        {
            Entity segment = Track();
            LoadingPlacePlan plan = FreightQueries.Check(Em, segment, Pad().Request);
            Assert.That(plan.Allowed, Is.True, plan.Reason);
            Assert.That(plan.CostCents, Is.EqualTo(FreightPartCosts.Marked(FreightQueries.ValueOf(plan), false) + FreightPartChecks.ConnectionCents(YardConnection.GroundFrame)),
                "the place and the points to the line");

            MunicipalBudget budget = BudgetOf(plan.CostCents - 1);
            DrawLoadingPlaceCommand refused = Do(Pad());
            Assert.That(refused.Reason, Is.Not.Null, "a cent short");
            Assert.That(FreightQueries.Any(Em), Is.False);

            budget.Receive("grants:test", 1);
            DrawLoadingPlaceCommand built = Do(Pad());
            Assert.That(built.Reason, Is.Null);
            Assert.That(built.CostCents, Is.EqualTo(plan.CostCents));
            Assert.That(budget.BalanceCents, Is.Zero);
            FreightTerminal terminal = Em.GetComponentData<FreightTerminal>(Only<FreightTerminal>());
            Assert.That(terminal.Number, Is.EqualTo(1));
            Assert.That(terminal.Connection, Is.EqualTo(YardConnection.GroundFrame));
            Assert.That(FreightQueries.RoleOf(Em, segment), Is.EqualTo(FreightTrackRole.Loading), "ordinary track became a loading track");
        }

        [Test]
        public void TheScenarioEditorBuildsForNothing()
        {
            Track();
            MunicipalBudget budget = BudgetOf(0);
            var command = Do(new DrawLoadingPlaceCommand(LoadingHost.Track, OnTrack, 300f, 450f, -1, 20f, default, default, 0f, LoadingPlaceKind.ContainerPad, PlaceFlags.None, TankProduct.None, editor: true));
            Assert.That(command.Reason, Is.Null);
            Assert.That(command.CostCents, Is.Zero);
            Assert.That(budget.BalanceCents, Is.Zero);
            Only<LoadingPlace>();
        }

        [Test]
        public void ASecondPlaceJoinsTheTerminalAndOnlyOnTheFreeSide()
        {
            Entity segment = Track();
            BudgetOf(Rich);
            Do(Pad());
            Assert.That(Do(Pad(from: 340f, to: 500f)).Reason, Is.EqualTo(FreightQueries.PlaceThere));
            DrawLoadingPlaceCommand across = Do(Pad(side: 1));
            Assert.That(across.Reason, Is.Null);
            Only<FreightTerminal>();
            Assert.That(FreightQueries.All<LoadingPlace>(Em).Count, Is.EqualTo(2));
            Assert.That(across.CostCents, Is.LessThan(FreightPartCosts.Marked(FreightPartCosts.Current.PlaceCents(LoadingPlaceKind.ContainerPad, 150f, 20f, 1), false) +
                                                      FreightPartChecks.ConnectionCents(YardConnection.GroundFrame)), "the terminal has its connection");
            Assert.That(FreightQueries.LoadingTracksWith(Em, segment), Is.EqualTo(1));
        }

        [Test]
        public void ADragIsOneUndoThatTakesAllOfItBack()
        {
            Entity segment = Track();
            MunicipalBudget budget = BudgetOf(Rich);
            DrawLoadingPlaceCommand draw = Do(Pad());
            Assert.That(draw.Reason, Is.Null);
            UndoBuildCommand undo = Undo(draw, UndoKind.LoadingPlace);
            Assert.That(undo.Undone, Is.EqualTo(1), undo.Reason);
            Assert.That(undo.RefundCents, Is.EqualTo(draw.CostCents));
            Assert.That(budget.BalanceCents, Is.EqualTo(Rich));
            Assert.That(FreightQueries.Any(Em), Is.False, "the terminal had nothing else");
            Assert.That(FreightQueries.RoleOf(Em, segment), Is.EqualTo(FreightTrackRole.None), "the track is ordinary again");
        }

        [Test]
        public void AnotherPlaceKeepsTheTrackAndTheConnectionWhenTheFirstIsUndone()
        {
            Entity segment = Track();
            BudgetOf(Rich);
            DrawLoadingPlaceCommand first = Do(Pad());
            Do(Pad(side: 1));
            // Two of the same moment: the undo takes the one at its point.
            UndoBuildCommand undo = Undo(first, UndoKind.LoadingPlace);
            Assert.That(undo.Undone, Is.EqualTo(1), undo.Reason);
            Assert.That(undo.RefundCents, Is.EqualTo(first.CostCents - FreightPartChecks.ConnectionCents(YardConnection.GroundFrame)));
            Assert.That(Em.GetComponentData<LoadingPlace>(Only<LoadingPlace>()).Side, Is.EqualTo(1));
            Assert.That(Em.GetComponentData<FreightTerminal>(Only<FreightTerminal>()).Connection, Is.EqualTo(YardConnection.GroundFrame));
            Assert.That(FreightQueries.RoleOf(Em, segment), Is.EqualTo(FreightTrackRole.Loading));
        }

        [Test]
        public void AResizeCostsWhatItAddsAndItsUndoPutsItBack()
        {
            Entity segment = Track();
            MunicipalBudget budget = BudgetOf(Rich);
            Do(Pad());
            Entity place = Only<LoadingPlace>();
            LoadingPlace before = Em.GetComponentData<LoadingPlace>(place);
            long balance = budget.BalanceCents;
            LoadingPlacePlan plan = FreightQueries.CheckResize(Em, place, 300f, 500f, 20f);
            Assert.That(plan.Allowed, Is.True, plan.Reason);
            Assert.That(plan.CostCents, Is.GreaterThan(0));

            ResizeLoadingPlaceCommand resize = Do(new ResizeLoadingPlaceCommand(FreightQueries.Middle(Em, place), 300f, 500f, 20f));
            Assert.That(resize.Reason, Is.Null);
            Assert.That(resize.CostCents, Is.EqualTo(plan.CostCents));
            Assert.That(budget.BalanceCents, Is.EqualTo(balance - plan.CostCents));
            Assert.That(Em.GetComponentData<LoadingPlace>(place).To, Is.EqualTo(500f).Within(0.01f));

            UndoBuildCommand undo = Undo(resize, UndoKind.LoadingPlace);
            Assert.That(undo.Undone, Is.EqualTo(1), undo.Reason);
            Assert.That(budget.BalanceCents, Is.EqualTo(balance));
            LoadingPlace after = Em.GetComponentData<LoadingPlace>(place);
            Assert.That(after.To, Is.EqualTo(before.To));
            Assert.That(after.ValueCents, Is.EqualTo(before.ValueCents));
            Assert.That(after.Segment, Is.EqualTo(segment));

            ResizeLoadingPlaceCommand smaller = Do(new ResizeLoadingPlaceCommand(FreightQueries.Middle(Em, place), 300f, 410f, 20f));
            Assert.That(smaller.Reason, Is.Null);
            Assert.That(smaller.CostCents, Is.Zero, "a smaller one gives nothing back");
            Assert.That(budget.BalanceCents, Is.EqualTo(balance));
        }

        [Test]
        public void RemovingTheLastPlaceRemovesTheTerminal()
        {
            Track();
            MunicipalBudget budget = BudgetOf(Rich);
            Do(Pad());
            long balance = budget.BalanceCents;
            float3 at = FreightQueries.Middle(Em, Only<LoadingPlace>());
            Assert.That(Do(new RemoveLoadingPlaceCommand(at + new float3(0f, 0f, 200f))).Reason, Is.Not.Null, "nothing there");
            Assert.That(Do(new RemoveLoadingPlaceCommand(at)).Reason, Is.Null);
            Assert.That(FreightQueries.Any(Em), Is.False);
            Assert.That(budget.BalanceCents, Is.EqualTo(balance), "nothing back");
        }

        [Test]
        public void AStoreJoinsTheTerminalBesideItAndIsUndone()
        {
            Track();
            MunicipalBudget budget = BudgetOf(Rich);
            Do(Pad());
            long balance = budget.BalanceCents;
            PlaceFreightStorageCommand stack = Do(new PlaceFreightStorageCommand(new float2(375f, 50f), new float2(60f, 30f), 0f, FreightStorageKind.ContainerStack, 0, TankProduct.None, PlaceFlags.None));
            Assert.That(stack.Reason, Is.Null);
            Assert.That(stack.CostCents, Is.GreaterThan(0));
            Assert.That(budget.BalanceCents, Is.EqualTo(balance - stack.CostCents));
            Assert.That(Em.GetComponentData<FreightStorage>(Only<FreightStorage>()).Terminal, Is.EqualTo(Only<FreightTerminal>()));

            PlaceFreightStorageCommand over = Do(new PlaceFreightStorageCommand(new float2(385f, 55f), new float2(60f, 30f), 0f, FreightStorageKind.ContainerStack, 0, TankProduct.None, PlaceFlags.None));
            Assert.That(over.Reason, Is.EqualTo(FreightQueries.PlaceThere));

            UndoBuildCommand undo = Undo(stack, UndoKind.FreightStorage);
            Assert.That(undo.Undone, Is.EqualTo(1), undo.Reason);
            Assert.That(budget.BalanceCents, Is.EqualTo(balance));
            Only<FreightTerminal>();
        }

        [Test]
        public void ARoleIsPaidOnceATrackHoweverManyPiecesItHas()
        {
            Entity whole = Track(300f);
            long one = FreightQueries.RoleCents(Em, new[] { whole }, FreightTrackRole.Bowl);
            Assert.That(one, Is.GreaterThan(0));
            Track();
            Assert.That(RoadNetworkEditor.NodeAt(Em, new float3(200f, 0f, 0f), 1f), Is.Not.EqualTo(Entity.Null));
            MunicipalBudget budget = BudgetOf(Rich);

            SetTrackRoleCommand paint = Do(new SetTrackRoleCommand(new[] { new float3(100f, 0f, 0f), OnTrack, new float3(400f, 0f, 0f) }, FreightTrackRole.Bowl));
            Assert.That(paint.Reason, Is.Null);
            Assert.That(paint.CostCents, Is.EqualTo(one), "two pieces of one track");
            Assert.That(FreightQueries.All<FreightTrack>(Em).Count, Is.EqualTo(2));
            Assert.That(Do(new SetTrackRoleCommand(new[] { OnTrack }, FreightTrackRole.Bowl)).Reason, Is.Not.Null, "it is that already");

            UndoBuildCommand undo = Undo(paint, UndoKind.TrackRole);
            Assert.That(undo.Undone, Is.EqualTo(2), undo.Reason);
            Assert.That(FreightQueries.All<FreightTrack>(Em).Count, Is.Zero);
            Assert.That(budget.BalanceCents, Is.EqualTo(Rich));
        }

        [Test]
        public void ATrackWithAPlaceStaysALoadingTrack()
        {
            Entity segment = Track();
            BudgetOf(Rich);
            Do(Pad());
            Assert.That(Do(new SetTrackRoleCommand(new[] { OnTrack }, FreightTrackRole.None)).Reason, Is.Not.Null);
            Assert.That(Do(new SetTrackRoleCommand(new[] { OnTrack }, FreightTrackRole.Bowl)).Reason, Is.Not.Null);
            Assert.That(FreightQueries.RoleOf(Em, segment), Is.EqualTo(FreightTrackRole.Loading));
        }

        [Test]
        public void AYardIsLaidPaidAndUndoneAsOne()
        {
            MunicipalBudget budget = BudgetOf(Rich);
            var roles = new[] { (byte)FreightTrackRole.Loading, (byte)FreightTrackRole.Loading, (byte)FreightTrackRole.Holding };
            LayYardCommand Yard() => new LayYardCommand(float3.zero, new float3(250f, 0f, 0f), new float3(500f, 0f, 0f), 5f, roles, 1);
            YardOffer offer = FreightQueries.CheckYard(Em, Yard().Request, TerraformContext.Game);
            Assert.That(offer.Allowed, Is.True, offer.Reason);
            LayYardCommand laid = Do(Yard());
            Assert.That(laid.Reason, Is.Null);
            Assert.That(laid.CostCents, Is.EqualTo(offer.CostCents));
            Assert.That(budget.BalanceCents, Is.EqualTo(Rich - offer.CostCents));
            List<Entity> tracks = FreightQueries.All<FreightTrack>(Em);
            Assert.That(tracks.Count, Is.EqualTo(3));
            Assert.That(tracks.ConvertAll(e => Em.GetComponentData<FreightTrack>(e).Role), Is.EquivalentTo(new[] { FreightTrackRole.Loading, FreightTrackRole.Loading, FreightTrackRole.Holding }));
            Assert.That(Do(Yard()).Reason, Is.Not.Null, "not over itself");

            UndoBuildCommand undo = Undo(laid, UndoKind.YardTracks);
            Assert.That(undo.Undone, Is.EqualTo(3), undo.Reason);
            Assert.That(undo.RefundCents, Is.EqualTo(offer.CostCents), "to the last cent");
            Assert.That(budget.BalanceCents, Is.EqualTo(Rich));
            Assert.That(FreightQueries.All<FreightTrack>(Em).Count, Is.Zero);
        }

        [Test]
        public void ATracksUndoAsAYardGivesNobodyElsesMoneyBack()
        {
            Track();
            MunicipalBudget budget = BudgetOf(Rich);
            Do(UndoBuildCommand.ForPlaces(UndoKind.YardTracks, Now, 1, new[] { OnTrack }));
            Assert.That(budget.BalanceCents, Is.EqualTo(Rich));
            Assert.That(RoadNetworkEditor.FindSegment(Em, OnTrack, 1f, out _), Is.Not.EqualTo(Entity.Null), "the road tool built it");
        }

        [Test]
        public void ABetterConnectionCostsTheDifference()
        {
            Track();
            MunicipalBudget budget = BudgetOf(Rich);
            Do(Pad());
            long balance = budget.BalanceCents;
            SetTerminalConnectionCommand better = Do(new SetTerminalConnectionCommand(1, YardConnection.Signalled));
            Assert.That(better.CostCents, Is.EqualTo(FreightPartChecks.ConnectionCents(YardConnection.Signalled) - FreightPartChecks.ConnectionCents(YardConnection.GroundFrame)));
            Assert.That(budget.BalanceCents, Is.EqualTo(balance - better.CostCents));
            Assert.That(Do(new SetTerminalConnectionCommand(1, YardConnection.GroundFrame)).CostCents, Is.Zero);
            Assert.That(new SetTerminalConnectionCommand(1, YardConnection.None).Validate(), Is.Not.Null);
            Assert.That(Do(new SetTerminalConnectionCommand(9, YardConnection.Signalled)).Reason, Is.Not.Null, "no such terminal");
        }

        [Test]
        public void ATerminalTakesANameAndHours()
        {
            Track();
            BudgetOf(Rich);
            Do(Pad());
            Entity terminal = Only<FreightTerminal>();
            Assert.That(Do(new RenameTerminalCommand(1, " Bobadela ")).Reason, Is.Null);
            Assert.That(FreightQueries.NameOf(Em.GetComponentData<FreightTerminal>(terminal)), Is.EqualTo("Bobadela"));
            Assert.That(Do(new SetTerminalTrainCommand(1, string.Empty, string.Empty, 22 * 60, 6 * 60, 0b0011111)).Reason, Is.Null, "a night yard");
            FreightTerminal t = Em.GetComponentData<FreightTerminal>(terminal);
            Assert.That((int)t.OpenMinute, Is.EqualTo(22 * 60));
            Assert.That((int)t.CloseMinute, Is.EqualTo(6 * 60));
            Assert.That(Em.GetComponentData<FreightTerminalTrain>(terminal).Automatic, Is.EqualTo(1));
            Assert.That(new SetTerminalTrainCommand(1, string.Empty, string.Empty, 600, 600, 127).Validate(), Is.Not.Null);
            Assert.That(new SetTerminalTrainCommand(1, string.Empty, string.Empty, 1_440, 0, 127).Validate(), Is.Not.Null);
        }

        [Test]
        public void UndoingAPlaceFreesItsTrackInEveryPieceItWasCutInto()
        {
            Track();
            MunicipalBudget budget = BudgetOf(Rich);
            DrawLoadingPlaceCommand pad = Do(Pad());
            Assert.That(RoadNetworkEditor.NodeAt(Em, new float3(60f, 0f, 0f), 1f), Is.Not.EqualTo(Entity.Null));
            Assert.That(FreightQueries.All<FreightTrack>(Em).Count, Is.EqualTo(2));
            Assert.That(Undo(pad, UndoKind.LoadingPlace).Undone, Is.EqualTo(1));
            Assert.That(FreightQueries.All<FreightTrack>(Em), Is.Empty, "ordinary track again, both pieces");
            Assert.That(FreightQueries.All<FreightRoleFromPlace>(Em), Is.Empty);
            Assert.That(budget.BalanceCents, Is.EqualTo(Rich));
        }

        [Test]
        public void ABowlTrackRunOnPaysNoSecondBrakes()
        {
            BudgetOf(Rich);
            var bowl = new[] { (byte)FreightTrackRole.Bowl };
            LayYardCommand Yard(float from, float z) => new LayYardCommand(new float3(from, 0f, z), new float3(from + 250f, 0f, z), new float3(from + 500f, 0f, z), 5f, bowl, 1);
            Assert.That(Do(Yard(0f, 0f)).Reason, Is.Null);
            YardOffer on = FreightQueries.CheckYard(Em, Yard(500f, 0f).Request, TerraformContext.Game), apart = FreightQueries.CheckYard(Em, Yard(500f, 300f).Request, TerraformContext.Game);
            Assert.That(on.Allowed && apart.Allowed, Is.True, on.Reason + apart.Reason);
            Assert.That(apart.CostCents - on.CostCents, Is.EqualTo(FreightPartCosts.Marked(FreightPartCosts.Current.RoleCents(FreightTrackRole.Bowl), false)).Within(100));
            Assert.That(Do(Yard(500f, 0f)).CostCents, Is.EqualTo(on.CostCents));
        }

        Entity Dock(out float2 centre)
        {
            centre = new float2(200f, 300f);
            Assert.That(RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(0f, 0f, 340f), new float3(400f, 0f, 340f)), RoadPresets.Get(RoadPresets.LocalStreet), TerraformContext.ScenarioEditor, out _), Is.GreaterThan(0));
            Assert.That(Do(new DrawLoadingPlaceCommand(centre, new float2(16f, 45f), 0f, LoadingPlaceKind.GoodsDockRoad, PlaceFlags.None)).Reason, Is.Null);
            return Only<LoadingPlace>();
        }

        [Test]
        public void ADockGrowsToItsLeftToo()
        {
            BudgetOf(Rich);
            Entity dock = Dock(out float2 centre);
            ResizeLoadingPlaceCommand wider = Do(new ResizeLoadingPlaceCommand(FreightQueries.Middle(Em, dock), -8f, 16f, 45f));
            Assert.That(wider.Reason, Is.Null);
            LoadingPlace p = Em.GetComponentData<LoadingPlace>(dock);
            Assert.That(p.Size.x, Is.EqualTo(24f).Within(0.01f));
            Assert.That(p.Centre.x, Is.EqualTo(centre.x - 4f).Within(0.02f), "its right end stayed");
            Assert.That(p.Centre.y, Is.EqualTo(centre.y).Within(0.02f));

            Track();
            Do(Pad(from: 100f, to: 250f));
            Entity pad = FreightQueries.At<LoadingPlace>(Em, new float3(175f, 0f, 15f), 5f);
            Assert.That(pad, Is.Not.EqualTo(Entity.Null).And.Not.EqualTo(dock));
            Assert.That(Do(new ResizeLoadingPlaceCommand(FreightQueries.Middle(Em, pad), -10f, 250f, 20f)).Reason, Is.Not.Null, "a track begins at 0");
        }

        [Test]
        public void EveryPlaceACommandBuildsOnIsAskedFor()
        {
            Track();
            BudgetOf(Rich);
            List<float2> Asked(ISimCommand command) => new List<float2>(LandPlaces.Of(command, Em));
            void Near(List<float2> asked, float2 at, float within) => Assert.That(asked.Exists(p => math.distance(p, at) <= within), Is.True, at.ToString());

            List<float2> pad = Asked(Pad(from: 100f, to: 500f));
            foreach (float x in new[] { 100f, 200f, 300f, 400f, 500f }) Near(pad, new float2(x, 10f), 15f);

            Do(Pad());
            Near(Asked(new ResizeLoadingPlaceCommand(FreightQueries.Middle(Em, Only<LoadingPlace>()), 300f, 590f, 20f)), new float2(590f, 10f), 10f);

            var roles = new byte[12];
            for (int i = 0; i < roles.Length; i++) roles[i] = (byte)FreightTrackRole.Loading;
            var yard = new LayYardCommand(new float3(0f, 0f, 300f), new float3(250f, 0f, 300f), new float3(500f, 0f, 300f), 20f, roles, 1);
            List<YardTrackPlan> tracks = YardPlanner.Plan(yard.Request, null, null).Tracks;
            Assert.That(tracks.Count, Is.EqualTo(12));
            foreach (YardTrackPlan t in tracks)
            {
                Near(Asked(yard), t.Curve.A.xz, 0.1f);
                Near(Asked(yard), t.Curve.D.xz, 0.1f);
            }

            Assert.That(Asked(new LayYardCommand(float3.zero, float3.zero, float3.zero, 5f, null, 1)), Is.Empty, "nonsense builds nothing");
            Near(Asked(new PlaceFreightStorageCommand(new float2(300f, 300f), new float2(60f, 40f), 0f, FreightStorageKind.ContainerStack, 0, TankProduct.None, PlaceFlags.None)), new float2(330f, 320f), 0.1f);
        }

        [Test]
        public void AStoreDoesNotStandInABuilding()
        {
            BudgetOf(Rich);
            Simulation.Transport.TransportEditor.GetOrCreateNetworks(Em);
            Entity depot = Em.CreateEntity(typeof(Simulation.Transport.TransportFacility));
            Em.SetComponentData(depot, new Simulation.Transport.TransportFacility { Type = "bus.depot", Position = new float3(300f, 0f, 300f) });
            Core.Saving.PersistentIds.Assign(Em, depot);
            PlaceFreightStorageCommand store = Do(new PlaceFreightStorageCommand(new float2(300f, 300f), new float2(60f, 30f), 0f, FreightStorageKind.ContainerStack, 0, TankProduct.None, PlaceFlags.None));
            Assert.That(store.Reason, Is.Not.Null);
            Assert.That(FreightQueries.Any(Em), Is.False);
        }
    }
}
