using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Draw;
using OpenSquare.Core.Keys;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Underground;
using OpenSquare.Core.Utilities;
using OpenSquare.Presentation.Rendering;
using OpenSquare.Presentation.Tools;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Underground;
using OpenSquare.Simulation.Utilities;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;

namespace OpenSquare.Presentation.Utilities
{
    /// <summary>
    /// Drawing the utilities: power lines, water mains, sewers and storm drains
    /// (click to click, chaining from the last end), facilities (click to
    /// place, R to turn), cables, mains, sewers and drains under roads (click
    /// or drag along roads), and removal.
    /// Shows the matching overlay while it is on. Every change goes through a
    /// command; the preview uses the same snapping and checks as the build.
    ///
    /// Keys: 9 power line, 0 water main (after the road and terrain tools' 1 to 8), Esc or right click to stop.
    /// </summary>
    public sealed partial class UtilityTool : MonoBehaviour
    {
        public enum Mode
        {
            None,
            Line,
            Facility,
            RoadModule,
            Remove,
            Gallery,
            /// <summary>Drawing a solar plant's site corner by corner (issue #42).</summary>
            SolarSite,
        }

        public Mode CurrentMode { get; private set; }

        /// <summary>Line or facility type id for <see cref="Mode.Line"/> and <see cref="Mode.Facility"/>.</summary>
        public string TypeId { get; private set; }

        public UtilityKind ModuleKind { get; private set; }
        public ushort ModuleRating { get; private set; }

        /// <summary>What the last command said, for the hint.</summary>
        public string LastMessage { get; private set; }

        bool m_HasStart;
        float3 m_Start;
        bool m_HasHover;
        float3 m_Hover;
        bool m_Valid;
        string m_Reason;
        float m_Yaw;
        Entity m_LastModuleSegment;

        /// <summary>Dragging a rectangle (Ctrl) to lay the utility along every street inside it (issue #739), and where the drag began.</summary>
        bool m_Filling;
        float3 m_FillFrom;
        Vector2 m_RightPress;
        ISimCommand m_Pending;
        long m_GalleryCost;

        /// <summary>What removing the facility under the cursor costs to buy its project concession back first (M13 wave 2), cents.</summary>
        long m_RemoveBuyOut;

        /// <summary>Whether the line's end under the cursor (and its start) joins something there, and whether it stands on a street (#877).</summary>
        bool m_EndJoins, m_EndOnStreet, m_StartJoins;

        // The drawing aids (#598): the piece drawn last, which Shift and Alt measure from, and this frame's aim;
        // a sewer's or storm drain's fall and flow (#413).
        float3 m_PrevDir;
        bool m_HasPrevDir;
        Aim m_Aim;
        GravityFall m_Fall;
        bool m_HasFall;

        /// <summary>Solar plant site: the corners drawn so far, and a point in the plant being redrawn (null for a new one).</summary>
        readonly System.Collections.Generic.List<float3> m_Corners = new System.Collections.Generic.List<float3>();
        float2? m_RedrawAt;

        Mesh m_Mesh;
        readonly UtilityMeshBuilder m_Builder = new UtilityMeshBuilder(Buckets);
        const int Buckets = 4, GreyBucket = 3;
        Material m_Ok, m_No, m_Snap, m_Grey;

        public bool IsActive => CurrentMode != Mode.None;

