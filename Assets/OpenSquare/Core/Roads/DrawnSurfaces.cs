using System;
using System.Collections.Generic;
using System.Numerics;

namespace OpenSquare.Core.Roads
{
    /// <summary>
    /// The road surfaces as they are drawn, seen from above: every upward triangle of every road and
    /// junction mesh, asked one question: which of them does a line across the ground pass over, and from
    /// where to where (<see cref="Cross"/>). What is laid between two roads (<see cref="CentralReserve"/>)
    /// is bounded by this, not by the roads' nominal widths: tapers, forks pushed aside, auxiliary lanes
    /// and junction plates all count as drawn. Each piece's triangles are indexed when first asked for.
    /// Plain maths, tested without Unity.
    /// </summary>
    public sealed class DrawnSurfaces
    {
        /// <summary>The part of a line over one triangle: from and to as metres along the line, the surface's height at each, and whose it is.</summary>
        public struct Span
        {
            public float From, To, FromY, ToY;
            public long Owner;
        }

        /// <summary>One road's or junction's surface. Kept by the caller between builds while its mesh stays the same.</summary>
        public sealed class Piece
        {
            const float FinestCell = 4f;
            const int MostCells = 4096;

            public readonly long Owner;
            public readonly float MinX, MinZ, MaxX, MaxZ;
            Action<Piece> m_Fill;
            readonly List<Vector3> m_Points = new List<Vector3>(); // three a triangle
            float m_Cell;
            int m_Columns, m_Rows;
            int[] m_First, m_Triangles, m_Seen;
            int m_Asked;

            /// <summary>A piece within these bounds; <paramref name="fill"/> adds its triangles (<see cref="Add"/>) when first needed.</summary>
            public Piece(long owner, float minX, float minZ, float maxX, float maxZ, Action<Piece> fill)
            {
                Owner = owner;
                MinX = minX;
                MinZ = minZ;
                MaxX = maxX;
                MaxZ = maxZ;
                m_Fill = fill;
            }

            /// <summary>One upward triangle, x east, y up, z north. Only while being filled.</summary>
            public void Add(Vector3 a, Vector3 b, Vector3 c)
            {
                m_Points.Add(a);
                m_Points.Add(b);
                m_Points.Add(c);
            }

            void Index()
            {
                if (m_First != null) return;
                m_Fill?.Invoke(this);
                m_Fill = null;
                float w = Math.Max(0.01f, MaxX - MinX), d = Math.Max(0.01f, MaxZ - MinZ);
                m_Cell = Math.Max(FinestCell, (float)Math.Sqrt(w * d / MostCells));
                m_Columns = (int)(w / m_Cell) + 1;
                m_Rows = (int)(d / m_Cell) + 1;
                int count = m_Points.Count / 3;
                m_Seen = new int[count];
                m_First = new int[m_Columns * m_Rows + 1];
                for (int pass = 0; pass < 2; pass++)
                {
                    for (int t = 0; t < count; t++)
                    {
                        Vector3 a = m_Points[3 * t], b = m_Points[3 * t + 1], c = m_Points[3 * t + 2];
                        int x0 = Column(Math.Min(a.X, Math.Min(b.X, c.X))), x1 = Column(Math.Max(a.X, Math.Max(b.X, c.X)));
                        int z0 = Row(Math.Min(a.Z, Math.Min(b.Z, c.Z))), z1 = Row(Math.Max(a.Z, Math.Max(b.Z, c.Z)));
                        for (int z = z0; z <= z1; z++)
                        {
                            for (int x = x0; x <= x1; x++)
                            {
                                int cell = z * m_Columns + x;
                                // Counted in the first pass; filled from each cell's end back to its start in the second.
                                if (pass == 0) m_First[cell]++;
                                else m_Triangles[--m_First[cell]] = t;
                            }
                        }
                    }

                    if (pass != 0) continue;
                    int sum = 0;
                    for (int cell = 0; cell < m_First.Length; cell++)
                    {
                        sum += m_First[cell];
                        m_First[cell] = sum;
                    }

                    m_Triangles = new int[sum];
                }
            }

            int Column(float x) => Math.Min(m_Columns - 1, Math.Max(0, (int)((x - MinX) / m_Cell)));

