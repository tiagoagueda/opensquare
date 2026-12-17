using System;
using OpenSquare.Core.Localization;

namespace OpenSquare.Core.Rail
{
    /// <summary>
    /// What is seen of a vacuum tube's pods (issue #1179), and where a tube
    /// station's airlocks stand. A closed steel tube hides its pods; a
    /// glass-topped tube (<see cref="RailCrossSection.Glazed"/>), which is never
    /// laid underground (<see cref="GlazedUnderground"/>), shows them running; at a station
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
        /// Whether a tube's pods are hidden on a lane: in a closed tube. A glass-topped tube is never
        /// underground, so a tube in a tunnel is a closed one. Pods standing at a station are seen all the same.
        /// </summary>
        public static bool HidesPods(bool glazed) => !glazed;

        /// <summary>
        /// Why the track tool, or a rebuild, refuses a glass-topped tube in a tunnel (#1179): glass is for
        /// the open air, so underground the line is laid as a closed tube. In English, translated when shown.
        /// </summary>
        // TRANSLATORS: why the track tool refuses a glass-topped vacuum tube underground.
        public static readonly string GlazedUnderground = Translations.Mark("A glass-topped tube cannot run in a tunnel: lay a closed tube underground.");

        /// <summary>The tube's centre over the track's line, metres: the running level over the line and the tube's centre over that (<see cref="TubeProfile"/>).</summary>
        public const float TubeCentreHeight = TubeProfile.RunningLevelOverLine + TubeProfile.CentreHeight;

        /// <summary>The tube's outer radius, metres (<see cref="TubeProfile.Radius"/>).</summary>
        public const float TubeRadius = TubeProfile.Radius;

        /// <summary>
        /// How far over where a train is drawn a pod is lifted, metres: none. The vacuum-tube stock is
        /// modelled standing on the tube's floor at the running level, its levitation gap under it
        /// (#1228), and the tube is drawn round that level, so the stock rides in the tube as drawn.
        /// </summary>
        public static float PodLift() => 0f;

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
        /// The part of a tube segment's drawn curve where a station's pods dock (its
        /// <see cref="DockingStretch"/>), as fractions of that curve from its start: the tube is drawn
        /// open there, its upper half glass, even on a closed line. A point of the platform
        /// <paramref name="sampleAlong"/> metres from its middle lies at <paramref name="u"/> along the
        /// drawn curve (<paramref name="drawnMetres"/> long), which runs the platform's way when
        /// <paramref name="sameWay"/>. Fractions are taken as linear in length, as the tube's rings are.
        /// False when none of the stretch is on this curve.
        /// </summary>
        public static bool DockOnCurve(double u, bool sameWay, double sampleAlong, double platformMetres, double drawnMetres, out double from, out double to)
        {
            from = to = 0.0;
            if (!(drawnMetres > 0.01) || !(platformMetres > 0.0)) return false;
            (double a, double b) = DockingStretch(platformMetres);
            double sign = sameWay ? 1.0 : -1.0;
            double ua = u + sign * (a - sampleAlong) / drawnMetres, ub = u + sign * (b - sampleAlong) / drawnMetres;
            from = Math.Max(0.0, Math.Min(ua, ub));
            to = Math.Min(1.0, Math.Max(ua, ub));
            return to > from;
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
