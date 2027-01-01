using System.Collections.Generic;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Draw;
using OpenSquare.Core.Forestry;
using OpenSquare.Core.Keys;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Presentation.Rendering;
using OpenSquare.Presentation.Roads;
using OpenSquare.Simulation.Roads;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;

namespace OpenSquare.Presentation.Tools
{
    /// <summary>
    /// Replacing in an area (issue #692; docs/ROADS.md): drag a rectangle, pick
    /// what in it to replace (a road type, a tree, a prop, a kind of natural
    /// woodland) and what with, see it lit and priced, and confirm (the panel's
    /// button or Enter). What the rectangle holds is <see cref="AreaReplaceFinder"/>'s,
    /// what may become what <see cref="AreaReplace"/>'s; one command does it, so
    /// one undo takes it back. Natural woodland needs the state's permit, asked
    /// for as the area bulldoze's (<see cref="WoodlandPermit"/>).
    /// </summary>
    public sealed class AreaReplaceTool : MonoBehaviour
    {
        const float PreviewY = 1f;

        /// <summary>One press of the rotate key turns the rectangle this many degrees (Shift the other way).</summary>
        const float TurnStep = 15f;

        public bool Active { get; private set; }

        /// <summary>True while the rectangle is being dragged.</summary>
        public bool Dragging { get; private set; }

        /// <summary>True while a rectangle waits to be confirmed.</summary>
        public bool Waiting => m_Found != null && !Dragging;

        /// <summary>What the rectangle holds, or null while there is none.</summary>
        public AreaReplaceFinder.Found Found => m_Found;

        /// <summary>The row picked to be replaced, or null.</summary>
        public ReplaceKey? From { get; private set; }

        /// <summary>What it is to become: a preset's id, an asset's full id or a kind of woodland (<see cref="AreaReplace.WoodlandId"/>); null while nothing is picked.</summary>
        public string To { get; private set; }

        /// <summary>One of the roads of the picked row, for the panel to work out what they may become; null for the rest.</summary>
        public CrossSection FromSection { get; private set; }

        /// <summary>What confirming would replace now: the row's items that are not that already and the player's offices may change, bounded.</summary>
        public IReadOnlyList<AreaReplaceFinder.Item> Chosen => m_Chosen;

        /// <summary>Things over the most one go replaces.</summary>
        public int LeftOut { get; private set; }

        /// <summary>Things none of the player's offices may change, or may make what is picked.</summary>
        public int NotAllowed { get; private set; }

        /// <summary>Stands of natural woodland that stay because the player holds no state permit.</summary>
        public int WoodlandWithoutPermit { get; private set; }

        /// <summary>Raised when what the panel shows changes.</summary>
        public event System.Action Changed;

        float2 m_From, m_To;
        float m_Angle;
        CostQuote m_Quote;
        AreaSelection m_Area;
        AreaReplaceFinder.Found m_Found;
        CrossSection m_ToSection;
        int m_OfferStamp;
        readonly List<AreaReplaceFinder.Item> m_Chosen = new List<AreaReplaceFinder.Item>();

        static readonly float[] s_CornerX = new float[4], s_CornerZ = new float[4];

        Mesh m_AreaMesh, m_ItemMesh;
        readonly RoadMeshBuilder m_AreaBuilder = new RoadMeshBuilder();
        readonly RoadMeshBuilder m_ItemBuilder = new RoadMeshBuilder();
        Material m_AreaMaterial, m_ItemMaterial;
        bool m_ItemsStale;

        void Awake()
        {
            m_AreaMesh = new Mesh { name = "Area replace rectangle" };
            m_ItemMesh = new Mesh { name = "Area replace items" };
            m_AreaMaterial = ViewColours.Unlit(ViewTone.Mark);
            m_ItemMaterial = ViewColours.Unlit(ViewTone.Valid);
        }

        void OnDestroy()
        {
            Destroy(m_AreaMesh);
            Destroy(m_ItemMesh);
        }

