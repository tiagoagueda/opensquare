using System.Collections.Generic;
using System.Linq;
using OpenSquare.Core.Dock;
using OpenSquare.Core.Keys;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Rules;
using OpenSquare.Presentation.Tools;
using Unity.Entities;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// The build dock (issues #460, #461, #462, #464, #419): a strip of the
    /// dock's categories (<see cref="DockCatalog"/>) with the tool search and
    /// the lens button at its end, and above it the tray of the open category:
    /// its tabs with their names, one scrolling row of tiles (pictures, the
    /// player's favourites and the tools they used last first, by section), and
    /// the options card of the tab and the tool in hand at the right
    /// (<see cref="OptionsCard"/>). Names and prices show on mouse-over (#470).
    /// The strip is <c>m_Toolbar</c> and the tray <c>m_Submenu</c>, built in
    /// <c>Hud.Layout.cs</c>. Part of <see cref="Hud"/>.
    /// </summary>
    public sealed partial class Hud
    {
        /// <summary>The open category, or null while the tray is closed.</summary>
        string m_DockCategory;

        /// <summary>The tab the tray shows, as last built (read each frame without looking it up).</summary>
        string m_DockOpenTab;

        /// <summary>The tab last open in each category.</summary>
        readonly Dictionary<string, string> m_DockTabOf = new Dictionary<string, string>();

        // What each tab and category holds, from the registry: rebuilt with the strip.
        readonly Dictionary<string, List<HudTool>> m_DockTools = new Dictionary<string, List<HudTool>>();
        readonly Dictionary<string, List<HudMenuOption>> m_DockTileOptions = new Dictionary<string, List<HudMenuOption>>();
        readonly Dictionary<string, List<HudTool>> m_DockCategoryTools = new Dictionary<string, List<HudTool>>();
        readonly Dictionary<string, List<HudMenuOption>> m_DockCategoryOptions = new Dictionary<string, List<HudMenuOption>>();
        readonly Dictionary<string, Core.Politics.RoleStanding> m_DockStanding = new Dictionary<string, Core.Politics.RoleStanding>();

        readonly List<(DockCategory category, Button button)> m_DockCategoryButtons = new List<(DockCategory, Button)>();
        readonly List<(DockTab tab, Button button)> m_DockTabButtons = new List<(DockTab, Button)>();

        /// <summary>The tool in hand when last looked, so a new one opens its tab and is noted as used.</summary>
        HudTool m_DockInHand;

        /// <summary>The tiles' order of the tab shown, kept while it stays open so a tile does not move under the pointer.</summary>
        string m_DockOrderKey;
        List<string> m_DockOrder;

        /// <summary>The card's rarer rows are unfolded ("More").</summary>
        bool m_DockCardMore;

        float m_DockNextLockCheck;

        static readonly List<HudTool> s_NoTools = new List<HudTool>();
        static readonly List<HudMenuOption> s_NoOptions = new List<HudMenuOption>();

        static string TabKey(string category, string tab) => category + "/" + tab;

        // ---------- The strip ----------

        void RebuildToolbar()
        {
            m_ToolbarDirty = false;
            AttachPanels();
            m_Toolbar.Clear();
            m_ToolButtons.Clear();
            m_MenuButtons.Clear();
            m_DockCategoryButtons.Clear();
            IndexDock();

            // The categories, in the dock's order; one with nothing in this city is not shown. Co-op roles (#464): another
            // role's stays in its place, dimmed (os-other-role), its tooltip naming who holds it.
            var categories = Ui.Box("os-tool-group", "os-dock-categories");
            var buttons = Ui.Box("os-tool-group-buttons");
            foreach (DockCategory category in DockCatalog.Current.Categories)
            {
                if (FirstTabWithTiles(category.Id) == null) continue;
                DockCategory c = category;
                Button b = null;
                b = new Button(() =>
                {
                    if (!b.ClassListContains("os-locked")) ToggleDockCategory(c.Id);
                });
                b.name = "dock." + c.Id; // for scripted runs (-osuiscript)
                b.AddToClassList("os-tool");
                b.AddToClassList("os-menu-button");
                b.AddToClassList("os-dock-category");
                b.Add(new Icon(c.Icon));
                DockPictures.OfDock(b, c.Id);
                var caret = Ui.Box("os-menu-caret");
                caret.pickingMode = PickingMode.Ignore;
                b.Add(caret);
                bool others = m_DockStanding.TryGetValue(c.Id, out Core.Politics.RoleStanding standing) && standing == Core.Politics.RoleStanding.Others;
                b.EnableInClassList("os-other-role", others);
                b.tooltip = DockTooltip(c.Name, others, CategoryTools(c.Id));
                AddCategoryKey(b, m_DockCategoryButtons.Count);   // its key, on mouse-over (Hud.Keys.cs)
                buttons.Add(b);
                m_DockCategoryButtons.Add((c, b));
            }

            categories.Add(buttons);
            m_Toolbar.Add(categories);
            m_Toolbar.Add(BuildDockEnd());

            // The tool search (#693).
            var search = new Button(OpenToolSearch) { name = "search" };
            search.AddToClassList("os-tool");
            search.Add(new Icon(IconKind.Search));
            Ui.LocaliseTooltip(search, "Find a tool or panel (Ctrl+F)");
            var searchGroup = Ui.Box("os-tool-group");
            searchGroup.Add(Ui.Box("os-tool-group-buttons").With(search));
            m_Toolbar.Add(searchGroup);

            // The lens (map modes).
            var overlays = Ui.Box("os-tool-group");
            m_OverlayButton = new Button(ToggleOverlayPopup) { name = "overlays" };
            m_OverlayButton.AddToClassList("os-tool");
            m_OverlayButton.Add(new Icon(IconKind.Layers));
            // TRANSLATORS: A tooltip in the hud. Short text: keep the translation short too
            Ui.LocaliseTooltip(m_OverlayButton, "Overlays");
            overlays.Add(Ui.Box("os-tool-group-buttons").With(m_OverlayButton));
            overlays.AddToClassList("os-last");
            m_Toolbar.Add(overlays);

            if (m_DockCategory != null && FirstTabWithTiles(m_DockCategory) == null) CloseDock();
            m_DockOrderKey = null; // the registry changed: the tiles are ordered again
            m_DockNextLockCheck = 0f;
            BuildSubmenu();
        }

        /// <summary>Which tiles each tab and category holds: a tool in every tab it shows in, an option of a tile row in its own.</summary>
        void IndexDock()
        {
            m_DockTools.Clear();
            m_DockTileOptions.Clear();
            m_DockCategoryTools.Clear();
            m_DockCategoryOptions.Clear();
            m_DockStanding.Clear();
            foreach (HudTool tool in HudRegistry.Tools)
            {
                if (DockDefaults.IsManager(tool.Id)) continue; // on the Manage rail (#457)
                foreach (DockPlace place in HudRegistry.PlacesOf(tool))
                {
                    if (place.Category == null || place.Tab == null) continue;
                    Add(m_DockTools, TabKey(place.Category, place.Tab), tool);
                    Add(m_DockCategoryTools, place.Category, tool);
                }
            }

            foreach (HudMenuOption option in HudRegistry.Options)
            {
                if (option.Category == null || option.Tab == null || !DockTray.IsTileRow(option.Row)) continue;
                Add(m_DockTileOptions, TabKey(option.Category, option.Tab), option);
                Add(m_DockCategoryOptions, option.Category, option);
            }

            // Co-op roles (#464): whose each category and tab is, worked out when offices change hands (FollowRoles rebuilds).
            foreach (KeyValuePair<string, List<HudTool>> tab in m_DockTools) m_DockStanding[tab.Key] = GroupStanding(tab.Value);
            foreach (KeyValuePair<string, List<HudTool>> category in m_DockCategoryTools) m_DockStanding[category.Key] = GroupStanding(category.Value);
        }

        static void Add<T>(Dictionary<string, List<T>> map, string key, T item)
        {
            if (!map.TryGetValue(key, out List<T> list)) map[key] = list = new List<T>();
            if (!list.Contains(item)) list.Add(item);
        }

        List<HudTool> TabTools(string category, string tab) =>
            m_DockTools.TryGetValue(TabKey(category, tab), out List<HudTool> list) ? list : s_NoTools;

        List<HudMenuOption> TabTileOptions(string category, string tab) =>
            m_DockTileOptions.TryGetValue(TabKey(category, tab), out List<HudMenuOption> list) ? list : s_NoOptions;

        List<HudTool> CategoryTools(string category) =>
            m_DockCategoryTools.TryGetValue(category, out List<HudTool> list) ? list : s_NoTools;

        List<HudMenuOption> CategoryOptions(string category) =>
            m_DockCategoryOptions.TryGetValue(category, out List<HudMenuOption> list) ? list : s_NoOptions;

        bool HasTiles(string category, string tab) => TabTools(category, tab).Count > 0 || TabTileOptions(category, tab).Count > 0;

        /// <summary>The first tab of the category with anything in it, or null: a category or tab with nothing is not shown.</summary>
        string FirstTabWithTiles(string category)
        {
            foreach (DockTab tab in DockCatalog.Current.TabsOf(category))
            {
                if (HasTiles(category, tab.Id)) return tab.Id;
            }

            return null;
        }

        /// <summary>The tab the tray shows for the open category: the one last open there, else its first.</summary>
        string OpenDockTabId()
        {
            if (m_DockCategory == null) return null;
            if (m_DockTabOf.TryGetValue(m_DockCategory, out string tab) && tab != null && DockCatalog.Current.Tab(m_DockCategory, tab) != null && HasTiles(m_DockCategory, tab)) return tab;
            return FirstTabWithTiles(m_DockCategory);
        }

        /// <summary>A category's or tab's tooltip: its name, and in co-op whose it is when another office's.</summary>
        static string DockTooltip(string englishName, bool others, List<HudTool> tools) =>
            others ? NotYours(Translations.T(englishName), tools.Select(t => t.Id)) : Translations.T(englishName);

        // ---------- Opening and closing ----------

        void ToggleDockCategory(string category)
        {
            if (m_DockCategory == category)
            {
                CloseDock();
                return;
            }

            m_DockCategory = category;
            OpenDockTab(category, OpenDockTabId());
        }

        /// <summary>Opens the tray at a tab (null: the category's usual one); scripted runs open a tool's tab so (HudScript).</summary>
        internal void OpenDockTab(string category, string tab)
        {
            if (category == null || FirstTabWithTiles(category) == null) return;
            m_DockCategory = category;
            if (tab != null && HasTiles(category, tab)) m_DockTabOf[category] = tab;
            tab = OpenDockTabId();
            m_OpenMenu = TabKey(category, tab);
            if (m_OverlayPopup != null) m_OverlayPopup.SetShown(false);
            BuildSubmenu();
        }

        void CloseDock()
        {
            m_DockCategory = null;
            m_OpenMenu = null;
            BuildSubmenu();
        }

        /// <summary>
        /// Opens the tray where a toolbar group's tools are (null closes it): at the tool of the group in hand,
        /// unless the open tab already shows it, else at the tab that takes the group. Only one is open at a time, and
        /// never with the overlay list. (The name is the toolbar's: Esc, the tool search and a tool's key call it.)
        /// </summary>
        void SetOpenMenu(string group)
        {
            if (group == null)
            {
                CloseDock();
                return;
            }

            HudTool inHand = HudRegistry.Tools.FirstOrDefault(t => t.Group == group && t.IsActive());
            if (inHand != null)
            {
                if (DockDefaults.IsManager(inHand.Id)) return; // a manager opens on its rail (#457), not in the tray
                ShowTool(inHand);
                m_OpenMenu = group;
                return;
            }

            HudMenu menu = HudRegistry.MenuOf(group);
            (string category, string tab) = menu?.Category != null ? (menu.Category, menu.Tab) : DockCatalog.Current.OfGroup(group);
            OpenDockTab(category, tab);
            m_OpenMenu = group;
        }

        /// <summary>Opens the tray at the tool's own tab, unless the tab open shows it; then only builds the tray again.</summary>
        void ShowTool(HudTool tool)
        {
            string tab = OpenDockTabId();
            if (tab != null && TabTools(m_DockCategory, tab).Contains(tool)) BuildSubmenu();
            else OpenDockTab(tool.Category, tool.Tab);
        }

        void CycleDockTab(int step)
        {
            if (m_DockCategory == null) return;
            List<string> tabs = DockCatalog.Current.TabsOf(m_DockCategory).Where(t => HasTiles(m_DockCategory, t.Id)).Select(t => t.Id).ToList();
            if (tabs.Count < 2) return;
            int at = tabs.IndexOf(OpenDockTabId());
            OpenDockTab(m_DockCategory, tabs[((at + step) % tabs.Count + tabs.Count) % tabs.Count]);
        }

        // ---------- The tray ----------

        /// <summary>Whether the open tray holds an option: its tab's, or one of the tool in hand's group that can act on what is in hand.</summary>
        bool InTray(HudMenuOption o, string tab) =>
            (o.Category == m_DockCategory && o.Tab == tab)
            || (m_DockInHand != null && (o.Group == m_DockInHand.Group ? o.Group != "Roads" || !TrackInHand || DockTray.ActsOnTrack(o.Id, o.Row) : GoesWithTrack(o.Group, o.Row, m_DockInHand.Group)));

        /// <summary>Whether the road tool draws railway track (tram track in a street is the street's).</summary>
        static bool TrackInHand => RoadTool.Section?.Network == Core.Roads.Lanes.TrackNetwork.Rail;

        /// <summary>
        /// Whether a row of the roads menu goes with track in hand too (#1763). Track is drawn with the road tool, so the
        /// height, the bridge and everything about a tunnel are asked of it in the roads menu's own rows,
        /// whichever of the two menus' tools counts as the one in hand.
        /// </summary>
        public static bool GoesWithTrack(string group, string row, string inHand) => group == "Roads" && inHand == "Tracks"
            && row is "height" or "bridge" or "dig" or "bores" or "tunnel-form" or "tunnel-sidewalks" or "tunnel-overhead" or "tunnel-mooring"
                or "tunnel-fittings" or "tunnel-entrance" or "tunnel-services" or "tunnel-lines" or "tunnel-ramps" or "tunnel-mouth";

        // Which options of the open tray are shown (the variant row of the family in hand, #601), as built.
        int m_ShownOptions;

        int ShownOptions()
        {
            int signature = 17;
            if (m_DockCategory == null) return signature;
            string tab = m_DockOpenTab;
            IReadOnlyList<HudMenuOption> options = HudRegistry.Options;
            for (int i = 0; i < options.Count; i++)
            {
                HudMenuOption o = options[i];
                if (o.Shown == null || !InTray(o, tab) || !o.Shown()) continue;
                // Its picture too: a button may show what it was set to (a yard track's use, #1363).
                signature = (signature * 31 + i + 1) * 31 + (o.LucideIcon?.GetHashCode() ?? 0);
            }

            return signature;
        }

        void BuildSubmenu()
        {
            if (m_Submenu == null)
            {
                return;
            }

            // The strip's one tool button is Bulldoze; the tray's and the favourites' are made again here.
            m_ToolButtons.Clear();
            if (m_DockBulldoze.button != null) m_ToolButtons.Add(m_DockBulldoze);
            m_OptionElements.Clear();
            m_DockTabButtons.Clear();
            string category = m_DockCategory;
            string tab = OpenDockTabId();
            m_DockOpenTab = tab;
            BuildFavourites();
            m_ShownOptions = ShownOptions();
            m_Submenu.Clear();
            m_SubmenuRows = null;
            m_Submenu.SetShown(category != null && tab != null);
            if (category == null || tab == null)
            {
                ReportDockTray();
                return;
            }

            m_Submenu.AddToClassList("os-dock-tray");

            // The tabs, with their names (Tab and Shift+Tab step through them).
            var tabs = Ui.Box("os-dock-tabs");
            foreach (DockTab t in DockCatalog.Current.TabsOf(category))
            {
                if (!HasTiles(category, t.Id)) continue;
                DockTab shown = t;
                var b = new Button(() => OpenDockTab(category, shown.Id)) { name = "dock." + TabKey(category, shown.Id) };
                b.AddToClassList("os-dock-tab");
                b.EnableInClassList("os-open", shown.Id == tab);
                var picture = Ui.Box("os-dock-tab-picture");
                picture.pickingMode = PickingMode.Ignore;
                picture.Add(new Icon(shown.Icon));
                DockPictures.OfDock(picture, category, shown.Id);
                b.Add(picture);
                Label name = Ui.Raw(Translations.T(shown.Name), "os-dock-tab-name");
                name.pickingMode = PickingMode.Ignore;
                b.Add(name);
                bool others = m_DockStanding.TryGetValue(TabKey(category, shown.Id), out Core.Politics.RoleStanding standing) && standing == Core.Politics.RoleStanding.Others;
                b.EnableInClassList("os-other-role", others);
                if (others) b.tooltip = DockTooltip(shown.Name, true, TabTools(category, shown.Id));
                tabs.Add(b);
                m_DockTabButtons.Add((shown, b));
            }

            m_Submenu.Add(tabs);

            // Co-op roles (#464): a tab that is wholly another office's says whose, in the tray.
            DockTab open = DockCatalog.Current.Tab(category, tab);
            if (open != null && m_DockStanding.TryGetValue(TabKey(category, tab), out Core.Politics.RoleStanding tabStanding) && tabStanding == Core.Politics.RoleStanding.Others)
            {
                m_Submenu.Add(Ui.Raw(DockTooltip(open.Name, true, TabTools(category, tab)), "os-note", "os-dock-note"));
            }

            var body = Ui.Box("os-dock-body");
            body.Add(BuildTiles(category, tab));

            // The options card (#462): the tab's settings and the tool in hand's, rarer rows under More.
            List<HudMenuOption> card = HudRegistry.Options
                .Where(o => !DockTray.IsTileRow(o.Row) && InTray(o, tab) && (o.Shown == null || o.Shown()))
                .ToList();
            // Track in hand can bring the roads menu's slopes beside the tracks menu's own: one of each is shown.
            var inCard = new HashSet<string>(card.Where(o => o.Id != null).Select(o => o.Id));
            List<List<HudMenuOption>> rows = card
                .Where(o => !DockTray.HasTrackTwin(o.Id, inCard))
                .GroupBy(o => (o.Group ?? string.Empty) + "\n" + (o.Row ?? string.Empty))
                .OrderBy(g => g.Min(o => o.Order))
                .Select(g => g.OrderBy(o => o.Order).ToList())
                .ToList();
            if (rows.Count > 0)
            {
                body.Add(OptionsCard.Build(rows, o => OptionElement(o), m_DockCardMore, () =>
                {
                    m_DockCardMore = !m_DockCardMore;
                    BuildSubmenu();
                }, out ScrollView scroll));
                m_SubmenuRows = scroll;
                m_SubmenuRowsMax = -1f;
            }

            m_Submenu.Add(body);
            PlaceSubmenu();
        }

        /// <summary>One scrolling row of the tab's tiles, by section (a section with nothing is not shown), each with its picture.</summary>
        VisualElement BuildTiles(string category, string tab)
        {
            var scroll = new ScrollView(ScrollViewMode.Horizontal)
            {
                verticalScrollerVisibility = ScrollerVisibility.Hidden,
                horizontalScrollerVisibility = ScrollerVisibility.Auto,
            };
            scroll.AddToClassList("os-dock-tiles");

            // The tiles: the tools shown here, and the options that pick what to build (presets, props, a service's buildings).
            var tiles = new List<(string id, string section, HudTool tool, HudMenuOption option)>();
            foreach (HudTool tool in TabTools(category, tab))
            {
                string section = tool.Category == category && tool.Tab == tab ? tool.Section : HudRegistry.PlacesOf(tool).FirstOrDefault(p => p.Category == category && p.Tab == tab).Section;
                tiles.Add((tool.Id, section, tool, null));
            }

            foreach (HudMenuOption option in HudRegistry.Options.Where(o => DockTray.IsTileRow(o.Row) && InTray(o, tab)).OrderBy(o => o.Order))
            {
                if (option.Shown != null && !option.Shown()) continue;
                if (tiles.Any(x => x.id == option.Id)) continue;
                tiles.Add((option.Id, option.Category == category && option.Tab == tab ? option.Section : null, null, option));
            }

            // Favourites, then the tools used last, then the rest; kept while the tab stays open.
            string key = TabKey(category, tab);
            List<string> ids = tiles.Select(x => x.id).ToList();
            if (m_DockOrderKey != key || m_DockOrder == null || m_DockOrder.Count != ids.Count || ids.Any(id => !m_DockOrder.Contains(id)))
            {
                m_DockOrderKey = key;
                m_DockOrder = DockTray.Order(ids, UserSettings.Current.Favourites, UserSettings.Current.RecentTools);
            }

            tiles = tiles.OrderBy(x => m_DockOrder.IndexOf(x.id)).ToList();

            IReadOnlyList<DockSection> sections = DockCatalog.Current.SectionsOf(category, tab);
            var groups = new List<(DockSection section, VisualElement box)>();
            VisualElement BoxOf(string sectionId)
            {
                DockSection section = sectionId == null ? null : sections.FirstOrDefault(s => s.Id == sectionId);
                foreach (var group in groups)
                {
                    if (group.section == section) return group.box;
                }

                var made = Ui.Box("os-dock-section");
                if (section != null)
                {
                    // The section's picture, its name on mouse-over: no words under tiles (#470).
                    made.AddToClassList("os-dock-section-named");
                    var head = Ui.Box("os-dock-section-head");
                    head.Add(new Icon(section.Icon));
                    head.tooltip = Translations.T(section.Name);
                    made.Add(head);
                }

                groups.Add((section, made));
                return made;
            }

            foreach (var tile in tiles)
            {
                BoxOf(tile.section).Add(tile.tool != null ? ToolButton(tile.tool, true) : OptionElement(tile.option, true));
            }

            // Tiles of no section first, then the sections in their order.
            foreach (var group in groups.OrderBy(g => g.section == null ? int.MinValue : g.section.Order))
            {
                scroll.Add(group.box);
            }

            return scroll;
        }

        /// <summary>Keeps the options card's rows below the screen's middle, where the camera looks and a road starts (#875); they scroll beyond.</summary>
        void PlaceSubmenu()
        {
            if (m_Submenu == null || m_DockCategory == null || m_Submenu.parent == null || m_SubmenuRows == null || m_SubmenuRows.panel == null) return;
            float middle = m_Submenu.panel.visualTree.layout.height * 0.5f;
            float above = m_SubmenuRows.worldBound.yMin - m_Submenu.worldBound.yMin; // the tabs and the padding
            float most = Mathf.Max(SubmenuRowsMin, m_Submenu.worldBound.yMax - middle - above - 16f);
            if (float.IsNaN(most) || Mathf.Abs(most - m_SubmenuRowsMax) <= 0.5f) return;
            m_SubmenuRowsMax = most;
            m_SubmenuRows.style.maxHeight = most;
        }

        /// <summary>Tells the layout where the tray is, so the cards on the left rise above it (M13 w8 U, #829).</summary>
        void ReportDockTray()
        {
            bool open = m_Submenu != null && m_Submenu.panel != null && !m_Submenu.ClassListContains("os-hidden");
            HudLayout.SetDockTray(open ? m_Submenu.worldBound : Rect.zero);
        }

        /// <summary>The least height of the card's rows, on a small screen (about two rows).</summary>
        const float SubmenuRowsMin = 96f;

        /// <summary>Remembers a tile the player used, for the tabs to show it first next time (#460).</summary>
        static void NoteUsed(string id)
        {
            UserSettings settings = UserSettings.Current;
            if (DockTray.Used(ref settings.RecentTools, id)) settings.Save();
        }

        // ---------- Undo and Bulldoze, at the strip's end (#460) ----------

        Button m_DockUndo;
        Icon m_DockUndoIcon;
        (HudTool tool, Button button) m_DockBulldoze;

        /// <summary>Undo (BuildUndo, #484) and Bulldoze, always at hand at the right of the categories.</summary>
        VisualElement BuildDockEnd()
        {
            var end = Ui.Box("os-tool-group", "os-dock-end");
            var buttons = Ui.Box("os-tool-group-buttons");
            m_DockUndoIcon = new Icon("undo-2");
            m_DockUndo = new Button(() =>
            {
                if (Commands.BuildUndo.CanUndo) Commands.BuildUndo.Undo();
            }) { name = "undo" };
            m_DockUndo.AddToClassList("os-tool");
            m_DockUndo.Add(m_DockUndoIcon);
            buttons.Add(m_DockUndo);
            Commands.BuildUndo.Changed -= RefreshDockUndo;
            Commands.BuildUndo.Changed += RefreshDockUndo;
            RefreshDockUndo();

            m_DockBulldoze = default;
            HudTool bulldoze = HudRegistry.Tools.FirstOrDefault(t => t.Id == BulldozeToolId);
            if (bulldoze != null)
            {
                Button b = ToolButton(bulldoze);
                m_DockBulldoze = (bulldoze, b);
                buttons.Add(b);
            }

            end.Add(buttons);
            return end;
        }

        /// <summary>The tool the strip's Bulldoze button takes in hand (roads, and what stands on them).</summary>
        const string BulldozeToolId = "road.bulldoze";

        /// <summary>Undo shows what it would take back, and is greyed when there is nothing.</summary>
        void RefreshDockUndo()
        {
            if (m_DockUndo == null) return;
            m_DockUndo.EnableInClassList("os-locked", !Commands.BuildUndo.CanUndo);
            m_DockUndo.tooltip = Commands.BuildUndo.Tooltip();
            string icon = Commands.BuildUndo.Icon();
            if (!string.IsNullOrEmpty(icon)) m_DockUndoIcon.GlyphName = icon;
        }

        // ---------- Each frame (HudDockDriver) ----------

        /// <summary>The tool in hand opens its tab; Tab steps through the tabs; the strip and tabs show what is on, lit, locked.</summary>
        internal void DockFrame()
        {
            if (m_Root == null || m_Toolbar == null) return;

            HudTool inHand = null;
            IReadOnlyList<HudTool> all = HudRegistry.Tools;
            for (int i = 0; i < all.Count && inHand == null; i++)
            {
                if (all[i].IsActive()) inHand = all[i];
            }

            if (inHand != m_DockInHand)
            {
                m_DockInHand = inHand;
                if (inHand != null && !DockDefaults.IsManager(inHand.Id)) // a manager opens on its rail, not in the tray
                {
                    NoteUsed(inHand.Id);
                    ShowTool(inHand); // its tab, its options
                }
                else if (m_DockCategory != null)
                {
                    BuildSubmenu(); // the card drops the options of the tool put down
                }
            }

            // Tab and Shift+Tab: the next tab of the open category; not while the parallel tool uses Tab for its strands.
            Keyboard keyboard = GameConsole.OwnsKeyboard || ToolCoordinator.TextInputActive ? null : Keyboard.current;
            if (keyboard != null && m_DockCategory != null && m_PauseMenu == null && inHand?.Group != "Parallel")
            {
                if (KeyInput.Pressed(KeyIds.TabNext, keyboard)) CycleDockTab(1);
                else if (KeyInput.Pressed(KeyIds.TabPrevious, keyboard)) CycleDockTab(-1);
            }

            DockCategoryKeys(keyboard); // Shift+1 to Shift+7: a category (Hud.Keys.cs)

            string openTab = m_DockOpenTab;
            foreach ((DockCategory category, Button button) in m_DockCategoryButtons)
            {
                bool open = m_DockCategory == category.Id;
                List<HudTool> tools = CategoryTools(category.Id);
                button.EnableInClassList("os-on", inHand != null && tools.Contains(inHand));
                button.EnableInClassList("os-open", open);
                // A tutorial pointing at a tile lights its category until it is open, then its tab.
                button.EnableInClassList("os-highlight", !open && AnyLit(tools, CategoryOptions(category.Id)));
            }

            foreach ((DockTab tab, Button button) in m_DockTabButtons)
            {
                List<HudTool> tools = TabTools(tab.Category, tab.Id);
                button.EnableInClassList("os-on", inHand != null && tools.Contains(inHand));
                button.EnableInClassList("os-highlight", tab.Id != openTab && AnyLit(tools, TabTileOptions(tab.Category, tab.Id)));
            }

            if (Time.unscaledTime >= m_DockNextLockCheck)
            {
                m_DockNextLockCheck = Time.unscaledTime + 0.25f;
                RefreshDockLocks();
            }
        }

        static bool AnyLit(List<HudTool> tools, List<HudMenuOption> options)
        {
            if (HudRegistry.Highlight == null) return false;
            for (int i = 0; i < tools.Count; i++)
            {
                if (HudRegistry.IsHighlighted(tools[i].Id)) return true;
            }

            for (int i = 0; i < options.Count; i++)
            {
                if (HudRegistry.IsHighlighted(options[i].Id)) return true;
            }

            return false;
        }

        /// <summary>
        /// A category or tab whose every tile the scenario (or an achievement) still locks is greyed, saying what unlocks
        /// it, and does not open. One that is another office's is dimmed in place and opens (#464).
        /// </summary>
        void RefreshDockLocks()
        {
            World world = World.DefaultGameObjectInjectionWorld;
            bool open = world != null && world.IsCreated;
            bool Unlocked(string feature) => string.IsNullOrEmpty(feature) || !open || RulesStateAccess.IsUnlocked(world.EntityManager, feature);
            bool AnyUnlocked(List<HudTool> tools, List<HudMenuOption> options)
            {
                for (int i = 0; i < tools.Count; i++)
                {
                    if (Unlocked(tools[i].Feature)) return true;
                }

                for (int i = 0; i < options.Count; i++)
                {
                    if (options[i].LockedWhy?.Invoke() == null && Unlocked(options[i].Feature)) return true;
                }

                return false;
            }

            string FeatureOf(List<HudTool> tools, List<HudMenuOption> options) =>
                tools.Count > 0 ? tools[0].Feature : options.Count > 0 ? options[0].Feature : null;

            void Show(Button button, string key, string englishName, List<HudTool> tools, List<HudMenuOption> options)
            {
                bool unlocked = AnyUnlocked(tools, options);
                if (button.ClassListContains("os-locked") != unlocked) return;
                button.EnableInClassList("os-locked", !unlocked);
                bool others = m_DockStanding.TryGetValue(key, out Core.Politics.RoleStanding standing) && standing == Core.Politics.RoleStanding.Others;
                string feature = FeatureOf(tools, options);
                button.tooltip = unlocked
                    ? DockTooltip(englishName, others, tools)
                    : LockedBecause(Translations.T(englishName), open && !string.IsNullOrEmpty(feature) ? Scripting.GameAchievements.WhyLocked(world.EntityManager, feature) : null);
                if (!unlocked && button.ClassListContains("os-dock-category") && m_DockCategory == key) CloseDock();
            }

            foreach ((DockCategory category, Button button) in m_DockCategoryButtons)
            {
                Show(button, category.Id, category.Name, CategoryTools(category.Id), CategoryOptions(category.Id));
            }

            foreach ((DockTab tab, Button button) in m_DockTabButtons)
            {
                Show(button, TabKey(tab.Category, tab.Id), tab.Name, TabTools(tab.Category, tab.Id), TabTileOptions(tab.Category, tab.Id));
            }
        }
    }
}
