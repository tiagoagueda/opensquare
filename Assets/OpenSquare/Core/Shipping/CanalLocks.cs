using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;

namespace OpenSquare.Core.Shipping
{
    /// <summary>
    /// A gate a boat passes as a node of the network (issue #842, a canal
    /// lock): besides letting boats through in turn, it takes time, which
    /// routing counts. <see cref="PassageSeconds"/> is +∞ while it is out of
    /// use (no route goes through it).
    /// </summary>
    public interface IBoatLock : IBoatGate
    {
        /// <summary>One passage, seconds; +∞ while nothing passes.</summary>
        float PassageSeconds { get; }
    }

    /// <summary>What routing asks of the locks on the network, by their nodes' keys (<see cref="WaterwayNode.Key"/>).</summary>
    public interface IBoatLocks
    {
        /// <summary>The passage time of the lock at a node of this key, seconds; NaN when no lock is there, +∞ when it is out of use.</summary>
        float LockSeconds(long key);
    }

    /// <summary>
    /// A canal lock as the boats meet it (issue #842). Boats stop short of it
    /// and ask to pass (<see cref="BoatTraffic"/>); they queue in the order
    /// they came. When the chamber is free, it takes the first boat in the
    /// queue and every other from the same side behind it that still fits
    /// (their lengths within the chamber, at most
    /// <see cref="MaxBoats"/>), turns the chamber to their side first if its
    /// water stands at the other level (a locking with no boat), then works
    /// the locking (<see cref="Seconds"/>), raising or lowering them; then
    /// they sail out and on. A staircase works as one lock, its chambers one
    /// after the other. Out of use (<see cref="Damaged"/>), it lets no boat
    /// through. Moved on by <see cref="Step"/>. Deterministic; its state
    /// (the chamber, the locking under way, the queue, the day's counts) is
    /// saved by <see cref="Write"/>.
    /// </summary>
    public sealed class CanalLockGate : IBoatLock
    {
        /// <summary>Its node's key on the network.</summary>
        public readonly long Key;

        /// <summary>Where it stands, and the way to its upper water (a unit vector).</summary>
        public Vector2 Position, UpperWay;

        public float RiseM;
        public int Chambers = 1;
        public float ChamberLengthM = 60f, ChamberWidthM = 10f;

        /// <summary>Out of use: no boat passes.</summary>
        public bool Damaged;

        /// <summary>Most boats in one locking.</summary>
        public int MaxBoats = 8;

        /// <summary>One locking, seconds.</summary>
        public float Seconds = 600f;

        /// <summary>Whether the chamber's water stands at the upper level now.</summary>
        public bool ChamberUp { get; private set; }

        /// <summary>Filling or emptying now (every gate shut).</summary>
        public bool Working { get; private set; }

        /// <summary>Seconds left of the locking under way.</summary>
        public float LeftSeconds { get; private set; }

        /// <summary>Lockings since <see cref="NewDay"/>, with and without boats (each lets a chamber of water down); and boats passed.</summary>
        public int LockingsToday { get; private set; }
        public int BoatsToday { get; private set; }

        /// <summary>Lockings and boats in the day before.</summary>
        public int LockingsYesterday { get; private set; }
        public int BoatsYesterday { get; private set; }

        readonly List<(int boat, float length, bool fromUpper)> m_Queue = new List<(int, float, bool)>();
        readonly List<int> m_Batch = new List<int>();
        readonly List<int> m_Through = new List<int>();
        bool m_Turning;

        public CanalLockGate(long key) => Key = key;

        public float OpenClearance => float.PositiveInfinity;

        public float PassageSeconds => Damaged ? float.PositiveInfinity : Seconds + Math.Max(0f, WaterWaitSeconds);

        /// <summary>
        /// Waiting for water (#842): boats are queued and the chamber free, but
        /// the canal has not the water for the next locking yet. Set by
        /// <see cref="Step"/>.
        /// </summary>
        public bool WaitingForWater { get; private set; }

        /// <summary>
        /// While <see cref="WaitingForWater"/>, about how long until the canal
        /// has the water, seconds (set by whoever keeps the water); routes count
        /// it with <see cref="PassageSeconds"/>. 0 otherwise.
        /// </summary>
        public float WaterWaitSeconds;

        /// <summary>Boats waiting their turn (not yet in a locking).</summary>
        public int Waiting => m_Queue.Count;

        /// <summary>Boats in the locking under way, or let out and not yet through.</summary>
        public int InChamber => m_Batch.Count + m_Through.Count;

        /// <summary>Whether a boat is on its upper side.</summary>
        public bool OnUpperSide(Vector2 at) => Vector2.Dot(at - Position, UpperWay) > 0f;

        public bool RequestPassage(long key, Boat boat)
        {
            if (boat == null) return false;
            if (m_Through.Contains(boat.Id)) return true;
            if (Damaged || m_Batch.Contains(boat.Id)) return false;
            foreach ((int id, float _, bool _) in m_Queue)
            {
                if (id == boat.Id) return false;
            }

            m_Queue.Add((boat.Id, boat.Type?.LengthM ?? 0f, OnUpperSide(boat.Position)));
            return false;
        }

        public void Passed(long key, Boat boat)
        {
            if (boat == null) return;
            if (m_Through.Remove(boat.Id)) BoatsToday++;
        }

