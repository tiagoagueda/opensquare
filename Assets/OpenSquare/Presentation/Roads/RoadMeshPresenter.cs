using System.Collections.Generic;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Rendering;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Sky;
using OpenSquare.Core.Terrain;
using OpenSquare.Presentation.Rendering;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Traffic;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.Presentation.Roads
{
    /// <summary>
    /// Keeps a mesh per road segment and per junction in step with the road
    /// graph. Only meshes whose segment or node revision changed are rebuilt.
    /// They are drawn by chunk (issue #1124): the roads of each 256 m square of
    /// the map are put together into one mesh with one renderer, again only when
    /// one of them changed, so a big map has a few thousand renderers instead of
    /// one per segment and junction (about 27,000 on the 78 km motorway map).
    /// Reads simulation data, never writes it.
    /// </summary>
    public sealed partial class RoadMeshPresenter : MonoBehaviour
    {
        sealed class View
        {
            /// <summary>Its mesh, as arrays: put together with its chunk's (<see cref="m_Book"/>).</summary>
            public readonly RoadMeshPiece Piece = new RoadMeshPiece();
            public uint Revision;
            public bool Seen;

            /// <summary>The turn pockets it was drawn with (#563), so a segment is drawn again when the lanes give it new ones.</summary>
            public int Pockets;

            /// <summary>The submesh (and material index) of its carriageway's surface, which snow whitens; -1 for a junction.</summary>
            public int Carriageway = -1;

            /// <summary>The snow on its carriageway, a step of <see cref="SnowSteps"/>: 0 for none.</summary>
            public int Snow;

            /// <summary>A junction's stamp of the lanes it was drawn with (<see cref="JunctionDrawStamp"/>), so it is drawn again only when they changed.</summary>
            public ulong Lanes;
        }

        readonly Dictionary<Entity, View> m_Segments = new Dictionary<Entity, View>();
        readonly Dictionary<Entity, View> m_Nodes = new Dictionary<Entity, View>();
        readonly RoadMeshBuilder m_Builder = new RoadMeshBuilder { OnTide = new RoadMeshBuilder() };
        readonly List<RoadMeshBuilder.JunctionArm> m_Arms = new List<RoadMeshBuilder.JunctionArm>();
        readonly RoadForkLayout m_Forks = new RoadForkLayout();

        World m_World;
        EntityQuery m_NetworkQuery;
        EntityQuery m_SegmentQuery;
        EntityQuery m_NodeQuery;
        EntityQuery m_WeatherQuery;
        uint m_BuiltVersion;
        Material[] m_Materials;

        /// <summary>The roads' materials by <see cref="RoadMeshBuilder"/> submesh, wet when they are: painted ground is laid in the same (#702).</summary>
        public Material[] Materials => m_Materials;
        Transform m_ChunkRoot;

        public int SegmentViewCount => m_Segments.Count;

        /// <summary>Junctions drawn (issue #1124: for the network audit).</summary>
        public int NodeViewCount => m_Nodes.Count;

        /// <summary>The renderers the roads are drawn with: one a chunk (issue #1124).</summary>
        public int ChunkCount => m_Chunks.Count;

        /// <summary>The chunks put together again since this started (issue #1124: for the network audit).</summary>
        public long ChunksBuilt { get; private set; }

        public static Material[] CreateRoadMaterials() => WithSettsPattern(new[]
        {
            CityMaterials.Lit(new Color(0.22f, 0.22f, 0.24f)),
            CityMaterials.Lit(new Color(0.62f, 0.61f, 0.58f)),
            CityMaterials.Lit(new Color(0.92f, 0.92f, 0.88f), 0.3f),
            CityMaterials.Lit(new Color(0.43f, 0.40f, 0.36f)),          // ballast
            CityMaterials.Lit(new Color(0.55f, 0.56f, 0.58f), 0.7f),    // rails
            CityMaterials.Lit(new Color(0.36f, 0.52f, 0.28f)),          // grass under tram track
            // Carriageway surfaces other than asphalt, in RoadMeshBuilder's submesh order.
            // Concrete is paler and cooler than the warm pavement grey (0.62) behind the kerbs, so the two read apart (#592).
            CityMaterials.Lit(new Color(0.74f, 0.75f, 0.76f)),          // concrete
            CityMaterials.Lit(new Color(0.37f, 0.33f, 0.30f)),          // setts
            CityMaterials.Lit(new Color(0.56f, 0.52f, 0.45f)),          // gravel
            CityMaterials.Lit(new Color(0.46f, 0.36f, 0.26f)),          // dirt
            CityMaterials.Lit(new Color(0.95f, 0.78f, 0.12f), 0.3f),   // yellow markings
            CityMaterials.Lit(new Color(0.60f, 0.56f, 0.52f)),          // block pavers (#1134): warmer than concrete
            CityMaterials.Lit(new Color(0.86f, 0.84f, 0.79f)),          // calçada: pale limestone, its basalt in the pattern
            TubeGlass(),                                                // the glass tube's glass (#1179)
            LanePaint(OpenSquare.Core.Roads.Paint.RoadPaints.RedColour), LanePaint(OpenSquare.Core.Roads.Paint.RoadPaints.GreenColour),
            LanePaint(OpenSquare.Core.Roads.Paint.RoadPaints.BlueColour), // coloured lanes (#1406)
            CityMaterials.Lit(new Color(0.42f, 0.50f, 0.53f), 0.45f),  // a bridge's painted steel (#1765)
            CityMaterials.Lit(new Color(0.36f, 0.22f, 0.15f), 0.15f),  // weathering steel
            CityMaterials.Lit(new Color(0.63f, 0.59f, 0.52f)),         // stone
            CityMaterials.Lit(new Color(0.55f, 0.29f, 0.22f)),         // brick
            CityMaterials.Lit(new Color(0.43f, 0.32f, 0.21f)),         // timber
            CityMaterials.Lit(new Color(0.80f, 0.81f, 0.82f), 0.4f),   // cables
            CityMaterials.Lit(new Color(0.10f, 0.20f, 0.22f), 0.9f),   // a canal bridge's water, as in the canal tunnels
        });

        static Material LanePaint(float4 c) => CityMaterials.Lit(new Color(c.x, c.y, c.z, c.w), 0.1f);

        static Material s_TubeGlass;

        /// <summary>
        /// The glass tube's glass (#1179): see-through, tinted, more mirror-like at a grazing
        /// look, so the pods are seen inside (Resources/Shaders/TubeGlass, kept in player builds
        /// by Resources). A flat pale blue if the shader is missing.
        /// </summary>
        static Material TubeGlass()
        {
            if (s_TubeGlass != null) return s_TubeGlass;
            Shader shader = Resources.Load<Shader>("Shaders/TubeGlass");
            if (shader == null) return CityMaterials.Lit(new Color(0.62f, 0.74f, 0.80f), 0.9f);
            s_TubeGlass = new Material(shader) { name = "Tube glass", enableInstancing = true };
            return s_TubeGlass;
        }

        static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
        static Texture2D s_Setts;

        /// <summary>
        /// Setts (and calçada) drawn as stones, not a flat colour (#592): a copy
        /// of their flat material with <see cref="SettsPattern"/>'s tile laid along
        /// each road, its colour lightened by the tile's mean so the road keeps
        /// its tone from afar.
        /// </summary>
        static Material[] WithSettsPattern(Material[] materials)
        {
            Material flat = materials[RoadMeshBuilder.SettsSubMesh];
            if (s_Setts == null)
            {
                s_Setts = new Texture2D(SettsPattern.Size, SettsPattern.Size, TextureFormat.RGBA32, mipChain: true, linear: true)
                {
                    name = "Setts", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 4,
                };
                s_Setts.SetPixelData(SettsPattern.Pixels(), 0);
                s_Setts.Apply(updateMipmaps: true, makeNoLongerReadable: true);
            }

            var setts = new Material(flat) { name = "Lit setts" };
            setts.SetTexture(BaseMapId, s_Setts);
            setts.SetTextureScale(BaseMapId, new Vector2(1f / SettsPattern.TileMetres, 1f / SettsPattern.TileMetres));
            Color colour = flat.GetColor(BaseColorId), lighter = colour / SettsPattern.Mean();
            lighter.a = colour.a;
            setts.SetColor(BaseColorId, lighter);
            materials[RoadMeshBuilder.SettsSubMesh] = setts;

            // Block pavers and calçada the same way, each with its own tile (#1134).
            if (s_Pavers == null) s_Pavers = PatternTexture("Pavers", PavingPatterns.Pavers.Size, PavingPatterns.Pavers.Pixels());
            if (s_Calcada == null) s_Calcada = PatternTexture("Calcada", PavingPatterns.Calcada.Size, PavingPatterns.Calcada.Pixels());
            materials[RoadMeshBuilder.PaversSubMesh] = Patterned(materials[RoadMeshBuilder.PaversSubMesh], "Lit pavers", s_Pavers,
                PavingPatterns.Pavers.TileMetres, PavingPatterns.Pavers.Mean());
            materials[RoadMeshBuilder.CalcadaSubMesh] = Patterned(materials[RoadMeshBuilder.CalcadaSubMesh], "Lit calcada", s_Calcada,
                PavingPatterns.Calcada.TileMetres, PavingPatterns.Calcada.Mean());

            // A bridge's stone, brick and boards (#1765).
            if (s_Stone == null) s_Stone = PatternTexture("Bridge stone", BridgePatterns.Stone.Size, BridgePatterns.Stone.Pixels());
            if (s_Brick == null) s_Brick = PatternTexture("Bridge brick", BridgePatterns.Brick.Size, BridgePatterns.Brick.Pixels());
            if (s_Timber == null) s_Timber = PatternTexture("Bridge timber", BridgePatterns.Timber.Size, BridgePatterns.Timber.Pixels());
            materials[RoadMeshBuilder.StoneSubMesh] = Patterned(materials[RoadMeshBuilder.StoneSubMesh], "Lit bridge stone", s_Stone,
                BridgePatterns.Stone.TileMetres, BridgePatterns.Stone.Mean());
            materials[RoadMeshBuilder.BrickSubMesh] = Patterned(materials[RoadMeshBuilder.BrickSubMesh], "Lit bridge brick", s_Brick,
                BridgePatterns.Brick.TileMetres, BridgePatterns.Brick.Mean());
            materials[RoadMeshBuilder.TimberSubMesh] = Patterned(materials[RoadMeshBuilder.TimberSubMesh], "Lit bridge timber", s_Timber,
                BridgePatterns.Timber.TileMetres, BridgePatterns.Timber.Mean());
            return materials;
        }

        static Texture2D s_Pavers, s_Calcada, s_Stone, s_Brick, s_Timber;

        static Texture2D PatternTexture(string name, int size, byte[] pixels)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, mipChain: true, linear: true)
            {
                name = name, wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 4,
            };
            texture.SetPixelData(pixels, 0);
            texture.Apply(updateMipmaps: true, makeNoLongerReadable: true);
            return texture;
        }

        /// <summary>A copy of a flat material with a pattern tile laid every <paramref name="tileMetres"/>, lightened by the tile's mean.</summary>
        static Material Patterned(Material flat, string name, Texture2D tile, float tileMetres, float mean)
        {
            var material = new Material(flat) { name = name };
            material.SetTexture(BaseMapId, tile);
            material.SetTextureScale(BaseMapId, new Vector2(1f / tileMetres, 1f / tileMetres));
            Color colour = flat.GetColor(BaseColorId), lighter = colour / mean;
            lighter.a = colour.a;
            material.SetColor(BaseColorId, lighter);
            return material;
        }

        void Awake()
        {
            m_Materials = CreateRoadMaterials();
            MovableOpenings.Materials = m_Materials;   // the bridges under lines are drawn with them too, also where no span opens (#1765)
            m_ChunkRoot = new GameObject("Road Chunks").transform;
            m_ChunkRoot.SetParent(transform, false);
            m_TideRoot = new GameObject("Afloat").transform;
            m_TideRoot.SetParent(m_ChunkRoot, false);
        }

        TerrainMap m_DrapedOn;
        uint m_DrapedRevision;
        readonly List<ChangedArea> m_Changed = new List<ChangedArea>();

        /// <summary>
        /// Marks for drawing again the views whose mesh meets <see cref="m_Changed"/> (issue #1028), or every
        /// view when the changes are not all <paramref name="known"/>.
        /// </summary>
        void ForgetOnChangedGround(Dictionary<Entity, View> views, bool known)
        {
            foreach (View view in views.Values)
            {
                if (view.Revision == 0) continue;
                if (known)
                {
                    if (view.Piece.Empty) continue;
                    Bounds b = view.Piece.Bounds;
                    if (!TerrainChanges.AnyMeets(m_Changed, b.min.x, b.min.z, b.max.x, b.max.z)) continue;
                }

                view.Revision = 0;
            }
        }

        void LateUpdate()
        {
            using var timing = DrawTimings.Measure(DrawTimings.Roads);
            RideTide();
            // Roads drape on the ground: when it changes, rebuild those on the changed ground (issue #1028: not every
            // road of the city), all of them on a new map; while a city import's streets are still coming
            // (issue #1100) only those it builds, and those its ground work met once after its last batch.
            TerrainMap terrain = MapSession.Current;
            World current = World.DefaultGameObjectInjectionWorld;
            bool holding = current != null && current.IsCreated && current == m_World && OpenSquare.Simulation.Roads.RoadImport.Holding(current.EntityManager);
            if (terrain != m_DrapedOn)
            {
                m_DrapedOn = terrain;
                m_DrapedRevision = terrain?.DeltaRevision ?? 0;
                foreach (View view in m_Segments.Values) view.Revision = 0;
                foreach (View view in m_Nodes.Values) view.Revision = 0;
                m_BuiltVersion = 0;
            }
            else if (terrain != null && terrain.DeltaRevision != m_DrapedRevision && !holding)
            {
                m_Changed.Clear();
                bool known = terrain.Changes.Since(m_DrapedRevision, terrain.DeltaRevision, m_Changed);
                m_DrapedRevision = terrain.DeltaRevision;
                ForgetOnChangedGround(m_Segments, known);
                ForgetOnChangedGround(m_Nodes, known);
                m_BuiltVersion = 0;
            }

            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated)
            {
                return;
            }

            EntityManager em = world.EntityManager;
            if (m_World != world)
            {
                ClearAll();
                m_World = world;
                m_NetworkQuery = em.CreateEntityQuery(typeof(RoadNetwork));
                m_SegmentQuery = em.CreateEntityQuery(typeof(RoadSegment));
                m_NodeQuery = em.CreateEntityQuery(typeof(RoadNode), typeof(NodeSegment));
                m_WeatherQuery = em.CreateEntityQuery(typeof(WeatherNow));
                m_BuiltVersion = 0;
            }

            TintMud();

            // The lanes are rebuilt a frame after a road edit: when they change, the junctions draw their track again.
            if (LaneNetworkSystem.Get(em)?.Network != m_LanesFor)
            {
                m_BuiltVersion = 0;
            }

            // A movable span opening or shut again (#564): its segment is drawn again with or without its deck.
            if (MovableOpenings.Read(MovableBridgeSession.Bridges.All))
            {
                m_BuiltVersion = 0;
            }

            // A bridge built a stage further, or one of its spans fallen or up again (#1765, RoadMeshPresenter.BridgeStages.cs).
            if (StagesChanged(em))
            {
                m_BuiltVersion = 0;
            }

            // A vacuum tube station built or gone (#1179): its tube is drawn again, glazed beside the platform.
            if (TubeDocksChanged(em))
            {
                m_BuiltVersion = 0;
            }

            // A street stop drawn, changed or gone (#1550): its road is drawn again with its box, kerbs and ramps.
            if (StopLooksChanged(em))
            {
                m_BuiltVersion = 0;
            }

            // Paint alone (#1406, RoadMeshPresenter.Paint.cs): another region's style, a line chosen, a coloured stretch.
            if (PaintChanged(em))
            {
                m_BuiltVersion = 0;
            }

            if (!m_NetworkQuery.TryGetSingleton(out RoadNetwork network) || network.Version == m_BuiltVersion)
            {
                TintSnow(false);
                BuildChunks(holding);
                return;
            }

            m_BuiltVersion = network.Version;
            m_Forks.Refresh(network.Version);
            SyncSegments(em);
            SyncNodes(em);
            TintSnow(true);
            BuildChunks(holding);
        }

        // ------------------------------------------------------------ snow on the roads

        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        static readonly Color AsphaltColor = new Color(0.22f, 0.22f, 0.24f);
        static readonly Color SnowColor = new Color(0.86f, 0.88f, 0.92f);
        readonly HashSet<Entity> m_Snowy = new HashSet<Entity>();
        readonly List<Entity> m_Thawed = new List<Entity>();
        uint m_SnowRevision;

        /// <summary>
        /// Whitens the carriageway (its surface's submesh) of each road with snow on it
        /// (<see cref="RoadSnowSession"/>), ploughed roads staying dark, in steps of cover
        /// (<see cref="SnowSteps"/>): a road whose step changed has its chunk put together
        /// again with that step's material; only when the snow changed or the meshes were
        /// rebuilt. Junctions are not whitened.
        /// </summary>
        void TintSnow(bool force)
        {
            uint revision = RoadSnowSession.Revision;
            if (!force && revision == m_SnowRevision)
            {
                return;
            }

            m_SnowRevision = revision;
            m_Thawed.Clear();
            foreach (Entity e in m_Snowy)
            {
                if (RoadSnowSession.CoverOf(e) <= SnowSteps.Bare)
                {
                    m_Thawed.Add(e);
                }
            }

            foreach (Entity e in m_Thawed)
            {
                m_Snowy.Remove(e);
                if (m_Segments.TryGetValue(e, out View view)) SetSnow(view, 0);
            }

            foreach (KeyValuePair<Entity, RoadSnowCell> kv in RoadSnowSession.Cells)
            {
                int step = SnowSteps.Of(RoadSnow.Cover(kv.Value));
                if (step == 0 || !m_Segments.TryGetValue(kv.Key, out View view))
                {
                    continue;
                }

                SetSnow(view, step);
                m_Snowy.Add(kv.Key);
            }
        }

        // ------------------------------------------------------------ mud on unpaved surfaces (#1138)

        Color m_DirtDry, m_GravelDry;
        bool m_MudBased;
        float m_MudLevel = -1f;

        /// <summary>
        /// Darkens the dirt and gravel materials by the mud level (<see cref="RoadMud.Level"/>, from the saved
        /// weather): every dirt and gravel carriageway, path, plate and trail shares the one material each, so
        /// they all go dark and wet together, gravel a quarter as much. The materials change in place, so
        /// no mesh is built again; only when the level moves a step.
        /// </summary>
        void TintMud()
        {
            if (m_Materials == null || !m_WeatherQuery.TryGetSingleton(out WeatherNow now))
            {
                return;
            }

            if (!m_MudBased)
            {
                m_DirtDry = m_Materials[RoadMeshBuilder.DirtSubMesh].GetColor(BaseColorId);
                m_GravelDry = m_Materials[RoadMeshBuilder.GravelSubMesh].GetColor(BaseColorId);
                m_MudBased = true;
            }

            float level = RoadMud.Level(now.State);
            if (level == m_MudLevel)
            {
                return;
            }

            m_MudLevel = level;
            m_Materials[RoadMeshBuilder.DirtSubMesh].SetColor(BaseColorId, Wet(m_DirtDry, RoadMud.ColourFactor(level, MudClass.Dirt)));
            m_Materials[RoadMeshBuilder.GravelSubMesh].SetColor(BaseColorId, Wet(m_GravelDry, RoadMud.ColourFactor(level, MudClass.Gravel)));
        }

        static Color Wet(Color dry, float factor)
        {
            Color wet = dry * factor; // darker in every channel, alpha kept
            wet.a = dry.a;
            return wet;
        }

        void SetSnow(View view, int step)
        {
            if (view.Snow == step) return;
            view.Snow = step;
            if (view.Carriageway >= 0) m_Book.Touch(view);
        }

        readonly Dictionary<int, Material> m_SnowMaterials = new Dictionary<int, Material>();

        /// <summary>A surface's material with a step of snow on it (<see cref="SnowSteps"/>), made once.</summary>
        Material SnowMaterial(int surface, int step)
        {
            int key = surface * 16 + step;
            if (m_SnowMaterials.TryGetValue(key, out Material material)) return material;
            // On the carriageway's own surface: gravel, setts and earth roads whiten too, not only asphalt (#589).
            Material bare = surface >= 0 && surface < m_Materials.Length ? m_Materials[surface] : m_Materials[0];
            Color colour = bare != null && bare.HasProperty(BaseColorId) ? bare.GetColor(BaseColorId) : AsphaltColor;
            if (m_MudBased && surface == RoadMeshBuilder.DirtSubMesh) colour = m_DirtDry; // snow lies on dry colours, not the mud's
            else if (m_MudBased && surface == RoadMeshBuilder.GravelSubMesh) colour = m_GravelDry;
            material = new Material(bare) { name = bare.name + " snow " + step };
            material.SetColor(BaseColorId, Color.Lerp(colour, SnowColor, 0.85f * SnowSteps.Cover(step)));
            m_SnowMaterials.Add(key, material);
            return material;
        }

        void SyncSegments(EntityManager em)
        {
            using NativeArray<Entity> entities = m_SegmentQuery.ToEntityArray(Allocator.Temp);
            using NativeArray<RoadSegment> segments = m_SegmentQuery.ToComponentDataArray<RoadSegment>(Allocator.Temp);

            foreach (View view in m_Segments.Values)
            {
                view.Seen = false;
            }

            CollectPockets(em);
            CollectTubeDocks(em); // RoadMeshPresenter.TubeDocks.cs (#1179)
            CollectStopLooks(em); // RoadMeshPresenter.StreetStops.cs (#1550)
            CollectDecks(em); // RoadMeshPresenter.Decks.cs (#1679)
            CollectGuestDecks(em); // RoadMeshPresenter.DeckEdges.cs (#1765)
            for (int i = 0; i < entities.Length; i++)
            {
                View view = GetOrCreate(m_Segments, entities[i]);
                view.Seen = true;
                int pockets = PocketsOf(entities[i]) * 31 + GapsOf(em, entities[i], segments[i]);
                pockets = unchecked(pockets * 31 + StageGaps(em, entities[i], segments[i])); // a bridge not whole (#1765)
                pockets = pockets * 31 + DocksOf(entities[i]); // the tube's glazed docks (#1179)
                // The tram stops its lanes run round (#1286): drawn again when one comes, goes or moves.
                m_StopShapes.TryGetValue(entities[i], out OpenSquare.Core.Transit.TramStopShape stops);
                if (stops != null) pockets = unchecked(pockets * 31 + stops.Stamp);
                pockets = unchecked(pockets * 31 + StopLooksStamp(entities[i])); // the drawn stops on it (#1550)
                pockets = unchecked(pockets * 31 + PaintOf(em, entities[i])); // coloured stretches (#1406)
                if (m_Decks.TryGetValue(entities[i], out OpenSquare.Core.Underground.DeckLayout decks)) pockets = unchecked(pockets * 31 + decks.Stamp); // #1679
                pockets = unchecked(pockets * 31 + EdgesStamp(em, entities[i])); // a second deck or a noise wall instead of a parapet (#1765)
                if (view.Revision == segments[i].Revision && view.Revision != 0 && view.Pockets == pockets)
                {
                    continue;
                }

                view.Pockets = pockets;
                RoadSegment s = segments[i];
                m_Builder.Clear();
                m_Builder.Pockets.Clear();
                if (m_PocketCuts.TryGetValue(entities[i], out List<RoadMeshBuilder.PocketCut> cuts)) m_Builder.Pockets.AddRange(cuts);
                m_Builder.DeckGaps.Clear();
                m_Builder.DeckGaps.AddRange(m_Gaps);
                m_Builder.OpenSpans.Clear();
                m_Builder.OpenSpans.AddRange(m_GapSpans);
                DocksTo(m_Builder, entities[i]);
                // Sharp angles drawn as forks (#1125): drawn between the fork's trims, pushed aside near the node.
                if (m_Forks.Segment(em, entities[i], s, m_Builder.ForkWarps, out float forkStart, out float forkEnd))
                {
                    s.StartTrim = forkStart;
                    s.EndTrim = forkEnd;
                }

                float trimmedLength = math.max(0.01f, s.Length - s.StartTrim - s.EndTrim);
                bool elevated = s.Vertical.Elevates();
                CrossSection section = SegmentCrossSection.Read(em, entities[i]);
                // No grass without daylight (#1679): a tunnel stretch's grass track and planted strips are a slab.
                if (OpenSquare.Simulation.Underground.UndergroundTunnels.IsStretch(em, entities[i])) section = section.InTunnel();
                TintsTo(m_Builder, em, entities[i], s, section);
                int carriageway = RoadMeshBuilder.SurfaceSubMesh(RoadMeshBuilder.CarriagewaySurface(section));
                view.Carriageway = carriageway;
                // Not while the lanes still lag a change of the street's cross-section: it is drawn again with them.
                m_Builder.StopShape = stops != null && stops.StripCount == section.Lanes.Count ? stops : null;
                m_Builder.StopShapeSpan = new float2(s.StartT, s.EndT);
                // A short piece its junctions' trims meet or pass on (#1202): nothing of it is left between them,
                // and its curve between the trims would run backwards past its own ends.
                if (!OpenSquare.Core.Rendering.RoadStripShape.Drawn(s.StartT, s.EndT))
                {
                    m_Builder.Pockets.Clear();
                    m_Builder.DeckGaps.Clear();
                    Apply(view);
                    view.Revision = math.max(1u, s.Revision);
                    continue;
                }

                if (RoadNetworkEditor.IsLandmarkDeck(em, entities[i]))
                {
                    // A landmark's deck (#591): the landmark's model is the bridge, so nothing of the road is drawn.
                    m_Builder.Pockets.Clear();
                    m_Builder.DeckGaps.Clear();
                    m_Builder.TubeDocks.Clear();
                    Apply(view);
                    view.Revision = math.max(1u, s.Revision);
                    continue;
                }

                if (decks != null && decks.StripCount == section.Lanes.Count)
                {
                    // One carriageway over the other (#1679): each along its own line, as its lanes are.
                    m_Builder.Pockets.Clear();
                    m_Builder.DeckGaps.Clear();
                    m_Builder.TubeDocks.Clear();
                    m_Builder.TintSpans.Clear();
                    m_Builder.StopShape = null;
                    m_Builder.AddTunnelDecks(s.Curve, s.StartT, s.EndT, section, decks);
                    Apply(view);
                    view.Revision = math.max(1u, s.Revision);
                    continue;
                }

                List<RoadBridgeSpan> bridges = elevated ? RoadNetworkEditor.BridgeSpans(em, entities[i]) : null;
                // A maglev on planned spans is its beams on their piers, or on a slab where another structure carries them (#1765).
                HungDeck hung = null;
                bool guideway = bridges != null && bridges.Count > 0 && RoadMeshBuilder.IsMaglevGuideway(section);
                // Where pieces still overlap at a node, the main road lies on top (#1203).
                m_Builder.SurfaceBias = SurfaceBias(section);
                if (!elevated && RoundaboutDesign.IsRing(section))
                {
                    // A roundabout's ring: its wedge of the island, and spiral markings where a road leaves at its end.
                    bool back = RoundaboutDesign.RunsBack(section); // a ring turned round (#1729) is drawn the way it runs, as any other
                    Entity end = back ? s.Start : s.End;
                    bool roadAtEnd = em.HasBuffer<NodeSegment>(end) && em.GetBuffer<NodeSegment>(end, isReadOnly: true).Length > 2;
                    m_Builder.AddRingSegment(back ? s.TrimmedCurve.Reversed() : s.TrimmedCurve, trimmedLength, back ? s.Curve.Reversed() : s.Curve,
                        back ? section.Reversed() : section, roadAtEnd);
                }
                else if (!guideway)
                {
                    // On beams the road is drawn with its slab only (#1765); a deck another structure carries keeps its whole depth.
                    if (bridges != null && bridges.Count > 0 && !RoadMeshBuilder.IsTube(section) && !RoadNetworkEditor.IsCarriedDeck(em, entities[i], out _))
                    {
                        m_Builder.DeckEdgeDepth = RoadMeshBuilder.SlabDepth;
                    }

                    hung = bridges != null && bridges.Count > 0 ? RoadNetworkEditor.HungDeckOf(em, entities[i]) : null;
                    if (hung != null) m_Builder.AddHungSegment(s.TrimmedCurve, s.StartT, s.EndT, section, hung);
                    else m_Builder.AddSegment(s.TrimmedCurve, trimmedLength, section, deck: elevated, piers: bridges == null || bridges.Count == 0);
                    if (m_StopLooks.TryGetValue(entities[i], out List<OpenSquare.Core.Transit.StreetStopLook> looks)) m_Builder.AddStreetStops(s.Curve, section, looks, elevated); // #1550
                }

                m_Builder.SurfaceBias = 0f;
                m_Builder.StopShape = null;
                if (bridges != null && bridges.Count > 0)
                {
                    var path = new BridgePath(RoadGrading.CurveProfile(s.Curve));
                    var spans = new List<BridgeSpan>(bridges.Count);
                    foreach (RoadBridgeSpan b in bridges)
                    {
                        spans.Add(b.Along(path.AlongAt(b.T0), path.AlongAt(b.T1)));
                    }

                    path = path.Hanging(hung);
                    bool carried = RoadNetworkEditor.IsCarriedDeck(em, entities[i], out SharedStructure share);
                    if (carried)
                    {
                        BridgeSupports.CarriedBeams(em, entities[i], share, path, section.HalfWidth, m_Builder.CarriedBeams);
                    }
                    else
                    {
                        // Piers placed for what is below, those another piece draws, and what stands while it is built or damaged.
                        m_Builder.PlacedPiers.AddRange(RoadNetworkEditor.PlacedOf(em, entities[i], path));
                        m_Builder.SkipStartPier = !BridgeSupports.OwnsEnd(em, entities[i], atStart: true);
                        m_Builder.SkipEndPier = !BridgeSupports.OwnsEnd(em, entities[i], atStart: false);
                        m_Builder.Stages = m_Stages.TryGetValue(entities[i], out BridgeStages stages) ? stages : (BridgeStages?)null;
                    }

                    if (carried)
                    {
                        // A deck carried by another structure (#34): the structure's towers, cables and arches are drawn
                        // once, with it. Beside it, only piers widened under it and a barrier; on another level, the truss
                        // between the decks (the structure's piers carry both).
                        if (share.Level == StructureLevel.Beside)
                        {
                            var plain = new List<BridgeSpan>(spans.Count);
                            foreach (BridgeSpan b in spans) plain.Add(BridgeSupports.CarriedSpan(b, section.HalfWidth));
                            m_Builder.AddBridges(path, plain, section.HalfWidth);
                        }

                        m_Builder.AddSharedDeck(path, spans, section.HalfWidth, share.Level, share.Offset, SegmentCrossSection.HalfWidth(em, share.Host));
                    }
                    else if (RoadMeshBuilder.IsTube(section))
                    {
                        m_Builder.AddTubeBridges(path, spans, section); // a vacuum tube's pylons where piers would stand (#1179)
                    }
                    else if (guideway)
                    {
                        m_Builder.AddMaglevBridges(path, s.TrimmedCurve, trimmedLength, s.StartT, s.EndT, spans, section);
                    }
                    else
                    {
                        m_Builder.AddBridges(path, spans, section.HalfWidth);
                    }

                    if (!carried && m_Guarded.Contains(entities[i])) m_Builder.AddPierGuards(path, spans, section.HalfWidth); // #1765
                    int beside = EdgesStamp(em, entities[i]);
                    m_Builder.AddBridgeLines(path, spans, section, (beside & 5) == 0, (beside & 6) == 0); // the pipes and cables under it (#1765)
                    m_Builder.ClearPiers();
                    AddEdges(em, entities[i], s, section, path, spans);
                    m_Builder.Stages = null;
                    m_Builder.DeckEdgeDepth = RoadEngineering.DeckDepth;
                    BuildLeaves(em, entities[i], s, section, path, spans);
                }

                m_Builder.Pockets.Clear();
                m_Builder.DeckGaps.Clear();
                m_Builder.TubeDocks.Clear();
                Apply(view);
                view.Revision = math.max(1u, s.Revision);
            }

            RemoveUnseen(m_Segments);
        }

        /// <summary>The streets whose lanes run round tram stops (#1286), by segment.</summary>
        readonly Dictionary<Entity, OpenSquare.Core.Transit.TramStopShape> m_StopShapes = new Dictionary<Entity, OpenSquare.Core.Transit.TramStopShape>();

        readonly Dictionary<Entity, List<RoadMeshBuilder.PocketCut>> m_PocketCuts = new Dictionary<Entity, List<RoadMeshBuilder.PocketCut>>();

        /// <summary>
        /// The turn pockets the lane network built (#563, <c>NetLane.Pocket</c>), by segment: the
        /// strip each takes, the side of the lane it widens out of, and where its taper and full
        /// width start along the segment (lane curves run the way their traffic does).
        /// </summary>
        void CollectPockets(EntityManager em)
        {
            foreach (List<RoadMeshBuilder.PocketCut> list in m_PocketCuts.Values) list.Clear();
            LaneNetworkSingleton lanes = LaneNetworkSystem.Get(em);
            m_StopShapes.Clear();
            if (lanes?.Network == null || lanes.Segments == null) return;
            for (int i = 0; lanes.Network.StopShapes != null && i < lanes.Network.StopShapes.Length && i < lanes.Segments.Length; i++)
            {
                if (lanes.Network.StopShapes[i] != null) m_StopShapes[lanes.Segments[i]] = lanes.Network.StopShapes[i];
            }

            NetLane[] all = lanes.Network.Lanes;
            for (int i = 0; i < all.Length; i++)
            {
                NetLane pocket = all[i];
                if (!pocket.Pocket || pocket.PocketParent < 0 || pocket.PocketParent >= all.Length) continue;
                if (pocket.Segment < 0 || pocket.Segment >= lanes.Segments.Length) continue;
                NetLane parent = all[pocket.PocketParent];
                float total = math.max(0.1f, parent.Length);
                float full = 1f - math.saturate(pocket.Length / total);
                var cut = new RoadMeshBuilder.PocketCut
                {
                    Strip = pocket.Index,
                    FromLeft = parent.Index < pocket.Index,
                    AtStart = parent.Direction == LaneDirection.Backward,
                    FullFrom = full,
                    TaperFrom = math.max(0f, full - pocket.PocketTaper / total),
                };
                Entity segment = lanes.Segments[pocket.Segment];
                if (!m_PocketCuts.TryGetValue(segment, out List<RoadMeshBuilder.PocketCut> list)) m_PocketCuts[segment] = list = new List<RoadMeshBuilder.PocketCut>();
                list.Add(cut);
            }
        }

        /// <summary>A stamp of a segment's pockets, 0 for none.</summary>
        int PocketsOf(Entity segment)
        {
            if (!m_PocketCuts.TryGetValue(segment, out List<RoadMeshBuilder.PocketCut> list) || list.Count == 0) return 0;
            int hash = 17;
            foreach (RoadMeshBuilder.PocketCut c in list)
            {
                hash = hash * 31 + c.Strip;
                hash = hash * 31 + (c.FromLeft ? 1 : 0) + (c.AtStart ? 2 : 0);
                hash = hash * 31 + (int)(c.FullFrom * 10000f);
                hash = hash * 31 + (int)(c.TaperFrom * 10000f);
            }

            return hash == 0 ? 1 : hash;
        }

        void SyncNodes(EntityManager em)
        {
            using NativeArray<Entity> entities = m_NodeQuery.ToEntityArray(Allocator.Temp);
            using NativeArray<RoadNode> nodes = m_NodeQuery.ToComponentDataArray<RoadNode>(Allocator.Temp);

            foreach (View view in m_Nodes.Values)
            {
                view.Seen = false;
            }

            // New lanes: draw again the junctions whose track, paint or crossings they changed (issue #1124: not
            // every junction of the map, as each road edit used to).
            bool newLanes = RefreshJunctions(em);
            for (int i = 0; i < entities.Length; i++)
            {
                View view = GetOrCreate(m_Nodes, entities[i]);
                view.Seen = true;
                ulong lanes = view.Lanes;
                if (newLanes || view.Revision == 0 || view.Revision != nodes[i].Revision)
                {
                    lanes = m_LanesFor != null && m_JunctionOf.TryGetValue(entities[i], out int junction) ? JunctionDrawStamp.Of(m_LanesFor, junction) : 0UL;
                    if (DecksGoOn(entities[i])) lanes = ~lanes; // drawn or not (#1679)
                }

                if (view.Revision == nodes[i].Revision && view.Revision != 0 && view.Lanes == lanes)
                {
                    continue;
                }

                m_Arms.Clear();
                DynamicBuffer<NodeSegment> buffer = em.GetBuffer<NodeSegment>(entities[i], isReadOnly: true);
                bool landmarkOnly = buffer.Length > 0;
                for (int k = 0; k < buffer.Length && landmarkOnly; k++) landmarkOnly = RoadNetworkEditor.IsLandmarkDeck(em, buffer[k].Segment);
                if (landmarkOnly || DecksGoOn(entities[i]))
                {
                    // Between a landmark's own decks (#591): its model draws the deck. Between two segments of a two-deck
                    // tunnel (#1679) the decks themselves reach the node.
                    m_Builder.Clear();
                    Apply(view);
                    view.Revision = math.max(1u, nodes[i].Revision);
                    view.Lanes = lanes;
                    continue;
                }

                // A maglev's beam or a vacuum tube runs on through a joint of its own kind (#837); of glass where all its arms are (#1179).
                OpenSquare.Core.Rail.TrackLook look = OpenSquare.Core.Rail.TrackLook.Ballasted;
                bool glazed = buffer.Length > 0;
                bool anyDeck = false, anyTrack = false;
                float bias = 0f;
                for (int k = 0; k < buffer.Length; k++)
                {
                    RoadSegment s = em.GetComponentData<RoadSegment>(buffer[k].Segment);
                    anyDeck |= s.Vertical.Elevates();
                    bool atStart = s.Start == entities[i];
                    CrossSection section = SegmentCrossSection.Read(em, buffer[k].Segment);
                    OpenSquare.Core.Rail.TrackLook armLook = RoadMeshBuilder.TrackLookOf(section);
                    look = k == 0 || armLook == look ? armLook : OpenSquare.Core.Rail.TrackLook.Ballasted;
                    glazed &= RoadMeshBuilder.GlazedOf(section);
                    float2 carriageway = section.CarriagewayEdges();
                    float half = section.HalfWidth;
                    anyTrack |= section.Network != TrackNetwork.Road;
                    bias = math.max(bias, SurfaceBias(section));
                    if (math.all(carriageway == float2.zero))
                    {
                        carriageway = new float2(-0.01f, 0.01f); // A footway: all pavement.
                    }

                    m_Arms.Add(new RoadMeshBuilder.JunctionArm
                    {
                        End = s.Curve.Position(atStart ? s.StartT : s.EndT),
                        Direction = RoadGeometry.ArmDirection(s.Curve, atStart),
                        // Looking away from the junction, a segment's right side is its left at its End.
                        Carriageway = atStart ? carriageway : -carriageway.yx,
                        Outer = new float2(-half, half),
                        Track = section.Network != TrackNetwork.Road,
                        OtherSide = SegmentSides.Of(em, buffer[k].Segment).Road != SegmentSides.OfMap.Road, // #1729
                        Surface = RoadMeshBuilder.CarriagewaySurface(section),
                        // Seen from the junction, so a bend or a level crossing can carry its strips through (#1130, #1141).
                        Section = RoundaboutDesign.IsRing(section) ? null : atStart ? section : section.Reversed(),
                        // The centre line from the node to the arm's end: the junction's surface follows it where the arm is cut back far (#1200).
                        Stub = atStart ? s.Curve.Sub(0f, s.StartT) : s.Curve.Sub(s.EndT, 1f).Reversed(),
                        HasStub = (atStart ? s.StartT : 1f - s.EndT) > 1e-4f,
                    });
                }

                m_Forks.NodeArms(em, entities[i], m_Arms); // a fork meets the junction as one wide arm (#1125)

                m_Builder.Clear();
                // The junction's surface at the highest road's rank, over any end of a lesser one (#1203); level with
                // the track where track crosses, so the rails run on without a step.
                m_Builder.SurfaceBias = anyTrack ? 0f : bias;
                // Where elevated roads meet in the air, the junction is a deck at the node's height; where every road
                // is drawn on the ground, so is the junction, wherever the ground has gone since (#1205).
                float3 at = nodes[i].Position;
                bool inTheAir = OpenSquare.Core.Roads.RoadGroundContact.JunctionInTheAir(anyDeck, at.y, MapSession.GroundHeight(at.x, at.z));
                // Where tunnels meet below ground, at the tunnels' depth, not on the ground over them (#1153).
                inTheAir |= OpenSquare.Simulation.Underground.UndergroundTunnels.NodeBelowGround(em, entities[i], MapSession.GroundHeight(at.x, at.z));
                m_Builder.AddJunction(at, m_Arms, deck: inTheAir);
                if (!inTheAir) m_Forks.AddGores(em, entities[i], m_Builder, m_Arms.Count);
                if (m_LanesFor != null && m_JunctionOf.TryGetValue(entities[i], out int markedJunction)) m_Builder.AddJunctionMarkings(m_LanesFor, markedJunction, inTheAir);
                // On a viaduct's joint the track runs on at the deck's height, not on the ground below (#837).
                AddTrackThrough(entities[i], inTheAir, look, glazed);
                // A vacuum tube's dead end: a domed cap on each tube, not a buffer stop (#1179).
                if (m_Arms.Count == 1 && look == OpenSquare.Core.Rail.TrackLook.Tube) m_Builder.AddTubeEnds(m_Arms[0].End, m_Arms[0].Direction, m_Arms[0].Section, inTheAir);
                Apply(view);
                view.Revision = math.max(1u, nodes[i].Revision);
                view.Lanes = lanes;
            }

            RemoveUnseen(m_Nodes);
        }

        /// <summary>How far a road's mesh is raised by its rank (<see cref="OpenSquare.Core.Roads.RoadSurfaceOrder"/>, #1203); track is not.</summary>
        static float SurfaceBias(CrossSection section)
        {
            if (section == null || section.Network != TrackNetwork.Road) return 0f;
            int lanes = section.Count(LaneType.Driving, LaneDirection.Forward) + section.Count(LaneType.Driving, LaneDirection.Backward);
            return OpenSquare.Core.Roads.RoadSurfaceOrder.Bias(OpenSquare.Core.Roads.RoadSurfaceOrder.Rank(section.Class, lanes, section.Link)); // a slip road below its carriageway (#1244)
        }

        LaneNetwork m_LanesFor;
        readonly Dictionary<Entity, int> m_JunctionOf = new Dictionary<Entity, int>();

        /// <summary>The lane network's junction for each road node, refreshed when the lanes are rebuilt (they lag a road edit by a frame).</summary>
        bool RefreshJunctions(EntityManager em)
        {
            LaneNetworkSingleton lanes = LaneNetworkSystem.Get(em);
            if (lanes?.Network == m_LanesFor)
            {
                return false;
            }

            m_LanesFor = lanes?.Network;
            m_JunctionOf.Clear();
            if (m_LanesFor != null && lanes.Nodes != null)
            {
                for (int j = 0; j < m_LanesFor.Junctions.Length; j++)
                {
                    int node = m_LanesFor.Junctions[j].Node;
                    if (node >= 0 && node < lanes.Nodes.Length) m_JunctionOf[lanes.Nodes[node]] = j;
                }
            }

            return true;
        }

        /// <summary>Rails (and sleepers, or crossing panels) along every railway and tram turn through the node's junction.</summary>
        void AddTrackThrough(Entity node, bool deck, OpenSquare.Core.Rail.TrackLook look, bool glazed = false)
        {
            if (m_LanesFor == null || !m_JunctionOf.TryGetValue(node, out int j))
            {
                return;
            }

            NetJunction junction = m_LanesFor.Junctions[j];
            bool anyRoad = false;
            for (int t = junction.TurnStart; t < junction.TurnStart + junction.TurnCount; t++)
            {
                NetTurn turn = m_LanesFor.Turns[t];
                anyRoad |= !m_LanesFor.Lanes[turn.From].Type.IsTrack() && m_LanesFor.Lanes[turn.From].Type.IsForMovingVehicles();
            }

            // A maglev's switch is one beam that bends, not two beams lying over each other (#1178, RoadMeshBuilder.Maglev.cs).
            if (!anyRoad && look == OpenSquare.Core.Rail.TrackLook.Guideway)
            {
                m_GuidewayTurns.Clear();
                bool trough = false;
                for (int t = junction.TurnStart; t < junction.TurnStart + junction.TurnCount; t++)
                {
                    NetTurn turn = m_LanesFor.Turns[t];
                    if (m_LanesFor.Lanes[turn.From].Type == LaneType.Rail && m_LanesFor.Lanes[turn.To].Type == LaneType.Rail) m_GuidewayTurns.Add((turn.Curve, turn.Diverging));
                    trough |= m_LanesFor.Lanes[turn.From].Trough;   // a trough's switch (#1178)
                }

                m_Builder.AddMaglevThrough(m_GuidewayTurns, deck, trough);
                return;
            }

            // Railway track on ballast: its sleepers and switch timbers laid once for the whole junction, each track's rails once (#1176).
            m_SleeperTracks.Clear();
            m_SleeperTurns.Clear();
            bool ballasted = !anyRoad && look == OpenSquare.Core.Rail.TrackLook.Ballasted;
            for (int t = junction.TurnStart; t < junction.TurnStart + junction.TurnCount && ballasted; t++)
            {
                NetTurn turn = m_LanesFor.Turns[t];
                NetLane from = m_LanesFor.Lanes[turn.From];
                if (from.Type != LaneType.Rail || m_LanesFor.Lanes[turn.To].Type != from.Type) continue;
                if (OpenSquare.Core.Rail.CentralRail.Is(from.GaugeMm)) continue; // a guided tram's slab (#1283)
                m_SleeperTracks.Add(new OpenSquare.Core.Rail.SleeperTrack
                {
                    Path = SleeperPath(turn.Curve),
                    Diverging = turn.Diverging,
                    GaugeMetres = OpenSquare.Core.Rail.TrackGauges.OrStandard(from.GaugeMm) / 1000f,
                });
                m_SleeperTurns.Add(t);
            }

            if (m_SleeperTracks.Count > 0)
            {
                m_Builder.AddSleepers(OpenSquare.Core.Rail.SleeperLayout.Through(m_SleeperTracks), deck);
                m_SleeperDrawn.Clear();
                foreach (int k in OpenSquare.Core.Rail.SleeperLayout.Distinct(m_SleeperTracks)) m_SleeperDrawn.Add(m_SleeperTurns[k]);
            }

            for (int t = junction.TurnStart; t < junction.TurnStart + junction.TurnCount; t++)
            {
                NetTurn turn = m_LanesFor.Turns[t];
                NetLane from = m_LanesFor.Lanes[turn.From];
                NetLane to = m_LanesFor.Lanes[turn.To];
                if (!from.Type.IsTrack() || !to.Type.IsTrack())
                {
                    continue;
                }

                // Where a tram leaves the street for its own track (#1111) the turn is drawn as the street's.
                if (to.Type == LaneType.LightRail) from = from.Type == LaneType.LightRail ? from : to;

                // A track drawn both ways (a lane each way) has its rails once.
                if (m_SleeperTurns.Contains(t) && !m_SleeperDrawn.Contains(t)) continue;

                float gauge = OpenSquare.Core.Rail.TrackGauges.OrStandard(from.GaugeMm) / 1000f;
                // A tram turn crosses the junction in its corridor's surface, under its rails (#1134).
                bool central = OpenSquare.Core.Rail.CentralRail.Is(from.GaugeMm);
                // Guided tram track of its own (#1283) has its slab through the junction too.
                if (from.Type == LaneType.LightRail || central) m_Builder.AddTramBand(turn.Curve, gauge, from.Surface, anyRoad, deck);
                if (central)
                {
                    // Guided tram track (#1261): a switch's movable blade is drawn along the road it lies for (RailSwitchPresenter,
                    // #1284), so every road's fixed rail starts beyond it.
                    (float railFrom, float railTo) = CentralRailThrough(t, turn);
                    m_Builder.AddCentralRailThrough(turn.Curve, from.Surface, deck, railFrom, railTo);
                    continue;
                }

                m_Builder.AddTrackThrough(turn.Curve, gauge, onBallast: from.Type == LaneType.Rail && !anyRoad, crossing: from.Type == LaneType.Rail && anyRoad,
                    deck, from.Type == LaneType.Rail && !anyRoad ? look : OpenSquare.Core.Rail.TrackLook.Ballasted, glazed);
            }
        }

        /// <summary>
        /// Where a central-rail tram turn's fixed rail runs (#1261, <see cref="OpenSquare.Core.Rail.CentralRail.FixedRail"/>):
        /// all of it, less the blade at each end that is a switch's toe (<see cref="SwitchBlades.AtBlades"/>, #1284).
        /// </summary>
        (float from, float to) CentralRailThrough(int t, in NetTurn turn)
        {
            SwitchBlades.AtBlades(m_LanesFor, t, out bool atStart, out bool atEnd);
            return OpenSquare.Core.Rail.CentralRail.FixedRail(turn.Curve.Length(), SwitchBlades.LengthOf(turn), atStart, atEnd, !atStart && !atEnd);
        }

        readonly List<(Bezier3 Curve, bool Diverging)> m_GuidewayTurns = new List<(Bezier3 Curve, bool Diverging)>();
        readonly List<OpenSquare.Core.Rail.SleeperTrack> m_SleeperTracks = new List<OpenSquare.Core.Rail.SleeperTrack>();
        readonly List<int> m_SleeperTurns = new List<int>();
        readonly HashSet<int> m_SleeperDrawn = new HashSet<int>();

        /// <summary>A railway turn's centre line for <see cref="OpenSquare.Core.Rail.SleeperLayout"/>: a point every 2 m or so (8 to 64 of them).</summary>
        static List<System.Numerics.Vector3> SleeperPath(in Bezier3 curve)
        {
            int steps = math.clamp((int)math.ceil(curve.Length() / 2f), 8, 64);
            var path = new List<System.Numerics.Vector3>(steps + 1);
            for (int i = 0; i <= steps; i++)
            {
                float3 p = curve.Position(i / (float)steps);
                path.Add(new System.Numerics.Vector3(p.x, p.y, p.z));
            }

            return path;
        }

        /// <summary>
        /// Keeps what the builder made as the view's piece, and puts the view in the chunk of its middle
        /// (issue #1124), which is marked to be put together again; a view that draws nothing leaves its chunk.
        /// </summary>
        void Apply(View view)
        {
            m_Builder.ToPiece(view.Piece);
            PlaceAfloat(view);
            if (view.Piece.Empty)
            {
                m_Book.Remove(view);
                return;
            }

            Vector3 centre = view.Piece.Bounds.center;
            m_Book.Place(view, centre.x, centre.z);
        }

        static View GetOrCreate(Dictionary<Entity, View> views, Entity entity)
        {
            if (views.TryGetValue(entity, out View view))
            {
                return view;
            }

            view = new View();
            views.Add(entity, view);
            return view;
        }

        static readonly List<Entity> s_Remove = new List<Entity>();

        void RemoveUnseen(Dictionary<Entity, View> views)
        {
            s_Remove.Clear();
            foreach (KeyValuePair<Entity, View> pair in views)
            {
                if (!pair.Value.Seen)
                {
                    s_Remove.Add(pair.Key);
                }
            }

            foreach (Entity entity in s_Remove)
            {
                m_Book.Remove(views[entity]);
                TakeAfloat(views[entity]);
                views.Remove(entity);
            }
        }

        // ------------------------------------------------------------ chunks (issue #1124)

        /// <summary>One renderer drawing the roads of a square of the map.</summary>
        sealed class Chunk
        {
            public GameObject GameObject;
            public Mesh Mesh;
            public MeshRenderer Renderer;

            /// <summary>
            /// Its far level of detail (#1178), only while one of its roads draws parts near and far
            /// differently (a maglev's guideway): a child renderer of the plain stand-ins, and the
            /// group that switches between the two by the chunk's size on the screen.
            /// </summary>
            public Mesh FarMesh;
            public MeshRenderer FarRenderer;
            public LODGroup Lod;
        }

        /// <summary>
        /// Below this share of the screen's height a chunk with levels of detail draws its far mesh (#1178): a 256 m chunk
        /// about 1.5 km off with the default camera, scaled by the graphics settings' object detail (<c>QualitySettings.lodBias</c>).
        /// </summary>
        const float FarChunkScreenHeight = 0.12f;

        /// <summary>While a city import's streets are coming, its chunks are put together at most this often, seconds (issue #1100).</summary>
        const float HeldChunkSeconds = 1f;

        readonly MeshChunkBook<View> m_Book = new MeshChunkBook<View>();
        readonly Dictionary<long, Chunk> m_Chunks = new Dictionary<long, Chunk>();
        readonly List<long> m_DirtyChunks = new List<long>();
        float m_NextHeldChunks;

        // Reused while a chunk is put together.
        readonly List<Vector3> m_ChunkVertices = new List<Vector3>();
        readonly List<Vector3> m_ChunkNormals = new List<Vector3>();
        readonly List<Vector2> m_ChunkUvs = new List<Vector2>();
        readonly List<(int Start, int End)> m_Drawn = new List<(int Start, int End)>();
        readonly Dictionary<int, List<int>> m_Parts = new Dictionary<int, List<int>>();
        readonly List<int> m_PartKeys = new List<int>();

        /// <summary>
        /// Puts together again the chunks whose roads changed: at once, or while a city import's streets are
        /// still coming (<paramref name="holding"/>) at most once every <see cref="HeldChunkSeconds"/>, so a
        /// chunk its batches keep adding to is put together once a second, not once a batch.
        /// </summary>
        void BuildChunks(bool holding)
        {
            if (m_Book.DirtyCount == 0) return;
            if (holding && Time.unscaledTime < m_NextHeldChunks) return;
            m_NextHeldChunks = Time.unscaledTime + HeldChunkSeconds;
            m_Book.TakeDirty(m_DirtyChunks);
            foreach (long key in m_DirtyChunks) BuildChunk(key);
        }

        /// <summary>
        /// One chunk's roads as one mesh: a submesh for each material they use, the carriageways under snow
        /// in their step's part. Members in the order they came in, so it is put together the same each time.
        /// </summary>
        void BuildChunk(long key)
        {
            IReadOnlyList<View> members = m_Book.Members(key);
            m_Chunks.TryGetValue(key, out Chunk chunk);
            if (members.Count == 0)
            {
                if (chunk != null)
                {
                    DestroyChunk(chunk);
                    m_Chunks.Remove(key);
                }

                return;
            }

            if (chunk == null)
            {
                MeshChunkBook<View>.Unpack(key, out int cx, out int cz);
                var go = new GameObject($"Roads {cx},{cz}");
                go.transform.SetParent(m_ChunkRoot, false);
                var mesh = new Mesh { name = go.name };
                mesh.MarkDynamic();
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = go.AddComponent<MeshRenderer>();
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                chunk = new Chunk { GameObject = go, Mesh = mesh, Renderer = renderer };
                m_Chunks.Add(key, chunk);
            }

            m_ChunkVertices.Clear();
            m_ChunkNormals.Clear();
            m_ChunkUvs.Clear();
            bool levels = false;
            for (int m = 0; m < members.Count; m++)
            {
                RoadMeshPiece piece = members[m].Piece;
                m_ChunkVertices.AddRange(piece.Vertices);
                m_ChunkNormals.AddRange(piece.Normals);
                m_ChunkUvs.AddRange(piece.Uvs);
                levels |= piece.LodRuns.Length > 0;
            }

            // Near (or the only level), then the far one where a road has levels of detail (#1178).
            FillParts(members, far: false);
            WriteChunkMesh(chunk.Mesh, chunk.Renderer);
            if (levels)
            {
                if (chunk.FarRenderer == null)
                {
                    var far = new GameObject("Far");
                    far.transform.SetParent(chunk.GameObject.transform, false);
                    chunk.FarMesh = new Mesh { name = chunk.GameObject.name + " far" };
                    chunk.FarMesh.MarkDynamic();
                    far.AddComponent<MeshFilter>().sharedMesh = chunk.FarMesh;
                    chunk.FarRenderer = far.AddComponent<MeshRenderer>();
                    chunk.FarRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    chunk.Lod = chunk.GameObject.AddComponent<LODGroup>();
                }

                FillParts(members, far: true);
                WriteChunkMesh(chunk.FarMesh, chunk.FarRenderer);
                chunk.FarRenderer.gameObject.SetActive(true);
                chunk.Lod.enabled = true;
                chunk.Lod.SetLODs(new[]
                {
                    new LOD(FarChunkScreenHeight, new Renderer[] { chunk.Renderer }),
                    new LOD(0f, new Renderer[] { chunk.FarRenderer }),
                });
                chunk.Lod.RecalculateBounds();
            }
            else if (chunk.Lod != null)
            {
                // No road here draws levels of detail any more: the near mesh alone, always.
                chunk.Lod.SetLODs(new[] { new LOD(0f, new Renderer[] { chunk.Renderer }) });
                chunk.Lod.enabled = false;
                chunk.FarRenderer.gameObject.SetActive(false);
                chunk.FarMesh.Clear();
                chunk.Renderer.enabled = true;
            }

            ChunksBuilt++;
        }

        /// <summary>
        /// Gathers the members' triangles into <see cref="m_Parts"/>, a part for each material (the carriageways under
        /// snow in their step's part), as drawn near or far off (#1178: a piece's runs for the other level left out).
        /// </summary>
        void FillParts(IReadOnlyList<View> members, bool far)
        {
            foreach (List<int> part in m_Parts.Values) part.Clear();
            int first = 0;
            for (int m = 0; m < members.Count; m++)
            {
                RoadMeshPiece piece = members[m].Piece;
                for (int k = 0; k < piece.SubMeshes.Length; k++)
                {
                    int surface = piece.SubMeshes[k];
                    int step = members[m].Snow > 0 && surface == members[m].Carriageway ? members[m].Snow : 0;
                    int partKey = surface * 16 + step;
                    if (!m_Parts.TryGetValue(partKey, out List<int> part)) m_Parts[partKey] = part = new List<int>();
                    int[] triangles = piece.Triangles[k];
                    LevelOfDetailRuns.Drawn(piece.LodRuns, k, triangles.Length, far, m_Drawn);
                    foreach ((int start, int end) in m_Drawn)
                    {
                        for (int t = start; t < end; t++) part.Add(first + triangles[t]);
                    }
                }

                first += piece.Vertices.Length;
            }
        }

        /// <summary>The chunk's vertices and <see cref="m_Parts"/> into one mesh, a submesh for each material, and the renderer's materials.</summary>
        void WriteChunkMesh(Mesh chunkMesh, MeshRenderer renderer)
        {
            m_PartKeys.Clear();
            foreach (KeyValuePair<int, List<int>> pair in m_Parts)
            {
                if (pair.Value.Count > 0) m_PartKeys.Add(pair.Key);
            }

            m_PartKeys.Sort();
            chunkMesh.Clear();
            chunkMesh.indexFormat = m_ChunkVertices.Count > 65000
                ? UnityEngine.Rendering.IndexFormat.UInt32
                : UnityEngine.Rendering.IndexFormat.UInt16;
            chunkMesh.SetVertices(m_ChunkVertices);
            chunkMesh.SetNormals(m_ChunkNormals);
            chunkMesh.SetUVs(0, m_ChunkUvs);
            chunkMesh.subMeshCount = math.max(1, m_PartKeys.Count);
            var materials = new Material[math.max(1, m_PartKeys.Count)];
            materials[0] = m_Materials[0];
            for (int p = 0; p < m_PartKeys.Count; p++)
            {
                int partKey = m_PartKeys[p];
                int surface = partKey / 16, step = partKey % 16;
                chunkMesh.SetTriangles(m_Parts[partKey], p, calculateBounds: false);
                materials[p] = step > 0 ? SnowMaterial(surface, step) : surface < m_Materials.Length ? m_Materials[surface] : m_Materials[0];
            }

            chunkMesh.RecalculateBounds();
            renderer.sharedMaterials = materials;
        }

        static void DestroyChunk(Chunk chunk)
        {
            Destroy(chunk.GameObject);
            Destroy(chunk.Mesh);
            if (chunk.FarMesh != null) Destroy(chunk.FarMesh);
        }

        void ClearAll()
        {
            foreach (Chunk chunk in m_Chunks.Values)
            {
                DestroyChunk(chunk);
            }

            m_Chunks.Clear();
            m_Book.Clear();
            foreach (Afloat afloat in m_Afloat.Values) afloat.Destroy();
            m_Afloat.Clear();
            m_Segments.Clear();
            m_Nodes.Clear();
            m_Snowy.Clear();
            MovableOpenings.Clear();
        }

        void OnDestroy()
        {
            ClearAll();
            foreach (Material material in m_SnowMaterials.Values) Destroy(material);
            m_SnowMaterials.Clear();
        }
    }
}
