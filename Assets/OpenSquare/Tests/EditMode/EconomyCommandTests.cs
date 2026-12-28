using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;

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
