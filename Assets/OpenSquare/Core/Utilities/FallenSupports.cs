using System;
using System.Collections.Generic;
using System.Numerics;

namespace OpenSquare.Core.Utilities
{
    /// <summary>A support of a downed line lying on the ground (issue #890): where its foot is, and how it lies.</summary>
    public struct FallenSupport
    {
        /// <summary>The support's foot, its model's origin, map metres (y a little above the ground, so it lies on it).</summary>
        public float X, Y, Z;

        /// <summary>The way it fell, clockwise from north, radians.</summary>
        public float Yaw;

        /// <summary>Tipped from standing about its turned X axis, radians: a quarter turn on level ground, less where the ground rises the way it fell.</summary>
        public float Pitch;

        /// <summary>Turned about its own length, radians: how it came to rest.</summary>
        public float Roll;
    }

    /// <summary>
    /// Where the supports of a line a storm brought down lie (issues #580 and
    /// #890). A line on poles (below 60 kV) has every pole down, each where it
    /// stood, at the line's usual spacing (<see cref="OverheadSpans.SupportSpacing"/>);
    /// a line on pylons has one or two down where the damage is
    /// (<see cref="DownedPylons"/>) and the rest standing. Each lies fallen
    /// across the line one way or the other at a slant, along the ground. Its model is laid
    /// down by turning it as yaw, then pitch about the turned X axis, then
    /// roll about its own length (Unity's <c>Quaternion.Euler(0, yaw, 0) *
    /// Quaternion.Euler(pitch, 0, 0) * Quaternion.Euler(0, roll, 0)</c>), so its
    /// up (+Y) points the way it fell. Unity-free, tested in .NET
    /// (<c>FallenSupportsTests</c>); <c>UtilityView</c> draws them.
    /// </summary>
    public static class FallenSupports
    {
        /// <summary>
        /// Adds the fallen supports of a downed line from <paramref name="a"/> to
        /// <paramref name="b"/> of this voltage (units of 100 V). The end ones are
        /// left out where another line stands its support there
        /// (<paramref name="atA"/>, <paramref name="atB"/> false); <paramref name="seed"/>
        /// varies how each one lies.
        /// </summary>
        public static void Lay(Vector3 a, Vector3 b, ushort rating, int seed, bool atA, bool atB, Func<Vector2, float> ground, List<FallenSupport> into)
        {
            float dx = b.X - a.X, dz = b.Z - a.Z;
            float length = (float)Math.Sqrt(dx * dx + dz * dz);
            if (length < 1f || ground == null || into == null) return;
            float yaw = (float)Math.Atan2(dx, dz);
            int count = Math.Max(1, (int)Math.Round(length / Math.Max(1f, OverheadSpans.SupportSpacing(rating))));
            for (int k = 0; k <= count; k++)
            {
                if ((k == 0 && !atA) || (k == count && !atB)) continue;
                float t = k / (float)count;
                into.Add(Fall(new Vector3(a.X + dx * t, 0f, a.Z + dz * t), yaw, rating, seed, k, ground));
            }
        }

        /// <summary>
        /// The support <paramref name="k"/> of a line heading <paramref name="lineYaw"/>
        /// (radians), standing at <paramref name="foot"/>, fallen: across the line
        /// one way or the other at a slant (up to 40° off square, by
        /// <paramref name="seed"/> and <paramref name="k"/>), along the ground.
        /// </summary>
        public static FallenSupport Fall(Vector3 foot, float lineYaw, ushort rating, int seed, int k, Func<Vector2, float> ground)
        {
            float tall = OverheadSpans.SupportHeight(rating);
            bool pylons = OverheadSpans.OnPylons(rating);
            // A pole lies on its side; a pylon on its base's half-width, its arms flat (an estimate of the lattice's depth).
            float lift = pylons ? OverheadSpans.SupportWidth(rating) * 0.3f : OverheadSpans.SupportWidth(rating) * 0.5f;
            int h = Math.Abs(seed * 7 + k * 13);
            float lean = (h % 5 - 2) * 0.35f;
            float fall = lineYaw + (float)Math.PI * 0.5f * (((seed + k) % 2 + 2) % 2 == 0 ? 1f : -1f) + lean;
            float fx = (float)Math.Sin(fall), fz = (float)Math.Cos(fall);
            float at = ground(new Vector2(foot.X, foot.Z));
            float top = ground(new Vector2(foot.X + fx * tall, foot.Z + fz * tall));
            float rise = (float)Math.Atan2(top - at, tall);
            return new FallenSupport
            {
                X = foot.X,
                Y = at + lift,
                Z = foot.Z,
                Yaw = fall,
                Pitch = (float)Math.PI * 0.5f - rise,
                // A pole comes to rest turned any way about its length; a pylon lies on its side, its arms flat.
                Roll = pylons ? 0f : (h % 7 - 3) * 0.4f,
            };
        }
    }

