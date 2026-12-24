using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>The politics panel's Legacy tab, the opposition's goals and the card after an election (issues #656 and #764).</summary>
    public sealed partial class PoliticsHud
    {
        PoliticsWorld m_WatchedWorld;
        int m_WatchedElections;
        float m_ElectionCheckAt;

        static void LegacyTab(VisualElement into, PoliticsWorld w) => into.Add(LegacyView.Build(w));

        static void OppositionTab(VisualElement into, PoliticsWorld w)
        {
            if (w.PlayerIsMayor) return;
            // TRANSLATORS: A heading in the politics panel over the opposition's goals. Short text: keep the translation short too
            into.Add(Ui.Text("The way back", "os-h3"));
            foreach (var card in OppositionGoals.Cards(w)) into.Add(GoalCardViews.Row(card));
        }

        /// <summary>
        /// Announces each election held while the game runs, with what the term
        /// that ended amounted to and a button to the Legacy tab. What a loaded
        /// game had already is not announced.
        /// </summary>
        void WatchElections()
        {
            if (Time.unscaledTime < m_ElectionCheckAt) return;
            m_ElectionCheckAt = Time.unscaledTime + 1f;
            using System.IDisposable local = GovernanceSession.EnterMunicipality(GovernanceSession.LocalMunicipality);
            PoliticsWorld w = PoliticsSession.Current;
            if (w == null || !w.Started) return;
            int held = w.Elections.Count;
            bool fresh = w == m_WatchedWorld && held > m_WatchedElections;
            m_WatchedWorld = w;
            m_WatchedElections = held;
            if (!fresh || w.FinishedTerms.Count == 0) return;

            ElectionResult result = w.Elections[held - 1];
            TermRecord ended = w.FinishedTerms[w.FinishedTerms.Count - 1];
            bool comeback = result.PlayerWon && ended.PartyId != w.PlayerPartyId;
            CelebrationHud.Announce(new CelebrationHud.Banner
            {
                Icon = "vote",
                // TRANSLATORS: A label over the card shown after an election. Short text: keep the translation short too
                Kicker = Translations.T("Election"),
                // TRANSLATORS: The card shown after an election. Short text: keep the translation short too
                Title = comeback ? Translations.T("You won the town back")
                    // TRANSLATORS: The card shown after an election. Short text: keep the translation short too
                    : result.PlayerWon ? Translations.T("You keep the office")
                    // TRANSLATORS: The card shown after an election. Short text: keep the translation short too
                    : Translations.T("You lead the opposition"),
                // TRANSLATORS: The card shown after an election, about the term that ended. {0} and {1} are numbers of promises
                Text = Translations.T("The term that ended: {0} promises kept, {1} broken.", ended.Kept, ended.Broken),
                // TRANSLATORS: A button on the card after an election, opening the record of past terms. Short text: keep the translation short too
                ActionLabel = Translations.T("Legacy"),
                Action = () => OpenTab(Tab.Legacy),
            });
        }

        void OpenTab(Tab tab)
        {
            if (this == null || m_Frame == null) return; // the city was left
            SetOpen(true);
            foreach (UnityEngine.UIElements.Tab t in m_Frame.Tabs.Query<UnityEngine.UIElements.Tab>().ToList())
            {
                if ((Tab)t.userData == tab) m_Frame.Tabs.activeTab = t;
            }
        }
    }
}
