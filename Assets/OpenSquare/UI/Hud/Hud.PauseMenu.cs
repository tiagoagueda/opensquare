using System.Collections.Generic;
using System.Linq;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Sky;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Notifications;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Transport;
using OpenSquare.Core.Rules;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Terrain.Layers;
using OpenSquare.Presentation.Audio;
using OpenSquare.Presentation.Cameras;
using OpenSquare.Presentation.Terrain;
using OpenSquare.Presentation.Tools;
using OpenSquare.Simulation;
using Unity.Entities;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>The pause menu and what it opens: settings, save, load, scenario end and export. Part of <see cref="Hud"/>.</summary>
    public sealed partial class Hud
    {
        void SetPauseMenu(bool open)
        {
            if (open == (m_PauseMenu != null))
            {
                return;
            }

            AudioSystem.CoveredByMenu = open;
            ToolCoordinator.MenuOpen = open;
            HoldButtonsBehind(open);
            UiSounds.Play(open ? "ui.open" : "ui.close");
            if (!open)
            {
                m_PauseMenu.RemoveFromHierarchy();
                m_PauseMenu = null;
                GameSpeed.Paused = m_PausedBeforeMenu;
                return;
            }

            m_PausedBeforeMenu = GameSpeed.Paused;
            GameSpeed.Paused = true;
            m_PauseMenu = Ui.Box("os-modal-backdrop");
            var panel = Ui.Box("os-panel", "os-modal", "os-col");
            panel.AddToClassList("os-modal-narrow");
            // TRANSLATORS: A label in the hud (element os-h2). Short text: keep the translation short too
            panel.Add(Ui.Text("Paused", "os-h2"));
            panel.name = "pause.menu"; // the names are for scripted checks (-osuiscript, #597)
            // The menu is nearly as high as the screen: with a larger interface size it scrolls under its title (#1654).
            var items = new ScrollView(ScrollViewMode.Vertical) { horizontalScrollerVisibility = ScrollerVisibility.Hidden };
            items.AddToClassList("os-modal-scroll");
            panel.Add(items);
            // TRANSLATORS: A button label in the hud (element os-menu-item). Short text: keep the translation short too
            Button resume = Ui.Button("Resume", () => SetPauseMenu(false), "os-menu-item", "os-primary");
            resume.name = "pause.resume";
            items.Add(resume);
            // TRANSLATORS: A button label in the hud (element os-menu-item). Short text: keep the translation short too
            items.Add(Ui.Button("Save", ShowSave, "os-menu-item"));
            // TRANSLATORS: A button label in the hud (element os-menu-item). Short text: keep the translation short too
            items.Add(Ui.Button("Load", ShowLoad, "os-menu-item"));
            // TRANSLATORS: A button label in the hud (element os-menu-item). Short text: keep the translation short too
            Button settings = Ui.Button("Settings", ShowSettings, "os-menu-item");
            settings.name = "pause.settings";
            items.Add(settings);
            if (!GameSession.IsScenarioEditor)
            {
                // TRANSLATORS: A button label in the hud (element os-menu-item). Short text: keep the translation short too
                // Tutorials and lessons played in this city (#642, #643).
                Button tutorials = Ui.Button("Tutorials", ShowTutorials, "os-menu-item");
                tutorials.name = "pause.tutorials";
                items.Add(tutorials);
            }

            // TRANSLATORS: A button label in the hud (element os-menu-item). Short text: keep the translation short too
            // The game guide's contents and search (#673; GuideHud is the guide's).
            Button guide = Ui.Button("Guide", () =>
            {
                SetPauseMenu(false);
                GuideHud.Open(null);
            }, "os-menu-item");
            guide.name = "pause.guide";
            items.Add(guide);
            // The city's own options, on a page of their own (#1995, Hud.PauseCity.cs).
            // TRANSLATORS: A button label in the pause menu: a page with the options and score of the city being played. Short text: keep the translation short too
            Button city = Ui.Button("This city", ShowThisCity, "os-menu-item");
            city.name = "pause.this-city";
            items.Add(city);

            if (GameSession.IsScenarioEditor)
            {
                // TRANSLATORS: A button label in the hud (element os-menu-item). Short text: keep the translation short too
                items.Add(Ui.Button("Export scenario", ShowExportScenario, "os-menu-item"));
            }

            Button report = Ui.Button("Report a problem", ShowReport, "os-menu-item", "os-quiet");
            report.name = "pause.report"; // #1009
            items.Add(report);
            Button quitMenu = Ui.Button("Quit to the main menu", GameFlow.AskThenReturnToMenu, "os-menu-item");
            quitMenu.name = "pause.quit-menu";
            items.Add(quitMenu);
            Button quitGame = Ui.Button("Quit the game", GameFlow.AskThenQuit, "os-menu-item", "os-quiet");
            quitGame.name = "pause.quit-game";
            items.Add(quitGame);
            m_PauseMenu.Add(panel);
            HudLayout.ModalRoot().Add(m_PauseMenu);   // over every window's document (#454)
        }

        void ShowSettings()
        {
            if (m_PauseMenu == null)
            {
                return;
            }

            m_PauseMenu.Clear();
            var panel = Ui.Box("os-panel", "os-modal", "os-col");
            panel.AddToClassList("os-modal-wide");
            // The HUD keeps itself on a language change (#817); only this page is written again, after the
            // dropdown has closed, for its lists of names (languages, units) made when it was built.
            panel.Add(SettingsPage.Build(() => m_PauseMenu?.schedule.Execute(() => ShowSettings())));
            // TRANSLATORS: A button label in the hud (element os-footer). Short text: keep the translation short too
            panel.Add(Ui.Box("os-footer").With(Ui.Button("Back", () =>
            {
                m_PauseMenu.RemoveFromHierarchy();
                m_PauseMenu = null;
                bool paused = m_PausedBeforeMenu;
                SetPauseMenu(true);
                m_PausedBeforeMenu = paused;
            }, "os-primary")));
            m_PauseMenu.Add(panel);
        }

        /// <summary>The pause menu's save page: a name (the map and date by default) and a Save button.</summary>
        void ShowSave() => ShowSave(null);

        /// <summary>The save page; once saved, <paramref name="then"/> runs (leaving the city) instead of resuming.</summary>
        void ShowSave(System.Action then)
        {
            if (m_PauseMenu == null)
            {
                return;
            }

            m_PauseMenu.Clear();
            var panel = Ui.Box("os-panel", "os-modal", "os-col");
            panel.AddToClassList("os-modal-medium");
            // TRANSLATORS: A label in the hud (element os-h2). Short text: keep the translation short too
            panel.Add(Ui.Text("Save", "os-h2"));
            var name = new TextField { value = SaveGames.DefaultTitle() };
            // TRANSLATORS: A text in the hud. Short text: keep the translation short too
            panel.Add(Ui.Field("Name", name));
            var error = Ui.Raw(string.Empty, "os-error");
            Button save = null;
            // TRANSLATORS: A button label in the hud (element os-danger). Short text: keep the translation short too
            save = Ui.Button("Save", () =>
            {
                string title = string.IsNullOrWhiteSpace(name.value) ? SaveGames.DefaultTitle() : name.value.Trim();
                if (System.IO.File.Exists(SaveGames.PathFor(title)) && !save.ClassListContains("os-danger"))
                {
                    // Two presses to replace an existing save.
                    save.AddToClassList("os-danger");
                    // TRANSLATORS: A text in the hud. Short text: keep the translation short too
                    Ui.Localise(save, "Replace it?");
                    return;
                }

                var errors = new List<string>();
                if (SaveGames.Save(title, errors) == null)
                {
                    error.text = string.Join(" ", errors);
                    return;
                }

                // TRANSLATORS: A text in the hud. {0} is the title
                NotificationFeed.Post(CalendarNow(), NotificationArea.General, Importance.Info, Translations.T("Saved {0}", title));
                if (then != null)
                {
                    LeaveAfterPrompt(then);
                    return;
                }

                BackToPauseMenu();
                SetPauseMenu(false);
            }, "os-primary");
            name.RegisterValueChangedCallback(_ =>
            {
                save.RemoveFromClassList("os-danger");
                // TRANSLATORS: A text in the hud. Short text: keep the translation short too
                Ui.Localise(save, "Save");
            });
            panel.Add(error);
            // TRANSLATORS: A button label in the hud (element os-footer). Short text: keep the translation short too
            panel.Add(Ui.Box("os-footer").With(Ui.Button("Back", BackToPauseMenu), Ui.Box("os-grow"), save));
            m_PauseMenu.Add(panel);
        }

        /// <summary>
        /// Asks whether to save before leaving the city (to the main menu, the
        /// desktop or another save): save first (the save page, then leave),
        /// leave without saving, or stay. Set as <see cref="GameFlow.AskBeforeLeaving"/>.
        /// </summary>
        void AskToSave(System.Action leave)
        {
            if (m_Root == null)
            {
                leave();
                return;
            }

            bool fromMenu = m_PauseMenu != null;
            SetPauseMenu(true);
            m_PauseMenu.Clear();
            var panel = Ui.Box("os-panel", "os-modal", "os-col");
            panel.AddToClassList("os-modal-narrow");
            // TRANSLATORS: A label in the hud, beside the save icon. Short text: keep the translation short too
            panel.Add(Ui.Box("os-row").With(new Icon(IconKind.Save).Classes("os-lead-lg"), Ui.Text("Save first?", "os-h2")));
            panel.name = "pause.save-first"; // the names are for scripted checks (-osuiscript, #597)
            // TRANSLATORS: A button label in the hud, beside the save icon. Short text: keep the translation short too
            Button saveFirst = ChoiceButton(IconKind.Save, "Save", () => ShowSave(leave), "os-primary");
            saveFirst.name = "prompt.save";
            panel.Add(saveFirst);
            // TRANSLATORS: A button label in the hud, beside the ban icon. Short text: keep the translation short too
            Button dontSave = ChoiceButton(IconKind.Ban, "Don't save", () => LeaveAfterPrompt(leave), "os-danger");
            dontSave.name = "prompt.dont-save";
            panel.Add(dontSave);
            // TRANSLATORS: A button label in the hud, beside the restore icon. Short text: keep the translation short too
            Button cancelPrompt = ChoiceButton(IconKind.Restore, "Cancel", () =>
            {
                if (fromMenu) BackToPauseMenu();
                else SetPauseMenu(false);
            }, "os-quiet");
            cancelPrompt.name = "prompt.cancel";
            panel.Add(cancelPrompt);
            m_PauseMenu.Add(panel);
        }

        void LeaveAfterPrompt(System.Action leave)
        {
            SetPauseMenu(false);
            leave();
        }

        // ---------- The end of a scenario ----------

        /// <summary>
        /// Once the scenario is won or lost and the player has not chosen yet
        /// (<see cref="ScenarioEnd.ShouldAsk"/>), asks whether to keep playing
        /// or stop. Waits while another menu is open, and asks again if the
        /// question is closed without an answer.
        /// </summary>
        void CheckScenarioEnd(World world)
        {
            if (world == null || !world.IsCreated || !RulesStateAccess.TryGet(world.EntityManager, out _))
            {
                m_PlayOnSent = false;
                return;
            }

            RulesState state = RulesStateAccess.State(world.EntityManager);
            if (!ScenarioEnd.ShouldAsk(state.Outcome, state.PlayingOn))
            {
                m_PlayOnSent = false; // the choice has been applied (or a new game runs)
                return;
            }

            if (!m_PlayOnSent && m_PauseMenu == null)
            {
                AskScenarioEnd(state);
            }
        }

        /// <summary>The scenario-end question, styled like <see cref="AskToSave"/>: keep playing, or go back to the main menu.</summary>
        void AskScenarioEnd(RulesState state)
        {
            SetPauseMenu(true);
            m_PauseMenu.Clear();
            bool won = state.Outcome == ScenarioOutcome.Won;
            string name = OpenSquare.Scripting.Scenarios.Current?.Name;
            ScenarioContinuation continuation = OpenSquare.Scripting.Scenarios.Current?.ContinueWith ?? ScenarioContinuation.ScenarioRules;
            bool toSandbox = ScenarioEnd.ModeAfterPlayingOn(state.Outcome, continuation, state.Mode) == UnlockMode.AllUnlocked
                             && state.Mode != UnlockMode.AllUnlocked;

            var panel = Ui.Box("os-panel", "os-modal", "os-col");
            panel.AddToClassList("os-modal-narrow");
            panel.Add(Ui.Box("os-row").With(new Icon(won ? IconKind.Trophy : IconKind.Warning).Classes("os-lead-lg"),
                // TRANSLATORS: "Scenario complete": A label in the hud, beside the trophy icon. Short text: keep the translation short too | "Scenario lost": A label in the hud, beside the trophy icon. Short text: keep the translation short too
                Ui.Text(won ? "Scenario complete" : "Scenario lost", "os-h2")));
            string summary = won
                // TRANSLATORS: A text in the hud. {0} is a name
                ? (name != null ? Translations.T("You met the objectives of {0}.", name) : Translations.T("You met the scenario's objectives."))
                // TRANSLATORS: A text in the hud. {0} is a name
                : (name != null ? Translations.T("An objective of {0} was missed.", name) : Translations.T("An objective of the scenario was missed."));
            string next = toSandbox
                ? Translations.T("If you keep playing, the city becomes a sandbox: everything is unlocked.")
                : Translations.T("If you keep playing, the scenario's rules stay: locked features still unlock as the city grows.");
            panel.Add(Ui.Raw(summary, "os-wrap"));
            panel.Add(Ui.Raw(next, "os-note"));
            // TRANSLATORS: A button label in the hud, beside the play icon. Short text: keep the translation short too
            panel.Add(ChoiceButton(IconKind.Play, "Keep playing", () =>
            {
                m_PlayOnSent = true;
                GameFlow.PlayOnAfterScenario(state.Outcome, state.Mode);
                SetPauseMenu(false);
            }, "os-primary"));
            // TRANSLATORS: A button label in the hud, beside the statistics icon. Short text: keep the translation short too
            // What went well, what failed and the key moments (#661); Back returns to this question.
            panel.Add(ChoiceButton(IconKind.Statistics, "Debrief", () => ShowScenarioDebrief(state), "os-quiet"));
            // TRANSLATORS: A button label in the hud, beside the home icon. Short text: keep the translation short too
            panel.Add(ChoiceButton(IconKind.Home, "Main menu", GameFlow.StopAfterScenario, "os-quiet"));
            m_PauseMenu.Add(panel);
        }

        void ShowScenarioDebrief(RulesState state)
        {
            World world = World.DefaultGameObjectInjectionWorld;
            if (m_PauseMenu == null || world == null || !world.IsCreated) return;
            m_PauseMenu.Clear();
            m_PauseMenu.Add(ScenarioDebriefPage.Build(world.EntityManager, () => AskScenarioEnd(state)));
        }

        /// <summary>The pause menu's score page (#658).</summary>
        void ShowScore()
        {
            World world = World.DefaultGameObjectInjectionWorld;
            if (m_PauseMenu == null || world == null || !world.IsCreated) return;
            m_PauseMenu.Clear();
            m_PauseMenu.Add(ScoreView.Page(world.EntityManager, ShowThisCity));
        }

        static bool PlayerIsTheMayor()
        {
            using System.IDisposable local = GovernanceSession.EnterMunicipality(GovernanceSession.LocalMunicipality);
            PoliticsWorld w = PoliticsSession.Current;
            if (w == null || !w.Started || !w.PlayerIsMayor) return false;
            // The players' party governs, but this player may hold another office (a team's councillor, the region's president).
            GovernanceState team = GovernanceSession.Current;
            return team == null || team.ActsAs(GovernanceSession.LocalPlayer, team.Definition.HeadOffice);
        }

        /// <summary>The pause menu's retirement page (#656): the legacy, then leaving or staying. Nothing changes in the game.</summary>
        void ShowRetire()
        {
            if (m_PauseMenu == null) return;
            using System.IDisposable local = GovernanceSession.EnterMunicipality(GovernanceSession.LocalMunicipality);
            PoliticsWorld w = PoliticsSession.Current;
            if (w == null || !w.Started) return;
            m_PauseMenu.Clear();
            var panel = Ui.Box("os-panel", "os-modal", "os-col", "os-modal-wide");
            panel.name = "pause.retire.page";
            // TRANSLATORS: A heading over the record of the mayor's terms, on retiring. Short text: keep the translation short too
            panel.Add(Ui.Box("os-row").With(new Icon(IconKind.Mayor).Classes("os-lead-lg"), Ui.Text("Your legacy", "os-h2")));
            var scroll = new ScrollView(ScrollViewMode.Vertical);
            scroll.AddToClassList("os-grow");
            scroll.Add(LegacyView.Build(w));
            panel.Add(scroll);
            // TRANSLATORS: Buttons under the record of the mayor's terms. Short text: keep the translations short too
            panel.Add(Ui.Box("os-footer").With(Ui.Button("Stay in office", ShowThisCity, "os-primary"), Ui.Box("os-grow"),
                Ui.Button("Leave to the main menu", GameFlow.AskThenReturnToMenu)));
            m_PauseMenu.Add(panel);
        }

        /// <summary>A menu button with a pictogram before its (short) text.</summary>
        static Button ChoiceButton(IconKind icon, [Localised] string english, System.Action clicked, string extraClass)
        {
            var button = new Button(clicked);
            button.AddToClassList("os-menu-item");
            button.AddToClassList("os-choice");
            button.AddToClassList(extraClass);
            button.Add(new Icon(icon));
            button.Add(Ui.Text(english));
            return button;
        }

        /// <summary>The pause menu's load page: the same list as the start menu's.</summary>
        void ShowLoad()
        {
            if (m_PauseMenu == null)
            {
                return;
            }

            m_PauseMenu.Clear();
            var panel = Ui.Box("os-panel", "os-modal", "os-col");
            panel.AddToClassList("os-modal-wide");
            panel.Add(LoadPage.Build());
            // TRANSLATORS: A button label in the hud (element os-footer). Short text: keep the translation short too
            panel.Add(Ui.Box("os-footer").With(Ui.Button("Back", BackToPauseMenu, "os-primary")));
            m_PauseMenu.Add(panel);
        }

        /// <summary>
        /// The pause menu's Tutorials page (issue #642): the main menu's list,
        /// played here. Start here begins one in this city and closes the menu;
        /// Resume takes up the city's ended tutorial.
        /// </summary>
        void ShowTutorials()
        {
            if (m_PauseMenu == null)
            {
                return;
            }

            m_PauseMenu.Clear();
            var panel = Ui.Box("os-panel", "os-modal", "os-col");
            panel.AddToClassList("os-modal-wide");
            panel.Add(TutorialsPage.Build(tutorial =>
            {
                if (tutorial != null) TutorialSession.StartHere(tutorial);
                SetPauseMenu(false);
            }, inCity: true));
            // TRANSLATORS: A button label in the hud (element os-footer). Short text: keep the translation short too
            panel.Add(Ui.Box("os-footer").With(Ui.Button("Back", BackToPauseMenu, "os-primary")));
            m_PauseMenu.Add(panel);
        }

        /// <summary>The pause menu's scenario export page, in the scenario editor (issue #73).</summary>
        void ShowExportScenario()
        {
            if (m_PauseMenu == null)
            {
                return;
            }

            m_PauseMenu.Clear();
            m_PauseMenu.Add(ScenarioExportPage.Build(BackToPauseMenu));
        }

        /// <summary>The pause menu's report form (issue #1009): reporting without leaving the city.</summary>
        void ShowReport()
        {
            if (m_PauseMenu == null)
            {
                return;
            }

            m_PauseMenu.Clear();
            m_PauseMenu.Add(ReportDialog.Panel(BackToPauseMenu));
        }

        void BackToPauseMenu()
        {
            if (m_PauseMenu == null)
            {
                return;
            }

            m_PauseMenu.RemoveFromHierarchy();
            m_PauseMenu = null;
            bool paused = m_PausedBeforeMenu;
            SetPauseMenu(true);
            m_PausedBeforeMenu = paused;
        }

        // A button of the HUD that still has the keyboard must not be pressed through the menu (#1995): the menu takes
        // the focus from it, and Enter or Space submit nothing outside the menu while it is open.
        void HoldButtonsBehind(bool hold)
        {
            VisualElement all = m_Root?.panel?.visualTree;
            if (!hold)
            {
                all?.UnregisterCallback<NavigationSubmitEvent>(HoldSubmit, TrickleDown.TrickleDown);
                return;
            }

            (m_Root?.focusController?.focusedElement as VisualElement)?.Blur();
            all?.RegisterCallback<NavigationSubmitEvent>(HoldSubmit, TrickleDown.TrickleDown);
        }

        void HoldSubmit(NavigationSubmitEvent e)
        {
            if (m_PauseMenu != null && e.target is VisualElement target && !m_PauseMenu.Contains(target)) e.StopImmediatePropagation();
        }

        static long CalendarNow()
        {
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated) return 0;
            using EntityQuery query = world.EntityManager.CreateEntityQuery(typeof(SimClock));
            return query.TryGetSingleton(out SimClock clock) ? clock.CalendarMs : 0;
        }

        // ---------- Every frame ----------
    }
}
