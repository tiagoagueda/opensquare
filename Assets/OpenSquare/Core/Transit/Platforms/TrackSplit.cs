using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using Unity.Mathematics;

namespace OpenSquare.Core.Transit
{
    /// <summary>
    /// A double track laid as one segment split into two single tracks for an island between them (#1397): where its two
    /// tracks lie across the segment, and the single-track (or double-track) section of the same kind, gauge, power and
    /// speed. <see cref="IslandPlan.CheckSplit"/> lays the two new tracks.
    /// </summary>
    public static class TrackSplit
    {
        /// <summary>The offsets of a section's two tracks from its centre line, m, left first (+ right); null unless it has exactly two.</summary>
        public static float2? TrackOffsets(CrossSection section)
        {
            if (section == null) return null;
            var found = new List<float>(2);
            for (int i = 0; i < section.Lanes.Count; i++)
            {
                LaneType type = section.Lanes[i].Type;
                if (type == LaneType.Rail || type == LaneType.LightRail) found.Add(section.LaneOffset(i));
            }

            if (found.Count != 2) return null;
            return new float2(math.min(found[0], found[1]), math.max(found[0], found[1]));
        }

        /// <summary>The offset of a single-track section's track from its centre line, m (0 when it is not single track).</summary>
        public static float TrackOffset(CrossSection single)
        {
            if (single == null) return 0f;
            for (int i = 0; i < single.Lanes.Count; i++)
            {
                LaneType type = single.Lanes[i].Type;
                if (type == LaneType.Rail || type == LaneType.LightRail) return single.LaneOffset(i);
            }

            return 0f;
        }

        /// <summary>
        /// Which way trains run on each of a section's tracks, looking along the segment, left track first; empty for a
        /// section without track. A double track's are kept when it is split for an island, each on its own single track
        /// (#1397: one-way per track stays one-way, a two-way double track's tracks stay two-way).
        /// </summary>
        public static List<TrackDirection> TrackDirections(CrossSection section)
        {
            var found = new List<(float offset, TrackDirection direction)>();
            if (section != null)
            {
                for (int i = 0; i < section.Lanes.Count; i++)
                {
                    LaneSpec lane = section.Lanes[i];
                    if (lane.Type == LaneType.Rail || lane.Type == LaneType.LightRail) found.Add((section.LaneOffset(i), Of(lane.Direction)));
                }
            }

            found.Sort((a, b) => a.offset.CompareTo(b.offset));
            var directions = new List<TrackDirection>(found.Count);
            foreach ((float _, TrackDirection direction) in found) directions.Add(direction);
            return directions;
        }

        /// <summary>The same direction seen from the other end of the track.</summary>
        public static TrackDirection Reversed(TrackDirection direction) =>
            direction == TrackDirection.Forward ? TrackDirection.Backward : direction == TrackDirection.Backward ? TrackDirection.Forward : TrackDirection.Both;

        static TrackDirection Of(LaneDirection direction) =>
            direction == LaneDirection.Forward ? TrackDirection.Forward : direction == LaneDirection.Backward ? TrackDirection.Backward : TrackDirection.Both;

        static LaneDirection Of(TrackDirection direction) =>
            direction == TrackDirection.Forward ? LaneDirection.Forward : direction == TrackDirection.Backward ? LaneDirection.Backward : LaneDirection.Both;

        /// <summary>
        /// <see cref="SectionWith(CrossSection,int,RailRules)"/> with its tracks running the given ways, left track first
        /// (<see cref="TrackDirections"/>); a list of another length leaves the preset's.
        /// </summary>
        public static CrossSection SectionWith(CrossSection section, int tracks, IReadOnlyList<TrackDirection> directions, RailRules rules = null)
        {
            CrossSection made = SectionWith(section, tracks, rules);
            if (made == null || directions == null) return made;
            var order = new List<(float offset, int index)>();
            for (int i = 0; i < made.Lanes.Count; i++)
            {
                LaneType type = made.Lanes[i].Type;
                if (type == LaneType.Rail || type == LaneType.LightRail) order.Add((made.LaneOffset(i), i));
            }

            if (order.Count != directions.Count) return made;
            order.Sort((a, b) => a.offset.CompareTo(b.offset));
            for (int k = 0; k < order.Count; k++)
            {
                LaneSpec lane = made.Lanes[order[k].index];
                lane.Direction = Of(directions[k]);
                made.Lanes[order[k].index] = lane;
            }

            return made;
        }

        /// <summary>
        /// A railway section like <paramref name="section"/> with <paramref name="tracks"/> tracks: its kind, gauges, power,
        /// rack, rubber tyres, glazing, trough and line speed kept. Null for track that is no railway's (a tram's in a street).
        /// </summary>
        public static CrossSection SectionWith(CrossSection section, int tracks, RailRules rules = null)
        {
            rules ??= RailRules.Current;
            RailCrossSection r = RailSections.RailOf(section);
            if (r == null) return null;
            RackSystemRules rack = null;
            foreach (RackSystemRules s in rules.RackSystems)
            {
                if (s.Key == r.RackSystem) rack = s;
            }

            RailCrossSection rail = RailPresets.Compose(r.Kind, math.max(1, tracks), r.Electrification, rules, r.GaugeMm, r.SecondGaugeMm, r.Power,
                rack, r.RubberTyred, r.Glazed, r.Trough);
            rail.SpeedLimit = r.SpeedLimit;
            CrossSection made = RailSections.FromRail(rail);
            made.SpeedLimit = section.SpeedLimit;
            return made;
        }

        public static readonly string NotDouble = Translations.Mark("Only a double track can be split for an island between its tracks.");
        public static readonly string CannotSplit = Translations.Mark("This track cannot be split into two single tracks.");
    }
}
