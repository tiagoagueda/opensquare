using OpenSquare.Core.Rail;
using Unity.Entities;

namespace OpenSquare.Core.Roads.Lanes
{
    // The road segment entity overloads, apart so the rest of TrackJunctionRoom builds without Unity (#1242).
    public static partial class TrackJunctionRoom
    {
        /// <summary>As <see cref="SwitchRadiusOf(CrossSection)"/>, for a road segment entity.</summary>
        public static float SwitchRadiusOf(EntityManager em, Entity segment)
        {
            if (!em.HasComponent<RoadCrossSectionInfo>(segment))
            {
                return 0f;
            }

            RoadCrossSectionInfo info = em.GetComponentData<RoadCrossSectionInfo>(segment);
            string id = info.PresetId.ToString();
            RailCrossSection rail = string.IsNullOrEmpty(id) ? null : RailPresets.Get(id);
            return rail == null ? 0f : RailSwitches.Of(RailSwitches.ForLine(rail.Kind, info.SpeedLimit))?.Radius ?? 0f;
        }

        /// <summary>As <see cref="RadiusOf(CrossSection)"/>, for a road segment entity (its preset id only).</summary>
        public static float RadiusOf(EntityManager em, Entity segment)
        {
            if (!em.HasComponent<RoadCrossSectionInfo>(segment))
            {
                return 0f;
            }

            string id = em.GetComponentData<RoadCrossSectionInfo>(segment).PresetId.ToString();
            RailCrossSection rail = string.IsNullOrEmpty(id) ? null : RailPresets.Get(id);
            return rail == null ? 0f : RailRules.Current.MinCurveRadius(rail.Kind, 0f, rail.GaugeMm);
        }
    }
}
