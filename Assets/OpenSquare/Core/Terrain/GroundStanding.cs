using System;
using System.Collections.Generic;
using System.Numerics;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Underground;

namespace OpenSquare.Core.Terrain
{
    /// <summary>One thing that works on the ground may not disturb: where to mark it, how big, and why (English, marked for translation).</summary>
    public readonly struct StandingThing
    {
        public readonly float X, Z, RadiusM;
        public readonly string Reason;

        public StandingThing(float x, float z, float radiusM, string reason)
        {
            X = x;
            Z = z;
            RadiusM = radiusM;
            Reason = reason;
        }
    }

    /// <summary>Whether works on the ground may go ahead, and what is in the way when not.</summary>
    public sealed class GroundVerdict
    {
        readonly List<StandingThing> m_Things = new List<StandingThing>();

        /// <summary>What is in the way, in the order it was found: buildings and structures, then what lies below, then roads.</summary>
        public IReadOnlyList<StandingThing> Things => m_Things;

        public bool Allowed => m_Things.Count == 0;

        /// <summary>Why the works are refused (the first thing's reason), or null.</summary>
        public string Reason => Allowed ? null : m_Things[0].Reason;

        internal void Add(in StandingThing thing) => m_Things.Add(thing);

        /// <summary>Adds what another check of the same works found.</summary>
        public GroundVerdict With(GroundVerdict other)
        {
            if (other != null) m_Things.AddRange(other.m_Things);
            return this;
        }
    }

    /// <summary>A road or track as <see cref="GroundStanding"/> sees it: points along its centre line, a few metres apart.</summary>
    public sealed class RoadOnGround
    {
        /// <summary>What the road does at a point: lies on the ground, is carried over it, or runs below it.</summary>
        public enum Bed : byte
        {
            Ground,
            Deck,
            Below,
        }

        public float[] Xs, Zs;

        /// <summary>The road's height at each point.</summary>
        public float[] Ys;

        public Bed[] Beds;

        /// <summary>How far along the curve each point is, 0 to 1.</summary>
        public float[] Ts;

        /// <summary>
        /// It keeps one even grade from end to end: moved ground takes its ends
        /// along, and the ground between them is graded back to it. False for a
        /// road that lies on the ground wherever that goes.
        /// </summary>
        public bool EvenGrade;

        /// <summary>Room to keep between raised ground and the road where it is on a deck, metres.</summary>
        public float ClearM = GroundStanding.DeckM;

        /// <summary>Whose road it is, for who gathered it; the check does not look at it.</summary>
        public object Owner;

        public float HalfWidth;

        /// <summary>The steepest a road or track of its type may be, as a fraction.</summary>
        public float MaxGrade;

        /// <summary>It cannot move with the ground: it goes on to a bridge or into a tunnel, or a platform stands along it.</summary>
        public bool Fixed;

        /// <summary>It stood there with works that an undo puts back: it goes along with the ground and is not in their way.</summary>
        public bool Stood;
    }

    /// <summary>
    /// What stands on and under the ground of an area, for anything that moves
    /// that ground: the terraform brush, slopes, walls, canals and open pits
    /// (issue #1808). Gathered once (<c>StandingOnGround.Near</c> in the
    /// simulation fills it from the city), asked as often as needed:
    /// <list type="bullet">
    /// <item><see cref="Judge"/>: works that move the ground so far (<see cref="MovedGround"/>).</item>
    /// <item><see cref="JudgeStrip"/>: works that take a strip of ground, whatever they move.</item>
    /// <item><see cref="WhyNotDig"/>: one point dug so deep, as a pit does sample by sample.</item>
    /// </list>
    /// Decided 28 Dec 2026: no ground moves under a building or structure; under
    /// a road or track it may, while that stays within the steepest slope for
    /// its type; what lies below keeps its cover. The terraform brush works
    /// around plots (<see cref="Spare"/>); every other tool is refused there. The same for everybody: a
    /// game, god mode, the scenario editor. Pure, with no order but the one
    /// things were added in, so every machine answers alike.
    /// </summary>
    public sealed class GroundStanding
    {
        /// <summary>A move smaller than this is none, metres. Tiny, so that many small steps never add up under a building.</summary>
        public const float MovesM = 1e-4f;

        /// <summary>What lies below keeps this much ground over it, metres (as <c>RoadEngineering.TunnelMinCover</c>).</summary>
        public const float MinCoverM = 2f;

        /// <summary>With less than this over it, something below reaches the surface (a station's roof, a bridge's footing): no ground moves there at all.</summary>
        public const float AtSurfaceM = 1f;

        /// <summary>Room kept between raised ground and the road on a bridge over it, metres: the deck itself.</summary>
        public const float DeckM = 1.5f;

