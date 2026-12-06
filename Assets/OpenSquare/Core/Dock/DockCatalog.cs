using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace OpenSquare.Core.Dock
{
    /// <summary>
    /// The build dock as data (issue #459): its categories, their tabs and the
    /// tabs' sections, and which tile goes where. The game's own are in
    /// <see cref="DockDefaults"/>; packages add or change them with their
    /// <c>dock</c> files (<see cref="DockContent"/>, docs/MODDING.md "The build dock").
    ///
    /// A tile is a HUD tool or a choice in its options, known by its id. It
    /// goes, best first, where its own entry says (<c>HudTool.Category</c>,
    /// <c>Tab</c>), where a tab or section names its id (<see cref="Place"/>),
    /// or where the tab that takes its toolbar group is (<see cref="OfGroup"/>).
    /// A tile may also be shown in other tabs (<see cref="PlacesOf"/>).
    /// </summary>
    public sealed class DockCatalog
    {
        /// <summary>Where a tool goes when nothing places it: More, plugins.</summary>
        public const string FallbackCategory = "more";
        public const string FallbackTab = "plugins";

        static readonly Regex s_Id = new Regex("^[a-z0-9][a-z0-9-]{0,63}$", RegexOptions.CultureInvariant);

        readonly List<DockCategory> m_Categories = new List<DockCategory>();
        readonly List<DockTab> m_Tabs = new List<DockTab>();
        readonly List<DockSection> m_Sections = new List<DockSection>();

        // The tool patterns of every tab and section, with when each entry was added (a later one wins a tie).
        readonly Dictionary<object, int> m_Added = new Dictionary<object, int>();
        int m_Serial;
        List<Pattern> m_Patterns;
        Dictionary<string, (string category, string tab)> m_Groups;

        readonly struct Pattern
        {
            public readonly string Text;
            public readonly DockPlace Place;
            public readonly bool Also;
            public readonly int Score;
            public readonly int Added;

            public Pattern(string text, DockPlace place, bool also, int added)
            {
                Text = text;
                Place = place;
                Also = also;
                Added = added;
                bool prefix = text.EndsWith("*", StringComparison.Ordinal);
                // The longer the match the better; an exact id beats a prefix of the same length.
                Score = prefix ? (text.Length - 1) * 2 : text.Length * 2 + 1;
            }

            public bool Matches(string id) => Text.EndsWith("*", StringComparison.Ordinal)
                ? id.StartsWith(Text.Substring(0, Text.Length - 1), StringComparison.Ordinal)
                : id == Text;
        }

        // ------------------------------------------------------------ in play

        static DockCatalog s_Current;

        /// <summary>The dock of the game in play: the game's own and its packages' (set when a game starts), else the game's own.</summary>
        public static DockCatalog Current
        {
            get => s_Current ??= DockDefaults.Build();
            set => s_Current = value;
        }

        /// <summary>A category, tab or section id: 1 to 64 of a-z, 0-9 and '-', starting with a letter or digit.</summary>
        public static bool IsValidId(string id) => id != null && s_Id.IsMatch(id);

        /// <summary>
        /// The key a rendered picture of a category, tab or section is known by
        /// when it names none (#466, #468): "dock/transport", "dock/transport/rail",
        /// "dock/transport/rail/high-speed". A tile's is its tool id.
        /// </summary>
        public static string PictureKey(string category, string tab, string section)
        {
            string key = "dock/" + category;
            if (tab != null) key += "/" + tab;
            if (section != null) key += "/" + section;
            return key;
        }

        // ------------------------------------------------------------ adding

        /// <summary>Adds a category, or replaces the one with its id (keeping its tabs).</summary>
        public void Add(DockCategory category)
        {
            if (category == null) throw new ArgumentNullException(nameof(category));
            int i = m_Categories.FindIndex(c => c.Id == category.Id);
            if (i >= 0) m_Categories[i] = category;
            else m_Categories.Add(category);
            Touch(category);
        }

        /// <summary>Adds a tab, or replaces the one with its category and id (keeping its sections).</summary>
        public void Add(DockTab tab)
        {
            if (tab == null) throw new ArgumentNullException(nameof(tab));
            int i = m_Tabs.FindIndex(t => t.Category == tab.Category && t.Id == tab.Id);
            if (i >= 0) m_Tabs[i] = tab;
            else m_Tabs.Add(tab);
            Touch(tab);
        }

        /// <summary>Adds a section, or replaces the one with its category, tab and id.</summary>
        public void Add(DockSection section)
        {
            if (section == null) throw new ArgumentNullException(nameof(section));
            int i = m_Sections.FindIndex(s => s.Category == section.Category && s.Tab == section.Tab && s.Id == section.Id);
            if (i >= 0) m_Sections[i] = section;
            else m_Sections.Add(section);
            Touch(section);
        }

        /// <summary>Says an entry changed (its tools or groups, after it was added): it now wins ties as the latest.</summary>
        public void Touch(object entry)
        {
            m_Added[entry] = ++m_Serial;
            m_Patterns = null;
            m_Groups = null;
        }

        // ------------------------------------------------------------ reading

        /// <summary>The categories, in their order.</summary>
        public IReadOnlyList<DockCategory> Categories => Ordered(m_Categories, c => c.Order);

        /// <summary>Every tab of every category.</summary>
        public IReadOnlyList<DockTab> AllTabs => m_Tabs;

        /// <summary>Every section of every tab.</summary>
        public IReadOnlyList<DockSection> AllSections => m_Sections;

        public DockCategory Category(string id) => m_Categories.Find(c => c.Id == id);

        public DockTab Tab(string category, string id) => m_Tabs.Find(t => t.Category == category && t.Id == id);

        public DockSection Section(string category, string tab, string id) =>
            m_Sections.Find(s => s.Category == category && s.Tab == tab && s.Id == id);

        /// <summary>A category's tabs, in their order.</summary>
        public IReadOnlyList<DockTab> TabsOf(string category) => Ordered(m_Tabs.Where(t => t.Category == category), t => t.Order);

        /// <summary>A tab's sections, in their order.</summary>
        public IReadOnlyList<DockSection> SectionsOf(string category, string tab) =>
            Ordered(m_Sections.Where(s => s.Category == category && s.Tab == tab), s => s.Order);

        /// <summary>The toolbar groups some tab takes.</summary>
        public IEnumerable<string> Groups => GroupTable().Keys;

        /// <summary>
        /// The category and tab of today's toolbar group: the tab that lists it
        /// in its <see cref="DockTab.Groups"/>. A group no tab takes (a plugin's
        /// own) goes under More, plugins.
        /// </summary>
        public (string category, string tab) OfGroup(string group) =>
            group != null && GroupTable().TryGetValue(group, out (string category, string tab) found) ? found : (FallbackCategory, FallbackTab);

        /// <summary>Whether some tab takes <paramref name="group"/>.</summary>
        public bool TakesGroup(string group) => group != null && GroupTable().ContainsKey(group);

        /// <summary>
        /// Where a tab or section places the tool <paramref name="toolId"/>
        /// (<see cref="DockTab.Tools"/>): the longest pattern that matches, an
        /// exact id before a prefix, the latest added on a tie. Null when none does.
        /// </summary>
        public DockPlace? Place(string toolId)
        {
            Pattern? best = Best(toolId, p => !p.Also);
            return best?.Place;
        }

        /// <summary>
        /// Where an entry goes, filling what it leaves out (null): its category
        /// and tab from the tab or section that names <paramref name="id"/> (<see cref="Place"/>),
        /// else from the tab that takes its <paramref name="group"/> (an entry
        /// that names only its tab keeps it, in the group's category); its tab with
        /// the category (the category's first when the entry named another);
        /// its section from the sections of that tab that name the id.
        /// </summary>
        public DockPlace Resolve(string id, string group, string category = null, string tab = null, string section = null)
        {
            if (category == null)
            {
                // An entry that names its tab alone keeps it, in its group's category.
                if (tab == null && Place(id) is DockPlace placed)
                {
                    category = placed.Category;
                    tab = placed.Tab;
                    section ??= placed.Section;
                }
                else
                {
                    (string c, string t) = OfGroup(group);
                    category = c;
                    tab ??= t;
                }
            }

            if (tab == null)
            {
                (string c, string t) = OfGroup(group);
                IReadOnlyList<DockTab> tabs = TabsOf(category);
                tab = c == category ? t : tabs.Count > 0 ? tabs[0].Id : FallbackTab;
            }

            section ??= SectionOf(id, category, tab);
            return new DockPlace(category, tab, section);
        }

        /// <summary>
        /// Every place the tile of <paramref name="toolId"/> is shown, its own
        /// (<paramref name="own"/>) first, then those that show it as well
        /// (<see cref="DockTab.Also"/>), each once.
        /// </summary>
        public IReadOnlyList<DockPlace> PlacesOf(string toolId, DockPlace own)
        {
            var places = new List<DockPlace> { own };
            if (toolId == null) return places;
            foreach (Pattern p in Patterns())
            {
                if (!p.Also || !p.Matches(toolId)) continue;
                if (!places.Any(x => x.Category == p.Place.Category && x.Tab == p.Place.Tab)) places.Add(p.Place);
            }

            return places;
        }

        /// <summary>
        /// The section of tab <paramref name="category"/>/<paramref name="tab"/>
        /// that holds <paramref name="toolId"/>, by the best pattern inside that
        /// tab, or null when none of its sections names the tool.
        /// </summary>
        public string SectionOf(string toolId, string category, string tab)
        {
            if (toolId == null || category == null || tab == null) return null;
            Pattern? best = Best(toolId, p => p.Place.Section != null && p.Place.Category == category && p.Place.Tab == tab);
            return best?.Place.Section;
        }

        /// <summary>
        /// Where a transit mode's tools go (#419, #434): the section, or else
        /// the tab, that lists <paramref name="mode"/> (kebab case, "light-rail").
        /// Null when none does.
        /// </summary>
        public DockPlace? PlaceOfMode(string mode)
        {
            if (string.IsNullOrEmpty(mode)) return null;
            foreach (DockSection s in m_Sections)
            {
                if (s.Modes.Contains(mode)) return new DockPlace(s.Category, s.Tab, s.Id);
            }

            foreach (DockTab t in m_Tabs)
            {
                if (t.Modes.Contains(mode)) return new DockPlace(t.Category, t.Id);
            }

            return null;
        }

        /// <summary>The modes a tab is for: its own and its sections'.</summary>
        public IReadOnlyList<string> ModesOf(string category, string tab)
        {
            var modes = new List<string>();
            DockTab t = Tab(category, tab);
            if (t != null) modes.AddRange(t.Modes);
            foreach (DockSection s in SectionsOf(category, tab))
            {
                foreach (string m in s.Modes)
                {
                    if (!modes.Contains(m)) modes.Add(m);
                }
            }

            return modes;
        }

        /// <summary>
        /// What is wrong with the catalogue, in English: a tab of no category,
        /// a section of no tab, a group or mode two tabs claim, a bad id. Empty when sound.
        /// </summary>
        public List<string> Check()
        {
            var errors = new List<string>();
            foreach (DockCategory c in m_Categories)
            {
                if (!IsValidId(c.Id)) errors.Add($"category '{c.Id}': not a valid id");
            }

            foreach (DockTab t in m_Tabs)
            {
                if (!IsValidId(t.Id)) errors.Add($"tab '{t}': not a valid id");
                if (Category(t.Category) == null) errors.Add($"tab '{t}': no category '{t.Category}'");
            }

            foreach (DockSection s in m_Sections)
            {
                if (!IsValidId(s.Id)) errors.Add($"section '{s}': not a valid id");
                if (Tab(s.Category, s.Tab) == null) errors.Add($"section '{s}': no tab '{s.Category}/{s.Tab}'");
            }

            var groups = new Dictionary<string, DockTab>(StringComparer.Ordinal);
            foreach (DockTab t in m_Tabs)
            {
                foreach (string g in t.Groups)
                {
                    if (groups.TryGetValue(g, out DockTab other) && other != t) errors.Add($"group '{g}': taken by both {other} and {t}");
                    else groups[g] = t;
                }
            }

            var modes = new Dictionary<string, string>(StringComparer.Ordinal);
            void Claim(string mode, string by)
            {
                if (modes.TryGetValue(mode, out string other)) errors.Add($"mode '{mode}': claimed by both {other} and {by}");
                else modes[mode] = by;
            }

            foreach (DockTab t in m_Tabs) t.Modes.ForEach(m => Claim(m, t.ToString()));
            foreach (DockSection s in m_Sections) s.Modes.ForEach(m => Claim(m, s.ToString()));
            return errors;
        }

        // ------------------------------------------------------------ inside

        Pattern? Best(string toolId, Func<Pattern, bool> which)
        {
            if (toolId == null) return null;
            Pattern? best = null;
            foreach (Pattern p in Patterns())
            {
                if (!which(p) || !p.Matches(toolId)) continue;
                if (best == null || p.Score > best.Value.Score || (p.Score == best.Value.Score && p.Added > best.Value.Added)) best = p;
            }

            return best;
        }

        List<Pattern> Patterns()
        {
            if (m_Patterns != null) return m_Patterns;
            var patterns = new List<Pattern>();
            foreach (DockTab t in m_Tabs)
            {
                int added = AddedAt(t);
                var place = new DockPlace(t.Category, t.Id);
                foreach (string text in t.Tools) if (!string.IsNullOrEmpty(text)) patterns.Add(new Pattern(text, place, false, added));
                foreach (string text in t.Also) if (!string.IsNullOrEmpty(text)) patterns.Add(new Pattern(text, place, true, added));
            }

            foreach (DockSection s in m_Sections)
            {
                int added = AddedAt(s);
                var place = new DockPlace(s.Category, s.Tab, s.Id);
                foreach (string text in s.Tools) if (!string.IsNullOrEmpty(text)) patterns.Add(new Pattern(text, place, false, added));
                foreach (string text in s.Also) if (!string.IsNullOrEmpty(text)) patterns.Add(new Pattern(text, place, true, added));
            }

            return m_Patterns = patterns;
        }

        int AddedAt(object entry) => m_Added.TryGetValue(entry, out int at) ? at : 0;

        Dictionary<string, (string category, string tab)> GroupTable()
        {
            if (m_Groups != null) return m_Groups;
            var groups = new Dictionary<string, (string category, string tab)>(StringComparer.Ordinal);
            // The latest added tab wins a group two tabs claim (a package's over the game's own).
            foreach (DockTab t in m_Tabs.OrderBy(AddedAt))
            {
                foreach (string g in t.Groups)
                {
                    if (!string.IsNullOrEmpty(g)) groups[g] = (t.Category, t.Id);
                }
            }

            return m_Groups = groups;
        }

        static IReadOnlyList<T> Ordered<T>(IEnumerable<T> items, Func<T, int> order) =>
            items.Select((item, i) => (item, i)).OrderBy(x => order(x.item)).ThenBy(x => x.i).Select(x => x.item).ToList();
    }
}
