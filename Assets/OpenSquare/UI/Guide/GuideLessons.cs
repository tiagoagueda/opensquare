using System;
using System.Linq;
using System.Reflection;
using OpenSquare.Core.Guide;
using OpenSquare.Core.Tutorials;

namespace OpenSquare.UI
{
    /// <summary>
    /// Finds the lesson a guide page offers (issue #643's lessons, #673's "Play the lesson"): the tutorial whose
    /// <c>panel</c> is one of the page's panels, started by <c>TutorialSession.StartHere</c>. The tutorial engine
    /// adds those (<c>Tutorial.Panel</c>, <c>TutorialSession.StartHere</c>), and they are read here by name, so
    /// the guide works whether or not the engine has them yet: without them, no page offers a lesson.
    /// </summary>
    static class GuideLessons
    {
        static readonly PropertyInfo s_Panel = typeof(Tutorial).GetProperty("Panel", BindingFlags.Public | BindingFlags.Instance);
        static readonly MethodInfo s_Start = typeof(TutorialSession).GetMethod("StartHere", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(Tutorial) }, null);

        /// <summary>Whether this version has lessons at all.</summary>
        public static bool Supported => s_Panel != null && s_Start != null;

        /// <summary>The lesson that explains one of <paramref name="page"/>'s panels, or null.</summary>
        public static Tutorial For(GuidePage page)
        {
            if (!Supported || page.Panels.Count == 0) return null;
            TutorialCatalog catalog = TutorialsPage.Installed(null);
            foreach (Tutorial tutorial in catalog.All)
            {
                if (s_Panel.GetValue(tutorial) is string panel && page.Panels.Contains(panel)) return tutorial;
            }

            return null;
        }

        /// <summary>Starts the lesson in the running city (ending the tutorial that was running).</summary>
        public static void Start(Tutorial lesson)
        {
            if (s_Start == null || lesson == null) return;
            s_Start.Invoke(null, new object[] { lesson });
        }
    }
}
