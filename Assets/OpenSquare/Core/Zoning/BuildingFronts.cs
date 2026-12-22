// Where buildings' walls stand (#1281, #1291): one query for what is fixed to a front or must clear one. OpenSquare's own (MIT).

using System;
using System.Collections.Generic;
using Unity.Mathematics;

namespace OpenSquare.Core.Zoning
{
    /// <summary>
    /// The outer walls of the buildings that stand in a place, for what asks whether
    /// a building front is there: tram wires fixed to a wall rather than a pole
    /// (<see cref="FrontAt"/>, #1281) and a tram's swept path round a corner
    /// (<see cref="Meets"/>, #1291). Only walls, by their outline on the ground and
    /// the height of their top; who puts buildings in decides which count. In map
    /// metres (x, z). Free of the world: <c>StandingFronts</c> fills it from there.
    /// </summary>
    public sealed class BuildingFronts
    {
        /// <summary>How squarely a wall must face what asks for a front: about the cosine of 45°.</summary>
        const float Facing = 0.7f;

        const float CellSize = 32f;

        struct Wall
        {
            public float2 A, B;

            /// <summary>Which way the wall faces: out of the building.</summary>
            public float2 Out;

            public float Top;
        }

        readonly List<Wall> m_Walls = new List<Wall>();
        readonly List<(int first, int count)> m_Buildings = new List<(int, int)>();
        readonly Dictionary<(int, int), List<int>> m_Cells = new Dictionary<(int, int), List<int>>();

        public int Count => m_Buildings.Count;

        /// <summary>Adds a rectangular building whose walls reach up to the height <paramref name="top"/> (world Y).</summary>
        public void Add(in Rect2 footprint, float top)
        {
            Span<float2> corners = stackalloc float2[4];
            footprint.Corners(corners);
            int first = m_Walls.Count;
            for (int i = 0; i < 4; i++) AddWall(corners[i], corners[(i + 1) % 4], top);
            AddBuilding(first);
        }

        /// <summary>Adds a building by its real outline (courtyard walls too).</summary>
        public void Add(FootprintOutline outline, float top)
        {
            int first = m_Walls.Count;
            for (int r = 0; r < outline.RingCount; r++)
            {
                float[] ring = outline.Ring(r);
                int n = ring.Length / 2;
                for (int i = 0; i < n; i++)
                {
                    int j = (i + 1) % n;
                    AddWall(new float2(ring[i * 2], ring[i * 2 + 1]), new float2(ring[j * 2], ring[j * 2 + 1]), top);
                }
            }

            AddBuilding(first);
        }

        void AddWall(float2 a, float2 b, float top)
        {
            // Rings run with the building on their left (FootprintOutline), so a wall faces to its right.
            float2 along = math.normalizesafe(b - a);
            m_Walls.Add(new Wall { A = a, B = b, Out = new float2(along.y, -along.x), Top = top });
        }

        void AddBuilding(int first)
        {
            int count = m_Walls.Count - first;
            if (count == 0) return;
            m_Buildings.Add((first, count));
            float2 min = float.MaxValue, max = float.MinValue;
            for (int i = first; i < m_Walls.Count; i++)
            {
                min = math.min(min, math.min(m_Walls[i].A, m_Walls[i].B));
                max = math.max(max, math.max(m_Walls[i].A, m_Walls[i].B));
            }

            int index = m_Buildings.Count - 1;
            for (int x = CellOf(min.x); x <= CellOf(max.x); x++)
            {
                for (int z = CellOf(min.y); z <= CellOf(max.y); z++)
                {
                    if (!m_Cells.TryGetValue((x, z), out List<int> cell)) m_Cells[(x, z)] = cell = new List<int>();
                    cell.Add(index);
                }
            }
        }

        static int CellOf(float v) => (int)math.floor(v / CellSize);