        /// <summary>
        /// Moves it on by <paramref name="seconds"/>. <paramref name="waits"/>
        /// says whether a boat (by id) is still waiting for this lock; boats
        /// that are not (gone, or sent another way) leave the queue.
        /// <paramref name="water"/> (#842), asked before a locking starts with
        /// the lockings it will make (2 when the chamber must be turned first),
        /// draws their water and says whether there was enough; without it the
        /// lock waits (<see cref="WaitingForWater"/>). Null: water enough.
        /// </summary>
        public void Step(float seconds, Func<int, bool> waits = null, Func<int, bool> water = null)
        {
            WaitingForWater = false;
            if (waits != null)
            {
                m_Queue.RemoveAll(q => !waits(q.boat));
                m_Through.RemoveAll(b => !waits(b));
                m_Batch.RemoveAll(b => !waits(b));
            }

            if (Working)
            {
                LeftSeconds -= seconds;
                if (LeftSeconds > 0f) return;
                Working = false;
                LeftSeconds = 0f;
                ChamberUp = !ChamberUp;
                LockingsToday++;
                if (m_Turning)
                {
                    // Turned to the boats' side: now their own locking.
                    m_Turning = false;
                    Working = true;
                    LeftSeconds = Seconds;
                    return;
                }

                m_Through.AddRange(m_Batch);
                m_Batch.Clear();
                return;
            }

            // The chamber must be empty of boats before the next locking.
            if (Damaged || m_Through.Count > 0 || m_Queue.Count == 0) return;
            bool fromUpper = m_Queue[0].fromUpper;
            bool turning = ChamberUp != fromUpper;
            if (water != null && !water(turning ? 2 : 1))
            {
                WaitingForWater = true;
                return;
            }

            float room = ChamberLengthM;
            for (int k = 0; k < m_Queue.Count && m_Batch.Count < Math.Max(1, MaxBoats); k++)
            {
                (int boat, float length, bool upper) = m_Queue[k];
                if (upper != fromUpper) continue;
                if (m_Batch.Count > 0 && length > room) continue;
                m_Batch.Add(boat);
                room -= Math.Max(1f, length);
                m_Queue.RemoveAt(k);
                k--;
            }

            Working = true;
            m_Turning = turning;
            LeftSeconds = Seconds;
        }

        /// <summary>A new day: today's counts become yesterday's.</summary>
        public void NewDay()
        {
            LockingsYesterday = LockingsToday;
            BoatsYesterday = BoatsToday;
            LockingsToday = 0;
            BoatsToday = 0;
        }

        /// <summary>Writes its state: the chamber, the locking under way, the day's counts, the queue, the locking's boats and those let out.</summary>
        public void Write(BinaryWriter w)
        {
            w.Write(ChamberUp);
            w.Write(Working);
            w.Write(m_Turning);
            w.Write(LeftSeconds);
            w.Write(LockingsToday);
            w.Write(BoatsToday);
            w.Write(LockingsYesterday);
            w.Write(BoatsYesterday);
            w.Write(m_Queue.Count);
            foreach ((int boat, float length, bool fromUpper) in m_Queue)
            {
                w.Write(boat);
                w.Write(length);
                w.Write(fromUpper);
            }

            w.Write(m_Batch.Count);
            foreach (int b in m_Batch) w.Write(b);
            w.Write(m_Through.Count);
            foreach (int b in m_Through) w.Write(b);
        }

        /// <summary>Reads what <see cref="Write"/> wrote into a gate of this key (its figures are set again by whoever registers it).</summary>
        public static CanalLockGate Read(BinaryReader r, long key)
        {
            var g = new CanalLockGate(key)
            {
                ChamberUp = r.ReadBoolean(),
                Working = r.ReadBoolean(),
            };

            g.m_Turning = r.ReadBoolean();
            g.LeftSeconds = r.ReadSingle();
            g.LockingsToday = r.ReadInt32();
            g.BoatsToday = r.ReadInt32();
            g.LockingsYesterday = r.ReadInt32();
            g.BoatsYesterday = r.ReadInt32();
            int queue = global::OpenSquare.Core.Saving.BoundedRead.Count(r, 9, what: "a canal lock's queue");
            for (int k = 0; k < queue; k++) g.m_Queue.Add((r.ReadInt32(), r.ReadSingle(), r.ReadBoolean()));
            int batch = global::OpenSquare.Core.Saving.BoundedRead.Count(r, 4, what: "a canal lock's chamber");
            for (int k = 0; k < batch; k++) g.m_Batch.Add(r.ReadInt32());
            int through = global::OpenSquare.Core.Saving.BoundedRead.Count(r, 4, what: "a canal lock's boats let out");
            for (int k = 0; k < through; k++) g.m_Through.Add(r.ReadInt32());
            return g;
        }

        /// <summary>Takes over the state of the gate it replaces (its counts and its chamber), when the lock is set up again.</summary>
        public void TakeOver(CanalLockGate old)
        {
            if (old == null) return;
            ChamberUp = old.ChamberUp;
            Working = old.Working;
            LeftSeconds = old.LeftSeconds;
            m_Turning = old.m_Turning;
            LockingsToday = old.LockingsToday;
            BoatsToday = old.BoatsToday;
            LockingsYesterday = old.LockingsYesterday;
            BoatsYesterday = old.BoatsYesterday;
            m_Queue.AddRange(old.m_Queue);
            m_Batch.AddRange(old.m_Batch);
            m_Through.AddRange(old.m_Through);
        }
    }
}
