using System;

namespace OpenSquare.Core.Services
{
    /// <summary>
    /// The maths of a service building's site (issue #278), Unity-free: its
    /// footprint's corners and entrance, and how steep the ground under it is.
    /// The one site check (<c>Commands.ServiceSiteCheck</c>, #1868) and the
    /// placement tool (<c>ServicePlacement</c>) work with them.
    /// </summary>
    public static class ServiceSiting
    {
        /// <summary>
        /// The steepest site a service building takes, rise over run: as
        /// steep as shops build on (<c>SlopedSite.MaxSlopeByUse</c>), since a
        /// school or a clinic wants level floors and a step-free entrance.
        /// </summary>
        public const float MaxSlope = 0.20f;

        /// <summary>
        /// The corners of a footprint <paramref name="width"/> across and
        /// <paramref name="depth"/> deep, centred on (x, z), its front turned
        /// to <paramref name="yawDegrees"/> clockwise from north (+Z): back
        /// left, back right, front right, front left.
        /// </summary>
        public static (float x, float z)[] Corners(float x, float z, float yawDegrees, float width, float depth)
        {
            Axes(yawDegrees, out float fx, out float fz, out float rx, out float rz);
            float hw = width * 0.5f, hd = depth * 0.5f;
            (float, float) P(float across, float along) => (x + rx * across + fx * along, z + rz * across + fz * along);
            return new[] { P(-hw, -hd), P(hw, -hd), P(hw, hd), P(-hw, hd) };
        }

        /// <summary>The middle of the front, where the entrance is.</summary>
        public static (float x, float z) Entrance(float x, float z, float yawDegrees, float depth)
        {
            Axes(yawDegrees, out float fx, out float fz, out _, out _);
            return (x + fx * depth * 0.5f, z + fz * depth * 0.5f);
        }

        /// <summary>The front (forward) and right-hand directions of a heading in degrees clockwise from north.</summary>
        public static void Axes(float yawDegrees, out float fx, out float fz, out float rx, out float rz)
        {
            double a = yawDegrees * Math.PI / 180.0;
            fx = (float)Math.Sin(a);
            fz = (float)Math.Cos(a);
            rx = fz;
            rz = -fx;
        }

        /// <summary>
        /// The steepest fall across a footprint, rise over run, from the
        /// ground at its corners (in <see cref="Corners"/> order): the
        /// gradients across and along it combined.
        /// </summary>
        public static float Slope(float backLeft, float backRight, float frontRight, float frontLeft, float width, float depth)
        {
            float across = width > 0.01f ? (backRight + frontRight - backLeft - frontLeft) * 0.5f / width : 0f;
            float along = depth > 0.01f ? (frontLeft + frontRight - backLeft - backRight) * 0.5f / depth : 0f;
            return (float)Math.Sqrt(across * across + along * along);
        }
    }
}
