using System.Linq;
using OpenSquare.Core;
using OpenSquare.Core.Accessibility;
using OpenSquare.Core.Goals;
using OpenSquare.Core.People;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Terrain.Layers;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation;
using OpenSquare.Simulation.Assets;
using OpenSquare.Simulation.People;
using OpenSquare.Simulation.Transport;
using Unity.Entities;

namespace OpenSquare.Scripting
{
    /// <summary>
    /// Gives rulesets, achievements and challenges the statistics of playing
    /// styles (issue #659, docs/RULESETS.md "Statistics"):
    /// <c>car_free_share</c> from the daily recount of the people,
    /// <c>transit_share</c> from yesterday's trips by mode, both saved, and
    /// <c>walkability</c> and <c>green_space</c>, worked out over every home
    /// on the first day of a month, before any rule reads them, and saved with
    /// the goals (<see cref="GoalRun.RememberStyle"/>). A save without them is
    /// worked out on its first tick.
    /// </summary>
    [UpdateInGroup(typeof(SimulationTickGroup))]
    [UpdateAfter(typeof(SimTickBeginGroup))]
    [UpdateBefore(typeof(RulesetHookSystem))]
    public partial class StyleRuleStatsSystem : SystemBase
    {
        public static readonly string[] Names = { "car_free_share", "transit_share", "walkability", "green_space" };

        EntityQuery m_People;

        protected override void OnCreate()
        {
            m_People = GetEntityQuery(ComponentType.ReadOnly<PeopleSingleton>(), ComponentType.ReadOnly<PopulationStats>());
            RuleStats.Register("car_free_share", CarFreeShare);
            RuleStats.Register("transit_share", TransitShare);
            RuleStats.Register("walkability", () => System.Math.Max(0, GoalRunSession.Current.WalkabilityBp));
            RuleStats.Register("green_space", () => System.Math.Max(0, GoalRunSession.Current.GreenSpaceBp));
            RequireForUpdate<SimClock>();
        }

        protected override void OnDestroy()
        {
            foreach (string name in Names) RuleStats.Unregister(name);
        }

        protected override void OnUpdate()
        {
            GoalRun run = GoalRunSession.Current;
            if (!MapSession.HasMap || run.StyleKnown && !SystemAPI.GetSingleton<SimClock>().StartedNewMonth) return;
            CompleteDependency();
            GreenCoverSession.Update(EntityManager); // derived: a loaded game may not have it yet
            NumberLayerSet layers = MapSession.Current.NumberLayers;
            NumberLayer walk = AccessibilityLayers.WalkabilityLayer(layers), green = GreenCover.GreenSpace(layers);
            var homes = WellbeingSession.Homes(EntityManager).Select(h => (h.X, h.Z, h.People)).ToList();
            const float near = Wellbeing.GreenRadius;
            run.RememberStyle(
                walk.IsEmpty ? 0 : StyleShares.MeanBp(homes, walk.Sample),
                green.IsEmpty ? 0 : StyleShares.MeanBp(homes, (x, z) => green.Mean(new LayerArea(x - near, z - near, x + near, z + near))));
        }

        /// <summary>Of the households with a home, those with no car.</summary>
        long CarFreeShare()
        {
            if (!m_People.TryGetSingleton(out PopulationStats s)) return 0;
            return StyleShares.ShareBp(s.CarFreeHouseholds, s.Households - s.Homeless);
        }

        /// <summary>Of yesterday's trips by every mode, those by public transport, with the drive or ride to a station.</summary>
        long TransitShare()
        {
            ModeSplit trips = TransportSystem.Of(World)?.Buses?.Book.ModesYesterday;
            return trips == null ? 0 : StyleShares.ShareBp(trips.PublicTransport + trips.ParkAndRide + trips.BikeAndRide, trips.Total);
        }
    }
}
