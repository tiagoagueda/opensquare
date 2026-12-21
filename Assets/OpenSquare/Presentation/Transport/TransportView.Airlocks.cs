using System.Collections.Generic;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Transport;
using OpenSquare.Presentation.Rendering;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.Presentation.Transport
{
    /// <summary>
    /// A vacuum tube station's airlocks (issue #1179, <see cref="TubeView"/>): where
    /// the tube meets the station, one just beyond each end of the platform, a
    /// widened steel chamber round the tube the platform serves, with a door at
    /// each end. Between them the pods dock at the platform. Laid with the
    /// platforms (when the railways, the stations or the map change) and drawn
    /// instanced, up to four chambers and eight doors a station.
    /// </summary>
    public sealed partial class TransportView
    {
        static readonly Color AirlockColor = new(0.72f, 0.74f, 0.78f);
        static readonly Color AirlockDoorColor = new(0.95f, 0.5f, 0.1f);

        /// <summary>A door's width and height, metres, and how far it stands proud of the chamber's end.</summary>
        const float DoorWidth = 2.2f, DoorHeight = 2.6f, DoorDepth = 0.06f;

        readonly List<Matrix4x4> m_Airlocks = new(), m_AirlockDoors = new();
        Mesh m_Cylinder;

        void ClearAirlocks()
        {
            m_Airlocks.Clear();
            m_AirlockDoors.Clear();
        }

        /// <summary>
        /// The station's airlocks, at each end of its platform: round the tube beside it, and round the
        /// twin tube across the line, which has its own platform there; none where no tube runs.
        /// </summary>
        void LayAirlocks(EntityManager em, Vector3 position, float yaw, TransportFacilityType type)
        {
            Quaternion turn = Quaternion.Euler(0f, yaw, 0f);
            float near = type.Depth * 0.5f + TransportFacilityType.PlatformGap + TransportFacilityType.PlatformWidth * 0.5f;
            (double before, double after) = TubeView.AirlockCentres(type.PlatformMetres);
            foreach (double along in new[] { before, after })
            {
                Vector3 middle = position + turn * new Vector3((float)along, 0f, near);
                const float reach = 30f;
                Entity track = Simulation.Roads.RoadNetworkEditor.FindSegment(em, new float3(middle.x, 0f, middle.z), reach, out float t, Core.Roads.Lanes.TrackNetwork.Rail);
                if (track == Entity.Null) continue;
                Core.Roads.Lanes.CrossSection section = Core.Roads.SegmentCrossSection.Read(em, track);
                if (!(Core.Roads.Lanes.RailSections.RailOf(section) is RailCrossSection rail) || RailRules.Current.LookOf(rail.Kind) != TrackLook.Tube) continue;
                Core.Roads.Bezier3 curve = em.GetComponentData<Core.Roads.RoadSegment>(track).Curve;
                float3 at = curve.Position(t), direction = math.normalizesafe(curve.Derivative(t), new float3(0f, 0f, 1f));
                double edge = Core.Roads.Lanes.RailSections.PlatformEdge(section);
                AddAirlock(at, direction, position.x, position.z, edge);
                // The twin tube across the line (a single tube has none).
                if (TubeView.ServedTubeOffset(edge) > 0.1) AddAirlock(at, direction, 2f * at.x - position.x, 2f * at.z - position.z, edge);
            }
        }

        /// <summary>One airlock round the tube on the side of the railway towards (<paramref name="towardsX"/>, <paramref name="towardsZ"/>), and its two doors.</summary>
        void AddAirlock(float3 at, float3 direction, float towardsX, float towardsZ, double edge)
        {
            if (!TubeView.AirlockAt(at.x, at.y, at.z, direction.x, direction.z, towardsX, towardsZ, edge, out double x, out double y, out double z)) return;
            var centre = new Vector3((float)x, (float)y, (float)z);
            Quaternion facing = Quaternion.LookRotation(direction);
            float across = (float)(TubeView.TubeRadius * 2.0 * TubeView.AirlockWidening), length = (float)TubeView.AirlockLength;
            // Unity's cylinder stands along its Y, 2 m tall and 1 m across: laid along the track.
            m_Airlocks.Add(Matrix4x4.TRS(centre, facing * Quaternion.Euler(90f, 0f, 0f), new Vector3(across, length * 0.5f, across)));
            foreach (float end in new[] { -1f, 1f })
            {
                Vector3 door = centre + (Vector3)direction * (end * (length * 0.5f + DoorDepth * 0.5f));
                m_AirlockDoors.Add(Matrix4x4.TRS(door, facing, new Vector3(DoorWidth, DoorHeight, DoorDepth)));
            }
        }

        void DrawAirlocks()
        {
            if (m_Airlocks.Count == 0) return;
            if (m_Cylinder == null) m_Cylinder = Resources.GetBuiltinResource<Mesh>("Cylinder.fbx");
            DrawInstanced(m_Cylinder, m_Airlocks, AirlockColor);
            DrawInstanced(m_Cube, m_AirlockDoors, AirlockDoorColor);
        }

        void DrawInstanced(Mesh mesh, List<Matrix4x4> matrices, Color colour)
        {
            if (mesh == null) return;
            var parameters = new RenderParams(CityMaterials.Lit(colour, 0.4f)) { shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On, receiveShadows = true };
            for (int start = 0; start < matrices.Count; start += Batch)
            {
                int count = Mathf.Min(Batch, matrices.Count - start);
                matrices.CopyTo(start, m_Buffer, 0, count);
                parameters.worldBounds = InstanceBounds.Of(mesh, m_Buffer, 0, count);
                GraphicsGuard.RenderMeshInstanced(parameters, mesh, 0, m_Buffer, count);
            }
        }
    }
}
