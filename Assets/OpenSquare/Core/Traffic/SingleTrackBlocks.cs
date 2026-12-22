using System;
using System.Collections.Generic;
using System.IO;

namespace OpenSquare.Core.Traffic
{
    /// <summary>
    /// Signals for single-track and gauntlet sections of tram track (#1259; docs/design/TRAFFIC.md
    /// "Tram signals"): a block that lets one tram in at a time, or, where it is a convoy block,
    /// several from the same end one behind the other. Pure and reusable: the track forms (#1263,
    /// single track with passing loops, gauntlet track) define the blocks and call it.
    ///
    /// <para><b>Use.</b> <see cref="Define"/> a block with its ends (a single-track stretch has two, a
    /// passing loop's points one each side). A tram at the signal at one of its ends calls
    /// <see cref="Request"/> every tick it waits there; true means its signal shows proceed and the
    /// tram now holds the block. It calls <see cref="Passed"/> once it is past the signal (the signal
    /// goes back to stop behind it) and <see cref="Leave"/> once its tail has cleared the far end. A
    /// tram that is taken off the line calls <see cref="Forget"/>.</para>
    ///
    /// <para><b>Order.</b> First come, first served: the tram that has waited longest (then the lowest
    /// id) goes next, from whichever end. A waiting tram that stops calling for
    /// <see cref="StaleTicks"/> is dropped from the queue (it went elsewhere). In a convoy block a tram
    /// may follow one from its own end while nobody waits at another end.</para>
    ///
    /// <para>Ticks and ids only, in sorted order, so it is deterministic; <see cref="Write"/> saves it.</para>
    /// </summary>
    public sealed class SingleTrackBlocks
    {
        /// <summary>1: the first.</summary>
        public const int SaveVersion = 1;

        /// <summary>A waiting tram that has not called for this long is dropped from its block's queue.</summary>
        public static readonly int StaleTicks = 2 * SimConstants.TicksPerSecond;

        struct Holder
        {
            public int Tram;
            public int End;
            public bool Passed;
        }

        struct Waiter
        {
            public int Tram;
            public int End;
            public ulong Since;
            public ulong LastCall;
        }

        sealed class Block
        {
            public int Ends;
            public bool Convoy;

            /// <summary>The node of each end's signal (the section's ends), or empty when defined by count.</summary>
            public int[] Nodes = Array.Empty<int>();
            public readonly List<Holder> Inside = new List<Holder>();
            public readonly List<Waiter> Waiting = new List<Waiter>();
        }

        readonly SortedDictionary<int, Block> m_Blocks = new SortedDictionary<int, Block>();

        /// <summary>Blocks defined.</summary>
        public int Count => m_Blocks.Count;

        /// <summary>Trams let into a block, since the start.</summary>
        public long Admitted { get; private set; }

        public bool Has(int block) => m_Blocks.ContainsKey(block);

        /// <summary>
        /// Defines block <paramref name="block"/> (an id the caller keeps, e.g. its track section's) with
        /// <paramref name="ends"/> entry signals, numbered 0 to ends − 1; a convoy block lets trams from one
        /// end follow each other in. Defining it again with the same ends keeps who is in it and who waits.
        /// </summary>
        public void Define(int block, int ends = 2, bool convoy = false)
        {
            ends = Math.Max(1, ends);
            if (m_Blocks.TryGetValue(block, out Block b) && b.Ends == ends)
            {
                b.Convoy = convoy;
                return;
            }

            m_Blocks[block] = new Block { Ends = ends, Convoy = convoy };
        }

        /// <summary>
        /// Defines block <paramref name="block"/> (a single-track section's id, as T7's
        /// <c>TramSingleTrack.Section.Id</c>) with a signal at each of <paramref name="endNodes"/> (its
        /// <c>Section.Ends</c>), end i at node i; then trams may ask by node (<see cref="RequestAt"/>).
        /// Defining it again with the same nodes keeps who is in it and who waits.
        /// </summary>
        public void Define(int block, IReadOnlyList<int> endNodes, bool convoy = false)
        {
            int n = endNodes?.Count ?? 0;
            if (m_Blocks.TryGetValue(block, out Block b) && b.Nodes.Length == n)
            {
                bool same = true;
                for (int i = 0; i < n && same; i++) same = b.Nodes[i] == endNodes[i];
                if (same)
                {
                    b.Convoy = convoy;
                    return;
                }
            }

            var nodes = new int[n];
            for (int i = 0; i < n; i++) nodes[i] = endNodes[i];
            m_Blocks[block] = new Block { Ends = Math.Max(1, n), Convoy = convoy, Nodes = nodes };
        }

