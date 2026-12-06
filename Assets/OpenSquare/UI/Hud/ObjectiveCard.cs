using System;
using System.Collections.Generic;

namespace OpenSquare.UI
{
    /// <summary>Where a scenario objective stands.</summary>
    public enum ObjectiveState
    {
        /// <summary>Not met yet, and its deadline (if any) has not passed.</summary>
        Open,

        /// <summary>Met.</summary>
        Met,

        /// <summary>Missed its deadline.</summary>
        Failed,
    }

    /// <summary>What the objectives card shows for one objective.</summary>
    public struct ObjectiveLine
    {
        public string Id;
        public string Text;
        public bool Optional;
        public ObjectiveState State;

        /// <summary>Calendar time it must be met by, or long.MaxValue for no deadline.</summary>
        public long DeadlineMs;

        public bool HasDeadline => DeadlineMs != long.MaxValue;
    }

    /// <summary>
    /// The scenario objectives as the tutorial-slot card lists them (issue
    /// #477, docs/UI.md "Tutorial card"): what is left first, required before
    /// optional, then what is done. Unity-free, tested by
    /// <c>ObjectiveCardTests</c>; the card (<c>NextGoalsHud</c>) only draws it.
    /// </summary>
    public static class ObjectiveCard
    {
        /// <summary>The most objectives the card lists before saying "and n more".</summary>
        public const int Shown = 5;

        /// <summary>The lines in the order the card lists them: open (required, then optional, by deadline), then met, then missed.</summary>
        public static List<ObjectiveLine> Order(IEnumerable<ObjectiveLine> lines)
        {
            var list = new List<ObjectiveLine>(lines);
            // A stable sort: objectives that tie keep the scenario's order.
            var indexed = new List<KeyValuePair<int, ObjectiveLine>>();
            for (int i = 0; i < list.Count; i++) indexed.Add(new KeyValuePair<int, ObjectiveLine>(i, list[i]));
            indexed.Sort((a, b) =>
            {
                int c = Rank(a.Value).CompareTo(Rank(b.Value));
                if (c == 0 && a.Value.State == ObjectiveState.Open) c = a.Value.DeadlineMs.CompareTo(b.Value.DeadlineMs);
                return c != 0 ? c : a.Key.CompareTo(b.Key);
            });
            return indexed.ConvertAll(p => p.Value);
        }

        static int Rank(ObjectiveLine l)
        {
            switch (l.State)
            {
                case ObjectiveState.Open: return l.Optional ? 1 : 0;
                case ObjectiveState.Met: return 2;
                default: return 3;
            }
        }

        /// <summary>The state of an objective from the rules' record: true met, false failed, null open.</summary>
        public static ObjectiveState StateOf(bool? settledAsFailed) =>
            settledAsFailed == null ? ObjectiveState.Open : settledAsFailed.Value ? ObjectiveState.Failed : ObjectiveState.Met;

        /// <summary>How many of the objectives that decide the scenario (not optional) are met, and how many there are.</summary>
        public static (int met, int required) Progress(IEnumerable<ObjectiveLine> lines)
        {
            int met = 0, required = 0;
            foreach (ObjectiveLine l in lines)
            {
                if (l.Optional) continue;
                required++;
                if (l.State == ObjectiveState.Met) met++;
            }

            return (met, required);
        }

        /// <summary>Whole days left to an open objective's deadline (0 on the day), or null without a deadline or once it is settled.</summary>
        public static int? DaysLeft(ObjectiveLine line, long nowMs, long msPerDay)
        {
            if (line.State != ObjectiveState.Open || !line.HasDeadline || msPerDay <= 0) return null;
            long left = line.DeadlineMs - nowMs;
            return left <= 0 ? 0 : (int)Math.Min(int.MaxValue, left / msPerDay);
        }
    }
}
