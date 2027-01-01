using System;
using System.Collections.Generic;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Goals;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;
using OpenSquare.Scripting;
using Unity.Entities;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// The city's score (issue #658, docs/design/GOALS.md): the total, a bar
    /// for each part, the score of each January, the modifiers in force
    /// (issue #654) and the challenge code to copy. In the pause menu, from the
    /// goal card and in a scenario's debrief. Reads only.
    /// </summary>
    public static class ScoreView
    {
        /// <summary>The choices of how many years a shared challenge lasts; 0 is no end.</summary>
        public static readonly int[] YearChoices = { 5, 10, 20, 50, 0 };

        /// <summary>The bar's full length for the residents, whose points have no most.</summary>
        const int ResidentsBar = 3000;

        public static string Points(int score) => DisplayUnits.Number(score, "#,0");

        /// <summary>The icons and names of the running game's modifiers, in a row; null when it has none.</summary>
        public static VisualElement Modifiers(GoalRun run)
        {
            if (run.Modifiers.Count == 0) return null;
            var row = Ui.Box("os-row", "os-wrap-items");
            row.name = "score.modifiers";
            List<GoalModifier> offered = GoalModifiers.All();
            foreach (ActiveModifier active in run.Modifiers)
            {
                GoalModifier m = offered.Find(o => o.Id == active.Id);
                Icon icon = new Icon(m?.Picture ?? "flag").Classes("os-lead-sm");
                icon.pickingMode = PickingMode.Position;
                icon.tooltip = Describe(active.Id, m, active.BonusPercent);
                row.Add(icon);
            }

            return row;
        }

        /// <summary>A modifier's name, what it adds and what it does, for a mouse-over.</summary>
        public static string Describe(string id, GoalModifier m, int bonusPercent)
        {
            // TRANSLATORS: The mouse-over of a challenge rule chosen for a new game. {0} is its name; {1} is a number of percent it adds to the score
            string text = Translations.T("{0}: score +{1} %", m == null ? id : GoalModifiers.NameOf(m), bonusPercent);
            string detail = m == null ? string.Empty : GoalModifiers.DetailOf(m);
            return detail.Length == 0 ? text : text + "\n" + detail;
        }

        /// <summary>The score's lines, for a dialog or a debrief.</summary>
        public static VisualElement Build(EntityManager em)
        {
            GoalRun run = GoalRunSession.Current;
            GameScore now = ScoreSystem.Now(em);
            var body = Ui.Box("os-col");
            body.name = "score";

            var top = Ui.Box("os-row");
            top.Add(new Icon(IconKind.Trophy).Classes("os-lead-lg"));
            top.Add(Ui.Raw(Points(run.Finished ? run.FinalScore : now.Total), "os-h2"));
            bool marked = run.Finished ? run.FinalCheated : ScoreSystem.Marked(GameSetup.Current);
            if (marked)
            {
                Icon mark = new Icon(IconKind.Warning).Classes("os-lead-sm");
                mark.pickingMode = PickingMode.Position;
                mark.tooltip = Translations.T("Cheats or console tools were used, so the score is marked.");
                top.Add(mark);
            }

            if (GameSetup.Current != null && GameSetup.Current.UsedScenarioEditor)
            {
                // Issue #1809: said, not punished. The score counts.
                Icon built = new Icon(IconKind.DrawArea).Classes("os-icon-sm", "os-lead-sm");
                built.name = "score.editor";
                built.pickingMode = PickingMode.Position;
                // TRANSLATORS: A tooltip on a small mark beside the city's score. The scenario editor is where building is free
                built.tooltip = Translations.T("Partly built in the scenario editor. The score still counts, achievements do not.");
                top.Add(built);
            }

            body.Add(top);
            if (run.Finished)
            {
                // TRANSLATORS: A text under a city's final score. {0} is a date; {1} is the score now, a number of points
                body.Add(Ui.Raw(Translations.T("Taken on {0}. The city goes on: {1} now.", GameDates.Day(GameCalendar.MonthStartMs(run.EndMonth)), Points(now.Total)), "os-note"));
            }
            else if (run.HasEnd)
            {
                // TRANSLATORS: A text under a city's score. {0} is a date
                body.Add(Ui.Raw(Translations.T("The final score is taken on {0}.", GameDates.Day(GameCalendar.MonthStartMs(run.EndMonth))), "os-note"));
            }

            // TRANSLATORS: A part of the city's score. Short text: keep the translation short too
            Part(body, "users", Translations.T("Residents"), now.Residents, ResidentsBar);
            // TRANSLATORS: A part of the city's score: how many approve of the mayor. Short text: keep the translation short too
            Part(body, "thumbs-up", Translations.T("Approval"), now.Approval, GameScore.MaxApproval);
            // TRANSLATORS: A part of the city's score: the utilities and services. Short text: keep the translation short too
            Part(body, "heart-pulse", Translations.T("Services"), now.Services, GameScore.MaxServices);
            // TRANSLATORS: A part of the city's score. Short text: keep the translation short too
            Part(body, "coins", Translations.T("Budget"), now.Budget, GameScore.MaxBudget);
            // TRANSLATORS: A part of the city's score: objectives and challenges met. Short text: keep the translation short too
            Part(body, "trophy", Translations.T("Goals"), now.Goals, GameScore.MaxGoals);
            VisualElement modifiers = Modifiers(run);
            if (modifiers != null)
            {
                modifiers.Add(Ui.Raw("+" + run.BonusPercent + " %", "os-dim"));
                body.Add(modifiers);
            }

            Years(body, run);
            return body;
        }

        static void Part(VisualElement body, string icon, string name, int points, int most)
        {
            var row = Ui.Box("os-row", "os-score-row");
            row.Add(new Icon(icon).Classes("os-icon-sm", "os-lead-sm"));
            var track = Ui.Box("os-politics-bar", "os-grow");
            var fill = Ui.Box("os-politics-bar-fill", "os-politics-good");
            fill.style.width = Length.Percent(Mathf.Clamp01(points / (float)most) * 100f);
            track.Add(fill);
            row.Add(track);
            row.Add(Ui.Raw(Points(points), "os-dim", "os-score-points"));
            row.tooltip = name;
            body.Add(row);
        }

        /// <summary>A bar for each January's score, the year and points on mouse-over.</summary>
        static void Years(VisualElement body, GoalRun run)
        {
            if (run.Yearly.Count < 2) return;
            int most = 1;
            foreach (int score in run.Yearly.Values) most = Math.Max(most, score);
            var chart = Ui.Box("os-row", "os-score-years");
            chart.name = "score.years";
            foreach (KeyValuePair<int, int> y in run.Yearly)
            {
                var slot = Ui.Box("os-score-year");
                var bar = Ui.Box("os-score-year-bar");
                bar.style.height = Length.Percent(100f * y.Value / most);
                slot.Add(bar);
                // TRANSLATORS: A mouse-over on a bar of the score's chart. {0} is a year; {1} is a number of points
                slot.tooltip = Translations.T("{0}: {1}", y.Key.ToString(System.Globalization.CultureInfo.InvariantCulture), Points(y.Value));
                chart.Add(slot);
            }

            body.Add(chart);
        }

        /// <summary>
        /// The challenge code: how many years the shared challenge lasts, and a
        /// button that copies it. A line saying why there is none on a map a
        /// text cannot carry.
        /// </summary>
        public static VisualElement Share(GoalRun run)
        {
            var body = Ui.Box("os-col");
            // TRANSLATORS: A heading over the button that copies a text which starts the same city on another computer. Short text: keep the translation short too
            body.Add(Ui.Text("Share this challenge", "os-h3"));
            if (string.IsNullOrEmpty(run.Code))
            {
                body.Add(Ui.Text("Only a generated map or a scenario can be shared as a code.", "os-note"));
                return body;
            }

            int years = ChallengeCode.Read(run.Code, out _)?.Years ?? ChallengeCode.DefaultYears;
            body.Add(YearChoice("score.years-choice", () => years, v => years = v));
            Label done = Ui.Raw(string.Empty, "os-note");
            Button copy = Ui.Button("Copy the challenge code", () =>
            {
                GUIUtility.systemCopyBuffer = ChallengeCodes.WithYears(run.Code, years);
                done.text = Translations.T("Copied. Whoever pastes it on the New game page starts the same city.");
            }, "os-primary");
            copy.name = "score.copy";
            body.Add(copy);
            body.Add(done);
            return body;
        }

        /// <summary>The years until the score is taken, as buttons.</summary>
        public static VisualElement YearChoice(string name, Func<int> get, Action<int> set)
        {
            var options = new List<(int, string)>();
            foreach (int y in YearChoices)
            {
                // TRANSLATORS: A choice of how long a challenge lasts: "No end": the score is never frozen. Short text: keep the translation short too
                options.Add((y, y == 0 ? Translations.T("No end") : Translations.N(y, "{0} year", "{0} years")));
            }

            VisualElement choice = Ui.Segmented(options, get, set);
            choice.name = name;
            choice.tooltip = Translations.T("When the city's score is taken for good. Play may go on after it.");
            return choice;
        }

        /// <summary>The whole page, as a modal panel; <paramref name="back"/> closes it.</summary>
        public static VisualElement Page(EntityManager em, Action back)
        {
            var panel = Ui.Box("os-panel", "os-modal", "os-col");
            panel.Add(Build(em));
            panel.Add(Share(GoalRunSession.Current));
            // TRANSLATORS: A button label in the score page. Short text: keep the translation short too
            Button close = Ui.Button("Back", back, "os-primary");
            close.name = "score.back";
            panel.Add(Ui.Box("os-footer").With(close));
            return panel;
        }

        /// <summary>Opens the page over the running city.</summary>
        public static void Open()
        {
            World world = World.DefaultGameObjectInjectionWorld;
            VisualElement root = HudLayout.ModalRoot();
            if (root == null || world == null || !world.IsCreated || root.Q("score.modal") != null) return;
            var backdrop = Ui.Box("os-modal-backdrop");
            backdrop.name = "score.modal";
            backdrop.Add(Page(world.EntityManager, backdrop.RemoveFromHierarchy));
            root.Add(backdrop);
        }
    }
}