        void Awake()
        {
            m_Mesh = new Mesh { name = "Utility tool preview" };
            m_Mesh.MarkDynamic();
            m_Ok = ViewColours.Unlit(ViewTone.Valid);
            m_No = ViewColours.Unlit(ViewTone.Invalid);
            m_Snap = ViewColours.Unlit(ViewTone.Mark);
            m_Grey = ViewColours.Unlit(ViewTone.Neutral);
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

        /// <summary>
        /// The state's lines and substations (issue #249) are asked of the
        /// state when the player's office may build the national grid
        /// (<c>state.grid</c>, god mode); otherwise they are refused as not the municipality's.
        /// </summary>
        static bool AsState => Core.Politics.GovernanceSession.LocalMay(Core.Politics.Permissions.StateGrid);

        /// <summary>
        /// As <see cref="AsState"/> for a facility: an exchange or headend of
        /// the state's telecom backbone is asked of the state by whoever holds
        /// <c>state.telecom</c> (the telecoms minister, issue #1413).
        /// </summary>
        static bool AsStateFor(FacilityType type) =>
            type != null && type.Layer == UtilityLayer.TelecomBackbone
                ? Core.Politics.GovernanceSession.LocalMay(Core.Politics.Permissions.StateTelecom)
                : AsState;

        // ------------------------------------------------------------------ a private telecom company's own network (issue #1412)

        /// <summary>The telecom operator the local player's company builds masts and fibre for, or null: then the town (or the state) builds them.</summary>
        static string TelecomOperator => TelecomCompanies.OperatorPlayedBy(Core.Politics.GovernanceSession.LocalPlayer, Core.Politics.Permissions.UtilitiesBuild);

        /// <summary>The company of the local player that builds direct-current links (issue #1756), or null.</summary>
        static string PowerLinkOperator => PowerLinkCompanies.OperatorPlayedBy(Core.Politics.GovernanceSession.LocalPlayer, Core.Politics.Permissions.UtilitiesBuild);

        /// <summary>The company a line in hand is laid for, or null.</summary>
        public static string CompanyFor(LineType type) =>
            TelecomCompanies.Builds(type) ? TelecomOperator : PowerLinkCompanies.Builds(type) ? PowerLinkOperator : null;

        /// <inheritdoc cref="CompanyFor(LineType)"/>
        public static string CompanyFor(FacilityType type) =>
            TelecomCompanies.Builds(type) ? TelecomOperator : PowerLinkCompanies.Builds(type) ? PowerLinkOperator : null;

        // ------------------------------------------------------------------ asking the state (issue #608)

        /// <summary>
        /// Whether a type in hand is asked of the state rather than built: a line of the grid the ruleset gives the
        /// state, which the player's office may not build but whose office lobbies the state.
        /// </summary>
        public static bool Asks(LineType type) => !AsState && StateAsks.MayAsk && Transmission.StateBuilds(UtilityRules.Current, type) && CompanyFor(type) == null;

        /// <inheritdoc cref="Asks(LineType)"/>
        public static bool Asks(FacilityType type) =>
            type != null && !type.SolarSite && !AsState && StateAsks.MayAsk && Transmission.StateBuilds(UtilityRules.Current, type) && CompanyFor(type) == null;

        void OfferLine(string id, float3 from, float3 to) =>
            StateAsks.Offer(this, Core.Politics.LobbyKind.Grid, id, (from.xz + to.xz) * 0.5f,
                share => new LobbyForGridCommand(id, from, to, share), () => this != null && Is(Mode.Line, id));

        void OfferFacility(string id, float3 at, float yaw) =>
            StateAsks.Offer(this, Core.Politics.LobbyKind.Grid, id, at.xz,
                share => new LobbyForGridFacilityCommand(id, at, yaw, share), () => this != null && Is(Mode.Facility, id));

        // ------------------------------------------------------------------ families ([ and ] pick within one)

        // The families are the catalogue's (UtilityFamilies, issue #604); the utility galleries, a catalogue of their own, are one more.

        /// <summary>The family of the utility galleries (<see cref="UtilityGalleries"/>).</summary>
        public const string GalleryFamily = "gallery";


        /// <summary>The type ids of a family, its variants in order.</summary>
        public static System.Collections.Generic.IReadOnlyList<string> VariantsOf(string family) =>
            family == GalleryFamily ? (System.Collections.Generic.IReadOnlyList<string>)UtilityGalleries.MenuOrder() : UtilityFamilies.Members(family);

        /// <summary>The family listing a type id, or null when no menu offers it.</summary>
        public static string FamilyOf(string typeId) =>
            UtilityGalleries.Type(typeId) != null ? GalleryFamily : UtilityFamilies.FamilyOfType(typeId);

        /// <summary>The key of the family of sizes a utility is laid under roads in (<see cref="ModuleSizes"/>).</summary>
        public static string ModuleFamily(UtilityKind kind) => "module." + kind.ToString().ToLowerInvariant();

        /// <summary>The sizes a utility can be laid under roads in, first the usual one (package data, <see cref="UtilityCatalog.ModuleSizes"/>).</summary>
        public static ushort[] ModuleSizes(UtilityKind kind) => UtilityCatalog.ModuleSizes(kind);

        /// <summary>The map mode that goes with a utility.</summary>
        public static UtilityOverlay OverlayOf(UtilityKind kind) => kind switch
        {
            UtilityKind.Water => UtilityOverlay.Water,
            UtilityKind.Sewage => UtilityOverlay.Sewage,
            UtilityKind.Storm => UtilityOverlay.Storm,
            UtilityKind.Gas => UtilityOverlay.Gas,
            UtilityKind.Fibre => UtilityOverlay.Fibre,
            UtilityKind.Copper or UtilityKind.Coax or UtilityKind.Radio => UtilityOverlay.Telecom,
            UtilityKind.Heating => UtilityOverlay.Heating,
            _ => UtilityOverlay.Power,
        };

        readonly System.Collections.Generic.Dictionary<string, string> m_Picked = new System.Collections.Generic.Dictionary<string, string>();
        readonly System.Collections.Generic.Dictionary<UtilityKind, ushort> m_PickedSize = new System.Collections.Generic.Dictionary<UtilityKind, ushort>();
        string m_Family;

        /// <summary>The variant a family opens at: the last one used in it, else its first; null for an empty family.</summary>
        public string PickedIn(string family)
        {
            System.Collections.Generic.IReadOnlyList<string> ids = VariantsOf(family);
            if (ids.Count == 0) return null;
            return m_Picked.TryGetValue(family, out string last) && IndexOf(ids, last) >= 0 ? last : ids[0];
        }

        static int IndexOf(System.Collections.Generic.IReadOnlyList<string> ids, string id)
        {
            for (int i = 0; i < ids.Count; i++)
            {
                if (ids[i] == id) return i;
            }

            return -1;
        }

        /// <summary>Turns on a family of lines or facilities at the variant last used in it.</summary>
        public void SelectFamily(string family)
        {
            string id = PickedIn(family);
            if (id == null) return;
            if (UtilityCatalog.Line(id) != null) SelectLine(id);
            else if (UtilityGalleries.Type(id) != null) SelectGallery(id);
            else SelectFacility(id);
            m_Family = family;
        }

        /// <summary>Turns on one named variant, in its family (the variant row, issue #601), so [ and ] go on from it.</summary>
        public void SelectVariant(string id)
        {
            string family = FamilyOf(id);
            if (family == null) return;
            m_Picked[family] = id;
            SelectFamily(family);
        }

        /// <summary>The size the road tool of a utility opens at: the last one used, else the usual one.</summary>
        public ushort PickedModuleSize(UtilityKind kind) => m_PickedSize.TryGetValue(kind, out ushort size) ? size : ModuleSizes(kind)[0];

        public void SelectModuleFamily(UtilityKind kind)
        {
            SelectModule(kind, PickedModuleSize(kind));
            m_Family = ModuleFamily(kind);
        }

        /// <summary>Turns on laying one size under roads (the variant row).</summary>
        public void SelectModuleSize(UtilityKind kind, ushort size)
        {
            m_PickedSize[kind] = size;
            SelectModuleFamily(kind);
        }

        /// <summary>Whether the tool is on, in this family.</summary>
        public bool InFamily(string family) => CurrentMode != Mode.None && m_Family == family;

        /// <summary>
        /// Picks the line or facility type of something standing in the city
        /// (the pick key, issue #694): its family at that variant, so [ and ]
        /// go on from it, and a facility's heading (radians).
        /// </summary>
        public void PickType(string id, float yaw = 0f)
        {
            if (FamilyOf(id) != null) SelectVariant(id);
            else if (UtilityCatalog.Line(id) != null) SelectLine(id);   // a retired type: no menu offers it, one standing may be copied
            else SelectFacility(id);
            m_Yaw = yaw;
        }

        void Cycle(int direction)
        {
            if (m_Family == null)
            {
                return;
            }

            if (CurrentMode == Mode.RoadModule)
            {
                ushort[] sizes = ModuleSizes(ModuleKind);
                int at = System.Array.IndexOf(sizes, ModuleRating);
                SelectModuleSize(ModuleKind, sizes[(at + direction + sizes.Length) % sizes.Length]);
                return;
            }

            System.Collections.Generic.IReadOnlyList<string> ids = VariantsOf(m_Family);
            if (ids.Count == 0) return;
            int i = IndexOf(ids, TypeId);
            SelectVariant(ids[(i + direction + ids.Count) % ids.Count]);
        }

        // ------------------------------------------------------------------ selection (HUD and keys)

        public void SelectLine(string id)
        {
            LineType type = UtilityCatalog.Line(id);
            if (type == null)
            {
                return;
            }

            Enter(Mode.Line, id, type.Kind);
        }

        public void SelectFacility(string id)
        {
            FacilityType type = UtilityCatalog.Facility(id);
            if (type != null && type.SolarSite)
            {
                Enter(Mode.SolarSite, id, UtilityKind.Power);   // drawn, not placed (issue #42)
            }
            else if (type != null)
            {
                Enter(Mode.Facility, id, type.Kind == UtilityKind.None ? UtilityKind.Power : type.Kind);
            }
        }

        /// <summary>Building utility galleries (walk-through tunnels for pipes and cables), click to click.</summary>
        public void SelectGallery(string id)
        {
            if (UtilityGalleries.Type(id) != null)
            {
                Enter(Mode.Gallery, id, UtilityKind.Power);
            }
        }

        public void SelectModule(UtilityKind kind, ushort rating)
        {
            ModuleKind = kind;
            ModuleRating = rating;
            Enter(Mode.RoadModule, null, kind);
        }

        public void SelectRemove() => Enter(Mode.Remove, null, UtilityView.Overlay switch
        {
            UtilityOverlay.Water => UtilityKind.Water,
            UtilityOverlay.Sewage => UtilityKind.Sewage,
            UtilityOverlay.Storm => UtilityKind.Storm,
            UtilityOverlay.Gas => UtilityKind.Gas,
            UtilityOverlay.Fibre => UtilityKind.Fibre,
            UtilityOverlay.Telecom => UtilityKind.Copper,
            UtilityOverlay.Heating => UtilityKind.Heating,
            _ => UtilityKind.Power,
        });

        public void Leave()
        {
            if (CurrentMode != Mode.None)
            {
                UtilityView.Overlay = UtilityOverlay.Off;
            }

            CurrentMode = Mode.None;
            TypeId = null;
            m_HasStart = false;
            StopFollowing();
            m_Filling = false;
            m_Corners.Clear();
            m_RedrawAt = null;
        }

        /// <summary>Is this exact tool on? For the HUD's button states.</summary>
        public bool Is(Mode mode, string id = null) => CurrentMode == mode && (id == null || TypeId == id);

        public bool IsModule(UtilityKind kind, ushort rating) => CurrentMode == Mode.RoadModule && ModuleKind == kind && ModuleRating == rating;

        void Enter(Mode mode, string id, UtilityKind kind)
        {
            CurrentMode = mode;
            TypeId = id;
            m_Family = null;
            m_HasStart = false;
            StopFollowing();
            m_Corners.Clear();
            m_RedrawAt = null;
            LastMessage = null;
            UtilityView.Overlay = OverlayOf(kind);
            ToolCoordinator.Activate(this);
        }

        // ------------------------------------------------------------------ input

        /// <summary>Esc (the ladder, #465) and a right click: the line started goes, then the site's corners, then the tool.</summary>
        bool StepBack()
        {
            if (CurrentMode == Mode.None) return false;
            if (m_HasStart)
            {
                m_HasStart = false;
                StopFollowing();
            }
            else if (m_Corners.Count > 0)
            {
                m_Corners.Clear();   // start the site again
                m_RedrawAt = null;
            }
            else Leave();
            return true;
        }

        void Update()
        {
            CollectResult();
            Keyboard keyboard = ToolCoordinator.TextInputActive ? null : Keyboard.current;
            Mouse mouse = Mouse.current;
            if (keyboard == null || mouse == null)
            {
                return;
            }

            if (KeyInput.Pressed(KeyIds.UtilityOverhead, keyboard)) SelectFamily(UtilityFamilies.OverheadLines);
            if (KeyInput.Pressed(KeyIds.UtilityMains, keyboard)) SelectFamily(UtilityFamilies.Mains);
            if (CurrentMode == Mode.None)
            {
                m_HasHover = false;
                return;
            }

            if (KeyInput.Pressed(KeyIds.Rotate, keyboard)) m_Yaw += math.radians(15f);
            if (KeyInput.Pressed(KeyIds.StepLess, keyboard)) Cycle(-1);
            if (KeyInput.Pressed(KeyIds.StepMore, keyboard)) Cycle(1);

            if (mouse.rightButton.wasPressedThisFrame) m_RightPress = mouse.position.ReadValue();
            bool rightClick = mouse.rightButton.wasReleasedThisFrame && (mouse.position.ReadValue() - m_RightPress).sqrMagnitude < 25f;
            if (rightClick)
            {
                StepBack();
                return;
            }

            World world = World.DefaultGameObjectInjectionWorld;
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
                case Mode.Line:
                {
                    LineType type = UtilityCatalog.Line(TypeId);
                    m_Hover = UtilityEditor.SnapLineEnd(em, ground, type.Kind, type.Rating, out _);
                    bool asks = Asks(type);
                    UpdateFollow(em, type, ground, editor, asks);   // along a road (#696)
                    if (Following)
                    {
                        m_Aim = default;
                        m_HasFall = false;
                    }
                    else AimFromStart(ground, keyboard);

                    if (m_HasStart && !Following && UtilityCatalog.IsGravity(type.Kind) && !type.RisingMain && !type.Overhead)
                    {
                        m_Fall = LineAids.ShowFall(m_Start, m_Hover, type.Rating);
                        m_HasFall = true;
                    }

                    m_EndJoins = UtilityEditor.LineEndJoins(em, type, Following ? m_Joints[m_Joints.Count - 1] : m_Hover, out m_EndOnStreet);
                    string company = CompanyFor(type);
                    // Asked of the state, it is checked as the state will build it (issue #608).
                    m_Reason = Following ? m_FollowReason
                        : !m_HasStart ? null
                        : company != null ? CompanyUtilities.CheckLine(em, type, m_Start, m_Hover)
                        : UtilityEditor.PreviewLine(em, type, m_Start, m_Hover, editor, AsState || asks);
                    m_Valid = m_Reason == null;
                    bool dragged = DragReleased(mouse);
                    if (Following && (mouse.leftButton.wasPressedThisFrame || dragged))
                    {
                        if (m_Valid) BuildFollowed(em, ground);
                    }
                    else if (mouse.leftButton.wasPressedThisFrame)
                    {
                        if (!m_HasStart)
                        {
                            m_Start = m_Hover;
                            m_StartJoins = m_EndJoins;
                            m_HasStart = true;
                            m_HasPrevDir = false;
                            if (MayFollow(type, editor, asks) && RoadFollow.Start(m_Chain, em, ground.xz))
                            {
                                m_Dragging = true;
                                m_DragFrom = mouse.position.ReadValue();
                            }
                        }
                        else if (m_Valid)
                        {
                            if (company != null && type.DirectCurrent) Send(new BuildPowerLinkCableCommand(company, TypeId, m_Start, m_Hover));
                            else if (company != null) Send(new BuildTelecomLineCommand(company, TypeId, m_Start, m_Hover));
                            else if (asks) OfferLine(TypeId, m_Start, m_Hover);
                            else Send(new BuildUtilityLineCommand(TypeId, m_Start, m_Hover) { AsState = AsState });
                            ChainFrom(m_Hover);
                            m_Start = m_Hover;   // keep drawing from here
                            m_StartJoins = true;   // the next piece joins this one
                            if (MayFollow(type, editor, asks)) RoadFollow.Start(m_Chain, em, ground.xz);
                        }
                    }

                    break;
                }

                case Mode.Facility:
                {
                    FacilityType type = UtilityCatalog.Facility(TypeId);
                    bool asks = Asks(type);
                    string company = CompanyFor(type);
                    m_Reason = company != null ? CompanyUtilities.CheckFacility(em, type, ground) : UtilityEditor.PreviewFacility(em, type, ground, editor, AsStateFor(type) || asks);
                    m_Wood = m_Reason != null || editor || company != null || asks || Transmission.IsStateWork(UtilityRules.Current, AsStateFor(type), editor, type) ? default
                        : WoodOnClick.Of(Simulation.Zoning.WoodlandWorks.OfUtility(type, ground.xz, m_Yaw), em, type); // #1823
                    m_Reason ??= m_Wood.Locked;
                    m_Valid = m_Reason == null;
                    if (mouse.leftButton.wasPressedThisFrame && m_Wood.Locked != null) m_Wood.Ask(this);
                    if (mouse.leftButton.wasPressedThisFrame && m_Valid)
                    {
                        if (company != null && PowerLinkCompanies.Builds(type)) Send(new PlacePowerLinkStationCommand(company, TypeId, ground, m_Yaw));
                        else if (company != null) Send(new PlaceTelecomFacilityCommand(company, TypeId, ground, m_Yaw));
                        else if (asks) OfferFacility(TypeId, ground, m_Yaw);
                        else Send(new PlaceUtilityFacilityCommand(TypeId, ground, m_Yaw) { AsState = AsStateFor(type) });
                    }

                    break;
                }

                case Mode.RoadModule:
                {
                    // Ctrl and drag a rectangle: the cable or main (and the other of power and water) along every street inside it (#739).
                    if (keyboard.ctrlKey.isPressed || m_Filling)
                    {
                        m_Valid = true;
                        if (mouse.leftButton.wasPressedThisFrame && !m_Filling)
                        {
                            m_Filling = true;
                            m_FillFrom = ground;
                        }
                        else if (m_Filling && mouse.leftButton.wasReleasedThisFrame)
                        {
                            m_Filling = false;
                            FillKinds(out UtilityKind[] kinds, out ushort[] ratings);
                            Send(new FillAreaMainsCommand(m_FillFrom.x, m_FillFrom.z, ground.x, ground.z, 0f, kinds, ratings, !keyboard.shiftKey.isPressed) { AsState = AsState });
                        }
                        else if (m_Filling && !mouse.leftButton.isPressed)
                        {
                            m_Filling = false;   // let go over a panel: no rectangle
                        }

                        break;
                    }

                    Entity segment = RoadNetworkEditor.FindSegment(em, ground, RoadSpec.HalfWidth + 4f, out _);
                    m_Reason = segment == Entity.Null ? Translations.Mark("No road here.")
                        : UtilityEditor.CheckRoadModule(em, ground, ModuleKind, ModuleRating, !keyboard.shiftKey.isPressed, editor, AsState);
                    m_Valid = m_Reason == null;
                    if (!mouse.leftButton.isPressed)
                    {
                        m_LastModuleSegment = Entity.Null;
                    }
                    else if (m_Valid && segment != m_LastModuleSegment)
                    {
                        // Dragging lays the cable or main along every road the cursor passes over.
                        Send(new LayRoadUtilityCommand(ground, ModuleKind, ModuleRating, !keyboard.shiftKey.isPressed) { AsState = AsState });
                        m_LastModuleSegment = segment;
                    }
                    else if (!m_Valid && segment != Entity.Null && mouse.leftButton.wasPressedThisFrame)
                    {
                        // The state's cable or main: asked of the state for this road (issue #829, UtilityTool.StateAsks.cs).
                        OfferRoadLine(em, ground, segment, !keyboard.shiftKey.isPressed);
                    }

                    break;
                }

                case Mode.Remove:
                {
                    bool utility = UtilityEditor.FindFacility(em, ground, 4f) != Entity.Null || UtilityEditor.FindLine(em, ground, 8f) != Entity.Null;
                    bool gallery = !utility && UtilityGalleryEditor.Find(em, ground, 6f) != Entity.Null;
                    // The state's lines and facilities are not the town's to take out (issue #818): said before the click.
                    m_Reason = utility ? UtilityEditor.CheckRemove(em, ground, 8f, editor, AsState) : null;
                    // A facility under a project concession is bought back first (M13 wave 2): its price on the card before the click.
                    m_RemoveBuyOut = 0;
                    if (utility && m_Reason == null) ProjectRemoval.Refusal(em, ground, 8f, editor, out m_RemoveBuyOut);
                    m_Valid = (utility || gallery) && m_Reason == null;
                    if (mouse.leftButton.wasPressedThisFrame && m_Valid)
                    {
                        Send(utility ? new RemoveUtilityCommand(ground) { AsState = AsState } : (ISimCommand)new RemoveUtilityGalleryCommand(ground));
                    }

                    break;
                }

                case Mode.Gallery:
                {
                    GalleryType type = UtilityGalleries.Type(TypeId);
                    m_Hover = UtilityGalleryEditor.SnapEnd(em, ground);
                    AimFromStart(ground, keyboard);
                    m_GalleryCost = 0;
                    m_Reason = m_HasStart ? UtilityGalleryEditor.Check(em, type, m_Start, m_Hover, editor, out m_GalleryCost) : null;
                    m_Valid = m_Reason == null;
                    if (mouse.leftButton.wasPressedThisFrame)
                    {
                        if (!m_HasStart)
                        {
                            m_Start = m_Hover;
                            m_HasStart = true;
                            m_HasPrevDir = false;
                        }
                        else if (m_Valid)
                        {
                            Send(new BuildUtilityGalleryCommand(TypeId, m_Start, m_Hover));
                            ChainFrom(m_Hover);
                            m_Start = m_Hover;   // keep going from here
                        }
                    }

                    break;
                }

                case Mode.SolarSite:
                {
                    // Click the corners; the first corner again (or Enter) closes the site. A first click
                    // inside a standing plant redraws that plant's site and lays its panels out again.
                    bool closes = m_Corners.Count >= 3 && math.distance(ground.xz, m_Corners[0].xz) < 10f;
                    m_Reason = m_Corners.Count >= 2 ? SiteOutlineReason(closes ? null : (float3?)ground) : null;
                    if (m_Corners.Count < 2 || editor || m_Reason != null) m_Wood = default;
                    else if (Time.unscaledTime - m_SiteWoodAt > SiteWoodEvery || Time.unscaledTime < m_SiteWoodAt)
                    {
                        m_SiteWoodAt = Time.unscaledTime;
                        m_Wood = WoodOnClick.Of(Simulation.Zoning.WoodlandWorks.OfSolar(SiteOutline(closes ? null : (float3?)ground)), em, SolarPlants.Type); // #1823
                    }

                    m_Valid = m_Reason == null;
                    if (m_Corners.Count >= 3 && ((closes && mouse.leftButton.wasPressedThisFrame) || KeyInput.Pressed(KeyIds.Confirm, keyboard)))
                    {
                        WoodOnClick site = editor ? default : WoodOnClick.Of(Simulation.Zoning.WoodlandWorks.OfSolar(SiteOutline(null)), em, SolarPlants.Type);
                        if (SiteOutlineReason(null) is string why)
                        {
                            LastMessage = Translations.T(why);
                        }
                        else if (site.Locked != null)
                        {
                            LastMessage = Translations.T(site.Locked);
                            site.Ask(this); // the corners stay: it can be built once the state permits it
                        }
                        else
                        {
                            Send(new BuildSolarPlantCommand(SiteOutline(null), m_RedrawAt));
                            m_Corners.Clear();
                            m_RedrawAt = null;
                        }
                    }
                    else if (mouse.leftButton.wasPressedThisFrame)
                    {
                        if (m_Corners.Count == 0)
                        {
                            m_RedrawAt = SolarPlants.FindAt(em, ground.xz) != Entity.Null ? ground.xz : (float2?)null;
                        }

                        m_Corners.Add(ground);
                    }

                    break;
                }
            }

            ShowPrice(em, editor);
        }

