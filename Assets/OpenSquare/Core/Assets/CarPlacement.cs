using System;

namespace OpenSquare.Core.Assets
{
    /// <summary>
    /// Where a car of a train stands (#941): between its two ends on the track,
    /// its middle halfway between them and turned along the chord from its back
    /// end to its front end. Cars drawn one after another this way meet end to
    /// end on curves as on the straight, as the cars of an articulated unit do
    /// over the bogie they share. Pure maths for the view.
    /// </summary>
    public static class CarPlacement
    {
        /// <summary>Ends closer than this, metres, give no direction.</summary>
        public const float ShortestChordMetres = 0.05f;

        /// <summary>
        /// The middle (<paramref name="cx"/>, <paramref name="cy"/>, <paramref name="cz"/>) of a car whose
        /// front end is at (<paramref name="fx"/>, <paramref name="fy"/>, <paramref name="fz"/>) and back
        /// end at (<paramref name="bx"/>, <paramref name="by"/>, <paramref name="bz"/>), and the way it
        /// faces on the ground (<paramref name="dirX"/>, <paramref name="dirZ"/>, unit length), from its
        /// back towards its front. False, and the front end with no direction, when the ends are
        /// too close on the ground to say which way it faces.
        /// </summary>
        public static bool Between(float fx, float fy, float fz, float bx, float by, float bz,
            out float cx, out float cy, out float cz, out float dirX, out float dirZ)
        {
            float dx = fx - bx, dz = fz - bz;
            double length = Math.Sqrt((double)dx * dx + (double)dz * dz);
            if (double.IsNaN(length) || length < ShortestChordMetres)
            {
                cx = fx;
                cy = fy;
                cz = fz;
                dirX = 0f;
                dirZ = 0f;
                return false;
            }

            cx = (fx + bx) * 0.5f;
            cy = (fy + by) * 0.5f;
            cz = (fz + bz) * 0.5f;
            dirX = (float)(dx / length);
            dirZ = (float)(dz / length);
            return true;
        }
    }
}
