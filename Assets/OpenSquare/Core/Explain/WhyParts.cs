using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Explain
{
    /// <summary>What a why card's figures are counted in, so the card writes them with the right unit.</summary>
    public enum WhyUnit : byte
    {
        /// <summary>Points on a 0 to 100 score.</summary>
        Points,

        /// <summary>Basis points of a share (10 000 is all), written as a percentage.</summary>
        BasisPoints,

        /// <summary>Money, in cents.</summary>
        Cents,

        /// <summary>A count: homes, households, people.</summary>
        Count,

        /// <summary>Floor area, m².</summary>
        SquareMetres,

        /// <summary>Thousandths of an ordinary value, written as a percentage.</summary>
        Permille,
    }

    /// <summary>
    /// One part of a figure (issue #664): its picture, its name in English
    /// (marked for translation where it is written), what it adds (positive)
    /// or takes away (negative), and the door to what changes it.
    /// </summary>
    public readonly struct WhyPart
    {
        /// <summary>The picture: an <c>IconKind</c> name, read by the card.</summary>
        public readonly string Icon;

        /// <summary>The name in English, already marked with <c>Translations.Mark</c>; the card translates it.</summary>
        public readonly string English;

        /// <summary>What it adds or takes away, in the figure's <see cref="WhyParts.Unit"/>.</summary>
        public readonly double Value;

        /// <summary>The door to its fix: a lens or tool id the HUD knows ("traffic", "economy.budget"), or null.</summary>
        public readonly string Door;

        /// <summary>The name is already in the player's language (a rule's own name, a building's): shown as it is.</summary>
        public readonly bool Plain;

        public WhyPart(string icon, string english, double value, string door = null, bool plain = false)
        {
            Icon = icon;
            English = english;
            Value = value;
            Door = door;
            Plain = plain;
        }

        public override string ToString() => English + " " + Value.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// A figure in its parts, for a why card (issue #664; docs/UI.md, "Why
    /// cards"). Built only when a card opens, from a split of the very formula
    /// the simulation uses, so the parts and the figure cannot drift apart.
    /// Presentation only: nothing here is saved or sent. Unity-free.
    /// </summary>
    public sealed class WhyParts
    {
        /// <summary>Parts smaller than this share of the largest one fold into "other" (<see cref="Top"/>).</summary>
        public const double FoldShare = 0.05;

        /// <summary>The name of the folded part.</summary>
        public static readonly string OtherEnglish = Localization.Translations.Mark("Other, smaller parts");

        readonly List<WhyPart> m_Parts = new List<WhyPart>();

        /// <summary>The figure explained, in English (marked where it is written).</summary>
        public string TitleEnglish;

        /// <summary>The title is already in the player's language (a budget category's name): shown as it is.</summary>
        public bool TitlePlain;

        /// <summary>The unit of the parts and the total.</summary>
        public WhyUnit Unit;

        /// <summary>Where the parts start from (a score's neutral 50, approval's undecided 50 %); 0 for none. Not a part.</summary>
        public double Start;

        /// <summary>
        /// The figure as the simulation has it, when it is more than the sum
        /// (a score clamped to 0 to 100); NaN to show <see cref="Start"/> plus the parts.
        /// </summary>
        public double Total = double.NaN;

        /// <summary>A line under the bars, in English (marked where it is written), or null.</summary>
        public string NoteEnglish;

        public IReadOnlyList<WhyPart> Parts => m_Parts;

        public WhyParts(string titleEnglish, WhyUnit unit)
        {
            TitleEnglish = titleEnglish;
            Unit = unit;
        }

        /// <summary>Adds a part; a part of nothing is left out.</summary>
        public WhyParts AddPart(string icon, string english, double value, string door = null)
        {
            if (value != 0 && !double.IsNaN(value)) m_Parts.Add(new WhyPart(icon, english, value, door));
            return this;
        }

        /// <summary>Adds a part whose name is already in the player's language (see <see cref="WhyPart.Plain"/>).</summary>
        public WhyParts AddPlainPart(string icon, string shown, double value, string door = null)
        {
            if (value != 0 && !double.IsNaN(value)) m_Parts.Add(new WhyPart(icon, shown, value, door, plain: true));
            return this;
        }

        /// <summary><see cref="Start"/> plus every part.</summary>
        public double Sum
        {
            get
            {
                double sum = Start;
                foreach (WhyPart p in m_Parts) sum += p.Value;
                return sum;
            }
        }

        /// <summary>The figure: <see cref="Total"/> when set, else <see cref="Sum"/>.</summary>
        public double Figure => double.IsNaN(Total) ? Sum : Total;

        /// <summary>
        /// The <paramref name="most"/> largest parts either way, largest first
        /// (ties by name, so the order is the same everywhere), and the rest
        /// folded into one "other" part at the end, as are parts under
        /// <see cref="FoldShare"/> of the largest. The folded part's value is
        /// the sum of what it holds, so the bars still add up.
        /// </summary>
        public List<WhyPart> Top(int most = 6)
        {
            var sorted = new List<WhyPart>(m_Parts);
            sorted.Sort((a, b) =>
            {
                int by = Math.Abs(b.Value).CompareTo(Math.Abs(a.Value));
                return by != 0 ? by : string.CompareOrdinal(a.English, b.English);
            });

            var top = new List<WhyPart>();
            if (sorted.Count == 0) return top;
            double largest = Math.Abs(sorted[0].Value);
            double other = 0;
            int folded = 0;
            foreach (WhyPart p in sorted)
            {
                if (top.Count < most && Math.Abs(p.Value) >= largest * FoldShare)
                {
                    top.Add(p);
                }
                else
                {
                    other += p.Value;
                    folded++;
                }
            }

            if (folded > 0 && other != 0) top.Add(new WhyPart("Info", OtherEnglish, other));
            return top;
        }

        /// <summary>The heaviest part either way, or null when there is none.</summary>
        public WhyPart? Heaviest()
        {
            List<WhyPart> top = Top(1);
            return top.Count == 0 || top[0].English == OtherEnglish ? (WhyPart?)null : top[0];
        }
    }
}
