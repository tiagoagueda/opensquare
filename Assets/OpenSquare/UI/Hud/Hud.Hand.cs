using System.Collections.Generic;
using OpenSquare.Presentation.Tools;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// The hand and the Esc ladder (issue #465; docs/UI.md, "The hand and
    /// Esc"). Part of <see cref="Hud"/>.
    ///
    /// The HUD is the one place that reads Esc in a city: each press goes to
    /// <see cref="EscLadder.Press"/>. The HUD's own rungs are the modals (the
    /// tool search, the pause menu when open), a tool still in hand that has
    /// no step of its own, the tray (the lens list, then a group's options),
    /// the newest panel in a slot, and last the pause menu. Tools, the camera
    /// and photo mode join their own rungs.
    /// </summary>
    public sealed partial class Hud
    {
        void OnEnable()
        {
            EscLadder.Join(this, EscRung.Modal, EscCloseModal);
            EscLadder.Join(this, EscRung.Hand, EscDropTool);
            EscLadder.Join(this, EscRung.Tray, EscCloseTray);
            EscLadder.Join(this, EscRung.Panel, HudLayout.CloseNewest);   // a frame in a slot (#455), never the tutorial's (#1998)
            EscLadder.Join(this, EscRung.Pause, EscOpenPauseMenu);
        }

        void OnDisable()
        {
            EscLadder.Leave(this);
            ToolCoordinator.Hand = HandState.Look;
        }

        /// <summary>Esc was pressed with the keyboard free (no text field, no console): one step down the ladder.</summary>
        void PressEsc()
        {
            if (m_Root == null) return;
            EscLadder.Press();
        }

        bool EscCloseModal()
        {
            if (m_Search != null && m_Search.IsOpen)
            {
                m_Search.Close();
                return true;
            }

            // The search box closed itself on this Esc, in its own field: the press is spent.
            if (m_Search != null && m_Search.JustClosed) return true;

            if (m_PauseMenu != null)
            {
                SetPauseMenu(false);
                return true;
            }

            return false;
        }

        /// <summary>
        /// A tool still in hand that took no step of its own: put it down, so
        /// the hand is back to Look. Planning tools (map modes), windows and
        /// tools whose frame is shown in a slot are left to the later rungs.
        /// </summary>
        bool EscDropTool()
        {
            IReadOnlyList<HudTool> tools = HudRegistry.Tools;
            for (int i = 0; i < tools.Count; i++)
            {
                HudTool tool = tools[i];
                if (tool.Group == "Planning" || !WorksOnTheMap(tool) || InspectPanel.Windows.Contains(tool.Id) ||
                    HudLayout.Book.IsShown(tool.Id) || !tool.IsActive())
                {
                    continue;
                }

                tool.Toggle();
                return true;
            }

            return false;
        }

        bool EscCloseTray()
        {
            if (m_OverlayPopup != null && !m_OverlayPopup.ClassListContains("os-hidden"))
            {
                m_OverlayPopup.SetShown(false);
                return true;
            }

            if (m_OpenMenu != null)
            {
                SetOpenMenu(null);
                return true;
            }

            return false;
        }

        bool EscOpenPauseMenu()
        {
            if (m_Root == null) return false;
            SetPauseMenu(true);
            return true;
        }

        DistrictTool m_HandDistricts;
        MeasureTool m_HandMeasure;
        JourneyPlannerTool m_HandJourney; // #717
        bool m_HandToolsFound;

        /// <summary>
        /// Works out the hand (issue #465) and shows it on the HUD's root:
        /// <see cref="ToolCoordinator.Hand"/> is Build while a tool that takes
        /// clicks on the city is on, Look otherwise; the root carries
        /// <c>.os-hand-build</c> or <c>.os-hand-look</c>, for the dock to style
        /// itself from. Called each frame after the tools have updated.
        /// </summary>
        void ShowHand()
        {
            bool build = TakesClicks();
            ToolCoordinator.Hand = build ? HandState.Build : HandState.Look;
            if (m_Root == null || m_Root.ClassListContains("os-hand-build") == build && m_Root.ClassListContains("os-hand-look") != build) return;
            m_Root.EnableInClassList("os-hand-build", build);
            m_Root.EnableInClassList("os-hand-look", !build);
        }

        /// <summary>
        /// Whether a tool that takes clicks on the city is on. Windows such as
        /// statistics do not count, nor do the planning map modes; a land-use
        /// or geology brush does, a permit in hand, the district map (a click
        /// picks a district), the measure tool (#705) and the journey planner (#717).
        /// </summary>
        bool TakesClicks()
        {
            IReadOnlyList<HudTool> tools = HudRegistry.Tools;
            for (int i = 0; i < tools.Count; i++)
            {
                HudTool tool = tools[i];
                if (tool.Group != "Planning" && !InspectPanel.Windows.Contains(tool.Id) && tool.IsActive()) return true;
            }

            if (m_LandUseTool != null && m_LandUseTool.Shown && m_LandUseTool.Brush.HasValue) return true;
            if (m_GeologyTool != null && m_GeologyTool.TakesClicks) return true;
            if (!m_HandToolsFound)
            {
                // Added by CityBootstrap with the city's other tools: looked for once.
                m_HandToolsFound = true;
                m_HandDistricts = FindAnyObjectByType<DistrictTool>();
                m_HandMeasure = FindAnyObjectByType<MeasureTool>();
                m_HandJourney = FindAnyObjectByType<JourneyPlannerTool>();
            }

            return (m_HandDistricts != null && m_HandDistricts.Shown) || (m_HandMeasure != null && m_HandMeasure.Armed)
                || (m_HandJourney != null && m_HandJourney.Armed);
        }
    }
}
