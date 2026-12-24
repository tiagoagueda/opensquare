using System.Collections.Generic;
using System.Linq;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Goals;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Setup;
using UnityEngine;

namespace OpenSquare.UI
{
    /// <summary>
    /// The way back to the mayor's office (issue #764) as cards on the goal
    /// card and in the politics panel's Campaign tab. Winning pays nothing:
    /// the legacy records the comeback. Reads only.
    /// </summary>
    public static class OppositionGoals
    {
        /// <summary>The goal card's source name.</summary>
        public const string Source = "opposition";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install() => GoalCards.Register(Source, Read);

        static IReadOnlyList<GoalCard> Read()
        {
            using System.IDisposable local = GovernanceSession.EnterMunicipality(GovernanceSession.LocalMunicipality); // a neighbour's player: its own politics (issue #442)
            PoliticsWorld w = PoliticsSession.Current;
            return w == null ? new List<GoalCard>() : Cards(w);
        }

        /// <summary>A card for each goal; none while the player is the mayor.</summary>
        public static List<GoalCard> Cards(PoliticsWorld w) => w.WinBackGoals().Select(g => Card(w, g)).ToList();

        static GoalCard Card(PoliticsWorld w, WinBackGoal g)
        {
            var card = new GoalCard
            {
                Id = Source + ":" + g.Kind.ToString().ToLowerInvariant(),
                Source = Source,
                ProgressBp = g.ProgressBp,
                State = g.Met ? GoalCardState.Met : GoalCardState.Open,
                DeadlineMs = w.NextElectionDay * GameCalendar.MsPerDay,
            };
            switch (g.Kind)
            {
                case WinBackKind.Polls:
                    card.Picture = "trending-up";
                    // TRANSLATORS: A goal of the opposition on the goal card. {0} is the mayor's party
                    card.Words = Translations.Mark("Overtake {0} in the polls");
                    card.Args = new object[] { w.MayorParty.ShortName };
                    // TRANSLATORS: The mouse-over of an opposition goal. {0} and {1} are percentages
                    card.Detail = Translations.T("You: {0}; the mayor's party: {1}", Percent(g.Have), Percent(g.Need));
                    break;
                case WinBackKind.Petition:
                    card.Picture = "pen-line";
                    // TRANSLATORS: A goal of the opposition on the goal card
                    card.Words = Translations.Mark("Start a petition against the mayor");
                    // TRANSLATORS: The mouse-over of an opposition goal
                    card.Detail = Translations.T("Open a proposal of the mayor's under Politics, Proposals, and start a petition against it.");
                    break;
                case WinBackKind.Promises:
                    card.Picture = "megaphone";
                    // TRANSLATORS: A goal of the opposition on the goal card
                    card.Words = Translations.Mark("Take your promises to the voters");
                    card.Detail = w.InCampaign
                        // TRANSLATORS: The mouse-over of an opposition goal. {0} and {1} are numbers of promises
                        ? Translations.T("Promises made: {0} of {1}", g.Have, g.Need)
                        // TRANSLATORS: The mouse-over of an opposition goal. {0} is a date
                        : Translations.T("The campaign opens on {0}.", GameDates.Day(w.CampaignStartDay * GameCalendar.MsPerDay));
                    break;
                default:
                    card.Picture = "handshake";
                    // TRANSLATORS: A goal of the opposition on the goal card
                    card.Words = Translations.Mark("Win an interest group's endorsement");
                    // TRANSLATORS: The mouse-over of an opposition goal
                    card.Detail = Translations.T("Groups choose in the campaign; promise what they ask.");
                    break;
            }

            return card;
        }

        static string Percent(long bp) => DisplayUnits.Number(bp / 100.0, "0") + " %";
    }
}