        /// <summary>Most things a verdict lists: enough to mark, and a brush over a city centre stays quick.</summary>
        public const int MostListed = 32;

        const float Lattice = 4f;

        sealed class Site
        {
            public string Reason;
            public float[] Xs, Zs;
            public float MinX, MinZ, MaxX, MaxZ;

            /// <summary>The ground the brush leaves as it is for it: its plot's outline, or its own.</summary>
            public float[] PlotXs, PlotZs;

            /// <summary>The brush does not work around it: a dam, wall, levee or canal, whose shape is the ground itself.</summary>
            public bool Refuses;
        }

        readonly List<Site> m_Sites = new List<Site>();
        readonly List<RoadOnGround> m_Roads = new List<RoadOnGround>();
        readonly List<(UndergroundVolume volume, string reason)> m_Below = new List<(UndergroundVolume, string)>();

        /// <summary>The roads and tracks gathered, in order.</summary>
        public IReadOnlyList<RoadOnGround> Roads => m_Roads;

        // TRANSLATORS: Why earthworks are refused. Short and kind
        public static string BridgeFirst => Translations.Mark("A road or railway crosses there: build it a bridge first.");
        public static string AlongRoad => Translations.Mark("A road or railway runs there: draw the line beside it.");
        public static string TooSteep => Translations.Mark("The road or railway there would be too steep.");
        public static string RoadFixed => Translations.Mark("The road or railway there leads to a bridge, a tunnel or a platform, so its ground cannot move.");
        public static string NoSteeper => Translations.Mark("The ground beside a building can be no steeper here.");
        public static string BuriesBridge => Translations.Mark("A bridge crosses there: the ground cannot rise into it.");

        // ------------------------------------------------------------------ gathering

        /// <summary>Something that stands on a site: its outline's corners, in order. Nothing may move under it.</summary>
        /// <param name="plotXs">The outline of the plot it stands on, which the brush spares with it; null when that is its own.</param>
        /// <param name="refuses">Whether the brush is refused there instead of working around it (<see cref="Spare"/>).</param>
        public void AddSite(string reason, float[] xs, float[] zs, float[] plotXs = null, float[] plotZs = null, bool refuses = false)
        {
            if (xs == null || zs == null || xs.Length < 3 || xs.Length != zs.Length) return;
            var s = new Site { Reason = reason, Xs = xs, Zs = zs, MinX = float.MaxValue, MinZ = float.MaxValue, MaxX = float.MinValue, MaxZ = float.MinValue, PlotXs = plotXs ?? xs, PlotZs = plotZs ?? zs, Refuses = refuses };
            for (int k = 0; k < xs.Length; k++)
            {
                s.MinX = Math.Min(s.MinX, xs[k]);
                s.MinZ = Math.Min(s.MinZ, zs[k]);
                s.MaxX = Math.Max(s.MaxX, xs[k]);
                s.MaxZ = Math.Max(s.MaxZ, zs[k]);
            }

            m_Sites.Add(s);
        }

        /// <summary>Something that stands along a line (a wall, a canal, a dam): a site for each piece of it.</summary>
        public void AddLine(string reason, float[] xs, float[] zs, float halfWidth, bool refuses = false)
        {
            if (xs == null || zs == null) return;
            for (int k = 1; k < Math.Min(xs.Length, zs.Length); k++)
            {
                float dx = xs[k] - xs[k - 1], dz = zs[k] - zs[k - 1], len = (float)Math.Sqrt(dx * dx + dz * dz);
                if (len < 1e-3f) continue;
                float nx = -dz / len * halfWidth, nz = dx / len * halfWidth;
                AddSite(reason, new[] { xs[k - 1] + nx, xs[k] + nx, xs[k] - nx, xs[k - 1] - nx }, new[] { zs[k - 1] + nz, zs[k] + nz, zs[k] - nz, zs[k - 1] - nz }, refuses: refuses);
            }
        }

        public void AddRoad(RoadOnGround road)
        {
            if (road?.Xs != null && road.Xs.Length > 1) m_Roads.Add(road);
        }

        /// <summary>Something below ground, with why it may not be reached.</summary>
        public void AddBelow(in UndergroundVolume volume, string reason) => m_Below.Add((volume, reason));

        // For WhyNotDig, which a pit asks for every point of its ground: the sites, what lies below, then the roads' points on the ground.
        GroundIndex m_Index;
        int m_Indexed;