        /// <summary>The wood the next click fells (#1823); a solar site's is worked out again at most this often while it is drawn, seconds.</summary>
        WoodOnClick m_Wood;
        const float SiteWoodEvery = 0.2f;
        float m_SiteWoodAt;

        /// <summary>
        /// The drawing aids from the start of the piece being drawn (#598): Shift and Alt move the end the cursor
        /// gives, unless it joins something already built there, and the length, angle and slope go to the card
        /// by the cursor. Called after the end is snapped, before it is checked, so what is shown is what is built.
        /// </summary>
        void AimFromStart(float3 ground, Keyboard keyboard)
        {
            m_Aim = default;
            m_HasFall = false;
            if (!m_HasStart) return;
            bool pinned = math.distancesq(m_Hover.xz, ground.xz) > 0.01f;
            m_Aim = LineAids.Apply(m_Start, ref m_Hover, m_HasPrevDir, m_PrevDir, keyboard, pinned);
            LineAids.Show(m_Aim, m_Start, m_Hover);
        }

        /// <summary>The piece just drawn is the line before the next one.</summary>
        void ChainFrom(float3 end)
        {
            m_PrevDir = end - m_Start;
            m_HasPrevDir = math.lengthsq(m_PrevDir.xz) > 1e-4f;
        }

