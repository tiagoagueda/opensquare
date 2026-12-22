// Single-track sections (#1263) on the traffic's lanes, and the rules that hold trams at their signals (#1259). OpenSquare's own (MIT).

using System;
using System.Collections.Generic;
using OpenSquare.Core.Rail;

namespace OpenSquare.Core.Traffic
{
    /// <summary>
    /// The single-track sections of a tram network (<see cref="TramSingleTrack"/>, #1263) by traffic
    /// lane: the blocks of <see cref="SingleTrackBlocks"/> (#1259) the traffic holds trams apart with.
    /// Built with the traffic network (the lane network's adapter sets it); both ways of a single track
    /// are two traffic lanes in one section. A section's ends are lane-network junctions, which are the
    /// traffic's intersections by the same number. Pure: no Unity.
    /// </summary>
    public sealed class TramBlockMap
    {
        /// <summary>No tram track worked both ways.</summary>
        public static readonly TramBlockMap None = new TramBlockMap(Array.Empty<int>(), Array.Empty<int[]>(), Array.Empty<bool>());

        readonly int[] m_SectionOfLane;
        readonly int[][] m_Ends;
        readonly bool[] m_Gauntlet;

        TramBlockMap(int[] sectionOfLane, int[][] ends, bool[] gauntlet)
        {
            m_SectionOfLane = sectionOfLane;
            m_Ends = ends;
            m_Gauntlet = gauntlet;
        }

        /// <summary>Sections.</summary>
        public int Count => m_Ends.Length;

        /// <summary>The section a traffic lane is in, -1 when trams pass on it (or it is no tram track).</summary>
        public int SectionOfLane(int lane) => lane >= 0 && lane < m_SectionOfLane.Length ? m_SectionOfLane[lane] : -1;

        /// <summary>The intersections at a section's ends, where its signals stand (none for a closed ring).</summary>
        public IReadOnlyList<int> Ends(int section) => m_Ends[section];

        /// <summary>Whether a section is (partly) gauntlet track.</summary>
        public bool IsGauntlet(int section) => m_Gauntlet[section];

        /// <summary>
        /// The map of <paramref name="sections"/> (found by road lane) on traffic lanes whose road lane is
        /// <paramref name="roadLaneOf"/>[traffic lane].
        /// </summary>
        public static TramBlockMap Of(TramSingleTrack.Sections sections, IReadOnlyList<int> roadLaneOf)
        {
            if (sections == null || sections.All.Count == 0 || roadLaneOf == null)
            {
                return None;
            }

            var of = new int[roadLaneOf.Count];
            for (int t = 0; t < of.Length; t++)
            {
                of[t] = roadLaneOf[t] >= 0 ? sections.SectionOf(roadLaneOf[t]) : -1;
            }

            var ends = new int[sections.All.Count][];
            var gauntlet = new bool[sections.All.Count];
            foreach (TramSingleTrack.Section s in sections.All)
            {
                ends[s.Id] = s.Ends.ToArray();
                gauntlet[s.Id] = s.Gauntlet;
            }

            return new TramBlockMap(of, ends, gauntlet);
        }

        /// <summary>
        /// Defines a block in <paramref name="blocks"/> for every section with ends, and removes the blocks
        /// of sections no longer there. A section whose ends are as before keeps who is in it and who waits
        /// (<see cref="SingleTrackBlocks.Define(int, IReadOnlyList{int}, bool)"/>); trams inside one that is
        /// new are found again by the traffic (<see cref="SingleTrackBlocks.Occupy"/>). Gauntlets are convoy
        /// blocks: short and in sight end to end, trams the same way follow each other in on sight; single
        /// track lets one tram in at a time.
        /// </summary>
        public void DefineIn(SingleTrackBlocks blocks)
        {
            var had = new List<int>();
            blocks.BlocksInto(had);
            foreach (int id in had)
            {
                if (id >= Count || m_Ends[id].Length == 0) blocks.Remove(id);
            }

            for (int s = 0; s < Count; s++)
            {
                if (m_Ends[s].Length == 0) continue; // a closed ring of single track: nowhere to signal
                blocks.Define(s, m_Ends[s], convoy: m_Gauntlet[s]);
            }
        }
    }

    /// <summary>
    /// What the traffic does with a tram and the single-track blocks (#1259, #1263), tick by tick: pure
    /// decisions, so they are tested without Unity. A tram coming to a junction where its next lane is in
    /// a section it is not already in (<see cref="Entering"/>) asks that section's block at the signal at
    /// the junction, every tick it waits, and waits at its stop line until it is let in. Once on the
    /// section's track it has passed the signal; once its tail is off the section it has left
    /// (<see cref="Follow"/>).
    /// </summary>
    public static class TramBlockRules
    {
        /// <summary>A tram whose trip ended with its tail inside a section keeps it, standing there, this long at most unless its next trip sets off from there (<see cref="SingleTrackBlocks.Hand"/>).</summary>
        public static readonly ulong ParkedTicks = 30UL * 60UL * (ulong)SimConstants.TicksPerSecond;

        /// <summary>What becomes of a tram's hold of a block this tick.</summary>
        public enum Hold : byte
        {
            /// <summary>It keeps it as it is.</summary>
            Keep,

            /// <summary>It is on the section's track: past its signal, which goes back to stop.</summary>
            Passed,

            /// <summary>It has left the section (or no longer goes in): the next may go.</summary>
            Leave,
        }

        /// <summary>
        /// The section a tram asks to go into when it turns from a lane in <paramref name="fromSection"/> into
        /// one in <paramref name="toSection"/>: -1 when it stays within its section or goes onto track where
        /// trams pass.
        /// </summary>
        public static int Entering(int fromSection, int toSection) => toSection >= 0 && toSection != fromSection ? toSection : -1;

        /// <summary>
        /// Whether a tram <paramref name="length"/> metres long still has some of itself on
        /// <paramref name="section"/>: its head <paramref name="headAlong"/> metres along a step in
        /// <paramref name="headSection"/>, the steps behind it (nearest first) in
        /// <paramref name="behindSections"/> with their lengths in <paramref name="behindLengths"/>. Where
        /// the steps behind run out (its trip began there) the rest is taken as off the section.
        /// </summary>
        public static bool TailWithin(int section, int headSection, float headAlong, float length,
            IReadOnlyList<int> behindSections, IReadOnlyList<float> behindLengths)
        {
            if (headSection == section) return true;
            float covered = Math.Max(0f, headAlong);
            for (int i = 0; i < behindSections.Count && covered < length; i++)
            {
                if (behindSections[i] == section) return true;
                covered += Math.Max(0f, behindLengths[i]);
            }

            return false;
        }

        /// <summary>
        /// A holding tram's next move: <paramref name="passed"/> its signal already;
        /// <paramref name="onSection"/> its head on the section's track (or on the turn onto it);
        /// <paramref name="tailWithin"/> some of it still on the section; <paramref name="goingIn"/> it
        /// waits at, or was let through, the junction into the section.
        /// </summary>
        public static Hold Follow(bool passed, bool onSection, bool tailWithin, bool goingIn)
        {
            if (onSection) return passed ? Hold.Keep : Hold.Passed;
            if (passed) return tailWithin ? Hold.Keep : Hold.Leave;
            return goingIn ? Hold.Keep : Hold.Leave;
        }

        /// <summary>Whether a tram whose trip ended long enough ago gives up the section it stood in.</summary>
        public static bool ParkedTooLong(ulong finishTick, ulong now) => now > finishTick + ParkedTicks;
    }
}
