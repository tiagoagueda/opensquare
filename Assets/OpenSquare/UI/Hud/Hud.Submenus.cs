using System.Collections.Generic;
using System.Linq;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Sky;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Notifications;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Transport;
using OpenSquare.Core.Rules;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Terrain.Layers;
using OpenSquare.Presentation.Audio;
using OpenSquare.Presentation.Cameras;
using OpenSquare.Presentation.Terrain;
using OpenSquare.Presentation.Tools;
using OpenSquare.Simulation;
using Unity.Entities;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>The toolbar: its buttons, favourites, the submenus of folded groups, the tool search and the overlay list. Part of <see cref="Hud"/>.</summary>
    public sealed partial class Hud
    {
        void RebuildToolbar()
        {
            m_ToolbarDirty = false;
            AttachPanels();
            m_Toolbar.Clear();
            m_ToolButtons.Clear();
            m_MenuButtons.Clear();
            // Co-op roles (issue #375): another role's groups come after the player's own and everyone's, marked off.
            bool otherRolesStarted = false;
            foreach (IGrouping<string, HudTool> group in HudRegistry.Tools.GroupBy(t => t.Group)
                         .OrderBy(g => GroupStanding(g) == Core.Politics.RoleStanding.Others ? 1 : 0)
                         .ThenBy(g => g.Min(t => t.Order)))
            {
                var box = Ui.Box("os-tool-group");
                if (!otherRolesStarted && GroupStanding(group) == Core.Politics.RoleStanding.Others)
                {
                    otherRolesStarted = true;
                    box.AddToClassList("os-other-roles");
                }

                var buttons = Ui.Box("os-tool-group-buttons");
                HudMenu menu = HudRegistry.MenuOf(group.Key);
                if (menu != null)
                {
                    // One button for the whole group; its tools and options are in the submenu.
                    HudMenu m = menu;
                    Button b = null;
                    b = new Button(() =>
                    {
                        if (!b.ClassListContains("os-locked")) SetOpenMenu(m_OpenMenu == m.Group ? null : m.Group);
                    });
                    b.name = "menu." + m.Group; // for scripted runs (-osuiscript)
                    b.AddToClassList("os-tool");
                    b.AddToClassList("os-menu-button");
                    var icon = new Icon(m.Icon);
                    b.Add(icon);
                    var caret = Ui.Box("os-menu-caret");
                    caret.pickingMode = PickingMode.Ignore;
                    b.Add(caret);
                    Ui.LocaliseTooltip(b, m.Name);
                    buttons.Add(b);
                    m_MenuButtons.Add((m, b, icon));
                }
                else
                {
                    foreach (HudTool tool in group)
                    {
                        buttons.Add(ToolButton(tool));
                    }
                }

                box.Add(buttons);
                m_Toolbar.Add(box);
            }

            // The tool search (#693).
            var search = new Button(OpenToolSearch);
            search.AddToClassList("os-tool");
            search.Add(new Icon(IconKind.Search));
            Ui.LocaliseTooltip(search, "Find a tool or panel (Ctrl+F)");
            var searchGroup = Ui.Box("os-tool-group");
            searchGroup.Add(Ui.Box("os-tool-group-buttons").With(search));
            m_Toolbar.Add(searchGroup);

            // Overlays (map modes).
            var overlays = Ui.Box("os-tool-group");
            m_OverlayButton = new Button(ToggleOverlayPopup) { name = "overlays" };
            m_OverlayButton.AddToClassList("os-tool");
            m_OverlayButton.Add(new Icon(IconKind.Layers));
            Ui.LocaliseTooltip(m_OverlayButton, "Overlays");
            overlays.Add(Ui.Box("os-tool-group-buttons").With(m_OverlayButton));
            overlays.AddToClassList("os-last");
            m_Toolbar.Add(overlays);

            if (m_OpenMenu != null && HudRegistry.MenuOf(m_OpenMenu) == null) m_OpenMenu = null;
            BuildSubmenu();
        }

        Button ToolButton(HudTool tool)
        {
            HudTool t = tool;
            Button b = null;
            b = new Button(() =>
            {
                if (!b.ClassListContains("os-locked")) t.Toggle();
            });
            b.AddToClassList("os-tool");
            b.name = t.Id; // for scripted runs (-osuiscript)
            b.Add(string.IsNullOrEmpty(t.LucideIcon) ? new Icon(t.Icon) : new Icon(t.LucideIcon));
            if (!string.IsNullOrEmpty(t.Key))
            {
                var key = Ui.Raw(t.Key, "os-tool-key");
                key.pickingMode = PickingMode.Ignore;
                b.Add(key);
            }

            // The key is always in the tooltip; beside the pictogram only with the setting on.
            // (The HUD rebuilds when the language changes, so no LocaliseTooltip here.)
            b.tooltip = Ui.WithKey(Translations.T(t.Name), t.Key);

            // Co-op roles: a panel of another role's (the budget for the transport manager) still opens, to look, but is marked as theirs.
            if (Core.Politics.ToolPermissions.For(t.Id) == null && StandingOf(t) == Core.Politics.RoleStanding.Others)
            {
                b.AddToClassList("os-other-role");
                b.tooltip = Ui.WithKey(NotYours(Translations.T(t.Name), new[] { t.Id }), t.Key);
            }

            Pinnable(b, t.Id);
            m_ToolButtons.Add((t, b));
            return b;
        }

        // ---------- Favourites (#695) ----------

        VisualElement m_Favourites;
        LevelHeightBox m_LevelHeight; // the level tool's typed height (#699)

        /// <summary>A right click pins the tool or option to the favourites bar, or unpins it.</summary>
        void Pinnable(VisualElement element, string id) => element.RegisterCallback<PointerUpEvent>(e =>
        {
            if (e.button != 1) return;
            e.StopPropagation();
            UserSettings settings = UserSettings.Current;
            if (!HudFavourites.Toggle(ref settings.Favourites, id))
            {
                CursorRefusalHud.Say(Translations.T("The favourites bar is full: right-click one on it to take it off."));
                return;
            }

            settings.Save();
            m_ToolbarDirty = true; // rebuilt at the next frame, not under this event
        });

        /// <summary>The pinned tools and options that exist in this city, in the order pinned.</summary>
        void BuildFavourites()
        {
            if (m_Favourites == null) return;
            m_Favourites.Clear();
            foreach (string id in UserSettings.Current.Favourites)
            {
                HudTool tool = HudRegistry.Tools.FirstOrDefault(t => t.Id == id);
                if (tool != null)
                {
                    m_Favourites.Add(ToolButton(tool));
                    continue;
                }

                HudMenuOption option = HudRegistry.Options.FirstOrDefault(o => o.Id == id && o.Select != null);
                if (option != null) m_Favourites.Add(OptionElement(option));
            }

            m_Favourites.SetShown(m_Favourites.childCount > 0);
        }

        /// <summary>
        /// A greyed entry of the state's that is still chosen, to draw what to ask the state for (#608): never one a
        /// lock holds (its element's reason says which).
        /// </summary>
        static bool TakenUpToAsk(VisualElement element, HudMenuOption option) =>
            (element.userData as string) != BlockKeys[(int)HudBlock.Locked] && option.AsksState != null && option.AsksState();

        /// <summary>A submenu option's button or read-out, followed each frame like the rest.</summary>
        VisualElement OptionElement(HudMenuOption o)
        {
            VisualElement element;
            if (o.Select != null)
            {
                Button b = null;
                b = new Button(() =>
                {
                    if (!b.ClassListContains("os-locked") || TakenUpToAsk(b, o)) o.Select();
                });
                b.AddToClassList("os-tool");
                b.name = o.Id; // for scripted runs (-osuiscript)
                b.AddToClassList("os-option");
                Pinnable(b, o.Id);
                element = b;
            }
            else
            {
                element = Ui.Box("os-option", "os-option-readout");
            }

            element.Add(string.IsNullOrEmpty(o.LucideIcon) ? new Icon(o.Icon) : new Icon(o.LucideIcon));
            Label value = null;
            if (o.Value != null)
            {
                value = Ui.Raw(o.Value() ?? string.Empty, "os-option-value");
                value.pickingMode = PickingMode.Ignore;
                element.Add(value);
            }

            if (o.Label == null)
            {
                Ui.LocaliseTooltip(element, o.Name);
            }
            else
            {
                // A named button (#601): what it is, and under it what it costs. The HUD rebuilds on a language change.
                element.AddToClassList("os-variant");
                var text = Ui.Box("os-col");
                text.pickingMode = PickingMode.Ignore;
                Label name = Ui.Raw(o.Label(), "os-variant-name");
                name.pickingMode = PickingMode.Ignore;
                text.Add(name);
                if (o.Price?.Invoke().Text() is string price)
                {
                    Label cost = Ui.Raw(price, "os-variant-price");
                    cost.pickingMode = PickingMode.Ignore;
                    text.Add(cost);
                }

                element.Add(text);
                element.tooltip = OptionTooltip(o);
            }

            m_OptionElements.Add((o, element, value));
            return element;
        }

        /// <summary>An option's name as shown, with its price when it has one.</summary>
        static string OptionTooltip(HudMenuOption o) =>
            o.Price?.Invoke().Text() is string price ? Translations.T("{0}, {1}", o.Title(), price) : o.Title();

        // Which options of the open submenu are shown (the variant row of the family in hand, #601), as built.
        int m_ShownOptions;

        int ShownOptions()
        {
            int signature = 17;
            if (m_OpenMenu == null) return signature;
            IReadOnlyList<HudMenuOption> options = HudRegistry.Options;
            for (int i = 0; i < options.Count; i++)
            {
                HudMenuOption o = options[i];
                if (o.Shown != null && o.Group == m_OpenMenu && o.Shown()) signature = signature * 31 + i + 1;
            }

            return signature;
        }

        // ---------- Co-op roles (issue #375) ----------

        static Core.Politics.RoleStanding StandingOf(HudTool tool) =>
            Core.Politics.CoopRoles.StandingOfTool(Core.Politics.GovernanceSession.Local, Core.Politics.GovernanceSession.LocalPlayer,
                tool.Id, Core.Politics.ToolPermissions.For(tool.Id));

        static Core.Politics.RoleStanding GroupStanding(IEnumerable<HudTool> tools) =>
            Core.Politics.CoopRoles.StandingOfGroup(tools.Select(StandingOf));

        /// <summary>"Budget (not your office's: Player 2 (Treasurer))": the tooltip of another role's tool, panel or group, naming who holds it.</summary>
        static string NotYours(string translatedName, IEnumerable<string> toolIds)
        {
            List<string> grants = toolIds.SelectMany(id => Core.Politics.CoopRoles.GrantsOfTool(id, Core.Politics.ToolPermissions.For(id)))
                .Distinct().ToList();
            Core.Politics.GovernanceState state = Core.Politics.GovernanceSession.Local;
            int local = Core.Politics.GovernanceSession.LocalPlayer;
            string holders = Core.Politics.CoopRoles.IsCoop(state, local) ? Core.Politics.CoopRoles.Holders(state, local, grants) : null;
            return holders == null
                ? Translations.T("{0} (not your office's)", translatedName)
                : Translations.T("{0} (not your office's: {1})", translatedName, holders);
        }

        internal static string NotYoursTool(string translatedName, string toolId) => NotYours(translatedName, new[] { toolId });

        /// <summary>"Metro line (locked: achievement: …)": a locked thing says what unlocks it (docs/ACHIEVEMENTS.md).</summary>
        internal static string LockedBecause(string translatedName, string translatedWhy) => string.IsNullOrEmpty(translatedWhy)
            ? Translations.T("{0} (locked)", translatedName)
            : Translations.T("{0} (locked: {1})", translatedName, translatedWhy);

        /// <summary>Rebuilds the toolbar when offices change hands (appointments, elections, AI cover), checked a few times a second.</summary>
        void FollowRoles()
        {
            if (Time.unscaledTime < m_NextRoleCheck)
            {
                return;
            }

            m_NextRoleCheck = Time.unscaledTime + 0.25f;
            RefreshPlayerRole(); // a few times a second, not every frame (issue #558)
            Core.Politics.GovernanceState state = Core.Politics.GovernanceSession.Local;
            string signature = Core.Politics.CoopRoles.Signature(state, Core.Politics.GovernanceSession.LocalPlayer);
            if (!ReferenceEquals(state, m_RoleState) || signature != m_RoleSignature)
            {
                m_RoleState = state;
                m_RoleSignature = signature;
                m_ToolbarDirty = true;
            }
        }

        // ---------- Tool search (#693) ----------

        ToolSearchBox m_Search;

        void OpenToolSearch()
        {
            if (m_Search == null) return;
            m_OverlayPopup?.SetShown(false);
            m_Search.Toggle();
        }

        // ---------- Group submenus ----------

        /// <summary>Opens a group's submenu (null closes it). Only one is open at a time, and never with the overlay list.</summary>
        void SetOpenMenu(string group)
        {
            m_OpenMenu = group;
            if (group != null && m_OverlayPopup != null) m_OverlayPopup.SetShown(false);
            BuildSubmenu();
        }

        void BuildSubmenu()
        {
            if (m_Submenu == null)
            {
                return;
            }

            m_ToolButtons.RemoveAll(x => x.button.parent != null && (x.button.parent == m_Favourites || x.button.parent.parent == m_Submenu));
            m_OptionElements.Clear();
            BuildFavourites();
            m_ShownOptions = ShownOptions();
            m_Submenu.Clear();
            m_Submenu.SetShown(m_OpenMenu != null);
            if (m_OpenMenu == null)
            {
                return;
            }

            var tools = Ui.Box("os-submenu-row");
            foreach (HudTool tool in HudRegistry.Tools.Where(t => t.Group == m_OpenMenu))
            {
                tools.Add(ToolButton(tool));
            }

            if (tools.childCount > 0) m_Submenu.Add(tools);

            // The option rows scroll under the tools' row rather than reach the screen's middle (#875, PlaceSubmenu).
            m_SubmenuRows = new ScrollView(ScrollViewMode.Vertical) { horizontalScrollerVisibility = ScrollerVisibility.Hidden };
            m_SubmenuRows.style.flexGrow = 0f;
            m_SubmenuRows.style.alignSelf = Align.Stretch;
            m_SubmenuRowsMax = -1f;
            foreach (IGrouping<string, HudMenuOption> row in HudRegistry.Options.Where(o => o.Group == m_OpenMenu && (o.Shown == null || o.Shown()))
                         .GroupBy(o => o.Row ?? string.Empty).OrderBy(g => g.Min(o => o.Order)))
            {
                var box = Ui.Box("os-submenu-row");
                if (m_Submenu.childCount > 0 || m_SubmenuRows.contentContainer.childCount > 0) box.AddToClassList("os-submenu-more");
                foreach (HudMenuOption option in row.OrderBy(o => o.Order))
                {
                    box.Add(OptionElement(option));
                }

                m_SubmenuRows.Add(box);
            }

            if (m_SubmenuRows.contentContainer.childCount > 0) m_Submenu.Add(m_SubmenuRows);
            PlaceSubmenu();
        }

        /// <summary>Lines the submenu up with its group's button, kept inside the screen.</summary>
        void PlaceSubmenu()
        {
            if (m_Submenu == null || m_OpenMenu == null || m_Submenu.parent == null)
            {
                return;
            }

            Button button = m_MenuButtons.FirstOrDefault(x => x.menu.Group == m_OpenMenu).button;
            float width = m_Submenu.layout.width;
            float room = m_Submenu.parent.layout.width;
            if (button == null || float.IsNaN(width) || width <= 0f || float.IsNaN(room) || room <= 0f)
            {
                return;
            }

            Rect bounds = button.worldBound;
            float centre = m_Submenu.parent.WorldToLocal(bounds.center).x;
            float left = Mathf.Clamp(centre - width * 0.5f, 8f, Mathf.Max(8f, room - width - 8f));
            if (Mathf.Abs(m_Submenu.resolvedStyle.marginLeft - left) > 0.5f)
            {
                m_Submenu.style.alignSelf = Align.FlexStart;
                m_Submenu.style.marginLeft = left;
            }

            // Never up past the screen's middle, where the camera looks and a road starts (#875): the option rows
            // get the height left between it and the toolbar, and scroll beyond. The submenu's bottom stays put.
            if (m_SubmenuRows == null || m_SubmenuRows.parent != m_Submenu || m_Submenu.panel == null) return;
            float middle = m_Submenu.panel.visualTree.layout.height * 0.5f;
            float above = m_SubmenuRows.worldBound.yMin - m_Submenu.worldBound.yMin; // the tools' row and the padding
            float most = Mathf.Max(SubmenuRowsMin, m_Submenu.worldBound.yMax - middle - above - 16f);
            if (float.IsNaN(most) || Mathf.Abs(most - m_SubmenuRowsMax) <= 0.5f) return;
            m_SubmenuRowsMax = most;
            m_SubmenuRows.style.maxHeight = most;
        }

        /// <summary>The least height of the submenu's option rows, on a small screen (about two rows).</summary>
        const float SubmenuRowsMin = 96f;

        void ToggleOverlayPopup()
        {
            bool show = m_OverlayPopup.ClassListContains("os-hidden");
            m_OverlayPopup.SetShown(show);
            if (!show)
            {
                return;
            }

            if (m_OpenMenu != null) SetOpenMenu(null);

            m_OverlayPopup.Clear();
            foreach (HudOverlay overlay in HudRegistry.Overlays)
            {
                HudOverlay o = overlay;
                var b = Ui.IconButton(o.Icon, o.Name, () =>
                {
                    if (!o.Available) return;
                    bool now = !o.IsShown();
                    foreach (HudOverlay other in HudRegistry.Overlays.Where(x => x != o && x.Available && x.IsShown()))
                    {
                        other.Show(false);
                    }

                    o.Show(now);
                    ToggleOverlayPopup();
                }, "os-tool");
                b.name = "overlay." + o.Id;
                b.EnableInClassList("os-on", o.Available && o.IsShown());
                b.EnableInClassList("os-coming", !o.Available);
                // Disabled buttons get no hover, so a coming overlay stays enabled and does nothing.
                // An available map mode's tooltip ends with how to improve what it shows (issue #685).
                string help = LensHelp.For(o.Id);
                b.tooltip = !o.Available ? Translations.T(o.Name) + " · " + Translations.T(o.Coming)
                    : help != null ? Translations.T(o.Name) + "\n" + Translations.T(help) : Translations.T(o.Name);

                m_OverlayPopup.Add(b);
            }

            PlaceOverlayPopup();
            m_OverlayPopup.schedule.Execute(PlaceOverlayPopup);
        }

        /// <summary>
        /// Keeps the overlay list above the toolbar, by the overlay button, and inside the screen. It is anchored by its
        /// bottom and right edges, so it grows upwards from the button whatever its height; measuring
        /// the height first went wrong on the first frame (it was still zero) and let the list hang
        /// below the screen.
        /// </summary>
        void PlaceOverlayPopupIfShown()
        {
            if (m_OverlayPopup != null && !m_OverlayPopup.ClassListContains("os-hidden")) PlaceOverlayPopup();
        }

        void PlaceOverlayPopup()
        {
            if (m_OverlayPopup == null || m_OverlayButton == null || m_OverlayPopup.parent == null) return;
            Rect area = m_OverlayPopup.parent.contentRect;
            Rect button = m_OverlayButton.worldBound;
            if (float.IsNaN(area.width) || area.width <= 0f || float.IsNaN(button.width)) return;

            const float margin = 8f;
            // Above the whole toolbar, not just the button: when the toolbar wraps, the button sits on
            // a lower row and the list would cover the row above it.
            float top = m_Toolbar != null && !float.IsNaN(m_Toolbar.worldBound.yMin)
                ? Mathf.Min(button.yMin, m_Toolbar.worldBound.yMin)
                : button.yMin;
            Vector2 anchor = m_OverlayPopup.parent.WorldToLocal(new Vector2(button.xMax, top));
            float right = Mathf.Clamp(area.width - anchor.x, margin, area.width - margin);
            float bottom = Mathf.Clamp(area.height - anchor.y + 10f, margin, area.height - margin);

            m_OverlayPopup.style.top = StyleKeyword.Auto;
            m_OverlayPopup.style.left = StyleKeyword.Auto;
            m_OverlayPopup.style.right = right;
            m_OverlayPopup.style.bottom = bottom;
            // Never taller or wider than the room left above and beside the button.
            m_OverlayPopup.style.maxHeight = Mathf.Max(0f, area.height - bottom - margin);
            m_OverlayPopup.style.maxWidth = Mathf.Min(300f, Mathf.Max(0f, area.width - right - margin));
        }

        // ---------- Pause menu ----------
    }
}
