using System.Collections;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;
using OpenSquare.Presentation;
using OpenSquare.Presentation.Debugging;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// The game's splash screen (issues #830, #916), over the start menu once per
    /// launch: square city blocks in the logo's view and colours, where the logo's
    /// one square grows into a grid that fills itself in, timed by
    /// <see cref="SplashPlan"/>. At
    /// the end, or on a click, a key or a gamepad button, the city does not fade:
    /// it is the start menu's background (<see cref="Backdrop"/> draws the same
    /// city, finished), so the cover's city is taken away and only its title,
    /// status line and skip hint fade, over the menu (issue #866). Unity's own
    /// splash is off (the project settings and <c>Editor/PlayerBuild.cs</c>).
    /// </summary>
    public sealed class SplashScreen : MonoBehaviour
    {
        /// <summary>Above every other document of the interface.</summary>
        const int SortingOrder = 1000;

        static bool s_Shown;

        VisualElement m_Cover;
        SplashCity m_City;
        Label m_Title;
        Label m_Line;
        float m_Time;
        float m_FadeFrom = -1f;
        bool m_Reduced;
        int m_Seed;
        string m_Shot;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => s_Shown = false;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            if (s_Shown || Application.isEditor || SceneManager.GetActiveScene().name != GameFlow.MenuScene
                || !SplashPlan.ShouldShow(System.Environment.GetCommandLineArgs(), Application.isBatchMode))
            {
                return;
            }

            s_Shown = true;
            var host = new GameObject("Splash Screen");
            DontDestroyOnLoad(host);
            host.AddComponent<SplashScreen>();
        }

        void Awake()
        {
            m_Reduced = MotionComfort.Reduced;
            m_Seed = System.Environment.TickCount;
            m_Shot = DevCommandLine.Value(SplashPlan.ShotSwitch);

            VisualElement root = Ui.CreateDocument(gameObject, SortingOrder);
            m_Cover = Ui.Box("os-fill");
            m_Cover.pickingMode = PickingMode.Position; // nothing under it can be clicked
            m_City = new SplashCity().Classes("os-fill");
            m_Cover.Add(m_City);

            m_Title = Ui.Rich("Open<color=#F2B544>Square</color>", "os-splash-title"); // i18n-ignore: the name
            m_Cover.Add(m_Title);
            m_Line = Ui.Raw(string.Empty, "os-splash-line");
            m_Cover.Add(m_Line);
            m_Cover.Add(Ui.Text("Click or press any key to skip", "os-splash-skip"));
            root.Add(m_Cover);
            Refresh();
        }

        IEnumerator Start()
        {
            if (m_Shot == null) yield break;
            while (m_Time < SplashPlan.Length(m_Reduced) - 2f * SplashPlan.FadeSeconds) yield return null;
            yield return new WaitForEndOfFrame();
            var texture = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false);
            texture.ReadPixels(new Rect(0, 0, Screen.width, Screen.height), 0, 0);
            texture.Apply();
            System.IO.File.WriteAllBytes(m_Shot, texture.EncodeToPNG());
            Destroy(texture);
            Application.Quit();
        }

        void Update()
        {
            // A long first frame (the menu loading) must not eat the animation.
            m_Time += Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            if (m_FadeFrom < 0f && (m_Time >= SplashPlan.Length(m_Reduced) - SplashPlan.FadeSeconds || (m_Shot == null && SkipPressed())))
            {
                m_FadeFrom = m_Time;
                HandOver();
            }

            if (m_FadeFrom >= 0f)
            {
                float left = 1f - (m_Time - m_FadeFrom) / SplashPlan.FadeSeconds;
                if (left <= 0f)
                {
                    Destroy(gameObject);
                    return;
                }

                m_Cover.style.opacity = left;
            }

            Refresh();
        }

        /// <summary>
        /// The city goes to the menu's background: a skip first jumps it to its finished state (what the
        /// background draws), and the drift carries on from the splash's own, so nothing moves at the cut.
        /// </summary>
        void HandOver()
        {
            bool ran = !m_Reduced && m_Time >= SplashPlan.Length(false) - SplashPlan.FadeSeconds; // ran to its end, not skipped
            float drive = ran ? SplashPlan.Drive(SplashPlan.SceneTime(m_Time, false)) : SplashPlan.FinishedDrive;
            if (m_City != null)
            {
                m_City.RemoveFromHierarchy();
                m_City = null;
            }

            CityDrive.Hand(drive);
        }

        static bool SkipPressed()
        {
            if (Keyboard.current?.anyKey.wasPressedThisFrame ?? false) return true;
            Mouse mouse = Mouse.current;
            if (mouse != null && (mouse.leftButton.wasPressedThisFrame || mouse.rightButton.wasPressedThisFrame)) return true;
            Gamepad pad = Gamepad.current;
            return pad != null && (pad.buttonSouth.wasPressedThisFrame || pad.startButton.wasPressedThisFrame);
        }

        void Refresh()
        {
            float t = SplashPlan.SceneTime(m_Time, m_Reduced);
            m_City?.Show(t, m_Reduced ? SplashPlan.FinishedDrive : SplashPlan.Drive(t));
            float title = SplashPlan.Title(t);
            m_Title.style.opacity = title;
            m_Title.style.translate = new Translate(0f, (1f - title) * 18f);
            string line = Translations.T(SplashPlan.Line(m_Time, m_Seed));
            if (m_Line.text != line) m_Line.text = line;
        }
    }
}
