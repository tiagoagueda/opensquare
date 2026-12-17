using System.Collections.Generic;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Rendering;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Presentation.Rendering;
using OpenSquare.Presentation.Utilities;
using OpenSquare.Simulation.Roads;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.Presentation.Roads
{
    /// <summary>
    /// Railway switches (#1147): the blades from the toe to their heel, the
    /// frog where the inner rails cross, the check rails opposite it and the
    /// point machine beside the toe, laid along the switch's own length from
    /// its size (<see cref="RailSwitches.Layout"/>). Which turns are switches
    /// is <see cref="TrackSwitches"/>; where the parts lie is
    /// <see cref="SwitchParts"/>; this only draws them. Display only; rebuilt
    /// when the lanes follow a road edit.
    ///
    /// <para>A vacuum tube's switch has no blades to show: it is drawn as a
    /// widened tube round both roads, from the toe to where the two tubes part
    /// (<see cref="TubeSwitch"/>, #1179).</para>
    /// </summary>
    public sealed class RailSwitchPresenter : MonoBehaviour
    {
        const int Steel = 0, Frog = 1, Machine = 2, Buckets = 3;

        readonly UtilityMeshBuilder m_Builder = new UtilityMeshBuilder(Buckets);
        readonly Material[] m_Materials = new Material[Buckets];
        Mesh m_Mesh;
        uint m_BuiltVersion = uint.MaxValue;
        LaneNetwork m_BuiltLanes;

        /// <summary>Waits for the lanes to follow a road edit before the switches are laid again (issue #1124).</summary>
        readonly LaneLag m_LaneLag = new LaneLag();

        void Awake()
        {
            m_Mesh = new Mesh { name = "Railway switches" };
            m_Mesh.MarkDynamic();
            m_Materials[Steel] = CityMaterials.Lit(new Color(0.62f, 0.60f, 0.58f));
            m_Materials[Frog] = CityMaterials.Lit(new Color(0.33f, 0.31f, 0.30f));
            m_Materials[Machine] = CityMaterials.Lit(new Color(0.52f, 0.53f, 0.50f));
            m_TubeMesh = new Mesh { name = "Vacuum tube switches" };
            m_TubeMesh.MarkDynamic();
            // The tube's own steel (RoadMeshPresenter's rails and tube, RoadMeshBuilder.RailSubMesh).
            m_TubeMaterial = CityMaterials.Lit(new Color(0.55f, 0.56f, 0.58f), 0.7f);
        }

        void OnDestroy()
        {
            Destroy(m_Mesh);
            Destroy(m_TubeMesh);
        }

        void LateUpdate()
        {
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated || !MapSession.HasMap)
            {
                return;
            }

            EntityManager em = world.EntityManager;
            uint version = RoadNetworkEditor.GetVersion(em);
            LaneNetworkSingleton lanes = LaneNetworkSystem.Get(em);
            bool build = m_LaneLag.ShouldBuild(version != m_BuiltVersion, lanes?.Network != m_BuiltLanes,
                lanes?.Network != null && lanes.Network.RoadVersion != version, Time.frameCount);
            if (build && !RoadImport.Holding(em))
            {
                m_BuiltVersion = version;
                m_BuiltLanes = lanes?.Network;
                Rebuild(lanes?.Network);
            }

            if (m_TubeMesh.vertexCount > 0) Graphics.RenderMesh(new RenderParams(m_TubeMaterial), m_TubeMesh, 0, Matrix4x4.identity);
            if (m_Mesh.subMeshCount < Buckets) return;
            for (int b = 0; b < Buckets; b++)
            {
                if (m_Mesh.GetSubMesh(b).indexCount > 0) Graphics.RenderMesh(new RenderParams(m_Materials[b]), m_Mesh, b, Matrix4x4.identity);
            }
        }

        void Rebuild(LaneNetwork network)
        {
            m_Builder.Clear();
            m_Tube.Clear();
            if (network != null)
            {
                foreach (TrackSwitch s in TrackSwitches.Find(network))
                {
                    NetLane lane = network.Lanes[network.Turns[s.Diverging].From];
                    List<System.Numerics.Vector3> straight = TrackSwitches.Road(network, s.Straight, s.Facing);
                    List<System.Numerics.Vector3> diverging = TrackSwitches.Road(network, s.Diverging, s.Facing);
                    if (lane.RailKind > 0 && RailRules.Current.LookOf((RailKind)(lane.RailKind - 1)) == TrackLook.Tube)
                    {
                        m_Tube.Add(TubeSwitch.Of(straight, diverging));
                        continue;
                    }

                    foreach (SwitchPart part in SwitchParts.Of(s.Size, lane.GaugeMm, straight, diverging))
                    {
                        int bucket = part.Kind == SwitchPartKind.Frog ? Frog : part.Kind == SwitchPartKind.PointMachine ? Machine : Steel;
                        var centre = new float3(part.Centre.X, part.Centre.Y, part.Centre.Z);
                        m_Builder.AddBoxAt(bucket, centre, part.Centre.Y + part.Base, part.Yaw, new float3(part.Size.X, part.Size.Y, part.Size.Z));
                    }
                }
            }

            m_Builder.ToMesh(m_Mesh);
            m_Tube.ToMesh(m_TubeMesh);
        }

        Mesh m_TubeMesh;
        Material m_TubeMaterial;
        readonly TubeSwitchMesh m_Tube = new TubeSwitchMesh();
    }
}
