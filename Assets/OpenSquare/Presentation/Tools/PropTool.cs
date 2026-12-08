using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using OpenSquare.Commands;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Draw;
using OpenSquare.Core.Keys;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Presentation.Assets;
using OpenSquare.Presentation.Rendering;
using OpenSquare.Presentation.Roads;
using OpenSquare.Simulation.Assets;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;

namespace OpenSquare.Presentation.Tools
{
    /// <summary>
    /// Precise placement of props and trees from the loaded packages: one at
    /// a time, or a row at an exact spacing along a line; and removal. The
    /// heading turns in steps of 15° (or 1°), positions can snap to a metre
    /// grid, and the hint reads out the exact position, heading, spacing and
    /// count. A ghost of the model shows where it goes, at its real size.
    /// Acts only through commands.
    /// </summary>
    public sealed class PropTool : MonoBehaviour
    {
        public enum Mode
        {
            None,
            Single,
            Line,
            Remove,

            /// <summary>Pick up a placed asset and put it down elsewhere (issue #618).</summary>
            Move,
        }

        public const float CoarseTurn = 15f;
        public const float FineTurn = 1f;
        public const float MinSpacing = 0.5f;
        public const float MaxSpacing = 100f;
        public static readonly float[] GridSizes = { 0f, 0.5f, 1f, 2f, 5f };

        public Mode CurrentMode { get; private set; }

        /// <summary>Full id of the asset placed (<c>core.europe-starter/tree-plane</c>).</summary>
        public string AssetId { get; private set; }

        /// <summary>
        /// Heading of a single prop, or the turn from the line's direction in a row, degrees clockwise;
        /// while a placed asset is held to be moved, its heading (the placing one is kept).
        /// </summary>
        public float Yaw
        {
            get => MovingId != 0 ? m_MoveYaw : m_Yaw;
            private set
            {
                if (MovingId != 0) m_MoveYaw = value;
                else m_Yaw = value;
            }
        }

        /// <summary>Id of the placed asset picked up to be moved, 0 for none.</summary>
        public int MovingId { get; private set; }

        float m_Yaw, m_MoveYaw;
        CatalogAsset m_Moving;
        /// <summary>The last move sent: its reason is shown when it was refused.</summary>
        MovePlacedAssetCommand m_LastMove;

        /// <summary>Grid the position snaps to, metres; 0 for none.</summary>
        public float Grid { get; private set; }

        /// <summary>Distance between props in a row, metres.</summary>
        public float Spacing { get; private set; } = 8f;

        public float RemoveRadius { get; private set; } = 2f;

        public bool HasHover { get; private set; }
        public float2 Hover { get; private set; }

        /// <summary>Start of the row being drawn, while one is.</summary>
        public float2? LineStart { get; private set; }

        readonly List<float2> m_Points = new List<float2>();
        readonly List<float> m_Yaws = new List<float>();
        readonly RoadMeshBuilder m_Ring = new RoadMeshBuilder();
        Mesh m_RingMesh, m_BlockedMesh;

        // What stands in the way of each point of the single prop, the row or the asset being moved (issue #841); null for none.
        string[] m_Refused;
        int m_SitingKey;
        float m_SitingAt = float.MinValue;

        /// <summary>How many points of the row would be skipped, because a road, a track, a junction, a building or a facility is there (issue #841).</summary>
        public int SkippedCount { get; private set; }

        void Awake()
        {
            m_RingMesh = new Mesh { name = "Prop tool ring" };
            m_BlockedMesh = new Mesh { name = "Prop tool skipped points" };
        }

        void OnDestroy()
        {
            Destroy(m_RingMesh);
            Destroy(m_BlockedMesh);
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
            if (tool != (object)this && CurrentMode != Mode.None) SetMode(Mode.None);
        }