        void OnEnable()
        {
            ToolCoordinator.Activated += OnToolActivated;
            EscLadder.Join(this, EscRung.Tool, StepBack);   // Esc (#465)
        }

        void OnDisable()
        {
            ToolCoordinator.Activated -= OnToolActivated;
            EscLadder.Leave(this);
        }

        void OnToolActivated(object tool)
        {
            if (tool != (object)this && Active) SetActive(false);
        }

        public void SetActive(bool active)
        {
            if (Active == active) return;
            Active = active;
            Clear();
            if (active) ToolCoordinator.Activate(this);
        }

        /// <summary>Forgets the rectangle.</summary>
        public void Clear()
        {
            Dragging = false;
            m_Found = null;
            Choose();
        }

        /// <summary>Picks the row to replace; what it was to become is forgotten when that may not take its place.</summary>
        public void PickFrom(ReplaceKey key)
        {
            From = key;
            Choose();
        }

        /// <summary>Picks what it becomes; the same again unpicks it.</summary>
        public void PickTo(string id)
        {
            To = To == id ? null : id;
            m_ToSection = null;
            Choose();
        }

        /// <summary>Replaces what is lit: looked up again first, as the city went on while the panel was up.</summary>
        public void Confirm()
        {
            if (!Waiting || !Look() || m_Chosen.Count == 0 || !From.HasValue || To == null) return;
            CommandQueue.Enqueue(Command());
            Clear();
        }

        ISimCommand Command()
        {
            switch (From.Value.Kind)
            {
                case ReplaceKind.Roads:
                {
                    var points = new float3[m_Chosen.Count];
                    for (int i = 0; i < points.Length; i++) points[i] = m_Chosen[i].Point;
                    return new ReplaceRoadsCommand(points, m_ToSection);
                }

                case ReplaceKind.Woodland:
                {
                    m_Area.Corners(s_CornerX, s_CornerZ);
                    return new SwapWoodlandCommand(s_CornerX[0], s_CornerZ[0], s_CornerX[2], s_CornerZ[2], m_Area.AngleDegrees, AreaReplace.WoodlandOf(To));
                }

                default:
                {
                    var ids = new int[m_Chosen.Count];
                    for (int i = 0; i < ids.Length; i++) ids[i] = m_Chosen[i].PlacedId;
                    return new ReplacePlacedAssetsCommand(ids, From.Value.Id, To);
                }
            }
        }

        bool Look()
        {
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated) return false;
            m_Found = AreaReplaceFinder.Find(world.EntityManager, m_Area);
            Choose();
            return true;
        }

        void Choose()
        {
            m_Chosen.Clear();
            LeftOut = 0;
            NotAllowed = 0;
            WoodlandWithoutPermit = 0;
            FromSection = null;
            m_Quote = default;
            m_OfferStamp++;   // the permit asked for before no longer fits (see OfferPermit)
            World world = World.DefaultGameObjectInjectionWorld;
            if (m_Found != null && world != null && world.IsCreated)
            {
                if (!Holds(From)) From = m_Found.Rows.Count > 0 ? m_Found.Rows[0].Key : (ReplaceKey?)null;
                if (From.HasValue)
                {
                    // Indexed: each road is looked up by its point and priced, and there may be 500 of them.
                    RoadNetworkEditor.WithSpatialIndex(world.EntityManager, () =>
                    {
                        Choose(world.EntityManager, From.Value);
                        return true;
                    });
                }
            }

            m_ItemsStale = true;
            OfferPermit();
            Changed?.Invoke();
        }

        bool Holds(ReplaceKey? key)
        {
            if (!key.HasValue) return false;
            foreach (AreaReplace.Row row in m_Found.Rows)
            {
                if (row.Key.Equals(key.Value)) return true;
            }

            return false;
        }

