using System.Collections.Generic;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Draw;
using OpenSquare.Core.Keys;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Presentation.Rendering;
using OpenSquare.Presentation.Tools;
using OpenSquare.Presentation.Utilities;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;

namespace OpenSquare.Presentation.Transport
{
    /// <summary>
    /// Building cable cars (issue #196): click the stations in order (Ctrl-click
    /// for a bend: a tower that turns the line, or an angle station without
    /// passengers where the turn is larger, #1144), Enter builds the line (the
    /// towers go where the ground needs them, shown as you go), right click
    /// takes the last point back; and taking a line
    /// down by clicking one of its stations or towers. Every change goes
    /// through a command; the preview uses the same layout and checks.
    /// </summary>
    public sealed class RopewayTool : MonoBehaviour
    {
        public enum Mode
        {
            None,
            Build,
            Remove,
        }

        public Mode CurrentMode { get; private set; }

        /// <summary><see cref="RopewayType.Id"/> while building.</summary>
        public string TypeId { get; private set; } = RopewayCatalog.Gondola;

        public string LastMessage { get; private set; }

        readonly List<float3> m_Stations = new List<float3>();

        // Which of the points are bends, not stations (#1144).
        readonly List<bool> m_Bends = new List<bool>();
        bool m_HasHover;
        float3 m_Hover;
        Vector2 m_RightPress;
        ISimCommand m_Pending;

        // The preview's layout, worked out again only when the stations or the cursor move.
        readonly List<float3> m_Planned = new List<float3>();
        RopewayLayout m_Layout;
        string m_Reason;
        bool m_PlannedBend;
        int m_RemoveLine;

        // The drawing aids (#598): this frame's aim from the last station.
        Aim m_Aim;

        Mesh m_Mesh;
        readonly UtilityMeshBuilder m_Builder = new UtilityMeshBuilder(3);
        Material m_Ok, m_No, m_Mark;

        public bool IsActive => CurrentMode != Mode.None;

        void Awake()
        {
            m_Mesh = new Mesh { name = "Cable car tool preview" };
            m_Mesh.MarkDynamic();
            m_Ok = ViewColours.Unlit(ViewTone.Valid);
            m_No = ViewColours.Unlit(ViewTone.Invalid);
            m_Mark = ViewColours.Unlit(ViewTone.Mark);
        }

        void OnDestroy() => Destroy(m_Mesh);
        void OnEnable()
        {
            ToolCoordinator.Activated += OnOtherTool;
            EscLadder.Join(this, EscRung.Tool, StepBack);   // Esc (#465)
        }

        void OnDisable()
        {
            ToolCoordinator.Activated -= OnOtherTool;
            EscLadder.Leave(this);
        }

        void OnOtherTool(object tool)
        {
            if (tool != (object)this)
            {
                Leave();
            }
        }

        public void SelectBuild(string typeId)
        {
            if (RopewayCatalog.Type(typeId) == null)
            {
                return;
            }

            Enter(Mode.Build);
            TypeId = typeId;
        }

        public void SelectRemove() => Enter(Mode.Remove);

        public bool Is(Mode mode, string typeId = null) => CurrentMode == mode && (typeId == null || TypeId == typeId);

        public void Leave()
        {
            CurrentMode = Mode.None;
            m_Stations.Clear();
            m_Bends.Clear();
            m_Layout = null;
        }

        void Enter(Mode mode)
        {
            CurrentMode = mode;
            m_Stations.Clear();
            m_Bends.Clear();
            m_Layout = null;
            m_Planned.Clear();
            LastMessage = null;
            ToolCoordinator.Activate(this);
        }

        /// <summary>Esc (the ladder, #465) and a right click: the last station goes, then the tool.</summary>
        bool StepBack()
        {
            if (CurrentMode == Mode.None) return false;
            if (CurrentMode == Mode.Build && m_Stations.Count > 0)
            {
                m_Stations.RemoveAt(m_Stations.Count - 1);
                m_Bends.RemoveAt(m_Bends.Count - 1);
            }
            else Leave();
            return true;
        }

