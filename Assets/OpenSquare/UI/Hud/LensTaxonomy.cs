using System;
using System.Collections.Generic;
using System.Linq;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;

namespace OpenSquare.UI
{
    /// <summary>
    /// The named groups of the map modes in the lens palette (issue #478) and
    /// the swatch each shows: a strip of its colour ramp (0xRRGGBB, low to high).
    /// The table is data keyed by the overlay's id, so the registrars stay as
    /// they are; <c>HudRegistry.Register</c> fills a
    /// overlay's Group and Swatch from it unless the
    /// registrar (a package or plugin) names its own. Rendered pictures replace
    /// the swatches later (#468). Unity-free.
    /// </summary>
    public static class LensTaxonomy
    {
        /// <summary>The group of a map mode no table entry or registrar names.</summary>
        public const string Other = "other";

        /// <summary>The groups in the order the palette shows them: id and English name.</summary>
        public static readonly IReadOnlyList<(string id, string name)> Groups = new List<(string, string)>
        {
            ("land", Translations.Mark("Land and planning")),
            // TRANSLATORS: A name or label in the lens taxonomy. Short text: keep the translation short too
            ("transport", Translations.Mark("Transport")),
            // TRANSLATORS: A name or label in the lens taxonomy. Short text: keep the translation short too
            ("environment", Translations.Mark("Environment")),
            ("people", Translations.Mark("People and services")),
            // TRANSLATORS: A name or label in the lens taxonomy. Short text: keep the translation short too
            ("utilities", Translations.Mark("Utilities")),
            // TRANSLATORS: A name or label in the lens taxonomy. Short text: keep the translation short too
            ("risk", Translations.Mark("Risk")),
            // TRANSLATORS: A name or label in the lens taxonomy. Short text: keep the translation short too
            ("ground", Translations.Mark("Ground")),
            // TRANSLATORS: A name or label in the lens taxonomy. Short text: keep the translation short too
            (Other, Translations.Mark("Other")),
        };

        /// <summary>The grey of a swatch nothing names.</summary>
        public static readonly uint[] PlainSwatch = { 0x3C4650, 0x6E7C88, 0xA9B4BD };

