using System.Linq;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Services;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Utilities;
using OpenSquare.Simulation.Services;
using OpenSquare.Simulation.Utilities;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>Extensions and solar plants are public works judged by the whole building so far, so nothing big is built in slices (issue #1786).</summary>
    public class WorksInSlicesTests
    {
        static readonly long Start = GameCalendar.ToMilliseconds(2026, 1, 1);

        World m_World;
        ServiceRegistry m_Registry;
        ServiceOwnership m_Ownership;
        GameSetup m_Setup;
        SimpleRules m_Rules;
        EntityManager Em => m_World.EntityManager;

        [SetUp]
        public void SetUp()
        {
            m_World = new World("Works in slices");
            m_Registry = ServiceRegistry.Current;
            m_Ownership = ServiceOwnership.Current;
            m_Setup = GameSetup.Current;
            GameSetup.Current = new GameSetup();
            var owners = new ServiceOwnership();
            owners.Set("health", ServiceOwner.Municipality);
            ServiceOwnership.Current = owners;
            m_Rules = new SimpleRules();
            m_Rules.Approvals[Decisions.Works] = new ApprovalRule { By = Approver.Body, BodyId = "assembly" };
            var w = new PoliticsWorld(m_Rules, new PoliticsServices { Voters = new StubVoters { Count = () => 600, Seed = 3 } }, 3, Start);
            w.StepDay(Start);
            PoliticsSession.Use(w);
        }

        [TearDown]
        public void TearDown()
        {
            PoliticsSession.Reset();
            ServiceRegistry.Current = m_Registry;
            ServiceOwnership.Current = m_Ownership;
            GameSetup.Current = m_Setup;
            m_World.Dispose();
        }

        /// <summary>The mayor alone up to <paramref name="cents"/>, then the assembly.</summary>
        void MayorsLimit(long cents) => m_Rules.TiersByCost[Decisions.Works] = new[] { (cents, ApprovalRule.MayorAlone) };

        [Test]
        public void AnExtensionIsJudgedWithTheWholeBuilding()
        {
            var registry = new ServiceRegistry();
            registry.Register(new ServiceCategory("health", "Healthcare"));
            var clinic = new ServiceType { Id = "health.clinic", Name = "Clinic", CategoryId = "health", Capacity = 100, Demand = ServiceDemand.Residents, BuildCostCents = 4_000_000_00 };
            registry.Register(clinic);
            ServiceRegistry.Current = registry;
            int id = ServiceBuildings.Place(Em, clinic, 0u, float2.zero, 0f, 0);

            // One wing of 1.6 M€: 5.6 M€ in all, within 6 M€; the next makes 7.2 M€.
            MayorsLimit(6_000_000_00);
            var first = new ExpandServiceBuildingCommand(id);
            first.Apply(Em, 1);
            Assert.That((first.Done, first.Proposed, first.Reason), Is.EqualTo((true, false, (string)null)));

            var second = new ExpandServiceBuildingCommand(id);
            second.Apply(Em, 2);
            Assert.That((second.Done, second.Proposed), Is.EqualTo((false, true)));
            Proposal p = PoliticsSession.Current.Proposals.Single(x => x.Payload is ExpandServiceBuildingCommand);
            Assert.That(p.Rule.BodyId, Is.EqualTo("assembly"));
            Assert.That(p.CostCents, Is.EqualTo(ServiceGrowth.CostCents(clinic)), "it asks for the wing's money only");

            var again = new ExpandServiceBuildingCommand(id);
            again.Apply(Em, 3);
            Assert.That((again.Done, again.Proposed), Is.EqualTo((false, false)), "one is enough");

            ((ExpandServiceBuildingCommand)p.Payload).Apply(Em, 4);
            Assert.That(ServiceBuildings.TryFind(Em, id, out _, out ServiceBuilding b), Is.True);
            Assert.That((int)b.Wings, Is.EqualTo(2), "the approved copy builds it");
        }

        /// <summary>The assembly turned it down: asked again it is refused with the wait, not shown as proposed (issue #1789).</summary>
        static void TurnDown(Proposal p)
        {
            p.Stage = ProposalStage.Rejected;
            p.SettledDay = PoliticsSession.Current.Day;
        }

        [Test]
        public void AnExtensionTurnedDownWaitsAndANeighboursDoesNot()
        {
            var registry = new ServiceRegistry();
            registry.Register(new ServiceCategory("health", "Healthcare"));
            var clinic = new ServiceType { Id = "health.clinic", Name = "Clinic", CategoryId = "health", Capacity = 100, Demand = ServiceDemand.Residents, BuildCostCents = 4_000_000_00 };
            registry.Register(clinic);
            ServiceRegistry.Current = registry;
            int id = ServiceBuildings.Place(Em, clinic, 0u, float2.zero, 0f, 0);
            int beside = ServiceBuildings.Place(Em, clinic, 0u, new float2(100f, 0f), 0f, 0);

            MayorsLimit(1_00);
            new ExpandServiceBuildingCommand(id).Apply(Em, 1);
            TurnDown(PoliticsSession.Current.Proposals.Single(x => x.Payload is ExpandServiceBuildingCommand));

            var again = new ExpandServiceBuildingCommand(id);
            again.Apply(Em, 2);
            Assert.That(again.Done, Is.False);
            Assert.That(again.Proposed, Is.False);
            Assert.That(again.Reason, Is.Not.Null);

            var other = new ExpandServiceBuildingCommand(beside);
            other.Apply(Em, 3);
            Assert.That(other.Proposed, Is.True, "another building's extension is another matter");
        }

        [Test]
        public void ASolarPlantTurnedDownIsNotShownAsProposed()
        {
            float2[] site = Square(0f, 300f);
            Entity plant = Em.CreateEntity(typeof(UtilityFacility), typeof(SolarSite), typeof(SolarSiteCorner), typeof(SolarPanelRow));
            Em.SetComponentData(plant, new UtilityFacility { Type = new FixedString64Bytes(SolarFarm.FacilityTypeId), Position = new float3(150f, 0f, 5f) });
            Em.SetComponentData(plant, new SolarSite { Panels = 100 });
            DynamicBuffer<SolarSiteCorner> corners = Em.GetBuffer<SolarSiteCorner>(plant);
            foreach (float2 c in Square(100f, 160f)) corners.Add(new SolarSiteCorner { Xz = c });

            MayorsLimit(1_00);
            var first = new BuildSolarPlantCommand(site, new float2(130f, 30f), editor: false);
            first.Apply(Em, 1);
            Assert.That(first.Proposed, Is.True);
            TurnDown(PoliticsSession.Current.Proposals.Single(x => x.Payload is BuildSolarPlantCommand));

            var again = new BuildSolarPlantCommand(site, new float2(130f, 30f), editor: false);
            again.Apply(Em, 2);
            Assert.That(again.Proposed, Is.False);
            Assert.That(again.Reason, Is.Not.Null);
            Assert.That(Em.GetComponentData<SolarSite>(plant).Panels, Is.EqualTo(100));
        }

        [Test]
        public void ARedrawnSolarPlantIsJudgedWithTheWholePlant()
        {
            Entity plant = Em.CreateEntity(typeof(UtilityFacility), typeof(SolarSite), typeof(SolarSiteCorner), typeof(SolarPanelRow));
            Em.SetComponentData(plant, new UtilityFacility { Type = new FixedString64Bytes(SolarFarm.FacilityTypeId), Position = new float3(150f, 0f, 5f) });
            Em.SetComponentData(plant, new SolarSite { Panels = 100 });
            DynamicBuffer<SolarSiteCorner> corners = Em.GetBuffer<SolarSiteCorner>(plant);
            foreach (float2 c in Square(100f, 160f)) corners.Add(new SolarSiteCorner { Xz = c });

            float2[] bigger = Square(0f, 300f);
            SolarPlan plan = SolarPlants.Plan(Em, bigger, plant, false);
            Assert.That(plan.Reason, Is.Null);
            Assert.That(plan.CostCents, Is.GreaterThan(0));

            // The panels added alone are within the mayor's limit; the whole plant is not.
            MayorsLimit(plan.CostCents);
            var redraw = new BuildSolarPlantCommand(bigger, new float2(130f, 30f), editor: false);
            redraw.Apply(Em, 1);
            Assert.That((redraw.Built, redraw.Proposed), Is.EqualTo((Entity.Null, true)));
            Assert.That(Em.GetComponentData<SolarSite>(plant).Panels, Is.EqualTo(100));
            Proposal p = PoliticsSession.Current.Proposals.Single(x => x.Payload is BuildSolarPlantCommand);
            Assert.That(p.CostCents, Is.EqualTo(plan.CostCents));

            // Within it when the limit covers the whole.
            MayorsLimit(SolarFarm.CostCents(plan.Layout.Panels));
            redraw = new BuildSolarPlantCommand(bigger, new float2(130f, 30f), editor: false);
            redraw.Apply(Em, 2);
            Assert.That((redraw.Reason, redraw.Proposed), Is.EqualTo(((string)null, false)));
            Assert.That(Em.GetComponentData<SolarSite>(plant).Panels, Is.EqualTo(plan.Layout.Panels));
        }

        static float2[] Square(float min, float max) => new[] { new float2(min, 0f), new float2(max, 0f), new float2(max, max - min), new float2(min, max - min) };
    }
}
