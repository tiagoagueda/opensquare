using System.Collections.Generic;
using OpenSquare.Commands;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.Presentation.Tools
{
    /// <summary>
    /// The lane controls of the road about to be built (issue #926), set in the lane editor beside
    /// its lanes: its reversible lanes with the player's hours each way, and whether it is taken in
    /// turns with its green each way. When the road tool builds a road it sends them for the pieces
    /// built (<see cref="SendFor"/>), as <see cref="SetLaneControlCommand"/>s after the
    /// <c>BuildRoadCommand</c>, each piece found along the curve drawn and running its way (so a
    /// side road the new one crosses is left alone). They stay for the next road drawn, like the
    /// rest of the chosen road; a change to its strips that moves them clears them.
    /// </summary>
    public static class LaneControlDraft
    {
        /// <summary>Most points along a road the controls are sent for (one every <see cref="PointSpacing"/> metres).</summary>
        const int MaxPoints = 32;
        const float PointSpacing = 20f;

        static readonly SortedDictionary<int, (LaneWindow DrawnWay, LaneWindow OtherWay)> s_Lanes = new SortedDictionary<int, (LaneWindow, LaneWindow)>();
        static string s_Shape;

        /// <summary>The road is one lane taken in turns, with these greens (seconds; along the road as drawn and against it).</summary>
        public static bool Alternating;
        public static int GreenForward = LaneControlRules.GreenSeconds, GreenBackward = LaneControlRules.GreenSeconds;

        /// <summary>What shows the reversible lanes' way.</summary>
        public static ReversibleGear Gear;

        /// <summary>Changes whenever the draft does, so a panel showing it builds itself again.</summary>
        public static int Version { get; private set; }

        public static bool IsEmpty => !Alternating && s_Lanes.Count == 0;

        /// <summary>The reversible lanes by strip of the chosen road, with their hours each way.</summary>
        public static IReadOnlyDictionary<int, (LaneWindow DrawnWay, LaneWindow OtherWay)> Lanes => s_Lanes;

        /// <summary>
        /// Keeps the draft only while it fits <paramref name="section"/>: a change to the strips
        /// (their kinds and ways) clears it, as the strips it names may have moved.
        /// </summary>
        public static void Fit(CrossSection section)
        {
            string shape = Shape(section);
            if (shape == s_Shape) return;
            s_Shape = shape;
            if (IsEmpty) return;
            s_Lanes.Clear();
            Alternating = false;
            Version++;
        }

        public static void SetLane(int strip, LaneWindow drawnWay, LaneWindow otherWay)
        {
            s_Lanes[strip] = (drawnWay, otherWay);
            Alternating = false;
            Version++;
        }

        public static void RemoveLane(int strip)
        {
            if (s_Lanes.Remove(strip)) Version++;
        }

        public static void SetAlternating(bool on, int greenForward, int greenBackward)
        {
            Alternating = on;
            GreenForward = LaneControlRules.GreenOrDefault(greenForward);
            GreenBackward = LaneControlRules.GreenOrDefault(greenBackward);
            if (on) s_Lanes.Clear();
            Version++;
        }

        public static void SetGear(ReversibleGear gear)
        {
            Gear = gear;
            Version++;
        }

        public static void Clear()
        {
            s_Lanes.Clear();
            Alternating = false;
            Version++;
        }

        /// <summary>
        /// Sends the draft for the road just built along <paramref name="curve"/> as
        /// <paramref name="built"/> (the chosen road <paramref name="chosen"/> as built: a tunnel's
        /// may have strips of its own, so lanes are matched by their place among the general lanes).
        /// Nothing when the draft is empty.
        /// </summary>
        public static void SendFor(Bezier3 curve, CrossSection chosen, CrossSection built)
        {
            Fit(chosen);
            if (IsEmpty || built == null) return;
            float length = curve.Length();
            int n = math.clamp((int)math.ceil(length / PointSpacing), 1, MaxPoints);
            var points = new float3[n];
            var directions = new float3[n];
            for (int i = 0; i < n; i++)
            {
                float t = (i + 0.5f) / n;
                points[i] = curve.Position(t);
                directions[i] = curve.Direction(t);
            }

            var also = new float3[n - 1];
            System.Array.Copy(points, 1, also, 0, also.Length);
            if (Alternating)
            {
                CommandQueue.Enqueue(new SetLaneControlCommand(points[0], LaneControlKind.Alternating, -1, Gear, 0, 0, also,
                    greenForward: GreenForward, greenBackward: GreenBackward, directions: directions));
                return;
            }

            foreach (KeyValuePair<int, (LaneWindow DrawnWay, LaneWindow OtherWay)> lane in s_Lanes)
            {
                int strip = Match(chosen, built, lane.Key);
                if (strip < 0) continue;
                (LaneWindow drawnWay, LaneWindow otherWay) = lane.Value;
                CommandQueue.Enqueue(new SetLaneControlCommand(points[0], LaneControlKind.Reversible, strip, Gear, otherWay.From, otherWay.To, also,
                    drawnWay.From, drawnWay.To, directions: directions));
            }
        }

        /// <summary>The strip of <paramref name="built"/> that is the <paramref name="strip"/> of <paramref name="chosen"/>: the same place among the general lanes; -1 when it has none.</summary>
        public static int Match(CrossSection chosen, CrossSection built, int strip)
        {
            if (chosen?.Lanes == null || built?.Lanes == null || strip < 0 || strip >= chosen.Lanes.Count) return -1;
            if (ReferenceEquals(chosen, built)) return strip;
            int nth = -1;
            for (int i = 0; i <= strip; i++)
            {
                if (LaneControlRules.CanReverse(chosen.Lanes[i].Type, chosen.Lanes[i].Direction)) nth++;
            }

            if (nth < 0 || !LaneControlRules.CanReverse(chosen.Lanes[strip].Type, chosen.Lanes[strip].Direction)) return -1;
            for (int i = 0; i < built.Lanes.Count; i++)
            {
                if (!LaneControlRules.CanReverse(built.Lanes[i].Type, built.Lanes[i].Direction)) continue;
                if (nth-- == 0) return i;
            }

            return -1;
        }

        static string Shape(CrossSection section)
        {
            if (section?.Lanes == null) return string.Empty;
            var b = new System.Text.StringBuilder();
            foreach (LaneSpec lane in section.Lanes) b.Append((int)lane.Type).Append(',').Append((int)lane.Direction).Append(';');
            return b.ToString();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            s_Lanes.Clear();
            s_Shape = null;
            Alternating = false;
            GreenForward = GreenBackward = LaneControlRules.GreenSeconds;
            Gear = ReversibleGear.Signals;
            Version = 0;
        }
    }
}
