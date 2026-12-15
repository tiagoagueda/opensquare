using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Rail
{
    /// <summary>
    /// Which railway turns (routes through a junction) trains have set and locked (#1148).
    /// A train that sets off claims every turn on its way; the claim holds until the train
    /// has passed it. A turn may be claimed only while no other train claims a turn that
    /// conflicts with it (paths that cross, or merge into the same lane), so two trains on
    /// conflicting routes are never cleared together; turns that part from the same lane
    /// (the two roads of one switch) do not conflict: the train in front holds the lane. The
    /// home signal shows the result, and a train that cannot claim its route waits where it is.
    /// Unity-free, so the rules are tested without the game; <c>BusService</c> fills it.
    /// </summary>
    public sealed class RouteClaims
    {
        readonly Dictionary<int, List<int>> m_Holders = new Dictionary<int, List<int>>();
        readonly Dictionary<int, int> m_SetFrom = new Dictionary<int, int>();

        /// <summary>Claims <paramref name="turn"/>, which leaves <paramref name="fromLane"/>, for <paramref name="holder"/> (a train, by its agent number).</summary>
        public void Add(int turn, int holder, int fromLane)
        {
            if (!m_Holders.TryGetValue(turn, out List<int> list)) m_Holders[turn] = list = new List<int>(1);
            if (!list.Contains(holder)) list.Add(holder);
            if (!m_SetFrom.ContainsKey(fromLane)) m_SetFrom[fromLane] = turn;
        }

        /// <summary>Every claim let go.</summary>
        public void Clear()
        {
            m_Holders.Clear();
            m_SetFrom.Clear();
        }

        /// <summary>The first turn claimed that leaves <paramref name="lane"/>, the route set from it, or -1 when none is.</summary>
        public int SetFrom(int lane) => m_SetFrom.TryGetValue(lane, out int turn) ? turn : -1;

        /// <summary>Whether a train other than <paramref name="except"/> claims <paramref name="turn"/>.</summary>
        public bool ClaimedByOther(int turn, int except)
        {
            if (!m_Holders.TryGetValue(turn, out List<int> list)) return false;
            foreach (int holder in list)
            {
                if (holder != except) return true;
            }

            return false;
        }

        /// <summary>
        /// Whether <paramref name="holder"/> may claim <paramref name="turn"/>: no other train claims a
        /// turn that conflicts with it (<paramref name="conflicts"/> gives a turn's conflicting turns).
        /// </summary>
        public bool CanClaim(int turn, int holder, Func<int, IEnumerable<int>> conflicts)
        {
            foreach (int other in conflicts(turn))
            {
                if (ClaimedByOther(other, holder)) return false;
            }

            return true;
        }

        /// <summary>
        /// Flank protection: as <see cref="CanClaim(int, int, Func{int, IEnumerable{int}})"/>, and also no other
        /// train holds a turn that parts from the same lane (<paramref name="siblings"/>, the other road of the
        /// switch). The points stay locked in the position set until the tail of the train that set them has
        /// cleared them, so a second train cannot have them thrown under the first one.
        /// </summary>
        public bool CanClaim(int turn, int holder, Func<int, IEnumerable<int>> conflicts, Func<int, IEnumerable<int>> siblings)
        {
            if (!CanClaim(turn, holder, conflicts)) return false;
            foreach (int other in siblings(turn))
            {
                if (ClaimedByOther(other, holder)) return false;
            }

            return true;
        }
    }
}
