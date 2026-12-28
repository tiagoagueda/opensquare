using System.Collections.Generic;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Terrain;
using OpenSquare.Presentation.Assets;
using OpenSquare.Presentation.Rendering;
using OpenSquare.Presentation.Terrain;
using OpenSquare.Simulation.Roads;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.Presentation.Roads
{
    /// <summary>
    /// Draws the movable bridges (#39) as the simulation runs them
    /// (<see cref="MovableBridgeSession"/>): at each end of the movable span a
    /// barrier on each side of the deck, down from the moment the bridge warns
    /// until it is shut again, with red lights flashing (the level crossing's
    /// post and arm, <see cref="CrossingBarrierModel"/>; boxes while it loads); on a road built with
    /// the bridge tool, the moving span itself (two bascule leaves tipping up
    /// from their hinges, a swing span turning on its pier, a lift span rising
    /// between its towers). Movable assets (Tower Bridge) move their own
    /// leaves: this publishes the bridges for <see cref="MovableBridgeParts"/>.
    /// Reads the simulation only.
    /// </summary>
    public sealed class MovableBridgePresenter : MonoBehaviour
    {
        const float PivotHeight = 1.05f, BoomSeconds = 6f;

        static readonly Color PostColor = new(0.55f, 0.56f, 0.58f), BoomWhite = new(0.95f, 0.95f, 0.93f), BoomRed = new(0.85f, 0.12f, 0.1f),
            LightRed = new(1f, 0.12f, 0.08f);

        readonly Dictionary<int, float> m_Lowered = new();
        readonly List<Matrix4x4> m_Posts = new(), m_White = new(), m_Red = new(), m_Lights = new();
        readonly Matrix4x4[] m_Buffer = new Matrix4x4[1023];
        Mesh m_Cube;
        readonly CrossingBarrierModel m_Model = new();

        void Awake() => m_Cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");

        void LateUpdate()
        {
            MovableBridges bridges = MovableBridgeSession.Bridges;
            MovableBridgeParts.Publish(bridges);
            m_Posts.Clear();
            m_White.Clear();
            m_Red.Clear();
            m_Lights.Clear();
            bool flash = (Time.time % 1f) < 0.5f;
            float dt = Time.deltaTime;
            bool model = false, asked = false;
            foreach (MovableBridge b in bridges.All)
            {
                if (!asked)
                {
                    model = m_Model.Ready();
                    asked = true;
                }

                m_Lowered.TryGetValue(b.Id, out float lowered);
                lowered = math.clamp(lowered + (b.TrafficStopped ? dt : -dt) / BoomSeconds, 0f, 1f);
                m_Lowered[b.Id] = lowered;
                DrawBarriers(b, lowered, b.TrafficStopped || lowered > 0.01f, flash, model);
                if (b.Site.Key != null && b.Site.Key.StartsWith("road:", System.StringComparison.Ordinal)) DrawSpan(b);
            }

            Render(m_Posts, PostColor, true);
            Render(m_White, BoomWhite, true);
            Render(m_Red, BoomRed, true);
            Render(m_Lights, LightRed, false);
            m_Model.Render();
        }

        static (float3 along, float3 right, float3 centre) Frame(in MovableBridgeSite s)
        {
            (float ax, float az) = s.Along;
            var along = new float3(ax, 0f, az);
            return (along, new float3(az, 0f, -ax), new float3(s.X, s.Y, s.Z));
        }

        /// <summary>Two barriers at each end of the span, a little back from it, each boom reaching across half the deck.</summary>
        void DrawBarriers(MovableBridge b, float lowered, bool lightsOn, bool flash, bool model)
        {
            (float3 along, float3 right, float3 centre) = Frame(b.Site);
            float half = b.Site.Width * 0.5f, up = 1f;
            float boom = math.max(1f, half - 0.5f);
            foreach (float end in new[] { -1f, 1f })
            {
                float3 at = centre + along * end * (b.Site.Span * 0.5f + 6f);
                foreach (float side in new[] { -1f, 1f })
                {
                    float3 post = at + right * side * (half - 0.3f);
                    if (model)
                    {
                        // The lights face the traffic coming up to the span from this end.
                        m_Model.Add(post, -right * side, along * end, boom, lowered, lightsOn, flash);
                        continue;
                    }

                    m_Posts.Add(Matrix4x4.TRS(post + new float3(0f, PivotHeight * 0.5f + 0.1f, 0f), Quaternion.identity, new Vector3(0.2f, PivotHeight + 0.2f, 0.2f)));
                    float angle = math.radians(88f) * (1f - lowered);
                    float3 across = -right * side;
                    float3 reach = across * math.cos(angle) + new float3(0f, up, 0f) * math.sin(angle);
                    float3 pivot = post + new float3(0f, PivotHeight, 0f);
                    Quaternion turn = Quaternion.LookRotation(reach, math.abs(reach.y) > 0.99f ? (Vector3)across : Vector3.up);
                    const int stripes = 6;
                    for (int i = 0; i < stripes; i++)
                    {
                        float a = boom * i / stripes, c = boom * (i + 1) / stripes;
                        (i % 2 == 0 ? m_Red : m_White).Add(Matrix4x4.TRS(pivot + reach * ((a + c) * 0.5f), turn, new Vector3(0.09f, 0.09f, c - a)));
                    }

                    if (lightsOn)
                    {
                        m_Lights.Add(Matrix4x4.TRS(post + new float3(0f, 2.1f, 0f) + along * (flash ? 0.25f : -0.25f), Quaternion.identity, Vector3.one * 0.22f));
                    }
                }
            }
        }

        /// <summary>
        /// A road-built movable span as it moves: the pieces the roads' presenter built from the road itself
        /// (<see cref="MovableOpenings.LeavesOf"/>, #1765), tipped about their hinges, turned about the pivot pier or lifted.
        /// </summary>
        void DrawSpan(MovableBridge b)
        {
            List<MovableOpenings.Leaf> leaves = MovableOpenings.LeavesOf(b.Site.Key);
            Material[] materials = MovableOpenings.Materials;
            if (leaves == null || materials == null) return;
            (float3 _, float3 right, float3 _) = Frame(b.Site);
            float tide = MapSession.HasMap ? TideClock.RiseNow(MapSession.Current.Definition) : 0f;
            foreach (MovableOpenings.Leaf leaf in leaves)
            {
                Matrix4x4 moved = leaf.Piece >= 0 ? leaf.Frame * Posed(MovableMotion.Pose(leaf.Span, leaf.Piece, b.Openness)) * leaf.Frame.inverse : b.Site.Kind switch
                {
                    MovableKind.Bascule => About(leaf.Hinge, Quaternion.AngleAxis(leaf.End * b.MotionNow, right)),
                    MovableKind.Swing => About(leaf.Hinge, Quaternion.AngleAxis(b.MotionNow, Vector3.up)),
                    _ => Matrix4x4.Translate(new Vector3(0f, b.MotionNow, 0f)),
                };
                // A floating span leaves the fixed road's height for the sea's as it opens; its hulls are always on it (#1765).
                DrawPiece(leaf.Mesh, leaf.SubMeshes, leaf.OnTide ? Matrix4x4.Translate(new Vector3(0f, tide * b.Openness, 0f)) * moved : moved, materials);
                if (leaf.Hull != null) DrawPiece(leaf.Hull, leaf.HullSubMeshes, Matrix4x4.Translate(new Vector3(0f, tide, 0f)) * moved, materials);
            }

            if (leaves.Count > 0 && leaves[0].Piece >= 0 && m_Cube != null) DrawCables(leaves[0], b.Openness, materials[RoadMeshBuilder.CableSubMesh]);
        }

        static void DrawPiece(Mesh mesh, List<int> subMeshes, Matrix4x4 at, Material[] materials)
        {
            foreach (int m in subMeshes)
            {
                if (m >= materials.Length || materials[m] == null) continue;
                Graphics.RenderMesh(new RenderParams(materials[m]) { shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On, receiveShadows = true }, mesh, m, at);
            }
        }

        readonly List<(System.Numerics.Vector3 From, System.Numerics.Vector3 To)> m_Cables = new();

        /// <summary>The cables that pull a folding bridge up, from its masts to its panels where they are now.</summary>
        void DrawCables(MovableOpenings.Leaf leaf, float open, Material material)
        {
            if (material == null) return;
            foreach (float side in new[] { -1f, 1f })
            {
                MovableMotion.Cables(leaf.Span, open, side, m_Cables);
                foreach ((System.Numerics.Vector3 from, System.Numerics.Vector3 to) in m_Cables)
                {
                    Vector3 a = leaf.Frame.MultiplyPoint3x4(Of(from)), b = leaf.Frame.MultiplyPoint3x4(Of(to)), way = b - a;
                    if (way.sqrMagnitude < 1e-4f) continue;
                    float half = RoadMeshBuilder.MovingCableHalf * 2f;
                    Graphics.RenderMesh(new RenderParams(material), m_Cube, 0, Matrix4x4.TRS((a + b) * 0.5f, Quaternion.LookRotation(way, leaf.Frame.GetColumn(0)), new Vector3(half, half, way.magnitude)));
                }
            }
        }

        static Vector3 Of(System.Numerics.Vector3 v) => new(v.X, v.Y, v.Z);

        /// <summary>A pose as a matrix in the span's own frame.</summary>
        static Matrix4x4 Posed(MovablePose pose)
        {
            Vector4 Way(System.Numerics.Vector3 v)
            {
                Vector3 turned = Of(pose.Turn(v));
                return new Vector4(turned.x, turned.y, turned.z, 0f);
            }

            Vector3 at = Of(pose.At(System.Numerics.Vector3.Zero));
            return new Matrix4x4(Way(System.Numerics.Vector3.UnitX), Way(System.Numerics.Vector3.UnitY), Way(System.Numerics.Vector3.UnitZ), new Vector4(at.x, at.y, at.z, 1f));
        }

        /// <summary>A turn about a point.</summary>
        static Matrix4x4 About(Vector3 point, Quaternion turn) => Matrix4x4.TRS(point, turn, Vector3.one) * Matrix4x4.Translate(-point);

        void Render(List<Matrix4x4> matrices, Color color, bool lit)
        {
            if (matrices.Count == 0 || m_Cube == null) return;
            var parameters = new RenderParams(lit ? CityMaterials.Lit(color) : CityMaterials.Unlit(color))
            {
                shadowCastingMode = lit ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off,
                receiveShadows = lit,
            };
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
