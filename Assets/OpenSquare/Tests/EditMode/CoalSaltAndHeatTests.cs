using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Geology;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Terrain.Layers;
using OpenSquare.Core.Utilities;

namespace OpenSquare.Tests
{
    /// <summary>Coal, salt and geothermal heat have mines, plants and buyers (issue #1812).</summary>
    public class CoalSaltAndHeatTests
    {
        const float Size = 8_000f;
        const float Ground = 120f;
        const long Hour = 3_600_000;
        static readonly long Start = GameCalendar.ToMilliseconds(2026, 1, 1);

        static FacilityType Heat => UtilityCatalog.Facility(GeothermalWells.HeatTypeId);
        static FacilityType Power => UtilityCatalog.Facility(GeothermalWells.PowerTypeId);

        /// <summary>The place with most heat in reach of a plant, on ground of one kind.</summary>
        static ResourceDeposits Field(GeologyUnit unit, FacilityType type, out MapPoint best)
        {
            var deposits = new ResourceDeposits(new GeologyModel(3, 0f, (x, z) => unit, (x, z) => Ground), new NumberLayerSet(0f, 0f, Size, Size, 8f));
            best = default;
            double most = -1;
            for (int z = 1_200; z < Size - 1_200; z += 800)
            {
                for (int x = 1_200; x < Size - 1_200; x += 800)
                {
                    var at = new MapPoint(x, z);
                    double here = GeothermalWells.Mwh(deposits, type, at, ResourceView.True);
                    if (here <= most) continue;
                    most = here;
                    best = at;
                }
            }

            return deposits;
        }

        static void Survey(ResourceDeposits deposits, MapPoint at)
        {
            foreach ((int i, int j) in deposits.CellsAround(at.X, at.Z, 1_200f)) deposits.RecordSurvey(ResourceKind.Geothermal, i, j, 0);
        }

        [Test]
        public void GeothermalPlantsAreInTheCatalogue()
        {
            Assert.That(Heat.Kind, Is.EqualTo(UtilityKind.Heating));
            Assert.That(Power.Kind, Is.EqualTo(UtilityKind.Power));
            Assert.That(GeothermalWells.IsWell(Heat) && GeothermalWells.IsWell(Power), Is.True);
            Assert.That(GeothermalWells.IsWell(UtilityCatalog.Facility("heat.biomass_plant")), Is.False);
            Assert.That(WasteHeat.HeatMeritCentsPerMwh(Heat), Is.GreaterThan(0L).And.LessThan(WasteHeat.HeatMeritCentsPerMwh(UtilityCatalog.Facility("heat.biomass_plant"))),
                "after waste heat, before fuel");
            Assert.That(GeothermalWells.HeatWatts(Power, 12_000_000), Is.EqualTo(100_000_000.0).Within(1.0), "12 % of the heat becomes electricity");
        }

        [Test]
        public void AHeatingPlantNeedsASurveyAndAPermit()
        {
            ResourceDeposits deposits = Field(GeologyUnit.MarlBasin, Heat, out MapPoint at);
            var permits = new ExtractionPermits();
            Assert.That(GeothermalWells.Refusal(deposits, permits, Heat, at), Is.Not.Null, "nobody has looked");
            Survey(deposits, at);
            string permit = GeothermalWells.Refusal(deposits, permits, Heat, at);
            Assert.That(permit, Is.Not.Null.And.Contains("permit"));
            permits.Grant(GeothermalWells.Resource, at, 100, 0);
            Assert.That(GeothermalWells.Refusal(deposits, permits, Heat, at), Is.Null);
            Assert.That(GeothermalWells.Refusal(deposits, permits, Power, at), Is.Not.Null, "1,800 m down it is not hot enough for steam");
        }

