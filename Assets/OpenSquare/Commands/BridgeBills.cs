using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transport;
using OpenSquare.Simulation.Roads;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    /// <summary>What a rebuild of a road does to the ground and to the bridges it runs on, before it is done (#1765).</summary>
    public struct WideningPlan
    {
        /// <summary>Why the bridge cannot take the lanes, in English for the UI to translate; null when it can.</summary>
        public string Refusal;

        /// <summary>The ground beside it, its walls and its bridges' wider deck, cents of the municipality's.</summary>
        public long Cents;

        /// <summary>Of <see cref="Cents"/>, the walls and the deck, when the bridge is made wider; 0 when it is not.</summary>
        public long BridgeCents;

        /// <summary>Days the wider structure takes, at the game's construction speed.</summary>
        public int BridgeDays;
    }

    /// <summary>The bridges' part of a road's rebuild, as <see cref="SetCrossSectionCommand"/> will find it, for the lane editor (#1765).</summary>
    public static class BridgeBills
    {
        public static WideningPlan Widening(EntityManager em, Entity segment, CrossSection section, TerraformContext context, bool closeRoad)
        {
            var plan = new WideningPlan();
            if (section == null || !em.Exists(segment) || !em.HasComponent<RoadSegment>(segment)) return plan;
            if (context != TerraformContext.ScenarioEditor) section = BridgeOperations.KeepLines(em, segment, SegmentCrossSection.Read(em, segment), section, out _);
            plan.Refusal = RoadNetworkEditor.BridgeSectionRefusal(em, segment, section);
            if (plan.Refusal != null || context == TerraformContext.ScenarioEditor || RoadCosts.OwnerOf(section) != TransportOwner.Municipal) return plan;
            if (!RoadNetworkEditor.PlanCrossSection(em, segment, section, context, out TerraformResult ground, out RoadGrading.StructureResult works)) return plan;
            plan.Cents = (long)math.round((ground.Cost + works.Cost) * 100.0);
            if (works.Bridges.DeckArea <= 0.0) return plan;
            plan.BridgeCents = (long)math.round(works.Cost * 100.0);
            bool phased = !closeRoad && section.Lanes.Count >= 2;
            plan.BridgeDays = ConstructionSpeeds.NowDays(RoadWorksRules.Current.WideningDays(works.Bridges, phased));
            return plan;
        }
    }
}
