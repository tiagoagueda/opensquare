// Junctions whose roads keep to different sides (#1729). OpenSquare's own (MIT); not from A/B Street.

using System.Collections.Generic;
using OpenSquare.Core.Setup;

namespace OpenSquare.Core.Roads.Lanes
{
    public static partial class LaneNetworkBuilder
    {
        /// <summary>
        /// Lights by themselves where roads that carry traffic both ways keep to different sides (#1729): where a road changes
        /// side each way crosses the other's path, and at a junction with a road of the other side drivers meet traffic where
        /// they do not look for it. The player's own choice, a level crossing's and a roundabout's rule come first.
        /// </summary>
        static bool SidesMeet(ref NetJunction junction, List<ArmInfo> armList, List<NetArm> arms)
        {
            if (!HasSideChange(armList)) return false;
            foreach (ArmInfo a in armList)
            {
                if (RoundaboutDesign.IsRing(a.Section)) return false; // one way round, whatever side its roads keep to
            }

            junction.Control = IntersectionControl.Signal;
            SetAllRules(junction, armList, arms, ApproachRule.Major);
            return true;
        }

        /// <summary>Whether two of a node's roads with traffic both ways keep to different sides (#1729).</summary>
        static bool HasSideChange(List<ArmInfo> armList)
        {
            ArmInfo first = null;
            foreach (ArmInfo a in armList)
            {
                if (first != null && a.Side == first.Side || !SideChanges.IsTwoWay(a.Section)) continue;
                if (first != null) return true;
                first = a;
            }

            return false;
        }

        /// <summary>
        /// Whether a node's lights change with the traffic though nobody set them so: where a tram leaves the street (#1259),
        /// and where a road only changes side (#1729), as there is no other way for a green to wait for.
        /// </summary>
        static bool ActuatedByItself(List<ArmInfo> armList) => IsTramExit(armList) || armList.Count == 2 && HasSideChange(armList);

        /// <summary>Notes on the arms of a node's shape the sides its roads keep to (<see cref="IntersectionGeometry.WithSide"/>, #1729), when one has sides of its own.</summary>
        internal static void AddSides(NetworkInput input, List<(NetworkInput.Segment segment, bool atStart)> ends, List<IntersectionGeometry.Arm> arms)
        {
            if (!ends.Exists(e => e.segment.Sides.HasValue)) return;
            for (int i = 0; i < ends.Count; i++)
            {
                (NetworkInput.Segment s, bool atStart) = ends[i];
                arms[i] = IntersectionGeometry.WithSide(arms[i], atStart ? s.Section : s.Section.Reversed(), input.SideOf(s));
            }
        }

        static void AddSides(NetworkInput input, List<ArmInfo> armList, List<IntersectionGeometry.Arm> arms)
        {
            if (!armList.Exists(a => input.Segments[a.Segment].Sides.HasValue)) return;
            for (int i = 0; i < armList.Count; i++) arms[i] = IntersectionGeometry.WithSide(arms[i], armList[i].Section, armList[i].Side);
        }

        /// <summary>The side traffic keeps to on each segment, for <see cref="LaneNetwork.SegmentSides"/>; null where every one has the map's.</summary>
        static TrafficSide[] SidesOf(NetworkInput input)
        {
            TrafficSide[] sides = null;
            for (int s = 0; s < input.Segments.Count; s++)
            {
                if (input.SideOf(input.Segments[s]) == input.Side) continue;
                if (sides == null)
                {
                    sides = new TrafficSide[input.Segments.Count];
                    for (int i = 0; i < sides.Length; i++) sides[i] = input.Side;
                }

                sides[s] = input.SideOf(input.Segments[s]);
            }

            return sides;
        }
    }
}
