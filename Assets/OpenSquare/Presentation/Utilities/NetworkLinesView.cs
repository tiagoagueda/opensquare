using System.Collections.Generic;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Farming;
using OpenSquare.Core.Terrain;
using OpenSquare.Presentation.Assets;
using OpenSquare.Presentation.Rendering;
using OpenSquare.Simulation.Economy;
using OpenSquare.Simulation.Utilities;
using OpenSquare.Simulation.Zoning;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.Presentation.Utilities
{
    /// <summary>
    /// Draws on the map what had no picture of its own (issue #569). Flood
    /// walls, retaining walls, levees, quays and walled canal banks are
    /// modelled pieces about a metre long (issue #890, <see cref="WallPieces"/>,
    /// the models in <c>core.europe-utilities</c>), turned along the line,
    /// stretched in height from the ground (a quay's or canal's bed, a
    /// retaining wall's low side) to the crest there and sheared to meet at
    /// the bends: a face and its coping, a levee's crest and sides, piers at a
    /// wall's ends and its gates, a gate's sill and, closed, its leaf. They are
    /// laid out again only when the works or the ground change, kept in
    /// instanced batches (<see cref="ModelSet"/>) in cells <see cref="CellM"/>
    /// wide; a cell's pieces are drawn only within <see cref="DetailDistanceM"/>
    /// of the camera (a graphics setting), and beyond it the cell's walls are
    /// drawn as the swept meshes below, built once with the pieces, as a cheap
    /// far view. While their models load, or where no pack has them, a wall is
    /// swept along its line as before (<see cref="UtilityMeshBuilder.AddExtrusion"/>):
    /// concrete to its crest, a grassed bank, a stone face. Also swept: oil
    /// pipelines as a pipe on concrete saddles a metre off the ground; canals'
    /// water at each point's width and its level (#571); irrigation canals are
    /// still bands of water. Worked out again every couple of seconds, from the
    /// sessions the simulation keeps.
    /// </summary>
    public sealed class NetworkLinesView : MonoBehaviour
    {
        const int Pipelines = 0, Walls = 1, Levees = 2, Canals = 3, Irrigation = 4, Quays = 5, Saddles = 6, BucketCount = 7;

        /// <summary>A pipeline's radius, how high its axis runs, and how far apart its saddles stand, metres.</summary>
        const float PipeRadius = 0.4f, PipeAxis = 1.2f, SaddleSpacing = 12f;

        /// <summary>Half a flood wall's thickness, a levee's half crest and its side slope (horizontal per vertical), a quay's half width, metres.</summary>
        const float WallHalf = 0.3f, LeveeHalfCrest = 1.5f, LeveeSlope = 2.5f, QuayHalf = 0.6f;
        const float RebuildSeconds = 2f;

        Mesh m_Mesh;
        readonly UtilityMeshBuilder m_Builder = new UtilityMeshBuilder(BucketCount);
        readonly List<(float, float, UtilityMeshBuilder.ProfileHeight)> m_Profile = new List<(float, float, UtilityMeshBuilder.ProfileHeight)>();
        Material[] m_Materials;
        float m_NextBuild;

        /// <summary>The package of the walls' pieces (Tools/assets/europe_utilities.py).</summary>
        public const string PiecePackage = UtilityView.ModelPackage;

        /// <summary>The walls' pieces are kept in square cells this wide, metres.</summary>
        public const float CellM = 512f;

        /// <summary>The detail distance's default and its choices in the graphics settings, metres.</summary>
        public const float DefaultDetailDistanceM = 4000f;
        public static readonly float[] DetailDistances = { 1000f, 2000f, 4000f, 8000f };

        /// <summary>
        /// How near the camera a cell's walls are drawn as their pieces, metres;
        /// farther cells draw them swept (a graphics setting, <c>UserSettings.WallDetailDistance</c>).
        /// </summary>
        public static float DetailDistanceM = DefaultDetailDistanceM;

        /// <summary>The longest swept piece of a far view, metres, so each lies in the cell of its middle.</summary>
        const float FarPieceM = 64f;

        /// <summary>A cell's walls: their pieces as instanced batches, and the same walls swept, for the far view.</summary>
        sealed class Cell
        {
            public readonly ModelSet Set = new ModelSet();
            public UtilityMeshBuilder Far;
            public Mesh FarMesh;
        }

        readonly List<WallPiece> m_Pieces = new List<WallPiece>();

        /// <summary>The walls by cell.</summary>
        readonly Dictionary<(int, int), Cell> m_Cells = new Dictionary<(int, int), Cell>();

        /// <summary>Model keys of the pieces by short id, for one build (0: no pack has it, or it is still loading).</summary>
        readonly Dictionary<string, uint> m_Keys = new Dictionary<string, uint>();

        /// <summary>What the pieces were last laid out from (the works, the ground, which have their models): laid out again when it changes.</summary>
        long m_Stamp = long.MinValue;

        void Awake()
        {
            m_Mesh = new Mesh { name = "Pipelines, walls and canals" };
            m_Mesh.MarkDynamic();
            m_Materials = new[]
            {
                CityMaterials.Lit(new Color(0.36f, 0.34f, 0.3f), 0.4f),    // pipe, painted steel
                CityMaterials.Lit(new Color(0.68f, 0.67f, 0.64f)),         // concrete walls
                CityMaterials.Lit(new Color(0.42f, 0.53f, 0.3f)),          // grassed levees
                CityMaterials.Lit(new Color(0.2f, 0.45f, 0.75f), 0.6f),       // canal water
                CityMaterials.Lit(new Color(0.4f, 0.7f, 0.9f), 0.6f),         // irrigation water
                CityMaterials.Lit(new Color(0.55f, 0.52f, 0.47f)),         // quay stone
                CityMaterials.Lit(new Color(0.6f, 0.6f, 0.58f)),           // saddles
            };
        }

        void OnDestroy()
        {
            Destroy(m_Mesh);
            foreach (Cell cell in m_Cells.Values)
            {
                if (cell.FarMesh != null) Destroy(cell.FarMesh);
            }
        }

        void LateUpdate()
        {
            if (!MapSession.HasMap)
            {
                return;
            }

            if (Time.unscaledTime >= m_NextBuild)
            {
                m_NextBuild = Time.unscaledTime + RebuildSeconds;
                Build();
            }

            DrawCells();
            DrawMesh(m_Mesh);
        }

        /// <summary>Draws a swept mesh, a material for each of its buckets.</summary>
        void DrawMesh(Mesh mesh)
        {
            for (int i = 0; i < m_Materials.Length; i++)
            {
                if (mesh.subMeshCount > i && mesh.GetSubMesh(i).indexCount > 0)
                {
                    bool solid = i != Canals && i != Irrigation;
                    var rp = new RenderParams(m_Materials[i])
                    {
                        shadowCastingMode = solid ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off,
                        receiveShadows = solid,
                    };
                    Graphics.RenderMesh(rp, mesh, i, Matrix4x4.identity);
                }
            }
        }

        /// <summary>Draws each cell's walls: as their pieces within <see cref="DetailDistanceM"/> of the camera (all of them with no camera), swept beyond it.</summary>
        void DrawCells()
        {
            Camera camera = Camera.main;
            Vector3 eye = camera != null ? camera.transform.position : Vector3.zero;
            float reach = DetailDistanceM;
            foreach (KeyValuePair<(int, int), Cell> cell in m_Cells)
            {
                bool near = true;
                if (camera != null)
                {
                    // From the eye to the nearest point of the cell, its height counted.
                    (int i, int j) = cell.Key;
                    float dx = math.max(0f, math.max(i * CellM - eye.x, eye.x - (i + 1) * CellM));
                    float dz = math.max(0f, math.max(j * CellM - eye.z, eye.z - (j + 1) * CellM));
                    near = dx * dx + dz * dz + eye.y * eye.y <= reach * reach;
                }

                if (near)
                {
                    if (cell.Value.Set.Count > 0) cell.Value.Set.Draw();
                }
                else if (cell.Value.FarMesh != null)
                {
                    DrawMesh(cell.Value.FarMesh);
                }
            }
        }

        /// <summary>The cell a point is in (made when first asked for).</summary>
        Cell CellAt(float x, float z)
        {
            var key = ((int)math.floor(x / CellM), (int)math.floor(z / CellM));
            if (!m_Cells.TryGetValue(key, out Cell cell)) m_Cells[key] = cell = new Cell();
            return cell;
        }

        /// <summary>The far view's builder of the cell the middle of a to b is in.</summary>
        UtilityMeshBuilder FarAt(float3 a, float3 b)
        {
            Cell cell = CellAt((a.x + b.x) * 0.5f, (a.z + b.z) * 0.5f);
            return cell.Far ??= new UtilityMeshBuilder(BucketCount);
        }

        void Build()
        {
            m_Builder.Clear();
            m_Keys.Clear();
            Waterworks works = WaterworksSession.Current;
            long stamp = Stamp(works);
            bool relay = stamp != m_Stamp;
            m_Stamp = stamp;
            if (relay)
            {
                foreach (Cell cell in m_Cells.Values)
                {
                    cell.Set.Clear();
                    cell.Far?.Clear();
                }
            }

            OilPipelines pipelines = OilPipelineSession.Current;
            if (pipelines != null)
            {
                foreach (PipelineSegment s in pipelines.Segments)
                {
                    AddPipe(new float3(s.A.X, 0f, s.A.Z), new float3(s.B.X, 0f, s.B.Z));
                }
            }

            if (works != null)
            {
                foreach (WaterWall w in works.Walls)
                {
                    AddWall(w, relay);
                }

                foreach (WaterCanal c in works.Canals)
                {
                    AddCanal(c, relay);
                }
            }

            IrrigationWorks irrigation = IrrigationSession.Current;
            if (irrigation != null)
            {
                foreach (IrrigationScheme s in irrigation.Schemes)
                {
                    Along(Irrigation, s.Xs, s.Zs, 1.2f, 0.2f);
                }
            }

            m_Builder.ToMesh(m_Mesh);
            if (!relay) return;
            foreach (Cell cell in m_Cells.Values)
            {
                if (cell.Far == null) continue;
                if (cell.FarMesh == null) cell.FarMesh = new Mesh { name = "Walls far away" };

                cell.Far.ToMesh(cell.FarMesh);
                cell.Far = null; // built once a layout; dropped till the next
            }
        }

        /// <summary>A pipe of eight faces along a straight piece, on a concrete saddle every <see cref="SaddleSpacing"/> metres.</summary>
        void AddPipe(float3 a, float3 b)
        {
            m_Profile.Clear();
            for (int k = 0; k <= 8; k++)
            {
                float t = math.PI * 2f * k / 8f + math.PI / 8f;
                m_Profile.Add((math.cos(t) * PipeRadius, PipeAxis + math.sin(t) * PipeRadius, UtilityMeshBuilder.ProfileHeight.Ground));
            }

            m_Builder.AddExtrusion(Pipelines, a, b, m_Profile, centreHeight: PipeAxis);
            float length = math.distance(a.xz, b.xz);
            float yaw = math.atan2(b.x - a.x, b.z - a.z);
            for (float d = SaddleSpacing * 0.5f; d < length; d += SaddleSpacing)
            {
                float3 at = math.lerp(a, b, d / length);
                m_Builder.AddBox(Saddles, at, yaw, new float3(1.2f, PipeAxis - PipeRadius * 0.5f, 0.5f));
            }
        }

        /// <summary>A wall, a levee or a quay along its line as its modelled pieces (laid out when <paramref name="relay"/>); swept while they load.</summary>
        void AddWall(WaterWall w, bool relay)
        {
            if (w.Xs == null || w.Zs == null) return;
            if (!Ready(WallPieces.ModelsOf(w.Kind, w.Type)))
            {
                AddSweptWall(w);
                return;
            }

            if (!relay) return;
            m_Pieces.Clear();
            WallPieces.Layout(w, MapSession.GroundHeight, m_Pieces);
            Place(m_Pieces);
            AddSweptWall(w, far: true);
        }

        /// <summary>Puts pieces in their cells: each its model at its place, turned, sheared at its ends to meet the next piece on a bend, and stretched.</summary>
        void Place(List<WallPiece> pieces)
        {
            foreach (WallPiece p in pieces)
            {
                uint key = KeyOf(p.Model);
                if (key == 0) continue;
                Matrix4x4 shear = Matrix4x4.identity;
                shear.m20 = p.Shear;
                Matrix4x4 world = Matrix4x4.TRS(new Vector3(p.X, p.Y, p.Z), Quaternion.Euler(0f, math.degrees(p.Yaw), 0f), Vector3.one)
                    * shear * Matrix4x4.Scale(new Vector3(p.ScaleX, p.ScaleY, p.ScaleZ));
                CellAt(p.X, p.Z).Set.Add(key, world);
            }
        }

        /// <summary>Whether every one of these models has loaded (asking loads them).</summary>
        bool Ready(List<string> models)
        {
            bool ready = true;
            foreach (string id in models)
            {
                if (KeyOf(id) == 0) ready = false;
            }

            return ready;
        }

        /// <summary>The loaded model of a piece; 0 while it loads (asking loads it) or where no pack has it.</summary>
        uint KeyOf(string id)
        {
            if (m_Keys.TryGetValue(id, out uint key)) return key;
            key = AssetCatalog.Current?.Find(PiecePackage + "/" + id)?.Key ?? 0;
            if (key != 0 && !AssetModels.TryGet(key, out _)) key = 0;
            m_Keys[id] = key;
            return key;
        }

        /// <summary>
        /// A number that changes when what the pieces are laid out from does:
        /// the walls and canals (their lines, crests, feet, gates, breaches and
        /// pounds), the ground's edits, and which have all their models loaded.
        /// </summary>
        long Stamp(Waterworks works)
        {
            unchecked
            {
                long h = 17;
                void Mix(long v) => h = h * 1_000_003 + v;
                void MixF(float v) => Mix(math.asint(v));
                void MixAll(float[] values)
                {
                    Mix(values?.Length ?? -1);
                    if (values == null) return;
                    foreach (float v in values) MixF(v);
                }

                Mix(MapSession.Current?.DeltaRevision ?? 0);
                Mix(AssetCatalog.Current?.GetHashCode() ?? 0);
                if (works == null) return h;
                foreach (WaterWall w in works.Walls)
                {
                    Mix(w.Id);
                    Mix((long)w.Kind << 8 | (long)w.Type << 1 | (w.HighSideLeft ? 1L : 0L));
                    MixAll(w.Xs);
                    MixAll(w.Zs);
                    MixAll(w.Tops);
                    MixAll(w.Feet);
                    MixF(w.TopY);
                    MixF(w.FootY);
                    MixF(w.BreachAlong);
                    MixF(w.BreachWidthM);
                    foreach (WallGate g in w.Gates)
                    {
                        MixF(g.Along);
                        MixF(g.WidthM);
                        Mix(g.Closed ? 1 : 0);
                    }

                    Mix(Ready(WallPieces.ModelsOf(w.Kind, w.Type)) ? 1 : 0);
                }

                foreach (WaterCanal c in works.Canals)
                {
                    Mix(c.Id);
                    Mix((long)c.Bank);
                    MixAll(c.Xs);
                    MixAll(c.Zs);
                    MixAll(c.Widths);
                    MixAll(c.Depths);
                    Mix(c.BreachPound);
                    MixF(c.BreachAlong);
                    MixF(c.BreachWidthM);
                    foreach (CanalPound pound in c.Pounds)
                    {
                        MixF(pound.Level);
                        MixF(pound.ToAlong);
                    }

                    Mix(c.Bank == CanalBank.Walled && Ready(WallPieces.CanalModels()) ? 1 : 0);
                }

                return h;
            }
        }

        /// <summary>
        /// A wall, a levee or a quay swept along its line, from its kind and
        /// heights: while its pieces' models load, or (<paramref name="far"/>)
        /// in its cells' far view, cut into pieces of at most <see cref="FarPieceM"/>.
        /// </summary>
        void AddSweptWall(WaterWall w, bool far = false)
        {
            m_Profile.Clear();
            int bucket;
            float foot = float.IsNaN(w.FootY) ? float.MinValue : w.FootY;
            switch (w.Kind)
            {
                case WallKind.Levee:
                {
                    // An earth bank: its crest 3 m wide, its sides 1 in 2.5, as wide at the toe as its height needs.
                    float toe = LeveeHalfCrest + LeveeSlope * math.max(0.5f, w.MeanHeightM);
                    m_Profile.Add((-toe, 0f, UtilityMeshBuilder.ProfileHeight.Ground));
                    m_Profile.Add((-LeveeHalfCrest, 0.5f, UtilityMeshBuilder.ProfileHeight.Crest));
                    m_Profile.Add((LeveeHalfCrest, 0.5f, UtilityMeshBuilder.ProfileHeight.Crest));
                    m_Profile.Add((toe, 0f, UtilityMeshBuilder.ProfileHeight.Ground));
                    bucket = Levees;
                    break;
                }
                case WallKind.Quay:
                {
                    // A stone face from the dredged bed to the crest, its coping a little wider.
                    UtilityMeshBuilder.ProfileHeight bed = foot > float.MinValue ? UtilityMeshBuilder.ProfileHeight.Foot : UtilityMeshBuilder.ProfileHeight.Ground;
                    m_Profile.Add((-QuayHalf, -0.5f, bed));
                    m_Profile.Add((-QuayHalf, 0.3f, UtilityMeshBuilder.ProfileHeight.Crest));
                    m_Profile.Add((QuayHalf, 0.3f, UtilityMeshBuilder.ProfileHeight.Crest));
                    m_Profile.Add((QuayHalf, -0.5f, bed));
                    bucket = Quays;
                    break;
                }
                default:
                {
                    // A concrete wall to its crest (a flood wall), or holding its high ground down to its low side (a retaining wall).
                    UtilityMeshBuilder.ProfileHeight low = w.Kind == WallKind.Retaining && foot > float.MinValue ? UtilityMeshBuilder.ProfileHeight.Foot : UtilityMeshBuilder.ProfileHeight.Ground;
                    m_Profile.Add((-WallHalf, -0.3f, low));
                    m_Profile.Add((-WallHalf, 0.5f, UtilityMeshBuilder.ProfileHeight.Crest));
                    m_Profile.Add((WallHalf, 0.5f, UtilityMeshBuilder.ProfileHeight.Crest));
                    m_Profile.Add((WallHalf, -0.3f, low));
                    bucket = Walls;
                    break;
                }
            }

            int n = math.min(w.Xs.Length, w.Zs.Length);
            for (int i = 1; i < n; i++)
            {
                // A road's or pad's wall (#571) has its own top and foot at each point: each piece to the higher top and the lower foot of its ends.
                float crest = w.Tops != null ? math.max(w.TopAt(i - 1), w.TopAt(i)) : w.TopY;
                float pieceFoot = w.Feet != null ? math.min(w.FootAt(i - 1), w.FootAt(i)) : foot;
                float3 a = new float3(w.Xs[i - 1], 0f, w.Zs[i - 1]), b = new float3(w.Xs[i], 0f, w.Zs[i]);
                float footY = pieceFoot > float.MinValue && !float.IsNaN(pieceFoot) ? pieceFoot : 0f;
                if (!far)
                {
                    m_Builder.AddExtrusion(bucket, a, b, m_Profile, crestY: crest, footY: footY);
                    continue;
                }

                int parts = math.max(1, (int)math.ceil(math.distance(a.xz, b.xz) / FarPieceM));
                for (int k = 0; k < parts; k++)
                {
                    float3 p0 = math.lerp(a, b, k / (float)parts), p1 = math.lerp(a, b, (k + 1) / (float)parts);
                    FarAt(p0, p1).AddExtrusion(bucket, p0, p1, m_Profile, crestY: crest, footY: footY);
                }
            }
        }

        /// <summary>Metres between the cross-sections a canal is drawn at (#571): its width, depth and level between its points.</summary>
        const float CanalStep = 10f;

        /// <summary>
        /// A canal at each point's own width and depth (issue #571): its water
        /// at its pound's level across its width, widths and depths changing
        /// evenly between the points of its line; walled banks as their
        /// modelled pieces (#890, <see cref="WallPieces.LayoutCanal"/>, laid out
        /// when <paramref name="relay"/>), or while those load as concrete walls
        /// swept from its bed (the level less the depth) to the bank's top.
        /// </summary>
        void AddCanal(WaterCanal c, bool relay)
        {
            if (c.Xs == null || c.Zs == null || c.Xs.Length < 2) return;
            bool pieces = c.Bank == CanalBank.Walled && Ready(WallPieces.CanalModels());
            if (pieces && relay)
            {
                m_Pieces.Clear();
                WallPieces.LayoutCanal(c, MapSession.GroundHeight, m_Pieces);
                Place(m_Pieces);
            }

            int n = math.min(c.Xs.Length, c.Zs.Length);
            float along = 0f;
            for (int i = 1; i < n; i++)
            {
                float3 a = new float3(c.Xs[i - 1], 0f, c.Zs[i - 1]), b = new float3(c.Xs[i], 0f, c.Zs[i]);
                float length = math.distance(a.xz, b.xz);
                int steps = math.clamp((int)math.ceil(length / CanalStep), 1, 512);
                for (int s = 0; s < steps; s++)
                {
                    float t0 = s / (float)steps, t1 = (s + 1) / (float)steps, tm = (t0 + t1) * 0.5f;
                    float half = math.max(0.5f, math.lerp(At(c.Widths, i - 1), At(c.Widths, i), tm) * 0.5f);
                    float depth = math.lerp(At(c.Depths, i - 1), At(c.Depths, i), tm);
                    int pound = c.Pounds.Count > 0 ? c.PoundAt(along + length * tm) : -1;
                    float3 p0 = math.lerp(a, b, t0), p1 = math.lerp(a, b, t1);
                    if (pound < 0)
                    {
                        m_Builder.AddRibbon(Canals, p0, p1, half, 0.2f);
                        continue;
                    }

                    float level = c.Pounds[pound].Level;
                    m_Profile.Clear();
                    m_Profile.Add((-half, 0f, UtilityMeshBuilder.ProfileHeight.Crest));
                    m_Profile.Add((half, 0f, UtilityMeshBuilder.ProfileHeight.Crest));
                    m_Builder.AddExtrusion(Canals, p0, p1, m_Profile, crestY: level);
                    // Walled banks swept: while their pieces load, or as the far view of their cells (once a layout).
                    if (c.Bank != CanalBank.Walled || (pieces && !relay)) continue;
                    UtilityMeshBuilder banks = pieces ? FarAt(p0, p1) : m_Builder;

                    // Walled banks: a wall either side, from the bed to the water plus its freeboard.
                    foreach (float side in new[] { -1f, 1f })
                    {
                        float x = side * (half + WallHalf);
                        m_Profile.Clear();
                        m_Profile.Add((x - WallHalf, 0f, UtilityMeshBuilder.ProfileHeight.Foot));
                        m_Profile.Add((x - WallHalf, 0f, UtilityMeshBuilder.ProfileHeight.Crest));
                        m_Profile.Add((x + WallHalf, 0f, UtilityMeshBuilder.ProfileHeight.Crest));
                        m_Profile.Add((x + WallHalf, 0f, UtilityMeshBuilder.ProfileHeight.Foot));
                        banks.AddExtrusion(Walls, p0, p1, m_Profile, crestY: level + WaterworksDesign.FreeboardM, footY: level - depth);
                    }
                }

                along += length;
            }
        }

        static float At(float[] values, int k) =>
            values == null || values.Length == 0 ? 3f : values[math.clamp(k, 0, values.Length - 1)];

        void Along(int bucket, float[] xs, float[] zs, float halfWidth, float height)
        {
            if (xs == null || zs == null)
            {
                return;
            }

            int n = math.min(xs.Length, zs.Length);
            for (int i = 1; i < n; i++)
            {
                m_Builder.AddRibbon(bucket, new float3(xs[i - 1], 0f, zs[i - 1]), new float3(xs[i], 0f, zs[i]), halfWidth, height);
            }
        }
    }
}
