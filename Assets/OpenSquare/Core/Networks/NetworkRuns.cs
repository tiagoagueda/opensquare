using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Networks
{
    /// <summary>
    /// Runs and stretches of a network (issue #435): the pieces a change made
    /// from a piece's card applies to. A run goes on from a piece through every
    /// end where it meets exactly one other piece built alike (a plain joint,
    /// not a junction, a facility or a change of type), both ways, so it is the
    /// stretch between two junctions. A stretch is the part of a run between
    /// two of its pieces, as the player drags along it. Works on any network:
    /// road and track segments, pipes, cables and wires. Unity-free.
    /// </summary>
    public static class NetworkRuns
    {
        /// <summary>The most pieces a run takes, so one edit stays a size the city can price and undo.</summary>
        public const int MaxPieces = 256;

        /// <summary>
        /// The run through <paramref name="start"/>, in order from one end to
        /// the other. <paramref name="ends"/> gives a piece's two ends,
        /// <paramref name="at"/> the pieces meeting at an end (or null when the
        /// run stops there whatever meets it: a facility), <paramref name="alike"/>
        /// whether a piece belongs to the run.
        /// </summary>
        public static List<TPiece> Run<TPiece, TEnd>(TPiece start, Func<TPiece, (TEnd A, TEnd B)> ends,
            Func<TEnd, IReadOnlyList<TPiece>> at, Func<TPiece, bool> alike)
        {
            var seen = new HashSet<TPiece> { start };
            (TEnd a, TEnd b) = ends(start);
            List<TPiece> before = Walk(start, a, ends, at, alike, seen);
            List<TPiece> after = Walk(start, b, ends, at, alike, seen);
            before.Reverse();
            before.Add(start);
            before.AddRange(after);
            return before;
        }

        // From a piece out through one of its ends, while the run goes on.
        static List<TPiece> Walk<TPiece, TEnd>(TPiece from, TEnd end, Func<TPiece, (TEnd A, TEnd B)> ends,
            Func<TEnd, IReadOnlyList<TPiece>> at, Func<TPiece, bool> alike, HashSet<TPiece> seen)
        {
            var walked = new List<TPiece>();
            TPiece piece = from;
            while (seen.Count < MaxPieces)
            {
                IReadOnlyList<TPiece> meeting = at(end);
                if (meeting == null || meeting.Count != 2) break;
                TPiece next = EqualityComparer<TPiece>.Default.Equals(meeting[0], piece) ? meeting[1] : meeting[0];
                if (!alike(next) || !seen.Add(next)) break; // another kind, or round a loop back to the start
                walked.Add(next);
                (TEnd a, TEnd b) = ends(next);
                end = EqualityComparer<TEnd>.Default.Equals(a, end) ? b : a;
                piece = next;
            }

            return walked;
        }

        /// <summary>The pieces of <paramref name="run"/> from index <paramref name="from"/> to <paramref name="to"/>, both included, in either order; empty when either is out of the run.</summary>
        public static List<T> Between<T>(IReadOnlyList<T> run, int from, int to)
        {
            var stretch = new List<T>();
            if (run == null || from < 0 || to < 0 || from >= run.Count || to >= run.Count) return stretch;
            int lo = Math.Min(from, to), hi = Math.Max(from, to);
            for (int i = lo; i <= hi; i++) stretch.Add(run[i]);
            return stretch;
        }
    }
}
