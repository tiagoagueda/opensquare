using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Terrain
{
    /// <summary>How a river of an invented map ends (<see cref="MapLayouts.RiverPaths"/>).</summary>
    public enum RiverEnd
    {
        /// <summary>It runs from its side to the sea.</summary>
        Sea,

        /// <summary>It runs from its side into the lake in the middle.</summary>
        Lake,

        /// <summary>It runs from its side to where the rivers meet; one of them then leaves the map (the lowest).</summary>
        Confluence,

        /// <summary>It rises inland and leaves the map by its side.</summary>
        Spring,

        /// <summary>It drains the lake in the middle: from the lake to the lowest side, falling all the way.</summary>
        Outlet,

        /// <summary>
        /// It joins a bigger river (<see cref="RiverPath.Into"/>) where their courses would have crossed, and ends on
        /// that river's line; the bigger river carries on, wider, to its own end.
        /// </summary>
        Joins,

        /// <summary>
        /// It carries the rivers that meet away from where they meet, out by its side (the lowest):
        /// a <see cref="Confluence"/> river in the direction it flows (<see cref="MapLayouts.FlowOrder"/>).
        /// </summary>
        Exit,
    }

    /// <summary>
    /// The middle line of one river of an invented map, in the direction its water flows: from its side's edge to
    /// where it ends, for a spring from its source to the edge, and for a lake's outlet from the lake to the edge.
    /// </summary>
    public sealed class RiverPath
    {
        public MapSides Side;
        public RiverEnd End;
        public float[] X, Z;

        /// <summary>
        /// The river this one's water goes on into (its index in the list), or -1: the river it joins for
        /// <see cref="RiverEnd.Joins"/>, and, once in flow order, the exit for <see cref="RiverEnd.Confluence"/>.
        /// </summary>
        public int Into = -1;

        public int Count => X.Length;

        /// <summary>The line's length, metres.</summary>
        public float Length
        {
            get
            {
                float length = 0f;
                for (int k = 1; k < X.Length; k++) length += (float)Math.Sqrt((X[k] - X[k - 1]) * (X[k] - X[k - 1]) + (Z[k] - Z[k - 1]) * (Z[k] - Z[k - 1]));
                return length;
            }
        }
    }

    /// <summary>
    /// The shapes of invented maps laid out by side (issue #892): what each side
    /// of the map becomes (sea, land, a river, mountains) and whether there is a
    /// lake in the middle; where that puts land and water, where mountains rise
    /// and where the rivers run. The seed varies the shapes (shores, ridges,
    /// meanders) but never the directions, which are the player's. Unity-free
    /// and tested in .NET (<c>MapLayoutsTests</c>); <see cref="Shore"/> and
    /// <see cref="Ridge"/> run in <see cref="ProceduralHeightSource"/>'s Burst
    /// job, so they use only arithmetic and square roots. Positions are metres
    /// from the map's centre, x east and z north.
    /// </summary>
    public static class MapLayouts
    {
        /// <summary>Far from any shore: what <see cref="Shore"/> gives where there is no sea or lake.</summary>
        public const float Far = 1e7f;

        /// <summary>The island's strait to the mainland's headland, metres: well inside a bridge's reach (500 m).</summary>
        public const float IslandStrait = 200f;

        /// <summary>How fast a river's valley floor rises from where it ends, metres per metre (see <see cref="InventedRivers"/>).</summary>
        public const float RiverFall = 0.0015f;

        /// <summary>A river's valley floor above the sea where it ends, metres.</summary>
        public const float RiverFloorAtEnd = 1f;

        /// <summary>How far the sea keeps from the lake in the middle, metres: the lake never touches it.</summary>
        public const float LakeClearance = 150f;

        /// <summary>
        /// The side the island's mainland headland is on: the seed picks one of the four, so the road to the
        /// outside is not always to the south.
        /// </summary>
        public static MapSides IslandMainlandOf(uint seed) => (MapSides)(1 << (int)(Hash(seed, 0x15A4D, 7) >> 30));

        /// <summary>
        /// Metres to the shore of the sea, the lake or a pond: positive on land,
        /// negative in the water. Rivers are not shores: see <see cref="RiverPaths"/>.
        /// Only meaningful with <see cref="MapLayout.Sides"/>.
        /// </summary>
        public static float Shore(in ProceduralSettings s, float width, float length, float x, float z)
        {
            if (s.Layout != MapLayout.Sides) return Far;
            float level = Saturate(s.SeaShare);
            MapSides sea = SidesOf(s, SideKind.Sea);
            float shore = SeaShore(s, width, length, x, z);

            if (s.Middle == MiddleKind.Lake) shore = Min(shore, LakeShoreBeside(s, width, length, x, z, shore));
            else if (sea == MapSides.None)
            {
                // Ponds lie in the lowland, never up in the mountains.
                shore = Max(Ponds(s.Seed, level, width, length, x, z, CorridorSide(s)), (Ridge(s, width, length, x, z) - 0.05f) * 1000f);
            }

            return shore;
        }

        /// <summary>
        /// Metres to the shore of the sea alone, as <see cref="Shore"/> without the lake or ponds: <see cref="Far"/>
        /// where no side is sea. The sea on all four sides is an island, with the headland the road to the outside needs.
        /// </summary>
        public static float SeaShore(in ProceduralSettings s, float width, float length, float x, float z)
        {
            if (s.Layout != MapLayout.Sides) return Far;
            float level = Saturate(s.SeaShare);
            MapSides sea = SidesOf(s, SideKind.Sea);
            if (sea == MapSides.All) return IslandShore(s.Seed, level, width, length, x, z);
            return sea != MapSides.None ? CoastShore(s.Seed, sea, level, width, length, x, z) : Far;
        }

        /// <summary>
        /// Metres to the shore of the lake in the middle, positive on land and negative in the water, with the sea kept
        /// <see cref="LakeClearance"/> metres off it; <see cref="Far"/> when the middle is land.
        /// </summary>
        public static float LakeShoreAt(in ProceduralSettings s, float width, float length, float x, float z)
        {
            if (s.Layout != MapLayout.Sides || s.Middle != MiddleKind.Lake) return Far;
            return LakeShoreBeside(s, width, length, x, z, SeaShore(s, width, length, x, z));
        }

        // The lake's shore with the sea's shore (metres, Far for none) already worked out here.
        internal static float LakeShoreBeside(in ProceduralSettings s, float width, float length, float x, float z, float sea)
        {
            float shore = LakeShore(s.Seed, Saturate(s.SeaShare), width, length, x, z);
            return sea >= Far ? shore : Max(shore, LakeClearance - sea);
        }

        /// <summary>
        /// How high the lake's water stands above the sea, metres: its outlet river falls from it to the lowest
        /// side at <see cref="RiverFall"/> and ends <see cref="RiverFloorAtEnd"/> above the sea, and the lake is a metre
        /// above where that river's floor would begin. Zero when the middle is not a lake.
        /// </summary>
        public static float LakeLevel(in ProceduralSettings s, float width, float length)
        {
            if (s.Layout != MapLayout.Sides || s.Middle != MiddleKind.Lake) return 0f;
            (float cx, float cz) = LakeCentre(s.Seed, width, length);
            (float ex, float ez) = EdgePoint(s.Seed, LakeOutlet(s), width, length);
            float dx = ex - cx, dz = ez - cz;
            return RiverFloorAtEnd + 1f + RiverFall * (float)Math.Sqrt(dx * dx + dz * dz);
        }

        /// <summary>
        /// How much the land is raised around a lake, metres: the lake's level at its shore, and from there the
        /// ground rises a little faster than the rivers' floors do, so the rivers that run into the lake fall to it and
        /// the outlet falls away from it. Zero when the middle is not a lake.
        /// </summary>
        public static float LakeUplift(in ProceduralSettings s, float width, float length, float x, float z)
        {
            if (s.Layout != MapLayout.Sides || s.Middle != MiddleKind.Lake) return 0f;
            (float cx, float cz) = LakeCentre(s.Seed, width, length);
            float dx = x - cx, dz = z - cz;
            return LakeLevel(s, width, length) + 1.25f * RiverFall * (float)Math.Sqrt(dx * dx + dz * dz);
        }

        /// <summary>
        /// The side the lake in the middle drains to by a river, the lowest: a sea side if there is one (the island's
        /// mainland side not counted), else land, else a river side, else mountains; the seed picks among equals.
        /// </summary>
        public static MapSides LakeOutlet(in ProceduralSettings s)
        {
            MapSides skip = SidesOf(s, SideKind.Sea) == MapSides.All ? IslandMainlandOf(s.Seed) : MapSides.None;
            int best = 9;
            MapSides pick = MapSides.South;
            float luck = -2f;
            for (int k = 0; k < 4; k++)
            {
                MapSides side = (MapSides)(1 << k);
                if (side == skip) continue;
                int rank = s.Side(side) switch { SideKind.Sea => 0, SideKind.Land => 1, SideKind.River => 2, _ => 3 };
                float roll = Rand(s.Seed, 0x1A4E0 + k, 3);
                if (rank < best || (rank == best && roll > luck))
                {
                    best = rank;
                    pick = side;
                    luck = roll;
                }
            }

            return pick;
        }

        /// <summary>0 to 1: how much the mountain sides raise the ground here.</summary>
        public static float Ridge(in ProceduralSettings s, float width, float length, float x, float z)
        {
            if (s.Layout != MapLayout.Sides) return 0f;
            float ridge = 0f;
            for (int k = 0; k < 4; k++)
            {
                MapSides side = (MapSides)(1 << k);
                if (s.Side(side) != SideKind.Mountains) continue;
                float extent = Extent(side, width, length), cross = Cross(side, width, length);
                float band = 0.35f * extent;
                float wob = Wiggle(s.Seed ^ (0x51DEu + (uint)k), Along(side, x, z) / (0.2f * cross)) * 0.3f * band;
                ridge = Max(ridge, SmoothStep(band, 0.1f * band, Inward(side, width, length, x, z) - wob));
            }

            return ridge;
        }

        /// <summary>Whether the layout brings its own mountains (<see cref="Ridge"/>) instead of the noise's.</summary>
        public static bool HasRidges(in ProceduralSettings s) => s.Layout == MapLayout.Sides && SidesOf(s, SideKind.Mountains) != MapSides.None;

        /// <summary>The sides that are of one kind.</summary>
        public static MapSides SidesOf(in ProceduralSettings s, SideKind kind)
        {
            MapSides sides = MapSides.None;
            if (s.North == kind) sides |= MapSides.North;
            if (s.East == kind) sides |= MapSides.East;
            if (s.South == kind) sides |= MapSides.South;
            if (s.West == kind) sides |= MapSides.West;
            return sides;
        }

        /// <summary>The width of the rivers, metres, from the water level.</summary>
        public static float RiverWidth(float level) => Lerp(30f, 200f, Saturate(level));

        /// <summary>
        /// The width of a river below where others have joined it, metres: <paramref name="sources"/> is how many
        /// rivers' water it carries there (<see cref="RiverSources"/>). The width grows as the square root, up to twice
        /// <see cref="RiverWidth"/>.
        /// </summary>
        public static float JoinedRiverWidth(float level, int sources) => RiverWidth(level) * Min(2f, (float)Math.Sqrt(Max(1f, sources)));

        /// <summary>
        /// The width of a layout's rivers, metres: as chosen on the New game page (issue #960), narrow 30 m, medium
        /// 80 m, wide 160 m; or from the water level (<see cref="RiverWidth(float)"/>), as before the choice.
        /// </summary>
        public static float RiverWidth(in ProceduralSettings s) => s.Rivers switch
        {
            RiverSize.Narrow => 30f,
            RiverSize.Medium => 80f,
            RiverSize.Wide => 160f,
            _ => RiverWidth(s.SeaShare),
        };

        /// <summary><see cref="JoinedRiverWidth(float, int)"/> from <see cref="RiverWidth(in ProceduralSettings)"/>.</summary>
        public static float JoinedRiverWidth(in ProceduralSettings s, int sources) => RiverWidth(s) * Min(2f, (float)Math.Sqrt(Max(1f, sources)));

        /// <summary>
        /// The width of a river where its water drains (issue #959) at its source, metres: narrow 8 m, medium 15 m,
        /// wide 30 m, or from the water level, 8 to 30 m. It widens downstream with the area it drains
        /// (<see cref="DrainageRiverWidth"/>).
        /// </summary>
        public static float DrainageSourceWidth(in ProceduralSettings s) => s.Rivers switch
        {
            RiverSize.Narrow => 8f,
            RiverSize.Medium => 15f,
            RiverSize.Wide => 30f,
            _ => Lerp(8f, 30f, Saturate(s.SeaShare)),
        };

        /// <summary>
        /// The width of a river where its water drains, metres, where it drains <paramref name="area"/> square metres
        /// and a river begins at <paramref name="riverArea"/>: its source's width times the square root of the ratio, at most four times.
        /// </summary>
        public static float DrainageRiverWidth(in ProceduralSettings s, float area, float riverArea) =>
            DrainageSourceWidth(s) * Min(4f, (float)Math.Sqrt(Max(1f, area / Max(riverArea, 1f))));

        /// <summary>The depth of the rivers, metres, from the water level.</summary>
        public static float RiverDepth(float level) => Lerp(2f, 5f, Saturate(level));

        // ---------- Rivers ----------

        /// <summary>
        /// The rivers of the river sides, each in the direction it flows. With a
        /// lake in the middle every river side runs into the lake, and one river
        /// leaves it for the lowest side (<see cref="LakeOutlet"/>: the sea if
        /// there is any). With no lake each runs, meandering, to the sea (the
        /// opposite side if that is sea, else a neighbouring sea side), else to
        /// where the rivers meet near the middle; a lone river side with nowhere
        /// to go is a river that rises inland and leaves by that side. Where two
        /// rivers' courses would cross on land, the smaller (the shorter; never
        /// the lake's outlet) ends there as a tributary of the bigger
        /// (<see cref="RiverEnd.Joins"/>). Empty when there is no river side and
        /// no lake.
        /// </summary>
        public static List<RiverPath> RiverPaths(in ProceduralSettings s, float width, float length)
        {
            var paths = new List<RiverPath>();
            if (s.Layout != MapLayout.Sides) return paths;
            MapSides rivers = SidesOf(s, SideKind.River), sea = SidesOf(s, SideKind.Sea);
            bool lake = s.Middle == MiddleKind.Lake;
            MapSides outlet = lake ? LakeOutlet(s) : MapSides.None;
            if (rivers == MapSides.None && !lake) return paths;
            // A river side that is the lake's lowest side drains it: its river is the outlet, not another way in.
            if (sea == MapSides.None) rivers &= ~outlet;
            int count = 0;
            for (int k = 0; k < 4; k++) if ((rivers & (MapSides)(1 << k)) != 0) count++;

            for (int k = 0; k < 4; k++)
            {
                MapSides side = (MapSides)(1 << k);
                if ((rivers & side) == 0) continue;
                (float ax, float az) = EdgePoint(s.Seed, side, width, length);
                float bx, bz;
                RiverEnd end;
                if (lake)
                {
                    // Into the lake, whatever else there is: its outlet carries the water on (#957).
                    (bx, bz) = InLake(s, width, length, ax, az);
                    end = RiverEnd.Lake;
                }
                else if (sea != MapSides.None)
                {
                    (bx, bz) = EdgePoint(s.Seed, SeaTarget(side, sea), width, length);
                    end = RiverEnd.Sea;
                }
                else if (count > 1)
                {
                    (bx, bz) = Confluence(s.Seed, width, length);
                    end = RiverEnd.Confluence;
                }
                else
                {
                    // A spring inland, 60 % of the way across: the river runs from it out by its side.
                    float inward = 0.6f * Extent(side, width, length);
                    (bx, bz) = (ax, az);
                    (ax, az) = Step(side, ax, az, inward);
                    end = RiverEnd.Spring;
                }

                (float[] xs, float[] zs) = Meander(s.Seed ^ (0x7177u + (uint)k), ax, az, bx, bz, width, length);
                var path = new RiverPath { Side = side, End = end, X = xs, Z = zs };
                if (end == RiverEnd.Lake) KeepUntilLake(s, width, length, path);
                paths.Add(path);
            }

            if (lake)
            {
                // The lake drains by a river from its shore to the lowest side, never back across the lake.
                (float ex, float ez) = EdgePoint(s.Seed, outlet, width, length);
                (float ox, float oz) = InLake(s, width, length, ex, ez);
                (float[] xs, float[] zs) = Meander(s.Seed ^ 0x0071E7u, ox, oz, ex, ez, width, length);
                var path = new RiverPath { Side = outlet, End = RiverEnd.Outlet, X = xs, Z = zs };
                KeepFromLake(s, width, length, path);
                paths.Add(path);
            }

            JoinWhereTheyCross(s, width, length, paths);
            return paths;
        }

        // A river into the lake ends where its line first reaches the lake (looked for every few metres): it never runs
        // on across it, nor grazes its shore before it.
        const int ShoreSteps = 8;

        static void KeepUntilLake(in ProceduralSettings s, float width, float length, RiverPath path)
        {
            for (int k = 1; k < path.Count; k++)
            {
                for (int step = 1; step <= ShoreSteps; step++)
                {
                    float t = step / (float)ShoreSteps;
                    float x = Lerp(path.X[k - 1], path.X[k], t), z = Lerp(path.Z[k - 1], path.Z[k], t);
                    if (!(LakeShoreAt(s, width, length, x, z) < 0f)) continue;
                    Cut(path, 0, k);
                    path.X[k] = x;
                    path.Z[k] = z;
                    return;
                }
            }
        }

        // The outlet starts where its line last leaves the lake: it never runs back into it.
        static void KeepFromLake(in ProceduralSettings s, float width, float length, RiverPath path)
        {
            for (int k = path.Count - 1; k > 0; k--)
            {
                for (int step = ShoreSteps - 1; step >= 0; step--)
                {
                    float t = step / (float)ShoreSteps;
                    float x = Lerp(path.X[k - 1], path.X[k], t), z = Lerp(path.Z[k - 1], path.Z[k], t);
                    if (!(LakeShoreAt(s, width, length, x, z) < 0f)) continue;
                    Cut(path, k - 1, path.Count - 1);
                    path.X[0] = x;
                    path.Z[0] = z;
                    return;
                }
            }
        }

        // Keeps the points from..to of a line.
        static void Cut(RiverPath path, int from, int to)
        {
            int n = to - from + 1;
            var xs = new float[n];
            var zs = new float[n];
            Array.Copy(path.X, from, xs, 0, n);
            Array.Copy(path.Z, from, zs, 0, n);
            path.X = xs;
            path.Z = zs;
        }

        // Where two courses would cross on land, the smaller river ends there, on the bigger one's line. The rivers are
        // settled biggest first, so each joins one whose course is already settled; the outlet counts as the biggest,
        // as it carries all the lake's water, so the water never runs back to the lake. Rivers that meet where they
        // were meant to (at the confluence, at the sea or in the lake) do not cross.
        static void JoinWhereTheyCross(in ProceduralSettings s, float width, float length, List<RiverPath> paths)
        {
            int n = paths.Count;
            if (n < 2) return;
            var size = new float[n];
            var order = new int[n];
            for (int i = 0; i < n; i++)
            {
                size[i] = paths[i].End == RiverEnd.Outlet ? float.MaxValue : paths[i].Length;
                order[i] = i;
            }

            // Biggest first; the side's order among equals. An insertion sort: a fixed order on every machine.
            for (int i = 1; i < n; i++)
            {
                int v = order[i], j = i - 1;
                while (j >= 0 && (size[order[j]] < size[v] || (size[order[j]] == size[v] && order[j] > v)))
                {
                    order[j + 1] = order[j];
                    j--;
                }

                order[j + 1] = v;
            }

            (float cx, float cz) = Confluence(s.Seed, width, length);
            for (int r = 1; r < n; r++)
            {
                RiverPath small = paths[order[r]];
                int bestSeg = int.MaxValue, into = -1;
                float bestT = 2f;
                for (int q = 0; q < r; q++)
                {
                    RiverPath big = paths[order[q]];
                    bool meet = small.End == RiverEnd.Confluence && big.End == RiverEnd.Confluence;
                    foreach ((int seg, float t) in Crossings(small, big))
                    {
                        if (seg > bestSeg || (seg == bestSeg && t >= bestT)) break;
                        float px = Lerp(small.X[seg], small.X[seg + 1], t), pz = Lerp(small.Z[seg], small.Z[seg + 1], t);
                        if (meet && Sq(px - cx) + Sq(pz - cz) < 1f) continue; // where they were meant to meet
                        if (InWater(s, width, length, px, pz)) continue;
                        bestSeg = seg;
                        bestT = t;
                        into = order[q];
                        break;
                    }
                }

                if (into < 0) continue;
                float jx = Lerp(small.X[bestSeg], small.X[bestSeg + 1], bestT), jz = Lerp(small.Z[bestSeg], small.Z[bestSeg + 1], bestT);
                Cut(small, 0, bestSeg + 1);
                small.X[bestSeg + 1] = jx;
                small.Z[bestSeg + 1] = jz;
                small.End = RiverEnd.Joins;
                small.Into = into;
            }
        }

        // Segments are looked at in runs of this many, each run skipped whole when its bounds are far.
        const int Run = 8;

        /// <summary>
        /// Where line <paramref name="b"/> crosses line <paramref name="a"/>, in order along a: a's segment (from its
        /// point seg to seg + 1) and how far along it (0 to 1).
        /// </summary>
        public static List<(int seg, float t)> Crossings(RiverPath a, RiverPath b)
        {
            var found = new List<(int seg, float t)>();
            int runs = (b.Count - 2) / Run + 1;
            var box = new float[4 * runs];
            for (int c = 0; c < runs; c++)
            {
                float x0 = Far, z0 = Far, x1 = -Far, z1 = -Far;
                for (int m = c * Run; m <= Math.Min(b.Count - 1, (c + 1) * Run); m++)
                {
                    x0 = Min(x0, b.X[m]);
                    z0 = Min(z0, b.Z[m]);
                    x1 = Max(x1, b.X[m]);
                    z1 = Max(z1, b.Z[m]);
                }

                box[4 * c] = x0;
                box[4 * c + 1] = z0;
                box[4 * c + 2] = x1;
                box[4 * c + 3] = z1;
            }

            for (int k = 1; k < a.Count; k++)
            {
                float x0 = Min(a.X[k - 1], a.X[k]), x1 = Max(a.X[k - 1], a.X[k]), z0 = Min(a.Z[k - 1], a.Z[k]), z1 = Max(a.Z[k - 1], a.Z[k]);
                int from = found.Count;
                for (int c = 0; c < runs; c++)
                {
                    if (box[4 * c] > x1 || box[4 * c + 2] < x0 || box[4 * c + 1] > z1 || box[4 * c + 3] < z0) continue;
                    for (int m = c * Run + 1; m <= Math.Min(b.Count - 1, (c + 1) * Run); m++)
                    {
                        if (Crossing(a.X[k - 1], a.Z[k - 1], a.X[k], a.Z[k], b.X[m - 1], b.Z[m - 1], b.X[m], b.Z[m], out float t)) found.Add((k - 1, t));
                    }
                }

                // This segment's crossings in order along it.
                for (int i = from + 1; i < found.Count; i++)
                {
                    (int seg, float t) v = found[i];
                    int j = i - 1;
                    while (j >= from && found[j].t > v.t)
                    {
                        found[j + 1] = found[j];
                        j--;
                    }

                    found[j + 1] = v;
                }
            }

            return found;
        }

        /// <summary>Whether a point is in the sea or the lake: rivers meeting there are in open water, not crossing.</summary>
        static bool InWater(in ProceduralSettings s, float width, float length, float x, float z) =>
            SeaShore(s, width, length, x, z) < 0f || LakeShoreAt(s, width, length, x, z) < 0f;

        /// <summary>
        /// Whether the segments a-b and c-d cross, with <paramref name="t"/> how far along a-b (0 to 1); segments that
        /// only touch at an end of c-d count, parallel ones do not.
        /// </summary>
        public static bool Crossing(float ax, float az, float bx, float bz, float cx, float cz, float dx, float dz, out float t)
        {
            t = 0f;
            float rx = bx - ax, rz = bz - az, sx = dx - cx, sz = dz - cz;
            float denom = rx * sz - rz * sx;
            if (Abs(denom) < 1e-9f) return false;
            float qx = cx - ax, qz = cz - az;
            float ta = (qx * sz - qz * sx) / denom, tc = (qx * rz - qz * rx) / denom;
            if (ta < 0f || ta > 1f || tc < 0f || tc > 1f) return false;
            t = ta;
            return true;
        }

        /// <summary>
        /// The rivers as their water flows, from <see cref="RiverPaths"/>: where several rivers meet with no sea or lake
        /// to run to, <paramref name="exit"/> (one of the <see cref="RiverEnd.Confluence"/> rivers, the lowest) is turned
        /// round to carry their water out by its side (<see cref="RiverEnd.Exit"/>), and every other confluence river
        /// flows <see cref="RiverPath.Into"/> it. A copy: the paths given are not changed. With no confluence,
        /// <paramref name="exit"/> is -1.
        /// </summary>
        public static List<RiverPath> FlowOrder(List<RiverPath> paths, int exit)
        {
            var flowing = new List<RiverPath>(paths.Count);
            for (int i = 0; i < paths.Count; i++)
            {
                RiverPath p = paths[i];
                var copy = new RiverPath { Side = p.Side, End = p.End, X = (float[])p.X.Clone(), Z = (float[])p.Z.Clone(), Into = p.Into };
                if (i == exit)
                {
                    Array.Reverse(copy.X);
                    Array.Reverse(copy.Z);
                    copy.End = RiverEnd.Exit;
                    copy.Into = -1;
                }
                else if (exit >= 0 && p.End == RiverEnd.Confluence)
                {
                    copy.Into = exit;
                }

                flowing.Add(copy);
            }

            return flowing;
        }

        /// <summary>
        /// The confluence river that should carry the others' water out (<see cref="FlowOrder"/>): of those that still
        /// reach the confluence and that no other river joins, the one whose edge is lowest by <paramref name="heightAtEdge"/>
        /// (the first of equals); -1 when no river ends at a confluence.
        /// </summary>
        public static int ConfluenceExit(List<RiverPath> paths, Func<float, float, float> heightAtEdge)
        {
            int exit = -1;
            bool joinedExit = true;
            float lowest = float.MaxValue;
            for (int i = 0; i < paths.Count; i++)
            {
                if (paths[i].End != RiverEnd.Confluence) continue;
                bool joined = paths.Exists(p => p.End == RiverEnd.Joins && p.Into == i);
                float h = heightAtEdge(paths[i].X[0], paths[i].Z[0]);
                if (exit < 0 || (joinedExit && !joined) || (joined == joinedExit && h < lowest))
                {
                    exit = i;
                    joinedExit = joined;
                    lowest = h;
                }
            }

            return exit;
        }

        /// <summary>
        /// The height of each river's valley floor over the sea at each point of its line, for rivers in flow order
        /// (<see cref="FlowOrder"/>): <see cref="RiverFloorAtEnd"/> where a river reaches the sea or leaves the map,
        /// the lake's level where it runs into the lake, and the river's own floor where a tributary joins it; from
        /// there each floor rises <see cref="RiverFall"/> upstream. The lake's outlet falls from the lake's level to
        /// <see cref="RiverFloorAtEnd"/> whatever its length. So no floor ever rises downstream, through the lake
        /// and where rivers meet.
        /// </summary>
        public static float[][] RiverFloors(in ProceduralSettings s, float width, float length, List<RiverPath> flowing)
        {
            int n = flowing.Count;
            float lake = LakeLevel(s, width, length);
            var floors = new float[n][];
            var tails = new float[n][];
            var falls = new float[n];
            for (int i = 0; i < n; i++)
            {
                RiverPath p = flowing[i];
                var tail = new float[p.Count];
                for (int k = p.Count - 2; k >= 0; k--) tail[k] = tail[k + 1] + Distance(p.X[k], p.Z[k], p.X[k + 1], p.Z[k + 1]);
                tails[i] = tail;
                falls[i] = p.End == RiverEnd.Outlet ? (lake - RiverFloorAtEnd) / Max(tail[0], 1f) : RiverFall;
            }

            var done = new bool[n];
            var atEnd = new float[n];
            for (int pass = 0; pass <= n; pass++)
            {
                for (int i = 0; i < n; i++)
                {
                    if (done[i]) continue;
                    RiverPath p = flowing[i];
                    int into = p.Into;
                    if (into >= 0 && into < n && into != i)
                    {
                        // A tributary's floor ends at its river's floor where it joins.
                        if (!done[into] && pass < n) continue;
                        (int seg, float t) = Nearest(flowing[into], p.X[p.Count - 1], p.Z[p.Count - 1]);
                        float[] f = floors[into];
                        atEnd[i] = f == null ? RiverFloorAtEnd : f[seg] + (f[seg + 1] - f[seg]) * t; // null only for a loop, which RiverPaths never makes
                    }
                    else
                    {
                        atEnd[i] = p.End == RiverEnd.Lake ? lake : RiverFloorAtEnd;
                    }

                    var floor = new float[p.Count];
                    for (int k = 0; k < p.Count; k++) floor[k] = atEnd[i] + tails[i][k] * falls[i];
                    floors[i] = floor;
                    done[i] = true;
                }
            }

            return floors;
        }

        /// <summary>
        /// How many rivers' water each river carries where it ends, for rivers in flow order (<see cref="FlowOrder"/>),
        /// with <paramref name="atStart"/> what it carries where it starts: one for a river from its side, the lake's
        /// rivers (at least one) for the lake's outlet, and the rivers that meet for a confluence's exit. The
        /// tributaries that join along the way add theirs where they join (<see cref="JoinedRiverWidth"/>).
        /// </summary>
        public static int[] RiverSources(List<RiverPath> flowing, out int[] atStart)
        {
            int n = flowing.Count;
            var total = new int[n];
            atStart = new int[n];
            var done = new bool[n];
            for (int pass = 0; pass <= n; pass++)
            {
                for (int i = 0; i < n; i++)
                {
                    if (done[i]) continue;
                    RiverPath p = flowing[i];
                    int first = 0, joined = 0;
                    bool ready = true;
                    for (int j = 0; j < n && ready; j++)
                    {
                        RiverPath q = flowing[j];
                        bool feeds = (q.Into == i && j != i) || (p.End == RiverEnd.Outlet && q.End == RiverEnd.Lake);
                        if (!feeds) continue;
                        if (!done[j] && pass < n) ready = false; // after n passes only a loop is left: counted as it stands
                        else if (q.End == RiverEnd.Lake || q.End == RiverEnd.Confluence) first += total[j];
                        else joined += total[j];
                    }

                    if (!ready) continue;
                    first = Math.Max(1, first); // its own water, the lake's, or the rivers' that meet
                    atStart[i] = first;
                    total[i] = first + joined;
                    done[i] = true;
                }
            }

            return total;
        }

        /// <summary>The segment of a line nearest a point (from its point seg to seg + 1), and how far along it (0 to 1).</summary>
        public static (int seg, float t) Nearest(RiverPath line, float x, float z)
        {
            float best = float.MaxValue, bestT = 0f;
            int seg = 0;
            for (int k = 1; k < line.Count; k++)
            {
                float d = SegmentDistanceSq(x, z, line.X[k - 1], line.Z[k - 1], line.X[k], line.Z[k]);
                if (d >= best) continue;
                best = d;
                seg = k - 1;
                float dx = line.X[k] - line.X[k - 1], dz = line.Z[k] - line.Z[k - 1];
                bestT = Saturate(((x - line.X[k - 1]) * dx + (z - line.Z[k - 1]) * dz) / Max(dx * dx + dz * dz, 1e-6f));
            }

            return (seg, bestT);
        }

        static float Distance(float ax, float az, float bx, float bz) => (float)Math.Sqrt((bx - ax) * (bx - ax) + (bz - az) * (bz - az));

        // A point in the lake just inside its shore, on the way from the lake's middle to (tx, tz): where a river meets the lake.
        static (float x, float z) InLake(in ProceduralSettings s, float width, float length, float tx, float tz)
        {
            (float cx, float cz) = LakeCentre(s.Seed, width, length);
            float dx = tx - cx, dz = tz - cz;
            float len = Max((float)Math.Sqrt(dx * dx + dz * dz), 1f);
            float lo = 0f, hi = 1f;
            for (int i = 0; i < 24; i++)
            {
                float mid = 0.5f * (lo + hi);
                if (LakeShoreAt(s, width, length, cx + dx * mid, cz + dz * mid) < 0f) lo = mid; else hi = mid;
            }

            float t = Max(0f, lo - 40f / len);
            return (cx + dx * t, cz + dz * t);
        }

        /// <summary>Metres from (x, z) to the nearest river's middle line; <see cref="Far"/> when there is none.</summary>
        public static float RiverDistance(List<RiverPath> paths, float x, float z)
        {
            float best = Far * Far;
            foreach (RiverPath path in paths)
            {
                for (int i = 1; i < path.Count; i++)
                {
                    best = Min(best, SegmentDistanceSq(x, z, path.X[i - 1], path.Z[i - 1], path.X[i], path.Z[i]));
                }
            }

            return (float)Math.Sqrt(best);
        }

        /// <summary>The square of the distance from (x, z) to the segment a-b.</summary>
        public static float SegmentDistanceSq(float x, float z, float ax, float az, float bx, float bz)
        {
            float dx = bx - ax, dz = bz - az;
            float t = Saturate(((x - ax) * dx + (z - az) * dz) / Max(dx * dx + dz * dz, 1e-6f));
            float px = ax + dx * t - x, pz = az + dz * t - z;
            return px * px + pz * pz;
        }

        /// <summary>Where a side's river enters or leaves the map: near the middle of the side, moved along it by the seed.</summary>
        public static (float x, float z) EdgePoint(uint seed, MapSides side, float width, float length)
        {
            float along = Wiggle(seed ^ (0xED6Eu + (uint)side), 0.5f) * 0.15f * Cross(side, width, length);
            return side switch
            {
                MapSides.North => (along, 0.5f * length),
                MapSides.South => (along, -0.5f * length),
                MapSides.East => (0.5f * width, along),
                _ => (-0.5f * width, along),
            };
        }

        // A point moved inwards from a side.
        static (float x, float z) Step(MapSides side, float x, float z, float inward) => side switch
        {
            MapSides.North => (x, z - inward),
            MapSides.South => (x, z + inward),
            MapSides.East => (x - inward, z),
            _ => (x + inward, z),
        };

        // The sea side a river from this side runs to: across if that is sea, else the next sea side clockwise, else anticlockwise.
        static MapSides SeaTarget(MapSides side, MapSides sea)
        {
            if ((sea & Opposite(side)) != 0) return Opposite(side);
            if ((sea & Next(side)) != 0) return Next(side);
            if ((sea & Next(Opposite(side))) != 0) return Next(Opposite(side));
            return side; // not reached: the river's own side is not sea
        }

        static MapSides Next(MapSides side) => side switch
        {
            MapSides.North => MapSides.East,
            MapSides.East => MapSides.South,
            MapSides.South => MapSides.West,
            _ => MapSides.North,
        };

        /// <summary>Where the rivers meet when they have no sea or lake to run to: near the middle.</summary>
        public static (float x, float z) Confluence(uint seed, float width, float length) =>
            (0.08f * width * Rand(seed, 0xC0F1, 1), 0.08f * length * Rand(seed, 0xC0F1, 2));

        // The lake's middle.
        static (float x, float z) LakeCentre(uint seed, float width, float length) =>
            (0.05f * width * Rand(seed, 0x1A4E, 1), 0.05f * length * Rand(seed, 0x1A4E, 2));

        // A meandering line from a to b: points about every 40 m or less, swinging up to a tenth of its length to either
        // side, none in the middle of its ends, and kept on the map.
        static (float[] x, float[] z) Meander(uint seed, float ax, float az, float bx, float bz, float width, float length)
        {
            float dx = bx - ax, dz = bz - az;
            float len = Max((float)Math.Sqrt(dx * dx + dz * dz), 1f);
            int n = (int)(len / Max(40f, len / 150f)) + 1;
            if (n < 8) n = 8;
            float nx = -dz / len, nz = dx / len;
            var xs = new float[n + 1];
            var zs = new float[n + 1];
            for (int i = 0; i <= n; i++)
            {
                float t = i / (float)n;
                float off = Wiggle(seed, t * 4f) * 0.1f * len * 4f * t * (1f - t);
                xs[i] = Clamp(ax + dx * t + nx * off, -0.5f * width, 0.5f * width);
                zs[i] = Clamp(az + dz * t + nz * off, -0.5f * length, 0.5f * length);
            }

            return (xs, zs);
        }

        // ---------- The shapes ----------

        static float CoastShore(uint seed, MapSides sides, float level, float width, float length, float x, float z)
        {
            float shore = Far;
            for (int k = 0; k < 4; k++)
            {
                MapSides side = (MapSides)(1 << k);
                if ((sides & side) == 0) continue;
                bool both = (sides & Opposite(side)) != 0;
                float w = Lerp(0.05f, 0.45f, level) * (both ? 0.5f : 1f) * Extent(side, width, length);
                float wob = Wiggle(seed ^ (0xC0A5u + (uint)k), Along(side, x, z) / (0.2f * Cross(side, width, length))) * 0.4f * w;
                shore = Min(shore, Inward(side, width, length, x, z) - w - wob);
            }

            return shore;
        }

        static float IslandShore(uint seed, float level, float width, float length, float x, float z)
        {
            MapSides main = IslandMainlandOf(seed);
            float ha = Extent(main, width, length) * 0.5f, hb = Cross(main, width, length) * 0.5f;
            float a = ha - Inward(main, width, length, x, z); // towards the mainland, 0 in the middle
            float b = CrossCoord(main, x, z);

            // The mainland: a headland at the middle of its edge, deep and wide enough for the road's coarse search.
            float cell = Max(100f, Max(width, length) / 256f);
            float m = Min(Max(3f * cell, 0.08f * ha), 0.3f * ha);
            float c = Min(Max(3f * cell, 0.2f * hb), 0.45f * hb);
            float g = Min(IslandStrait, 0.1f * ha);
            float head = Fbm1(seed ^ 0x4EADu, b / (0.5f * c));
            float headland = Min(a - (ha - m) + 0.5f * g * Max(0f, head), c - Abs(b));

            // The island: an ellipse from the strait to open water, its shore varied by the seed except facing the mainland.
            float open = Lerp(0.2f, 0.55f, level);
            float aNear = ha - m - g, aFar = -ha + open * ha;
            float ra = 0.5f * (aNear - aFar), rb = hb * (1f - open);
            float da = (a - 0.5f * (aNear + aFar)) / ra, db = b / rb;
            float rho = (float)Math.Sqrt(da * da + db * db);
            float facing = rho > 1e-4f ? da / rho : 0f;
            float taper = Saturate((0.9f - facing) * 2f);
            float wob = rho > 1e-4f ? Wiggle2(seed ^ 0x15ADu, 3f * da / rho, 3f * db / rho) * 0.2f * taper : 0f;
            float island = (1f + wob - rho) * Min(ra, rb);
            return Max(island, headland);
        }

        static float LakeShore(uint seed, float level, float width, float length, float x, float z)
        {
            float f = Lerp(0.08f, 0.2f, level);
            float rx = f * width, rz = f * length;
            (float cx, float cz) = LakeCentre(seed, width, length);
            float dx = (x - cx) / rx, dz = (z - cz) / rz;
            float rho = (float)Math.Sqrt(dx * dx + dz * dz);
            float wob = rho > 1e-4f ? Wiggle2(seed ^ 0x1A4Fu, 3f * dx / rho, 3f * dz / rho) * 0.25f : 0f;
            return (rho - 1f - wob) * Min(rx, rz);
        }

        // The side the ponds leave a dry way to: the first that is not mountains, south first.
        static MapSides CorridorSide(in ProceduralSettings s)
        {
            if (s.South != SideKind.Mountains) return MapSides.South;
            if (s.East != SideKind.Mountains) return MapSides.East;
            if (s.North != SideKind.Mountains) return MapSides.North;
            if (s.West != SideKind.Mountains) return MapSides.West;
            return MapSides.South;
        }

        // Land with no sea: the water level makes ponds in the hollows, none within a tenth of the shorter side of an
        // edge. Dry ground always leads from the middle to the middle of one edge, so the town has a way out however
        // high the water.
        static float Ponds(uint seed, float level, float width, float length, float x, float z, MapSides way)
        {
            if (level <= 0f) return Far;
            float side = Min(width, length);
            float f = 0.18f * side;
            float n = Fbm2(seed ^ 0x90DDu, x / f, z / f);
            float lakes = (n - Lerp(-0.7f, 0f, level)) * f;
            float edge = Min(0.5f * width - Abs(x), 0.5f * length - Abs(z));

            float e = Extent(way, width, length), c = Cross(way, width, length);
            float a = Inward(way, width, length, x, z);
            float b = CrossCoord(way, x, z) - Fbm1(seed ^ 0xC023u, a / (0.3f * e)) * 0.05f * c;
            float half = Max(150f, 0.02f * side);
            float corridor = a <= 0.5f * e ? half - Abs(b) : 2f * half - (float)Math.Sqrt(x * x + z * z);
            return Max(Max(lakes, 0.1f * side - edge), corridor);
        }

        // ---------- Sides ----------

        static MapSides Opposite(MapSides side) => side switch
        {
            MapSides.North => MapSides.South,
            MapSides.South => MapSides.North,
            MapSides.East => MapSides.West,
            _ => MapSides.East,
        };

        // Metres from the side's edge into the map.
        static float Inward(MapSides side, float width, float length, float x, float z) => side switch
        {
            MapSides.North => 0.5f * length - z,
            MapSides.South => z + 0.5f * length,
            MapSides.East => 0.5f * width - x,
            _ => x + 0.5f * width,
        };

        // The map's extent across the side's edge (inwards), and along it.
        static float Extent(MapSides side, float width, float length) => side == MapSides.North || side == MapSides.South ? length : width;

        static float Cross(MapSides side, float width, float length) => side == MapSides.North || side == MapSides.South ? width : length;

        // The position along the side's edge, and across it from the middle.
        static float Along(MapSides side, float x, float z) => side == MapSides.North || side == MapSides.South ? x : z;

        static float CrossCoord(MapSides side, float x, float z) => Along(side, x, z);

        // ---------- Arithmetic and noise ----------

        static float Min(float a, float b) => a < b ? a : b;

        static float Max(float a, float b) => a > b ? a : b;

        static float Abs(float v) => v < 0f ? -v : v;

        static float Saturate(float v) => v < 0f ? 0f : v > 1f ? 1f : v;

        static float Clamp(float v, float lo, float hi) => v < lo ? lo : v > hi ? hi : v;

        static float Lerp(float a, float b, float t) => a + (b - a) * t;

        static float Sq(float v) => v * v;

        static float SmoothStep(float from, float to, float v)
        {
            float t = Saturate((v - from) / (to - from));
            return t * t * (3f - 2f * t);
        }

        static int FloorToInt(float v)
        {
            int i = (int)v;
            return v < i ? i - 1 : i;
        }

        static uint Hash(uint seed, int i, int j)
        {
            uint h = seed * 0x9E3779B1u ^ (uint)i * 0x85EBCA77u ^ (uint)j * 0xC2B2AE3Du;
            h ^= h >> 15;
            h *= 0x2C1B3C6Du;
            h ^= h >> 12;
            h *= 0x297A2D39u;
            h ^= h >> 15;
            return h;
        }

        // -1 to 1.
        static float Rand(uint seed, int i, int j) => (Hash(seed, i, j) >> 8) * (2f / 16777216f) - 1f;

        static float Value2(uint seed, float x, float z)
        {
            int i = FloorToInt(x), j = FloorToInt(z);
            float tx = x - i, tz = z - j;
            tx = tx * tx * (3f - 2f * tx);
            tz = tz * tz * (3f - 2f * tz);
            float a = Lerp(Rand(seed, i, j), Rand(seed, i + 1, j), tx);
            float b = Lerp(Rand(seed, i, j + 1), Rand(seed, i + 1, j + 1), tx);
            return Lerp(a, b, tz);
        }

        // Value noise in octaves, -1 to 1.
        static float Fbm2(uint seed, float x, float z)
        {
            float sum = 0f, amplitude = 0.5f, norm = 0f;
            for (int o = 0; o < 4; o++)
            {
                sum += Value2(seed + (uint)o * 0x632BE5ABu, x, z) * amplitude;
                norm += amplitude;
                x = x * 2.03f + 17.17f;
                z = z * 2.03f + 31.31f;
                amplitude *= 0.5f;
            }

            return sum / norm;
        }

        static float Fbm1(uint seed, float t) => Fbm2(seed, t, 0.37f);

        // Value noise stretched to fill -1 to 1, for shores that bend more than plain octaves would.
        static float Wiggle(uint seed, float t) => Clamp(2f * Fbm1(seed, t), -1f, 1f);

        static float Wiggle2(uint seed, float x, float z) => Clamp(2f * Fbm2(seed, x, z), -1f, 1f);
    }
}
