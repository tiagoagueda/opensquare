using System;
using System.Collections.Generic;
using System.IO;

namespace OpenSquare.Core.Traffic
{
    /// <summary>
    /// The waits on each road into a junction, hour by hour over the last
    /// <see cref="Days"/> days (issue #411): the junction card's chart. Fed from
    /// <see cref="ApproachWaits.Drain"/> as vehicles come through, each into the
    /// calendar hour they came in; an hour falls out of the window
    /// <see cref="Hours"/> later, and a road quiet for the whole window takes no
    /// room. Exact (ticks and counts, no blending), deterministic, and saved with
    /// the game, so the chart is there after a load. Keyed by a junction and a
    /// road into it.
    /// </summary>
    public sealed class WaitHistory<TKey> where TKey : IEquatable<TKey>
    {
        /// <summary>How many days are kept.</summary>
        public const int Days = 3;

        /// <summary>How many hours are kept: the chart's columns.</summary>
        public const int Hours = Days * 24;

        /// <summary>One road into a junction: its wait in ticks and vehicles through in each hour of the window, by calendar hour modulo <see cref="Hours"/>.</summary>
        public sealed class Approach
        {
            public readonly long[] Ticks = new long[Hours];
            public readonly int[] Vehicles = new int[Hours];

            /// <summary>The last calendar hour anyone came through.</summary>
            public long LastHour;
        }

        readonly Dictionary<(TKey junction, TKey road), Approach> m_Approaches = new Dictionary<(TKey junction, TKey road), Approach>();

        /// <summary>The newest calendar hour (since the calendar's start), long.MinValue before anyone came through.</summary>
        public long NewestHour { get; private set; } = long.MinValue;

        /// <summary>Changes whenever an hour closes or roads are forgotten, for views.</summary>
        public uint Revision { get; private set; }

        public IReadOnlyDictionary<(TKey junction, TKey road), Approach> Approaches => m_Approaches;

        static int Slot(long calendarHour) => (int)(((calendarHour % Hours) + Hours) % Hours);

        /// <summary>
        /// Moves the window on to <paramref name="calendarHour"/>: the hours it
        /// passes start empty, and a road nobody came along for the whole window is
        /// forgotten. An hour before the newest is ignored.
        /// </summary>
        public void Advance(long calendarHour)
        {
            if (NewestHour == long.MinValue)
            {
                NewestHour = calendarHour;
                return;
            }

            if (calendarHour <= NewestHour) return;
            long steps = Math.Min(calendarHour - NewestHour, Hours);
            var quiet = new List<(TKey, TKey)>();
            foreach (KeyValuePair<(TKey junction, TKey road), Approach> kv in m_Approaches)
            {
                for (long h = calendarHour - steps + 1; h <= calendarHour; h++)
                {
                    int slot = Slot(h);
                    kv.Value.Ticks[slot] = 0;
                    kv.Value.Vehicles[slot] = 0;
                }

                if (calendarHour - kv.Value.LastHour >= Hours) quiet.Add(kv.Key);
            }

            foreach ((TKey, TKey) key in quiet) m_Approaches.Remove(key);
            NewestHour = calendarHour;
            Revision++;
        }

        /// <summary>
        /// Notes <paramref name="vehicles"/> let through from <paramref name="road"/> at
        /// <paramref name="junction"/> in <paramref name="calendarHour"/>, after waiting
        /// <paramref name="ticks"/> between them. Moves the window on first; an hour older
        /// than the newest counts in the newest.
        /// </summary>
        public void Add(TKey junction, TKey road, long calendarHour, long ticks, int vehicles)
        {
            if (vehicles <= 0) return;
            Advance(calendarHour);
            if (!m_Approaches.TryGetValue((junction, road), out Approach a)) m_Approaches[(junction, road)] = a = new Approach();
            int slot = Slot(NewestHour);
            a.Ticks[slot] += Math.Max(0, ticks);
            a.Vehicles[slot] += vehicles;
            a.LastHour = NewestHour;
        }

        /// <summary>Whether anyone came along <paramref name="road"/> to <paramref name="junction"/> in the window.</summary>
        public bool Has(TKey junction, TKey road) => m_Approaches.ContainsKey((junction, road));

