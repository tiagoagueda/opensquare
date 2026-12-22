using System.Collections.Generic;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Transport;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Presentation.Roads
{
    /// <summary>
    /// Vacuum tube stations' docks (#1179, <see cref="TubeView.DockOnCurve"/>): beside each
    /// tube station's platform, between its airlocks, the tube is drawn with its upper half
    /// glass even on a closed line, so the pods docked there are seen. Worked out again when
    /// the stations change (<see cref="TransportEditor.Version"/>) and whenever the segments
    /// are synced (the railways changed); a segment whose docks changed is drawn again, as
    /// one with a movable span opening is (<see cref="GapsOf"/>).
    /// </summary>
    public sealed partial class RoadMeshPresenter
    {
        /// <summary>Each tube segment's docking stretches, fractions of its drawn curve.</summary>
        readonly Dictionary<Entity, List<float2>> m_TubeDocks = new Dictionary<Entity, List<float2>>();
        uint m_DocksTransport = uint.MaxValue;

        /// <summary>True when the stations changed since the docks were last worked out.</summary>
        bool TubeDocksChanged(EntityManager em)
        {
            uint version = TransportEditor.Version(em);
            if (version == m_DocksTransport) return false;
            m_DocksTransport = version;
            return true;
        }

        /// <summary>Finds every tube station's docking stretch on the tube segments beside its platform.</summary>
        void CollectTubeDocks(EntityManager em)
        {
            foreach (List<float2> list in m_TubeDocks.Values) list.Clear();
            foreach ((Entity _, TransportFacility f) in TransportEditor.Facilities(em))
            {
                TransportFacilityType type = TransportCatalog.Type(f.Type.ToString());
                if (type == null || type.Airlocks <= 0 || !(type.PlatformMetres > 0f) || type.IsUndergroundStation) continue;
                float near = type.Depth * 0.5f + TransportFacilityType.PlatformGap + TransportFacilityType.PlatformWidth * 0.5f;
                float2 middle = f.Position.xz + f.Forward * near;
                float2 along = new float2(math.cos(f.Yaw), -math.sin(f.Yaw));   // the building's +X, along its platform
                float half = type.PlatformMetres * 0.5f;
                // The middle and both ends: a platform may reach over the end of one segment onto the next.
                foreach (float a in new[] { 0f, -half, half })
                {
                    float2 p = middle + along * a;
                    Entity segment = RoadNetworkEditor.FindSegment(em, new float3(p.x, 0f, p.y), 30f, out float t, TrackNetwork.Rail);
                    if (segment == Entity.Null || !em.HasComponent<RoadSegment>(segment)) continue;
                    if (!RoadMeshBuilder.IsTube(SegmentCrossSection.Read(em, segment))) continue;
                    RoadSegment s = em.GetComponentData<RoadSegment>(segment);
                    float range = math.max(1e-4f, s.EndT - s.StartT);
                    float drawn = math.max(0.01f, s.Length - s.StartTrim - s.EndTrim);
                    bool sameWay = math.dot(s.Curve.Derivative(t).xz, along) >= 0f;
                    if (!TubeView.DockOnCurve((t - s.StartT) / range, sameWay, a, type.PlatformMetres, drawn, out double from, out double to)) continue;
                    if (!m_TubeDocks.TryGetValue(segment, out List<float2> list)) m_TubeDocks[segment] = list = new List<float2>();
                    list.Add(new float2((float)from, (float)to));
                }
            }
        }

        /// <summary>A stamp of a segment's docks, 0 for none.</summary>
        int DocksOf(Entity segment)
        {
            if (!m_TubeDocks.TryGetValue(segment, out List<float2> list) || list.Count == 0) return 0;
            int hash = 17;
            foreach (float2 d in list)
            {
                hash = hash * 31 + (int)(d.x * 10000f);
                hash = hash * 31 + (int)(d.y * 10000f);
            }

            return hash == 0 ? 1 : hash;
        }

        /// <summary>Hands the builder the docks of the segment it is about to draw.</summary>
        void DocksTo(RoadMeshBuilder builder, Entity segment)
        {
            builder.TubeDocks.Clear();
            if (m_TubeDocks.TryGetValue(segment, out List<float2> list)) builder.TubeDocks.AddRange(list);
        }
    }
}
