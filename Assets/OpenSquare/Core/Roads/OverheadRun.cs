using System.Collections.Generic;
using OpenSquare.Core.Utilities;
using Unity.Mathematics;
using NVector3 = System.Numerics.Vector3;

namespace OpenSquare.Core.Roads
{
    /// <summary>
    /// One line of overhead wires drawn from several segments (#837): the
    /// segments' trimmed curves end to end, each run forward or backward, as
    /// one path measured from its first end. Its supports stand evenly along
    /// the whole path, whatever its segments, so a node where the line simply
    /// runs on gets no support of its own (none doubled, spacing not started
    /// again) and the wires run straight on across it. Pure geometry: the wire
    /// presenter decides which segments make one line.
    /// </summary>
    public sealed class OverheadRun
    {
        /// <summary>One segment of the line: its trimmed curve, and whether the line runs along it from its end to its start.</summary>
        public struct Piece
        {
            public Bezier3 Curve;
            public bool Reversed;
        }

        /// <summary>A support's place: which piece, the curve parameter there, and how far along the whole line.</summary>
        public struct Station
        {
            public int Piece;
            public float T;
            public float Along;
        }

        const int MaxSamples = 128;

        readonly Piece[] m_Pieces;
        readonly float[] m_Starts;
        readonly float[][] m_Table;

        /// <summary>Length of the whole line, metres, along its pieces' curves.</summary>
        public readonly float Length;

        /// <summary>A loop: the line comes back to where it started, so its last support is followed by its first.</summary>
        public readonly bool Closed;

        public int PieceCount => m_Pieces.Length;

        public OverheadRun(IReadOnlyList<Piece> pieces, bool closed)
        {
            m_Pieces = new Piece[pieces.Count];
            m_Starts = new float[pieces.Count];
            m_Table = new float[pieces.Count][];
            float along = 0f;
            for (int i = 0; i < pieces.Count; i++)
            {
                m_Pieces[i] = pieces[i];
                m_Starts[i] = along;
                m_Table[i] = ArcTable(pieces[i].Curve);
                along += m_Table[i][m_Table[i].Length - 1];
            }

            Length = along;
            Closed = closed && pieces.Count > 0;
        }

        public Piece this[int piece] => m_Pieces[piece];

        /// <summary>Length of one piece, metres.</summary>
        public float PieceLength(int piece) => m_Table[piece][m_Table[piece].Length - 1];

        /// <summary>The piece and curve parameter at a distance along the line (clamped to it).</summary>
        public Station At(float along)
        {
            along = math.clamp(along, 0f, Length);
            int lo = 0, hi = m_Pieces.Length - 1;
            while (lo < hi)
            {
                int mid = (lo + hi + 1) / 2;
                if (m_Starts[mid] <= along) lo = mid;
                else hi = mid - 1;
            }

            // A point exactly where two pieces meet belongs to the earlier one, so it is only ever one station.
            while (lo > 0 && along - m_Starts[lo] <= 1e-4f) lo--;
            float local = math.clamp(along - m_Starts[lo], 0f, PieceLength(lo));
            float own = m_Pieces[lo].Reversed ? PieceLength(lo) - local : local;
            return new Station { Piece = lo, T = TAt(m_Table[lo], own), Along = along };
        }

        public float3 Position(in Station s) => m_Pieces[s.Piece].Curve.Position(s.T);

        /// <summary>The right of the line's own direction of travel at a station (a backward piece's left).</summary>
        public float3 Right(in Station s) => m_Pieces[s.Piece].Curve.Right(s.T) * (m_Pieces[s.Piece].Reversed ? -1f : 1f);

        public float3 PositionAt(float along) => Position(At(along));

        /// <summary>
        /// Even distances along a line of this length about <paramref name="spacing"/>
        /// apart, from 0 to the length; a loop's last is left out, its first standing there.
        /// </summary>
        public static List<float> Even(float length, float spacing, bool closed)
        {
            int count = math.max(1, (int)math.round(length / math.max(1e-3f, spacing)));
            var result = new List<float>(count + 1);
            for (int i = 0; i <= count; i++)
            {
                if (closed && i == count) break;
                result.Add(length * i / count);
            }

            return result;
        }

        /// <summary>
        /// Where the supports stand: evenly about <paramref name="spacing"/> apart
        /// along the whole line, plus one wherever a wire hung
        /// <paramref name="lowestWire"/> above the path would sag nearer than the
        /// traction clearance to the path rising beneath it (at most
        /// <paramref name="maxAdded"/> of those).
        /// </summary>
        public List<Station> Stations(float spacing, float lowestWire, int maxAdded)
        {
            List<float> along = Even(Length, spacing, Closed);
            // A loop's closing span runs from its last support back to its first, at the line's length.
            if (Closed) along.Add(Length);
            for (int added = 0; added < maxAdded; added++)
            {
                int worstSpan = -1;
                float worstAlong = 0f, worst = 0f;
                for (int i = 0; i + 1 < along.Count; i++)
                {
                    if (along[i + 1] - along[i] < OverheadSpans.ShortestSpan * 2f) continue;
                    NVector3 from = N(PositionAt(along[i]) + new float3(0f, lowestWire, 0f));
                    NVector3 to = N(PositionAt(along[i + 1]) + new float3(0f, lowestWire, 0f));
                    for (int k = 1; k < 8; k++)
                    {
                        float f = k / 8f, d = math.lerp(along[i], along[i + 1], f);
                        float shortfall = OverheadSpans.TractionClearance - (OverheadSpans.WireAt(from, to, f, OverheadSpans.TractionTautness).Y - PositionAt(d).y);
                        if (shortfall > worst)
                        {
                            worst = shortfall;
                            worstSpan = i;
                            worstAlong = d;
                        }
                    }
                }

                if (worstSpan < 0) break;
                along.Insert(worstSpan + 1, worstAlong);
            }

            if (Closed) along.RemoveAt(along.Count - 1);
            var stations = new List<Station>(along.Count);
            foreach (float d in along) stations.Add(At(d));
            return stations;
        }

        /// <summary>Distance along a curve at each of its samples, from its start (t = 0).</summary>
        static float[] ArcTable(in Bezier3 curve)
        {
            float rough = math.distance(curve.A, curve.B) + math.distance(curve.B, curve.C) + math.distance(curve.C, curve.D);
            int steps = math.clamp((int)math.ceil(rough / 2f), 8, MaxSamples);
            var table = new float[steps + 1];
            float3 previous = curve.A;
            for (int i = 1; i <= steps; i++)
            {
                float3 p = curve.Position(i / (float)steps);
                table[i] = table[i - 1] + math.distance(previous, p);
                previous = p;
            }

            return table;
        }

        /// <summary>The curve parameter a distance from the start of a curve, from its table.</summary>
        static float TAt(float[] table, float distance)
        {
            int steps = table.Length - 1;
            if (distance <= 0f) return 0f;
            if (distance >= table[steps]) return 1f;
            int lo = 0, hi = steps;
            while (hi - lo > 1)
            {
                int mid = (lo + hi) / 2;
                if (table[mid] <= distance) lo = mid;
                else hi = mid;
            }

            float span = table[hi] - table[lo];
            float f = span > 0f ? (distance - table[lo]) / span : 0f;
            return (lo + f) / steps;
        }

        static NVector3 N(float3 v) => new NVector3(v.x, v.y, v.z);
    }
}