    /// <summary>
    /// A downed line on pylons (60 kV and up, issue #890): one or two pylons
    /// fall where the damage is, chosen from the line and the hour it came
    /// down so every machine and every redraw picks the same; the others
    /// stand. The wires from a standing pylon to a fallen one come down and
    /// sag to the ground (<see cref="WireDown"/>); between two fallen ones
    /// they lie on it. Unity-free, tested in .NET (<c>FallenSupportsTests</c>).
    /// </summary>
    public static class DownedPylons
    {
        /// <summary>
        /// The catenary constant of a wire hanging from its last standing
        /// pylon down to the ground, metres: slack, so it lies along the ground
        /// for the last part of the span.
        /// </summary>
        public const float DownTautness = 40f;

        /// <summary>
        /// Which of a line's <paramref name="supports"/> pylons (in order from its
        /// first end) fell: one, or two side by side, at a place chosen from the
        /// line's persistent id and the hour it came down. End pylons another
        /// line owns (<paramref name="atA"/>, <paramref name="atB"/> false) never
        /// fall; with three or more, only those between the ends do. Sorted.
        /// </summary>
        public static List<int> Choose(ulong line, long downHour, int supports, bool atA, bool atB)
        {
            var fallen = new List<int>(2);
            int first = supports >= 3 ? 1 : atA ? 0 : 1;
            int last = supports >= 3 ? supports - 2 : atB ? supports - 1 : supports - 2;
            if (supports <= 0 || last < first) return fallen;
            ulong h = Mix(line ^ Mix((ulong)downHour + 0x9E3779B97F4A7C15UL));
            int candidates = last - first + 1;
            int at = first + (int)(h % (ulong)candidates);
            fallen.Add(at);
            // Half the time a second one goes with it, next to the first.
            if (((h >> 32) & 1) == 1 && candidates >= 2)
            {
                fallen.Add(at < last ? at + 1 : at - 1);
                fallen.Sort();
            }

            return fallen;
        }

        /// <summary>
        /// A wire from <paramref name="attach"/> (a conductor of a standing
        /// pylon) down to <paramref name="end"/> on the ground (where the fallen
        /// pylon took it): the straight line between them lowered by a slack
        /// sag, never below the ground. <paramref name="pieces"/> + 1 points.
        /// </summary>
        public static List<Vector3> WireDown(Vector3 attach, Vector3 end, Func<Vector2, float> ground, int pieces = 16)
        {
            var points = new List<Vector3>(pieces + 1);
            for (int k = 0; k <= pieces; k++)
            {
                Vector3 p = OverheadSpans.WireAt(attach, end, k / (float)pieces, DownTautness);
                float g = ground(new Vector2(p.X, p.Z)) + 0.05f;
                if (k == pieces || p.Y < g) p.Y = g;
                points.Add(p);
            }

            return points;
        }

        static ulong Mix(ulong x)
        {
            x ^= x >> 33;
            x *= 0xFF51AFD7ED558CCDUL;
            x ^= x >> 33;
            x *= 0xC4CEB9FE1A85EC53UL;
            x ^= x >> 33;
            return x;
        }
    }
}
