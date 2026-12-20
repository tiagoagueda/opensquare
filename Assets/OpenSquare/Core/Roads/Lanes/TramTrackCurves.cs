// A tram's speed by the radius of its track, in street bends and junction turns alike (#1308). OpenSquare's own (MIT).

using System.Collections.Generic;
using OpenSquare.Core.Rail;
using Unity.Mathematics;

namespace OpenSquare.Core.Roads.Lanes
{
    /// <summary>
    /// The curves of tram track and the speed a tram takes them at (#1308): one
    /// measure of the radius and one rule (<see cref="TramCurves.CurveSpeed"/>)
    /// for a street that bends and for a turn through a junction, so a bend and
    /// a corner of one radius are run at one speed.
    /// <para>The radius is that of the heading's change over <see cref="Window"/>
    /// metres: a round curve gives its own, and a short kink (two street pieces
    /// meeting at a few degrees) the wider curve a car with its bogies that far
    /// apart makes of it, not the tiny one drawn.</para>
    /// </summary>
    public static class TramTrackCurves
    {
        /// <summary>Length a curve is measured over, metres: about the bogie spacing of a short tram.</summary>
        public const float Window = 6f;

        /// <summary>Longest step the track is sampled at, metres.</summary>
        const float Spacing = 1f;

        /// <summary>Stretches next to each other whose speeds are this close, m/s, are one, at the lower.</summary>
        const float SameSpeed = 0.5f;

        /// <summary>The tightest radius of a piece of track, metres; infinite when it runs straight.</summary>
        public static float Radius(in Bezier3 curve)
        {
            float[] headings = Headings(curve, out float step);
            float least = float.PositiveInfinity;
            for (int i = 0; i < headings.Length; i++) least = math.min(least, RadiusAt(headings, step, i));
            return least;
        }

        /// <summary>
        /// The stretches of a lane whose curve a tram takes slower than <paramref name="lineSpeed"/>,
        /// metres from the lane's start the way <paramref name="curve"/> runs, in order; null when none.
        /// <paramref name="length"/> is the lane's as traffic measures it.
        /// </summary>
        public static SpeedStretch[] Stretches(in Bezier3 curve, float length, int gaugeMm, float lineSpeed)
        {
            float[] headings = Headings(curve, out float step);
            float scale = length / (step * headings.Length);
            List<SpeedStretch> found = null;
            float from = 0f, low = 0f, high = 0f;
            bool open = false;
            for (int i = 0; i <= headings.Length; i++)
            {
                float speed = i < headings.Length ? TramCurves.CurveSpeed(RadiusAt(headings, step, i), gaugeMm, lineSpeed) : lineSpeed;
                bool slow = speed < lineSpeed;
                if (open && slow && math.max(high, speed) - math.min(low, speed) <= SameSpeed)
                {
                    low = math.min(low, speed);
                    high = math.max(high, speed);
                    continue;
                }

                float at = i * step * scale;
                if (open) (found ??= new List<SpeedStretch>()).Add(new SpeedStretch(from, at, low));
                open = slow;
                from = at;
                low = high = speed;
            }

            return found?.ToArray();
        }

        /// <summary>Heading of each equal step of the curve on the ground plan, radians, unwrapped (no jumps of a full turn).</summary>
        static float[] Headings(in Bezier3 curve, out float step)
        {
            // From the curve's start (#1123): far from the map's centre a float's rounding alone bends a straight line.
            var local = new Bezier3(float3.zero, curve.B - curve.A, curve.C - curve.A, curve.D - curve.A);
            int samples = math.clamp((int)math.ceil(local.Length() * 4f / Spacing), 16, 2048);
            var points = new float2[samples + 1];
            var along = new float[samples + 1];
            for (int i = 1; i <= samples; i++)
            {
                points[i] = local.Position(i / (float)samples).xz;
                along[i] = along[i - 1] + math.distance(points[i - 1], points[i]);
            }

            float length = math.max(1e-3f, along[samples]);
            int steps = math.clamp((int)math.ceil(length / Spacing), 1, 512);
            step = length / steps;
            var headings = new float[steps];
            float2 before = points[0];
            int k = 0;
            for (int i = 0; i < steps; i++)
            {
                float at = i == steps - 1 ? along[samples] : (i + 1) * step;
                while (k < samples - 1 && along[k + 1] < at) k++;
                float span = along[k + 1] - along[k];
                float2 here = math.lerp(points[k], points[k + 1], span > 0f ? math.saturate((at - along[k]) / span) : 1f);
                float2 d = here - before;
                float heading = math.lengthsq(d) > 1e-10f ? math.atan2(d.y, d.x) : i > 0 ? headings[i - 1] : 0f;
                if (i > 0)
                {
                    while (heading - headings[i - 1] > math.PI) heading -= 2f * math.PI;
                    while (heading - headings[i - 1] < -math.PI) heading += 2f * math.PI;
                }

                headings[i] = heading;
                before = here;
            }

            return headings;
        }

        /// <summary>The radius round step <paramref name="i"/>: <see cref="Window"/> over the heading's change in the window about it, kept inside the curve.</summary>
        static float RadiusAt(float[] headings, float step, int i)
        {
            int reach = math.max(1, (int)math.round(Window / step)); // steps between the two headings compared
            int a = math.clamp(i - reach / 2, 0, math.max(0, headings.Length - 1 - reach));
            int b = math.min(headings.Length - 1, a + reach);
            float turn = math.abs(headings[b] - headings[a]);
            if (turn < 1e-4f) return float.PositiveInfinity;
            return (b - a == reach ? reach * step : Window) / turn; // a piece shorter than the window: as if straight beyond it
        }
    }
}