        [Test]
        public void APowerPlantStandsOnVolcanicGround()
        {
            ResourceDeposits deposits = Field(GeologyUnit.Volcanic, Power, out MapPoint at);
            Survey(deposits, at);
            Assert.That(GeothermalWells.Refusal(deposits, null, Power, at), Is.Null);
            Assert.That(GeothermalWells.Capacity(Power, GeothermalWells.Mwh(deposits, Power, at, ResourceView.True)), Is.GreaterThan(Power.Capacity / 2));
        }

        [Test]
        public void HeatDrawnLeavesTheGroundAndThePlantFades()
        {
            ResourceDeposits deposits = Field(GeologyUnit.MarlBasin, Heat, out MapPoint at);
            double before = GeothermalWells.Mwh(deposits, Heat, at, ResourceView.True), owed = 0, left = 0;
            GeothermalWells.Step(deposits, Heat, at, 0, 0, ref owed, ref left, true);
            Assert.That(left, Is.EqualTo(before));
            GeothermalWells.Step(deposits, Heat, at, 10_000_000, 10 * Hour, ref owed, ref left, false);
            Assert.That(owed, Is.EqualTo(100.0).Within(1e-6), "too little to take yet");
            GeothermalWells.Step(deposits, Heat, at, 10_000_000, 10 * Hour, ref owed, ref left, false);
            Assert.That(owed, Is.EqualTo(0.0));
            Assert.That(left, Is.EqualTo(before - 200.0).Within(1e-3));
            Assert.That(GeothermalWells.Mwh(deposits, Heat, at, ResourceView.True), Is.EqualTo(left).Within(before * 1e-5));

            double full = GeothermalWells.FullMwh(Heat);
            Assert.That(GeothermalWells.Capacity(Heat, full), Is.EqualTo(Heat.Capacity));
            Assert.That(GeothermalWells.Capacity(Heat, full / 2), Is.EqualTo(Heat.Capacity / 2));
            Assert.That(GeothermalWells.Capacity(Heat, full / 100), Is.EqualTo(0L), "worked out");
        }

        [Test]
        public void CoalPlantsBurnTonnesThatMatchTheirBill()
        {
            FacilityType coal = UtilityCatalog.Facility("power.coal");
            Assert.That(PowerPlants.CoalKgPerDay(coal, coal.Capacity), Is.EqualTo(411_522L).Within(2L), "50 MW at 36 %, 8.1 kWh a kilogram");
            Assert.That(PowerPlants.CoalKgPerDay(UtilityCatalog.Facility("power.oil"), 10_000_000), Is.EqualTo(0L));
            Assert.That(PowerPlants.CoalCentsPerTonne, Is.EqualTo(12_150.0).Within(1e-6));
        }

        // ---- The economy ---------------------------------------------------

        /// <summary>Ore and steel; later also coal, which the steel mill then needs.</summary>
        static GoodsCatalog Catalog(bool withCoal)
        {
            var c = new GoodsCatalog();
            if (withCoal) c.Add(new GoodDef { Id = "coal", Sector = GoodSector.Primary, Cargo = CargoClass.Bulk, WorldPriceCents = 120_00 });
            c.Add(new GoodDef { Id = "ore", Sector = GoodSector.Primary, Cargo = CargoClass.Bulk, WorldPriceCents = 120_00 });
            c.Add(new GoodDef { Id = "metals", Cargo = CargoClass.General, WorldPriceCents = 900_00 });
            if (withCoal)
            {
                var mine = new IndustryDef { Id = "coal_mine", SkillMixMilli = new[] { 1000, 0, 0, 0 }, StartWorkers = 2 };
                mine.Outputs.Add(new GoodRate(c.Good("coal").Index, 6_000));
                c.Add(mine);
            }

            var mill = new IndustryDef { Id = "steel_mill", SkillMixMilli = new[] { 1000, 0, 0, 0 }, StartWorkers = 2 };
            mill.Inputs.Add(new GoodRate(c.Good("ore").Index, 2_000));
            if (withCoal) mill.Inputs.Add(new GoodRate(c.Good("coal").Index, 800));
            mill.Outputs.Add(new GoodRate(c.Good("metals").Index, 1_000));
            c.Add(mill);
            return c;
        }

