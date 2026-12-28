using System.Collections.Generic;
using System.Linq;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Sky;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Keys;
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
    /// <summary>What the HUD does each frame: keys, the tool in hand and the money shown. Part of <see cref="Hud"/>.</summary>
    public sealed partial class Hud
    {
        void Update()
        {
            if (m_Root == null)
            {
                return;
            }

            m_Ticker?.Update(Time.unscaledDeltaTime);

            Keyboard keyboard = GameConsole.OwnsKeyboard || ToolCoordinator.TextInputActive ? null : Keyboard.current;
            if (keyboard != null)
            {
                if (m_PauseMenu == null && KeyInput.Pressed(KeyIds.SearchTools, keyboard))
                {
                    OpenToolSearch(); // the tool search (#693)
                }

                if (keyboard.escapeKey.wasPressedThisFrame)
                {
                    PressEsc();   // one Esc ladder (#465, Hud.Hand.cs)
                }

                UpdateLensKeys(keyboard);   // F1 to F4: the favourite lenses (#478)

                if (KeyInput.Pressed(KeyIds.Menu, keyboard))
                {
                    SetPauseMenu(m_PauseMenu == null);
                }

                if (KeyInput.Pressed(KeyIds.People, keyboard))
                {
                    m_People.Toggle();
                }
            }

            UndoKeys(keyboard); // Ctrl+Z: undo the last build (#484, Hud.Undo.cs)

            // Another game's packages brought other transport types: list them again (#610).
            if (TransportHud.Stale)
            {
                RegisterTransport();
            }

            // The same for the utility types, whose menus are listed from their catalogue (#604).
            if (UtilityHud.Stale)
            {
                UtilityHud.Relist();
            }

            FollowRoles();
            if (m_ToolbarDirty)
            {
                RebuildToolbar();
            }

            // -osuioverlays: open the overlay list once the city runs, for scripted screenshots.
            if (!m_DevOverlaysOpened && Time.realtimeSinceStartup > 2f &&
                Presentation.Debugging.DevCommandLine.Has("-osuioverlays"))
            {
                m_DevOverlaysOpened = true;
                if (m_OverlayPopup.ClassListContains("os-hidden")) ToggleOverlayPopup();
            }

            string hint = null;
            World world = World.DefaultGameObjectInjectionWorld;
            bool Unlocked(string feature) => string.IsNullOrEmpty(feature) || world == null || !world.IsCreated ||
                                             RulesStateAccess.IsUnlocked(world.EntityManager, feature);

            // Co-op roles: a tool outside the local player's offices stays visible, greyed.
            // The regional president (issue #1408) may pick up the transport and utility tools for the region's networks.
            bool Allowed(string toolId) => Core.Politics.GovernanceSession.LocalMay(Core.Politics.ToolPermissions.For(toolId)) ||
                                           Core.Politics.RegionalOffice.LocalMayAsRegion(Core.Politics.ToolPermissions.For(toolId)) || AsCompany(toolId);
            // A company's office picks up the tools for its own tunnel (issue #1414).
            bool AsCompany(string toolId) => Core.Politics.ToolPermissions.ForCompany(toolId) is string own && Core.Politics.GovernanceSession.LocalMay(own);
            string LockedTooltip(string name, string feature, string toolId) =>
                !Unlocked(feature) ? LockedBecause(Translations.T(name), Scripting.GameAchievements.WhyLocked(world.EntityManager, feature))
                : !Allowed(toolId) ? NotYoursTool(Translations.T(name), toolId)
                : Translations.T(name);

            // Every registered tool, whether its button is on the toolbar, in a closed submenu or nowhere.
            // (A copy: turning a tool off may change the registry.)
            string newlyActiveGroup = null;
            HashSet<string> activeGroups = m_ActiveGroupsNow;
            activeGroups.Clear();
            HudTool firstActive = null;
            m_ToolsScratch.Clear();
            m_ToolsScratch.AddRange(HudRegistry.Tools);
            foreach (HudTool tool in m_ToolsScratch)
            {
                if ((!Unlocked(tool.Feature) || !Allowed(tool.Id)) && tool.IsActive())
                {
                    tool.Toggle();
                }

                if (!tool.IsActive())
                {
                    continue;
                }

                firstActive ??= tool;
                if (activeGroups.Add(tool.Group) && !m_ActiveGroups.Contains(tool.Group) && HudRegistry.MenuOf(tool.Group) != null)
                {
                    newlyActiveGroup = tool.Group;
                }
            }

            m_ActiveGroupsNow = m_ActiveGroups;
            m_ActiveGroups = activeGroups;
            m_ToolsScratch.Clear();
            hint = firstActive?.Hint();
            if (!string.IsNullOrEmpty(hint) && PickTool.HintLine() is string pickKey) hint += "\n" + pickKey;   // #694

            // A tool turned on by its key opens its group's submenu, so its options are at hand.
            if (newlyActiveGroup != null && newlyActiveGroup != m_OpenMenu)
            {
                SetOpenMenu(newlyActiveGroup);
            }

            // Another family in hand, or none: the submenu shows its variant row (#601).
            if (ShownOptions() != m_ShownOptions)
            {
                BuildSubmenu();
            }

            foreach ((HudTool tool, Button button) in m_ToolButtons)
            {
                bool unlocked = Unlocked(tool.Feature) && Allowed(tool.Id);
                // A reason of its own greys it too, after a lock and who may (#602, HudAvailability).
                string refusal = unlocked ? tool.Refusal?.Invoke() : null;
                bool usable = unlocked && refusal == null;
                if (button.ClassListContains("os-locked") == usable || (button.userData as string) != refusal)
                {
                    button.userData = refusal;
                    button.EnableInClassList("os-locked", !usable);
                    string tip = refusal != null
                        // TRANSLATORS: A tooltip in the hud. {0} is the t; {1} is the t
                        ? Translations.T("{0} ({1})", Translations.T(tool.Name), Translations.T(refusal))
                        : LockedTooltip(tool.Name, tool.Feature, tool.Id);
                    button.tooltip = usable ? Ui.WithKey(tip, tool.Key) : tip;
                    bool lockedByFeature = !Unlocked(tool.Feature);
                    ShowLockMark(button, lockedByFeature);
                }

                button.EnableInClassList("os-on", tool.IsActive());
                button.EnableInClassList("os-highlight", HudRegistry.IsHighlighted(tool.Id));
            }

            foreach ((HudMenu menu, Button button, Icon icon) in m_MenuButtons)
            {
                // Plain loops over the group's kept list: no LINQ or closures each frame (issue #558).
                List<HudTool> groupTools = ToolsOf(menu.Group);
                bool lookForHighlight = m_OpenMenu != menu.Group && HudRegistry.Highlight != null;
                HudTool active = null;
                bool highlighted = false;
                bool unlocked = false;
                for (int i = 0; i < groupTools.Count; i++)
                {
                    HudTool t = groupTools[i];
                    if (active == null && t.IsActive()) active = t;
                    if (lookForHighlight && !highlighted && HudRegistry.IsHighlighted(t.Id)) highlighted = true;
                    if (!unlocked && Unlocked(t.Feature) && Allowed(t.Id)) unlocked = true;
                }

                IconKind shown = active?.Icon ?? menu.Icon;
                if (icon.Kind != shown) icon.Kind = shown;
                button.EnableInClassList("os-on", active != null);
                button.EnableInClassList("os-open", m_OpenMenu == menu.Group);
                // A tutorial pointing at a tool in this menu lights the menu until it is open.
                button.EnableInClassList("os-highlight", highlighted);
                if (button.ClassListContains("os-locked") == unlocked)
                {
                    bool anyFeature = false;
                    for (int i = 0; i < groupTools.Count && !anyFeature; i++) anyFeature = Unlocked(groupTools[i].Feature);
                    button.EnableInClassList("os-locked", !unlocked);
                    button.tooltip = unlocked || anyFeature
                        ? (unlocked ? Translations.T(menu.Name) : NotYours(Translations.T(menu.Name), groupTools.Select(t => t.Id)))
                        : LockedBecause(Translations.T(menu.Name), groupTools.Count > 0 && world != null && world.IsCreated
                            ? Scripting.GameAchievements.WhyLocked(world.EntityManager, groupTools[0].Feature) : null);
                    if (!unlocked && m_OpenMenu == menu.Group) SetOpenMenu(null);
                }
            }

            foreach ((HudMenuOption option, VisualElement element, Label value) in m_OptionElements)
            {
                // Greyed, saying why (#602, HudAvailability).
                string needs = option.Permission?.Invoke() ?? Core.Politics.ToolPermissions.For(option.Id);
                string refusal = option.Refusal?.Invoke();
                // An option whose LockedWhy answers null is not locked by an achievement now (a service type's, #828).
                string lockedWhy = option.LockedWhy?.Invoke();
                HudBlock block = HudAvailability.Of(lockedWhy != null, Unlocked(option.Feature), refusal,
                    Core.Politics.GovernanceSession.LocalMay(needs) || Core.Politics.RegionalOffice.LocalMayAsRegion(needs) || AsCompany(option.Id), needs);
                // The tooltip is written again only when the reason changes; a new element has none written.
                string reason = block == HudBlock.None ? string.Empty : block == HudBlock.Refused ? refusal : BlockKeys[(int)block];
                if ((element.userData as string ?? string.Empty) != reason)
                {
                    element.userData = reason;
                    element.EnableInClassList("os-locked", block != HudBlock.None);
                    ShowLockMark(element, block == HudBlock.Locked);
                    element.tooltip = block switch
                    {
                        HudBlock.None => OptionTooltip(option),
                        HudBlock.Locked => lockedWhy != null
                            ? LockedBecause(option.Title(), lockedWhy)
                            : LockedBecause(option.Title(), Scripting.GameAchievements.WhyLocked(world.EntityManager, option.Feature)),
                        // TRANSLATORS: A tooltip in the hud. {0} is the title; {1} is the t
                        HudBlock.Refused => Translations.T("{0} ({1})", option.Title(), Translations.T(refusal)),
                        // TRANSLATORS: A tooltip in the hud. {0} is the title
                        HudBlock.States => Translations.T("{0} (the state's)", option.Title()),
                        _ => NotYoursTool(option.Title(), option.Id),
                    };
                    if (block != HudBlock.None && TakenUpToAsk(element, option))
                    {
                        element.tooltip += "\n" + Translations.T("Click to draw it and ask the state to build it.");
                    }
                }

                element.EnableInClassList("os-on", option.IsSelected != null && option.IsSelected());
                element.EnableInClassList("os-highlight", HudRegistry.IsHighlighted(option.Id));
                if (value != null) value.text = option.Value() ?? string.Empty;
            }

            Core.Draw.ToolHint.Show(hint, Time.frameCount);   // on the card by the cursor; the hint line is gone (#463)
            m_LevelHeight?.Refresh();
            bool overlayShown = false;
            IReadOnlyList<HudOverlay> overlays = HudRegistry.Overlays;
            for (int i = 0; i < overlays.Count && !overlayShown; i++) overlayShown = overlays[i].Available && overlays[i].IsShown();
            m_OverlayButton?.EnableInClassList("os-on", overlayShown);
            m_OverlayButton?.EnableInClassList("os-highlight", HudRegistry.IsHighlighted("overlays"));
            m_SpeedGroup?.EnableInClassList("os-highlight", HudRegistry.IsHighlighted("speed"));

            RefreshSpeedButton();
            RefreshPausedBanner();

            // A player seated in a neighbour sees their own municipality's figures where the game has them (issue #442).
            bool neighbour = Core.Politics.LocalMunicipality.IsNeighbour;
            Core.Territory.NeighbourSet neighbours = neighbour ? Core.Territory.NeighbourSession.Current : null;
            m_CityName.text = neighbour
                // TRANSLATORS: A label in the hud. {0} is the number
                ? Core.Politics.LocalMunicipality.NeighbourName(neighbours) ?? Translations.T("Neighbour {0}", Core.Politics.LocalMunicipality.Number - 1)
                : GameSetup.Current.CityNameOr(MapSession.Name) ?? Translations.T("City");
            // Texts are formatted again only when their figure or the language changes (issue #558).
            if (!ReferenceEquals(m_LanguageShown, Translations.Language))
            {
                m_LanguageShown = Translations.Language;
                m_ResidentsShown = int.MinValue;
                m_MoneyKindShown = -1;
            }

            int residents = neighbour ? Core.Politics.LocalMunicipality.NeighbourResidents(neighbours) : m_People.ResidentsNow();
            if (residents != m_ResidentsShown)
            {
                m_ResidentsShown = residents;
                m_Population.text = residents < 0 ? "0" : DisplayUnits.Count(residents);
            }

            m_People.Update();
            UpdateClock();
            UpdateWeather();
            CheckScenarioEnd(world);

            GameSetup setup = GameSetup.Current;
            // Seated above the town (issue #1409): the region's own budget once it has one.
            Core.Economy.MunicipalBudget own = neighbour || Core.Politics.LocalMunicipality.IsAboveTown ? Core.Politics.GovernanceSession.BudgetOf(Core.Politics.LocalMunicipality.Number) : null;
            if (neighbour && own == null)
            {
                if (ShowMoney(1, 0))
                {
                    m_Money.text = "-";
                    m_Money.EnableInClassList("os-econ-bad", false);
                    m_MoneyTooltip.tooltip = Translations.T("Your municipality's budget starts with the economy.");
                }
            }
            else if (neighbour)
            {
                if (ShowMoney(5, own.BalanceCents))
                {
                    WriteMoney(own.BalanceCents / 100.0, Translations.T("Your municipality's balance: its residents' taxes and fees, less what you build and run."));
                    m_Money.EnableInClassList("os-econ-bad", own.BalanceCents < 0);
                }
            }
            else if (own != null)
            {
                if (ShowMoney(6, own.BalanceCents))
                {
                    // TRANSLATORS: A tooltip on the top bar's money for the regional president (issue #1409)
                    WriteMoney(own.BalanceCents / 100.0, Translations.T("The region's balance: the state's transfer by the towns' residents, less its co-funding, grants and networks."));
                    m_Money.EnableInClassList("os-econ-bad", own.BalanceCents < 0);
                }
            }
            else if (setup.Has(Cheats.UnlimitedMoney))
            {
                if (ShowMoney(2, 0))
                {
                    m_Money.text = "∞";
                    m_MoneyTooltip.tooltip = Translations.T("Unlimited money (cheat)");
                }
            }
            else if (Core.Economy.EconomySession.Current is Core.Economy.EconomyWorld economy)
            {
                long cents = economy.Budget.BalanceCents;
                if (ShowMoney(3, cents))
                {
                    WriteMoney(cents / 100.0, Translations.T("Municipal balance. Click for the treasury: cash flow, loans and where the balance is heading."));
                    m_Money.EnableInClassList("os-econ-bad", cents < 0);
                }
            }
            else
            {
                double spent = GameSession.TerraformSpent;
                if (ShowMoney(4, System.BitConverter.DoubleToInt64Bits(spent)))
                {
                    WriteMoney(spent, Translations.T("Money spent this game."));
                }
            }
        }

        /// <summary>Writes the top bar's money, short when the full figure is too long for the bar; the full one is then the first line of the tooltip (issue #1710).</summary>
        void WriteMoney(double amount, string about)
        {
            string full = DisplayUnits.Money(amount);
            m_Money.text = DisplayUnits.MoneyToFit(amount);
            m_MoneyTooltip.tooltip = m_Money.text == full ? about : full + "\n" + about;
        }

        /// <summary>True when the money on the top bar is another kind or figure than the one shown, which it then becomes.</summary>
        bool ShowMoney(int kind, long figure)
        {
            if (kind == m_MoneyKindShown && figure == m_MoneyShown)
            {
                return false;
            }

            m_MoneyKindShown = kind;
            m_MoneyShown = figure;
            return true;
        }

        void LateUpdate()
        {
            IReadOnlyList<HudTool> tools = HudRegistry.Tools;

            // A tool in hand that works on the map: at night the view is lit for building (#596).
            bool inHand = false;
            for (int i = 0; i < tools.Count && !inHand; i++) inHand = WorksOnTheMap(tools[i]) && tools[i].IsActive();
            ToolCoordinator.ToolInHand = inHand;
            ToolCoordinator.BuildsInHand = inHand && AnyBuilds(tools);   // Hud.Builds.cs (#1363)
            ShowHand();   // Look or Build (#465, Hud.Hand.cs)
        }

        /// <summary>
        /// Whether a tool works on the map, not a panel or a camera kept as a
        /// tool: the City, Camera and Politics menus hold panels, but for the
        /// disasters and the evacuation zones, drawn on the map.
        /// </summary>
        static bool WorksOnTheMap(HudTool tool) =>
            tool.Group is not ("City" or "Camera" or "Politics") || tool.Id is "god.disasters" or EvacuationHud.ToolId;
    }
}
