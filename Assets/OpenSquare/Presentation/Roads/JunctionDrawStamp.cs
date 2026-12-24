using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using Unity.Mathematics;

namespace OpenSquare.Presentation.Roads
{
    /// <summary>
    /// A stamp of what a junction's mesh reads from the lane network (issue #1124): its
    /// control, its arms' rules, the lanes of its arms (paint, arrows, stop and give-way
    /// lines) and its turns (track through it, crossings and their kerb ramps). The lane
    /// network is built anew after every road edit; a junction whose stamp is unchanged is
    /// not drawn again, where before every junction of the map was.
    ///
    /// It reads the lanes' and turns' contents, never their indices in the network, which
    /// shift when a road elsewhere is added or removed. Two different junctions may share
    /// a stamp only by a 64-bit hash collision.
    /// </summary>
    public static class JunctionDrawStamp
    {
        const ulong Seed = 1469598103934665603UL, Prime = 1099511628211UL;

        /// <summary>The stamp of junction <paramref name="junctionIndex"/>; 0 for none (no network, or no such junction).</summary>
        public static ulong Of(LaneNetwork net, int junctionIndex)
        {
            if (net?.Junctions == null || junctionIndex < 0 || junctionIndex >= net.Junctions.Length)
            {
                return 0UL;
            }

            NetJunction junction = net.Junctions[junctionIndex];
            ulong h = Seed;
            Mix(ref h, (int)junction.Control);
            Mix(ref h, junction.ArmCount);
            Mix(ref h, junction.TurnCount);
            for (int a = junction.ArmStart; a < junction.ArmStart + junction.ArmCount && a < net.Arms.Length; a++)
            {
                NetArm arm = net.Arms[a];
                Mix(ref h, (int)arm.Rule);
                Mix(ref h, (int)arm.Class);
                Mix(ref h, arm.AtStart ? 1 : 0);
                Mix(ref h, arm.StopBack); // #1406
                if (net.SegmentLaneStart == null || arm.Segment < 0 || arm.Segment + 1 >= net.SegmentLaneStart.Length)
                {
                    Mix(ref h, -1);
                    continue;
                }

                for (int i = net.SegmentLaneStart[arm.Segment]; i < net.SegmentLaneStart[arm.Segment + 1] && i < net.Lanes.Length; i++)
                {
                    NetLane lane = net.Lanes[i];
                    Mix(ref h, lane.Index);
                    Mix(ref h, (int)lane.Type);
                    Mix(ref h, (int)lane.Direction);
                    Mix(ref h, (int)lane.Surface);
                    Mix(ref h, (int)lane.Turns);
                    Mix(ref h, (int)lane.Change); // a banned lane change is a solid line (#1139)
                    Mix(ref h, lane.SpeedLimit); // the dash follows the limit
                    Mix(ref h, lane.GaugeMm);
                    Mix(ref h, (lane.ToJunction == junctionIndex ? 1 : 0) + (lane.FromJunction == junctionIndex ? 2 : 0));
                    // Between two roundabouts a short link has no give-way line (#1625): the junction behind it counts there.
                    if (junction.Control == IntersectionControl.Roundabout && lane.ToJunction == junctionIndex) Mix(ref h, ApproachLines.ComesFromRing(net, lane) ? 1 : 0);
                    Mix(ref h, lane.Width);
                    Mix(ref h, lane.Length);
                    Mix(ref h, lane.Curve);
                }

                // Whether a crossing leaves from this arm (the stop line stands back for it).
                bool crossing = false;
                for (int t = junction.TurnStart; t < junction.TurnStart + junction.TurnCount && t < net.Turns.Length; t++)
                {
                    NetTurn turn = net.Turns[t];
                    crossing |= turn.Type.IsCrossing() && turn.From >= 0 && turn.From < net.Lanes.Length && net.Lanes[turn.From].Segment == arm.Segment;
                }

                Mix(ref h, crossing ? 1 : 0);
            }

            for (int t = junction.TurnStart; t < junction.TurnStart + junction.TurnCount && t < net.Turns.Length; t++)
            {
                NetTurn turn = net.Turns[t];
                Mix(ref h, (int)turn.Type);
                Mix(ref h, turn.SwitchSize);
                Mix(ref h, turn.Diverging ? 1 : 0);
                Mix(ref h, turn.Length);
                Mix(ref h, turn.Curve);
                MixLane(ref h, net, turn.From);
                if (turn.From >= 0 && turn.From < net.Lanes.Length) Mix(ref h, net.Lanes[turn.From].Index); // the arrow shows where each lane really goes (#1406)
                MixLane(ref h, net, turn.To);
            }

            return h == 0UL ? 1UL : h;
        }

        static void MixLane(ref ulong h, LaneNetwork net, int lane)
        {
            if (lane < 0 || lane >= net.Lanes.Length)
            {
                Mix(ref h, -1);
                return;
            }

            NetLane l = net.Lanes[lane];
            Mix(ref h, (int)l.Type);
            Mix(ref h, l.GaugeMm);
            Mix(ref h, l.Width);
        }

        static void Mix(ref ulong h, int value)
        {
            unchecked
            {
                h = (h ^ (uint)value) * Prime;
            }
        }

        static void Mix(ref ulong h, float value) => Mix(ref h, math.asint(value));

        static void Mix(ref ulong h, float3 p)
        {
            Mix(ref h, p.x);
            Mix(ref h, p.y);
            Mix(ref h, p.z);
        }

        static void Mix(ref ulong h, in Bezier3 curve)
        {
            Mix(ref h, curve.A);
            Mix(ref h, curve.B);
            Mix(ref h, curve.C);
            Mix(ref h, curve.D);
        }
    }
}