        static readonly Dictionary<string, (string group, uint[] swatch)> s_Table =
            new Dictionary<string, (string, uint[])>(StringComparer.Ordinal)
        {
            ["landuse"] = ("land", new uint[] { 0xE8C547, 0xC0504D, 0x4F81BD }),
            ["zoning"] = ("land", new uint[] { 0x4CAF50, 0xFFC107, 0x3F7FBF }),
            ["landvalue"] = ("land", new uint[] { 0x2B4C7E, 0xE8D44D, 0xD7402E }),
            ["districts"] = ("land", new uint[] { 0x8E6BBF, 0x4DB6AC, 0xF2A65A }),
            ["height-limits"] = ("land", new uint[] { 0xB8D8F0, 0x6E9BC5, 0x2F5D8C }),
            ["territory"] = ("land", new uint[] { 0x5B9BD5, 0xA5A5A5, 0xED7D31 }),
            ["protected"] = ("land", new uint[] { 0x9BC87A, 0x4E9A5A, 0xC9A66B }),
            ["rent"] = ("land", new uint[] { 0x2E8B57, 0xE8D44D, 0xD7402E }),
            ["home-standard"] = ("land", new uint[] { 0xC94F4F, 0xE8D44D, 0x3E9E5A }),
            ["displacement"] = ("land", new uint[] { 0xFFF0C8, 0xF2A65A, 0xB5301F }),
            ["harvest"] = ("land", new uint[] { 0xE8C547, 0x4E9A5A, 0x2E8B7A }),

            ["lorries"] = ("transport", new uint[] { 0x2E9E4F, 0xF2C230, 0xD7302E }), // #736
            ["low-traffic"] = ("transport", new uint[] { 0x2E9E4F, 0x3B82E2, 0x8E5BB5 }), // #735
            ["traffic"] = ("transport", new uint[] { 0x2E9E4F, 0xF2C230, 0xD7302E }),
            ["accidents"] = ("transport", new uint[] { 0xFFE9B0, 0xF08A3C, 0xB5201F }),
            ["parking"] = ("transport", new uint[] { 0x2E8B57, 0xE8D44D, 0xD7402E }),
            ["airspace"] = ("transport", new uint[] { 0x3FA7D6, 0xE8D44D, 0xD7402E }),
            ["parking-walk"] = ("transport", new uint[] { 0x2E8B57, 0xE8D44D, 0xD7402E }),
            ["transit.lines"] = ("transport", new uint[] { 0xE23B3B, 0x3B82E2, 0x37B26C }),
            ["cargo-flows"] = ("transport", new uint[] { 0xFDE0C5, 0xF59E58, 0x6B1D5C }),
            ["accessibility"] = ("transport", new uint[] { 0x440154, 0x21908C, 0xFDE725 }),
            ["walkability"] = ("transport", new uint[] { 0xC94F4F, 0xE8D44D, 0x3E9E5A }),

            ["pollution"] = ("environment", new uint[] { 0x7EC27E, 0xB0A06A, 0x5A4636 }),
            ["noise"] = ("environment", new uint[] { 0x6FB98F, 0xF2C230, 0xA6221F }),
            ["airport-noise"] = ("environment", new uint[] { 0xF2C230, 0xE0803C, 0xA6221F }),
            ["heat"] = ("environment", new uint[] { 0x4A7EBB, 0xF2E6A0, 0xD7402E }),
            ["trees"] = ("environment", new uint[] { 0xD9E8C0, 0x6FAE5A, 0x24632F }),
            ["contamination"] = ("environment", new uint[] { 0xC8D8A0, 0x9A7B3F, 0x5B2E6E }),
            ["water-pollution"] = ("environment", new uint[] { 0x4F9AD8, 0x7C9A4A, 0x6B4A2A }),
            ["river-flow"] = ("environment", new uint[] { 0xB5D9F0, 0x4F9AD8, 0x1F4E8C }),

            ["services"] = ("people", new uint[] { 0xC94F4F, 0xE8D44D, 0x3E9E5A }),
            ["response-times"] = ("people", new uint[] { 0x3E9E5A, 0xF2C230, 0xC94F4F }),
            ["opinion"] = ("people", new uint[] { 0xC94F4F, 0xE8E0C8, 0x3E9E5A }),
            ["wellbeing"] = ("people", new uint[] { 0xC94F4F, 0xE8D44D, 0x3E9E5A }),
            ["crime"] = ("people", new uint[] { 0xF5E6C0, 0xE0803C, 0x7A1F2B }),
            ["out-commuters"] = ("people", new uint[] { 0xD9E8F5, 0x7FB0E8, 0x1B2F6B }),
            ["firms-in-need"] = ("people", new uint[] { 0xFDD49E, 0xFC8D59, 0x54278F }),
            ["phone-coverage"] = ("people", new uint[] { 0x6A6A6A, 0x6FB0E8, 0x2F6FBF }),

            ["power"] = ("utilities", new uint[] { 0x4A4A4A, 0xF2C230, 0xFFF08A }),
            ["water"] = ("utilities", new uint[] { 0xB5D9F0, 0x4F9AD8, 0x1F4E8C }),
            ["sewage"] = ("utilities", new uint[] { 0xD9C9A0, 0x9A7B3F, 0x5A4636 }),
            ["storm"] = ("utilities", new uint[] { 0x9FC5E0, 0x4A7EBB, 0x2B3F7A }),
            ["gas"] = ("utilities", new uint[] { 0xF2E6A0, 0xE8A23C, 0xC4552B }),
            ["fibre"] = ("utilities", new uint[] { 0x6A3FA0, 0xB07AE0, 0xF0D8FF }),
            ["telecom"] = ("utilities", new uint[] { 0x3E7FBF, 0x7FB0E8, 0xD0E4F8 }),
            ["heating"] = ("utilities", new uint[] { 0xF2C8A0, 0xE0803C, 0xB5301F }),
            ["groundwater"] = ("utilities", new uint[] { 0xD9C9A0, 0x6FB0E8, 0x1F4E8C }),
            ["wind"] = ("utilities", new uint[] { 0xE3EBC4, 0x4FB58A, 0x1E7F6E }),
            ["unconnected"] = ("utilities", new uint[] { 0x4A4A4A, 0xE0803C, 0xD7302E }),

            ["fire-risk"] = ("risk", new uint[] { 0xFFE9B0, 0xF08A3C, 0xB5201F }),
            ["flood-depth"] = ("risk", new uint[] { 0xD0E8F8, 0x4F9AD8, 0x1F2F7A }),
            ["landslide"] = ("risk", new uint[] { 0xE8D8B0, 0xB07A3C, 0x6B2F1F }),

            ["geology"] = ("ground", new uint[] { 0xC9A66B, 0x8C6B4A, 0x6E7C88 }),
            ["resources"] = ("ground", new uint[] { 0x6E7C88, 0xE8C547, 0xB5301F }),
            ["resource-amounts"] = ("ground", new uint[] { 0xE8E0C8, 0xE8C547, 0x8C5A1F }),
            ["soil"] = ("ground", new uint[] { 0xC9A66B, 0x8C6B4A, 0x4E3A1F }),
            ["underground"] = ("ground", new uint[] { 0x8C6B4A, 0x4A4A4A, 0x2B2B2B }),
        };

