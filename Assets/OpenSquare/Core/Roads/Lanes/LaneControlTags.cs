using System;
using System.Collections.Generic;
using System.Globalization;

namespace OpenSquare.Core.Roads.Lanes
{
    /// <summary>
    /// The lane controls a road declares before it is built (issue #926): a landmark deck's
    /// <c>alternating</c>, <c>reversible</c> and <c>reversible_by</c> keys, or an OpenStreetMap
    /// way's tags (<see cref="LaneControlTags"/>). Lanes are named side free, so the same
    /// declaration fits a game driving on the left or the right: "forward 1" is the first driving
    /// lane running along the road from its middle. Resolved against the built road's strips by
    /// <see cref="Resolve"/>.
    /// </summary>
    public sealed class LaneControlSpec
    {
        /// <summary>The road is one lane taken in turns.</summary>
        public bool Alternating;

        /// <summary>What shows the reversible lanes' way.</summary>
        public ReversibleGear Gear;

        /// <summary>Reversible lanes: which (the way it is drawn, and its place from the middle) and the hours it runs the other way.</summary>
        public readonly List<(LaneDirection Way, int Nth, LaneWindow OtherWay)> Reversible = new List<(LaneDirection, int, LaneWindow)>();

        /// <summary>
        /// OpenStreetMap: the shared middle lane (<c>lanes:both_ways</c>) is a reversible lane rather
        /// than a turning lane; it is drawn running forward and runs backward in <see cref="CentreOtherWay"/>.
        /// </summary>
        public bool Centre;
        public LaneWindow CentreOtherWay;

        /// <summary>OpenStreetMap <c>oneway=reversible</c>: every driving lane runs one way in the morning and the other way later.</summary>
        public bool WholeRoad;

        /// <summary>
        /// The hours a <see cref="WholeRoad"/> runs backward, when the way tags them (<c>oneway:conditional</c>);
        /// null: <see cref="AfternoonWindow"/>, a default the player can change.
        /// </summary>
        public LaneWindow? WholeRoadBackward;

        /// <summary>Most reversible lanes a declaration may name.</summary>
        public const int MaxReversible = 8;

        public bool IsEmpty => !Alternating && Reversible.Count == 0 && !Centre && !WholeRoad;

        /// <summary>When a whole reversible road runs backward (its lanes drawn forward run the other way).</summary>
        public static readonly LaneWindow AfternoonWindow = new LaneWindow(12 * 60, 20 * 60);

        /// <summary>The hours the other way a lane the player makes reversible starts with (the morning rush); they change them after.</summary>
        public static readonly LaneWindow FirstOtherWay = new LaneWindow(6 * 60, 10 * 60);

        /// <summary>When a whole reversible road runs forward (its lanes drawn backward run the other way).</summary>
        public static readonly LaneWindow MorningWindow = new LaneWindow(6 * 60, 12 * 60);

        /// <summary>
        /// Reads one reversible lane, "forward 1 06:00-10:00": the way it is drawn along the road,
        /// its place among the driving lanes that way counted from the middle (1 for the first),
        /// and the hours it runs the other way. False, with why, when the text is not one.
        /// </summary>
        public static bool TryParseReversible(string text, out (LaneDirection Way, int Nth, LaneWindow OtherWay) lane, out string why)
        {
            lane = default;
            why = null;
            string[] parts = (text ?? string.Empty).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length != 3)
            {
                why = "is \"forward|backward <lane from the middle> <HH:MM-HH:MM>\"";
                return false;
            }

            LaneDirection way;
            switch (parts[0])
            {
                case "forward": way = LaneDirection.Forward; break;
                case "backward": way = LaneDirection.Backward; break;
                default:
                    why = "names its lane's way: forward or backward";
                    return false;
            }

            if (!int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out int nth) || nth < 1 || nth > 8)
            {
                why = "counts its lane from the middle, 1 to 8";
                return false;
            }

