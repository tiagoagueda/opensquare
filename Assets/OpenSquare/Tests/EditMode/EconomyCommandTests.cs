using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core.Calendar;
using OpenSquare.Core;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Utilities;
using Unity.Entities;

namespace OpenSquare.Tests
{
    /// <summary>What the economy's commands refuse (issue #1786).</summary>
    public class EconomyCommandTests
    {
        MunicipalBudget m_Budget;

        [SetUp]
        public void Start()
        {
            EconomySession.Prepare(new GoodsCatalog(), new FixedFiscalRules());
            m_Budget = EconomySession.Start(42, GameCalendar.DefaultStartMs, false).Budget;
        }

        [TearDown]
        public void End()
        {
            EconomySession.Reset();
            EconomySession.Prepare(null, null);
        }

        static string Refusal(EconomyCommand c)
        {
            c.Apply(default, 1);
            return c.Error;
        }

        /// <summary>Leaving a trade contract costs its exit payment, and waits for the money.</summary>
        [Test]
        public void EndingATradeContractIsPaidFor()
        {
            using var world = new World("trade");
            EntityManager em = world.EntityManager;
            em.CreateSingleton(new SimClock { CalendarMs = GameCalendar.DefaultStartMs });
            long month = GameCalendar.MonthNumber(GameCalendar.DefaultStartMs);
            MapSession.Open(new TerrainMap(MapDefinition.Create(1024f, 1024f, 8f), new FlatHeightSource(0f)), "Trade");
            try
            {
                UtilityTradeBook book = UtilityTradeSession.For(MapSession.Current);
                var offer = new TradeOffer { Neighbour = 2, Kind = UtilityKind.Power, Direction = TradeDirection.Export, PriceMillicents = 9_000, MaxCapacity = 10_000_000 };
                TradeContract c = book.Sign(offer, 1_000_000, 120, month, out string reason);
                Assert.That(reason, Is.Null);
                long due = UtilityTrade.ExitCents(c, month), cash = m_Budget.BalanceCents;
                Assert.That(due, Is.InRange(1, cash));

                m_Budget.Pay("test", cash - due + 1);
                var poor = new EndTradeContractCommand(c.Id, editor: false);
                poor.Apply(em, 1);
                Assert.That(poor.Reason, Is.EqualTo("The city cannot afford to leave the contract."));
                Assert.That(book.Find(c.Id), Is.Not.Null);

                m_Budget.Receive("test", 1);
                var end = new EndTradeContractCommand(c.Id, editor: false);
                end.Apply(em, 2);
                Assert.That((end.Reason, end.PaidCents, m_Budget.BalanceCents), Is.EqualTo(((string)null, due, 0L)));
                Assert.That(book.Find(c.Id), Is.Null);
            }
            finally
            {
                MapSession.Close();
            }
        }

        [Test]
        public void TrainingIsNeverFree()
        {
            Assert.That(Refusal(new SetTrainingProgrammeCommand(10, 0)), Is.Not.Null);
            Assert.That(Refusal(new SetTrainingProgrammeCommand(10, IncentiveProgrammes.MinTrainingCostCents - 1)), Is.Not.Null);
            Assert.That(m_Budget.Programmes.TrainingSeats, Is.EqualTo(0));
            Assert.That(Refusal(new SetTrainingProgrammeCommand(10, IncentiveProgrammes.MinTrainingCostCents)), Is.Null);
            Assert.That(Refusal(new SetTrainingProgrammeCommand(0, 0)), Is.Null, "stopping costs nothing");
        }

        [Test]
        public void TheRecoveryProgrammeAllowsNoNewIncentives()
        {
            long now = GameCalendar.DefaultStartMs;
            m_Budget.Pay("upkeep:roads", m_Budget.BalanceCents + 1_000_000_00);
            while (!m_Budget.Insolvent) m_Budget.CloseMonth(now += 31 * EconomyMath.MsPerDay, 0, _ => false);
            Assert.That(Refusal(new SetTrainingProgrammeCommand(5, 1_500_00)), Is.Null);
            Assert.That(Refusal(new SetRenovationGrantCommand(2_500)), Is.Null);
            Assert.That(m_Budget.DeclareBankruptcy(now, false), Is.Null);
            Assert.That((m_Budget.Programmes.TrainingSeats, m_Budget.Programmes.RenovationGrantBp), Is.EqualTo((0, 0)));

            Assert.That(Refusal(new SetTrainingProgrammeCommand(5, 1_500_00)), Is.Not.Null);
            Assert.That(Refusal(new SetRenovationGrantCommand(2_500)), Is.Not.Null);
            Assert.That(Refusal(new SetRenovationGrantCommand(0)), Is.Null, "withdrawing is always possible");
            Assert.That((m_Budget.Programmes.TrainingSeats, m_Budget.Programmes.RenovationGrantBp), Is.EqualTo((0, 0)));
        }
    }
}
