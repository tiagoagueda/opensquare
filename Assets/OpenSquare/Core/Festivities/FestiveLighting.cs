using System;
using System.Collections.Generic;
using OpenSquare.Core.People;

namespace OpenSquare.Core.Festivities
{
    /// <summary>When the festive lights hang.</summary>
    public enum FestiveMode : byte
    {
        /// <summary>By the region's calendar.</summary>
        Auto,

        /// <summary>Now: today's, or outside every period the next one's.</summary>
        On,
        Off,
    }

    /// <summary>
    /// The festive lights of the streets (issue #785): which period's hang, on
    /// which streets, and which model spans a street. Only drawn: nothing here is
    /// part of the simulation, so <see cref="Mode"/> is each player's own and not
    /// saved. Pure.
    /// </summary>
    public static class FestiveLighting
    {
        /// <summary>The lengths of the strings over a street, metres between their end posts: each prefix a period names has a model of each.</summary>
        public static readonly int[] Spans = { 10, 16, 22, 30 };

        /// <summary>The base game's motifs and prefixes of strings (Tools/assets/festive_lights.py): what a calendar may name without a package of its own.</summary>
        public static readonly string[] Motifs =
        {
            "core.festive/motif-star", "core.festive/motif-snowflake", "core.festive/motif-bell", "core.festive/motif-flower",
            "core.festive/motif-crescent", "core.festive/motif-lantern", "core.festive/motif-diya",
        };

        public static readonly string[] Strings =
        {
            "core.festive/string-warm-", "core.festive/string-colour-", "core.festive/string-lantern-", "core.festive/bunting-",
        };

        /// <summary>How deep every motif is with its brackets, metres (DEPTH in Tools/assets/festive_lights.py): its middle hangs half of it out from the column.</summary>
        public const float MotifDepth = 1.4f;

        /// <summary>How high above the pavement a motif's bottom hangs, metres: clear of people and of a lorry's mirrors.</summary>
        public const float MotifHeight = 4.2f;

        /// <summary>Streets within this distance of a square's middle are decorated whatever stands on them, metres.</summary>
        public const float SquareReach = 90f;

        /// <summary>Between two strings along a street, metres: as far as two lamps on the same side.</summary>
        public const float StringSpacing = 32f;

        /// <summary>The most room a string's end posts may stand in beside the carriageway, metres on each side.</summary>
        const float Beside = 0.3f;

        public static FestiveMode Mode { get; private set; }

        /// <summary>Changes with <see cref="Mode"/>.</summary>
        public static int Version { get; private set; }

        public static void Set(FestiveMode mode)
        {
            if (Mode == mode) return;
            Mode = mode;
            Version++;
        }

        /// <summary>The period whose lights hang on a day; null for none.</summary>
        public static FestivePeriod Now(int day, bool southern, PublicHolidayCalendar holidays = null)
        {
            if (Mode == FestiveMode.Off) return null;
            FestivePeriod now = RegionCalendars.FestiveOn(day, southern, holidays);
            if (now != null || Mode == FestiveMode.Auto) return now;
            for (int ahead = 1; ahead <= 366 && now == null; ahead++) now = RegionCalendars.FestiveOn(day + ahead, southern, holidays);
            return now;
        }

        /// <summary>Whether a street with a zone of this group along it is decorated: shopping streets and the mixed streets of centres.</summary>
        public static bool IsShopping(string zoneGroup) =>
            string.Equals(zoneGroup, "commercial", StringComparison.OrdinalIgnoreCase) || string.Equals(zoneGroup, "mixed", StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// The span that hangs over a street: the shortest whose posts clear the
        /// carriageway and still stand on the street, 0 where none fits (a street
        /// with no pavement, a wide avenue: the lamp columns alone are decorated).
        /// </summary>
        /// <param name="carriageway">Kerb to kerb, metres, measured as twice the farther kerb from the middle.</param>
        /// <param name="street">The street's whole width, metres.</param>
        public static int SpanFor(float carriageway, float street)
        {
            foreach (int span in Spans)
            {
                if (span >= carriageway + 2f * Beside) return span <= street - 2f * Beside ? span : 0;
            }

            return 0;
        }

        /// <summary>The full asset id of a string of a span.</summary>
        public static string StringModel(string prefix, int span) =>
            string.IsNullOrEmpty(prefix) || span <= 0 ? string.Empty : prefix + span.ToString(System.Globalization.CultureInfo.InvariantCulture);

        /// <summary>The motif of a street's nth lamp column: a period's motifs in turn, starting elsewhere on each street.</summary>
        public static string MotifAt(IReadOnlyList<string> motifs, int street, int lamp) =>
            motifs == null || motifs.Count == 0 ? string.Empty : motifs[(int)(((long)street + lamp) % motifs.Count + motifs.Count) % motifs.Count];
    }
}