        void Choose(EntityManager em, ReplaceKey from)
        {
            List<AreaReplaceFinder.Item> items = m_Found.Of(from);
            if (items.Count == 0) return;
            FromSection = items[0].Section;
            if (!MayBecome(from, items[0], To))
            {
                To = null;
                m_ToSection = null;
            }

            // What no office of the player's allows is left out here, so one go is not refused whole for it.
            // A territorial office's limits are checked as the command applies.
            if (from.Kind == ReplaceKind.Woodland)
            {
                if (WoodlandPermit.Held) m_Chosen.AddRange(items);
                else WoodlandWithoutPermit = items.Count;
            }
            else
            {
                foreach (AreaReplaceFinder.Item item in items)
                {
                    string needed = from.Kind == ReplaceKind.Roads
                        ? ReplaceRoadsCommand.PermissionAt(em, item.Point, m_ToSection)
                        : Permissions.PropsPlace;
                    if (GovernanceSession.LocalMay(needed)) m_Chosen.Add(item);
                    else NotAllowed++;
                }

                LeftOut = AreaSelection.Bound(m_Chosen);
            }

            m_Quote = Quote(em, from);
        }

        /// <summary>Whether what is picked may take the row's place; a road's new type is looked up here once.</summary>
        bool MayBecome(ReplaceKey from, AreaReplaceFinder.Item item, string to)
        {
            if (to == null) return false;
            switch (from.Kind)
            {
                case ReplaceKind.Roads:
                    m_ToSection ??= RoadPresets.Get(to, GameSetup.Current.TrafficSides);
                    return AreaReplace.MayBecome(item.Section, from.Edited, m_ToSection);
                case ReplaceKind.Woodland:
                    return to == AreaReplace.WoodlandId(AreaReplace.Other(AreaReplace.WoodlandOf(from.Id)));
                default:
                    return AreaReplace.MayBecome(AssetCatalog.Current.Find(from.Id)?.Definition, AssetCatalog.Current.Find(to)?.Definition);
            }
        }

        /// <summary>Leaves the woodland permit to be asked of the state (the button by the hint) once woods and what they become are picked.</summary>
        void OfferPermit()
        {
            if (!Waiting || WoodlandWithoutPermit == 0 || To == null || !StateAsks.MayAsk || WoodlandPermit.Refusal(WoodlandWithoutPermit) != null) return;
            m_Area.Corners(s_CornerX, s_CornerZ);
            float x0 = s_CornerX[0], z0 = s_CornerZ[0], x1 = s_CornerX[2], z1 = s_CornerZ[2], angle = m_Area.AngleDegrees;
            TreeKind kind = AreaReplace.WoodlandOf(To);
            int stamp = m_OfferStamp;
            StateAsks.Offer(this, LobbyKind.Works, WoodlandSwapPermit.Target, new float2((x0 + x1) * 0.5f, (z0 + z1) * 0.5f),
                share => new LobbyForWoodlandSwapCommand(x0, z0, x1, z1, angle, kind, share),
                () => this != null && Active && Waiting && m_OfferStamp == stamp, cityPaysAll: true);
        }

        /// <summary>The line that says why the woods stay as they are, and what asking the state costs; null when none are picked.</summary>
        public string WoodlandReason()
        {
            if (WoodlandWithoutPermit == 0) return null;
            // TRANSLATORS: A text in the area replace tool: natural woods the player wants to replant with the other kind of tree (#692). {0} is the count
            string stays = Translations.N(WoodlandWithoutPermit, "{0} stand of natural woodland: replacing its trees needs a state permit.",
                "{0} stands of natural woodland: replacing their trees needs a state permit.", DisplayUnits.Count(WoodlandWithoutPermit));
            string asking = WoodlandPermit.Refusal(WoodlandWithoutPermit) is string refusal
                ? Translations.T(refusal)
                // TRANSLATORS: A text in the area replace tool. {0} is an amount of money
                : Translations.T("Asking the state costs {0} in replanting.", DisplayUnits.Money((To == null ? WoodlandPermit.FeeCents(m_Area) : WoodlandSwapPermit.FeeCents(m_Area, AreaReplace.WoodlandOf(To))) / 100.0));
            return stays + " " + asking;
        }

