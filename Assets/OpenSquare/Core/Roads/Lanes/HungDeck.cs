using System.Collections.Generic;
using Unity.Mathematics;

namespace OpenSquare.Core.Roads.Lanes
{
    /// <summary>
    /// The deck of a stress ribbon bridge (#1765): a thin band that hangs between its supports, lower than the road's own line by a
    /// parabola over each span. The road's curve stays the line through the supports; the mesh, the edges and everybody's path
    /// on it are lowered by this, the one place that says by how much.
    /// </summary>
    public sealed class HungDeck
    {
        /// <summary>The hanging spans: where each begins and ends on the road's curve (its parameter), and how far its middle hangs, metres.</summary>
        public readonly List<(float T0, float T1, float Sag)> Spans = new List<(float T0, float T1, float Sag)>();

        /// <summary>How far the deck hangs below the road's line at a curve parameter, metres.</summary>
        public float SagAt(float t)
        {
            foreach ((float t0, float t1, float sag) in Spans)
            {
                if (t <= t0 || t >= t1) continue;
                float u = (t - t0) / (t1 - t0);
                return 4f * sag * u * (1f - u);
            }

            return 0f;
        }

        /// <summary>Where the pieces of <see cref="Lines"/> begin and end between two of the road's curve parameters: one more than there are pieces.</summary>
        public float[] Stops(float from, float to)
        {
            var stops = new List<float> { from };
            foreach ((float t0, float t1, float _) in Spans)
            {
                if (t0 > stops[stops.Count - 1] + 1e-4f && t0 < to - 1e-4f) stops.Add(t0);
                if (t1 > stops[stops.Count - 1] + 1e-4f && t1 < to - 1e-4f) stops.Add(t1);
            }

            stops.Add(math.max(to, from));
            return stops.ToArray();
        }

        /// <summary>
        /// A line beside the road (a lane, or the road itself) between two of its curve's parameters, as pieces that hang with the
        /// deck: one for each hanging span and one for each stretch between them.
        /// </summary>
        public Bezier3[] Lines(in Bezier3 line, float from, float to)
        {
            float[] stops = Stops(from, to);
            float range = math.max(1e-6f, to - from);
            var pieces = new Bezier3[stops.Length - 1];
            for (int i = 0; i < pieces.Length; i++)
            {
                float a = stops[i], b = stops[i + 1];
                pieces[i] = Hang(line.Sub(math.saturate((a - from) / range), math.saturate((b - from) / range)), a, b);
            }

            return pieces;
        }

        /// <summary>A piece of a line between two parameters, lowered with the span it lies on. A parabola is a cubic curve too, so it is exact.</summary>
        Bezier3 Hang(Bezier3 piece, float a, float b)
        {
            float middle = (a + b) * 0.5f;
            foreach ((float t0, float t1, float sag) in Spans)
            {
                if (middle <= t0 || middle >= t1) continue;
                float u0 = math.saturate((a - t0) / (t1 - t0)), u1 = math.saturate((b - t0) / (t1 - t0));
                float q0 = 4f * sag * u0 * (1f - u0), q2 = 4f * sag * u1 * (1f - u1), q1 = q0 + 2f * sag * (1f - 2f * u0) * (u1 - u0);
                piece.A.y -= q0;
                piece.B.y -= (q0 + 2f * q1) / 3f;
                piece.C.y -= (2f * q1 + q2) / 3f;
                piece.D.y -= q2;
                break;
            }

            return piece;
        }
    }
}
