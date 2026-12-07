using System;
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
    /// <see cref="CareerMilestones"/>): opens the services and transport it
    /// names and says so once. Queued by the rules (<c>CareerSystem</c>), so a
    /// replay sees the same unlocks. Does nothing outside a career game, or
    /// when everything it opens is open already.
    /// </summary>
    public sealed class CareerMilestoneCommand : ISimCommand, IValidatedCommand
    {
        /// <summary>The limits its constructor keeps to, checked again for a peer's copy, which none made (issue #500).</summary>
        public string Validate() => CommandLimits.Range("Index", (long)Index, 0L, (long)CareerMilestones.All.Count - 1L);

        /// <summary>Which milestone, from 0.</summary>
        public readonly int Index;

        public CareerMilestoneCommand(int index)
        {
            Index = index;
        }

        public void Apply(EntityManager em, ulong tick)
        {
            if (Index < 0 || Index >= CareerMilestones.All.Count) return;
            if (!RulesStateAccess.TryGet(em, out Entity e) || em.GetComponentData<RulesState>(e).Mode != UnlockMode.CareerUnlocks) return;
            CareerMilestone milestone = CareerMilestones.All[Index];
            long now = RulesCommandUtil.CalendarMs(em);
            bool opened = false;
            foreach (string feature in milestone.Features)
            {
                if (!RulesStateAccess.IsLockedByScenario(em, feature)) continue;
                em.GetBuffer<UnlockedFeature>(e).Add(new UnlockedFeature { Id = new FixedString64Bytes(feature), CalendarMs = now });
                opened = true;
            }

            if (opened)
            {
                NotificationFeed.Post(now, NotificationArea.General, Importance.Notable,
                    Translations.T("{0}: {1} residents", Translations.T(milestone.Name), milestone.Population),
                    Translations.T("New services and transport are open."), source: "career");
            }
        }
    }
}
