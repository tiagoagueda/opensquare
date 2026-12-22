using System.Collections.Generic;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Rendering;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Presentation.Rendering;
using OpenSquare.Presentation.Utilities;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Traffic;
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
    /// when the lanes follow a road edit. The movable blades of guided tram
    /// switches (<see cref="SwitchBlades"/>, #1284) follow the traffic and have
    /// a mesh of their own, rebuilt while one moves.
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

        readonly UtilityMeshBuilder m_BladeBuilder = new UtilityMeshBuilder(1);
        readonly TrafficBladeSource m_Traffic = new TrafficBladeSource();
        List<SwitchBlade> m_Blades = new List<SwitchBlade>();
        Mesh m_BladeMesh;
        OpenSquare.Core.Traffic.TrafficNetwork m_LinkedTo;
        bool m_BladesMoved;
        uint m_BuiltVersion = uint.MaxValue;
        LaneNetwork m_BuiltLanes;

        /// <summary>Waits for the lanes to follow a road edit before the switches are laid again (issue #1124).</summary>
        readonly LaneLag m_LaneLag = new LaneLag();

        void Awake()
        {
            m_Mesh = new Mesh { name = "Railway switches" };
            m_Mesh.MarkDynamic();
            m_BladeMesh = new Mesh { name = "Guided tram switch blades" };
            m_BladeMesh.MarkDynamic();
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
            Destroy(m_BladeMesh);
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
            MoveBlades(TrafficSystem.Of(world));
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
                    TrackSwitches.Roads(network, s, out List<System.Numerics.Vector3> straight, out List<System.Numerics.Vector3> diverging);
                    if (lane.RailKind > 0 && RailRules.Current.LookOf((RailKind)(lane.RailKind - 1)) == TrackLook.Tube)
                    {
                        m_Tube.Add(TubeSwitch.Of(straight, diverging));
                        continue;
                    }

                    foreach (SwitchPart part in SwitchParts.Of(s.Size, lane.GaugeMm, straight, diverging, s.Loop))
                    {
                        if (part.Kind == SwitchPartKind.Blade && CentralRail.Is(lane.GaugeMm)) continue; // MoveBlades draws it
                        int bucket = part.Kind == SwitchPartKind.Frog ? Frog : part.Kind == SwitchPartKind.PointMachine ? Machine : Steel;
                        var centre = new float3(part.Centre.X, part.Centre.Y, part.Centre.Z);
                        m_Builder.AddBoxAt(bucket, centre, part.Centre.Y + part.Base, part.Yaw, new float3(part.Size.X, part.Size.Y, part.Size.Z));
                    }
                }
            }

            m_Builder.ToMesh(m_Mesh);
            m_Tube.ToMesh(m_TubeMesh);

            // Blades that were there before the edit keep lying as they did.
            List<SwitchBlade> before = m_Blades;
            m_Blades = SwitchBlades.Find(network);
            SwitchBlades.Keep(before, m_BladeLanes, m_Blades, network);
            m_BladeLanes = network;
            m_LinkedTo = null;
            m_BladesMoved = true;
        }

        LaneNetwork m_BladeLanes;

        /// <summary>The guided tram switches' blades (#1284) follow the traffic, at its speed; drawn where they lie.</summary>
        void MoveBlades(TrafficSim sim)
        {
            if (m_Blades.Count == 0 && !m_BladesMoved) return;
            if (sim != null && m_Blades.Count > 0)
            {
                if (!ReferenceEquals(m_LinkedTo, sim.Network))
                {
                    m_LinkedTo = sim.Network;
                    SwitchBlades.Link(m_Blades, m_BladeLanes, sim.Network);
                    m_FollowedTick = sim.Tick;
                }

                // The blade moves in the traffic's time: still while the game is paused, faster when it runs fast.
                float seconds = sim.Tick > m_FollowedTick ? (sim.Tick - m_FollowedTick) / (float)OpenSquare.Core.SimConstants.TicksPerSecond : 0f;
                m_FollowedTick = sim.Tick;
                m_Traffic.Sim = sim;
                foreach (SwitchBlade blade in m_Blades) m_BladesMoved |= blade.Follow(m_Traffic, seconds);
            }

            if (m_BladesMoved)
            {
                m_BladesMoved = false;
                m_BladeBuilder.Clear();
                foreach (SwitchBlade blade in m_Blades)
                {
                    foreach (SwitchPart part in blade.Parts())
                    {
                        m_BladeBuilder.AddBoxAt(0, new float3(part.Centre.X, part.Centre.Y, part.Centre.Z), part.Centre.Y + part.Base, part.Yaw,
                            new float3(part.Size.X, part.Size.Y, part.Size.Z));
                    }
                }

                m_BladeBuilder.ToMesh(m_BladeMesh);
            }

            if (m_Blades.Count > 0 && m_BladeMesh.subMeshCount > 0 && m_BladeMesh.GetSubMesh(0).indexCount > 0)
            {
                Graphics.RenderMesh(new RenderParams(m_Materials[Steel]), m_BladeMesh, 0, Matrix4x4.identity);
            }
        }

        ulong m_FollowedTick;

        Mesh m_TubeMesh;
        Material m_TubeMaterial;
        readonly TubeSwitchMesh m_Tube = new TubeSwitchMesh();
    }
}
