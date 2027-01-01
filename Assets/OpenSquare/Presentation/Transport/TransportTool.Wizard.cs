using System.Collections.Generic;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Simulation.Traffic;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;

namespace OpenSquare.Presentation.Transport
{
    /// <summary>
    /// The line wizard (issue #715): click a depot, then where the line starts and ends, and the whole line is
    /// proposed, its way as the vehicles would drive it and its stops both ways. Stops that stand are solid, new
    /// ones hollow. A stop dragged moves, a click takes one away, Shift-click adds one, and the way dragged goes
    /// by where it is let go. Enter builds the line with its stops as one command. Clicking the stops one by one
    /// is still there (<see cref="LineDrawing.Stops"/>), and is how a line is asked of the state.
    /// </summary>
    public sealed partial class TransportTool
    {
        /// <summary>How the line tool draws a line.</summary>
        public enum LineDrawing
        {
            /// <summary>Start and end; the wizard proposes the rest.</summary>
            Wizard,

            /// <summary>Every stop clicked in order.</summary>
            Stops,
        }

        /// <summary>How near the pointer takes hold of a stop, and of the way, metres; how far it moves before a click is a drag.</summary>
        const float StopGrab = 14f, WayGrab = 16f, DragMetres = 6f;

        /// <summary>The least time between two proposals while dragging, seconds.</summary>
        const float PlanSeconds = 0.12f;

        enum Grip
        {
            None,
            Stop,
            Via,
        }

        public LineDrawing Drawing { get; private set; } = LineDrawing.Wizard;

        /// <summary>Whether lines are drawn with the wizard now (a line asked of the state is clicked station by station).</summary>
        public bool WizardOn => CurrentMode == Mode.Line && Drawing == LineDrawing.Wizard && !StateLineDrawn;

        /// <summary>The line proposed, or null before the start and end are clicked.</summary>
        public WizardPlan Plan { get; private set; }

        /// <summary>Goes up whenever <see cref="Plan"/> changes, for the card.</summary>
        public int PlanChanges { get; private set; }

        readonly WizardCache m_WizardCache = new WizardCache();
        WizardRequest m_Request = new WizardRequest();
        float3? m_From, m_To;
        WayMeasure m_PlanOut, m_PlanBack;
        uint m_PlanVersion;
        Core.Traffic.TrafficNetwork m_PlanNetwork;
        TransitMode? m_PlanKind;
        float m_PlanAt;
        bool m_PlanDue;

        Grip m_Grip;
        bool m_GripBack, m_Dragged;
        int m_GripIndex;
        WizardStop m_Gripped;
        float3 m_GripFrom;

        /// <summary>Sets how lines are drawn, and opens the line tool.</summary>
        public void SelectDrawing(LineDrawing drawing)
        {
            if (Drawing != drawing || !Is(Mode.Line))
            {
                Drawing = drawing;
                Enter(Mode.Line);
            }
        }

        void ResetWizard()
        {
            m_From = m_To = null;
            m_Request = new WizardRequest();
            m_Grip = Grip.None;
            m_PlanDue = false;
            SetPlan(null);
        }

        void SetPlan(WizardPlan plan)
        {
            if (plan == null && Plan == null) return;
            Plan = plan;
            m_PlanOut = plan != null && plan.Out.Count > 1 ? new WayMeasure(plan.Out) : null;
            m_PlanBack = plan != null && plan.Back.Count > 1 ? new WayMeasure(plan.Back) : null;
            PlanChanges++;
        }

        /// <summary>Puts a line from one place to another into the wizard (a suggestion, #716); its depot is the nearest that is connected.</summary>
        public void LoadWizard(float3 from, float3 to, IEnumerable<float3> via, TransitMode kind)
        {
            Drawing = LineDrawing.Wizard;
            if (!Is(Mode.Line)) Enter(Mode.Line);
            LineKind = kind;
            m_Depot = null;
            m_StateDepot = false;
            ResetWizard();
            m_From = from;
            m_To = to;
            m_Request.Via.AddRange(via);
            m_PlanDue = true;
        }

        /// <summary>One step back in the wizard: what is held, the player's changes, the end, the start. False when nothing of it is left.</summary>
        bool WizardStepBack()
        {
            if (!WizardOn) return false;
            if (m_Grip != Grip.None)
            {
                m_Grip = Grip.None;
                m_PlanDue = true;
                return true;
            }

            if (m_To.HasValue)
            {
                m_To = null;
                float3? from = m_From;
                bool loaded = !m_Depot.HasValue; // a suggestion: back to the suggestions
                ResetWizard();
                if (!loaded) m_From = from;
                return true;
            }

            if (!m_From.HasValue) return false;
            m_From = null;
            return true;
        }