        /// <summary>The asset to place; the first prop of the packages the calendar offers until one is picked.</summary>
        public CatalogAsset Asset
        {
            get
            {
                CatalogAsset a = AssetCatalog.Current.Find(AssetId);
                if (a == null)
                {
                    a = AssetCatalog.Current.Props.FirstOrDefault(p => AssetCalendar.Offered(p));
                    AssetId = a?.FullId;
                }

                return a;
            }
        }

        public bool IsOn(Mode mode) => CurrentMode == mode;

        public void SetMode(Mode mode)
        {
            CurrentMode = mode;
            LineStart = null;
            Drop();
            m_LastMove = null;
            m_Refused = null;
            SkippedCount = 0;
            m_SitingKey = 0;
            if (mode != Mode.None) ToolCoordinator.Activate(this);
        }

        public void Toggle(Mode mode) => SetMode(CurrentMode == mode ? Mode.None : mode);

        /// <summary>Picks the asset to place and turns placing on (single, unless a row is being made).</summary>
        public void Pick(string fullId)
        {
            AssetId = fullId;
            if (CurrentMode == Mode.None || CurrentMode == Mode.Remove || CurrentMode == Mode.Move) SetMode(Mode.Single);
        }

        /// <summary>Lets go of the asset held to be moved; it stays where it stands.</summary>
        void Drop()
        {
            MovingId = 0;
            m_Moving = null;
        }

        /// <summary>
        /// Picks up the placed asset at a map point (the smallest footprint there, <see cref="PlacedPicking"/>),
        /// keeping its heading. False when nothing is there, or its package is not loaded.
        /// </summary>
        public bool PickUp(Unity.Entities.EntityManager em, float2 point)
        {
            float best = float.MaxValue;
            PlacedAsset found = default;
            CatalogAsset foundAsset = null;
            foreach (PlacedAsset placed in PlacedAssets.All(em))
            {
                CatalogAsset a = AssetCatalog.Current.Find(placed.AssetKey);
                if (a == null) continue;
                float score = PlacedPicking.Score(point.x, point.y, placed.Position.x, placed.Position.y, placed.Yaw,
                    (float)a.Definition.WidthMetres, (float)a.Definition.DepthMetres);
                if (score < 0f || score >= best) continue;
                best = score;
                found = placed;
                foundAsset = a;
            }

            if (foundAsset == null) return false;
            m_LastMove = null;
            m_MoveYaw = found.Yaw;
            MovingId = found.Id;
            m_Moving = foundAsset;
            return true;
        }

        public void Turn(float degrees) => Yaw = Wrap360(Yaw + degrees);

        public void SetYaw(float degrees) => Yaw = Wrap360(degrees);

        static float Wrap360(float degrees)
        {
            float d = degrees % 360f;
            return d < 0f ? d + 360f : d;
        }

        /// <summary>Next grid size: none, 0.5, 1, 2, 5 m.</summary>
        public void CycleGrid()
        {
            int i = System.Array.IndexOf(GridSizes, Grid);
            Grid = GridSizes[(i + 1) % GridSizes.Length];
        }

        public void SetSpacing(float metres) => Spacing = math.clamp(math.round(metres * 2f) / 2f, MinSpacing, MaxSpacing);

        public float2 SnapPoint(float2 p) => Grid > 0f ? math.round(p / Grid) * Grid : math.round(p * 100f) / 100f;

        /// <summary>Points and headings of a row from <paramref name="a"/> to <paramref name="b"/>, one every <see cref="Spacing"/>, both ends included when they fall on the spacing.</summary>
        public void Row(float2 a, float2 b, List<float2> points, List<float> yaws)
        {
            points.Clear();
            yaws.Clear();
            float length = math.distance(a, b);
            float2 dir = length > 1e-3f ? (b - a) / length : new float2(0f, 1f);
            float heading = math.degrees(math.atan2(dir.x, dir.y)) + Yaw;
            int count = (int)math.floor(length / Spacing + 1e-3f) + 1;
            count = math.min(count, PlaceAssetsCommand.MaxCopies);
            for (int i = 0; i < count; i++)
            {
                points.Add(a + dir * (Spacing * i));
                yaws.Add(heading);
            }
        }

