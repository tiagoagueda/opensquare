using System.Collections.Generic;
using System.IO;
using OpenSquare.Core.Disasters;
using OpenSquare.Core.Shipping;
using OpenSquare.Core.Terrain;
using OpenSquare.Simulation.Utilities;
using Vector2 = System.Numerics.Vector2;

namespace OpenSquare.Simulation.Shipping
{
    /// <summary>
    /// The locks of the dug canals as the boats meet them (issue #842): a
    /// <see cref="CanalLockGate"/> for each navigable lock, kept in step with
    /// the waterworks (built, filled in, damaged, repaired) and registered
    /// with <see cref="ShippingSession.Traffic"/> under the lock's node key
    /// (<see cref="Waterworks.LockKey"/>), stepped each movement tick by
    /// <see cref="ShippingSystem"/>. Earthquakes shake the locks
    /// (<see cref="OnQuake"/>); floods are checked with the waterworks' own
    /// step. Canals linked to the network before their locks were nodes (an
    /// older save) are linked again. The gates' state is saved with the
    /// boats (<see cref="ShippingSaveSection"/>, <see cref="Write"/>) and
    /// taken up again when each gate is made after a load. Main thread.
    /// </summary>
    public static class CanalLockSession
    {
        static readonly SortedDictionary<long, CanalLockGate> s_Gates = new SortedDictionary<long, CanalLockGate>();
        static readonly List<long> s_Gone = new List<long>();

        // Gates' state read from a save, taken up when each gate is made.
        static readonly SortedDictionary<long, CanalLockGate> s_Pending = new SortedDictionary<long, CanalLockGate>();
        static Waterworks s_Works;
        static WaterwayNetwork s_Net;

        // Canals already checked for lock nodes on this network (an older save's are linked again once).
        static readonly HashSet<int> s_Checked = new HashSet<int>();
        static long s_Day = long.MinValue;
        static uint s_Seed;

        /// <summary>The lock gate of a canal's lock, or null (not navigable, no map, not yet stepped).</summary>
        public static CanalLockGate Gate(int canalId, int lockIndex) =>
            s_Gates.TryGetValue(Waterworks.LockKey(canalId, lockIndex), out CanalLockGate g) ? g : null;

        /// <summary>Every lock gate, by key.</summary>
        public static IReadOnlyDictionary<long, CanalLockGate> Gates => s_Gates;

        /// <summary>
        /// Brings the gates in line with the canals, then moves them on by
        /// <paramref name="seconds"/>; a new <paramref name="day"/> rolls their
        /// day's counts over. <paramref name="seed"/> is the world's, for the
        /// earthquakes' draws.
        /// </summary>
        public static void Step(float seconds, long day, uint seed)
        {
            s_Seed = seed;
            Waterworks works = WaterworksSession.Current;
            WaterwayNetwork net = ShippingSession.HasNetwork ? ShippingSession.Network : null;
            BoatTraffic traffic = ShippingSession.Traffic;
            if (works != s_Works)
            {
                Clear();
                s_Works = works;
            }

            if (works == null || net == null) return;
            if (net != s_Net)
            {
                s_Net = net;
                s_Checked.Clear();
            }

            Sync(works, net, traffic);
            bool newDay = s_Day != long.MinValue && day != s_Day;
            s_Day = day;
            foreach (KeyValuePair<long, CanalLockGate> kv in s_Gates)
            {
                long key = kv.Key;
                if (newDay) kv.Value.NewDay();
                kv.Value.Step(seconds, id => traffic.HeadsFor(id, key));
            }
        }

