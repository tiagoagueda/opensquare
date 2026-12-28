using System.Collections.Generic;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transport;
using OpenSquare.Core.Underground;
using OpenSquare.Simulation.Utilities;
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
        /// the ring and, worked out on the ground as it is, its earthworks, less what the ring it takes
        /// the place of gives back (issue #737; never under 0). 0 in the scenario
        /// editor and where the ring is the state's.
        /// </summary>
        public static long RoundaboutCents(RoundaboutPlan plan, TerraformContext context)
        {
            if (plan == null || !plan.Valid || plan.Ring == null || context == TerraformContext.ScenarioEditor) return 0;
            if (RoadCosts.OwnerOf(plan.Ring) != TransportOwner.Municipal) return 0;
            long old = plan.Replaces != null && RoadCosts.OwnerOf(plan.Replaces.Section) == TransportOwner.Municipal ? plan.OldRingCents : 0;
            return math.max(0L, plan.Construction.Total + plan.TunnelCents + (long)math.round(RoadNetworkEditor.EstimateRoundaboutEarthworks(plan, context).Cost * 100.0) - old);
        }

        /// <summary>
        /// What the municipality would pay to rebuild <paramref name="segment"/> as
        /// <paramref name="section"/>: the change of paving and supplements, and the extra
        /// earthworks, deck and walls. Lines of another level under the road stay as they are
        /// unless done as the state (<paramref name="asState"/>), as the command keeps them.
        /// 0 in the scenario editor, where the road becomes the state's, or for no road.
        /// Keeping a lane open adds its traffic management (<see cref="TrafficManagementCents"/>),
        /// which closing the road (<paramref name="closeRoad"/>) saves. In a tunnel, lanes that need
        /// wider bores add the tunnel's works (#1758), which close it: then no traffic management.
        /// </summary>
        public static long RebuildCents(EntityManager em, Entity segment, CrossSection section, TerraformContext context, bool asState, bool closeRoad = false)
        {
            if (section == null || context == TerraformContext.ScenarioEditor || !em.Exists(segment) || !em.HasComponent<RoadSegment>(segment)) return 0;
            if (RoadCosts.OwnerOf(section) != TransportOwner.Municipal) return 0;
            CrossSection old = SegmentCrossSection.Read(em, segment);
            CrossSection becomes = asState ? section : OpenSquare.Simulation.Utilities.UtilityEditor.KeepStateModules(old, section);
            // In a tunnel its lines stay, and lanes that need wider bores are tunnel works (#1758), as the command has it.
            Simulation.Underground.TunnelLanePlan tunnel = TunnelPlan(em, segment, ref becomes, context);
            becomes = BridgeOperations.KeepLines(em, segment, old, becomes, out _); // and on a bridge (#1765)
            long bill = RoadCosts.Upgrade(old, becomes, em.GetComponentData<RoadSegment>(segment).Length).Total;
            bill += tunnel.Works ? tunnel.Cents : TrafficManagementCents(em, old, becomes, bill, context, closeRoad);
            if (RoadNetworkEditor.PlanCrossSection(em, segment, becomes, context, out TerraformResult planned, out RoadGrading.StructureResult works))
            {
                bill += (long)math.round((planned.Cost + works.Cost) * 100.0);
            }

            return bill;
        }

        /// <summary>
        /// What rebuilding <paramref name="segment"/> as <paramref name="section"/> is for the tunnel it runs in
        /// (#1758), as <see cref="SetCrossSectionCommand"/> finds it: its price as tunnel works, their days, or why
        /// it cannot be. For the lane editor and the card by the cursor, before anything is rebuilt. An empty plan
        /// outside a tunnel. <paramref name="setUp"/> false: an earlier piece of the same rebuild pays for setting
        /// the works up.
        /// </summary>
        public static Simulation.Underground.TunnelLanePlan TunnelPlan(EntityManager em, Entity segment, CrossSection section, TerraformContext context, bool asState, bool? setUp = null)
        {
            if (section == null || !em.Exists(segment) || !em.HasComponent<RoadSegment>(segment)) return default;
            CrossSection old = SegmentCrossSection.Read(em, segment);
            CrossSection becomes = asState || context == TerraformContext.ScenarioEditor ? section : OpenSquare.Simulation.Utilities.UtilityEditor.KeepStateModules(old, section);
            return TunnelPlan(em, segment, ref becomes, context, setUp);
        }

        static Simulation.Underground.TunnelLanePlan TunnelPlan(EntityManager em, Entity segment, ref CrossSection becomes, TerraformContext context, bool? setUp = null)
        {
            if (!Simulation.Underground.UndergroundTunnels.IsInTunnel(em, segment)) return default;
            CrossSection old = SegmentCrossSection.Read(em, segment);
            if (context != TerraformContext.ScenarioEditor) becomes = Simulation.Underground.TunnelOperationsSystem.KeepLines(old, becomes, out _);
            return Simulation.Underground.TunnelOperationsSystem.PlanLanes(em, segment, old, becomes.WithMappedTracksOf(old), context, null, setUp);
        }

        /// <summary>
        /// What keeping a lane open through the rebuild of a road adds to its price of
        /// <paramref name="worksCents"/> (issue #730): signs, cones and barriers, put up twice.
        /// Nothing where the works close the road, take no time (the scenario editor, the
        /// instant-construction cheat), rework no strip, or are on railway track.
        /// </summary>
        public static long TrafficManagementCents(EntityManager em, CrossSection old, CrossSection becomes, long worksCents, TerraformContext context, bool closeRoad)
        {
            if (closeRoad || worksCents <= 0 || becomes == null || becomes.Network != TrackNetwork.Road || becomes.Lanes.Count < 2) return 0;
            if (context != TerraformContext.Game || RoadWorksSystem.ReworkedWidth(old, becomes) <= 0f) return 0;
            RoadWorksSystem.Schedule(em, context, 1, out _, out int days);
            return days > 0 ? RoadWorksRules.Current.TrafficManagementCents(worksCents, true) : 0;
        }

        /// <summary>
        /// What a street drawn as <paramref name="curve"/> costs its owner, <paramref name="plan"/> being
        /// <see cref="RoadNetworkEditor.Plan(EntityManager, Bezier3, CrossSection, RoadVerticalMode, TerraformContext, DigMethod?, TunnelLayout, RoadShape)"/>
        /// of it: the paving and supplements, or the plan's whole total (with its earthworks, bridges and
        /// tunnels, paid after the road is built) when that is more and the city pays. The sum the road,
        /// grid and parallel commands check the balance against (M13 wave 3).
        /// </summary>
        public static long StreetCents(RoadPlan plan, CrossSection section, in Bezier3 curve)
        {
            section ??= RoadNetworkEditor.DefaultCrossSection();
            Bezier3 flat = curve;
            flat.A.y = flat.B.y = flat.C.y = flat.D.y = 0f;
            long cents = UtilityEditor.RoadBuildCost(section, flat, flat.Length()).Total;
            if (plan != null && plan.Valid && RoadCosts.OwnerOf(section) == TransportOwner.Municipal)
            {
                cents = math.max(cents, (long)math.round(plan.TotalCost * 100.0));
            }

            return cents;
        }

        /// <summary>
        /// What the road command asks of the balance for <paramref name="curve"/> built as
        /// <paramref name="section"/>: <see cref="StreetCents"/> of its plan. 0 in the scenario editor.
        /// </summary>
        public static long RoadCents(EntityManager em, in Bezier3 curve, CrossSection section, RoadVerticalMode vertical,
            TerraformContext context, DigMethod? dig = null, TunnelLayout layout = TunnelLayout.Auto, RoadShape shape = default)
        {
            if (context == TerraformContext.ScenarioEditor) return 0;
            section ??= RoadNetworkEditor.DefaultCrossSection();
            RoadPlan plan = RoadCosts.OwnerOf(section) == TransportOwner.Municipal
                ? RoadNetworkEditor.Plan(em, curve, section, vertical, context, dig, layout, shape)
                : null;
            return StreetCents(plan, section, curve);
        }

        /// <summary>
        /// What the municipality pays for the whole of <paramref name="grid"/>: each street of the city's
        /// own, with its earthworks, bridges and tunnels. Streets that cannot be built there, and the
        /// state's, cost it nothing. 0 in the scenario editor.
        /// </summary>
        public static long GridCents(EntityManager em, in StreetGrid grid, CrossSection inner, CrossSection edge, TerraformContext context) =>
            GridCents(em, grid, inner, edge, context, null);

        /// <summary>
        /// The same sum from the plans of the grid's streets already made, one for each street of
        /// <c>grid.Streets()</c> in its order (each planned as <c>RoadNetworkEditor.Plan</c> with the
        /// ground followed, in <paramref name="context"/>): the card plans each street once for its
        /// preview and prices the grid from those plans, and gets the command's price.
        /// </summary>
        public static long GridCents(IReadOnlyList<RoadPlan> plans, in StreetGrid grid, CrossSection inner, CrossSection edge, TerraformContext context) =>
            GridCents(default, grid, inner, edge, context, plans);

        static long GridCents(EntityManager em, in StreetGrid grid, CrossSection inner, CrossSection edge, TerraformContext context, IReadOnlyList<RoadPlan> plans)
        {
            if (context == TerraformContext.ScenarioEditor) return 0;
            inner ??= RoadNetworkEditor.DefaultCrossSection();
            edge ??= inner;
            long municipal = 0;
            int index = 0;
            foreach (StreetGrid.Street street in grid.Streets())
            {
                CrossSection section = street.Edge ? edge : inner;
                int at = index++;
                if (RoadCosts.OwnerOf(section) != TransportOwner.Municipal) continue;
                Bezier3 curve = BuildRoadGridCommand.CurveOf(street);
                RoadPlan plan = plans != null ? plans[at] : RoadNetworkEditor.Plan(em, curve, section, RoadVerticalMode.FollowTerrain, context);
                if (!plan.Valid) continue;
                municipal += StreetCents(plan, section, curve);
            }

            return municipal;
        }
    }
}
