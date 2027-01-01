using System.Collections.Generic;
using OpenSquare.Core.Roads.Lanes;
using Unity.Entities;

namespace OpenSquare.Core.Roads
{
    /// <summary>
    /// A road that was split, as one junction at its end sees it (#1626): the road that is gone
    /// and the pieces that took its place there. Pieces keep the road's direction and its lanes.
    /// </summary>
    public struct SplitRoad
    {
        /// <summary>The road that was split.</summary>
        public Entity Road;

        /// <summary>The piece that starts at this junction, as the road did; <see cref="Entity.Null"/> when the road did not start here.</summary>
        public Entity AtStart;

        /// <summary>The piece that ends at this junction, as the road did; <see cref="Entity.Null"/> when the road did not end here.</summary>
        public Entity AtEnd;

        /// <summary>
        /// Which way each lane of the road runs, by its index in the cross-section; both ways for one
        /// that can be reversed. Only for a road with both ends at this junction, whose lanes tell
        /// which piece a rule is about; null for any other.
        /// </summary>
        public IReadOnlyList<LaneDirection> Lanes;
    }

    /// <summary>
    /// A road that was laid again, as one junction at its end sees it (#1653): the road that is gone and
    /// the one that took its place there. Unlike a split's piece, the new road may run the other way round
    /// and have other lanes.
    /// </summary>
    public struct RelaidRoad
    {
        /// <summary>The road that is gone.</summary>
        public Entity Road;

        /// <summary>The road in its place at this junction; <see cref="Entity.Null"/> when there is none, and what was set for it goes.</summary>
        public Entity Piece;

        /// <summary>Each of the road's lanes on the new one, by index (<see cref="JunctionCarryOver.LanesOnto"/>); null when they are the same.</summary>
        public IReadOnlyList<int> Lanes;
    }

    /// <summary>
    /// Keeps what the player set at a junction when one of its roads is split further along (#1626):
    /// the settings name the road by its entity, so they are handed to the piece that still meets the
    /// junction. A road with both ends at the junction (a loop) becomes two roads there: a setting goes
    /// to the piece its lane is on, or to both where it is about the whole road. Plain and
    /// deterministic: settings keep their order, and copies come straight after the first.
    /// </summary>
    public static class JunctionCarryOver
    {
        /// <summary>Right of way, crossing, turn on red and stop line. Returns whether anything changed.</summary>
        public static bool Arms(List<JunctionArmSetting> arms, in SplitRoad split)
        {
            Entity first = First(split), second = Second(split);
            if (first == Entity.Null) return false;
            bool changed = false;
            for (int i = 0; i < arms.Count; i++)
            {
                JunctionArmSetting arm = arms[i];
                if (arm.Segment != split.Road) continue;
                arm.Segment = first;
                arms[i] = arm;
                changed = true;
                if (second == Entity.Null) continue;
                arm.Segment = second;
                arms.Insert(++i, arm);
            }

            return changed;
        }

        /// <summary>
        /// Lane connections and turn bans. Returns whether anything changed. Never makes more rules than
        /// <see cref="LaneConnections.MaxRules"/>: a loop's copies past that are left out.
        /// </summary>
        public static bool LaneRules(List<JunctionLaneRule> rules, in SplitRoad split)
        {
            if (First(split) == Entity.Null) return false;
            bool changed = false;
            var from = new List<Entity>(2);
            var to = new List<Entity>(2);
            for (int i = 0; i < rules.Count; i++)
            {
                JunctionLaneRule rule = rules[i];
                if (rule.FromSegment != split.Road && rule.ToSegment != split.Road) continue;

                // Lanes come in where they run to, and go out where they run from.
                Pieces(rule.FromSegment, rule.FromLane, LaneDirection.Forward, split, from);
                Pieces(rule.ToSegment, rule.ToLane, LaneDirection.Backward, split, to);
                changed = true;
                bool placed = false;
                foreach (Entity f in from)
                {
                    foreach (Entity t in to)
                    {
                        if (placed && rules.Count >= LaneConnections.MaxRules) continue;
                        rule.FromSegment = f;
                        rule.ToSegment = t;
                        if (placed) rules.Insert(++i, rule);
                        else rules[i] = rule;
                        placed = true;
                    }
                }

                if (!placed) rules.RemoveAt(i--); // its lane left with the loop's other end
            }

            return changed;
        }

