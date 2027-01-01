using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Rules;
using OpenSquare.Core.Services;
using OpenSquare.Simulation;
using Unity.Entities;

namespace OpenSquare.Scripting
{
    /// <summary>
    /// The companies that run private services (the post where the ruleset
    /// gives it to one) build them where they are needed (#1868): on the
    /// fourth day of a month at most one building, for the largest need that
    /// would fill a tenth of one, on a free site, at the company's cost
    /// (<see cref="CompanyServiceCommand"/>). Not in the scenario editor, nor
    /// for a service the scenario has not unlocked. It keeps no state of its
    /// own, so loads and replays decide the same.
    /// </summary>
    [UpdateInGroup(typeof(SimulationTickGroup))]
    [UpdateAfter(typeof(GovernanceSystem))]
    public partial class PrivateServiceSystem : SystemBase
    {
        public const int BuildDayOfMonth = 4;

        protected override void OnCreate() => RequireForUpdate<SimClock>();

        protected override void OnUpdate()
        {
            SimClock clock = SystemAPI.GetSingleton<SimClock>();
            if (!clock.StartedNewDay || clock.Date.Day != BuildDayOfMonth || GameSession.IsScenarioEditor) return;
            EntityManager em = EntityManager;
            bool Wanted(string id) => ServiceOwnership.PrivateRun(id) && RulesStateAccess.IsUnlocked(em, Features.Service(id));
            bool any = false;
            foreach (ServiceCategory category in ServiceRegistry.Current.Categories) any |= Wanted(category.Id);
            if (!any) return;

            var plans = new ServicePlans(em, (int)clock.DayNumber, Wanted);
            foreach (ServiceNeed need in plans.Needs)
            {
                if (need.BuildingsBp < 10_000 / ServiceNeeds.WorthOneIn) continue;
                if (!plans.TryPlan(need, long.MaxValue, out _, out string service, out ServiceSpot spot)) continue;
                CommandQueue.EnqueueFromRules(new CompanyServiceCommand(service, spot.Position, spot.Yaw));
                return;
            }
        }
    }
}