        /// <summary>
        /// The card by the cursor (#463): why the spot is refused, else what a click costs and, for a facility, its
        /// upkeep. Nothing for the scenario editor or the state's own work, which the city does not pay for.
        /// </summary>
        void ShowPrice(EntityManager em, bool editor)
        {
            var quote = new CostQuote();
            if (!m_Valid && !string.IsNullOrEmpty(m_Reason))
            {
                // Laying under roads says "no road here" wherever the cursor is off one: that stays in the hint.
                if (CurrentMode != Mode.RoadModule) quote.Refusal = Translations.T(m_Reason);
            }
            else if (CurrentMode == Mode.Line && Following)
            {
                if (!editor) quote.CostCents = m_FollowCost;
            }
            else if (CurrentMode == Mode.Line && m_HasStart && UtilityCatalog.Line(TypeId) is LineType line &&
                     (CompanyFor(line) != null || !Transmission.IsStateWork(UtilityRules.Current, AsState, editor, line)) && !Asks(line))
            {
                long cents = UtilityEditor.LineCostCents(line, m_Start, m_Hover);
                // Laid in a utility gallery along its route: no trench of its own, so cheaper (as the build charges it).
                if (UtilityGalleryEditor.Host(em, line, m_Start, m_Hover, out _) != Entity.Null) cents = UtilityGalleries.LineCostCents(cents);
                quote.CostCents = cents;
            }
            else if (CurrentMode == Mode.Gallery && m_HasStart && !editor)
            {
                quote.CostCents = m_GalleryCost;
            }
            else if (CurrentMode == Mode.Facility && UtilityCatalog.Facility(TypeId) is FacilityType facility &&
                     (CompanyFor(facility) != null || !Transmission.IsStateWork(UtilityRules.Current, AsStateFor(facility), editor, facility)) && !Asks(facility))
            {
                quote.CostCents = facility.CostCents + m_Wood.FeeCents;
                quote.Note = m_Wood.Note;
                quote.UpkeepPerYearCents = facility.CostCents * UtilityCosts.UpkeepBp(facility) / 10_000;
            }
            else if (CurrentMode == Mode.SolarSite && m_Corners.Count >= 2)
            {
                // The panels are priced once the site is laid out; the wood it fells is known before.
                if (m_Wood.Locked != null) quote.Refusal = Translations.T(m_Wood.Locked);
                else quote.Note = m_Wood.Note;
            }
            else if (CurrentMode == Mode.Remove && m_RemoveBuyOut > 0)
            {
                // The concession's buy-back, paid before it comes down: "Can't afford it" and the ways out when the city cannot.
                quote.Note = Translations.T("Buys the concession back first");
                quote.CostCents = m_RemoveBuyOut;
            }

            if (CostPreview.HasSomethingToShow(quote)) CostPreview.Show(quote, Time.frameCount);
        }