            int Row(float z) => Math.Min(m_Rows - 1, Math.Max(0, (int)((z - MinZ) / m_Cell)));

            internal void Cross(Vector2 from, Vector2 to, float length, List<Span> into)
            {
                Index();
                if (m_Triangles.Length == 0) return;
                m_Asked++;
                // Row by row of the piece's grid, the cells the line passes over.
                int r0 = Row(Math.Min(from.Y, to.Y) - 0.01f), r1 = Row(Math.Max(from.Y, to.Y) + 0.01f);
                float dz = to.Y - from.Y;
                for (int r = r0; r <= r1; r++)
                {
                    float u0 = 0f, u1 = 1f;
                    if (Math.Abs(dz) > 1e-4f)
                    {
                        float a = (MinZ + r * m_Cell - 0.01f - from.Y) / dz, b = (MinZ + (r + 1) * m_Cell + 0.01f - from.Y) / dz;
                        u0 = Math.Max(0f, Math.Min(a, b));
                        u1 = Math.Min(1f, Math.Max(a, b));
                        if (u0 > u1) continue;
                    }

                    float xa = from.X + (to.X - from.X) * u0, xb = from.X + (to.X - from.X) * u1;
                    int c0 = Column(Math.Min(xa, xb) - 0.01f), c1 = Column(Math.Max(xa, xb) + 0.01f);
                    for (int c = c0; c <= c1; c++)
                    {
                        int cell = r * m_Columns + c;
                        for (int k = m_First[cell]; k < m_First[cell + 1]; k++)
                        {
                            int t = m_Triangles[k];
                            if (m_Seen[t] == m_Asked) continue;
                            m_Seen[t] = m_Asked;
                            if (!Over(m_Points[3 * t], m_Points[3 * t + 1], m_Points[3 * t + 2], from, to, length, out Span span)) continue;
                            span.Owner = Owner;
                            into.Add(span);
                        }
                    }
                }
            }

            /// <summary>The part of a line over a triangle.</summary>
            static bool Over(Vector3 a, Vector3 b, Vector3 c, Vector2 from, Vector2 to, float length, out Span span)
            {
                span = default;
                float area = (b.X - a.X) * (c.Z - a.Z) - (b.Z - a.Z) * (c.X - a.X);
                if (Math.Abs(area) < 1e-6f) return false;
                // Each corner's weight at the line's two ends; the line is over the triangle where all three are positive.
                Vector3 w0 = Weights(a, b, c, area, from), w1 = Weights(a, b, c, area, to);
                float low = 0f, high = 1f;
                if (!Keep(w0.X, w1.X, ref low, ref high) || !Keep(w0.Y, w1.Y, ref low, ref high) || !Keep(w0.Z, w1.Z, ref low, ref high)) return false;
                var heights = new Vector3(a.Y, b.Y, c.Y);
                span.From = low * length;
                span.To = high * length;
                span.FromY = Vector3.Dot(Vector3.Lerp(w0, w1, low), heights);
                span.ToY = Vector3.Dot(Vector3.Lerp(w0, w1, high), heights);
                return true;
            }

            static Vector3 Weights(Vector3 a, Vector3 b, Vector3 c, float area, Vector2 p)
            {
                float v = ((p.X - a.X) * (c.Z - a.Z) - (p.Y - a.Z) * (c.X - a.X)) / area;
                float w = ((b.X - a.X) * (p.Y - a.Z) - (b.Z - a.Z) * (p.X - a.X)) / area;
                return new Vector3(1f - v - w, v, w);
            }

            static bool Keep(float w0, float w1, ref float low, ref float high)
            {
                if (w0 < 0f && w1 < 0f) return false;
                if (w0 < 0f) low = Math.Max(low, w0 / (w0 - w1));
                else if (w1 < 0f) high = Math.Min(high, w0 / (w0 - w1));
                return low < high;
            }
        }

        const float CellMetres = 64f;
        readonly Dictionary<(int, int), List<Piece>> m_Grid = new Dictionary<(int, int), List<Piece>>();
        readonly List<Piece> m_Near = new List<Piece>();

        static int Cell(float v) => (int)Math.Floor(v / CellMetres);

