using System;
using System.Collections.Generic;
using System.Linq;
using OpenSquare.Core.Guide;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Tutorials;
using OpenSquare.Core.Modding;
using OpenSquare.Scripting;

namespace OpenSquare.UI
{
    /// <summary>
    /// The game guide's entry points (issue #673, docs/GUIDE.md): the pages of the loaded packages, the facts
    /// of the city's ruleset that fill their <c>{rule:...}</c> placeholders, and the calls the "?" on a panel
    /// (<see cref="PanelFrame.SetHelp"/>), the pause menu's Guide item and the tool search make to open it.
    /// The window itself is <see cref="GuidePanel"/>, in the city's left slot.
    /// </summary>
    public static class GuideHud
    {
        static GuideCatalog s_Catalog;
        static object s_For;
        static GuideFacts s_Facts;
        static object s_FactsFor;

        /// <summary>For tests and tools: pages to use in place of the loaded packages'; null goes back to them.</summary>
        public static GuideCatalog Override { get; set; }

        /// <summary>
        /// The pages of the packages of the running game, read once for each game started; those of the newest
        /// installed packages while no game is loaded.
        /// </summary>
        public static GuideCatalog Catalog
        {
            get
            {
                if (Override != null) return Override;
                ModResolution loaded = GameContent.Loaded;
                if (s_Catalog != null && ReferenceEquals(s_For, loaded)) return s_Catalog;
                var errors = new List<string>();
                if (loaded != null)
                {
                    s_Catalog = GuideCatalog.Build(loaded.LoadOrder, errors);
                }
                else
                {
                    List<ModPackage> installed = GameContent.FindInstalled(errors);
                    IEnumerable<ModPackage> newest = installed.GroupBy(p => p.Id).Select(g => g.OrderByDescending(p => p.Version).First())
                        .OrderBy(p => p.Manifest.IsCore ? 0 : 1).ThenBy(p => p.Id, StringComparer.Ordinal);
                    s_Catalog = GuideCatalog.Build(newest, errors);
                }

                s_For = loaded;
                foreach (string error in errors) UnityEngine.Debug.LogWarning("OpenSquare: guide: " + error);
                return s_Catalog;
            }
        }

        /// <summary>This city's ruleset facts, for the pages' placeholders.</summary>
        public static GuideFacts Facts
        {
            get
            {
                Ruleset rules = Rules.Current;
                if (s_Facts == null || !ReferenceEquals(s_FactsFor, rules))
                {
                    s_Facts = GuideFacts.From(LoadingTipsHud.FactsOf(rules));
                    s_FactsFor = rules;
                }

                return s_Facts;
            }
        }

        /// <summary>Facts are in the player's language: after a language change they are made again.</summary>
        internal static void ForgetFacts() => s_Facts = null;

        /// <summary>A page's English text as the player reads it: the package's own translation, then the keys in force (<c>{key:id}</c>, as in lessons) and the ruleset's numbers filled in.</summary>
        public static string Show(GuidePage page, string english) => Facts.Resolve(TutorialText.Expand(Translations.TP(page.PackageId, english), TutorialSession.KeyText));

        /// <summary>Whether a loaded page explains the panel (the "?" shows only then).</summary>
        public static bool HasPageFor(string panelId) => Catalog.ForPanel(panelId) != null;

        /// <summary>Opens the guide at the page that explains the panel; the contents when there is none. False outside a city.</summary>
        public static bool OpenForPanel(string panelId) => Open(Catalog.ForPanel(panelId)?.FullId);

        /// <summary>Opens the guide at a page (its full id or its id); null opens the contents with its search box. False outside a city.</summary>
        public static bool Open(string pageId) => GuidePanel.Show(pageId);

        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            s_Catalog = null;
            s_For = null;
            s_Facts = null;
            s_FactsFor = null;
            Override = null;
        }
    }
}
