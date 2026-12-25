using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Networks;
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
            // What the player set on the track goes with it (#1545): its speed restriction and its conductor rail.
            made.ReturnRail = section.ReturnRail;
            made.ThirdRailSideChoice = section.ThirdRailSideChoice;
            made.ThirdRailContactChoice = section.ThirdRailContactChoice;
            made.Lamps = section.Lamps;
            return TrackRestrictions.Signed(made, TrackRestrictions.OfKmh(section));
        }

        /// <summary>
        /// One track of a double track split for an island (#1397): its right-hand track or its left-hand one, looking along
        /// the segment, running the way it ran. The noise wall on its own side stays beside it, and the pipes and cables
        /// under the double track go under the right-hand track alone, so each still runs through once (#1545).
        /// Null when the section is no double track of a railway.
        /// </summary>
        public static CrossSection Half(CrossSection twin, bool right, RailRules rules = null)
        {
            List<TrackDirection> ways = TrackDirections(twin);
            CrossSection half = ways.Count == 2 ? SectionWith(twin, 1, new[] { ways[right ? 1 : 0] }, rules) : null;
            if (half == null) return null;
            half.NoiseWalls = twin.NoiseWalls & (right ? NoiseWallSides.Right : NoiseWallSides.Left);
            half.NoiseWallHeight = twin.NoiseWallHeight;
            if (right) AddModules(half, twin.Modules, -(TrackOffsets(twin)?.y ?? 0f));
            return half;
        }

        /// <summary>
        /// The double track two single tracks are laid back into (#1397), both looking along the same line: each keeps its
        /// direction, its outer noise wall and its pipes and cables; the lower of two speed restrictions holds on both
        /// (#1545). Null when <paramref name="left"/> is no railway's.
        /// </summary>
        public static CrossSection Twin(CrossSection left, CrossSection right, RailRules rules = null)
        {
            List<TrackDirection> l = TrackDirections(left), r = TrackDirections(right);
            CrossSection twin = SectionWith(left, 2, new[] { l.Count == 1 ? l[0] : TrackDirection.Both, r.Count == 1 ? r[0] : TrackDirection.Both }, rules);
            if (twin == null) return null;
            float2 offsets = TrackOffsets(twin) ?? float2.zero;
            twin.NoiseWalls = (left.NoiseWalls & NoiseWallSides.Left) | (right.NoiseWalls & NoiseWallSides.Right);
            twin.NoiseWallHeight = math.max(left.NoiseWallHeight, right.NoiseWallHeight);
            AddModules(twin, left.Modules, offsets.x);
            AddModules(twin, right.Modules, offsets.y);
            return TrackRestrictions.Signed(twin, Lower(TrackRestrictions.OfKmh(left), TrackRestrictions.OfKmh(right)));
        }

        /// <summary>The lower of two speed restrictions, km/h, where 0 is none.</summary>
        public static float Lower(float a, float b) => a > 0f && b > 0f ? math.min(a, b) : math.max(a, b);

        /// <summary>Pipes and cables of another section put under this one, moved across by <paramref name="shift"/> and kept inside it.</summary>
        static void AddModules(CrossSection to, List<UndergroundModule> modules, float shift)
        {
            foreach (UndergroundModule m in modules)
            {
                UndergroundModule moved = m;
                moved.Offset = math.clamp(m.Offset + shift, -to.HalfWidth, to.HalfWidth);
                to.Modules.Add(moved);
            }
        }

        public static readonly string NotDouble = Translations.Mark("Only a double track can be split for an island between its tracks.");
        public static readonly string CannotSplit = Translations.Mark("This track cannot be split into two single tracks.");
    }
}
