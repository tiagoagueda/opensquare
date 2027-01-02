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
    /// <summary>
    /// The in-game interface: the top bar (menu, city, date and pace, game
    /// speed, money, population, timeline), the build dock with the tools and
    /// overlays (<c>Hud.Dock.cs</c>), the notification timeline and the pause menu.
    ///
    /// It only reads the simulation and issues commands; game speed is local
    /// to this machine (see <see cref="GameSpeed"/>). Installs itself in any
    /// scene with the city camera, next to the city views.
    /// </summary>
    public sealed partial class Hud : MonoBehaviour
    {
        VisualElement m_Root;
        Label m_CityName;
        Label m_PlayerRole;
        Label m_CheatsBadge;
        Cheats m_CheatsShown;
        bool m_ToolsShown;
        Label m_Date;
        Label m_Time;
        int m_TimeOffset = int.MinValue;
        string m_TimeZoneId;
        VisualElement m_Weather;
        Icon m_WeatherIcon;
        Label m_WeatherTemperature;
        Button m_Pace;
        Button m_RunUntilButton;
        (bool running, Importance target)? m_RunUntilShown;
        Button m_PausedBanner;
        (bool mayResume, string reason)? m_BannerShown;
        bool m_RunStopped;
        CalendarPace? m_PaceTooltipShown;
        ConstructionSpeed m_PaceTooltipConstruction;
        Label m_Money;
        VisualElement m_MoneyTooltip;
        Label m_PaceLabel;
        Label m_Population;
        VisualElement m_Toolbar;
        readonly List<(HudTool tool, Button button)> m_ToolButtons = new List<(HudTool, Button)>();
        readonly List<(HudMenu menu, Button button, Icon icon)> m_MenuButtons = new List<(HudMenu, Button, Icon)>();
        readonly List<(HudMenuOption option, VisualElement element, Label value)> m_OptionElements = new List<(HudMenuOption, VisualElement, Label)>();

        /// <summary>What an option's tooltip was last written for, by <see cref="HudBlock"/> (a refusal is its own key).</summary>
        static readonly string[] BlockKeys = { "", "locked", "refused", "state", "office" };
        HashSet<string> m_ActiveGroups = new HashSet<string>();

        // Kept between frames so Update allocates nothing in the usual case (issue #558).
        HashSet<string> m_ActiveGroupsNow = new HashSet<string>();
        readonly List<HudTool> m_ToolsScratch = new List<HudTool>();
        readonly Dictionary<string, List<HudTool>> m_ToolsByGroup = new Dictionary<string, List<HudTool>>();
        int m_ResidentsShown = int.MinValue;
        long m_MoneyShown = long.MinValue;
        int m_MoneyKindShown = -1;
        string m_LanguageShown;

        /// <summary>Texts the HUD writes straight from <see cref="Translations"/>, written again when the language changes (#817).</summary>
        readonly LanguageTexts m_LanguageTexts = new LanguageTexts();

        VisualElement m_LandUseLegend;
        VisualElement m_GeologyLegend;
        VisualElement m_Submenu;
        ScrollView m_SubmenuRows; // the submenu's option rows, under its tools (#875)
        float m_SubmenuRowsMax = -1f;
        string m_OpenMenu;
        Button m_OverlayButton;
        VisualElement m_OverlayPopup;
        Timeline m_Timeline;
        NewsTickerStrip m_Ticker;
        PeoplePanel m_People;
        Button m_TimelineButton;
        Label m_Unread;
        VisualElement m_PauseMenu;
        VisualElement m_PanelLayer;
        bool m_PausedBeforeMenu;
        bool m_ToolbarDirty = true;
        bool m_DevOverlaysOpened;
        bool m_PlayOnSent;
        bool m_AskedAlone;

        // Co-op roles (issue #375): who holds which office when the toolbar was last built, checked a few times a second.
        string m_RoleSignature = string.Empty;
        Core.Politics.GovernanceState m_RoleState;
        float m_NextRoleCheck;

        EntityQuery m_ClockQuery;
        World m_QueryWorld;
        long m_LastDay = long.MinValue;
        long m_LastMonth = long.MinValue;
        CalendarPace? m_LastPace;

        RoadTool m_RoadTool;
        TerraformTool m_TerraformTool;
        LandUseTool m_LandUseTool;
        GeologyTool m_GeologyTool;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            InstallInActiveScene();
        }

        static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => InstallInActiveScene();

        static void InstallInActiveScene()
        {
            if (FindAnyObjectByType<RtsCameraController>() == null || FindAnyObjectByType<Hud>() != null)
            {
                return;
            }

            new GameObject("Game UI").AddComponent<Hud>();
        }

        void Start()
        {
            // The city views and tools are added by CityBootstrap in the same frame.
            m_RoadTool = FindAnyObjectByType<RoadTool>();
            m_TerraformTool = FindAnyObjectByType<TerraformTool>();
            m_LandUseTool = FindAnyObjectByType<LandUseTool>();
            m_GeologyTool = FindAnyObjectByType<GeologyTool>();
            RegisterBuiltIns();

            m_Root = Ui.CreateDocument(gameObject);
            Build();
            ToolCoordinator.GameUiShowsToolbar = true;
            ToolCoordinator.PointerOverUi = screen => Ui.IsPointerOver(m_Root, screen) || HudLayout.IsPointerOverModal(screen);
            GameFlow.AskBeforeLeaving = AskToSave;
            // The pause menu, a scenario's end screen, and a before and after replay, which holds the city's sessions (#1720).
            Commands.PausedOrders.Held = OrdersWait;
            HudRegistry.Changed += MarkToolbarDirty;
            Translations.Changed += OnLanguageChanged;

            // "Run until something needs me" (#635) does not stop for advisors the player muted, and shows what stopped it.
            // Nor for alerts snoozed on the timeline (#679).
            RunUntil.Wanted = n => !NotificationFeed.IsSnoozed(n)
                && !(Core.Advisors.AdvisorBoard.IsAdvisorSource(n.Source, out NotificationArea advisor) && UserSettings.Current.IsAdvisorMuted(advisor));
            RunUntil.Stopped += OnRunStopped;
            RunUntil.Preferred = () => UserSettings.Current.RunUntilMinimum; // the button and the / key (#710)

            // The auto-pause rules chosen in the settings (#709).
            AutoPause.Choices = () => UserSettings.Current.PauseChoices;
            AutoPause.Attach();

            // Follow, citizen cam, photo mode, screenshots and the camera's console commands.
            gameObject.AddComponent<CameraHud>();
            gameObject.AddComponent<HudDockDriver>(); // the dock's tool in hand, Tab and lit categories, each frame (#460)

            // Developer switch: -osuitool road.straight turns that toolbar tool on (to see its submenu in a screenshot).
            string startTool = Presentation.Debugging.DevCommandLine.Value("-osuitool");
            if (startTool != null)
            {
                m_Root.schedule.Execute(() => HudRegistry.Tools.FirstOrDefault(t => t.Id == startTool)?.Toggle()).ExecuteLater(500);
            }

            // Developer switch: -osuipanel people|notifications|pause opens a panel that has no toolbar tool (for screenshots).
            string startPanel = Presentation.Debugging.DevCommandLine.Value("-osuipanel");
            if (startPanel != null)
            {
                m_Root.schedule.Execute(() =>
                {
                    switch (startPanel)
                    {
                        case "people": m_People?.SetOpen(true); break;
                        case "notifications": m_Timeline?.SetOpen(true); break;
                        case "pause": SetPauseMenu(true); break;
                    }
                }).ExecuteLater(500);
            }
        }

        bool OrdersWait() => m_PauseMenu != null || BeforeAfterSession.Running;

        void OnDestroy()
        {
            ToolCoordinator.GameUiShowsToolbar = false;
            ToolCoordinator.PointerOverUi = null;
            ToolCoordinator.ToolInHand = false;
            ToolCoordinator.BuildsInHand = false;
            AudioSystem.CoveredByMenu = false;
            if (Commands.PausedOrders.Held == (System.Func<bool>)OrdersWait) Commands.PausedOrders.Held = null;
            if (GameFlow.AskBeforeLeaving == (System.Action<System.Action>)AskToSave) GameFlow.AskBeforeLeaving = null;
            HudRegistry.Changed -= MarkToolbarDirty;
            Translations.Changed -= OnLanguageChanged;
            Commands.BuildUndo.Changed -= RefreshDockUndo; // the dock's Undo button (#460)
            RunUntil.Stopped -= OnRunStopped;
            RunUntil.Wanted = null;
            RunUntil.Preferred = null;
            RunUntil.Abandon();
            AutoPause.Detach();
            AutoPause.Choices = null;

            // The tools these entries drive belong to this city; a new city registers its own.
            HudRegistry.Clear();
        }

        // Raised in the middle of whatever posted the notification: the timeline opens at the next refresh.
        void OnRunStopped(Notification n)
        {
            m_RunStopped = true;
            AutoPause.Explain(n);
        }

        void MarkToolbarDirty()
        {
            m_ToolbarDirty = true;
            m_ToolsByGroup.Clear();
        }

        /// <summary>The registered tools of <paramref name="group"/>, in their order; kept until the registry changes.</summary>
        List<HudTool> ToolsOf(string group)
        {
            group ??= string.Empty;
            if (!m_ToolsByGroup.TryGetValue(group, out List<HudTool> list))
            {
                list = new List<HudTool>();
                IReadOnlyList<HudTool> tools = HudRegistry.Tools;
                for (int i = 0; i < tools.Count; i++)
                {
                    if ((tools[i].Group ?? string.Empty) == group) list.Add(tools[i]);
                }

                m_ToolsByGroup[group] = list;
            }

            return list;
        }

        /// <summary>
        /// The language changed (#817): the HUD stays as it is (open panels, the dock, the tool in hand, the pause
        /// menu) and only its words change. Text made with the <c>Ui</c> builders is translated again by
        /// <c>Ui</c> itself; here, the texts the HUD wrote straight from <see cref="Translations"/> are written again,
        /// the figures' cached texts are forgotten so the next frame writes them, the dock and its tooltips are
        /// rebuilt in place (as when a tool is registered), and the two legends, which keep their notes, are made
        /// again where they stand.
        /// </summary>
        void OnLanguageChanged()
        {
            if (m_Root == null)
            {
                return;
            }

            m_LanguageTexts.RedoAll();
            ForgetShownTexts();
            MarkToolbarDirty();
            RebuildLensPalette();
            m_Search?.Close(); // its rows are named when it opens
            m_Timeline?.Retranslate();
            m_People?.Retranslate();
            if (m_LandUseTool != null) m_LandUseLegend = ReplaceInPlace(m_LandUseLegend, LandUseLegend.Build(m_LandUseTool));
            if (m_GeologyTool != null) m_GeologyLegend = ReplaceInPlace(m_GeologyLegend, GeologyLegend.Build(m_GeologyTool));
        }

        /// <summary>Every text the HUD keeps until its figure changes is written again at the next frame.</summary>
        void ForgetShownTexts()
        {
            m_LanguageShown = null;
            m_SpeedKey = null;
            m_CheatsShown = ~GameSetup.Current.Cheats; // anything but what is shown now
            m_TimeOffset = int.MinValue;
            m_TimeZoneId = null;
            m_PaceTooltipShown = null;
            m_RunUntilShown = null;
            m_WeatherHourShown = long.MinValue;
            m_TrendKey = null;
            m_NextVitals = 0f;
            m_ApprovalShown = int.MinValue;
            for (int i = 0; i < m_DemandShown.Length; i++) m_DemandShown[i] = -1;
            foreach (var tile in m_RailTiles) tile.button.userData = null; // the Manage rail's tooltips
        }

        /// <summary>Puts <paramref name="fresh"/> where <paramref name="old"/> stands (or at the end of the HUD), and takes the old one out.</summary>
        VisualElement ReplaceInPlace(VisualElement old, VisualElement fresh)
        {
            VisualElement parent = old?.parent ?? m_PanelLayer;
            if (parent == null) return old;
            int at = old != null && old.parent == parent ? parent.IndexOf(old) : parent.childCount;
            old?.RemoveFromHierarchy();
            parent.Insert(at, fresh);
            return fresh;
        }

        // ---------- Built-in tools and overlays ----------

        void Build()
        {
            m_Root.Clear();
            m_ToolButtons.Clear();
            m_LanguageTexts.Clear();
            var hud = Ui.Box("os-hud", "os-fill");
            hud.pickingMode = PickingMode.Ignore;
            m_Root.Add(hud);

            hud.Add(BuildTopBar());
            hud.Add(BuildBottom());
            hud.Add(BuildManageRail()); // the managers' tiles on the right edge (#457)

            m_Timeline = new Timeline();
            m_Timeline.Now = () => TryGetClock(out SimClock clock) ? clock.CalendarMs : (long?)null; // snoozes run on the city's calendar (#679)
            m_Timeline.OpenChanged += _ => RefreshUnread();
            m_Timeline.FocusRequested += FocusOn;
            hud.Add(m_Timeline.Root);

            bool peopleOpen = m_People != null && m_People.IsOpen;
            m_People = new PeoplePanel();
            hud.Add(m_People.Root);
            m_People.SetOpen(peopleOpen);

            if (m_LandUseTool != null)
            {
                hud.Add(m_LandUseLegend = LandUseLegend.Build(m_LandUseTool));
            }

            if (m_GeologyTool != null)
            {
                hud.Add(m_GeologyLegend = GeologyLegend.Build(m_GeologyTool));
            }

            m_OpenMenu = null;
            m_DockCategory = null;
            m_ActiveGroups.Clear();
            m_OverlayPopup = Ui.Box("os-panel", "os-popup", "os-hidden");
            hud.Add(m_OverlayPopup);
            MountLensBox(hud);   // the lens box, in the Lens slot (#456, #478)
            // The tool search (#693), with the panels that have no toolbar button.
            m_Search?.Close();
            m_Search = new ToolSearchBox(OpenDockTab, new[]
            {
                // TRANSLATORS: A text in the hud, beside the residents icon. Short text: keep the translation short too
                new ToolSearchBox.Window("people", "Residents", IconKind.Residents, () => m_People.SetOpen(true)),
                // TRANSLATORS: A text in the hud, beside the residents icon. Short text: keep the translation short too
                new ToolSearchBox.Window("notifications", "Notifications", IconKind.Bell, () => m_Timeline.SetOpen(true)),
                // TRANSLATORS: A text in the hud, beside the residents icon. Short text: keep the translation short too
                new ToolSearchBox.Window("pause", "Pause menu", IconKind.Menu, () => SetPauseMenu(true)),
            });
            hud.Add(m_Search.Root);
            // Follow the button when the screen is resized or the toolbar wraps differently.
            hud.RegisterCallback<GeometryChangedEvent>(_ => PlaceOverlayPopupIfShown());
            m_Toolbar.RegisterCallback<GeometryChangedEvent>(_ => PlaceOverlayPopupIfShown());
            m_PanelLayer = hud;
            AttachPanels();

            Tooltips.Enable(m_Root);
            m_ToolbarDirty = true;
            RefreshUnread();
        }

        /// <summary>The player's role beside the city's name (<see cref="PlayerRole"/>); hidden when they hold no office.</summary>
        void RefreshPlayerRole()
        {
            string role = PlayerRole.Describe(out bool god);
            m_PlayerRole.text = role ?? string.Empty;
            m_PlayerRole.SetShown(!string.IsNullOrEmpty(role));
            m_PlayerRole.EnableInClassList("os-god", god);
            RefreshCheatsBadge();
        }

        /// <summary>"Cheats" on the status bar while the game runs with any (issue #616), naming them in its tooltip.</summary>
        void RefreshCheatsBadge()
        {
            if (m_CheatsBadge == null) return;
            Cheats cheats = GameSetup.Current.Cheats; // a loaded save brings its own
            bool tools = GameSetup.Current.UsedConsoleTools; // a console tool was used (issue #894)
            if (cheats != m_CheatsShown || tools != m_ToolsShown)
            {
                m_CheatsShown = cheats;
                m_ToolsShown = tools;
                string list = GameFlow.CheatList(cheats);
                // TRANSLATORS: A tooltip in the hud. {0} is the cheat list
                m_CheatsBadge.tooltip = !tools ? Translations.T("This game's cheats: {0}", list)
                    : cheats == Cheats.None ? Translations.T("A console tool changed this game: achievements do not count.")
                    // TRANSLATORS: A tooltip in the hud. {0} is the cheat list
                    : Translations.T("This game's cheats: {0}, and a console tool changed it: achievements do not count.", list);
            }

            m_CheatsBadge.SetShown(cheats != Cheats.None || tools);
        }
    }
}
