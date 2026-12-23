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
using OpenSquare.Core.Saving;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Transport;
using OpenSquare.Simulation.Underground;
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
        EntityManager Em => m_World.EntityManager;

        static IReadOnlyDictionary<string, object> Map(params (string key, object value)[] entries) => entries.ToDictionary(e => e.key, e => e.value);

        static IReadOnlyList<object> List(params object[] items) => items;

        static GovernanceDefinition Town() => GovernanceReader.Read(new DataTable(Map(
            ("id", "town"),
            ("levels", List(Map(("id", "nation"), ("kind", "state")), Map(("id", "town"), ("kind", "municipality"), ("parent", "nation")))),
            ("bodies", List(Map(("id", "council"), ("level", "town")))),
            ("offices", List(
                Map(("id", "mayor"), ("level", "town"), ("head", true), ("playable", true), ("body", "council"), ("elected_by", "council"),
                    ("permissions", List("politics.*", "team.*", "transport.*", "roads.*"))))),
            ("organisations", List(
                Map(("id", "tunnel"), ("name", "Tunnel Co"), ("capital", 1_000_000.0), ("owns", List("transit_operator:" + Op)),
                    ("offices", List(Map(("id", "ceo"), ("playable", true), ("permissions", List("transport.lines", "transport.remove"))))))))), "test"), "test");

        [SetUp]
        public void SetUp()
        {
            m_Editor = GameSession.IsScenarioEditor;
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
            GovernanceSession.EndGame();
            CompanyAccounts.Reset();
            CompanyTerms.Reset();
            EconomySession.Reset();
            TransitRules.Current = null;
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
            CrossSection track = RailSections.FromRail(RailPresets.BuiltIn(RailRules.Current).First(r => r.Kind == RailKind.Heavy));
            Assert.That(RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(0f, 0f, 2_000f), new float3(300f, 0f, 2_000f)), track, TerraformContext.ScenarioEditor, out _), Is.GreaterThan(0));
            Assert.That(RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(300f, 0f, 2_000f), new float3(600f, 0f, 2_000f)), track, TerraformContext.ScenarioEditor, out _), Is.GreaterThan(0));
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
            var give = Apply(new SetInfrastructureOwnerCommand(new float3(100f, 0f, 2_000f), true, Op));
            Assert.That(give.Reason, Is.Null);
            Assert.That(give.Changed, Is.EqualTo(tunnel.Count));
            Assert.That(tunnel.All(e => InfrastructureOwners.OwnerOf(Em, e) == Op), Is.True);
            Assert.That(InfrastructureOwners.UpkeepByOperator(Em)[Op], Is.EqualTo(year));

            var pull = Apply(new BulldozeRoadCommand(new float3(100f, 0f, 2_000f)));
            Assert.That(pull.Removed, Is.False, "a company's tunnel is not pulled down");
            Assert.That(pull.Reason, Does.Contain("Tunnel Co"));

            // A road built across at the level cuts it; every piece stays the company's.
            int before = tunnel.Count;
            RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(150f, 0f, 1_900f), new float3(150f, 0f, 2_100f)));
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

        [Test]
        public void InsolventItsTerminalsAndTunnelsGoBack()
        {
            Govern(played: true);
            Entity terminal = PlaceTerminal(0f);
            List<Entity> tunnel = Tunnel();
            Apply(new SetInfrastructureOwnerCommand(float3.zero, false, Op));
            Apply(new SetInfrastructureOwnerCommand(new float3(100f, 0f, 2_000f), true, Op));
            CompanyAccounts.Current.Book("tunnel", 0, April, CompanyMoney.Rent, 100_000_000_000);
            m_Transport.KeepCompanies(GameCalendar.DayNumber(May), May, new List<FleetEvent>());
            Assert.That(CompanyAccounts.Current.Of("tunnel").Insolvencies, Is.EqualTo(1));
            Assert.That(InfrastructureOwners.OwnerOf(Em, terminal), Is.Null);
            Assert.That(tunnel.All(e => InfrastructureOwners.OwnerOf(Em, e) == null), Is.True);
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
