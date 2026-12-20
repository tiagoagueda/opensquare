using System;
using System.Collections.Generic;
using OpenSquare.Core.Terrain;
using Unity.Mathematics;

namespace OpenSquare.Core.Roads
{
    /// <summary>
    /// The retaining walls between two imported roads that lie side by side at different heights with no room for a slope
    /// (#1205, #1207): a slip road going down into a cutting a metre from the carriageway beside it. The two beds met in a step
    /// on the ground's 2 m grid, aslant to the road, and as a road is laid on the ground, the edge of either climbed up or
    /// down that step: a white sawtooth along the cutting, up to 7 m high (Almada).
    ///
    /// <para>Here a wall stands along the upper road's edge as drawn, its face never over the lower road's lanes. The ground is
    /// the lower road's up to <see cref="Band"/> behind the wall, under the upper road, and the upper road's from there, so the step of
    /// the ground is hidden behind the wall and no ground stands above either road. The upper road keeps its level out to
    /// its edge (<see cref="RoadShelf"/>). Where there is room for a 1:1.5 slope the slope stays, and where there is room for
    /// part of one the slope goes up to the wall's foot. Free of Unity: tested in .NET (<c>SideWallsTests</c>).</para>
    /// </summary>
    public sealed class SideWalls
    {
        /// <summary>How far behind the wall, under the upper road, the ground is still the lower road's, metres: more than a cell of the 0.5 m detail, corner to corner.</summary>
        public const float Band = 0.75f;

        /// <summary>The wall stands this far outside the upper road's edge, metres: half its thickness (<see cref="Waterworks.RoadWallOffsetM"/>).</summary>
        public const float Offset = Waterworks.RoadWallOffsetM;

        /// <summary>A wall stands where the step is this high somewhere, and goes on both ways while it is as high as the second, metres: carriageways half a metre apart in height keep their reserve.</summary>
        public const float LeastStep = 0.75f, GoesOnTo = WaterworksDesign.MinStepM;

        /// <summary>Roads drawn over each other by more than this are no neighbours: one passes over the other, or they join, metres.</summary>
        public const float MostOverlap = 1.7f;

        /// <summary>Cross-sections are this far apart, metres.</summary>
        public const float Station = 2f;

        /// <summary>The shortest wall worth building, metres.</summary>
        const float LeastLength = 4f;

        /// <summary>The lower road has the ground as far as this past its edge, level, before the slope beside it starts, metres (as <see cref="Terraformer.GradeRoadBed"/>).</summary>
        const float Shoulder = 1f;

        /// <summary>How far inside each road's edge the ground is put right, metres: past the furthest the other's bed reached.</summary>
        const float Repair = 3f;

        /// <summary>A road that reaches no further out than this past the edge is the road's own next piece, metres.</summary>
        const float SameEdge = 0.1f;

        const float Cell = 16f;

        /// <summary>The cosine of the widest angle between two roads that lie side by side.</summary>
        const float Along = 0.9f;

        /// <summary>A road on the ground, as drawn.</summary>
        public sealed class Road
        {
            /// <summary>Its two edges at each cross-section, left and right looking along it.</summary>
            public float2[] Left, Right;

            /// <summary>Its level there, metres; NaN where it is not on the ground (a bridge, a tunnel).</summary>
            public float[] Level;
        }

        /// <summary>A wall along one road's edge, held up to that road's level.</summary>
        public sealed class Wall
        {
            /// <summary>The upper road, and whether it lies on the left of the line.</summary>
            public int Road;
            public bool RoadLeft;

            /// <summary>The line, along the upper road.</summary>
            public float[] Xs, Zs;

            /// <summary>The upper road's level, and the ground at the wall's foot, metres.</summary>
            public float[] Tops, Feet;

            /// <summary>The lower road's level, and how far from the line its edge is, metres.</summary>
            public float[] Lower, Away;

            /// <summary>Whether the upper road goes on over the ground past the line's start and its end: at a tunnel's mouth the lower road is gone, but not the hole its bed made in the upper one's.</summary>
            public bool OnAtStart, OnAtEnd;

            public int Count => Xs.Length;

