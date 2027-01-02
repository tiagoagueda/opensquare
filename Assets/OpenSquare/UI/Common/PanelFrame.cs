using System;
using System.Collections.Generic;
using OpenSquare.Core.Localization;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// The frame every panel shares (issue #455; docs/UI.md, "Panel frame"):
    /// a picture and a title (with a line under it), a row of tools, a pin
    /// that keeps it open while playing, close, the co-op line saying whose
    /// decisions these are (<see cref="Core.Politics.CoopRoles.PanelNote"/>),
    /// then tabs (<see cref="Ui.TabView{T}"/>) and the body. The frame lives
    /// in a <see cref="HudSlot"/>: <see cref="Open"/> takes the slot (closing
    /// what was there, or setting it aside while pinned) and
    /// <see cref="Close"/> gives it back, so Esc closes it before the pause
    /// menu (<see cref="HudLayout.CloseNewest"/>).
    /// <code>
    /// var frame = new PanelFrame("statistics", HudSlot.Manage, IconKind.Statistics, "Statistics");
    /// frame.SetTabs(tabs, Tab.Population, (tab, page) => Fill(tab, page));
    /// HudRegistry.Register(new HudPanel { Id = "statistics", Root = frame.Root });
    /// frame.Open();
    /// </code>
    /// </summary>
    public sealed class PanelFrame
    {
        public readonly string Id;
        public readonly HudSlot Slot;

        readonly Icon m_Icon;
        readonly Image m_Image;
        readonly Label m_Title;
        readonly Label m_Subtitle;
        readonly Label m_RoleNote;
        readonly Button m_Pin;
        readonly VisualElement m_Header;
        Button m_Help;
        string m_HelpPage;
        readonly VisualElement m_Content;

        /// <summary>The whole frame, to host (a <see cref="HudPanel"/>) and style.</summary>
        public VisualElement Root { get; }

        /// <summary>The header's row of tools, before the pin and close: back and forward, a filter.</summary>
        public VisualElement Tools { get; }

        /// <summary>The line under the header (the selected card's trail); empty and hidden unless used.</summary>
        public VisualElement Under { get; }

        /// <summary>Where the panel's content goes: inside the scroll view, or the frame's own box without one.</summary>
        public VisualElement Body { get; }

        /// <summary>The scroll view round <see cref="Body"/>, or null when the frame was made without one.</summary>
        public ScrollView Scroll { get; }

        /// <summary>The tabs set by <see cref="SetTabs{T}"/>, or null.</summary>
        public TabView Tabs { get; private set; }

        public bool IsOpen { get; private set; }

        public bool IsPinned => HudLayout.IsPinned(Id);

        /// <summary>Raised when it closes, by its button, Esc or another panel taking the slot.</summary>
        public event Action Closed;

        /// <summary>
        /// A frame for the panel <paramref name="id"/> in <paramref name="slot"/>,
        /// hidden until <see cref="Open"/>. <paramref name="englishTitle"/> is
        /// translated (and again on a language change); a panel whose title
        /// changes sets it with <see cref="SetTitle"/>.
        /// </summary>
        public PanelFrame(string id, HudSlot slot, IconKind icon, [Localised] string englishTitle = null, bool pinnable = true, bool scroll = true)
        {
            Id = id ?? throw new ArgumentNullException(nameof(id));
            Slot = slot;
            Root = Ui.Box("os-panel", "os-frame", "os-col", "os-hidden");
            HudLayout.Place(Root, slot);

            var header = Ui.Box("os-row", "os-frame-header");
            var picture = Ui.Box("os-frame-picture");
            m_Icon = new Icon(icon).Classes("os-frame-icon");
            picture.Add(m_Icon);
            m_Image = new Image { scaleMode = ScaleMode.ScaleAndCrop };
            m_Image.AddToClassList("os-frame-image");
            m_Image.SetShown(false);
            picture.Add(m_Image);
            header.Add(picture);

            var titles = Ui.Box("os-col", "os-grow", "os-frame-titles");
            m_Title = englishTitle != null ? Ui.Text(englishTitle, "os-frame-title") : Ui.Raw(string.Empty, "os-frame-title");
            m_Subtitle = Ui.Raw(string.Empty, "os-note", "os-frame-subtitle");
            m_Subtitle.SetShown(false);
            titles.Add(m_Title);
            titles.Add(m_Subtitle);
            header.Add(titles);

            Tools = Ui.Box("os-row", "os-frame-tools");
            header.Add(Tools);
            m_Header = header;
            if (pinnable)
            {
                m_Pin = Ui.IconButton(IconKind.Bookmark, "Pin: keep it open while playing", TogglePin, "os-frame-button", "os-frame-pin");
                header.Add(m_Pin);
            }

            // TRANSLATORS: A button label in the panel frame, beside the close icon. Short text: keep the translation short too
            header.Add(Ui.IconButton(IconKind.Close, "Close", Close, "os-frame-button", "os-frame-close"));
            Root.Add(header);

            Under = Ui.Box("os-row", "os-frame-under", "os-wrap-items");
            Under.SetShown(false);
            Root.Add(Under);

            m_RoleNote = Ui.Raw(string.Empty, "os-dim", "os-wrap", "os-frame-role");
            m_RoleNote.SetShown(false);
            Root.Add(m_RoleNote);

            if (scroll)
            {
                Scroll = new ScrollView(ScrollViewMode.Vertical);
                Scroll.verticalScrollerVisibility = ScrollerVisibility.AlwaysVisible; // keeps its width (#1993)
                Scroll.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
                Scroll.AddToClassList("os-grow");
                Scroll.AddToClassList("os-frame-scroll");
                Root.Add(Scroll);
                Body = Scroll.contentContainer;
            }
            else
            {
                Body = Ui.Box("os-col", "os-grow", "os-frame-body");
                Root.Add(Body);
            }

            m_Content = Body;
            Listen(true);
            ShowPin();

            // A frame taken off the screen (its owner rebuilt, a city closed) stops listening to the
            // layout, and starts again if it is put back (issue #456): no Dispose needed for that.
            Root.RegisterCallback<DetachFromPanelEvent>(_ => Listen(false));
            Root.RegisterCallback<AttachToPanelEvent>(_ =>
            {
                Listen(true);
                ShowPin();
                ShowHelp();
            });
        }

        /// <summary>
        /// Adds the "?" that opens this panel's page of the game guide (issue #673, docs/GUIDE.md), beside the pin.
        /// <paramref name="panelId"/> is the panel id the guide pages name (<c>panels = [...]</c>); null is this
        /// frame's own id. The button is hidden while no loaded page explains the panel, so a panel can
        /// ask for it before its page is written.
        /// </summary>
        public void SetHelp(string panelId = null)
        {
            m_HelpPage = panelId ?? Id;
            if (m_Help == null)
            {
                m_Help = Ui.IconButton(IconKind.Help, "Guide: how this works", () => GuideHud.OpenForPanel(m_HelpPage), "os-frame-button", "os-frame-help");
                m_Help.name = Id + "/help"; // for scripted runs (-osuiscript)
                m_Header.Insert(m_Header.IndexOf(Tools) + 1, m_Help);
            }

            ShowHelp();
        }

        void ShowHelp() => m_Help?.SetShown(GuideHud.HasPageFor(m_HelpPage));

        /// <summary>The title (already translated), a pictogram, and the line under it (hidden when empty).</summary>
        public void SetTitle(IconKind icon, string title, string subtitle = null)
        {
            m_Icon.GlyphName = null;
            m_Icon.Kind = icon;
            m_Title.text = title ?? string.Empty;
            m_Subtitle.text = subtitle ?? string.Empty;
            m_Subtitle.SetShown(!string.IsNullOrEmpty(subtitle));
        }

        /// <summary>The title only (already translated), keeping the pictogram and the line under it.</summary>
        public void SetTitle(string title) => m_Title.text = title ?? string.Empty;

        /// <summary>
        /// A pictogram by name (a Lucide or game icon, as content names its
        /// own: a plugin's panel) in place of the <see cref="IconKind"/>; null
        /// goes back to the kind. Unknown names draw a package.
        /// </summary>
        public void SetIcon(string iconName) => m_Icon.GlyphName = string.IsNullOrEmpty(iconName) ? null : iconName;

        /// <summary>
        /// A rendered picture of the thing in place of the pictogram (the
        /// thumbnail service's, issue #466); null goes back to the pictogram.
        /// </summary>
        public void SetPicture(Texture texture)
        {
            m_Image.image = texture;
            m_Image.SetShown(texture != null);
            m_Icon.SetShown(texture == null);
        }

        /// <summary>
        /// The co-op line for the panel of tool or panel <paramref name="toolId"/>
        /// (<see cref="Core.Politics.CoopRoles.GrantsOfTool"/>): shown when its
        /// decisions are another role's, hidden otherwise and outside co-op.
        /// Null hides it.
        /// </summary>
        public void SetRoleNote(string toolId)
        {
            string note = toolId == null ? null
                : Core.Politics.CoopRoles.PanelNote(Core.Politics.GovernanceSession.Local, Core.Politics.GovernanceSession.LocalPlayer, toolId);
            m_RoleNote.text = note ?? string.Empty;
            m_RoleNote.SetShown(!string.IsNullOrEmpty(note));
        }

        /// <summary>
        /// Puts tabs in the body (<see cref="Ui.TabView{T}"/>: the open tab's
        /// page built by <paramref name="fill"/>), replacing what was there.
        /// </summary>
        public TabView SetTabs<T>([Localised] IReadOnlyList<(T value, string english)> tabs, T selected, Action<T, VisualElement> fill, Action<T> opened = null)
        {
            m_Content.Clear();
            Tabs = Ui.TabView(tabs, selected, fill, opened);
            NameTabs(Id, Tabs);
            m_Content.Add(Tabs);
            return Tabs;
        }

        /// <summary>
        /// Names each tab header of <paramref name="view"/> <c>owner/tab</c>,
        /// the tab being its value in kebab case (<c>economy.budget/treasury</c>,
        /// <c>emergency/winter</c>), so scripted runs and tests can press it
        /// (issue #908; docs/UI.md, "Scripting and screenshots"). Only the
        /// view's own tabs: a tab view inside a page keeps its names.
        /// </summary>
        public static void NameTabs(string owner, TabView view)
        {
            if (view == null) return;
            foreach (Tab tab in view.Query<Tab>().ToList())
            {
                if (tab.GetFirstAncestorOfType<TabView>() != view) continue;
                tab.tabHeader.name = TabName(owner, tab.userData);
            }
        }

        /// <summary>The name of tab <paramref name="value"/> of <paramref name="owner"/>: <c>owner/value</c>, the value in kebab case.</summary>
        public static string TabName(string owner, object value) => owner + "/" + KebabCase(value?.ToString());

        /// <summary><c>BeforeAfter</c> becomes <c>before-after</c>, <c>HTTPServer</c> <c>http-server</c>; spaces and underscores become hyphens.</summary>
        public static string KebabCase(string text)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;
            var sb = new System.Text.StringBuilder(text.Length + 4);
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c == ' ' || c == '_' || c == '-')
                {
                    if (sb.Length > 0 && sb[sb.Length - 1] != '-') sb.Append('-');
                    continue;
                }

                // A capital starts a word after a small letter, or ends a run of capitals before one (HTTPServer).
                bool starts = char.IsUpper(c) && i > 0
                    && (!char.IsUpper(text[i - 1]) || (i + 1 < text.Length && char.IsLower(text[i + 1])));
                if (starts && sb.Length > 0 && sb[sb.Length - 1] != '-') sb.Append('-');
                sb.Append(char.ToLowerInvariant(c));
            }

            return sb.ToString().TrimEnd('-');
        }

        /// <summary>Removes the tabs (and everything else in the body).</summary>
        public void ClearBody()
        {
            m_Content.Clear();
            Tabs = null;
        }

        /// <summary>Shows the frame in its slot: what held the slot closes, or steps aside while pinned.</summary>
        public void Open()
        {
            Root.SetShown(true);
            bool was = IsOpen;
            IsOpen = true;
            ShowHelp();
            HudLayout.Open(Slot, Id, Close, shown => Root.SetShown(shown));
            if (!was) UiSounds.Play("ui.open");
        }

        /// <summary>Hides the frame and gives its slot back.</summary>
        public void Close()
        {
            if (!IsOpen)
            {
                Root.SetShown(false);
                return;
            }

            IsOpen = false;
            Root.SetShown(false);
            HudLayout.Closed(Id);
            UiSounds.Play("ui.close");
            Closed?.Invoke();
        }

        /// <summary>Stops listening to the layout (the owner is destroyed).</summary>
        public void Dispose() => Listen(false);

        bool m_Listening;

        void Listen(bool on)
        {
            if (on == m_Listening) return;
            m_Listening = on;
            if (on) HudLayout.Changed += ShowPin;
            else HudLayout.Changed -= ShowPin;
        }

        void TogglePin() => HudLayout.SetPinned(Id, !IsPinned);

        void ShowPin() => m_Pin?.EnableInClassList("os-on", IsPinned);
    }
}
