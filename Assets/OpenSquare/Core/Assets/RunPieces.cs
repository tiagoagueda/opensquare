using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Assets
{
    /// <summary>
    /// Fences, walls, railings and hedges drawn as lines with the props tool's
    /// row (issue #703), Unity-free so it can be tested. A run piece is a prop
    /// much longer across (its width, model X) than it is deep: laid along a
    /// line, its pieces stand end to end, turned so their long side follows the
    /// line, and as many as fill the line without a gap.
    /// </summary>
    public static class RunPieces
    {
        /// <summary>
        /// Whether a prop is laid as a run along a line rather than as a row of
        /// separate copies: at least a metre wide and twice as wide as it is deep
        /// (a hedge, a railing, a stretch of wall).
        /// </summary>
        public static bool IsRunPiece(double width, double depth) => width >= 1.0 && depth > 0.0 && width >= 2.0 * depth;

        /// <summary>
        /// The pieces of a run from (<paramref name="ax"/>, <paramref name="az"/>) to
        /// (<paramref name="bx"/>, <paramref name="bz"/>), each <paramref name="pieceLength"/> long:
        /// enough to cover the line, the last ones overlapping a little rather than leaving
        /// a gap, spread evenly along it. Each heading turns the piece's width (model X)
        /// along the line, plus <paramref name="turn"/> degrees (half a turn faces it the
        /// other way). At least one piece, at most <paramref name="max"/>.
        /// </summary>
        public static List<(float x, float z, float yaw)> Lay(float ax, float az, float bx, float bz, float pieceLength, float turn, int max)
        {
            var pieces = new List<(float x, float z, float yaw)>();
            if (max <= 0 || !(pieceLength > 0f)) return pieces;
            float dx = bx - ax, dz = bz - az;
            float length = (float)Math.Sqrt(dx * dx + dz * dz);
            float ux = 0f, uz = 1f;
            if (length > 1e-3f)
            {
                ux = dx / length;
                uz = dz / length;
            }

            // Never a gap: a line a little longer than whole pieces takes one more, and they overlap.
            int count = Math.Max(1, (int)Math.Ceiling(length / pieceLength - 1e-3f));
            count = Math.Min(count, max);
            float step = count > 1 ? (length - pieceLength) / (count - 1) : 0f;
            if (length < pieceLength) step = 0f;
            float heading = (float)(Math.Atan2(ux, uz) * 180.0 / Math.PI);
            float yaw = Wrap(heading - 90f + turn);
            float first = length < pieceLength ? length * 0.5f : pieceLength * 0.5f;
            for (int i = 0; i < count; i++)
            {
                float along = first + step * i;
                pieces.Add((ax + ux * along, az + uz * along, yaw));
            }

            return pieces;
        }

        static float Wrap(float degrees)
        {
            float d = degrees % 360f;
            return d < 0f ? d + 360f : d;
        }
    }
}