        /// <summary>
        /// The road's hours, oldest first and ending with the newest hour (<see cref="Hours"/>
        /// each): the mean wait in seconds, NaN in an hour nobody came through, and the
        /// vehicles through. False, with nothing filled, for a road nobody came along.
        /// </summary>
        public bool Series(TKey junction, TKey road, double[] meanSeconds, int[] vehicles)
        {
            if (!m_Approaches.TryGetValue((junction, road), out Approach a)) return false;
            for (int i = 0; i < Hours; i++)
            {
                int slot = Slot(NewestHour - (Hours - 1) + i);
                int n = a.Vehicles[slot];
                if (meanSeconds != null && i < meanSeconds.Length)
                {
                    meanSeconds[i] = n > 0 ? a.Ticks[slot] / (double)n / SimConstants.TicksPerSecond : double.NaN;
                }

                if (vehicles != null && i < vehicles.Length) vehicles[i] = n;
            }

            return true;
        }

        /// <summary>Forgets roads or junctions that are gone.</summary>
        public void Keep(Func<TKey, bool> exists)
        {
            var gone = new List<(TKey, TKey)>();
            foreach ((TKey junction, TKey road) key in m_Approaches.Keys)
            {
                if (!exists(key.junction) || !exists(key.road)) gone.Add(key);
            }

            foreach ((TKey, TKey) key in gone) m_Approaches.Remove(key);
            if (gone.Count > 0) Revision++;
        }

        public void Clear()
        {
            m_Approaches.Clear();
            NewestHour = long.MinValue;
            Revision++;
        }

        /// <summary>
        /// Writes the newest hour and each road in <paramref name="order"/> (keys of
        /// <see cref="Approaches"/>, in an order that is the same on every machine; others are
        /// left out): its junction and road by <paramref name="writeKey"/>, the last hour anyone
        /// came, then its hours with vehicles, each as hours before the newest, ticks and vehicles.
        /// </summary>
        public void Write(BinaryWriter w, IReadOnlyList<(TKey junction, TKey road)> order, Action<TKey> writeKey)
        {
            w.Write(NewestHour);
            var kept = new List<((TKey junction, TKey road) key, Approach a)>();
            foreach ((TKey junction, TKey road) key in order)
            {
                if (m_Approaches.TryGetValue(key, out Approach a)) kept.Add((key, a));
            }

            w.Write(kept.Count);
            foreach (((TKey junction, TKey road) key, Approach a) in kept)
            {
                writeKey(key.junction);
                writeKey(key.road);
                w.Write(a.LastHour);
                int hours = 0;
                for (int i = 0; i < Hours; i++)
                {
                    if (a.Vehicles[i] > 0) hours++;
                }

                w.Write((byte)hours);
                for (int ago = 0; ago < Hours; ago++)
                {
                    int slot = Slot(NewestHour - ago);
                    if (a.Vehicles[slot] <= 0) continue;
                    w.Write((byte)ago);
                    w.Write(a.Ticks[slot]);
                    w.Write(a.Vehicles[slot]);
                }
            }
        }

        /// <summary>Reads what <see cref="Write"/> wrote; a junction or road <paramref name="readKey"/> says is gone (false) is dropped.</summary>
        public void Read(BinaryReader r, Func<(bool ok, TKey key)> readKey)
        {
            Clear();
            NewestHour = r.ReadInt64();
            int count = global::OpenSquare.Core.Saving.BoundedRead.Count(r, 9, what: "the junctions' waits by hour");
            for (int i = 0; i < count; i++)
            {
                (bool junctionOk, TKey junction) = readKey();
                (bool roadOk, TKey road) = readKey();
                var a = new Approach { LastHour = r.ReadInt64() };
                int hours = r.ReadByte();
                if (hours > Hours) throw new InvalidDataException($"The save is damaged (a junction's waits have {hours} hours).");
                for (int h = 0; h < hours; h++)
                {
                    int ago = r.ReadByte();
                    long ticks = r.ReadInt64();
                    int vehicles = r.ReadInt32();
                    if (ago >= Hours || ticks < 0 || vehicles <= 0) throw new InvalidDataException("The save is damaged (a junction's wait in an hour).");
                    int slot = Slot(NewestHour - ago);
                    a.Ticks[slot] = ticks;
                    a.Vehicles[slot] = vehicles;
                }

                if (junctionOk && roadOk) m_Approaches[(junction, road)] = a;
            }
        }
    }
}