        // The drawing aids for a row (#598): this frame's aim, and the row placed last, which Shift and Alt measure from.
        Aim m_Aim;
        float2 m_PrevRow;
        bool m_HasPrevRow;

        public string Hint()
        {
            CatalogAsset asset = Asset;
            string name = asset != null ? NameUnits.Shown(asset.Definition.Name) : Translations.T("No props in the loaded packages");
            string grid = Grid > 0f ? Translations.T("grid {0}", DisplayUnits.Length(Grid)) : Translations.T("no grid");
            string at = HasHover ? $"x {DisplayUnits.StripWidth(Hover.x)}, z {DisplayUnits.StripWidth(Hover.y)}" : string.Empty;
            string heading = Yaw.ToString("0.#", CultureInfo.InvariantCulture) + "°";
            switch (CurrentMode)
            {
                case Mode.Single:
                    return Translations.T("{0}: click to place. R turns 15°, Shift+R 1°, G changes the grid.", name) +
                           $"\n{at}, {heading}, {grid}" + PortHint(asset);
                case Mode.Line:
                    // How many and how long are on the card by the cursor (#463, #598).
                    string row = LineStart.HasValue ? Translations.T("every {0}", DisplayUnits.Length(Spacing))
                        : Translations.T("click where the row starts") + ", " + Translations.T("every {0}", DisplayUnits.Length(Spacing));
                    if (LineStart.HasValue && SkippedCount > 0) row += ", " + SkippedText();
                    return Translations.T("{0}: click the start and the end of a row. [ and ] change the spacing, R turns them, G changes the grid.", name) +
                           $"\n{row}, {heading}, {grid}";
                case Mode.Move:
                    if (MovingId != 0)
                    {
                        return Translations.T("{0}: click where it goes. R turns 15°, Shift+R 1°, G changes the grid; right-click leaves it where it was.",
                                   NameUnits.Shown(m_Moving.Definition.Name)) + $"\n{at}, {heading}, {grid}" + PortHint(m_Moving);
                    }

                    string moved = Translations.T("Click a prop, a tree or a placed building to pick it up.");
                    return m_LastMove?.Reason is string why ? moved + "\n" + Translations.T(why) : moved;
                case Mode.Remove:
                    // Why something here may not be removed is on the card by the cursor (#463).
                    return Translations.T("Click to remove the props and trees within {0}. [ and ] change the reach.", DisplayUnits.Length(RemoveRadius));
                default:
                    return null;
            }
        }

        /// <summary>How many points of the row are skipped, as the player reads it (issue #841).</summary>
        string SkippedText() => Translations.N(SkippedCount, "{0} skipped: something is in the way", "{0} skipped: something is in the way", SkippedCount);

        /// <summary>
        /// Asks what stands where each point would go (issue #841), as the place command will: not more than twice a second,
        /// and at once when the points, the asset or the heading change. The asset being moved does not stand in its own way.
        /// </summary>
        void RefreshSiting()
        {
            CatalogAsset asset = CurrentMode == Mode.Move ? m_Moving : Asset;
            bool placing = CurrentMode == Mode.Single || CurrentMode == Mode.Move && MovingId != 0 || CurrentMode == Mode.Line && LineStart.HasValue;
            if (!placing || asset == null || m_Points.Count == 0)
            {
                m_Refused = null;
                SkippedCount = 0;
                m_SitingKey = 0;
                return;
            }

            var hash = new System.HashCode();
            hash.Add(asset.Key);
            hash.Add(m_Points.Count);
            hash.Add(m_Points[0]);
            hash.Add(m_Points[m_Points.Count - 1]);
            hash.Add(m_Yaws[0]);
            hash.Add(MovingId);
            int key = hash.ToHashCode();
            if (key == m_SitingKey && Time.unscaledTime - m_SitingAt < 0.5f) return;
            m_SitingKey = key;
            m_SitingAt = Time.unscaledTime;
            Unity.Entities.World world = Unity.Entities.World.DefaultGameObjectInjectionWorld;
            m_Refused = world != null && world.IsCreated ? PropSiting.Refusals(world.EntityManager, asset.Definition, m_Points, m_Yaws, MovingId) : null;
            SkippedCount = 0;
            if (m_Refused == null) return;
            foreach (string r in m_Refused)
            {
                if (r != null) SkippedCount++;
            }
        }

