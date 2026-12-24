using System;
using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Routing;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Zoning;
using OpenSquare.Presentation.Rendering;
using OpenSquare.Presentation.Transport;
using OpenSquare.Presentation.Utilities;
using OpenSquare.Simulation.Transport;
using OpenSquare.Simulation.Zoning;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;

namespace OpenSquare.Presentation.Tools
{
    /// <summary>
    /// The journey planner (issue #717): click where the trip starts, click
    /// where it ends, and see how a resident would go now: the card
    /// (<c>JourneyPlannerCard</c>) lists every way with its time, money and the
    /// share of residents who would take it, and the way picked there, or the
    /// likeliest, is drawn on the map. The answer is
    /// <see cref="TransitDemandSystem.QuoteTrip"/>, the very quote residents
    /// choose by, asked again every few seconds while the city runs. It changes
    /// nothing, so it sends no commands.
    /// </summary>
    public sealed class JourneyPlannerTool : MonoBehaviour
    {
        /// <summary>Real seconds between asking again: traffic, waits and weather change.</summary>
        const float AskAgainSeconds = 5f;

        /// <summary>Dots a walk is drawn with at most.</summary>
        const int MostDots = 1200;

        const int WalkBucket = 0, BikeBucket = 1, DriveBucket = 2, EndBucket = 3;

        public bool Armed { get; private set; }

        /// <summary>Where the trip starts and ends; null until clicked.</summary>
        public float3? From { get; private set; }
        public float3? To { get; private set; }

        /// <summary>The traveller has a car, a bike of their own. Set by the card.</summary>
        public bool HasCar { get; private set; } = true;
        public bool HasBike { get; private set; } = true;

        /// <summary>How the trip could be made, or null.</summary>
        public QuotedTrip Quote { get; private set; }

        /// <summary>The way the card points at; null draws the likeliest.</summary>
        public TripMode? Highlight { get; private set; }

        /// <summary>Raised when the points, the traveller or the quote change.</summary>
        public event Action Changed;

        /// <summary>The building a ray meets before the ground, or none: the interface's own picking, as a click for its card.</summary>
        public Func<EntityManager, Ray, float, Entity> PickBuilding;

        Mesh m_Mesh;
        readonly List<Material> m_Materials = new List<Material>();
        Vector2 m_RightPress;
        float m_AskedAt;
        bool m_Redraw;
        float m_Thickness;

        void Awake()
        {
            m_Mesh = new Mesh { name = "Journey planner" };
            m_Mesh.MarkDynamic();
        }

        void OnDestroy() => Destroy(m_Mesh);

        void OnEnable()
        {
            ToolCoordinator.Activated += OnToolActivated;
            EscLadder.Join(this, EscRung.Tool, StepBack);   // Esc (#465)
        }

        void OnDisable()
        {
            EscLadder.Leave(this);
            ToolCoordinator.Activated -= OnToolActivated;
            Arm(false);
        }

        void OnToolActivated(object tool)
        {
            if (tool != (object)this) Arm(false);
        }

        public void Arm(bool on)
        {
            if (Armed == on && !on) return;
            Armed = on;
            Clear();
            if (on) ToolCoordinator.Activate(this);
        }

        /// <summary>Starts over.</summary>
        public void Clear()
        {
            From = To = null;
            Quote = null;
            Highlight = null;
            m_Redraw = true;
            Changed?.Invoke();
        }

        /// <summary>The next point of the trip; a third starts another.</summary>
        public void AddPoint(float3 at)
        {
            if (To.HasValue) Clear();
            if (!From.HasValue) From = at;
            else To = at;
            Ask();
        }

        /// <summary>Plans a trip at once.</summary>
        public void Plan(float3 from, float3 to)
        {
            From = from;
            To = to;
            Highlight = null;
            Ask();
        }

        public void SetTraveller(bool hasCar, bool hasBike)
        {
            if (hasCar == HasCar && hasBike == HasBike) return;
            HasCar = hasCar;
            HasBike = hasBike;
            Ask();
        }

        /// <summary>Draws one way instead of the likeliest; null goes back.</summary>
        public void Point(TripMode? mode)
        {
            if (Highlight == mode) return;
            Highlight = mode;
            m_Redraw = true;
        }

