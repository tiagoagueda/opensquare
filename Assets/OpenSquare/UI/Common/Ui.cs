using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using OpenSquare.Presentation.Tools;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// Shared plumbing for the game UI (UI Toolkit): one panel for every
    /// screen, the stylesheet, small builders that keep screen code short, and
    /// the translation pass.
    ///
    /// Screens are built in C# and styled entirely by
    /// <c>Resources/OpenSquareUI/</c> (<see cref="StyleSheetNames"/>), so the look can be changed
    /// without touching code. Every visible string goes through
    /// <see cref="Translations.T(string)"/>, British English being the key.
    /// Parameters marked <see cref="LocalisedAttribute"/> take English and
    /// translate it themselves (docs/UI.md, "Text").
    /// </summary>
    public static class Ui
    {
        public const string ResourceFolder = "OpenSquareUI/";

        static PanelSettings s_Panel;
        static StyleSheet s_Style;

        /// <summary>Reference resolution the layout is designed for; the UI scales with the screen from it.</summary>
        public static readonly Vector2Int ReferenceResolution = new Vector2Int(1920, 1080);

        /// <summary>The one panel all game UI documents share, created on first use.</summary>
        public static PanelSettings Panel
        {
            get
            {
                if (s_Panel == null)
                {
                    s_Panel = LanguageFonts.CreatePanel();
                    s_Panel.name = "OpenSquare UI";
                    s_Panel.themeStyleSheet = Resources.Load<ThemeStyleSheet>(ResourceFolder + "Theme");
                    s_Panel.scaleMode = PanelScaleMode.ScaleWithScreenSize;
                    s_Panel.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
                    s_Panel.match = 1f;
                    s_Panel.clearColor = false;
                    LanguageFonts.Choose(s_Panel, Translations.Language);
                    ApplyScale(UserSettings.Current.UiScale);
                }

                return s_Panel;
            }
        }

        public static StyleSheet Style => s_Style != null ? s_Style : s_Style = Resources.Load<StyleSheet>(ResourceFolder + "Common");

        /// <summary>
        /// The game's style sheets, in the order they are added: Common (variables, buttons, fields, menus),
        /// then Hud (top bar, toolbar, submenus, timeline, console), then Panels (in-game panels and windows), then Menu
        /// (the pause menu's pages) and FirstStart (the first start screen).
        /// One sheet until M12 split it; a later sheet's rule wins over an earlier one's as a later rule did.
        /// </summary>
        public static readonly string[] StyleSheetNames = { "Common", "Hud", "Panels", "Menu", "FirstStart", "Tutorials" };

        static StyleSheet[] s_Styles;

        public static IReadOnlyList<StyleSheet> Styles
        {
            get
            {
                if (s_Styles == null)
                {
                    s_Styles = new StyleSheet[StyleSheetNames.Length];
                    for (int i = 0; i < StyleSheetNames.Length; i++)
                    {
                        s_Styles[i] = i == 0 ? Style : Resources.Load<StyleSheet>(ResourceFolder + StyleSheetNames[i]);
                    }
                }

                return s_Styles;
            }
        }

        /// <summary>Adds the game's style sheets to <paramref name="root"/>, in order.</summary>
        public static void AddStyles(VisualElement root)
        {
            foreach (StyleSheet sheet in Styles)
            {
                if (sheet != null)
                {
                    root.styleSheets.Add(sheet);
                }
            }
        }

        /// <summary>Makes everything bigger or smaller (1 = designed size).</summary>
        public static void ApplyScale(float scale)
        {
            s_Scale = Mathf.Clamp(scale, 0.6f, 2f);
            Fit();
        }

        static float s_Scale = 1f;
        static int s_WindowHeight;

        // The text size on the roots: the chosen one, or a bigger one in a small window.
        static TextSize s_FittedSize;

        /// <summary>The lines the interface is drawn on; 0 without a window (tests and other batch runs).</summary>
        static int WindowHeight()
        {
            if (s_Panel != null && s_Panel.targetTexture != null) return s_Panel.targetTexture.height;
            return Application.isBatchMode ? 0 : Screen.height;
        }

        /// <summary>Puts the chosen sizes in force, raised where text would come out under 9 real pixels (<see cref="TextFit"/>, #1997).</summary>
        static void Fit()
        {
            s_WindowHeight = WindowHeight();
            (TextSize text, float scale) = TextFit.For(s_WindowHeight, s_Scale, s_TextSize);
            if (text != s_FittedSize)
            {
                s_FittedSize = text;
                foreach (WeakReference<VisualElement> reference in s_Roots)
                {
                    if (reference.TryGetTarget(out VisualElement root)) ApplyAppearanceClasses(root);
                }
            }

            if (s_Panel == null)
            {
                return;
            }

            s_Panel.referenceResolution = new Vector2Int(
                Mathf.RoundToInt(ReferenceResolution.x / scale), Mathf.RoundToInt(ReferenceResolution.y / scale));
        }

        static bool s_ShowKeyHints;

        /// <summary>
        /// Shows or hides the keyboard key beside each button that has one
        /// (an accessibility setting, off by default; the key is always in the
        /// button's tooltip). Applies to every document, open or opened later.
        /// </summary>
        public static void ApplyKeyHints(bool shown)
        {
            s_ShowKeyHints = shown;
            foreach (WeakReference<VisualElement> reference in s_Roots)
            {
                if (reference.TryGetTarget(out VisualElement root)) root.EnableInClassList("os-show-keys", shown);
            }
        }

        static ColourPalette s_Palette;
        static TextSize s_TextSize;

        /// <summary>The style class a palette adds to every document root; its rules in Common.uss ("M12 H1: palettes") swap the colour tokens.</summary>
        public static string PaletteClass(ColourPalette palette) => palette switch
        {
            ColourPalette.Deuteranopia => "os-pal-deuteranopia",
            ColourPalette.Protanopia => "os-pal-protanopia",
            ColourPalette.Tritanopia => "os-pal-tritanopia",
            ColourPalette.HighContrast => "os-pal-contrast",
            _ => null,
        };

        /// <summary>The style class a text size adds to every document root; its rules in Common.uss scale the shared text classes.</summary>
        public static string TextSizeClass(TextSize size) => size switch
        {
            TextSize.Large => "os-text-large",
            TextSize.Larger => "os-text-larger",
            _ => null,
        };

        /// <summary>
        /// Puts a palette and a text size in force on every document, open or
        /// opened later: one class each on the root, so the stylesheet's
        /// <c>--os-*</c> tokens and font sizes change and nothing is rebuilt
        /// (issue #487). Code that paints by hand reads <see cref="ColourPalettes"/>.
        /// </summary>
        public static void ApplyAppearance(ColourPalette palette, TextSize size)
        {
            s_Palette = palette;
            s_TextSize = size;
            Fit();
            foreach (WeakReference<VisualElement> reference in s_Roots)
            {
                if (reference.TryGetTarget(out VisualElement root)) ApplyAppearanceClasses(root);
            }
        }

        static void ApplyAppearanceClasses(VisualElement root)
        {
            // A dropdown's popup hangs on the panel's own root, outside every document: the text size goes there too (#1997).
            VisualElement panelRoot = root.panel?.visualTree;
            foreach (ColourPalette p in Enum.GetValues(typeof(ColourPalette)))
            {
                string c = PaletteClass(p);
                if (c != null) root.EnableInClassList(c, p == s_Palette);
            }

            foreach (TextSize t in Enum.GetValues(typeof(TextSize)))
            {
                string c = TextSizeClass(t);
                if (c == null) continue;
                root.EnableInClassList(c, t == s_FittedSize);
                panelRoot?.EnableInClassList(c, t == s_FittedSize);
            }
        }

        /// <summary>A tooltip that names the key too, "Bulldoze (3)", unless the name already says it.</summary>
        public static string WithKey(string tooltip, string key)
        {
            if (string.IsNullOrEmpty(key) || tooltip.Contains("(" + key)) return tooltip;
            return tooltip + " (" + key + ")";
        }

        /// <summary>
        /// Creates a UI document on <paramref name="host"/> with the shared
        /// panel and stylesheet, and returns its root, ready for content.
        /// Clicks on empty parts of the root fall through to the world.
        /// </summary>
        public static VisualElement CreateDocument(GameObject host, int sortingOrder = 0)
        {
            EnsureEventSystem();
            var document = host.AddComponent<UIDocument>();
            document.panelSettings = Panel;
            document.sortingOrder = sortingOrder;
            VisualElement root = document.rootVisualElement;
            AddStyles(root);
            root.AddToClassList("os-root");
            root.EnableInClassList(MenuSubmitHold.AboveClass, sortingOrder >= HudLayers.Modal); // answers over the pause menu
            root.EnableInClassList("os-show-keys", s_ShowKeyHints);
            ApplyAppearanceClasses(root);
            // The window may be made smaller or bigger (#1997).
            root.schedule.Execute(() => { if (WindowHeight() != s_WindowHeight) Fit(); }).Every(500);
            root.pickingMode = PickingMode.Ignore;
            UiSounds.Attach(root);

            // While a text field has the focus, game shortcuts and camera keys stay quiet.
            root.RegisterCallback<FocusInEvent>(e => ToolCoordinator.TextInputActive = IsTextInput(e.target as VisualElement), TrickleDown.TrickleDown);
            root.RegisterCallback<FocusOutEvent>(e =>
            {
                if (IsTextInput(e.target as VisualElement)) ToolCoordinator.TextInputActive = false;
            }, TrickleDown.TrickleDown);
            TrackForRetranslation(root);
            LanguageFonts.ApplyTo(root);
            root.RegisterCallback<AttachToPanelEvent>(_ => LanguageFonts.ApplyTo(root)); // shown again after every document was hidden: a new panel
            return root;
        }

        static bool IsTextInput(VisualElement element)
        {
            for (VisualElement e = element; e != null; e = e.parent)
            {
                if (e.ClassListContains(TextField.ussClassName) || e.ClassListContains("unity-base-text-field"))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// UI Toolkit reads the mouse and keyboard through an event system with
        /// the Input System module (the project uses the Input System only).
        /// </summary>
        static void EnsureEventSystem()
        {
            if (UnityEngine.Object.FindAnyObjectByType<EventSystem>() != null)
            {
                return;
            }

            var go = new GameObject("Event System");
            go.AddComponent<EventSystem>();
            var module = go.AddComponent<InputSystemUIInputModule>();
            module.AssignDefaultActions();
        }

        /// <summary>
        /// Whether a screen position (origin bottom left, as the Input System
        /// reports it) is over a pickable element of <paramref name="root"/>'s panel.
        /// </summary>
        public static bool IsPointerOver(VisualElement root, Vector2 screen)
        {
            if (root?.panel == null)
            {
                return false;
            }

            Vector2 panelPoint = RuntimePanelUtils.ScreenToPanel(root.panel, new Vector2(screen.x, Screen.height - screen.y));
            VisualElement picked = root.panel.Pick(panelPoint);
            return picked != null && picked != root && picked.pickingMode == PickingMode.Position && IsInside(picked, root);
        }

        static bool IsInside(VisualElement element, VisualElement root)
        {
            for (VisualElement e = element; e != null; e = e.parent)
            {
                if (e == root)
                {
                    return true;
                }
            }

            return false;
        }

        // ---------- Builders ----------

        public static VisualElement Box(params string[] classes)
        {
            var e = new VisualElement();
            foreach (string c in classes)
            {
                e.AddToClassList(c);
            }

            return e;
        }

        // ---------- Plain text (#1051) ----------
        //
        // UI Toolkit parses rich-text tags (<color>, <size>, <a href>, <link>...) in every label and button
        // unless told not to, and much of what the game shows was written by someone else: package and
        // repository text, plugin panels and notices, other players' names, save titles, server and git
        // messages, translations from package language files. So every builder here makes its text plain,
        // shown as typed, tags and all; Rich is the one exception, for the game's own markup. Text elements
        // made elsewhere (a Button with words, a Slider's label) go through Plain or PlainAll, and lists drawn
        // by Unity's menus, which cannot be made plain, through Defang. docs/UI.md, "Text others wrote".

        /// <summary>Turns rich text off on <paramref name="element"/>: its text is shown exactly as given.</summary>
        public static T Plain<T>(T element) where T : TextElement
        {
            if (element != null) element.enableRichText = false;
            return element;
        }

        /// <summary>
        /// Turns rich text off on <paramref name="element"/> and every text inside it: the label of a
        /// slider, toggle or text field, the shown choice of a dropdown, the words of a button.
        /// </summary>
        public static T PlainAll<T>(T element) where T : VisualElement
        {
            element?.Query<TextElement>().ForEach(t => t.enableRichText = false);
            return element;
        }

        /// <summary>
        /// For text drawn where rich text cannot be turned off (the items of Unity's dropdown menus):
        /// the angle brackets that open a tag become look-alike quotes, so a tag shows as words.
        /// </summary>
        public static string Defang(string text) =>
            string.IsNullOrEmpty(text) || (text.IndexOf('<') < 0 && text.IndexOf('>') < 0)
                ? text
                : text.Replace('<', '‹').Replace('>', '›');

        /// <summary>A dropdown whose choices are shown as typed, in the field and in its list.</summary>
        public static DropdownField PlainChoices(DropdownField field)
        {
            if (field == null) return null;
            Func<string, string> list = field.formatListItemCallback;
            Func<string, string> selected = field.formatSelectedValueCallback;
            field.formatListItemCallback = s => Defang(list != null ? list(s) : s);
            field.formatSelectedValueCallback = s => Defang(selected != null ? selected(s) : s);
            return PlainAll(field);
        }

        /// <summary>
        /// A label that parses rich-text tags: only for the game's own markup written in code (the
        /// coloured name in the title), never for text that comes from a file, a server or a player.
        /// </summary>
        public static Label Rich(string trustedMarkup, params string[] classes)
        {
            Label label = Raw(trustedMarkup, classes);
            label.enableRichText = true;
            return label;
        }

        /// <summary>A label; <paramref name="english"/> is translated now and on language change.</summary>
        public static Label Text([Localised] string english, params string[] classes)
        {
            var label = Plain(new Label());
            Localise(label, english);
            foreach (string c in classes)
            {
                label.AddToClassList(c);
            }

            return label;
        }

        /// <summary>A label shown exactly as given (names, numbers), tags and all: never translated, never rich text.</summary>
        public static Label Raw(string text, params string[] classes)
        {
            var label = Plain(new Label(text));
            foreach (string c in classes)
            {
                label.AddToClassList(c);
            }

            return label;
        }

        public static Button Button([Localised] string english, Action clicked, params string[] classes)
        {
            var button = Plain(new Button(clicked));
            Localise(button, english);
            foreach (string c in classes)
            {
                button.AddToClassList(c);
            }

            return button;
        }

        public static Button IconButton(IconKind icon, [Localised] string englishTooltip, Action clicked, params string[] classes)
        {
            var button = Plain(new Button(clicked));
            button.AddToClassList("os-icon-button");
            foreach (string c in classes)
            {
                button.AddToClassList(c);
            }

            button.Add(new Icon(icon));
            if (!string.IsNullOrEmpty(englishTooltip))
            {
                LocaliseTooltip(button, englishTooltip);
            }

            return button;
        }

        public static T With<T>(this T element, params VisualElement[] children) where T : VisualElement
        {
            foreach (VisualElement child in children)
            {
                if (child != null)
                {
                    element.Add(child);
                }
            }

            return element;
        }

        public static T Classes<T>(this T element, params string[] classes) where T : VisualElement
        {
            foreach (string c in classes)
            {
                element.AddToClassList(c);
            }

            return element;
        }

        public static void SetShown(this VisualElement element, bool shown) => element.EnableInClassList("os-hidden", !shown);

        public static void SetSelected(this VisualElement element, bool selected) => element.EnableInClassList("os-selected", selected);

        /// <summary>A row of buttons where exactly one is selected.</summary>
        public static VisualElement Segmented<T>([Localised] IReadOnlyList<(T value, string english)> options, Func<T> get, Action<T> set)
        {
            var row = Box("os-segmented");
            var buttons = new List<(Button, T)>();
            void Refresh()
            {
                T current = get();
                foreach ((Button b, T v) in buttons)
                {
                    b.SetSelected(EqualityComparer<T>.Default.Equals(v, current));
                }
            }

            foreach ((T value, string english) in options)
            {
                T v = value;
                Button b = Button(english, () => { set(v); Refresh(); });
                buttons.Add((b, v));
                row.Add(b);
            }

            Refresh();
            row.userData = (Action)Refresh;
            return row;
        }

        /// <summary>
        /// One choice out of a few, as UI Toolkit's <see cref="ToggleButtonGroup"/>:
        /// joined buttons, exactly one checked. Like <see cref="Segmented{T}"/>, but
        /// read by assistive tools and keyboard navigation as a single control;
        /// use it for short either/or choices (left or right, off or on).
        /// </summary>
        public static ToggleButtonGroup ToggleGroup<T>([Localised] IReadOnlyList<(T value, string english)> options, Func<T> get, Action<T> set)
        {
            var group = new ToggleButtonGroup { isMultipleSelection = false, allowEmptySelection = false };
            group.AddToClassList("os-toggle-group");
            foreach ((T _, string english) in options)
            {
                var button = Plain(new Button());
                Localise(button, english);
                group.Add(button);
            }

            void Show()
            {
                T current = get();
                var state = new ToggleButtonGroupState(0UL, options.Count);
                for (int i = 0; i < options.Count; i++)
                {
                    if (EqualityComparer<T>.Default.Equals(options[i].value, current)) state[i] = true;
                }

                group.SetValueWithoutNotify(state);
            }

            group.RegisterValueChangedCallback(e =>
            {
                for (int i = 0; i < options.Count; i++)
                {
                    if (e.newValue[i])
                    {
                        set(options[i].value);
                        return;
                    }
                }
            });
            Show();
            group.userData = (Action)Show;
            return group;
        }

        /// <summary>
        /// One choice out of a list some of which cannot be chosen: a field
        /// that opens Unity's <see cref="GenericDropdownMenu"/>, with those
        /// listed greyed (a <see cref="DropdownField"/> has no disabled
        /// choices). The names are shown as given. The menu's dark look is in
        /// <c>Theme.tss</c>, as for every dropdown. <paramref name="hover"/>
        /// gives a choice's tooltip (a language's share translated, #1509), shown
        /// on greyed choices too; null or empty for none. <paramref name="languageNames"/>:
        /// the choices are languages' own names, in any script (#1997).
        /// </summary>
        public static Button Dropdown(IReadOnlyList<(string name, bool enabled)> choices, Func<int> get, Action<int> set,
            Func<int, string> hover = null, bool languageNames = false)
        {
            var field = Plain(new Button());
            field.AddToClassList("os-dropdown");
            var label = Raw(string.Empty, "os-grow");
            if (languageNames) LanguageFonts.ShowNames(label);
            field.Add(label);
            field.Add(new Icon("chevron-down").Classes("os-icon-md"));
            void Show()
            {
                int current = get();
                label.text = current >= 0 && current < choices.Count ? choices[current].name : string.Empty;
            }

            field.clicked += () =>
            {
                var menu = new GenericDropdownMenu();
                int current = get();
                for (int i = 0; i < choices.Count; i++)
                {
                    int at = i;
                    if (choices[i].enabled)
                    {
                        menu.AddItem(Defang(choices[i].name), i == current, () =>
                        {
                            set(at);
                            Show();
                        });
                    }
                    else
                    {
                        menu.AddDisabledItem(Defang(choices[i].name), false);
                    }
                }

                if (languageNames) LanguageFonts.ShowNames(menu.contentContainer);
                menu.DropDown(field.worldBound, field, true);
                if (hover != null)
                {
                    AddHovers(menu, choices.Count, hover);
                }
            };
            Show();
            field.userData = choices;
            return field;
        }

        // The menu's items are its content's children, one per choice in order. The menu sits outside
        // every document root, so it shows tooltips by itself; its tooltip's look is in Theme.tss.
        static void AddHovers(GenericDropdownMenu menu, int count, Func<int, string> hover)
        {
            VisualElement items = menu.contentContainer;
            if (items == null)
            {
                return;
            }

            bool any = false;
            for (int i = 0; i < count && i < items.childCount; i++)
            {
                string text = hover(i);
                if (string.IsNullOrEmpty(text)) continue;
                items[i].tooltip = text;
                any = true;
            }

            VisualElement popup = items;
            while (popup != null && !popup.ClassListContains("unity-base-dropdown"))
            {
                popup = popup.parent;
            }

            if (any && popup != null)
            {
                Tooltips.Enable(popup);
            }
        }

        /// <summary>
        /// Pages behind a row of tabs, as UI Toolkit's <see cref="UnityEngine.UIElements.TabView"/>.
        /// A tab's content is built by <paramref name="fill"/> when the tab opens
        /// and dropped when another opens, so a heavy page (the place picker's map)
        /// costs nothing while hidden and always shows fresh values.
        /// <paramref name="opened"/> hears which tab is open (to remember it).
        /// </summary>
        public static TabView TabView<T>([Localised] IReadOnlyList<(T value, string english)> tabs, T selected,
            Action<T, VisualElement> fill, Action<T> opened = null, Func<string, string> translate = null)
        {
            var view = new TabView();
            view.AddToClassList("os-tab-view");
            var all = new List<Tab>();
            foreach ((T value, string english) in tabs)
            {
                var tab = new Tab(translate != null ? translate(english) : Translations.T(english)) { userData = value };
                PlainAll(tab.tabHeader);
                all.Add(tab);
                view.Add(tab);
            }

            Tab open = null;
            void Open(Tab tab)
            {
                if (tab == null || tab == open) return;
                open = tab;
                foreach (Tab t in all)
                {
                    t.Clear();
                    t.tabHeader.SetSelected(t == tab);
                }

                fill((T)tab.userData, tab);
                opened?.Invoke((T)tab.userData);
            }

            view.activeTabChanged += (_, now) => Open(now);
            WrapTabHeaders(view, all);
            view.RegisterCallback<AttachToPanelEvent>(_ => WrapTabHeaders(view, all));

            Tab first = all.Find(t => EqualityComparer<T>.Default.Equals((T)t.userData, selected)) ?? all[0];
            view.activeTab = first;
            Open(first);
            return view;
        }

        /// <summary>
        /// #1221: the strip that holds the tab headers wraps to as many rows as it needs and shows every
        /// tab, instead of clipping the last ones or hiding them behind scroll arrows. The strip's own
        /// style (a one row viewport that hides what overflows) is set from code too, so it wins over
        /// whatever the control sets, and it reaches the parents of the headers whatever the control's layout.
        /// </summary>
        static void WrapTabHeaders(TabView view, List<Tab> tabs)
        {
            foreach (Tab tab in tabs)
            {
                for (VisualElement strip = tab.tabHeader?.parent; strip != null && strip != view; strip = strip.parent)
                {
                    strip.style.flexDirection = FlexDirection.Row;
                    strip.style.flexWrap = Wrap.Wrap;
                    strip.style.flexShrink = 1;
                    strip.style.overflow = Overflow.Visible;
                    strip.style.height = StyleKeyword.Auto;
                    strip.style.maxHeight = StyleKeyword.None;
                }
            }
        }

        /// <summary>Opens the tab of <see cref="TabView{T}"/> that shows <paramref name="value"/>.</summary>
        public static void OpenTab<T>(TabView view, T value)
        {
            foreach (Tab tab in view.Query<Tab>().ToList())
            {
                if (tab.userData is T v && EqualityComparer<T>.Default.Equals(v, value))
                {
                    view.activeTab = tab;
                    return;
                }
            }
        }

        /// <summary>A native checkbox with a wrapping label, translated again on language change.</summary>
        public static Toggle Checkbox([Localised] string english = null, bool value = false)
        {
            Toggle toggle = CheckboxRaw(english, value);
            if (!string.IsNullOrEmpty(english)) Localise(toggle.Q<Label>(className: "unity-toggle__text"), english);
            return toggle;
        }

        /// <summary>A checkbox for text already translated by the caller, such as a plugin's own text.</summary>
        public static Toggle CheckboxRaw(string text = null, bool value = false)
        {
            var toggle = new Toggle { text = text, value = value };
            toggle.AddToClassList("os-checkbox");
            return PlainAll(toggle);
        }

        /// <summary>A label and control on one line; checkboxes own their clickable label.</summary>
        public static VisualElement Field([Localised] string englishLabel, VisualElement control)
        {
            var row = Box("os-row");
            row.AddToClassList("os-field");
            // A checkbox owns its label so clicking the words also changes it.
            if (control is Toggle toggle && string.IsNullOrEmpty(toggle.text))
            {
                toggle.text = englishLabel;
                Localise(toggle.Q<Label>(className: "unity-toggle__text"), englishLabel);
                toggle.AddToClassList("os-grow");
                row.Add(toggle);
                return row;
            }
            Label label = Text(englishLabel, "os-dim");
            label.AddToClassList("os-field-label");
            row.Add(label);
            control.AddToClassList("os-grow");
            row.Add(control);
            return row;
        }

        // ---------- Translation ----------

        static readonly List<WeakReference<VisualElement>> s_Roots = new List<WeakReference<VisualElement>>();
        static bool s_Listening;

        /// <summary>
        /// Every document made by <see cref="CreateDocument"/> re-translates
        /// its builder-made text when the language changes, so screens need
        /// no code of their own for it.
        /// </summary>
        static void TrackForRetranslation(VisualElement root)
        {
            s_Roots.Add(new WeakReference<VisualElement>(root));
            if (!s_Listening)
            {
                s_Listening = true;
                Translations.Changed += RetranslateAll;
            }
        }

        static void RetranslateAll()
        {
            bool newFont = s_Panel != null && LanguageFonts.Choose(s_Panel, Translations.Language);
            VisualElement shown = null; // any document on screen: they share one panel
            for (int i = s_Roots.Count - 1; i >= 0; i--)
            {
                if (s_Roots[i].TryGetTarget(out VisualElement root) && root.panel != null)
                {
                    Retranslate(root);
                    shown = root;
                }
                else if (root == null)
                {
                    s_Roots.RemoveAt(i);
                }
            }

            LanguageFonts.ApplyTo(shown);
            if (newFont) LanguageFonts.Redraw(shown);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            s_Roots.Clear();
            s_Listening = false; // Translations clears its own event
            s_ShowKeyHints = false;
            s_Palette = ColourPalette.Normal;
            s_TextSize = TextSize.Normal;
            s_FittedSize = TextSize.Normal;
            s_Scale = 1f;
            s_WindowHeight = 0;
        }

        sealed class Original
        {
            public string Text;
            public string Tooltip;
        }

        static readonly ConditionalWeakTable<VisualElement, Original> s_Originals = new ConditionalWeakTable<VisualElement, Original>();

        /// <summary>Sets an element's text from English and remembers it, so <see cref="Retranslate"/> can redo it.</summary>
        public static void Localise(TextElement element, [Localised] string english)
        {
            s_Originals.GetOrCreateValue(element).Text = english;
            element.text = Translations.T(english);
        }

        public static void LocaliseTooltip(VisualElement element, [Localised] string english)
        {
            s_Originals.GetOrCreateValue(element).Tooltip = english;
            element.tooltip = Translations.T(english);
        }

        /// <summary>Re-translates every element under <paramref name="root"/> made with these builders.</summary>
        public static void Retranslate(VisualElement root)
        {
            root.Query<VisualElement>().ForEach(e =>
            {
                if (!s_Originals.TryGetValue(e, out Original o))
                {
                    return;
                }

                if (o.Text != null && e is TextElement t)
                {
                    t.text = Translations.T(o.Text);
                }

                if (o.Tooltip != null)
                {
                    e.tooltip = Translations.T(o.Tooltip);
                }
            });
        }
    }
}
