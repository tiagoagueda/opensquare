// Tram-trains and the railway's blocks (#1278): where a tram's way runs on the railway, and where it waits for it. OpenSquare's own (MIT).

using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Rail
{
    /// <summary>
    /// A tram-train's way as the railway's signals see it (#1278): its route's steps, each a block of
    /// commuter or main-line track, a street lane, or a turn between two lanes. It claims the blocks of a
    /// stretch of railway like a train: where it sets off from a stop on the railway, for the stretch it
    /// stands in up to the street or its next stop; where it comes from the street, at the signal before
    /// the railway, while it is still where others can pass. Pure: no Unity.
    /// </summary>
    public sealed class TramTrainWay
    {
        /// <summary>A step on a lane off the railway: the street, or track trams run on sight.</summary>
        public const long Street = long.MinValue;

        /// <summary>A step across a junction.</summary>
        public const long Turn = long.MinValue + 1;

        readonly List<long> m_Steps = new List<long>();
        readonly List<int> m_Sections = new List<int>();

        public int Count => m_Steps.Count;

        public void Clear()
        {
            m_Steps.Clear();
            m_Sections.Clear();
        }

        /// <summary>The next step: its block, <see cref="Street"/> or <see cref="Turn"/>, and the single-track tram section a street lane is in (-1 for none).</summary>
        public void Add(long step, int tramSection = -1)
        {
            m_Steps.Add(step);
            m_Sections.Add(step == Street ? tramSection : -1);
        }

        /// <summary>Whether a step is railway track.</summary>
        public bool OnRailway(int step) => step >= 0 && step < m_Steps.Count && m_Steps[step] != Street && m_Steps[step] != Turn;

        /// <summary>
        /// The first stretch of railway at or after step <paramref name="from"/>: its first and last lanes'
        /// steps. False when the way keeps to the street from there.
        /// </summary>
        public bool NextStretch(int from, out int first, out int last)
        {
            first = last = -1;
            for (int i = Math.Max(0, from); i < m_Steps.Count; i++)
            {
                if (m_Steps[i] == Turn) continue;
                if (m_Steps[i] == Street)
                {
                    if (first >= 0) return true;
                    continue;
                }

                if (first < 0) first = i;
                last = i;
            }

            return first >= 0;
        }

        /// <summary>Whether the way goes on into the street after step <paramref name="last"/>: the tram leaves the railway within this leg.</summary>
        public bool Leaves(int last)
        {
            for (int i = last + 1; i < m_Steps.Count; i++)
            {
                if (m_Steps[i] == Street) return true;
            }

            return false;
        }

        /// <summary>The blocks of steps <paramref name="first"/> to <paramref name="last"/>, in order, each once.</summary>
        public List<long> Blocks(int first, int last)
        {
            var blocks = new List<long>();
            for (int i = first; i <= last; i++)
            {
                if (OnRailway(i) && !blocks.Contains(m_Steps[i])) blocks.Add(m_Steps[i]);
            }

            return blocks;
        }

        /// <summary>
        /// The turn a tram now on step <paramref name="at"/> waits before, for the railway stretch that begins at
        /// step <paramref name="first"/>: the turn onto the railway, or, where a single-track tram section leads
        /// to it, the turn into that section, so a tram coming off the railway is not met on it with nowhere to
        /// pass. -1 when the way begins on the railway, or the tram is on that turn already.
        /// </summary>
        public int WaitBefore(int first, int at)
        {
            int wait = first - 1;
            if (wait <= at || m_Steps[wait] != Turn) return -1;
            for (int i = wait - 1; i > at; i--)
            {
                if (m_Steps[i] == Turn) continue;
                if (m_Sections[i] < 0) break;
                if (i - 1 > at && m_Steps[i - 1] == Turn) wait = i - 1;
            }

            return wait;
        }

        /// <summary>
        /// The turn a tram now on step <paramref name="at"/> waits before when its way ends at a stop inside a
        /// single-track tram section that leads on to the railway (#1310): the turn into that section, so it does
        /// not stand in it waiting for a railway whose tram can only come out that way. -1 when its way ends
        /// where trams pass or on the railway, or it is in that section (or on the turn into it) already.
        /// </summary>
        public int WaitBeforeEndSection(int at)
        {
            int last = m_Steps.Count - 1;
            while (last >= 0 && m_Steps[last] == Turn) last--;
            if (last < 0 || m_Steps[last] != Street || m_Sections[last] < 0) return -1;
            int wait = -1;
            for (int i = last; i > at; i--)
            {
                if (m_Steps[i] == Turn) continue;
                if (m_Steps[i] != Street) return -1; // it comes off the railway: nothing to wait for before it
                if (m_Sections[i] < 0) return wait; // trams pass here: wait at the turn after it
                wait = i - 1 > at && m_Steps[i - 1] == Turn ? i - 1 : -1;
            }

            // Single track all the way from where it is: it is in it already, unless it stands just before it.
            return at >= 0 && at < m_Steps.Count && m_Steps[at] == Street && m_Sections[at] < 0 ? wait : -1;
        }

        /// <summary>The single-track tram section step <paramref name="step"/> is in, -1 for none.</summary>
        public int SectionOf(int step) => step >= 0 && step < m_Sections.Count ? m_Sections[step] : -1;
    }
}
