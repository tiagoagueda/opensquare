using System;
using System.Collections.Generic;
using OpenSquare.Core.Terrain;
using Unity.Mathematics;

namespace OpenSquare.Core.Roads
{
    /// <summary>
    /// The ground the roads are drawn on (#1205, #1207). A road's bed is graded along its own line, a metre wider than the
    /// road; but beside a fork the road is laid aside by up to some metres and its shoulder is wider, so its surface reached
    /// past the bed. On an embankment, as where a slip road joins just before a bridge, it then hung down the slope: a dark
    /// wedge under the bridge's end, a square notch in the edge above it, and a sawtooth edge where it crossed the ground's
    /// grid aslant.
    /// </summary>
    public sealed partial class MotorwayRibbons
    {
        /// <summary>A road drawn no further than this beyond its own half width stays on the bed it has, metres.</summary>
        public const float BedSlack = 0.3f;

        /// <summary>A road has its bed as drawn this far before a bridge or tunnel in any case, metres.</summary>
        public const float BridgeEnd = 8f;

        /// <summary>How far the ground has come down from a bridge's deck at the far side of its abutment, metres: never through a deck that slopes down.</summary>
        const float UnderDeck = 0.3f;

        /// <summary>A stretch of a road on the ground that is drawn beyond its bed, and the bed it needs.</summary>
        public sealed class DrawnBed
        {
            public int Piece;

            /// <summary>Points along the road's own line, and the middle of the road as drawn at each.</summary>
            public float2[] Own, Middle;

            /// <summary>Half the width the road is drawn at, at its widest, metres.</summary>
            public float HalfWidth;

            /// <summary>Whether it reaches the piece's Start, its End, where a bridge or tunnel goes on from it.</summary>
            public bool StructureAtStart, StructureAtEnd;

            /// <summary>Unit directions the road goes on in past the piece's Start and End.</summary>
            public float2 StartOut, EndOut;

            /// <summary>
            /// The bed to grade: as high as <paramref name="ground"/> is on the road's own line, where its bed is, so the road is level across.
            /// </summary>
            public KeptBeds.Strip Strip(Func<float, float, float> ground, bool link)
            {
                var strip = new KeptBeds.Strip { HalfWidth = HalfWidth, Link = link, StructureAtStart = StructureAtStart, StructureAtEnd = StructureAtEnd };
                var line = new List<float3>(Middle.Length + 2);
                for (int k = 0; k < Middle.Length; k++) line.Add(new float3(Middle[k].x, ground(Own[k].x, Own[k].y), Middle[k].y));
                // A little way on under the structure: the drawn line runs aslant to the road's end, and the corner at its end is drawn too.
                if (strip.StructureAtStart) line.Insert(0, Under(line[0], StartOut));
                if (strip.StructureAtEnd) line.Add(Under(line[line.Count - 1], EndOut));
                strip.X = new float[line.Count];
                strip.Y = new float[line.Count];
                strip.Z = new float[line.Count];
                for (int k = 0; k < line.Count; k++)
                {
                    strip.X[k] = line[k].x;
                    strip.Y[k] = line[k].y;
                    strip.Z[k] = line[k].z;
                }

                return strip;
            }

            static float3 Under(float3 end, float2 way) => end + new float3(way.x * KeptBeds.Shelf, -UnderDeck, way.y * KeptBeds.Shelf);
        }

        /// <summary>
        /// After <see cref="Solve"/>: the stretches of road on the ground drawn beyond their beds, and the last <see cref="BridgeEnd"/>
        /// metres before a bridge or tunnel, where the ground falls away at the bed's very edge; in the pieces' order.
        /// </summary>
        public List<DrawnBed> DrawnBeds()
        {
            var beds = new List<DrawnBed>();
            var structure = new bool[Nodes.Count];
            foreach (Piece piece in Pieces)
            {
                if (piece.OffGround || piece.Deck) structure[piece.Start] = structure[piece.End] = true;
            }

            for (int i = 0; i < Pieces.Count; i++)
            {
                Ribbon ribbon = Ribbons[i];
                if (ribbon == null || Pieces[i].OffGround || Pieces[i].Deck || Within(i)) continue;
                bool first = structure[Pieces[i].Start], final = structure[Pieces[i].End];
                if (!ribbon.Moved && ribbon.Band == null && !first && !final) continue;
                int n = ribbon.From.Length;
                float half = Pieces[i].Section.HalfWidth;
                var middle = new float2[n];
                var width = new float[n];
                var beyond = new bool[n];
                for (int k = 0; k < n; k++)
                {
                    float2 across = ribbon.FromRight[k] * half;
                    float2 left = ribbon.Lay(ribbon.From[k] - across), right = ribbon.Lay(ribbon.From[k] + across);
                    middle[k] = (left + right) * 0.5f;
                    width[k] = math.distance(left, right) * 0.5f;
                    float reach = math.max(math.dot(ribbon.From[k] - left, ribbon.FromRight[k]), math.dot(right - ribbon.From[k], ribbon.FromRight[k]));
                    beyond[k] = reach > half + BedSlack || (first && math.distance(ribbon.From[k], ribbon.From[0]) < BridgeEnd) ||
                                (final && math.distance(ribbon.From[k], ribbon.From[n - 1]) < BridgeEnd);
                }

                for (int k = 0; k < n; k++)
                {
                    if (!beyond[k]) continue;
                    int last = k;
                    while (last + 1 < n && beyond[last + 1]) last++;
                    // A point of the road still on its bed each side, so the two beds run into each other.
                    int from = math.max(0, k - 1), to = math.min(n - 1, last + 1);
                    k = last;
                    if (to == from) continue;
                    var bed = new DrawnBed { Piece = i, Own = new float2[to - from + 1], Middle = new float2[to - from + 1], StructureAtStart = first && from == 0, StructureAtEnd = final && to == n - 1 };
                    bed.StartOut = new float2(ribbon.ToRight[0].y, -ribbon.ToRight[0].x);
                    bed.EndOut = new float2(-ribbon.ToRight[n - 1].y, ribbon.ToRight[n - 1].x);
                    for (int m = from; m <= to; m++)
                    {
                        bed.Own[m - from] = ribbon.From[m];
                        bed.Middle[m - from] = middle[m];
                        bed.HalfWidth = math.max(bed.HalfWidth, width[m]);
                    }

                    beds.Add(bed);
                }
            }

            return beds;
        }
    }
}