        /// <summary>The site drawn so far, with the cursor as its next corner when given.</summary>
        float2[] SiteOutline(float3? next)
        {
            var outline = new float2[m_Corners.Count + (next.HasValue ? 1 : 0)];
            for (int i = 0; i < m_Corners.Count; i++)
            {
                outline[i] = m_Corners[i].xz;
            }

            if (next.HasValue)
            {
                outline[outline.Length - 1] = next.Value.xz;
            }

            return outline;
        }

        /// <summary>Why the site drawn so far (and the cursor) cannot close, from its outline alone; null when it can.</summary>
        string SiteOutlineReason(float3? next)
        {
            float2[] outline = SiteOutline(next);
            if (outline.Length < 3)
            {
                return null;
            }

            SiteArrays(outline, out double[] xs, out double[] zs);
            return SolarFarm.CheckOutline(xs, zs);
        }

        static void SiteArrays(float2[] outline, out double[] xs, out double[] zs)
        {
            xs = new double[outline.Length];
            zs = new double[outline.Length];
            for (int i = 0; i < outline.Length; i++)
            {
                xs[i] = outline[i].x;
                zs[i] = outline[i].y;
            }
        }

        /// <summary>What a drag over an area lays (issue #739): the chosen cable or main, with the other of power and water at the size last picked for it.</summary>
        void FillKinds(out UtilityKind[] kinds, out ushort[] ratings)
        {
            var k = new System.Collections.Generic.List<UtilityKind> { ModuleKind };
            var r = new System.Collections.Generic.List<ushort> { ModuleRating };
            if (ModuleKind == UtilityKind.Power || ModuleKind == UtilityKind.Water)
            {
                UtilityKind other = ModuleKind == UtilityKind.Power ? UtilityKind.Water : UtilityKind.Power;
                if (ModuleSizes(other).Length > 0)
                {
                    k.Add(other);
                    r.Add(PickedModuleSize(other));
                }
            }

            kinds = k.ToArray();
            ratings = r.ToArray();
        }