        GroundIndex Index()
        {
            int all = m_Sites.Count + m_Below.Count + m_Roads.Count;
            if (m_Index != null && m_Indexed == all) return m_Index;
            m_Index = new GroundIndex();
            m_Indexed = all;
            foreach (Site s in m_Sites) m_Index.Add(s.MinX, s.MinZ, s.MaxX, s.MaxZ);
            foreach ((UndergroundVolume v, string _) in m_Below)
            {
                m_Index.Add(Math.Min(v.A.X, v.B.X) - v.HalfWidth, Math.Min(v.A.Z, v.B.Z) - v.HalfWidth, Math.Max(v.A.X, v.B.X) + v.HalfWidth, Math.Max(v.A.Z, v.B.Z) + v.HalfWidth);
            }

            var discs = new List<(float, float, float, int)>();
            foreach (RoadOnGround r in m_Roads)
            {
                discs.Clear();
                for (int k = 0; k < r.Xs.Length; k++)
                {
                    if (r.Beds[k] == RoadOnGround.Bed.Ground) discs.Add((r.Xs[k], r.Zs[k], Reach(r, k), k));
                }

                m_Index.Add(discs);
            }

            return m_Index;
        }

        /// <summary>How far round one of its points a road covers the ground.</summary>
        static float Reach(RoadOnGround r, int k) => r.HalfWidth + (k > 0 ? 0.5f * Distance(r, k - 1, k) : 0f);

        // ------------------------------------------------------------------ working around what stands there (the brush)

        /// <summary>The plots the brush works around: every site's, but for dams, walls and canals, which refuse it.</summary>
        public SparedGround Spare(Func<float, float, float> groundAt, float farM)
        {
            var spared = new SparedGround(groundAt, farM);
            foreach (Site s in m_Sites)
            {
                if (!s.Refuses) spared.AddPlot(s.PlotXs, s.PlotZs);
            }

            return spared;
        }

        /// <summary>
        /// Spares the roads and tracks too that working around plots would
        /// spoil: one the spared ground makes too steep, which the whole move
        /// would not have; and one that would end further above or below the
        /// building beside it than an embankment between the two allows (a
        /// street along its houses). True when any was added: then the move is
        /// worked out again.
        /// </summary>
        /// <param name="whole">The move with nothing spared.</param>
        /// <param name="moved">The move around what is spared so far.</param>
        public bool SpareRoads(SparedGround spared, MovedGround whole, MovedGround moved, Func<float, float, float> groundAt)
        {
            if (spared == null || spared.None || moved == null || moved.None) return false;
            var add = new List<RoadOnGround>();
            foreach (RoadOnGround r in m_Roads)
            {
                if (r.Fixed || spared.Holds(r)) continue;
                if (PastPlot(r, moved, spared, groundAt) || Refused(r, moved) == TooSteep && Refused(r, whole) != TooSteep) add.Add(r);
            }

            foreach (RoadOnGround r in add) spared.AddRoad(r);
            return add.Count > 0;

            string Refused(RoadOnGround r, MovedGround by)
            {
                var verdict = new GroundVerdict();
                RoadMoved(r, by, groundAt, false, verdict);
                return verdict.Reason;
            }
        }

        static bool PastPlot(RoadOnGround r, MovedGround moved, SparedGround spared, Func<float, float, float> groundAt)
        {
            for (int k = 0; k < r.Xs.Length; k++)
            {
                if (r.Beds[k] != RoadOnGround.Bed.Ground) continue;
                float move = RoadMove(r, k, moved);
                if (Math.Abs(move) <= MovesM) continue;
                float x = r.Xs[k], z = r.Zs[k];
                if (Math.Abs(spared.Limit(x, z, move, r.HalfWidth, r.Ys[k] - groundAt(x, z), plotsOnly: true) - move) > 0.002f) return true;
            }

            return false;
        }

        /// <summary>Why nothing is left to move once the plots are spared: what the brush lies on, or that the slopes beside it are as steep as they may be.</summary>
        public GroundVerdict AllSpared(MovedGround whole)
        {
            GroundVerdict verdict = JudgeSites(whole, s => !s.Refuses);
            if (verdict.Allowed && whole != null && !whole.None) verdict.Add(new StandingThing((whole.MinX + whole.MaxX) * 0.5f, (whole.MinZ + whole.MaxZ) * 0.5f, 3f, NoSteeper));
            return verdict;
        }

        GroundVerdict JudgeSites(MovedGround moved, Func<Site, bool> which)
        {
            var verdict = new GroundVerdict();
            if (moved == null || moved.None) return verdict;
            float step = StepOf(moved);
            foreach (Site s in m_Sites)
            {
                if (verdict.Things.Count >= MostListed) return verdict;
                if (!which(s) || s.MaxX <= moved.MinX || s.MinX >= moved.MaxX || s.MaxZ <= moved.MinZ || s.MinZ >= moved.MaxZ) continue;
                if (AnyPoint(s, moved.MinX, moved.MinZ, moved.MaxX, moved.MaxZ, step, (x, z) => Math.Abs(moved.At(x, z)) > MovesM)) verdict.Add(Mark(s));
            }

            return verdict;
        }

        static float StepOf(MovedGround moved) => Math.Max(0.5f, Math.Min(Lattice, moved.Cell * 0.5f));