        /// <summary>The buildings in the cells a box touches, each once.</summary>
        List<int> Near(float2 min, float2 max)
        {
            var near = new List<int>();
            for (int x = CellOf(min.x); x <= CellOf(max.x); x++)
            {
                for (int z = CellOf(min.y); z <= CellOf(max.y); z++)
                {
                    if (!m_Cells.TryGetValue((x, z), out List<int> cell)) continue;
                    foreach (int b in cell)
                    {
                        if (!near.Contains(b)) near.Add(b);
                    }
                }
            }

            return near;
        }

        /// <summary>
        /// Whether a wall that faces the street stands at <paramref name="from"/> (a street's edge), looking along
        /// <paramref name="outward"/> away from the street: from <paramref name="inward"/> metres before it, for
        /// a front that stands out over the line, to <paramref name="reach"/> metres beyond it, its top at
        /// <paramref name="height"/> (world Y) or higher.
        /// </summary>
        /// <param name="distance">How far beyond <paramref name="from"/> the nearest such wall stands, metres: negative before it.</param>
        public bool FrontAt(float2 from, float2 outward, float inward, float reach, float height, out float distance)
        {
            outward = math.normalizesafe(outward);
            float2 a = from - outward * inward, run = outward * (inward + reach);
            distance = float.PositiveInfinity;
            foreach (int b in Near(math.min(a, a + run), math.max(a, a + run)))
            {
                (int first, int count) = m_Buildings[b];
                for (int i = first; i < first + count; i++)
                {
                    Wall w = m_Walls[i];
                    if (w.Top < height || math.dot(w.Out, outward) > -Facing) continue;
                    float2 along = w.B - w.A;
                    float cross = run.x * along.y - run.y * along.x;
                    if (math.abs(cross) < 1e-6f) continue;
                    float2 d = w.A - a;
                    float s = (d.x * along.y - d.y * along.x) / cross, u = (d.x * run.y - d.y * run.x) / cross;
                    if (s < 0f || s > 1f || u < 0f || u > 1f) continue;
                    distance = math.min(distance, s * (inward + reach) - inward);
                }
            }

            return !float.IsInfinity(distance);
        }

        /// <summary>Whether a building stands on any of a rectangle on the ground (a tram's body on its way round a corner).</summary>
        public bool Meets(in Rect2 area)
        {
            float4 bounds = area.Bounds();
            foreach (int b in Near(bounds.xy, bounds.zw))
            {
                (int first, int count) = m_Buildings[b];
                bool inside = false;
                for (int i = first; i < first + count; i++)
                {
                    Wall w = m_Walls[i];
                    if (Crosses(area, w.A, w.B)) return true;
                    // Even and odd: the area may lie within the building's walls altogether.
                    float2 p = area.Centre;
                    if ((w.A.y > p.y) != (w.B.y > p.y) && p.x < (w.B.x - w.A.x) * (p.y - w.A.y) / (w.B.y - w.A.y) + w.A.x) inside = !inside;
                }

                if (inside) return true;
            }

            return false;
        }

        /// <summary>Whether a wall runs through a rectangle's inside.</summary>
        static bool Crosses(in Rect2 area, float2 a, float2 b)
        {
            float2 right = area.Right, forward = area.Forward;
            var p = new float2(math.dot(a - area.Centre, right), math.dot(a - area.Centre, forward));
            var d = new float2(math.dot(b - a, right), math.dot(b - a, forward));
            float from = 0f, to = 1f;
            for (int axis = 0; axis < 2; axis++)
            {
                float half = axis == 0 ? area.HalfSize.x : area.HalfSize.y;
                if (math.abs(d[axis]) < 1e-6f)
                {
                    if (math.abs(p[axis]) >= half) return false;
                    continue;
                }

                float t0 = (-half - p[axis]) / d[axis], t1 = (half - p[axis]) / d[axis];
                from = math.max(from, math.min(t0, t1));
                to = math.min(to, math.max(t0, t1));
            }

            return to - from > 1e-4f;
        }
    }
}
