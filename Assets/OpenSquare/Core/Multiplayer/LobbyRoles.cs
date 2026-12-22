using System.Collections.Generic;
using System.Linq;
using OpenSquare.Core.Politics;

namespace OpenSquare.Core.Multiplayer
{
    /// <summary>One thing the lobby can give a player (issue #451).</summary>
    public readonly struct LobbyRole
    {
        /// <summary>The municipality (<see cref="LobbyState.GovernedMunicipality"/> or a listed neighbour).</summary>
        public readonly byte Municipality;

        /// <summary>The office id; empty for the head; null for watching.</summary>
        public readonly string Office;

        /// <summary>For a territorial office, the district served (1 to 255); else 0.</summary>
        public readonly byte Territory;

        /// <summary>The district's name on the loaded map (not translated), or null when the map has none by that number.</summary>
        public readonly string DistrictName;

        public LobbyRole(byte municipality, string office, byte territory = 0, string districtName = null)
        {
            Municipality = municipality;
            Office = office;
            Territory = territory;
            DistrictName = districtName;
        }

        public bool IsWatching => Office == null;
        public bool IsHead => Office != null && Office.Length == 0;

        /// <summary>True when <paramref name="seat"/> is this role.</summary>
        public bool Matches(LobbySeat seat) =>
            seat != null && Office != null && seat.Municipality == Municipality && seat.Office == Office && seat.Territory == Territory;
    }

    /// <summary>
    /// The roles the lobby offers (docs/MULTIPLAYER.md, "Lobby"): watching,
    /// the governed municipality's head, its playable co-op offices, each of
    /// its territorial offices once per district (issue #451), the
    /// companies' offices (issue #1410), then the head and co-op offices of
    /// each listed neighbour. Pure, so the lobby screen
    /// only names them.
    /// </summary>
    public static class LobbyRoles
    {
        /// <summary>
        /// The roles, in the order the lobby lists them. <paramref name="districts"/>
        /// are the loaded map's districts (id and name), or none before a map
        /// is loaded. A territorial office is offered in each of them, in each
        /// district someone is already seated in, and in the lowest-numbered
        /// district not yet known: districts are drawn in the game, so the
        /// next number is the next district drawn.
        /// </summary>
        public static List<LobbyRole> List(LobbyState lobby, GovernanceDefinition definition, IEnumerable<(byte id, string name)> districts = null)
        {
            const byte home = LobbyState.GovernedMunicipality;
            var list = new List<LobbyRole> { new LobbyRole(home, null), new LobbyRole(home, string.Empty) };
            List<OfficeDefinition> coop = Coop(definition).ToList();
            foreach (OfficeDefinition o in coop)
            {
                list.Add(new LobbyRole(home, o.Id));
            }

            var known = new SortedDictionary<byte, string>();
            foreach ((byte id, string name) in districts ?? Enumerable.Empty<(byte, string)>())
            {
                if (id != 0) known[id] = name ?? string.Empty;
            }

            foreach (OfficeDefinition o in Territorial(definition))
            {
                foreach (byte t in DistrictsFor(lobby, o.Id, known))
                {
                    list.Add(new LobbyRole(home, o.Id, t, known.TryGetValue(t, out string name) ? name : null));
                }
            }

            // Companies (issue #1410): each organisation's playable offices, a section of their own after the town's.
            foreach (OfficeDefinition o in Companies(definition))
            {
                list.Add(new LobbyRole(home, o.Id));
            }

            if (lobby != null)
            {
                foreach (LobbyMunicipality m in lobby.Municipalities)
                {
                    if (m.IsGovernedOne) continue;
                    list.Add(new LobbyRole(m.Number, string.Empty));
                    foreach (OfficeDefinition o in coop)
                    {
                        list.Add(new LobbyRole(m.Number, o.Id));
                    }
                }
            }

            return list;
        }

        /// <summary>The co-op offices: playable, of the player's level, not the head, not held ex officio, not territorial.</summary>
        public static IEnumerable<OfficeDefinition> Coop(GovernanceDefinition d) =>
            d.Offices.Where(o => o.Id != d.HeadOffice && o.Level == d.PlayerLevel && o.Playable == Playability.Yes && o.Filling != OfficeFilling.ExOfficio && !o.Territorial);

        /// <summary>The territorial offices a player can be seated in: playable, not the head, not held ex officio.</summary>
        public static IEnumerable<OfficeDefinition> Territorial(GovernanceDefinition d) =>
            d.Offices.Where(o => o.Territorial && o.Id != d.HeadOffice && o.Playable == Playability.Yes && o.Filling != OfficeFilling.ExOfficio);

        /// <summary>The organisations' offices a player can be seated in (issue #1410): playable, by organisation in script order.</summary>
        public static IEnumerable<OfficeDefinition> Companies(GovernanceDefinition d) =>
            d.Organisations.SelectMany(org => d.OfficesOf(org.Id)).Where(o => o.Playable == Playability.Yes && o.Filling != OfficeFilling.ExOfficio);

        static IEnumerable<byte> DistrictsFor(LobbyState lobby, string office, SortedDictionary<byte, string> known)
        {
            var ids = new SortedSet<byte>(known.Keys);
            if (lobby != null)
            {
                foreach (LobbySeat s in lobby.SeatsIn(LobbyState.GovernedMunicipality))
                {
                    if (s.Office == office && s.Territory != 0) ids.Add(s.Territory);
                }
            }

            for (int n = 1; n <= byte.MaxValue; n++)
            {
                if (!ids.Contains((byte)n))
                {
                    ids.Add((byte)n);
                    break;
                }
            }

            return ids;
        }
    }
}
