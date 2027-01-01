using System;
using System.Collections.Concurrent;
using System.Reflection;

namespace OpenSquare.Core.Notifications
{
    /// <summary>
    /// The short message shown by the pointer (issue #632): why the game
    /// refused what the player just did. One at a time, the newest; a few
    /// seconds, longer for a longer text; the same text again (a brush held
    /// over ground it may not paint) only starts its time over. Pure: the
    /// caller gives the clock, in real seconds.
    /// </summary>
    public sealed class CursorMessage
    {
        public const double MinSeconds = 3.5;
        public const double MaxSeconds = 8.0;

        /// <summary>Reading time a character adds past a short line.</summary>
        const double SecondsPerCharacter = 0.055;

        string m_Text;
        double m_Until;

        /// <summary>How long a text stays up.</summary>
        public static double SecondsFor(string text) =>
            Math.Max(MinSeconds, Math.Min(MaxSeconds, (text?.Length ?? 0) * SecondsPerCharacter));

        public void Show(string text, double now)
        {
            if (string.IsNullOrEmpty(text))
            {
                return;
            }

            m_Text = text;
            m_Until = now + SecondsFor(text);
        }

        /// <summary>The message to show at <paramref name="now"/>, or null.</summary>
        public string TextAt(double now)
        {
            if (m_Text != null && now >= m_Until)
            {
                m_Text = null;
            }

            return m_Text;
        }

        public void Clear() => m_Text = null;
    }

    /// <summary>
    /// A command that may be done in part, or do nothing without a reason (#1931): it says so itself. Worked out from
    /// its results, so never a field: nothing of it is saved or sent.
    /// </summary>
    public interface ICommandOutcome
    {
        /// <summary>Whether it changed anything, once applied: then it sounds done, even when it also says why part of it was refused.</summary>
        bool DidSomething { get; }
    }

    /// <summary>
    /// Reads why a command was refused, after it applied. A command says so in
    /// a public string property it sets itself, named <c>Reason</c>,
    /// <c>Refusal</c> or <c>Error</c> (English, marked for translation, or
    /// already translated); null when nothing stopped it. A new command gets
    /// its refusal shown at the pointer by having such a property.
    /// </summary>
    public static class CommandRefusalText
    {
        static readonly string[] s_Names = { "Reason", "Refusal", "Error" };
        static readonly ConcurrentDictionary<Type, PropertyInfo[]> s_ByType = new ConcurrentDictionary<Type, PropertyInfo[]>();

        /// <summary>The first of the command's refusal properties that says something, or null.</summary>
        public static string Of(object command)
        {
            if (command == null)
            {
                return null;
            }

            foreach (PropertyInfo property in s_ByType.GetOrAdd(command.GetType(), Find))
            {
                if (property.GetValue(command) is string text && text.Length > 0)
                {
                    return text;
                }
            }

            return null;
        }

        /// <summary>Whether an applied command did anything: as it says itself (<see cref="ICommandOutcome"/>), else when it has no reason why not.</summary>
        public static bool DidSomething(object command) => command is ICommandOutcome outcome ? outcome.DidSomething : Of(command) == null;

        /// <summary>
        /// Whether a command's reason (English) says that its wish was sent for approval: no refusal, so no error
        /// sound, and nothing is built yet, so no sound of a finished build either (#1931).
        /// </summary>
        public static bool IsProposal(string reason) => reason != null && reason.StartsWith("Proposed:", StringComparison.Ordinal);

        static PropertyInfo[] Find(Type type)
        {
            var found = new System.Collections.Generic.List<PropertyInfo>();
            foreach (string name in s_Names)
            {
                PropertyInfo p = type.GetProperty(name, BindingFlags.Public | BindingFlags.Instance);
                // A result the command writes, never an input: its setter is not public.
                if (p != null && p.PropertyType == typeof(string) && p.GetGetMethod() != null && p.CanWrite && p.GetSetMethod() == null)
                {
                    found.Add(p);
                }
            }

            return found.ToArray();
        }
    }
}
