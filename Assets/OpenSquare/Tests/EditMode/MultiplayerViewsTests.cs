using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Multiplayer;
using OpenSquare.Core.Net;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Territory;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The multiplayer views of issue #451: the lobby's roles with territorial
    /// offices by district (<see cref="LobbyRoles"/>) and the players panel in
    /// the city (<see cref="PlayersRoster"/>). Plain C#; runs in Unity and
    /// with <c>dotnet test DotNet/OpenSquare.Pure.sln</c>.
    /// </summary>
    public class MultiplayerViewsTests
    {
        const byte Home = LobbyState.GovernedMunicipality;
        const byte North = 2;

        static LobbyState Lobby(int players)
        {
            LobbyState s = LobbyState.Create(LobbySessionKind.Mesh, "Ana", new[] { (Home, "Town"), (North, "Hills") });
            for (int n = 1; n < players; n++) Assert.That(s.Sequence(LobbyChange.Join(0, n, "P" + n)), Is.Null);
            return s;
        }

        /// <summary>A mayor, two appointed roles, one territorial (as in <c>LobbyStateTests</c>).</summary>
        static GovernanceDefinition Town()
        {
            IReadOnlyDictionary<string, object> Map(params (string key, object value)[] e) => e.ToDictionary(x => x.key, x => x.value);
            IReadOnlyList<object> List(params object[] items) => items;
            return GovernanceReader.Read(new DataTable(Map(
                ("id", "town"),
                ("levels", List(Map(("id", "town"), ("kind", "municipality")), Map(("id", "parish"), ("kind", "sub_municipal"), ("parent", "town")))),
                ("bodies", List(Map(("id", "council"), ("level", "town")))),
                ("offices", List(
                    Map(("id", "mayor"), ("level", "town"), ("head", true), ("playable", true), ("body", "council"), ("elected_by", "council"), ("permissions", List("*"))),
                    Map(("id", "treasurer"), ("level", "town"), ("appointed_by", "mayor"), ("playable", true), ("permissions", List("finance.*"))),
                    Map(("id", "clerk"), ("level", "town"), ("appointed_by", "mayor"), ("playable", false), ("permissions", List("finance.fees"))),
                    Map(("id", "parish_head"), ("level", "parish"), ("appointed_by", "mayor"), ("playable", true), ("permissions", List("roads.build"))),
                    Map(("id", "councillor"), ("level", "town"), ("body", "council"), ("elected_by", "council"), ("playable", true), ("max_holders", 9.0),
                        ("permissions", List("politics.vote"))))),
                ("opposition_office", "councillor")), "test"), "test");
        }

        // ---- the lobby's roles -------------------------------------------------------

        [Test]
        public void WithoutAMapATerritorialOfficeIsOfferedInTheFirstDistrict()
        {
            List<LobbyRole> roles = LobbyRoles.List(Lobby(2), Town());
            Assert.That(roles[0].IsWatching, Is.True);
            Assert.That(roles[1].IsHead && roles[1].Municipality == Home, Is.True);
            Assert.That(roles.Any(r => r.Office == "treasurer" && r.Municipality == Home), Is.True);
            Assert.That(roles.Any(r => r.Office == "clerk"), Is.False, "not playable");
            List<LobbyRole> parish = roles.Where(r => r.Office == "parish_head").ToList();
            Assert.That(parish.Select(r => r.Territory), Is.EqualTo(new byte[] { 1 }));
            Assert.That(parish[0].DistrictName, Is.Null);
            Assert.That(roles.Any(r => r.Municipality == North && r.IsHead), Is.True, "a listed neighbour's head");
            Assert.That(roles.Any(r => r.Municipality == North && r.Office == "parish_head"), Is.False, "districts are the governed municipality's");
        }

        [Test]
        public void TheMapsDistrictsAreOfferedByNameThenTheNextToBeDrawn()
        {
            List<LobbyRole> parish = LobbyRoles.List(Lobby(2), Town(), new[] { ((byte)1, "Old Town"), ((byte)3, "Docks") })
                .Where(r => r.Office == "parish_head").ToList();
            Assert.That(parish.Select(r => r.Territory), Is.EqualTo(new byte[] { 1, 2, 3 }));
            Assert.That(parish.Select(r => r.DistrictName), Is.EqualTo(new[] { "Old Town", null, "Docks" }));
        }

        [Test]
        public void ASeatInADistrictStaysListedAndMatchesItsRole()
        {
            LobbyState s = Lobby(3);
            GovernanceDefinition town = Town();
            LobbyRole first = LobbyRoles.List(s, town).Single(r => r.Office == "parish_head");
            Assert.That(s.Sequence(LobbyChange.Seat(0, 1, first.Municipality, first.Office, first.Territory)), Is.Null);
            Assert.That(s.Sequence(LobbyChange.Seat(0, 2, Home, "parish_head", 5)), Is.Null);
            List<LobbyRole> roles = LobbyRoles.List(s, town);
            List<LobbyRole> parish = roles.Where(r => r.Office == "parish_head").ToList();
            Assert.That(parish.Select(r => r.Territory), Is.EqualTo(new byte[] { 1, 2, 5 }), "the seated ones, then the next free number");
            Assert.That(roles.Count(r => r.Matches(s.SeatOf(1))), Is.EqualTo(1));
            Assert.That(roles.Single(r => r.Matches(s.SeatOf(2))).Territory, Is.EqualTo(5));
            Assert.That(s.StartProblems(town).Any(p => p.Contains("district")), Is.False);
        }

        // ---- the players panel -----------------------------------------------------------

        [Test]
        public void ThePanelSaysWhoHoldsWhatWhoIsCoveredAndWhoIsWaitedFor()
        {
            var state = new GovernanceState(Town(), VacancyPolicy.Ai);
            state.TakeOffice(0, "mayor");
            state.TakeOffice(1, "treasurer");
            state.TakeOffice(2, "parish_head", 3);
            Assert.That(state.Drop(2), Is.True);
            var peers = new[]
            {
                new NetPeerInfo(0, "Ana", true, true, 0),
                new NetPeerInfo(1, "Rui", true, true, 40),
                new NetPeerInfo(3, "Eva", false, true, 15),
                new NetPeerInfo(LobbyState.DedicatedServer, "server", true, true, 5),
            };

            List<RosterRow> rows = PlayersRoster.Build(peers, new[] { 1, 0 }, 0, 0, new[] { (Home, state) });
            Assert.That(rows.Select(r => r.Number), Is.EqualTo(new[] { 0, 1, 2, 3 }), "by number; the server is no player");

            RosterRow ana = rows[0];
            Assert.That(ana.You && ana.Coordinator, Is.True);
            Assert.That(ana.Presence, Is.EqualTo(PlayerPresence.Playing), "this machine is never waited for");
            Assert.That(ana.Offices.Single().Office.Id, Is.EqualTo("mayor"));

            Assert.That(rows[1].Presence, Is.EqualTo(PlayerPresence.WaitedFor));
            Assert.That(rows[1].RoundTripMs, Is.EqualTo(40));

            RosterRow gone = rows[2];
            Assert.That(gone.Presence, Is.EqualTo(PlayerPresence.Away), "holds an office, not in the roster");
            Assert.That(gone.CoveredByAi, Is.True);
            Assert.That(gone.Offices.Single().Territory, Is.EqualTo(3));
            Assert.That(gone.Name, Is.Null, "the panel names them Player 3");

            Assert.That(rows[3].Presence, Is.EqualTo(PlayerPresence.Joining));
            Assert.That(rows[3].Watching, Is.True);
        }

        [Test]
        public void TheLobbysNamesWinAndNeighboursCount()
        {
            LobbyState lobby = Lobby(2);
            Assert.That(lobby.Sequence(LobbyChange.Rename(1, 1, "Rui")), Is.Null);
            var home = new GovernanceState(Town(), VacancyPolicy.Ai);
            home.TakeOffice(0, "mayor");
            var north = new GovernanceState(Town(), VacancyPolicy.Ai);
            north.TakeOffice(1, "mayor");
            var peers = new[] { new NetPeerInfo(0, "Ana", true, true, 0), new NetPeerInfo(1, "P1", true, true, 0) };

            List<RosterRow> rows = PlayersRoster.Build(peers, new int[0], 1, 0, new[] { (Home, home), (North, north) }, lobby);
            Assert.That(rows[1].Name, Is.EqualTo("Rui"));
            Assert.That(rows[1].You, Is.True);
            Assert.That(rows[0].Presence, Is.EqualTo(PlayerPresence.Playing));
            Assert.That(rows[1].Offices.Single().Municipality, Is.EqualTo(North));

            string before = PlayersRoster.Signature(rows);
            north.Drop(1);
            string after = PlayersRoster.Signature(PlayersRoster.Build(peers, new int[0], 1, 0, new[] { (Home, home), (North, north) }, lobby));
            Assert.That(after, Is.Not.EqualTo(before), "AI cover changes what the panel shows");
        }
    }
}
