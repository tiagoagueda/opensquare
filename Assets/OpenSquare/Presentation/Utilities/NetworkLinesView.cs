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
    /// walls, retaining walls, levees and quays are modelled pieces about a
    /// metre long (issue #890, <see cref="WallPieces"/>, the models in
    /// <c>core.europe-utilities</c>), turned along the line and stretched in
    /// height from the ground (a quay's bed, a retaining wall's low side) to
    /// the crest there: a face and its coping, a levee's crest and sides,
    /// piers at a wall's ends and its gates, a gate's sill and, closed, its
    /// leaf. While their models load, or where no pack has them, a wall is
    /// swept along its line as before (<see cref="UtilityMeshBuilder.AddExtrusion"/>):
    /// concrete to its crest, a grassed bank, a stone face. Also swept: oil
    /// pipelines as a pipe on concrete saddles a metre off the ground; canals
    /// at each point's width, their water at its level and walled banks from
    /// the bed (#571); irrigation canals are still bands of water. Worked out
    /// again every couple of seconds, from the sessions the simulation keeps.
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

        readonly List<WallPiece> m_Pieces = new List<WallPiece>();

        /// <summary>The walls' pieces to draw: model and world matrix.</summary>
        readonly List<(uint key, Matrix4x4 world)> m_Placed = new List<(uint, Matrix4x4)>();

        /// <summary>Model keys of the pieces by short id, for one build (0: no pack has it, or it is still loading).</summary>
        readonly Dictionary<string, uint> m_Keys = new Dictionary<string, uint>();

        void Awake()
        {
            m_Mesh = new Mesh { name = "Pipelines, walls and canals" };
            m_Mesh.MarkDynamic();
            m_Materials = new[]
            {
                CityMaterials.Lit(new Color(0.36f, 0.34f, 0.3f), 0.4f),    // pipe, painted steel
                CityMaterials.Lit(new Color(0.68f, 0.67f, 0.64f)),         // concrete walls
                CityMaterials.Lit(new Color(0.42f, 0.53f, 0.3f)),          // grassed levees
                CityMaterials.Unlit(new Color(0.2f, 0.45f, 0.75f)),
                CityMaterials.Unlit(new Color(0.4f, 0.7f, 0.9f)),
                CityMaterials.Lit(new Color(0.55f, 0.52f, 0.47f)),         // quay stone
                CityMaterials.Lit(new Color(0.6f, 0.6f, 0.58f)),           // saddles
            };
        }

        void OnDestroy() => Destroy(m_Mesh);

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

            foreach ((uint key, Matrix4x4 world) in m_Placed)
            {
                AssetModels.Draw(key, world);
            }

            for (int i = 0; i < m_Materials.Length; i++)
            {
                if (m_Mesh.subMeshCount > i && m_Mesh.GetSubMesh(i).indexCount > 0)
                {
                    bool solid = i != Canals && i != Irrigation;
                    var rp = new RenderParams(m_Materials[i])
                    {
                        shadowCastingMode = solid ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off,
                        receiveShadows = solid,
                    };
                    Graphics.RenderMesh(rp, m_Mesh, i, Matrix4x4.identity);
                }
            }
        }

        void Build()
        {
            m_Builder.Clear();
            m_Placed.Clear();
            m_Keys.Clear();
            OilPipelines pipelines = OilPipelineSession.Current;
            if (pipelines != null)
            {
                foreach (PipelineSegment s in pipelines.Segments)
                {
                    AddPipe(new float3(s.A.X, 0f, s.A.Z), new float3(s.B.X, 0f, s.B.Z));
                }
            }

            Waterworks works = WaterworksSession.Current;
            if (works != null)
            {
                foreach (WaterWall w in works.Walls)
                {
                    AddWall(w);
                }

                foreach (WaterCanal c in works.Canals)
                {
                    AddCanal(c);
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

        /// <summary>A wall, a levee or a quay along its line as its modelled pieces; swept while they load.</summary>
        void AddWall(WaterWall w)
        {
            if (w.Xs == null || w.Zs == null) return;
            foreach (WallPieceKind kind in WallPieces.KindsOf(w.Kind, w.Type))
            {
                if (KeyOf(w, kind) == 0)
                {
                    AddSweptWall(w);
                    return;
                }
            }

            m_Pieces.Clear();
            WallPieces.Layout(w, MapSession.GroundHeight, m_Pieces);
            foreach (WallPiece p in m_Pieces)
            {
                var world = Matrix4x4.TRS(new Vector3(p.X, p.Y, p.Z), Quaternion.Euler(0f, math.degrees(p.Yaw), 0f), new Vector3(p.ScaleX, p.ScaleY, p.ScaleZ));
                m_Placed.Add((KeyOf(w, p.Kind), world));
            }
        }

        /// <summary>The loaded model of a piece of this wall; 0 while it loads (asking loads it) or where no pack has it.</summary>
        uint KeyOf(WaterWall w, WallPieceKind kind)
        {
            string id = WallPieces.ModelOf(w.Kind, w.Type, kind);
            if (m_Keys.TryGetValue(id, out uint key)) return key;
            key = AssetCatalog.Current?.Find(PiecePackage + "/" + id)?.Key ?? 0;
            if (key != 0 && !AssetModels.TryGet(key, out _)) key = 0;
            m_Keys[id] = key;
            return key;
        }

        /// <summary>A wall, a levee or a quay swept along its line, from its kind and heights: while its pieces' models load.</summary>
        void AddSweptWall(WaterWall w)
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
                m_Builder.AddExtrusion(bucket, new float3(w.Xs[i - 1], 0f, w.Zs[i - 1]), new float3(w.Xs[i], 0f, w.Zs[i]), m_Profile,
                    crestY: crest, footY: pieceFoot > float.MinValue && !float.IsNaN(pieceFoot) ? pieceFoot : 0f);
            }
        }

        /// <summary>Metres between the cross-sections a canal is drawn at (#571): its width, depth and level between its points.</summary>
        const float CanalStep = 10f;

        /// <summary>
        /// A canal at each point's own width and depth (issue #571): its water
        /// at its pound's level across its width, and walled banks as concrete
        /// walls from its bed (the level less the depth) to the bank's top,
        /// widths and depths changing evenly between the points of its line.
        /// </summary>
        void AddCanal(WaterCanal c)
        {
            if (c.Xs == null || c.Zs == null || c.Xs.Length < 2) return;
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
                    if (c.Bank != CanalBank.Walled) continue;

                    // Walled banks: a wall either side, from the bed to the water plus its freeboard.
                    foreach (float side in new[] { -1f, 1f })
                    {
                        float x = side * (half + WallHalf);
                        m_Profile.Clear();
                        m_Profile.Add((x - WallHalf, 0f, UtilityMeshBuilder.ProfileHeight.Foot));
                        m_Profile.Add((x - WallHalf, 0f, UtilityMeshBuilder.ProfileHeight.Crest));
                        m_Profile.Add((x + WallHalf, 0f, UtilityMeshBuilder.ProfileHeight.Crest));
                        m_Profile.Add((x + WallHalf, 0f, UtilityMeshBuilder.ProfileHeight.Foot));
                        m_Builder.AddExtrusion(Walls, p0, p1, m_Profile, crestY: level + WaterworksDesign.FreeboardM, footY: level - depth);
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