        // ------------------------------------------------------------------ asking

        /// <summary>Whether the ground may move so. <paramref name="groundAt"/> is the ground as it is now.</summary>
        public GroundVerdict Judge(MovedGround moved, Func<float, float, float> groundAt) => Judge(moved, groundAt, false);

        /// <param name="moved">How far the ground moves.</param>
        /// <param name="groundAt">The ground as it is now.</param>
        /// <param name="keepsShape">
        /// The works need the ground as they make it (a levee, a canal's bank): it is not graded
        /// back to a road of even grade, so there may be none on ground that moves otherwise than the road.
        /// </param>
        public GroundVerdict Judge(MovedGround moved, Func<float, float, float> groundAt, bool keepsShape)
        {
            GroundVerdict verdict = JudgeSites(moved, s => true);
            if (moved == null || moved.None) return verdict;
            float step = StepOf(moved);

            foreach ((UndergroundVolume v, string reason) in m_Below)
            {
                if (verdict.Things.Count >= MostListed) return verdict;
                Below(v, reason, moved.MinX, moved.MinZ, moved.MaxX, moved.MaxZ, step, (x, z, roof) =>
                {
                    float move = moved.At(x, z);
                    if (Math.Abs(move) <= MovesM) return false;
                    float cover = groundAt(x, z) - roof;
                    return cover < AtSurfaceM || move < 0f && cover + move < MinCoverM;
                }, verdict);
            }

            foreach (RoadOnGround r in m_Roads)
            {
                if (verdict.Things.Count >= MostListed) return verdict;
                if (r.Stood) continue;
                RoadMoved(r, moved, groundAt, keepsShape, verdict);
            }

            Following(moved, groundAt, verdict);
            return verdict;
        }

        /// <summary>
        /// Whether works may take a strip <paramref name="halfWidth"/> either
        /// side of a line, down to <paramref name="depthM"/> under the ground: a
        /// canal's channel, a wall with its foundation. A road on a bridge may
        /// pass over a canal, one on the ground may not; with
        /// <paramref name="mayCross"/> (a flood wall, which has a gate there) a
        /// road may go through the line, not along it. <paramref name="roadReason"/>
        /// is what a road in the way is refused with, when not the usual one.
        /// </summary>
        public GroundVerdict JudgeStrip(float[] xs, float[] zs, float halfWidth, float depthM, bool mayCross, Func<float, float, float> groundAt, string roadReason = null)
        {
            var verdict = new GroundVerdict();
            if (xs == null || zs == null || xs.Length < 2 || xs.Length != zs.Length) return verdict;
            float minX = float.MaxValue, minZ = float.MaxValue, maxX = float.MinValue, maxZ = float.MinValue;
            for (int k = 0; k < xs.Length; k++)
            {
                minX = Math.Min(minX, xs[k] - halfWidth);
                minZ = Math.Min(minZ, zs[k] - halfWidth);
                maxX = Math.Max(maxX, xs[k] + halfWidth);
                maxZ = Math.Max(maxZ, zs[k] + halfWidth);
            }

            bool In(float x, float z, float half)
            {
                WorksLine.Nearest(xs, zs, x, z, out float distance, out _, out _);
                return distance <= half;
            }

            foreach (Site s in m_Sites)
            {
                if (verdict.Things.Count >= MostListed) return verdict;
                if (s.MaxX <= minX || s.MinX >= maxX || s.MaxZ <= minZ || s.MinZ >= maxZ) continue;
                // The line itself against the outline first: a wall may be thinner than the points are apart.
                if (LineEnters(s, xs, zs) || AnyPoint(s, minX, minZ, maxX, maxZ, Math.Max(0.5f, Math.Min(Lattice, halfWidth)), (x, z) => In(x, z, halfWidth))) verdict.Add(Mark(s));
            }

            foreach ((UndergroundVolume v, string reason) in m_Below)
            {
                if (verdict.Things.Count >= MostListed) return verdict;
                float reach = Math.Max(halfWidth, 1f); // the points across a tunnel are at most two metres apart
                Below(v, reason, minX - 1f, minZ - 1f, maxX + 1f, maxZ + 1f, 2f * reach > 2f ? 2f : reach,
                    (x, z, roof) => roof > groundAt(x, z) - depthM - 0.5f && In(x, z, reach), verdict);
            }

            foreach (RoadOnGround r in m_Roads)
            {
                if (verdict.Things.Count >= MostListed) return verdict;
                if (r.Stood) continue;
                float along = 0f, most = 0f;
                int at = -1;
                for (int k = 0; k < r.Xs.Length; k++)
                {
                    if (r.Beds[k] != RoadOnGround.Bed.Ground || r.Xs[k] < minX - r.HalfWidth || r.Xs[k] > maxX + r.HalfWidth ||
                        r.Zs[k] < minZ - r.HalfWidth || r.Zs[k] > maxZ + r.HalfWidth || !In(r.Xs[k], r.Zs[k], halfWidth + r.HalfWidth))
                    {
                        along = 0f;
                        continue;
                    }

                    if (at < 0) at = k;
                    if (k > 0) along += Distance(r, k - 1, k);
                    most = Math.Max(most, along);
                }

                // Square across, the line is in the road for its width; far longer, and it runs along it.
                if (at < 0 || mayCross && most <= 2.5f * 2f * (r.HalfWidth + halfWidth)) continue;
                verdict.Add(new StandingThing(r.Xs[at], r.Zs[at], r.HalfWidth + 2f, roadReason ?? (mayCross ? AlongRoad : BridgeFirst)));
            }

            return verdict;
        }

