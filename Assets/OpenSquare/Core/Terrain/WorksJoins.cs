using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Terrain
{
    /// <summary>
    /// Where one of the waterworks joins another (issue #1808). No ground moves
    /// under a standing wall, levee or canal, but the end of a new one may meet
    /// it, or go over its end: there, and only there, the two share their
    /// ground. Pure.
    /// </summary>
    public static class WorksJoins
    {
        /// <summary>How near an end must come to the other's edge to join it, metres.</summary>
        public const float JoinM = 4f;

        const float StepM = 2f;

        /// <summary>
        /// The stretches of a standing work's line that other works may not
        /// touch: all of it, but for <paramref name="reachM"/> (how far the other
        /// works' earth reaches) round a joint.
        /// </summary>
        public static List<(float[] xs, float[] zs)> Apart(float[] xs, float[] zs, float halfWidth, float[] otherXs, float[] otherZs, float reachM)
        {
            var apart = new List<(float[] xs, float[] zs)>();
            if (xs == null || zs == null || Math.Min(xs.Length, zs.Length) < 2) return apart;
            var joints = new List<(float x, float z)>();
            if (otherXs != null && otherZs != null && otherXs.Length > 1)
            {
                Ends(otherXs, otherZs, xs, zs, halfWidth + JoinM, joints);
                Ends(xs, zs, otherXs, otherZs, JoinM, joints);
            }

            if (joints.Count == 0)
            {
                apart.Add((xs, zs));
                return apart;
            }

            var runX = new List<float>();
            var runZ = new List<float>();
            void Close()
            {
                if (runX.Count > 1) apart.Add((runX.ToArray(), runZ.ToArray()));
                runX.Clear();
                runZ.Clear();
            }

            float clear = reachM + halfWidth;
            for (int k = 1; k < Math.Min(xs.Length, zs.Length); k++)
            {
                float dx = xs[k] - xs[k - 1], dz = zs[k] - zs[k - 1];
                int n = Math.Max(1, (int)Math.Ceiling(Math.Sqrt(dx * dx + dz * dz) / StepM));
                for (int p = k == 1 ? 0 : 1; p <= n; p++)
                {
                    float x = xs[k - 1] + dx * p / n, z = zs[k - 1] + dz * p / n;
                    bool joined = false;
                    foreach ((float jx, float jz) in joints) joined |= (x - jx) * (x - jx) + (z - jz) * (z - jz) <= clear * clear;
                    if (joined)
                    {
                        Close();
                        continue;
                    }

                    // A straight run keeps its ends only.
                    int at = runX.Count;
                    if (at > 1 && p > 1)
                    {
                        runX[at - 1] = x;
                        runZ[at - 1] = z;
                    }
                    else
                    {
                        runX.Add(x);
                        runZ.Add(z);
                    }
                }
            }

            Close();
            return apart;
        }

        static void Ends(float[] xs, float[] zs, float[] lineXs, float[] lineZs, float within, List<(float x, float z)> joints)
        {
            int last = Math.Min(xs.Length, zs.Length) - 1;
            foreach (int k in new[] { 0, last })
            {
                WorksLine.Nearest(lineXs, lineZs, xs[k], zs[k], out float distance, out _, out _);
                if (distance <= within) joints.Add((xs[k], zs[k]));
            }
        }
    }
}
