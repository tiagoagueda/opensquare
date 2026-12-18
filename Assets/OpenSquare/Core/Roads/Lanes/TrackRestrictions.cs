using System;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Setup;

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

        /// <summary>The restriction on a railway's segment, km/h, to the nearest whole one: the lowest own limit of its tracks; 0 for none and for anything but a railway.</summary>
        public static int Of(CrossSection section) => (int)Math.Round(OfKmh(section));

        /// <summary>The restriction on a railway's segment, km/h, as signed (50 mph is 80.47 km/h, #1002); 0 for none and for anything but a railway.</summary>
        public static float OfKmh(CrossSection section)
        {
            if (section == null || section.Network != TrackNetwork.Rail) return 0f;
            float least = 0f;
            for (int i = 0; i < section.Lanes.Count; i++)
            {
                LaneSpec lane = section.Lanes[i];
                if (lane.Type != LaneType.Rail || !(lane.SpeedLimit > 0f)) continue;
                least = least > 0f ? Math.Min(least, lane.SpeedLimit) : lane.SpeedLimit;
            }

            return least * 3.6f;
        }

        /// <summary>
        /// The speed trains may run at over a railway's segment, km/h: its
        /// restriction, else its line speed; 0 for anything but a railway.
        /// </summary>
        public static float EffectiveKmh(CrossSection section)
        {
            float restricted = OfKmh(section);
            return restricted > 0f ? restricted : LineKmh(section);
        }

        /// <summary>Whether two restrictions, km/h, are the same sign (0 is none).</summary>
        public static bool Same(float a, float b) => Math.Abs(a - b) < 0.5f;

        /// <summary>
        /// The railway's segment with every track restricted to <paramref name="kmh"/>
        /// (<see cref="RailSpeedLimits.Restriction"/>: whole steps of the
        /// <paramref name="units"/>, below its line speed), or with none (0, or
        /// anything not below the line speed). The section itself for anything
        /// but a railway.
        /// </summary>
        public static CrossSection With(CrossSection section, float kmh, UnitSystem units = UnitSystem.Metric)
        {
            if (section == null || section.Network != TrackNetwork.Rail) return section;
            return Signed(section, RailSpeedLimits.Restriction(LineKmh(section), kmh, units));
        }

        /// <summary>
        /// The railway's segment with every track signed at <paramref name="kmh"/> as
        /// given, already on a step (<see cref="RailSpeedLimits.Restriction"/>); none
        /// for 0, or for anything not below the line speed. The section itself for
        /// anything but a railway.
        /// </summary>
        public static CrossSection Signed(CrossSection section, float kmh)
        {
            if (section == null || section.Network != TrackNetwork.Rail) return section;
            float restricted = kmh > 0f && kmh < LineKmh(section) - 0.5f ? kmh : 0f;
            CrossSection copy = section.Clone();
            for (int i = 0; i < copy.Lanes.Count; i++)
            {
                if (copy.Lanes[i].Type == LaneType.Rail) copy.SetLaneSpeedLimit(i, restricted / 3.6f);
            }

            return copy;
        }

        /// <summary>
        /// Whether trains entering a stretch of railway from a node are shown a
        /// speed board there (#1002, a sign at each end of a restriction): some
        /// railway at the node is restricted, and the speed entered,
        /// <paramref name="entering"/> (km/h, <see cref="EffectiveKmh"/>), is none
        /// of the others' there. So a restriction is signed where it starts, and
        /// the line speed again where it ends.
        /// </summary>
        /// <param name="restrictedHere">Whether any railway at the node, the one entered included, is restricted.</param>
        /// <param name="others">The speeds of the other railways at the node, km/h.</param>
        public static bool NeedsBoard(float entering, bool restrictedHere, System.Collections.Generic.IReadOnlyList<float> others)
        {
            if (!restrictedHere || !(entering > 0f) || others == null || others.Count == 0) return false;
            foreach (float other in others)
            {
                if (Same(other, entering)) return false;
            }

            return true;
        }
    }
}
