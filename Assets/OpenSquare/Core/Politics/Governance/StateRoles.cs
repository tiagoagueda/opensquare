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
    }

    /// <summary>A fixed list of people who act as the state, the head among them or not: for tests and tools.</summary>
    public sealed class StatePlayers : IStateRoles
    {
        readonly SortedSet<int> m_Players;
        readonly int m_Head;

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
    }

    public sealed partial class GovernanceState : IStateRoles
    {
        /// <inheritdoc/>
        public bool AnyoneActsAsState => StatePlayers.Count > 0;

        /// <inheritdoc/>
        public bool HeadActsAsState => ActsAsState(Head);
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
    }
}