        /// <summary>The group id the table gives a map mode, or <see cref="Other"/>.</summary>
        public static string GroupOf(string overlayId) =>
            overlayId != null && s_Table.TryGetValue(overlayId, out var e) ? e.group : Other;

        // The map modes whose colours mean good and bad (issue #487): the swatch of each follows the palette in force,
        // as its ramp does (NumberRamp.Meaning). The others (kinds of ground, owners, utilities) keep their own colours.
        static readonly HashSet<string> s_GoodToBad = new HashSet<string>
        {
            "traffic", "accidents", "parking", "parking-walk", "pollution", "noise", "airport-noise", "crime", "fire-risk", "landslide",
            "contamination", "water-pollution", "displacement", "rent", "response-times", "firms-in-need", "lorries",
        };

        static readonly HashSet<string> s_BadToGood = new HashSet<string> { "services", "opinion", "wellbeing", "walkability", "trees", "home-standard" };

        /// <summary>
        /// The swatch the table gives a map mode, or <see cref="PlainSwatch"/>. Where the ramp means good and bad,
        /// and a palette other than the game's own is in force, the swatch is that palette's ramp.
        /// </summary>
        public static uint[] SwatchOf(string overlayId)
        {
            if (overlayId == null || !s_Table.TryGetValue(overlayId, out var e)) return PlainSwatch;
            if (ColourPalettes.Current != ColourPalette.Normal)
            {
                bool goodToBad = s_GoodToBad.Contains(overlayId);
                if (goodToBad || s_BadToGood.Contains(overlayId))
                {
                    var swatch = new uint[3];
                    for (int i = 0; i < swatch.Length; i++)
                    {
                        Rgb c = ColourPalettes.Ramp(goodToBad ? i / 2f : 1f - i / 2f);
                        swatch[i] = (uint)(Math.Round(c.R * 255f) * 65536.0 + Math.Round(c.G * 255f) * 256.0 + Math.Round(c.B * 255f));
                    }

                    return swatch;
                }
            }

            return e.swatch;
        }

        /// <summary>Whether the swatch of a map mode follows the palette (for tests).</summary>
        public static bool FollowsPalette(string overlayId) => s_GoodToBad.Contains(overlayId) || s_BadToGood.Contains(overlayId);

        /// <summary>The ids the table names (for tests).</summary>
        public static IEnumerable<string> Ids => s_Table.Keys;

        /// <summary>The English name of a group; an id nobody declared is its own name.</summary>
        public static string NameOf(string group)
        {
            foreach ((string id, string name) in Groups)
            {
                if (id == group) return name;
            }

            return group;
        }

        /// <summary>
        /// The items (map modes) in the palette's order: the groups as <see cref="Groups"/> lists them (a group a
        /// package invented goes before "Other"), then each group's modes in registration order. Empty groups are left out.
        /// </summary>
        public static List<(string group, List<T> items)> Grouped<T>(IEnumerable<T> items, Func<T, string> groupOf)
        {
            var byGroup = new Dictionary<string, List<T>>(StringComparer.Ordinal);
            var order = new List<string>(Groups.Select(g => g.id));
            foreach (T item in items)
            {
                string g = groupOf(item);
                if (string.IsNullOrEmpty(g)) g = Other;
                if (!byGroup.TryGetValue(g, out List<T> list))
                {
                    byGroup[g] = list = new List<T>();
                    if (!order.Contains(g)) order.Insert(order.IndexOf(Other), g);
                }

                list.Add(item);
            }

            return order.Where(byGroup.ContainsKey).Select(g => (g, byGroup[g])).ToList();
        }
    }
}