            /// <summary>The box its ground lies in: least east and north, most east and north; only that beside the piece of it from point <paramref name="from"/> to <paramref name="to"/>.</summary>
            public float4 Box(int from, int to)
            {
                var box = new float4(float.MaxValue, float.MaxValue, float.MinValue, float.MinValue);
                for (int k = from; k <= to; k++)
                {
                    float reach = math.max(Away[k], Band) + Repair;
                    box = new float4(math.min(box.xy, new float2(Xs[k], Zs[k]) - reach), math.max(box.zw, new float2(Xs[k], Zs[k]) + reach));
                }

                return box;
            }

            /// <summary>
            /// The ground at a place: the upper road's level behind the wall, the lower road's before it with its slope up to the wall's
            /// foot, and <paramref name="ground"/> anywhere else.
            /// </summary>
            public float Height(float x, float z, float ground)
            {
                float best = float.MaxValue, behind = 0f, t = 0f;
                int at = -1;
                bool past = false;
                for (int k = 1; k < Count; k++)
                {
                    float dx = Xs[k] - Xs[k - 1], dz = Zs[k] - Zs[k - 1];
                    float length = (float)Math.Sqrt(dx * dx + dz * dz);
                    if (length < 1e-3f) continue;
                    float along = ((x - Xs[k - 1]) * dx + (z - Zs[k - 1]) * dz) / length;
                    float u = math.saturate(along / length);
                    float ox = x - (Xs[k - 1] + dx * u), oz = z - (Zs[k - 1] + dz * u);
                    float off = ox * ox + oz * oz;
                    if (off >= best) continue;
                    best = off;
                    t = u;
                    // Not past either end, but for a little, where the next road's wall goes on from this one's.
                    float before = k == 1 ? -along : 0f, after = k == Count - 1 ? along - length : 0f;
                    past = before > PastEnd || after > PastEnd;
                    at = before > (OnAtStart ? Station : PastEnd) || after > (OnAtEnd ? Station : PastEnd) ? -1 : k;
                    float left = ((z - Zs[k - 1]) * dx - (x - Xs[k - 1]) * dz) / length;
                    behind = (RoadLeft ? left : -left) >= 0f ? (float)Math.Sqrt(off) : -(float)Math.Sqrt(off);
                }

                if (at < 0 || (past && behind < Band)) return ground;
                if (behind >= Band) return behind <= Band + Repair ? math.lerp(Tops[at - 1], Tops[at], t) : ground;
                float away = math.lerp(Away[at - 1], Away[at], t), beyond = away + behind;   // from the lower road's edge towards the wall
                return beyond < -Repair ? ground : Rise(math.lerp(Lower[at - 1], Lower[at], t), math.min(beyond, away));
            }
        }

        /// <summary>How far past its ends a wall still has the ground, metres: the next road's wall may go on from there at a small angle.</summary>
        internal const float PastEnd = 0.5f;

        /// <summary>The ground <paramref name="beyond"/> metres outside a road's edge, going up from it as steeply as a cutting's side.</summary>
        static float Rise(float level, float beyond) => level + math.max(0f, beyond - Shoulder) * CorridorShape.EmbankmentSlope;

        /// <summary>The walls between these roads, in the roads' order, each road's left side first.</summary>
        public static List<Wall> Find(IReadOnlyList<Road> roads)
        {
            var walls = new List<Wall>();
            var cells = new Dictionary<(int, int), List<(int Road, int K)>>();
            for (int r = 0; r < roads.Count; r++)
            {
                Road road = roads[r];
                for (int k = 1; k < road.Level.Length; k++)
                {
                    if (float.IsNaN(road.Level[k]) || float.IsNaN(road.Level[k - 1])) continue;
                    float2 low = math.min(math.min(road.Left[k - 1], road.Left[k]), math.min(road.Right[k - 1], road.Right[k]));
                    float2 high = math.max(math.max(road.Left[k - 1], road.Left[k]), math.max(road.Right[k - 1], road.Right[k]));
                    for (int i = CellOf(low.x); i <= CellOf(high.x); i++)
                    {
                        for (int j = CellOf(low.y); j <= CellOf(high.y); j++)
                        {
                            if (!cells.TryGetValue((i, j), out List<(int, int)> list)) cells[(i, j)] = list = new List<(int, int)>();
                            list.Add((r, k));
                        }
                    }
                }
            }

            for (int r = 0; r < roads.Count; r++)
            {
                Side(roads, r, true, cells, walls);
                Side(roads, r, false, cells, walls);
            }

            return walls;
        }

