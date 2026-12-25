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
