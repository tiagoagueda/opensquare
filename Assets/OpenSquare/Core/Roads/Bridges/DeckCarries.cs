using System.Collections.Generic;
using OpenSquare.Core.Assets;
using Unity.Mathematics;

namespace OpenSquare.Core.Roads.Bridges
{
    /// <summary>
    /// What of a road a landmark's deck carries (#1238): a road that starts or ends on the deck, a slip road that leaves a
    /// bridge from its side, runs on the deck as far as it stays over it from that end. There it passes neither over the
    /// deck nor under it, so it asks no clearance of it. Measured against the deck it stands on, such a slip road was
    /// refused as a bridge too low over a building (the deck's top, with what stands on it, and the building clearance over
    /// that: 17 m short on the Vasco da Gama Bridge's north viaduct) and, past that, as a road with no room under the deck.
    /// A road that only crosses the deck's footprint, joined to nothing there, keeps every rule. Plain maths, no Unity.
    /// </summary>
    public static class DeckCarries
    {
        /// <summary>
        /// Whether a point of a road's line is on a deck piece: within <paramref name="margin"/> metres of its footprint, and
        /// no more than <paramref name="join"/> under its underside nor over its top.
        /// </summary>
        public static bool On(in ClearanceDeckPiece piece, float3 p, float margin, float join)
        {
            if (p.y < piece.Underside - join || p.y > piece.Top) return false;
            float2 a = new float2(piece.X0, piece.Z0), b = new float2(piece.X1, piece.Z1);
            float2 along = math.normalizesafe(b - a, new float2(0f, 1f)), d = p.xz - (a + b) * 0.5f;
            return math.abs(math.dot(d, new float2(along.y, -along.x))) <= piece.HalfWidth + margin &&
                   math.abs(math.dot(d, along)) <= math.distance(a, b) * 0.5f + margin;
        }

        /// <summary>
        /// By point of a road's line: whether the decks carry it. From an end that is on a deck (<see cref="On"/>), every
        /// point as far as the line stays on one of them; nothing from an end that is on none. Null where no point is carried.
        /// </summary>
        public static bool[] Points(IReadOnlyList<float3> points, IReadOnlyList<ClearanceDeckPiece> pieces, float margin, float join)
        {
            if (points == null || pieces == null || points.Count == 0 || pieces.Count == 0) return null;
            bool[] carried = null;
            for (int k = 0; k < points.Count && OnAny(pieces, points[k], margin, join); k++) (carried ??= new bool[points.Count])[k] = true;
            for (int k = points.Count - 1; k >= 0 && OnAny(pieces, points[k], margin, join); k--) (carried ??= new bool[points.Count])[k] = true;
            return carried;
        }

        static bool OnAny(IReadOnlyList<ClearanceDeckPiece> pieces, float3 p, float margin, float join)
        {
            for (int i = 0; i < pieces.Count; i++)
            {
                if (On(pieces[i], p, margin, join)) return true;
            }

            return false;
        }
    }
}
