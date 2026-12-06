using System.Collections.Generic;
using System.Linq;
using System.Text;
using OpenSquare.Core.Net;
using OpenSquare.Core.Politics;

namespace OpenSquare.Core.Multiplayer
{
    /// <summary>Where a player of a running game stands, as this machine sees it (issue #451).</summary>
    public enum PlayerPresence : byte
    {
        /// <summary>Playing: their input arrives.</summary>
        Playing = 0,

        /// <summary>Connected, but the game is waiting for their input.</summary>
        WaitedFor = 1,

        /// <summary>Connected, not yet a player of the session: receiving the city or catching up.</summary>
        Joining = 2,

        /// <summary>Not heard from, or gone: the game covers their offices while they are away.</summary>
        Away = 3,
    }

    /// <summary>One office a player holds (or acts in, standing in for a vacant one), in one municipality.</summary>
    public readonly struct PlayerOffice
    {
        public readonly byte Municipality;
        public readonly OfficeDefinition Office;

        /// <summary>For a territorial office, the district served; else 0.</summary>
        public readonly byte Territory;

        /// <summary>True when the player does not hold the office but acts in it (a vacant one they run as appointer).</summary>
        public readonly bool Acting;

        public PlayerOffice(byte municipality, OfficeDefinition office, byte territory, bool acting)
        {
            Municipality = municipality;
            Office = office;
            Territory = territory;
            Acting = acting;
        }
    }

    /// <summary>One row of the players panel.</summary>
    public sealed class RosterRow
    {
        public int Number;

        /// <summary>The name the session or the lobby knows, or null (the panel then says "Player N").</summary>
        public string Name;

        public bool You;
        public bool Coordinator;
        public PlayerPresence Presence;

        /// <summary>The player dropped out and the game runs their offices (AI cover, issue #376).</summary>
        public bool CoveredByAi;

        /// <summary>Round trip to them in milliseconds; 0 for this machine or when unknown.</summary>
        public int RoundTripMs;

        /// <summary>What they hold, home municipality first.</summary>
        public List<PlayerOffice> Offices = new List<PlayerOffice>();

        /// <summary>No office anywhere: they watch.</summary>
        public bool Watching => Offices.Count == 0;
    }

    /// <summary>
    /// The players panel in the city (issue #451; docs/MULTIPLAYER.md,
    /// "Co-op roles"): who is in the game, who holds what, who the AI covers
    /// and who the game waits for. Pure: built from the session's roster and
    /// the governments every machine holds alike, so it is the same on every
    /// machine but for presence, which is what this machine hears.
    /// </summary>
    public static class PlayersRoster
    {
        /// <summary>
        /// The rows, by player number. <paramref name="peers"/> is the
        /// session's roster (<c>LockstepSession.Players</c>; the dedicated
        /// server is not a player and is left out), <paramref name="waitingFor"/>
        /// whom the game waits for, <paramref name="governments"/> each
        /// municipality's government (number and state; the governed one is 1).
        /// A person who holds an office but is no longer in the roster is
        /// listed too, as away.
        /// </summary>
        public static List<RosterRow> Build(
            IReadOnlyList<NetPeerInfo> peers,
            IReadOnlyList<int> waitingFor,
            int local,
            int coordinator,
            IEnumerable<(byte municipality, GovernanceState state)> governments,
            LobbyState lobby = null)
        {
            var rows = new SortedDictionary<int, RosterRow>();
            var waiting = new HashSet<int>(waitingFor ?? new int[0]);
            List<(byte number, GovernanceState state)> govs = (governments ?? Enumerable.Empty<(byte, GovernanceState)>())
                .Where(g => g.state != null)
                .OrderBy(g => g.Item1)
                .ToList();

            foreach (NetPeerInfo peer in peers ?? new NetPeerInfo[0])
            {
                if (peer.Player < 0) continue;
                PlayerPresence presence = !peer.Connected ? PlayerPresence.Away
                    : !peer.Member ? PlayerPresence.Joining
                    : waiting.Contains(peer.Player) && peer.Player != local ? PlayerPresence.WaitedFor
                    : PlayerPresence.Playing;
                rows[peer.Player] = new RosterRow
                {
                    Number = peer.Player,
                    Name = string.IsNullOrEmpty(peer.Name) ? null : peer.Name,
                    Presence = presence,
                    RoundTripMs = peer.Player == local ? 0 : peer.RoundTripMs,
                };
            }

            foreach ((byte _, GovernanceState state) in govs)
            {
                foreach (int p in CoopRoles.Humans(state))
                {
                    if (!rows.ContainsKey(p)) rows[p] = new RosterRow { Number = p, Presence = PlayerPresence.Away };
                }

                foreach (int p in state.DroppedPlayers)
                {
                    if (!rows.ContainsKey(p)) rows[p] = new RosterRow { Number = p, Presence = PlayerPresence.Away };
                }
            }

            foreach (RosterRow row in rows.Values)
            {
                row.You = row.Number == local;
                row.Coordinator = row.Number == coordinator;
                string lobbyName = lobby?.Player(row.Number)?.Name;
                if (!string.IsNullOrEmpty(lobbyName)) row.Name = lobbyName;
                foreach ((byte number, GovernanceState state) in govs)
                {
                    if (state.IsDropped(row.Number))
                    {
                        row.CoveredByAi = true;
                        if (row.Presence != PlayerPresence.Joining) row.Presence = PlayerPresence.Away;
                    }

                    foreach (OfficeDefinition o in state.Definition.Offices)
                    {
                        foreach (OfficeHolder h in state.HoldersOf(o.Id))
                        {
                            if (h.Player == row.Number) row.Offices.Add(new PlayerOffice(number, o, o.Territorial ? h.Territory : (byte)0, false));
                        }
                    }

                    foreach (OfficeDefinition o in state.ActingFor(row.Number))
                    {
                        row.Offices.Add(new PlayerOffice(number, o, 0, true));
                    }
                }
            }

            return rows.Values.ToList();
        }

        /// <summary>What the panel shows, as text, so it is rebuilt only when this changes.</summary>
        public static string Signature(IReadOnlyList<RosterRow> rows)
        {
            var b = new StringBuilder();
            foreach (RosterRow r in rows)
            {
                b.Append(r.Number).Append(':').Append(r.Name).Append(':').Append(r.You ? 'y' : '-').Append(r.Coordinator ? 'c' : '-')
                    .Append((int)r.Presence).Append(r.CoveredByAi ? 'a' : '-').Append(':').Append(r.RoundTripMs / 50);
                foreach (PlayerOffice o in r.Offices)
                {
                    b.Append(',').Append(o.Municipality).Append('/').Append(o.Office.Id).Append('/').Append(o.Territory).Append(o.Acting ? "*" : string.Empty);
                }

                b.Append(';');
            }

            return b.ToString();
        }
    }
}
