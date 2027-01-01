using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    /// <summary>
    /// A footbridge or cycle bridge in place of the level crossing at a point (#1765;
    /// <see cref="RoadNetworkEditor.PlanCrossingBridge"/>): the path that crosses there is taken up over the road or railway,
    /// with ramps, stairs, or stairs and lifts at its ends, and the crossing goes. The old path's stretch is taken away as part
    /// of the work; the ramps, bridge and lifts are priced as any others. Refused whole, with <see cref="Reason"/>, where it
    /// has no room or the city cannot pay.
    /// </summary>
    public sealed class BuildCrossingBridgeCommand : ISimCommand, IGovernedCommand, IIssuedCommand, IValidatedCommand
    {
        /// <summary>The crossing is looked for this near the point, metres.</summary>
        public const float Radius = 5f;

        public readonly float3 Point;
        public readonly CrossingEnds Ends;
        public readonly BridgeStyle BridgeStyle;
        public readonly BridgeForm BridgeForm;
        public readonly BridgePierForm BridgePiers;
        [Net.RulesOnly(TerraformContext.Game)] public readonly TerraformContext Context;

        internal BridgeAsk Bridges => new BridgeAsk(BridgeStyle, BridgeForm, BridgePiers);

        [Net.NotSent] public int Issuer { get; set; } = GovernanceActors.LocalPlayer;

        public int SegmentsCreated { get; private set; }

        /// <summary>The ramps, stairs and bridge, and the lifts, cents.</summary>
        public long CostCents { get; private set; }
        public long LiftCents { get; private set; }

        /// <summary>Why it was not built (translated or marked for it), or null.</summary>
        public string Reason { get; private set; }

        /// <summary>The path is the municipality's; what it crosses stays as it is.</summary>
        public string Permission => Permissions.RoadsBuild;

        public BuildCrossingBridgeCommand(float3 point, CrossingEnds ends, BridgeAsk bridges = default) : this(point, ends, bridges, GameSession.TerraformContext)
        {
        }

        public BuildCrossingBridgeCommand(float3 point, CrossingEnds ends, BridgeAsk bridges, TerraformContext context)
        {
            Point = point;
            Ends = ends;
            BridgeStyle = bridges.Style;
            BridgeForm = bridges.Form;
            BridgePiers = bridges.Pier;
            Context = context;
        }

        public string Validate() => !math.all(math.isfinite(Point)) ? "Point is not a place" : Ends > CrossingEnds.Lifts ? "Ends is not a kind of ends" : Bridges.Wrong();

        /// <summary>The bridge in place of the crossing at <paramref name="node"/>, or why it cannot be, what is still locked included.</summary>
        public static CrossingBridgePlan Plan(EntityManager em, Entity node, CrossingEnds ends, in BridgeAsk bridges, TerraformContext context)
        {
            CrossingBridgePlan plan = RoadNetworkEditor.PlanCrossingBridge(em, node, ends, bridges, context);
            foreach ((FreePathRoad road, CrossSection _) in plan.Roads)
            {
                if (plan.Reason == null && BuildRoadCommand.BridgeRefusal(em, road.Curve, context == TerraformContext.ScenarioEditor) is string locked) plan.Reason = Translations.T(locked);
            }

            return plan;
        }

        /// <summary>What the municipality would pay for <paramref name="plan"/>; 0 in the scenario editor.</summary>
        public static long BillCents(EntityManager em, CrossingBridgePlan plan, TerraformContext context, List<Core.Forestry.ForestStands.Felling> wood = null)
        {
            if (context == TerraformContext.ScenarioEditor || plan.Reason != null) return 0;
            long cents = LiftsCents(plan);
            wood ??= new List<Core.Forestry.ForestStands.Felling>();
            using (RoadNetworkEditor.AsIfGone(plan.Path))
            {
                foreach ((FreePathRoad road, CrossSection section) in plan.Roads)
                {
                    cents += RoadBills.RoadCents(em, road.Curve, section, road.Vertical, context, out Core.Forestry.ForestStands.Felling felled, shape: road.Shape);
                    wood.Add(felled);
                }
            }

            return math.max(0L, cents - Simulation.Zoning.WoodlandWorks.SharedCents(wood));   // #1823
        }

        static long LiftsCents(CrossingBridgePlan plan)
        {
            long cents = 0;
            foreach ((float3 foot, float3 deck) in plan.Lifts) cents += StreetLifts.BuildCostCents(plan.Lift, deck.y - foot.y, math.distance(foot.xz, deck.xz));
            return cents;
        }

        public void Apply(EntityManager entityManager, ulong tick)
        {
            Entity node = RoadNetworkEditor.FindNode(entityManager, Point, Radius);
            CrossingBridgePlan plan = Plan(entityManager, node, Ends, Bridges, Context);
            bool editor = Context == TerraformContext.ScenarioEditor;
            if (plan.Reason != null)
            {
                Reason = plan.Reason;
                return;
            }

            var wood = new List<Core.Forestry.ForestStands.Felling>();
            long bill = BillCents(entityManager, plan, Context, wood);
            if (FellingPermit.Refuse(Issuer, wood.ToArray()) is string permit)   // the whole bridge is one work (#1823)
            {
                Reason = permit;
                return;
            }

            if (!RoadCharges.CanAfford(TransportOwner.Municipal, bill))
            {
                Reason = RoadCharges.Refuse(entityManager, Issuer, Translations.Mark("The city cannot afford this path."));
                return;
            }

            if (!RoadNetworkEditor.ClearCrossing(entityManager, plan))
            {
                // TRANSLATORS: why a footbridge cannot take the place of a level crossing
                Reason = Translations.Mark("The path cannot be cut where the bridge would start.");
                return;
            }

            foreach ((FreePathRoad piece, CrossSection section) in plan.Roads)
            {
                var road = new BuildRoadCommand(piece.Curve, Context, section, piece.Vertical, shape: piece.Shape) { Issuer = Issuer };
                road.Apply(entityManager, tick);
                SegmentsCreated += road.SegmentsCreated;
                CostCents += road.CostCents + road.StructureCents;
                if (road.SegmentsCreated == 0) Reason ??= road.Reason ?? Translations.Mark("Part of the path could not be built.");
            }

            foreach ((float3 foot, float3 deck) in plan.Lifts)
            {
                StreetLiftEditor.PlaceAtDeck(entityManager, plan.Lift, foot, deck, editor, out long cost);
                LiftCents += cost;
            }

            if (LiftCents > 0) EconomySession.Current?.Budget.Pay("construction:transport", LiftCents);
        }
    }
}
