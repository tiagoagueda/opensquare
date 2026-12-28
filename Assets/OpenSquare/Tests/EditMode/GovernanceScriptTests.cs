using System.IO;
using System.Linq;
using Lua;
using Lua.Standard;
using NUnit.Framework;
using OpenSquare.Core.Politics;
using OpenSquare.Scripting;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The shipped governance scripts (generic, Portugal, France, England) load and
    /// say what their laws say. Needs only the interpreter, so it runs in
    /// Unity and with <c>dotnet test DotNet/OpenSquare.Pure.sln</c>.
    /// </summary>
    public class GovernanceScriptTests
    {
        const int Me = 0, Friend = 1;

        static string PackagesFolder
        {
            get
            {
                // Tests run from the project root in Unity and from the test binary folder in .NET.
                string dir = Directory.GetCurrentDirectory();
                for (int i = 0; i < 8 && dir != null; i++, dir = Path.GetDirectoryName(dir))
                {
                    string candidate = Path.Combine(dir, "Assets", "StreamingAssets", "Packages");
                    if (Directory.Exists(candidate))
                    {
                        return candidate;
                    }
                }

                Assert.Fail("Assets/StreamingAssets/Packages not found");
                return null;
            }
        }

        static LuaTable Run(string package, string file)
        {
            string source = File.ReadAllText(Path.Combine(PackagesFolder, package, file));
            LuaState state = LuaState.Create();
            state.OpenBasicLibrary();
            state.OpenStringLibrary();
            state.OpenTableLibrary();
            state.OpenMathLibrary();
            LuaValue[] returned = state.DoStringAsync(source, file).AsTask().GetAwaiter().GetResult();
            Assert.That(returned.Length, Is.GreaterThan(0), $"{package}/{file} returns nothing");
            Assert.That(returned[0].TryRead(out LuaTable table), Is.True, $"{package}/{file} must return a table");
            return table;
        }

        static GovernanceDefinition Load(string package, string file) =>
            GovernanceReader.Read(LuaData.ToTable(Run(package, file), $"{package}: {file}"), package);

        [Test]
        public void TheGenericHierarchyLoads()
        {
            GovernanceDefinition d = Load("core.rules", "governance/generic.lua");
            Assert.That(d.Id, Is.EqualTo(GovernanceDefaults.GenericId));
            Assert.That(d.HeadOffice, Is.EqualTo("mayor"));
            Assert.That(d.StateOffice, Is.EqualTo("head_of_government"));
            Assert.That(d.OppositionOffice, Is.EqualTo("councillor"));
            Assert.That(d.Offices.Where(o => o.Organisation == null && o.Playable == Playability.Yes && o.Filling == OfficeFilling.Appointment).Select(o => o.Id),
                Is.EquivalentTo(new[] { "deputy_mayor", "treasurer", "planning", "public_works", "transport", "utilities", "services", "district_manager" }));
            Assert.That(d.Office("district_manager").Territorial, Is.True, "a sub_municipal office serves one district");
            Assert.That(d.Office("mayor").Territorial, Is.False);

            // Alone, the mayor has every tool of the town and none of the state's, the region's or a company's.
            var s = new GovernanceState(d);
            s.SyncElection(Me, true);
            foreach (string p in Permissions.Builtin.Where(p => !p.StartsWith("state.") && !p.StartsWith("region.") && !p.StartsWith("company.")))
            {
                Assert.That(s.Allows(Me, p), Is.True, p);
            }

            Assert.That(s.Allows(Me, Permissions.StateRoads), Is.False);
            Assert.That(s.Allows(Me, Permissions.RegionFunding), Is.False);
            Assert.That(s.Allows(Me, Permissions.CompanyTunnels), Is.False);

            // The regional president can be played (issue #1408): co-funding, the regional networks, the region's opinion.
            OfficeDefinition president = d.Office("regional_president");
            Assert.That(president.Playable, Is.EqualTo(Playability.Yes));
            Assert.That(president.Grants, Is.EquivalentTo(new[] { Permissions.StateOversight, Permissions.RegionFunding, Permissions.RegionNetworks, Permissions.RegionOpinion }));

            // The public transport manager has the transport tools and nothing else of the town's.
            var coop = new GovernanceState(d, VacancyPolicy.Ai);
            coop.SyncElection(Me, true);
            Assert.That(coop.Appoint(Me, "transport", Friend).IsDone, Is.True);
            Assert.That(coop.Allows(Friend, Permissions.TransportLines), Is.True);
            Assert.That(coop.Allows(Friend, Permissions.RoadsBuild), Is.False);
            Assert.That(coop.Allows(Friend, Permissions.FinanceTaxes), Is.False);
        }

        [Test]
        public void PortugalGivesPelourosToVereadores()
        {
            GovernanceDefinition d = Load("core.rules-portugal", "governance/portugal.lua");
            Assert.That(d.Id, Is.EqualTo("core.rules-portugal/portugal"));
            Assert.That(d.Country, Is.EqualTo("PT"));
            Assert.That(d.PathTo("freguesia").Select(l => l.Kind),
                Is.EqualTo(new[] { LevelKind.State, LevelKind.Region, LevelKind.Intermunicipal, LevelKind.Municipality, LevelKind.SubMunicipal }));
            Assert.That(d.HeadOffice, Is.EqualTo("presidente_camara"));
            Assert.That(d.OppositionOffice, Is.EqualTo("vereador"));
            Assert.That(d.Body("camara").Elections, Is.EqualTo("camara"));

            var s = new GovernanceState(d, VacancyPolicy.Ai);
            s.SyncElection(Me, true);

            // A vereador with the urbanismo pelouro.
            Assert.That(s.Appoint(Me, "vereador_pelouro", Friend, new[] { "planning.*", "buildings.*" }).IsDone, Is.True);
            Assert.That(s.Allows(Friend, Permissions.PlanningZone), Is.True);
            Assert.That(s.Allows(Friend, Permissions.FinanceTaxes), Is.False);

            // The presidente takes the pelouro back at any time, without a vote.
            Assert.That(s.Dismiss(Me, "vereador_pelouro", Friend).IsDone, Is.True);

            // The presidente sits ex officio on the CIM's council.
            Assert.That(s.Holds(Me, "membro_conselho_cim"), Is.True);
            Assert.That(d.Office("primeiro_ministro").Playable, Is.EqualTo(Playability.GodMode));
            Assert.That(d.Office("presidente_ccdr").Playable, Is.EqualTo(Playability.Yes), "the CCDR's presidente can be played (issue #1408)");
            Assert.That(d.Office("presidente_ccdr").Grants, Does.Contain(Permissions.RegionFunding));
        }

        [Test]
        public void FranceVotesOnAdjoints()
        {
            GovernanceDefinition d = Load("core.rules-france", "governance/france.lua");
            Assert.That(d.Id, Is.EqualTo("core.rules-france/france"));
            Assert.That(d.Country, Is.EqualTo("FR"));
            Assert.That(d.Levels.Select(l => l.Id), Is.EqualTo(new[] { "etat", "region", "departement", "epci", "commune", "commune_deleguee" }));
            Assert.That(d.HeadOffice, Is.EqualTo("maire"));

            var s = new GovernanceState(d, VacancyPolicy.Ai);
            s.SyncElection(Me, true);

            // The council elects adjoints; the maire alone names conseillers délégués.
            Assert.That(s.Appoint(Me, "adjoint", Friend, new[] { "transport.*" }).Outcome, Is.EqualTo(GovernanceOutcome.NeedsVote));
            Assert.That(s.Appoint(Me, "conseiller_delegue", Friend, new[] { "transport.*" }).IsDone, Is.True);
            Assert.That(s.Allows(Friend, Permissions.TransportLines), Is.True);

            // The préfet is the État's: nobody plays it outside god mode.
            Assert.That(s.Appoint(GovernanceActors.Rules, "prefet", Friend).Reason, Is.EqualTo("This office is run by the game"));
            Assert.That(d.Office("prefet").Grants, Is.EqualTo(new[] { Permissions.StateOversight }));

            // The président du conseil régional can be played (issue #1408).
            Assert.That(d.Office("president_region").Playable, Is.EqualTo(Playability.Yes));
            Assert.That(d.Office("president_region").Grants, Is.EquivalentTo(new[] { Permissions.RegionFunding, Permissions.RegionNetworks, Permissions.RegionOpinion }));
        }

        [Test]
        public void AnEnglishDistrictHasALeaderUnderACounty()
        {
            // Issue #1414: the two-tier case, as Folkestone & Hythe under Kent.
            GovernanceDefinition d = Load("core.rules-uk", "governance/district.lua");
            Assert.That(d.Id, Is.EqualTo("core.rules-uk/district"));
            Assert.That(d.Country, Is.EqualTo("GB"));
            Assert.That(d.Levels.Select(l => l.Kind),
                Is.EqualTo(new[] { LevelKind.State, LevelKind.Region, LevelKind.Municipality, LevelKind.SubMunicipal }));
            Assert.That(d.HeadOffice, Is.EqualTo("council_leader"));
            Assert.That(d.OppositionOffice, Is.EqualTo("councillor"));
            Assert.That(d.StateOffice, Is.EqualTo("prime_minister"));
            Assert.That(RegionGovernment.HeadOf(d)?.Id, Is.EqualTo("county_leader"), "the county council takes the region's place");

            // The leader chooses the cabinet, without a vote, and hands out portfolios.
            var s = new GovernanceState(d, VacancyPolicy.Ai);
            s.SyncElection(Me, true);
            Assert.That(s.Appoint(Me, "cabinet_member", Friend, new[] { "planning.*" }).IsDone, Is.True);
            Assert.That(s.Allows(Friend, Permissions.PlanningZone), Is.True);
            Assert.That(s.Allows(Friend, Permissions.FinanceTaxes), Is.False);
            Assert.That(s.Dismiss(Me, "cabinet_member", Friend).IsDone, Is.True);
        }

        [TestCase("unitary", "council_leader", "council")]
        [TestCase("mayor", "elected_mayor", null)]
        public void AnEnglishCouncilWithoutACountyHasALeaderOrAnElectedMayor(string id, string head, string electedBy)
        {
            GovernanceDefinition d = Load("core.rules-uk", $"governance/{id}.lua");
            Assert.That(d.Id, Is.EqualTo("core.rules-uk/" + id));
            Assert.That(d.HeadOffice, Is.EqualTo(head));
            Assert.That(d.Office(head).ElectedBy, Is.EqualTo(electedBy), "a leader by the council, a mayor by the residents");
            Assert.That(d.Levels.Any(l => l.Id == "county"), Is.False);
            Assert.That(RegionGovernment.HeadOf(d)?.Id, Is.EqualTo("combined_mayor"));
        }

        [Test]
        public void EveryElectedBodyOfAnEnglishHierarchyIsInItsRuleset()
        {
            foreach (string id in new[] { "district", "unitary", "mayor" })
            {
                LuaTable rules = Run("core.rules-uk", $"rulesets/{id}.lua");
                Assert.That(rules["governance"].Read<string>(), Is.EqualTo(id));
                LuaTable elections = rules["elections"].Read<LuaTable>();
                string body = elections["bodies"].Read<LuaTable>()[1].Read<LuaTable>()["id"].Read<string>();
                Assert.That(elections["mayor_from"].Read<string>(), Is.EqualTo(body), id);
                GovernanceDefinition d = Load("core.rules-uk", $"governance/{id}.lua");
                Assert.That(d.Bodies.Where(b => b.Elections != null).Select(b => b.Elections), Is.EqualTo(new[] { body }), id);
            }
        }

        [Test]
        public void ShippedRulesetsNameTheirHierarchy()
        {
            Assert.That(Run("core.rules", "rulesets/default.lua")["governance"].Read<string>(), Is.EqualTo("generic"));
            Assert.That(Run("core.rules-portugal", "rulesets/portugal.lua")["governance"].Read<string>(), Is.EqualTo("portugal"));

            LuaTable fr = Run("core.rules-france", "rulesets/france.lua");
            Assert.That(fr["governance"].Read<string>(), Is.EqualTo("france"));
            Assert.That(fr["elections"].Read<LuaTable>()["mayor_from"].Read<string>(), Is.EqualTo("conseil_municipal"));
            LuaTable approvals = fr["approvals"].Read<LuaTable>();
            Assert.That(approvals[GovernanceDecisions.Appointment].Read<LuaTable>()["by"].Read<string>(), Is.EqualTo("conseil_municipal"));
            Assert.That(approvals[GovernanceDecisions.Dismissal].Read<LuaTable>()["by"].Read<string>(), Is.EqualTo("conseil_municipal"));
        }

        [Test]
        public void ShippedHierarchiesHaveTheirCompanies()
        {
            // Issue #1410: the municipal transport company, a transit concessionaire and a utility concessionaire in each, their offices playable; and a telecom operator (issue #1412).
            foreach ((string package, string file) in new[]
                     {
                         ("core.rules", "governance/generic.lua"), ("core.rules-portugal", "governance/portugal.lua"), ("core.rules-france", "governance/france.lua"),
                         ("core.rules-uk", "governance/district.lua"), ("core.rules-uk", "governance/unitary.lua"), ("core.rules-uk", "governance/mayor.lua"),
                     })
            {
                GovernanceDefinition d = Load(package, file);
                Assert.That(d.Organisations.Count, Is.EqualTo(4), file);
                OrganisationDefinition telecom = d.OwnerOf(Owners.TelecomOperator("private"));
                Assert.That(telecom?.Kind, Is.EqualTo(OrganisationKind.Company), file);
                Assert.That(telecom.CapitalCents, Is.EqualTo(500_000_000), file);
                Assert.That(d.OfficesOf(telecom.Id).Count(o => o.Playable == Playability.Yes), Is.EqualTo(2), file);
                OrganisationDefinition transit = d.OwnerOf(Owners.TransitOperator("concession"));
                OrganisationDefinition utility = d.OwnerOf(Owners.UtilityConcession("water_distribution"));
                Assert.That(transit, Is.Not.Null, file);
                Assert.That(utility, Is.Not.Null, file);
                OrganisationDefinition municipal = d.OwnerOf(Owners.TransitOperator("municipal"));
                Assert.That(municipal?.Kind, Is.EqualTo(OrganisationKind.PublicCompany), file);
                Assert.That(d.OwnerOf(Owners.TransitOperator("national")), Is.Null, file + ": the national operator is the state's");
                Assert.That(d.OfficesOf(municipal.Id).Count(o => o.Playable == Playability.Yes), Is.EqualTo(2), file);
                Assert.That(d.OfficesOf(transit.Id).Count(o => o.Playable == Playability.Yes), Is.EqualTo(2), file);
                Assert.That(d.OfficesOf(utility.Id).All(o => o.Playable == Playability.Yes), Is.True, file);

                var s = new GovernanceState(d);
                s.SyncElection(Me, true);
                string ceo = d.OfficesOf(transit.Id).First().Id;
                s.TakeOffice(Friend, ceo);
                Assert.That(s.AllowsOn(Friend, Permissions.TransportLines, GovernedPlace.CityWide, Owners.TransitOperator("concession")), Is.True, file);
                Assert.That(s.AllowsOn(Friend, Permissions.TransportLines, GovernedPlace.CityWide, Owners.TransitOperator("municipal")), Is.False, file);
                Assert.That(s.AllowsOn(Friend, Permissions.PlanningZone, GovernedPlace.CityWide, Owners.TransitOperator("concession")), Is.False, file);
                Assert.That(s.AllowsOn(Me, Permissions.TransportLines, GovernedPlace.CityWide, Owners.TransitOperator("concession")), Is.False,
                    file + ": the company's lines are its own while someone plays it");

                // The town's own company: its head is appointed by the town, and while played its lines are its own.
                var town = new GovernanceState(d);
                town.SyncElection(Me, true);
                OfficeDefinition head = d.OfficesOf(municipal.Id).First();
                Assert.That(head.Filling, Is.EqualTo(OfficeFilling.Appointment), file);
                Assert.That(d.Office(head.AppointedBy).Organisation, Is.Null, file + ": appointed by a town office");
                Assert.That(town.AllowsOn(Me, Permissions.TransportLines, GovernedPlace.CityWide, Owners.TransitOperator("municipal")), Is.True, file);
                Assert.That(town.Appoint(Me, head.Id, Friend).IsDone, Is.True, file);
                Assert.That(town.AllowsOn(Friend, Permissions.TransportLines, GovernedPlace.CityWide, Owners.TransitOperator("municipal")), Is.True, file);
                Assert.That(town.AllowsOn(Me, Permissions.TransportLines, GovernedPlace.CityWide, Owners.TransitOperator("municipal")), Is.False, file);
            }
        }

        [Test]
        public void FunctionsAreNotData()
        {
            LuaState state = LuaState.Create();
            state.OpenBasicLibrary();
            LuaValue[] r = state.DoStringAsync("return { id = 'x', f = function() end }", "bad").AsTask().GetAwaiter().GetResult();
            Assert.Throws<GovernanceException>(() => LuaData.ToTable(r[0].Read<LuaTable>(), "bad"));

            r = state.DoStringAsync("return { 'a', b = 1 }", "mixed").AsTask().GetAwaiter().GetResult();
            Assert.Throws<GovernanceException>(() => LuaData.ToTable(r[0].Read<LuaTable>(), "mixed"));
        }
    }
}