        /// <summary>A gate for each navigable lock, made again when the lock changed; the canals not yet cut at their locks linked again.</summary>
        static void Sync(Waterworks works, WaterwayNetwork net, BoatTraffic traffic)
        {
            s_Gone.Clear();
            s_Gone.AddRange(s_Gates.Keys);
            foreach (WaterCanal c in works.Canals)
            {
                if (!c.Navigable) continue;
                bool check = c.Open && s_Checked.Add(c.Id), needs = false, linked = true;
                for (int k = 0; k < c.Locks.Count; k++)
                {
                    CanalLock l = c.Locks[k];
                    if (!l.Navigable) continue;
                    long key = Waterworks.LockKey(c.Id, k);
                    s_Gone.Remove(key);
                    if (check && !needs && l.Along > 0f && l.Along < c.LengthM)
                    {
                        needs = true;
                        linked = net.FindNode(key) >= 0;
                    }

                    s_Gates.TryGetValue(key, out CanalLockGate had);
                    if (had != null && had.Damaged == l.Damaged && had.Chambers == l.Chambers && had.RiseM == l.RiseM)
                    {
                        if (traffic.Gate(key) != had) traffic.SetGate(key, had);   // the boats were cleared (a load)
                        continue;
                    }

                    CanalLockGate gate = Make(c, l, key);
                    if (had == null && s_Pending.TryGetValue(key, out CanalLockGate loaded))
                    {
                        had = loaded;
                        s_Pending.Remove(key);
                    }

                    gate.TakeOver(had);
                    s_Gates[key] = gate;
                    traffic.SetGate(key, gate);
                }

                // A canal linked before its locks were nodes (an older save): cut it at its locks now.
                if (needs && !linked) Waterworks.LinkToShipping(net, c);
            }

            foreach (long key in s_Gone)
            {
                s_Gates.Remove(key);
                traffic.SetGate(key, null);
            }
        }

        static CanalLockGate Make(WaterCanal c, CanalLock l, long key)
        {
            (float dx, float dz) = Waterworks.HeadingAt(c.Xs, c.Zs, l.Along);
            bool ahead = Waterworks.UpperAhead(c, l);
            float width = CanalLockDesign.ChamberWidthM(Waterworks.WidthAt(c, l.Along));
            return new CanalLockGate(key)
            {
                Position = new Vector2(l.X, l.Z),
                UpperWay = ahead ? new Vector2(dx, dz) : new Vector2(-dx, -dz),
                RiseM = l.RiseM,
                Chambers = l.Chambers,
                ChamberWidthM = width,
                ChamberLengthM = CanalLockDesign.ChamberLengthM(width),
                Damaged = l.Damaged,
                MaxBoats = CanalLockDesign.MaxBoatsPerLocking,
                Seconds = CanalLockDesign.PassageSeconds(l.RiseM, l.Chambers),
            };
        }

        /// <summary>An earthquake struck (<see cref="Earthquakes.Happened"/>): the locks are shaken by its ground motion.</summary>
        public static void OnQuake(Earthquake quake)
        {
            Waterworks works = WaterworksSession.Current;
            if (quake == null || works == null) return;
            works.ShakeLocks((x, z) => quake.At(x, z).PgaG, s_Seed, quake.Id);
        }

        /// <summary>Writes every gate's state by key (those read and not yet made again too).</summary>
        public static void Write(BinaryWriter w)
        {
            var all = new SortedDictionary<long, CanalLockGate>(s_Pending);
            foreach (KeyValuePair<long, CanalLockGate> kv in s_Gates) all[kv.Key] = kv.Value;
            w.Write(all.Count);
            foreach (KeyValuePair<long, CanalLockGate> kv in all)
            {
                w.Write(kv.Key);
                kv.Value.Write(w);
            }
        }

        /// <summary>Reads what <see cref="Write"/> wrote; each gate takes its state up when it is made.</summary>
        public static void Read(BinaryReader r)
        {
            ReadNone();
            int count = Core.Saving.BoundedRead.Count(r, 40, what: "the canal locks");
            for (int k = 0; k < count; k++)
            {
                long key = r.ReadInt64();
                s_Pending[key] = CanalLockGate.Read(r, key);
            }
        }

        /// <summary>A save without the locks' state: they start idle.</summary>
        public static void ReadNone()
        {
            Clear();
            s_Pending.Clear();
        }

        /// <summary>No gates (a new map, tests); they come back at the next step.</summary>
        public static void Clear()
        {
            foreach (long key in s_Gates.Keys) ShippingSession.Traffic.SetGate(key, null);
            s_Gates.Clear();
            s_Works = null;
            s_Net = null;
            s_Checked.Clear();
            s_Day = long.MinValue;
        }

        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            s_Gates.Clear();
            s_Pending.Clear();
            s_Works = null;
            s_Net = null;
            s_Checked.Clear();
            s_Day = long.MinValue;
            s_Seed = 0;
        }
    }
}