        /// <summary>[ and ] on a proposed line: one vehicle more or less, within what the depot holds. False when none is proposed.</summary>
        bool StepWizardVehicles(int step)
        {
            if (!WizardOn || Plan?.Figures == null) return false;
            m_Request.Vehicles = math.clamp(Plan.Figures.Vehicles + step, 1, math.max(1, Plan.FreeBays));
            m_PlanDue = true;
            return true;
        }

        /// <summary>Builds the line proposed (Enter, or the card's button). False when there is none that can be.</summary>
        public bool ConfirmWizard()
        {
            if (!WizardOn || m_PlanDue || Plan == null || !Plan.Ready) return false;
            Send(AddBusLineCommand.FromPlan(Plan, GameSession.IsScenarioEditor));
            m_Depot = null;
            ResetWizard();
            return true;
        }

        /// <summary>Proposes the line again where something changed: the clicks, the kind, the network, a stop built.</summary>
        void FollowPlan(EntityManager em)
        {
            if (!WizardOn || !m_From.HasValue || !m_To.HasValue) return;
            TrafficSystem traffic = em.World.GetExistingSystemManaged<TrafficSystem>();
            Core.Traffic.TrafficNetwork network = traffic?.Sim?.Network;
            uint version = TransportEditor.Version(em);
            if (Plan != null && (version != m_PlanVersion || network != m_PlanNetwork || m_PlanKind != LineKind)) m_PlanDue = true;
            if (!m_PlanDue || Time.unscaledTime < m_PlanAt + PlanSeconds) return;
            m_PlanDue = false;
            m_PlanAt = Time.unscaledTime;
            m_PlanVersion = version;
            m_PlanNetwork = network;
            m_PlanKind = LineKind;
            m_Request.Start = m_From.Value;
            m_Request.End = m_To.Value;
            m_Request.Kind = LineKind;
            m_Request.Editor = GameSession.IsScenarioEditor;
            m_Request.Depot = m_Depot.HasValue ? TransportEditor.FindFacility(em, m_Depot.Value, 4f, t => t.IsDepot) : Entity.Null;
            if (m_Depot.HasValue && m_Request.Depot == Entity.Null)
            {
                SetPlan(new WizardPlan { DepotFails = true, Reason = Translations.Mark("The depot is gone: click another.") });
                return;
            }

            SetPlan(TransportEditor.PlanLine(em, m_Request, m_WizardCache));
        }

        /// <summary>The wizard's part of the pointer over the map. False while a depot is still to be clicked, which the line tool does.</summary>
        bool WizardPointer(EntityManager em, Mouse mouse, Keyboard keyboard, Vector2 pointer, float3 ground)
        {
            if (!WizardOn || (!m_Depot.HasValue && !m_To.HasValue)) return false;
            float3 at = StopCursor(em, pointer, ground, out _);
            m_Hover = at;
            m_Valid = true;
            m_Reason = null;
            bool click = mouse.leftButton.wasPressedThisFrame;
            if (!m_To.HasValue)
            {
                m_Valid = !m_From.HasValue || math.distance(m_From.Value.xz, at.xz) > 50f;
                m_Reason = m_Valid ? null : Translations.Mark("The line ends too near its start.");
                if (click && !m_Valid) SentCommands.Tell(m_Reason); // #1931
                if (!click || !m_Valid) return true;
                if (m_From.HasValue) m_To = at;
                else m_From = at;
                m_PlanDue = m_To.HasValue;
                return true;
            }

            if (m_Grip != Grip.None)
            {
                Hold(em, at, mouse.leftButton.isPressed);
                return true;
            }

            // Another depot.
            Entity depot = TransportEditor.FindFacility(em, ground, 4f, t => t.IsDepot);
            if (depot != Entity.Null && (Plan == null || depot != Plan.Depot))
            {
                TransportFacilityType type = TransportCatalog.Type(em.GetComponentData<TransportFacility>(depot).Type.ToString());
                DepotNote(type, LineKind, out string cannot);
                m_Valid = cannot == null;
                m_Reason = cannot;
                m_Hover = em.GetComponentData<TransportFacility>(depot).Position;
                if (click && m_Valid)
                {
                    m_Depot = m_Hover;
                    m_StateDepot = false;
                    m_PlanDue = true;
                }
                else if (click) SentCommands.Tell(m_Reason); // #1931

                return true;
            }

            if (Plan == null) return true;
            if (keyboard.shiftKey.isPressed)
            {
                m_Reason = TransportEditor.WizardStopAt(em, Plan, GameSession.IsScenarioEditor, at, out WizardStop added);
                m_Valid = m_Reason == null;
                m_Hover = added.At;
                if (click && !m_Valid) SentCommands.Tell(m_Reason); // #1931
                if (click && m_Valid && !Plan.Stops.Out.Exists(s => LineWizard.Same(s, added)) && !Plan.Stops.Back.Exists(s => LineWizard.Same(s, added))) Pin(added, IsOnWayBack(added.At));
                return true;
            }

            if (Over(at, out m_Gripped, out m_GripBack, out m_GripIndex))
            {
                m_Hover = m_Gripped.At;
                if (click) Take(Grip.Stop, at);
                return true;
            }

            int via = m_Request.Via.FindIndex(v => math.distance(v.xz, at.xz) < StopGrab);
            float along = 0f, away = float.MaxValue;
            if (m_PlanOut != null) along = m_PlanOut.Project(at.xz, out away, out _);
            if (via >= 0 || away < WayGrab)
            {
                m_Hover = via >= 0 ? m_Request.Via[via] : m_PlanOut.At(along);
                if (!click) return true;
                m_GripIndex = via;
                Take(Grip.Via, at);
            }

            return true;
        }