        void Update()
        {
            CollectResult();
            Keyboard keyboard = ToolCoordinator.TextInputActive ? null : Keyboard.current;
            Mouse mouse = Mouse.current;
            if (keyboard == null || mouse == null || CurrentMode == Mode.None)
            {
                m_HasHover = false;
                return;
            }

            if (mouse.rightButton.wasPressedThisFrame) m_RightPress = mouse.position.ReadValue();
            bool rightClick = mouse.rightButton.wasReleasedThisFrame && (mouse.position.ReadValue() - m_RightPress).sqrMagnitude < 25f;
            if (rightClick)
            {
                StepBack();
                return;
            }

            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated)
            {
                return;
            }

            EntityManager em = world.EntityManager;
            if (CurrentMode == Mode.Build && KeyInput.Pressed(KeyIds.Confirm, keyboard) && m_Stations.Count >= 2)
            {
                Send(new AddCableCarLineCommand(TypeId, m_Stations, m_Bends, GameSession.IsScenarioEditor));
                m_Stations.Clear();
                m_Bends.Clear();
                m_Layout = null;
            }

            m_HasHover = false;
            Vector2 pointer = mouse.position.ReadValue();
            if (ToolCoordinator.IsOverPanel(pointer) || !TryGround(pointer, out float3 ground))
            {
                return;
            }

            m_HasHover = true;
            m_Hover = ground;
            if (CurrentMode == Mode.Remove)
            {
                m_RemoveLine = RopewayEditor.LineNear(em, ground, 30f);
                if (mouse.leftButton.wasPressedThisFrame && m_RemoveLine > 0)
                {
                    Send(new RemoveCableCarLineCommand(m_RemoveLine));
                }

                return;
            }

            // Shift snaps the angle and length from the last station, Alt keeps straight on (#598).
            m_Aim = default;
            if (m_Stations.Count > 0)
            {
                float3 last = m_Stations[m_Stations.Count - 1];
                bool hasReference = m_Stations.Count > 1;
                m_Aim = LineAids.Apply(last, ref ground, hasReference, hasReference ? last - m_Stations[m_Stations.Count - 2] : default, keyboard);
                m_Hover = ground;
                LineAids.Show(m_Aim, last, ground);
            }

            // The line as it would be with a station at the cursor. A bend (Ctrl, #1144) is checked once the point after it is
            // under the cursor: what stands there, a turning tower or an angle station, follows from the turn.
            bool bend = keyboard.ctrlKey.isPressed && m_Stations.Count > 0;
            var stations = new List<float3>(m_Stations) { ground };
            var isStation = new List<bool>();
            foreach (bool b in m_Bends) isStation.Add(!b);
            isStation.Add(true);
            if (!SameAs(stations) || bend != m_PlannedBend)
            {
                m_Planned.Clear();
                m_Planned.AddRange(stations);
                m_PlannedBend = bend;
                RopewayType type = RopewayCatalog.Type(TypeId);
                m_Reason = stations.Count >= 2 && !bend ? RopewayEditor.Check(em, type, stations, isStation, GameSession.IsScenarioEditor, out m_Layout) : null;
                if (stations.Count < 2 || bend)
                {
                    m_Layout = null;
                }
            }

            ShowPrice();
            if (mouse.leftButton.wasPressedThisFrame && (m_Stations.Count == 0 || m_Reason == null))
            {
                m_Stations.Add(ground);
                m_Bends.Add(bend);
            }
            else if (mouse.leftButton.wasPressedThisFrame) SentCommands.Tell(m_Reason); // #1931
        }

