using System.IO;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Disasters;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Zoning;
using OpenSquare.Simulation;
using OpenSquare.Simulation.Disasters;
using OpenSquare.Simulation.Zoning;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>The relief fund in the running game (issue #768): the damage system draws on it, the command sets it.</summary>
    public class ReliefFundSystemTests
    {
        World m_World;

        [SetUp]
        public void SetUp()
        {
            m_World = new World("Relief fund test");
            m_World.CreateSystem<SimClockSystem>();
            DisasterDamage.Reset();
            ReliefFundSession.Reset();
        }

        [TearDown]
        public void TearDown()
        {
            m_World.Dispose();
            DisasterDamage.Reset();
            ReliefFundSession.Reset();
            EconomySession.Reset();
        }

        static ReliefFund Holding(long cents)
        {
            var stream = new MemoryStream();
            var w = new BinaryWriter(stream);
            w.Write(cents);
            w.Write(2);
            w.Write(int.MinValue);
            w.Write(0L);
            w.Flush();
            stream.Position = 0;
            return ReliefFund.Read(new BinaryReader(stream), 1);
        }

        [Test]
        public void ACityBuildingsRepairIsPaidFromTheFund()
        {
            EntityManager em = m_World.EntityManager;
            using (EntityQuery q = em.CreateEntityQuery(typeof(SimClock)))
            {
                q.SetSingleton(SimClock.Create(1u, GameCalendar.ToMilliseconds(2030, 1, 1)));
            }

            EconomySession.Prepare(new GoodsCatalog(), new FixedFiscalRules());
            MunicipalBudget budget = EconomySession.Start(1, GameCalendar.ToMilliseconds(2030, 1, 1), false).Budget;
            Entity e = em.CreateEntity(typeof(Building), typeof(BuildingOwner));
            PersistentIds.Assign(em, e);
            em.SetComponentData(e, new Building
            {
                Plot = new Rect2(float2.zero, new float2(0f, -1f), new float2(10f, 10f)),
                Footprint = new Rect2(float2.zero, new float2(0f, -1f), new float2(8f, 8f)),
                Floors = 2,
                BuiltYear = 2020,
            });
            em.SetComponentData(e, new BuildingOwner { Kind = OwnerKind.Municipality });
            DisasterDamage.Hit(em, e, 600, DisasterHazard.Wind);
            const long held = 1_000_000_000_00;
            ReliefFundSession.Set(Holding(held));
            long treasury = budget.BalanceCents;

            m_World.CreateSystemManaged<DamageSystem>().Run(em, SimClock.Create(1u, GameCalendar.ToMilliseconds(2030, 4, 1)));

            long paid = ReliefFundSession.Current.PaidOutCents;
            Assert.That(paid, Is.GreaterThan(0));
            Assert.That(ReliefFundSession.Current.BalanceCents, Is.EqualTo(held - paid));
            Assert.That(budget.BalanceCents, Is.EqualTo(treasury), "the treasury paid nothing");
            Assert.That(budget.Current.Expenses[DisasterDamage.BuildingsLine], Is.EqualTo(paid));
            Assert.That(DisasterDamage.City.CityPaidTotalCents, Is.EqualTo(paid), "the refund counts the whole bill");
        }

        [Test]
        public void TheCommandSetsTheShareAndRefusesOneOutOfRange()
        {
            new SetReliefFundCommand(3).Apply(m_World.EntityManager, 0);
            Assert.That(ReliefFundSession.Current.RatePercent, Is.EqualTo(3));
            Assert.That(new SetReliefFundCommand(6).Validate(), Is.Not.Null);
            new SetReliefFundCommand(6).Apply(m_World.EntityManager, 0);
            new SetReliefFundCommand(-1).Apply(m_World.EntityManager, 0);
            Assert.That(ReliefFundSession.Current.RatePercent, Is.EqualTo(3));
        }
    }
}
