using System;
using System.Collections.Generic;
using OpenSquare.Core.Localization;

namespace OpenSquare.UI
{
    /// <summary>
    /// One manager of the Manage rail (issue #457; docs/UI.md, "The Manage rail"):
    /// a tile on the right edge that opens one panel in the Manage slot.
    /// </summary>
    public sealed class ManagerEntry
    {
        /// <summary>The manager's panel id: the frame's id in the Manage slot and the id of the tool that toggles it.</summary>
        public readonly string Id;

        /// <summary>The name, in English: the tile's tooltip.</summary>
        [Localised] public readonly string Name;

        /// <summary>The key that opens it, or empty.</summary>
        public readonly string Key;

        /// <summary>
        /// The picture asked of the thumbnail service (<c>manager:&lt;id&gt;</c>, issue #466),
        /// which falls back to the tile's pictogram.
        /// </summary>
        public string PictureId => "manager:" + Id;

        public ManagerEntry(string id, [Localised] string name, string key = "")
        {
            Id = id;
            Name = name;
            Key = key;
        }
    }

    /// <summary>
    /// The managers on the rail, and when it folds (issue #457), Unity-free so
    /// it is tested in .NET (<c>ManagerRailTests</c>). A manager's id is its
    /// panel's frame id, its toolbar tool's id and the id its co-op grants are
    /// looked up by (<see cref="Core.Politics.CoopRoles.GrantsOfTool"/>), so
    /// the tile is dimmed in co-op when another role's decisions are in it.
    /// </summary>
    public static class ManagerRail
    {
        public const string Finances = "economy.budget";
        public const string Economy = "economy.economy";
        public const string Politics = "politics.panel";
        public const string Team = "politics.team";
        public const string Lines = "transport.lines.panel";
        public const string Statistics = "statistics";
        public const string Places = "planning.districts";
        public const string Emergency = "emergency";
        public const string News = "notifications";

        static readonly ManagerEntry[] s_All =
        {
            // TRANSLATORS: A name or label in the manager rail. Short text: keep the translation short too
            new ManagerEntry(Finances, Translations.Mark("Finances")),
            // TRANSLATORS: A name or label in the manager rail. Short text: keep the translation short too
            new ManagerEntry(Economy, Translations.Mark("Economy")),
            // TRANSLATORS: A name or label in the manager rail. Short text: keep the translation short too
            new ManagerEntry(Politics, Translations.Mark("Politics"), "P"),
            // TRANSLATORS: A name or label in the manager rail. Short text: keep the translation short too
            new ManagerEntry(Team, Translations.Mark("Team")),
            new ManagerEntry(Lines, Translations.Mark("Lines and timetables"), "B"),
            // TRANSLATORS: A name or label in the manager rail. Short text: keep the translation short too
            new ManagerEntry(Statistics, Translations.Mark("Statistics")),
            // TRANSLATORS: A name or label in the manager rail. Short text: keep the translation short too
            new ManagerEntry(Places, Translations.Mark("Places: districts")),
            // TRANSLATORS: A name or label in the manager rail. Short text: keep the translation short too
            new ManagerEntry(Emergency, Translations.Mark("Emergency")),
            // TRANSLATORS: A name or label in the manager rail. Short text: keep the translation short too
            new ManagerEntry(News, Translations.Mark("News")),
        };

        /// <summary>The managers, in the order of the rail.</summary>
        public static IReadOnlyList<ManagerEntry> All => s_All;

        public static ManagerEntry Find(string id)
        {
            foreach (ManagerEntry entry in s_All)
            {
                if (entry.Id == id) return entry;
            }

            return null;
        }

        public static bool IsManager(string id) => Find(id) != null;

        /// <summary>The rail is a thin strip of pictures while a tool is in hand, and whole otherwise.</summary>
        public static bool Folded(bool toolInHand) => toolInHand;

        /// <summary>
        /// Whether a tool being taken up closes the open manager: a manager does
        /// (the player is building now), unless pinned; other panels of the
        /// Manage slot are not the rail's to close.
        /// </summary>
        public static bool ClosesWhenToolTaken(string occupant, bool pinned) => !pinned && IsManager(occupant);
    }
}
