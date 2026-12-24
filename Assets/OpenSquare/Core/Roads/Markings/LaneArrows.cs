using OpenSquare.Core.Roads.Lanes;

namespace OpenSquare.Core.Roads.Markings
{
    /// <summary>
    /// Which arrow a lane gets (issue #1406): the turns traffic can really make out of it, after the player's lane
    /// connections, turn bans and pockets, not only those its cross-section is marked for. Pure.
    /// </summary>
    public static class LaneArrows
    {
        const TurnMask Ahead = TurnMask.Straight | TurnMask.SlightLeft | TurnMask.SlightRight;

        /// <summary>
        /// The arrow of a lane at the junction it ends at: none for a lane that is not marked and may go every way
        /// its road's lanes may. Where only two roads meet there is nothing to turn into, so the marks stay as set.
        /// </summary>
        public static TurnMask Of(LaneNetwork net, int laneIndex)
        {
            NetLane lane = net.Lanes[laneIndex];
            if (lane.ToJunction < 0 || lane.ToJunction >= net.Junctions.Length) return TurnMask.None;
            NetJunction junction = net.Junctions[lane.ToJunction];
            if (junction.ArmCount <= 2) return lane.Turns;

            TurnMask real = TurnMask.None, offered = TurnMask.None;
            int straightTo = -1;
            bool forked = false;
            for (int t = junction.TurnStart; t < junction.TurnStart + junction.TurnCount && t < net.Turns.Length; t++)
            {
                NetTurn turn = net.Turns[t];
                if (turn.Type.IsPedestrian() || turn.From < 0 || turn.From >= net.Lanes.Length) continue;
                NetLane from = net.Lanes[turn.From];
                if (from.Segment != lane.Segment || !JunctionMarkingRules.IsPaintedLane(from.Type, from.Surface)) continue;
                TurnMask way = Way(turn.Type);
                offered |= way;
                if (turn.From != laneIndex) continue;
                real |= way;
                if (way != TurnMask.Straight || turn.To < 0 || turn.To >= net.Lanes.Length) continue;
                int to = net.Lanes[turn.To].Segment;
                forked |= straightTo >= 0 && straightTo != to;
                straightTo = to;
            }

            return Arrow(lane.Turns, real, offered, forked);
        }

        /// <summary>
        /// The arrow from what a lane is marked for, the ways out of it (<paramref name="real"/>: straight, left, right, U-turn)
        /// and out of all its road's lanes, and whether straight on goes to two roads or more.
        /// </summary>
        public static TurnMask Arrow(TurnMask marked, TurnMask real, TurnMask offered, bool forked)
        {
            real &= ~TurnMask.UTurn;
            offered &= ~TurnMask.UTurn;
            if (real == TurnMask.None) return TurnMask.None;
            if (marked == TurnMask.None) return real == offered ? TurnMask.None : real;

            TurnMask arrow = TurnMask.None;
            if ((real & TurnMask.Straight) != 0)
            {
                // The slight bits say which of two ways ahead: only they tell a fork's lanes apart.
                TurnMask ahead = marked & Ahead;
                arrow |= ahead == TurnMask.None ? TurnMask.Straight : (ahead & TurnMask.Straight) != 0 && !forked ? TurnMask.Straight : ahead;
            }

            if ((real & TurnMask.Left) != 0) arrow |= Side(marked, TurnMask.Left, TurnMask.SlightLeft);
            if ((real & TurnMask.Right) != 0) arrow |= Side(marked, TurnMask.Right, TurnMask.SlightRight);
            return arrow;
        }

        static TurnMask Side(TurnMask marked, TurnMask full, TurnMask slight) => (marked & full) == 0 && (marked & slight) != 0 ? slight : full;

        static TurnMask Way(TurnType type) => type switch
        {
            TurnType.Straight => TurnMask.Straight,
            TurnType.Left => TurnMask.Left,
            TurnType.Right => TurnMask.Right,
            TurnType.UTurn => TurnMask.UTurn,
            _ => TurnMask.None,
        };
    }
}