        /// <summary>Whether the point at this index of the ghost would be left out.</summary>
        bool IsSkipped(int i) => m_Refused != null && i < m_Refused.Length && m_Refused[i] != null;

        /// <summary>The player acts as the state (<c>state.grid</c>); the commands check it again for the issuer (issue #818).</summary>
        static bool ActsAsState => OpenSquare.Core.Politics.GovernanceSession.LocalMay(OpenSquare.Core.Politics.Permissions.StateGrid);

        /// <summary>Why a structure under the cursor may not be removed, for another level's line under its decks (issue #818), translated; null otherwise.</summary>
        string RemovalRefusal()
        {
            Unity.Entities.World world = Unity.Entities.World.DefaultGameObjectInjectionWorld;
            if (ActsAsState || OpenSquare.Core.GameSession.IsScenarioEditor || !HasHover || world == null || !world.IsCreated) return null;
            var ids = RemovePlacedAssetsCommand.IdsNear(world.EntityManager, PlacedAssets.Snap(Hover), RemoveRadius);
            string why = OpenSquare.Simulation.Utilities.UtilityEditor.DeckRemovalRefusal(world.EntityManager, ids);
            return why == null ? null : Translations.T(why);
        }

        /// <summary>
        /// The card by the cursor (#463, #598): a row's length, angle and slope and how many it holds, with Shift
        /// snapping its angle and length and Alt keeping it straight on from the row before; why a removal is refused.
        /// </summary>
        void ShowCursorCard(Keyboard keyboard)
        {
            m_Aim = default;
            if (CurrentMode == Mode.Line && LineStart.HasValue)
            {
                float2 start = LineStart.Value;
                float3 anchor = new float3(start.x, 0f, start.y);
                float3 end = new float3(Hover.x, 0f, Hover.y);
                m_Aim = LineAids.Apply(anchor, ref end, m_HasPrevRow, new float3(m_PrevRow.x, 0f, m_PrevRow.y), keyboard);
                Hover = end.xz;
                LineAids.Show(m_Aim, anchor, end);
                Row(start, Hover, m_Points, m_Yaws);
                RefreshSiting();
                if (m_Points.Count > 0)
                {
                    // The points that fall on a road are left out and the rest keep their spacing: the card counts both (#841).
                    int kept = m_Points.Count - SkippedCount;
                    string note = Translations.N(kept, "{0} in the row", "{0} in the row", kept);
                    if (SkippedCount > 0) note += "\n" + SkippedText();
                    CostPreview.Show(new CostQuote { Note = note, Refusal = kept == 0 && SkippedCount > 0 ? Translations.T(PropSiting.First(m_Refused)) : null }, Time.frameCount);
                }
            }
            else if ((CurrentMode == Mode.Single || CurrentMode == Mode.Move && MovingId != 0) && m_Points.Count == 1)
            {
                // Why a prop may not go here is on the card by the cursor, before the click (#632, #841).
                RefreshSiting();
                if (PropSiting.First(m_Refused) is string inTheWay)
                {
                    CostPreview.Show(new CostQuote { Refusal = Translations.T(inTheWay) }, Time.frameCount);
                }
            }
            else if (CurrentMode == Mode.Remove && RemovalRefusal() is string refused)
            {
                CostPreview.Show(new CostQuote { Refusal = refused }, Time.frameCount);
            }
        }