        /// <summary>The end of <paramref name="block"/> whose signal stands at <paramref name="node"/>, or -1.</summary>
        public int EndAt(int block, int node) => m_Blocks.TryGetValue(block, out Block b) ? Array.IndexOf(b.Nodes, node) : -1;

        /// <summary>
        /// <see cref="Request"/> by the node a tram enters the block at: true when it may go in. A node that
        /// is none of the block's ends (the tram is already within it) asks as end 0.
        /// </summary>
        public bool RequestAt(int block, int tram, int node, ulong tick) => Request(block, tram, Math.Max(0, EndAt(block, node)), tick);

        /// <summary>Removes a block (its track was taken up).</summary>
        public void Remove(int block) => m_Blocks.Remove(block);

        /// <summary>
        /// Tram <paramref name="tram"/> waits at the signal at <paramref name="end"/> of
        /// <paramref name="block"/> at <paramref name="tick"/>: true when it may go in (it holds the block
        /// from then on, until <see cref="Leave"/>). Call every tick while it waits. A block that is not
        /// defined lets every tram go.
        /// </summary>
        public bool Request(int block, int tram, int end, ulong tick)
        {
            if (!m_Blocks.TryGetValue(block, out Block b))
            {
                return true;
            }

            foreach (Holder h in b.Inside)
            {
                if (h.Tram == tram) return true;
            }

            end = Math.Clamp(end, 0, b.Ends - 1);
            int mine = -1;
            for (int i = b.Waiting.Count - 1; i >= 0; i--)
            {
                Waiter w = b.Waiting[i];
                if (w.Tram == tram)
                {
                    w.LastCall = tick;
                    w.End = end;
                    b.Waiting[i] = w;
                    mine = i;
                }
                else if (tick > w.LastCall + (ulong)StaleTicks)
                {
                    b.Waiting.RemoveAt(i); // stopped calling: gone elsewhere
                    if (mine > i) mine--;
                }
            }

            if (mine < 0)
            {
                b.Waiting.Add(new Waiter { Tram = tram, End = end, Since = tick, LastCall = tick });
                mine = b.Waiting.Count - 1;
            }

            if (!Admits(b, end) || First(b, end) != mine)
            {
                return false;
            }

            b.Waiting.RemoveAt(mine);
            b.Inside.Add(new Holder { Tram = tram, End = end });
            Admitted++;
            return true;
        }

        /// <summary>Whether the block lets a tram from <paramref name="end"/> in now, queue aside.</summary>
        static bool Admits(Block b, int end)
        {
            if (b.Inside.Count == 0) return true;
            if (!b.Convoy) return false;
            foreach (Holder h in b.Inside)
            {
                if (h.End != end) return false;
            }

            foreach (Waiter w in b.Waiting)
            {
                if (w.End != end) return false; // someone waits the other way: the convoy stops growing
            }

            return true;
        }

        /// <summary>The waiter that goes next: the longest waiting, then the lowest id; in a convoy that follows on, the first from its end.</summary>
        static int First(Block b, int end)
        {
            int best = -1;
            for (int i = 0; i < b.Waiting.Count; i++)
            {
                Waiter w = b.Waiting[i];
                if (b.Inside.Count > 0 && w.End != end) continue;
                if (best < 0 || w.Since < b.Waiting[best].Since || (w.Since == b.Waiting[best].Since && w.Tram < b.Waiting[best].Tram)) best = i;
            }

            return best;
        }

