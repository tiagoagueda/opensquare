using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Dock
{
    /// <summary>How the options card draws a row of a tool's options (issue #462).</summary>
    public enum DockOptionKind
    {
        /// <summary>One of several, the one in use lit (road presets, vertical modes): its name beside the row.</summary>
        Choice,

        /// <summary>Less, the value, more (brush size, spacing): the value's name beside it.</summary>
        Stepper,

        /// <summary>One switch, on or off (face the road).</summary>
        Toggle,

        /// <summary>Buttons that do something once (turn 15°).</summary>
        Action,

        /// <summary>A value shown, nothing to click.</summary>
        Readout,
    }

    /// <summary>What an option of a row is, for <see cref="DockTray.KindOf"/>: whether it is clicked, lit when in use, and shows a value.</summary>
    public readonly struct DockOptionShape
    {
        public readonly bool Clicked;
        public readonly bool Lit;
        public readonly bool Valued;

        public DockOptionShape(bool clicked, bool lit, bool valued)
        {
            Clicked = clicked;
            Lit = lit;
            Valued = valued;
        }
    }

    /// <summary>
    /// The build dock's tray (issues #460, #462), Unity-free so it is tested
    /// in .NET (<c>DockTrayTests</c>): the order of a tab's tiles (the
    /// player's favourites, then what they used last, then the rest), the
    /// list of what was used last, which option rows are tiles rather than
    /// settings, how the options card draws a row, and the key a name ends with.
    /// </summary>
    public static class DockTray
    {
        /// <summary>The tools remembered as used last, newest first.</summary>
        public const int MaxRecent = 12;

        /// <summary>How many of those a tab puts first, after its favourites.</summary>
        public const int RecentFirst = 4;

        /// <summary>The option rows the card shows before "More"; the rest are rarer.</summary>
        public const int CardRows = 3;

        /// <summary>
        /// <paramref name="ids"/> in the tray's order: those among the
        /// <paramref name="favourites"/>, in the order pinned; then up to
        /// <see cref="RecentFirst"/> among the <paramref name="recent"/>,
        /// newest first; then the rest as given. Each id once.
        /// </summary>
        public static List<string> Order(IReadOnlyList<string> ids, IReadOnlyList<string> favourites, IReadOnlyList<string> recent)
        {
            var result = new List<string>(ids?.Count ?? 0);
            if (ids == null) return result;
            var present = new HashSet<string>(ids, StringComparer.Ordinal);
            var taken = new HashSet<string>(StringComparer.Ordinal);
            if (favourites != null)
            {
                foreach (string id in favourites)
                {
                    if (id != null && present.Contains(id) && taken.Add(id)) result.Add(id);
                }
            }

            if (recent != null)
            {
                int put = 0;
                foreach (string id in recent)
                {
                    if (put >= RecentFirst) break;
                    if (id != null && present.Contains(id) && taken.Add(id))
                    {
                        result.Add(id);
                        put++;
                    }
                }
            }

            foreach (string id in ids)
            {
                if (id != null && taken.Add(id)) result.Add(id);
            }

            return result;
        }

        /// <summary>A list as read from the settings file: no blanks, no repeats, no more than <see cref="MaxRecent"/>.</summary>
        public static string[] Clean(IEnumerable<string> recent)
        {
            var kept = new List<string>();
            if (recent != null)
            {
                foreach (string id in recent)
                {
                    if (kept.Count < MaxRecent && !string.IsNullOrEmpty(id) && !kept.Contains(id)) kept.Add(id);
                }
            }

            return kept.ToArray();
        }

        /// <summary>Puts <paramref name="id"/> first among the used last. False when it already was (nothing to save).</summary>
        public static bool Used(ref string[] recent, string id)
        {
            if (string.IsNullOrEmpty(id)) return false;
            recent ??= Array.Empty<string>();
            if (recent.Length > 0 && recent[0] == id) return false;
            var list = new List<string>(recent.Length + 1) { id };
            foreach (string other in recent)
            {
                if (other != id && list.Count < MaxRecent) list.Add(other);
            }

            recent = list.ToArray();
            return true;
        }

        /// <summary>
        /// Whether a row of options picks what to build, so its options are
        /// tiles in the tray rather than settings in the card: road and track
        /// presets, props, a service category's buildings, parallel templates,
        /// rail packages, blueprints (#688).
        /// </summary>
        public static bool IsTileRow(string row) =>
            row is "presets" or "assets" or "templates" or "rail-packages" or "blueprints"
            || (row != null && row.StartsWith("category.", StringComparison.Ordinal));

        /// <summary>
        /// Whether an option of the roads menu is left out of the card for its twin of the tracks menu, shown there
        /// too (#1763). Track is drawn with the road tool, so while it is, the road tool can count as the one in hand
        /// and bring the roads menu's options beside the open tab's own: the slopes were there twice, each setting the
        /// same choice. The twin of <c>road.x</c> is <c>track.x</c>; an option without one (retaining walls) stays.
        /// <paramref name="shown"/> holds the ids of every option the card would show.
        /// </summary>
        public static bool HasTrackTwin(string id, ICollection<string> shown) =>
            id != null && shown != null && id.StartsWith(RoadsPrefix, StringComparison.Ordinal) && shown.Contains(TracksPrefix + id.Substring(RoadsPrefix.Length));

        const string RoadsPrefix = "road.", TracksPrefix = "track.";

        /// <summary>
        /// Whether an option of the roads menu can act on a railway track in hand (#1763). Track is drawn with the road
        /// tool, so the road tool can count as the one in hand and bring all its options into the Rail tab's card: a
        /// street's supplements, its lamps, kerb parking and tram lines, and the roads to pick from, do nothing for track.
        /// </summary>
        public static bool ActsOnTrack(string id, string row) =>
            row is not ("presets" or "street" or "lamps" or "parking" or "chargers" or "tram-gauge" or "tram-surface")
            && id is not ("road.starter" or "road.speed.heavy");

        /// <summary>How the card draws a row whose options are so.</summary>
        public static DockOptionKind KindOf(IReadOnlyList<DockOptionShape> row)
        {
            if (row == null || row.Count == 0) return DockOptionKind.Action;
            if (row.Count == 3 && row[0].Clicked && !row[0].Lit && !row[1].Clicked && row[1].Valued && row[2].Clicked && !row[2].Lit)
            {
                return DockOptionKind.Stepper;
            }

            bool anyClicked = false, anyLit = false;
            foreach (DockOptionShape o in row)
            {
                anyClicked |= o.Clicked;
                anyLit |= o.Lit;
            }

            if (!anyClicked) return DockOptionKind.Readout;
            if (row.Count == 1) return anyLit ? DockOptionKind.Toggle : DockOptionKind.Action;
            return anyLit ? DockOptionKind.Choice : DockOptionKind.Action;
        }

        /// <summary>
        /// The label a row of read-outs has in common, written once beside them (the part of their names before the
        /// colon: "Jobs at the airport in view: ground handler"); null when they are not two or more of one label,
        /// so each is named on its own. What each one is stays on its mouse-over.
        /// </summary>
        public static string SharedLabel(IReadOnlyList<string> names)
        {
            if (names == null || names.Count < 2) return null;
            string label = SplitKey(names[0]).label;
            for (int i = 1; i < names.Count; i++)
            {
                if (!string.Equals(SplitKey(names[i]).label, label, StringComparison.Ordinal)) return null;
            }

            return string.IsNullOrEmpty(label) ? null : label;
        }

        /// <summary>
        /// A name split from the key it ends with: "Smaller brush ([)" is
        /// "Smaller brush" and "["; "Turn 15° (R; Shift+R turns 1°)" is
        /// "Turn 15°" and "R"; "Brush size" has no key. A part before a colon
        /// is the label ("Lane editor: add, remove..." is "Lane editor"). A
        /// bracket that holds no key ("Grid (10 m)") stays in the label.
        /// </summary>
        public static (string label, string key) SplitKey(string name)
        {
            if (string.IsNullOrEmpty(name)) return (name ?? string.Empty, null);
            string label = name.Trim();
            string key = null;
            if (label.EndsWith(")", StringComparison.Ordinal))
            {
                int open = label.LastIndexOf('(');
                if (open > 0)
                {
                    string inside = label.Substring(open + 1, label.Length - open - 2);
                    int end = inside.IndexOfAny(new[] { ';', ',' });
                    string first = (end >= 0 ? inside.Substring(0, end) : inside).Trim();
                    if (IsKey(first))
                    {
                        key = first;
                        label = label.Substring(0, open).TrimEnd();
                    }
                }
            }

            int colon = label.IndexOf(": ", StringComparison.Ordinal);
            if (colon > 0) label = label.Substring(0, colon);
            return (label, key);
        }

        /// <summary>A key as names write it: one to three characters (G, [, Del), or a chord (Shift+R, Ctrl+F).</summary>
        static bool IsKey(string text)
        {
            if (string.IsNullOrEmpty(text) || text.IndexOf(' ') >= 0) return false;
            if (text.Length <= 3) return true;
            return text.Length <= 12 && text.IndexOf('+') > 0;
        }
    }
}
