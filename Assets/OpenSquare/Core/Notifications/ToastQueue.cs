using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Notifications
{
    /// <summary>
    /// What makes a notice a toast (issue #474): only what needs the player
    /// now. Routine news (Info, Notable) goes straight to the feed; a
    /// warning or a critical notice is a toast unless the player's
    /// importance filter hides it, its advisor is muted or its alert is
    /// snoozed. Pure.
    /// </summary>
    public static class ToastRules
    {
        /// <summary>The least important a notice may be to interrupt the player.</summary>
        public const Importance Minimum = Importance.Warning;

        public static bool IsUrgent(Importance importance, Importance playerMinimum, bool muted, bool snoozed) =>
            importance >= Minimum && importance >= playerMinimum && !muted && !snoozed;
    }

    /// <summary>One toast: a notice or a short message, with how many said the same.</summary>
    public sealed class Toast
    {
        /// <summary>What makes two toasts the same one: they are grouped, with a count.</summary>
        public string Key;

        /// <summary>Id of the notification it came from (0 for a plain message), so "Go to" and the fixes can be found.</summary>
        public long NotificationId;

        public Importance Importance;
        public NotificationArea Area;

        /// <summary>The advisor that spoke ("advisor.finance"), empty for anything else; its picture is <c>advisor:finance</c>.</summary>
        public string Source = string.Empty;

        public string Title = string.Empty;
        public string Body = string.Empty;
        public bool HasLocation;
        public NoticeAction[] Actions = Array.Empty<NoticeAction>();

        /// <summary>How many times it happened while it was up or waiting.</summary>
        public int Count = 1;

        /// <summary>When it goes, in the caller's real seconds.</summary>
        public double Until;

        /// <summary>Kept up while the pointer is on it.</summary>
        public bool Held;
    }

    /// <summary>
    /// The toasts on screen and those waiting (issues #473, #474): at most
    /// <see cref="MaxShown"/> are up at once; the rest wait in order, graver
    /// first, and everything stays in the notifications feed whatever happens
    /// here. A notice that says the same as one up or waiting only raises its
    /// count and its time. The caller gives the clock (real seconds). Pure.
    /// </summary>
    public sealed class ToastQueue
    {
        public const int MaxShown = 3;

        /// <summary>The most that wait; a flood drops the oldest and mildest of them (they are all in the feed).</summary>
        public const int MaxWaiting = 12;

        public const double MinSeconds = 4.0;
        public const double MaxSeconds = 15.0;
        const double SecondsPerCharacter = 0.055;

        readonly List<Toast> m_Shown = new List<Toast>();
        readonly List<Toast> m_Waiting = new List<Toast>();

        public IReadOnlyList<Toast> Shown => m_Shown;

        /// <summary>How many wait for room; the feed holds them all.</summary>
        public int Waiting => m_Waiting.Count;

        /// <summary>Changes whenever the toasts on screen change, so a view knows to draw again.</summary>
        public int Version { get; private set; }

        /// <summary>How long a toast stays: longer for a graver one and for more words.</summary>
        public static double SecondsFor(Importance importance, string title, string body)
        {
            double words = ((title?.Length ?? 0) + (body?.Length ?? 0)) * SecondsPerCharacter;
            double floor = importance >= Importance.Critical ? 9.0 : importance >= Importance.Warning ? 6.0 : MinSeconds;
            return Math.Max(floor, Math.Min(MaxSeconds, words));
        }

        /// <summary>Adds a toast; one that says the same as one up or waiting is merged into it.</summary>
        public void Add(Toast toast, double now)
        {
            if (toast == null) return;
            toast.Until = now + SecondsFor(toast.Importance, toast.Title, toast.Body);
            foreach (Toast t in m_Shown)
            {
                if (t.Key == toast.Key)
                {
                    Merge(t, toast);
                    Version++;
                    return;
                }
            }

            foreach (Toast t in m_Waiting)
            {
                if (t.Key == toast.Key)
                {
                    Merge(t, toast);
                    return;
                }
            }

            if (m_Shown.Count < MaxShown)
            {
                m_Shown.Add(toast);
                Version++;
                return;
            }

            // Graver first, then in order of arrival.
            int at = m_Waiting.Count;
            while (at > 0 && m_Waiting[at - 1].Importance < toast.Importance) at--;
            m_Waiting.Insert(at, toast);
            if (m_Waiting.Count > MaxWaiting)
            {
                // The last is the mildest, and the newest of those.
                m_Waiting.RemoveAt(m_Waiting.Count - 1);
            }
        }

        static void Merge(Toast into, Toast again)
        {
            into.Count += again.Count;
            into.Until = Math.Max(into.Until, again.Until);
            into.NotificationId = again.NotificationId;
            into.HasLocation = again.HasLocation;
            into.Title = again.Title;
            into.Body = again.Body;
            if (again.Actions.Length > 0) into.Actions = again.Actions;
        }

        /// <summary>Takes down what has had its time (not what the pointer holds) and puts the next waiting ones up. True when what is shown changed.</summary>
        public bool Update(double now)
        {
            bool changed = false;
            for (int i = m_Shown.Count - 1; i >= 0; i--)
            {
                Toast t = m_Shown[i];
                if (t.Held)
                {
                    // Reading it: the time starts again when the pointer leaves.
                    t.Until = Math.Max(t.Until, now + 2.0);
                }
                else if (now >= t.Until)
                {
                    m_Shown.RemoveAt(i);
                    changed = true;
                }
            }

            while (m_Shown.Count < MaxShown && m_Waiting.Count > 0)
            {
                Toast next = m_Waiting[0];
                m_Waiting.RemoveAt(0);
                next.Until = now + SecondsFor(next.Importance, next.Title, next.Body);
                m_Shown.Add(next);
                changed = true;
            }

            if (changed) Version++;
            return changed;
        }

        /// <summary>The player closed one: the next waiting takes its place at the next <see cref="Update"/>.</summary>
        public bool Dismiss(Toast toast)
        {
            if (!m_Shown.Remove(toast)) return false;
            Version++;
            return true;
        }

        /// <summary>Clears everything (a new game).</summary>
        public void Clear()
        {
            if (m_Shown.Count == 0 && m_Waiting.Count == 0) return;
            m_Shown.Clear();
            m_Waiting.Clear();
            Version++;
        }
    }
}
