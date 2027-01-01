using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Geology;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Terrain.Layers;
using OpenSquare.Core.Utilities;
using OpenSquare.Core.Zoning;
using OpenSquare.Simulation;
using OpenSquare.Simulation.Economy;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Utilities;
using OpenSquare.Simulation.Zoning;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// A quarry in a real town (issue #1811, <see cref="PitSurroundings"/>):
    /// south of a street, with houses' land across it, dug through the game's own
    /// ground, buildings, lines and money.
    /// </summary>
    public class PitsInTheCityTests
    {
        const float Ground = 10f;
        const string Rock = "aggregates";
        static readonly MapPoint At = new MapPoint(0, -60);
        static readonly SiteOutput Output = new SiteOutput(43_800, 876_000);

        World m_World;
        TerrainMap m_Map;
        ResourceDeposits m_Deposits;
        ExtractionPermits m_Permits;
        Firm m_Firm;

        EntityManager Em => m_World.EntityManager;

        [SetUp]
        public void SetUp()
        {
            ZoneCatalog.Set(new[]
            {
                new ZoneRules
                {
                    Index = 0, Id = "houses", Name = "Houses", Group = "residential", PlanClasses = new[] { LandUse.Residential },
                    MaxHeight = 10f, MaxFloorAreaRatio = 0.6f, MaxSiteCoverage = 0.4f, FrontSetback = 5f, SideSetback = 3f, RearSetback = 6f,
                    MinFrontage = 12f, MaxFrontage = 20f, MinDepth = 25f, MaxDepth = 40f, Uses = new[] { new UseShare(BuildingUse.Housing, 1000, 1000) },
                },
            }, new ConstructionRules());
            m_Map = new TerrainMap(MapDefinition.Create(2048f, 2048f, 8f), new FlatHeightSource(Ground));
            m_Map.LandUsePlan.Paint(new float2(0f, 140f), 140f, (byte)LandUse.Residential);
            ZoningMap.Paint(m_Map, new float2(0f, 140f), 140f, ZoneCatalog.Zones[0]); // up to the street, not over it
            MapSession.Open(m_Map, "Pits in the city");
            m_World = new World("Pits in the city test");
            m_World.CreateSystem<SimClockSystem>();
            RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(-450f, Ground, 0f), new float3(450f, Ground, 0f)));

            Entity quarry = Em.CreateEntity(typeof(Building));
            PersistentIds.Assign(Em, quarry);
            Em.SetComponentData(quarry, new Building
            {
                Plot = new Rect2(new float2(0f, -60f), new float2(0f, 1f), new float2(45f, 45f)),
                Footprint = new Rect2(new float2(0f, -60f), new float2(0f, 1f), new float2(8f, 6f)),
                GroundLevel = Ground, Floors = 1, PlotKey = 1,
            });

            EconomySession.Reset();
            var catalog = new GoodsCatalog();
            catalog.Add(new GoodDef { Id = "stone", Name = "Stone", WorldPriceCents = 15_00 });
            var industry = new IndustryDef { Id = "quarry", Name = "Quarry", Resource = Rock };
            industry.Outputs.Add(new GoodRate(0, 1_000));
            catalog.Add(industry);
            EconomySession.Prepare(catalog, new FixedFiscalRules());
            m_Firm = EconomySession.Start(42, GameCalendar.DefaultStartMs, false).Found(industry, new FirmSite { Id = 1, Position = At, LandUse = "industrial", FloorAreaM2 = 2_000 });
            m_Firm.Cash = 1_000_000_00;

            m_Deposits = new ResourceDeposits(new GeologyModel(3, 0f, (x, z) => GeologyUnit.Limestone, (x, z) => Ground), m_Map.NumberLayers);
            m_Permits = new ExtractionPermits();
            m_Permits.Grant(Rock, At, 300, 0);
        }

        [TearDown]
        public void TearDown()
        {
            m_World.Dispose();
            EconomySession.Reset();
            PlotService.Clear();
            ZoneCatalog.Clear();
            RoadEngineering.Reset();
            MapSession.Close();
        }

        void Work(int days)
        {
            var works = new PitWorks(m_Deposits, new TerrainPitGround(m_Map), m_Permits, OpenPitSession.Current, new PitSurroundings(Em));
            for (int day = 0; day < days; day++)
            {
                if (works.Remaining(Rock, At, 2_000, Output) > 0) works.Haulage(Rock, At, 2_000, 2_500.0, Output);
            }
        }

        float Delta(float x, float z) => m_Map.HeightAt(new float2(x, z)) - Ground;

        PitSite Site => OpenPitSession.Current.Find(Rock, At);

        List<ulong> HousePlots() => PlotService.Get(Em, m_Map).Plots.Where(p => p.Area.Centre.y > 0f).Select(p => p.Key).ToList();

        [Test]
        public void ItSpreadsBehindItsYardAndTheHousesAcrossTheStreetKeepTheirPlots()
        {
            List<ulong> before = HousePlots();
            Assert.That(before, Is.Not.Empty);
            Work(1_500);
            Assert.That(Site.ReachM, Is.GreaterThan(85f), "wide enough to reach across, had it bought that land");
            Assert.That(HousePlots(), Is.EqualTo(before));
            Assert.That(OpenPitSession.Holds(m_Map, new float2(0f, 40f)), Is.False);
            Assert.That(m_Firm.Cash, Is.EqualTo(1_000_000_00 - Site.Land.Count * 64L * PitWorks.LandCentsPerM2), "it paid for what it holds");
            Assert.That(m_Firm.Cash, Is.GreaterThan(0L));
            Assert.That(Delta(0f, -60f), Is.EqualTo(0f).Within(0.01f), "its building stands on level ground");
            Assert.That(Delta(0f, 0f), Is.EqualTo(0f).Within(0.01f), "and so does the street");
            Assert.That(Delta(0f, -100f), Is.LessThan(-1f), "it digs behind");
        }

        [Test]
        public void ItSpendsHalfOfWhatTheFirmHas()
        {
            Assert.That(new PitSurroundings(Em).LandMoney(Rock, At), Is.EqualTo(500_000_00L));
            Assert.That(new PitSurroundings(Em).LandMoney(Rock, new MapPoint(5, 5)), Is.EqualTo(0L), "no firm there");
        }

        [TestCase(true)]
        [TestCase(false)]
        public void ALineAcrossThePermitKeepsItsGround(bool overhead)
        {
            LineType type = UtilityCatalog.Lines.First(l => overhead ? l.Overhead && l.Kind == UtilityKind.Power : l.Kind == UtilityKind.Water && !l.Overhead);
            var a = new float3(-320f, Ground, -130f);
            var b = new float3(320f, Ground, -130f);
            Assert.That(UtilityEditor.BuildLine(Em, type, a, b, true, out string reason, out _), Is.Not.EqualTo(Entity.Null), reason);
            Work(600);
            bool dug = false;
            for (float x = -304f; x <= 304f; x += 8f)
            {
                Assert.That(Delta(x, -128f), Is.EqualTo(0f), $"under the line at {x}");
                Assert.That(Delta(x, -136f), Is.EqualTo(0f), $"and beside it at {x}");
                Assert.That(Delta(x, -200f), Is.EqualTo(0f), "it does not hop over it");
                dug |= Delta(x, -104f) < -0.5f;
            }

            Assert.That(dug, Is.True, "it digs up to its strip");
        }

        [Test]
        public void ALineLaidThroughAnOldPitIsNotBuried()
        {
            Work(100);
            m_Firm.State = FirmState.Closed;
            OpenPitSession.Current.CloseIdle(EconomySession.Current.Firms);
            Entity pole = Em.CreateEntity(typeof(UtilityPoint));
            PersistentIds.Assign(Em, pole);
            float floor = m_Map.HeightAt(new float2(0f, -96f));
            Assert.That(floor, Is.LessThan(Ground - 0.5f));
            Em.SetComponentData(pole, new UtilityPoint { Position = new float3(0f, floor, -96f), Kind = UtilityKind.Power, Rating = 100 });
            var ground = new TerrainPitGround(m_Map);
            var fill = new RestorePitCommand(PitRestoration.Fill, new float2(0f, -96f), 50f, true);
            fill.Apply(Em, 1);
            Assert.That(fill.Reason, Is.Null);
            Assert.That(m_Map.HeightAt(new float2(0f, -96f)), Is.EqualTo(floor).Within(1e-3f), "the pole keeps its ground");
            Assert.That(RestorePitCommand.OutlineAt(ground, new float2(0f, -96f), 50f), Is.Not.Empty);
        }

        /// <summary>A hole a closed pit left on the houses' land, as deep as this.</summary>
        void HoleAmongTheHouses(float depth)
        {
            var ground = new TerrainPitGround(m_Map);
            for (float z = 16f; z <= 48f; z += 8f)
            for (float x = -80f; x <= 80f; x += 8f)
                ground.SetDelta((int)((x - ground.MinX) / 8f), (int)((z - ground.MinZ) / 8f), -depth);
            ground.Commit(-88f, 8f, 88f, 56f);
        }

        void SameAsLaidOutAfresh(string when)
        {
            List<ulong> kept = HousePlots();
            PlotService.Clear();
            Assert.That(kept, Is.EqualTo(HousePlots()), when);
        }

        [Test]
        public void ThePlotsFollowTheGroundOfAnOldPitOnEveryMachine()
        {
            int all = HousePlots().Count;
            NumberLayer ever = PitBook.EverDug(m_Map.NumberLayers);
            var ground = new TerrainPitGround(m_Map);
            for (float z = 16f; z <= 48f; z += 8f)
            for (float x = -80f; x <= 80f; x += 8f)
                ever.Set((int)((x - ground.MinX) / 8f), (int)((z - ground.MinZ) / 8f), 3f);
            HoleAmongTheHouses(3f);
            Assert.That(HousePlots().Count, Is.LessThan(all), "no house grows in the hole");
            SameAsLaidOutAfresh("dug");

            HousePlots();
            int laidOut = PlotService.Rebuilds;
            ground.SetDelta(10, 10, 2f);
            ground.Commit(ground.MinX + 72f, ground.MinZ + 72f, ground.MinX + 88f, ground.MinZ + 88f);
            HousePlots();
            Assert.That(PlotService.Rebuilds, Is.EqualTo(laidOut), "ground moved elsewhere changes no plot");

            HoleAmongTheHouses(0f);
            Assert.That(HousePlots().Count, Is.EqualTo(all), "filled back");
            SameAsLaidOutAfresh("filled back");
        }

        [Test]
        public void ThePlotsFollowThePitsFoundInAnOlderSave()
        {
            OpenPitSession.Set(PitBook.FromOlderSave());
            HoleAmongTheHouses(3f);
            int all = HousePlots().Count;
            NumberLayer taken = m_Deposits.Extracted(ResourceDeposits.ForIndustryResource(Rock).First());
            for (int j = 0; j < taken.CellsZ; j++)
            for (int i = 0; i < taken.CellsX; i++)
                if (math.abs(taken.CellX(i)) <= 80f && taken.CellZ(j) >= 0f && taken.CellZ(j) <= 64f) taken.Set(i, j, 1_000f);
            OpenPitSession.Current.Migrate(new TerrainPitGround(m_Map), m_Deposits);
            Assert.That(HousePlots().Count, Is.LessThan(all), "the old pit is found");
            SameAsLaidOutAfresh("found");
        }

        [Test]
        public void TheSaveSectionBringsThePitBack()
        {
            Work(200);
            PitSite before = Site;
            var section = new OpenPitSaveSection();
            var warnings = new List<string>();
            using var stream = new MemoryStream();
            section.Write(new SaveWriter(Em, stream, warnings));
            OpenPitSession.Set(null);
            Assert.That(Site, Is.Null);
            stream.Position = 0;
            section.Read(new SaveReader(Em, stream, section.Version, new Dictionary<ulong, Entity>(), warnings));
            Assert.That(warnings, Is.Empty);
            Assert.That(Site, Is.Not.Null.And.Not.SameAs(before));
            Assert.That(Site.Land.Count, Is.EqualTo(before.Land.Count));
            Assert.That(Site.LooseTonnes, Is.EqualTo(before.LooseTonnes));
            Assert.That(Site.Grants, Is.EqualTo(before.Grants));

            section.ReadMissing(new SaveReader(Em, new MemoryStream(), section.Version, new Dictionary<ulong, Entity>(), warnings));
            Assert.That(OpenPitSession.Current.MigratePending, Is.True, "an older save looks for its pits");
        }
    }
}
