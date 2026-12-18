using System;
using System.Globalization;

namespace OpenSquare.Core.Rail
{
    /// <summary>
    /// Gauge changers by the two gauges they join (#1151): the Spanish ones between standard gauge and
    /// Iberian gauge (the Talgo and CAF variable-gauge trains) and the Polish ones between standard and
    /// Russian gauge (SUW 2000). The plain changer (<see cref="BaseId"/>) joins any two gauges, as it
    /// always has; a changer with a pair joins track of those two gauges (or their families,
    /// <see cref="RailRules.GaugesWork"/>) and no other. Unity-free: the preset id carries the pair.
    /// </summary>
    public static class GaugeChangers
    {
        /// <summary>Preset id of the plain gauge changer, which joins any gauges.</summary>
        public const string BaseId = "core.rail.gauge-changer";

        const string PairPrefix = BaseId + ".";

        /// <summary>The narrowest and widest gauges a changer may join, millimetres (as <see cref="RailCrossSection"/> checks).</summary>
        const int MinMm = 600, MaxMm = 1700;

        /// <summary>The preset id of the changer between two gauges, the first one first ("core.rail.gauge-changer.1435-1520").</summary>
        public static string Id(int firstMm, int secondMm) =>
            PairPrefix + firstMm.ToString(CultureInfo.InvariantCulture) + "-" + secondMm.ToString(CultureInfo.InvariantCulture);

        /// <summary>Whether a preset id is a gauge changer: the plain one or one with a pair of gauges.</summary>
        public static bool IsChanger(string id) => id == BaseId || TryParse(id, out _, out _);

        /// <summary>
        /// Reads the pair of gauges out of a changer's preset id. False for the plain changer, for any other
        /// id, and for a pair that is not two different gauges between 600 and 1700 mm.
        /// </summary>
        public static bool TryParse(string id, out int firstMm, out int secondMm)
        {
            firstMm = secondMm = 0;
            if (id == null || !id.StartsWith(PairPrefix, StringComparison.Ordinal)) return false;
            string rest = id.Substring(PairPrefix.Length);
            int dash = rest.IndexOf('-');
            if (dash <= 0 || dash == rest.Length - 1) return false;
            if (!TryMm(rest.Substring(0, dash), out int a) || !TryMm(rest.Substring(dash + 1), out int b) || a == b) return false;
            firstMm = a;
            secondMm = b;
            return true;
        }

        static bool TryMm(string text, out int mm)
        {
            mm = 0;
            if (text.Length == 0 || text.Length > 4) return false;
            foreach (char c in text)
            {
                if (c < '0' || c > '9') return false;
            }

            mm = int.Parse(text, CultureInfo.InvariantCulture);
            return mm >= MinMm && mm <= MaxMm && text[0] != '0';
        }

        /// <summary>
        /// Whether a changer lane lets track of <paramref name="trackMm"/> run into it (0: standard gauge).
        /// The plain changer (<paramref name="secondMm"/> 0) takes any gauge; one with a pair takes
        /// track of either gauge or of the family of either.
        /// </summary>
        public static bool Joins(int firstMm, int secondMm, int trackMm)
        {
            if (secondMm <= 0) return true;
            int track = trackMm > 0 ? trackMm : RailRules.StandardGaugeMm;
            RailRules rules = RailRules.Current;
            return rules.GaugesWork(firstMm, track) || rules.GaugesWork(secondMm, track);
        }
    }
}