        void Take(Grip grip, float3 at)
        {
            m_Grip = grip;
            m_GripFrom = at;
            m_Dragged = false;
        }

        /// <summary>The stop under the pointer, the nearest of both ways.</summary>
        bool Over(float3 at, out WizardStop stop, out bool back, out int index)
        {
            stop = default;
            back = false;
            index = -1;
            float best = StopGrab;
            for (int way = 0; way < 2; way++)
            {
                List<WizardStop> stops = way == 0 ? Plan.Stops.Out : Plan.Stops.Back;
                for (int i = 0; i < stops.Count; i++)
                {
                    float metres = math.distance(stops[i].At.xz, at.xz);
                    if (metres >= best) continue;
                    best = metres;
                    stop = stops[i];
                    back = way == 1;
                    index = i;
                }
            }

            return index >= 0;
        }

        /// <summary>What is held follows the pointer; let go, it stays there, or a click that never moved takes it away.</summary>
        void Hold(EntityManager em, float3 at, bool down)
        {
            if (!m_Dragged && math.distance(at.xz, m_GripFrom.xz) > DragMetres) m_Dragged = true;
            if (m_Grip == Grip.Via)
            {
                if (m_Dragged)
                {
                    if (m_GripIndex < 0)
                    {
                        // A new place to go by, in its order along the way.
                        float along = m_PlanOut == null ? 0f : m_PlanOut.Project(m_GripFrom.xz, out _, out _);
                        m_GripIndex = 0;
                        while (m_PlanOut != null && m_GripIndex < m_Request.Via.Count && m_PlanOut.Project(m_Request.Via[m_GripIndex].xz, out _, out _) < along) m_GripIndex++;
                        m_Request.Via.Insert(m_GripIndex, at);
                        m_PlanDue = true;
                    }
                    else if (math.distance(m_Request.Via[m_GripIndex].xz, at.xz) > 2f)
                    {
                        m_Request.Via[m_GripIndex] = at;
                        m_PlanDue = true;
                    }
                }
                else if (!down && m_GripIndex >= 0)
                {
                    m_Request.Via.RemoveAt(m_GripIndex);
                    m_PlanDue = true;
                }

                if (!down) m_Grip = Grip.None;
                return;
            }

            WizardStop put = default;
            if (m_Dragged)
            {
                m_Reason = TransportEditor.WizardStopAt(em, Plan, GameSession.IsScenarioEditor, at, out put);
                m_Valid = m_Reason == null;
                m_Hover = put.At;
            }

            if (down) return;
            m_Grip = Grip.None;
            if (!m_Dragged)
            {
                Drop(m_Gripped, m_GripBack);
                return;
            }

            if (!m_Valid) return;
            // By the stop itself: the line may have been proposed again while it was held.
            List<WizardStop> way = Plan.Stops.Out;
            bool first = !m_GripBack && way.Count > 0 && LineWizard.Same(way[0], m_Gripped);
            bool last = !m_GripBack && !first && way.Count > 0 && LineWizard.Same(way[way.Count - 1], m_Gripped);
            if (first || last)
            {
                // The line starts or ends there now.
                if (first) m_From = put.At;
                else m_To = put.At;
                m_Request.Edits.Out.RemoveAll(s => LineWizard.Same(s, m_Gripped));
                m_PlanDue = true;
                return;
            }

            Drop(m_Gripped, m_GripBack);
            Pin(put, m_GripBack);
        }

        void Drop(WizardStop stop, bool back)
        {
            List<WizardStop> pins = back ? m_Request.Edits.Back : m_Request.Edits.Out;
            if (pins.RemoveAll(s => LineWizard.Same(s, stop)) == 0) (back ? m_Request.Edits.DroppedBack : m_Request.Edits.Dropped).Add(stop.At.xz);
            m_PlanDue = true;
        }

