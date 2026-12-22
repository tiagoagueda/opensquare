using System;
using System.Collections.Generic;
using System.Numerics;

namespace OpenSquare.Core.Rail
{
    /// <summary>One cross-section of a vacuum tube's switch (<see cref="TubeSwitch.Of"/>).</summary>
    public struct TubeSwitchRing
    {
        /// <summary>Midway between the two roads' centre lines, at the track's line (x and z on the ground, y its height).</summary>
        public Vector3 Middle;

        /// <summary>Level and of unit length, from the straight road towards the diverging one.</summary>
        public Vector3 Across;

        /// <summary>Half the distance between the two roads here, metres.</summary>
        public float HalfSpread;

        /// <summary>Metres from the toe.</summary>
        public float Along;
    }

    /// <summary>
    /// Where one vacuum tube branches into two (#1179): a widened tube round
    /// both, from the switch's toe to where the two roads, spreading on the
    /// line's wide curves, are a tube's width apart and the tubes part. Laid
    /// out along the two roads' centre lines as <see cref="SwitchParts"/> takes
    /// them (from the toe on). Unity-free; the switch presenter draws it with
    /// <see cref="TubeProfile.Capsule"/> across.
    /// </summary>
    public static class TubeSwitch
    {
        /// <summary>A cross-section about every this many metres.</summary>
        public const float Step = 3f;

        /// <summary>The widened tube's cross-sections from the toe; empty when the roads are too short or never part.</summary>
        public static List<TubeSwitchRing> Of(IReadOnlyList<Vector3> straight, IReadOnlyList<Vector3> diverging)
        {
            var rings = new List<TubeSwitchRing>();
            if (straight == null || diverging == null || straight.Count < 2 || diverging.Count < 2)
            {
                return rings;
            }

            float reach = Math.Min(SwitchParts.Length(straight), SwitchParts.Length(diverging));
            if (reach < Step)
            {
                return rings;
            }

            // Which way the diverging road leaves, for the cross-sections near the toe where the roads still lie together.
            Vector3 farS = SwitchParts.At(straight, reach, 0f, out float farYaw), farD = SwitchParts.At(diverging, reach, 0f, out _);
            var right = new Vector3((float)Math.Cos(farYaw), 0f, -(float)Math.Sin(farYaw));
            Vector3 fallback = Vector3.Dot(farD - farS, right) >= 0f ? right : -right;
            for (float at = 0f; ; at = Math.Min(at + Step, reach))
            {
                Vector3 a = SwitchParts.At(straight, at, 0f, out float yaw), b = SwitchParts.At(diverging, at, 0f, out _);
                var flat = new Vector3(b.X - a.X, 0f, b.Z - a.Z);
                float spread = flat.Length();
                Vector3 across;
                if (spread > 0.05f)
                {
                    across = flat / spread;
                }
                else
                {
                    var r = new Vector3((float)Math.Cos(yaw), 0f, -(float)Math.Sin(yaw));
                    across = Vector3.Dot(r, fallback) >= 0f ? r : -r;
                }

                rings.Add(new TubeSwitchRing { Middle = (a + b) * 0.5f, Across = across, HalfSpread = spread * 0.5f, Along = at });
                if (spread >= 2f * TubeProfile.Radius || at >= reach)
                {
                    break;
                }
            }

            if (rings.Count < 2 || rings[rings.Count - 1].HalfSpread < TubeProfile.Radius * 0.5f)
            {
                // The roads never part within the switch (paths cut short): nothing to widen.
                rings.Clear();
            }

            return rings;
        }
    }
}
