using System.Collections.Generic;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Draw;
using OpenSquare.Core.Keys;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transport;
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
    /// Placing car parks, bus depots and stops (click to place; they turn to
    /// face the nearest road until R turns them by hand; [ and ] choose the
    /// basement levels of an underground car park), drawing bus lines (click
    /// a depot, then the stops in order, Enter to open the line, [ and ] for
    /// the number of buses; the kind of line, metro, commuter, intercity or
    /// high-speed among others, is chosen in the menu, see <see cref="LineKind"/>), and removal. Every change goes through a
    /// command; the preview uses the same snapping and checks as the build.
    /// </summary>
    public sealed partial class TransportTool : MonoBehaviour
    {
        public enum Mode
        {
            None,
            Place,
            Line,
            Remove,
        }

        public Mode CurrentMode { get; private set; }

        /// <summary>Facility type id while placing.</summary>
        public string TypeId { get; private set; }

        /// <summary>Basement levels for the next underground car park.</summary>
        public int Levels { get; private set; } = 2;

        /// <summary>How the next underground car park or station is kept dry below the water table (issue #572); M changes it, the panel can set it.</summary>
        public Core.Underground.GroundMitigation Mitigation { get; set; } = Core.Underground.GroundMitigation.Auto;

        /// <summary>Buses for the next line.</summary>
        public int Buses { get; private set; } = 3;

        /// <summary>The kind of the next line, or null for automatic (the depot's usual kind, or what its track takes). Kept between lines.</summary>
        public Core.Transit.TransitMode? LineKind { get; private set; }

        public string LastMessage { get; private set; }

        /// <summary>Whether a click at the hover leaves big transport drawn, to ask of the state (issue #887), rather than building it.</summary>
        bool m_Asks;

        bool m_HasHover;
        float3 m_Hover;
        float m_Yaw;
        bool m_ManualYaw;
        bool m_Valid;
        string m_Reason;

        // An underground station under the cursor (issue #203): where its box and stair heads would go, and its price.
        Simulation.Underground.UndergroundStationEditor.Plan m_Station;
        bool m_HasStation;
        long m_StationCents;
        Vector2 m_RightPress;
        ISimCommand m_Pending;
        float3? m_Depot;

        /// <summary>What the depot under the cursor runs, or which depots can run the chosen kind (#433); and the chosen depot's.</summary>
        string m_DepotNote, m_ChosenDepotNote;

        /// <summary>
        /// The line tool's word on a depot before it is clicked (#433): the kinds
        /// it runs; with a kind chosen that it cannot run, why not
        /// (<paramref name="cannot"/>, untranslated) and which depots can. Translated.
        /// </summary>
        static string DepotNote(TransportFacilityType depot, Core.Transit.TransitMode? kind, out string cannot)
        {
            cannot = null;
            if (kind.HasValue && (depot == null || !Core.Transit.LineKinds.RunsFrom(kind.Value, depot)))
            {
                cannot = depot == null ? null : Core.Transit.LineKinds.DepotReason(kind.Value, depot);
                var names = new List<string>();
                foreach (TransportFacilityType t in Core.Transit.DepotYards.DepotsFor(kind.Value, TransportCatalog.Types)) names.Add(NameUnits.Shown(t.Name));
                return names.Count == 0
                    ? Translations.T("No depot runs this kind of line yet.")
                    // TRANSLATORS: A text in the transport tool. {0} is a list of names, joined with commas
                    : Translations.T("Depots for this kind of line: {0}.", string.Join(", ", names));
            }

            if (depot == null) return null;
            var kinds = new List<string>();
            foreach (Core.Transit.TransitMode m in Core.Transit.DepotYards.KindsOf(depot)) kinds.Add(Translations.T(Core.Transit.LineKinds.Name(m)));
            // TRANSLATORS: A text in the transport tool. {0} is a list of names, joined with commas
            return kinds.Count == 0 ? null : Translations.T("This depot runs: {0}.", string.Join(", ", kinds));
        }
        readonly List<float3> m_Stops = new List<float3>();

        // The walking catchments of the stops of the line being drawn (issue #724).
        /// <summary>How often the homes and the open lines' stops are read again, seconds; new homes marked at most.</summary>
        const float CatchmentSeconds = 5f;
        const int MarkedHomes = 1500;
        readonly Core.Transit.StopCatchment m_Catchment = new Core.Transit.StopCatchment();
        readonly List<(float x, float z)> m_CatchStops = new List<(float x, float z)>();
        readonly List<(float x, float z)> m_CatchNext = new List<(float x, float z)>();
        readonly List<float> m_CatchHeights = new List<float>();
        readonly List<float> m_CatchNextHeights = new List<float>();
        readonly List<Core.Transit.StopCatchment.Served> m_Served = new List<Core.Transit.StopCatchment.Served>();
        List<Core.Services.ServiceSite> m_Sites;
        float m_SitesTime, m_CatchReach;
        World m_SitesWorld;

        // The walks along the streets (issue #829), made again when the traffic network is.
        /// <summary>Street pieces of the catchments drawn at most.</summary>
        const int DrawnStreets = 2000;
        Core.Transit.StopWalks m_Walks;
        Core.Traffic.TrafficNetwork m_WalksNetwork;

        Mesh m_Mesh;
        readonly UtilityMeshBuilder m_Builder = new UtilityMeshBuilder(4);
        Material m_Ok, m_No, m_Mark, m_Reach;

        public bool IsActive => CurrentMode != Mode.None;

        void Awake()
        {
            m_Mesh = new Mesh { name = "Transport tool preview" };
            m_Mesh.MarkDynamic();
            m_Ok = ViewColours.Unlit(ViewTone.Valid);
            m_No = ViewColours.Unlit(ViewTone.Invalid);
            m_Mark = ViewColours.Unlit(ViewTone.Mark);
            m_Reach = ViewColours.Unlit(ViewTone.Valid, 0.4f);
        }

        /// <summary>
        /// The kind of the line being drawn, as far as its walk to a stop goes:
        /// the one chosen, else the depot's usual one (a tram where a train
        /// depot's line starts at a street stop).
        /// </summary>
        Core.Transit.TransitMode DrawnKind(EntityManager em, float3 firstStop)
        {
            if (WizardOn && Plan?.Vehicle != null) return Plan.Mode;   // the wizard's proposal (#715)
            if (LineKind.HasValue || !m_Depot.HasValue) return LineKind ?? (m_Near.HasValue ? ThroughKind : Core.Transit.TransitMode.Bus);
            Entity depot = TransportEditor.FindFacility(em, m_Depot.Value, 4f, t => t.IsDepot);
            TransportFacilityType type = depot == Entity.Null ? null : TransportCatalog.Type(em.GetComponentData<TransportFacility>(depot).Type.ToString());
            if (type?.Kind == TransportFacilityKind.RailDepot &&
                !TransportEditor.AtRailStation(em, firstStop, 4f))
            {
                // A street stop: the system on street track that the depot has a yard for, else the first (#434).
                if ((Core.Transit.LineKinds.StreetKindAt(type) ?? Core.Transit.LineKinds.StreetKind) is Core.Transit.TransitMode street) return street;
            }

            IReadOnlyList<Core.Transit.TransitMode> kinds = Core.Transit.LineKinds.AutomaticFor(type);
            return kinds.Count > 0 ? kinds[0] : Core.Transit.TransitMode.Bus;
        }

        /// <summary>
        /// Counts who lives within a walk of the stops chosen and the one under
        /// the cursor (issue #724). Counted again only when the stops change or
        /// the homes are old.
        /// </summary>
        void UpdateCatchment()
        {
            World world = World.DefaultGameObjectInjectionWorld;
            m_CatchNext.Clear();
            m_CatchNextHeights.Clear();
            AddWizardStops();
            if (CurrentMode == Mode.Line && ((m_Depot.HasValue && !WizardOn) || m_Near.HasValue))
            {
                foreach (float3 s in m_Stops)
                {
                    m_CatchNext.Add((s.x, s.z));
                    m_CatchNextHeights.Add(StopHeight(s));
                }

                if (m_HasHover && m_Valid && !m_Stops.Contains(m_Hover))
                {
                    m_CatchNext.Add((m_Hover.x, m_Hover.z));
                    m_CatchNextHeights.Add(StopHeight(m_Hover));
                }
            }

            if (m_CatchNext.Count == 0 || world == null || !world.IsCreated)
            {
                m_CatchStops.Clear();
                return;
            }

            EntityManager em = world.EntityManager;
            bool streetsChanged = FollowStreets(world);
            bool old = streetsChanged || m_Sites == null || m_SitesWorld != world || Time.unscaledTime >= m_SitesTime + CatchmentSeconds;
            float3 first = m_Stops.Count > 0 ? m_Stops[0] : new float3(m_CatchNext[0].x, 0f, m_CatchNext[0].z);
            float reach = Core.Transit.TransitModes.WalkReachMetres(DrawnKind(em, first));
            bool same = !old && reach == m_CatchReach && m_CatchNext.Count == m_CatchStops.Count;
            for (int i = 0; same && i < m_CatchNext.Count; i++) same = m_CatchNext[i] == m_CatchStops[i] && (m_CatchNextHeights[i] == m_CatchHeights[i] || (float.IsNaN(m_CatchNextHeights[i]) && float.IsNaN(m_CatchHeights[i])));
            if (same) return;

            if (old) ReadServed(world, em);

            m_CatchStops.Clear();
            m_CatchStops.AddRange(m_CatchNext);
            m_CatchHeights.Clear();
            m_CatchHeights.AddRange(m_CatchNextHeights);
            m_CatchReach = reach;
            m_Catchment.Count(m_CatchStops, m_CatchHeights, reach, m_Served, m_Sites, m_Walks);
        }

        /// <summary>Reads the homes and the open lines' stops again.</summary>
        void ReadServed(World world, EntityManager em)
        {
            m_Sites = Simulation.Services.ServiceMonthSystem.Sites(em);
            m_SitesTime = Time.unscaledTime;
            m_SitesWorld = world;
            m_Served.Clear();
            foreach ((Entity e, BusLine line) in TransportEditor.Lines(em))
            {
                float walk = Core.Transit.TransitModes.WalkReachMetres(line.Mode);
                foreach (BusLineStop s in em.GetBuffer<BusLineStop>(e, true)) Serves(s.Stop);
                if (!em.HasBuffer<BusLineReturnStop>(e)) continue;
                foreach (BusLineReturnStop s in em.GetBuffer<BusLineReturnStop>(e, true)) Serves(s.Stop); // its way back by another street (#715)

                void Serves(Entity stop)
                {
                    if (!Simulation.Stations.LinePlatforms.PositionOf(em, stop, out float3 at)) return; // gone; a drawn station counts (#1764)
                    m_Served.Add(new Core.Transit.StopCatchment.Served(at.x, at.z, walk, StopHeight(at)));
                }
            }
        }

        /// <summary>The height a stop stands at when it is on a deck or in a tunnel; NaN on the ground (issue #824).</summary>
        static float StopHeight(float3 at) => TransportEditor.StopOffGround(at) ? at.y : float.NaN;

        /// <summary>
        /// Takes up the walking graph of the current traffic network, built
        /// again only when the network is (as the accessibility layers do);
        /// none without one, and the catchments fall back to straight lines.
        /// True when it changed.
        /// </summary>
        bool FollowStreets(World world)
        {
            Simulation.Traffic.TrafficSystem traffic = world.GetExistingSystemManaged<Simulation.Traffic.TrafficSystem>();
            Core.Traffic.TrafficNetwork network = traffic != null && !traffic.DemoActive ? traffic.Sim?.Network : null;
            if (network == m_WalksNetwork) return false;
            m_WalksNetwork = network;
            Core.Accessibility.TravelGraph graph = Simulation.Accessibility.AccessGraphBuilder.Build(network, Core.Accessibility.AccessMode.Walk);
            m_Walks = graph == null ? null : new Core.Transit.StopWalks(graph);
            return true;
        }

        /// <summary>
        /// The streets walked from the stops (issue #829), else a ring round a
        /// stop's straight-line catchment, and a dot on each home no open line
        /// reaches yet (as the service tool shows reach).
        /// </summary>
        void CatchmentPreview()
        {
            if (m_CatchStops.Count == 0) return;
            for (int i = 0; i < m_CatchStops.Count; i++)
            {
                if (!m_Catchment.AlongStreets(i)) m_Builder.AddRing(3, new float2(m_CatchStops[i].x, m_CatchStops[i].z), m_CatchReach, 1f);
            }

            for (int i = 0; i < m_Catchment.Streets.Count && i < DrawnStreets; i++)
            {
                (float x0, float z0, float x1, float z1) = m_Catchment.Streets[i];
                m_Builder.AddRibbon(3, new float3(x0, 0f, z0), new float3(x1, 0f, z1), 1.5f, 0.6f);
            }

            for (int i = 0; i < m_Catchment.Newly.Count && i < MarkedHomes; i++)
            {
                Core.Services.ServiceSite s = m_Catchment.Newly[i];
                m_Builder.AddDisc(2, new float3(s.X, 0f, s.Z), 3.5f, 0.8f);
            }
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

        // ------------------------------------------------------------------ selection (HUD)

        public void SelectPlace(string typeId)
        {
            if (TransportCatalog.Type(typeId) == null)
            {
                return;
            }

            Enter(Mode.Place);
            TypeId = typeId;
        }

        /// <summary>
        /// The place tool set as a facility on the map stands, from the pick key
        /// (#828): its type, heading and basement levels. A stop still faces its
        /// road wherever it is put.
        /// </summary>
        public void Pick(string typeId, float yaw, int levels)
        {
            SelectPlace(typeId);
            if (CurrentMode != Mode.Place) return;
            m_Yaw = yaw;
            m_ManualYaw = true;
            if (levels > 0) Levels = math.clamp(levels, 1, TransportCatalog.MaxUndergroundLevels);
        }

        public void SelectLine() => Enter(Mode.Line);

        /// <summary>The line tool, for lines of a kind (null: automatic).</summary>
        public void SelectLine(Core.Transit.TransitMode? kind)
        {
            LineKind = kind;
            ThroughKindChosen(); // #1414
            if (!Is(Mode.Line))
            {
                Enter(Mode.Line);
            }
        }

        public void SelectRemove() => Enter(Mode.Remove);

        public bool Is(Mode mode, string typeId = null) => CurrentMode == mode && (typeId == null || TypeId == typeId);

        public void Leave()
        {
            CurrentMode = Mode.None;
            TypeId = null;
            m_Depot = m_Near = null;
            m_Stops.Clear();
            ResetWizard();
        }

        void Enter(Mode mode)
        {
            CurrentMode = mode;
            TypeId = null;
            m_Depot = m_Near = null;
            m_Stops.Clear();
            m_ManualYaw = false;
            LastMessage = null;
            ResetWizard();
            ToolCoordinator.Activate(this);
        }

        // ------------------------------------------------------------------ input

        /// <summary>Esc (the ladder, #465) and a right click: in a line, the last stop (or the depot) goes; otherwise the tool.</summary>
        bool StepBack()
        {
            if (CurrentMode == Mode.None) return false;
            if (WizardStepBack()) return true;
            if (CurrentMode == Mode.Line && m_Stops.Count > 0) m_Stops.RemoveAt(m_Stops.Count - 1);
            else if (CurrentMode == Mode.Line && (m_Depot.HasValue || m_Near.HasValue)) m_Depot = m_Near = null;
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

            if (KeyInput.Pressed(KeyIds.Rotate, keyboard))
            {
                m_Yaw += math.radians(15f);
                m_ManualYaw = true;
            }

            if (KeyInput.Pressed(KeyIds.TransportMitigation, keyboard) && CurrentMode == Mode.Place)
            {
                // The next way of keeping an underground dig dry (issue #572).
                Mitigation = Mitigation >= Core.Underground.GroundMitigations.Last ? Core.Underground.GroundMitigation.Auto : Mitigation + 1;
            }

            int step = KeyInput.Pressed(KeyIds.StepMore, keyboard) ? 1 : KeyInput.Pressed(KeyIds.StepLess, keyboard) ? -1 : 0;
            if (step != 0)
            {
                if (CurrentMode == Mode.Line && StepStateHeadway(step, keyboard.shiftKey.isPressed)) { } // a line asked of the state: how often its trains run (#893)
                else if (StepWizardVehicles(step)) { }
                else if (CurrentMode == Mode.Line) Buses = math.clamp(Buses + step, 1, 99);
                else Levels = math.clamp(Levels + step, 1, TransportCatalog.MaxUndergroundLevels);
            }

            if (mouse.rightButton.wasPressedThisFrame) m_RightPress = mouse.position.ReadValue();
            bool rightClick = mouse.rightButton.wasReleasedThisFrame && (mouse.position.ReadValue() - m_RightPress).sqrMagnitude < 25f;
            if (rightClick)
            {
                StepBack();
                return;
            }

            World world = World.DefaultGameObjectInjectionWorld;
            if (WizardOn && KeyInput.Pressed(KeyIds.Confirm, keyboard)) ConfirmWizard();
            else if (CurrentMode == Mode.Line && KeyInput.Pressed(KeyIds.Confirm, keyboard) && m_Depot.HasValue && m_Stops.Count >= 2)
            {
                if (StateLineDrawn) OfferStateLine();   // the state's depot: asked of the state (#893), the stations kept
                else
                {
                    Send(new AddBusLineCommand(m_Depot.Value, m_Stops, Buses, kind: LineKind));
                    m_Depot = null;
                    m_Stops.Clear();
                }
            }

            KeepStateDraft();
            if (world != null && world.IsCreated)
            {
                FollowPlan(world.EntityManager);
                FollowSuggestions(world);
            }

            m_HasHover = false;
            Vector2 pointer = mouse.position.ReadValue();
            if (world == null || !world.IsCreated || ToolCoordinator.IsOverPanel(pointer) || !TryGround(pointer, out float3 ground))
            {
                return;
            }

            EntityManager em = world.EntityManager;
            m_HasHover = true;
            m_Hover = ground;
            m_Reason = null;
            bool editor = GameSession.IsScenarioEditor;
            switch (CurrentMode)
            {
                case Mode.Place:
                {
                    TransportFacilityType type = TransportCatalog.Type(TypeId);
                    if (type.Kind == TransportFacilityKind.BusStop)
                    {
                        ground = StopCursor(em, pointer, ground, out _); // the deck under the pointer, if any (#824)
                        m_Valid = TransportEditor.SnapStop(em, type, ground, out m_Hover, out m_Yaw);
                        m_Reason = m_Valid ? TransportEditor.Check(em, type, m_Hover, m_Yaw, editor) : Translations.Mark("A stop stands beside a road.");
                    }
                    else if (type.IsUndergroundStation)
                    {
                        // On the tunnel under the cursor; the box, its stair heads and price come with the check.
                        m_Reason = !editor && !TransportEditor.Unlocked(em, type) ? Translations.Mark("Not unlocked yet in this scenario.")
                            : !editor && TransportEditor.OwnerReason(TransportRules.Current.OwnerOf(type)) is string stationOwner ? stationOwner
                            : Simulation.Underground.UndergroundStationEditor.Check(em, type, ground, out m_Station);
                        m_HasStation = m_Reason == null || Simulation.Underground.UndergroundStationEditor.Snap(em, type, ground, out m_Station);
                        m_StationCents = m_Reason == null ? m_Station.BuildCents + m_Station.RelocateCents : 0;
                        if (m_Reason == null && !editor)
                        {
                            // With how its box is kept dry below the water table, as Place charges it (issue #572).
                            var box = Simulation.Underground.UndergroundStationEditor.Volumes(-1, m_Station);
                            if (box.Count > 0)
                            {
                                m_StationCents = Simulation.Underground.UndergroundMitigation.WithPremium(m_StationCents, Mitigation,
                                    m_Station.Position.x, m_Station.Position.z, box[0].Bottom);
                            }
                        }
                        if (m_HasStation)
                        {
                            m_Hover = m_Station.Position;
                            m_Yaw = m_Station.Yaw;
                        }
                    }
                    else
                    {
                        if (!m_ManualYaw)
                        {
                            m_Yaw = TransportEditor.FaceNearestGate(em, type, ground, math.max(type.Width, type.Depth) * 0.5f + TransportEditor.EntranceReach, m_Yaw);
                        }

                        m_Reason = TransportEditor.Check(em, type, ground, m_Yaw, editor, type.IsUnderground ? Levels : 0);
                    }

                    int levels = type.IsUnderground ? Levels : 0;
                    var mitigation = type.IsUnderground || type.IsUndergroundStation ? Mitigation : Core.Underground.GroundMitigation.Auto;
                    long estimate = 0;
                    m_Asks = !editor && Asks(em, type, ground, levels, mitigation, out estimate);
                    m_Wood = m_Reason != null || editor || m_Asks ? default : WoodOnClick.Of(Simulation.Zoning.WoodlandWorks.OfTransport(type, m_Hover.xz, m_Yaw)); // #1823
                    m_Reason ??= m_Wood.Locked;
                    m_Valid = m_Reason == null;
                    ShowPrice(em, type, editor);
                    if (mouse.leftButton.wasPressedThisFrame && m_Wood.Locked != null) m_Wood.Ask(this);
                    if (mouse.leftButton.wasPressedThisFrame && m_Valid)
                    {
                        if (m_Asks) OfferToTheState(type, ground, m_Yaw, levels, mitigation, estimate);
                        else Send(new PlaceTransportFacilityCommand(TypeId, ground, m_Yaw, levels, mitigation));
                    }

                    break;
                }

                case Mode.Line:
                {
                    if (ThroughPointer(em, pointer, ground, mouse.leftButton.wasPressedThisFrame)) break; // from edge to edge (#1414)
                    if (WizardPointer(em, mouse, keyboard, pointer, ground) || SuggestionPointer(em, ground, mouse.leftButton.wasPressedThisFrame)) break;
                    bool depot = !m_Depot.HasValue;
                    float3 deck = StopCursor(em, pointer, ground, out bool onDeck);
                    Entity found;
                    if (depot)
                    {
                        found = TransportEditor.FindFacility(em, ground, TransportEditor.LinePickRadius, t => t.IsDepot);
                        m_Reason = found != Entity.Null ? null : Translations.Mark("Click a depot.");
                        if (found != Entity.Null) m_Hover = em.GetComponentData<TransportFacility>(found).Position;
                    }
                    else
                    {
                        LineStopPick pick = StopUnder(em, ground, onDeck ? deck : (float3?)null);
                        found = pick.Stop;
                        m_Reason = pick.Reason;
                        if (found != Entity.Null) m_Hover = pick.At;
                    }

                    m_Valid = m_Reason == null;
                    if (m_Valid)
                    {
                        if (depot)
                        {
                            // Say before the click which kinds the depot runs, or why it cannot run this one and which can (#433).
                            TransportFacilityType depotType = TransportCatalog.Type(em.GetComponentData<TransportFacility>(found).Type.ToString());
                            m_DepotNote = DepotNote(depotType, LineKind, out string cannot);
                            if (cannot != null)
                            {
                                m_Valid = false;
                                m_Reason = cannot;
                            }
                        }

                        StateLineHover(em, found, depot, editor);   // the state's depot and stations: a line asked of it (#893)
                    }
                    else if (depot)
                    {
                        m_DepotNote = LineKind.HasValue ? DepotNote(null, LineKind, out _) : null;
                    }

                    if (mouse.leftButton.wasPressedThisFrame && m_Valid)
                    {
                        if (depot)
                        {
                            m_Depot = m_Hover;
                            m_ChosenDepotNote = m_DepotNote;
                            m_StateDepot = m_HoverStateDepot;
                        }
                        else
                        {
                            m_Stops.Add(m_Hover);
                            if (StateLineDrawn) OfferStateLine();
                        }
                    }

                    break;
                }

                case Mode.Remove:
                {
                    m_Valid = OpenSquare.Simulation.Freight.YardConversion.FindStanding(em, ground, 4f) != Entity.Null; // #1363: as the command finds it
                    if (mouse.leftButton.wasPressedThisFrame && m_Valid)
                    {
                        Send(new RemoveTransportFacilityCommand(ground));
                    }

                    break;
                }
            }
        }

        /// <summary>
        /// Whether big transport in hand (issue #887) is asked of the state's national transport programme rather
        /// than built: one the state owns, or one the city cannot pay for, while the player's office may lobby. An
        /// owner's refusal gives way to the checks of the ground alone. <paramref name="estimate"/> is its price here.
        /// </summary>
        bool Asks(EntityManager em, TransportFacilityType type, float3 ground, int levels, Core.Underground.GroundMitigation mitigation, out long estimate)
        {
            estimate = 0;
            if (!BigTransport.IsBig(type) || !StateAsks.MayAsk) return false;
            bool owned = TransportEditor.OwnerReason(TransportRules.Current.OwnerOf(type)) is string owner && m_Reason == owner;
            if (owned)
            {
                m_Reason = type.IsUndergroundStation
                    ? Simulation.Underground.UndergroundStationEditor.Check(em, type, ground, out m_Station)
                    : TransportEditor.Check(em, type, ground, m_Yaw, true, levels);
                if (type.IsUndergroundStation && m_Reason == null)
                {
                    m_HasStation = true;
                    m_StationCents = m_Station.BuildCents + m_Station.RelocateCents;
                    m_Hover = m_Station.Position;
                    m_Yaw = m_Station.Yaw;
                }
            }

            if (m_Reason != null) return false;
            estimate = type.IsUndergroundStation ? m_StationCents : TransportEditor.CostCents(em, type, ground, m_Yaw, levels, mitigation);
            Core.Economy.MunicipalBudget budget = Core.Economy.EconomySession.Current?.Budget;
            return owned || (budget != null && !budget.CanAfford(estimate));
        }

        /// <summary>
        /// The card by the cursor while placing (#463): why the spot is refused, else the price as Place charges it
        /// (an underground station with its box kept dry, a car park with its levels). Nothing to pay for big
        /// transport asked of the state, nor in the scenario editor.
        /// </summary>
        void ShowPrice(EntityManager em, TransportFacilityType type, bool editor)
        {
            var quote = new CostQuote();
            if (m_Reason != null)
            {
                quote.Refusal = Translations.T(m_Reason);
            }
            else if (!editor && !m_Asks)
            {
                quote.CostCents = type.IsUndergroundStation ? m_StationCents
                    : type.IsUnderground ? TransportEditor.CostCents(em, type, m_Hover, m_Yaw, Levels, Mitigation)   // with the premium (issue #572)
                    : TransportEditor.CostCents(type, m_Hover, 0);
                quote.CostCents += m_Wood.FeeCents;
                quote.Note = m_Wood.Note;
            }

            if (CostPreview.HasSomethingToShow(quote)) CostPreview.Show(quote, Time.frameCount);
        }

        /// <summary>The wood the next click fells (#1823).</summary>
        WoodOnClick m_Wood;

        void OfferToTheState(TransportFacilityType type, float3 at, float yaw, int levels, Core.Underground.GroundMitigation mitigation, long estimate)
        {
            string typeId = type.Id;
            StateAsks.Offer(this, Core.Politics.LobbyKind.Transport, typeId, at.xz,
                share => new LobbyForTransportCommand(typeId, at, yaw, levels, mitigation, estimate, share),
                () => this != null && CurrentMode == Mode.Place && TypeId == typeId);
            LastMessage = null;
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
                case PlaceTransportFacilityCommand place when place.Placed != Entity.Null || place.Reason != null:
                    LastMessage = (place.Reason != null ? Translations.T(place.Reason) : null) ?? (place.CostCents > 0 ? DisplayUnits.Money(place.CostCents / 100.0) : null);
                    m_Pending = null;
                    break;
                case AddBusLineCommand line when line.Line != Entity.Null || line.Reason != null:
                    // TRANSLATORS: A text in the transport tool. {0} is the number
                    LastMessage = line.Reason != null ? Translations.T(line.Reason) : Translations.T("Line {0} is open.", line.Number);
                    m_Pending = null;
                    break;
                case AddThroughLineCommand through when through.Line != Entity.Null || through.Reason != null:
                    LastMessage = through.Reason != null ? Translations.T(through.Reason) : Translations.T("Line {0} is open.", through.Number);
                    m_Pending = null;
                    break;
            }
        }

        /// <summary>
        /// Where the pointer is for a stop (issue #824): the road on a deck it
        /// points at (a bridge, a viaduct, a landmark's deck), else the ground at
        /// its true height, so the road under the cursor by height is picked.
        /// </summary>
        static float3 StopCursor(EntityManager em, Vector2 screen, float3 ground, out bool onDeck)
        {
            onDeck = false;
            Camera camera = Camera.main;
            if (camera == null) return ground;
            Ray ray = camera.ScreenPointToRay(screen);
            float3 point = ground;
            if (MapSession.HasMap) point.y = MapSession.GroundHeight(ground.x, ground.z);
            float within = math.distance((float3)ray.origin, point) + 1f;
            if (TransportEditor.DeckUnderRay(em, ray.origin, ray.direction, within, out float3 deck))
            {
                onDeck = true;
                return deck;
            }

            return point;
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

        // ------------------------------------------------------------------ preview

        void LateUpdate()
        {
            if (CurrentMode == Mode.None)
            {
                return;
            }

            m_Builder.Clear();
            int bucket = m_Valid ? 0 : 1;
            if (CurrentMode == Mode.Line)
            {
                StationPreview(bucket);
                ThroughPreview(bucket); // #1414
                float3? previous = m_Depot ?? m_Near;
                if (previous.HasValue)
                {
                    m_Builder.AddDisc(2, previous.Value, 10f, 1f);
                }

                foreach (float3 stop in m_Stops)
                {
                    if (previous.HasValue)
                    {
                        m_Builder.AddRibbon(2, previous.Value, stop, 1.2f, 1f);
                    }

                    m_Builder.AddDisc(2, stop, 4f, 1f);
                    previous = stop;
                }

                if (m_Stops.Count >= 2 && !m_Near.HasValue)
                {
                    m_Builder.AddRibbon(2, m_Stops[m_Stops.Count - 1], m_Stops[0], 0.6f, 1f);
                }

                if (m_HasHover)
                {
                    m_Builder.AddDisc(bucket, m_Hover, 5f, 1.2f);
                }

                SuggestionPreview();
                WizardPreview();
                UpdateCatchment();
                CatchmentPreview();
            }
            else if (m_HasHover && CurrentMode == Mode.Place)
            {
                TransportFacilityType type = TransportCatalog.Type(TypeId);
                if (type.IsUndergroundStation)
                {
                    // The box flat on the ground over the tunnel, and a block for each stair head.
                    if (m_HasStation)
                    {
                        m_Builder.AddBox(bucket, m_Station.Position, m_Station.Yaw, new float3(m_Station.BoxLength, 0.3f, m_Station.BoxWidth));
                        if (m_Station.Entrances != null)
                        {
                            foreach (Core.Underground.StationEntranceSpot spot in m_Station.Entrances)
                            {
                                var at = new float3(spot.X, MapSession.HasMap ? MapSession.GroundHeight(spot.X, spot.Z) : m_Hover.y, spot.Z);
                                m_Builder.AddBox(bucket, at, spot.Yaw, new float3(type.Width, 3f, type.Depth));
                            }
                        }
                    }
                    else
                    {
                        m_Builder.AddDisc(bucket, m_Hover, 6f, 1f);
                    }
                }
                else
                {
                    float height = type.Kind == TransportFacilityKind.BusStop ? 3f : type.IsUnderground ? 0.5f : 2f;
                    m_Builder.AddBox(bucket, m_Hover, m_Yaw, new float3(math.max(type.Width, 1f), height, math.max(type.Depth, 1f)));

                    // The entrance: an arrow of discs towards the road.
                    float2 forward = new float2(math.sin(m_Yaw), math.cos(m_Yaw));
                    float2 gate = m_Hover.xz + forward * (type.Depth * 0.5f + 2f);
                    m_Builder.AddDisc(2, new float3(gate.x, m_Hover.y, gate.y), 1.5f, 1f);
                }
            }
            else if (m_HasHover)
            {
                m_Builder.AddDisc(bucket, m_Hover, 6f, 1f);
            }

            m_Builder.ToMesh(m_Mesh);
            Material[] materials = { m_Ok, m_No, m_Mark, m_Reach };
            for (int i = 0; i < materials.Length; i++)
            {
                if (m_Mesh.GetSubMesh(i).indexCount > 0)
                {
                    var rp = new RenderParams(materials[i]) { shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off };
                    Graphics.RenderMesh(rp, m_Mesh, i, Matrix4x4.identity);
                }
            }
        }

        /// <summary>One line for the HUD: what to do now, what it costs, and why the cursor spot is refused.</summary>
        public string Hint()
        {
            string what;
            switch (CurrentMode)
            {
                case Mode.Place:
                {
                    TransportFacilityType type = TransportCatalog.Type(TypeId);
                    what = type.Kind == TransportFacilityKind.BusStop
                        ? Translations.T("Click beside a road to place a stop.")
                        : type.IsUndergroundStation
                            ? Translations.T("Click over a railway tunnel to dig a station round it; its entrances go by the streets on the side you point at.")
                            : Translations.T("Click to place; it faces the nearest road. R turns it.");
                    what += " " + NameUnits.Shown(type.Name);
                    if (type.IsUnderground || type.IsUndergroundStation)
                    {
                        // TRANSLATORS: A text in the transport tool. {0} is the t
                        what += " " + Translations.T("Below the water table: {0} (M changes it).", Translations.T(Core.Underground.GroundMitigations.Name(Mitigation)));
                    }

                    if (type.IsUndergroundStation && m_HasHover && m_HasStation)
                    {
                        float depth = m_Station.RailDepth;
                        // TRANSLATORS: A text in the transport tool. {0} is a length
                        what += " " + Translations.T("Rails {0} below ground.", DisplayUnits.Length(depth));
                        if (m_Reason == null)
                        {
                            // TRANSLATORS: A text in the transport tool. {0} is the count
                            what += " " + Translations.N(m_Station.Entrances.Count, "{0} entrance.", "{0} entrances.", m_Station.Entrances.Count);
                        }

                        break;
                    }

                    if (type.IsUnderground)
                    {
                        // TRANSLATORS: A text in the transport tool. {0} is the count; {1} is the levels; {2} is the spaces
                        what += " " + Translations.N(Levels, "{0} basement level, {1} spaces, {2} deep ([ and ] change it).",
                            "{0} basement levels, {1} spaces, {2} deep ([ and ] change it).", Levels, type.Spaces(Levels), DisplayUnits.Height(type.DepthBelowGround(Levels)));
                    }

                    // The price is on the card by the cursor (#463).
                    break;
                }

                case Mode.Line:
                    if (StateLineHint() is string stateLine)
                    {
                        what = stateLine;
                        break;
                    }

                    if (ThroughHint() is string through)
                    {
                        what = through;
                        break;
                    }

                    if (WizardHint() is string wizard)
                    {
                        what = wizard;
                        break;
                    }

                    what = !m_Depot.HasValue
                        ? Translations.T("Click the depot the line runs from.")
                        // TRANSLATORS: A text in the transport tool. {0} is the count
                        : Translations.N(m_Stops.Count, "Click the stops in order ({0} so far); Enter opens the line. Right click takes a stop back.",
                            "Click the stops in order ({0} so far); Enter opens the line. Right click takes a stop back.", m_Stops.Count);
                    // TRANSLATORS: A text in the transport tool. {0} is the count
                    if (!WizardOn) what += " " + Translations.N(Buses, "{0} bus ([ and ] change it).", "{0} buses ([ and ] change it).", Buses);
                    what += " " + (LineKind.HasValue ? Translations.T(Core.Transit.LineKinds.Name(LineKind.Value)) : Translations.T("Kind of line: automatic, from the depot and the track."));
                    if (LineKind.HasValue && Core.Transit.LineNeeds.Hint(LineKind.Value) is string lineNeeds) what += "\n" + lineNeeds; // issue #829
                    // TRANSLATORS: part of the line tool's instruction, when a kind of train that may leave the map is chosen and no depot is clicked yet
                    if (LineKind.HasValue && MayRunThrough) what += "\n" + Translations.T("Or click a railway end at the edge of the map, for trains that come from beyond it and go on beyond it.");
                    if (SuggestionsShown && m_Suggestions.Count > 0) what += "\n" + Translations.T("Or click a dashed line: many people commute that way and no line takes them."); // issue #716
                    string note = m_Depot.HasValue ? m_ChosenDepotNote : m_DepotNote;
                    if (!string.IsNullOrEmpty(note)) what += "\n" + note;
                    if (m_Depot.HasValue && m_CatchStops.Count > 0)
                    {
                        // TRANSLATORS: A text in the transport tool. {0} is a length; {1} is a number; {2} is a number
                        what += "\n" + Translations.T("Households within a {0} walk of these stops: {1}; not near any line yet: {2}.",
                            DisplayUnits.Length(m_CatchReach), DisplayUnits.Count(m_Catchment.Households), DisplayUnits.Count(m_Catchment.NewHouseholds)); // issue #724
                    }

                    break;
                case Mode.Remove:
                    what = Translations.T("Click a car park, depot or stop to remove it.");
                    break;
                default:
                    return null;
            }

            // The checklist before placing (issue #609); the card ticks it.
            if (CurrentMode == Mode.Place && TransportNeeds.Hint(TransportCatalog.Type(TypeId)) is string needs) what += "\n" + needs;

            // Big transport asked of the state (issue #887): how the request stands, else what a click does.
            if (CurrentMode == Mode.Place && StateAsks.HintLine(this) is string asked) what += "\n" + asked;
            else if (CurrentMode == Mode.Place && m_HasHover && m_Asks)
                what += "\n" + Translations.T("The state's national transport programme pays for this: click to draw it, then ask the state.");

            // While placing, the refusal is on the card by the cursor (#463).
            string extra = m_HasHover && !m_Valid && m_Reason != null ? (CurrentMode == Mode.Place ? null : Translations.T(m_Reason)) : LastMessage;
            return string.IsNullOrEmpty(extra) ? what : what + "\n" + extra;
        }
    }
}
