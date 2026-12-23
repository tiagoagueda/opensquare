using System;
using System.Linq;
using OpenSquare.Core;
using OpenSquare.Core.Notifications;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Rules;
using OpenSquare.Simulation.Transport;
using Unity.Entities;

namespace OpenSquare.Commands
{
    /// <summary>
    /// Stops the ferry that competes with the car shuttles, or lets it sail again (issue #1414): a scenario's
    /// strike or storm (<see cref="FerryStoppage"/>). Queued by the rules on the scenario's dates, the
    /// same tick on every machine; what it sets is saved with the crossing (<see cref="Core.Transit.CrossingDemand"/>).
    /// </summary>
    public sealed class SetFerryStoppedCommand : ISimCommand, IValidatedCommand
    {
        public readonly bool Stopped;
        public readonly FerryStopReason Reason;

        /// <summary>The last day without ferries, calendar milliseconds, for the notice; 0 when they sail again.</summary>
        public readonly long LastDayMs;

        public SetFerryStoppedCommand(bool stopped, FerryStopReason reason = FerryStopReason.Strike, long lastDayMs = 0)
        {
            Stopped = stopped;
            Reason = reason;
            LastDayMs = lastDayMs;
        }

        /// <summary>The last calendar day a scenario can name (9999-12-31), as the notice's date can show it.</summary>
        static readonly long s_LastDay = new ScenarioDay(9999, 12, 31).ToMilliseconds();

        public string Validate() => CommandLimits.First(
            Enum.IsDefined(typeof(FerryStopReason), Reason) ? null : "Reason is not a reason",
            CommandLimits.Range("LastDayMs", LastDayMs, Math.Min(0, new ScenarioDay(1).ToMilliseconds()), s_LastDay));

        public void Apply(EntityManager em, ulong tick)
        {
            Core.Transit.CrossingDemand crossings = em.World.GetExistingSystemManaged<CarShuttleSystem>()?.Crossings;
            if (crossings == null || crossings.FerryStopped == Stopped) return;
            crossings.FerryStopped = Stopped;
            long now = RulesCommandUtil.CalendarMs(em);
            if (!Stopped)
            {
                // TRANSLATORS: A notification title: the ferries that compete with the player's car trains run again after a strike or a storm (issue #1414)
                NotificationFeed.Post(now, NotificationArea.Transport, Importance.Notable, new LocalText("The ferries sail again"), source: "scenario");
                return;
            }

            string lastDay = ScenarioDay.FromMilliseconds(LastDayMs).ToString();
            LocalText title = Reason == FerryStopReason.Storm
                // TRANSLATORS: A notification title: a storm stops the ferries that compete with the player's car trains (issue #1414). {0} is the last day without ferries, like 2030-07-14
                ? new LocalText("A storm keeps the ferries in port until {0}", lastDay)
                // TRANSLATORS: A notification title: a strike stops the ferries that compete with the player's car trains (issue #1414). {0} is the last day without ferries, like 2030-07-14
                : new LocalText("The ferry crews are on strike until {0}", lastDay);
            NotificationFeed.Post(now, NotificationArea.Transport, Importance.Notable, title, source: "scenario");
        }
    }

    /// <summary>
    /// The scenario is lost because the company it is about went insolvent (<c>lose_on_insolvency</c>, issue
    /// #1414). Queued by the rules; does nothing once the scenario is won or lost.
    /// </summary>
    public sealed class LoseScenarioCommand : ISimCommand, IValidatedCommand
    {
        /// <summary>The insolvent company (<see cref="OrganisationDefinition.Id"/>).</summary>
        public readonly string Organisation;

        public LoseScenarioCommand(string organisation)
        {
            Organisation = organisation ?? throw new ArgumentNullException(nameof(organisation));
        }

        public string Validate() => CommandLimits.Given("Organisation", Organisation);

        public void Apply(EntityManager em, ulong tick)
        {
            if (!RulesStateAccess.TryGet(em, out Entity e)) return;
            RulesState state = em.GetComponentData<RulesState>(e);
            if (state.Outcome != ScenarioOutcome.Running) return;
            state.Outcome = ScenarioOutcome.Lost;
            em.SetComponentData(e, state);
            string name = GovernanceSession.Current?.Definition.Organisations.FirstOrDefault(o => o.Id == Organisation)?.Name ?? Organisation;
            // TRANSLATORS: A notification title: the player's company ran out of money, so the scenario is lost (issue #1414). {0} is the company's name
            NotificationFeed.Post(RulesCommandUtil.CalendarMs(em), NotificationArea.General, Importance.Critical, new LocalText("{0} is insolvent: the scenario is lost", name),
                source: "scenario");
        }
    }
}