        /// <summary>A port facility's berths where it would stand, or why it cannot (issue #213); empty for anything else.</summary>
        string PortHint(CatalogAsset asset)
        {
            if (asset?.Definition.Port == null || !HasHover) return string.Empty;
            Unity.Entities.World world = Unity.Entities.World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated) return string.Empty;
            string text = OpenSquare.Simulation.Transport.PortSession.Preview(world.EntityManager, asset, Hover, Yaw);
            return string.IsNullOrEmpty(text) ? string.Empty : "\n" + text;
        }

        /// <summary>Esc (the ladder, #465): the line started goes, then the asset being moved, then the tool.</summary>
        bool StepBack()
        {
            if (CurrentMode == Mode.None || !MapSession.HasMap) return false;
            if (LineStart.HasValue) LineStart = null;
            else if (MovingId != 0) Drop();
            else SetMode(Mode.None);
            return true;
        }

        void Update()
        {
            HasHover = false;
            if (CurrentMode == Mode.None || !MapSession.HasMap) return;
            Keyboard keyboard = ToolCoordinator.TextInputActive ? null : Keyboard.current;
            Mouse mouse = Mouse.current;
            if (mouse == null) return;
            if (keyboard != null)
            {
                bool shift = keyboard.shiftKey.isPressed;
                if (KeyInput.Pressed(KeyIds.Rotate, keyboard)) Turn(shift ? FineTurn : CoarseTurn);
                if (KeyInput.Pressed(KeyIds.PropGrid, keyboard)) CycleGrid();
                if (KeyInput.Pressed(KeyIds.StepLess, keyboard))
                {
                    if (CurrentMode == Mode.Remove) RemoveRadius = math.max(0.5f, RemoveRadius / 1.5f);
                    else SetSpacing(Spacing - (Spacing > 10f ? 1f : 0.5f));
                }

                if (KeyInput.Pressed(KeyIds.StepMore, keyboard))
                {
                    if (CurrentMode == Mode.Remove) RemoveRadius = math.min(RemovePlacedAssetsCommand.MaxRadius, RemoveRadius * 1.5f);
                    else SetSpacing(Spacing + (Spacing >= 10f ? 1f : 0.5f));
                }
            }

            if (mouse.rightButton.wasPressedThisFrame)
            {
                if (LineStart.HasValue) LineStart = null;
                else if (MovingId != 0) Drop();
                else SetMode(Mode.None);
                return;
            }

            Vector2 pointer = mouse.position.ReadValue();
            Camera camera = Camera.main;
            if (camera == null || ToolCoordinator.IsOverPanel(pointer)) return;
            Ray ray = camera.ScreenPointToRay(pointer);
            if (!MapSession.Current.Raycast(ray.origin, ray.direction, camera.farClipPlane, out float3 hit)) return;
            HasHover = true;
            Hover = CurrentMode == Mode.Remove || CurrentMode == Mode.Move && MovingId == 0 ? hit.xz : SnapPoint(hit.xz);

            m_Points.Clear();
            m_Yaws.Clear();
            if (CurrentMode == Mode.Single || CurrentMode == Mode.Move && MovingId != 0)
            {
                m_Points.Add(Hover);
                m_Yaws.Add(Yaw);
            }
            else if (CurrentMode == Mode.Line && LineStart.HasValue)
            {
                Row(LineStart.Value, Hover, m_Points, m_Yaws);
            }

            ShowCursorCard(keyboard);
            if (!mouse.leftButton.wasPressedThisFrame) return;
            CatalogAsset asset = Asset;
            switch (CurrentMode)
            {
                case Mode.Single:
                    if (asset != null) CommandQueue.Enqueue(new PlaceAssetsCommand(asset.FullId, Hover, Yaw) { Decks = DeckPicks.Texts(asset) }); // #823
                    break;
                case Mode.Line:
                    if (!LineStart.HasValue)
                    {
                        LineStart = Hover;
                        m_HasPrevRow = false;
                    }
                    else if (asset != null)
                    {
                        CommandQueue.Enqueue(new PlaceAssetsCommand(asset.FullId, m_Points.ToArray(), m_Yaws.ToArray()) { Decks = DeckPicks.Texts(asset) }); // #823
                        m_PrevRow = Hover - LineStart.Value;
                        m_HasPrevRow = math.lengthsq(m_PrevRow) > 1e-4f;
                        // The next row carries on from where this one ended, at the spacing.
                        LineStart = m_Points.Count > 0 ? m_Points[m_Points.Count - 1] : Hover;
                    }

                    break;
                case Mode.Remove:
                    CommandQueue.Enqueue(new RemovePlacedAssetsCommand(Hover, RemoveRadius) { AsState = ActsAsState });
                    break;
                case Mode.Move:
                    if (MovingId == 0)
                    {
                        Unity.Entities.World world = Unity.Entities.World.DefaultGameObjectInjectionWorld;
                        if (world != null && world.IsCreated) PickUp(world.EntityManager, Hover);
                    }
                    else
                    {
                        m_LastMove = new MovePlacedAssetCommand(MovingId, Hover, Yaw) { AsState = ActsAsState };
                        CommandQueue.Enqueue(m_LastMove);
                        Drop();
                    }

                    break;
            }
        }