        void Send(ISimCommand command)
        {
            SentCommands.Send(command); // in a session the copy that applies carries the result (issue #544)
            m_Pending = command;
        }

        /// <summary>Picks up what the last command said once the simulation applied it.</summary>
        void CollectResult()
        {
            switch (SentCommands.Result(m_Pending))
            {
                case BuildUtilityLineCommand line when line.Built != Entity.Null || line.Reason != null:
                    LastMessage = (line.Reason != null ? Translations.T(line.Reason) : null) ?? (line.CostCents > 0 ? DisplayUnits.Money(line.CostCents / 100.0) : null);
                    m_Pending = null;
                    break;
                case BuildUtilityGalleryCommand gallery when gallery.Built != Entity.Null || gallery.Reason != null:
                    LastMessage = (gallery.Reason != null ? Translations.T(gallery.Reason) : null) ?? (gallery.CostCents > 0 ? DisplayUnits.Money(gallery.CostCents / 100.0) : null);
                    m_Pending = null;
                    break;
                case RemoveUtilityGalleryCommand removeGallery when removeGallery.Removed || removeGallery.Reason != null:
                    LastMessage = removeGallery.Reason != null ? Translations.T(removeGallery.Reason) : null;
                    m_Pending = null;
                    break;
                case PlaceUtilityFacilityCommand place when place.Placed != Entity.Null || place.Reason != null:
                    LastMessage = (place.Reason != null ? Translations.T(place.Reason) : null) ?? (place.CostCents > 0 ? DisplayUnits.Money(place.CostCents / 100.0) : null);
                    m_Pending = null;
                    break;
                case BuildTelecomLineCommand cable when cable.Built != Entity.Null || cable.Reason != null:
                    LastMessage = cable.Reason != null ? Translations.T(cable.Reason) : DisplayUnits.Money(cable.CostCents / 100.0);
                    m_Pending = null;
                    break;
                case PlaceTelecomFacilityCommand mast when mast.Placed != Entity.Null || mast.Reason != null:
                    LastMessage = mast.Reason != null ? Translations.T(mast.Reason) : DisplayUnits.Money(mast.CostCents / 100.0);
                    m_Pending = null;
                    break;
                case BuildPowerLinkCableCommand link when link.Built != Entity.Null || link.Reason != null:
                    LastMessage = link.Reason != null ? Translations.T(link.Reason) : DisplayUnits.Money(link.CostCents / 100.0);
                    m_Pending = null;
                    break;
                case PlacePowerLinkStationCommand station when station.Placed != Entity.Null || station.Reason != null:
                    LastMessage = station.Reason != null ? Translations.T(station.Reason) : DisplayUnits.Money(station.CostCents / 100.0);
                    m_Pending = null;
                    break;
                case BuildParallelCommand followed when followed.LineSpans > 0 || followed.Reason != null:
                    LastMessage = followed.Reason   // translated already
                        ?? (followed.LinesPaidCents > 0 ? DisplayUnits.Money(followed.LinesPaidCents / 100.0) : null);
                    m_Pending = null;
                    break;
                case FillAreaMainsCommand fill when fill.Laid > 0 || fill.Reason != null:
                    LastMessage = fill.Reason != null ? Translations.T(fill.Reason)
                        // TRANSLATORS: Result of laying utilities along streets by dragging. {0} is a number of streets that did not fit and are left for another drag. Follows "{0} streets done."
                        // TRANSLATORS: Result of laying utilities along streets by dragging. {0} is the number of streets that were done.
                        : Translations.T("{0} streets done.", fill.Laid) + (fill.LeftOut > 0 ? " " + Translations.T("{0} more are left for another drag.", fill.LeftOut) : string.Empty)
                          + (fill.CostCents > 0 ? " " + DisplayUnits.Money(fill.CostCents / 100.0) : string.Empty);
                    m_Pending = null;
                    break;
                case BuildSolarPlantCommand solar when solar.Built != Entity.Null || solar.Reason != null:
                    LastMessage = solar.Reason != null ? Translations.T(solar.Reason)
                        // TRANSLATORS: A text in the utility tool. {0} is a number; {1} is a number
                        : Translations.T("{0} panels, {1} MW at peak. Join its transformer to a 15 kV line.", DisplayUnits.Count(solar.Panels),
                            DisplayUnits.Number(solar.Panels * (double)SolarFarm.PanelWatts / 1_000_000.0, "0.0"))
                          + (solar.CostCents > 0 ? " " + DisplayUnits.Money(solar.CostCents / 100.0) : string.Empty);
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

        // ------------------------------------------------------------------ preview

        void LateUpdate()
        {
            if (!m_HasHover || CurrentMode == Mode.None)
            {
                return;
            }

            m_Builder.Clear();
            int bucket = m_Valid ? 0 : 1;
            switch (CurrentMode)
            {
                case Mode.Line:
                    if (m_HasStart)
                    {
                        LineType type = UtilityCatalog.Line(TypeId);
                        if (Following)
                        {
                            DrawFollowed(type, bucket);
                        }
                        else if (type.Overhead)
                        {
                            // The poles and the sagging wire just as the built line will stand and hang.
                            UtilityView.AddOverheadLine(m_Builder, bucket, m_Start, m_Hover, type.Rating, UtilityView.OverheadHeight(type.Rating),
                                bucket, 0.6f, true);
                        }
                        else
                        {
                            m_Builder.AddRibbon(bucket, m_Start, m_Hover, 1.5f, 0.8f);
                        }
                        m_Builder.AddDisc(m_StartJoins ? 2 : GreyBucket, m_Start, 4f, 0.9f);

                        // Which way a sewer or storm drain flows (#413), in the snap colour, or the refusal's where it would not.
                        if (m_HasFall && !Following) LineAids.AddFlowArrows(m_Builder, m_Fall.Verdict == FallVerdict.Back ? 1 : 2, m_Start, m_Hover, m_Fall.FlowsForward);
                    }

                    // The snap colour where the end joins a point or the lines under a street, grey where it joins nothing (#877).
                    m_Builder.AddDisc(m_EndJoins ? 2 : GreyBucket, Following ? m_Joints[m_Joints.Count - 1] : m_Hover, 4f, 0.9f);
                    break;
                case Mode.Gallery:
                    if (m_HasStart)
                    {
                        GalleryType type = UtilityGalleries.Type(TypeId);
                        m_Builder.AddRibbon(bucket, m_Start, m_Hover, type?.OuterWidth ?? 3f, 0.8f);
                        m_Builder.AddDisc(2, m_Start, 4f, 0.9f);
                    }

                    m_Builder.AddDisc(2, m_Hover, 4f, 0.9f);
                    break;
                case Mode.Facility:
                {
                    FacilityType type = UtilityCatalog.Facility(TypeId);
                    // An offshore turbine over land is greyed (the hint says it needs open water) and stays the one chosen.
                    bool needsWater = WindFarms.IsOffshore(type) && MapSession.HasMap && !MapSession.Current.IsWater(m_Hover.xz);
                    m_Builder.AddBox(needsWater ? GreyBucket : bucket, m_Hover, m_Yaw,
                        new float3(type.Size, math.min(6f, UtilityView.FacilityHeight(type)), type.Size));
                    break;
                }
                case Mode.SolarSite:
                {
                    // The fence drawn so far, on to the cursor, and back to the first corner; all of it refused while the state has to permit its wood.
                    int drawn = m_Wood.Locked != null ? 1 : 0;
                    bucket = math.max(bucket, drawn);
                    for (int i = 0; i + 1 < m_Corners.Count; i++)
                    {
                        m_Builder.AddRibbon(drawn, m_Corners[i], m_Corners[i + 1], 0.8f, 0.6f);
                    }

                    if (m_Corners.Count > 0)
                    {
                        m_Builder.AddRibbon(bucket, m_Corners[m_Corners.Count - 1], m_Hover, 0.8f, 0.6f);
                        if (m_Corners.Count >= 2)
                        {
                            m_Builder.AddRibbon(2, m_Hover, m_Corners[0], 0.5f, 0.6f);
                        }
                    }

                    foreach (float3 c in m_Corners)
                    {
                        m_Builder.AddDisc(2, c, 3f, 0.9f);
                    }

                    m_Builder.AddDisc(bucket, m_Hover, 3f, 0.9f);
                    break;
                }
                case Mode.RoadModule when m_Filling:
                {
                    // The rectangle being dragged.
                    var b = new float3(m_Hover.x, 0f, m_FillFrom.z);
                    var d = new float3(m_FillFrom.x, 0f, m_Hover.z);
                    m_Builder.AddRibbon(2, m_FillFrom, b, 0.8f, 0.6f);
                    m_Builder.AddRibbon(2, b, m_Hover, 0.8f, 0.6f);
                    m_Builder.AddRibbon(2, m_Hover, d, 0.8f, 0.6f);
                    m_Builder.AddRibbon(2, d, m_FillFrom, 0.8f, 0.6f);
                    break;
                }
                default:
                    m_Builder.AddDisc(bucket, m_Hover, 8f, 1f);
                    break;
            }

            if ((CurrentMode == Mode.Line || CurrentMode == Mode.Gallery) && m_HasStart)
            {
                LineAids.DrawGuides(m_Aim, m_Start, m_HasPrevDir, m_PrevDir);
            }

            m_Builder.ToMesh(m_Mesh);
            Material[] materials = { m_Ok, m_No, m_Snap, m_Grey };
            for (int i = 0; i < Buckets; i++)
            {
                if (m_Mesh.GetSubMesh(i).indexCount > 0)
                {
                    var rp = new RenderParams(materials[i]) { shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off };
                    Graphics.RenderMesh(rp, m_Mesh, i, Matrix4x4.identity);
                }
            }
        }

        /// <summary>A line type's name in the player's language.</summary>
        public static string LineName(LineType type) =>
            type == null ? string.Empty : type.ShownName;

        /// <summary>
        /// The wind farms in a line (issue #43): the farm under the cursor, by
        /// its substation, or all of them together.
        /// </summary>
        string DescribeWindFarms()
        {
            WindFarmSummary farm = default;
            int farms = 0;
            World world = World.DefaultGameObjectInjectionWorld;
            Entity hovered = m_HasHover && world != null && world.IsCreated ? UtilityEditor.FindFacility(world.EntityManager, m_Hover, 30f) : Entity.Null;
            if (hovered != Entity.Null && UtilityStatus.WindFarms.TryGetValue(hovered, out WindFarmSummary one))
            {
                // TRANSLATORS: A text in the utility tool. {0} is the turbines; {1} is the megawatts; {2} is the megawatts
                return Translations.T("This wind farm: {0} turbines, {1} now of {2}.", one.Turbines, Megawatts(one.OutputWatts), Megawatts(one.RatedWatts));
            }

            foreach (WindFarmSummary s in UtilityStatus.WindFarms.Values)
            {
                farms++;
                farm.Turbines += s.Turbines;
                farm.OutputWatts += s.OutputWatts;
                farm.RatedWatts += s.RatedWatts;
            }

            // TRANSLATORS: A text in the utility tool. {0} is the farms; {1} is the turbines; {2} is the megawatts; {3} is the megawatts
            return Translations.T("Wind farms: {0}, with {1} turbines cabled to them, {2} now of {3}.", farms, farm.Turbines, Megawatts(farm.OutputWatts), Megawatts(farm.RatedWatts));
        }

        static string Megawatts(long watts) => $"{watts / 1_000_000.0:0.0} MW";

        /// <summary>What a wind farm needs before it gives any power, said with each of its parts.</summary>
        static string WindFarmNeeds() => Translations.T(
            "A wind farm needs its turbines joined by array cable to a wind farm substation, and the substation joined to the grid by a 60 kV line (30/60 kV) or a 15 kV line (30/15 kV).");

        /// <summary>One line for the HUD: what to do now, and why the cursor spot is refused.</summary>
        public string Hint()
        {
            string what;
            switch (CurrentMode)
            {
                case Mode.Line:
                    what = (m_HasStart ? Translations.T("Click where the line goes next. Esc to stop.") : Translations.T("Click where the line starts."))
                           + " " + LineName(UtilityCatalog.Line(TypeId));
                    if (Following) what += "\n" + Translations.T("Following the road: move along it, on the side you want, and click.");
                    if (m_HasHover && m_EndOnStreet)
                    {
                        // Whether the end joins what runs under the street (#877).
                        what += "\n" + (m_EndJoins
                            ? Translations.T("Here it joins the lines of its kind under the street.")
                            : Translations.T("Nothing of its kind runs under the street here: it would join nothing. Lay one along the street first."));
                    }
                    if (TypeId == WindFarms.ArrayCableId)
                    {
                        what += "\n" + WindFarmNeeds() + "\n" + DescribeWindFarms();
                    }

                    break;
                case Mode.Facility:
                    what = Translations.T("Click to place. R turns it.") + " " + (UtilityCatalog.Facility(TypeId) is FacilityType f ? f.ShownName : string.Empty);
                    if (UtilityNeeds.Hint(UtilityCatalog.Facility(TypeId)) is string needs)
                    {
                        what += "\n" + needs;   // the checklist before placing (issue #609); the card ticks it
                    }

                    if (UtilityCatalog.Facility(TypeId) is FacilityType windPart && (WindFarms.IsTurbine(windPart) || WindFarms.IsSubstation(windPart)))
                    {
                        what += "\n" + DescribeWindFarms();
                    }

                    if (UtilityCatalog.Facility(TypeId) is FacilityType contested && !GameSession.IsScenarioEditor && !AsState &&
                        !GameSetup.Current.Has(Cheats.GodModeGovernment) && Core.Politics.ContestedProjects.Listed(Core.Politics.ContestedProjects.OfUtility(contested.Id)))
                    {
                        what += "\n" + Translations.T("A contested project: it goes to politics for consent before it is built.");   // issue #315
                    }

                    break;
                case Mode.RoadModule:
                    what = ModuleKind switch
                    {
                        UtilityKind.Power => Translations.T("Click or drag along roads to lay a cable under them (Shift takes it out)."),
                        UtilityKind.Sewage => Translations.T("Click or drag along roads to lay a sewer under them (Shift takes it out). Sewage runs downhill."),
                        UtilityKind.Storm => Translations.T("Click or drag along roads to lay a storm drain under them (Shift takes it out). Rain runs downhill."),
                        UtilityKind.Gas => Translations.T("Click or drag along roads to lay a gas main under them (Shift takes it out)."),
                        UtilityKind.Fibre => Translations.T("Click or drag along roads to lay fibre ducts under them (Shift takes them out)."),
                        UtilityKind.Copper => Translations.T("Click or drag along roads to lay telephone cables under them (Shift takes them out)."),
                        UtilityKind.Coax => Translations.T("Click or drag along roads to lay cable television cable under them (Shift takes it out)."),
                        UtilityKind.Heating => Translations.T("Click or drag along roads to lay district heating pipes under them (Shift takes them out)."),
                        _ => Translations.T("Click or drag along roads to lay a water main under them (Shift takes it out)."),
                    } + " " + (ModuleKind == UtilityKind.Power ? UtilityCatalog.Voltage(ModuleRating) : LineName(UtilityCatalog.ForModule(ModuleKind, ModuleRating)));
                    what += "\n" + Translations.T("Hold Ctrl and drag a rectangle to lay it along every street inside it.");
                    break;
                case Mode.Remove:
                    what = Translations.T("Click a utility facility, line or gallery to remove it.");
                    break;
                case Mode.Gallery:
                {
                    GalleryType type = UtilityGalleries.Type(TypeId);
                    what = (m_HasStart ? Translations.T("Click where the gallery goes next. Esc to stop.") : Translations.T("Click where the utility gallery starts."))
                           + " " + (type != null ? Translations.T(type.Name) : string.Empty);
                    if (type != null)
                    {
                        what += " " + Translations.T("Lines drawn along it are laid inside, for a third of a trench.");
                    }

                    break;
                }
                case Mode.SolarSite:
                {
                    what = m_Corners.Count == 0
                        ? Translations.T("Click the corners of the solar plant's site, next to a road; start inside a plant to redraw its site.")
                        : Translations.T("Click the next corner; click the first corner again or press Enter to finish. Esc starts again.");
                    what += " " + (UtilityCatalog.Facility(TypeId) is FacilityType solar ? Translations.T(solar.Name) : string.Empty);
                    if (m_RedrawAt.HasValue)
                    {
                        what += " " + Translations.T("Redrawing this plant's site lays its panels out again.");
                    }

                    if (m_Corners.Count >= 2 && m_HasHover)
                    {
                        SiteArrays(SiteOutline(m_Hover), out double[] xs, out double[] zs);
                        what += " " + DisplayUnits.Area(SolarFarm.Area(xs, zs));
                    }

                    break;
                }
                default:
                    return null;
            }

            if (m_Family != null && (CurrentMode == Mode.RoadModule ? ModuleSizes(ModuleKind).Length : VariantsOf(m_Family).Count) > 1)
            {
                what += " " + Translations.T("[ and ] change the size or type.");
            }

            if ((CurrentMode == Mode.Line && Asks(UtilityCatalog.Line(TypeId))) || (CurrentMode == Mode.Facility && Asks(UtilityCatalog.Facility(TypeId))) ||
                (CurrentMode == Mode.RoadModule && Asks(UtilityCatalog.ForModule(ModuleKind, ModuleRating))))
            {
                what += "\n" + (StateAsks.HintLine(this)
                    ?? Translations.T("The state's to build: click to draw it, then ask the state for it. Nothing is built until the state grants it."));
            }

            // The price and why the spot is refused are on the card by the cursor (#463).
            string extra = m_HasHover && !m_Valid && m_Reason != null ? (CurrentMode == Mode.RoadModule ? Translations.T(m_Reason) : null) : LastMessage;
            return string.IsNullOrEmpty(extra) ? what : what + "\n" + extra;
        }
    }
}
