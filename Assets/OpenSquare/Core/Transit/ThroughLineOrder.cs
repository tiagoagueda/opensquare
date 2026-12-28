using System.Collections.Generic;
using System.Globalization;

namespace OpenSquare.Core.Transit
{
    /// <summary>
    /// The words of the console's <c>bus through</c> after its two points (issue #1414), in any order:
    /// <c>[stop #...] [kind &lt;kind&gt;] [trains &lt;n&gt;] [km &lt;near&gt; &lt;far&gt;] [train &lt;type&gt; | train &lt;locomotive&gt; &lt;wagons&gt;]</c>.
    /// </summary>
    public sealed class ThroughLineOrder
    {
        /// <summary>The word for goods trains, which is no kind a line from a depot can have.</summary>
        public const string Freight = "freight";

        /// <summary>The kind as typed, or null when none was.</summary>
        public string Kind { get; private set; }

        public int Trains { get; private set; } = 2;

        /// <summary>Kilometres to the towns beyond the two ends; 0 for the usual distance.</summary>
        public int NearKm { get; private set; }
        public int FarKm { get; private set; }

        /// <summary>A passenger line's train, or a goods line's locomotive; null for the usual.</summary>
        public string Train { get; private set; }

        /// <summary>A goods line's wagons, with its locomotive.</summary>
        public string Wagons { get; private set; }

        /// <summary>The stops' numbers as typed.</summary>
        public IReadOnlyList<string> Stops => m_Stops;

        readonly List<string> m_Stops = new List<string>();

        public bool IsFreight => Is(Kind, Freight);

        /// <summary>Reads <paramref name="words"/> from <paramref name="first"/> on, or null when they do not say what they should.</summary>
        public static ThroughLineOrder Read(IReadOnlyList<string> words, int first)
        {
            var order = new ThroughLineOrder();
            // What "train" takes depends on the kind, which may be typed after it.
            for (int i = first; i + 1 < words.Count; i++)
            {
                if (Is(words[i], "kind")) order.Kind = words[++i];
            }

            for (int i = first; i < words.Count; i++)
            {
                if (Is(words[i], "kind"))
                {
                    if (++i >= words.Count) return null;
                }
                else if (Is(words[i], "trains"))
                {
                    if (!Number(words, ++i, out int trains)) return null;
                    order.Trains = trains;
                }
                else if (Is(words[i], "km"))
                {
                    if (!Number(words, ++i, out int near) || !Number(words, ++i, out int far)) return null;
                    (order.NearKm, order.FarKm) = (near, far);
                }
                else if (Is(words[i], "train"))
                {
                    order.Train = Name(words, ++i);
                    if (order.IsFreight) order.Wagons = Name(words, ++i);
                    if (order.Train == null || (order.IsFreight && order.Wagons == null)) return null;
                }
                else
                {
                    order.m_Stops.Add(words[i]);
                }
            }

            return order;
        }

        static bool Is(string word, string wanted) => string.Equals(word, wanted, System.StringComparison.OrdinalIgnoreCase);

        /// <summary>The name of a train at a place, or null: none, or the next option's word.</summary>
        static string Name(IReadOnlyList<string> words, int i) =>
            i >= words.Count || Is(words[i], "kind") || Is(words[i], "trains") || Is(words[i], "km") || Is(words[i], "train") ? null : words[i];

        static bool Number(IReadOnlyList<string> words, int i, out int number)
        {
            number = 0;
            return i < words.Count && int.TryParse(words[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out number);
        }
    }
}
