using System;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Notifications;
using OpenSquare.Core.Rules;
using OpenSquare.Core.Setup;
using Unity.Collections;
using Unity.Entities;

namespace OpenSquare.Commands
{
    /// <summary>
    /// A career game's town has reached a population milestone (issue #647,
    /// <see cref="CareerMilestones"/>): opens the services, transport and
    /// policy groups it names, pays the step's one-off grant and says so once.
    /// It carries the step's id, not its place in the table, so a mod that
    /// reorders the table cannot open the wrong step. Queued by the rules
    /// (<c>CareerSystem</c>), so a replay sees the same unlocks and the same
    /// money on every machine. Does nothing outside a career game, for an id
    /// the table does not have, or when everything it opens is open already.
    /// </summary>
    public sealed class CareerMilestoneCommand : ISimCommand, IValidatedCommand
    {
        /// <summary>The limits its constructor keeps to, checked again for a peer's copy, which none made (issue #500).</summary>
        public string Validate() => CommandLimits.First(
            CommandLimits.Given("Id", Id),
            Id == null ? null : CommandLimits.Range("Id length", (long)Id.Length, 1L, (long)CareerMilestones.MaxIdLength));

        /// <summary>Which step, by its id in the career table ("town").</summary>
        public readonly string Id;

        public CareerMilestoneCommand(string id)
        {
            Id = id;
        }

        public void Apply(EntityManager em, ulong tick)
        {
            CareerMilestone? found = CareerMilestones.Find(Id);
            if (!found.HasValue) return;
            if (!RulesStateAccess.TryGet(em, out Entity e) || em.GetComponentData<RulesState>(e).Mode != UnlockMode.CareerUnlocks) return;
            CareerMilestone milestone = found.Value;
            long now = RulesCommandUtil.CalendarMs(em);
            bool opened = false;
            foreach (string feature in milestone.Features)
            {
                if (!RulesStateAccess.IsLockedByScenario(em, feature)) continue;
                em.GetBuffer<UnlockedFeature>(e).Add(new UnlockedFeature { Id = new FixedString64Bytes(feature), CalendarMs = now });
                opened = true;
            }

            if (!opened) return; // paid and announced once: a second command for the same step finds nothing locked

            // The state's one-off grant, booked like any other grant (choice 3 of the note). With unlimited money it is paid and ignored.
            MunicipalBudget budget = EconomySession.Current?.Budget;
            long reward = budget == null ? 0 : CareerMilestones.RewardCents(milestone, budget.Rules.StartingCashCents);
            if (reward > 0) budget.Receive(CareerMilestones.RewardLine(milestone.Id), reward);

            string body = reward > 0
                // TRANSLATORS: A text in the career milestone command. {0} is an amount of money
                ? Translations.T("New services, transport and rules are open, and the state sends a grant of {0}.", DisplayUnits.Money(reward / 100.0))
                : Translations.T("New services, transport and rules are open.");
            NotificationFeed.Post(now, NotificationArea.General, Importance.Notable,
                // TRANSLATORS: A text in the career milestone command. {0} is the t; {1} is the population
                Translations.T("{0}: {1} residents", Translations.T(milestone.Name), milestone.Population),
                body, source: "career");
        }
    }
}
