using System;
using OpenSquare.Core.Roads.Lanes;

namespace OpenSquare.Core.Underground
{
    /// <summary>How wide what a road carries through its tunnel is (<see cref="TunnelStrips.Of"/>), metres.</summary>
    public struct TunnelCarried
    {
        /// <summary>
        /// From the outer edge of the outermost strip vehicles or bicycles move on, on one side, to that on the
        /// other: the lanes and everything between them (a median, parking, planting). 0 when nothing moves on it.
        /// </summary>
        public float Width;

        /// <summary>The same for the strips of one direction, the wider one's: what each of twin bores carries.</summary>
        public float EachWay;

        /// <summary>
        /// With the sidewalks kept: from the outermost moving strip out to the far edge of the sidewalk on that
        /// side, so the sidewalk and whatever lies between it and the lanes (parking, trees, a buffer). 0 on a side
        /// without a sidewalk, and without the sidewalks.
        /// </summary>
        public float Left, Right;
    }

    /// <summary>
    /// What a road's tunnel carries inside, across it (#1744, docs/TUNNELS.md "Sidewalks in road tunnels"): the bore
    /// is dug, priced and kept for every strip in it, not for its traffic lanes alone. The bore goes round the strips
    /// vehicles and bicycles move on and all that lies between them, and round the sidewalks where the tunnel keeps
    /// them, with all that lies between those and the lanes. Strips outside that (a verge beyond the last lane of a
    /// tunnel without sidewalks) end at the mouths. Unity-free.
    /// </summary>
    public static class TunnelStrips
    {
        /// <summary>Whether vehicles or bicycles move on a strip of a road: the bore goes round it whatever the tunnel's sidewalks.</summary>
        public static bool Moves(LaneType type) =>
            type == LaneType.Driving || type == LaneType.Bus || type == LaneType.Biking || type == LaneType.SharedLeftTurn || type == LaneType.LightRail;

        /// <summary>What a road carries through its tunnel, with its sidewalks or without.</summary>
        public static TunnelCarried Of(CrossSection section, bool sidewalks)
        {
            var carried = new TunnelCarried();
            if (section?.Lanes == null) return carried;
            float from = float.PositiveInfinity, to = float.NegativeInfinity;
            float forwardFrom = float.PositiveInfinity, forwardTo = float.NegativeInfinity, backFrom = float.PositiveInfinity, backTo = float.NegativeInfinity;
            bool both = false;
            float edge = -section.HalfWidth;
            foreach (LaneSpec lane in section.Lanes)
            {
                float a = edge, b = edge + lane.Width;
                edge = b;
                if (!Moves(lane.Type)) continue;
                from = Math.Min(from, a);
                to = Math.Max(to, b);
                if (lane.Direction == LaneDirection.Forward) (forwardFrom, forwardTo) = (Math.Min(forwardFrom, a), Math.Max(forwardTo, b));
                else if (lane.Direction == LaneDirection.Backward) (backFrom, backTo) = (Math.Min(backFrom, a), Math.Max(backTo, b));
                else both = true;
            }

            if (to <= from) return carried;
            carried.Width = to - from;
            // Twin bores have a direction each where the two lie side by side; else half of it all.
            bool apart = !both && forwardTo > forwardFrom && backTo > backFrom && (forwardTo <= backFrom + 0.05f || backTo <= forwardFrom + 0.05f);
            carried.EachWay = apart ? Math.Max(forwardTo - forwardFrom, backTo - backFrom) : carried.Width * 0.5f;
            if (!sidewalks) return carried;

            edge = -section.HalfWidth;
            foreach (LaneSpec lane in section.Lanes)
            {
                float a = edge, b = edge + lane.Width;
                edge = b;
                if (lane.Type != LaneType.Sidewalk) continue;
                if (a < from) carried.Left = Math.Max(carried.Left, from - a);
                if (b > to) carried.Right = Math.Max(carried.Right, b - to);
            }

            return carried;
        }