        /// <summary>What the card by the cursor says: how many change, and what the roads among them cost the city.</summary>
        CostQuote Quote(EntityManager em, ReplaceKey from)
        {
            var quote = new CostQuote { Note = WoodlandReason() };
            if (m_Chosen.Count == 0) return quote;
            // TRANSLATORS: A text in the area replace tool. {0} is the count
            quote.Note = Translations.N(m_Chosen.Count, "{0} thing to replace", "{0} things to replace", DisplayUnits.Count(m_Chosen.Count));
            if (from.Kind != ReplaceKind.Roads || m_ToSection == null) return quote;
            var rebuilds = new List<SetCrossSectionCommand>();
            var tunnels = new RoadBills.TunnelRebuild();   // as the command charges it: a tunnel's works are set up once (#1758)
            foreach (AreaReplaceFinder.Item item in m_Chosen)
            {
                quote.CostCents += ReplaceRoadsCommand.BillCents(em, item.Segment, item.Section, m_ToSection, GameSession.TerraformContext, tunnels);
                CrossSection next = AreaReplace.Keeping(item.Section, RoadNetworkEditor.ForSegment(em, item.Segment, m_ToSection));
                rebuilds.Add(new SetCrossSectionCommand(item.Point, next));
            }

            // The wood all of them fell is one work's (#1823): above a hectare the state is asked first, as the click offers.
            Core.Forestry.ForestStands.Felling[] felled = RebuildStreetCommand.WoodOf(em, rebuilds);
            WoodOnClick wood = WoodOnClick.Of(felled);
            quote.CostCents -= Simulation.Zoning.WoodlandWorks.SharedCents(felled);
            if (wood.Locked != null) quote.Refusal = Translations.T(wood.Locked);
            else if (!string.IsNullOrEmpty(wood.Note)) quote.Note += "\n" + wood.Note;

            return quote;
        }

        public string Hint()
        {
            if (Dragging)
            {
                // TRANSLATORS: A text in the area bulldoze tool. {0} is a length; {1} is a length
                return Translations.T("{0} by {1}. Let go to see what is inside.",
                    DisplayUnits.Length(m_Area.Width), DisplayUnits.Length(m_Area.Depth));
            }

            string turn = KeyInput.Display(KeyIds.Rotate);
            if (!Waiting)
            {
                // TRANSLATORS: A text in the area replace tool. {0} is a length; {1} is the key that turns the rectangle
                return Translations.T("Drag a rectangle over what to replace, up to {0} a side; {1} turns it. Nothing changes until you confirm.",
                    DisplayUnits.Length(AreaSelection.MaxSide), turn);
            }

            string hint = To == null
                // TRANSLATORS: A text in the area replace tool, once a rectangle is drawn
                ? Translations.T("Pick what to replace, then what with. Esc to drag again.")
                // TRANSLATORS: A text in the area replace tool. {0} is the key that turns the rectangle
                : Translations.T("Press Enter or use the panel to replace what is lit. {0} turns the rectangle. Esc to drag again.", turn);
            if (WoodlandReason() is string woods) hint += "\n" + woods;
            if (StateAsks.HintLine(this) is string asked) hint += "\n" + asked;
            return hint;
        }

        /// <summary>Esc (the ladder, #465) and a right click: the area drawn goes, then the tool.</summary>
        bool StepBack()
        {
            if (!Active || !MapSession.HasMap) return false;
            if (Dragging || m_Found != null) Clear();
            else SetActive(false);
            return true;
        }