        /// <summary>The way drawn: the one pointed at if it is to be had, else the one most residents would take; null for none.</summary>
        public TripMode? Drawn
        {
            get
            {
                if (Quote == null) return null;
                TripMode? likeliest = null;
                float most = -1f;
                foreach (JourneyRow row in Quote.Rows)
                {
                    if (!row.Available) continue;
                    if (row.Mode == Highlight) return row.Mode;
                    if (row.Share <= most) continue;
                    most = row.Share;
                    likeliest = row.Mode;
                }

                return likeliest;
            }
        }

        /// <summary>Asks how the trip could be made now.</summary>
        void Ask()
        {
            m_AskedAt = Time.realtimeSinceStartup;
            Quote = null;
            World world = World.DefaultGameObjectInjectionWorld;
            if (From.HasValue && To.HasValue && world != null && world.IsCreated)
            {
                Quote = world.GetExistingSystemManaged<TransitDemandSystem>()?.QuoteTrip(From.Value, To.Value, Traveller.Commuter(HasCar, HasBike), ways: true);
            }

            m_Redraw = true;
            Changed?.Invoke();
        }

        /// <summary>Esc (the ladder, #465): the points go, then the tool.</summary>
        bool StepBack()
        {
            if (!Armed || !MapSession.HasMap) return false;
            if (From.HasValue) Clear();
            else Arm(false);
            return true;
        }

        void Update()
        {
            if (!Armed || !MapSession.HasMap) return;
            if (To.HasValue && Highlight == null && Time.realtimeSinceStartup - m_AskedAt > AskAgainSeconds) Ask();
            Mouse mouse = Mouse.current;
            Camera camera = Camera.main;
            if (mouse == null || camera == null) return;
            Vector2 pointer = mouse.position.ReadValue();

            // Right click takes the last point back; a camera-rotate drag does not.
            if (mouse.rightButton.wasPressedThisFrame) m_RightPress = pointer;
            if (mouse.rightButton.wasReleasedThisFrame && (pointer - m_RightPress).sqrMagnitude < 25f && !ToolCoordinator.IsOverPanel(pointer))
            {
                if (!From.HasValue)
                {
                    Arm(false);
                    return;
                }

                if (To.HasValue)
                {
                    To = null;
                    Highlight = null;
                    Ask();
                }
                else
                {
                    Clear();
                }
            }

            if (!mouse.leftButton.wasPressedThisFrame || ToolCoordinator.IsOverPanel(pointer)) return;
            Ray ray = camera.ScreenPointToRay(pointer);
            if (MapSession.Current.Raycast(ray.origin, ray.direction, camera.farClipPlane, out float3 hit)) AddPoint(PlaceAt(ray, hit));
        }

        /// <summary>A building clicked is its middle, where its residents' trips start; else the ground.</summary>
        float3 PlaceAt(Ray ray, float3 ground)
        {
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated) return ground;
            EntityManager em = world.EntityManager;
            Entity building = PickBuilding?.Invoke(em, ray, math.distance((float3)ray.origin, ground)) ?? Entity.Null;
            if (building == Entity.Null) building = HeritageProtection.BuildingAt(em, ground.xz);
            if (building == Entity.Null) return ground;
            Building b = em.GetComponentData<Building>(building);
            return new float3(b.Footprint.Centre.x, b.GroundLevel, b.Footprint.Centre.y);
        }

        /// <summary>What to do, translated.</summary>
        public string Hint()
        {
            if (!Armed) return null;
            if (!From.HasValue) return Translations.T("Click where the trip starts: a building or a place.");
            return !To.HasValue
                ? Translations.T("Click where it ends. Right click takes the start back.")
                : Translations.T("Point at a way to see it on the map. Click for another trip; right click takes the end back.");
        }

        // ---------------------------------------------------------------- drawing