        /// <summary>The movements of the player's signal stages. Returns whether anything changed.</summary>
        public static bool StageMovements(List<JunctionStageMovement> movements, in SplitRoad split)
        {
            Entity first = First(split);
            if (first == Entity.Null) return false;
            bool changed = false;
            var from = new List<Entity>(2);
            var to = new List<Entity>(2);
            for (int i = 0; i < movements.Count; i++)
            {
                JunctionStageMovement movement = movements[i];
                if (movement.From != split.Road && movement.To != split.Road) continue;
                Pieces(movement.From, JunctionLaneRule.AnyLane, LaneDirection.Both, split, from);
                Pieces(movement.To, JunctionLaneRule.AnyLane, LaneDirection.Both, split, to);
                changed = true;
                bool placed = false;
                foreach (Entity f in from)
                {
                    foreach (Entity t in to)
                    {
                        if (movement.Crossing && f != t) continue; // a crossing is over one road
                        movement.From = f;
                        movement.To = t;
                        if (placed) movements.Insert(++i, movement);
                        else movements[i] = movement;
                        placed = true;
                    }
                }
            }

            return changed;
        }

        /// <summary>A lane with none in its place (<see cref="LanesOnto"/>).</summary>
        public const int NoLane = -1;

        /// <summary>
        /// Where each lane of a road is on the one laid in its place (#1653): the same one, counted among the
        /// lanes of its type that run the same way from the left (or <paramref name="fromRight"/>), or
        /// <see cref="NoLane"/>. <paramref name="turned"/> when the new road runs the other way round, so
        /// its cross-section is seen from its other end.
        /// </summary>
        public static int[] LanesOnto(CrossSection was, CrossSection now, bool turned, bool fromRight = false)
        {
            var onto = new int[was.Lanes.Count];
            for (int i = 0; i < onto.Length; i++)
            {
                LaneSpec lane = was.Lanes[i];
                int before = 0;
                for (int k = fromRight ? onto.Length - 1 : 0; k != i; k += fromRight ? -1 : 1)
                {
                    if (was.Lanes[k].Type == lane.Type && was.Lanes[k].Direction == lane.Direction) before++;
                }

                LaneDirection way = !turned || lane.Direction == LaneDirection.Both ? lane.Direction
                    : lane.Direction == LaneDirection.Forward ? LaneDirection.Backward : LaneDirection.Forward;
                bool back = fromRight != turned;
                onto[i] = NoLane;
                for (int n = 0; n < now.Lanes.Count && onto[i] == NoLane; n++)
                {
                    int k = back ? now.Lanes.Count - 1 - n : n;
                    if (now.Lanes[k].Type == lane.Type && now.Lanes[k].Direction == way && before-- == 0) onto[i] = k;
                }
            }

            return onto;
        }

        /// <summary>
        /// Right of way, crossing, turn on red and stop line once roads were laid again (#1653), in order, those of a
        /// road with nothing in its place left out. <paramref name="kept"/>, when given, is set for each one that stays.
        /// </summary>
        public static List<JunctionArmSetting> ArmsOnto(IReadOnlyList<JunctionArmSetting> arms, IReadOnlyList<RelaidRoad> relaid, bool[] kept = null)
        {
            var result = new List<JunctionArmSetting>(arms.Count);
            for (int i = 0; i < arms.Count; i++)
            {
                JunctionArmSetting arm = arms[i];
                if (!Onto(ref arm.Segment, relaid, out _)) continue;
                result.Add(arm);
                if (kept != null) kept[i] = true;
            }

            return result;
        }

