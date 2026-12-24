using System;
using System.Collections.Generic;
using OpenSquare.Core.Roads.Markings;

namespace OpenSquare.Core.Roads.Lanes
{
    /// <summary>The line between two neighbouring lanes going the same way, as a player sets it (issue #1406).</summary>
    public enum LaneLineChoice : byte
    {
        /// <summary>Broken: both sides may cross.</summary>
        Dashed,

        /// <summary>Continuous: nobody crosses.</summary>
        Solid,

        /// <summary>Continuous on the left strip's side, broken on the right's: only the right strip's traffic crosses (left and right as the cross-section lies).</summary>
        SolidLeft,

        /// <summary>Continuous on the right strip's side: only the left strip's traffic crosses.</summary>
        SolidRight,
    }

    /// <summary>
    /// Changes to a road that are only paint (issue #1406): its edge lines, the lines between its lanes, what paint an
    /// upgrade keeps, and whether two cross-sections differ in paint alone. Each edit returns a changed copy. Pure.
    /// </summary>
    public static class RoadPaintEdits
    {
        /// <summary>The road with these edge lines; <see cref="EdgeLineChoice.Auto"/> gives them back to the region's rules.</summary>
        public static CrossSection WithEdgeLine(this CrossSection section, EdgeLineChoice choice)
        {
            CrossSection copy = section.Clone();
            copy.EdgeLine = choice;
            return copy;
        }

        /// <summary>Whether a road has a traffic lane with an edge to line: any road cars or buses drive on.</summary>
        public static bool HasEdgeLine(CrossSection section)
        {
            if (section == null || section.Network != TrackNetwork.Road || section.Class == RoadClass.Footway) return false;
            foreach (LaneSpec lane in section.Lanes)
            {
                if (IsRoadLane(lane.Type) && RoadLineRules.IsPaintable(lane.Surface)) return true;
            }

            return false;
        }

        /// <summary>Whether a lane line runs between strip <paramref name="k"/> - 1 and strip k: two lanes for cars or buses going the same way.</summary>
        public static bool HasLaneLine(CrossSection section, int k)
        {
            if (section == null || k < 1 || k >= section.Lanes.Count) return false;
            LaneSpec a = section.Lanes[k - 1], b = section.Lanes[k];
            return IsRoadLane(a.Type) && IsRoadLane(b.Type) && a.Direction == b.Direction &&
                (a.Direction == LaneDirection.Forward || a.Direction == LaneDirection.Backward) &&
                RoadLineRules.IsPaintable(a.Surface) && RoadLineRules.IsPaintable(b.Surface);
        }

        /// <summary>The line between strip <paramref name="k"/> - 1 and strip k as it is.</summary>
        public static LaneLineChoice LaneLine(CrossSection section, int k)
        {
            LaneSpec a = section.Lanes[k - 1], b = section.Lanes[k];
            RoadLineRules.ChangeBans(Facts(a), Facts(b), out bool fromLeft, out bool fromRight);
            return fromLeft ? fromRight ? LaneLineChoice.Solid : LaneLineChoice.SolidLeft : fromRight ? LaneLineChoice.SolidRight : LaneLineChoice.Dashed;
        }

        /// <summary>The road with this line between strip <paramref name="k"/> - 1 and strip k: which of the two lanes' traffic may change over.</summary>
        public static CrossSection WithLaneLine(this CrossSection section, int k, LaneLineChoice line)
        {
            CrossSection copy = section.Clone();
            if (!HasLaneLine(section, k)) return copy;
            LaneSpec a = copy.Lanes[k - 1], b = copy.Lanes[k];
            // Sides are the drivers': one going backward has the higher strip on the left.
            bool backward = a.Direction == LaneDirection.Backward;
            LaneChangeBan towardsHigher = backward ? LaneChangeBan.Left : LaneChangeBan.Right, towardsLower = backward ? LaneChangeBan.Right : LaneChangeBan.Left;
            a.Change = Set(a.Change, towardsHigher, line == LaneLineChoice.Solid || line == LaneLineChoice.SolidLeft);
            b.Change = Set(b.Change, towardsLower, line == LaneLineChoice.Solid || line == LaneLineChoice.SolidRight);
            copy.Lanes[k - 1] = a;
            copy.Lanes[k] = b;
            return copy;
        }

        static LaneChangeBan Set(LaneChangeBan bans, LaneChangeBan ban, bool on) => on ? bans | ban : bans & ~ban;

