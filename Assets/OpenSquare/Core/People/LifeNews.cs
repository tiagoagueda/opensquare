using System;
using OpenSquare.Core.Politics;

namespace OpenSquare.Core.People
{
    /// <summary>The life events the feed tells (issue #759).</summary>
    public enum LifeNewsKind
    {
        MovedIn,
        FirmOpened,
        Graduated,
    }

    /// <summary>One thing that happened and could be told, with where.</summary>
    public struct LifeNewsItem
    {
        public LifeNewsKind Kind;

        /// <summary>Calendar day it happened.</summary>
        public long Day;

        /// <summary>The household, person or firm, to sample between a day's candidates.</summary>
        public ulong Key;

        /// <summary>Moving in: how many people, and whether there are children.</summary>
        public int People;
        public bool Children;

        /// <summary>Graduating: from university, else from secondary school.</summary>
        public bool University;

        /// <summary>A new business: its industry's English name.</summary>
        public string Industry;

        public float X, Y, Z;

        /// <summary>The line's heading.</summary>
        public LocalText Title()
        {
            switch (Kind)
            {
                case LifeNewsKind.MovedIn:
                    if (People <= 1) return new LocalText("Someone new has moved to town");
                    if (Children)
                    {
                        // TRANSLATORS: A line of the citizens' news. {0} is the number of people, two or more
                        return new LocalText("A family of {0} has moved in", People);
                    }

                    // TRANSLATORS: A line of the citizens' news. {0} is the number of people, two or more
                    return new LocalText("A new household of {0} has moved in", People);
                case LifeNewsKind.FirmOpened:
                    // TRANSLATORS: A line of the citizens' news. {0} is the kind of business
                    return new LocalText("A new business has opened its doors: {0}", new LocalText(Industry ?? string.Empty));
                default:
                    return University
                        ? new LocalText("A student has graduated from university")
                        : new LocalText("A young resident has finished secondary school");
            }
        }
    }

    /// <summary>
    /// Samples the city's life events lightly (issue #759): about one line a
    /// week, however big the city, taking the kinds in turn. Output only: what
    /// it holds is not saved (the feed keeps what was told), and after a load
    /// it simply starts again. Unity-free.
    /// </summary>
    public sealed class LifeNewsTeller
    {
        /// <summary>Days between two lines: drawn between these, a week on average.</summary>
        public const int MinGapDays = 5, MaxGapDays = 9;

        /// <summary>An event waiting longer than this is old news and is never told.</summary>
        public const int KeepDays = 30;

        const int Kinds = 3;

        struct Waiting
        {
            public bool Has;
            public uint Draw;
            public LifeNewsItem Item;
        }

        readonly Waiting[] m_Waiting = new Waiting[Kinds];
        readonly long[] m_ToldDay = new long[Kinds];
        long m_LastDay, m_NextDay;

        public LifeNewsTeller() => Reset();

        public void Reset()
        {
            for (int i = 0; i < Kinds; i++)
            {
                m_Waiting[i] = default;
                m_ToldDay[i] = long.MinValue;
            }

            m_LastDay = long.MinValue;
            m_NextDay = long.MinValue;
        }

        /// <summary>Something that happened. Of each kind the newest day's is kept, one of that day's drawn by its key.</summary>
        public void Offer(in LifeNewsItem item, uint worldSeed)
        {
            int k = (int)item.Kind;
            if (k < 0 || k >= Kinds) return;
            uint draw = NewsDraw.Of(worldSeed, item.Day, item.Key);
            Waiting w = m_Waiting[k];
            if (!w.Has || item.Day > w.Item.Day || (item.Day == w.Item.Day && draw < w.Draw))
            {
                m_Waiting[k] = new Waiting { Has = true, Draw = draw, Item = item };
            }
        }

        /// <summary>The line due on <paramref name="day"/>, if one is: the waiting kind told longest ago.</summary>
        public bool TryTell(uint worldSeed, long day, out LifeNewsItem item)
        {
            item = default;
            if (day < m_LastDay) Reset(); // another, younger game
            m_LastDay = day;
            if (day < m_NextDay) return false;

            int best = -1;
            for (int i = 0; i < Kinds; i++)
            {
                if (!m_Waiting[i].Has) continue;
                if (day - m_Waiting[i].Item.Day > KeepDays)
                {
                    m_Waiting[i] = default;
                    continue;
                }

                if (best < 0 || m_ToldDay[i] < m_ToldDay[best]) best = i;
            }

            if (best < 0) return false;
            item = m_Waiting[best].Item;
            m_Waiting[best] = default;
            m_ToldDay[best] = day;
            m_NextDay = day + MinGapDays + NewsDraw.Of(worldSeed, day, 1) % (MaxGapDays - MinGapDays + 1);
            return true;
        }
    }

    /// <summary>The running game's citizens' news: the teller and the player's choice to hear it.</summary>
    public static class LifeNews
    {
        public static readonly LifeNewsTeller Teller = new LifeNewsTeller();

        /// <summary>
        /// Whether the player wants surprises and life events in the feed
        /// (Settings), set by the UI; null is yes. Only the lines: what a
        /// surprise does in the city does not depend on it.
        /// </summary>
        public static Func<bool> Wanted;

        public static bool IsWanted => Wanted == null || Wanted();
    }
}
