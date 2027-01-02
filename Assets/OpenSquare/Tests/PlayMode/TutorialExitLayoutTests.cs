using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Tutorials;
using OpenSquare.UI;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace OpenSquare.Tests
{
    public class TutorialExitLayoutTests
    {
        /// <summary>
        /// A window size and interface size to look at the dialogs in. The panel is always 1080 / interface size
        /// units high, whatever the window: the larger the interface, the less room a dialog has.
        /// </summary>
        readonly struct View
        {
            public readonly int Width, Height;
            public readonly float Scale;

            /// <summary>
            /// The pause menu fits between the bars, by 2 units at 1920x1080. At other sizes text rounded up to whole
            /// pixels makes it a few units higher, and it may lie over the toolbar: its backdrop covers that anyway.
            /// </summary>
            public readonly bool PauseMenuClearsToolbar;

            public View(int width, int height, float scale, bool pauseMenuClearsToolbar)
            {
                Width = width;
                Height = height;
                Scale = scale;
                PauseMenuClearsToolbar = pauseMenuClearsToolbar;
            }

            public override string ToString() => FormattableString.Invariant($"{Width}x{Height}, interface size {Scale * 100f:0} %");
        }

        static readonly View[] s_Views =
        {
            new View(1920, 1080, 1f, true),
            new View(1366, 768, 1f, false),
            new View(1366, 768, 1.6f, false), // the largest interface size of the settings: the least room
        };

        /// <summary>Frames for a new size to be laid out, scroll bars and scrolling included.</summary>
        const int LayoutFrames = 5;

        TutorialProfile previousProfile;
        RenderTexture previousTarget;
        RenderTexture target;

        [UnityTest]
        [Timeout(15 * 60 * 1000)] // it loads a city: room for the slowest runner (TestTimeouts.Slow of the edit-mode tests)
        public IEnumerator PauseAndSaveDialogsStayCentredAboveTheTutorialToolbar()
        {
            previousProfile = TutorialProfile.Local;
            previousTarget = Ui.Panel.targetTexture;

            // Not the machine's window or its player's settings: a batch-mode editor has no game view, and the panel
            // gets the small size Unity falls back to. The texture's size is the panel's from its next update.
            Translations.Use(Translations.English, null);
            Ui.ApplyKeyHints(false);
            Ui.ApplyAppearance(ColourPalette.Normal, TextSize.Normal);
            Show(s_Views[0]);

            TutorialProfile.Local = new TutorialProfile();
            TutorialSession.Next = Tutorial.ParseFile("test", "layout.toml", "name = \"Layout\"\n[wait]\ntext = \"Wait here.\"");
            yield return SceneManager.LoadSceneAsync(GameFlow.CityScene);
            yield return null;
            Assert.That(TutorialSession.Active, Is.Not.Null);

            var hud = Object.FindAnyObjectByType<Hud>().GetComponent<UIDocument>().rootVisualElement;
            var toolbar = hud.Q(className: "os-toolbar");
            var menuButton = hud.Q(className: "os-topbar-section").Q<Button>();
            using (var submit = NavigationSubmitEvent.GetPooled())
            {
                submit.target = menuButton;
                menuButton.SendEvent(submit);
            }
            yield return null;
            var root = HudLayout.ModalRoot();
            var pause = root.Q(className: "os-modal");
            Assert.That(pause, Is.Not.Null, "The menu button must open the pause menu.");
            var scroll = pause.Q<ScrollView>();
            Assert.That(scroll, Is.Not.Null, "The pause menu must scroll when it has no room.");
            List<float> heights = null;
            foreach (View view in s_Views)
            {
                Show(view);
                for (int i = 0; i < LayoutFrames; i++) yield return null;
                CheckDialog("pause menu", view, root, toolbar, view.PauseMenuClearsToolbar);
                CheckButtons("pause menu", view, pause, ref heights);
                if (view.Scale <= 1f)
                {
                    Assert.That(scroll.verticalScroller.resolvedStyle.display, Is.EqualTo(DisplayStyle.None),
                        $"pause menu at {view}: it has room, so no scroll bar; content {scroll.contentContainer.worldBound}, viewport {scroll.contentViewport.worldBound}.");
                }

                foreach (string name in new[] { "pause.resume", "pause.quit-game" })
                {
                    var button = pause.Q<Button>(name);
                    scroll.ScrollTo(button);
                    for (int i = 0; i < LayoutFrames; i++) yield return null;
                    Rect viewport = scroll.contentViewport.worldBound;
                    string where = $"pause menu at {view}: {name} must be reachable by scrolling; button {button.worldBound}, viewport {viewport}.";
                    Assert.That(button.worldBound.yMin, Is.GreaterThanOrEqualTo(viewport.yMin - 1f), where);
                    Assert.That(button.worldBound.yMax, Is.LessThanOrEqualTo(viewport.yMax + 1f), where);
                }

                scroll.scrollOffset = Vector2.zero;
            }

            GameFlow.AskBeforeLeaving(() => Assert.Fail("Opening the prompt must not exit the city."));
            yield return null;
            var prompt = root.Q(className: "os-modal");
            Assert.That(prompt, Is.Not.Null.And.Not.SameAs(pause));
            heights = null;
            foreach (View view in s_Views)
            {
                Show(view);
                for (int i = 0; i < LayoutFrames; i++) yield return null;
                CheckDialog("prompt before leaving", view, root, toolbar, clearOfToolbar: true);
                CheckButtons("prompt before leaving", view, prompt, ref heights);
            }
        }

        /// <summary>
        /// Issue #1998: the goals card is away while a lesson is played or put aside, and back within seconds of its end;
        /// loading a city whose lesson was ended shows it too. Esc and the cross never end a lesson.
        /// </summary>
        [UnityTest]
        [Timeout(15 * 60 * 1000)]
        public IEnumerator TheGoalsCardComesBackAfterALessonAndAfterALoad()
        {
            previousProfile = TutorialProfile.Local;
            previousTarget = Ui.Panel.targetTexture;
            TutorialProfile.Local = new TutorialProfile();
            GameSetup previousSetup = GameSetup.Current;
            bool previousCard = UserSettings.Current.SandboxGoalCard;
            try
            {
                GameSetup.Current = new GameSetup { Mode = GameMode.Sandbox };
                UserSettings.Current.SandboxGoalCard = true;
                Tutorial lesson = TutorialSession.Installed.Find("core.tutorials/first-town");
                Assert.That(lesson, Is.Not.Null);
                TutorialSession.Next = lesson;
                yield return SceneManager.LoadSceneAsync(GameFlow.CityScene);
                yield return null;
                yield return null;
                Assert.That(Shown(TutorialHud.PanelId), Is.True);

                HudLayout.CloseNewest(); // what Esc does to the panels
                Assert.That(TutorialSession.Active.CardUp, Is.True, "Esc leaves the lesson alone");

                Press(Root(TutorialHud.PanelId).Q<Button>("tutorial.close"));
                yield return null;
                yield return null;
                Assert.That(TutorialSession.Active.Running, Is.True, "put aside, not ended");
                Assert.That(Shown(TutorialHud.PanelId), Is.False);
                Assert.That(Shown(TutorialHud.FoldedId), Is.True);
                Assert.That(Shown(NextGoalsHud.PanelId), Is.False);

                Press(Root(TutorialHud.FoldedId).Q<Button>("tutorial.resume"));
                yield return null;
                yield return null;
                Assert.That(Shown(TutorialHud.PanelId), Is.True);
                Assert.That(Shown(TutorialHud.FoldedId), Is.False);

                Press(Root(TutorialHud.PanelId).Q<Button>("tutorial.end"));
                yield return WaitForGoals();
                Assert.That(Shown(TutorialHud.PanelId), Is.False);
                Assert.That(Shown(NextGoalsHud.PanelId), Is.True, "the goals card after the lesson ended");

                // As a save of this city hands it over on loading.
                TutorialSaveState saved = TutorialSaveState.Of(TutorialSession.Active, GovernanceSession.LocalPlayer);
                Assert.That(saved.Ended, Is.True);
                TutorialSession.Saved = saved;
                yield return SceneManager.LoadSceneAsync(GameFlow.CityScene);
                yield return null;
                yield return WaitForGoals();
                Assert.That(TutorialSession.CanResume, Is.True, "the lesson can still be taken up");
                Assert.That(Shown(NextGoalsHud.PanelId), Is.True, "the goals card after the load");
            }
            finally
            {
                GameSetup.Current = previousSetup;
                UserSettings.Current.SandboxGoalCard = previousCard;
            }
        }

        static VisualElement Root(string panel) => HudRegistry.Panels.First(p => p.Id == panel).Root;

        static bool Shown(string panel) => !Root(panel).ClassListContains("os-hidden");

        static void Press(Button button)
        {
            Assert.That(button, Is.Not.Null);
            using var submit = NavigationSubmitEvent.GetPooled();
            submit.target = button;
            button.SendEvent(submit);
        }

        /// <summary>The card looks every five seconds.</summary>
        static IEnumerator WaitForGoals()
        {
            float until = Time.realtimeSinceStartup + 10f;
            while (!Shown(NextGoalsHud.PanelId) && Time.realtimeSinceStartup < until) yield return null;
        }

        /// <summary>Lays the game's interface out for a window of this size, by drawing it into a texture (as <see cref="OffscreenShots"/> does).</summary>
        void Show(View view)
        {
            RenderTexture old = target;
            target = new RenderTexture(view.Width, view.Height, 24) { name = "Tutorial exit layout test" };
            target.Create();
            Ui.Panel.targetTexture = target;
            Ui.ApplyScale(view.Scale);
            Release(old);
        }

        static void Release(RenderTexture texture)
        {
            if (texture == null) return;
            texture.Release();
            Object.Destroy(texture);
        }

        static void CheckDialog(string name, View view, VisualElement root, VisualElement toolbar, bool clearOfToolbar)
        {
            var screen = root.panel.visualTree.worldBound;
            var dialog = root.Q(className: "os-modal").worldBound;
            var bar = toolbar.worldBound;
            string where = $"{name} at {view}: dialog {dialog}, toolbar {bar}, screen {screen}.";
            float height = Ui.ReferenceResolution.y / view.Scale;
            Assert.That(screen.height, Is.EqualTo(height).Within(2f), "The panel must have taken the test's size; " + where);
            Assert.That(screen.width, Is.EqualTo(height * view.Width / view.Height).Within(2f), "The panel must have taken the test's size; " + where);
            Assert.That(dialog.width, Is.GreaterThan(0), where);
            Assert.That(dialog.height, Is.GreaterThan(0), where);
            Assert.That(bar.height, Is.GreaterThan(0), where);
            Assert.That(Vector2.Distance(dialog.center, screen.center), Is.LessThan(2f), "Not centred: " + where);
            Assert.That(dialog.xMin, Is.GreaterThanOrEqualTo(screen.xMin), "Off the screen: " + where);
            Assert.That(dialog.yMin, Is.GreaterThanOrEqualTo(screen.yMin), "Off the screen: " + where);
            Assert.That(dialog.xMax, Is.LessThanOrEqualTo(screen.xMax), "Off the screen: " + where);
            Assert.That(dialog.yMax, Is.LessThanOrEqualTo(screen.yMax), "Off the screen: " + where);
            if (clearOfToolbar) Assert.That(dialog.Overlaps(bar), Is.False, "Over the toolbar: " + where);
            var atToolbar = root.panel.Pick(bar.center);
            Assert.That(atToolbar == root || root.Contains(atToolbar), Is.True, "The backdrop must intercept clicks over the toolbar: " + where);
        }

        /// <summary>The dialog's buttons keep the height they had in the first view: one with no room scrolls, it is not squashed.</summary>
        static void CheckButtons(string name, View view, VisualElement dialog, ref List<float> heights)
        {
            var buttons = dialog.Query<Button>().ToList();
            heights ??= buttons.Select(b => b.worldBound.height).ToList();
            Assert.That(buttons.Count, Is.EqualTo(heights.Count).And.GreaterThan(0), $"{name} at {view}: buttons");
            for (int i = 0; i < buttons.Count; i++)
            {
                // Text heights are rounded up to whole pixels, so a button may differ by a unit or two.
                Assert.That(buttons[i].worldBound.height, Is.EqualTo(heights[i]).Within(3f),
                    $"{name} at {view}: the height of button {i} ({buttons[i].name}, \"{buttons[i].text}\") against {s_Views[0]}.");
            }
        }

        [UnityTearDown]
        public IEnumerator LeaveTutorial()
        {
            TutorialSession.Next = null;
            Ui.Panel.targetTexture = previousTarget;
            Release(target);
            target = null;
            UserSettings settings = UserSettings.Current;
            settings.ReloadLanguage();
            Ui.ApplyScale(settings.UiScale);
            Ui.ApplyKeyHints(settings.ShowKeyHints);
            Ui.ApplyAppearance(settings.Palette, settings.TextSize);
            yield return SceneManager.LoadSceneAsync(GameFlow.MenuScene);
            TutorialProfile.Local = previousProfile;
        }
    }
}