        /// <summary>The card by the cursor (#463): why the line cannot be built, else its rope, towers, time end to end and price.</summary>
        void ShowPrice()
        {
            RopewayType type = RopewayCatalog.Type(TypeId);
            var quote = new CostQuote();
            if (m_Reason != null)
            {
                quote.Refusal = Translations.T(m_Reason);
            }
            else if (type != null && m_Layout != null && m_Layout.Ok)
            {
                float metres = m_Layout.RopeMetres;
                int minutes = (int)math.ceil((metres / type.LineSpeed + (m_Layout.Stations - 1) * type.StationSeconds) / 60f);
                // TRANSLATORS: A text in the ropeway tool. {0} is a length; {1} is the towers; {2} is the minutes
                quote.Note = Translations.T("{0} in all, {1} towers, {2} min end to end", DisplayUnits.Length(metres), m_Layout.Towers, minutes);
                if (!GameSession.IsScenarioEditor) quote.CostCents = m_Layout.BuildCents(type);
            }

            if (CostPreview.HasSomethingToShow(quote)) CostPreview.Show(quote, Time.frameCount);
        }

        // Whether the preview is already of these stations (the cursor moved less than a couple of metres).
        bool SameAs(List<float3> stations)
        {
            if (stations.Count != m_Planned.Count)
            {
                return false;
            }

            for (int i = 0; i < stations.Count; i++)
            {
                if (math.distancesq(stations[i].xz, m_Planned[i].xz) > 4f)
                {
                    return false;
                }
            }

            return true;
        }

        void Send(ISimCommand command)
        {
            SentCommands.Send(command); // in a session the copy that applies carries the result (issue #544)
            m_Pending = command;
        }

        void CollectResult()
        {
            switch (SentCommands.Result(m_Pending))
            {
                case AddCableCarLineCommand add when add.Line != Entity.Null || add.Reason != null:
                    LastMessage = add.Reason != null
                        ? Translations.T(add.Reason)
                        // TRANSLATORS: A text in the ropeway tool. {0} is the number
                        : Translations.T("Cable car {0} is open.", add.Number) + (add.CostCents > 0 ? " " + DisplayUnits.Money(add.CostCents / 100.0) : "");
                    m_Pending = null;
                    break;
                case RemoveCableCarLineCommand remove when remove.Removed:
                    // TRANSLATORS: A text in the ropeway tool. {0} is the number
                    LastMessage = Translations.T("Cable car {0} was taken down.", remove.Number);
                    m_Pending = null;
                    break;
            }
        }

        static bool TryGround(Vector2 screen, out float3 point)
        {
            point = default;
            Camera camera = Camera.main;
            if (camera == null)
            {
                return false;
            }

            Ray ray = camera.ScreenPointToRay(screen);
            if (MapSession.HasMap)
            {
                if (!MapSession.Current.Raycast(ray.origin, ray.direction, camera.farClipPlane, out float3 hit))
                {
                    return false;
                }

                point = new float3(hit.x, 0f, hit.z);
                return true;
            }

            if (math.abs(ray.direction.y) < 1e-4f)
            {
                return false;
            }

            float distance = -ray.origin.y / ray.direction.y;
            if (distance < 0f)
            {
                return false;
            }

            Vector3 p = ray.origin + ray.direction * distance;
            point = new float3(p.x, 0f, p.z);
            return true;
        }

