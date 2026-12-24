using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Air
{
    /// <summary>
    /// What the heliport tools draw on the map round the cursor (issue #1444), as line segments
    /// (map metres): a pad's touchdown circle, take-off area and safety area, the edges of the
    /// surface along each approach path (as <see cref="HeliportDesign.Obstructions"/> checks it), a
    /// vertiport's vertical box, the stands' circles, and the ground the chargers and the fire cover take. Pure.
    /// </summary>
    public static class HeliportOutline
    {
        /// <summary>How much of an approach path is drawn, metres: enough to see where it goes, not its whole kilometre.</summary>
        public const float PathM = 300f;

        const int Round = 20;

        /// <summary>The outlines of a plan's heliport parts.</summary>
        public static List<((float x, float z) a, (float x, float z) b)> Of(AirportPlan plan, HeliportRules rules = null)
        {
            var lines = new List<((float x, float z) a, (float x, float z) b)>();
            if (plan == null) return lines;
            HeliportRules r = rules ?? AerodromeRules.Current.Heliport;
            foreach (AirportPart p in plan.Parts)
            {
                switch (p.Kind)
                {
                    case AirportPartKind.HeliPad:
                    {
                        HeliPadSize size = HeliportDesign.Size(p, r);
                        Circle(lines, p.At, size.Tlof * 0.5);
                        Box(lines, p.At, p.HeadingDeg, size.Fato * 0.5, size.Fato * 0.5);
                        Box(lines, p.At, p.HeadingDeg, size.Site * 0.5, size.Site * 0.5);
                        break;
                    }

                    case AirportPartKind.HeliApproach:
                    {
                        AirportPart pad = plan.Find(p.Value);
                        if (pad == null) break;
                        HeliPadSize size = HeliportDesign.Size(pad, r);
                        double from = size.Site * 0.5, length = Math.Min(PathM, r.SurfaceLengthM), wide = from + length * r.DivergencePct / 100.0;
                        (float, float) l0 = At(pad.At, p.HeadingDeg, from, -from), l1 = At(pad.At, p.HeadingDeg, from + length, -wide);
                        (float, float) r0 = At(pad.At, p.HeadingDeg, from, from), r1 = At(pad.At, p.HeadingDeg, from + length, wide);
                        lines.Add((l0, l1));
                        lines.Add((r0, r1));
                        lines.Add((l1, r1));
                        if (HeliportDesign.IsVertiport(pad)) Box(lines, pad.At, p.HeadingDeg, r.VerticalBoxLengthD * size.D * 0.5, r.VerticalBoxWidthD * size.D * 0.5);
                        break;
                    }

                    case AirportPartKind.HeliStand:
                        Circle(lines, p.At, HeliportDesign.DOf(p, r) * r.StandFactor * 0.5);
                        break;
                    case AirportPartKind.HeliFireCover:
                    case AirportPartKind.HeliCharger:
                    {
                        (float w, float d) = HeliportCatalog.Size(p);
                        Box(lines, p.At, p.HeadingDeg, d * 0.5, w * 0.5);
                        break;
                    }
                }
            }

            return lines;
        }

        static (float x, float z) At((float x, float z) c, float headingDeg, double along, double across)
        {
            double yaw = headingDeg * Math.PI / 180.0, fx = Math.Sin(yaw), fz = Math.Cos(yaw);
            return ((float)(c.x + fx * along + fz * across), (float)(c.z + fz * along - fx * across));
        }

        static void Box(List<((float x, float z) a, (float x, float z) b)> lines, (float x, float z) c, float headingDeg, double halfAlong, double halfAcross)
        {
            (float, float) p0 = At(c, headingDeg, -halfAlong, -halfAcross), p1 = At(c, headingDeg, halfAlong, -halfAcross);
            (float, float) p2 = At(c, headingDeg, halfAlong, halfAcross), p3 = At(c, headingDeg, -halfAlong, halfAcross);
            lines.Add((p0, p1));
            lines.Add((p1, p2));
            lines.Add((p2, p3));
            lines.Add((p3, p0));
        }

        static void Circle(List<((float x, float z) a, (float x, float z) b)> lines, (float x, float z) c, double radius)
        {
            for (int i = 0; i < Round; i++) lines.Add((At(c, 360f * i / Round, radius, 0), At(c, 360f * (i + 1) / Round, radius, 0)));
        }
    }
}