        /// <summary>
        /// Why the ground at one point may not be dug <paramref name="depthM"/>
        /// deep, or null: something stands there, a road or track runs there, or
        /// what lies below would lose its cover. For works that dig sample by
        /// sample and leave what they may not take standing.
        /// </summary>
        public string WhyNotDig(float x, float z, float depthM, float groundY)
        {
            foreach ((int thing, int part) in Index().Near(x, z))
            {
                if (thing < m_Sites.Count)
                {
                    Site s = m_Sites[thing];
                    if (x >= s.MinX && x <= s.MaxX && z >= s.MinZ && z <= s.MaxZ && Inside(s, x, z)) return s.Reason;
                }
                else if (thing < m_Sites.Count + m_Below.Count)
                {
                    (UndergroundVolume v, string reason) = m_Below[thing - m_Sites.Count];
                    if (!Over(v, x, z, out float roof)) continue;
                    float cover = groundY - roof;
                    if (cover < AtSurfaceM || cover - depthM < MinCoverM) return reason;
                }
                else
                {
                    RoadOnGround r = m_Roads[thing - m_Sites.Count - m_Below.Count];
                    float dx = r.Xs[part] - x, dz = r.Zs[part] - z, reach = Reach(r, part);
                    if (dx * dx + dz * dz <= reach * reach) return AlongRoad;
                }
            }

            return null;
        }

        /// <summary>Whether something stands within <paramref name="marginM"/> of a point, each way: moving the ground there would move some of its own.</summary>
        public bool StandsNear(float x, float z, float marginM)
        {
            for (int j = -1; j <= 1; j++)
            for (int i = -1; i <= 1; i++)
            {
                if (StandsAt(x + i * marginM, z + j * marginM)) return true;
            }

            return false;
        }

        /// <summary>Whether something stands at a point (sites only).</summary>
        public bool StandsAt(float x, float z)
        {
            foreach (Site s in m_Sites)
            {
                if (x >= s.MinX && x <= s.MaxX && z >= s.MinZ && z <= s.MaxZ && Inside(s, x, z)) return true;
            }

            return false;
        }

        // ------------------------------------------------------------------ sites

        // ------------------------------------------------------------------ building on the ground

        /// <summary>Two outlines that meet by less than this do not overlap, metres: a wall against a wall.</summary>
        public const float SliverM = 0.05f;

        /// <summary>
        /// Whether something stands on any of an outline's ground (its corners, in order), for who would put a building
        /// there (#1868): every site counts with the whole plot it stands on. Roads and what lies below do not, they have checks of their own.
        /// </summary>
        public bool Taken(float[] xs, float[] zs)
        {
            if (xs == null || zs == null || xs.Length < 3 || xs.Length != zs.Length) return false;
            float cx = 0f, cz = 0f;
            for (int k = 0; k < xs.Length; k++)
            {
                cx += xs[k] / xs.Length;
                cz += zs[k] / zs.Length;
            }

            // Drawn in by a sliver, so that a neighbour wall to wall is none.
            var ownXs = new float[xs.Length];
            var ownZs = new float[zs.Length];
            for (int k = 0; k < xs.Length; k++)
            {
                float dx = cx - xs[k], dz = cz - zs[k], d = (float)Math.Sqrt(dx * dx + dz * dz);
                float by = d > 1e-3f ? Math.Min(0.5f, SliverM * 1.5f / d) : 0f;
                ownXs[k] = xs[k] + dx * by;
                ownZs[k] = zs[k] + dz * by;
            }

            foreach (Site s in m_Sites)
            {
                if (Overlap(ownXs, ownZs, s.PlotXs, s.PlotZs) || !ReferenceEquals(s.PlotXs, s.Xs) && Overlap(ownXs, ownZs, s.Xs, s.Zs)) return true;
            }

            return false;
        }

