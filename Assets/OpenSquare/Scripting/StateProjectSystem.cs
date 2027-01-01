using System.Collections.Generic;
using System.Linq;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Services;
using OpenSquare.Simulation;
using OpenSquare.Simulation.Services;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Scripting
{
    /// <summary>
    /// The state's own projects in the municipality (issue #579): on the third
    /// day of a month, about once in <see cref="MonthsBetweenProjects"/>
    /// months (a draw of the world seed and the month), the state announces a
    /// service it runs for the largest need the city has of one
    /// (<see cref="ServiceNeeds"/>, every kind of demand: homes, pupils and
    /// students, court cases, prison places; #1868) that it can pay for and
    /// find a free site for
    /// (<see cref="PoliticsWorld.AnnounceStateProject"/>, its payload a
    /// <see cref="StateServiceCommand"/>); the city may object
    /// (<see cref="ObjectToStateProjectCommand"/>) before the notice runs out.
    /// Not in god mode (the player is the state) nor the scenario editor.
    /// Everything it reads is saved, so loads and replays decide the same.
    /// </summary>
    [UpdateInGroup(typeof(SimulationTickGroup))]
    [UpdateAfter(typeof(GovernanceSystem))]
    public partial class StateProjectSystem : SystemBase
    {
        public const int ProjectDayOfMonth = 3;
        public const int MonthsBetweenProjects = 24;

        protected override void OnCreate()
        {
            RequireForUpdate<SimClock>();
        }

        protected override void OnUpdate()
        {
            SimClock clock = SystemAPI.GetSingleton<SimClock>();
            if (!clock.StartedNewDay || clock.Date.Day != ProjectDayOfMonth || GameSession.IsScenarioEditor)
            {
                return;
            }

            PoliticsWorld politics = PoliticsSession.Current;
            if (politics == null || !politics.Started || politics.AnyoneActsAsState)
            {
                return;
            }

            long month = Core.Calendar.GameCalendar.MonthNumber(clock.CalendarMs);
            if (PoliticsRandom.Range(PoliticsRandom.Hash(clock.WorldSeed, 0x5354_414EL, month), 0, MonthsBetweenProjects) != 0)
            {
                return;
            }

            // Not what a private company runs, nor what the city has asked for already.
            var plans = new ServicePlans(EntityManager, (int)clock.DayNumber, id => ServiceOwnership.StateOwned(id)
                && !politics.Lobbies.Any(r => (r.IsWaiting || r.Stage == LobbyStage.Announced) && r.Kind == LobbyKind.Service && r.Target == id));
            foreach (ServiceNeed need in plans.Needs)
            {
                if (!plans.TryPlan(need, politics.National.Budget.LeftCents, out ServiceType type, out string service, out ServiceSpot spot)) continue;
                var spec = new LobbySpec
                {
                    Kind = LobbyKind.Service,
                    Title = new LocalText(type.Name),
                    Target = need.CategoryId,
                    CostCents = System.Math.Max(1, type.BuildCostCents),
                    HasLocation = true,
                    Location = new MapPoint((int)math.round(spot.Position.x), (int)math.round(spot.Position.y)),
                    Payload = new StateServiceCommand(service, spot.Position, spot.Yaw),
                };
                if (politics.AnnounceStateProject(spec) != null) return;
            }
        }
    }
}
