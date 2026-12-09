using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Terrain
{
    /// <summary>
    /// The figures of a canal lock as built and worked (issue #842): its
    /// chamber, how long a locking takes, how many boats it takes at once.
    /// Round figures from typical practice.
    /// </summary>
    public static class CanalLockDesign
    {
        /// <summary>Shortest and longest chamber, metres; a chamber is about this many times as long as it is wide.</summary>
        public const float MinChamberLengthM = 25f, MaxChamberLengthM = 190f, ChamberLengthPerWidth = 6f;

        /// <summary>A locking: boats in and out, each pair of gates worked, and filling or emptying a metre of rise, seconds.</summary>
        public const float BoatsInOutS = 180f, GatesS = 240f, FillSPerM = 60f;

        /// <summary>Most boats in one locking.</summary>
        public const int MaxBoatsPerLocking = 8;

        /// <summary>The walls stand this far above the upper water, metres; a lock-keeper's cottage, width, depth and height.</summary>
        public const float WallFreeboardM = 1f, CottageWidthM = 7f, CottageDepthM = 6f, CottageHeightM = 5.5f;

        /// <summary>Flood water over its walls this long, or this deep, puts a lock out of use.</summary>
        public const double FloodDamageS = 3_600;
        public const float FloodDamageM = 1f;

        /// <summary>An earthquake's peak ground acceleration, g, below which a lock is never hurt and above which it always is.</summary>
        public const double SafeBelowG = 0.15, BrokenAboveG = 0.6;

        /// <summary>Mending a lock costs this share of building it, thousandths.</summary>
        public const long RepairPermille = 350;

        /// <summary>
        /// The damage a flood or an earthquake by the lock's own rules does it,
        /// thousandths, in the shared damage model: out of use, not destroyed.
        /// Its value there is set so that this much costs
        /// <see cref="RepairPermille"/> of building it.
        /// </summary>
        public const int OutOfUsePermille = 500;

        /// <summary>
        /// What a navigable lock counts as worth in the shared damage model,
        /// cents: its build cost scaled so that <see cref="OutOfUsePermille"/>
        /// of it is the repair (<see cref="RepairPermille"/> of building it).
        /// </summary>
        public static long DamageValueCents(float riseM, int chambers) =>
            WaterworksDesign.LockCents(true, riseM, chambers) * RepairPermille / OutOfUsePermille;

        /// <summary>The width of a lock's chamber on a canal this wide, metres.</summary>
        public static float ChamberWidthM(float canalWidthM) =>
            Math.Max(2f, Math.Min(canalWidthM - 2f * WaterworksDesign.BankClearanceM, WaterworksDesign.LockChamberWidthM));

        /// <summary>The length of one chamber of that width, metres.</summary>
        public static float ChamberLengthM(float chamberWidthM) => Math.Max(MinChamberLengthM, Math.Min(MaxChamberLengthM, ChamberLengthPerWidth * chamberWidthM));

        /// <summary>
        /// One locking, seconds: the boats in and out, each chamber's gates
        /// worked and the water let in or out over the whole rise. A
        /// staircase works its chambers one after the other.
        /// </summary>
        public static float PassageSeconds(float riseM, int chambers) => BoatsInOutS + Math.Max(1, chambers) * GatesS + Math.Max(0f, riseM) * FillSPerM;
    }

    public sealed partial class Waterworks
    {
        // ------------------------------------------------------------------ locks (#842)

        const long LockKeyTag = 842L;

        /// <summary>The key a navigable lock's node goes on the boats' water network under (issue #842): one for each lock of a canal.</summary>
        public static long LockKey(int canalId, int lockIndex) => (LockKeyTag << 44) | ((long)(lockIndex & 0xFFF) << 32) | (uint)canalId;

        /// <summary>Whether a network key is a lock's (<see cref="LockKey"/>).</summary>
        public static bool IsLockKey(long key) => key >> 44 == LockKeyTag;

        /// <summary>The canal and the lock's index a lock key stands for.</summary>
        public static int LockCanal(long key) => (int)(uint)key;

        public static int LockIndex(long key) => (int)((key >> 32) & 0xFFF);

        /// <summary>A canal's lock by its index, or null.</summary>
        public CanalLock Lock(int canalId, int lockIndex)
        {
            WaterCanal c = Canal(canalId);
            return c != null && lockIndex >= 0 && lockIndex < c.Locks.Count ? c.Locks[lockIndex] : null;
        }

        /// <summary>The canal's width at a distance along its line, metres.</summary>
        public static float WidthAt(WaterCanal c, float along) => Interp(c.Widths, WorksLine.Cumulative(c.Xs, c.Zs), along);

        /// <summary>The way a canal's line runs at a distance along it (a unit vector, x and z), from its first point to its last.</summary>
        public static (float dx, float dz) HeadingAt(float[] xs, float[] zs, float along)
        {
            float acc = 0f;
            for (int k = 1; k < xs.Length; k++)
            {
                float dx = xs[k] - xs[k - 1], dz = zs[k] - zs[k - 1];
                float len = (float)Math.Sqrt(dx * dx + dz * dz);
                if (len < 1e-4f) continue;
                if (along <= acc + len || k == xs.Length - 1) return (dx / len, dz / len);
                acc += len;
            }

            return (0f, 1f);
        }

        /// <summary>
        /// Whether the upper water of a lock lies ahead along the canal's line
        /// (its later points): the pound after it stands higher than the one
        /// before.
        /// </summary>
        public static bool UpperAhead(WaterCanal c, CanalLock l)
        {
            int k = c.PoundAt(l.Along + 0.5f);
            return k < c.Pounds.Count && Math.Abs(c.Pounds[k].Level - l.Upper) < Math.Abs(c.Pounds[k].Level - l.Lower);
        }

        /// <summary>The lock nearest a point within <paramref name="within"/> metres of it (navigable locks and weirs), or (null, -1).</summary>
        public (WaterCanal canal, int lockIndex) LockAt(float x, float z, float within)
        {
            WaterCanal best = null;
            int bestK = -1;
            float bestD = within * within;
            foreach (WaterCanal c in m_Canals)
            {
                for (int k = 0; k < c.Locks.Count; k++)
                {
                    CanalLock l = c.Locks[k];
                    float d = (l.X - x) * (l.X - x) + (l.Z - z) * (l.Z - z);
                    if (d <= bestD)
                    {
                        bestD = d;
                        best = c;
                        bestK = k;
                    }
                }
            }

            return (best, bestK);
        }

        /// <summary>
        /// A canal as a plan would dig it, not built (no id, no water): for a
        /// tool's preview of its locks (<see cref="LockPieces"/>). Null for a
        /// refused plan.
        /// </summary>
        public static WaterCanal Unbuilt(CanalPlan plan)
        {
            if (plan == null || plan.Reason != null || plan.Xs == null || plan.Xs.Length < 2) return null;
            var c = new WaterCanal
            {
                Xs = plan.Xs, Zs = plan.Zs, Widths = plan.Widths, Depths = plan.Depths, Bank = plan.Bank, Use = plan.Use,
                LengthM = plan.LengthM, MinWidthM = plan.MinWidthM, MinDepthM = plan.MinDepthM, SourceLevel = plan.SourceLevel,
            };

            foreach (CanalPound p in plan.Pounds) c.Pounds.Add(new CanalPound { Level = p.Level, FromAlong = p.FromAlong, ToAlong = p.ToAlong });
            foreach (CanalLock l in plan.Locks) c.Locks.Add(l.Copy());
            return c;
        }

        /// <summary>Whether two locks of a canal stand in a flight: the pound between them is shorter than <see cref="WaterworksDesign.MinPoundM"/>.</summary>
        public static bool InFlight(IReadOnlyList<CanalLock> locks, int k)
        {
            bool before = k > 0 && locks[k].Along - locks[k - 1].Along < WaterworksDesign.MinPoundM;
            bool after = k + 1 < locks.Count && locks[k + 1].Along - locks[k].Along < WaterworksDesign.MinPoundM;
            return before || after;
        }

        /// <summary>What mending a damaged lock costs, cents (0 when it is in use).</summary>
        public static long LockRepairCents(CanalLock l) =>
            l == null || !l.Damaged ? 0 : WaterworksDesign.LockCents(l.Navigable, l.RiseM, l.Chambers) * CanalLockDesign.RepairPermille / 1000;

        /// <summary>Mends a damaged lock (issue #842); returns what it cost (0 when it was in use).</summary>
        public long RepairLock(int canalId, int lockIndex)
        {
            CanalLock l = Lock(canalId, lockIndex);
            long cents = LockRepairCents(l);
            if (l == null || !l.Damaged) return 0;
            l.Damage = CanalLockDamage.None;
            l.FloodS = 0;
            return cents;
        }

        /// <summary>
        /// Puts a navigable lock out of use for <paramref name="why"/> (another
        /// disaster's blow reached it through the shared damage model, issue
        /// #842). False when it is not there or already out of use.
        /// </summary>
        public bool PutLockOutOfUse(int canalId, int lockIndex, CanalLockDamage why)
        {
            CanalLock l = Lock(canalId, lockIndex);
            if (l == null || !l.Navigable || l.Damaged || why == CanalLockDamage.None) return false;
            l.Damage = why;
            l.FloodS = 0;
            return true;
        }

        /// <summary>
        /// Checks each navigable lock against the flood water standing round
        /// it (issue #842): flood water over its walls (the upper water and
        /// <see cref="CanalLockDesign.WallFreeboardM"/>) for
        /// <see cref="CanalLockDesign.FloodDamageS"/>, or
        /// <see cref="CanalLockDesign.FloodDamageM"/> deep, drowns its gear and
        /// silts its chamber: it is out of use until repaired.
        /// </summary>
        void StepLocks(double seconds, PlayWater water)
        {
            foreach (WaterCanal c in m_Canals)
            {
                for (int k = 0; k < c.Locks.Count; k++)
                {
                    CanalLock l = c.Locks[k];
                    if (!l.Navigable || l.Damaged) continue;
                    float over = FloodOver(c, l, water);
                    if (over < 0.01f)
                    {
                        l.FloodS = 0;
                        continue;
                    }

                    l.FloodS += seconds;
                    if (l.FloodS < CanalLockDesign.FloodDamageS && over < CanalLockDesign.FloodDamageM) continue;
                    l.Damage = CanalLockDamage.Flood;
                    m_Events.Add(new WaterworksEvent { Kind = WaterworksEventKind.LockDamaged, Id = c.Id, Lock = k, LockDamage = l.Damage, X = l.X, Z = l.Z, DepthM = over });
                }
            }
        }

        /// <summary>How far flood water stands over a lock's walls round it, metres (0 or less: none).</summary>
        static float FloodOver(WaterCanal c, CanalLock l, PlayWater water)
        {
            float top = l.Upper + CanalLockDesign.WallFreeboardM;
            float half = CanalLockDesign.ChamberLengthM(CanalLockDesign.ChamberWidthM(WidthAt(c, l.Along))) * 0.5f * l.Chambers;
            int r = Math.Max(1, Math.Min(12, (int)Math.Ceiling(half / water.CellSize)));
            int ci = water.CellX(l.X), cj = water.CellZ(l.Z);
            float worst = 0f;
            for (int j = cj - r; j <= cj + r; j++)
            {
                for (int i = ci - r; i <= ci + r; i++)
                {
                    int id = water.BodyAt(i, j);
                    if (id == 0) continue;
                    WaterBody body = water.Get(id);
                    if (body == null || body.Kind != WaterBodyKind.Flood) continue;
                    worst = Math.Max(worst, body.Level - top);
                }
            }

            return worst;
        }

        /// <summary>
        /// Shakes every navigable lock (an earthquake, issue #842):
        /// <paramref name="pgaAt"/> gives the peak ground acceleration at a
        /// point, g. A lock is never hurt below <see cref="CanalLockDesign.SafeBelowG"/>,
        /// always above <see cref="CanalLockDesign.BrokenAboveG"/>, and in
        /// between by a chance drawn from <paramref name="seed"/> and
        /// <paramref name="quakeId"/>, so the same quake does the same
        /// everywhere. Returns how many it put out of use.
        /// </summary>
        public int ShakeLocks(Func<float, float, double> pgaAt, uint seed, long quakeId)
        {
            if (pgaAt == null) return 0;
            int broken = 0;
            foreach (WaterCanal c in m_Canals)
            {
                for (int k = 0; k < c.Locks.Count; k++)
                {
                    CanalLock l = c.Locks[k];
                    if (!l.Navigable || l.Damaged) continue;
                    double pga = pgaAt(l.X, l.Z);
                    if (!(pga > CanalLockDesign.SafeBelowG)) continue;
                    double chance = Math.Min(1.0, (pga - CanalLockDesign.SafeBelowG) / (CanalLockDesign.BrokenAboveG - CanalLockDesign.SafeBelowG));
                    if (Draw(seed, quakeId, c.Id, k) >= chance) continue;
                    l.Damage = CanalLockDamage.Shaking;
                    broken++;
                    m_Events.Add(new WaterworksEvent { Kind = WaterworksEventKind.LockDamaged, Id = c.Id, Lock = k, LockDamage = l.Damage, X = l.X, Z = l.Z, DepthM = (float)pga });
                }
            }

            return broken;
        }

        /// <summary>A number in [0, 1) from the inputs alone (SplitMix64).</summary>
        static double Draw(uint seed, long quakeId, int canalId, int lockIndex)
        {
            ulong x = ((ulong)seed << 32) ^ (ulong)quakeId * 0x9E3779B97F4A7C15UL ^ ((ulong)(uint)canalId << 16) ^ (uint)lockIndex;
            x += 0x9E3779B97F4A7C15UL;
            x = (x ^ (x >> 30)) * 0xBF58476D1CE4E5B9UL;
            x = (x ^ (x >> 27)) * 0x94D049BB133111EBUL;
            x ^= x >> 31;
            return (x >> 11) * (1.0 / (1UL << 53));
        }

        // ------------------------------------------------------------------ what a lock is made of (the view draws these)

        /// <summary>
        /// The pieces a lock or weir is drawn with (issue #842), Unity-free so
        /// they are tested: a navigable lock's chamber walls, its gates at each
        /// end and between the chambers of a staircase (open towards the side
        /// the chamber's water stands at), and the lock-keeper's cottage on the
        /// upper bank; a weir's sill and apron across the channel.
        /// <paramref name="chamberUp"/> says whether the chamber's water stands
        /// at the upper level, <paramref name="working"/> whether it is filling
        /// or emptying (every gate shut).
        /// </summary>
        public static List<LockPiece> LockPieces(WaterCanal c, CanalLock l, bool chamberUp = false, bool working = false)
        {
            var pieces = new List<LockPiece>();
            (float dx, float dz) = HeadingAt(c.Xs, c.Zs, l.Along);
            float width = WidthAt(c, l.Along);
            float yaw = (float)Math.Atan2(dx, dz);
            float sx = dz, sz = -dx;   // to the right of the line

            if (!l.Navigable)
            {
                // A weir: a sill at the upper water, and an apron down to the lower.
                float drop = Math.Max(0.3f, l.RiseM);
                pieces.Add(new LockPiece(LockPieceKind.Weir, l.X, l.Z, l.Lower - 0.5f, yaw, width + 2f, drop + 0.5f, 1.5f));
                float apron = Math.Max(3f, drop * 1.5f);
                pieces.Add(new LockPiece(LockPieceKind.Weir, l.X + dx * (apron * 0.5f), l.Z + dz * (apron * 0.5f), l.Lower - 0.8f, yaw, width + 2f, 0.6f, apron));
                return pieces;
            }

            float cw = CanalLockDesign.ChamberWidthM(width);
            float cl = CanalLockDesign.ChamberLengthM(cw);
            int n = Math.Max(1, l.Chambers);
            float total = cl * n;
            float depth = Average(c.Depths);
            float bottom = l.Lower - depth - 0.5f, top = l.Upper + CanalLockDesign.WallFreeboardM;
            float wall = 1.5f;
            bool ahead = UpperAhead(c, l);

            // The walls either side of the chambers, centred on the lock.
            for (int side = -1; side <= 1; side += 2)
            {
                float off = side * (cw * 0.5f + wall * 0.5f);
                pieces.Add(new LockPiece(LockPieceKind.Wall, l.X + sx * off, l.Z + sz * off, bottom, yaw, wall, top - bottom, total + 2f));
            }

            // The gates: one pair at each end and one between each two chambers of a staircase.
            for (int g = 0; g <= n; g++)
            {
                float at = -total * 0.5f + g * cl;
                float gx = l.X + dx * at, gz = l.Z + dz * at;

                // Which chamber level this gate holds: the end nearer the upper water holds the upper level.
                bool upperEnd = ahead ? g == n : g == 0;
                bool lowerEnd = ahead ? g == 0 : g == n;
                bool open = !working && (upperEnd && chamberUp || lowerEnd && !chamberUp);
                float gateTop = upperEnd ? top : Math.Min(top, l.Lower + (l.RiseM * (ahead ? g : n - g)) / n + CanalLockDesign.WallFreeboardM);
                float h = gateTop - bottom;
                for (int side = -1; side <= 1; side += 2)
                {
                    float leaf = cw * 0.5f;
                    if (open)
                    {
                        // Swung back into its recess against the wall, on the chamber's side.
                        float off = side * (cw * 0.5f - 0.4f);
                        float back = g == 0 ? leaf * 0.5f : -leaf * 0.5f;
                        pieces.Add(new LockPiece(LockPieceKind.Gate, gx + sx * off + dx * back, gz + sz * off + dz * back, bottom, yaw, 0.5f, h, leaf));
                    }
                    else
                    {
                        float off = side * (leaf * 0.5f);
                        pieces.Add(new LockPiece(LockPieceKind.Gate, gx + sx * off, gz + sz * off, bottom, yaw, leaf, h, 0.5f));
                    }
                }
            }

            // The lock-keeper's cottage, on the bank beside the upper gates.
            float upperAt = ahead ? total * 0.5f : -total * 0.5f;
            float aside = cw * 0.5f + wall + 3f + CanalLockDesign.CottageDepthM * 0.5f;
            pieces.Add(new LockPiece(LockPieceKind.Cottage, l.X + dx * upperAt + sx * aside, l.Z + dz * upperAt + sz * aside, top, yaw,
                CanalLockDesign.CottageWidthM, CanalLockDesign.CottageHeightM, CanalLockDesign.CottageDepthM));
            return pieces;
        }
    }

    /// <summary>What a piece of a lock is (<see cref="Waterworks.LockPieces"/>).</summary>
    public enum LockPieceKind : byte
    {
        Wall,
        Gate,
        Cottage,
        Weir,
    }

    /// <summary>
    /// A box of a lock (<see cref="Waterworks.LockPieces"/>): its centre on
    /// the map, the height of its base, its yaw (radians, from +z towards +x)
    /// and its size across (x), up and along (z) before the yaw.
    /// </summary>
    public readonly struct LockPiece
    {
        public readonly LockPieceKind Kind;
        public readonly float X, Z, BaseY, Yaw, SizeX, SizeY, SizeZ;

        public LockPiece(LockPieceKind kind, float x, float z, float baseY, float yaw, float sizeX, float sizeY, float sizeZ)
        {
            Kind = kind;
            X = x;
            Z = z;
            BaseY = baseY;
            Yaw = yaw;
            SizeX = sizeX;
            SizeY = sizeY;
            SizeZ = sizeZ;
        }
    }
}