        void Update()
        {
            if (!Active || !MapSession.HasMap) return;
            Keyboard keyboard = ToolCoordinator.TextInputActive ? null : Keyboard.current;
            Mouse mouse = Mouse.current;
            if (mouse == null) return;

            if (mouse.rightButton.wasPressedThisFrame)
            {
                StepBack();
                return;
            }

            if (keyboard != null && KeyInput.Pressed(KeyIds.Confirm, keyboard))
            {
                Confirm();
                return;
            }

            if (keyboard != null && KeyInput.Pressed(KeyIds.Rotate, keyboard)) Turn(keyboard.shiftKey.isPressed ? -TurnStep : TurnStep);

            Vector2 pointer = mouse.position.ReadValue();
            Camera camera = Camera.main;
            if (camera == null) return;
            Ray ray = camera.ScreenPointToRay(pointer);
            bool onMap = MapSession.Current.Raycast(ray.origin, ray.direction, camera.farClipPlane, out float3 hit);
            if (!Dragging)
            {
                if (!mouse.leftButton.wasPressedThisFrame || !onMap || ToolCoordinator.IsOverPanel(pointer)) return;
                m_Found = null;
                Dragging = true;
                m_From = m_To = hit.xz;
                m_Area = AreaSelection.Drag(m_From.x, m_From.y, m_From.x, m_From.y, m_Angle);
                Choose();
                return;
            }

            if (onMap)
            {
                m_To = hit.xz;
                m_Area = AreaSelection.Drag(m_From.x, m_From.y, m_To.x, m_To.y, m_Angle);
            }

            if (mouse.leftButton.isPressed) return;
            Dragging = false;
            // A click is not a rectangle.
            if (m_Area.Width < 1f || m_Area.Depth < 1f || !Look()) Clear();
        }

        /// <summary>Turns the rectangle (the one being dragged, or the one waiting) about where it began.</summary>
        void Turn(float degrees)
        {
            m_Angle = ((m_Angle + degrees) % 360f + 360f) % 360f;
            if (!Dragging && m_Found == null) return;
            m_Area = AreaSelection.Drag(m_From.x, m_From.y, m_To.x, m_To.y, m_Angle);
            if (!Dragging && !Look()) Clear();
        }

        void LateUpdate()
        {
            if (!Active || (!Dragging && m_Found == null)) return;
            if (To != null && (m_Chosen.Count > 0 || WoodlandWithoutPermit > 0)) CostPreview.Show(m_Quote, Time.frameCount);
            m_Area.Corners(s_CornerX, s_CornerZ);
            m_AreaBuilder.Clear();
            for (int k = 0; k < 4; k++)
            {
                int n = (k + 1) % 4;
                Side(new float3(s_CornerX[k], 0f, s_CornerZ[k]), new float3(s_CornerX[n], 0f, s_CornerZ[n]));
            }

            Draw(m_AreaBuilder, m_AreaMesh, m_AreaMaterial, upload: true);

            if (m_ItemsStale)
            {
                m_ItemBuilder.Clear();
                foreach (AreaReplaceFinder.Item item in Lit())
                {
                    if (item.IsPoint) m_ItemBuilder.AddDisc(item.Shape.A, item.HalfWidth, PreviewY + 0.02f);
                    else m_ItemBuilder.AddFlatStrip(item.Shape, item.Shape.Length(), PreviewY, item.HalfWidth);
                }
            }

            Draw(m_ItemBuilder, m_ItemMesh, To != null && m_Quote.Refusal != null ? ViewColours.Unlit(ViewTone.Invalid) : m_ItemMaterial, m_ItemsStale);
            m_ItemsStale = false;
        }

        // What would change; the woods the permit is asked for are lit too.
        IReadOnlyList<AreaReplaceFinder.Item> Lit() =>
            WoodlandWithoutPermit > 0 && m_Found != null && From.HasValue ? m_Found.Of(From.Value) : m_Chosen;

        void Side(float3 from, float3 to)
        {
            Bezier3 line = Bezier3.Line(from, to);
            float length = line.Length();
            if (length > 0.5f) m_AreaBuilder.AddFlatStrip(line, length, PreviewY, 0.8f);
        }

        static void Draw(RoadMeshBuilder builder, Mesh mesh, Material material, bool upload)
        {
            if (upload) builder.ToMesh(mesh);
            var renderParams = new RenderParams(material) { shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off };
            Graphics.RenderMesh(renderParams, mesh, RoadMeshBuilder.AsphaltSubMesh, Matrix4x4.identity);
        }
    }
}
