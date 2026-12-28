using System.Linq;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core.Air;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Undo;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The air cargo commands on the map (issue #1421): docks and yards need a road, a
    /// building takes what hangs on it along, rooms and grades are paid by the difference, and each
    /// part placed is one undo that gives its price back.
    /// </summary>
    public class AirportCargoCommandTests
    {
        const long Rich = 1_000_000_000_00;

        World m_World;
        bool m_Editor;
        Airport m_Airport;

        EntityManager Em => m_World.EntityManager;

        [SetUp]
        public void SetUp()
        {
            AerodromeRules.Set(null, null);
            m_World = new World("air cargo commands");
            Entity clock = Em.CreateEntity(typeof(Core.SimClock));
            Em.SetComponentData(clock, Core.SimClock.Create(1, GameCalendar.DefaultStartMs));
            m_Editor = Core.GameSession.IsScenarioEditor;
            Core.GameSession.IsScenarioEditor = false;
            m_World.CreateSystemManaged<AirportSystem>();
            m_Airport = AirportEditor.Book(Em).Add(AirportCargoTests.Field());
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

        T Do<T>(T command) where T : ISimCommand
        {
            Assert.That((command as IValidatedCommand)?.Validate(), Is.Null);
            command.Apply(Em, 1);
            return command;
        }

        AddAirportPartCommand Add(AirportPart part) => Do(new AddAirportPartCommand(m_Airport.Number, part, false));

        AirportPart Placed(AirportPart part)
        {
            AddAirportPartCommand add = Add(part);
            Assert.That(add.Reason, Is.Null);
            return m_Airport.Plan.Find(add.Added);
        }

        static AirportPart ShedAt(float x, int grade = 1) =>
            new AirportPart { Kind = AirportPartKind.CargoShed, Value = grade, SizeX = 90f, SizeZ = 36f, Points = { (x, -618f) } };

        void Road(float z) =>
            Assert.That(RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(0f, 0f, z), new float3(600f, 0f, z)), TerraformContext.ScenarioEditor, out _), Is.GreaterThan(0));

        [Test]
        public void DocksAndAYardNeedARoadNearThem()
        {
            BudgetOf(Rich);
            AirportPart shed = Placed(ShedAt(100f));
            AirportPart docks = AirportCargoPlacing.DocksAt(m_Airport.Plan, shed, 0f, 0);
            Assert.That(Add(docks).Reason, Is.EqualTo("Truck docks need a road near them for the lorries."));
            AirportPart yard = AirportCargoPlacing.Yard(m_Airport.WholeLayout, 40, new[] { (100f, -670f) });
            Assert.That(Add(yard).Reason, Is.EqualTo("A lorry yard needs a road beside it."));
            Road(-710f);
            Placed(docks);
            Placed(yard);
            Assert.That(AirportCargo.LacksOf(m_Airport.Plan, shed), Is.EqualTo(CargoLack.None));
        }

        [Test]
        public void AShedTakesItsRoomsAndDocksAlongAndLeavesTheYard()
        {
            BudgetOf(Rich);
            Road(-710f);
            AirportPart shed = Placed(ShedAt(100f));
            Placed(AirportCargoPlacing.DocksAt(m_Airport.Plan, shed, 0f, 8));
            AirportPart yard = Placed(AirportCargoPlacing.Yard(m_Airport.WholeLayout, 20, new[] { (100f, -670f) }));
            Assert.That(Do(new SetAirportCargoRoomCommand(m_Airport.Number, shed.Id, AirportPartKind.ColdRoom, 500, false)).Reason, Is.Null);
            var remove = Do(new RemoveAirportPartCommand(m_Airport.Number, shed.Id));
            Assert.That(remove.Reason, Is.Null);
            Assert.That(m_Airport.Plan.Parts.Where(p => AirportCargo.Is(p.Kind)).Select(p => p.Id), Is.EqualTo(new[] { yard.Id }));
        }

        [Test]
        public void MoreOfARoomIsPaidForAndLessComesOffTheNewest()
        {
            MunicipalBudget budget = BudgetOf(Rich);
            AirportPart shed = Placed(ShedAt(100f));
            long before = budget.BalanceCents;
            SetAirportCargoRoomCommand Set(int m2) => Do(new SetAirportCargoRoomCommand(m_Airport.Number, shed.Id, AirportPartKind.ColdRoom, m2, false));
            Assert.That(Set(400).Reason, Is.Null);
            Assert.That(before - budget.BalanceCents, Is.EqualTo(1_000_000_00));
            Assert.That(Set(1_000).CostCents, Is.EqualTo(1_500_000_00));
            before = budget.BalanceCents;
            Assert.That(Set(300).Reason, Is.Null);
            Assert.That(budget.BalanceCents, Is.EqualTo(before), "nothing paid back");
            AirportPart left = m_Airport.Plan.Of(AirportPartKind.ColdRoom).Single();
            Assert.That((left.Count, left.CostCents), Is.EqualTo((300, 750_000_00L)), "the newest went first; what is left is worth its share");
            Assert.That(Set(100_000).Reason, Is.Not.Null, "more than the shed's floor");
        }

        [Test]
        public void AnotherGradeCostsTheDifferenceAndACityWithoutTheMoneyKeepsTheOld()
        {
            BudgetOf(Rich);
            AirportPart shed = Placed(ShedAt(100f));
            long more = AirportCargoPlacing.GradeCents(m_Airport.Plan, shed, CargoGrade.Automated);
            MunicipalBudget budget = BudgetOf(more - 1);
            Assert.That(Do(new SetAirportCargoCommand(m_Airport.Number, shed.Id, CargoGrade.Automated, false)).Reason, Is.EqualTo("The city cannot afford it."));
            Assert.That(shed.Value, Is.EqualTo(1));
            budget.Receive("grants:test", 1);
            Assert.That(Do(new SetAirportCargoCommand(m_Airport.Number, shed.Id, CargoGrade.Automated, false)).Reason, Is.Null);
            Assert.That((shed.Value, budget.BalanceCents), Is.EqualTo((2, 0L)));
            Assert.That(Do(new SetAirportCargoCommand(m_Airport.Number, shed.Id, CargoGrade.Manual, false)).CostCents, Is.Zero);
        }

        [Test]
        public void EachPartIsOneUndoUnlessSomethingWasAddedToIt()
        {
            MunicipalBudget budget = BudgetOf(Rich);
            AddAirportPartCommand add = Add(ShedAt(100f));
            Assert.That(add.Reason, Is.Null);
            UndoEntry<ISimCommand> shed = BuildUndo.EntryOf(add, Now, 1, 0.0);
            Assert.That(shed, Is.Not.Null);
            Assert.That(shed.Kind, Is.EqualTo(UndoKind.AirportCargoPart));
            var room = Do(new SetAirportCargoRoomCommand(m_Airport.Number, add.Added, AirportPartKind.Vault, 200, false));
            Assert.That(room.Reason, Is.Null);
            UndoEntry<ISimCommand> vault = BuildUndo.EntryOf(room, Now, 1, 0.0);

            Do((UndoBuildCommand)shed.Inverse);
            Assert.That(m_Airport.Plan.Find(add.Added), Is.Not.Null, "its vault stands in it");
            Do((UndoBuildCommand)vault.Inverse);
            Assert.That(m_Airport.Plan.Find(room.Added), Is.Null);
            Do((UndoBuildCommand)shed.Inverse);
            Assert.That(m_Airport.Plan.Find(add.Added), Is.Null);
            Assert.That(budget.BalanceCents, Is.EqualTo(Rich), "all of it back");

            var control = Add(new AirportPart { Kind = AirportPartKind.Windsock, Points = { (0f, -300f) } });
            Assert.That(control.Reason, Is.Null);
            Assert.That(BuildUndo.EntryOf(control, Now, 1, 0.0), Is.Null, "an airport's other parts have no undo");
        }

        [Test]
        public void TheScenarioEditorBuildsForNothingAndOpenAtOnce()
        {
            MunicipalBudget budget = BudgetOf(0);
            var add = Do(new AddAirportPartCommand(m_Airport.Number, ShedAt(100f), true));
            Assert.That(add.Reason, Is.Null);
            Assert.That(Do(new SetAirportCargoCommand(m_Airport.Number, add.Added, CargoGrade.Automated, true)).Reason, Is.Null);
            Assert.That((budget.BalanceCents, m_Airport.Plan.Find(add.Added).OpensDay), Is.EqualTo((0L, long.MinValue)));
        }
    }
}
