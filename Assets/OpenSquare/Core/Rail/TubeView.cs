using System;

namespace OpenSquare.Core.Rail
{
    /// <summary>
    /// What is seen of a vacuum tube's pods (issue #1179), and where a tube
    /// station's airlocks stand. A closed steel tube hides its pods, and so does
    /// any tube in a tunnel (a bored tunnel cannot be glazed: a glass-topped
    /// line laid underground is an ordinary tube there); a glass-topped tube
    /// (<see cref="RailCrossSection.Glazed"/>) shows them running; at a station
    /// they are seen docked at the platform, between its two airlocks. The
    /// pods are simulated the same wherever they are seen or not. Decided once
    /// per lane when the lanes are built (<c>TrafficNetworkAdapter</c>), so the
    /// drawing reads a flag, never the rules. Free of Unity.
    /// </summary>
    public static class TubeView
    {
        /// <summary>Whether railway track of this kind (<c>RailKind + 1</c>, 0 for none, as lanes keep it) is drawn as a tube.</summary>
        public static bool IsTube(byte railKind, RailRules rules) =>
            railKind > 0 && rules != null && rules.LookOf((RailKind)(railKind - 1)) == TrackLook.Tube;

        /// <summary>
        /// Whether a tube's pods are hidden on a lane: in a closed tube, or in a tunnel whatever the
        /// tube (none is glazed underground). Pods standing at a station are seen all the same.
        /// </summary>
        public static bool HidesPods(bool glazed, bool tunnel) => !glazed || tunnel;

        /// <summary>
        /// The tube's centre over the formation, metres: today's tube (a 4 m tube on 0.3 m saddles,
        /// <c>RoadMeshBuilder.Guideways.cs</c>). The tube's own profile (<c>TubeProfile.CentreHeight</c>)
        /// replaces it once the tube's new mesh is in.
        /// </summary>
        public const float TubeCentreHeight = 2.3f;

        /// <summary>The tube's outer radius, metres (<c>TubeProfile.Radius</c> once the new mesh is in).</summary>
        public const float TubeRadius = 2.0f;

        /// <summary>A pod's height (the vacuum-tube pod, <c>fu-vacuum-tube-pod</c>), metres.</summary>
        public const float PodHeight = 2.8f;

        /// <summary>
        /// How far over the formation a pod is drawn so it rides in the middle of the tube rather than
        /// on the formation under it, metres: its middle at the tube's centre, never below the formation.
        /// </summary>
        public static float PodLift(float tubeCentreHeight = TubeCentreHeight, float podHeight = PodHeight) =>
            Math.Max(0f, tubeCentreHeight - podHeight * 0.5f);

        /// <summary>An airlock's length along the tube, metres: the chamber a pod passes through, with a door at each end.</summary>
        public const double AirlockLength = 8.0;

        /// <summary>How much wider than the tube an airlock is (its radius over the tube's).</summary>
        public const double AirlockWidening = 1.4;

        /// <summary>
        /// Where a station's two airlocks stand, metres along the track from the platform's middle: one
        /// just beyond each end of the platform, so the stretch between them, beside the platform, is
        /// where pods dock (<see cref="DockingStretch"/>).
        /// </summary>
        public static (double before, double after) AirlockCentres(double platformMetres)
        {
            double half = Math.Max(0.0, platformMetres) * 0.5 + AirlockLength * 0.5;
            return (-half, half);
        }

        /// <summary>
        /// The stretch of track between a station's airlocks, metres from the platform's middle: the
        /// platform's length, where the tube is open to the platform and its pods are seen.
        /// </summary>
        public static (double from, double to) DockingStretch(double platformMetres)
        {
            double half = Math.Max(0.0, platformMetres) * 0.5;
            return (-half, half);
        }

        /// <summary>
        /// Whether a pod <paramref name="podMetres"/> long standing with its front <paramref name="frontAlong"/>
        /// metres along the track from the platform's middle (the way it runs) lies wholly between the
        /// airlocks, beside the platform: docked.
        /// </summary>
        public static bool Docked(double podMetres, double frontAlong, double platformMetres)
        {
            (double from, double to) = DockingStretch(platformMetres);
            const double Slack = 0.01;
            return frontAlong <= to + Slack && frontAlong - podMetres >= from - Slack;
        }

        /// <summary>
        /// How far the tube a platform serves runs from the railway's middle, metres: the platform's edge
        /// (<c>RailSections.PlatformEdge</c>, 1.7 m beyond the outer track's centre) less those 1.7 m.
        /// </summary>
        public static double ServedTubeOffset(double platformEdge) => Math.Max(0.0, platformEdge - 1.7);

        /// <summary>
        /// The middle of an airlock round the tube a platform serves: the railway's middle at
        /// (<paramref name="trackX"/>, <paramref name="trackY"/>, <paramref name="trackZ"/>), running along
        /// (<paramref name="dx"/>, <paramref name="dz"/>), moved across to the tube on the side towards
        /// (<paramref name="towardsX"/>, <paramref name="towardsZ"/>) (the station) and up to the tube's centre.
        /// False for a track with no direction across the ground.
        /// </summary>
        public static bool AirlockAt(double trackX, double trackY, double trackZ, double dx, double dz, double towardsX, double towardsZ,
            double platformEdge, out double x, out double y, out double z, double tubeCentreHeight = TubeCentreHeight)
        {
            x = trackX;
            y = trackY + tubeCentreHeight;
            z = trackZ;
            double flat = Math.Sqrt(dx * dx + dz * dz);
            if (!(flat > 1e-6)) return false;
            double nx = -dz / flat, nz = dx / flat;
            if ((towardsX - trackX) * nx + (towardsZ - trackZ) * nz < 0)
            {
                nx = -nx;
                nz = -nz;
            }

            double offset = ServedTubeOffset(platformEdge);
            x = trackX + nx * offset;
            z = trackZ + nz * offset;
            return true;
        }
    }
}
