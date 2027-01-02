using System;
using System.Collections.Generic;
using System.Linq;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Modding;
using OpenSquare.Core.Tutorials;
using OpenSquare.Scripting;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// The tutorials and lessons of the installed packages, with where the
    /// player stands in each (<see cref="TutorialProfile"/>). From the main
    /// menu, Start opens the new-game page with that tutorial chosen; from
    /// the pause menu (issue #642), Start here plays it in the running city,
    /// a lesson the city is not ready for is greyed with the reason on
    /// mouse-over, and Resume takes up the city's tutorial, ended or put aside. See
    /// docs/TUTORIALS.md.
    /// </summary>
    public static class TutorialsPage
    {
        /// <summary>The tutorials of the newest version of each installed package, the game's own first.</summary>
        public static TutorialCatalog Installed(List<string> errors)
        {
            List<ModPackage> installed = GameContent.FindInstalled(errors);
            try
            {
                IEnumerable<ModPackage> newest = installed.GroupBy(p => p.Id).Select(g => g.OrderByDescending(p => p.Version).First())
                    .OrderBy(p => p.Manifest.IsCore ? 0 : 1).ThenBy(p => p.Id, StringComparer.Ordinal);
                return TutorialCatalog.Build(newest, errors, TutorialSession.IsCommand);
            }
            finally
            {
                installed.ForEach(p => p.Dispose());
            }
        }

        /// <param name="start">Called with the tutorial whose Start was pressed; with null after Resume (in a city).</param>
        /// <param name="inCity">
        /// True for the pause menu's page: the list read once a city
        /// (<see cref="TutorialSession.Installed"/>), Start here, the lessons'
        /// needs, and Resume for the city's tutorial, ended or put aside.
        /// </param>
        public static VisualElement Build(Action<Tutorial> start, bool inCity = false)
        {
            var page = Ui.Box("os-col", "os-grow");
            // TRANSLATORS: A label in the tutorials page (element os-h2). Short text: keep the translation short too
            page.Add(Ui.Text("Tutorials", "os-h2"));
            page.Add(inCity
                ? Ui.Text("Played in this city, step by step: follow the card at the bottom left; the controls it talks about light up.", "os-note")
                : Ui.Text("Step-by-step guides played in a new city. Start one, pick a map, and follow the panel at the bottom left; the controls it talks about light up.", "os-note"));

            var errors = new List<string>();
            TutorialCatalog catalog;
            if (inCity)
            {
                catalog = TutorialSession.Installed;
                errors.AddRange(TutorialSession.InstalledErrors);
            }
            else
            {
                catalog = Installed(errors);
            }

            TutorialProfile profile = TutorialProfile.Local;

            var list = new ScrollView(ScrollViewMode.Vertical);
            list.AddToClassList("os-mt-m");
            if (inCity && TutorialSession.CanResume)
            {
                list.Add(ResumeItem(TutorialSession.Active, start));
            }

            if (catalog.Count == 0)
            {
                list.Add(Ui.Box("os-empty").With(Ui.Text("No tutorials found.")));
            }

            foreach (Tutorial t in catalog.Tutorials)
            {
                list.Add(Item(t, profile.Get(t.FullId), start, inCity));
            }

            // Lessons: one system each, short (#643).
            bool header = false;
            foreach (Tutorial t in catalog.Lessons)
            {
                if (!header)
                {
                    header = true;
                    // TRANSLATORS: A label in the tutorials page (element os-h3). Short text: keep the translation short too
                    list.Add(Ui.Text("Lessons", "os-h3", "os-mt-m"));
                }

                list.Add(Item(t, profile.Get(t.FullId), start, inCity));
            }

            foreach (string error in errors.Concat(TutorialProfile.LoadWarnings))
            {
                list.Add(Ui.Raw(error, "os-error"));
            }

            page.Add(list);
            return page;
        }

        /// <summary>The city's tutorial, ended or put aside, with Resume: back to the step it stopped on.</summary>
        static VisualElement ResumeItem(TutorialRun run, Action<Tutorial> start)
        {
            Tutorial t = run.Tutorial;
            var item = Ui.Box("os-list-item");
            item.Add(new Icon(GlyphPictures.Has(t.Icon) ? t.Icon : Tutorial.DefaultIcon));
            var text = Ui.Box("os-col", "os-grow");
            text.Add(Ui.Raw(Translations.TP(t.PackageId, t.Name), "os-list-item-title"));
            // TRANSLATORS: A text in the tutorials page (element os-tiny). {0} is the min; {1} is the count
            string ended = Translations.T("Ended at step {0} of {1}", Math.Min(run.StepIndex + 1, t.Steps.Count), t.Steps.Count);
            // TRANSLATORS: A text in the tutorials page. {0} is the min; {1} is the steps
            string reached = Translations.T("Reached step {0} of {1}", Math.Min(run.StepIndex + 1, t.Steps.Count), t.Steps.Count);
            text.Add(Ui.Raw(run.Abandoned ? ended : reached, "os-tiny", "os-faint"));
            item.Add(text);
            // TRANSLATORS: A button label in the tutorials page (element os-primary). Short text: keep the translation short too
            Button resume = Ui.Button("Resume", () =>
            {
                TutorialSession.Resume();
                start?.Invoke(null);
            }, "os-primary");
            resume.name = "tutorials.resume"; // for scripted runs (-osuiscript)
            item.Add(resume);
            item.SetSelected(true);
            return item;
        }

        /// <summary>Where the player stands, in words.</summary>
        public static string Status(TutorialProgress progress, int steps)
        {
            switch (progress.State)
            {
                case TutorialState.Finished:
                    // TRANSLATORS: A text in the tutorials page. Short text: keep the translation short too
                    return Translations.T("Finished");
                case TutorialState.Started:
                    // TRANSLATORS: A text in the tutorials page. {0} is the min; {1} is the steps
                    return Translations.T("Reached step {0} of {1}", Math.Min(progress.Step + 1, steps), steps);
                case TutorialState.Abandoned:
                    // TRANSLATORS: A text in the tutorials page. {0} is the min; {1} is the steps
                    return Translations.T("Ended at step {0} of {1}", Math.Min(progress.Step + 1, steps), steps);
                default:
                    // TRANSLATORS: A text in the tutorials page. {0} is the count
                    return Translations.N(steps, "Not started: {0} step", "Not started: {0} steps");
            }
        }

        static VisualElement Item(Tutorial t, TutorialProgress progress, Action<Tutorial> start, bool inCity)
        {
            var item = Ui.Box("os-list-item");
            item.Add(new Icon(GlyphPictures.Has(t.Icon) ? t.Icon : Tutorial.DefaultIcon));
            var text = Ui.Box("os-col", "os-grow");
            var title = Ui.Box("os-row").With(Ui.Raw(Translations.TP(t.PackageId, t.Name), "os-list-item-title"));
            if (progress.State == TutorialState.Finished)
            {
                // TRANSLATORS: A label in the tutorials page (element os-badge). Short text: keep the translation short too
                title.Add(Ui.Text("finished", "os-badge", "os-badge--core"));
            }

            text.Add(title);
            if (!string.IsNullOrEmpty(t.Description))
            {
                text.Add(Ui.Raw(Translations.TP(t.PackageId, t.Description), "os-note"));
            }

            text.Add(Ui.Raw(Status(progress, t.Steps.Count), "os-tiny", "os-faint"));
            item.Add(text);
            Button button = inCity
                // TRANSLATORS: A button label in the tutorials page (element os-primary). Short text: keep the translation short too
                ? Ui.Button("Start here", () => start(t), "os-primary")
                : progress.State == TutorialState.NotStarted
                    // TRANSLATORS: A button label in the tutorials page (element os-primary). Short text: keep the translation short too
                    ? Ui.Button("Start", () => start(t), "os-primary")
                    // TRANSLATORS: A button label in the tutorials page (element os-primary). Short text: keep the translation short too
                    : Ui.Button("Start again", () => start(t), "os-primary");
            button.name = "tutorials.start." + t.Id; // for scripted runs (-osuiscript)
            string refusal = inCity ? TutorialSession.Refusal(t) : null;
            if (refusal != null)
            {
                // Greyed, the reason on mouse-over: on the row, as a disabled button shows no tooltip.
                button.SetEnabled(false);
                item.AddToClassList("os-lesson-locked");
                item.tooltip = refusal;
                text.Add(Ui.Raw(refusal, "os-lesson-reason"));
            }

            item.Add(button);
            item.SetSelected(progress.State == TutorialState.Finished);
            return item;
        }
    }
}