        static bool Overlap(float[] axs, float[] azs, float[] bxs, float[] bzs)
        {
            for (int a = 0, p = axs.Length - 1; a < axs.Length; p = a++)
            for (int b = 0, q = bxs.Length - 1; b < bxs.Length; q = b++)
            {
                if (Cross(axs[p], azs[p], axs[a], azs[a], bxs[q], bzs[q], bxs[b], bzs[b])) return true;
            }

            // None crosses where one lies within the other, or both are the same.
            return AnyInside(axs, azs, bxs, bzs) || AnyInside(bxs, bzs, axs, azs);
        }

        /// <summary>Whether a corner or the middle of the first outline lies in the second.</summary>
        static bool AnyInside(float[] axs, float[] azs, float[] bxs, float[] bzs)
        {
            float cx = 0f, cz = 0f;
            for (int k = 0; k < axs.Length; k++)
            {
                if (Inside(bxs, bzs, axs[k], azs[k])) return true;
                cx += axs[k] / axs.Length;
                cz += azs[k] / azs.Length;
            }

            return Inside(axs, azs, cx, cz) && Inside(bxs, bzs, cx, cz);
        }

        static StandingThing Mark(Site s) => new StandingThing((s.MinX + s.MaxX) * 0.5f, (s.MinZ + s.MaxZ) * 0.5f,
            Math.Max(3f, 0.5f * (float)Math.Sqrt((s.MaxX - s.MinX) * (s.MaxX - s.MinX) + (s.MaxZ - s.MinZ) * (s.MaxZ - s.MinZ))), s.Reason);

        static bool Inside(Site s, float x, float z) => Inside(s.Xs, s.Zs, x, z);

        static bool Inside(float[] xs, float[] zs, float x, float z)
        {
            bool inside = false;
            for (int a = 0, b = xs.Length - 1; a < xs.Length; b = a++)
            {
                if (zs[a] > z != zs[b] > z && x < (xs[b] - xs[a]) * (z - zs[a]) / (zs[b] - zs[a]) + xs[a]) inside = !inside;
            }

            return inside;
        }

        /// <summary>Whether a point of the site within the window passes: its outline every step, and a lattice inside it.</summary>
        static bool AnyPoint(Site s, float minX, float minZ, float maxX, float maxZ, float step, Func<float, float, bool> test)
        {
            for (int a = 0, b = s.Xs.Length - 1; a < s.Xs.Length; b = a++)
            {
                float dx = s.Xs[a] - s.Xs[b], dz = s.Zs[a] - s.Zs[b];
                int n = Math.Max(1, (int)Math.Ceiling(Math.Sqrt(dx * dx + dz * dz) / step));
                for (int k = 0; k < n; k++)
                {
                    float x = s.Xs[b] + dx * k / n, z = s.Zs[b] + dz * k / n;
                    if (x >= minX && x <= maxX && z >= minZ && z <= maxZ && test(x, z)) return true;
                }
            }

            for (float z = Math.Max(minZ, s.MinZ) + step * 0.5f; z <= Math.Min(maxZ, s.MaxZ); z += step)
            for (float x = Math.Max(minX, s.MinX) + step * 0.5f; x <= Math.Min(maxX, s.MaxX); x += step)
            {
                if (Inside(s, x, z) && test(x, z)) return true;
            }

            return false;
        }

        static bool LineEnters(Site s, float[] xs, float[] zs)
        {
            for (int k = 1; k < xs.Length; k++)
            {
                if (Inside(s, xs[k - 1], zs[k - 1]) || Inside(s, xs[k], zs[k])) return true;
                for (int a = 0, b = s.Xs.Length - 1; a < s.Xs.Length; b = a++)
                {
                    if (Cross(xs[k - 1], zs[k - 1], xs[k], zs[k], s.Xs[a], s.Zs[a], s.Xs[b], s.Zs[b])) return true;
                }
            }

            return false;
        }

        static bool Cross(float ax, float az, float bx, float bz, float cx, float cz, float dx, float dz)
        {
            static double Side(float px, float pz, float qx, float qz, float rx, float rz) => ((double)qx - px) * ((double)rz - pz) - ((double)qz - pz) * ((double)rx - px);
            return Side(ax, az, bx, bz, cx, cz) * Side(ax, az, bx, bz, dx, dz) < 0 && Side(cx, cz, dx, dz, ax, az) * Side(cx, cz, dx, dz, bx, bz) < 0;
        }

        // ------------------------------------------------------------------ below