        void LateUpdate()
        {
            if (!HasHover || CurrentMode == Mode.None) return;
            bool picking = CurrentMode == Mode.Move && MovingId == 0;
            if (CurrentMode == Mode.Remove || picking || CurrentMode == Mode.Line && !LineStart.HasValue)
            {
                float3 centre = new float3(Hover.x, MapSession.GroundHeight(Hover.x, Hover.y), Hover.y);
                float radius = CurrentMode == Mode.Remove ? RemoveRadius : picking ? PlacedPicking.Reach : 0.5f;
                m_Ring.Clear();
                m_Ring.AddRing(centre, radius, math.max(0.1f, radius * 0.08f), 0.3f);
                m_Ring.ToMesh(m_RingMesh);
                Graphics.RenderMesh(new RenderParams(ViewColours.Unlit(ViewTone.Mark)), m_RingMesh, RoadMeshBuilder.AsphaltSubMesh, Matrix4x4.identity);
                if (CurrentMode == Mode.Remove || picking) return;
            }

            if (CurrentMode == Mode.Line && LineStart.HasValue)
            {
                float2 start = LineStart.Value;
                LineAids.DrawGuides(m_Aim, new float3(start.x, 0f, start.y), m_HasPrevRow, new float3(m_PrevRow.x, 0f, m_PrevRow.y));
            }

            // The ghost: the models themselves, where they will stand.
            CatalogAsset asset = CurrentMode == Mode.Move ? m_Moving : Asset;
            if (asset == null) return;
            // A point that would be skipped shows a red ring where the model would have stood (#841).
            (float across, float along) = PropObstacles.Foot(asset.Definition);
            float ringRadius = math.max(0.6f, math.max(across, along) + 0.3f);
            m_Ring.Clear();
            bool anySkipped = false;
            for (int i = 0; i < m_Points.Count; i++)
            {
                float2 p = m_Points[i];
                float3 at = new float3(p.x, MapSession.GroundHeight(p.x, p.y), p.y);
                if (IsSkipped(i))
                {
                    m_Ring.AddRing(at, ringRadius, math.max(0.1f, ringRadius * 0.12f), 0.3f);
                    anySkipped = true;
                    continue;
                }

                AssetModels.Draw(asset.Key, new Vector3(at.x, at.y, at.z), m_Yaws[i]);
            }

            if (anySkipped)
            {
                m_Ring.ToMesh(m_BlockedMesh);
                Graphics.RenderMesh(new RenderParams(ViewColours.Unlit(ViewTone.Bad)), m_BlockedMesh, RoadMeshBuilder.AsphaltSubMesh, Matrix4x4.identity);
            }
        }
    }
}
