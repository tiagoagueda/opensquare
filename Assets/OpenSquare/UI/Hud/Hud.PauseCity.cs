using System.Collections.Generic;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;
using OpenSquare.Simulation;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// The pause menu's page "This city" (issue #1995): what belongs to the city being played, not to leaving it:
    /// construction speed, simulation detail, the cheats of a city started with cheats, the score and retiring.
    /// Part of <see cref="Hud"/>.
    /// </summary>
    public sealed partial class Hud
    {
        void ShowThisCity()
        {
            if (m_PauseMenu == null)
            {
                return;
            }

            m_PauseMenu.Clear();
            var panel = Ui.Box("os-panel", "os-modal", "os-col");
            panel.AddToClassList("os-modal-narrow");
            panel.name = "pause.city"; // for scripted checks (-osuiscript)
            // TRANSLATORS: Heading of the pause menu's page with the options and score of the city being played. Short text: keep the translation short too
            panel.Add(Ui.Text("This city", "os-h2"));
            var items = new ScrollView(ScrollViewMode.Vertical) { horizontalScrollerVisibility = ScrollerVisibility.Hidden };
            items.AddToClassList("os-modal-scroll");
            panel.Add(items);
            AddConstructionSpeed(items);
            AddSimulationDetail(items);
            AddCheatTools(items);
            if (!GameSession.IsScenarioEditor)
            {
                // The city's score and the challenge code to share (#658).
                // TRANSLATORS: A button label in the pause menu: the city's points. Short text: keep the translation short too
                Button score = Ui.Button("Score", ShowScore, "os-menu-item");
                score.name = "pause.score";
                items.Add(score);
            }

            if (!GameSession.IsScenarioEditor && PlayerIsTheMayor())
            {
                // The mayor's legacy, as the end of a career that has no other (#656).
                // TRANSLATORS: A button label in the pause menu. Short text: keep the translation short too
                Button retire = Ui.Button("Retire as mayor", ShowRetire, "os-menu-item");
                retire.name = "pause.retire";
                items.Add(retire);
            }

            // TRANSLATORS: A button label in the hud (element os-footer). Short text: keep the translation short too
            Button back = Ui.Button("Back", BackToPauseMenu, "os-primary");
            back.name = "pause.city.back";
            panel.Add(Ui.Box("os-footer").With(back));
            m_PauseMenu.Add(panel);
        }

        // The construction speed asked for from the pause menu, until a tick has applied it
        // (nothing ticks while the menu pauses a single player's game).
        ConstructionSpeed? m_AskedConstructionSpeed;
        ulong m_AskedConstructionTick;

        /// <summary>The pause menu's construction speed (#714): sent as a command; the host's office only in a shared game.</summary>
        void AddConstructionSpeed(VisualElement panel)
        {
            // TRANSLATORS: A label in the hud (element os-h3). Short text: keep the translation short too
            panel.Add(Ui.Text("Construction speed", "os-h3"));
            VisualElement choice = Ui.Segmented(new List<(ConstructionSpeed, string)>
                {
                    // TRANSLATORS: A text in the hud. Short text: keep the translation short too
                    (ConstructionSpeed.Realistic, "Realistic"),
                    // TRANSLATORS: A text in the hud. Short text: keep the translation short too
                    (ConstructionSpeed.Brisk, "Brisk"),
                    // TRANSLATORS: A text in the hud. Short text: keep the translation short too
                    (ConstructionSpeed.Fast, "Fast"),
                },
                () =>
                {
                    if (m_AskedConstructionSpeed.HasValue && CurrentTick() != m_AskedConstructionTick)
                    {
                        m_AskedConstructionSpeed = null;
                    }

                    return m_AskedConstructionSpeed ?? GameSetup.Current.ConstructionSpeed;
                },
                speed =>
                {
                    m_AskedConstructionSpeed = speed;
                    m_AskedConstructionTick = CurrentTick();
                    CommandQueue.Enqueue(new SetConstructionSpeedCommand(speed));
                });
            choice.SetEnabled(Core.Politics.GovernanceSession.LocalMay(Core.Politics.Permissions.GamePace));
            panel.Add(choice);
            panel.Add(Ui.Text("What is being built changes too: the share done stays, and the rest takes the new speed.", "os-note"));
        }

        /// <summary>
        /// Skip a day, a week or a month, and a one-off sum of money (issue #894). Only in a city started with cheats
        /// (#1995), whose status bar says so; using one marks the game, turning off achievements. Not in the scenario
        /// editor, which has its own powers.
        /// </summary>
        void AddCheatTools(VisualElement panel)
        {
            if (GameSession.IsScenarioEditor || GameSetup.Current.Cheats == Cheats.None) return;
            // TRANSLATORS: A heading in the pause menu over the cheat tools: money grants and skipping time (#894). Short text: keep the translation short too
            panel.Add(Ui.Text("Cheat tools", "os-h3"));
            var row = Ui.Box("os-row", "os-cheat-row");
            row.name = "pause.cheats";
            Button Tool(IconKind icon, string figure, string name, System.Action clicked)
            {
                Button b = Ui.IconButton(icon, null, clicked, "os-cheat");
                b.Add(Ui.Raw(figure, "os-cheat-figure"));
                b.name = name;
                row.Add(b);
                return b;
            }

            void Skip(string name, int days, [Localised] string tooltip)
            {
                Ui.LocaliseTooltip(Tool(IconKind.Calendar, "+" + days, name, () =>
                {
                    if (!TryGetClock(out SimClock clock)) return;
                    CommandQueue.Enqueue(new AdvanceCalendarCommand(clock.CalendarMs + days * GameCalendar.MsPerDay));
                    SetPauseMenu(false);
                }), tooltip);
            }

            Skip("pause.skip.day", 1, "Skip a day (a cheat: turns off achievements)");
            Skip("pause.skip.week", 7, "Skip a week (a cheat: turns off achievements)");
            Skip("pause.skip.month", 30, "Skip a month (a cheat: turns off achievements)");
            foreach (long units in new long[] { 10_000, 100_000, 1_000_000 })
            {
                long u = units;
                Button b = Tool(IconKind.Money, DisplayUnits.MoneyToFit(u), "pause.grant." + u, () => CommandQueue.Enqueue(new AddMoneyCommand(u * 100)));
                // TRANSLATORS: Mouse-over on a money grant button in the pause menu's cheat tools (#894). {0} is an amount of money
                b.tooltip = Translations.T("Add {0} to the budget (a cheat: turns off achievements)", DisplayUnits.Money(u));
            }

            panel.Add(row);
        }

        ulong CurrentTick() => TryGetClock(out SimClock clock) ? clock.Tick : 0;

        // The simulation detail asked for from the pause menu, until a tick has applied it (as the construction speed).
        SimulationDetail? m_AskedDetail;
        ulong m_AskedDetailTick;

        /// <summary>The pause menu's simulation detail (#816): sent as a command; the host's office only in a shared game. Each choice says on mouse-over what it does and the city it suits.</summary>
        void AddSimulationDetail(VisualElement panel)
        {
            // TRANSLATORS: Heading in the pause menu over the Full, Reduced and Light buttons: how many people's trips are made on the streets.
            panel.Add(Ui.Text("Simulation detail", "os-h3"));
            var options = new List<(SimulationDetail, string)>();
            foreach (SimulationDetail d in SimulationDetails.All) options.Add((d, SimulationDetails.English(d)));
            VisualElement choice = Ui.Segmented(options,
                () =>
                {
                    if (m_AskedDetail.HasValue && CurrentTick() != m_AskedDetailTick)
                    {
                        m_AskedDetail = null;
                    }

                    return m_AskedDetail ?? (TryGetClock(out SimClock clock) ? clock.Detail : SimulationDetail.Full);
                },
                detail =>
                {
                    m_AskedDetail = detail;
                    m_AskedDetailTick = CurrentTick();
                    CommandQueue.Enqueue(new SetSimulationDetailCommand(detail));
                });
            int k = 0;
            foreach (Button b in choice.Query<Button>().ToList())
            {
                if (k < SimulationDetails.All.Length)
                {
                    b.tooltip = SimulationDetails.Explain(SimulationDetails.All[k]);
                    b.name = "pause.detail." + SimulationDetails.All[k].ToString().ToLowerInvariant(); // for HUD scripts (#816)
                }
                k++;
            }

            bool may = Core.Politics.GovernanceSession.LocalMay(Core.Politics.Permissions.GamePace);
            choice.SetEnabled(may);
            if (!may) choice.tooltip = Core.Politics.GovernanceText.Missing(Core.Politics.Permissions.GamePace);
            panel.Add(choice);
        }
    }
}
