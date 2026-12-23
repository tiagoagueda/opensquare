using System.Collections.Generic;
using OpenSquare.Core.Regions;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Roads.Markings;
using OpenSquare.Core.Roads.Paint;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Surfaces;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Surfaces;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.Presentation.Roads
{
    /// <summary>
    /// What changes a road's paint without changing the road (issue #1406): the marking style of the city's region,
    /// the centre and edge lines chosen for it (<see cref="RoadNetwork.PaintVersion"/>) and the stretches of lane the
    /// player coloured (<see cref="SurfaceKind.LaneTint"/>). Only the roads it touches are drawn again.
    /// </summary>
    public sealed partial class RoadMeshPresenter
    {
        RoadMarkingStyle m_Style;
        uint m_PaintVersion, m_PaintLayerVersion;

        /// <summary>Whether paint changed since the last look; every road is drawn again only when the whole style did.</summary>
        bool PaintChanged(EntityManager em)
        {
            m_Builder.LineChoices ??= segment => LinesOf(segment);
            bool changed = false;
            RoadMarkingStyle style = RoadMarkingStyles.Active;
            if (!ReferenceEquals(style, m_Style))
            {
                if (m_Style != null)
                {
                    foreach (View view in m_Segments.Values) view.Revision = 0;
                    foreach (View view in m_Nodes.Values) view.Revision = 0;
                    changed = true;
                }

                m_Style = style;
            }

            if (m_NetworkQuery.TryGetSingleton(out RoadNetwork network) && network.PaintVersion != m_PaintVersion)
            {
                m_PaintVersion = network.PaintVersion;
                changed = true;
            }

            uint layer = SurfaceLayerState.Find(em)?.Version ?? 0u;
            if (layer != m_PaintLayerVersion)
            {
                m_PaintLayerVersion = layer;
                changed = true;
            }

            return changed;
        }

        /// <summary>The lines chosen for a road of the lane network, read from the road as it is now.</summary>
        (CentreLineChoice, EdgeLineChoice) LinesOf(int segment)
        {
            if (m_World == null || !m_World.IsCreated) return default;
            EntityManager em = m_World.EntityManager;
            Entity[] roads = LaneNetworkSystem.Get(em)?.Segments;
            if (roads == null || segment < 0 || segment >= roads.Length || !em.Exists(roads[segment]) || !em.HasComponent<RoadCrossSectionInfo>(roads[segment])) return default;
            RoadCrossSectionInfo info = em.GetComponentData<RoadCrossSectionInfo>(roads[segment]);
            return (info.CentreLine, info.EdgeLine);
        }

        /// <summary>The coloured stretches on a road, oldest first.</summary>
        static IEnumerable<SurfaceItem> TintsOn(EntityManager em, Entity segment)
        {
            SurfaceLayer layer = SurfaceLayerState.Find(em);
            if (layer == null || layer.Anchored == 0) yield break;
            foreach (SurfaceItem item in layer.OnSegment(PersistentIds.Of(em, segment)))
            {
                if (item.Kind == SurfaceKind.LaneTint) yield return item;
            }
        }

        /// <summary>A stamp of the coloured stretches a road is drawn with; 0 for none.</summary>
        static int PaintOf(EntityManager em, Entity segment)
        {
            int stamp = 0;
            foreach (SurfaceItem item in TintsOn(em, segment))
            {
                unchecked
                {
                    stamp = stamp * 31 + (int)item.Id;
                    stamp = stamp * 31 + (int)math.hash(item.Points[0]) * 7 + (int)math.hash(item.Points[item.Points.Length - 1]);
                }
            }

            return stamp;
        }

        /// <summary>Gives the builder the road's coloured stretches, as shares of what is drawn between its junctions' trims.</summary>
        static void TintsTo(RoadMeshBuilder builder, EntityManager em, Entity segment, in RoadSegment road, CrossSection section)
        {
            builder.TintSpans.Clear();
            float drawn = math.max(0.01f, road.Length - road.StartTrim - road.EndTrim);
            foreach (SurfaceItem item in TintsOn(em, segment))
            {
                if (!RoadPaint.Stretch(item, section, out int strip, out float from, out float to)) continue;
                float t0 = math.saturate((from - road.StartTrim) / drawn), t1 = math.saturate((to - road.StartTrim) / drawn);
                // Painted to within a step of the junction: to its edge, with no bare sliver left.
                if (t0 * drawn < 1f) t0 = 0f;
                if ((1f - t1) * drawn < 1f) t1 = 1f;
                if (t1 > t0) builder.TintSpans.Add(new RoadMeshBuilder.TintSpan(strip, t0, t1, RoadPaints.TintOf(item.Material)));
            }
        }
    }
}