        void LateUpdate()
        {
            if (!Armed || !From.HasValue) return;
            Camera camera = Camera.main;
            if (camera == null || !MapSession.HasMap) return;

            // A visible width however far the camera is; drawn again only when that changes enough to see.
            float3 middle = To.HasValue ? (From.Value + To.Value) * 0.5f : From.Value;
            float thickness = math.max(0.5f, math.distance((float3)camera.transform.position, middle) * 0.0018f);
            if (m_Redraw || math.abs(thickness - m_Thickness) > 0.15f * m_Thickness)
            {
                m_Redraw = false;
                m_Thickness = thickness;
                BuildMesh();
            }

            for (int i = 0; i < m_Materials.Count; i++)
            {
                if (m_Mesh.GetSubMesh(i).indexCount == 0) continue;
                var rp = new RenderParams(m_Materials[i]) { shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off };
                Graphics.RenderMesh(rp, m_Mesh, i, Matrix4x4.identity);
            }
        }

        void BuildMesh()
        {
            m_Materials.Clear();
            m_Materials.Add(ViewColours.Unlit(ViewTone.Mark));
            m_Materials.Add(ViewColours.Unlit(ViewTone.Good));
            m_Materials.Add(ViewColours.Unlit(ViewTone.Neutral));
            m_Materials.Add(ViewColours.Unlit(ViewTone.Mark));

            List<DrawnWay> ways = null;
            if (Drawn is TripMode mode) Quote.Ways?.TryGetValue(mode, out ways);
            var buckets = new Dictionary<int, int>();
            if (ways != null)
            {
                World world = World.DefaultGameObjectInjectionWorld;
                Dictionary<int, LineLook> looks = null;
                foreach (DrawnWay way in ways)
                {
                    if (way.Kind != WayKind.Ride || buckets.ContainsKey(way.Line)) continue;
                    looks ??= TransitLineLooks.All(world.EntityManager);
                    int colour = looks.TryGetValue(way.Line, out LineLook look) ? look.Colour : LineColours.ByNumber(way.Line);
                    buckets[way.Line] = m_Materials.Count;
                    m_Materials.Add(CityMaterials.Unlit(ViewColours.Of(Rgb.Hex(colour))));
                }
            }

            var builder = new UtilityMeshBuilder(m_Materials.Count);
            if (ways != null)
            {
                foreach (DrawnWay way in ways)
                {
                    if (way.Kind == WayKind.Walk) Dots(builder, way.Points);
                    else Ribbon(builder, way.Kind == WayKind.Ride ? buckets[way.Line] : way.Kind == WayKind.Bike ? BikeBucket : DriveBucket, way.Points, way.Kind == WayKind.Ride ? 1.6f : 1f);
                }
            }

            builder.AddDisc(EndBucket, From.Value, m_Thickness * 4f, 1.6f);
            if (To.HasValue)
            {
                builder.AddRing(EndBucket, To.Value.xz, math.max(1.5f, m_Thickness * 4f), m_Thickness, 1.6f);
                builder.AddDisc(EndBucket, To.Value, m_Thickness * 1.8f, 1.6f);
            }

            builder.ToMesh(m_Mesh);
        }

        /// <summary>Along the ground, or along a deck where the way is on one.</summary>
        void Ribbon(UtilityMeshBuilder builder, int bucket, List<float3> points, float width)
        {
            const float lift = 1.3f;
            for (int i = 1; i < points.Count; i++)
            {
                float3 a = points[i - 1], b = points[i];
                bool deck = a.y > MapSession.GroundHeight(a.x, a.z) + 2f && b.y > MapSession.GroundHeight(b.x, b.z) + 2f;
                if (deck) builder.AddSpan(bucket, a + new float3(0f, lift, 0f), b + new float3(0f, lift, 0f), m_Thickness * width, false);
                else builder.AddRibbon(bucket, a, b, m_Thickness * width, lift);
            }
        }

        void Dots(UtilityMeshBuilder builder, List<float3> points)
        {
            float length = 0f;
            for (int i = 1; i < points.Count; i++) length += math.distance(points[i - 1].xz, points[i].xz);
            float step = math.max(m_Thickness * 5f, length / MostDots), next = 0f, done = 0f;
            for (int i = 1; i < points.Count; i++)
            {
                float piece = math.distance(points[i - 1].xz, points[i].xz);
                for (; piece > 0f && next <= done + piece; next += step)
                {
                    builder.AddDisc(WalkBucket, math.lerp(points[i - 1], points[i], (next - done) / piece), m_Thickness * 1.4f, 1.2f);
                }

                done += piece;
            }
        }
    }
}
