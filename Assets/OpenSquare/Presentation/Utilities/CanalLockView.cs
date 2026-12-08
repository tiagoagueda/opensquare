using OpenSquare.Core.Setup;
using OpenSquare.Core.Shipping;
using OpenSquare.Core.Terrain;
using OpenSquare.Presentation.Rendering;
using OpenSquare.Simulation.Shipping;
using OpenSquare.Simulation.Utilities;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.Presentation.Utilities
{
    /// <summary>
    /// Draws the canals' locks and weirs (issue #842, <see cref="Waterworks.LockPieces"/>):
    /// each navigable lock's chamber walls, its gates (open towards the side
    /// its water stands at, all shut while it fills or empties, as its
    /// <see cref="CanalLockGate"/> works), the lock-keeper's cottage; each
    /// weir's sill and apron. A lock out of use is drawn in the palette's bad
    /// tone. The canal tool's preview (<see cref="Preview"/>) shows where its
    /// locks would go. The water itself is play-time water, drawn with the terrain.
    /// </summary>
    public sealed class CanalLockView : MonoBehaviour
    {
        const int Stone = 0, Gates = 1, Cottage = 2, Roof = 3, Weir = 4, Damaged = 5, Buckets = 6;

        /// <summary>The canal the canal tool would dig, whose locks are shown; null for none.</summary>
        public static CanalPlan Preview
        {
            get => s_Preview;
            set
            {
                if (s_Preview == value) return;
                s_Preview = value;
                s_PreviewChanged = true;
            }
        }

        static CanalPlan s_Preview;
        static bool s_PreviewChanged;

        readonly UtilityMeshBuilder m_Builder = new UtilityMeshBuilder(Buckets);
        readonly UtilityMeshBuilder m_PreviewBuilder = new UtilityMeshBuilder(1);
        Mesh m_Mesh, m_PreviewMesh;
        Material[] m_Materials;
        Material m_PreviewMaterial;
        long m_Stamp = long.MinValue;
        Tools.PathTool m_Tool;

        void Awake()
        {
            m_Mesh = new Mesh { name = "Canal locks" };
            m_PreviewMesh = new Mesh { name = "Canal locks preview" };
            m_Materials = new[]
            {
                CityMaterials.Lit(new Color(0.58f, 0.55f, 0.5f)),     // chamber walls, dressed stone
                CityMaterials.Lit(new Color(0.3f, 0.24f, 0.18f)),     // gates, tarred timber
                CityMaterials.Lit(new Color(0.86f, 0.83f, 0.76f)),    // the cottage's walls
                CityMaterials.Lit(new Color(0.45f, 0.25f, 0.2f)),     // its roof
                CityMaterials.Lit(new Color(0.66f, 0.65f, 0.62f)),    // weirs, concrete
                ViewColours.Lit(ViewTone.Bad),
            };
            m_PreviewMaterial = ViewColours.Unlit(ViewTone.Mark);
        }

        void OnDestroy()
        {
            Destroy(m_Mesh);
            Destroy(m_PreviewMesh);
        }

        void LateUpdate()
        {
            Waterworks works = MapSession.HasMap ? WaterworksSession.Current : null;
            if (works != null)
            {
                long stamp = Stamp(works);
                if (stamp != m_Stamp)
                {
                    m_Stamp = stamp;
                    Build(works);
                }

                for (int i = 0; i < Buckets; i++)
                {
                    if (m_Mesh.subMeshCount > i && m_Mesh.GetSubMesh(i).indexCount > 0)
                    {
                        Graphics.RenderMesh(new RenderParams(m_Materials[i]), m_Mesh, i, Matrix4x4.identity);
                    }
                }
            }

            // The preview stands only while the canal tool is open.
            if (s_Preview != null)
            {
                if (m_Tool == null) m_Tool = GetComponent<Tools.PathTool>();
                string tool = m_Tool != null ? m_Tool.Spec?.Id : null;
                if (tool == null || !tool.StartsWith("waterworks.canal.", System.StringComparison.Ordinal)) Preview = null;
            }

            if (s_PreviewChanged)
            {
                s_PreviewChanged = false;
                BuildPreview(s_Preview);
            }

            if (s_Preview != null && m_PreviewMesh.subMeshCount == 1 && m_PreviewMesh.GetSubMesh(0).indexCount > 0)
            {
                var rp = new RenderParams(m_PreviewMaterial) { shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off };
                Graphics.RenderMesh(rp, m_PreviewMesh, 0, Matrix4x4.identity);
            }
        }

        /// <summary>What the locks look like now: the canals, each lock's size and damage, and each gate's state.</summary>
        static long Stamp(Waterworks works)
        {
            unchecked
            {
                long h = 17;
                foreach (WaterCanal c in works.Canals)
                {
                    h = h * 31 + c.Id;
                    h = h * 31 + c.Locks.Count;
                    for (int k = 0; k < c.Locks.Count; k++)
                    {
                        CanalLock l = c.Locks[k];
                        h = h * 31 + (long)l.Damage;
                        h = h * 31 + l.Chambers;
                        h = h * 31 + (long)math.round(l.Upper * 10f);
                        CanalLockGate gate = CanalLockSession.Gate(c.Id, k);
                        h = h * 31 + (gate == null ? 0 : (gate.ChamberUp ? 1 : 2) + (gate.Working ? 4 : 0));
                    }
                }

                return h;
            }
        }

        void Build(Waterworks works)
        {
            m_Builder.Clear();
            foreach (WaterCanal c in works.Canals)
            {
                for (int k = 0; k < c.Locks.Count; k++)
                {
                    CanalLock l = c.Locks[k];
                    CanalLockGate gate = CanalLockSession.Gate(c.Id, k);
                    foreach (LockPiece p in Waterworks.LockPieces(c, l, gate != null && gate.ChamberUp, gate != null && gate.Working))
                    {
                        int bucket = p.Kind switch
                        {
                            LockPieceKind.Gate => Gates,
                            LockPieceKind.Cottage => Cottage,
                            LockPieceKind.Weir => Weir,
                            _ => Stone,
                        };

                        if (l.Damaged && p.Kind == LockPieceKind.Gate) bucket = Damaged;
                        Add(m_Builder, bucket, p);
                    }
                }
            }

            m_Builder.ToMesh(m_Mesh);
        }

        void BuildPreview(CanalPlan plan)
        {
            m_PreviewBuilder.Clear();
            WaterCanal c = Waterworks.Unbuilt(plan);
            if (c != null)
            {
                foreach (CanalLock l in c.Locks)
                {
                    foreach (LockPiece p in Waterworks.LockPieces(c, l)) Add(m_PreviewBuilder, 0, p);
                }
            }

            m_PreviewBuilder.ToMesh(m_PreviewMesh);
        }

        /// <summary>A piece as a box; a cottage with its roof on top.</summary>
        static void Add(UtilityMeshBuilder b, int bucket, in LockPiece p)
        {
            var centre = new float3(p.X, 0f, p.Z);
            b.AddBoxAt(bucket, centre, p.BaseY, p.Yaw, new float3(p.SizeX, p.SizeY, p.SizeZ));
            if (p.Kind == LockPieceKind.Cottage && bucket == Cottage)
            {
                b.AddBoxAt(Roof, centre, p.BaseY + p.SizeY, p.Yaw, new float3(p.SizeX + 0.8f, 1.6f, p.SizeZ + 0.8f));
                b.AddBoxAt(Roof, centre, p.BaseY + p.SizeY + 1.6f, p.Yaw, new float3(p.SizeX * 0.5f, 1.2f, p.SizeZ + 0.8f));
            }
        }
    }
}
