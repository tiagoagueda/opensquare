using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Undo;
using OpenSquare.Core.Utilities;
using OpenSquare.Simulation.Economy;
using OpenSquare.Simulation.Transport;
using OpenSquare.Simulation.Underground;
using OpenSquare.Simulation.Utilities;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// A private telecom operator on a real ECS world (issue #1412): it builds
    /// with its company's cash, serves the buildings its cables and masts
    /// reach, earns from them, keeps the town's hands off while played, loses
    /// its network to the layers' owners when insolvent, and survives a save.
    /// </summary>
    public class TelecomCompaniesTests
    {
        const string Op = "private";
        const string Cable = "fibre.cable_96";
        const string Mast = "radio.cell_mast";
        static readonly long Start = GameCalendar.ToMilliseconds(2027, 4, 14, 12);

        World m_World;
        UtilitySystem m_System;
        TransportSystem m_Transport;
        EntityManager Em => m_World.EntityManager;

        static IReadOnlyDictionary<string, object> Map(params (string key, object value)[] entries) => entries.ToDictionary(e => e.key, e => e.value);

        static IReadOnlyList<object> List(params object[] items) => items;

        static GovernanceDefinition Town(double capital) => GovernanceReader.Read(new DataTable(Map(
            ("id", "town"),
            ("levels", List(Map(("id", "nation"), ("kind", "state")), Map(("id", "town"), ("kind", "municipality"), ("parent", "nation")))),
            ("bodies", List(Map(("id", "council"), ("level", "town")))),
            ("offices", List(
                Map(("id", "mayor"), ("level", "town"), ("head", true), ("playable", true), ("body", "council"), ("elected_by", "council"),
                    ("permissions", List("politics.*", "team.*", "utilities.*"))))),
            ("organisations", List(
                Map(("id", "telecom"), ("name", "Telecom Co"), ("capital", capital), ("owns", List("telecom_operator:private")),
                    ("offices", List(Map(("id", "ceo"), ("playable", true), ("permissions", List("utilities.build", "utilities.remove", "utilities.operator"))))))))), "test"), "test");

        [SetUp]
        public void SetUp()
        {
            m_World = new World("Telecom companies test world");
            Entity clock = Em.CreateEntity(typeof(SimClock));
            Em.SetComponentData(clock, SimClock.Create(7, Start));
            m_System = m_World.CreateSystemManaged<UtilitySystem>();
            m_Transport = m_World.CreateSystemManaged<TransportSystem>();
            Clear();
            // No shipped ruleset gives the town the backbone or the airwaves; with no ruleset they would be the town's.
            UtilityRules.Current = UtilityRules.FromOwners((network, _) => network == "telecom" ? UtilityOwner.State : UtilityOwner.Municipal);
        }

        [TearDown]
        public void TearDown()
        {
            m_World.Dispose();
            SanitationSession.Reset();
            Clear();
        }

        static void Clear()
        {
            GovernanceSession.EndGame();
            CompanyAccounts.Reset();
            TelecomOperators.Reset();
            TelecomOperatorRules.Current = null;
            UtilityRules.Current = null;
            UtilityStatus.Clear();
            TunnelPower.Clear();
        }

        GovernanceState Govern(double capital, bool played = true)
        {
            GovernanceState s = GovernanceSession.Start(Town(capital), VacancyPolicy.AppointerActs, Start);
            s.SyncElection(0, true);
            if (played) s.TakeOffice(1, "ceo");
            return s;
        }

        T Apply<T>(T command) where T : ISimCommand
        {
            command.Apply(Em, 0);
            return command;
        }

        CompanyBook Book => CompanyAccounts.Current.Of("telecom");

        static int April => CompanyBooks.MonthOf(Start);

        /// <summary>Streets with electricity, an exchange beside them and homes in a block; then the company's cable past the homes, and its mast.</summary>
        Entity Served(out Entity cable, out Entity mast)
        {
            Apply(new BuildRoadGridCommand(float3.zero, 2, 100f));
            foreach (float line in new[] { -100f, 0f, 100f })
            {
                foreach (float mid in new[] { -50f, 50f })
                {
                    Apply(new LayRoadUtilityCommand(new float3(mid, 0, line), UtilityKind.Power, 4));
                    Apply(new LayRoadUtilityCommand(new float3(line, 0, mid), UtilityKind.Power, 4));
                }
            }

            Apply(new PlaceUtilityFacilityCommand("power.transformer", new float3(-110, 0, -110), 0f, editor: true));
            Apply(new PlaceUtilityFacilityCommand("power.grid_mv", new float3(-300, 0, -100), 0f, editor: true));
            Apply(new BuildUtilityLineCommand("power.mv_overhead", new float3(-300, 0, -100), new float3(-111.2f, 0, -110), editor: true));
            Entity homes = Apply(new PlaceUtilityFacilityCommand("demand.homes", new float3(-50, 0, -50), 0f, editor: true)).Placed;
            Assert.That(homes, Is.Not.EqualTo(Entity.Null));

            var exchange = Apply(new PlaceTelecomFacilityCommand(Op, "fibre.exchange", new float3(-50, 0, 30)));
            Assert.That(exchange.Reason, Is.Null);
            var lay = Apply(new BuildTelecomLineCommand(Op, Cable, new float3(-50, 0, 30), new float3(-30, 0, -50)));
            Assert.That(lay.Reason, Is.Null);
            var put = Apply(new PlaceTelecomFacilityCommand(Op, Mast, new float3(50, 0, 50)));
            Assert.That(put.Reason, Is.Null);
            Assert.That(TelecomCompanies.OwnerOf(Em, exchange.Placed), Is.Null, "the exchange is the backbone's");
            cable = lay.Built;
            mast = put.Placed;
            return homes;
        }

        [Test]
        public void ItBuildsOnlyWithTheCompanysCash()
        {
            FacilityType type = UtilityCatalog.Facility(Mast);
            Govern(type.CostCents / 100 + 1);
            var first = Apply(new PlaceTelecomFacilityCommand(Op, Mast, float3.zero));
            Assert.That(first.Reason, Is.Null);
            Assert.That(TelecomCompanies.OwnerOf(Em, first.Placed), Is.EqualTo(Op));
            Assert.That(Book.CashCents, Is.EqualTo(100));
            Assert.That(Book.Of(April)[CompanyMoney.Works], Is.EqualTo(type.CostCents));

            var second = Apply(new PlaceTelecomFacilityCommand(Op, Mast, new float3(500, 0, 0)));
            Assert.That(second.Reason, Is.EqualTo("The company cannot afford it."));
            Assert.That(second.Placed, Is.EqualTo(Entity.Null));
        }

        [Test]
        public void ItBuildsMastsAndFibreAndNothingElse()
        {
            Govern(100_000_000);
            Assert.That(Apply(new PlaceTelecomFacilityCommand(Op, "radio.tv_transmitter", float3.zero)).Reason, Is.Not.Null);
            Assert.That(Apply(new PlaceTelecomFacilityCommand(Op, "water.tower", float3.zero)).Reason, Is.Not.Null);
            Assert.That(Apply(new BuildTelecomLineCommand(Op, "water.pipe_300", float3.zero, new float3(50, 0, 0))).Reason, Is.Not.Null);
            Assert.That(Apply(new PlaceTelecomFacilityCommand("nobody", Mast, float3.zero)).Reason, Is.EqualTo("There is no such telecom company here."));
            Assert.That(Book, Is.Null, "nothing was paid");
        }

        [Test]
        public void WhereTheBackboneIsTheTownsItAsksTheTownForAnExchange()
        {
            UtilityRules.Current = UtilityRules.Default();
            Govern(100_000_000);
            var exchange = Apply(new PlaceTelecomFacilityCommand(Op, "fibre.exchange", float3.zero));
            Assert.That(exchange.Reason, Is.EqualTo("The backbone here is the town's: ask the town for an exchange."));
            Assert.That(exchange.Placed, Is.EqualTo(Entity.Null));
            Assert.That(Apply(new PlaceTelecomFacilityCommand(Op, Mast, float3.zero)).Reason, Is.Null, "its masts are its own business");
        }

        [Test]
        public void ItsThingsAreItsAloneWhileItIsPlayed()
        {
            GovernanceState s = Govern(100_000_000);
            Apply(new PlaceTelecomFacilityCommand(Op, Mast, float3.zero));
            IReadOnlyList<string> owners = new RemoveUtilityCommand(float3.zero).OwnersIn(Em);
            Assert.That(owners, Is.EqualTo(new[] { "telecom_operator:private" }));
            Assert.That(s.AllowsOn(1, Permissions.UtilitiesRemove, GovernedPlace.CityWide, owners, out _), Is.True);
            Assert.That(s.AllowsOn(0, Permissions.UtilitiesRemove, GovernedPlace.CityWide, owners, out _), Is.False);
            Assert.That(TelecomCompanies.OperatorPlayedBy(1, Permissions.UtilitiesBuild), Is.EqualTo(Op));
            Assert.That(TelecomCompanies.OperatorPlayedBy(0, Permissions.UtilitiesBuild), Is.Null, "the mayor builds the town's");

            Assert.That(Apply(new RemoveUtilityCommand(float3.zero)).Reason, Is.Null, "whoever the rules give the airwaves");
            Assert.That(Em.CreateEntityQuery(typeof(TelecomOwned)).CalculateEntityCount(), Is.Zero);
        }

        [Test]
        public void ItServesAndBillsWhatItsNetworkReaches()
        {
            Govern(100_000_000);
            Entity homes = Served(out Entity cable, out _);
            m_System.SolveNow();
            Assert.That(Em.GetComponentData<UtilityService>(homes).Fibre, Is.EqualTo(PowerService.On));
            Assert.That(UtilityStatus.TelecomCustomers.TryGetValue(homes, out TelecomCustomer c), Is.True);
            Assert.That(c.FibreOperator, Is.EqualTo(Op));
            Assert.That(c.Premises, Is.GreaterThan(0));
            Assert.That(c.MobileOperator, Is.EqualTo(Op));

            TelecomOperatorMonth month = TelecomCompanies.Month(Em, Op);
            Assert.That(month.Masts, Is.EqualTo(1));
            Assert.That(month.CableMetres, Is.EqualTo(Em.GetComponentData<UtilityLine>(cable).Length).Within(0.01));
            Assert.That(month.BillingCents, Is.GreaterThan(0));
            Assert.That(month.NetworkCents, Is.GreaterThan(0));

            m_Transport.KeepCompanies(GameCalendar.DayNumber(Start), GameCalendar.ToMilliseconds(2027, 5, 1, 1), new List<FleetEvent>());
            Assert.That(Book.Of(April)[CompanyMoney.Billing], Is.EqualTo(month.BillingCents));
            Assert.That(Book.Of(April)[CompanyMoney.Upkeep], Is.EqualTo(month.CostCents(TelecomOperatorRules.Current)));
            Assert.That(Book.SettledMonth, Is.EqualTo(April));
        }

        [Test]
        public void ADearerOperatorHasFewerSubscribersAndTheRulesCapItsPrices()
        {
            Govern(100_000_000);
            Served(out _, out _);
            m_System.SolveNow();
            long before = TelecomCompanies.Month(Em, Op).SubscribersMilli;
            Assert.That(Apply(new SetTelecomPricesCommand(Op, new TelecomPrices(4_500, 1_800))).Reason, Is.Null);
            Assert.That(TelecomCompanies.Month(Em, Op).SubscribersMilli, Is.LessThan(before));
            Assert.That(Apply(new SetTelecomPricesCommand(Op, new TelecomPrices(1_000_000, 0))).Reason, Is.Not.Null);
            Assert.That(TelecomOperators.Current.PricesOf(Op, TelecomOperatorRules.Current).FibreCents, Is.EqualTo(4_500));
        }

        [Test]
        public void TheTownPaysNothingForACompanysNetwork()
        {
            Govern(100_000_000);
            using EntityQuery lines = Em.CreateEntityQuery(typeof(UtilityLine)), facilities = Em.CreateEntityQuery(typeof(UtilityFacility));
            long before = UtilityCostSystem.Compute(Em, lines, facilities).TotalCents;
            Apply(new BuildTelecomLineCommand(Op, Cable, float3.zero, new float3(900, 0, 0)));
            Assert.That(UtilityCostSystem.Compute(Em, lines, facilities).TotalCents, Is.EqualTo(before));
        }

        [Test]
        public void WithNoCompanyNetworkNobodyIsACustomer()
        {
            Govern(100_000_000, played: false);
            Entity homes = Apply(new PlaceUtilityFacilityCommand("demand.homes", float3.zero, 0f, editor: true)).Placed;
            Apply(new PlaceUtilityFacilityCommand(Mast, new float3(80, 0, 0), 0f, editor: true));
            m_System.SolveNow();
            Assert.That(homes, Is.Not.EqualTo(Entity.Null));
            Assert.That(UtilityStatus.TelecomCustomers, Is.Empty);
            m_Transport.KeepCompanies(GameCalendar.DayNumber(Start), GameCalendar.ToMilliseconds(2027, 5, 1, 1), new List<FleetEvent>());
            Assert.That(Book, Is.Null, "no books open");
        }

        [Test]
        public void InsolventItsNetworkPassesToTheLayersOwnersAndItsPricesAreForgotten()
        {
            GovernanceState s = Govern(1_000_000);
            Entity cable = Apply(new BuildTelecomLineCommand(Op, Cable, float3.zero, new float3(200, 0, 0))).Built;
            Entity mast = Apply(new PlaceTelecomFacilityCommand(Op, Mast, new float3(300, 0, 0))).Placed;
            Apply(new SetTelecomPricesCommand(Op, new TelecomPrices(1_000, 500)));
            CompanyAccounts.Current.Book("telecom", 0, April, CompanyMoney.Rent, 1_000_000_000); // far past its debt limit

            m_Transport.KeepCompanies(GameCalendar.DayNumber(Start), GameCalendar.ToMilliseconds(2027, 5, 1, 1), new List<FleetEvent>());
            Assert.That(Book.Insolvencies, Is.EqualTo(1));
            Assert.That(Book.CashCents, Is.EqualTo(0), "nobody starts it again yet");
            Assert.That(Apply(new BuildTelecomLineCommand(Op, Cable, float3.zero, new float3(0, 0, 200))).Reason, Is.Not.Null, "out of business (#1786)");
            Assert.That(Em.Exists(cable) && Em.Exists(mast), Is.True, "the service goes on");
            Assert.That(TelecomCompanies.OwnerOf(Em, cable), Is.Null);
            Assert.That(TelecomCompanies.OwnerOf(Em, mast), Is.Null);
            Assert.That(TelecomOperators.Current.PricesOf(Op, TelecomOperatorRules.Current).FibreCents, Is.EqualTo(TelecomOperatorRules.Current.FibrePriceCents));
            Assert.That(s.IsPlayed("telecom"), Is.True, "its player keeps the seat");
        }

        [Test]
        public void AnUndoneCableGivesTheCompanyItsMoneyBack()
        {
            Govern(1_000_000);
            var lay = Apply(new BuildTelecomLineCommand(Op, Cable, float3.zero, new float3(200, 0, 0)));
            Assert.That(Book.CashCents, Is.EqualTo(100_000_000 - lay.CostCents));
            UndoEntry<UndoBuildCommand> entry = UndoKinds.EntryFor(lay, Start, 0, 0);
            Assert.That(entry.Kind, Is.EqualTo(UndoKind.TelecomCable));
            Assert.That(entry.Inverse.OwnersIn(Em), Is.EqualTo(new[] { "telecom_operator:private" }));
            Apply(entry.Inverse);
            Assert.That(entry.Inverse.Undone, Is.EqualTo(1), entry.Inverse.Reason);
            Assert.That(Em.Exists(lay.Built), Is.False);
            Assert.That(Book.CashCents, Is.EqualTo(100_000_000));
        }

        [Test]
        public void ATownTakingOutAnExchangeLeavesTheCompanysCable()
        {
            Govern(100_000_000);
            Entity exchange = Apply(new PlaceTelecomFacilityCommand(Op, "fibre.exchange", float3.zero)).Placed;
            Assert.That(exchange, Is.Not.EqualTo(Entity.Null));
            Entity cable = Apply(new BuildTelecomLineCommand(Op, Cable, float3.zero, new float3(200, 0, 0))).Built;
            UtilityEditor.Remove(Em, float3.zero, 1f, takeStateLines: true, takeCompanyLines: false);
            Assert.That(Em.Exists(exchange), Is.False);
            Assert.That(Em.Exists(cable), Is.True);
            Assert.That(Em.Exists(Em.GetComponentData<UtilityLine>(cable).A) && Em.Exists(Em.GetComponentData<UtilityLine>(cable).B), Is.True);
        }

        [Test]
        public void OwnersAndPricesSurviveASaveAndAnOlderSaveHasNone()
        {
            Govern(100_000_000);
            Entity cable = Apply(new BuildTelecomLineCommand(Op, Cable, float3.zero, new float3(200, 0, 0))).Built;
            Entity mast = Apply(new PlaceTelecomFacilityCommand(Op, Mast, new float3(300, 0, 0))).Placed;
            Apply(new PlaceUtilityFacilityCommand(Mast, new float3(600, 0, 0), 0f, editor: true)); // not the company's
            Apply(new SetTelecomPricesCommand(Op, new TelecomPrices(2_000, 700)));
            Assert.That(Em.Exists(cable) && Em.Exists(mast), Is.True);

            var sections = new List<SaveSection> { new UtilitySaveSection(), new TelecomOperatorsSaveSection() };
            var warnings = new List<string>();
            List<SaveChunk> saved = WorldSaver.Capture(Em, sections, warnings);
            List<SaveChunk> older = WorldSaver.Capture(Em, new List<SaveSection> { new UtilitySaveSection() }, warnings);
            using var loaded = new World("Loaded telecom world");
            TelecomOperators.Reset();
            WorldSaver.Restore(loaded.EntityManager, saved, sections, warnings);
            Assert.That(warnings, Is.Empty);
            using (EntityQuery owned = loaded.EntityManager.CreateEntityQuery(typeof(TelecomOwned)))
            {
                Assert.That(owned.CalculateEntityCount(), Is.EqualTo(2));
            }

            Assert.That(TelecomOperators.Current.PricesOf(Op, TelecomOperatorRules.Current).MobileCents, Is.EqualTo(700));

            using var old = new World("Older telecom world");
            WorldSaver.Restore(old.EntityManager, older, sections, warnings);
            using (EntityQuery owned = old.EntityManager.CreateEntityQuery(typeof(TelecomOwned)))
            {
                Assert.That(owned.CalculateEntityCount(), Is.Zero);
            }

            Assert.That(TelecomOperators.Current.PricesOf(Op, TelecomOperatorRules.Current).MobileCents, Is.EqualTo(1_200));
        }
    }
}
