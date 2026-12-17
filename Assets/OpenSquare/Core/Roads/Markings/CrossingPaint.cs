using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Roads.Markings
{
    /// <summary>
    /// The straight line a crossing's paint lies on (#1175): from one kerb to the other, square to its road, at one
    /// setback from the junction. Points on it are <c>x</c> metres across from the first end (towards the second)
    /// and <c>along</c> metres along the road (away from the junction).
    /// </summary>
    public readonly struct CrossingLine
    {
        /// <summary>The first end of the line (on the first pavement's middle), x, height, z.</summary>
        public readonly float OX, OY, OZ;

        /// <summary>Unit direction across the road, from the first end to the second, on the ground (x, z).</summary>
        public readonly float AcrossX, AcrossZ;

        /// <summary>Unit direction along the road, away from the junction, on the ground (x, z): square to <see cref="AcrossX"/>.</summary>
        public readonly float AlongX, AlongZ;

        /// <summary>From one pavement's middle to the other's, metres.</summary>
        public readonly float Width;

        /// <summary>How much higher the second end is than the first, metres (a crossing on a sloping deck).</summary>
        public readonly float Rise;

        public CrossingLine(float ox, float oy, float oz, float acrossX, float acrossZ, float alongX, float alongZ, float width, float rise)
        {
            OX = ox;
            OY = oy;
            OZ = oz;
            AcrossX = acrossX;
            AcrossZ = acrossZ;
            AlongX = alongX;
            AlongZ = alongZ;
            Width = width;
            Rise = rise;
        }

        /// <summary>How far along the road, away from the junction, the line lies, measured on <see cref="AlongX"/> from the map's origin.</summary>
        public float Setback => OX * AlongX + OZ * AlongZ;

        /// <summary>The point <paramref name="x"/> metres across from the first end and <paramref name="along"/> metres along the road.</summary>
        public void At(float x, float along, out float px, out float py, out float pz)
        {
            px = OX + AcrossX * x + AlongX * along;
            pz = OZ + AcrossZ * x + AlongZ * along;
            py = OY + (Width > 0f ? Rise * (x / Width) : 0f);
        }
    }

    /// <summary>
    /// Where a crossing's paint goes (#1175, after #1118): a straight line from kerb to kerb, square to the road the
    /// crossing goes over, at a constant setback, not the walking path's curve (pedestrians keep that path; only the
    /// paint is straight). Zebra bars along it, each the same width, parallel to the road; kerb ramps at its two ends;
    /// and how far back the approach's stop or give-way line must lie to stay behind it.
    /// </summary>
    public static class CrossingPaint
    {
        /// <summary>The clear gap between a crossing's paint and the stop or give-way line behind it, metres.</summary>
        public const float StopLineGap = 0.5f;

        /// <summary>
        /// The straight line of a crossing whose walking path runs from pavement end a to pavement end b, over a road
        /// going away from the junction along (<paramref name="dirX"/>, <paramref name="dirZ"/>). The line is square
        /// to that direction, as far out as the further of the two ends, so both kerbs are there along it. With no
        /// usable direction (zero, or along the path itself) the line runs straight from a to b.
        /// False when the two ends are too close for a crossing.
        /// </summary>
        public static bool Line(float ax, float ay, float az, float bx, float by, float bz, float dirX, float dirZ, out CrossingLine line)
        {
            line = default;
            float chordX = bx - ax, chordZ = bz - az;
            float chord = (float)Math.Sqrt(chordX * chordX + chordZ * chordZ);
            if (chord < 0.5f) return false;

            float dirLength = (float)Math.Sqrt(dirX * dirX + dirZ * dirZ);
            float alongX, alongZ;
            if (dirLength > 1e-4f)
            {
                alongX = dirX / dirLength;
                alongZ = dirZ / dirLength;
            }
            else
            {
                alongX = 0f;
                alongZ = 0f;
            }

            // Across the road: square to its direction, pointing from a to b.
            float acrossX = alongZ, acrossZ = -alongX;
            float width = chordX * acrossX + chordZ * acrossZ;
            if (width < 0f)
            {
                acrossX = -acrossX;
                acrossZ = -acrossZ;
                width = -width;
            }

            // A direction nearly along the path itself says nothing about the road: straight from a to b instead.
            if (width < chord * 0.5f)
            {
                acrossX = chordX / chord;
                acrossZ = chordZ / chord;
                alongX = -acrossZ;
                alongZ = acrossX;
                width = chord;
                line = new CrossingLine(ax, ay, az, acrossX, acrossZ, alongX, alongZ, width, by - ay);
                return true;
            }

            float setA = ax * alongX + az * alongZ, setB = bx * alongX + bz * alongZ;
            float shift = Math.Max(setA, setB) - setA;
            line = new CrossingLine(ax + alongX * shift, ay, az + alongZ * shift, acrossX, acrossZ, alongX, alongZ, width, by - ay);
            return true;
        }

        /// <summary>
        /// The zebra's bars across the line, from-to metres along it (<see cref="JunctionMarkingRules.ZebraBars"/>),
        /// between the kerb ramps: the first pavement's half width <paramref name="fromHalf"/> and a ramp's length in
        /// from the first end, and the same from the second. Each bar lies <see cref="RoadMarkingStyle.ZebraLength"/>
        /// along the road, centred on the line.
        /// </summary>
        public static void Bars(RoadMarkingStyle style, in CrossingLine line, float fromHalf, float toHalf, float rampLength, List<(float from, float to)> into)
        {
            float from = fromHalf + rampLength, to = line.Width - toHalf - rampLength;
            if (to - from < style.ZebraBar) return;
            JunctionMarkingRules.ZebraBars(style, from, to, into);
        }

        /// <summary>
        /// How far back from its own end at the junction an approach lane's stop or give-way line must lie
        /// (<paramref name="back"/> is the rules' distance, <see cref="JunctionMarkingRules.LineBack"/>) to stay behind
        /// the crossing on its road: past the crossing's paint by <see cref="StopLineGap"/> and half the line's own width.
        /// <paramref name="laneEndSetback"/> is the lane's end measured as <see cref="CrossingLine.Setback"/> is.
        /// </summary>
        public static float LineBack(RoadMarkingStyle style, float back, in CrossingLine line, float laneEndSetback)
        {
            float behind = line.Setback + style.ZebraLength * 0.5f + StopLineGap + style.StopLineWidth * 0.5f - laneEndSetback;
            return Math.Max(back, behind);
        }
    }
}
