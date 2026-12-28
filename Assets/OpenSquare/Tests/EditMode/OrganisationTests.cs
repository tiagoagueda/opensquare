using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Multiplayer;
using OpenSquare.Core.Politics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Organisations beside the government (issue #1410): companies in the
    /// governance format, their offices' permissions counting only on what the
    /// company owns, the town's running it while nobody plays it, the lobby's
    /// company section and saves. Plain C#; runs in Unity and with
    /// <c>dotnet test DotNet/OpenSquare.Pure.sln</c>.
    /// </summary>
    public class OrganisationTests
    {
        const int Me = 0, Friend = 1, Rival = 2;
        const string Concession = "transit_operator:concession";
        const string Municipal = "transit_operator:municipal";
        const string Water = "utility_concession:water_distribution";

        static IReadOnlyDictionary<string, object> Map(params (string key, object value)[] entries) =>
            entries.ToDictionary(e => e.key, e => e.value);

        static IReadOnlyList<object> List(params object[] items) => items;

        static IReadOnlyDictionary<string, object> Office(string id, params (string key, object value)[] extra)
        {
            var d = new Dictionary<string, object> { ["id"] = id };
            foreach ((string key, object value) in extra)
            {
                d[key] = value;
            }

            return d;
        }

        static IReadOnlyDictionary<string, object> BusCompany(params IReadOnlyDictionary<string, object>[] offices) =>
            Map(("id", "buses"), ("name", "Bus Co"), ("kind", "company"), ("owns", List(Concession)),
                ("offices", offices.Length > 0 ? List(offices.Cast<object>().ToArray()) : List(
                    Office("ceo", ("playable", true), ("permissions", List("transport.lines", "team.appoint", "team.dismiss"))),
                    Office("operations", ("appointed_by", "ceo"), ("playable", true), ("permissions", List("transport.lines"))))));

        static IReadOnlyDictionary<string, object> WaterCompany() =>
            Map(("id", "water"), ("kind", "company"), ("owns", List("utility_concession:*")),
                ("offices", List(Office("water_ceo", ("playable", true), ("permissions", List("utilities.build", "utilities.remove"))))));

        static IReadOnlyDictionary<string, object> Root(params object[] organisations) => Map(
            ("id", "town"),
            ("levels", List(Map(("id", "nation"), ("kind", "state")), Map(("id", "town"), ("kind", "municipality"), ("parent", "nation")),
                Map(("id", "district"), ("kind", "sub_municipal"), ("parent", "town")))),
            ("bodies", List(Map(("id", "council"), ("level", "town")))),
            ("offices", List(
                Office("mayor", ("level", "town"), ("head", true), ("playable", true), ("body", "council"), ("elected_by", "council"),
                    ("permissions", List("politics.*", "team.*", "finance.budget"))),
                Office("transport", ("level", "town"), ("appointed_by", "mayor"), ("playable", true), ("permissions", List("transport.*"))),
                Office("utilities", ("level", "town"), ("appointed_by", "mayor"), ("playable", true), ("permissions", List("utilities.*"))),
                Office("manager", ("level", "district"), ("appointed_by", "mayor"), ("playable", true), ("permissions", List("props.place"))))),
            ("organisations", List(organisations)));

        static GovernanceDefinition Town() => GovernanceReader.Read(new DataTable(Root(BusCompany(), WaterCompany()), "test"), "test");

        static GovernanceState Started(VacancyPolicy policy = VacancyPolicy.AppointerActs)
        {
            var s = new GovernanceState(Town(), policy);
            s.SyncElection(Me, true);
            return s;
        }

        static string ReadError(IReadOnlyDictionary<string, object> root) =>
            Assert.Throws<GovernanceException>(() => GovernanceReader.Read(new DataTable(root, "bad"))).Message;

        // ---- the format --------------------------------------------------------

        [Test]
        public void OrganisationsAreReadWithTheirOfficesAfterTheGovernments()
        {
            GovernanceDefinition d = Town();
            Assert.That(d.Organisations.Select(o => o.Id), Is.EqualTo(new[] { "buses", "water" }));
            OrganisationDefinition buses = d.Organisation("buses");
            Assert.That(buses.Name, Is.EqualTo("Bus Co"));
            Assert.That(buses.Kind, Is.EqualTo(OrganisationKind.Company));
            Assert.That(d.Organisation("water").Name, Is.EqualTo("water"), "the id names it by default");
            Assert.That(d.Offices.Select(o => o.Id), Is.EqualTo(new[] { "mayor", "transport", "utilities", "manager", "ceo", "operations", "water_ceo" }));
            Assert.That(d.OfficesOf("buses").Select(o => o.Id), Is.EqualTo(new[] { "ceo", "operations" }));

            OfficeDefinition ceo = d.Office("ceo");
            Assert.That(ceo.Organisation, Is.EqualTo("buses"));
            Assert.That(ceo.Level, Is.Null, "a company is beside the levels, not on one");
            Assert.That(ceo.Filling, Is.EqualTo(OfficeFilling.Election), "chosen by its owners");
            Assert.That(ceo.Territorial, Is.False);
            Assert.That(d.Office("operations").Filling, Is.EqualTo(OfficeFilling.Appointment));
            Assert.That(d.Office("operations").DismissedBy, Is.EqualTo(new[] { "ceo" }));
            Assert.That(d.Office("mayor").Organisation, Is.Null);

            Assert.That(d.OwnerOf(Concession), Is.SameAs(buses));
            Assert.That(d.OwnerOf(Municipal), Is.Null, "the municipal company is the town's");
            Assert.That(d.OwnerOf(Water)?.Id, Is.EqualTo("water"), "a * covers every id of its kind");
            Assert.That(d.OwnerOf(null), Is.Null);
        }

        [Test]
        public void AFileWithoutOrganisationsHasNone()
        {
            var root = new Dictionary<string, object>(Root());
            root.Remove("organisations");
            GovernanceDefinition d = GovernanceReader.Read(new DataTable(root, "test"));
            Assert.That(d.Organisations, Is.Empty);
            Assert.That(d.Offices.All(o => o.Organisation == null), Is.True);
        }

        [Test]
        public void OwnerKeysAreChecked()
        {
            Assert.That(Owners.IsWellFormed("transit_operator:concession"), Is.True);
            Assert.That(Owners.IsWellFormed("utility_concession:*"), Is.True);
            Assert.That(Owners.IsWellFormed("telecom:mast"), Is.False, "a kind the game does not know");
            Assert.That(Owners.IsWellFormed("transit_operator:"), Is.False);
            Assert.That(Owners.IsWellFormed("transit_operator"), Is.False);
            Assert.That(Owners.IsWellFormed("transit_operator:Bus Co"), Is.False);
            Assert.That(Owners.Matches("transit_operator:*", "transit_operator:x"), Is.True);
            Assert.That(Owners.Matches("transit_operator:*", "utility_concession:x"), Is.False);
            Assert.That(Owners.TransitOperator("concession"), Is.EqualTo(Concession));
            Assert.That(Owners.UtilityConcession("water_distribution"), Is.EqualTo(Water));
        }

        [Test]
        public void AWrongOrganisationFailsWithItsPlace()
        {
            StringAssert.Contains("must be a kind of owner",
                ReadError(Root(Map(("id", "x"), ("owns", List("telecom:masts")), ("offices", List(Office("boss")))))));
            StringAssert.Contains("already organisation 'buses''s",
                ReadError(Root(BusCompany(), Map(("id", "rival"), ("owns", List("transit_operator:*")), ("offices", List(Office("boss")))))));
            StringAssert.Contains("needs at least one office",
                ReadError(Root(Map(("id", "x"), ("owns", List(Concession))))));
            StringAssert.Contains("organisations[2] ('rival'): offices[1] ('boss'): 'appointed_by' names another organisation's office: 'ceo'",
                ReadError(Root(BusCompany(), Map(("id", "rival"), ("owns", List("transit_operator:other")), ("offices", List(Office("boss", ("appointed_by", "ceo"))))))));
            StringAssert.Contains("'reports_to' names no office: 'nobody'",
                ReadError(Root(BusCompany(Office("ceo", ("reports_to", "nobody"))))));
            StringAssert.Contains("unknown key 'level'",
                ReadError(Root(BusCompany(Office("ceo", ("level", "town"))))));
            StringAssert.Contains("not ex officio",
                ReadError(Root(BusCompany(Office("ceo"), Office("seat", ("filled_by", "ex_officio"))))));
            StringAssert.Contains("office 'mayor' is defined twice",
                ReadError(Root(BusCompany(Office("mayor")))));
            StringAssert.Contains("organisation 'buses' is defined twice",
                ReadError(Root(BusCompany(), Map(("id", "buses"), ("offices", List(Office("boss")))))));
            StringAssert.Contains("matches nothing",
                ReadError(Root(BusCompany(Office("ceo", ("permissions", List("harbour.build")))))));
        }

        /// <summary>The town's own transport company: the mayor appoints its chief executive, who answers to the transport office.</summary>
        static IReadOnlyDictionary<string, object> MunicipalCompany() =>
            Map(("id", "city_buses"), ("name", "City Buses"), ("kind", "public_company"), ("owns", List(Municipal)),
                ("offices", List(
                    Office("city_ceo", ("appointed_by", "mayor"), ("reports_to", "transport"), ("playable", true),
                        ("permissions", List("transport.lines", "team.appoint", "team.dismiss"))),
                    Office("city_operations", ("appointed_by", "city_ceo"), ("playable", true), ("permissions", List("transport.lines"))))));

        [Test]
        public void ACompanysHeadMayBeAppointedByTheTown()
        {
            GovernanceDefinition d = GovernanceReader.Read(new DataTable(Root(BusCompany(), WaterCompany(), MunicipalCompany()), "test"), "test");
            Assert.That(d.Organisation("city_buses").Kind, Is.EqualTo(OrganisationKind.PublicCompany));
            Assert.That(d.Office("city_ceo").Filling, Is.EqualTo(OfficeFilling.Appointment));
            Assert.That(d.Office("city_ceo").DismissedBy, Is.EqualTo(new[] { "mayor" }));

            var s = new GovernanceState(d, VacancyPolicy.AppointerActs);
            s.SyncElection(Me, true);

            // Vacant, the mayor runs it as appointer, but that is the town running it: as before roles.
            Assert.That(s.ActingPlayers("city_ceo"), Is.EqualTo(new[] { Me }));
            Assert.That(s.IsPlayed("city_buses"), Is.False);
            Assert.That(s.PermissionsOn(Me, "city_buses"), Is.Empty, "the mayor gains nothing through the company");
            Assert.That(s.HasThroughOrganisation(Me, Permissions.TransportLines), Is.False);
            Assert.That(s.AllowsOn(Me, Permissions.TransportLines, GovernedPlace.CityWide, Municipal), Is.True);

            // The mayor appoints a player: the company's lines and fleet are theirs while they play it.
            Assert.That(s.Appoint(Me, "city_ceo", Friend).IsDone, Is.True);
            Assert.That(s.IsPlayed("city_buses"), Is.True);
            Assert.That(s.AllowsOn(Friend, Permissions.TransportLines, GovernedPlace.CityWide, Municipal), Is.True);
            Assert.That(s.AllowsOn(Friend, Permissions.TransportLines, GovernedPlace.CityWide, Concession), Is.False, "another company's");
            Assert.That(s.AllowsOn(Me, Permissions.TransportLines, GovernedPlace.CityWide, new[] { Municipal }, out OrganisationDefinition theirs), Is.False);
            Assert.That(theirs?.Id, Is.EqualTo("city_buses"));
            Assert.That(s.AllowsOn(Me, Permissions.TransportFacilities, GovernedPlace.CityWide, Municipal), Is.True, "what it does not do stays the town's");

            // Their own team: the CEO appoints the head of operations, as the company's.
            Assert.That(s.ActingPlayers("city_operations"), Is.EqualTo(new[] { Friend }));
            Assert.That(s.Appoint(Friend, "city_operations", Rival).IsDone, Is.True);
            Assert.That(s.AllowsOn(Rival, Permissions.TransportLines, GovernedPlace.CityWide, Municipal), Is.True);

            // The appointer dismisses the CEO as usual; the transport manager they report to does not.
            s.TakeOffice(Rival, "transport");
            Assert.That(s.CanDismiss(Rival, "city_ceo"), Is.False, "reporting to an office is not being appointed by it");
            Assert.That(s.CanDismiss(Me, "city_ceo"), Is.True);
            Assert.That(s.Dismiss(Me, "city_ceo", Friend).IsDone, Is.True);
            Assert.That(s.IsPlayed("city_buses"), Is.False, "back to the town");
            Assert.That(s.AllowsOn(Rival, Permissions.TransportLines, GovernedPlace.CityWide, Municipal), Is.True, "the transport manager runs its lines again");

            // The team panel shows the companies after the levels, each named after it.
            List<TeamOffice> team = GovernanceTeam.Offices(s, Me);
            TeamOffice ceo = team.Single(t => t.Office.Id == "city_ceo");
            Assert.That(ceo.Level.Name, Is.EqualTo("City Buses"));
            Assert.That(ceo.CanAppoint, Is.True, "the mayor appoints from the panel");
            Assert.That(team.FindIndex(t => t.Office.Id == "ceo"), Is.GreaterThan(team.FindIndex(t => t.Office.Id == "manager")));
        }

        [Test]
        public void ACompanysHeadStaysWhenTheTownsHeadChanges()
        {
            GovernanceDefinition d = GovernanceReader.Read(new DataTable(Root(BusCompany(), WaterCompany(), MunicipalCompany()), "test"), "test");
            var s = new GovernanceState(d, VacancyPolicy.AppointerActs);
            s.SyncElection(Me, true);
            Assert.That(s.Appoint(Me, "transport", Rival).IsDone, Is.True);
            Assert.That(s.Appoint(Me, "city_ceo", Friend).IsDone, Is.True);
            Assert.That(s.Appoint(Friend, "city_operations", Rival).IsDone, Is.True);

            // A new mayor: the town's appointees go, the company's head and their team stay.
            s.SyncElection(Rival, true);
            Assert.That(s.Holds(Rival, "mayor"), Is.True);
            Assert.That(s.IsVacant("transport"), Is.True, "the town's own appointees end their term");
            Assert.That(s.Holds(Friend, "city_ceo"), Is.True);
            Assert.That(s.Holds(Rival, "city_operations"), Is.True);
            Assert.That(s.IsPlayed("city_buses"), Is.True);

            // The new mayor is the appointer and may still dismiss them.
            Assert.That(s.CanDismiss(Rival, "city_ceo"), Is.True);
            Assert.That(s.Dismiss(Rival, "city_ceo", Friend).IsDone, Is.True);

            // Within a company the chain still holds: a new chief executive ends their head of operations' term.
            GovernanceState c = Started();
            c.SetElected("ceo", Friend);
            Assert.That(c.Appoint(Friend, "operations", Rival).IsDone, Is.True);
            c.SyncElection(Rival, true);
            Assert.That(c.Holds(Friend, "ceo") && c.Holds(Rival, "operations"), Is.True, "a new mayor leaves a concessionaire alone");
            c.SetElected("ceo", Me);
            Assert.That(c.IsVacant("operations"), Is.True, "the company's own head changed");
        }

        // ---- owner scope -------------------------------------------------------

        [Test]
        public void ACompanysOfficesCountOnlyOnWhatItOwns()
        {
            GovernanceState s = Started(VacancyPolicy.Ai);
            s.TakeOffice(Friend, "ceo");

            // As a district manager's count only in their district: the toolbar shows the tool, the town's lines refuse it.
            Assert.That(s.Allows(Friend, Permissions.TransportLines), Is.True, "somewhere: the toolbar keeps the line tools");
            Assert.That(s.AllowsAt(Friend, Permissions.TransportLines, GovernedPlace.CityWide), Is.False);
            Assert.That(s.AllowsOn(Friend, Permissions.TransportLines, GovernedPlace.CityWide, Concession), Is.True, "its own lines");
            Assert.That(s.AllowsOn(Friend, Permissions.TransportLines, GovernedPlace.CityWide, Municipal), Is.False, "the town's company's lines");
            Assert.That(s.AllowsOn(Friend, Permissions.TransportLines, GovernedPlace.CityWide, (string)null), Is.False, "nothing owned");
            Assert.That(s.AllowsOn(Friend, Permissions.TransportFacilities, GovernedPlace.CityWide, Concession), Is.False, "only what its offices give");
            Assert.That(s.AllowsOn(Friend, Permissions.UtilitiesBuild, GovernedPlace.CityWide, Water), Is.False, "another company's");
            Assert.That(s.AllowsOn(Friend, Permissions.PlanningZone, GovernedPlace.CityWide, Concession), Is.False, "a CEO cannot zone");
            Assert.That(s.PermissionsOn(Friend, "buses"), Is.EqualTo(new[] { "team.appoint", "team.dismiss", "transport.lines" }));
            Assert.That(s.PermissionsOn(Friend, "water"), Is.Empty);
            Assert.That(s.OrganisationsOf(Friend).Select(o => o.Id), Is.EqualTo(new[] { "buses" }));

            // Every owner a command names counts: selling vehicles of two operators needs both.
            Assert.That(s.AllowsOn(Friend, Permissions.TransportLines, GovernedPlace.CityWide, new[] { Concession, Municipal }, out _), Is.False);
            Assert.That(s.AllowsOn(Friend, Permissions.TransportLines, GovernedPlace.CityWide, new[] { Concession }, out _), Is.True);
        }

        [Test]
        public void ACompanysTunnelsAreItsOwnTeamsEvenWhileNobodyPlaysIt()
        {
            var s = new GovernanceState(GovernanceReader.Read(new DataTable(Root(BusCompany(
                Office("ceo", ("playable", true), ("permissions", List("transport.lines", "company.tunnels"))))), "test"), "test"), VacancyPolicy.AppointerActs);
            s.SyncElection(Me, true);
            s.SetGodMode(Me);

            // Its lines the town runs while nobody plays it; works in its tunnels are neither the town's nor the state's to order (#1414).
            Assert.That(s.AllowsOn(Me, Permissions.TransportLines, GovernedPlace.CityWide, Concession), Is.True);
            Assert.That(s.AllowsOn(Me, Permissions.CompanyTunnels, GovernedPlace.CityWide, Concession), Is.False);
            s.TakeOffice(Friend, "ceo");
            Assert.That(s.AllowsOn(Me, Permissions.CompanyTunnels, GovernedPlace.CityWide, new[] { Concession }, out OrganisationDefinition theirs), Is.False);
            Assert.That(theirs?.Id, Is.EqualTo("buses"));
            Assert.That(s.AllowsOn(Friend, Permissions.CompanyTunnels, GovernedPlace.CityWide, Concession), Is.True);
            Assert.That(s.AllowsOn(Friend, Permissions.CompanyTunnels, GovernedPlace.CityWide, Municipal), Is.False, "not another company's");
            Assert.That(ToolPermissions.ForCompany("transport.tunnel.rescue"), Is.EqualTo(Permissions.CompanyTunnels));
            Assert.That(ToolPermissions.ForCompany("transport.tunnel.stop"), Is.Null, "a stop on the town's road");
        }

        [Test]
        public void ACompanyNobodyPlaysRunsAsBefore()
        {
            GovernanceState s = Started();
            // Single player: the mayor runs the transport office, and with it every line, the concession's too.
            Assert.That(s.IsPlayed("buses"), Is.False);
            Assert.That(s.AllowsOn(Me, Permissions.TransportLines, GovernedPlace.CityWide, Concession), Is.True);
            Assert.That(s.AllowsOn(Me, Permissions.UtilitiesBuild, GovernedPlace.CityWide, Water), Is.True);
            Assert.That(s.ActingPlayers("ceo"), Is.Empty, "nobody appoints a company's head: the mayor does not run it");

            // Co-op: the AI runs the vacant transport office; the concession's lines are the town's to run as well.
            GovernanceState coop = Started(VacancyPolicy.Ai);
            Assert.That(coop.AllowsOn(GovernanceActors.Ai, Permissions.TransportLines, GovernedPlace.CityWide, Concession), Is.True);
        }

        [Test]
        public void WhileSomeonePlaysACompanyWhatItOwnsIsItsOwn()
        {
            GovernanceState s = Started();
            s.TakeOffice(Friend, "ceo");
            Assert.That(s.IsPlayed("buses"), Is.True);
            Assert.That(s.PlayedPermissionsOf("buses"), Is.EqualTo(new[] { "team.appoint", "team.dismiss", "transport.lines" }),
                "the vacant head of operations is run by the CEO, adding nothing more");

            Assert.That(s.AllowsOn(Me, Permissions.TransportLines, GovernedPlace.CityWide, new[] { Concession }, out OrganisationDefinition theirs), Is.False);
            Assert.That(theirs?.Id, Is.EqualTo("buses"));
            Assert.That(s.AllowsOn(Me, Permissions.TransportLines, GovernedPlace.CityWide, Municipal), Is.True, "the town's own lines stay the town's");
            Assert.That(s.AllowsOn(Me, Permissions.TransportFacilities, GovernedPlace.CityWide, Concession), Is.True, "what the company's offices do not do stays the town's");
            Assert.That(s.AllowsOn(Me, Permissions.UtilitiesBuild, GovernedPlace.CityWide, Water), Is.True, "nobody plays the water company");
            Assert.That(s.AllowsOn(GovernanceActors.Rules, Permissions.TransportLines, GovernedPlace.CityWide, Concession), Is.True, "the rules are never refused");

            // A dropped player's company is covered by the game: the town runs it again until they return.
            Assert.That(s.Drop(Friend), Is.True);
            Assert.That(s.IsPlayed("buses"), Is.False);
            Assert.That(s.AllowsOn(Me, Permissions.TransportLines, GovernedPlace.CityWide, Concession), Is.True);
            Assert.That(s.AllowsOn(Friend, Permissions.TransportLines, GovernedPlace.CityWide, Concession), Is.False, "away: the game acts for them");
            Assert.That(s.Return(Friend), Is.True);
            Assert.That(s.AllowsOn(Me, Permissions.TransportLines, GovernedPlace.CityWide, Concession), Is.False);
            Assert.That(s.AllowsOn(Friend, Permissions.TransportLines, GovernedPlace.CityWide, Concession), Is.True);

            // When the CEO leaves the company for the town's transport office, the town runs the company again.
            s.TakeOffice(Friend, "transport");
            Assert.That(s.IsPlayed("buses"), Is.False);
            Assert.That(s.AllowsOn(Friend, Permissions.TransportLines, GovernedPlace.CityWide, Concession), Is.True, "as the town's transport manager now");
            Assert.That(s.AllowsOn(Me, Permissions.TransportLines, GovernedPlace.CityWide, Concession), Is.False, "the mayor no longer runs the held transport office");
        }

        [Test]
        public void TheChiefExecutiveAppointsTheirOwnTeam()
        {
            GovernanceState s = Started(VacancyPolicy.AppointerActs);
            s.TakeOffice(Friend, "ceo");
            Assert.That(s.ActingPlayers("operations"), Is.EqualTo(new[] { Friend }), "the CEO runs the vacant head of operations");
            Assert.That(s.Appoint(Friend, "operations", Rival).IsDone, Is.True);
            Assert.That(s.AllowsOn(Rival, Permissions.TransportLines, GovernedPlace.CityWide, Concession), Is.True);
            Assert.That(s.AllowsOn(Rival, Permissions.TransportLines, GovernedPlace.CityWide, Municipal), Is.False);
            Assert.That(s.Appoint(Me, "operations", Me).IsDone, Is.False, "the mayor does not appoint the company's people");
            Assert.That(s.Appoint(Friend, "transport", Rival).IsDone, Is.False, "nor the CEO the town's");
            Assert.That(s.Dismiss(Friend, "operations", Rival).IsDone, Is.True);
            Assert.That(s.AllowsOn(Rival, Permissions.TransportLines, GovernedPlace.CityWide, Concession), Is.False);
        }

        [Test]
        public void ADistrictManagerKeepsTheirDistrictAndACompanyItsOwn()
        {
            GovernanceState s = Started();
            s.TakeOffice(Friend, "manager", 3);
            Assert.That(s.AllowsOn(Friend, Permissions.PropsPlace, 3, (string)null), Is.True);
            Assert.That(s.AllowsOn(Friend, Permissions.PropsPlace, 4, (string)null), Is.False);
            Assert.That(s.AllowsOn(Friend, Permissions.PropsPlace, 3, Concession), Is.True, "nobody plays the company: as before");
        }

        [Test]
        public void CompanyHoldersAreSavedAsAnyOffice()
        {
            GovernanceState s = Started();
            s.TakeOffice(Friend, "ceo");
            s.Appoint(Friend, "operations", Rival);
            var stream = new MemoryStream();
            using (var w = new BinaryWriter(stream, System.Text.Encoding.UTF8, true)) s.Write(w);
            stream.Position = 0;
            GovernanceState loaded = GovernanceState.Read(new BinaryReader(stream), Town());
            Assert.That(loaded.Holds(Friend, "ceo"), Is.True);
            Assert.That(loaded.Holds(Rival, "operations"), Is.True);
            Assert.That(loaded.AllowsOn(Me, Permissions.TransportLines, GovernedPlace.CityWide, Concession), Is.False);
            Assert.That(loaded.AllowsOn(Rival, Permissions.TransportLines, GovernedPlace.CityWide, Concession), Is.True);
        }

        // ---- the check and the lobby -------------------------------------------

        [Test]
        public void TheMunicipalCheckRefusesWhatIsACompanysOwn()
        {
            GovernanceSession.EndGame();
            try
            {
                GovernanceState s = GovernanceSession.Start(Town(), VacancyPolicy.AppointerActs);
                s.SyncElection(Me, true);
                s.TakeOffice(Friend, "ceo");
                string[] lines = { Permissions.TransportLines };
                Assert.That(MunicipalChecks.Check(Friend, lines, null, new[] { Concession }, out _, out _), Is.EqualTo(MunicipalRefusal.None));
                Assert.That(MunicipalChecks.Check(Friend, lines, null, new[] { Municipal }, out string refused, out _), Is.EqualTo(MunicipalRefusal.OutsideOrganisation));
                StringAssert.Contains("company owns", MunicipalChecks.Explain(MunicipalRefusal.OutsideOrganisation, refused));
                Assert.That(MunicipalChecks.Check(Friend, new[] { Permissions.PlanningZone }, null, new[] { Concession }, out _, out _), Is.EqualTo(MunicipalRefusal.Missing));
                Assert.That(refused, Is.EqualTo(Permissions.TransportLines));
                Assert.That(MunicipalChecks.Check(Me, lines, null, new[] { Concession }, out _, out OrganisationDefinition owner),
                    Is.EqualTo(MunicipalRefusal.OwnedByOrganisation));
                Assert.That(owner?.Id, Is.EqualTo("buses"));
                StringAssert.Contains("Bus Co", MunicipalChecks.Explain(MunicipalRefusal.OwnedByOrganisation, Permissions.TransportLines, owner));
                Assert.That(MunicipalChecks.Check(Me, lines, null, out _), Is.EqualTo(MunicipalRefusal.None), "a command that names no owner: as before");
                Assert.That(GovernanceSession.AllowsOn(Friend, Permissions.TransportLines, GovernedPlace.CityWide, new[] { Concession }, out _), Is.True);
                Assert.That(GovernanceSession.AllowsOn(Me, Permissions.TransportLines, GovernedPlace.CityWide, new[] { Concession }, out OrganisationDefinition theirs), Is.False);
                Assert.That(theirs?.Id, Is.EqualTo("buses"));
            }
            finally
            {
                GovernanceSession.EndGame();
            }
        }

        [Test]
        public void TheLobbyListsCompanyOfficesInASectionOfTheirOwn()
        {
            GovernanceDefinition d = Town();
            Assert.That(LobbyRoles.Coop(d).Select(o => o.Id), Is.EqualTo(new[] { "transport", "utilities" }), "the town's offices only");
            Assert.That(LobbyRoles.Companies(d).Select(o => o.Id), Is.EqualTo(new[] { "ceo", "operations", "water_ceo" }));

            List<LobbyRole> roles = LobbyRoles.List(null, d);
            List<string> offices = roles.Select(r => r.Office).ToList();
            int firstCompany = offices.IndexOf("ceo");
            Assert.That(firstCompany, Is.GreaterThan(offices.IndexOf("manager")), "after the town's and its districts'");
            Assert.That(offices.Skip(firstCompany).Take(3), Is.EqualTo(new[] { "ceo", "operations", "water_ceo" }));
            Assert.That(roles.Where(r => r.Office == "ceo").Select(r => r.Municipality), Is.EqualTo(new[] { LobbyState.GovernedMunicipality }));

            LobbyState lobby = LobbyState.SinglePlayer("Ana");
            Assert.That(lobby.SeatProblem(d, LobbyState.GovernedMunicipality, "ceo", 0, Friend), Is.Null, "a company's office can be played");
        }
    }
}
