using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Air;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Presentation.Assets;
using OpenSquare.Presentation.Rendering;
using OpenSquare.Presentation.Terrain;
using OpenSquare.Presentation.Utilities;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.Presentation.Transport
{
    /// <summary>
    /// Draws the seaplane bases (issue #1437, <see cref="SeaplaneSystem"/>): the buoys of the
    /// waterlanes, taxi channels and turning basins, the floating berths and fuel docks, all
    /// riding the tide where the water is tidal, the ramps, and the buildings on the shore by
    /// their models; parts still being built are laid out in yellow. A line's craft lies at a
    /// berth of each of its bases between flights and flies its timetable
    /// (<see cref="HeliFlights.InAir"/>) from waterlane to waterlane. Reads the simulation only.
    /// </summary>
    public sealed class SeaplaneView : MonoBehaviour
    {
        const int LaneBuoy = 0, ChannelBuoy = 1, Dock = 2, Concrete = 3, Works = 4, Buckets = 5;

        /// <summary>How far a seaplane noses up in the climb and down in the descent, degrees.</summary>
        const float ClimbPitch = 6f, DescentPitch = 3f;

        /// <summary>How much of the depth a craft needs its floats or hull lie in the water: its model stands on its keel.</summary>
        const float DraughtShare = 0.25f;

        /// <summary>What floats on tidal water is built at mean sea level and moved with the tide; the rest stands still.</summary>
        readonly UtilityMeshBuilder m_Tidal = new UtilityMeshBuilder(Buckets), m_Still = new UtilityMeshBuilder(Buckets);
        Mesh m_TidalMesh, m_StillMesh;
        Material[] m_Materials;
        readonly List<(string model, float2 at, float yaw)> m_Buildings = new List<(string, float2, float)>();
        readonly List<(float x, float z)> m_Buoys = new List<(float, float)>();
        readonly List<HeliInAir> m_InAir = new List<HeliInAir>();
        readonly Dictionary<int, int> m_BerthsTaken = new Dictionary<int, int>();
        uint m_Revision = uint.MaxValue, m_Terrain = uint.MaxValue;
        long m_Day = long.MinValue;
        World m_World;
        EntityQuery m_Clock;

        void Awake()
        {
            m_TidalMesh = new Mesh { name = "Seaplane bases, tidal" };
            m_StillMesh = new Mesh { name = "Seaplane bases" };
            m_Materials = new[]
            {
                CityMaterials.Lit(new Color(0.95f, 0.42f, 0.1f)), CityMaterials.Lit(new Color(0.92f, 0.8f, 0.2f)), CityMaterials.Lit(new Color(0.5f, 0.44f, 0.36f)),
                CityMaterials.Lit(new Color(0.62f, 0.62f, 0.6f)), ViewColours.Unlit(ViewTone.Mark),
            };
        }

        void OnDestroy()
        {
            Destroy(m_TidalMesh);
            Destroy(m_StillMesh);
        }

        /// <summary>The water's surface with no tide (the ground where there is none), and whether it is tidal.</summary>
        static float SurfaceAt(float x, float z, out bool tidal)
        {
            TerrainMap map = MapSession.Current;
            float surface = map.WaterSurfaceAt(new float2(x, z));
            tidal = map.Definition.IsTidal(surface);
            return float.IsNaN(surface) ? map.HeightAt(new float2(x, z)) : tidal ? map.Definition.SeaLevel : surface;
        }

        /// <summary>The height a craft on the water rides at now.</summary>
        static float WaterNow(float x, float z)
        {
            float surface = SurfaceAt(x, z, out bool tidal);
            return tidal ? TideClock.SeaLevelNow(MapSession.Current.Definition) : surface;
        }

        void LateUpdate()
        {
            World world = World.DefaultGameObjectInjectionWorld;
            SeaplaneSystem system = SeaplaneSystem.Of(world);
            if (system == null || !MapSession.HasMap) return;
            if (world != m_World)
            {
                m_World = world;
                m_Clock = world.EntityManager.CreateEntityQuery(typeof(SimClock));
                m_Revision = uint.MaxValue;
            }

            if (system.Book.Count == 0 || !m_Clock.TryGetSingleton(out SimClock clock)) return;
            uint terrain = MapSession.Current.DeltaRevision;
            if (system.Book.Revision != m_Revision || terrain != m_Terrain || clock.DayNumber != m_Day)
            {
                m_Revision = system.Book.Revision;
                m_Terrain = terrain;
                m_Day = clock.DayNumber;
                Rebuild(system.Book);
            }

            MapDefinition map = MapSession.Current.Definition;
            Draw(m_TidalMesh, Matrix4x4.Translate(new Vector3(0f, TideClock.SeaLevelNow(map) - map.SeaLevel, 0f)));
            Draw(m_StillMesh, Matrix4x4.identity);
            foreach ((string model, float2 at, float yaw) in m_Buildings)
            {
                AssetModels.Draw(model, new Vector3(at.x, MapSession.GroundHeight(at.x, at.y), at.y), yaw);
            }

            DrawCraft(system, clock);
        }

        void Draw(Mesh mesh, Matrix4x4 at)
        {
            for (int i = 0; i < m_Materials.Length && i < mesh.subMeshCount; i++)
            {
                if (mesh.GetSubMesh(i).indexCount > 0) Graphics.RenderMesh(new RenderParams(m_Materials[i]), mesh, i, at);
            }
        }

        // ---------- The parts ----------

        void Rebuild(SeaplaneBook book)
        {
            m_Tidal.Clear();
            m_Still.Clear();
            m_Buildings.Clear();
            foreach (SeaplaneBase b in book.Bases)
            {
                foreach (AirportPart p in b.Plan.Parts)
                {
                    if (p.Points.Count > 0) Part(p, p.OpensDay > m_Day);
                }
            }

            m_Tidal.ToMesh(m_TidalMesh);
            m_Still.ToMesh(m_StillMesh);
        }

        void Part(AirportPart p, bool works)
        {
            var at = new float2(p.Points[0].x, p.Points[0].z);
            float yaw = math.radians(p.HeadingDeg);
            switch (p.Kind)
            {
                case AirportPartKind.Waterlane:
                case AirportPartKind.TaxiChannel:
                case AirportPartKind.TurningBasin:
                {
                    m_Buoys.Clear();
                    SeaplaneMarks.Buoys(p, m_Buoys);
                    int bucket = works ? Works : p.Kind == AirportPartKind.Waterlane ? LaneBuoy : ChannelBuoy;
                    foreach ((float x, float z) in m_Buoys) Box(bucket, new float2(x, z), 0f, -0.4f, new float3(1.2f, 1.6f, 1.2f));
                    break;
                }

                case AirportPartKind.FloatingBerth:
                {
                    // A finger along one float and a head behind the tail: the plane lies nose out.
                    float length = SeaplanePartCatalog.BerthLengthM(p.Value > 0 ? p.Value : SeaplanePartCatalog.DefaultBerthSpanM);
                    int bucket = works ? Works : Dock;
                    Box(bucket, at + Turned(yaw, 4f, 0f), yaw, -0.3f, new float3(2f, 0.9f, length));
                    Box(bucket, at + Turned(yaw, 0f, -length * 0.5f - 1.2f), yaw, -0.3f, new float3(10f, 0.9f, 2.4f));
                    break;
                }

                case AirportPartKind.FuelDock:
                {
                    Box(works ? Works : Dock, at, yaw, -0.3f, new float3(30f, 0.9f, 10f));
                    Box(works ? Works : Concrete, at + Turned(yaw, -9f, -2f), yaw, 0.6f, new float3(4f, 2.8f, 3f));
                    for (int i = 0; i < math.clamp(p.Count, 1, 3); i++) Box(works ? Works : LaneBuoy, at + Turned(yaw, i * 6f - 1f, 3f), yaw, 0.6f, new float3(0.7f, 1.6f, 0.5f));
                    break;
                }

                case AirportPartKind.Ramp:
                {
                    if (p.Points.Count < 2) return;
                    var toe = new float2(p.Points[1].x, p.Points[1].z);
                    float ya = MapSession.GroundHeight(at.x, at.y), yb = MapSession.GroundHeight(toe.x, toe.y);
                    m_Still.AddSpan(works ? Works : Concrete, new float3(at.x, ya + 0.15f, at.y), new float3(toe.x, yb + 0.15f, toe.y), (p.WidthM > 0f ? p.WidthM : 12f) * 0.5f, false);
                    break;
                }

                default:
                {
                    string model = AirportPartCatalog.DefaultAsset(p.Kind, p);
                    (float sx, float sz) = AirportPartCatalog.Size(p);
                    if (works || string.IsNullOrEmpty(model)) m_Still.AddBoxAt(works ? Works : Concrete, new float3(at.x, 0f, at.y), MapSession.GroundHeight(at.x, at.y), yaw, new float3(sx, works ? 0.4f : 4f, sz));
                    else m_Buildings.Add((model, at, p.HeadingDeg));
                    break;
                }
            }
        }

        /// <summary>An offset to the right of and along a heading, turned to the map.</summary>
        static float2 Turned(float yaw, float right, float along) =>
            new float2(math.cos(yaw), -math.sin(yaw)) * right + new float2(math.sin(yaw), math.cos(yaw)) * along;

        /// <summary>A floating box, its base <paramref name="over"/> the water.</summary>
        void Box(int bucket, float2 at, float yaw, float over, float3 size)
        {
            float surface = SurfaceAt(at.x, at.y, out bool tidal);
            (tidal ? m_Tidal : m_Still).AddBoxAt(bucket, new float3(at.x, 0f, at.y), surface + over, yaw, size);
        }

        // ---------- The craft ----------

        void DrawCraft(SeaplaneSystem system, in SimClock clock)
        {
            if (system.Lines.Count == 0) return;
            double minute = (clock.CalendarMs - GameCalendar.FloorDiv(clock.CalendarMs, GameCalendar.MsPerDay) * GameCalendar.MsPerDay) / 60_000.0;
            ModelPose pose = ModelPose.Standing(clock);
            SeaplaneRules rules = SeaplaneRules.Current;
            m_BerthsTaken.Clear();
            foreach (SeaplaneLine line in system.Lines.Lines)
            {
                SeaplaneBase from = system.Book.Find(line.FromBase), to = system.Book.Find(line.ToBase);
                SeaplaneServiceType type = TransportContent.Current.SeaplaneServices.Find(line.TypeId);
                CatalogAsset model = type != null ? AssetCatalog.Current?.Find(type.VehicleAsset) : null;
                if (from == null || to == null || model == null) continue;
                m_InAir.Clear();
                HeliRoute route = null;
                if (line.Flying)
                {
                    route = SeaplaneSystem.RouteOf(m_World, new SeaplaneStop(from).Pad, new SeaplaneStop(to).Pad);
                    HeliFlights.InAir(type.ToShuttle(from.NightOps && to.NightOps, rules.DayOpenMinute, rules.DayCloseMinute), route.Km, minute, m_InAir);
                }

                if (m_InAir.Count == 0 || !route.Ok || route.Points.Count < 2)
                {
                    // Between flights the line's two craft lie at their berths.
                    Moor(from, model, type, pose);
                    Moor(to, model, type, pose);
                    continue;
                }

                // From waterlane to waterlane: the route's own ends are the bases' middles.
                float2 a = Lane(from), b = Lane(to);
                float sunk = Draught(type);
                (float x, float z) first = route.Points[0], last = route.Points[route.Points.Count - 1];
                float2 shiftA = a - new float2(first.x, first.z), shiftB = b - new float2(last.x, last.z);
                foreach (HeliInAir f in m_InAir)
                {
                    float s = f.Outbound ? (float)f.Share : 1f - (float)f.Share;
                    (float x, float z, float heading) = route.At(s);
                    float2 at = new float2(x, z) + math.lerp(shiftA, shiftB, s);
                    float y = math.max(math.lerp(WaterNow(a.x, a.y), WaterNow(b.x, b.y), s) - sunk + f.Lift, SurfaceAt(at.x, at.y, out _) - sunk + f.Lift * 0.5f);
                    float pitch = f.Share < HeliFlights.ClimbShare ? -ClimbPitch : f.Share > 1.0 - HeliFlights.ClimbShare ? DescentPitch : 0f;
                    AssetModels.Draw(model.Key, Matrix4x4.TRS(new Vector3(at.x, y, at.y), Quaternion.Euler(pitch, math.degrees(heading) + (f.Outbound ? 0f : 180f), 0f), Vector3.one), pose);
                }
            }
        }

        static float Draught(SeaplaneServiceType type) => (float)SeaplaneSystem.NeedsOf(type).MinDepthM * DraughtShare;

        /// <summary>The middle of the base's longest waterlane, or of the base.</summary>
        static float2 Lane(SeaplaneBase b)
        {
            AirportPart lane = SeaplaneAirspace.LongestLane(b);
            if (lane == null) return new float2(b.Middle.x, b.Middle.z);
            AirportRunway rw = SeaplaneAirspace.RunwayOf(lane);
            return new float2(rw.CentreX, rw.CentreZ);
        }

        /// <summary>Draws a craft at the base's next free berth its wings fit.</summary>
        void Moor(SeaplaneBase b, CatalogAsset model, SeaplaneServiceType type, in ModelPose pose)
        {
            m_BerthsTaken.TryGetValue(b.Id, out int taken);
            double span = SeaplaneSystem.NeedsOf(type).SpanM;
            int i = 0;
            foreach (AirportPart berth in b.Plan.Of(AirportPartKind.FloatingBerth))
            {
                if (i++ < taken) continue;
                taken = i;
                if ((berth.Value > 0 ? berth.Value : SeaplanePartCatalog.DefaultBerthSpanM) < span || berth.OpensDay > m_Day) continue;
                (float x, float z) = berth.Points[0];
                AssetModels.Draw(model.Key, new Vector3(x, WaterNow(x, z) - Draught(type), z), berth.HeadingDeg, pose);
                break;
            }

            m_BerthsTaken[b.Id] = taken;
        }
    }
}
