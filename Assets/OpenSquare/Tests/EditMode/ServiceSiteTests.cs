using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Notifications;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Services;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Zoning;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Services;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// A public service building stands on no house, road or water, whoever builds it (#1868, <see cref="ServiceSiteCheck"/>):
    /// the town, the state for what it granted, and the company of a private service, which pays for it. The scenario editor builds anywhere.
    /// </summary>
    public class ServiceSiteTests
    {
        static readonly long Start = GameCalendar.ToMilliseconds(2026, 1, 1);
        const long CourtCents = 400_000_00;

        /// <summary>Level ground at 10 m, and the sea east of x = 600.</summary>
        sealed class Coast : IHeightSource
        {
            public void FillTile(in MapDefinition map, TileKey key, float[] heights)
            {
                int step = 1 << key.Level;
                for (int j = 0; j < HeightTile.Size; j++)
                for (int i = 0; i < HeightTile.Size; i++)
                {
                    float x = map.Min.x + math.min(((key.X << HeightTile.Shift) + i) * step, map.SamplesX - 1) * map.CellSize;
                    heights[(j << HeightTile.Shift) + i] = x > 600f ? -20f : 10f;
                }
            }

            public void Dispose()
            {
            }
        }

        static readonly float2 House = new float2(-300f, 0f), Road = new float2(0f, 0f), Sea = new float2(800f, 0f), Free = new float2(-100f, 30f);

        World m_World;
        GameSetup m_OldSetup;
        ServiceRegistry m_OldServices;
        ServiceOwnership m_OldOwnership;
        PoliticsWorld m_Politics;
        MunicipalBudget m_Budget;
        EntityManager Em => m_World.EntityManager;

        [SetUp]
        public void SetUp()
        {
            m_World = new World("Service site test");
            m_OldSetup = GameSetup.Current;
            GameSetup.Current = new GameSetup();
            m_OldServices = ServiceRegistry.Current;
            m_OldOwnership = ServiceOwnership.Current;
            var registry = new ServiceRegistry();
            foreach (string id in new[] { "fire", "courts", "post" })
            {
                registry.Register(new ServiceCategory(id, id));
                registry.Register(new ServiceType { Id = id + ".a", Name = id, CategoryId = id, Capacity = 1_000, RangeMetres = 1_000, BuildCostCents = CourtCents });
            }

            ServiceRegistry.Current = registry;
            ServiceOwnership.Current = new ServiceOwnership();
            ServiceOwnership.Current.Set("courts", ServiceOwner.State);
            ServiceOwnership.Current.Set("post", ServiceOwner.Private);
            GameSession.IsScenarioEditor = false;
            NotificationFeed.Clear();
            CompanyAccounts.Reset();
            MapSession.Open(new TerrainMap(MapDefinition.Create(2048f, 2048f, 8f), new Coast()), "Coast");
            Em.SetComponentData(Em.CreateEntity(typeof(SimClock)), SimClock.Create(42, Start));
            EconomySession.Prepare(new GoodsCatalog(), new FixedFiscalRules());
            m_Budget = EconomySession.Start(42, Start, false).Budget;
            m_Budget.Receive("grants:test", 100_000_000_00);

            // A street along z = 0 and a house on its plot.
            Assert.That(RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(-250f, 10f, 0f), new float3(400f, 10f, 0f)), TerraformContext.ScenarioEditor, out _), Is.GreaterThan(0));
            Em.SetComponentData(Em.CreateEntity(typeof(Building)), new Building
            {
                Plot = new Rect2(House, new float2(0f, 1f), new float2(15f, 15f)), Footprint = new Rect2(House, new float2(0f, 1f), new float2(8f, 8f)), Floors = 2,
            });

            m_Politics = new PoliticsWorld(new SimpleRules(), new PoliticsServices { Voters = new StubVoters { Count = () => 800, Seed = 5 } }, 42, Start);
            m_Politics.StepDay(Start);
            PoliticsSession.Use(m_Politics);
        }

        [TearDown]
        public void TearDown()
        {
            PoliticsSession.Reset();
            CompanyAccounts.Reset();
            EconomySession.Reset();
            NotificationFeed.Clear();
            GameSession.IsScenarioEditor = false;
            GameSetup.Current = m_OldSetup;
            ServiceRegistry.Current = m_OldServices;
            ServiceOwnership.Current = m_OldOwnership;
            MapSession.Close();
            m_World.Dispose();
        }

        static IEnumerable<TestCaseData> NotFree()
        {
            yield return new TestCaseData(House, "Something else stands here.").SetName("a house");
            yield return new TestCaseData(House + new float2(20f, 20f), "Something else stands here.").SetName("its garden");
            yield return new TestCaseData(Road, "A road runs through it.").SetName("a road");
            yield return new TestCaseData(Sea, "Cannot stand in the water.").SetName("water");
        }

        [TestCaseSource(nameof(NotFree))]
        public void TheTownBuildsOnNothingThatStandsThere(float2 at, string why)
        {
            long money = m_Budget.BalanceCents;
            var place = new PlaceServiceBuildingCommand("fire.a", at, 0f, false, approved: true);
            place.Apply(Em, 1);
            Assert.That(place.Placed, Is.Zero);
            Assert.That(place.Reason, Is.EqualTo(why));
            Assert.That(m_Budget.BalanceCents, Is.EqualTo(money));
            Assert.That(ServiceBuildings.All(Em), Is.Empty);

            var editor = new PlaceServiceBuildingCommand("fire.a", at, 0f, true, approved: true);
            editor.Apply(Em, 2);
            Assert.That(editor.Placed, Is.GreaterThan(0), "the scenario editor builds anywhere: " + editor.Reason);
        }

        [Test]
        public void OnlyOneServiceStandsOnAPlace()
        {
            var first = new PlaceServiceBuildingCommand("fire.a", Free, 0f, false, approved: true);
            first.Apply(Em, 1);
            Assert.That(first.Placed, Is.GreaterThan(0), first.Reason);
            var second = new PlaceServiceBuildingCommand("fire.a", Free + new float2(10f, 0f), 0f, false, approved: true);
            second.Apply(Em, 2);
            Assert.That(second.Reason, Is.EqualTo("Another public service stands here."));
        }

        /// <summary>A court the state granted the city, a quarter of it the city's to pay, as the rules carry it out.</summary>
        LobbyRequest Granted(float2 at, out StateServiceCommand build, string service = "courts.a")
        {
            m_Politics.StateGrantsRequests = true;
            build = new StateServiceCommand(service, at, 0f);
            LobbyRequest r = m_Politics.RequestFromState(new LobbySpec
            {
                Kind = LobbyKind.Service, Target = "courts", CostCents = CourtCents, CityShareBp = 2_500, HasLocation = true, Location = new MapPoint((int)at.x, (int)at.y),
            }, out string refusal);
            Assert.That(r, Is.Not.Null, refusal);
            Assert.That(r.Stage, Is.EqualTo(LobbyStage.Granted));
            m_Budget.Pay("cofunding:state_works", r.CityShareCents); // as the politics system does when it is granted
            build.RequestId = r.Id;
            return r;
        }

        [TestCaseSource(nameof(NotFree))]
        public void NoStateProjectStandsOnAHouseARoadOrWater(float2 at, string why)
        {
            long money = m_Budget.BalanceCents, state = m_Politics.National.Budget.GrantedCents;
            LobbyRequest r = Granted(at, out StateServiceCommand build);
            build.Apply(Em, 1);
            Assert.That(build.Placed, Is.Zero);
            Assert.That(build.Reason, Is.EqualTo(why));
            Assert.That(ServiceBuildings.All(Em), Is.Empty);
            Assert.That(m_Budget.BalanceCents, Is.EqualTo(money), "the city has its share back");
            Assert.That(m_Politics.National.Budget.GrantedCents, Is.EqualTo(state), "and the state its own");
            Assert.That(r.Stage, Is.EqualTo(LobbyStage.Refused));
            Assert.That(NotificationFeed.Items.Any(n => n.Title.Contains("could not build the service")), Is.True, "and the timeline says so");
        }

        [Test]
        public void AFreeSiteIsBuiltAtTheSharedPrice()
        {
            long money = m_Budget.BalanceCents;
            LobbyRequest r = Granted(Free, out StateServiceCommand build);
            build.Apply(Em, 1);
            Assert.That(build.Placed, Is.GreaterThan(0), build.Reason);
            Assert.That(m_Budget.BalanceCents, Is.EqualTo(money - CourtCents / 4));
            Assert.That(r.SpentCents, Is.EqualTo(CourtCents));
        }

        [Test]
        public void AProjectOfTheStatesOwnFromAnOldSaveGoesToTheNearestFreePlace()
        {
            // Before #1868 it was planned at the very home it is for.
            var at = new float2(-100f, 20f);
            Em.SetComponentData(Em.CreateEntity(typeof(Building)), new Building
            {
                Plot = new Rect2(at, new float2(0f, -1f), new float2(10f, 10f)), Footprint = new Rect2(at, new float2(0f, -1f), new float2(8f, 8f)), Floors = 2,
            });
            LobbyRequest r = m_Politics.AnnounceStateProject(new LobbySpec { Kind = LobbyKind.Service, Target = "courts", CostCents = CourtCents, HasLocation = true, Location = new MapPoint(-100, 20) });
            Assert.That(r, Is.Not.Null, "the state can pay for it");
            for (int day = 0; day <= PoliticsWorld.StateProjectNoticeDays; day++) m_Politics.StepDay((m_Politics.Day + 1) * GameCalendar.MsPerDay);
            Assert.That(r.Stage, Is.EqualTo(LobbyStage.Granted));

            var build = new StateServiceCommand("courts.a", at, 0f) { RequestId = r.Id };
            build.Apply(Em, 1);
            Assert.That(build.Reason, Is.Null);
            ServiceBuilding court = ServiceBuildings.All(Em).Single();
            Assert.That(court.Id, Is.EqualTo(build.Placed));
            Assert.That(math.distance(court.Position, at), Is.GreaterThan(15f).And.LessThan(250f));
            Assert.That(ServiceSiteCheck.EntranceRefusal(Em, null, court.Position, court.Yaw), Is.Null);
            Assert.That(new float2(r.Location.X, r.Location.Z), Is.EqualTo(math.round(court.Position)), "the map's mark goes along");
            Assert.That(r.SpentCents, Is.EqualTo(CourtCents));
        }

        [Test]
        public void ACompanyPaysForItsServiceAndNobodyElse()
        {
            long money = m_Budget.BalanceCents, state = m_Politics.National.Budget.GrantedCents;
            var town = new PlaceServiceBuildingCommand("post.a", Free, 0f, false);
            town.Apply(Em, 1);
            Assert.That(town.Reason, Does.StartWith("A company runs this service"));

            var built = new CompanyServiceCommand("post.a", Free, 0f);
            built.Apply(Em, 2);
            Assert.That(built.Placed, Is.GreaterThan(0), built.Reason);
            Assert.That(m_Budget.BalanceCents, Is.EqualTo(money));
            Assert.That(m_Politics.National.Budget.GrantedCents, Is.EqualTo(state));
            Assert.That(CompanyAccounts.Current.Of(CompanyServices.BookOf("post")).CashCents, Is.EqualTo(-CourtCents));

            var onAHouse = new CompanyServiceCommand("post.a", House, 0f);
            onAHouse.Apply(Em, 3);
            Assert.That(onAHouse.Reason, Is.EqualTo("Something else stands here."));
            var court = new CompanyServiceCommand("courts.a", Free + new float2(60f, 0f), 0f);
            court.Apply(Em, 4);
            Assert.That(court.Placed, Is.Zero, "the state's is no company's");
            Assert.That(CompanyAccounts.Current.Of(CompanyServices.BookOf("post")).CashCents, Is.EqualTo(-CourtCents), "once");
        }

        [Test]
        public void TheStateBuildsNoPrivateServiceItPromisedInAnOldSave()
        {
            long money = m_Budget.BalanceCents, state = m_Politics.National.Budget.GrantedCents;
            Granted(Free, out StateServiceCommand build, "post.a");
            build.Apply(Em, 1);
            Assert.That(build.Placed, Is.Zero);
            Assert.That(build.Reason, Does.StartWith("A company runs this service"));
            Assert.That(m_Budget.BalanceCents, Is.EqualTo(money));
            Assert.That(m_Politics.National.Budget.GrantedCents, Is.EqualTo(state));
        }

        [Test]
        public void TheStateIsNotAskedForAPlaceThatIsTaken()
        {
            new LobbyForServiceCommand("courts.a", House).Apply(Em, 1);
            new LobbyForServiceCommand("post.a", Free).Apply(Em, 2);
            Assert.That(m_Politics.Lobbies, Is.Empty);
            new LobbyForServiceCommand("courts.a", Free).Apply(Em, 3);
            Assert.That(m_Politics.Lobbies.Count, Is.EqualTo(1));
        }
    }
}