        public void Add(Piece piece)
        {
            for (int x = Cell(piece.MinX); x <= Cell(piece.MaxX); x++)
            {
                for (int z = Cell(piece.MinZ); z <= Cell(piece.MaxZ); z++)
                {
                    if (!m_Grid.TryGetValue((x, z), out List<Piece> list)) m_Grid[(x, z)] = list = new List<Piece>();
                    list.Add(piece);
                }
            }
        }

        /// <summary>Takes a piece out again.</summary>
        public void Remove(Piece piece)
        {
            for (int x = Cell(piece.MinX); x <= Cell(piece.MaxX); x++)
            {
                for (int z = Cell(piece.MinZ); z <= Cell(piece.MaxZ); z++)
                {
                    if (!m_Grid.TryGetValue((x, z), out List<Piece> list)) continue;
                    list.Remove(piece);
                    if (list.Count == 0) m_Grid.Remove((x, z));
                }
            }
        }

        /// <summary>A road's surface as a plain ribbon: its centre line and half width.</summary>
        public void AddRibbon(long owner, IReadOnlyList<Vector3> line, float halfWidth) => AddTriangles(owner, Ribbon(line, halfWidth));

        /// <summary>The triangles of a plain ribbon along a centre line, three points each.</summary>
        public static List<Vector3> Ribbon(IReadOnlyList<Vector3> line, float halfWidth)
        {
            var points = new List<Vector3>();
            Vector3 left = default, right = default;
            for (int i = 0; i < line.Count; i++)
            {
                Vector3 d = line[Math.Min(line.Count - 1, i + 1)] - line[Math.Max(0, i - 1)];
                float length = (float)Math.Sqrt(d.X * d.X + d.Z * d.Z);
                if (length < 1e-4f) continue;
                Vector3 across = new Vector3(d.Z / length, 0f, -d.X / length) * halfWidth;
                Vector3 l = line[i] - across, r = line[i] + across;
                if (i > 0) points.AddRange(new[] { left, right, r, left, r, l });
                left = l;
                right = r;
            }

            return points;
        }

        /// <summary>Upward triangles, three points each.</summary>
        public void AddTriangles(long owner, IReadOnlyList<Vector3> points)
        {
            Piece piece = PieceOf(owner, points);
            if (piece != null) Add(piece);
        }

        /// <summary>A piece of upward triangles, three points each; null for none.</summary>
        public static Piece PieceOf(long owner, IReadOnlyList<Vector3> points)
        {
            if (points.Count < 3) return null;
            float minX = float.MaxValue, minZ = float.MaxValue, maxX = float.MinValue, maxZ = float.MinValue;
            foreach (Vector3 p in points)
            {
                minX = Math.Min(minX, p.X);
                minZ = Math.Min(minZ, p.Z);
                maxX = Math.Max(maxX, p.X);
                maxZ = Math.Max(maxZ, p.Z);
            }

            return new Piece(owner, minX, minZ, maxX, maxZ, piece =>
            {
                for (int i = 0; i + 2 < points.Count; i += 3) piece.Add(points[i], points[i + 1], points[i + 2]);
            });
        }

        /// <summary>Every surface the line from <paramref name="from"/> to <paramref name="to"/> (x east, z north) passes over, in no order.</summary>
        public void Cross(Vector2 from, Vector2 to, List<Span> into)
        {
            into.Clear();
            float length = Vector2.Distance(from, to);
            if (length < 1e-4f) return;
            float minX = Math.Min(from.X, to.X), maxX = Math.Max(from.X, to.X), minZ = Math.Min(from.Y, to.Y), maxZ = Math.Max(from.Y, to.Y);
            m_Near.Clear();
            for (int x = Cell(minX); x <= Cell(maxX); x++)
            {
                for (int z = Cell(minZ); z <= Cell(maxZ); z++)
                {
                    if (!m_Grid.TryGetValue((x, z), out List<Piece> list)) continue;
                    foreach (Piece piece in list)
                    {
                        if (piece.MaxX < minX || piece.MinX > maxX || piece.MaxZ < minZ || piece.MinZ > maxZ || m_Near.Contains(piece)) continue;
                        m_Near.Add(piece);
                    }
                }
            }

            foreach (Piece piece in m_Near) piece.Cross(from, to, length, into);
        }
    }
}
