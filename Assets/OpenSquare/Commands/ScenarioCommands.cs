using System;
using System.Collections.Generic;
using System.Linq;
using OpenSquare.Core;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Notifications;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Rules;
using OpenSquare.Simulation.Transport;
using OpenSquare.Simulation.Utilities;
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
    /// A scenario's power link opens on its date (<c>power_links</c>, issue #1414, <see cref="PowerLinkOpening"/>): cable, stations and
    /// all, at no cost to anybody. Queued by the rules each day until it has; when it cannot (works in the tunnel, no
    /// free ground) nothing changes, and the player is told on its own day only.
    /// </summary>
    public sealed class OpenPowerLinkCommand : ISimCommand, IValidatedCommand
    {
        public readonly ScenarioPowerLink Link;

        /// <summary>Why it did not open, in English for the UI to translate; null when it did.</summary>
        public string Refusal { get; private set; }

        public OpenPowerLinkCommand(ScenarioPowerLink link)
        {
            Link = link ?? throw new ArgumentNullException(nameof(link));
        }

        public string Validate() => CommandLimits.Given("Link", Link) ?? (Link.Problem() is string problem ? "Link: " + problem : null);

        public void Apply(EntityManager em, ulong tick)
        {
            if (!RulesStateAccess.TryGet(em, out Entity e) || RulesStateAccess.HasOpened(em, Link.Id)) return;
            long now = RulesCommandUtil.CalendarMs(em);
            var at = new Unity.Mathematics.float3(Link.Tunnel.X, 0f, Link.Tunnel.Z);
            Refusal = PowerLinkOpening.Open(em, Link, TunnelCommandRules.Radius, out bool opened);
            if (Refusal != null)
            {
                if (!Link.IsItsDay(now)) return;
                NotificationFeed.Post(now, NotificationArea.Utilities, Importance.Warning,
                    // TRANSLATORS: A notification title: a power cable between two countries was to start work through a tunnel today, by itself, and cannot. The reason follows (issue #1414)
                    new LocalText("The power link through the tunnel cannot open yet"), Translations.T(Refusal), at, "scenario");
                return;
            }

            RulesStateAccess.PowerLinks(em, e).Add(new OpenedPowerLink { Id = new Unity.Collections.FixedString64Bytes(Link.Id), CalendarMs = now });
            if (!opened) return; // the player has laid two links of their own already
            OrganisationDefinition company = PowerLinkCompanies.CompanyOf(Link.Company);
            NotificationFeed.Post(now, NotificationArea.Utilities, Importance.Notable,
                // TRANSLATORS: A notification title: a direct-current power cable between two countries starts work through a tunnel, by itself, on its date in the scenario (issue #1414)
                new LocalText("A power link opens through the tunnel"),
                // TRANSLATORS: The text under "A power link opens through the tunnel" (issue #1414). {0} is the name of the company that owns the link
                company == null ? null : Translations.T("It belongs to {0}, which earns the difference in price between its two ends.", company.Name), at, "scenario");
        }
    }

    /// <summary>
    /// The company the scenario is about went insolvent (<c>lose_on_insolvency</c>, issue #1414): the players who run
    /// it have lost. The scenario goes on for the others; when there are none, it is lost (<see cref="ScenarioLoss"/>).
    /// Queued by the rules; does nothing once the scenario is won or lost, or for an insolvency already settled.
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
            int insolvencies = CompanyAccounts.Current.Of(Organisation)?.Insolvencies ?? 0;
            if (state.Outcome != ScenarioOutcome.Running || insolvencies <= state.InsolvenciesSettled) return;

            long now = RulesCommandUtil.CalendarMs(em);
            DynamicBuffer<ScenarioLoser> lost = RulesStateAccess.Losers(em, e);
            var before = new List<int>();
            foreach (ScenarioLoser l in lost) before.Add(l.Player);
            bool everybody = ScenarioLoss.IsForEverybody(ScenarioLoss.Players(), ScenarioLoss.TeamOf(GovernanceSession.Current, Organisation), before, out IReadOnlyList<int> losers);
            state.InsolvenciesSettled = insolvencies;
            if (everybody)
            {
                state.Outcome = ScenarioOutcome.Lost;
                state.LostWithCompany = true;
            }
            else
            {
                foreach (int player in losers) lost.Add(new ScenarioLoser { Player = player, CalendarMs = now });
            }

            em.SetComponentData(e, state);
            if (!everybody && losers.Count == 0) return; // the company's own notice says it starts again
            string name = GovernanceSession.Current?.Definition.Organisations.FirstOrDefault(o => o.Id == Organisation)?.Name ?? Organisation;
            LocalText title = everybody
                // TRANSLATORS: A notification title: the player's company ran out of money, so the scenario is lost (issue #1414). {0} is the company's name
                ? new LocalText("{0} is insolvent: the scenario is lost", name)
                // TRANSLATORS: A notification title in a game of several players: the company ran out of money, so the players who run it have lost; the others play on (issue #1414). {0} is the company's name
                : new LocalText("{0} is insolvent: the players who run it have lost the scenario", name);
            NotificationFeed.Post(now, NotificationArea.General, Importance.Critical, title, source: "scenario");
        }
    }

    /// <summary>
    /// A player who lost with their company (<see cref="ScenarioLoser"/>, issue #1414) keeps playing: records it, so
    /// they are not asked again. It changes nothing for the others, nor what is unlocked: the scenario is still theirs.
    /// A player answers only for themselves.
    /// </summary>
    public sealed class PlayOnAfterLosingCommand : ISimCommand, IIssuedCommand
    {
        [Net.NotSent] public int Issuer { get; set; } = GovernanceActors.LocalPlayer;

        public void Apply(EntityManager em, ulong tick)
        {
            if (!RulesStateAccess.TryGetLoser(em, Issuer, out _) || !RulesStateAccess.TryGet(em, out Entity e)) return;
            DynamicBuffer<ScenarioLoser> losers = RulesStateAccess.Losers(em, e);
            for (int i = 0; i < losers.Length; i++)
            {
                ScenarioLoser l = losers[i];
                if (l.Player != Issuer) continue;
                l.PlayingOn = true;
                losers[i] = l;
            }
        }
    }
}
