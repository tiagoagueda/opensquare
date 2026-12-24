using OpenSquare.Core.Setup;

namespace OpenSquare.Core.Roads.Lanes
{
    /// <summary>
    /// The two ways a road gets a lane for the turn across the oncoming traffic (issue #728,
    /// <see cref="Traffic.JunctionAdvice"/>): arrows on its inner lane, or a turning lane down its
    /// middle, which the lane network widens into a pocket at each junction. Each returns a new
    /// cross-section, or null where the road can't have it.
    /// </summary>
    public static class TurningLaneEdits
    {
        /// <summary>The lane going <paramref name="direction"/> nearest the oncoming traffic, or -1; and how many car lanes go that way.</summary>
        public static int InnerLane(CrossSection section, LaneDirection direction, TrafficSide side, out int lanes)
        {
            lanes = 0;
            int inner = -1;
            // Towards the middle, in the section's order (left to right, start to end).
            int step = (direction == LaneDirection.Forward) == (side != TrafficSide.Left) ? -1 : 1;
            for (int i = 0; i < section.Lanes.Count; i++)
            {
                if (section.Lanes[i].Type != LaneType.Driving || section.Lanes[i].Direction != direction) continue;
                lanes++;
                if (inner < 0 || (i - inner) * step > 0) inner = i;
            }

            return inner;
        }

        /// <summary>
        /// Arrows on the lanes going <paramref name="direction"/>: the inner one only across the oncoming traffic, the
        /// others every other way. Null with fewer than two lanes that way, or where the player (or a map) has painted any already.
        /// </summary>
        public static CrossSection WithAcrossArrows(this CrossSection section, LaneDirection direction, TrafficSide side)
        {
            int inner = InnerLane(section, direction, side, out int lanes);
            if (lanes < 2) return null;
            TurnType across = LaneNetworkBuilder.PocketTurn(side);
            TurnType near = across == TurnType.Left ? TurnType.Right : TurnType.Left;
            CrossSection copy = section.Clone();
            for (int i = 0; i < copy.Lanes.Count; i++)
            {
                LaneSpec lane = copy.Lanes[i];
                if (lane.Type != LaneType.Driving || lane.Direction != direction) continue;
                if (lane.Turns != TurnMask.None) return null;
                lane.Turns = i == inner ? ArrowOf(across) : TurnMask.Straight | ArrowOf(near);
                copy.Lanes[i] = lane;
            }

            return copy;
        }

        static TurnMask ArrowOf(TurnType turn) => turn == TurnType.Left ? TurnMask.Left : TurnMask.Right;

        /// <summary>
        /// The road with a turning lane between its two directions, wide enough for a pocket; a median or a turning lane there
        /// that is too narrow is widened. Null for a road one way, one with room already, and one with anything else in its
        /// middle (tram track).
        /// </summary>
        public static CrossSection WithTurningLane(this CrossSection section)
        {
            int before = -1;
            for (int i = 0; i < section.Lanes.Count; i++)
            {
                LaneSpec lane = section.Lanes[i];
                if (lane.Type != LaneType.Driving && lane.Type != LaneType.Bus) continue;
                if (lane.Direction == LaneDirection.Both) return null;
                if (before < 0 || section.Lanes[before].Direction == lane.Direction)
                {
                    before = i;
                    continue;
                }

                CrossSection copy = section.Clone();
                if (i == before + 1)
                {
                    copy.Lanes.Insert(i, new LaneSpec(LaneType.SharedLeftTurn, LaneDirection.Both));
                }
                else
                {
                    LaneSpec middle = section.Lanes[before + 1];
                    if (i != before + 2 || (middle.Type != LaneType.Median && middle.Type != LaneType.SharedLeftTurn) ||
                        middle.Width >= LaneType.Driving.MinWidth() - 1e-3f)
                    {
                        return null;
                    }

                    middle.Width = LaneType.SharedLeftTurn.DefaultWidth();
                    copy.Lanes[before + 1] = middle;
                }

                return copy.Validate().Count == 0 ? copy : null;
            }

            return null;
        }
    }
}