        void LateUpdate()
        {
            if (CurrentMode == Mode.None)
            {
                return;
            }

            m_Builder.Clear();
            RopewayType type = RopewayCatalog.Type(TypeId);
            if (CurrentMode == Mode.Build && type != null)
            {
                int bucket = m_Reason == null ? 0 : 1;
                for (int i = 0; i < m_Stations.Count; i++)
                {
                    // A bend's mark is smaller than a station's.
                    m_Builder.AddDisc(2, m_Stations[i], m_Bends[i] ? type.StationLength * 0.2f : type.StationLength * 0.5f, 1f);
                }

                if (m_HasHover)
                {
                    m_Builder.AddDisc(bucket, m_Hover, type.StationLength * 0.5f, 1.2f);
                }

                if (m_Layout != null)
                {
                    List<RopewaySupport> s = m_Layout.Supports;
                    for (int i = 0; i < s.Count; i++)
                    {
                        var at = new float3(s[i].X, s[i].Y, s[i].Z);
                        float ground = MapSession.HasMap ? MapSession.GroundHeight(s[i].X, s[i].Z) : 0f;
                        if (s[i].Angle)
                        {
                            // An angle station without passengers (#1144): its building, and the ring of its bullwheel.
                            m_Builder.AddDisc(2, at, type.RopeGauge * 0.5f + 0.5f, 0.6f);
                            m_Builder.AddBoxAt(bucket, at, ground, 0f, new float3(type.StationWidth * 0.6f, s[i].Y - ground, type.StationWidth * 0.6f));
                        }
                        else if (s[i].Tower)
                        {
                            // A tower; one that turns the line is marked with its sheaves' beam (#1144).
                            m_Builder.AddBoxAt(bucket, at, ground, 0f, new float3(1.5f, s[i].Y - ground, 1.5f));
                            if (s[i].Turning) m_Builder.AddDisc(2, at, type.RopeGauge * 0.5f + 1f, 0.6f);
                        }

                        if (i > 0)
                        {
                            m_Builder.AddSpan(bucket, new float3(s[i - 1].X, s[i - 1].Y, s[i - 1].Z), at, 0.6f, true);
                        }
                    }
                }
                else if (m_HasHover && m_Stations.Count > 0)
                {
                    m_Builder.AddRibbon(bucket, m_Stations[m_Stations.Count - 1], m_Hover, 1f, 1f);
                }
            }
            else if (m_HasHover)
            {
                m_Builder.AddDisc(m_RemoveLine > 0 ? 0 : 1, m_Hover, 6f, 1f);
            }

            if (CurrentMode == Mode.Build && m_HasHover && m_Stations.Count > 0)
            {
                float3 last = m_Stations[m_Stations.Count - 1];
                bool hasReference = m_Stations.Count > 1;
                LineAids.DrawGuides(m_Aim, last, hasReference, hasReference ? last - m_Stations[m_Stations.Count - 2] : default);
            }

            m_Builder.ToMesh(m_Mesh);
            Material[] materials = { m_Ok, m_No, m_Mark };
            for (int i = 0; i < 3; i++)
            {
                if (m_Mesh.GetSubMesh(i).indexCount > 0)
                {
                    var rp = new RenderParams(materials[i]) { shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off };
                    Graphics.RenderMesh(rp, m_Mesh, i, Matrix4x4.identity);
                }
            }
        }

        /// <summary>One line for the HUD: what to do now, what the line would be and cost, and why it cannot be built.</summary>
        public string Hint()
        {
            string what;
            switch (CurrentMode)
            {
                case Mode.Build:
                {
                    RopewayType type = RopewayCatalog.Type(TypeId);
                    // TRANSLATORS: the cable car tool's hint; {0} the number of points clicked so far. A bend becomes a tower that turns the line, or an angle station where passengers cannot get on.
                    what = Translations.N(m_Stations.Count, "Click the stations in order ({0} so far); Ctrl-click for a bend. Enter builds the line. Right click takes a point back.",
                        "Click the stations in order ({0} so far); Ctrl-click for a bend. Enter builds the line. Right click takes a point back.", m_Stations.Count);
                    // TRANSLATORS: A text in the ropeway tool. {0} is the capacity per hour
                    what += " " + Translations.T(type.Name) + " " + Translations.T("{0} people an hour each way.", type.CapacityPerHour);
                    // The rope's length, towers, time and price are on the card by the cursor (#463).
                    break;
                }

                case Mode.Remove:
                    what = Translations.T("Click a cable car station or tower to take the line down.");
                    break;
                default:
                    return null;
            }

            string extra = m_HasHover && CurrentMode == Mode.Build && m_Reason != null ? null : LastMessage;   // the refusal is on the card by the cursor
            return string.IsNullOrEmpty(extra) ? what : what + "\n" + extra;
        }
    }
}