        /// <summary>The tram has passed its entry signal: the signal goes back to stop behind it.</summary>
        public void Passed(int block, int tram)
        {
            if (!m_Blocks.TryGetValue(block, out Block b)) return;
            for (int i = 0; i < b.Inside.Count; i++)
            {
                if (b.Inside[i].Tram != tram) continue;
                Holder h = b.Inside[i];
                h.Passed = true;
                b.Inside[i] = h;
            }
        }

        /// <summary>The tram has cleared the block: the next may go in.</summary>
        public void Leave(int block, int tram)
        {
            if (!m_Blocks.TryGetValue(block, out Block b)) return;
            b.Inside.RemoveAll(h => h.Tram == tram);
        }

        /// <summary>The tram no longer runs (taken off the line, its trip ended): out of every block and queue.</summary>
        public void Forget(int tram)
        {
            foreach (Block b in m_Blocks.Values)
            {
                b.Inside.RemoveAll(h => h.Tram == tram);
                b.Waiting.RemoveAll(w => w.Tram == tram);
            }
        }

        // ---- for the traffic that runs the blocks (#1259 with #1263): who holds what, and trams found inside

        /// <summary>The blocks defined, in id order.</summary>
        public void BlocksInto(List<int> into)
        {
            into.Clear();
            into.AddRange(m_Blocks.Keys);
        }

        /// <summary>Whether <paramref name="tram"/> holds <paramref name="block"/> (let in, or found inside).</summary>
        public bool Holds(int block, int tram)
        {
            if (!m_Blocks.TryGetValue(block, out Block b)) return false;
            foreach (Holder h in b.Inside)
            {
                if (h.Tram == tram) return true;
            }

            return false;
        }

        /// <summary>Whether <paramref name="tram"/> holds <paramref name="block"/> and has passed its entry signal.</summary>
        public bool HasPassed(int block, int tram)
        {
            if (!m_Blocks.TryGetValue(block, out Block b)) return false;
            foreach (Holder h in b.Inside)
            {
                if (h.Tram == tram) return h.Passed;
            }

            return false;
        }

        /// <summary>The blocks <paramref name="tram"/> holds, in block order.</summary>
        public void BlocksOf(int tram, List<int> into)
        {
            into.Clear();
            foreach (KeyValuePair<int, Block> kv in m_Blocks)
            {
                foreach (Holder h in kv.Value.Inside)
                {
                    if (h.Tram != tram) continue;
                    into.Add(kv.Key);
                    break;
                }
            }
        }

        /// <summary>Every (block, tram) holding, in block order then the order they went in.</summary>
        public void HoldingsInto(List<(int block, int tram)> into)
        {
            into.Clear();
            foreach (KeyValuePair<int, Block> kv in m_Blocks)
            {
                foreach (Holder h in kv.Value.Inside) into.Add((kv.Key, h.Tram));
            }
        }

        /// <summary>
        /// A tram found inside the block without having been let in (it set off from a stop there, or the
        /// track was rebuilt round it, or an older save): it holds the block from now on, past its signal,
        /// whoever else does; it leaves the queue if it waited. Nothing when it holds it already.
        /// </summary>
        public void Occupy(int block, int tram, int end, bool passed = true)
        {
            if (!m_Blocks.TryGetValue(block, out Block b) || Holds(block, tram)) return;
            b.Waiting.RemoveAll(w => w.Tram == tram);
            b.Inside.Add(new Holder { Tram = tram, End = Math.Clamp(end, 0, b.Ends - 1), Passed = passed });
        }

        /// <summary>
        /// The hold of <paramref name="from"/> on <paramref name="block"/> goes to <paramref name="to"/>, as it
        /// was (the same tram, on its next trip from a stop inside the block). False when <paramref name="from"/>
        /// held none there or <paramref name="to"/> holds it already.
        /// </summary>
        public bool Hand(int block, int from, int to)
        {
            if (!m_Blocks.TryGetValue(block, out Block b) || from == to || Holds(block, to)) return false;
            for (int i = 0; i < b.Inside.Count; i++)
            {
                if (b.Inside[i].Tram != from) continue;
                Holder h = b.Inside[i];
                h.Tram = to;
                b.Inside[i] = h;
                b.Waiting.RemoveAll(w => w.Tram == to);
                return true;
            }

            return false;
        }