        static void Below(in UndergroundVolume v, string reason, float minX, float minZ, float maxX, float maxZ, float step,
            Func<float, float, float, bool> reached, GroundVerdict verdict)
        {
            Vector3 a = v.A, b = v.B;
            float reach = v.HalfWidth;
            if (Math.Max(a.X, b.X) + reach < minX || Math.Min(a.X, b.X) - reach > maxX || Math.Max(a.Z, b.Z) + reach < minZ || Math.Min(a.Z, b.Z) - reach > maxZ) return;
            float dx = b.X - a.X, dz = b.Z - a.Z, len = (float)Math.Sqrt(dx * dx + dz * dz);
            float ux = len > 1e-3f ? dx / len : 0f, uz = len > 1e-3f ? dz / len : 1f;
            int n = Math.Max(1, (int)Math.Ceiling(len / step)), m = Math.Max(2, (int)Math.Ceiling(2f * v.HalfWidth / step));
            for (int k = 0; k <= n; k++)
            {
                float t = k / (float)n, cx = a.X + dx * t, cz = a.Z + dz * t, y = a.Y + (b.Y - a.Y) * t;
                if (cx < minX - reach || cx > maxX + reach || cz < minZ - reach || cz > maxZ + reach) continue;
                for (int q = 0; q <= m; q++)
                {
                    float across = v.HalfWidth * (2f * q / m - 1f), x = cx - uz * across, z = cz + ux * across;
                    if (x < minX || x > maxX || z < minZ || z > maxZ || !reached(x, z, y + v.RoofAt(across))) continue;
                    verdict.Add(new StandingThing(x, z, Math.Max(4f, v.HalfWidth), reason));
                    return;
                }
            }
        }

        static bool Over(in UndergroundVolume v, float x, float z, out float roof)
        {
            float dx = v.B.X - v.A.X, dz = v.B.Z - v.A.Z, len = (float)Math.Sqrt(dx * dx + dz * dz);
            float ux = len > 1e-3f ? dx / len : 0f, uz = len > 1e-3f ? dz / len : 1f;
            float along = (x - v.A.X) * ux + (z - v.A.Z) * uz, across = (z - v.A.Z) * ux - (x - v.A.X) * uz;
            roof = 0f;
            if (along < 0f || along > len || Math.Abs(across) > v.HalfWidth) return false;
            roof = v.A.Y + (len > 1e-3f ? (v.B.Y - v.A.Y) * along / len : 0f) + v.RoofAt(across);
            return true;
        }

        // ------------------------------------------------------------------ the ground that follows a road

        /// <summary>
        /// The area in which ground follows the roads of even grade that would
        /// move: far beyond <paramref name="moved"/> where such a road is long.
        /// What stands there must be gathered too. False when there is none.
        /// </summary>
        public bool FollowingArea(MovedGround moved, out float minX, out float minZ, out float maxX, out float maxZ)
        {
            minX = minZ = float.MaxValue;
            maxX = maxZ = float.MinValue;
            if (moved == null || moved.None) return false;
            foreach (RoadOnGround r in m_Roads)
            {
                if (r.Fixed || !r.EvenGrade) continue;
                foreach (RoadBed.Piece p in RoadBed.Pieces(r, moved, r.HalfWidth + RoadBed.BesideM))
                {
                    minX = Math.Min(minX, p.MinX);
                    minZ = Math.Min(minZ, p.MinZ);
                    maxX = Math.Max(maxX, p.MaxX);
                    maxZ = Math.Max(maxZ, p.MaxZ);
                }
            }

            return minX < maxX;
        }

        /// <summary>
        /// A road of even grade goes along by its ends, and the ground all along
        /// it is graded to it, also where the works themselves move none: what
        /// lies below keeps its cover there too, and a bridge its room. Ground
        /// under a building stays as it is, so nothing is asked about those.
        /// </summary>
        void Following(MovedGround moved, Func<float, float, float> groundAt, GroundVerdict verdict)
        {
            foreach (RoadOnGround r in m_Roads)
            {
                if (r.Fixed || r.Stood || !r.EvenGrade) continue;
                float reach = r.HalfWidth + RoadBed.BesideM;
                float[] ys = null;
                var told = new HashSet<int>();
                foreach (RoadBed.Piece piece in RoadBed.Pieces(r, moved, reach))
                {
                    if (ys == null)
                    {
                        ys = new float[r.Xs.Length];
                        for (int k = 0; k < ys.Length; k++) ys[k] = r.Ys[k] + RoadMove(r, k, moved);
                    }

                    RoadBed.Piece p = piece;
                    float Move(float x, float z)
                    {
                        if (StandsAt(x, z)) return 0f;
                        float ground = groundAt(x, z);
                        return RoadBed.Height(r, ys, p, x, z, ground + moved.At(x, z), reach) - ground;
                    }

                    for (int b = 0; b < m_Below.Count; b++)
                    {
                        if (verdict.Things.Count >= MostListed) return;
                        if (told.Contains(b)) continue;
                        int before = verdict.Things.Count;
                        Below(m_Below[b].volume, m_Below[b].reason, p.MinX, p.MinZ, p.MaxX, p.MaxZ, 2f, (x, z, roof) =>
                        {
                            float move = Move(x, z);
                            if (Math.Abs(move) <= MovesM) return false;
                            float cover = groundAt(x, z) - roof;
                            return cover < AtSurfaceM || move < 0f && cover + move < MinCoverM;
                        }, verdict);
                        if (verdict.Things.Count > before) told.Add(b);
                    }

                    foreach (RoadOnGround over in m_Roads)
                    {
                        if (verdict.Things.Count >= MostListed) return;
                        if (over == r || over.Stood) continue;
                        for (int k = 0; k < over.Xs.Length; k++)
                        {
                            float x = over.Xs[k], z = over.Zs[k];
                            if (over.Beds[k] != RoadOnGround.Bed.Deck || x < p.MinX || x > p.MaxX || z < p.MinZ || z > p.MaxZ) continue;
                            float up = Move(x, z);
                            if (up <= MovesM || groundAt(x, z) + up <= over.Ys[k] - over.ClearM) continue;
                            verdict.Add(new StandingThing(x, z, over.HalfWidth + 2f, BuriesBridge));
                            break;
                        }
                    }
                }
            }
        }

