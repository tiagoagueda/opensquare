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
    /// Direct-current links on a real ECS world (issue #1756): converter stations, their cables and the way out of the map
    /// join into links that carry power, and a private company may own one, earns from it and keeps it over a save.
    /// DirectCurrentTests has the rules themselves.
    /// </summary>
    public class PowerLinkSystemTests
    {
        const string Co = "strait";
        const string Vsc = "power.converter_vsc";
        const string Dc = "power.dc_320_cable";
        const string Landing = "power.dc_320_landing";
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
                Map(("id", "strait_link"), ("name", "Strait Link"), ("capital", capital), ("owns", List("power_link:" + Co)),
                    ("offices", List(Map(("id", "ceo"), ("playable", true), ("permissions", List("utilities.build", "utilities.remove"))))))))), "test"), "test");

        [SetUp]
        public void SetUp()
        {
            m_World = new World("Power links test world");
            Entity clock = Em.CreateEntity(typeof(SimClock));
            Em.SetComponentData(clock, SimClock.Create(7, Start));
            m_System = m_World.CreateSystemManaged<UtilitySystem>();
            m_Transport = m_World.CreateSystemManaged<TransportSystem>();
            Clear();
            // The national grid is the state's, as in every shipped ruleset.
            UtilityRules.Current = UtilityRules.FromOwners((network, part) => network == "power" && part == "transmission" ? UtilityOwner.State : UtilityOwner.Municipal);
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
            UtilityRules.Current = null;
            PoliticsSession.EndGame();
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

        CompanyBook Book => CompanyAccounts.Current.Of("strait_link");

        static int April => CompanyBooks.MonthOf(Start);

        Entity Place(string type, float3 at)
        {
            PlaceUtilityFacilityCommand place = Apply(new PlaceUtilityFacilityCommand(type, at, 0f, editor: true));
            Assert.That(place.Placed, Is.Not.EqualTo(Entity.Null), place.Reason);
            return place.Placed;
        }

        /// <summary>Where a facility takes lines: its higher side, or its lower one (a converter's direct-current side).</summary>
        float3 Side(Entity facility, bool low = false)
        {
            UtilityFacility f = Em.GetComponentData<UtilityFacility>(facility);
            return Em.GetComponentData<UtilityPoint>(low ? f.PointB : f.PointA).Position;
        }

        Entity Line(string type, float3 a, float3 b)
        {
            BuildUtilityLineCommand line = Apply(new BuildUtilityLineCommand(type, a, b, editor: true));
            Assert.That(line.Built, Is.Not.EqualTo(Entity.Null), line.Reason);
            return line.Built;
        }

        /// <summary>Homes on a street fed through substations by a converter station; its cable is not laid yet.</summary>
        Entity TownOnAConverter(out Entity converter)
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

            Entity transformer = Place("power.transformer", new float3(-110, 0, -110));
            Entity town = Place("power.substation", new float3(-600, 0, -300)), grid = Place("power.substation_400", new float3(-1200, 0, -300));
            converter = Place(Vsc, new float3(-2000, 0, -300));
            Line("power.mv_overhead", Side(town, low: true), Side(transformer));
            Line("power.hv_overhead", Side(grid, low: true), Side(town));
            Line("power.vhv_400_overhead", Side(converter), Side(grid));
            return Place("demand.homes", new float3(-50, 0, -50));
        }

        [Test]
        public void ALinkFromOutsideTheMapCarriesATownThatHasNothingElse()
        {
            Entity homes = TownOnAConverter(out Entity converter);
            Entity landing = Place(Landing, new float3(-6000, 0, -300));
            m_System.SolveNow();
            Assert.That(Em.GetComponentData<UtilityService>(homes).Power, Is.Not.EqualTo(PowerService.On), "no cable yet");
            Assert.That(UtilityStatus.Converters[converter].state, Is.EqualTo(ConverterState.NoFarStation));

            Entity cable = Line(Dc, Side(converter, low: true), Side(landing));
            m_System.SolveNow();
            Assert.That(Em.GetComponentData<UtilityService>(homes).Power, Is.EqualTo(PowerService.On));
            Assert.That(UtilityStatus.DirectLinks.Count, Is.EqualTo(1));
            DirectLinkStatus link = UtilityStatus.DirectLinks[0];
            Assert.That(link.Capacity, Is.EqualTo(1_000_000_000));
            Assert.That(link.CableM, Is.EqualTo((long)math.distance(Side(converter, low: true), Side(landing))).Within(2));
            Assert.That(link.ArrivesAt(converter), Is.True);
            Assert.That(link.Flow.Loss, Is.GreaterThan(0));
            Assert.That(link.Cables, Is.EqualTo(new[] { cable }));
            FacilityStatus bought = UtilityStatus.Facilities[landing];
            Assert.That(bought.Output, Is.EqualTo(link.Flow.Sent));
            Assert.That(bought.LinkLoss, Is.EqualTo(link.Flow.Loss), "the city buys what arrives");
            Assert.That(UtilityStatus.Lines[cable].Live, Is.True);
            Assert.That(UtilityStatus.Facilities[converter].Output, Is.EqualTo(math.abs(link.Flow.Delivered)));

            // The cable taken out, the town is dark again.
            Assert.That(UtilityEditor.RemoveLine(Em, cable), Is.True);
            m_System.SolveNow();
            Assert.That(UtilityStatus.DirectLinks, Is.Empty);
            Assert.That(Em.GetComponentData<UtilityService>(homes).Power, Is.Not.EqualTo(PowerService.On));
        }

        [Test]
        public void ADirectCurrentCableJoinsOnlyAConverterForItsVoltage()
        {
            Entity older = Place("power.converter_lcc", new float3(0, 0, 0));
            BuildUtilityLineCommand wrong = Apply(new BuildUtilityLineCommand(Dc, Side(older, low: true), new float3(1500, 0, 0), editor: true));
            Assert.That(wrong.Built, Is.EqualTo(Entity.Null));
            Assert.That(wrong.Reason, Is.EqualTo("A direct-current cable joins only a converter station for its own voltage."));
            BuildUtilityLineCommand alternating = Apply(new BuildUtilityLineCommand("power.vhv_400_overhead", Side(older, low: true), new float3(1500, 0, 0), editor: true));
            Assert.That(alternating.Built, Is.EqualTo(Entity.Null));
            Line("power.dc_270_cable", Side(older, low: true), new float3(1500, 0, 0));
        }

        [Test]
        public void AStationTakesItsLineAtTheBackAndItsCableInFront()
        {
            foreach (float yaw in new[] { 0f, math.PI / 2f, 2f })
            {
                var at = new float3(yaw * 1000f, 0f, 0f);
                PlaceUtilityFacilityCommand place = Apply(new PlaceUtilityFacilityCommand(Vsc, at, yaw, editor: true));
                Assert.That(place.Placed, Is.Not.EqualTo(Entity.Null), place.Reason);
                float3 front = math.rotate(quaternion.RotateY(yaw), new float3(0f, 0f, 1f));
                Assert.That(math.dot(Side(place.Placed) - at, front), Is.EqualTo(-52f).Within(0.1f));
                Assert.That(math.dot(Side(place.Placed, low: true) - at, front), Is.EqualTo(49.4f).Within(0.1f));
                Assert.That(math.length(math.cross(Side(place.Placed, low: true) - at, front)), Is.LessThan(0.1f), "on its middle line");
            }
        }

        void SetYear(int year)
        {
            using EntityQuery q = Em.CreateEntityQuery(typeof(SimClock));
            Em.SetComponentData(q.GetSingletonEntity(), SimClock.Create(7, GameCalendar.ToMilliseconds(year, 4, 14, 12)));
        }

        [Test]
        public void TheYearBindsTheStateToo()
        {
            const string early = "Not in service this year";
            SetYear(1990);
            LineType dc = UtilityCatalog.Line(Dc);
            FacilityType vsc = UtilityCatalog.Facility(Vsc), lcc = UtilityCatalog.Facility("power.converter_lcc");
            var at = new float3(0, 0, 0);
            var to = new float3(1000, 0, 0);
            PlaceUtilityFacilityCommand place = Apply(new PlaceUtilityFacilityCommand(Vsc, at, 0f, editor: false) { AsState = true });
            Assert.That(place.Placed, Is.EqualTo(Entity.Null));
            Assert.That(place.Reason, Does.StartWith(early));
            BuildUtilityLineCommand line = Apply(new BuildUtilityLineCommand(Dc, at, to, editor: false) { AsState = true });
            Assert.That(line.Built, Is.EqualTo(Entity.Null));
            Assert.That(line.Reason, Does.StartWith(early));
            foreach (bool asState in new[] { false, true })
            {
                Assert.That(UtilityEditor.PreviewFacility(Em, vsc, at, editor: false, asState: asState), Does.StartWith(early));
                Assert.That(UtilityEditor.PreviewLine(Em, dc, at, to, editor: false, asState: asState), Does.StartWith(early));
                Assert.That(UtilityEditor.TypeRefusal(Em, vsc, editor: false, asState: asState), Does.StartWith(early));
                Assert.That(UtilityEditor.TypeRefusal(Em, dc, editor: false, asState: asState), Does.StartWith(early));
            }

            Assert.That(UtilityEditor.ModuleTypeRefusal(Em, dc, editor: false, asState: true), Does.StartWith(early));
            Assert.That(UtilityEditor.ModuleTypeRefusal(Em, dc, editor: false, asState: true, laying: false), Is.Null, "the year keeps nothing in the ground");
            Assert.That(UtilityEditor.CheckRoadModule(Em, at, UtilityKind.Power, dc.Rating, true, editor: false, asState: true), Does.StartWith(early));
            Assert.That(UtilityEditor.TypeRefusal(Em, lcc, editor: false, asState: true), Is.Null, "the older kind is in service since 1986");
            Assert.That(UtilityEditor.TypeRefusal(Em, vsc, editor: true, asState: false), Is.Null, "the scenario editor");
            SetYear(2015);
            Assert.That(UtilityEditor.TypeRefusal(Em, vsc, editor: false, asState: true), Is.Null);
            Assert.That(Apply(new PlaceUtilityFacilityCommand(Vsc, at, 0f, editor: false) { AsState = true }).Placed, Is.Not.EqualTo(Entity.Null));
        }

        [Test]
        public void TheTownAsksTheStateForNothingBeforeItsYear()
        {
            SetYear(1990);
            PoliticsSession.Start(new SimpleRules(), 42, GameCalendar.ToMilliseconds(1990, 4, 14, 12));
            Apply(new LobbyForGridFacilityCommand(Vsc, float3.zero));
            Apply(new LobbyForGridCommand(Dc, float3.zero, new float3(1000, 0, 0)));
            Apply(new LobbyForRoadLineCommand(float3.zero, UtilityKind.Power, UtilityCatalog.Line(Dc).Rating, true, 100));
            Assert.That(PoliticsSession.Current.Lobbies, Is.Empty);
            Apply(new LobbyForGridFacilityCommand("power.converter_lcc", float3.zero));
            Assert.That(PoliticsSession.Current.Lobbies.Count, Is.EqualTo(1), "in service since 1986");
        }

        /// <summary>The company's two stations and the cable between them.</summary>
        (Entity a, Entity b, Entity cable) CompanyLink()
        {
            PlacePowerLinkStationCommand a = Apply(new PlacePowerLinkStationCommand(Co, Vsc, float3.zero)), b = Apply(new PlacePowerLinkStationCommand(Co, Vsc, new float3(5000, 0, 0)));
            Assert.That(a.Reason ?? b.Reason, Is.Null);
            BuildPowerLinkCableCommand lay = Apply(new BuildPowerLinkCableCommand(Co, Dc, Side(a.Placed, low: true), Side(b.Placed, low: true)));
            Assert.That(lay.Reason, Is.Null);
            return (a.Placed, b.Placed, lay.Built);
        }

        [Test]
        public void ACompanyBuildsItsLinkWithItsOwnCashAndNothingElse()
        {
            Govern(250_000_000);
            FacilityType type = UtilityCatalog.Facility(Vsc);
            PlacePowerLinkStationCommand first = Apply(new PlacePowerLinkStationCommand(Co, Vsc, float3.zero));
            Assert.That(first.Reason, Is.Null, "the state's grid does not bind a private company");
            Assert.That(PowerLinkCompanies.OwnerOf(Em, first.Placed), Is.EqualTo(Co));
            Assert.That(Book.CashCents, Is.EqualTo(25_000_000_000 - type.CostCents));
            Assert.That(Apply(new PlacePowerLinkStationCommand(Co, Vsc, new float3(5000, 0, 0))).Reason, Is.EqualTo("The company cannot afford it."));
            Assert.That(Apply(new PlacePowerLinkStationCommand(Co, "power.substation_400", new float3(5000, 0, 0))).Reason, Is.Not.Null);
            Assert.That(Apply(new BuildPowerLinkCableCommand(Co, "power.vhv_400_overhead", float3.zero, new float3(900, 0, 0))).Reason, Is.Not.Null);
            Assert.That(Apply(new PlacePowerLinkStationCommand("nobody", Vsc, new float3(5000, 0, 0))).Reason, Is.EqualTo("There is no such link company here."));

            // The way out of the map is the far operator's.
            PlacePowerLinkStationCommand landing = Apply(new PlacePowerLinkStationCommand(Co, Landing, new float3(5000, 0, 0)));
            Assert.That(landing.Reason, Is.Null);
            Assert.That(PowerLinkCompanies.OwnerOf(Em, landing.Placed), Is.Null);
        }

        [Test]
        public void ItsLinkEarnsTheDifferenceInPriceAndPaysItsUpkeep()
        {
            Govern(1_000_000_000);
            (Entity a, Entity b, Entity _) = CompanyLink();
            using EntityQuery lines = Em.CreateEntityQuery(typeof(UtilityLine)), facilities = Em.CreateEntityQuery(typeof(UtilityFacility));
            Assert.That(UtilityCostSystem.Compute(Em, lines, facilities).UpkeepCents, Is.Zero, "nothing of it is the town's");

            m_System.SolveNow();
            Assert.That(UtilityStatus.DirectLinks.Count, Is.EqualTo(1));
            // What the link earns is DirectCurrentTests' to check: here only whose it is.
            DirectLinkStatus link = UtilityStatus.DirectLinks[0];
            link.RentCentsPerHour = 10_000;
            UtilityStatus.DirectLinks[0] = link;
            PowerLinkMonth month = PowerLinkCompanies.Month(Em, Co);
            Assert.That(month.Stations, Is.EqualTo(2));
            Assert.That(month.RentCents, Is.EqualTo(7_300_000), "both halves");
            Assert.That(month.UpkeepCents, Is.GreaterThan(0));
            m_Transport.KeepCompanies(GameCalendar.DayNumber(Start), GameCalendar.ToMilliseconds(2027, 5, 1, 1), new List<FleetEvent>());
            Assert.That(Book.Of(April)[CompanyMoney.Billing], Is.EqualTo(7_300_000));
            Assert.That(Book.Of(April)[CompanyMoney.Upkeep], Is.EqualTo(month.UpkeepCents));

            PowerLinkCompanies.Give(Em, b, null);
            Assert.That(PowerLinkCompanies.Month(Em, Co).RentCents, Is.EqualTo(3_650_000), "the other half is the other station's owner's");
            Assert.That(PowerLinkCompanies.TownRentMonth(Em), Is.Zero, "the state's");
            UtilityRules.Current = UtilityRules.FromOwners((_, _) => UtilityOwner.Municipal);
            Assert.That(PowerLinkCompanies.TownRentMonth(Em), Is.EqualTo(3_650_000), "where the national grid is the town's");
            Assert.That(PowerLinkCompanies.OwnerOf(Em, a), Is.EqualTo(Co));
        }

        [Test]
        public void OnlyTheCompanyTakesItsLinkOut()
        {
            GovernanceState s = Govern(1_000_000_000, played: false);
            (Entity a, Entity _, Entity cable) = CompanyLink();
            var remove = new RemoveUtilityCommand(float3.zero);
            Assert.That(remove.OwnersIn(Em), Is.EqualTo(new[] { "power_link:" + Co }));
            Assert.That(Apply(new RemoveUtilityCommand(float3.zero)).Reason, Is.Not.Null, "while nobody plays it, it is as safe from the town as the state's grid");
            Assert.That(Em.Exists(a), Is.True);

            s.TakeOffice(1, "ceo");
            Assert.That(s.AllowsOn(1, Permissions.UtilitiesRemove, GovernedPlace.CityWide, remove.OwnersIn(Em), out _), Is.True);
            Assert.That(s.AllowsOn(0, Permissions.UtilitiesRemove, GovernedPlace.CityWide, remove.OwnersIn(Em), out _), Is.False);
            Assert.That(PowerLinkCompanies.OperatorPlayedBy(1, Permissions.UtilitiesBuild), Is.EqualTo(Co));
            Assert.That(Apply(new RemoveUtilityCommand(float3.zero)).Reason, Is.Null);
            Assert.That(Em.Exists(a), Is.False);
            Assert.That(Em.Exists(cable), Is.False, "its own cable goes with its station");
        }

        [Test]
        public void AnUndoneCableGivesTheCompanyItsMoneyBack()
        {
            Govern(100_000_000);
            BuildPowerLinkCableCommand lay = Apply(new BuildPowerLinkCableCommand(Co, Dc, float3.zero, new float3(2000, 0, 0)));
            UndoEntry<UndoBuildCommand> entry = UndoKinds.EntryFor(lay, Start, 0, 0);
            Assert.That(entry.Kind, Is.EqualTo(UndoKind.PowerLinkCable));
            Assert.That(entry.Inverse.OwnersIn(Em), Is.EqualTo(new[] { "power_link:" + Co }));
            Apply(entry.Inverse);
            Assert.That(entry.Inverse.Undone, Is.EqualTo(1), entry.Inverse.Reason);
            Assert.That(Em.Exists(lay.Built), Is.False);
            Assert.That(Book.CashCents, Is.EqualTo(10_000_000_000));
        }

        [Test]
        public void AStationIsNotUndoneWhileItsCableStands()
        {
            Govern(1_000_000_000);
            PlacePowerLinkStationCommand station = Apply(new PlacePowerLinkStationCommand(Co, Vsc, float3.zero));
            BuildPowerLinkCableCommand lay = Apply(new BuildPowerLinkCableCommand(Co, Dc, Side(station.Placed, low: true), new float3(2000, 0, 0)));
            Assert.That(lay.Reason, Is.Null);
            long cash = Book.CashCents;
            UndoBuildCommand undo = Apply(UndoKinds.EntryFor(station, Start, 0, 0).Inverse);
            Assert.That(undo.Undone, Is.Zero);
            Assert.That(undo.Reason, Is.EqualTo("Lines join it now: undo or remove them first."));
            Assert.That(Em.Exists(station.Placed) && Em.Exists(lay.Built), Is.True);
            Assert.That(Book.CashCents, Is.EqualTo(cash));

            Assert.That(Apply(UndoKinds.EntryFor(lay, Start, 0, 0).Inverse).Undone, Is.EqualTo(1));
            Assert.That(Apply(UndoKinds.EntryFor(station, Start, 0, 0).Inverse).Undone, Is.EqualTo(1));
            Assert.That(Book.CashCents, Is.EqualTo(100_000_000_000), "every cent is back");
        }

        [Test]
        public void ACompanyTakingOutItsStationLeavesTheTownsLine()
        {
            // Where the national grid is the town's own, no rule of another level's lines holds it.
            UtilityRules.Current = UtilityRules.FromOwners((_, _) => UtilityOwner.Municipal);
            Govern(1_000_000_000);
            (Entity a, Entity b, Entity cable) = CompanyLink();
            Entity towns = Line("power.vhv_400_overhead", Side(a), new float3(0, 0, -1000));
            var goes = new List<Entity>();
            UtilityEditor.WouldRemove(Em, float3.zero, 8f, takeStateLines: false, takeCompanyLines: false, goes);
            Assert.That(goes, Is.EquivalentTo(new[] { a, cable }), "what is worked out before is what goes");
            Assert.That(Apply(new RemoveUtilityCommand(float3.zero)).Reason, Is.Null);
            Assert.That(Em.Exists(a), Is.False);
            Assert.That(Em.Exists(cable), Is.False, "its own cable goes with it");
            Assert.That(Em.Exists(towns), Is.True, "the town's line stays, its end a joint");
            Assert.That(Em.Exists(b), Is.True);
        }

        [Test]
        public void OneOfTwoLinksThatShareAJointIsGivenAlone()
        {
            Govern(100_000_000);
            var west = new float3(2000, 0, 0);
            var east = new float3(6000, 0, 0);
            var between = new float3(4000, 0, 800);
            Entity w1 = Place(Vsc, new float3(0, 0, -300)), w2 = Place(Vsc, new float3(0, 0, 300)), e1 = Place(Vsc, new float3(8000, 0, -300)), e2 = Place(Vsc, new float3(8000, 0, 300));
            Line(Dc, west, east);
            Line(Dc, west, between);
            Line(Dc, between, east);
            Line(Dc, Side(w1, low: true), west);
            Line(Dc, Side(w2, low: true), west);
            Line(Dc, Side(e1, low: true), east);
            Line(Dc, Side(e2, low: true), east);
            Entity w3 = Place(Vsc, new float3(0, 0, 900));
            Line(Dc, Side(w3, low: true), west);
            m_System.SolveNow();
            Assert.That(UtilityStatus.DirectLinks.Count, Is.EqualTo(2));

            int of = UtilityStatus.Converters[w1].link >= 0 ? UtilityStatus.Converters[w1].link : UtilityStatus.Converters[w2].link;
            DirectLinkStatus given = UtilityStatus.DirectLinks[of], other = UtilityStatus.DirectLinks[1 - of];
            Assert.That(given.Cables.Length, Is.GreaterThanOrEqualTo(3));
            SetPowerLinkOwnerCommand give = Apply(new SetPowerLinkOwnerCommand(Em.GetComponentData<UtilityFacility>(given.StationA).Position, Co));
            Assert.That(give.Reason, Is.Null);
            Assert.That(give.Given, Is.EqualTo(2 + given.Cables.Length));
            foreach (Entity e in given.Cables) Assert.That(PowerLinkCompanies.OwnerOf(Em, e), Is.EqualTo(Co));
            Assert.That(PowerLinkCompanies.OwnerOf(Em, given.StationB), Is.EqualTo(Co));
            foreach (Entity e in other.Cables) Assert.That(PowerLinkCompanies.OwnerOf(Em, e), Is.Null, "the other link's cable");
            Assert.That(PowerLinkCompanies.OwnerOf(Em, other.StationA), Is.Null);
            Assert.That(PowerLinkCompanies.OwnerOf(Em, other.StationB), Is.Null);

            // The station left over has its own cable to the joint, and nothing of either link.
            Entity left = System.Array.Find(new[] { w1, w2, w3 }, s => UtilityStatus.Converters[s].link < 0);
            Assert.That(PowerLinkCompanies.LinkOf(Em, left).Count, Is.EqualTo(2));
        }

        [Test]
        public void ALinkIsGivenWholeToACompanyAndBack()
        {
            Govern(100_000_000);
            Entity a = Place(Vsc, float3.zero), b = Place(Vsc, new float3(5000, 0, 0));
            Entity cable = Line(Dc, Side(a, low: true), Side(b, low: true));
            m_System.SolveNow();
            Assert.That(CommandPermissions.For(new SetPowerLinkOwnerCommand(float3.zero, Co)), Is.EqualTo(Permissions.StateGrid));
            Assert.That(Apply(new SetPowerLinkOwnerCommand(new float3(2500, 0, 900), Co)).Reason, Is.EqualTo("There is no converter station there."));
            Assert.That(Apply(new SetPowerLinkOwnerCommand(float3.zero, "nobody")).Reason, Is.EqualTo("There is no such link company here."));
            SetPowerLinkOwnerCommand give = Apply(new SetPowerLinkOwnerCommand(float3.zero, Co));
            Assert.That(give.Reason, Is.Null);
            Assert.That(give.Given, Is.EqualTo(3));
            foreach (Entity e in new[] { a, b, cable }) Assert.That(PowerLinkCompanies.OwnerOf(Em, e), Is.EqualTo(Co));
            Assert.That(Apply(new SetPowerLinkOwnerCommand(float3.zero, "")).Given, Is.EqualTo(3));
            foreach (Entity e in new[] { a, b, cable }) Assert.That(PowerLinkCompanies.OwnerOf(Em, e), Is.Null);
        }

        [Test]
        public void InsolventItsLinkPassesToTheGridsOwnerAndGoesOn()
        {
            Govern(1_000_000_000);
            (Entity a, Entity _, Entity cable) = CompanyLink();
            CompanyAccounts.Current.Book("strait_link", 0, April, CompanyMoney.Rent, 1_000_000_000_000); // far past its debt limit
            m_Transport.KeepCompanies(GameCalendar.DayNumber(Start), GameCalendar.ToMilliseconds(2027, 5, 1, 1), new List<FleetEvent>());
            Assert.That(Book.Insolvencies, Is.EqualTo(1));
            Assert.That(Em.Exists(a) && Em.Exists(cable), Is.True);
            Assert.That(PowerLinkCompanies.OwnerOf(Em, a), Is.Null);
            Assert.That(PowerLinkCompanies.OwnerOf(Em, cable), Is.Null);

            // Out of business for some years (#1786), it builds nothing and is given nothing.
            const string isOut = "The company went insolvent and is out of business for some years.";
            Assert.That(Apply(new PlacePowerLinkStationCommand(Co, Vsc, new float3(0, 0, 3000))).Reason, Is.EqualTo(isOut));
            Assert.That(Apply(new BuildPowerLinkCableCommand(Co, Dc, new float3(0, 0, 3000), new float3(2000, 0, 3000))).Reason, Is.EqualTo(isOut));
            Assert.That(Apply(new SetPowerLinkOwnerCommand(float3.zero, Co)).Reason, Is.EqualTo(isOut));
            Assert.That(PowerLinkCompanies.OwnerOf(Em, a), Is.Null);
        }

        [Test]
        public void OwnersSurviveASaveAndAnOlderSaveHasNone()
        {
            Govern(1_000_000_000);
            CompanyLink();
            Place(Vsc, new float3(0, 0, 3000)); // not the company's
            var sections = new List<SaveSection> { new UtilitySaveSection(), new PowerLinksSaveSection() };
            var warnings = new List<string>();
            List<SaveChunk> saved = WorldSaver.Capture(Em, sections, warnings);
            List<SaveChunk> older = WorldSaver.Capture(Em, new List<SaveSection> { new UtilitySaveSection() }, warnings);
            using var loaded = new World("Loaded power links world");
            WorldSaver.Restore(loaded.EntityManager, saved, sections, warnings);
            Assert.That(warnings, Is.Empty);
            using (EntityQuery owned = loaded.EntityManager.CreateEntityQuery(typeof(PowerLinkOwned)))
            {
                Assert.That(owned.CalculateEntityCount(), Is.EqualTo(3));
            }

            using var old = new World("Older power links world");
            WorldSaver.Restore(old.EntityManager, older, sections, warnings);
            using (EntityQuery owned = old.EntityManager.CreateEntityQuery(typeof(PowerLinkOwned)))
            {
                Assert.That(owned.CalculateEntityCount(), Is.Zero);
            }

            using (EntityQuery stations = old.EntityManager.CreateEntityQuery(typeof(UtilityFacility)))
            {
                Assert.That(stations.CalculateEntityCount(), Is.EqualTo(3));
            }
        }
    }
}
