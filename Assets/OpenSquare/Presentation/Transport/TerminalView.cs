using System;
using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Air;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Presentation.Assets;
using OpenSquare.Presentation.Rendering;
using OpenSquare.Presentation.Tools;
using OpenSquare.Presentation.Traffic;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.Presentation.Transport
{
    /// <summary>
    /// The inside of the airports' terminals (issue #1450) and the passengers
    /// on foot between the kerb and the planes (issue #1451; docs/AVIATION.md
    /// "Inside the terminal"). The inside view (<see cref="Floors"/>, on by
    /// itself while the processors tool is in hand) draws the halls,
    /// satellites, piers and connectors as open floors with their processors
    /// (<see cref="TerminalBlocks"/>) in place of their models; passengers in
    /// the buildings are drawn in it only, those outdoors always. A thin
    /// view: the layout and the walks are Core's. To keep the cost of a big
    /// terminal low, a flight's walks are worked out once, for planes near the
    /// camera only and a few a frame, and at most <see cref="MaxWalkers"/> people are
    /// drawn, spread over the flights. Reads the simulation only.
    /// </summary>
    public sealed class TerminalView : MonoBehaviour
    {
        /// <summary>How far from the camera a flight's passengers are drawn, metres; the most drawn in all; the most flights whose walks are worked out in a frame.</summary>
        const float WalkDistance = 1200f;
        const int MaxWalkers = 600, NewFlights = 3;

        /// <summary>The floors the player shows of the terminals' inside: 0 off, 1 the ground floor, up to <see cref="TerminalBlocks.MaxFloors"/>.</summary>
        public static int Floors { get; set; }

        /// <summary>The floors shown now: the player's, or every floor while the processors tool is in hand.</summary>
        public static int Shown { get; private set; }

        /// <summary>Whether the airports' own view leaves an open part's model out because this one draws its inside.</summary>
        public static bool Hides(Airport airport, AirportPart part) => Shown > 0 && TerminalBlocks.Replaces(airport, part);

        sealed class Flight
        {
            public uint Revision;
            public long Day;
            public int Stand;
            public uint TypeKey;
            public double Minutes;
            public List<TerminalWalker> Walkers;
        }

        readonly Dictionary<int, TerminalScene> m_Scenes = new Dictionary<int, TerminalScene>();
        readonly Dictionary<int, Flight> m_Flights = new Dictionary<int, Flight>();
        readonly HashSet<int> m_Seen = new HashSet<int>();
        readonly List<int> m_Gone = new List<int>();
        readonly List<WalkerPose> m_Poses = new List<WalkerPose>();
        readonly List<(Flight flight, double minute)> m_Near = new List<(Flight, double)>();
        readonly List<Matrix4x4>[] m_Blocks = new List<Matrix4x4>[Enum.GetValues(typeof(TerminalBlockKind)).Length];
        readonly List<Matrix4x4> m_Cars = new List<Matrix4x4>();
        readonly Matrix4x4[] m_Buffer = new Matrix4x4[1023];
        AirportBook m_Book;
        TerrainMap m_Map;
        uint m_Revision, m_Terrain;
        long m_Day;
        int m_BlocksFor = -1;
        CatalogAsset[] m_People = Array.Empty<CatalogAsset>();
        int m_PeopleFor = -1;
        PathTool m_Tool;
        Mesh m_Cube;
        World m_World;
        EntityQuery m_Clock;

        void Awake()
        {
            m_Cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            for (int i = 0; i < m_Blocks.Length; i++) m_Blocks[i] = new List<Matrix4x4>();
        }

        void OnDestroy() => Shown = 0;

        /// <summary>A block's colour: the gates and processors are told apart by the palette's series (colour-blind safe), the building itself is plain.</summary>
        static Color ColorOf(TerminalBlockKind kind) => kind switch
        {
            TerminalBlockKind.CheckIn => ViewColours.Of(ColourPalettes.Series(0)),
            TerminalBlockKind.BagDrop => ViewColours.Of(ColourPalettes.Series(1)),
            TerminalBlockKind.Security => ViewColours.Of(ColourPalettes.Series(2)),
            TerminalBlockKind.Passport => ViewColours.Of(ColourPalettes.Series(3)),
            TerminalBlockKind.Reclaim => ViewColours.Of(ColourPalettes.Series(4)),
            TerminalBlockKind.Shops => ViewColours.Of(ColourPalettes.Series(5)),
            TerminalBlockKind.Gate => ViewColours.Of(ColourPalettes.Series(6)),
            TerminalBlockKind.Wall => new Color(0.88f, 0.89f, 0.9f),
            TerminalBlockKind.Track => new Color(0.4f, 0.4f, 0.42f),
            _ => new Color(0.72f, 0.7f, 0.66f),
        };

        static readonly Color CarColor = new(0.93f, 0.93f, 0.95f);

        void LateUpdate()
        {
            World world = World.DefaultGameObjectInjectionWorld;
            AirportBook book = AirportSystem.Of(world)?.Book;
            if (book == null || !MapSession.HasMap)
            {
                Shown = 0;
                return;
            }

            if (m_Tool == null) m_Tool = FindAnyObjectByType<PathTool>();
            Shown = Floors > 0 ? math.min(Floors, TerminalBlocks.MaxFloors) : m_Tool != null && m_Tool.Is("transport.airport.processors") ? TerminalBlocks.MaxFloors : 0;
            uint terrain = MapSession.Current?.DeltaRevision ?? 0;
            if (book != m_Book || book.Revision != m_Revision || book.Day != m_Day || MapSession.Current != m_Map)
            {
                m_Book = book;
                m_Revision = book.Revision;
                m_Day = book.Day;
                m_Map = MapSession.Current;
                m_Scenes.Clear();
                m_BlocksFor = -1;
            }

            if (m_BlocksFor != Shown || m_Terrain != terrain)
            {
                m_BlocksFor = Shown;
                m_Terrain = terrain;
                PlaceBlocks(book);
            }

            if (Shown > 0)
            {
                for (int i = 0; i < m_Blocks.Length; i++) Render(m_Blocks[i], ColorOf((TerminalBlockKind)i));
                DrawCars(world, book);
            }

            DrawPeople(book);
        }

        TerminalScene SceneOf(Airport a)
        {
            if (!m_Scenes.TryGetValue(a.Number, out TerminalScene scene))
            {
                scene = a.Plan != null ? TerminalScene.Of(a) : null;
                m_Scenes[a.Number] = scene;
            }

            return scene;
        }

        void PlaceBlocks(AirportBook book)
        {
            foreach (List<Matrix4x4> list in m_Blocks) list.Clear();
            if (Shown == 0) return;
            foreach (Airport a in book.All)
            {
                foreach (TerminalBlock b in TerminalBlocks.Of(SceneOf(a), Shown))
                {
                    float y = MapSession.GroundHeight(b.BaseX, b.BaseZ) + b.HeightM + TerminalBlocks.SlabM + b.High * 0.5f;
                    m_Blocks[(int)b.Kind].Add(Matrix4x4.TRS(new Vector3(b.X, y, b.Z), Quaternion.Euler(0f, b.YawDeg, 0f), new Vector3(b.Width, b.High, b.Depth)));
                }
            }
        }

        /// <summary>The cars of the people movers above the ground, by the game's clock.</summary>
        void DrawCars(World world, AirportBook book)
        {
            if (world != m_World)
            {
                m_World = world;
                m_Clock = world.EntityManager.CreateEntityQuery(typeof(SimClock));
            }

            m_Cars.Clear();
            if (!m_Clock.TryGetSingleton(out SimClock clock)) return;
            double seconds = clock.Tick / (double)SimConstants.TicksPerSecond;
            foreach (Airport a in book.All)
            {
                TerminalScene scene = SceneOf(a);
                if (scene == null || !TerminalBlocks.Shown(scene.LineFloorM, Shown)) continue;
                foreach (AirportPart p in a.Layout.Plan.Of(AirportPartKind.Connector))
                {
                    if (!p.Has(AirportPart.PeopleMover) || p.Has(AirportPart.Tunnel) || !p.IsOpenOn(book.Day)) continue;
                    if (!TerminalBlocks.CarAt(p, seconds, out float x, out float z, out float yaw)) continue;
                    float y = MapSession.GroundHeight(x, z) + scene.LineFloorM + TerminalBlocks.SlabM + 1.6f;
                    m_Cars.Add(Matrix4x4.TRS(new Vector3(x, y, z), Quaternion.Euler(0f, yaw, 0f), new Vector3(2.8f, 3.2f, 12f)));
                }
            }

            Render(m_Cars, CarColor);
        }

        void DrawPeople(AirportBook book)
        {
            if (m_PeopleFor != AssetCatalog.Generation)
            {
                m_PeopleFor = AssetCatalog.Generation;
                m_People = TrafficPresenter.PeopleFor(TrafficPresenter.WalkerPrefix);
            }

            Camera camera = Camera.main;
            if (camera == null || m_People.Length == 0) return;
            Vector3 eye = camera.transform.position;
            m_Seen.Clear();
            m_Near.Clear();
            int left = NewFlights;
            foreach (Aircraft plane in AirTrafficSession.Traffic.Aircraft)
            {
                if (plane.Phase != FlightPhase.AtStand || plane.Type == null || plane.AirfieldId <= 0 || plane.AirfieldId > int.MaxValue) continue;
                Airport airport = book.Find((int)plane.AirfieldId);
                AirportPart stand = airport?.Plan != null ? airport.Layout?.Plan.Find(plane.Stand) : null;
                if (stand == null) continue;
                m_Seen.Add(plane.Id);
                float dx = stand.At.x - eye.x, dz = stand.At.z - eye.z;
                if (dx * dx + dz * dz > WalkDistance * WalkDistance || eye.y - MapSession.GroundHeight(eye.x, eye.z) > WalkDistance) continue;
                Flight flight = FlightOf(plane, airport, stand, book, ref left);
                if (flight != null && flight.Walkers.Count > 0) m_Near.Add((flight, math.max(0, flight.Minutes - plane.Wait / 60.0)));
            }

            m_Gone.Clear();
            foreach (int id in m_Flights.Keys)
            {
                if (!m_Seen.Contains(id)) m_Gone.Add(id);
            }

            foreach (int id in m_Gone) m_Flights.Remove(id);
            if (m_Near.Count == 0) return;
            int each = math.max(2, MaxWalkers / m_Near.Count);
            m_Poses.Clear();
            foreach ((Flight flight, double minute) in m_Near) TerminalWalkers.Poses(flight.Walkers, minute, each, Shown > 0, m_Poses);
            foreach (WalkerPose p in m_Poses)
            {
                float y = p.HeightM;
                if (p.Area != null)
                {
                    if (!TerminalBlocks.Shown(p.HeightM, Shown)) continue;
                    // A building stands level on the ground of its middle; its floor on top of its slab.
                    bool level = AirportTerminals.IsTerminalBuilding(p.Area.Kind);
                    y += TerminalBlocks.SlabM + (level ? MapSession.GroundHeight(p.Area.At.x, p.Area.At.z) : MapSession.GroundHeight(p.X, p.Z));
                }
                else
                {
                    y += MapSession.GroundHeight(p.X, p.Z);
                }

                CatalogAsset person = m_People[(int)(p.Seed % (uint)m_People.Length)];
                AssetModels.Draw(person.Key, new Vector3(p.X, y, p.Z), p.YawDeg, new ModelPose(p.Travelled, 0f, ModelMotion.Gait(p.Speed)));
            }
        }

        /// <summary>The walks of a plane's passengers, worked out when it, its stand or the airport changed; while <paramref name="left"/>, this frame's share of them, is used up, those it had (null: none yet), so nobody blinks out when the airport changes.</summary>
        Flight FlightOf(Aircraft plane, Airport airport, AirportPart stand, AirportBook book, ref int left)
        {
            bool known = m_Flights.TryGetValue(plane.Id, out Flight f) && f.Stand == plane.Stand && f.TypeKey == plane.TypeKey;
            if (known && f.Revision == book.Revision && f.Day == book.Day) return f;
            if (left-- <= 0) return known ? f : null;
            AircraftDesign design = plane.Type.Design;
            Turnaround.Plan turn = GroundMovements.TurnOf(airport, stand, design, null, plane.Cargo);
            f = new Flight
            {
                Revision = book.Revision, Day = book.Day, Stand = plane.Stand, TypeKey = plane.TypeKey,
                Minutes = turn.Minutes > 0 ? turn.Minutes : plane.Type.TurnaroundSeconds / 60.0,
                Walkers = TerminalWalkers.Of(SceneOf(airport), stand, design, turn, plane.Id),
            };
            m_Flights[plane.Id] = f;
            return f;
        }

        void Render(List<Matrix4x4> matrices, Color color)
        {
            if (matrices.Count == 0 || m_Cube == null) return;
            var parameters = new RenderParams(CityMaterials.Lit(color)) { shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On, receiveShadows = true };
            for (int start = 0; start < matrices.Count; start += m_Buffer.Length)
            {
                int count = Mathf.Min(m_Buffer.Length, matrices.Count - start);
                matrices.CopyTo(start, m_Buffer, 0, count);
                parameters.worldBounds = InstanceBounds.Of(m_Cube, m_Buffer, 0, count);
                GraphicsGuard.RenderMeshInstanced(parameters, m_Cube, 0, m_Buffer, count);
            }
        }
    }
}
