using System;
using OpenSquare.Core.Localization;

namespace OpenSquare.Core.Notifications
{
    /// <summary>What a notice's fix button does (issue #474).</summary>
    public enum NoticeActionKind : byte
    {
        /// <summary>Opens the manager panel or tool whose id (<c>HudTool.Id</c>) is the target.</summary>
        OpenPanel,

        /// <summary>Opens the lines panel on the line whose number is the target.</summary>
        OpenLine,

        /// <summary>Splits the line whose number is the target in two until its way is repaired (#1816).</summary>
        SplitLine,
    }

    /// <summary>
    /// One button a notice offers beside "Go to": the fix an advisor proposes
    /// (issues #474 and #475). Plain data, the same on every machine, so it is
    /// kept Unity-free for the advisors and the toast queue. Not saved with the
    /// timeline: a notice read back from a save has "Go to" only.
    /// </summary>
    public readonly struct NoticeAction
    {
        public readonly NoticeActionKind Kind;

        /// <summary>The tool or panel id.</summary>
        public readonly string Target;

        /// <summary>The button's tooltip, in English (marked for translation, translated when shown).</summary>
        public readonly string Label;

        public NoticeAction(NoticeActionKind kind, string target, string label)
        {
            Kind = kind;
            Target = target ?? string.Empty;
            Label = label ?? string.Empty;
        }

        /// <summary>A button that opens the tool or panel with this id.</summary>
        public static NoticeAction Panel(string toolId, string englishLabel) => new NoticeAction(NoticeActionKind.OpenPanel, toolId, englishLabel);

        /// <summary>A button that opens the lines panel on one line.</summary>
        public static NoticeAction Line(int number, string englishLabel) =>
            new NoticeAction(NoticeActionKind.OpenLine, number.ToString(System.Globalization.CultureInfo.InvariantCulture), englishLabel);

        /// <summary>A button that splits a line whose way is cut in two (#1816).</summary>
        public static NoticeAction Split(int number, string englishLabel) =>
            new NoticeAction(NoticeActionKind.SplitLine, number.ToString(System.Globalization.CultureInfo.InvariantCulture), englishLabel);

        public bool IsValid => Target.Length > 0;
    }

    /// <summary>
    /// The fixes an advisor's check proposes as buttons (issue #475), by check
    /// id, so a check need not name panels itself. A check may still give its
    /// own (<see cref="Advisors.Advice.Fixes"/>). Pure.
    /// </summary>
    public static class AdvisorFixes
    {
        static readonly NoticeAction[] None = Array.Empty<NoticeAction>();

        /// <summary>The fixes for a check; none for a check whose cure is on the map.</summary>
        public static NoticeAction[] For(string checkId)
        {
            if (string.IsNullOrEmpty(checkId)) return None;
            if (checkId.Contains(".budget.") || checkId.StartsWith("finance.", StringComparison.Ordinal))
            {
                return new[] { NoticeAction.Panel("economy.budget", Translations.Mark("Open the budget")) };
            }

            switch (checkId)
            {
                case "planning.jobs":
                case "planning.workers":
                case "planning.housing":
                case "planning.empty_homes":
                    return new[] { NoticeAction.Panel("statistics", Translations.Mark("Open the statistics")) };
                case "transport.crowding":
                case "transport.quiet_lines":
                case "transport.fares":
                    return new[] { NoticeAction.Panel("transport.lines.panel", Translations.Mark("Open the lines")) };
            }

            if (checkId.StartsWith("politics.", StringComparison.Ordinal))
            {
                // TRANSLATORS: A name or label in the advisor fixes. Short text: keep the translation short too
                return new[] { NoticeAction.Panel("politics.panel", Translations.Mark("Open politics")) };
            }

            return None;
        }
    }
}
