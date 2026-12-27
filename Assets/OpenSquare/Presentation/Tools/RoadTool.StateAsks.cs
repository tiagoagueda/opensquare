using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Simulation.Roads;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Presentation.Tools
{
    /// <summary>
    /// Road works asked of the state from the road tool (issues #828 and #829, from #608): a street grid
    /// with the state's roads in it, a roundabout the municipality may not build, and a road rebuilt as
    /// the state's (a state road, or the state's lines under a town's road). As for a state road drawn
    /// (<see cref="AsksTheState"/>), a click leaves what was drawn to be asked for, and the button by the
    /// hint (<see cref="StateAsks"/>) sends the request with the share the city offers.
    /// </summary>
    public sealed partial class RoadTool
    {
        /// <summary>
        /// The hint's line on how to ask the state for what is in hand, or empty: once something is drawn,
        /// the tool's hint shows its request instead (<see cref="StateAsks.HintLine"/>).
        /// </summary>
        string AskedLine(bool asks) =>
            asks && StateAsks.HintLine(this) == null
                ? "\n" + Translations.T("The state's to build: click to draw it, then ask the state for it. Nothing is built until the state grants it.")
                : string.Empty;

        /// <summary>Whether the roundabout planned is asked of the state rather than built: it takes in or becomes a state road, or would take a line of the state's.</summary>
        static bool RoundaboutAsksTheState(RoundaboutPlan plan) =>
            plan != null && plan.Valid && StateAsks.MayAsk && RoundaboutDepth <= 0f && // the state is asked for one on the ground only
            ((plan.StateRoad && !GovernanceSession.LocalMay(Permissions.StateRoads)) || RoundaboutStateRefusal(plan) != null);

        /// <summary>Leaves the roundabout planned at <paramref name="at"/> to be asked of the state, priced with its earthworks.</summary>
        void OfferRoundabout(float3 at, RoundaboutPlan plan)
        {
            RoundaboutSize size = RoundaboutSize;
            long estimate = plan.Construction.Total
                            + (long)math.round(RoadNetworkEditor.EstimateRoundaboutEarthworks(plan, GameSession.TerraformContext).Cost * 100.0);
            StateAsks.Offer(this, LobbyKind.Works, LobbyForRoundaboutCommand.Target, at.xz,
                share => new LobbyForRoundaboutCommand(at, size, estimate, share),
                () => this != null && m_Mode == Mode.Roundabout && RoundaboutSize == size);
        }

        /// <summary>Leaves the street grid drawn to be asked of the state, at the price the preview shows.</summary>
        void OfferGrid()
        {
            StreetGrid grid = m_Grid;
            CrossSection inner = Section, edge = GridEdge;
            long estimate = (long)math.round(m_GridCost * 100.0);
            StateAsks.Offer(this, LobbyKind.Works, LobbyForStreetGridCommand.Target, new float2(grid.CentreX, grid.CentreZ),
                share => new LobbyForStreetGridCommand(grid, inner, edge, estimate, share),
                () => this != null && m_Mode == Mode.Grid && ReferenceEquals(Section, inner) && ReferenceEquals(GridEdge, edge));
        }

        /// <summary>
        /// Whether rebuilding <paramref name="old"/> as <paramref name="next"/> is the state's: a state road
        /// (either way) the local player may not change. A town's road whose state lines would change is
        /// rebuilt by the town, keeping them, and offered to the state too (<see cref="RebuildChangesStateLines"/>).
        /// </summary>
        static bool RebuildAsksTheState(CrossSection old, CrossSection next)
        {
            if (!StateAsks.MayAsk || GameSession.TerraformContext == TerraformContext.ScenarioEditor) return false;
            if (old != null && RoadCosts.IsState(old) && !GovernanceSession.LocalMay(RoadCosts.StatePermission(old))) return true;
            return next != null && RoadCosts.IsState(next) && !GovernanceSession.LocalMay(RoadCosts.StatePermission(next));
        }

        /// <summary>Whether the town's rebuild would keep lines of the state's that the cross-section chosen changes (issue #818).</summary>
        static bool RebuildChangesStateLines(CrossSection old, CrossSection next) =>
            StateAsks.MayAsk && !ActsAsState && GameSession.TerraformContext != TerraformContext.ScenarioEditor &&
            Simulation.Utilities.UtilityEditor.KeepStateModules(old, next) != next;

        /// <summary>Leaves the rebuild of the road at <paramref name="at"/> as <paramref name="next"/> to be asked of the state, priced as the command will.</summary>
        void OfferRebuild(EntityManager em, float3 at, Entity segment, CrossSection old, CrossSection next)
        {
            long estimate = RoadCosts.Upgrade(old, next, em.GetComponentData<RoadSegment>(segment).Length).Total;
            estimate += RoadBills.TrafficManagementCents(em, old, next, estimate, GameSession.TerraformContext, false); // the state keeps a lane open (#730)
            if (RoadNetworkEditor.PlanCrossSection(em, segment, next, GameSession.TerraformContext, out TerraformResult grading,
                    out RoadGrading.StructureResult structures))
            {
                estimate += (long)math.round((grading.Cost + structures.Cost) * 100.0);
            }

            CrossSection chosen = Section, asked = RoadNetworkEditor.InHand(em, segment, next);   // #1729: laid out for the map, as the request keeps it
            StateAsks.Offer(this, LobbyKind.Works, next.Id, at.xz,
                share => new LobbyForRebuildCommand(at, asked, estimate, share),
                () => this != null && m_Mode == Mode.Upgrade && ReferenceEquals(Section, chosen));
        }
    }
}
