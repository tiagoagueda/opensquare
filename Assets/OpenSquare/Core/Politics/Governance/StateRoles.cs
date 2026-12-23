using System;
using System.Collections.Generic;
using System.Linq;

namespace OpenSquare.Core.Politics
{
    /// <summary>
    /// Who acts as the state, for politics (issue #1413). In god mode the
    /// state's offices (the head of government and the sector ministers,
    /// <c>playable = "god_mode"</c>) are played by people, each in their own
    /// office: acting as the state belongs to the person, not to the world.
    /// The government answers (<see cref="GovernanceState"/>); politics asks
    /// through <see cref="PoliticsWorld.StateRoles"/>. Nothing here is saved
    /// of its own: it follows the offices, which are.
    /// </summary>
    public interface IStateRoles
    {
        /// <summary>True when <paramref name="player"/> acts as the state (the rules always do).</summary>
        bool ActsAsState(int player);

        /// <summary>True when some person acts as the state: the game's own national government then leaves the state's work to them.</summary>
        bool AnyoneActsAsState { get; }

        /// <summary>True when the person heading the municipality acts as the state too, so the state's approval of the town's own proposals is theirs at once.</summary>
        bool HeadActsAsState { get; }

        /// <summary>
        /// Who answers the town's request to the state in the sector of
        /// <paramref name="permission"/> (issue #1413, "ministers answer"):
        /// the person in the ministry whose office grants it, else the
        /// person heading the government. <see cref="GovernanceActors.Ai"/>
        /// when no person does, or when it would be the town's own head
        /// (single-player god mode: the request is granted at once).
        /// </summary>
        int AnswererFor(string permission);
    }

    /// <summary>A fixed list of people who act as the state, the head among them or not: for tests and tools.</summary>
    public sealed class StatePlayers : IStateRoles
    {
        readonly SortedSet<int> m_Players;
        readonly int m_Head;

        /// <summary>Who answers a request by its permission (tests): none by default, so requests are granted at once.</summary>
        public Func<string, int> Answerer;

        /// <summary><paramref name="players"/> act as the state; the municipality's head is <paramref name="head"/>.</summary>
        public StatePlayers(int head, params int[] players)
        {
            m_Head = head;
            m_Players = new SortedSet<int>(players ?? Array.Empty<int>());
        }

        /// <summary>Single-player god mode: the local player heads the town and acts as the state.</summary>
        public static StatePlayers Local => new StatePlayers(GovernanceActors.LocalPlayer, GovernanceActors.LocalPlayer);

        public bool ActsAsState(int player) => player == GovernanceActors.Rules || m_Players.Contains(player);

        public bool AnyoneActsAsState => m_Players.Count > 0;

        public bool HeadActsAsState => m_Players.Contains(m_Head);

        public int AnswererFor(string permission)
        {
            int answerer = Answerer?.Invoke(permission) ?? GovernanceActors.Ai;
            return answerer == m_Head || !ActsAsState(answerer) || !GovernanceActors.IsHuman(answerer) ? GovernanceActors.Ai : answerer;
        }
    }

    public sealed partial class GovernanceState : IStateRoles
    {
        /// <inheritdoc/>
        public bool AnyoneActsAsState => StatePlayers.Count > 0;

        /// <inheritdoc/>
        public bool HeadActsAsState => ActsAsState(Head);

        /// <inheritdoc/>
        public int AnswererFor(string permission)
        {
            int answerer = StateAnswererFor(permission);
            return answerer == Head ? GovernanceActors.Ai : answerer;
        }

        /// <summary>
        /// The person who answers for the state in the sector of
        /// <paramref name="permission"/>, whoever heads the town: the lowest
        /// numbered person acting as the state in a god-mode ministry whose
        /// office grants it, else in the state office (the head of
        /// government), else <see cref="GovernanceActors.Ai"/>.
        /// </summary>
        public int StateAnswererFor(string permission)
        {
            if (!GodMode || string.IsNullOrEmpty(permission))
            {
                return GovernanceActors.Ai;
            }

            int minister = LowestStatePlayer(Definition.Offices.Where(o => o.Playable == Playability.GodMode && o.Id != Definition.StateOffice
                && Permissions.AnyCovers(o.Grants, permission)));
            if (minister != GovernanceActors.Ai)
            {
                return minister;
            }

            return LowestStatePlayer(Definition.Offices.Where(o => o.Id == Definition.StateOffice));
        }

        int LowestStatePlayer(IEnumerable<OfficeDefinition> offices)
        {
            int best = GovernanceActors.Ai;
            foreach (OfficeDefinition o in offices)
            {
                foreach (OfficeHolder h in HoldersOf(o.Id))
                {
                    if (ActsAsState(h.Player) && (best == GovernanceActors.Ai || h.Player < best))
                    {
                        best = h.Player;
                    }
                }
            }

            return best;
        }
    }

    /// <summary>
    /// The running game's answer (issue #1413): the governed municipality's
    /// government says who acts as the state (the state is one, whichever
    /// municipality asks), and <see cref="HeadActsAsState"/> is about the
    /// head of the municipality this belongs to. A game without a government
    /// falls back to the world-wide god mode of old: every person acts as the
    /// state when <c>noGovernmentGodMode</c>.
    /// </summary>
    public sealed class SessionStateRoles : IStateRoles
    {
        readonly byte m_Municipality;
        readonly bool m_NoGovernmentGodMode;

        public SessionStateRoles(byte municipality, bool noGovernmentGodMode)
        {
            m_Municipality = municipality;
            m_NoGovernmentGodMode = noGovernmentGodMode;
        }

        /// <summary>The same answer for another municipality (a neighbour's own politics, issue #442).</summary>
        public SessionStateRoles For(byte municipality) => new SessionStateRoles(municipality, m_NoGovernmentGodMode);

        public bool ActsAsState(int player)
        {
            GovernanceState home = GovernanceSession.Current;
            if (home == null)
            {
                return player == GovernanceActors.Rules || (m_NoGovernmentGodMode && GovernanceActors.IsHuman(player));
            }

            return home.ActsAsState(player);
        }

        public bool AnyoneActsAsState => GovernanceSession.Current?.AnyoneActsAsState ?? m_NoGovernmentGodMode;

        public bool HeadActsAsState
        {
            get
            {
                GovernanceState home = GovernanceSession.Current;
                if (home == null)
                {
                    return m_NoGovernmentGodMode;
                }

                GovernanceState town = GovernanceSession.For(m_Municipality) ?? home;
                return home.ActsAsState(town.Head);
            }
        }

        /// <summary>
        /// Only the home town's requests go to a person (the panel and the
        /// answer are the home town's): a neighbour's are granted at once, as
        /// before ministers answered.
        /// </summary>
        public int AnswererFor(string permission)
        {
            GovernanceState home = GovernanceSession.Current;
            if (home == null || m_Municipality != GovernanceSession.HomeMunicipality)
            {
                return GovernanceActors.Ai;
            }

            return home.AnswererFor(permission);
        }
    }
}
