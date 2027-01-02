using System;
using System.Collections.Generic;
using OpenSquare.Core.Guide;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Tutorials;
using OpenSquare.Presentation.Cameras;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// The game guide in the city (issue #673, docs/GUIDE.md): a <see cref="PanelFrame"/> in the left
    /// <see cref="HudSlot.Selected"/> slot, so the manager panel it explains stays open on the right. A page
    /// leads with its picture, then "Play the lesson" when a lesson explains the same panel, its summary, its
    /// sections (short paragraphs, the figures that matter in a small table) and the pages to read next. The
    /// contents lists every page, and the search box above finds pages by title, keyword and text
    /// (<see cref="GuideSearch"/>). Back and forward are in the frame's tools. Opened through
    /// <see cref="GuideHud"/>; draws only while open, and reads only.
    /// </summary>
    public sealed class GuidePanel : MonoBehaviour
    {
        public const string PanelId = "guide";
        const int ResultLimit = 12;

        static GuidePanel s_Instance;

        PanelFrame m_Frame;
        TextField m_Search;
        VisualElement m_View;
        Button m_Back;
        Button m_Forward;
        readonly GuideHistory m_History = new GuideHistory();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            InstallInActiveScene();
        }

        static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => InstallInActiveScene();

        static void InstallInActiveScene()
        {
            if (FindAnyObjectByType<RtsCameraController>() == null || FindAnyObjectByType<GuidePanel>() != null) return;
            new GameObject("Guide UI").AddComponent<GuidePanel>();
        }

        /// <summary>Opens the guide at a page (null: the contents). False when no city is open.</summary>
        public static bool Show(string pageId)
        {
            if (s_Instance == null) return false;
            s_Instance.Navigate(pageId);
            return true;
        }

        void Start()
        {
            s_Instance = this;
            // TRANSLATORS: A text in the guide panel, beside the help icon. Short text: keep the translation short too
            m_Frame = new PanelFrame(PanelId, HudSlot.Selected, IconKind.Help, "Guide", pinnable: false);
            HudRegistry.Register(new HudPanel { Id = PanelId, Root = m_Frame.Root });

            // TRANSLATORS: A button label in the guide panel, beside the earlier icon. Short text: keep the translation short too
            m_Back = Ui.IconButton(IconKind.Earlier, "Back", () => Step(m_History.Back()), "os-frame-button");
            // TRANSLATORS: A button label in the guide panel, beside the later icon. Short text: keep the translation short too
            m_Forward = Ui.IconButton(IconKind.Later, "Forward", () => Step(m_History.Forward()), "os-frame-button");
            m_Frame.Tools.Add(m_Back);
            m_Frame.Tools.Add(m_Forward);
            // TRANSLATORS: A button label in the guide panel, beside the menu icon. Short text: keep the translation short too
            m_Frame.Tools.Add(Ui.IconButton(IconKind.Menu, "Contents", () => Navigate(null), "os-frame-button"));

            var searchRow = Ui.Box("os-row", "os-guide-search");
            searchRow.Add(new Icon(IconKind.Search).Classes("os-lead"));
            m_Search = Ui.PlainAll(new TextField());
            m_Search.AddToClassList("os-grow");
            m_Search.name = "guide.search"; // for scripted runs (-osuiscript)
            m_Search.RegisterValueChangedCallback(e => ShowView());
            searchRow.Add(m_Search);
            m_Frame.Body.Add(searchRow);
            m_View = Ui.Box("os-col", "os-guide-view");
            m_Frame.Body.Add(m_View);

            Translations.Changed += OnLanguage;
        }

        void OnDestroy()
        {
            Translations.Changed -= OnLanguage;
            m_Frame?.Dispose();
            if (s_Instance == this) s_Instance = null;
        }

        void OnLanguage()
        {
            GuideHud.ForgetFacts();
            if (m_Frame != null && m_Frame.IsOpen) ShowView();
        }

        void Navigate(string pageId)
        {
            GuidePage page = GuideHud.Catalog.Find(pageId);
            m_History.Open(page?.FullId);
            m_Search.SetValueWithoutNotify(string.Empty);
            ShowView();
            m_Frame.Open();
            if (page == null) m_Search.schedule.Execute(() => m_Search.Focus());
        }

        void Step(bool moved)
        {
            if (!moved) return;
            m_Search.SetValueWithoutNotify(string.Empty);
            ShowView();
        }

        void ShowView()
        {
            m_View.Clear();
            m_Back.SetEnabled(m_History.CanGoBack);
            m_Forward.SetEnabled(m_History.CanGoForward);
            GuideCatalog catalog = GuideHud.Catalog;
            string query = m_Search.value ?? string.Empty;
            GuidePage page = catalog.Find(m_History.Current);
            if (query.Trim().Length > 0)
            {
                // TRANSLATORS: A heading in the guide panel, beside the help icon. Short text: keep the translation short too
                m_Frame.SetTitle(IconKind.Help, Translations.T("Guide"));
                ShowResults(catalog, query);
            }
            else if (page == null)
            {
                // TRANSLATORS: A heading in the guide panel, beside the help icon. Short text: keep the translation short too
                m_Frame.SetTitle(IconKind.Help, Translations.T("Guide"));
                ShowContents(catalog);
            }
            else
            {
                m_Frame.SetTitle(IconKind.Help, GuideHud.Show(page, page.Title));
                ShowPage(catalog, page);
            }

            if (m_Frame.Scroll != null) m_Frame.Scroll.scrollOffset = Vector2.zero;
        }

        // ---------- The contents and the search ----------

        void ShowContents(GuideCatalog catalog)
        {
            if (catalog.Count == 0)
            {
                m_View.Add(Ui.Box("os-empty").With(Ui.Text("No guide pages are loaded.")));
                return;
            }

            m_View.Add(Ui.Text("Pick a page, or type above to search the guide.", "os-note"));
            foreach (GuidePage page in catalog.All) m_View.Add(Item(page));
        }

        void ShowResults(GuideCatalog catalog, string query)
        {
            List<GuidePage> found = GuideSearch.Find(catalog.All, query, ResultLimit, GuideHud.Show);
            if (found.Count == 0)
            {
                // TRANSLATORS: A label in the guide panel (element os-empty). Short text: keep the translation short too
                m_View.Add(Ui.Box("os-empty").With(Ui.Text("Nothing found.")));
                return;
            }

            foreach (GuidePage page in found) m_View.Add(Item(page));
        }

        VisualElement Item(GuidePage page)
        {
            var item = Ui.Box("os-list-item");
            item.Add(PictureOf(page, "os-icon-md"));
            var text = Ui.Box("os-col", "os-grow");
            text.Add(Ui.Raw(GuideHud.Show(page, page.Title), "os-list-item-title", "os-wrap"));
            if (page.Summary.Length > 0) text.Add(Ui.Raw(GuideHud.Show(page, page.Summary), "os-note", "os-wrap"));
            item.Add(text);
            item.RegisterCallback<ClickEvent>(_ => Navigate(page.FullId));
            return item;
        }

        static Icon PictureOf(GuidePage page, string size) =>
            (GlyphPictures.Has(page.Picture) ? new Icon(page.Picture) : new Icon(IconKind.Help)).Classes(size);

        // ---------- A page ----------

        void ShowPage(GuideCatalog catalog, GuidePage page)
        {
            var head = Ui.Box("os-row", "os-guide-head");
            head.Add(PictureOf(page, "os-icon-lg"));
            head.Add(Ui.Raw(GuideHud.Show(page, page.Title), "os-h2", "os-grow", "os-wrap"));
            m_View.Add(head);

            Tutorial lesson = GuideLessons.For(page);
            if (lesson != null)
            {
                var play = Ui.Plain(new Button(() => GuideLessons.Start(lesson)));
                play.AddToClassList("os-primary");
                play.AddToClassList("os-guide-lesson");
                play.name = "guide.lesson"; // for scripted runs (-osuiscript)
                play.Add(Ui.Box("os-row").With(new Icon(IconKind.Graduate).Classes("os-icon-md"), Ui.Text("Play the lesson")));
                Ui.LocaliseTooltip(play, "A short lesson in your city, with this panel's controls lit up.");
                m_View.Add(play);
                string refusal = GuideLessons.Refusal(lesson);
                if (refusal != null)
                {
                    // Said under it too: a disabled button shows no tooltip.
                    play.SetEnabled(false);
                    m_View.Add(Ui.Raw(refusal, "os-lesson-reason")); // already translated (TutorialSession.Refusal)
                }
            }

            if (page.Summary.Length > 0) m_View.Add(Ui.Raw(GuideHud.Show(page, page.Summary), "os-note", "os-wrap"));

            foreach (GuideSection section in page.Sections)
            {
                if (section.Title.Length > 0) m_View.Add(Ui.Raw(GuideHud.Show(page, section.Title), "os-h3"));
                foreach (string paragraph in GuideText.Paragraphs(GuideHud.Show(page, section.Text))) m_View.Add(Paragraph(paragraph));
                foreach (GuideFigure figure in section.Figures)
                {
                    var row = Ui.Box("os-row", "os-guide-figure");
                    row.Add(Ui.Raw(GuideHud.Show(page, figure.Label), "os-grow", "os-note", "os-wrap"));
                    row.Add(Ui.Raw(GuideHud.Show(page, figure.Value), "os-guide-value"));
                    m_View.Add(row);
                }
            }

            var related = new List<GuidePage>();
            foreach (string id in page.Related)
            {
                GuidePage other = catalog.Find(id);
                if (other != null && other != page) related.Add(other);
            }

            if (related.Count > 0)
            {
                // TRANSLATORS: A label in the guide panel (element os-h3). Short text: keep the translation short too
                m_View.Add(Ui.Text("See also", "os-h3"));
                var row = Ui.Box("os-row", "os-wrap-items");
                foreach (GuidePage other in related)
                {
                    GuidePage target = other;
                    row.Add(Ui.Plain(new Button(() => Navigate(target.FullId)) { text = GuideHud.Show(target, target.Title) }).Classes("os-guide-related"));
                }

                m_View.Add(row);
            }
        }

        /// <summary>
        /// A paragraph as a wrapping row of words, so bold and links sit in the line. Every word is a plain
        /// label (a package's text never becomes a tag), a link a clickable one.
        /// </summary>
        VisualElement Paragraph(string text)
        {
            var row = Ui.Box("os-row", "os-wrap-items", "os-guide-paragraph");
            bool first = true;
            foreach (GuideSpan span in GuideText.Spans(text))
            {
                string[] words = span.Text.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                for (int i = 0; i < words.Length; i++)
                {
                    Label word = Ui.Raw(words[i], "os-guide-word");
                    if (span.Bold) word.AddToClassList("os-guide-bold");
                    if (span.Link != null)
                    {
                        string target = span.Link;
                        word.AddToClassList("os-guide-link");
                        word.RegisterCallback<ClickEvent>(_ => Navigate(target));
                    }

                    // A span that starts right after the last one's end (a full stop after a link) is not set apart.
                    bool glued = i == 0 && !first && !char.IsWhiteSpace(span.Text[0]);
                    if (glued) word.AddToClassList("os-guide-glued");
                    row.Add(word);
                    first = false;
                }
            }

            return row;
        }
    }
}
