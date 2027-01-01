using System;
using Unity.Mathematics;

namespace OpenSquare.Core.Roads.Lanes
{
    /// <summary>
    /// Where a road changes the side its traffic keeps to (issue #1729): what tells such a place from any other, and how far
    /// its traffic steps sideways. The lanes run on side by side, each way bodily to the other half of the road, as where the
    /// carriageways of a diverging diamond cross: a driver's kerb lane leads into the lane by the middle. A road with one
    /// way only, or for people on foot, has no side to change and just goes on.
    /// </summary>
    public static class SideChanges
    {
        /// <summary>Whether a lane is one road traffic drives on.</summary>
        static bool Drives(LaneType type) => type == LaneType.Driving || type == LaneType.Bus;

        /// <summary>Whether a road carries cars or buses both ways, so that the side they keep to can be seen.</summary>
        public static bool IsTwoWay(CrossSection section)
        {
            if (section == null) return false;
            bool forward = false, backward = false;
            foreach (LaneSpec lane in section.Lanes)
            {
                if (!Drives(lane.Type)) continue;
                forward |= lane.Direction == LaneDirection.Forward;
                backward |= lane.Direction == LaneDirection.Backward;
            }

            return forward && backward;
        }

        /// <summary>
        /// How far sideways, metres, the lanes that lead from one road into the next step at most. Both are seen looking away
        /// from the node. Bus lanes run into bus lanes where both roads have them, as the lane network joins them (#1251).
        /// </summary>
        public static float StepOver(CrossSection from, CrossSection to)
        {
            bool buses = Has(from, LaneType.Bus, LaneDirection.Backward) && Has(to, LaneType.Bus, LaneDirection.Forward);
            float step = StepOver(from, to, t => t == LaneType.Driving || !buses && t == LaneType.Bus);
            return buses ? math.max(step, StepOver(from, to, t => t == LaneType.Bus)) : step;
        }

        static float StepOver(CrossSection from, CrossSection to, Func<LaneType, bool> of)
        {
            // Right of the way of travel: the road traffic comes in by looks the other way.
            if (!Places(from, LaneDirection.Backward, of, out float2 ins) || !Places(to, LaneDirection.Forward, of, out float2 outs)) return 0f;
            ins = -ins.yx;
            return math.max(math.abs(ins.x - outs.x), math.abs(ins.y - outs.y));
        }

        static bool Has(CrossSection section, LaneType type, LaneDirection way)
        {
            foreach (LaneSpec lane in section.Lanes)
            {
                if (lane.Type == type && lane.Direction == way) return true;
            }

            return false;
        }

        /// <summary>The outermost places of a road's lanes one way, metres right of its centre line; false where it has none.</summary>
        static bool Places(CrossSection section, LaneDirection way, Func<LaneType, bool> of, out float2 places)
        {
            places = new float2(float.PositiveInfinity, float.NegativeInfinity);
            for (int i = 0; i < section.Lanes.Count; i++)
            {
                if (section.Lanes[i].Direction != way || !of(section.Lanes[i].Type)) continue;
                float at = section.LaneOffset(i);
                places = new float2(math.min(places.x, at), math.max(places.y, at));
            }

            return places.x <= places.y;
        }
    }
}
