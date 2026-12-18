using System;
using OpenSquare.Core.Rail;

namespace OpenSquare.Core.Roads.Lanes
{
    /// <summary>
    /// A speed restriction on a stretch of railway (#1002): every track of the
    /// segment signed at its own limit (<see cref="LaneSpec.SpeedLimit"/>, saved
    /// with the segment as any lane limit is, #923), below the line speed of the
    /// railway (its cross-section's <see cref="CrossSection.SpeedLimit"/>, which
    /// stays as built, so its switches keep theirs). Trains run at the lowest of
    /// their own top speed, their line's and the track's. Lifting it takes the
    /// tracks' own limits away. See <see cref="RailSpeedLimits"/> for the steps.
    /// </summary>
    public static class TrackRestrictions
    {
        /// <summary>The line speed of a railway's segment, km/h: what its track and curves allow (0 for no railway).</summary>
        public static float LineKmh(CrossSection section) =>
            section == null || section.Network != TrackNetwork.Rail ? 0f : section.SpeedLimit * 3.6f;

        /// <summary>The restriction on a railway's segment, km/h: the lowest own limit of its tracks; 0 for none and for anything but a railway.</summary>
        public static int Of(CrossSection section)
        {
            if (section == null || section.Network != TrackNetwork.Rail) return 0;
            float least = 0f;
            for (int i = 0; i < section.Lanes.Count; i++)
            {
                LaneSpec lane = section.Lanes[i];
                if (lane.Type != LaneType.Rail || !(lane.SpeedLimit > 0f)) continue;
                least = least > 0f ? Math.Min(least, lane.SpeedLimit) : lane.SpeedLimit;
            }

            return least > 0f ? (int)Math.Round(least * 3.6f) : 0;
        }

        /// <summary>
        /// The railway's segment with every track restricted to <paramref name="kmh"/>
        /// (<see cref="RailSpeedLimits.Restriction"/>: whole steps, below its line
        /// speed), or with none (0, or anything not below the line speed). The
        /// section itself for anything but a railway.
        /// </summary>
        public static CrossSection With(CrossSection section, int kmh)
        {
            if (section == null || section.Network != TrackNetwork.Rail) return section;
            int restricted = RailSpeedLimits.Restriction(LineKmh(section), kmh);
            CrossSection copy = section.Clone();
            for (int i = 0; i < copy.Lanes.Count; i++)
            {
                if (copy.Lanes[i].Type == LaneType.Rail) copy.SetLaneSpeedLimit(i, restricted / 3.6f);
            }

            return copy;
        }
    }
}
