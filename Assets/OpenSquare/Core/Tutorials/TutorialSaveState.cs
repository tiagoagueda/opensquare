using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using OpenSquare.Core.Saving;

namespace OpenSquare.Core.Tutorials
{
    /// <summary>
    /// The tutorial a city was playing when it was saved (issue #642), so a
    /// load brings the card back where it was: the tutorial's full id, the
    /// step, the counts, whether the card was put aside, whether the player had ended it (the pause menu can
    /// take it up again), and the player who saved, so a joiner of a shared
    /// game starts without the saver's tutorial. Kept in the local-only save
    /// section <c>tutorial.run</c> (<c>TutorialSaveSection</c>), never in the
    /// multiplayer hash. A finished tutorial is not kept. Unity-free.
    /// </summary>
    public sealed class TutorialSaveState
    {
        /// <summary>The section's id.</summary>
        public const string SectionId = "tutorial.run";

        /// <summary>The layout this build writes.</summary>
        public const int Layout = 3; // 2: the streets followed, 3: the card put aside (#1998)

        /// <summary>Most counts kept: far above the statistics and commands a tutorial counts.</summary>
        public const int MaxCounts = 256;

        /// <summary>Longest full id or count name, UTF-8 bytes.</summary>
        public const int MaxNameBytes = 256;

        readonly SortedDictionary<string, long> m_Counts = new SortedDictionary<string, long>(StringComparer.Ordinal);

        readonly List<TutorialStreet> m_Streets = new List<TutorialStreet>();

        /// <summary>The streets followed (<see cref="TutorialRun.Streets"/>); empty in a save of layout 1.</summary>
        public IReadOnlyList<TutorialStreet> Streets => m_Streets;

        public string FullId { get; private set; }

        /// <summary>The step showing, 0 based.</summary>
        public int Step { get; private set; }

        /// <summary>True when the player had ended it: it comes back closed, and the pause menu offers Resume.</summary>
        public bool Ended { get; private set; }

        /// <summary>True when the card was folded to its button: it comes back folded.</summary>
        public bool Folded { get; private set; }

        /// <summary>The player who saved (<c>GovernanceSession.LocalPlayer</c> then).</summary>
        public int Player { get; private set; }

        /// <summary>The counts, in ordinal order of their names.</summary>
        public IReadOnlyDictionary<string, long> Counts => m_Counts;

        TutorialSaveState()
        {
        }

        /// <summary>What to keep of <paramref name="run"/>: null when there is none or it is finished.</summary>
        public static TutorialSaveState Of(TutorialRun run, int player)
        {
            if (run == null || run.Finished)
            {
                return null;
            }

            var state = new TutorialSaveState { FullId = run.Tutorial.FullId, Step = run.StepIndex, Ended = run.Abandoned, Folded = run.Folded, Player = player };
            foreach (KeyValuePair<string, long> c in run.Counts)
            {
                if (c.Value > 0 && state.m_Counts.Count < MaxCounts)
                {
                    state.m_Counts[c.Key] = c.Value;
                }
            }

            state.m_Streets.AddRange(run.Streets);
            return state;
        }

        /// <summary>Writes <paramref name="state"/>, or that there is none.</summary>
        public static void Write(BinaryWriter w, TutorialSaveState state)
        {
            w.Write(state != null);
            if (state == null)
            {
                return;
            }

            w.Write(state.FullId ?? string.Empty);
            w.Write(state.Step);
            w.Write(state.Ended);
            w.Write(state.Player);
            w.Write(state.m_Counts.Count);
            foreach (KeyValuePair<string, long> c in state.m_Counts)
            {
                w.Write(c.Key);
                w.Write(c.Value);
            }

            w.Write(state.m_Streets.Count);
            foreach (TutorialStreet street in state.m_Streets)
            {
                w.Write(street.Points.Count);
                foreach (TutorialPoint p in street.Points)
                {
                    w.Write(p.X);
                    w.Write(p.Z);
                }
            }

            w.Write(state.Folded);
        }

        /// <summary>
        /// Reads what <see cref="Write"/> wrote, as untrusted bytes (a joiner
        /// reads the host's save): lengths and counts are checked before
        /// anything is allocated, and a negative step or count is refused
        /// (<see cref="InvalidDataException"/>). Null when none was kept.
        /// </summary>
        public static TutorialSaveState Read(BinaryReader r, int layout = Layout)
        {
            if (layout < 1 || layout > Layout)
            {
                throw new InvalidDataException($"The save's tutorial is of layout {layout}, newer than this game.");
            }

            if (!r.ReadBoolean())
            {
                return null;
            }

            var state = new TutorialSaveState
            {
                FullId = BoundedRead.String(r, MaxNameBytes),
                Step = r.ReadInt32(),
                Ended = r.ReadBoolean(),
                Player = r.ReadInt32(),
            };
            if (state.Step < 0)
            {
                throw new InvalidDataException("The save is damaged (its tutorial's step is negative).");
            }

            // Each count takes at least a byte of name length and eight of value.
            int n = BoundedRead.Count(r, 9, MaxCounts, "the tutorial's counts");
            for (int i = 0; i < n; i++)
            {
                string name = BoundedRead.String(r, MaxNameBytes);
                long value = r.ReadInt64();
                if (value < 0)
                {
                    throw new InvalidDataException("The save is damaged (a tutorial count is negative).");
                }

                if (name.Length > 0 && value > 0)
                {
                    state.m_Counts[name] = value;
                }
            }

            if (layout < 2)
            {
                return state;
            }

            // A street takes at least its count of points, four bytes; a point eight.
            int streets = BoundedRead.Count(r, 4, TutorialRun.MaxStreets, "the tutorial's streets");
            for (int i = 0; i < streets; i++)
            {
                int m = BoundedRead.Count(r, 8, TutorialStreet.MaxPoints, "a tutorial street's points");
                var points = new TutorialPoint[m];
                for (int j = 0; j < m; j++)
                {
                    float x = r.ReadSingle(), z = r.ReadSingle();
                    if (float.IsNaN(x) || float.IsInfinity(x) || float.IsNaN(z) || float.IsInfinity(z))
                    {
                        throw new InvalidDataException("The save is damaged (a tutorial street's point is not a number).");
                    }

                    points[j] = new TutorialPoint(x, z);
                }

                state.m_Streets.Add(new TutorialStreet(points));
            }

            if (layout >= 3)
            {
                state.Folded = r.ReadBoolean();
            }

            return state;
        }

        /// <summary>
        /// The run this state brings back, or null when it is not this
        /// player's (<paramref name="localPlayer"/>), the tutorial is no longer
        /// installed, or it has fewer steps now than the step saved: dropped
        /// quietly, as the note on resuming asks.
        /// </summary>
        public TutorialRun ToRun(TutorialCatalog catalog, int localPlayer)
        {
            if (Player != localPlayer || catalog == null)
            {
                return null;
            }

            Tutorial tutorial = catalog.Find(FullId);
            if (tutorial == null || Step >= tutorial.Steps.Count)
            {
                return null;
            }

            var run = new TutorialRun(tutorial, Step);
            run.Restore(m_Counts.Where(c => c.Value > 0), Ended, m_Streets, Folded);
            return run;
        }
    }
}