        static int CellOf(float v) => (int)Math.Floor(v / Cell);

        static void Side(IReadOnlyList<Road> roads, int r, bool left, Dictionary<(int, int), List<(int Road, int K)>> cells, List<Wall> walls)
        {
            Road road = roads[r];
            float highest = 0f;
            var run = new List<(float2 At, float Top, float Foot, float Lower, float Away)>();
            for (int k = 0; k <= road.Level.Length; k++)
            {
                if (k < road.Level.Length && Step(roads, r, k, left, cells, out (float2, float, float, float, float) point, out float step) && step >= GoesOnTo)
                {
                    highest = math.max(highest, step);
                    run.Add(point);
                    continue;
                }

                if (highest >= LeastStep) Build(road, r, k - run.Count, left, run, walls);
                run.Clear();
                highest = 0f;
            }
        }

        static void Build(Road road, int r, int from, bool left, List<(float2 At, float Top, float Foot, float Lower, float Away)> run, List<Wall> walls)
        {
            float length = 0f;
            for (int k = 1; k < run.Count; k++) length += math.distance(run[k - 1].At, run[k].At);
            if (length < LeastLength) return;
            int n = run.Count;
            var wall = new Wall
            {
                OnAtStart = from > 0 && !float.IsNaN(road.Level[from - 1]),
                OnAtEnd = from + n < road.Level.Length && !float.IsNaN(road.Level[from + n]),
                Road = r,
                RoadLeft = !left,
                Xs = new float[n], Zs = new float[n], Tops = new float[n], Feet = new float[n], Lower = new float[n], Away = new float[n],
            };
            for (int k = 0; k < n; k++)
            {
                wall.Xs[k] = run[k].At.x;
                wall.Zs[k] = run[k].At.y;
                wall.Tops[k] = run[k].Top;
                wall.Feet[k] = run[k].Foot;
                wall.Lower[k] = run[k].Lower;
                wall.Away[k] = run[k].Away;
            }

            walls.Add(wall);
        }

        /// <summary>The step down from a road's edge at one cross-section to the next road beside it; false for none.</summary>
        static bool Step(IReadOnlyList<Road> roads, int r, int k, bool left, Dictionary<(int, int), List<(int Road, int K)>> cells,
            out (float2 At, float Top, float Foot, float Lower, float Away) point, out float step)
        {
            point = default;
            step = 0f;
            Road road = roads[r];
            float level = road.Level[k];
            if (float.IsNaN(level)) return false;
            float2 edge = left ? road.Left[k] : road.Right[k];
            float2 outward = math.normalizesafe(left ? road.Left[k] - road.Right[k] : road.Right[k] - road.Left[k]);
            if (math.lengthsq(outward) < 0.5f) return false;

            // As far out as the highest wall's step would need to be a slope.
            float reach = Shoulder + Waterworks.MaxStepWallM / CorridorShape.EmbankmentSlope;
            float2 a = edge - outward * MostOverlap, b = edge + outward * reach;
            float nearest = float.MaxValue, lower = float.NaN;
            bool beside = false;
            for (int i = CellOf(math.min(a.x, b.x)); i <= CellOf(math.max(a.x, b.x)); i++)
            {
                for (int j = CellOf(math.min(a.y, b.y)); j <= CellOf(math.max(a.y, b.y)); j++)
                {
                    if (!cells.TryGetValue((i, j), out List<(int, int)> list)) continue;
                    foreach ((int o, int m) in list)
                    {
                        if (o == r) continue;
                        Road other = roads[o];
                        // Either edge tells how far off the road's nearer one is: the line across may meet them in two pieces.
                        for (int side = 0; side < 2; side++)
                        {
                            float2[] line = side == 0 ? other.Left : other.Right, across = side == 0 ? other.Right : other.Left;
                            if (!Meets(edge, outward, line[m - 1], line[m], out float at, out float t)) continue;
                            float over = math.dot(math.lerp(across[m - 1] - line[m - 1], across[m] - line[m], t), outward);
                            float gap = math.min(at, at + over);
                            if (math.max(at, at + over) < SameEdge || gap > reach || gap >= nearest) continue;
                            float2 way = math.normalizesafe(line[m] - line[m - 1]);
                            // Whatever lies there first ends the search, a road that joins or crosses too: what is past it is not beside this one.
                            beside = gap >= -MostOverlap && math.abs(way.x * outward.y - way.y * outward.x) >= Along;
                            nearest = gap;
                            lower = math.lerp(other.Level[m - 1], other.Level[m], t);
                        }
                    }
                }
            }

            if (!beside || lower >= level) return false;
            // In the gap; with none, its face on the lower road's edge.
            float offset = math.min(Offset, nearest - Offset);
            float foot = Rise(lower, nearest - offset);
            step = level - foot;
            if (step > Waterworks.MaxStepWallM) return false;
            point = (edge + outward * offset, level, foot, lower, nearest - offset);
            return true;
        }