        /// <summary>Lane connections and turn bans once roads were laid again, as <see cref="ArmsOnto"/>; one for a lane that is gone is left out too.</summary>
        public static List<JunctionLaneRule> LaneRulesOnto(IReadOnlyList<JunctionLaneRule> rules, IReadOnlyList<RelaidRoad> relaid, bool[] kept = null)
        {
            var result = new List<JunctionLaneRule>(rules.Count);
            for (int i = 0; i < rules.Count; i++)
            {
                JunctionLaneRule rule = rules[i];
                if (!Onto(ref rule.FromSegment, relaid, out IReadOnlyList<int> from) || !Onto(ref rule.ToSegment, relaid, out IReadOnlyList<int> to) ||
                    !Onto(ref rule.FromLane, from) || !Onto(ref rule.ToLane, to)) continue;
                result.Add(rule);
                if (kept != null) kept[i] = true;
            }

            return result;
        }

        /// <summary>The movements of the player's signal stages once roads were laid again, as <see cref="ArmsOnto"/>.</summary>
        public static List<JunctionStageMovement> StageMovementsOnto(IReadOnlyList<JunctionStageMovement> movements, IReadOnlyList<RelaidRoad> relaid, bool[] kept = null)
        {
            var result = new List<JunctionStageMovement>(movements.Count);
            for (int i = 0; i < movements.Count; i++)
            {
                JunctionStageMovement movement = movements[i];
                if (!Onto(ref movement.From, relaid, out _) || !Onto(ref movement.To, relaid, out _)) continue;
                result.Add(movement);
                if (kept != null) kept[i] = true;
            }

            return result;
        }

        /// <summary>The road now meant by <paramref name="road"/>, itself when it was not laid again; false when nothing is in its place.</summary>
        static bool Onto(ref Entity road, IReadOnlyList<RelaidRoad> relaid, out IReadOnlyList<int> lanes)
        {
            lanes = null;
            if (road == Entity.Null) return true; // any road
            for (int i = 0; i < relaid.Count; i++)
            {
                if (relaid[i].Road != road) continue;
                road = relaid[i].Piece;
                lanes = relaid[i].Lanes;
                return road != Entity.Null;
            }

            return true;
        }

        static bool Onto(ref byte lane, IReadOnlyList<int> lanes)
        {
            if (lane == JunctionLaneRule.AnyLane || lanes == null) return true;
            int now = lane < lanes.Count ? lanes[lane] : NoLane;
            if (now == NoLane) return false;
            lane = (byte)now;
            return true;
        }

        static Entity First(in SplitRoad split) => split.AtStart != Entity.Null ? split.AtStart : split.AtEnd;

        /// <summary>The second piece at the junction, for a loop; null when there is one only.</summary>
        static Entity Second(in SplitRoad split) =>
            split.AtStart != Entity.Null && split.AtEnd != split.AtStart ? split.AtEnd : Entity.Null;

        /// <summary>
        /// The roads now meant by one end of a rule: <paramref name="road"/> itself when it is not the one
        /// split, else its piece here, or for a loop the piece the lane is on: at the road's end when the
        /// lane runs <paramref name="endsHere"/>, at its start when it runs the other way, both when that
        /// is not known or the rule is for any lane. None when that end of a loop was taken away.
        /// </summary>
        static void Pieces(Entity road, byte lane, LaneDirection endsHere, in SplitRoad split, List<Entity> pieces)
        {
            pieces.Clear();
            if (road != split.Road)
            {
                pieces.Add(road);
                return;
            }

            LaneDirection runs = lane != JunctionLaneRule.AnyLane && split.Lanes != null && lane < split.Lanes.Count
                ? split.Lanes[lane]
                : LaneDirection.Both;
            if (runs != LaneDirection.Both)
            {
                Entity piece = runs == endsHere ? split.AtEnd : split.AtStart;
                if (piece != Entity.Null) pieces.Add(piece);
                return;
            }

            Entity second = Second(split);
            pieces.Add(First(split));
            if (second != Entity.Null) pieces.Add(second);
        }
    }
}