        // ------------------------------------------------------------------ roads

        static float Distance(RoadOnGround r, int a, int b)
        {
            float dx = r.Xs[b] - r.Xs[a], dz = r.Zs[b] - r.Zs[a];
            return (float)Math.Sqrt(dx * dx + dz * dz);
        }

        /// <summary>
        /// How far a road's point rises with moved ground: a road that lies on
        /// the ground as far as that does, one of even grade as its ends take
        /// it, one that is fixed not at all.
        /// </summary>
        public static float RoadMove(RoadOnGround r, int k, MovedGround moved)
        {
            if (r.Fixed) return 0f;
            if (!r.EvenGrade) return moved.At(r.Xs[k], r.Zs[k]);
            int last = r.Xs.Length - 1;
            float a = moved.At(r.Xs[0], r.Zs[0]), d = moved.At(r.Xs[last], r.Zs[last]);
            return a + (d - a) * r.Ts[k];
        }

        static void RoadMoved(RoadOnGround r, MovedGround moved, Func<float, float, float> groundAt, bool keepsShape, GroundVerdict verdict)
        {
            float was = 0f, before = 0f;
            bool wasMoved = false, wasGround = false;
            for (int k = 0; k < r.Xs.Length; k++)
            {
                float x = r.Xs[k], z = r.Zs[k];
                int p = Math.Max(0, k - 1), q = Math.Min(r.Xs.Length - 1, k + 1);
                float dx = r.Xs[q] - r.Xs[p], dz = r.Zs[q] - r.Zs[p], len = (float)Math.Sqrt(dx * dx + dz * dz);
                float nx = len > 0f ? -dz / len * r.HalfWidth : 0f, nz = len > 0f ? dx / len * r.HalfWidth : 0f;
                float middle = moved.At(x, z), left = moved.At(x + nx, z + nz), right = moved.At(x - nx, z - nz);
                bool here = Math.Abs(middle) > MovesM || Math.Abs(left) > MovesM || Math.Abs(right) > MovesM;
                string why = null;
                if (r.Beds[k] == RoadOnGround.Bed.Deck)
                {
                    float up = Math.Max(middle, Math.Max(left, right));
                    if (up > MovesM && groundAt(x, z) + up > r.Ys[k] - r.ClearM) why = BuriesBridge;
                    wasGround = false;
                }
                else if (r.Beds[k] == RoadOnGround.Bed.Below)
                {
                    wasGround = false; // the volumes below say
                }
                else
                {
                    if (here && r.Fixed) why = RoadFixed;
                    float own = RoadMove(r, k, moved), now = r.Ys[k], after = now + own;
                    if (keepsShape && r.EvenGrade && Math.Max(Math.Abs(middle - own), Math.Max(Math.Abs(left - own), Math.Abs(right - own))) > RoadBed.UnevenM) why ??= AlongRoad;
                    if (Math.Abs(left - right) > r.MaxGrade * 2f * r.HalfWidth) why ??= TooSteep;
                    here |= Math.Abs(after - now) > MovesM;
                    if (wasGround && (here || wasMoved))
                    {
                        // Steeper than its type may be, and steeper than it was: a road already too steep may be eased.
                        float run = Math.Max(0.1f, Distance(r, k - 1, k));
                        float grade = Math.Abs(after - was) / run;
                        if (grade > r.MaxGrade + 1e-3f && grade > Math.Abs(now - before) / run + 1e-4f) why ??= TooSteep;
                    }

                    was = after;
                    before = now;
                    wasGround = true;
                }

                wasMoved = here;
                if (why == null) continue;
                verdict.Add(new StandingThing(x, z, r.HalfWidth + 2f, why));
                return;
            }
        }
    }
}
