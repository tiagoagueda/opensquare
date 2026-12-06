using System;
using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;

namespace OpenSquare.Core.Draw
{
    /// <summary>What the drawing aids worked out for the end point of a line being drawn (issue #598).</summary>
    public readonly struct Aim
    {
        /// <summary>The end point after the snap, on the ground plane (x east, z north).</summary>
        public readonly double X, Z;

        /// <summary>From the anchor to the end point, in metres.</summary>
        public readonly double Length;

        /// <summary>Whether there is a line before this one to measure against: <see cref="Degrees"/> is then the turn off it.</summary>
        public readonly bool HasAngle;

        /// <summary>The turn from the line before, 0 to 180: 0 is straight on, 90 a right angle. With no line before, the bearing, 0 to 360 clockwise from north.</summary>
        public readonly double Degrees;

        /// <summary>The end point was moved to a step or to straight on.</summary>
        public readonly bool Snapped;

        public Aim(double x, double z, double length, bool hasAngle, double degrees, bool snapped)
        {
            X = x;
            Z = z;
            Length = length;
            HasAngle = hasAngle;
            Degrees = degrees;
            Snapped = snapped;
        }
    }

    /// <summary>
    /// Precision building for networks (issue #598): where a line ends when Shift snaps its angle or Alt keeps it
    /// straight on, and the length and angle to show. One piece of code for every network tool, so the preview and
    /// the command get the same end point. Unity-free; the tools pass what they hold as plain numbers.
    /// </summary>
    public static class DrawAids
    {
        /// <summary>The angle steps the settings offer, in degrees.</summary>
        public static readonly int[] Steps = { 5, 15, 45 };

        public const int DefaultStep = 15;

        /// <summary>The step Shift snaps to, from the settings.</summary>
        public static int StepDegrees { get; set; } = DefaultStep;

        /// <summary>Whether the length and angle are shown by the cursor, from the settings.</summary>
        public static bool ShowReadout { get; set; } = true;

        /// <summary>A step as the settings may hold it: one of <see cref="Steps"/>.</summary>
        public static int ClampStep(int degrees) => Array.IndexOf(Steps, degrees) >= 0 ? degrees : DefaultStep;

        /// <summary>
        /// Where the line from the anchor to the cursor ends. With <paramref name="straight"/> it goes on exactly in
        /// the direction of the line before; with <paramref name="snap"/> its turn off that line (or, with none,
        /// its bearing from north) is rounded to <paramref name="stepDegrees"/>. The length is the cursor's distance.
        /// </summary>
        /// <param name="hasReference">There is a line before, running in <paramref name="refDx"/>, <paramref name="refDz"/>.</param>
        public static Aim Resolve(double anchorX, double anchorZ, double cursorX, double cursorZ, bool hasReference, double refDx, double refDz,
            bool snap, bool straight, double stepDegrees)
        {
            double dx = cursorX - anchorX, dz = cursorZ - anchorZ;
            double length = Math.Sqrt(dx * dx + dz * dz);
            if (length < 1e-6) return new Aim(cursorX, cursorZ, 0.0, false, 0.0, false);

            double bearing = Bearing(dx, dz);
            bool hasRef = hasReference && refDx * refDx + refDz * refDz > 1e-12;
            double reference = hasRef ? Bearing(refDx, refDz) : 0.0;
            bool snapped = false;
            double step = stepDegrees > 0.0 ? stepDegrees : DefaultStep;
            if (hasRef)
            {
                double turn = Wrap(bearing - reference);
                if (straight)
                {
                    turn = 0.0;
                    snapped = true;
                }
                else if (snap)
                {
                    turn = Math.Round(turn / step) * step;
                    snapped = true;
                }

                if (snapped) bearing = Normalise(reference + turn);
                double shown = Math.Abs(Wrap(bearing - reference));
                return Finish(anchorX, anchorZ, bearing, length, true, Math.Round(shown, 6), snapped);
            }

            if (snap)
            {
                bearing = Normalise(Math.Round(bearing / step) * step);
                snapped = true;
            }

            return Finish(anchorX, anchorZ, bearing, length, false, bearing, snapped);
        }

        static Aim Finish(double ax, double az, double bearing, double length, bool hasAngle, double degrees, bool snapped)
        {
            double radians = bearing * Math.PI / 180.0;
            return new Aim(ax + Math.Sin(radians) * length, az + Math.Cos(radians) * length, length, hasAngle, degrees, snapped);
        }

        /// <summary>The compass bearing of a direction, 0 to 360, clockwise from north (z).</summary>
        public static double Bearing(double dx, double dz) => Normalise(Math.Atan2(dx, dz) * 180.0 / Math.PI);

        static double Normalise(double degrees)
        {
            degrees %= 360.0;
            return degrees < 0.0 ? degrees + 360.0 : degrees;
        }

        /// <summary>An angle difference brought to -180 to 180.</summary>
        static double Wrap(double degrees)
        {
            degrees = Normalise(degrees);
            return degrees > 180.0 ? degrees - 360.0 : degrees;
        }

        // ---------- What to show ----------

        static Readout s_Readout;
        static int s_ReadoutFrame = int.MinValue;

        /// <summary>The length of a line being drawn and its angle, for the label by the cursor.</summary>
        public struct Readout
        {
            public double Length;
            public bool HasAngle;
            public double Degrees;
            public bool Snapped;
        }

        /// <summary>Called by a tool each frame it draws a line. <paramref name="frame"/> is the frame count: a readout nobody renews goes away.</summary>
        public static void Show(in Aim aim, double length, int frame)
        {
            s_Readout = new Readout { Length = length, HasAngle = aim.HasAngle, Degrees = aim.Degrees, Snapped = aim.Snapped };
            s_ReadoutFrame = frame;
        }

        public static void Clear() => s_ReadoutFrame = int.MinValue;

        /// <summary>The readout of this frame or the one before, when the settings show it.</summary>
        public static bool TryGet(int frame, out Readout readout)
        {
            readout = s_Readout;
            return ShowReadout && frame - s_ReadoutFrame <= 1 && s_ReadoutFrame != int.MinValue;
        }

        /// <summary>The lines of the label: the length, then the angle. A bearing is a compass direction, so it says so.</summary>
        public static List<string> Lines(in Readout readout)
        {
            var lines = new List<string> { DisplayUnits.Length(readout.Length) };
            lines.Add(readout.HasAngle
                ? DisplayUnits.Angle(readout.Degrees)
                : Translations.T("{0} from north", DisplayUnits.Angle(readout.Degrees)));
            return lines;
        }
    }
}
