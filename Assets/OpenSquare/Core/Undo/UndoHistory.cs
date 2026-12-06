using System.Collections.Generic;
using OpenSquare.Core.Localization;

namespace OpenSquare.Core.Undo
{
    /// <summary>What an undo takes back (issue #484).</summary>
    public enum UndoKind : byte
    {
        /// <summary>A road, street or track drawn with the road tool.</summary>
        Road = 0,

        /// <summary>A grid of streets (the grid tool).</summary>
        StreetGrid = 1,

        /// <summary>Zoning painted or laid over an area.</summary>
        Zoning = 2,

        /// <summary>Props and trees placed by hand.</summary>
        Props = 3,

        /// <summary>A public service building.</summary>
        ServiceBuilding = 4,
    }

    /// <summary>
    /// One thing the player built that can still be undone: what it was, how
    /// many pieces, when (calendar ms), what it cost and the command that
    /// takes it back (<typeparamref name="T"/>; the game's is an undo command).
    /// </summary>
    public sealed class UndoEntry<T>
    {
        public readonly UndoKind Kind;

        /// <summary>Pieces made: road segments, zone cells, props; 1 for a building.</summary>
        public readonly int Count;

        /// <summary>The calendar millisecond it was built.</summary>
        public readonly long BuiltMs;

        /// <summary>What it cost, cents: what undoing it gives back (0 for what is free, as zoning).</summary>
        public readonly long CostCents;

        /// <summary>The command that takes it back.</summary>
        public readonly T Inverse;

        public UndoEntry(UndoKind kind, int count, long builtMs, long costCents, T inverse)
        {
            Kind = kind;
            Count = count;
            BuiltMs = builtMs;
            CostCents = costCents;
            Inverse = inverse;
        }

        /// <summary>What it is, for the undo button's tooltip (translated).</summary>
        public string Describe() => UndoText.What(Kind, Count);
    }

    /// <summary>
    /// One player's undo stack (issue #484): the newest of what they built
    /// last, only while it is still inside the window (the full-refund window
    /// of the road rules, a day of game time at first). Older entries fall off
    /// as time passes, and the oldest when more than <see cref="Capacity"/>
    /// are kept. Time going back (a load of an earlier save) empties it.
    /// Plain data, so it is tested without the game.
    /// </summary>
    public sealed class UndoHistory<T>
    {
        /// <summary>The most entries kept, as the land-use plan tool's undo.</summary>
        public const int DefaultCapacity = 32;

        readonly List<UndoEntry<T>> m_Entries = new List<UndoEntry<T>>();

        public UndoHistory(int capacity = DefaultCapacity) => Capacity = capacity < 1 ? 1 : capacity;

        public int Capacity { get; }

        /// <summary>Whether something built at <paramref name="builtMs"/> can still be undone at <paramref name="nowMs"/>.</summary>
        public static bool InWindow(long builtMs, long nowMs, long windowMs) => nowMs >= builtMs && nowMs - builtMs < windowMs;

        /// <summary>Adds what was just built, on top.</summary>
        public void Push(UndoEntry<T> entry)
        {
            if (entry == null)
            {
                return;
            }

            m_Entries.Add(entry);
            while (m_Entries.Count > Capacity)
            {
                m_Entries.RemoveAt(0);
            }
        }

        /// <summary>The newest entry that can still be undone, or null; entries past the window are dropped.</summary>
        public UndoEntry<T> Peek(long nowMs, long windowMs)
        {
            Prune(nowMs, windowMs);
            return m_Entries.Count == 0 ? null : m_Entries[m_Entries.Count - 1];
        }

        /// <summary>Takes the newest entry that can still be undone off the stack, or null.</summary>
        public UndoEntry<T> Take(long nowMs, long windowMs)
        {
            UndoEntry<T> top = Peek(nowMs, windowMs);
            if (top != null)
            {
                m_Entries.RemoveAt(m_Entries.Count - 1);
            }

            return top;
        }

        /// <summary>How many entries can still be undone.</summary>
        public int Count(long nowMs, long windowMs)
        {
            Prune(nowMs, windowMs);
            return m_Entries.Count;
        }

        public void Clear() => m_Entries.Clear();

        void Prune(long nowMs, long windowMs)
        {
            // Built later than now: the game went back in time (a load), so nothing here is ours any more.
            foreach (UndoEntry<T> e in m_Entries)
            {
                if (e.BuiltMs > nowMs)
                {
                    m_Entries.Clear();
                    return;
                }
            }

            // Entries are in the order they were built: the old ones are at the bottom.
            m_Entries.RemoveAll(e => !InWindow(e.BuiltMs, nowMs, windowMs));
        }
    }

    /// <summary>The words and pictograms of undo (issue #484).</summary>
    public static class UndoText
    {
        /// <summary>What an entry is, translated: "the road", "12 props".</summary>
        public static string What(UndoKind kind, int count)
        {
            switch (kind)
            {
                case UndoKind.Road: return Translations.T("the road");
                case UndoKind.StreetGrid: return Translations.T("the street grid");
                case UndoKind.Zoning: return Translations.T("the zoning");
                case UndoKind.Props: return Translations.N(count, "{0} prop", "{0} props");
                case UndoKind.ServiceBuilding: return Translations.T("the public building");
                default: return Translations.T("the last thing built");
            }
        }

        /// <summary>The Lucide pictogram of an entry.</summary>
        public static string Icon(UndoKind kind)
        {
            switch (kind)
            {
                case UndoKind.Road: return "route";
                case UndoKind.StreetGrid: return "grid-3x3";
                case UndoKind.Zoning: return "layout-grid";
                case UndoKind.Props: return "trees";
                case UndoKind.ServiceBuilding: return "building-2";
                default: return "undo-2";
            }
        }
    }
}
