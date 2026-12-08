using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transport;
using OpenSquare.Simulation.Roads;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    /// <summary>
    /// The whole bill of a roundabout and of a road rebuilt (issue #886; M13 wave 2): the paving
    /// and supplements, and the earthworks, wider deck and walls that are paid after the work.
    /// <see cref="BuildRoundaboutCommand"/> and <see cref="SetCrossSectionCommand"/> refuse what
    /// the city cannot pay of the same sum, and the card by the cursor shows it before the click,
    /// so what the card says is what the click is checked against. The state's work costs the
    /// city nothing: the bill is 0 when the owner is not the municipality.
    /// </summary>
    public static class RoadBills
    {
        /// <summary>
        /// What the municipality would pay for <paramref name="plan"/> (a valid roundabout plan):
        /// the ring and, worked out on the ground as it is, its earthworks. 0 in the scenario
        /// editor and where the ring is the state's.
        /// </summary>
        public static long RoundaboutCents(RoundaboutPlan plan, TerraformContext context)
        {
            if (plan == null || !plan.Valid || plan.Ring == null || context == TerraformContext.ScenarioEditor) return 0;
            if (RoadCosts.OwnerOf(plan.Ring) != TransportOwner.Municipal) return 0;
            return plan.Construction.Total + (long)math.round(RoadNetworkEditor.EstimateRoundaboutEarthworks(plan, context).Cost * 100.0);
        }

        /// <summary>
        /// What the municipality would pay to rebuild <paramref name="segment"/> as
        /// <paramref name="section"/>: the change of paving and supplements, and the extra
        /// earthworks, deck and walls. Lines of another level under the road stay as they are
        /// unless done as the state (<paramref name="asState"/>), as the command keeps them.
        /// 0 in the scenario editor, where the road becomes the state's, or for no road.
        /// </summary>
        public static long RebuildCents(EntityManager em, Entity segment, CrossSection section, TerraformContext context, bool asState)
        {
            if (section == null || context == TerraformContext.ScenarioEditor || !em.Exists(segment) || !em.HasComponent<RoadSegment>(segment)) return 0;
            if (RoadCosts.OwnerOf(section) != TransportOwner.Municipal) return 0;
            CrossSection old = SegmentCrossSection.Read(em, segment);
            CrossSection becomes = asState ? section : OpenSquare.Simulation.Utilities.UtilityEditor.KeepStateModules(old, section);
            long bill = RoadCosts.Upgrade(old, becomes, em.GetComponentData<RoadSegment>(segment).Length).Total;
            if (RoadNetworkEditor.PlanCrossSection(em, segment, becomes, context, out TerraformResult planned, out RoadGrading.StructureResult works))
            {
                bill += (long)math.round((planned.Cost + works.Cost) * 100.0);
            }

            return bill;
        }
    }
}
