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

        /// <summary>The length steps the settings offer, in metres; 0 leaves the length as the cursor has it.</summary>
        public static readonly int[] LengthSteps = { 0, 1, 5, 10 };

        public const int DefaultLengthStep = 1;

        /// <summary>The round length Shift brings a line to, metres, from the settings; 0 for none.</summary>
        public static int LengthStepMetres { get; set; } = DefaultLengthStep;

        /// <summary>A length step as the settings may hold it: one of <see cref="LengthSteps"/>.</summary>
        public static int ClampLengthStep(int metres) => Array.IndexOf(LengthSteps, metres) >= 0 ? metres : DefaultLengthStep;

        /// <summary>A slope smaller than this (rise over run) is not worth a line of the readout: half a percent.</summary>
        public const double LeastGradeShown = 0.005;

        /// <summary>
        /// Where the line from the anchor to the cursor ends. With <paramref name="straight"/> it goes on exactly in
        /// the direction of the line before; with <paramref name="snap"/> its turn off that line (or, with none,
        /// its bearing from north) is rounded to <paramref name="stepDegrees"/>. The length is the cursor's distance.
        /// </summary>
        /// <param name="hasReference">There is a line before, running in <paramref name="refDx"/>, <paramref name="refDz"/>.</param>
        public static Aim Resolve(double anchorX, double anchorZ, double cursorX, double cursorZ, bool hasReference, double refDx, double refDz,
            bool snap, bool straight, double stepDegrees) =>
            Resolve(anchorX, anchorZ, cursorX, cursorZ, hasReference, refDx, refDz, snap, straight, stepDegrees, 0.0);

        /// <summary>
        /// As <see cref="Resolve(double, double, double, double, bool, double, double, bool, bool, double)"/>; with
        /// <paramref name="snap"/> the length is also brought to a whole number of <paramref name="lengthStep"/> metres
        /// (at least one step), so runs come out at round lengths. 0 leaves the length alone.
        /// </summary>
        public static Aim Resolve(double anchorX, double anchorZ, double cursorX, double cursorZ, bool hasReference, double refDx, double refDz,
            bool snap, bool straight, double stepDegrees, double lengthStep)
        {
            double dx = cursorX - anchorX, dz = cursorZ - anchorZ;
            double length = Math.Sqrt(dx * dx + dz * dz);
            if (length < 1e-6) return new Aim(cursorX, cursorZ, 0.0, false, 0.0, false);
            if (snap && lengthStep > 0.0) length = RoundLength(length, lengthStep);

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

        /// <summary>A length brought to the nearest whole number of steps, never less than one step.</summary>
        public static double RoundLength(double length, double step) =>
            step <= 0.0 ? length : Math.Max(step, Math.Round(length / step) * step);

        /// <summary>
        /// The guide lines while a snap holds (issue #598): from the anchor, straight on along the line before and
        /// square to it either side; with no line before, north-south and east-west. Each is a direction on the
        /// ground plane (x, z) of length 1. Empty when nothing is snapped.
        /// </summary>
        public static (double dx, double dz)[] Guides(in Aim aim, bool hasReference, double refDx, double refDz)
        {
            if (!aim.Snapped) return Array.Empty<(double, double)>();
            double length = Math.Sqrt(refDx * refDx + refDz * refDz);
            if (!hasReference || length < 1e-9)
            {
                refDx = 0.0;
                refDz = 1.0;
            }
            else
            {
                refDx /= length;
                refDz /= length;
            }

            return new[] { (refDx, refDz), (-refDx, -refDz), (refDz, -refDx), (-refDz, refDx) };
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

        /// <summary>The length of a line being drawn and its angle, for the label by the cursor; and its slope, its fall as a gravity line, or the size of an area.</summary>
        public struct Readout
        {
            public double Length;
            public bool HasAngle;
            public double Degrees;
            public bool Snapped;

            /// <summary>The ground's rise over the run from the start to the end (0.05 for 5 % up, negative down), when <see cref="HasGrade"/>.</summary>
            public bool HasGrade;
            public double Grade;

            /// <summary>A sewer or storm drain being drawn (issue #413): how it falls and whether it flows, when <see cref="HasFall"/>.</summary>
            public bool HasFall;
            public GravityFall Fall;

            /// <summary>An area being dragged, metres across and deep; 0 for none.</summary>
            public double Width, Depth;
        }

        /// <summary>Called by a tool each frame it draws a line. <paramref name="frame"/> is the frame count: a readout nobody renews goes away.</summary>
        public static void Show(in Aim aim, double length, int frame)
        {
            s_Readout = new Readout { Length = length, HasAngle = aim.HasAngle, Degrees = aim.Degrees, Snapped = aim.Snapped };
            s_ReadoutFrame = frame;
        }

        /// <summary>As <see cref="Show(in Aim, double, int)"/>, with the ground's slope along the line (rise over run).</summary>
        public static void Show(in Aim aim, double length, double grade, int frame)
        {
            Show(aim, length, frame);
            s_Readout.HasGrade = true;
            s_Readout.Grade = grade;
        }

        /// <summary>Adds a gravity line's fall to this frame's readout (call after <see cref="Show(in Aim, double, int)"/>); the slope line gives way to it.</summary>
        public static void ShowFall(in GravityFall fall, int frame)
        {
            if (s_ReadoutFrame != frame) s_Readout = default;
            s_Readout.HasFall = true;
            s_Readout.Fall = fall;
            s_ReadoutFrame = frame;
        }

        /// <summary>The size of an area being dragged, metres across and deep, alone in the readout.</summary>
        public static void ShowArea(double width, double depth, int frame)
        {
            s_Readout = new Readout { Width = width, Depth = depth };
            s_ReadoutFrame = frame;
        }

        public static void Clear() => s_ReadoutFrame = int.MinValue;

        /// <summary>The readout of this frame or the one before, when the settings show it.</summary>
        public static bool TryGet(int frame, out Readout readout)
        {
            readout = s_Readout;
            return ShowReadout && frame - s_ReadoutFrame <= 1 && s_ReadoutFrame != int.MinValue;
        }

        /// <summary>
        /// The lines of the label: an area's size; else the length, then the angle (a bearing is a compass
        /// direction, so it says so), then the slope when there is one worth saying, or a gravity line's fall.
        /// </summary>
        public static List<string> Lines(in Readout readout)
        {
            var lines = new List<string>();
            if (readout.Width > 0.0 && readout.Depth > 0.0)
            {
                // TRANSLATORS: A text in the draw aids. {0} is a length; {1} is a length
                lines.Add(Translations.T("{0} × {1}", DisplayUnits.Length(readout.Width), DisplayUnits.Length(readout.Depth)));
                lines.Add(DisplayUnits.Area(readout.Width * readout.Depth));
                return lines;
            }

            if (readout.Length > 0.0)
            {
                lines.Add(DisplayUnits.Length(readout.Length));
                lines.Add(readout.HasAngle
                    ? DisplayUnits.Angle(readout.Degrees)
                    // TRANSLATORS: A text in the draw aids. {0} is the angle
                    : Translations.T("{0} from north", DisplayUnits.Angle(readout.Degrees)));
            }

            if (readout.HasFall) lines.AddRange(readout.Fall.Lines());
            else if (readout.HasGrade && Math.Abs(readout.Grade) >= LeastGradeShown) lines.Add(GradeText(readout.Grade));
            return lines;
        }

        /// <summary>A slope as the label says it: "Up 4.5%" or "Down 2%".</summary>
        public static string GradeText(double grade)
        {
            string percent = DisplayUnits.Permille((int)Math.Round(Math.Abs(grade) * 1000.0));
            // TRANSLATORS: "Up {0}": A text in the draw aids. {0} is the percent | "Down {0}": A text in the draw aids. {0} is the percent
            return grade >= 0.0 ? Translations.T("Up {0}", percent) : Translations.T("Down {0}", percent);
        }
    }
}