        static EconomyWorld World(GoodsCatalog catalog)
        {
            var links = new FixedConnections();
            links.Set(new[] { new ExternalLinkView { Id = 1, Mode = TransportMode.Road, Position = new MapPoint(-5000, 0), RegionId = 0 } });
            var services = new EconomyServices { Households = new SyntheticHouseholds(0, new MapPoint(0, 0), 1500, 5), Sites = new VirtualSites(), Connections = links };
            return new EconomyWorld(catalog, new FixedFiscalRules(), services, 5, Start);
        }

        static Firm Open(EconomyWorld w, string industry)
        {
            Assert.That(w.Services.Sites.TryFindSite("industrial", 0, 60, null, new MapPoint(0, 0), out FirmSite site), Is.True);
            Firm f = w.Found(w.Catalog.Industry(industry), site);
            for (int i = 0; i < 2; i++) f.Employees.Add(new Employee { PersonId = -100 - 10 * f.Id - i, HouseholdId = -1, Skill = SkillLevel.Basic, RegionId = -1 });
            return f;
        }

        [Test]
        public void PowerPlantsBuyFromTheTownsMineFirst()
        {
            GoodsCatalog c = Catalog(true);
            EconomyWorld w = World(c);
            Firm mine = Open(w, "coal_mine");
            int coal = c.Good("coal").Index;
            mine.Stock[coal] = 30_000;
            long cash = mine.Cash;
            Assert.That(w.BuyPlantFuel("coal", 50_000, 121_50), Is.EqualTo(30_000L), "all the mine has");
            Assert.That(mine.Stock[coal], Is.EqualTo(0L));
            Assert.That(mine.Cash - cash, Is.EqualTo(30 * 120_00L), "at its own price");
            Assert.That(mine.ThisMonth.Sales, Is.EqualTo(30 * 120_00L));
            Assert.That(w.GoodsThisMonth[coal].ConsumedMu, Is.EqualTo(50_000L));
            Assert.That(w.GoodsThisMonth[coal].ImportedMu, Is.EqualTo(20_000L), "the rest comes from outside");

            mine.Stock[coal] = 30_000;
            Assert.That(w.BuyPlantFuel("coal", 10_000, 100_00), Is.EqualTo(0L), "not at more than the plants pay");
            Assert.That(w.BuyPlantFuel("peat", 10_000, 100_00), Is.EqualTo(0L), "a town without the good buys none");
        }

        [Test]
        public void ASaveFromBeforeCoalKeepsItsSteelMillAtWork()
        {
            EconomyWorld old = World(Catalog(false));
            Firm before = Open(old, "steel_mill");
            before.Stock[old.Catalog.Good("ore").Index] = 40_000;
            using var stream = new MemoryStream();
            using (var writer = new BinaryWriter(stream, Encoding.UTF8, true)) old.Write(writer);

            GoodsCatalog c = Catalog(true);
            var loaded = new EconomyWorld(c, new FixedFiscalRules(), new EconomyServices(), old.Seed, 0);
            stream.Position = 0;
            using (var reader = new BinaryReader(stream)) loaded.Read(reader);
            Firm mill = loaded.Firms.Single();
            int coal = c.Good("coal").Index;
            Assert.That(mill.Stock[c.Good("ore").Index], Is.EqualTo(40_000L), "goods are kept by name, not by place");
            Assert.That(mill.Stock[coal], Is.EqualTo(800L * 2 * loaded.Tuning.InputStockDays));

            long now = loaded.NowMs;
            for (int h = 0; h < 24 * 20; h++) loaded.Step(now += Hour);
            Assert.That(loaded.GoodsThisMonth[coal].ImportedMu, Is.GreaterThan(0L), "the world sells it coal");
            Assert.That(loaded.GoodsThisMonth[c.Good("metals").Index].ProducedMu, Is.GreaterThan(1_000L * 2 * 10), "and it keeps working");
        }
    }
}
