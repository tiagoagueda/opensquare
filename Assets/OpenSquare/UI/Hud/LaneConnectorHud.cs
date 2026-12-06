using System.Collections.Generic;
using OpenSquare.Commands;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using OpenSquare.Presentation.Cameras;
using OpenSquare.Presentation.Rendering;
using OpenSquare.Presentation.Tools;
using OpenSquare.Simulation.Roads;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// The lane connector (issue #160): the junction card's Lanes page (issue #483;
    /// <see cref="JunctionInspector"/>, <see cref="NetworkPieceCard"/>), for the junction
    /// shown. Each road's lanes coming in as a lane strip, looking
    /// towards the junction as a driver arriving sees them; pick one, and each road's
    /// lanes going out (looking away, as a driver leaving sees them) light up where they
    /// are joined to it and are outlined where they could be. Click one to join or part
    /// it (<see cref="SetLaneConnectionCommand"/>); the game's connections are kept
    /// otherwise, and the reset button gives them all back. The junction's connections
    /// are drawn over it in the world, the picked lane's brighter, while the page is
    /// on screen. The page is kept across the card's refreshes (<see cref="InspectView.Keep"/>).
    /// </summary>
    public sealed class LaneConnectorHud : MonoBehaviour
    {
        /// <summary>Height of the drawn connections over the lanes, in metres.</summary>
        const float DrawHeight = 0.6f;

        /// <summary>The junction card's page.</summary>
        internal const string LanesPage = "Lanes";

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
            if (FindAnyObjectByType<RtsCameraController>() == null || FindAnyObjectByType<LaneConnectorHud>() != null)
            {
                return;
            }

            new GameObject("Lane Connector UI").AddComponent<LaneConnectorHud>();
        }

        VisualElement m_Body;
        bool m_Dirty = true;
        uint m_ShownVersion = uint.MaxValue;
        Entity m_ShownNode;
        bool m_May = true;

        /// <summary>The junction the page is for: the card's.</summary>
        Entity m_Node;

        /// <summary>The lane picked coming in: its road and its index in the road's cross-section; Entity.Null for none.</summary>
        Entity m_FromSegment;
        int m_FromLane = -1;

        /// <summary>The change asked for, until the simulation has made or refused it.</summary>
        SetLaneConnectionCommand m_Pending;

        /// <summary>Why the last change was refused, in English; null when it was not.</summary>
        string m_Refusal;

        Mesh m_Mesh;
        Material m_AllMaterial;
        Material m_PickedMaterial;
        bool m_HasMesh;
        int m_OtherTriangles, m_PickedTriangles;

        void Start()
        {
            m_Body = Ui.Box("os-col", "os-lane-connector");
            NetworkPieceCard.AddPage(NetworkPiece.Junction, LanesPage, FillPage,
                (em, target) => em.HasBuffer<NodeSegment>(target.Entity) && em.GetBuffer<NodeSegment>(target.Entity, isReadOnly: true).Length >= 2);
            Translations.Changed += MarkDirty;
            m_Mesh = new Mesh { name = "Lane Connector" };
            m_Mesh.MarkDynamic();
            m_AllMaterial = CityMaterials.Unlit(UiColours.Tone(UiTone.Info));
            m_PickedMaterial = CityMaterials.Unlit(UiColours.Tone(UiTone.Accent));
        }

        void OnDestroy()
        {
            Translations.Changed -= MarkDirty;
            if (m_Mesh != null)
            {
                Destroy(m_Mesh);
            }
        }

        void MarkDirty() => m_Dirty = true;

        /// <summary>The card's page: the junction shown; another starts afresh, drawn at once.</summary>
        void FillPage(EntityManager em, in InspectTarget target, InspectView view)
        {
            if (target.Entity != m_Node)
            {
                m_Node = target.Entity;
                m_FromSegment = Entity.Null;
                m_FromLane = -1;
                m_Refusal = null;
                m_Pending = null;
                m_Dirty = true;
            }

            if (m_Dirty || m_ShownNode != m_Node) Redraw(em, m_Node);
            view.Keep(m_Body);
        }

        static EntityManager? Em
        {
            get
            {
                World world = World.DefaultGameObjectInjectionWorld;
                return world != null && world.IsCreated ? world.EntityManager : (EntityManager?)null;
            }
        }

        void Update()
        {
            if (m_Body == null)
            {
                return;
            }

            CollectPending();
            Entity node = m_Node;
            bool shown = node != Entity.Null && Em != null && NetworkPieceCard.OnScreen(m_Body) &&
                         Em.Value.Exists(node) && Em.Value.HasComponent<RoadNode>(node) && Em.Value.HasBuffer<NodeSegment>(node);
            if (!shown)
            {
                m_HasMesh = false;
                return;
            }

            EntityManager entities = Em.Value;
            uint version = RoadNetworkEditor.GetVersion(entities);
            bool may = Core.Politics.GovernanceSession.LocalMay(JunctionArms.NodePermission(entities, node));
            if (m_Dirty || version != m_ShownVersion || node != m_ShownNode || may != m_May)
            {
                Redraw(entities, node);
            }
            else if (!m_HasMesh)
            {
                BuildMesh(entities, node); // the page is back on screen: its connections are drawn again
            }

            if (m_HasMesh)
            {
                var all = new RenderParams(m_AllMaterial) { shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off };
                var picked = new RenderParams(m_PickedMaterial) { shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off };
                if (m_OtherTriangles > 0) Graphics.RenderMesh(all, m_Mesh, 0, Matrix4x4.identity);
                if (m_PickedTriangles > 0) Graphics.RenderMesh(picked, m_Mesh, 1, Matrix4x4.identity);
            }
        }

        /// <summary>A change made redraws with the road version; one refused says why.</summary>
        void CollectPending()
        {
            if (m_Pending == null)
            {
                return;
            }

            SetLaneConnectionCommand done = SentCommands.Result(m_Pending); // in a session, the copy that applied (issue #544)
            if (done.Applied)
            {
                m_Pending = null;
                m_Refusal = null;
                m_Dirty = true;
            }
            else if (done.Refusal != null)
            {
                m_Refusal = done.Refusal;
                m_Pending = null;
                m_Dirty = true;
            }
        }

        void Redraw(EntityManager em, Entity node)
        {
            m_Dirty = false;
            m_ShownVersion = RoadNetworkEditor.GetVersion(em);
            m_ShownNode = node;
            if (node == Entity.Null || !em.Exists(node) || !em.HasComponent<RoadNode>(node) || !em.HasBuffer<NodeSegment>(node))
            {
                m_Body.Clear();
                m_HasMesh = false;
                return;
            }

            m_May = Core.Politics.GovernanceSession.LocalMay(JunctionArms.NodePermission(em, node));
            Refresh(em, node);
        }

        void Refresh(EntityManager em, Entity node)
        {
            m_Body.Clear();
            float3 at = em.GetComponentData<RoadNode>(node).Position;

            var header = Ui.Box("os-row", "os-lane-header");
            var lead = new Icon("spline").Classes("os-lead");
            Ui.LocaliseTooltip(lead, "Lane connector: which lane leads to which across the junction");
            header.Add(lead);
            header.Add(Ui.Box("os-grow"));
            Button reset = Ui.IconButton(IconKind.Restore, "Back to the game's lane connections", () =>
            {
                m_Refusal = null;
                CommandQueue.Enqueue(new ResetLaneConnectionsCommand(at));
            });
            reset.SetEnabled(m_May);
            header.Add(reset);
            m_Body.Add(header);

            LaneConnectorView view = LaneConnectionEditor.View(em, node);
            if (view == null)
            {
                m_HasMesh = false;
                return;
            }

            if (LaneConnections.IsFatal(view.Problem))
            {
                m_Body.Add(Ui.Text("These connections would leave a lane with no way on or in, so the game's are used.", "os-note", "os-lane-refusal"));
            }

            int from = m_FromSegment != Entity.Null ? view.IndexOf(m_FromSegment) : -1;
            if (from < 0)
            {
                m_FromLane = -1;
            }

            float yaw = Camera.main != null ? Camera.main.transform.eulerAngles.y : 0f;
            var roads = new List<Entity>();
            foreach (NodeSegment s in em.GetBuffer<NodeSegment>(node, isReadOnly: true))
            {
                if (!roads.Contains(s.Segment))
                {
                    roads.Add(s.Segment);
                }
            }

            // Coming in: pick a lane.
            m_Body.Add(Ui.Text("Coming in: pick a lane.", "os-note"));
            foreach (Entity road in roads)
            {
                int segment = view.IndexOf(road);
                if (segment < 0 || !view.Possible.Exists(l => l.FromSegment == segment))
                {
                    continue;
                }

                m_Body.Add(RoadRow(em, node, road, yaw, incoming: true, lane =>
                    view.Possible.Exists(l => l.FromSegment == segment && l.FromLane == lane),
                    lane => segment == from && lane == m_FromLane,
                    lane => false,
                    lane =>
                    {
                        bool same = segment == from && lane == m_FromLane;
                        m_FromSegment = same ? Entity.Null : road;
                        m_FromLane = same ? -1 : lane;
                        m_Refusal = null;
                        m_Dirty = true;
                    }));
            }

            // Going out: join or part.
            if (from >= 0 && m_FromLane >= 0)
            {
                int fromLane = m_FromLane;
                m_Body.Add(Ui.Text("Going out: click a lane to join it to the picked one, or to part them.", "os-note"));
                foreach (Entity road in roads)
                {
                    int segment = view.IndexOf(road);
                    if (segment < 0 || !view.Possible.Exists(l => l.FromSegment == from && l.FromLane == fromLane && l.ToSegment == segment))
                    {
                        continue;
                    }

                    Entity fromRoad = m_FromSegment;
                    m_Body.Add(RoadRow(em, node, road, yaw, incoming: false,
                        lane => m_May && LaneConnections.Has(view.Possible, from, fromLane, segment, lane),
                        lane => LaneConnections.Has(view.Current, from, fromLane, segment, lane),
                        lane => LaneConnections.Has(view.Possible, from, fromLane, segment, lane),
                        lane =>
                        {
                            bool joined = LaneConnections.Has(view.Current, from, fromLane, segment, lane);
                            m_Refusal = null;
                            m_Pending = new SetLaneConnectionCommand(at, Towards(em, node, at, fromRoad), fromLane, Towards(em, node, at, road), lane, !joined);
                            SentCommands.Send(m_Pending);
                        }));
                }
            }

            if (m_Refusal != null)
            {
                m_Body.Add(Ui.Raw(Translations.T(m_Refusal), "os-note", "os-lane-refusal"));
            }

            m_Body.Add(Ui.Text("Lit: joined. Outlined: can be joined. Your connections replace the game's at this junction; the rest stay as the game made them.", "os-note"));
            BuildMesh(em, node);
        }

        /// <summary>
        /// One road meeting the junction: an arrow the way it leaves (as seen on screen)
        /// and its strips, coming in (looking towards the junction) or going out (looking
        /// away). The callbacks take the lane's index in the road's cross-section.
        /// </summary>
        static VisualElement RoadRow(EntityManager em, Entity node, Entity road, float yaw, bool incoming,
            System.Func<int, bool> enabled, System.Func<int, bool> lit, System.Func<int, bool> outlined, System.Action<int> clicked)
        {
            RoadSegment data = em.GetComponentData<RoadSegment>(road);
            bool atStart = data.Start == node;
            CrossSection section = SegmentCrossSection.Read(em, road);

            // As drawn, a road runs from Start to End: looking towards the node from a road
            // that starts there is looking against it, and so is looking away from one that ends there.
            bool reversed = incoming ? atStart : !atStart;
            CrossSection shown = reversed ? section.Reversed() : section;
            int count = section.Lanes.Count;
            int LaneOf(int cell) => reversed ? count - 1 - cell : cell;

            var row = Ui.Box("os-row", "os-lane-connector-road");
            var arrow = new Icon("arrow-up-right").Classes("os-lead");
            float3 direction = RoadGeometry.ArmDirection(data.Curve, atStart);
            float angle = math.degrees(math.atan2(direction.x, direction.z)) - yaw - 45f + (incoming ? 180f : 0f);
            arrow.style.rotate = new Rotate(new Angle(angle, AngleUnit.Degree));
            row.Add(arrow);

            VisualElement strip = LaneStrip.Build(shown, -1, index => clicked(LaneOf(index)));
            strip.AddToClassList("os-grow");
            int c = 0;
            foreach (VisualElement cell in strip.Children())
            {
                int lane = LaneOf(c++);
                bool on = enabled(lane);
                cell.SetEnabled(on);
                cell.SetSelected(lit(lane));
                cell.EnableInClassList("os-lane-free", outlined(lane) && !lit(lane));
            }

            row.Add(strip);
            return row;
        }

        /// <summary>A point 20 m along a road from the junction (the command finds the road again from it).</summary>
        static float3 Towards(EntityManager em, Entity node, float3 at, Entity segment)
        {
            if (!em.Exists(segment) || !em.HasComponent<RoadSegment>(segment))
            {
                return at;
            }

            RoadSegment data = em.GetComponentData<RoadSegment>(segment);
            return at + math.normalizesafe(RoadGeometry.ArmDirection(data.Curve, data.Start == node)) * 20f;
        }

        /// <summary>The junction's vehicle connections as thin strips over the lanes: submesh 0 the others, 1 the picked lane's.</summary>
        void BuildMesh(EntityManager em, Entity node)
        {
            m_HasMesh = false;
            LaneNetworkSingleton lanes = LaneNetworkSystem.Get(em);
            if (lanes?.Nodes == null)
            {
                return;
            }

            int j = System.Array.IndexOf(lanes.Nodes, node);
            if (j < 0 || j >= lanes.Network.Junctions.Length)
            {
                return;
            }

            NetJunction junction = lanes.Network.Junctions[j];
            var vertices = new List<Vector3>();
            var others = new List<int>();
            var picked = new List<int>();
            for (int t = junction.TurnStart; t < junction.TurnStart + junction.TurnCount; t++)
            {
                NetTurn turn = lanes.Network.Turns[t];
                if (turn.Type.IsPedestrian())
                {
                    continue;
                }

                NetLane from = lanes.Network.Lanes[turn.From];
                bool isPicked = m_FromSegment != Entity.Null && from.Index == m_FromLane && lanes.Segments[from.Segment] == m_FromSegment;
                AddCurve(turn.Curve, isPicked ? 0.4f : 0.2f, vertices, isPicked ? picked : others);
            }

            m_Mesh.Clear();
            m_Mesh.SetVertices(vertices);
            m_Mesh.subMeshCount = 2;
            m_Mesh.SetTriangles(others, 0);
            m_Mesh.SetTriangles(picked, 1);
            m_Mesh.RecalculateBounds();
            m_OtherTriangles = others.Count;
            m_PickedTriangles = picked.Count;
            m_HasMesh = vertices.Count > 0;
        }

        static void AddCurve(in Bezier3 curve, float halfWidth, List<Vector3> vertices, List<int> triangles)
        {
            const int steps = 12;
            for (int i = 0; i <= steps; i++)
            {
                float t = i / (float)steps;
                float3 p = curve.Position(t) + new float3(0f, DrawHeight, 0f);
                float3 d = curve.Direction(t);
                float3 right = math.normalizesafe(new float3(d.z, 0f, -d.x)) * halfWidth;
                int at = vertices.Count;
                vertices.Add(p - right);
                vertices.Add(p + right);
                if (i > 0)
                {
                    // Clockwise seen from above, so the faces point up.
                    triangles.Add(at - 2);
                    triangles.Add(at);
                    triangles.Add(at - 1);
                    triangles.Add(at - 1);
                    triangles.Add(at);
                    triangles.Add(at + 1);
                }
            }
        }
    }
}
