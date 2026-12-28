using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Rules;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Core.Underground;
using OpenSquare.Core.Utilities;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Traffic;
using OpenSquare.Simulation.Transport;
using OpenSquare.Simulation.Underground;
using OpenSquare.Simulation.Utilities;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// A private railway company's own terminals and tunnels (issue #1414) on a real ECS world: handed over by the town,
    /// on the company's books, out of the town's reach while someone plays it, back when it goes insolvent, saved.
    /// </summary>
    public class InfrastructureOwnersTests
    {
        const string Op = "shuttle";
        const string Terminal = "rail.shuttle.terminal";
        static readonly long Start = GameCalendar.ToMilliseconds(1998, 4, 14, 12);
        static readonly long May = GameCalendar.ToMilliseconds(1998, 5, 1, 1);
        static int April => (int)GameCalendar.MonthNumber(Start);

        World m_World;
        TransportSystem m_Transport;
        bool m_Editor;
        double m_State;
        EntityManager Em => m_World.EntityManager;

        static IReadOnlyDictionary<string, object> Map(params (string key, object value)[] entries) => entries.ToDictionary(e => e.key, e => e.value);

        static IReadOnlyList<object> List(params object[] items) => items;

        static IReadOnlyDictionary<string, object> TunnelCo => Map(("id", "tunnel"), ("name", "Tunnel Co"), ("capital", 1_000_000.0), ("owns", List("transit_operator:" + Op, "power_link:" + Op)),
            ("offices", List(Map(("id", "ceo"), ("playable", true), ("permissions", List("transport.lines", "transport.remove", "company.tunnels"))))));

        /// <summary>The town's own transport company and a concessionaire, each with books.</summary>
        static readonly object[] s_Others =
        {
            Map(("id", "buses"), ("name", "Town Transport"), ("kind", "public_company"), ("capital", 1_000_000.0), ("owns", List("transit_operator:" + TransitOperator.MunicipalId)),
                ("offices", List(Map(("id", "director"), ("playable", true), ("permissions", List("transport.lines")))))),
            Map(("id", "rival"), ("name", "Rival Trains"), ("capital", 1_000_000.0), ("owns", List("transit_operator:concession")),
                ("offices", List(Map(("id", "head"), ("playable", true), ("permissions", List("transport.lines")))))),
        };

        static GovernanceDefinition Town(bool others = false) => GovernanceReader.Read(new DataTable(Map(
            ("id", "town"),
            ("levels", List(Map(("id", "nation"), ("kind", "state")), Map(("id", "town"), ("kind", "municipality"), ("parent", "nation")))),
            ("bodies", List(Map(("id", "council"), ("level", "town")))),
            ("offices", List(
                Map(("id", "mayor"), ("level", "town"), ("head", true), ("playable", true), ("body", "council"), ("elected_by", "council"),
                    ("permissions", List("politics.*", "team.*", "transport.*", "roads.*"))))),
            ("organisations", List(others ? new[] { TunnelCo, s_Others[0], s_Others[1] } : new object[] { TunnelCo }))), "test"), "test");

        [SetUp]
        public void SetUp()
        {
            m_Editor = GameSession.IsScenarioEditor;
            m_State = GameSession.StateRoadSpent;
            TunnelOperationsSession.Reset();
            GameSession.IsScenarioEditor = false;
            m_World = new World("Infrastructure owners test world");
            Entity clock = Em.CreateEntity(typeof(SimClock));
            Em.SetComponentData(clock, SimClock.Create(7, Start));
            m_Transport = m_World.CreateSystemManaged<TransportSystem>();
            CompanyAccounts.Reset();
            CompanyTerms.Reset();
            TransitRules rules = TransitRules.Default();
            rules.SetOperator(new TransitOperator { Id = Op, Name = "Tunnel Co", Kind = OperatorKind.Commercial });
            TransitRules.Current = rules;
        }

        [TearDown]
        public void TearDown()
        {
            MapSession.Close();
            TunnelOperationsSession.Reset();
            GameSession.StateRoadSpent = m_State;
            GovernanceSession.EndGame();
            CompanyAccounts.Reset();
            CompanyTerms.Reset();
            EconomySession.Reset();
            TransitRules.Current = null;
            UtilityRules.Current = null;
            GameSession.IsScenarioEditor = m_Editor;
            m_World.Dispose();
        }

        /// <summary>The town, player 0 its mayor; player 1 the company's head when <paramref name="played"/>.</summary>
        static GovernanceState Govern(bool played)
        {
            GovernanceState s = GovernanceSession.Start(Town(), VacancyPolicy.AppointerActs, Start);
            s.SyncElection(0, true);
            if (played) s.TakeOffice(1, "ceo");
            return s;
        }

        T Apply<T>(T command) where T : ISimCommand
        {
            command.Apply(Em, 0);
            return command;
        }

        Entity PlaceTerminal(float x)
        {
            Entity e = Em.CreateEntity(typeof(TransportFacility));
            Em.SetComponentData(e, new TransportFacility { Type = Terminal, Position = new float3(x, 0f, 0f) });
            return e;
        }

        /// <summary>A main-line railway of two pieces end to end, both in a tunnel.</summary>
        List<Entity> Tunnel()
        {
            // One a street may cross on the level, so that a street can cut it: high-speed and third-rail track refuses that.
            CrossSection street = RoadNetworkEditor.DefaultCrossSection();
            CrossSection track = RailPresets.BuiltIn(RailRules.Current).Where(r => r.Kind == RailKind.Heavy).Select(r => RailSections.FromRail(r))
                .First(t => !RailSections.LevelCrossingForbidden(street, t));
            Assert.That(RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(0f, 0f, 1_000f), new float3(300f, 0f, 1_000f)), track, TerraformContext.ScenarioEditor, out _), Is.GreaterThan(0));
            Assert.That(RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(300f, 0f, 1_000f), new float3(600f, 0f, 1_000f)), track, TerraformContext.ScenarioEditor, out _), Is.GreaterThan(0));
            using EntityQuery q = Em.CreateEntityQuery(typeof(RoadSegment));
            using NativeArray<Entity> all = q.ToEntityArray(Allocator.Temp);
            var segments = new List<Entity>(all.ToArray());
            foreach (Entity e in segments)
            {
                if (Em.HasComponent<RoadTunnel>(e)) Em.RemoveComponent<RoadTunnel>(e);
                Em.AddComponentData(e, new RoadTunnel { UpkeepPerYearCents = 1_200_000, Stretch = true });
            }

            return segments;
        }

        [Test]
        public void AHandedTerminalIsPaidForByTheCompanyAndNotTheTown()
        {
            Govern(played: false);
            Entity terminal = PlaceTerminal(0f);
            PlaceTerminal(2_000f);
            long both = TransportEditor.MonthlyUpkeepCents(Em);
            Assert.That(both, Is.GreaterThan(0));

            var give = Apply(new SetInfrastructureOwnerCommand(float3.zero, false, Op));
            Assert.That(give.Reason, Is.Null);
            Assert.That(give.Changed, Is.EqualTo(1));
            Assert.That(InfrastructureOwners.OwnerOf(Em, terminal), Is.EqualTo(Op));
            Assert.That(TransportEditor.MonthlyUpkeepCents(Em), Is.EqualTo(both / 2), "the town pays for the other one only");

            m_Transport.KeepCompanies(GameCalendar.DayNumber(May), May, new List<FleetEvent>());
            Assert.That(CompanyAccounts.Current.Of("tunnel").Of(April)[CompanyMoney.Upkeep], Is.EqualTo(both / 2));
        }

        [Test]
        public void AWholeRailwayTunnelIsHandedOverAndKeptThroughASplit()
        {
            Govern(played: false);
            List<Entity> tunnel = Tunnel();
            long year = tunnel.Sum(e => InfrastructureOwners.UpkeepPerYearCents(Em, e));
            Assert.That(year, Is.GreaterThanOrEqualTo(2_400_000));
            var give = Apply(new SetInfrastructureOwnerCommand(new float3(100f, 0f, 1_000f), true, Op));
            Assert.That(give.Reason, Is.Null);
            Assert.That(give.Changed, Is.EqualTo(tunnel.Count));
            Assert.That(tunnel.All(e => InfrastructureOwners.OwnerOf(Em, e) == Op), Is.True);
            Assert.That(InfrastructureOwners.UpkeepByOperator(Em)[Op], Is.EqualTo(year));

            var pull = Apply(new BulldozeRoadCommand(new float3(100f, 0f, 1_000f)));
            Assert.That(pull.Removed, Is.False, "a company's tunnel is not pulled down");
            Assert.That(pull.Reason, Does.Contain("Tunnel Co"));

            // A road built across at the level cuts it; every piece stays the company's.
            int before = tunnel.Count;
            Assert.That(RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(150f, 0f, 960f), new float3(150f, 0f, 1_040f))), Is.GreaterThan(0),
                RoadNetworkEditor.LastRefusal.ToString());
            using EntityQuery q = Em.CreateEntityQuery(typeof(RoadTunnel));
            using NativeArray<Entity> pieces = q.ToEntityArray(Allocator.Temp);
            Assert.That(pieces.Length, Is.GreaterThan(before));
            Assert.That(pieces.ToArray().Count(e => InfrastructureOwners.OwnerOf(Em, e) == Op), Is.EqualTo(before + 1));
        }

        [Test]
        public void WhileSomeonePlaysTheCompanyItsThingsAreItsOwn()
        {
            GovernanceState s = Govern(played: false);
            Entity terminal = PlaceTerminal(0f);
            Apply(new SetInfrastructureOwnerCommand(float3.zero, false, Op));
            var remove = new RemoveTransportFacilityCommand(float3.zero);
            string key = Owners.TransitOperator(Op);
            Assert.That(remove.OwnersIn(Em), Is.EqualTo(new[] { key }));
            Assert.That(s.AllowsOn(0, Permissions.TransportRemove, GovernedPlace.CityWide, key), Is.True, "nobody plays it: as before");

            s.TakeOffice(1, "ceo");
            Assert.That(s.AllowsOn(0, Permissions.TransportRemove, GovernedPlace.CityWide, key), Is.False);
            Assert.That(s.AllowsOn(1, Permissions.TransportRemove, GovernedPlace.CityWide, key), Is.True);
            var back = Apply(new SetInfrastructureOwnerCommand(float3.zero, false, null));
            Assert.That(back.Changed, Is.Zero);
            Assert.That(back.Reason, Does.Contain("Tunnel Co"));
            Assert.That(InfrastructureOwners.OwnerOf(Em, terminal), Is.EqualTo(Op));
        }

        [Test]
        public void OnlyACompanyGetsATerminalAndOnlyATerminalOrARailwayTunnelIsHandedOver()
        {
            Govern(played: false);
            PlaceTerminal(0f);
            foreach (string id in new[] { "nobody", TransitOperator.MunicipalId, TransitOperator.NationalId, "concession" })
            {
                var give = Apply(new SetInfrastructureOwnerCommand(float3.zero, false, id));
                Assert.That(give.Changed, Is.Zero, id);
                Assert.That(give.Reason, Is.Not.Null, id);
            }

            Assert.That(Apply(new SetInfrastructureOwnerCommand(new float3(5_000f, 0f, 0f), false, Op)).Reason, Is.Not.Null);
            Assert.That(Apply(new SetInfrastructureOwnerCommand(float3.zero, true, Op)).Reason, Is.Not.Null, "no tunnel there");
            Assert.That(new SetInfrastructureOwnerCommand(float3.zero, false, new string('a', InfrastructureOwners.MaxIdLength + 1)).Validate(), Is.Not.Null);
            Assert.That(new SetInfrastructureOwnerCommand(float3.zero, false, null).Validate(), Is.Null);
        }

        sealed class Flat : IHeightSource
        {
            public void FillTile(in MapDefinition map, TileKey key, float[] heights)
            {
                for (int i = 0; i < heights.Length; i++) heights[i] = 40f;
            }

            public void Dispose()
            {
            }
        }

        /// <summary>A finished fast railway's tunnel of 1,500 m on a map, Tunnel Co's, which has money for works.</summary>
        Entity CompanysTunnel()
        {
            MapSession.Open(new TerrainMap(MapDefinition.Create(4096f, 4096f, 8f), new Flat()), "Flat");
            CrossSection rail = RoadPresets.Get(RailPresets.DefaultId(RailKind.HighSpeed, 2, Electrification.Overhead, RailRules.Current));
            RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(-750f, 40f, 0f), new float3(750f, 40f, 0f)), rail, RoadVerticalMode.FollowTerrain, TerraformContext.ScenarioEditor, out _, out _);
            using EntityQuery q = Em.CreateEntityQuery(typeof(RoadSegment));
            using NativeArray<Entity> all = q.ToEntityArray(Allocator.Temp);
            Assert.That(all.Length, Is.EqualTo(1));
            Entity e = all[0];
            RoadSegment s = Em.GetComponentData<RoadSegment>(e);
            s.Vertical = RoadVerticalMode.ConstantSlopeTunnel;
            Em.SetComponentData(e, s);
            Em.AddComponentData(e, new RoadTunnel { Method = DigMethod.TunnelBoring, Layout = TunnelLayout.TwinBore, Stretch = true });
            TunnelOperationsSystem.Step(Em, Start, 1, TunnelRules.Current, null); // priced, its equipment new
            Assert.That(Apply(new SetInfrastructureOwnerCommand(float3.zero, true, Op)).Changed, Is.EqualTo(1));
            CompanyAccounts.Current.Book("tunnel", 0, April, CompanyMoney.Capital, 1_000_000_000_000);
            return e;
        }

        [Test]
        public void WorksInACompanysTunnelAreOrderedAndPaidByTheCompany()
        {
            Govern(played: true);
            Entity e = CompanysTunnel();
            TunnelOperationsSystem.Tunnel tunnel = TunnelOperationsSystem.UnitOf(Em, e);
            Assert.That(TunnelOperationsSystem.PriceFittings(Em, tunnel, TunnelFittings.Cooling, TunnelRules.Current, out long price, out _), Is.Null);
            Assert.That(price, Is.GreaterThan(0));
            double state = GameSession.StateRoadSpent;

            // The mayor, and the state with every power: told whose it is, whichever works.
            var byMayor = new FitTunnelCommand(float3.zero, TunnelFittings.Cooling) { Issuer = 0 };
            Assert.That(byMayor.PermissionIn(Em), Is.EqualTo(Permissions.CompanyTunnels));
            Assert.That(byMayor.OwnersIn(Em), Is.EqualTo(new[] { Owners.TransitOperator(Op) }));
            Assert.That(TunnelOwner.Whose(byMayor.OwnersIn(Em)), Does.Contain("Tunnel Co"));
            Assert.That(Apply(byMayor).Applied, Is.False);
            Assert.That(byMayor.Refusal, Does.Contain("Tunnel Co"));
            Assert.That(Apply(new PlanTunnelRenewalCommand(float3.zero, 0)).Refusal, Does.Contain("Tunnel Co"));
            float3 mouth = TunnelOperationsSystem.Entrances(Em, new List<TunnelOperationsSystem.Tunnel> { tunnel }, TunnelRules.Current, slowOnly: false)[0].At;
            Assert.That(Apply(new SetTunnelEntranceCommand(mouth, TunnelPortalKind.Arch)).Refusal, Does.Contain("Tunnel Co"));
            var way = new SetTunnelMouthCommand(mouth, MouthApproach.Straight);
            Assert.That(way.PermissionIn(Em), Is.EqualTo(Permissions.CompanyTunnels));
            Assert.That(way.OwnersIn(Em), Is.EqualTo(new[] { Owners.TransitOperator(Op) }));
            Assert.That(Apply(way).Refusal, Does.Contain("Tunnel Co"));
            Assert.That(Apply(new SetTunnelOverheadCommand(float3.zero, TunnelOverhead.Catenary)).Refusal, Does.Contain("Tunnel Co"));
            Assert.That(Apply(new SetTunnelLineCommand(float3.zero, BoreLine.Fibre, true) { AsState = true }).Refusal, Does.Contain("Tunnel Co"));
            Assert.That(Apply(new BuildTunnelCrossoverCommand(float3.zero, TerraformContext.Game)).Reason, Does.Contain("Tunnel Co"));
            Assert.That(Apply(new BuildTunnelPlatformsCommand(float3.zero, TunnelHallKind.Rescue, 0f, null, TerraformContext.Game)).Reason, Does.Contain("Tunnel Co"));
            Assert.That(Apply(new SetTrackRestrictionCommand(float3.zero, 80)).Reason, Does.Contain("Tunnel Co"));
            Assert.That(Booked("tunnel", CompanyMoney.Works), Is.Zero);

            // The company: what was shown is what it pays, and nobody else does.
            var byCompany = new FitTunnelCommand(float3.zero, TunnelFittings.Cooling) { Issuer = 1 };
            Assert.That(Apply(byCompany).Refusal, Is.Null);
            Assert.That(byCompany.Applied, Is.True);
            Assert.That(Booked("tunnel", CompanyMoney.Works), Is.EqualTo(price));
            Assert.That(GameSession.StateRoadSpent, Is.EqualTo(state));

            // A crossover undone gives it back.
            TunnelOwner owner = TunnelOwner.Of(Em, e);
            owner.Pay(Em, 500);
            owner.Pay(Em, -500);
            Assert.That(Booked("tunnel", CompanyMoney.Works), Is.EqualTo(price));

            // So do works on the way to an entrance that could not be done after all.
            owner.Pay(Em, 700);
            TunnelOperationsSystem.PayBack(Em, e, 700);
            Assert.That(Booked("tunnel", CompanyMoney.Works), Is.EqualTo(price));
            Assert.That(GameSession.StateRoadSpent, Is.EqualTo(state));

            // More than it has is refused.
            Assert.That(owner.CannotPay(long.MaxValue / 4), Is.Not.Null);
        }

        void Date(int year, int month, int day)
        {
            using EntityQuery q = Em.CreateEntityQuery(typeof(SimClock));
            q.SetSingleton(SimClock.Create(7, GameCalendar.ToMilliseconds(year, month, day)));
        }

        int Count<T>() where T : unmanaged, IComponentData
        {
            using EntityQuery q = Em.CreateEntityQuery(typeof(T));
            return q.CalculateEntityCount();
        }

        [Test]
        public void OnlyItsCompanyLaysADirectCurrentCableInItsTunnel()
        {
            Govern(played: true);
            Entity e = CompanysTunnel();
            UtilityRules.Current = s_StatesGrid;
            TunnelOperationsSystem.Tunnel tunnel = TunnelOperationsSystem.UnitOf(Em, e);
            double state = GameSession.StateRoadSpent;
            SetTunnelLineCommand Cable(BoreLine line, int issuer) => new SetTunnelLineCommand(float3.zero, line, true) { Issuer = issuer, AsState = true };
            Assert.That(Apply(Cable(BoreLine.DirectCurrent, 1)).Refusal, Is.EqualTo(UtilityEditor.NotInService), "none in 1998");

            Date(2022, 6, 1);
            SetTunnelLineCommand byMayor = Cable(BoreLine.DirectCurrent, 0);
            Assert.That(byMayor.PermissionIn(Em), Is.EqualTo(Permissions.CompanyTunnels), "not the state's, though asked of it");
            Assert.That(Apply(byMayor).Refusal, Does.Contain("Tunnel Co"));
            Assert.That(TunnelOwner.Of(Em, tunnel).AsState(true), Is.False, "the state pays for nothing in it");
            Assert.That(SetTunnelLineCommand.Check(Em, tunnel, BoreLine.DirectCurrent, true, false, true, out long price, out _), Is.Null);
            Assert.That(price, Is.GreaterThan(0));

            SetTunnelLineCommand byCompany = Apply(Cable(BoreLine.DirectCurrent, 1));
            Assert.That(byCompany.Refusal, Is.Null);
            Assert.That(byCompany.CostCents, Is.EqualTo(price));
            Assert.That(CompanyAccounts.Current.Of("tunnel").Of((int)GameCalendar.MonthNumber(GameCalendar.ToMilliseconds(2022, 6, 1)))[CompanyMoney.Works], Is.EqualTo(price));
            Assert.That(GameSession.StateRoadSpent, Is.EqualTo(state));

            // Another cable of the national grid stays the state's, which does no works in it.
            Assert.That(Apply(Cable(BoreLine.Transmission, 1)).Refusal, Is.Not.Null);
        }

        static readonly UtilityRules s_StatesGrid = UtilityRules.FromOwners((network, part) => network == "power" && part == "transmission" ? UtilityOwner.State : UtilityOwner.Municipal);

        static ScenarioPowerLink Link(params ScenarioPlace[] grid) => new ScenarioPowerLink("link", new ScenarioDay(2022, 5, 25), Op, new ScenarioPlace(0f, 0f),
            new ScenarioPowerStation(new ScenarioPlace(-1_100f, 300f)), new ScenarioPowerStation(new ScenarioPlace(1_100f, 300f), 180f, grid: grid));

        [Test]
        public void AScenariosPowerLinkOpensByItselfInTheTunnelAndIsItsCompanys()
        {
            Govern(played: true);
            Entity e = CompanysTunnel();
            UtilityRules.Current = s_StatesGrid;
            Date(2022, 5, 25);
            new BeginRulesCommand(UnlockMode.ScenarioUnlocks).Apply(Em, 1);
            // Something stands where the first station was to be.
            var there = Apply(new PlaceUtilityFacilityCommand("power.substation", new float3(-1_100f, 0f, 300f), 0f, editor: true));
            Assert.That(there.Placed, Is.Not.EqualTo(Entity.Null), there.Reason);
            int facilities = Count<UtilityFacility>(), points = Count<UtilityPoint>();
            double state = GameSession.StateRoadSpent;

            // One part that cannot be leaves the rest unbuilt.
            Assert.That(Apply(new OpenPowerLinkCommand(Link(new ScenarioPlace(50_000f, 0f)))).Refusal, Is.EqualTo("Outside the map."));
            Assert.That((Count<UtilityFacility>(), Count<UtilityLine>(), Count<UtilityPoint>()), Is.EqualTo((facilities, 0, points)));
            Assert.That(RulesStateAccess.HasOpened(Em, "link"), Is.False);

            OpenPowerLinkCommand open = Apply(new OpenPowerLinkCommand(Link(new ScenarioPlace(1_500f, 600f))));
            Assert.That(open.Refusal, Is.Null);
            Assert.That(RulesStateAccess.HasOpened(Em, "link"), Is.True);
            TunnelOperationsSystem.Tunnel tunnel = TunnelOperationsSystem.UnitOf(Em, e);
            Assert.That(TunnelOperationsSystem.LinesOf(Em, tunnel).Has(BoreLine.DirectCurrent), Is.True, "laid, with no works");
            Assert.That(Count<UtilityFacility>(), Is.EqualTo(facilities + 2));
            Assert.That(Count<UtilityLine>(), Is.EqualTo(3), "two cables, and one line to the grid");
            Assert.That(Count<PowerLinkOwned>(), Is.EqualTo(4), "the line to the grid is not the company's");
            using (EntityQuery q = Em.CreateEntityQuery(typeof(UtilityFacility), typeof(PowerLinkOwned)))
            using (NativeArray<UtilityFacility> stations = q.ToComponentDataArray<UtilityFacility>(Allocator.Temp))
            {
                float aside = stations.Min(s => math.distance(s.Position.xz, new float2(-1_100f, 300f)));
                Assert.That(aside, Is.InRange(PowerLinkOpening.Ring, PowerLinkOpening.Farthest), "on free ground near its place");
                Assert.That(stations.Min(s => math.distance(s.Position.xz, new float2(1_100f, 300f))), Is.Zero, "the other where it was to be");
            }

            Assert.That(CompanyAccounts.Current.Of("tunnel").Of((int)GameCalendar.MonthNumber(GameCalendar.ToMilliseconds(2022, 5, 25)))?[CompanyMoney.Works] ?? 0, Is.Zero, "at no cost");
            Assert.That(GameSession.StateRoadSpent, Is.EqualTo(state));

            Apply(new OpenPowerLinkCommand(Link()));
            Assert.That(Count<UtilityFacility>(), Is.EqualTo(facilities + 2), "once");

            // The second link is the company's own to order.
            Assert.That(SetTunnelLineCommand.Check(Em, tunnel, BoreLine.SecondDirectCurrent, true, false, false, out long price, out _), Is.Null);
            Assert.That(price, Is.GreaterThan(0));
        }

        [Test]
        public void ACompanyPaysForItsTunnelsFireAndRenewsItWhileNobodyPlaysIt()
        {
            Govern(played: false);
            Entity e = CompanysTunnel();
            TunnelRules rules = TunnelRules.Current;
            double state = GameSession.StateRoadSpent;
            TunnelOperationsSystem.Tunnel tunnel = TunnelOperationsSystem.UnitOf(Em, e);
            Assert.That(TunnelOperationsSystem.Ignite(Em, tunnel, TunnelFireKind.Major, Start, rules, null), Is.True);
            Assert.That(Booked("tunnel", CompanyMoney.Repairs), Is.GreaterThan(0));
            Assert.That(GameSession.StateRoadSpent, Is.EqualTo(state));

            // Its equipment is worn out: nobody else may order the renewal, so the company does.
            if (Em.HasComponent<RoadWorks>(e)) Em.RemoveComponent<RoadWorks>(e);
            RoadTunnel how = Em.GetComponentData<RoadTunnel>(e);
            how.Fire = TunnelFireKind.None;
            how.ClosedUntilMs = 0;
            how.EquipmentDay = GameCalendar.DayNumber(Start) - (long)((rules.For(tunnel.Use).RenewalYears + 1) * TunnelRenewal.DaysPerYear);
            Em.SetComponentData(e, how);
            TunnelOperationsSystem.Equipment(Em, tunnel, rules, out _, out long cents);
            Assert.That(cents, Is.GreaterThan(0));
            TunnelOperationsSystem.Step(Em, Start + GameCalendar.MsPerDay, 1, rules, null, GameCalendar.DayNumber(Start));
            Assert.That(Booked("tunnel", CompanyMoney.Works), Is.EqualTo(cents));
            Assert.That(Em.GetComponentData<RoadTunnel>(e).EquipmentDay, Is.GreaterThan(GameCalendar.DayNumber(Start)));
        }

        [Test]
        public void InsolventItsTerminalsAndTunnelsGoBack()
        {
            Govern(played: true);
            Entity terminal = PlaceTerminal(0f);
            List<Entity> tunnel = Tunnel();
            Apply(new SetInfrastructureOwnerCommand(float3.zero, false, Op));
            Apply(new SetInfrastructureOwnerCommand(new float3(100f, 0f, 1_000f), true, Op));
            CompanyAccounts.Current.Book("tunnel", 0, April, CompanyMoney.Rent, 100_000_000_000);
            m_Transport.KeepCompanies(GameCalendar.DayNumber(May), May, new List<FleetEvent>());
            Assert.That(CompanyAccounts.Current.Of("tunnel").Insolvencies, Is.EqualTo(1));
            Assert.That(InfrastructureOwners.OwnerOf(Em, terminal), Is.Null);
            Assert.That(tunnel.All(e => InfrastructureOwners.OwnerOf(Em, e) == null), Is.True);
        }

        /// <summary>A double-track commuter line of three pieces, 2 km in all; the middle one (key 2) is the tunnel.</summary>
        static Core.Traffic.TrafficNetwork Railway()
        {
            string preset = RailPresets.DefaultId(RailKind.Commuter, 2, Electrification.Overhead, RailRules.Current);
            var input = new NetworkInput();
            float3[] at = { new float3(-1000, 0, 0), new float3(-300, 0, 0), new float3(300, 0, 0), new float3(1000, 0, 0) };
            foreach (float3 p in at) input.Nodes.Add(new NetworkInput.Node { Position = p });
            for (int i = 0; i < 3; i++)
            {
                input.Segments.Add(new NetworkInput.Segment
                {
                    Key = (ulong)(i + 1), Start = i, End = i + 1, Curve = Bezier3.Line(at[i], at[i + 1]), Section = RoadPresets.Get(preset),
                });
            }

            input.ShapeJunctions();
            return TrafficNetworkAdapter.Build(LaneNetworkBuilder.Build(input)).Network;
        }

        /// <summary>Trains of <paramref name="operatorId"/> run a while through the tunnel, Tunnel Co's or nobody's: what the state and the town paid, the companies' money in <see cref="CompanyAccounts"/>.</summary>
        (long state, long town) RunTrains(string operatorId, bool owned)
        {
            CompanyAccounts.Reset();
            var tunnel = new Dictionary<long, string>();
            for (int i = 0; owned && i < 8; i++)
            {
                ulong key = LaneNetworkBuilder.LaneKey(2, i);
                tunnel[(long)key] = Op;
                tunnel[(long)(key ^ TrafficNetworkAdapter.ReverseKeyBit)] = Op;
            }

            var sim = new TrafficSim(Railway());
            var line = new BusLineInput
            {
                Number = 1, Shape = LineShape.Loop, Timetable = Timetable.Every(60), VehicleType = "commuter.emu4", Operator = operatorId,
                Depot = (1, new float2(-980, 12)), Buses = 2, Powered = true,
            };
            line.Stops.Add((2, new float2(-700, 12)));
            line.Stops.Add((3, new float2(600, 12)));
            BusService trains = m_Transport.Buses;
            trains.Clear();
            trains.TunnelLanes = () => tunnel;
            trains.Rebuild(sim, new[] { line }, 0);
            ulong tick = 0;
            for (int i = 0; i < 20 * 60 * SimConstants.TicksPerSecond; i++)
            {
                sim.Step(++tick);
                trains.Update(tick, Start);
            }

            Assert.That(trains.Stats.StopCalls, Is.GreaterThanOrEqualTo(4), "the trains go round");
            m_Transport.BookCompanyMoney();
            var state = new List<(int line, long runningCents, long faresCents)>();
            trains.TakeStateMoney(state);
            var income = new List<(string budgetLine, long cents)>();
            var costs = new List<(string budgetLine, long cents)>();
            trains.TakeMoney(income, costs);
            return (state.Sum(s => s.runningCents), costs.Where(c => c.budgetLine == BusService.OperatingCostLine).Sum(c => c.cents));
        }

        [Test]
        public void GoodsTrainsThroughTheMapPayTheTunnelsOwner()
        {
            GovernanceSession.Start(Town(others: true), VacancyPolicy.AppointerActs, Start);
            foreach (bool owned in new[] { false, true })
            {
                CompanyAccounts.Reset();
                var tunnel = new Dictionary<long, string>();
                for (int i = 0; owned && i < 8; i++)
                {
                    ulong key = LaneNetworkBuilder.LaneKey(2, i);
                    tunnel[(long)key] = Op;
                    tunnel[(long)(key ^ TrafficNetworkAdapter.ReverseKeyBit)] = Op;
                }

                var sim = new TrafficSim(Railway());
                long near = CoachLinks.NearEdgeKey(1);
                var line = new BusLineInput
                {
                    Number = 1, Shape = LineShape.TwoWay, Timetable = RailFreight.Timetable(600), VehicleType = RailFreight.TypeId, Operator = ThroughLines.FreightOperator, Buses = 2, Powered = true,
                    Depot = (near, new float2(-995, 0)), Near = (near, new float2(-995, 0)), NearKm = 40, Outside = (CoachLinks.EdgeKey(1), new float2(995, 0)), OutsideKm = 40,
                };
                BusService trains = m_Transport.Buses;
                trains.Clear();
                trains.TunnelLanes = () => tunnel;
                trains.Rebuild(sim, new[] { line }, 0);
                ulong tick = 0;
                for (int i = 0; i < 20 * 60 * SimConstants.TicksPerSecond; i++)
                {
                    sim.Step(++tick);
                    trains.Update(tick, Start);
                }

                m_Transport.BookCompanyMoney();
                Assert.That(Booked("tunnel", CompanyMoney.TunnelAccess), owned ? Is.GreaterThan(0) : Is.Zero, "their railway pays for the way in the tunnel, whose money the game does not follow");
                Assert.That(Booked("buses", CompanyMoney.TrackAccess) + Booked("rival", CompanyMoney.TrackAccess), Is.Zero, "nobody here runs them");
                var costs = new List<(string budgetLine, long cents)>();
                trains.TakeMoney(new List<(string budgetLine, long cents)>(), costs);
                Assert.That(costs.Sum(c => c.cents), Is.Zero, "nor does the town pay for them");
            }
        }

        static long Booked(string company, CompanyMoney money) => CompanyAccounts.Current.Of(company)?.Of(April)?[money] ?? 0;

        [Test]
        public void OtherOperatorsTrainsPayTheTunnelsOwner()
        {
            GovernanceSession.Start(Town(others: true), VacancyPolicy.AppointerActs, Start);

            // A concessionaire: the same charge, and what falls in the tunnel is the owner's.
            RunTrains("concession", owned: false);
            long before = Booked("rival", CompanyMoney.TrackAccess);
            Assert.That(before, Is.GreaterThan(0));
            Assert.That(Booked("tunnel", CompanyMoney.TunnelAccess), Is.Zero, "nobody's tunnel: as on any main line");
            RunTrains("concession", owned: true);
            long received = Booked("tunnel", CompanyMoney.TunnelAccess);
            Assert.That(received, Is.InRange(before * 2 / 10, before * 7 / 10), "600 m of ways of 1,300 m and more");
            Assert.That(Booked("rival", CompanyMoney.TrackAccess), Is.EqualTo(before).Within(50), "whole cents apart, the train pays what it paid");

            // The town's own company: on the town's budget and in its books, once each. The budget is charged in whole euros, the rest carried on.
            (long _, long townBefore) = RunTrains(TransitOperator.MunicipalId, owned: false);
            long booksBefore = Booked("buses", CompanyMoney.TrackAccess);
            (long _, long townAfter) = RunTrains(TransitOperator.MunicipalId, owned: true);
            Assert.That(Booked("tunnel", CompanyMoney.TunnelAccess), Is.EqualTo(received), "the same trains");
            Assert.That(Booked("buses", CompanyMoney.TrackAccess), Is.EqualTo(booksBefore).Within(50));
            Assert.That(townAfter, Is.EqualTo(townBefore).Within(250));

            // The national operator pays none on the state's own railways; in the tunnel the state pays exactly what the owner gets.
            (long stateBefore, long _) = RunTrains(TransitOperator.NationalId, owned: false);
            (long stateAfter, long townNone) = RunTrains(TransitOperator.NationalId, owned: true);
            Assert.That(Booked("tunnel", CompanyMoney.TunnelAccess), Is.EqualTo(received));
            Assert.That(stateAfter - stateBefore, Is.EqualTo(received));
            Assert.That(townNone, Is.Zero);
        }

        [Test]
        public void TheOwnersTrainsPayNothingInItsTunnel()
        {
            GovernanceSession.Start(Town(others: true), VacancyPolicy.AppointerActs, Start);
            RunTrains(Op, owned: false);
            long before = Booked("tunnel", CompanyMoney.TrackAccess);
            RunTrains(Op, owned: true);
            Assert.That(Booked("tunnel", CompanyMoney.TrackAccess), Is.InRange(before * 3 / 10, before * 8 / 10), "only on the way to it and from it");
            Assert.That(Booked("tunnel", CompanyMoney.TunnelAccess), Is.Zero);
        }

        [Test]
        public void AnOwnedTunnelsTracksAreFoundByTheirLanes()
        {
            Govern(played: false);
            List<Entity> tunnel = Tunnel();
            Assert.That(InfrastructureOwners.TunnelLanes(Em), Is.Empty);
            Apply(new SetInfrastructureOwnerCommand(new float3(100f, 0f, 1_000f), true, Op));
            Dictionary<long, string> lanes = InfrastructureOwners.TunnelLanes(Em);
            foreach (Entity e in tunnel)
            {
                int count = SegmentCrossSection.Read(Em, e).Lanes.Count;
                for (int i = 0; i < count; i++) Assert.That(lanes[(long)LaneNetworkBuilder.LaneKey(LaneNetworkSystem.SegmentKey(Em, e), i)], Is.EqualTo(Op));
            }
        }

        [Test]
        public void ACommercialLinesRouteIsItsCompanys()
        {
            // No town contracted it, unlike a concession's (issue #1412).
            Govern(played: true);
            Entity e = Em.CreateEntity(typeof(BusLine));
            Em.SetComponentData(e, new BusLine { Number = 4, Buses = 2, Operator = new FixedString32Bytes(Op) });
            string key = Owners.TransitOperator(Op);
            Assert.That(new SetBusLineStopsCommand(4, new[] { float3.zero, new float3(100, 0, 0) }).OwnersIn(Em), Is.EqualTo(new[] { key }));
            Assert.That(new RemoveBusLineCommand(4).OwnersIn(Em), Is.EqualTo(new[] { key }));
            var hand = Apply(new SetBusLineServiceCommand(4, operatorId: TransitOperator.MunicipalId));
            Assert.That(hand.Reason, Does.Contain("Tunnel Co"), "nor does the town take the line");

            TransitOperator op = TransitRules.Current.Operator(Op);
            Assert.That(TransportEditor.CommercialReason(op, TransitMode.Bus), Is.Not.Null, "main-line trains only");
            Assert.That(TransportEditor.CommercialReason(op, TransitMode.HeavyRail), Is.Null);
            Assert.That(TransportEditor.CommercialReason(TransitRules.Current.Operator("concession"), TransitMode.Bus), Is.Null);
        }

        [Test]
        public void OwnersSurviveASaveAndAnOlderSaveHasNone()
        {
            Govern(played: false);
            PlaceTerminal(0f);
            PlaceTerminal(2_000f);
            Apply(new SetInfrastructureOwnerCommand(float3.zero, false, Op));
            var sections = new List<SaveSection> { new TransportSaveSection(), new InfrastructureOwnersSaveSection() };
            var warnings = new List<string>();
            List<SaveChunk> saved = WorldSaver.Capture(Em, sections, warnings);
            List<SaveChunk> older = WorldSaver.Capture(Em, new List<SaveSection> { new TransportSaveSection() }, warnings);
            foreach ((List<SaveChunk> chunks, int owned) in new[] { (saved, 1), (older, 0) })
            {
                using var loaded = new World("Loaded infrastructure owners world");
                WorldSaver.Restore(loaded.EntityManager, chunks, sections, warnings);
                using EntityQuery q = loaded.EntityManager.CreateEntityQuery(typeof(InfrastructureOwner));
                Assert.That(q.CalculateEntityCount(), Is.EqualTo(owned));
                if (owned > 0) Assert.That(q.GetSingleton<InfrastructureOwner>().Operator.ToString(), Is.EqualTo(Op));
            }
        }
    }
}
