using System;
using System.Collections.Generic;
using System.Linq;
using OpenSquare.Commands;
using OpenSquare.Commands.Net;
using OpenSquare.Core.Achievements;
using OpenSquare.Core.Keys;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Politics.Policies;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Rules;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Tutorials;
using OpenSquare.Core.Utilities;
using OpenSquare.Core.Zoning;
using OpenSquare.Presentation.Cameras;
using OpenSquare.Presentation.Terrain;
using OpenSquare.Presentation.Tools;
using OpenSquare.Scripting;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Utilities;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// Which tutorial the next city starts with, and the one being played.
    /// Set by the new-game page (<see cref="Next"/>), or in a running city by
    /// the pause menu and the guide's lesson button (<see cref="StartHere"/>);
    /// the city's <see cref="TutorialHud"/> takes it. Local to this computer:
    /// a tutorial never changes the simulation. A save keeps the city's run in
    /// a local-only section (<see cref="TutorialSaveSection"/>); the player's
    /// progress is in <see cref="TutorialProfile"/>.
    /// </summary>
    public static class TutorialSession
    {
        static Tutorial s_StartHere;
        static TutorialCatalog s_Installed;
        static HashSet<string> s_Commands;

        /// <summary>The tutorial the next city opened from the new-game page plays; null for none.</summary>
        public static Tutorial Next { get; set; }

        /// <summary>The tutorial being played in the city (ended ones too, for Resume); null when none is.</summary>
        public static TutorialRun Active { get; internal set; }

        /// <summary>The run the save being opened kept (<see cref="TutorialSaveSection"/>), until the city's card takes it up.</summary>
        public static TutorialSaveState Saved { get; set; }

        /// <summary>True while a city's tutorial card is up (so <see cref="StartHere"/> has somewhere to go).</summary>
        public static bool InCity { get; internal set; }

        /// <summary>
        /// Starts <paramref name="tutorial"/> in the running city, from its
        /// first step: the pause menu's Tutorials and a guide page's "Play the
        /// lesson" (#643). A tutorial already running ends (its progress
        /// stays in the profile). Does nothing outside a city.
        /// </summary>
        public static void StartHere(Tutorial tutorial)
        {
            if (tutorial != null && InCity)
            {
                s_StartHere = tutorial;
            }
        }

        internal static Tutorial TakeStartHere()
        {
            Tutorial t = s_StartHere;
            s_StartHere = null;
            return t;
        }

        /// <summary>True when the city's tutorial was ended or put aside and can be taken up again where it stopped.</summary>
        public static bool CanResume => Active != null && Active.CanResume;

        /// <summary>Takes the city's tutorial up again at its step (the pause menu's Resume).</summary>
        public static void Resume() => Active?.Resume();

        /// <summary>
        /// The installed tutorials and lessons, read once a city (the guide
        /// finds a panel's lesson here: <c>Installed.LessonFor(panelId)</c>).
        /// Broken files are in <see cref="InstalledErrors"/>.
        /// </summary>
        public static TutorialCatalog Installed
        {
            get
            {
                if (s_Installed == null)
                {
                    InstalledErrors.Clear();
                    s_Installed = TutorialsPage.Installed(InstalledErrors);
                }

                return s_Installed;
            }
        }

        /// <summary>What was wrong reading <see cref="Installed"/>.</summary>
        public static List<string> InstalledErrors { get; } = new List<string>();

        /// <summary>Reads the installed tutorials again when <see cref="Installed"/> is next asked for (a new city).</summary>
        public static void Forget() => s_Installed = null;

        /// <summary>True when the game has a command of this type name (a step's <c>command</c>; the wire schema lists them).</summary>
        public static bool IsCommand(string typeName)
        {
            if (s_Commands == null)
            {
                var names = new HashSet<string>(StringComparer.Ordinal);
                try
                {
                    foreach (Type t in CommandCodec.Schema.CommandTypes) names.Add(t.Name);
                }
                catch (Exception e)
                {
                    // Without the list, any well-formed name is taken.
                    Debug.LogWarning("OpenSquare: could not list the commands for tutorials: " + e.Message);
                    return true;
                }

                s_Commands = names;
            }

            return typeName != null && s_Commands.Contains(typeName);
        }

        /// <summary>A statistic for a step's condition or a lesson's needs: the city now, or null when nothing measures it.</summary>
        public static double? ReadStat(string name)
        {
            switch (name)
            {
                // Before the first solve of the networks (a new or loaded city, until time runs) nothing is known of them.
                case TutorialStats.PoweredBuildings:
                    return Solved(UtilityStatus.Power.Ok);
                case TutorialStats.WateredBuildings:
                    return Solved(UtilityStatus.Water.Ok);
                case TutorialStats.UnpoweredBuildings:
                    return Solved(UtilityStatus.Power.NotConnected + UtilityStatus.Power.Problems);
                case TutorialStats.DryBuildings:
                    return Solved(UtilityStatus.Water.NotConnected + UtilityStatus.Dry + UtilityStatus.Short);
            }

            return RuleStats.Has(name) ? RuleStats.ReadForScript(name) : CityStat(name);
        }

        static double? Solved(int count) => UtilityStatus.SolvedAtMs == 0 ? (double?)null : count;

        /// <summary>What <c>skip_if</c> asks of the city now (<see cref="TutorialStats"/>); null when it cannot be told yet.</summary>
        static double? CityStat(string name)
        {
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated) return null;
            switch (name)
            {
                case TutorialStats.PowerSources:
                    return Facilities(world.EntityManager, UtilityKind.Power, FacilityRole.OutsideConnection, FacilityRole.Producer);
                case TutorialStats.PowerTransformers:
                    return Facilities(world.EntityManager, UtilityKind.Power, FacilityRole.Transformer, FacilityRole.Transformer);
                case TutorialStats.WaterSources:
                    return Facilities(world.EntityManager, UtilityKind.Water, FacilityRole.OutsideConnection, FacilityRole.Producer);
                case TutorialStats.StreetsWithoutPower:
                    return TutorialCityStats.StreetsWithout(world.EntityManager, UtilityKind.Power, MapOwnRoad.Line);
                case TutorialStats.StreetsWithoutWater:
                    return TutorialCityStats.StreetsWithout(world.EntityManager, UtilityKind.Water, MapOwnRoad.Line);
                default:
                    return null;
            }
        }

        static int Facilities(EntityManager em, UtilityKind kind, FacilityRole role, FacilityRole other)
        {
            int n = 0;
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<UtilityFacility>());
            using NativeArray<UtilityFacility> all = query.ToComponentDataArray<UtilityFacility>(Allocator.Temp);
            foreach (UtilityFacility f in all)
            {
                FacilityType type = UtilityCatalog.Facility(f.Type.ToString());
                if (type != null && type.Kind == kind && (type.Role == role || type.Role == other)) n++;
            }

            return n;
        }

        /// <summary>A HUD id's feature: null when it is no toolbar tool or option, empty when never locked.</summary>
        static string FeatureOf(string hudId)
        {
            foreach (HudTool tool in HudRegistry.Tools)
            {
                if (tool.Id == hudId) return tool.Feature ?? string.Empty;
            }

            foreach (HudMenuOption option in HudRegistry.Options)
            {
                if (option.Id == hudId) return option.Feature ?? string.Empty;
            }

            return null;
        }

        /// <summary>The permission a command of this type name needs, or null.</summary>
        static string PermissionOf(string typeName)
        {
            foreach (Type t in CommandCodec.Schema.CommandTypes)
            {
                if (t.Name == typeName) return CommandPermissions.ForType(t);
            }

            return null;
        }

        /// <summary>
        /// The key a <c>{key:id}</c> prints: the player's, with letters and
        /// signs as this keyboard layout names them (the digits stay digits).
        /// </summary>
        public static string KeyText(string id)
        {
            KeyChord chord = KeyBindings.Current.ChordOf(id);
            string text = chord.Display();
            string label = KeyChord.KeyLabel(chord.Key);
            bool byLayout = label.Length == 1 && !chord.Key.StartsWith("Digit", StringComparison.Ordinal) && !chord.Key.StartsWith("Numpad", StringComparison.Ordinal);
            if (!byLayout || Keyboard.current == null || !Enum.TryParse(chord.Key, out Key key)) return text;
            string name = Keyboard.current[key].displayName;
            return string.IsNullOrEmpty(name) ? text : text.Substring(0, text.Length - label.Length) + name.ToUpperInvariant();
        }

        /// <summary>
        /// Why <paramref name="tutorial"/> cannot start in this city yet, in
        /// the player's language: a tool it asks for is locked, a command it
        /// asks for is not the player's office's to give, or its
        /// <see cref="Tutorial.Needs"/>. Null when it can, or outside a city.
        /// </summary>
        public static string Refusal(Tutorial tutorial)
        {
            if (!InCity || tutorial == null) return null;
            World world = World.DefaultGameObjectInjectionWorld;
            if (world != null && world.IsCreated)
            {
                EntityManager em = world.EntityManager;
                string locked = TutorialAccess.LockedFeature(tutorial, FeatureOf, f => RulesStateAccess.IsUnlocked(em, f));
                if (locked != null) return GameAchievements.WhyLocked(em, locked);
                if (tutorial.Steps.Any(s => s.Command == nameof(EnactPolicyCommand)) && PoliciesLocked(em) is string closed) return closed;
            }

            string missing = TutorialAccess.MissingPermission(tutorial, PermissionOf, RegionalOffice.LocalMayUse);
            if (missing != null) return GovernanceText.Missing(missing);
            Comparison? unmet = TutorialNeeds.Unmet(tutorial, ReadStat);
            if (unmet == null) return null;
            Comparison c = unmet.Value;
            long value = (long)Math.Ceiling(c.Value);
            if (c.Stat == "population" && (c.Op == ComparisonOp.AtLeast || c.Op == ComparisonOp.Above))
            {
                // TRANSLATORS: A text in the tutorial session. {0} is the above
                return Translations.T("Needs a town of {0} people or more.", c.Op == ComparisonOp.Above ? value + 1 : value);
            }

            // TRANSLATORS: A text in the tutorial session. {0} is the to string
            return Translations.T("Not yet: this lesson needs {0}.", c.ToString());
        }

        /// <summary>When a Career game has opened no policy yet: when the first opens, translated; else null.</summary>
        static string PoliciesLocked(EntityManager em)
        {
            string first = null;
            foreach (PolicyDefinition policy in PolicySession.Catalog.All)
            {
                string why = FeatureGate.CareerReason(em, Core.Setup.CareerMilestones.PolicyFeature(policy.Category));
                if (why == null) return null;
                first ??= why;
            }

            return first;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Next = null;
            Active = null;
            Saved = null;
            InCity = false;
            s_StartHere = null;
            s_Installed = null;
            s_Commands = null;
            InstalledErrors.Clear();
        }
    }

    /// <summary>
    /// The tutorial card in the city (issue #477, docs/UI.md "Tutorial
    /// card"): a <see cref="PanelFrame"/> in the bottom-left
    /// <see cref="HudSlot.Tutorial"/>, the one place the tutorial, the
    /// scenario's objectives and the next goals share. The step's picture,
    /// title and text, a dot for each step, Next on the steps the player
    /// reads, the bulb that shows the step's hint when asked (#642), Skip, End
    /// and Restart (which asks first) as pictures with their words on
    /// mouse-over, and the HUD controls the step names lit up
    /// (<see cref="HudRegistry.Highlight"/>, and any element by name with
    /// <c>#name</c>). A step that names a place gets a pointer on the map
    /// (<see cref="TutorialPointer"/>). It counts what the local player does
    /// from the applied commands (<see cref="CommandQueue.History"/>) and
    /// checks the step twice a second against those counts, the open panels
    /// and the city's statistics. Reads only; never changes the simulation.
    /// Its cross puts it aside (#1998): it folds to one button in the same
    /// corner that brings it back; Esc leaves it alone. While it is folded what
    /// the player does still counts, but the step waits. See docs/TUTORIALS.md.
    /// </summary>
    public sealed class TutorialHud : MonoBehaviour
    {
        const float CheckEverySeconds = 0.5f;
        const float FindNamesEverySeconds = 0.5f;
        public const string PanelId = "tutorial";

        /// <summary>The HUD panel of the button a folded card leaves.</summary>
        public const string FoldedId = "tutorial.folded";

        PanelFrame m_Frame;
        VisualElement m_Root;
        VisualElement m_Dots;
        Label m_Text;
        Label m_HintText;
        VisualElement m_Waiting;
        Button m_Next;
        Button m_Skip;
        Button m_Restart;
        Button m_Hint;
        Button m_End;
        Button m_Cross;
        VisualElement m_Buttons;
        VisualElement m_AskRow;
        VisualElement m_KeyPictures;
        VisualElement m_Folded;
        Button m_Back;
        bool m_HintShown;
        bool m_AskingRestart;
        bool m_Hiding;
        bool m_Moved;
        int m_MovedStep = -1;
        float m_NextClearCheck;
        TutorialRun m_Run;
        readonly TutorialLog m_Log = new TutorialLog();
        float m_NextCheck;
        bool m_Dirty = true;
        readonly List<VisualElement> m_LitPanels = new List<VisualElement>();

        // The step a pointer and the hint were set up for, and the elements lit by name (#name), found again now and then.
        TutorialRun m_BegunRun;
        int m_BegunStep = -1;
        int m_FlownStep = -1; // the camera flies once for a step, not again when its card comes back
        TutorialPointer m_Pointer;
        readonly List<VisualElement> m_Named = new List<VisualElement>();
        float m_NextFindNames;

        // The land-use plan drawn for a step with "plan = true", and the key bindings the card's text was written with.
        LandUseTool m_Plan;
        int m_PlanStep = -1;
        KeyBindings m_Keys;
        int m_KeysVersion;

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
            if (FindAnyObjectByType<RtsCameraController>() == null || FindAnyObjectByType<TutorialHud>() != null)
            {
                return;
            }

            new GameObject("Tutorial UI").AddComponent<TutorialHud>();
        }

        void Start()
        {
            m_Frame = new PanelFrame(PanelId, HudSlot.Tutorial, IconKind.Graduate, null, pinnable: false, scroll: false);
            m_Root = m_Frame.Root;
            m_Root.AddToClassList("os-tutorial");
            // Its cross puts it aside, and so does anything else that takes its place: only End ends it.
            m_Frame.Closed += () =>
            {
                if (!m_Hiding) m_Run?.PutAside();
            };
            m_Cross = m_Root.Q<Button>(className: "os-frame-close");
            m_Cross.name = "tutorial.close"; // for scripted runs (-osuiscript), as the names below

            m_Dots = Ui.Box("os-row", "os-tutorial-dots");
            m_Frame.Body.Add(m_Dots);
            m_Text = Ui.Raw(string.Empty, "os-tutorial-text");
            m_Frame.Body.Add(m_Text);
            m_KeyPictures = Ui.Box();
            m_Frame.Body.Add(m_KeyPictures);
            m_HintText = Ui.Raw(string.Empty, "os-note", "os-tutorial-hint");
            m_HintText.SetShown(false);
            m_Frame.Body.Add(m_HintText);

            m_Waiting = new Icon("hourglass").Classes("os-icon-sm", "os-faint");
            Ui.LocaliseTooltip(m_Waiting, "This step moves on by itself once it is done.");
            // TRANSLATORS: A button label in the tutorial hud (element os-primary). Short text: keep the translation short too
            m_Next = Ui.Button("Next", () => m_Run?.Next(), "os-primary");
            m_Next.name = "tutorial.next"; // for scripted runs (-osuiscript)
            // TRANSLATORS: A button label in the tutorial hud, beside the next icon. Short text: keep the translation short too
            m_Skip = Ui.IconButton(IconKind.Next, "Skip step", () => m_Run?.Next(), "os-quiet");
            m_Skip.name = "tutorial.skip";
            // TRANSLATORS: A button label in the tutorial hud, beside the restore icon. Short text: keep the translation short too
            m_Restart = Ui.IconButton(IconKind.None, "Restart", () => AskRestart(true), "os-quiet");
            m_Restart.Q<Icon>().GlyphName = "refresh-ccw"; // round to the start again; the undo arrow is another button's
            m_Restart.name = "tutorial.restart";
            // TRANSLATORS: Mouse-over of the button on the tutorial card that ends the tutorial. "Tutorials" is the pause menu's page
            m_End = Ui.IconButton(IconKind.Resign, "End the tutorial (Tutorials in the pause menu takes it up again)", () => m_Run?.Abandon(), "os-quiet");
            m_End.name = "tutorial.end";
            // TRANSLATORS: A button label in the tutorial hud, beside the none icon. Short text: keep the translation short too
            // Hints come only when asked (the maintainer's decision on #642): the bulb shows the step's hint, a second press hides it.
            m_Hint = Ui.IconButton(IconKind.None, "Hint", ToggleHint, "os-tutorial-bulb");
            m_Hint.Q<Icon>().GlyphName = "lightbulb";
            m_Hint.name = "tutorial.hint";
            m_Buttons = Ui.Box("os-row", "os-tutorial-buttons").With(m_End, m_Restart, m_Waiting, Ui.Box("os-grow"), m_Hint, m_Skip, m_Next);
            m_Frame.Body.Add(m_Buttons);

            // TRANSLATORS: Mouse-over of the tick beside "Start again from the first step?". Short text: keep the translation short too
            Button yes = Ui.IconButton(IconKind.Check, "Start again", () => m_Run?.Restart(), "os-primary");
            yes.name = "tutorial.restart.yes";
            // TRANSLATORS: Mouse-over of the cross beside "Start again from the first step?". Short text: keep the translation short too
            Button no = Ui.IconButton(IconKind.Close, "Go on", () => AskRestart(false));
            no.name = "tutorial.restart.no";
            m_AskRow = Ui.Box("os-row", "os-tutorial-ask").With(
                // TRANSLATORS: Asked on the tutorial card before it starts over. Short text: keep the translation short too
                Ui.Text("Start again from the first step?", "os-tutorial-ask-text", "os-grow"), yes, no);
            m_AskRow.SetShown(false);
            m_Frame.Body.Add(m_AskRow);
            HudRegistry.Register(new HudPanel { Id = PanelId, Root = m_Root });

            m_Back = Ui.IconButton(IconKind.Graduate, null, () => m_Run?.Resume(), "os-tutorial-back");
            m_Back.name = "tutorial.resume";
            m_Folded = Ui.Box("os-panel", "os-tutorial-folded", "os-hidden").With(m_Back);
            HudLayout.Place(m_Folded, HudSlot.Tutorial);
            HudRegistry.Register(new HudPanel { Id = FoldedId, Root = m_Folded });

            m_Pointer = new TutorialPointer(FlyTo);
            HudRegistry.Register(new HudPanel { Id = TutorialPointer.PanelId, Root = m_Pointer.Layer });

            TutorialSession.InCity = true;
            TutorialSession.Forget(); // packages may have changed since the last city
            if (TutorialSession.Next != null)
            {
                Begin(new TutorialRun(TutorialSession.Next));
                TutorialSession.Next = null;
            }
            else if (TutorialSession.Saved != null)
            {
                // The tutorial the save kept, at its step and counts; another player's, or one no longer installed, is dropped.
                TutorialRun run = TutorialSession.Saved.ToRun(TutorialSession.Installed, GovernanceSession.LocalPlayer);
                if (run != null) Begin(run);
            }

            TutorialSession.Saved = null;
            Translations.Changed += MarkDirty;
        }

        void OnDestroy()
        {
            m_Frame?.Dispose();
            Translations.Changed -= MarkDirty;
            if (m_Run != null)
            {
                m_Run.Changed -= OnChanged;
            }

            if (TutorialSession.Active == m_Run)
            {
                TutorialSession.Active = null;
            }

            TutorialSession.InCity = false;
            TutorialSession.TakeStartHere();
            MapOwnRoad.Forget();
            ShowPlan(false);
            HudRegistry.Highlight = null;
            Unlight();
        }

        void MarkDirty() => m_Dirty = true;

        void Begin(TutorialRun run)
        {
            if (m_Run != null)
            {
                // Starting one ends the one running; its progress stays in the profile.
                if (m_Run.Running) m_Run.Abandon();
                m_Run.Changed -= OnChanged;
            }

            m_Run = run;
            m_BegunRun = null;
            m_BegunStep = -1;
            m_FlownStep = -1;
            TutorialSession.Active = run;
            // What the player did before the tutorial began (or before the save was loaded) does not count.
            m_Log.SkipTo(CommandQueue.History.Count);
            run.Changed += OnChanged;
            HudRegistry.Highlight = IsLit;
            // Found on a worker, so it is known by the time a step asks which streets are bare.
            _ = MapOwnRoad.Line;
            OnChanged(run);
        }

        void OnChanged(TutorialRun run)
        {
            m_Dirty = true;
            m_AskingRestart = false;
            if (run.StepIndex != m_FlownStep) m_FlownStep = -1;
            m_NextCheck = 0f; // a new step's skip_if is judged before the card shows it

            TutorialProfile profile = TutorialProfile.Local;
            profile.Record(run, DateTime.UtcNow);
            try
            {
                profile.Save();
            }
            catch (Exception e) when (e is System.IO.IOException || e is UnauthorizedAccessException)
            {
                Debug.LogWarning("OpenSquare: could not save tutorial progress: " + e.Message);
            }
        }

        /// <summary>True while a step is on screen: played, and not put aside.</summary>
        bool Playing => m_Run != null && m_Run.Running && !m_Run.Folded;

        /// <summary>True while a step's words are on screen, and not that it is still looked at whether the city needs it.</summary>
        bool StepUp => Playing && !m_Run.Deciding;

        void AskRestart(bool ask)
        {
            m_AskingRestart = ask;
            m_Dirty = true;
        }

        /// <summary>True when the showing step lights up the HUD element with this id.</summary>
        bool IsLit(string hudId) =>
            StepUp && TutorialHighlight.Any(m_Run.Current, hudId, ZoneGroupOf);

        static string ZoneGroupOf(string zoneId) => ZoneCatalog.Find(zoneId)?.Group;

        void Update()
        {
            if (m_Root == null)
            {
                return;
            }

            Tutorial here = TutorialSession.TakeStartHere();
            if (here != null)
            {
                Begin(new TutorialRun(here));
            }

            if (m_Run == null)
            {
                return;
            }

            CountCommands();
            if (m_Run.Running)
            {
                foreach (HudTool tool in HudRegistry.Tools)
                {
                    if (tool.IsActive())
                    {
                        m_Run.ToolTurnedOn(tool.Id);
                    }
                }

                string open = m_Run.Current?.Open;
                if (open != null && IsOpen(open))
                {
                    m_Run.PanelOpen(open);
                }

                // Put aside, the step waits for its card: what is counted meanwhile passes it then (#1998).
                if (!m_Run.Folded && Time.unscaledTime >= m_NextCheck)
                {
                    m_NextCheck = Time.unscaledTime + CheckEverySeconds;
                    DropRemovedStreets();
                    bool deciding = m_Run.Deciding;
                    m_Run.Check(TutorialSession.ReadStat);
                    m_Dirty |= deciding != m_Run.Deciding;
                }
            }

            if (StepUp && (m_BegunRun != m_Run || m_BegunStep != m_Run.StepIndex))
            {
                StepBegins();
            }
            else if (!StepUp)
            {
                m_BegunStep = -1;
                m_Pointer.Show(null);
            }

            ShowPlan(StepUp && m_Run.Current.ShowPlan);
            if (m_Keys != KeyBindings.Current || m_KeysVersion != KeyBindings.Current.Version)
            {
                m_Keys = KeyBindings.Current;
                m_KeysVersion = m_Keys.Version;
                m_Dirty = true;
            }

            LightPanels();
            if (Playing)
            {
                KeepClearOfLit();
            }

            m_Pointer.Update(Camera.main, Playing && !PhotoModeControls.IsOpen);
            m_Folded.SetShown(m_Run.Running && m_Run.Folded && HudLayout.Occupant(HudSlot.Selected) == null);

            if (m_Dirty)
            {
                m_Dirty = false;
                Refresh();
            }
        }

        /// <summary>
        /// A step begins (or the card comes back on it): the hint is put
        /// away, the place it names is found once (so the pointer does not
        /// wander), and the camera flies there if the step asks and no tool is
        /// in hand (not when the card only comes back from being put aside).
        /// </summary>
        void StepBegins()
        {
            m_BegunRun = m_Run;
            m_BegunStep = m_Run.StepIndex;
            m_HintShown = false;
            m_Named.Clear();
            m_NextFindNames = 0f;
            m_Dirty = true;

            TutorialStep step = m_Run.Current;
            float3? at = null;
            if (step?.Place != null && MapSession.HasMap)
            {
                RtsCameraController camera = FindAnyObjectByType<RtsCameraController>();
                float3 focus = camera != null ? camera.CurrentView.Focus : float3.zero;
                (TutorialPoint middle, float dirX, float dirZ)? lastRoad = null;
                if (m_Run.LastStreet != null && m_Run.LastStreet.TryMiddle(out TutorialPoint middle, out float dirX, out float dirZ))
                {
                    lastRoad = (middle, dirX, dirZ);
                }

                var facts = new TutorialPlaceFinder(World.DefaultGameObjectInjectionWorld, new TutorialPoint(focus.x, focus.z), lastRoad);
                TutorialPoint? point = TutorialPlaces.Resolve(step.Place, facts);
                if (point.HasValue)
                {
                    at = new float3(point.Value.X, MapSession.GroundHeight(point.Value.X, point.Value.Z), point.Value.Z);
                }
            }

            m_Pointer.Show(at);
            if (at.HasValue && step.Camera && m_FlownStep != m_BegunStep && !ToolCoordinator.ToolInHand)
            {
                FlyTo(at.Value);
            }

            m_FlownStep = m_BegunStep;
        }

        /// <summary>
        /// Turns the land-use plan's map mode on for a step, once (the player
        /// may turn it off), when no other map mode than the zoning is on; off
        /// again after it, unless the player made it theirs.
        /// </summary>
        void ShowPlan(bool wanted)
        {
            if (!wanted)
            {
                if (m_PlanStep >= 0 && m_Plan != null) m_Plan.ShowForLesson(false);
                m_PlanStep = -1;
                return;
            }

            if (m_PlanStep == m_Run.StepIndex || !MapSession.HasMap) return;
            foreach (HudOverlay mode in HudRegistry.Overlays)
            {
                if (mode.Available && mode.Id != "zoning" && mode.Id != "landuse" && !LensLayers.IsLayerMode(mode.Id) && mode.IsShown()) return;
            }

            if (m_Plan == null) m_Plan = FindAnyObjectByType<LandUseTool>();
            if (m_Plan != null) m_Plan.ShowForLesson(true);
            m_PlanStep = m_Run.StepIndex;
        }

        /// <summary>Takes the streets undone or pulled down off the count.</summary>
        void DropRemovedStreets()
        {
            World world = World.DefaultGameObjectInjectionWorld;
            if (m_Run.Streets.Count == 0 || world == null || !world.IsCreated) return;
            EntityManager em = world.EntityManager;
            m_Run.DropRemovedStreets(p => RoadNetworkEditor.FindSegment(em, new float3(p.X, 0f, p.Z), 1f, out _) != Entity.Null);
        }

        static void FlyTo(float3 at) => FindAnyObjectByType<RtsCameraController>()?.JumpTo(at);

        void ToggleHint()
        {
            m_HintShown = !m_HintShown;
            m_Dirty = true;
        }

        void Refresh()
        {
            bool shown = m_Run.CardUp;
            if (shown && !m_Frame.IsOpen)
            {
                m_Frame.Open();
            }
            else if (!shown && m_Frame.IsOpen)
            {
                m_Hiding = true;
                m_Frame.Close();
                m_Hiding = false;
            }

            int total = m_Run.Tutorial.Steps.Count;
            if (!shown)
            {
                if (m_Run.Folded) RefreshFolded(total);
                return;
            }

            m_AskRow.SetShown(m_AskingRestart);
            m_Buttons.SetShown(!m_AskingRestart);
            m_KeyPictures.Clear();
            m_End.SetShown(!m_Run.Finished);
            // TRANSLATORS: Mouse-over of the cross on the tutorial card. Short text: keep the translation short too
            if (m_Run.Running) Ui.LocaliseTooltip(m_Cross, "Put the lesson aside: a button here brings it back");
            else Ui.LocaliseTooltip(m_Cross, "Close");

            if (m_Run.Finished)
            {
                m_Frame.SetTitle(IconKind.Graduate, Translations.TP(m_Run.Tutorial.PackageId, m_Run.Tutorial.Name));
                ShowDots(total, total);
                m_Text.text = Translations.T("Tutorial finished. Carry on with your city, or start another from Tutorials in the pause menu.");
                m_HintText.SetShown(false);
                m_Hint.SetShown(false);
                m_Waiting.SetShown(false);
                m_Next.SetShown(false);
                m_Skip.SetShown(false);
                m_Restart.SetShown(true);
                return;
            }

            TutorialStep step = m_Run.Current;
            string package = m_Run.Tutorial.PackageId; // its own translations first (#821)
            m_Frame.SetTitle(IconKind.Graduate, TutorialText.Expand(
                Translations.TP(package, m_Run.Deciding || string.IsNullOrEmpty(step.Title) ? m_Run.Tutorial.Name : step.Title), TutorialSession.KeyText));
            // The step's own pictogram, else the tutorial's (#642).
            string icon = !string.IsNullOrEmpty(step.Icon) && GlyphPictures.Has(step.Icon) ? step.Icon
                : m_Run.Tutorial.Icon != Tutorial.DefaultIcon && GlyphPictures.Has(m_Run.Tutorial.Icon) ? m_Run.Tutorial.Icon : null;
            m_Frame.SetIcon(icon);
            ShowDots(m_Run.StepIndex, total);
            // TRANSLATORS: A tooltip in the tutorial hud. {0} is the step index; {1} is the total
            m_Dots.tooltip = Translations.T("{0} of {1}", m_Run.StepIndex + 1, total);
            if (m_Run.Deciding)
            {
                // TRANSLATORS: On the tutorial card for a moment, after a load: the game looks whether the city needs the next step. Short text: keep the translation short too
                m_Text.text = Translations.T("Looking at your city...");
                m_Hint.SetShown(false);
                m_HintText.SetShown(false);
                m_Waiting.SetShown(true);
                m_Next.SetShown(false);
                m_Skip.SetShown(true);
                m_Restart.SetShown(m_Run.StepIndex > 0);
                return;
            }

            m_Text.text = TutorialText.Expand(Translations.TP(package, step.Text), TutorialSession.KeyText);
            if (step.CameraKeys) m_KeyPictures.Add(CameraKeysView.Build(TutorialSession.KeyText));
            bool hasHint = !string.IsNullOrEmpty(step.Hint);
            m_Hint.SetShown(hasHint);
            m_Hint.SetSelected(hasHint && m_HintShown);
            m_HintText.text = hasHint ? TutorialText.Expand(Translations.TP(package, step.Hint), TutorialSession.KeyText) : string.Empty;
            m_HintText.SetShown(hasHint && m_HintShown);
            m_Waiting.SetShown(!step.Manual);
            m_Next.SetShown(step.Manual);
            m_Skip.SetShown(!step.Manual);
            m_Restart.SetShown(m_Run.StepIndex > 0);
        }

        /// <summary>The button a card put aside leaves: the lesson's picture, its name and step on mouse-over.</summary>
        void RefreshFolded(int total)
        {
            Tutorial tutorial = m_Run.Tutorial;
            m_Back.Q<Icon>().GlyphName = GlyphPictures.Has(tutorial.Icon) ? tutorial.Icon : Tutorial.DefaultIcon;
            // TRANSLATORS: Mouse-over of the button that brings a lesson's card back. {0} is the lesson's name; {1} is its step; {2} is how many steps it has
            m_Back.tooltip = Translations.T("Go on with the lesson: {0} ({1} of {2})", Translations.TP(tutorial.PackageId, tutorial.Name), m_Run.StepIndex + 1, total);
        }

        /// <summary>One dot for each step: the ones done filled, this one ringed, the rest empty.</summary>
        void ShowDots(int done, int total)
        {
            if (m_Dots.childCount != total)
            {
                m_Dots.Clear();
                for (int i = 0; i < total; i++)
                {
                    m_Dots.Add(Ui.Box("os-tutorial-dot"));
                }
            }

            for (int i = 0; i < total; i++)
            {
                m_Dots[i].EnableInClassList("os-done", i < done);
                m_Dots[i].EnableInClassList("os-now", i == done);
            }
        }

        /// <summary>
        /// The card never covers the tools the step lights: when something
        /// lit (a dock tile, a submenu option, a panel) lies under it, it
        /// moves to the top left, once for each step.
        /// </summary>
        void KeepClearOfLit()
        {
            int step = m_Run.StepIndex;
            if (m_MovedStep != step)
            {
                m_MovedStep = step;
                m_Moved = false;
                m_Root.RemoveFromClassList("os-tutorial-up");
            }

            if (m_Moved || !m_Frame.IsOpen || m_Root.panel == null || Time.unscaledTime < m_NextClearCheck)
            {
                return;
            }

            m_NextClearCheck = Time.unscaledTime + 0.25f;
            Rect card = m_Root.worldBound;
            if (card.width <= 0f)
            {
                return;
            }

            foreach (VisualElement lit in m_Root.panel.visualTree.Query<VisualElement>(className: "os-highlight").ToList())
            {
                Rect at = lit.worldBound;
                if (at.width > 0f && lit.resolvedStyle.display != DisplayStyle.None && card.Overlaps(at))
                {
                    m_Moved = true;
                    m_Root.AddToClassList("os-tutorial-up");
                    return;
                }
            }
        }

        /// <summary>
        /// Lights the panels the step names (the toolbar's buttons are lit by
        /// the HUD), and any element named with <c>#name</c> (a tab
        /// <c>#economy.budget/treasury</c>, a button <c>#pause.resume</c>) or a
        /// status bar figure (<c>status.money</c>, <c>status.date</c>); those
        /// are looked for twice a second, as panels build their contents when
        /// opened.
        /// </summary>
        void LightPanels()
        {
            Unlight();
            bool on = StepUp;
            foreach (HudPanel panel in HudRegistry.Panels)
            {
                if (on && panel.Root != null && panel.Id != PanelId && IsLit(panel.Id))
                {
                    panel.Root.AddToClassList("os-highlight");
                    m_LitPanels.Add(panel.Root);
                }
            }

            TutorialStep step = on ? m_Run.Current : null;
            if (step == null || !step.Highlight.Any(h => ElementName(h) != null) || m_Root.panel == null)
            {
                return;
            }

            if (Time.unscaledTime >= m_NextFindNames)
            {
                m_NextFindNames = Time.unscaledTime + FindNamesEverySeconds;
                m_Named.Clear();
                foreach (string h in step.Highlight)
                {
                    string name = ElementName(h);
                    if (name != null)
                    {
                        FindNamed(name, m_Named);
                    }
                }
            }

            foreach (VisualElement e in m_Named)
            {
                e.AddToClassList("os-highlight");
                m_LitPanels.Add(e);
            }
        }

        /// <summary>
        /// The element name a highlight entry lights: <c>#name</c>, or a
        /// status bar figure by its name (<c>status.money</c>, <c>status.date</c>,
        /// which are not HUD panels); null for a HUD id.
        /// </summary>
        static string ElementName(string highlight)
        {
            if (string.IsNullOrEmpty(highlight)) return null;
            if (highlight[0] == '#') return highlight.Length > 1 ? highlight.Substring(1) : null;
            return highlight.StartsWith("status.", StringComparison.Ordinal) && !highlight.EndsWith("*", StringComparison.Ordinal) ? highlight : null;
        }

        void Unlight()
        {
            foreach (VisualElement lit in m_LitPanels)
            {
                lit.RemoveFromClassList("os-highlight");
            }

            m_LitPanels.Clear();
        }

        /// <summary>The elements named <paramref name="name"/> in the HUD's document and the modal layer's.</summary>
        void FindNamed(string name, List<VisualElement> into)
        {
            VisualElement hud = m_Root.panel?.visualTree;
            VisualElement modal = HudLayout.ModalRoot()?.panel?.visualTree;
            if (hud != null) hud.Query<VisualElement>(name: name).ForEach(into.Add);
            if (modal != null && modal != hud) modal.Query<VisualElement>(name: name).ForEach(into.Add);
        }

        /// <summary>
        /// True when what a step's <c>open</c> names is on screen: a HUD panel
        /// by id, a tab by its name (<c>economy.budget/treasury</c>: the tab
        /// shown in its tab view), or a map mode's legend (<c>power.legend</c>:
        /// that map mode on).
        /// </summary>
        bool IsOpen(string id)
        {
            foreach (HudPanel panel in HudRegistry.Panels)
            {
                if (panel.Id == id && panel.Root != null && Showing(panel.Root))
                {
                    return true;
                }
            }

            if (id.IndexOf('/') > 0 && m_Root.panel != null)
            {
                VisualElement header = m_Root.panel.visualTree.Q<VisualElement>(name: id);
                TabView view = header?.GetFirstAncestorOfType<TabView>();
                if (view?.activeTab != null && view.activeTab.tabHeader == header && Showing(header))
                {
                    return true;
                }
            }

            const string legend = ".legend";
            if (id.EndsWith(legend, StringComparison.Ordinal))
            {
                string lens = id.Substring(0, id.Length - legend.Length);
                foreach (HudOverlay overlay in HudRegistry.Overlays)
                {
                    if (overlay.Id == lens && overlay.IsShown())
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        /// <summary>True when an element and every element holding it are shown, in a panel.</summary>
        static bool Showing(VisualElement e)
        {
            if (e.panel == null)
            {
                return false;
            }

            for (VisualElement v = e; v != null; v = v.parent)
            {
                if (v.ClassListContains("os-hidden") || v.resolvedStyle.display == DisplayStyle.None)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>Counts what the local player did, from the commands applied since the last frame; what is done while no lesson runs is passed over.</summary>
        void CountCommands()
        {
            IReadOnlyList<CommandQueue.Entry> history = CommandQueue.History;
            for (int i = m_Log.Take(CommandQueue.HistoryStart, history.Count, m_Run.Running); i < history.Count; i++)
            {
                CommandQueue.Entry entry = history[i];
                // Only this player's: not the rules', the AI's, nor another player's in a shared game (#642).
                if (!TutorialCommands.Counts(entry.Issuer, GovernanceSession.LocalPlayer))
                {
                    continue;
                }

                Count(entry.Command);
                if (!TutorialCommands.Refused(entry.Command))
                {
                    m_Run.CommandApplied(entry.Command.GetType().Name);
                }
            }
        }

        void Count(ISimCommand command)
        {
            switch (command)
            {
                case BuildRoadCommand road:
                    if (road.SegmentsCreated > 0)
                    {
                        m_Run.StreetBuilt(PointsOf(road.UndoPoints), road.Section);
                        CountRoadLines(road.Section?.Modules);
                    }

                    break;
                case BuildFreePathCommand path:
                    // A wide walking street is one, any other path is not; none given is the footpath.
                    if (path.SegmentsCreated > 0 && path.Section != null) m_Run.StreetBuilt(PointsOf(path.UndoPoints), path.Section);
                    break;
                case BuildRoundaboutCommand roundabout:
                    World world = World.DefaultGameObjectInjectionWorld;
                    if (roundabout.Built && world != null)
                    {
                        m_Run.StreetBuilt(PointsOf(UndoCapture.LinesOn(world.EntityManager, roundabout.Plan?.RingSegments)));
                    }

                    break;
                case BuildRoadGridCommand grid:
                    if (grid.SegmentsCreated > 0) CountGrid(grid);
                    break;
                case PaintZoneCommand zone when zone.ZoneId != null && zone.CellsChanged > 0:
                    CountZoned(zone.ZoneId, zone.CellsChanged);
                    break;
                case ZoneAreaCommand area when area.ZoneId != null && area.CellsChanged > 0: // rectangle, strip or fill (#687)
                    CountZoned(area.ZoneId, area.CellsChanged);
                    break;

                case PlaceUtilityFacilityCommand facility when facility.Placed != Entity.Null:
                    CountUtility(UtilityCatalog.Facility(facility.Type)?.Kind, TutorialStats.PowerFacilities, TutorialStats.WaterFacilities);
                    break;
                case BuildUtilityLineCommand line when line.Built != Entity.Null:
                    CountUtility(UtilityCatalog.Line(line.Type)?.Kind, TutorialStats.PowerLines, TutorialStats.WaterMains);
                    break;
                case LayRoadUtilityCommand module when module.Add && module.Changed:
                    CountUtility(module.Kind, TutorialStats.PowerLines, TutorialStats.WaterMains);
                    break;
            }
        }

        static List<TutorialPoint> PointsOf(float3[] points) => points.Select(p => new TutorialPoint(p.x, p.z)).ToList();

        /// <summary>Each street of a grid that was built counts, so a grid is enough for a step that asks for a few.</summary>
        void CountGrid(BuildRoadGridCommand grid)
        {
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated) return;
            EntityManager em = world.EntityManager;
            foreach (StreetGrid.Street street in grid.Grid.Streets())
            {
                Bezier3 curve = BuildRoadGridCommand.CurveOf(street);
                var points = new List<TutorialPoint>(4);
                int there = 0;
                for (int i = 1; i < 8; i += 2)
                {
                    float3 p = curve.Position(i / 8f);
                    points.Add(new TutorialPoint(p.x, p.z));
                    if (RoadNetworkEditor.FindSegment(em, p, 1f, out _) != Entity.Null) there++;
                }

                // A street that was refused has nothing under most of it (a crossing one may lie under a point).
                if (there >= 3) m_Run.StreetBuilt(points, grid.Section);
            }
        }

        void CountZoned(string zoneId, int cells)
        {
            m_Run.Count(TutorialStats.ZoneCellsPainted, cells);
            string group = ZoneGroupOf(zoneId);
            if (TutorialStats.ZoneGivesHomes(group)) m_Run.Count(TutorialStats.HomeZoneCells, cells);
            if (TutorialStats.ZoneGivesJobs(group)) m_Run.Count(TutorialStats.JobZoneCells, cells);
        }

        /// <summary>A street laid with its lines already under it counts as laying them (issue #638), once for each utility.</summary>
        void CountRoadLines(System.Collections.Generic.IEnumerable<Core.Networks.UndergroundModule> modules)
        {
            if (modules == null) return;
            bool power = false, water = false;
            foreach (Core.Networks.UndergroundModule m in modules)
            {
                power |= m.Kind == Core.Networks.UtilityKind.Power;
                water |= m.Kind == Core.Networks.UtilityKind.Water;
            }

            if (power) m_Run.Count(TutorialStats.PowerLines);
            if (water) m_Run.Count(TutorialStats.WaterMains);
        }

        void CountUtility(UtilityKind? kind, string power, string water)
        {
            if (kind == UtilityKind.Power) m_Run.Count(power);
            else if (kind == UtilityKind.Water) m_Run.Count(water);
        }
    }
}