        void Pin(WizardStop stop, bool back)
        {
            (back ? m_Request.Edits.Back : m_Request.Edits.Out).Add(stop);
            m_PlanDue = true;
        }

        /// <summary>Whether a stop the player adds serves the way back: the one of the two ways whose doors open on its side.</summary>
        bool IsOnWayBack(float3 at)
        {
            if (m_PlanBack == null || m_PlanOut == null || Plan.Stops.Back.Count == 0) return false;
            Core.Setup.TrafficSides sides = Core.Setup.GameSetup.Current.TrafficSides;
            bool left = (TransitSystems.Of(Plan.Mode).StreetTrack ? sides.Tram : sides.Road) == Core.Setup.TrafficSide.Left;
            left ^= TransportEditor.OtherSideThan(World.DefaultGameObjectInjectionWorld.EntityManager, left, at, TransitSystems.Of(Plan.Mode).StreetTrack); // #1729
            m_PlanOut.Project(at.xz, out float outAway, out float outSide);
            m_PlanBack.Project(at.xz, out float backAway, out float backSide);
            bool fitsOut = outAway <= LineWizard.OnWayMetres && LineWizard.RightSide(outSide, left);
            bool fitsBack = backAway <= LineWizard.OnWayMetres && LineWizard.RightSide(backSide, left);
            return fitsBack && (!fitsOut || backAway < outAway);
        }

        /// <summary>The proposed stops, for the count of homes within a walk (#724).</summary>
        void AddWizardStops()
        {
            if (!WizardOn || Plan == null) return;
            foreach (List<WizardStop> way in new[] { Plan.Stops.Out, Plan.Stops.Back })
            {
                foreach (WizardStop s in way)
                {
                    m_CatchNext.Add((s.At.x, s.At.z));
                    m_CatchNextHeights.Add(StopHeight(s.At));
                }
            }
        }

        /// <summary>The proposal on the map: the way out broad and the way back thin, stops that stand solid, new ones hollow.</summary>
        void WizardPreview()
        {
            if (!WizardOn) return;
            if (m_From.HasValue && Plan == null) m_Builder.AddDisc(2, m_From.Value, 5f, 1.2f);
            if (Plan == null) return;
            if (!m_Depot.HasValue && Plan.Depot != Entity.Null) m_Builder.AddDisc(2, Plan.DepotAt, 10f, 1f);
            int tone = Plan.Reason == null ? 2 : 1;
            Ribbon(Plan.Back, tone, 0.7f, 0.9f);
            Ribbon(Plan.Out, tone, 1.4f, 1f);
            foreach (float3 v in m_Request.Via) m_Builder.AddRing(2, v.xz, 4f, 0.6f, 1.3f);
            foreach (List<WizardStop> way in new[] { Plan.Stops.Out, Plan.Stops.Back })
            {
                float size = way == Plan.Stops.Out ? 5f : 4f;
                foreach (WizardStop s in way)
                {
                    if (s.IsNew) m_Builder.AddRing(0, s.At.xz, size, 1f, 1.2f);
                    else m_Builder.AddDisc(0, s.At, size, 1.2f);
                }
            }

            if (m_PlanOut == null) return;
            float spacing = LineWizard.SpacingOf(TransitSystems.Of(Plan.Mode));
            foreach ((float from, float to) in Plan.Stops.Missing)
            {
                // A station is missing here: a broken mark, as this kind of line builds none.
                int due = math.max(1, (int)math.round((to - from) / spacing) - 1);
                for (int k = 1; k <= due; k++) m_Builder.AddRing(1, m_PlanOut.At(from + (to - from) * k / (due + 1)).xz, 14f, 1.2f, 1.2f);
            }
        }

        void Ribbon(IReadOnlyList<float3> way, int bucket, float halfWidth, float height)
        {
            for (int i = 1; i < way.Count; i++) m_Builder.AddRibbon(bucket, way[i - 1], way[i], halfWidth, height);
        }

        /// <summary>What to do now, in a line; null when the wizard is not drawing.</summary>
        string WizardHint()
        {
            if (!WizardOn || (!m_Depot.HasValue && !m_To.HasValue)) return null;
            if (!m_From.HasValue) return Translations.T("Click where the line starts.");
            if (!m_To.HasValue) return Translations.T("Click where the line ends.");
            string what = Translations.T("Drag a stop or the way to change the line; click a stop to leave it out, Shift-click to add one. [ and ] change the vehicles; Enter builds it all.");
            return Plan?.Reason != null ? what + "\n" + Translations.T(Plan.Reason) : what;
        }
    }
}
