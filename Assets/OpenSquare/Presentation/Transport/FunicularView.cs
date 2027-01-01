using OpenSquare.Core;
using OpenSquare.Core.Transit;
using OpenSquare.Presentation.Assets;
using OpenSquare.Presentation.Rendering;
using OpenSquare.Simulation.Transport;
using OpenSquare.Simulation.Underground;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.Presentation.Transport
{
    /// <summary>
    /// Draws the funiculars (<see cref="Funicular"/>): the track and the
    /// passing loop half way (boxes along the line), a station at each end
    /// round the berth where a car stands, and the two cars where the
    /// movement clock puts them, side by side as they pass. Cars and stations
    /// are the type's models (<see cref="FunicularType.CarAsset"/>,
    /// <see cref="FunicularType.StationAsset"/>) tilted to the track, +Z
    /// uphill, origin at rail level; boxes stand in while they load or when
    /// the type has none. A line that bends (#1144) is drawn round its
    /// track's arcs, the passing loop still half way along it. Reads the
    /// simulation only.
    /// </summary>
    public sealed class FunicularView : MonoBehaviour
    {
        static readonly Color TrackColor = new(0.32f, 0.3f, 0.28f);
        static readonly Color StationColor = new(0.78f, 0.74f, 0.66f);
        static readonly Color CarColor = new(0.96f, 0.78f, 0.12f);
        static readonly Color CarRoofColor = new(0.92f, 0.92f, 0.9f);

        static readonly Color StairsColor = new(0.62f, 0.61f, 0.58f);

        Mesh m_Cube;

        // Each line's track round its bends (#1144), read again when the funiculars change; the one being drawn.
        readonly System.Collections.Generic.Dictionary<Entity, FunicularTrack> m_Tracks = new System.Collections.Generic.Dictionary<Entity, FunicularTrack>();
        uint m_TracksVersion = uint.MaxValue;
        World m_TracksWorld;
        FunicularTrack m_Track;

        void Awake()
        {
            m_Cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
        }

        void LateUpdate()
        {
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated)
            {
                return;
            }

            EntityManager em = world.EntityManager;
            using EntityQuery clockQuery = em.CreateEntityQuery(ComponentType.ReadOnly<SimClock>());
            if (!clockQuery.TryGetSingleton(out SimClock clock))
            {
                return;
            }

            if (FunicularLines.Version != m_TracksVersion || world != m_TracksWorld)
            {
                m_Tracks.Clear();
                m_TracksVersion = FunicularLines.Version;
                m_TracksWorld = world;
            }

            foreach ((Entity e, Funicular f) in FunicularLines.All(em))
            {
                FunicularType type = f.TypeInfo;
                if (type == null || f.LengthM <= 0f)
                {
                    continue;
                }

                if (!m_Tracks.TryGetValue(e, out m_Track))
                {
                    m_Tracks[e] = m_Track = FunicularLines.Track(em, e, f);
                }

                DrawTrack(f, type);
                if (m_Track.Graded) DrawBelowGround(em, e, f, type);
                DrawStation(f, type, 0f, -1f);
                DrawStation(f, type, f.LengthM, 1f);
                FunicularState state = FunicularLines.StateAt(em, e, f, clock.Tick);
                DrawCar(f, type, state.CarA, 1f);
                DrawCar(f, type, state.CarB, -1f);
            }
        }

        void Box(Vector3 from, Vector3 to, float width, float height, Color colour, float lift = 0f, float side = 0f)
        {
            Vector3 along = to - from;
            float length = along.magnitude;
            if (length < 0.01f)
            {
                return;
            }

            Quaternion turn = Quaternion.LookRotation(along / length, Vector3.up);
            Vector3 middle = (from + to) * 0.5f + turn * new Vector3(side, lift + height * 0.5f, 0f);
            Matrix4x4 m = Matrix4x4.TRS(middle, turn, new Vector3(width, height, length));
            Graphics.RenderMesh(new RenderParams(CityMaterials.Lit(colour)), m_Cube, 0, m);
        }

        static float LoopLength(FunicularType type) => type.CarLengthM * 2.5f;

        /// <summary>How far to one side a car runs here: out on its own track of the passing loop, back to the middle beyond it.</summary>
        static float LoopOffset(in Funicular f, FunicularType type, float along)
        {
            float half = LoopLength(type) * 0.5f + type.CarLengthM;
            float d = math.abs(along - f.LengthM * 0.5f);
            float gap = Funiculars.LoopSpacing(type);
            return d >= half ? 0f : gap * 0.5f * math.smoothstep(half, half - type.CarLengthM, d);
        }

        void DrawTrack(in Funicular f, FunicularType type)
        {
            // Round a bend in short pieces, so the track follows its arc.
            float step = m_Track != null && m_Track.Count > 2 ? 3f : Funiculars.SampleStepM;
            int steps = math.max(1, (int)math.ceil(f.LengthM / step));
            float width = type.GaugeMm / 1000f + 0.4f;
            Vector3 last = FunicularLines.PointAlong(f, m_Track, 0f);
            for (int i = 1; i <= steps; i++)
            {
                float s = f.LengthM * i / steps;
                Vector3 p = FunicularLines.PointAlong(f, m_Track, s);
                float mid = f.LengthM * (i - 0.5f) / steps;
                float offset = LoopOffset(f, type, mid);
                if (offset > 0f)
                {
                    Box(last, p, width, 0.15f, TrackColor, 0f, offset);
                    Box(last, p, width, 0.15f, TrackColor, 0f, -offset);
                }
                else
                {
                    Box(last, p, width, 0.15f, TrackColor);
                }

                last = p;
            }
        }

        /// <summary>
        /// The stairs beside the track in its tunnels, and over a station below ground the small building its stairs and
        /// lift come up in (#1679). The bore itself is the tunnel view's.
        /// </summary>
        void DrawBelowGround(EntityManager em, Entity e, in Funicular f, FunicularType type)
        {
            if (em.HasBuffer<LineTunnel>(e))
            {
                float side = Funiculars.CarWidth(type) * 0.5f + 0.55f;
                foreach (LineTunnel t in em.GetBuffer<LineTunnel>(e, true))
                {
                    if (t.Wide) continue; // the loop's second track and the platforms take their place
                    float a = m_Track.AlongAt(t.From), b = m_Track.AlongAt(t.To);
                    int steps = math.max(1, (int)math.ceil((b - a) / 6f));
                    Vector3 last = FunicularLines.PointAlong(f, m_Track, a);
                    for (int i = 1; i <= steps; i++)
                    {
                        Vector3 p = FunicularLines.PointAlong(f, m_Track, math.lerp(a, b, i / (float)steps));
                        Box(last, p, 0.7f, 0.12f, StairsColor, 0f, side);
                        last = p;
                    }
                }
            }

            DrawEntrance(f.Bottom);
            DrawEntrance(f.Top);
        }

        void DrawEntrance(float3 station)
        {
            if (!Core.Terrain.MapSession.HasMap) return;
            float ground = Core.Terrain.MapSession.GroundHeight(station.x, station.z);
            if (ground - station.y < FunicularTunnels.BuriedFrom) return;
            var at = new Vector3(station.x, ground, station.z);
            Vector3 half = Vector3.forward * 3f;
            Box(at - half, at + half, 5f, 3.4f, StationColor);
            Box(at - half * 1.15f, at + half * 1.15f, 5.8f, 0.3f, TrackColor, 3.4f);
        }

        void DrawStation(in Funicular f, FunicularType type, float along, float outward)
        {
            // The station's model round the berth, where a car stands: the car's length in from the end.
            if (type.StationAsset != null)
            {
                float berth = math.clamp(along - outward * type.CarLengthM * 0.5f, 0f, f.LengthM);
                if (DrawModel(type.StationAsset, f, berth, type.CarLengthM, 0f))
                {
                    return;
                }
            }

            // A platform shelter round the car's berth, reaching past the end of the track.
            float reach = type.CarLengthM * 1.4f;
            Vector3 end = FunicularLines.PointAlong(f, m_Track, along);
            Vector3 inner = FunicularLines.PointAlong(f, m_Track, math.clamp(along - outward * type.CarLengthM, 0f, f.LengthM));
            Vector3 dir = (end - inner).normalized;
            if (dir.sqrMagnitude < 0.5f)
            {
                return;
            }

            dir.y = 0f;
            dir.Normalize();
            Vector3 outer = end + dir * (reach - type.CarLengthM);
            Box(inner, outer, type.Street ? 5f : 8f, 0.3f, StationColor);
            Box(inner, outer, type.Street ? 5f : 8f, 0.2f, StationColor, 3.6f);
        }

        /// <summary>
        /// Queues a model on the track: its origin on the chord of the
        /// <paramref name="span"/> metres of track round <paramref name="along"/>
        /// (moved <paramref name="side"/> metres across), its +Z up that chord.
        /// False while it is not loaded, or where the track is too short.
        /// </summary>
        bool DrawModel(string fullId, in Funicular f, float along, float span, float side)
        {
            float a = math.clamp(along - span * 0.5f, 0f, f.LengthM);
            float b = math.clamp(along + span * 0.5f, 0f, f.LengthM);
            Vector3 from = FunicularLines.PointAlong(f, m_Track, a);
            Vector3 to = FunicularLines.PointAlong(f, m_Track, b);
            Vector3 chord = to - from;
            if (chord.sqrMagnitude < 0.25f)
            {
                return false;
            }

            Quaternion turn = Quaternion.LookRotation(chord.normalized, Vector3.up);
            Vector3 middle = (from + to) * 0.5f + turn * new Vector3(side, 0f, 0f);
            return AssetModels.TryGet(fullId, out AssetModel model) && AssetModels.Draw(model.Asset.Key, Matrix4x4.TRS(middle, turn, Vector3.one));
        }

        void DrawCar(in Funicular f, FunicularType type, float along, float side)
        {
            float half = type.CarLengthM * 0.5f;
            float a = math.clamp(along - half, 0f, f.LengthM);
            float b = math.clamp(along + half, 0f, f.LengthM);
            if (b - a < type.CarLengthM * 0.5f)
            {
                return;
            }

            Vector3 from = FunicularLines.PointAlong(f, m_Track, a);
            Vector3 to = FunicularLines.PointAlong(f, m_Track, b);
            float offset = side * LoopOffset(f, type, along);
            if (type.CarAsset != null && DrawModel(type.CarAsset, f, along, type.CarLengthM, offset))
            {
                return;
            }

            float width = type.Street ? 2.1f : 2.6f;
            Box(from, to, width, 2.6f, CarColor, 0.35f, offset);
            Box(from, to, width * 0.95f, 0.25f, CarRoofColor, 2.95f, offset);
        }
    }
}
