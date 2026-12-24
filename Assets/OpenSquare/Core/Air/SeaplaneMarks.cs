using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Air
{
    /// <summary>
    /// Where the buoys of a seaplane base float (issue #1437), for drawing it: along both edges of
    /// a waterlane and of a taxi channel, and round a turning basin. Pure.
    /// </summary>
    public static class SeaplaneMarks
    {
        /// <summary>Metres between a waterlane's buoys, and between a channel's, at most.</summary>
        public const float LaneStepM = 100f, ChannelStepM = 75f;

        /// <summary>Buoys round a turning basin.</summary>
        public const int BasinBuoys = 12;

        /// <summary>Adds a part's buoys to <paramref name="into"/>; none for a part without any.</summary>
        public static void Buoys(AirportPart p, List<(float x, float z)> into, SeaplaneRules rules = null)
        {
            rules ??= SeaplaneRules.Current;
            switch (p.Kind)
            {
                case AirportPartKind.Waterlane: Edges(p, p.WidthM > 0f ? p.WidthM : rules.WidthPreferredM, LaneStepM, into); break;
                case AirportPartKind.TaxiChannel: Edges(p, p.WidthM > 0f ? p.WidthM : rules.TaxiChannelPreferredM, ChannelStepM, into); break;
                case AirportPartKind.TurningBasin:
                    for (int i = 0; i < BasinBuoys && p.Points.Count > 0; i++)
                    {
                        double a = i * 2 * Math.PI / BasinBuoys, r = Math.Max(1, p.Value) * 0.5;
                        into.Add((p.Points[0].x + (float)(Math.Sin(a) * r), p.Points[0].z + (float)(Math.Cos(a) * r)));
                    }

                    break;
            }
        }

        static void Edges(AirportPart p, float widthM, float stepM, List<(float x, float z)> into)
        {
            for (int i = 1; i < p.Points.Count; i++)
            {
                (float ax, float az) = p.Points[i - 1];
                (float bx, float bz) = p.Points[i];
                double dx = bx - ax, dz = bz - az, length = Math.Sqrt(dx * dx + dz * dz);
                if (length < 1) continue;
                double rx = dz / length * widthM * 0.5, rz = -dx / length * widthM * 0.5;
                int steps = Math.Max(1, (int)Math.Ceiling(length / stepM));
                // A bend's buoys are the leg before's.
                for (int k = i == 1 ? 0 : 1; k <= steps; k++)
                {
                    double t = (double)k / steps, x = ax + dx * t, z = az + dz * t;
                    into.Add(((float)(x + rx), (float)(z + rz)));
                    into.Add(((float)(x - rx), (float)(z - rz)));
                }
            }
        }
    }
}
