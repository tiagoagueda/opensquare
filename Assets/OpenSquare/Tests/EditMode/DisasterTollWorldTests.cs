using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Disasters;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Modding;
using OpenSquare.Core.People;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Zoning;
using OpenSquare.Scripting;
using OpenSquare.Simulation;
using OpenSquare.Simulation.Assets;
using OpenSquare.Simulation.Disasters;
using OpenSquare.Simulation.People;
using OpenSquare.Simulation.Zoning;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Whom and what a disaster takes in the world (#1817): nobody evacuated, trees blown down and not repaired beside
    /// a statue that is, and the state's aid on the accounts of the owners who paid for the repairs.
    /// </summary>
    public class DisasterTollWorldTests
    {
        const uint Seed = 1;
        World m_World;
        AssetCatalog m_CatalogBefore;
        ModPackage m_Package;

        EntityManager Em => m_World.EntityManager;

        [SetUp]
        public void SetUp()
        {
            m_World = new World("disaster toll");
            MapSession.Open(new TerrainMap(MapDefinition.Create(2048f, 2048f, 8f), new FlatHeightSource(10f)), "Disaster toll");
            DisasterDamage.Reset();
            m_CatalogBefore = AssetCatalog.Current;
            var files = new Dictionary<string, string>();
            foreach (string id in new[] { "tree-lime", "statue" })
            {
                files[$"assets/{id}/asset.toml"] = $"id = \"{id}\"\ntype = \"prop\"\nmodel = \"model.glb\"\nwidth_m = 4\ndepth_m = 4\nheight_m = 8\n";
                files[$"assets/{id}/model.glb"] = "x";
            }

            m_Package = ModPackage.FromMemory("id = \"test.toll\"\nname = \"t\"\nversion = \"1.0.0\"\n", files);
            AssetCatalog.Current = AssetCatalog.Build(new[] { m_Package }, new List<string>());
        }

        [TearDown]
        public void TearDown()
        {
            AssetCatalog.Current = m_CatalogBefore;
            m_Package.Dispose();
            EconomySession.Reset();
            DisasterDamage.Reset();
            MapSession.Close();
            m_World.Dispose();
        }

        SimClock Clock(int day)
        {
            SimClock clock = SimClock.Create(Seed, GameCalendar.DefaultStartMs + day * GameCalendar.MsPerDay);
            using EntityQuery q = Em.CreateEntityQuery(typeof(SimClock));
            Entity e = q.CalculateEntityCount() == 1 ? q.GetSingletonEntity() : Em.CreateEntity(typeof(SimClock));
            Em.SetComponentData(e, clock);
            return clock;
        }

        Entity House(float x, float z)
        {
            Entity e = Em.CreateEntity(typeof(Building), typeof(BuildingOwner));
            PersistentIds.Assign(Em, e);
            Em.SetComponentData(e, new Building
            {
                Plot = new Rect2(new float2(x, z), new float2(0f, -1f), new float2(11f, 11f)),
                Footprint = new Rect2(new float2(x, z), new float2(0f, -1f), new float2(10f, 10f)),
                GroundLevel = 10f, Floors = 2, GroundFloorHeight = 3f, UpperFloorHeight = 3f, HousingArea = 640f, Homes = 8, BuiltYear = 2000,
            });
            Em.SetComponentData(e, new BuildingOwner { Kind = OwnerKind.Landlord, OwnerId = 1 });
            return e;
        }

        // Two hundred people living alone in one building.
        void People(Entity home)
        {
            for (uint i = 1; i <= 200; i++)
            {
                Entity e = Em.CreateEntity(typeof(Household));
                Em.SetComponentData(e, new Household { Id = i, HomeId = 1, HomeBuilding = home, HomePosition = new float3(0f, 10f, 0f) });
                Em.AddBuffer<Person>(e).Add(new Person { Id = i, JobId = -1, BirthDay = -40 * 365 });
            }
        }

        HashSet<uint> Living()
        {
            using EntityQuery q = Em.CreateEntityQuery(typeof(Household));
            using var all = q.ToComponentDataArray<Household>(Unity.Collections.Allocator.Temp);
            return new HashSet<uint>(all.Select(h => h.Id));
        }

        CasualtyCount Slide() => NaturalCasualties.Landslide(Em, 1, (x, z) => 6f, (x, z) => 0, new float4(-600f, -600f, 600f, 600f));

        [Test]
        public void ASlideTakesThePeopleAtHome()
        {
            Clock(0);
            People(House(0f, 0f));
            CasualtyCount taken = Slide();
            Assert.That(taken.Deaths, Is.GreaterThan(20), "six metres of debris on a building of two floors");
            Assert.That(Living().Count, Is.EqualTo(200 - taken.Deaths), "the dead leave the city's people");
        }

        [Test]
        public void ASlideTakesNobodyWhoWasEvacuated()
        {
            SimClock clock = Clock(0);
            People(House(0f, 0f));
            EvacuationLedger ledger = m_World.GetOrCreateSystemManaged<EvacuationSystem>().Ledger;
            long earlier = clock.CalendarMs - 6 * GameCalendar.MsPerHour;
            var zone = new EvacuationZone { Reason = "slide" };
            zone.Circles.Add(new EvacuationCircle(0f, 0f, 500f));
            Assert.That(ledger.Order(zone, earlier), Is.GreaterThan(0));
            var homes = new List<EvacuationHome>();
            for (uint i = 1; i <= 200; i++) homes.Add(new EvacuationHome { HouseholdId = i, People = 1, Car = true });
            ledger.Step(earlier, Seed, homes, null, new[] { new EvacuationExit { Id = 1, X = 1000f, Z = 0f } });
            var away = new HashSet<uint>(homes.Select(h => h.HouseholdId).Where(id => ledger.IsAway(id, clock.CalendarMs)));
            Assert.That(away.Count, Is.GreaterThan(100), "most people leave when told");

            CasualtyCount taken = Slide();
            Assert.That(Living().IsSupersetOf(away), Is.True, "everybody who left lives");
            Assert.That(taken.Deaths + taken.Injured, Is.LessThanOrEqualTo(200 - away.Count), "only those who stayed are hurt");
        }

        [Test]
        public void ATreeIsBlownDownAndAStatueRepaired()
        {
            Clock(0);
            var tree = AssetCatalog.Current.Find("test.toll/tree-lime").Key;
            var statue = AssetCatalog.Current.Find("test.toll/statue").Key;
            PlacedAssets.Place(Em, tree, new float2(-5f, 0f), 0f);
            PlacedAssets.Place(Em, statue, new float2(5f, 0f), 0f);

            DamageSummary shaken = DisasterDamage.At(Em, 0f, 0f, 400f, 1000, DisasterHazard.Shaking, 1);
            Assert.That(PlacedAssets.All(Em).Count, Is.EqualTo(2), "an earthquake fells no trees");
            Assert.That(shaken.Toll.Destroyed + shaken.Toll.Damaged, Is.EqualTo(1), "the statue alone counts");

            DisasterDamage.Reset();
            DamageSummary blown = DisasterDamage.At(Em, 0f, 0f, 400f, 1000, DisasterHazard.Wind, 2);
            List<PlacedAsset> left = PlacedAssets.All(Em);
            Assert.That(left.Count, Is.EqualTo(1), "the tree is gone");
            Assert.That(blown.Toll.Destroyed + blown.Toll.Damaged, Is.EqualTo(1));
            Assert.That(DisasterDamage.City.Count, Is.EqualTo(1), "and only the statue waits for its repair");
        }

        [Test]
        public void TheStatesAidReachesTheOwnersWhoPaid()
        {
            SimClock clock = Clock(0);
            string packages = FreightFixtures.Packages;
            List<FiscalProfile> profiles = EconomyContent.FiscalFromSource("core.economy",
                File.ReadAllText(Path.Combine(packages, "core.economy", "economy", "fiscal.lua")), "economy/fiscal.lua", clock);
            using Ruleset rules = Ruleset.FromSource("core.rules-portugal",
                File.ReadAllText(Path.Combine(packages, "core.rules-portugal", "rulesets", "portugal.lua")), "rulesets/portugal.lua", clock);
            EconomySession.Prepare(FreightFixtures.Goods, new RulesetFiscalRules(rules, FiscalProfile.For(profiles, rules.FullId), clock));

            Entity a = House(0f, 0f), b = House(60f, 0f), sold = House(120f, 0f);
            foreach (Entity e in new[] { a, b, sold }) DisasterDamage.Hit(Em, e, 900, DisasterHazard.Ground, 5);
            DisasterDamage.Going(Em, sold);
            Em.DestroyEntity(sold);
            DamageSystem system = m_World.GetOrCreateSystemManaged<DamageSystem>();
            DamageEvent ev = DisasterDamage.City.Events.Single();
            for (int day = 0; day <= 1500 && !ev.Over; day += 15) system.Run(Em, Clock(day));

            Assert.That(ev.Over, Is.True);
            Assert.That(ev.OwnersPaidCents, Is.GreaterThan(0L));
            Assert.That(ev.OwnerAidCents, Is.EqualTo(ev.OwnersPaidCents / 5).Within(4L), "a fifth of what they paid, in Portugal");
            long balanceA = Em.GetComponentData<BuildingOwner>(a).BalanceCents, balanceB = Em.GetComponentData<BuildingOwner>(b).BalanceCents;
            Assert.That(balanceA + balanceB, Is.EqualTo(ev.OwnerAidCents - ev.OwnersPaidCents), "on their accounts, not only in the report");
            Assert.That(balanceA, Is.EqualTo(balanceB).Within(4L), "each for their own building");
        }

        /// <summary>Portugal's rules: a fifth of what owners paid, from the ninetieth day.</summary>
        static Ruleset Portugal(SimClock clock)
        {
            string packages = FreightFixtures.Packages;
            List<FiscalProfile> profiles = EconomyContent.FiscalFromSource("core.economy",
                File.ReadAllText(Path.Combine(packages, "core.economy", "economy", "fiscal.lua")), "economy/fiscal.lua", clock);
            Ruleset rules = Ruleset.FromSource("core.rules-portugal",
                File.ReadAllText(Path.Combine(packages, "core.rules-portugal", "rulesets", "portugal.lua")), "rulesets/portugal.lua", clock);
            EconomySession.Prepare(FreightFixtures.Goods, new RulesetFiscalRules(rules, FiscalProfile.For(profiles, rules.FullId), clock));
            return rules;
        }

        void Owned(Entity house, OwnerKind kind, int owner) => Em.SetComponentData(house, new BuildingOwner { Kind = kind, OwnerId = owner });

        long Balance(Entity house) => Em.GetComponentData<BuildingOwner>(house).BalanceCents;

        [Test]
        public void TheStatesAidFollowsWhoPaidAfterASaleAndADemolition()
        {
            using Ruleset rules = Portugal(Clock(0));
            Entity sold = House(0f, 0f), othersOfSeller = House(60f, 0f), gone = House(120f, 0f), othersOfBuilder = House(180f, 0f), kept = House(240f, 0f);
            Owned(sold, OwnerKind.Landlord, 1);
            Owned(othersOfSeller, OwnerKind.Landlord, 1);
            Owned(gone, OwnerKind.Landlord, 2);
            Owned(othersOfBuilder, OwnerKind.Landlord, 2);
            Owned(kept, OwnerKind.Landlord, 3);
            foreach (Entity e in new[] { sold, gone, kept }) DisasterDamage.Hit(Em, e, 900, DisasterHazard.Ground, 5);
            DamageSystem system = m_World.GetOrCreateSystemManaged<DamageSystem>();
            DamageEvent ev = DisasterDamage.City.Events.Single();
            int day = 0;
            for (; day <= 75; day += 15) system.Run(Em, Clock(day));
            long bySeller = -Balance(sold), byBuilder = -Balance(gone);
            Assert.That(bySeller, Is.GreaterThan(0L));
            Assert.That(byBuilder, Is.GreaterThan(0L));
            Assert.That(ev.OwnerAidCents, Is.Zero, "not yet");

            Owned(sold, OwnerKind.Landlord, 9); // its new owner pays from now on
            DisasterDamage.Going(Em, gone);
            Em.DestroyEntity(gone);
            for (; day <= 1500 && !ev.Over; day += 15) system.Run(Em, Clock(day));
            Assert.That(ev.Over, Is.True);
            Assert.That(Balance(othersOfSeller), Is.EqualTo(bySeller / 5).Within(2L), "the seller, for what the seller paid");
            Assert.That(Balance(othersOfBuilder), Is.EqualTo(byBuilder / 5).Within(2L), "though the building is gone");
            Assert.That(Balance(sold), Is.LessThan(0L));
            Assert.That(ev.OwnerAidCents, Is.EqualTo(ev.OwnersPaidCents / 5).Within(6L));
        }

        [Test]
        public void TheStatesAidFollowsAHouseholdAndEndsWithIt()
        {
            using Ruleset rules = Portugal(Clock(0));
            Entity home = House(0f, 0f), next = House(60f, 0f);
            Owned(home, OwnerKind.OwnerOccupiers, 0);
            var households = new Entity[2];
            for (int i = 0; i < 2; i++)
            {
                households[i] = Em.CreateEntity(typeof(Household));
                Em.SetComponentData(households[i], new Household { Id = (uint)i + 1, HomeId = 1, HomeBuilding = home, Tenure = HomeTenure.Owner });
                Em.AddBuffer<Person>(households[i]).Add(new Person { Id = (uint)i + 1, JobId = -1, BirthDay = -40 * 365 });
            }

            DisasterDamage.Hit(Em, home, 300, DisasterHazard.Ground, 5); // still lived in
            for (int i = 0; i < 3; i++) DisasterDamage.Hit(Em, House(200f + 60f * i, 0f), 900, DisasterHazard.Ground, 5);
            DamageSystem system = m_World.GetOrCreateSystemManaged<DamageSystem>();
            DamageEvent ev = DisasterDamage.City.Events.Single();
            int day = 0;
            for (; day <= 60; day += 15) system.Run(Em, Clock(day));
            long paid = -Balance(home);
            Assert.That(paid, Is.GreaterThan(0L));
            Assert.That(ev.OwnerAidCents, Is.Zero, "not yet");

            // One moves away, the other leaves the city.
            Household mover = Em.GetComponentData<Household>(households[0]);
            mover.HomeBuilding = next;
            mover.Tenure = HomeTenure.Tenant;
            long cash = mover.CashCents;
            Em.SetComponentData(households[0], mover);
            Em.DestroyEntity(households[1]);
            long left = Balance(home);
            for (; day <= 1500 && !ev.Over; day += 15) system.Run(Em, Clock(day));
            Assert.That(ev.Over, Is.True);
            Assert.That(Em.GetComponentData<Household>(households[0]).CashCents - cash, Is.EqualTo(paid / 10).Within(10L), "a fifth of its half, and of the odd cent of each day's bill, which the first pays");
            Assert.That(Balance(home), Is.LessThanOrEqualTo(left), "and nothing to the building it left");
            Assert.That(ev.OwnerAidCents, Is.LessThan(ev.OwnersPaidCents / 5), "what the one that is gone paid is not counted as given");
        }
    }
}