        /// <summary>Trams in the block now.</summary>
        public int Occupants(int block) => m_Blocks.TryGetValue(block, out Block b) ? b.Inside.Count : 0;

        /// <summary>Trams waiting at the block's signals now.</summary>
        public int Waiting(int block) => m_Blocks.TryGetValue(block, out Block b) ? b.Waiting.Count : 0;

        /// <summary>
        /// Whether the signal at <paramref name="end"/> shows proceed: a tram from that end holds the block
        /// and has not yet passed it. Every other time it shows stop (with the call lamp lit while a tram
        /// waits there, <see cref="IsCalled"/>).
        /// </summary>
        public bool ShowsProceed(int block, int end)
        {
            if (!m_Blocks.TryGetValue(block, out Block b)) return false;
            foreach (Holder h in b.Inside)
            {
                if (h.End == end && !h.Passed) return true;
            }

            return false;
        }

        /// <summary>Whether a tram waits at the signal at <paramref name="end"/>.</summary>
        public bool IsCalled(int block, int end)
        {
            if (!m_Blocks.TryGetValue(block, out Block b)) return false;
            foreach (Waiter w in b.Waiting)
            {
                if (w.End == end) return true;
            }

            return false;
        }

        /// <summary>The lamps of the signal at <paramref name="end"/>, in a style (a tram goes straight on into the block).</summary>
        public TramLamps LampsAt(int block, int end, TramSignalStyle style) =>
            TramSignals.LampsOf(style, ShowsProceed(block, end) ? SignalPhase.Green : SignalPhase.AllRed,
                ShowsProceed(block, end) ? TramDirections.Straight : TramDirections.None, IsCalled(block, end));

        /// <summary>Saves every block, in block order.</summary>
        public void Write(BinaryWriter w)
        {
            w.Write(Admitted);
            w.Write(m_Blocks.Count);
            foreach (KeyValuePair<int, Block> kv in m_Blocks)
            {
                Block b = kv.Value;
                w.Write(kv.Key);
                w.Write(b.Ends);
                w.Write(b.Convoy);
                w.Write(b.Nodes.Length);
                foreach (int node in b.Nodes) w.Write(node);
                w.Write(b.Inside.Count);
                foreach (Holder h in b.Inside)
                {
                    w.Write(h.Tram);
                    w.Write(h.End);
                    w.Write(h.Passed);
                }

                w.Write(b.Waiting.Count);
                foreach (Waiter q in b.Waiting)
                {
                    w.Write(q.Tram);
                    w.Write(q.End);
                    w.Write(q.Since);
                    w.Write(q.LastCall);
                }
            }
        }

        /// <summary>Reads what <see cref="Write"/> saved, replacing what there was.</summary>
        public void Read(BinaryReader r, int version)
        {
            m_Blocks.Clear();
            Admitted = r.ReadInt64();
            int count = global::OpenSquare.Core.Saving.BoundedRead.Count(r, 9, 1 << 20, "single-track blocks");
            for (int k = 0; k < count; k++)
            {
                int id = r.ReadInt32();
                var b = new Block { Ends = Math.Max(1, r.ReadInt32()), Convoy = r.ReadBoolean() };
                b.Nodes = new int[global::OpenSquare.Core.Saving.BoundedRead.Count(r, 4, 4096, "a block's ends")];
                for (int i = 0; i < b.Nodes.Length; i++) b.Nodes[i] = r.ReadInt32();
                int inside = global::OpenSquare.Core.Saving.BoundedRead.Count(r, 9, 4096, "trams in a block");
                for (int i = 0; i < inside; i++)
                {
                    b.Inside.Add(new Holder { Tram = r.ReadInt32(), End = r.ReadInt32(), Passed = r.ReadBoolean() });
                }

                int waiting = global::OpenSquare.Core.Saving.BoundedRead.Count(r, 24, 4096, "trams waiting at a block");
                for (int i = 0; i < waiting; i++)
                {
                    b.Waiting.Add(new Waiter { Tram = r.ReadInt32(), End = r.ReadInt32(), Since = r.ReadUInt64(), LastCall = r.ReadUInt64() });
                }

                m_Blocks[id] = b;
            }
        }
    }
}