            if (!LaneWindow.TryParse(parts[2], out LaneWindow window) || window.IsEmpty)
            {
                why = "gives the hours it runs the other way, HH:MM-HH:MM";
                return false;
            }

            lane = (way, nth, window);
            return true;
        }

        /// <summary>The text <see cref="TryParseReversible"/> reads.</summary>
        public static string FormatReversible((LaneDirection Way, int Nth, LaneWindow OtherWay) lane) =>
            (lane.Way == LaneDirection.Backward ? "backward " : "forward ") + lane.Nth.ToString(CultureInfo.InvariantCulture) + " " + lane.OtherWay;

        /// <summary>The name <c>reversible_by</c> gives a gear: signals or barrier.</summary>
        public static string GearName(ReversibleGear gear) => gear == ReversibleGear.Barrier ? "barrier" : "signals";

        public static bool TryParseGear(string text, out ReversibleGear gear)
        {
            gear = text == "barrier" ? ReversibleGear.Barrier : ReversibleGear.Signals;
            return text == "barrier" || text == "signals";
        }

        /// <summary>
        /// The reversible lanes this names on a road with these strips (its strip index, and the hours
        /// it runs the other way); lanes it names that the road does not have are left out. A road taken
        /// in turns is <see cref="Alternating"/> and names no strip.
        /// </summary>
        public List<(int Strip, LaneWindow OtherWay)> Resolve(IReadOnlyList<(LaneType Type, LaneDirection Direction)> strips)
        {
            var found = new List<(int, LaneWindow)>();
            if (strips == null) return found;
            foreach ((LaneDirection way, int nth, LaneWindow window) in Reversible)
            {
                int strip = LaneControlRules.NthFromMiddle(strips, way, nth);
                if (strip >= 0 && !found.Exists(f => f.Item1 == strip)) found.Add((strip, window));
            }

            if (WholeRoad)
            {
                for (int i = 0; i < strips.Count; i++)
                {
                    if (!LaneControlRules.CanReverse(strips[i].Type, strips[i].Direction) || found.Exists(f => f.Item1 == i)) continue;
                    LaneWindow backward = WholeRoadBackward ?? AfternoonWindow;
                    LaneWindow forward = WholeRoadBackward is LaneWindow tagged ? tagged.Complement : MorningWindow;
                    found.Add((i, strips[i].Direction == LaneDirection.Forward ? backward : forward));
                }
            }

            if (Centre && CentreStrip(strips) is int centre && centre >= 0 && !found.Exists(f => f.Item1 == centre))
            {
                // Built as a forward driving lane by the importer's hook (CentreStrip, then the section's change).
                found.Add((centre, CentreOtherWay));
            }

            found.Sort((a, b) => a.Item1.CompareTo(b.Item1));
            return found;
        }

        /// <summary>The shared middle lane OpenStreetMap's <c>lanes:both_ways</c> made (a shared turning lane), or -1.</summary>
        public static int CentreStrip(IReadOnlyList<(LaneType Type, LaneDirection Direction)> strips)
        {
            if (strips == null) return -1;
            for (int i = 0; i < strips.Count; i++)
            {
                if (strips[i].Type == LaneType.SharedLeftTurn) return i;
            }

            return -1;
        }
    }

    /// <summary>
    /// Reads an OpenStreetMap way's lane controls (issue #926):
    /// <list type="bullet">
    /// <item><c>oneway=alternating</c>: one lane taken in turns, signals at both ends (the importer
    /// builds it as a narrow lane each way).</item>
    /// <item><c>oneway=reversible</c>: the whole road changes way by time of day, backward in the
    /// hours <c>oneway:conditional</c> gives ("-1 @ (12:00-20:00)"); with no hours tagged, forward in
    /// the morning (<see cref="LaneControlSpec.MorningWindow"/>), backward in the afternoon and
    /// evening (<see cref="LaneControlSpec.AfternoonWindow"/>). Tagged or not, the player can change
    /// them afterwards on the road's card.</item>
    /// <item><c>lanes:both_ways</c> with no <c>turn:lanes:both_ways</c> turning left: the middle
    /// lane is reversible, not a turning lane. Its hours come from <c>lanes:forward:conditional</c>
    /// or <c>lanes:backward:conditional</c> (as "3 @ (Mo-Fr 06:00-10:00)": the hours that way
    /// gets the extra lane), otherwise forward in the morning and backward from noon.</item>
    /// <item><c>reversible=yes</c>: as <c>oneway=reversible</c>.</item>
    /// </list>
    /// Unity-free; <see cref="OpenSquare.Core.Roads.Osm.OsmStreetProfile.LaneControl"/> carries it to the importer.
    /// </summary>
    public static class LaneControlTags
    {
        /// <summary>The way's lane controls, or null when it has none.</summary>
        public static LaneControlSpec Read(IReadOnlyDictionary<string, string> tags)
        {
            if (tags == null) return null;
            var spec = new LaneControlSpec();
            string oneway = Tag(tags, "oneway");
            if (oneway == "alternating")
            {
                spec.Alternating = true;
                return spec;
            }

            if (oneway == "reversible" || Tag(tags, "reversible") == "yes")
            {
                spec.WholeRoad = true;
                spec.WholeRoadBackward = BackwardHours(Tag(tags, "oneway:conditional"));
                return spec;
            }

            if (int.TryParse(Tag(tags, "lanes:both_ways"), NumberStyles.None, CultureInfo.InvariantCulture, out int both) && both >= 1 &&
                (Tag(tags, "turn:lanes:both_ways") ?? string.Empty).IndexOf("left", StringComparison.Ordinal) < 0)
            {
                spec.Centre = true;
                if (WindowIn(Tag(tags, "lanes:backward:conditional")) is LaneWindow backward)
                {
                    spec.CentreOtherWay = backward;
                }
                else if (WindowIn(Tag(tags, "lanes:forward:conditional")) is LaneWindow forward)
                {
                    spec.CentreOtherWay = forward.Complement;
                }
                else
                {
                    spec.CentreOtherWay = new LaneWindow(12 * 60, 0); // backward from noon to midnight
                }

                return spec;
            }

            return null;
        }

        /// <summary>
        /// The hours a reversible road runs backward from <c>oneway:conditional</c>: "-1 @ (12:00-20:00)"
        /// gives them, "yes @ (06:00-12:00)" the rest of the day; null when it tags no hours.
        /// </summary>
        public static LaneWindow? BackwardHours(string conditional)
        {
            if (string.IsNullOrEmpty(conditional)) return null;
            foreach (string part in conditional.Split(';'))
            {
                int at = part.IndexOf('@');
                if (at <= 0 || !(WindowIn(part.Substring(at)) is LaneWindow window)) continue;
                string value = part.Substring(0, at).Trim();
                if (value == "-1") return window;
                if (value == "yes") return window.Complement;
            }

            return null;
        }

        /// <summary>The first "HH:MM-HH:MM" in a conditional value such as "3 @ (Mo-Fr 06:00-10:00)", or null.</summary>
        public static LaneWindow? WindowIn(string conditional)
        {
            if (string.IsNullOrEmpty(conditional)) return null;
            int at = conditional.IndexOf('@');
            string text = at >= 0 ? conditional.Substring(at + 1) : conditional;
            for (int i = 0; i + 11 <= text.Length; i++)
            {
                if (!char.IsDigit(text[i]) || (i > 0 && char.IsDigit(text[i - 1]))) continue;
                if (LaneWindow.TryParse(text.Substring(i, 11), out LaneWindow window) && !window.IsEmpty) return window;
            }

            return null;
        }

        static string Tag(IReadOnlyDictionary<string, string> tags, string key) => tags.TryGetValue(key, out string value) ? value : null;
    }
}
