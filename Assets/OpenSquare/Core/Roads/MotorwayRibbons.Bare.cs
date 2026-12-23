using System;
using System.Collections.Generic;
using OpenSquare.Core.Roads.Lanes;
using Unity.Mathematics;

namespace OpenSquare.Core.Roads
{
    /// <summary>
    /// Lanes that are not drawn (#1238). A piece's surface is cut where another road's lies over it (<see cref="Cut"/>): a slip road
    /// at its carriageway's edge, the lesser of two roads that touch at the other's. A cut that takes lanes away where no other road
    /// is drawn leaves the ground showing through the road, with the traffic running over grass: at Sacavém a slip road was cut at
    /// its own edge line for 24 m. The routes are all there and the heights sound, so nothing else finds it; the network audit
    /// reports these (<c>surface-cut-away</c>), and the junction fixtures are held to having none.
    /// </summary>
    public sealed partial class MotorwayRibbons
    {
        /// <summary>A stretch of a piece whose lanes are cut away with no other road's surface in their place.</summary>
        public struct BareStretch
        {
            public int Piece;

            /// <summary>Where it is widest, on the ground plane.</summary>
            public float2 At;

            /// <summary>How long it is, and how much of the lanes' width is bare where it is widest, metres.</summary>
            public float Length, Width;
        }

        /// <summary>Lanes are looked at this far apart across the road, metres.</summary>
        const float BareStep = 0.5f;

        /// <summary>
        /// A stretch is bare where less than the first of its lanes' width is left on a road's surface, metres, or less than
        /// half of it on a road of one lane: narrower than any lane, so nothing drives there on a road. One shorter than the
        /// second is none. Less than that is no fault: a slip road wider than the end of its carriageway is cut beyond that
        /// road's far edge too, with its lanes on the surface that is left.
        /// </summary>
        public const float BareMostLeft = 2.5f, BareLeastLength = 4f;

        /// <summary>A plate reaches this far beyond its roads' trims, metres.</summary>
        const float PlateSlack = 3f;

        const float BareCell = 16f;

