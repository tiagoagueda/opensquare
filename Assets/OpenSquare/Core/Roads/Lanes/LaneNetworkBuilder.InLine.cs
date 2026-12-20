// Nodes where two pieces of one road meet in line (#1199). OpenSquare' own (MIT).

using System;

namespace OpenSquare.Core.Roads.Lanes
{
    public static partial class LaneNetworkBuilder
    {
        /// <summary>Whether a node's two arms are two pieces of one road going straight on: same class, same lanes, opposite directions (<see cref="Markings.CrossingRules.InLine"/>).</summary>
        static bool ArmsInLine(System.Collections.Generic.List<ArmInfo> armList)
        {
            if (armList.Count != 2) return false;
            ArmInfo a = armList[0], b = armList[1];
            if (a.Section == null || b.Section == null) return false;
            return Markings.CrossingRules.InLine(a.Section.Class, b.Section.Class, a.Direction.x, a.Direction.y, b.Direction.x, b.Direction.y, SameLanes(a.Section, b.Section));
        }

        /// <summary>The class of the road a node's arm belongs to, by its segment; a local street if none matches.</summary>
        static RoadClass ClassOfArm(System.Collections.Generic.List<ArmInfo> armList, int segment)
        {
            foreach (ArmInfo a in armList)
            {
                if (a.Segment == segment && a.Section != null) return a.Section.Class;
            }

            return RoadClass.Local;
        }

        /// <summary>
        /// Whether two arms' cross-sections, each seen looking away from the node, are one road's: the lanes of one
        /// mirror those of the other (same kind, same way of travel, widths within 5 cm).
        /// </summary>
        static bool SameLanes(CrossSection a, CrossSection b)
        {
            int n = a.Lanes.Count;
            if (n != b.Lanes.Count) return false;
            for (int i = 0; i < n; i++)
            {
                LaneSpec x = a.Lanes[i], y = b.Lanes[n - 1 - i];
                LaneDirection mirrored = y.Direction == LaneDirection.Forward ? LaneDirection.Backward
                    : y.Direction == LaneDirection.Backward ? LaneDirection.Forward : y.Direction;
                if (x.Type != y.Type || x.Direction != mirrored || Math.Abs(x.Width - y.Width) > 0.05f) return false;
            }

            return true;
        }
    }
}
