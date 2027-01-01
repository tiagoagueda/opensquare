using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.People;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Terrain.Layers;
using OpenSquare.Core.Territory;
using OpenSquare.Scripting;
using OpenSquare.Simulation.Economy;
using OpenSquare.Simulation.People;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>The residents' taxes on a neighbour's land, in the world (issues #576 and #1786); the sums themselves are in <see cref="NeighbourHandOverTests"/>.</summary>
    public class NeighbourCensusTests
    {
        const byte North = 2;

        World m_World;

        [SetUp]
        public void SetUp() => m_World = new World("Neighbour census");

        [TearDown]
        public void TearDown() => m_World.Dispose();

        [Test]
        public void ResidentsGetBackWhatTheClosedMonthTookNotTheNextMonthsRates()
        {
            MapDefinition d = MapDefinition.Create(2048f, 2048f, 8f);
            using var map = new TerrainMap(d, new FlatHeightSource(5f)) { Territory = TerritorySet.Default(d.Width, d.Length) };
            Assert.That(TerritoryLayer.Paint(map, float2.zero, 100f, North, true), Is.GreaterThan(0));
            EntityManager em = m_World.EntityManager;
            Entity e = em.CreateEntity(typeof(Household));
            em.SetComponentData(e, new Household { Id = 1, HomeId = 0, HomePosition = float3.zero, CashCents = 1_000_00 });
            em.AddBuffer<Person>(e).Add(new Person { Id = 1, JobId = -1, Activity = Activity.Retired });

            long now = GameCalendar.ToMilliseconds(2026, 1, 1);
            var home = new MunicipalBudget(new FixedFiscalRules(), now);
            home.CloseMonth(now += 31 * EconomyMath.MsPerDay, 1, _ => true);
            Assert.That(home.SetFee("waste", 30_00), Is.Null);
            home.CloseMonth(now + 28 * EconomyMath.MsPerDay, 1, _ => true); // it charged 8.00 for February; March costs 30.00

            var paid = new SortedDictionary<byte, long>();
            MunicipalCensusCount.Count(em, map, new[] { North }, 20_000, home, paid);
            Assert.That(paid[North], Is.EqualTo(8_00));
            Assert.That(em.GetComponentData<Household>(e).CashCents, Is.EqualTo(1_008_00), "given back what it paid, by a town that charges nothing");
        }

        [Test]
        public void TheEconomyClosesItsMonthBeforeTheHandOver()
        {
            Assert.That(typeof(GovernanceSystem).GetCustomAttributes(typeof(UpdateAfterAttribute), false).Cast<UpdateAfterAttribute>().Select(a => a.SystemType),
                Has.Member(typeof(EconomySystem)));
        }
    }
}
