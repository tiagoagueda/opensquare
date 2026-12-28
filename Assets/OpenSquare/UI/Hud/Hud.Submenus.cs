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
    /// <summary>The dock's tiles and option buttons, favourites, co-op roles, the tool search and the overlay list; the dock itself is <c>Hud.Dock.cs</c>. Part of <see cref="Hud"/>.</summary>
    public sealed partial class Hud
    {
        /// <param name="tile">A tile of the dock's tray (#460): its picture (DockPictures), and its price on mouse-over (#470).</param>
        Button ToolButton(HudTool tool, bool tile = false)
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
            // (The dock is rebuilt when the language changes, so no LocaliseTooltip here.)
            b.tooltip = Ui.WithKey(Translations.T(t.Name), t.Key);

            // Co-op roles: a panel of another role's (the budget for the transport manager) still opens, to look, but is marked as theirs.
            if (Core.Politics.ToolPermissions.For(t.Id) == null && StandingOf(t) == Core.Politics.RoleStanding.Others)
            {
                b.AddToClassList("os-other-role");
                b.tooltip = Ui.WithKey(NotYours(Translations.T(t.Name), new[] { t.Id }), t.Key);
            }

            if (tile)
            {
                b.AddToClassList("os-dock-tile");
                DockPictures.OfTool(b, t.Id, t.PictureAsset);
            }

            // Custom content keeps its normal place, with a small mark; its package on mouse-over (M13 w2 B3).
            MarkCustom(b, t.Id, t.Package, tile ? (System.Func<string>)(() => t.Price?.Invoke().Text()) : null);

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

        /// <summary>An option's button or read-out, in the options card or as a tile, followed each frame like the rest.</summary>
        /// <param name="tile">
        /// A tile of the dock's tray (#460: a preset, a prop, a service's building): its picture, no words or price on it;
        /// they are on mouse-over (#470). A tile used goes first next time.
        /// </param>
        VisualElement OptionElement(HudMenuOption o, bool tile = false)
        {
            VisualElement element;
            if (o.Select != null)
            {
                Button b = null;
                b = new Button(() =>
                {
                    if (!b.ClassListContains("os-locked") || TakenUpToAsk(b, o))
                    {
                        o.Select();
                        if (tile) NoteUsed(o.Id);
                    }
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
            if (tile)
            {
                element.AddToClassList("os-dock-tile");
                const string assetPrefix = "props.asset.";
                DockPictures.OfTool(element, o.Id, o.PictureAsset != null ? o.PictureAsset // a landmark in pieces: its lead piece (#1665)
                    : o.Id.StartsWith(assetPrefix, System.StringComparison.Ordinal) ? o.Id.Substring(assetPrefix.Length)
                    : o.Id.StartsWith(ZoningHud.ModelPrefix, System.StringComparison.Ordinal) ? o.Id.Substring(ZoningHud.ModelPrefix.Length) : null); // a building to put on a plot (#707)
                element.tooltip = OptionTooltip(o);
                MarkCustom(element, o.Id, o.Package); // over the picture; its package on mouse-over (M13 w2 B3)
                m_OptionElements.Add((o, element, null));
                return element;
            }

            Label value = null;
            if (o.Value != null)
            {
                value = Ui.Raw(o.Value() ?? string.Empty, "os-option-value");
                value.pickingMode = PickingMode.Ignore;
                element.Add(value);
                // A button with words under its pictogram ("IC", "50 km/h") grows to hold them (#829): they spilled out.
                element.EnableInClassList("os-option-valued", o.Select != null);
            }

            if (o.Label == null && o.Tooltip != null)
            {
                element.tooltip = OptionTooltip(o);
            }
            else if (o.Label == null)
            {
                Ui.LocaliseTooltip(element, o.Name);
            }
            else
            {
                // A named button (#601): what it is, and under it what it costs. The dock is rebuilt on a language change.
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

            MarkCustom(element, o.Id, o.Package); // M13 w2 B3
            m_OptionElements.Add((o, element, value));
            return element;
        }

        /// <summary>An option's name as shown, with its price when it has one.</summary>
        static string OptionTooltip(HudMenuOption o) =>
            // TRANSLATORS: A heading in the hud. {0} is the title; {1} is the price
            o.Price?.Invoke().Text() is string price ? Translations.T("{0}, {1}", o.Title(), price) : o.Title();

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
                // TRANSLATORS: A text in the hud. {0} is the translated name
                ? Translations.T("{0} (not your office's)", translatedName)
                // TRANSLATORS: A text in the hud. {0} is the translated name; {1} is the holders
                : Translations.T("{0} (not your office's: {1})", translatedName, holders);
        }

        internal static string NotYoursTool(string translatedName, string toolId) => NotYours(translatedName, new[] { toolId });

        /// <summary>"Metro line (locked: achievement: …)": a locked thing says what unlocks it (docs/ACHIEVEMENTS.md).</summary>
        internal static string LockedBecause(string translatedName, string translatedWhy) => string.IsNullOrEmpty(translatedWhy)
            // TRANSLATORS: A text in the hud. {0} is the translated name
            ? Translations.T("{0} (locked)", translatedName)
            // TRANSLATORS: A text in the hud. {0} is the translated name; {1} is the translated why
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

        /// <summary>The Layers button: the lens box in the Lens slot opens its palette (#478). The old popup stays hidden.</summary>
        void ToggleOverlayPopup() => ToggleLensBox();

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