        /// <summary>
        /// The rule tunnels were dug by before every strip counted (#1744, 27 Dec 2026): the bore was for the traffic
        /// lanes alone, so nothing is carried beyond them (<see cref="TunnelCarried.Width"/> 0), and with the
        /// sidewalks each side had its sidewalks' own width, without the strips between them and the lanes. Kept for
        /// tunnels from cities saved before the change, which stay as they were dug (<see cref="TunnelDugRule.BeforeStrips"/>);
        /// nothing new is sized by it.
        /// </summary>
        public static TunnelCarried Before(CrossSection section, bool sidewalks)
        {
            var carried = new TunnelCarried();
            if (sidewalks) TunnelSidewalkRules.Widths(section, out carried.Left, out carried.Right);
            return carried;
        }

        /// <summary>
        /// Whether all that runs in a road's tunnel runs one way: its cars, or on a road without cars its buses and
        /// trams (#1763). By the rules of before, a road without cars had two ways.
        /// </summary>
        public static bool IsOneWay(CrossSection section, TunnelDugRule rule = TunnelDugRule.Today)
        {
            if (rule != TunnelDugRule.Today || section.Has(LaneType.Driving)) return section.IsOneWay;
            bool forward = false, back = false;
            foreach (LaneSpec lane in section.Lanes)
            {
                if (lane.Type != LaneType.Bus && lane.Type != LaneType.LightRail) continue;
                forward |= lane.Direction != LaneDirection.Backward;
                back |= lane.Direction != LaneDirection.Forward;
            }

            return forward != back;
        }

        /// <summary>
        /// Whether a road's hard shoulder saves its tunnel the lay-bys. It ends at the mouths, so only a tunnel that
        /// stays as it was built before that counted goes without them (#1763).
        /// </summary>
        public static bool ShoulderSavesLayBys(CrossSection section, TunnelDugRule rule) => rule != TunnelDugRule.Today && section.Has(LaneType.Shoulder);

        /// <summary>Whether today's rules equip a tunnel of this road otherwise than those of before #1763 did, whatever its bores: lay-bys beside a hard shoulder, or a road without cars that runs one way.</summary>
        public static bool AsksOtherwise(CrossSection section) =>
            ShoulderSavesLayBys(section, TunnelDugRule.BeforeLoadingGauge) || IsOneWay(section) != IsOneWay(section, TunnelDugRule.BeforeLoadingGauge);

        /// <summary>The same for a path's underpass (<see cref="Path"/>): its strips for walking and its cycle strips added up, without what lies between them.</summary>
        public static void PathBefore(CrossSection section, out float walk, out float cycle)
        {
            walk = cycle = 0f;
            if (section?.Lanes == null) return;
            foreach (LaneSpec lane in section.Lanes)
            {
                if (lane.Type == LaneType.Sidewalk) walk += lane.Width;
                else if (lane.Type == LaneType.Biking) cycle += lane.Width;
            }
        }

        /// <summary>
        /// What a path carries through its underpass: its cycle strips, and for people on foot the rest between its
        /// outermost strips for walking and cycling (trees or a buffer between them are inside too).
        /// </summary>
        public static void Path(CrossSection section, out float walk, out float cycle)
        {
            walk = cycle = 0f;
            if (section?.Lanes == null) return;
            float from = float.PositiveInfinity, to = float.NegativeInfinity, edge = -section.HalfWidth;
            foreach (LaneSpec lane in section.Lanes)
            {
                float a = edge, b = edge + lane.Width;
                edge = b;
                if (lane.Type != LaneType.Sidewalk && lane.Type != LaneType.Biking) continue;
                from = Math.Min(from, a);
                to = Math.Max(to, b);
                if (lane.Type == LaneType.Biking) cycle += lane.Width;
            }

            if (to > from) walk = Math.Max(0f, to - from - cycle);
        }
    }
}
