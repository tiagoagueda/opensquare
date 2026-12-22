using System.Collections.Generic;
using System.IO;
using OpenSquare.Core.Disasters;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Notifications;
using OpenSquare.Core.Shipping;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Utilities;
using OpenSquare.Simulation.Disasters;
using OpenSquare.Simulation.Utilities;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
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
    /// taken up again when each gate is made after a load.
    ///
    /// Each navigable lock also has an entity (<see cref="CanalLockSite"/>)
    /// for the shared damage model (<see cref="LockDamage"/>): a lock its own
    /// rules put out of use is hit there at
    /// <see cref="CanalLockDesign.OutOfUsePermille"/> (flood water, or the
    /// shaking), counted in the striking disaster's toll and repaired by the
    /// city's repairs; another disaster's blow puts it out of use from there.
    /// The entities are saved with their persistent ids
    /// (<see cref="WriteSites"/>). Main thread.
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

        // The lock entities by key (rebuilt from the world when one is missing).
        static readonly SortedDictionary<long, Entity> s_Sites = new SortedDictionary<long, Entity>();
        static readonly HashSet<long> s_Wanted = new HashSet<long>();

        // The earthquake disaster whose shaking last struck (its toll takes the locks it broke).
        static int s_QuakeDisaster;

        /// <summary>The lock gate of a canal's lock, or null (not navigable, no map, not yet stepped).</summary>
        public static CanalLockGate Gate(int canalId, int lockIndex) =>
            s_Gates.TryGetValue(Waterworks.LockKey(canalId, lockIndex), out CanalLockGate g) ? g : null;

        /// <summary>Every lock gate, by key.</summary>
        public static IReadOnlyDictionary<long, CanalLockGate> Gates => s_Gates;

        /// <summary>The damage model's entity of a canal's lock, or <see cref="Entity.Null"/> (not navigable, not yet stepped).</summary>
        public static Entity EntityOf(EntityManager em, int canalId, int lockIndex) =>
            s_Sites.TryGetValue(Waterworks.LockKey(canalId, lockIndex), out Entity e) && Valid(em, e, Waterworks.LockKey(canalId, lockIndex)) ? e : Entity.Null;

        /// <summary>
        /// Brings the gates in line with the canals, then moves them on by
        /// <paramref name="seconds"/>; a new <paramref name="day"/> rolls their
        /// day's counts over. <paramref name="seed"/> is the world's, for the
        /// earthquakes' draws. With <paramref name="em"/>, the locks' entities
        /// are kept too and their damage handed to the shared damage model.
        /// </summary>
        public static void Step(float seconds, long day, uint seed, EntityManager? em = null)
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
            if (em.HasValue)
            {
                SyncSites(em.Value, works);
                Report(em.Value, works);
            }

            bool newDay = s_Day != long.MinValue && day != s_Day;
            s_Day = day;
            if (newDay) works.NewLockDay();

            // What each canal's source can give its lockings, filling the water its pounds hold for them (#842).
            works.SetLockSupply(SupplyOf);
            works.FillLockStores(seconds);

            // In key order (a sorted dictionary), so locks sharing a canal's water take it in the same order after a load.
            foreach (KeyValuePair<long, CanalLockGate> kv in s_Gates)
            {
                long key = kv.Key;
                CanalLockGate gate = kv.Value;
                int canal = Waterworks.LockCanal(key), index = Waterworks.LockIndex(key);
                if (newDay) gate.NewDay();
                int before = gate.LockingsToday;
                gate.Step(seconds, id => traffic.HeadsFor(id, key), n => works.DrawLockWater(canal, index, n));
                gate.WaterWaitSeconds = gate.WaitingForWater ? works.LockWaterWaitS(canal, index, 1) : 0f;

                // Each locking draws a chamber of water from the upper pound (#842): into the canal's water account.
                int done = gate.LockingsToday - before;
                if (done > 0) works.RecordLockings(canal, index, done);
            }

            // A shortage told once.
            if (em.HasValue) NoticeShortages(em.Value, works);
        }

        /// <summary>
        /// What the water a navigable canal fills from can give it, m³/s: a
        /// river what it can spare above its minimum flow at the canal's mouth;
        /// NaN (no limit) for a lake or the sea, or with no rivers worked out.
        /// </summary>
        static double SupplyOf(WaterCanal c)
        {
            RiverFlow flow = RiverFlowSession.Current;
            if (flow == null || c.Xs == null || c.Xs.Length == 0) return double.NaN;
            int reach = flow.ReachAt(c.Xs[0], c.Zs[0], RiverIntakes.SiteReachM);
            if (reach < 0) return double.NaN;
            RiverReach r = flow.Reach(reach);
            return Waterworks.RiverSpareM3s(r.InflowM3s, r.TakenM3s, r.YearlyMeanM3s, UtilityRules.Current.Rivers.MinimumFlowPermille);
        }

        /// <summary>Tells the player once when a canal's lockings use more water than its source gives (#842), and again only after it had enough.</summary>
        static void NoticeShortages(EntityManager em, Waterworks works)
        {
            foreach (WaterCanal c in works.Canals)
            {
                if (!c.Navigable) continue;
                bool shortNow = Waterworks.IsShort(c);
                if (shortNow == c.ShortNoticed) continue;
                c.ShortNoticed = shortNow;
                if (!shortNow) continue;
                var where = new float3(c.Xs[0], 0f, c.Zs[0]);
                NotificationFeed.Post(DisasterDamage.Clock(em).CalendarMs, NotificationArea.Utilities, Importance.Warning, Translations.T("Canal short of water"),
                    // TRANSLATORS: A text in the canal lock session. {0} is a value; {1} is a volume; {2} is a volume
                    Translations.T("The locks of canal {0} use {1} a day, and the water it fills from gives {2} a day: its pounds run low and boats are delayed at its locks until they fill again. Fewer lockings, or a canal from a larger river, would do.",
                        c.Id, Core.Setup.DisplayUnits.Volume(Waterworks.NavigationDemandM3s(c) * 86_400d), Core.Setup.DisplayUnits.Volume(c.SupplyM3s * 86_400d)), where);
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

        static bool Valid(EntityManager em, Entity e, long key) =>
            e != Entity.Null && em.Exists(e) && em.HasComponent<CanalLockSite>(e) && em.GetComponentData<CanalLockSite>(e).Key == key;

        /// <summary>An entity for each navigable lock; those of locks gone are settled and destroyed.</summary>
        static void SyncSites(EntityManager em, Waterworks works)
        {
            s_Wanted.Clear();
            bool stale = false;
            foreach (WaterCanal c in works.Canals)
            {
                if (!c.Navigable) continue;
                for (int k = 0; k < c.Locks.Count; k++)
                {
                    if (!c.Locks[k].Navigable) continue;
                    long key = Waterworks.LockKey(c.Id, k);
                    s_Wanted.Add(key);
                    if (!stale && !(s_Sites.TryGetValue(key, out Entity e) && Valid(em, e, key))) stale = true;
                }
            }

            if (!stale && s_Sites.Count == s_Wanted.Count) return;

            // Rebuilt from the world (a load, a lock built or filled in): the ones not wanted, or twice, go.
            s_Sites.Clear();
            using (EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<CanalLockSite>()))
            using (NativeArray<Entity> entities = q.ToEntityArray(Allocator.Temp))
            using (NativeArray<CanalLockSite> sites = q.ToComponentDataArray<CanalLockSite>(Allocator.Temp))
            {
                var gone = new List<(ulong id, Entity e)>();
                for (int i = 0; i < entities.Length; i++)
                {
                    long key = sites[i].Key;
                    if (s_Wanted.Contains(key) && !s_Sites.ContainsKey(key)) s_Sites[key] = entities[i];
                    else gone.Add((PersistentIds.Of(em, entities[i]), entities[i]));
                }

                gone.Sort((a, b) => a.id.CompareTo(b.id));
                foreach ((ulong _, Entity e) in gone)
                {
                    DisasterDamage.Going(em, e);
                    em.DestroyEntity(e);
                }
            }

            // In key order, so every machine numbers them alike.
            var missing = new List<long>();
            foreach (long key in s_Wanted)
            {
                if (!s_Sites.ContainsKey(key)) missing.Add(key);
            }

            missing.Sort();
            foreach (long key in missing)
            {
                Entity e = em.CreateEntity();
                em.AddComponentData(e, new CanalLockSite { Canal = Waterworks.LockCanal(key), Index = Waterworks.LockIndex(key) });
                PersistentIds.Assign(em, e);
                s_Sites[key] = e;
            }
        }

        /// <summary>
        /// Hands the locks the waterworks put out of use (flood water over
        /// their walls, the shaking) to the shared damage model, once: hit at
        /// <see cref="CanalLockDesign.OutOfUsePermille"/>, counted in the
        /// striking flood's or earthquake's toll. A lock already out of use
        /// there is not hit again; one another disaster's blow wrecked
        /// (<see cref="CanalLockDamage.Struck"/>) was counted by that blow.
        /// </summary>
        static void Report(EntityManager em, Waterworks works)
        {
            foreach (KeyValuePair<long, Entity> kv in s_Sites)
            {
                CanalLock l = works.Lock(Waterworks.LockCanal(kv.Key), Waterworks.LockIndex(kv.Key));
                if (l == null || (l.Damage != CanalLockDamage.Flood && l.Damage != CanalLockDamage.Shaking)) continue;
                DamageRecord r = DisasterDamage.RecordOf(em, kv.Value);
                if (r != null && r.Closed) continue;
                bool flood = l.Damage == CanalLockDamage.Flood;
                DisasterHazard cause = flood ? DisasterHazard.Water : DisasterHazard.Shaking;
                int disasterId = flood ? FloodDisaster() : s_QuakeDisaster;
                DamageOutcome o = DisasterDamage.Hit(em, kv.Value, CanalLockDesign.OutOfUsePermille, cause, disasterId, raise: true);
                if (!o.Worse || disasterId <= 0) continue;
                DisasterScheduler scheduler = DisasterSession.Scheduler;
                Disaster d = scheduler?.Get(disasterId);
                if (d != null) scheduler.Report(d, o.Toll, DisasterDamage.Clock(em).CalendarMs);
            }
        }

        /// <summary>The flood striking whose toll a drowned lock goes to (the oldest river flood, coastal flood or dam break under way), or 0.</summary>
        static int FloodDisaster()
        {
            DisasterScheduler s = DisasterSession.Scheduler;
            if (s == null) return 0;
            int best = 0;
            foreach (Disaster d in s.Active)
            {
                if (d.KindId != DisasterIds.RiverFlood && d.KindId != DisasterIds.CoastalFlood && d.KindId != DisasterIds.DamBreak) continue;
                if (d.Phase != DisasterPhase.Impact && d.Phase != DisasterPhase.Aftermath) continue;
                if (best == 0 || d.Id < best) best = d.Id;
            }

            return best;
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
            s_QuakeDisaster = (int)(quake.IsAftershock ? quake.MainShockId : quake.Id);
            works.ShakeLocks((x, z) => quake.At(x, z).PgaG, s_Seed, quake.Id);
        }

        /// <summary>
        /// A lock was placed by hand at <paramref name="index"/> of a canal
        /// (<paramref name="added"/>), or the one there taken out (M13 wave 6):
        /// the later locks' indices move by one, so their gates (with their
        /// queues and counts) and their entities (with their damage records)
        /// follow them to their new keys; a lock taken out has its gate and
        /// entity go. The gates are made again at the next step.
        /// </summary>
        public static void Renumber(EntityManager em, int canalId, int index, bool added)
        {
            int delta = added ? 1 : -1;
            long Moved(long key) => Waterworks.LockKey(canalId, Waterworks.LockIndex(key) + delta);
            bool Ours(long key) => Waterworks.LockCanal(key) == canalId && Waterworks.LockIndex(key) >= index;

            // The gates: kept as read from a save, under their new keys, and taken up when each is made again.
            var gates = new List<KeyValuePair<long, CanalLockGate>>();
            foreach (KeyValuePair<long, CanalLockGate> kv in s_Gates)
            {
                if (Ours(kv.Key)) gates.Add(kv);
            }

            var pending = new List<KeyValuePair<long, CanalLockGate>>();
            foreach (KeyValuePair<long, CanalLockGate> kv in s_Pending)
            {
                if (Ours(kv.Key)) pending.Add(kv);
            }

            foreach (KeyValuePair<long, CanalLockGate> kv in gates)
            {
                s_Gates.Remove(kv.Key);
                ShippingSession.Traffic.SetGate(kv.Key, null);
            }

            foreach (KeyValuePair<long, CanalLockGate> kv in pending) s_Pending.Remove(kv.Key);
            gates.AddRange(pending);
            foreach (KeyValuePair<long, CanalLockGate> kv in gates)
            {
                if (!added && Waterworks.LockIndex(kv.Key) == index) continue;   // the lock taken out
                s_Pending[Moved(kv.Key)] = kv.Value;
            }

            // The entities: the one of a lock taken out goes (its record settled), the later ones take their new index.
            using (EntityQuery q = em.CreateEntityQuery(ComponentType.ReadWrite<CanalLockSite>()))
            using (NativeArray<Entity> entities = q.ToEntityArray(Allocator.Temp))
            {
                var gone = new List<(ulong id, Entity e)>();
                foreach (Entity e in entities)
                {
                    CanalLockSite site = em.GetComponentData<CanalLockSite>(e);
                    if (site.Canal != canalId || site.Index < index) continue;
                    if (!added && site.Index == index)
                    {
                        gone.Add((PersistentIds.Of(em, e), e));
                        continue;
                    }

                    site.Index += delta;
                    em.SetComponentData(e, site);
                }

                gone.Sort((a, b) => a.id.CompareTo(b.id));
                foreach ((ulong _, Entity e) in gone)
                {
                    DisasterDamage.Going(em, e);
                    em.DestroyEntity(e);
                }
            }

            s_Sites.Clear();   // rebuilt from the world at the next step
            s_Checked.Remove(canalId);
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

        /// <summary>Writes the locks' entities (persistent id, canal, lock), in persistent-id order.</summary>
        public static void WriteSites(SaveWriter w)
        {
            List<Entity> owned = w.Owned(ComponentType.ReadOnly<CanalLockSite>());
            w.Out.Write(owned.Count);
            foreach (Entity e in owned)
            {
                CanalLockSite site = w.EntityManager.GetComponentData<CanalLockSite>(e);
                w.WriteOwned(e);
                w.Out.Write(site.Canal);
                w.Out.Write(site.Index);
            }
        }

        /// <summary>Reads what <see cref="WriteSites"/> wrote: the entities exist (with their ids); they get their lock back.</summary>
        public static void ReadSites(SaveReader r)
        {
            s_Sites.Clear();
            int count = r.ReadCount(16, what: "the canal locks' sites");
            for (int k = 0; k < count; k++)
            {
                Entity e = r.ReadEntity();
                var site = new CanalLockSite { Canal = r.In.ReadInt32(), Index = r.In.ReadInt32() };
                if (e != Entity.Null) r.EntityManager.AddComponentData(e, site);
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
            s_Sites.Clear();
            s_Wanted.Clear();
            s_QuakeDisaster = 0;
        }
    }
}