        /// <summary>Where the line from <paramref name="from"/> along <paramref name="way"/> (either way) meets the piece from a to b: how far along it, and where on the piece.</summary>
        static bool Meets(float2 from, float2 way, float2 a, float2 b, out float distance, out float t)
        {
            float2 ab = b - a;
            float cross = way.x * ab.y - way.y * ab.x;
            distance = t = 0f;
            if (math.abs(cross) < 1e-5f) return false;
            float2 off = a - from;
            t = (off.x * way.y - off.y * way.x) / cross;
            distance = (off.x * ab.y - off.y * ab.x) / cross;
            return t >= -1e-3f && t <= 1.001f;
        }
    }

    /// <summary>
    /// The edge of a road that a retaining wall holds (<see cref="SideWalls"/>): the ground falls away just behind the wall, under the
    /// road, so the road's surface near it is laid at the level it has a little further in, straight out to its edge.
    /// </summary>
    public sealed class RoadShelf
    {
        /// <summary>From the wall to where the road lies on its own ground again, metres: past the <see cref="SideWalls.Band"/> and a cell of the 0.5 m detail, corner to corner.</summary>
        public const float Inset = 1.5f;

        /// <summary>How far beyond the wall's line the road may reach, metres.</summary>
        const float Over = 2f;

        readonly List<(float[] Xs, float[] Zs, bool RoadLeft, float4 Box)> m_Walls = new List<(float[], float[], bool, float4)>();

        public int Count => m_Walls.Count;

        public void Clear() => m_Walls.Clear();

        /// <summary>A wall along the road, the road on its left or its right.</summary>
        public void Add(float[] xs, float[] zs, bool roadLeft)
        {
            if (xs == null || zs == null || xs.Length < 2 || zs.Length < xs.Length) return;
            var box = new float4(float.MaxValue, float.MaxValue, float.MinValue, float.MinValue);
            for (int k = 0; k < xs.Length; k++) box = new float4(math.min(box.xy, new float2(xs[k], zs[k]) - 2f * Inset), math.max(box.zw, new float2(xs[k], zs[k]) + 2f * Inset));
            m_Walls.Add((xs, zs, roadLeft, box));
        }

        /// <summary>Where the ground under a place on the road is read: the place itself, or further in from the wall it is near.</summary>
        public float2 Under(float2 p)
        {
            foreach ((float[] xs, float[] zs, bool roadLeft, float4 box) in m_Walls)
            {
                if (p.x < box.x || p.y < box.y || p.x > box.z || p.y > box.w) continue;
                float best = float.MaxValue;
                float2 foot = p, inward = default;
                bool past = false;
                for (int k = 1; k < xs.Length; k++)
                {
                    var a = new float2(xs[k - 1], zs[k - 1]);
                    float2 ab = new float2(xs[k], zs[k]) - a;
                    float length = math.length(ab);
                    if (length < 1e-3f) continue;
                    float along = math.dot(p - a, ab) / length;
                    float2 q = a + ab * math.saturate(along / length);
                    float off = math.distancesq(p, q);
                    if (off >= best) continue;
                    best = off;
                    foot = q;
                    past = (k == 1 && along < -SideWalls.Station) || (k == xs.Length - 1 && along > length + SideWalls.Station);
                    inward = (roadLeft ? new float2(-ab.y, ab.x) : new float2(ab.y, -ab.x)) / length;
                }

                if (past || best > Inset * Inset + Over * Over) continue;
                float behind = math.dot(p - foot, inward);
                if (behind < Inset && behind > -Over) p += inward * (Inset - behind);
            }

            return p;
        }
    }
}
