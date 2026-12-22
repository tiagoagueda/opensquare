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

    /// <summary>
    /// Where the posts of one signalled approach stand (issue #1132). Across offsets are metres along the kerb
    /// direction (the side traffic keeps to), measured from any origin the caller likes, the same one for every
    /// input. The kerb post stands <see cref="PostFromLane"/> past the outermost lane; a second post stands on the median
    /// when the opposing carriageway leaves room for one; a wide approach (three lanes or more) gets a mast arm
    /// from the kerb post over its lanes.
    /// </summary>
    public readonly struct SignalPostPlan
    {
        public readonly float KerbAcross;
        public readonly bool HasMedian;
        public readonly float MedianAcross;
        public readonly bool HasArm;
        public readonly float ArmFrom, ArmTo;

        public SignalPostPlan(float kerbAcross, bool hasMedian, float medianAcross, bool hasArm, float armFrom, float armTo)
        {
            KerbAcross = kerbAcross;
            HasMedian = hasMedian;
            MedianAcross = medianAcross;
            HasArm = hasArm;
            ArmFrom = armFrom;
            ArmTo = armTo;
        }
    }

    public static class SignalPosts
    {
        /// <summary>How far beyond the outermost lane's centre the kerb post stands, metres.</summary>
        public const float PostFromLane = 2.6f;

        /// <summary>The width of a lane, metres: the median must leave this much between lane centres, plus the post's room.</summary>
        public const float LaneWidth = 3.5f;

        /// <summary>Free ground a median post needs between the two carriageways' lane edges, metres.</summary>
        public const float MedianRoom = 1.2f;

        /// <summary>An approach with at least this many lanes is hung from a mast arm.</summary>
        public const int ArmLanes = 3;

        /// <param name="lanes">Across offsets of the approach's lanes at the stop line.</param>
        /// <param name="opposing">Across offsets of the lanes leaving the junction on the same road, other way (may be empty).</param>
        public static SignalPostPlan Plan(IReadOnlyList<float> lanes, IReadOnlyList<float> opposing)
        {
            float lo = float.MaxValue, hi = float.MinValue;
            for (int i = 0; i < lanes.Count; i++)
            {
                if (lanes[i] < lo) lo = lanes[i];
                if (lanes[i] > hi) hi = lanes[i];
            }

            float kerb = hi + PostFromLane;
            float near = float.MinValue;
            for (int i = 0; i < opposing.Count; i++)
            {
                // Only a carriageway beside this one, on its far (left) side.
                if (opposing[i] < lo - 0.5f * LaneWidth && opposing[i] > near) near = opposing[i];
            }

            bool median = near > float.MinValue && lo - near >= LaneWidth + MedianRoom;
            float medianAt = median ? (lo + near) * 0.5f : 0f;
            bool arm = lanes.Count >= ArmLanes;
            return new SignalPostPlan(kerb, median, medianAt, arm, kerb, lo);
        }
    }
}
