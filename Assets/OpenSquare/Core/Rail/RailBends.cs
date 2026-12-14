using System;

namespace OpenSquare.Core.Rail
{
    /// <summary>
    /// Track that changes direction at a node (#1154, #1142): a bend sharper
    /// than a switch is eased into a curve of the line's least radius, which
    /// needs room along both arms (the tangent length); a branch leaves through
    /// a switch and then curves. Pure geometry in degrees and metres, shared by
    /// the junction shapes and the lane network.
    /// </summary>
    public static class RailBends
    {
        /// <summary>Sharpest a railway branch may leave a line straight from the switch, degrees, without a curve beyond it.</summary>
        public const float SwitchDegrees = 30f;

        /// <summary>Slack on <see cref="SwitchDegrees"/>, degrees, so a branch drawn at exactly 30° behaves the same everywhere.</summary>
        public const float AngleTolerance = 0.5f;

        /// <summary>Share by which a curve may fall short of the least radius and still count as that radius (float noise, track offsets).</summary>
        public const float RadiusTolerance = 0.02f;

        /// <summary>
        /// Sharpest turn a tram takes at a junction, degrees (#1142): a street
        /// corner of 90°, and a skewed one, but no hairpin between nearly
        /// parallel arms. A tram comes round only on the turning loop at the end
        /// of its line (#193).
        /// </summary>
        public const float TramMaxTurnDegrees = 120f;

        /// <summary>Below this turn, degrees, track runs on straight and needs no curve.</summary>
        public const float StraightDegrees = 0.5f;

        /// <summary>
        /// How far from the node along each arm a curve of <paramref name="radius"/>
        /// turning <paramref name="turnDegrees"/> begins: R tan(θ / 2).
        /// </summary>
        public static float TangentLength(float turnDegrees, float radius)
        {
            if (turnDegrees <= 0f || radius <= 0f)
            {
                return 0f;
            }

            double half = Math.Min(179.9, turnDegrees) * Math.PI / 360.0;
            return (float)(radius * Math.Tan(half));
        }

        /// <summary>The radius of the curve that turns <paramref name="turnDegrees"/> between tangent points <paramref name="tangent"/> from the node; infinite for no turn.</summary>
        public static float RadiusFor(float tangent, float turnDegrees)
        {
            if (turnDegrees < StraightDegrees)
            {
                return float.PositiveInfinity;
            }

            double half = Math.Min(179.9, turnDegrees) * Math.PI / 360.0;
            return (float)(Math.Max(0f, tangent) / Math.Tan(half));
        }

        /// <summary>
        /// The mean radius of a piece of track turning <paramref name="turnDegrees"/>
        /// over <paramref name="length"/> metres (#1116): an imported turnout's
        /// short piece, whose few points make a kink, is judged by this, not by
        /// the tightest bend of the curve fitted through them.
        /// </summary>
        public static float AverageRadius(float length, float turnDegrees) =>
            turnDegrees < StraightDegrees ? float.PositiveInfinity : (float)(length / (turnDegrees * Math.PI / 180.0));

        /// <summary>Whether a curve of <paramref name="radius"/> counts as no tighter than <paramref name="least"/>.</summary>
        public static bool WideEnough(float radius, float least) => radius >= least * (1f - RadiusTolerance);

        /// <summary>Whether a branch leaving at <paramref name="turnDegrees"/> may do so straight from its switch.</summary>
        public static bool WithinSwitch(float turnDegrees) => turnDegrees <= SwitchDegrees + AngleTolerance;
    }
}
