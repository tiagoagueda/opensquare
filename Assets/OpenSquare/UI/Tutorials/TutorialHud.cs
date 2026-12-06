using System;
using System.Collections.Generic;
using OpenSquare.Commands;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Tutorials;
using OpenSquare.Core.Utilities;
using OpenSquare.Core.Zoning;
using OpenSquare.Presentation.Cameras;
using OpenSquare.Scripting;
using OpenSquare.Simulation.Utilities;
using Unity.Entities;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// Which tutorial the next city starts with, and the one being played.
    /// Set by the new-game page (<see cref="Next"/>); the city's
    /// <see cref="TutorialHud"/> takes it. Local to this computer: a tutorial
    /// never changes the simulation and is not saved with the city; the
    /// player's progress is in <see cref="TutorialProfile"/>.
    /// </summary>
    public static class TutorialSession
    {
        /// <summary>The tutorial the next city opened from the new-game page plays; null for none.</summary>
        public static Tutorial Next { get; set; }

        /// <summary>The tutorial being played in the city; null when none is.</summary>
        public static TutorialRun Active { get; internal set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Next = null;
            Active = null;
        }
    }

    /// <summary>
    /// The tutorial card in the city (issue #477, docs/UI.md "Tutorial
    /// card"): a <see cref="PanelFrame"/> in the bottom-left
    /// <see cref="HudSlot.Tutorial"/>, the one place the tutorial, the
    /// scenario's objectives and the next goals share. The step's picture,
    /// title and text, a dot for each step, Next on the steps the player
    /// reads, Skip and Restart as pictures with their words on mouse-over,
    /// its close button to end it, and the HUD controls the step names lit up (<see cref="HudRegistry.Highlight"/>). It counts
    /// what the player does from the applied commands
    /// (<see cref="CommandQueue.History"/>) and checks the step's condition
    /// twice a second against those counts and the city's statistics. Reads
    /// only; never changes the simulation. See docs/TUTORIALS.md.
    /// </summary>
    public sealed class TutorialHud : MonoBehaviour
    {
        const float CheckEverySeconds = 0.5f;
        public const string PanelId = "tutorial";

        PanelFrame m_Frame;
        VisualElement m_Root;
        VisualElement m_Dots;
        Label m_Text;
        VisualElement m_Waiting;
        Button m_Next;
        Button m_Skip;
        Button m_Restart;
        bool m_Hiding;
        bool m_Moved;
        int m_MovedStep = -1;
        float m_NextClearCheck;
        TutorialRun m_Run;
        int m_HistoryCursor;
        float m_NextCheck;
        bool m_Dirty = true;
        bool m_Closed;
        readonly List<VisualElement> m_LitPanels = new List<VisualElement>();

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
            // Its close button ends the tutorial, as End did.
            m_Frame.Closed += () =>
            {
                if (!m_Hiding) EndOrClose();
            };

            m_Dots = Ui.Box("os-row", "os-tutorial-dots");
            m_Frame.Body.Add(m_Dots);
            m_Text = Ui.Raw(string.Empty, "os-tutorial-text");
            m_Frame.Body.Add(m_Text);

            m_Waiting = new Icon("hourglass").Classes("os-icon-sm", "os-faint");
            Ui.LocaliseTooltip(m_Waiting, "This step moves on by itself once it is done.");
            m_Next = Ui.Button("Next", () => m_Run?.Next(), "os-primary");
            m_Next.name = "tutorial.next"; // for scripted runs (-osuiscript)
            m_Skip = Ui.IconButton(IconKind.Next, "Skip step", () => m_Run?.Next(), "os-quiet");
            m_Restart = Ui.IconButton(IconKind.Restore, "Restart", () => m_Run?.Restart(), "os-quiet");
            m_Frame.Body.Add(Ui.Box("os-row", "os-tutorial-buttons").With(m_Restart, m_Waiting, Ui.Box("os-grow"), m_Skip, m_Next));
            HudRegistry.Register(new HudPanel { Id = PanelId, Root = m_Root });

            if (TutorialSession.Next != null)
            {
                Begin(new TutorialRun(TutorialSession.Next));
                TutorialSession.Next = null;
            }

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

            HudRegistry.Highlight = null;
        }

        void MarkDirty() => m_Dirty = true;

        void Begin(TutorialRun run)
        {
            m_Run = run;
            m_Closed = false;
            TutorialSession.Active = run;
            // What the player did before the tutorial began does not count.
            m_HistoryCursor = CommandQueue.History.Count;
            run.Changed += OnChanged;
            HudRegistry.Highlight = IsLit;
            OnChanged(run);
        }

        void OnChanged(TutorialRun run)
        {
            m_Dirty = true;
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

        void EndOrClose()
        {
            if (m_Run == null)
            {
                return;
            }

            if (m_Run.Running)
            {
                m_Run.Abandon();
            }

            m_Closed = true;
            m_Dirty = true;
        }

        /// <summary>True when the showing step lights up the HUD element with this id.</summary>
        bool IsLit(string hudId) =>
            m_Run != null && m_Run.Running && !m_Closed && TutorialHighlight.Any(m_Run.Current, hudId, ZoneGroupOf);

        static string ZoneGroupOf(string zoneId) => ZoneCatalog.Find(zoneId)?.Group;

        void Update()
        {
            if (m_Root == null || m_Run == null)
            {
                return;
            }

            if (m_Run.Running)
            {
                CountCommands();
                foreach (HudTool tool in HudRegistry.Tools)
                {
                    if (tool.IsActive())
                    {
                        m_Run.ToolTurnedOn(tool.Id);
                    }
                }

                if (Time.unscaledTime >= m_NextCheck)
                {
                    m_NextCheck = Time.unscaledTime + CheckEverySeconds;
                    m_Run.Check(ReadStat);
                }
            }

            LightPanels();
            if (m_Run.Running)
            {
                KeepClearOfLit();
            }

            if (m_Dirty)
            {
                m_Dirty = false;
                Refresh();
            }
        }

        void Refresh()
        {
            bool shown = !m_Closed && (m_Run.Running || m_Run.Finished);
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

            if (!shown)
            {
                return;
            }

            int total = m_Run.Tutorial.Steps.Count;
            if (m_Run.Finished)
            {
                m_Frame.SetTitle(IconKind.Graduate, Translations.T(m_Run.Tutorial.Name));
                ShowDots(total, total);
                m_Text.text = Translations.T("Tutorial finished. Carry on with your city, or start another tutorial from the main menu.");
                m_Waiting.SetShown(false);
                m_Next.SetShown(false);
                m_Skip.SetShown(false);
                m_Restart.SetShown(true);
                return;
            }

            TutorialStep step = m_Run.Current;
            string package = m_Run.Tutorial.PackageId; // its own translations first (#821)
            m_Frame.SetTitle(IconKind.Graduate, Translations.TP(package, string.IsNullOrEmpty(step.Title) ? m_Run.Tutorial.Name : step.Title));
            ShowDots(m_Run.StepIndex, total);
            m_Dots.tooltip = Translations.T("{0} of {1}", m_Run.StepIndex + 1, total);
            m_Text.text = Translations.TP(package, step.Text);
            m_Waiting.SetShown(!step.Manual);
            m_Next.SetShown(step.Manual);
            m_Skip.SetShown(!step.Manual);
            m_Restart.SetShown(m_Run.StepIndex > 0);
        }

        /// <summary>One dot for each step: the ones done and this one filled, the rest empty.</summary>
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

        /// <summary>Lights the panels the step names (the toolbar's buttons are lit by the HUD).</summary>
        void LightPanels()
        {
            foreach (VisualElement lit in m_LitPanels)
            {
                lit.RemoveFromClassList("os-highlight");
            }

            m_LitPanels.Clear();
            foreach (HudPanel panel in HudRegistry.Panels)
            {
                if (panel.Root != null && panel.Id != PanelId && IsLit(panel.Id))
                {
                    panel.Root.AddToClassList("os-highlight");
                    m_LitPanels.Add(panel.Root);
                }
            }
        }

        /// <summary>Counts what the player did, from the commands applied since the last frame.</summary>
        void CountCommands()
        {
            IReadOnlyList<CommandQueue.Entry> history = CommandQueue.History;
            if (m_HistoryCursor > history.Count)
            {
                // The log was cleared (a new game or a load): start again from its end.
                m_HistoryCursor = history.Count;
                return;
            }

            for (m_HistoryCursor = System.Math.Max(m_HistoryCursor, CommandQueue.HistoryStart); m_HistoryCursor < history.Count; m_HistoryCursor++)
            {
                CommandQueue.Entry entry = history[m_HistoryCursor];
                if (entry.Issuer == GovernanceActors.Rules)
                {
                    continue;
                }

                Count(entry.Command);
            }
        }

        void Count(ISimCommand command)
        {
            switch (command)
            {
                case BuildRoadCommand road:
                    if (road.SegmentsCreated > 0)
                    {
                        m_Run.Count(TutorialStats.RoadsBuilt);
                        CountRoadLines(road.Section?.Modules);
                    }

                    break;
                case BuildRoundaboutCommand roundabout:
                    if (roundabout.Built) m_Run.Count(TutorialStats.RoadsBuilt);
                    break;
                case BuildRoadGridCommand grid:
                    if (grid.SegmentsCreated > 0) m_Run.Count(TutorialStats.RoadsBuilt);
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

        /// <summary>A statistic for a step's condition: the city now, or null when nothing measures it.</summary>
        static double? ReadStat(string name)
        {
            switch (name)
            {
                case TutorialStats.PoweredBuildings:
                    return UtilityStatus.Power.Ok;
                case TutorialStats.WateredBuildings:
                    return UtilityStatus.Water.Ok;
            }

            return RuleStats.Has(name) ? RuleStats.ReadForScript(name) : (double?)null;
        }
    }
}
