using System.Collections.Generic;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Presentation.Assets;
using OpenSquare.Presentation.Rendering;
using OpenSquare.Simulation.Stations;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.Presentation.Transport
{
    /// <summary>
    /// Draws the station parts placed (#1390): each part's models from <c>core.stations</c>
    /// (<see cref="StationPartModels.Pieces"/>: stretched to the part, sections repeated along it, turned to its platform's
    /// edge, stairs that go down turned and lowered, trestles under decks and warning lights at crossings), or while its
    /// model is missing or loading a plain box the part's size, stood on its floor and turned its way. The boxes under the
    /// street are drawn by the underground view (their volumes); the parts and their pieces are gathered again only when
    /// parts, the ground under them or the roads and tracks under a long deck change.
    /// </summary>
    public sealed class StationPartsView : MonoBehaviour
    {
        static Mesh s_Cube;
        static Material s_Placeholder, s_Glass;

        /// <summary>A part to draw: its placeholder box and its pieces, <see cref="m_Pieces"/>[First..First+Count).</summary>
        struct Drawn
        {
            public Matrix4x4 Box;
            public bool Glass;
            public int First, Count;
        }

        readonly List<Drawn> m_Parts = new List<Drawn>();
        readonly List<(string id, Matrix4x4 world)> m_Pieces = new List<(string, Matrix4x4)>();
        readonly List<PartPiece> m_Scratch = new List<PartPiece>();
        uint m_Version = uint.MaxValue;
        int m_Count = -1;
        uint m_Roads;
        bool m_LongDecks;
        readonly GroundWatch m_Ground = new GroundWatch();

        void LateUpdate()
        {
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated) return;
            EntityManager em = world.EntityManager;
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<StationPart>());
            int count = q.CalculateEntityCount();
            if (count == 0)
            {
                m_Parts.Clear();
                m_Pieces.Clear();
                m_Count = 0;
                return;
            }

            // #1525: the trestles stand on the ground, a long deck's clear of the roads and tracks under it.
            uint roads = Simulation.Roads.RoadNetworkEditor.GetVersion(em);
            if (count != m_Count || StationPartPlacer.Version != m_Version || (m_LongDecks && roads != m_Roads) || m_Ground.Moved(MapSession.Current))
            {
                using var reading = m_Ground.Watching(MapSession.Current);
                m_Roads = roads;
                m_LongDecks = false;
                m_Count = count;
                m_Version = StationPartPlacer.Version;
                m_Parts.Clear();
                m_Pieces.Clear();
                using NativeArray<Entity> entities = q.ToEntityArray(Allocator.Temp);
                foreach (Entity e in entities)
                {
                    StationPart p = em.GetComponentData<StationPart>(e);
                    if (p.Kind == StationPartKind.StationBox || p.Kind == StationPartKind.Cavern || StationPartKinds.IsUnit(p.Kind)) continue;
                    var drawn = new Drawn
                    {
                        Box = BoxMatrix(p),
                        Glass = p.Kind == StationPartKind.ScreenDoorsFull || p.Kind == StationPartKind.ScreenDoorsHalf,
                        First = m_Pieces.Count,
                    };
                    m_Scratch.Clear();
                    m_LongDecks |= StationPartModels.IsLongDeck(p.Kind, p.Length);
                    StationPartModels.Pieces(PoseOf(em, e, p), m_Scratch);
                    Matrix4x4 part = Matrix4x4.TRS((Vector3)p.Position, Quaternion.Euler(0f, math.degrees(p.Yaw), 0f), Vector3.one);
                    foreach (PartPiece piece in m_Scratch) m_Pieces.Add((piece.Id, part * PieceMatrix(piece)));
                    drawn.Count = m_Scratch.Count;
                    m_Parts.Add(drawn);
                }
            }

            EnsureAssets();
            AssetCatalog catalog = AssetCatalog.Current;
            foreach (Drawn d in m_Parts)
            {
                // The part's own model first: while it is missing or loading, the box stands for the whole part.
                if (catalog != null && d.Count > 0 && Draw(catalog, m_Pieces[d.First], d.Glass))
                {
                    for (int i = d.First + 1; i < d.First + d.Count; i++) Draw(catalog, m_Pieces[i], d.Glass);
                    continue;
                }

                Graphics.RenderMesh(new RenderParams(d.Glass ? s_Glass : s_Placeholder), s_Cube, 0, d.Box);
            }
        }

        /// <summary>Draws a piece; a section of screen doors as far open as the doors of the train beside it (#1679).</summary>
        static bool Draw(AssetCatalog catalog, (string id, Matrix4x4 world) piece, bool screenDoors)
        {
            CatalogAsset asset = catalog.Find(piece.id);
            if (asset == null) return false;
            float open = screenDoors ? ScreenDoorOpening.Of((float3)(Vector3)piece.world.GetColumn(3), Traffic.TrafficPresenter.StandingTrains) : 0f;
            return open > 0f ? AssetModels.Draw(asset.Key, piece.world, new ModelPose(0, open)) : AssetModels.Draw(asset.Key, piece.world);
        }

        /// <summary>A piece's matrix in its part's axes: moved, turned half round if it says so, stretched.</summary>
        public static Matrix4x4 PieceMatrix(in PartPiece piece) =>
            Matrix4x4.TRS(new Vector3(piece.Across, piece.Up, piece.Along), piece.Turn ? Quaternion.Euler(0f, 180f, 0f) : Quaternion.identity,
                new Vector3(piece.ScaleX, piece.ScaleY, piece.ScaleZ));

        /// <summary>
        /// What changes how a part's model is drawn: whether a way up or down goes down (to a linked floor below, or from a
        /// raised platform), whether its platform's track is on its -X, an end ramp's end and drop, and how far a deck's
        /// ends stand above the ground.
        /// </summary>
        static PartPose PoseOf(EntityManager em, Entity e, in StationPart p)
        {
            var pose = new PartPose { Kind = p.Kind, Length = p.Length, Width = p.Width, Rise = p.Rise };
            if (p.Platform != Entity.Null && em.HasComponent<Platform>(p.Platform))
            {
                Platform platform = em.GetComponentData<Platform>(p.Platform);
                pose.EdgeTurn = StationPartModels.EdgeTurn(platform.Side);
                pose.AtStart = p.From <= platform.From + 0.01f;
                pose.PlatformHeight = platform.HeightMm / 1000f;
                pose.Island = platform.IsIsland;
            }

            if (StationPartChecks.IsVertical(p.Kind))
            {
                float above = float.NaN;
                if (em.HasBuffer<StationPartLink>(e))
                {
                    foreach (StationPartLink link in em.GetBuffer<StationPartLink>(e, true))
                    {
                        if (link.Target == Entity.Null || !em.HasComponent<StationPart>(link.Target)) continue;
                        above = em.GetComponentData<StationPart>(link.Target).Position.y - p.Position.y;
                        break;
                    }
                }

                pose.Descends = StationPartModels.Descends(p.Level, above);
            }

            if ((p.Kind == StationPartKind.Footbridge || p.Kind == StationPartKind.ConcourseOverTracks) && MapSession.HasMap)
            {
                float along = math.max(0f, p.Length * 0.5f - StationPartModels.SupportInset);
                var forward = new float3(math.sin(p.Yaw), 0f, math.cos(p.Yaw));
                float3 start = p.Position - forward * along, end = p.Position + forward * along;
                float deck = p.Position.y - StationPartModels.DeckDepth;
                pose.DropAtStart = math.max(0f, deck - MapSession.GroundHeight(start.x, start.z));
                pose.DropAtEnd = math.max(0f, deck - MapSession.GroundHeight(end.x, end.z));
                // #1525: and under the middle of a long one, clear of the tracks and roads it crosses.
                float3 origin = p.Position;
                float width = p.Width;
                var middle = new List<(float along, float drop)>();
                List<Entity> under = null;
                StationPartModels.MiddleSupports(p.Length, at =>
                {
                    float3 q = origin + forward * at;
                    return math.max(0f, deck - MapSession.GroundHeight(q.x, q.z));
                }, at =>
                {
                    under ??= DeckSupports.Crossed(em, start, end, width);
                    return DeckSupports.Blocked(em, under, origin + forward * at, forward, width, MapSession.GroundHeight);
                }, middle);
                pose.Middle = middle;
            }

            return pose;
        }

        /// <summary>The height of a part's placeholder box, m, and how far above its floor it starts.</summary>
        public static (float height, float lift) HeightOf(in StationPart p) => p.Kind switch
        {
            StationPartKind.Stairs or StationPartKind.Escalator or StationPartKind.Ramp => (math.max(0.3f, p.Rise), 0f),
            StationPartKind.Lift => (math.max(3f, p.Rise + 3f), 0f),
            StationPartKind.Footbridge => (1.2f, -1.2f),
            StationPartKind.Underpass => (2.5f, 0f),
            StationPartKind.FootCrossing => (0.05f, 0f),
            StationPartKind.Concourse or StationPartKind.ConcourseOverTracks or StationPartKind.Building => (4f, 0f),
            StationPartKind.StreetEntrance => (3f, 0f),
            StationPartKind.StreetEntranceStairs => (1.1f, 0f),
            StationPartKind.Canopy => (0.3f, 3.5f),
            StationPartKind.Bench => (0.5f, 0f),
            StationPartKind.EndBarrier => (1.2f, 0f),
            StationPartKind.EndRamp => (0.2f, 0f),
            StationPartKind.MiniHigh => (0.6f, 0f),
            StationPartKind.Airlock => (3f, 0f),
            StationPartKind.ScreenDoorsHalf => (1.5f, 0f),
            StationPartKind.ScreenDoorsFull => (2.6f, 0f),
            StationPartKind.TicketGate or StationPartKind.Validator or StationPartKind.TicketMachine => (1.2f, 0f),
            StationPartKind.StaffPoint or StationPartKind.ControlRoom or StationPartKind.VacuumPlant => (2.8f, 0f),
            _ => (1f, 0f),
        };

        /// <summary>A unit cube's matrix for a part's placeholder: its footprint, stood on its floor (<see cref="StationPart.Position"/>).</summary>
        public static Matrix4x4 BoxMatrix(in StationPart p)
        {
            (float height, float lift) = HeightOf(p);
            var size = new Vector3(math.max(0.2f, p.Width), height, math.max(0.2f, p.Length));
            Vector3 centre = (Vector3)p.Position + new Vector3(0f, lift + height * 0.5f, 0f);
            return Matrix4x4.TRS(centre, Quaternion.Euler(0f, math.degrees(p.Yaw), 0f), size);
        }

        static void EnsureAssets()
        {
            if (s_Cube == null) s_Cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            if (s_Placeholder == null) s_Placeholder = CityMaterials.Lit(new Color(0.62f, 0.64f, 0.66f));
            if (s_Glass == null) s_Glass = CityMaterials.Lit(new Color(0.55f, 0.7f, 0.78f), 0.6f);
        }
    }
}
