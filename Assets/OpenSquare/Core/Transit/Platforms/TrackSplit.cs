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