        static LaneFacts Facts(in LaneSpec lane) => new LaneFacts(lane.Type, lane.Direction, lane.Surface, lane.Change);

        static bool IsRoadLane(LaneType type) => type == LaneType.Driving || type == LaneType.Bus;

        /// <summary>
        /// Whether a road changed from one cross-section to the other is only painted again: its centre line or edge lines,
        /// which no traffic reads. Nothing is graded, dug up or routed anew for it.
        /// </summary>
        public static bool OnlyPaintDiffers(CrossSection old, CrossSection next)
        {
            if (old == null || next == null || old.CentreLine == next.CentreLine && old.EdgeLine == next.EdgeLine) return false;
            CrossSection same = old.Clone();
            same.CentreLine = next.CentreLine;
            same.EdgeLine = next.EdgeLine;
            return Exactly(same, next);
        }

        /// <summary>As <see cref="LaneDraft.Same"/>, and every other property of the road too.</summary>
        static bool Exactly(CrossSection a, CrossSection b) =>
            LaneDraft.Same(a, b) && a.Id == b.Id && a.Class == b.Class && Math.Abs(a.SpeedLimit - b.SpeedLimit) < 1e-4f && a.NoiseWalls == b.NoiseWalls &&
            Math.Abs(a.NoiseWallHeight - b.NoiseWallHeight) < 1e-4f && a.Lamps == b.Lamps && a.Link == b.Link;

        /// <summary>
        /// The road a built one is upgraded to, with the paint the player chose on it kept where it still fits: a centre and
        /// edge line the new road does not set itself, and the turns and lane lines of lanes that stay the same lanes.
        /// </summary>
        public static CrossSection Keeping(CrossSection old, CrossSection next)
        {
            if (old == null || next == null) return next;
            CrossSection kept = next.Clone();
            if (kept.CentreLine == CentreLineChoice.Auto && CentreLineEdits.HasCentreLine(kept)) kept.CentreLine = old.CentreLine;
            if (kept.EdgeLine == EdgeLineChoice.Auto && HasEdgeLine(kept)) kept.EdgeLine = old.EdgeLine;

            // Lane by lane only when its traffic lanes are the same ones: as many, of the same kinds, going the same ways.
            List<int> from = TrafficLanes(old), to = TrafficLanes(kept);
            if (from.Count != to.Count) return kept;
            for (int i = 0; i < from.Count; i++)
            {
                LaneSpec a = old.Lanes[from[i]], b = kept.Lanes[to[i]];
                if (a.Type != b.Type || a.Direction != b.Direction) return kept;
            }

            for (int i = 0; i < from.Count; i++)
            {
                LaneSpec a = old.Lanes[from[i]], b = kept.Lanes[to[i]];
                if (b.Turns == TurnMask.None) b.Turns = a.Turns;
                if (b.Change == LaneChangeBan.None) b.Change = a.Change;
                kept.Lanes[to[i]] = b;
            }

            return kept;
        }

        static List<int> TrafficLanes(CrossSection section)
        {
            var lanes = new List<int>();
            for (int k = 0; k < section.Lanes.Count; k++)
            {
                if (section.Lanes[k].Type.IsForMovingVehicles()) lanes.Add(k);
            }

            return lanes;
        }

        /// <summary>Pictogram of a lane line.</summary>
        public static string Icon(LaneLineChoice line) => line switch
        {
            LaneLineChoice.Solid => "rectangle-vertical",
            LaneLineChoice.SolidLeft => "os-turn-slight-left",
            LaneLineChoice.SolidRight => "os-turn-slight-right",
            _ => "ellipsis-vertical",
        };

        /// <summary>English name of a lane line, shown on mouse-over (translated by the UI).</summary>
        public static string Name(LaneLineChoice line) => line switch
        {
            LaneLineChoice.Solid => OpenSquare.Core.Localization.Translations.Mark("Lane line: continuous, nobody changes lanes here"),
            LaneLineChoice.SolidLeft => OpenSquare.Core.Localization.Translations.Mark("Lane line: only the lane on the right may change over"),
            LaneLineChoice.SolidRight => OpenSquare.Core.Localization.Translations.Mark("Lane line: only the lane on the left may change over"),
            _ => OpenSquare.Core.Localization.Translations.Mark("Lane line: broken, both lanes may change over"),
        };
    }
}
