using System.Collections.Generic;

namespace OpenSquare.Core.Roads
{
    /// <summary>A lane arriving at a junction: where it ends on the ground (x, z) and its unit heading there.</summary>
    public readonly struct ApproachLane
    {
        public readonly float X, Z, HeadingX, HeadingZ;

        public ApproachLane(float x, float z, float headingX, float headingZ)
        {
            X = x;
            Z = z;
            HeadingX = headingX;
            HeadingZ = headingZ;
        }
    }

    /// <summary>
    /// Which lanes arriving at a signalled junction share one approach (issue #1132), so each approach gets
    /// one signal post, not one per lane. Lanes have a key each, so their road cannot say; what they share is
    /// the way they run (within <see cref="HeadingDegrees"/>) and their stop lines: side by side across the road
    /// (within <see cref="AcrossMetres"/>) and level along it (within <see cref="AlongMetres"/>).
    /// </summary>
    public static class SignalApproaches
    {
        public const float HeadingDegrees = 12f, AcrossMetres = 30f, AlongMetres = 8f;

        /// <summary>For each lane, the index of the first lane of its approach (a lane alone is its own).</summary>
        public static int[] Group(IReadOnlyList<ApproachLane> lanes)
        {
            int n = lanes.Count;
            var group = new int[n];
            for (int i = 0; i < n; i++) group[i] = i;
            float cosine = (float)System.Math.Cos(HeadingDegrees * System.Math.PI / 180.0);
            for (int i = 0; i < n; i++)
            {
                for (int j = 0; j < i; j++)
                {
                    if (!Together(lanes[j], lanes[i], cosine)) continue;
                    int a = Root(group, i), b = Root(group, j);
                    if (a == b) continue;
                    if (a < b) group[b] = a;
                    else group[a] = b;
                }
            }

            for (int i = 0; i < n; i++) group[i] = Root(group, i);
            return group;
        }

        static int Root(int[] group, int i)
        {
            while (group[i] != i) i = group[i];
            return i;
        }

        static bool Together(in ApproachLane a, in ApproachLane b, float cosine)
        {
            if (a.HeadingX * b.HeadingX + a.HeadingZ * b.HeadingZ < cosine) return false;
            float dx = b.X - a.X, dz = b.Z - a.Z;
            float along = dx * a.HeadingX + dz * a.HeadingZ;
            float across = dx * -a.HeadingZ + dz * a.HeadingX;
            return System.Math.Abs(along) <= AlongMetres && System.Math.Abs(across) <= AcrossMetres;
        }
    }
}
