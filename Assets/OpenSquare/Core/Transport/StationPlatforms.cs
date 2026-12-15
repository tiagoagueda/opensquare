using System;

namespace OpenSquare.Core.Transport
{
    /// <summary>
    /// Where a surface rail station's platforms lie (issue #1121): 20 m sections
    /// along the building's front, each laid beside the track that runs past it,
    /// at the track's own height and following its line and grade, so the
    /// platform is one even slab along its track whatever the ground does. A
    /// section with no track beside it (track not built, refused, or crossing
    /// under it) is not laid, and neither is its canopy. Free of Unity.
    /// </summary>
    public static class StationPlatforms
    {
        /// <summary>The length of one platform section (the rail-platform and platform-canopy models), metres.</summary>
        public const double SectionMetres = 20.0;

        /// <summary>How far the track may be from where the platform expects it, across or along, metres, and still serve it.</summary>
        public const double TrackTolerance = 3.0;

        /// <summary>How many sections a platform <paramref name="platformMetres"/> long is laid in: at least one.</summary>
        public static int Sections(double platformMetres) => Math.Max(1, (int)Math.Ceiling(platformMetres / SectionMetres - 1e-9));

        /// <summary>How far along the building's front section <paramref name="i"/> of <paramref name="sections"/> is centred, metres from its middle.</summary>
        public static double SectionAlong(int i, int sections) => (i + 0.5) * SectionMetres - sections * SectionMetres * 0.5;

        /// <summary>Whether section <paramref name="i"/> of <paramref name="sections"/> has a canopy over it: the middle third.</summary>
        public static bool HasCanopy(int i, int sections) => i >= sections / 3 && i < sections - sections / 3;

        /// <summary>
        /// How far a platform's middle stands from the middle of the railway it serves, metres, for a
        /// railway whose platform edge is <paramref name="platformEdge"/> from its middle
        /// (<c>RailSections.PlatformEdge</c>).
        /// </summary>
        public static double Offset(double platformEdge) => platformEdge + TransportFacilityType.PlatformWidth * 0.5;

        /// <summary>
        /// Whether a railway serves a platform section: its nearest point to where the section's middle
        /// would be lies <paramref name="across"/> from it across the track and <paramref name="along"/>
        /// along it (beyond the track's end), and the platform belongs <see cref="Offset"/> from the track.
        /// False for a track that runs under the platform or ends short of the section.
        /// </summary>
        public static bool Serves(double across, double along, double platformEdge) =>
            Math.Abs(along) <= TrackTolerance && Math.Abs(across - Offset(platformEdge)) <= TrackTolerance;

        /// <summary>Where and how one platform section is laid.</summary>
        public readonly struct Placement
        {
            public readonly double X, Y, Z;

            /// <summary>Turned about the vertical this far, degrees (Unity's yaw: the model's +X along the track).</summary>
            public readonly double YawDegrees;

            /// <summary>Tilted about the model's own Z axis this far, degrees, positive raising its +X end: the track's grade.</summary>
            public readonly double RollDegrees;

            public Placement(double x, double y, double z, double yawDegrees, double rollDegrees)
            {
                X = x;
                Y = y;
                Z = z;
                YawDegrees = yawDegrees;
                RollDegrees = rollDegrees;
            }
        }

        /// <summary>
        /// The section laid beside a track at (<paramref name="trackX"/>, <paramref name="trackY"/>, <paramref name="trackZ"/>)
        /// running along (<paramref name="dx"/>, <paramref name="dy"/>, <paramref name="dz"/>), on the side of the track
        /// towards (<paramref name="towardsX"/>, <paramref name="towardsZ"/>), <see cref="Offset"/> from its middle, at the
        /// track's height. Its yaw is the track's direction nearer <paramref name="facingYawDegrees"/> (the building's), so
        /// every section of a platform is turned the same way. False for a track with no direction across the ground.
        /// </summary>
        public static bool Beside(double trackX, double trackY, double trackZ, double dx, double dy, double dz,
            double towardsX, double towardsZ, double platformEdge, double facingYawDegrees, out Placement placement)
        {
            placement = default;
            double flat = Math.Sqrt(dx * dx + dz * dz);
            if (!(flat > 1e-6)) return false;
            double tx = dx / flat, tz = dz / flat, slope = dy / flat;
            // The model's +X turned by yaw is (cos yaw, -sin yaw): along the track, the way nearer the building's.
            double facing = facingYawDegrees * Math.PI / 180.0;
            if (tx * Math.Cos(facing) - tz * Math.Sin(facing) < 0)
            {
                tx = -tx;
                tz = -tz;
                slope = -slope;
            }

            // Across the track, towards the building's side.
            double nx = -tz, nz = tx;
            if ((towardsX - trackX) * nx + (towardsZ - trackZ) * nz < 0)
            {
                nx = -nx;
                nz = -nz;
            }

            double offset = Offset(platformEdge);
            double yaw = Math.Atan2(-tz, tx) * 180.0 / Math.PI;
            placement = new Placement(trackX + nx * offset, trackY, trackZ + nz * offset, yaw, Math.Atan(slope) * 180.0 / Math.PI);
            return true;
        }
    }
}