        /// <summary>
        /// After <see cref="Solve"/>: the stretches of lanes cut away where no other piece is drawn and no junction's plate lies, in the
        /// pieces' order. Another piece's surface is taken at its full width as laid, less what its own cuts take away.
        /// </summary>
        public List<BareStretch> BareStretches()
        {
            var bare = new List<BareStretch>();
            if (Ribbons == null) return bare;
            int pieces = Pieces.Count;
            bool any = false;
            for (int i = 0; i < pieces && !any; i++) any = Ribbons[i] != null && Ribbons[i].Cuts.Count > 0;
            if (!any) return bare;

            // Every piece's outer edges as laid, and where they lie.
            var left = new float2[pieces][];
            var right = new float2[pieces][];
            var cells = new Dictionary<(int, int), List<(int piece, int k)>>();
            for (int i = 0; i < pieces; i++)
            {
                Ribbon r = Ribbons[i];
                if (r == null || Pieces[i].Fixed) continue;
                float half = Pieces[i].Section.HalfWidth;
                int n = r.From.Length;
                left[i] = new float2[n];
                right[i] = new float2[n];
                for (int k = 0; k < n; k++)
                {
                    left[i][k] = r.Lay(r.From[k] - r.FromRight[k] * half);
                    right[i][k] = r.Lay(r.From[k] + r.FromRight[k] * half);
                    if (k == 0) continue;
                    float2 low = math.min(math.min(left[i][k - 1], left[i][k]), math.min(right[i][k - 1], right[i][k]));
                    float2 high = math.max(math.max(left[i][k - 1], left[i][k]), math.max(right[i][k - 1], right[i][k]));
                    for (int x = CellOf(low.x); x <= CellOf(high.x); x++)
                    {
                        for (int z = CellOf(low.y); z <= CellOf(high.y); z++)
                        {
                            if (!cells.TryGetValue((x, z), out List<(int, int)> list)) cells[(x, z)] = list = new List<(int, int)>();
                            list.Add((i, k));
                        }
                    }
                }
            }

            // How far the plate at each end of a piece reaches, where one is drawn.
            var plate = new float[Nodes.Count];
            for (int i = 0; i < pieces; i++)
            {
                if (!Open[Pieces[i].Start]) plate[Pieces[i].Start] = math.max(plate[Pieces[i].Start], Pieces[i].StartTrim + PlateSlack);
                if (!Open[Pieces[i].End]) plate[Pieces[i].End] = math.max(plate[Pieces[i].End], Pieces[i].EndTrim + PlateSlack);
            }

            for (int i = 0; i < pieces; i++)
            {
                Ribbon r = Ribbons[i];
                if (r == null || r.Cuts.Count == 0 || left[i] == null || Within(i)) continue;
                float2 lanes = LaneTaper.DrivingEdges(Pieces[i].Section);
                int across = math.max(1, (int)math.round((lanes.y - lanes.x) / BareStep));
                float mostLeft = math.min(BareMostLeft, (lanes.y - lanes.x) * 0.5f);
                float2 startAt = Nodes[Pieces[i].Start].Position.xz, endAt = Nodes[Pieces[i].End].Position.xz;
                int n = r.From.Length, from = -1;
                float widest = 0f, length = 0f;
                float2 at = default;
                for (int k = 0; k <= n; k++)
                {
                    float width = 0f;
                    for (int c = 0; k < n && c < across; c++)
                    {
                        float2 p = r.Lay(r.From[k] + r.FromRight[k] * (lanes.x + (c + 0.5f) * (lanes.y - lanes.x) / across));
                        if (!IsCut(r, p)) continue;
                        if (math.distance(p, startAt) <= plate[Pieces[i].Start] || math.distance(p, endAt) <= plate[Pieces[i].End]) continue;
                        if (!Drawn(p, i, left, right, cells)) width += (lanes.y - lanes.x) / across;
                    }

                    if (k < n && width > 0f && lanes.y - lanes.x - width < mostLeft)
                    {
                        if (from >= 0) length += math.distance(r.From[k - 1], r.From[k]);
                        else from = k;
                        if (width > widest)
                        {
                            widest = width;
                            at = r.Lay(r.From[k]);
                        }

                        continue;
                    }

                    if (from >= 0 && length >= BareLeastLength) bare.Add(new BareStretch { Piece = i, At = at, Length = length, Width = widest });
                    from = -1;
                    widest = length = 0f;
                }
            }

            return bare;
        }

        static int CellOf(float v) => (int)Math.Floor(v / BareCell);

        static bool IsCut(Ribbon r, float2 p)
        {
            foreach (Cut cut in r.Cuts)
            {
                if (cut.Beyond(p) < 0f) return true;
            }

            return false;
        }

        /// <summary>Whether another piece than <paramref name="self"/> is drawn at a place: between its edges as laid, and not cut away there itself (a piece within a crossroads lies under that surface).</summary>
        bool Drawn(float2 p, int self, float2[][] left, float2[][] right, Dictionary<(int, int), List<(int piece, int k)>> cells)
        {
            if (!cells.TryGetValue((CellOf(p.x), CellOf(p.y)), out List<(int piece, int k)> near)) return false;
            foreach ((int piece, int k) in near)
            {
                if (piece == self || !InShape(p, left[piece][k - 1], right[piece][k - 1], right[piece][k], left[piece][k])) continue;
                if (Within(piece) || !IsCut(Ribbons[piece], p)) return true;
            }

            return false;
        }

        /// <summary>Whether a point lies in the four-sided shape a, b, c, d (its corners in order, either way round).</summary>
        static bool InShape(float2 p, float2 a, float2 b, float2 c, float2 d)
        {
            float s0 = Winding(b - a, p - a), s1 = Winding(c - b, p - b), s2 = Winding(d - c, p - c), s3 = Winding(a - d, p - d);
            return (s0 >= 0f && s1 >= 0f && s2 >= 0f && s3 >= 0f) || (s0 <= 0f && s1 <= 0f && s2 <= 0f && s3 <= 0f);
        }

        static float Winding(float2 u, float2 v) => u.x * v.y - u.y * v.x;
    }
}
