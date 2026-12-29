using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.People;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Zoning;
using OpenSquare.Simulation.Zoning;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Pulling down a private building in use pays its owner and angers the
    /// neighbours (issue #1792); public, empty and ruined ones, god mode and
    /// the scenario editor stay free. No money is lost or made on the way.
    /// </summary>
    public class DemolitionCompensationTests
    {
        static readonly long Start = GameCalendar.ToMilliseconds(2026, 1, 1);
        static readonly float2 At = float2.zero;

        World m_World;
        MunicipalBudget m_Budget;
        IndustryDef m_Works;
        EntityManager Em => m_World.EntityManager;

        [SetUp]
        public void SetUp()
        {
            GameSetup.Current = new GameSetup();
            GameSession.IsScenarioEditor = false;
            CommandQueue.Clear();
            CityMarkets.Reset();
            m_World = new World("Demolition test");
            Entity clock = Em.CreateEntity(typeof(SimClock));
            Em.SetComponentData(clock, SimClock.Create(42, Start));
            var catalog = new GoodsCatalog();
            catalog.Add(new GoodDef { Id = "parts", Name = "Parts", Cargo = CargoClass.General, WorldPriceCents = 100_00 });
            m_Works = new IndustryDef { Id = "works", Name = "Works" };
            m_Works.Outputs.Add(new GoodRate(0, 1_000));
            catalog.Add(m_Works);
            EconomySession.Prepare(catalog, new FixedFiscalRules());
            m_Budget = EconomySession.Start(42, Start, false).Budget;
            m_Budget.Receive("grants:test", 100_000_000_00);
        }

        [TearDown]
        public void TearDown()
        {
            m_World.Dispose();
            PoliticsSession.Reset();
            EconomySession.Reset();
            CommandQueue.Clear();
            CityMarkets.Reset();
            GameSetup.Current = new GameSetup();
        }

        /// <summary>A finished building of four homes of 85 m² on 400 m².</summary>
        Entity Block(float2 at, OwnerKind owner, int ownerId = 0)
        {
            Entity e = Em.CreateEntity(typeof(Building));
            PersistentIds.Assign(Em, e);
            Em.SetComponentData(e, new Building
            {
                Plot = new Rect2(at, new float2(0f, -1f), new float2(10f, 10f)),
                Footprint = new Rect2(at, new float2(0f, -1f), new float2(8f, 8f)),
                Floors = 4,
                GroundFloorHeight = 3f,
                UpperFloorHeight = 3f,
                HousingArea = 4 * 85f,
                Homes = 4,
                BuiltYear = 1990,
            });
            Em.AddComponentData(e, new BuildingOwner { Kind = owner, OwnerId = ownerId, BalanceCents = 1_000_00 });
            return e;
        }

        Entity Household(int id, Entity home, HomeTenure tenure, long mortgage = 0)
        {
            Entity e = Em.CreateEntity(typeof(Household));
            Em.SetComponentData(e, new Household
            {
                Id = (uint)id, HomeBuilding = home, Tenure = tenure, CashCents = 500_00, MortgageCents = mortgage,
                HomePriceCents = tenure == HomeTenure.Owner ? 90_000_00 : 0,
            });
            return e;
        }

        static long Value => LandSale.PriceCents(4 * 85f, 400f);

        DemolishBuildingCommand Demolish(float2 at, bool editor = false)
        {
            var command = new DemolishBuildingCommand(at, editor);
            command.Apply(Em, 1);
            return command;
        }

        long Cash(Entity household) => Em.GetComponentData<Household>(household).CashCents;

        [Test]
        public void TheHouseholdsThatOwnTheirHomesArePaid()
        {
            Entity block = Block(At, OwnerKind.OwnerOccupiers);
            Entity free = Household(1, block, HomeTenure.Owner);
            Entity indebted = Household(2, block, HomeTenure.Owner, mortgage: 30_000_00);
            Entity drowned = Household(3, block, HomeTenure.Owner, mortgage: 900_000_00);
            Entity tenant = Household(4, block, HomeTenure.Tenant);
            long before = m_Budget.BalanceCents;

            Assert.That(DemolitionCompensation.Quote(Em, At, false).TotalCents, Is.EqualTo(Value), "the price is known before the click");
            DemolishBuildingCommand done = Demolish(At);
            Assert.That(done.Removed, Is.True, done.Reason);
            Assert.That(done.CompensationCents, Is.EqualTo(Value));
            Assert.That(m_Budget.BalanceCents, Is.EqualTo(before - Value), "the city pays the value, once");

            long share = Value / 4;
            Assert.That(Cash(free), Is.EqualTo(500_00 + share));
            Assert.That(Cash(indebted), Is.EqualTo(500_00 + share - 30_000_00), "the bank gets its mortgage back first");
            Assert.That(Cash(drowned), Is.EqualTo(500_00), "nobody pays to lose a home");
            Assert.That(Cash(tenant), Is.EqualTo(500_00), "a tenant owns nothing here");
            Assert.That(Em.GetComponentData<Household>(free).Tenure, Is.EqualTo(HomeTenure.Tenant), "the deed went with the money");
            Assert.That(Em.GetComponentData<Household>(indebted).MortgageCents, Is.Zero);
            Assert.That(Em.GetComponentData<BuildingOwner>(block).BalanceCents, Is.EqualTo(1_000_00 + Value - 3 * share), "the flat that is let: its owner's account");

            // Asked again while it comes down: nothing more is paid.
            DemolishBuildingCommand again = Demolish(At);
            Assert.That(again.Removed, Is.False);
            Assert.That(m_Budget.BalanceCents, Is.EqualTo(before - Value));
            Assert.That(Cash(free), Is.EqualTo(500_00 + share));
        }

        [Test]
        public void ALandlordIsPaidOnTheBuildingsAccount()
        {
            Entity block = Block(At, OwnerKind.Landlord, 7);
            Entity tenant = Household(1, block, HomeTenure.Tenant);
            long before = m_Budget.BalanceCents;
            Assert.That(Demolish(At).CompensationCents, Is.EqualTo(Value));
            Assert.That(before - m_Budget.BalanceCents, Is.EqualTo(Value));
            Assert.That(Em.GetComponentData<BuildingOwner>(block).BalanceCents, Is.EqualTo(1_000_00 + Value));
            Assert.That(Cash(tenant), Is.EqualTo(500_00));
        }

        [Test]
        public void AFirmIsPaidForThePremisesItOwns()
        {
            Firm firm = EconomySession.Current.Found(m_Works, new FirmSite { Id = 1, Position = new MapPoint(0, 0), LandUse = "industrial", FloorAreaM2 = 340 });
            Entity block = Block(At, OwnerKind.Firm, firm.Id);
            Em.AddComponentData(block, new FirmSiteSlot { Id = 1, FirmId = firm.Id });
            long cash = firm.Cash;
            Assert.That(Demolish(At).CompensationCents, Is.EqualTo(Value));
            Assert.That(firm.Cash, Is.EqualTo(cash + Value));
            Assert.That(Em.GetComponentData<BuildingOwner>(block).BalanceCents, Is.EqualTo(1_000_00), "paid once");
        }

        [Test]
        public void ACityThatCannotPayDoesNotPullItDown()
        {
            Entity block = Block(At, OwnerKind.OwnerOccupiers);
            Entity owner = Household(1, block, HomeTenure.Owner);
            m_Budget.Pay("construction:roads", m_Budget.BalanceCents - Value + 1);
            long before = m_Budget.BalanceCents;
            Assert.That(DemolitionCompensation.Quote(Em, At, false).Refusal, Is.Not.Null);
            DemolishBuildingCommand refused = Demolish(At);
            Assert.That(refused.Removed, Is.False);
            Assert.That(WaysOut.IsMoneyRefusal(refused.Reason), Is.True, refused.Reason);
            Assert.That(refused.CompensationCents, Is.Zero);
            Assert.That(m_Budget.BalanceCents, Is.EqualTo(before));
            Assert.That(Cash(owner), Is.EqualTo(500_00));
            Assert.That(Em.GetComponentData<Household>(owner).Tenure, Is.EqualTo(HomeTenure.Owner));
            Assert.That(Em.HasComponent<UnderDemolition>(block), Is.False);
        }

        [Test]
        public void PublicEmptyAndUnfinishedBuildingsStayFree()
        {
            long before = m_Budget.BalanceCents;
            Household(1, Block(At, OwnerKind.Municipality, Expropriation.MunicipalPropertyId), HomeTenure.Tenant);
            Household(2, Block(new float2(100f, 0f), OwnerKind.State), HomeTenure.Tenant);
            Block(new float2(200f, 0f), OwnerKind.Landlord, 3); // nobody lives or works there
            Entity site = Block(new float2(300f, 0f), OwnerKind.Landlord, 3);
            Em.AddComponentData(site, new UnderConstruction { StartMs = Start, EndMs = Start + 1 });
            for (int i = 0; i < 4; i++)
            {
                DemolishBuildingCommand done = Demolish(new float2(100f * i, 0f));
                Assert.That(done.Removed, Is.True, $"building {i}: {done.Reason}");
                Assert.That(done.CompensationCents, Is.Zero, $"building {i}");
            }

            Assert.That(m_Budget.BalanceCents, Is.EqualTo(before));
        }

        [Test]
        public void ARuinIsNotPaidFor()
        {
            var facts = new DemolitionFacts { Owner = OwnerKind.Landlord, Finished = true, InUse = true, FloorAreaM2 = 100f, PlotAreaM2 = 100f };
            Assert.That(DemolitionRules.CompensationCents(facts), Is.EqualTo(LandSale.PriceCents(100f, 100f)));
            facts.Ruin = true;
            Assert.That(DemolitionRules.CompensationCents(facts), Is.Zero);
        }

        [Test]
        public void TheScenarioEditorAndGodModeStayFree()
        {
            Entity block = Block(At, OwnerKind.OwnerOccupiers);
            Entity owner = Household(1, block, HomeTenure.Owner);
            Entity other = Block(new float2(100f, 0f), OwnerKind.OwnerOccupiers);
            Household(2, other, HomeTenure.Owner);
            long before = m_Budget.BalanceCents;
            Assert.That(Demolish(At, editor: true).Removed, Is.True);
            GameSetup.Current.Cheats |= Cheats.GodModeGovernment;
            Assert.That(Demolish(new float2(100f, 0f)).Removed, Is.True);
            Assert.That(m_Budget.BalanceCents, Is.EqualTo(before));
            Assert.That(Cash(owner), Is.EqualTo(500_00));
        }

        [Test]
        public void ClearingAnAreaAddsItUpAndCostsWhatTheCardSays()
        {
            var items = new List<AreaBulldoze.Item>();
            for (int i = 0; i < 3; i++)
            {
                var at = new float2(100f * i, 0f);
                Entity block = Block(at, i == 2 ? OwnerKind.Municipality : OwnerKind.Landlord, 1);
                Household(i + 1, block, HomeTenure.Tenant);
                items.Add(new AreaBulldoze.Item(DemolitionFilter.Buildings, new DemolishBuildingCommand(at, editor: false), default, 6f));
            }

            AreaBill bill = AreaBulldozeBill.Of(Em, items);
            Assert.That(bill.Compensated, Is.EqualTo(2), "the municipality's own is free");
            Assert.That(bill.CompensationCents, Is.EqualTo(2 * Value));
            Assert.That(bill.NetCents, Is.EqualTo(-2 * Value));
            Assert.That(bill.Affordable(m_Budget), Is.True);
            long before = m_Budget.BalanceCents;
            foreach (AreaBulldoze.Item item in items) item.Command.Apply(Em, 1);
            Assert.That(before - m_Budget.BalanceCents, Is.EqualTo(bill.CompensationCents), "the card's sum is the sum paid");
        }

        [Test]
        public void TheNeighboursReactOnceForADaysClearing()
        {
            var w = new PoliticsWorld(new SimpleRules(), new PoliticsServices { Voters = new StubVoters { Count = () => 400, Seed = 5 } }, 42, Start);
            w.StepDay(Start);
            PoliticsSession.Use(w);
            Household(1, Block(At, OwnerKind.Landlord, 1), HomeTenure.Tenant);
            Household(2, Block(new float2(60f, 0f), OwnerKind.Landlord, 1), HomeTenure.Tenant);
            Block(new float2(120f, 0f), OwnerKind.Landlord, 1);

            NewsItem Story() => w.News.Items.SingleOrDefault(n => n.Headline == DemolitionAnger.Headline);
            Demolish(new float2(120f, 0f));
            Assert.That(Story(), Is.Null, "nobody minds an empty building");
            Demolish(At);
            int first = Story().Sentiment;
            Assert.That(first, Is.LessThan(0));
            Assert.That(Story().PartyId, Is.EqualTo(w.MayorPartyId));
            Assert.That(w.News.EffectOn(w.MayorPartyId, new MapPoint(50, 0), w.Day), Is.LessThan(w.News.EffectOn(w.MayorPartyId, new MapPoint(5_000, 0), w.Day)), "worse next door");
            Demolish(new float2(60f, 0f));
            Assert.That(Story().Sentiment, Is.LessThan(first), "one story, that grew");
        }
    }
}
