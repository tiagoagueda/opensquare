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
    /// #890): each where it stood, at the line's usual spacing
    /// (<see cref="OverheadSpans.SupportSpacing"/>), fallen across the line one
    /// way or the other at a slant, lying along the ground. Its model is laid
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
            float tall = OverheadSpans.SupportHeight(rating);
            bool pylons = OverheadSpans.OnPylons(rating);
            // A pole lies on its side; a pylon on its base's half-width, its arms flat (an estimate of the lattice's depth).
            float lift = pylons ? OverheadSpans.SupportWidth(rating) * 0.3f : OverheadSpans.SupportWidth(rating) * 0.5f;
            for (int k = 0; k <= count; k++)
            {
                if ((k == 0 && !atA) || (k == count && !atB)) continue;
                float t = k / (float)count;
                float x = a.X + dx * t, z = a.Z + dz * t;
                // Across the line, one way or the other, at a slant (up to 40° off square).
                int h = Math.Abs(seed * 7 + k * 13);
                float lean = (h % 5 - 2) * 0.35f;
                float fall = yaw + (float)Math.PI * 0.5f * ((seed + k) % 2 == 0 ? 1f : -1f) + lean;
                float fx = (float)Math.Sin(fall), fz = (float)Math.Cos(fall);
                float foot = ground(new Vector2(x, z));
                float top = ground(new Vector2(x + fx * tall, z + fz * tall));
                float rise = (float)Math.Atan2(top - foot, tall);
                into.Add(new FallenSupport
                {
                    X = x,
                    Y = foot + lift,
                    Z = z,
                    Yaw = fall,
                    Pitch = (float)Math.PI * 0.5f - rise,
                    // A pole comes to rest turned any way about its length; a pylon lies on its side, its arms flat.
                    Roll = pylons ? 0f : (h % 7 - 3) * 0.4f,
                });
            }
        }
    }
}
