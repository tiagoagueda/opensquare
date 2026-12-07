using OpenSquare.Commands;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Utilities;
using OpenSquare.Presentation.Tools;
using OpenSquare.Simulation.Utilities;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Presentation.Utilities
{
    /// <summary>
    /// A cable or main of the state's under a road, asked of the state from the utility tool (issue #829,
    /// from #608): where the size in hand is on a layer the ruleset gives the state, a click on a road
    /// leaves it to be asked for, and the button by the hint sends the request (<see cref="StateAsks"/>).
    /// </summary>
    public sealed partial class UtilityTool
    {
        /// <summary>
        /// Leaves the cable or main in hand under the road at <paramref name="at"/> to be asked of the state,
        /// when it is the state's to lay and the state could lay it there; priced along the road.
        /// </summary>
        void OfferRoadLine(EntityManager em, float3 at, Entity segment, bool add)
        {
            UtilityKind kind = ModuleKind;
            ushort rating = ModuleRating;
            LineType type = UtilityCatalog.ForModule(kind, rating);
            if (!Asks(type) || UtilityEditor.CheckRoadModule(em, at, kind, rating, add, false, true) != null)
            {
                return;
            }

            RoadSegment road = em.GetComponentData<RoadSegment>(segment);
            long estimate = add ? UtilityEditor.LineCostCents(type, road.Curve, road.Length) : 0;
            StateAsks.Offer(this, Core.Politics.LobbyKind.Grid, type.Id, at.xz,
                share => new LobbyForRoadLineCommand(at, kind, rating, add, estimate, share),
                () => this != null && CurrentMode == Mode.RoadModule && ModuleKind == kind && ModuleRating == rating);
        }
    }
}
