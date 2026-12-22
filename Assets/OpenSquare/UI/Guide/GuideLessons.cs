using OpenSquare.Core.Guide;
using OpenSquare.Core.Tutorials;

namespace OpenSquare.UI
{
    /// <summary>
    /// Finds the lesson a guide page offers (issue #643's lessons, #673's "Play the lesson"): the tutorial whose
    /// <c>panel</c> is one of the page's panels (<see cref="TutorialCatalog.LessonFor"/>), started with
    /// <see cref="TutorialSession.StartHere"/>.
    /// </summary>
    static class GuideLessons
    {
        /// <summary>The lesson that explains one of <paramref name="page"/>'s panels, or null.</summary>
        public static Tutorial For(GuidePage page)
        {
            if (page.Panels.Count == 0) return null;
            TutorialCatalog catalog = TutorialSession.Installed;
            if (catalog == null) return null;
            foreach (string panel in page.Panels)
            {
                Tutorial lesson = catalog.LessonFor(panel);
                if (lesson != null) return lesson;
            }

            return null;
        }

        /// <summary>Why <paramref name="lesson"/> can't start in this city yet (already translated), or null.</summary>
        public static string Refusal(Tutorial lesson) => lesson == null ? null : TutorialSession.Refusal(lesson);

        /// <summary>Starts the lesson in the running city (ending the tutorial that was running).</summary>
        public static void Start(Tutorial lesson)
        {
            if (lesson == null) return;
            TutorialSession.StartHere(lesson);
        }
    }
}
