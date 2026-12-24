using System.Linq;
using OpenSquare.Core.Achievements;
using OpenSquare.Core.Chronicle;
using OpenSquare.Core.Localization;
using OpenSquare.Presentation.Cameras;
using OpenSquare.Presentation.Sky;
using OpenSquare.Scripting;
using OpenSquare.Simulation.Chronicle;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// The short celebration of an achievement (docs/ACHIEVEMENTS.md
    /// "Celebration"): a banner under the top bar, a sound, and, where the
    /// achievement has a place, the camera glancing at it and coming back
    /// (<see cref="CameraGlance"/>). The banner closes by itself; "Stay here"
    /// or moving the camera ends the glance, and a setting turns it off. At
    /// night fireworks go up too (<see cref="FireworksPresenter"/>).
    /// Presentation only.
    /// </summary>
    public sealed class CelebrationHud : MonoBehaviour
    {
        public const string PanelId = "celebration";
        public const string Sound = "ui.achievement";

        /// <summary>A banner of another kind (a career step, a state challenge met, issue #651): its picture and words, already translated.</summary>
        public sealed class Banner
        {
            public string Icon = Achievement.DefaultIcon;
            public string Kicker = string.Empty;
            public string Title = string.Empty;
            public string Text = string.Empty;

            /// <summary>Lucide names of pictures shown under it (the tools a career step opens).</summary>
            public string[] Pictures = System.Array.Empty<string>();

            /// <summary>A button under it, and what it opens (the legacy after an election, issue #656); none when null.</summary>
            public string ActionLabel;
            public System.Action Action;
        }

        static event System.Action<Banner> s_Announced;

        /// <summary>Shows a banner of another kind, with the achievements' sound. Main thread.</summary>
        public static void Announce(Banner banner)
        {
            if (banner != null) s_Announced?.Invoke(banner);
        }

        // An achievement, or a big project's opening ceremony (issue #762), or another banner (#651).
        struct Earned
        {
            public Achievement Achievement;
            public ProjectOpening Opening;
            public Banner Custom;
            public float3? Cause;

            public object What => (object)Achievement ?? (object)Custom ?? Opening;
        }

        readonly CelebrationQueue<Earned> m_Queue = new CelebrationQueue<Earned>();
        readonly CameraGlance m_Glance = new CameraGlance();
        CameraView m_Home;
        RtsCameraController m_Camera;
        VisualElement m_Root;
        Button m_Stay;
        Button m_Back;
        Button m_Show;
        bool m_Changed;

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
            if (FindAnyObjectByType<RtsCameraController>() == null || FindAnyObjectByType<CelebrationHud>() != null)
            {
                return;
            }

            new GameObject("Celebration UI").AddComponent<CelebrationHud>();
        }

        void Start()
        {
            m_Root = Ui.Box("os-panel", "os-celebration", "os-col", "os-hidden");
            HudLayout.Place(m_Root, HudSlot.Toasts);
            HudRegistry.Register(new HudPanel { Id = PanelId, Root = m_Root });
            GameAchievements.Celebrated += OnCelebrated;
            ChronicleSession.ProjectOpened += OnOpened;
            s_Announced += OnAnnounced;
            Translations.Changed += MarkChanged;
        }

        void OnDestroy()
        {
            GameAchievements.Celebrated -= OnCelebrated;
            ChronicleSession.ProjectOpened -= OnOpened;
            s_Announced -= OnAnnounced;
            Translations.Changed -= MarkChanged;
        }

        void OnAnnounced(Banner banner)
        {
            m_Queue.Add(new Earned { Custom = banner });
            m_Changed = true;
        }

        void MarkChanged() => m_Changed = true;

        // Raised from inside a simulation tick: only noted here, shown in Update.
        void OnCelebrated(Achievement achievement, float3? cause)
        {
            m_Queue.Add(new Earned { Achievement = achievement, Cause = cause });
            m_Changed = true;
            FireworksPresenter.Celebrate(cause); // after dark, at once or on the next night (#782)
        }

        // A big project's ceremony: the same banner. Raised from inside a tick, too.
        void OnOpened(ProjectOpening opening, float3? place)
        {
            m_Queue.Add(new Earned { Opening = opening, Cause = place });
            m_Changed = true;
            FireworksPresenter.Celebrate(place); // a landmark's or another big project's opening (#782)
        }

        void Update()
        {
            if (m_Root == null) return;
            float seconds = Time.unscaledDeltaTime;
            bool next = m_Queue.Pass(seconds);
            if (next || m_Changed)
            {
                m_Changed = false;
                Rebuild();
            }

            if (m_Glance.Looking && m_Camera != null && m_Glance.Pass(Of(m_Camera.CurrentView), seconds))
            {
                m_Camera.GoTo(m_Home);
            }

            if (m_Queue.Showing)
            {
                m_Stay?.SetShown(m_Glance.Looking);
                m_Back?.SetShown(m_Glance.Looking);
                m_Show?.SetShown(!m_Glance.Looking);
            }
        }

        Earned m_Announced;

        void Rebuild()
        {
            m_Root.Clear();
            m_Stay = m_Back = m_Show = null;
            m_Root.SetShown(m_Queue.Showing);
            if (!m_Queue.Showing)
            {
                m_Announced = default;
                return;
            }

            Earned earned = m_Queue.Current;
            Achievement a = earned.Achievement;
            Banner custom = earned.Custom;
            string icon = a != null ? a.Icon : custom != null ? custom.Icon : Achievement.DefaultIcon;
            var header = Ui.Box("os-row");
            header.Add((GlyphPictures.Has(icon) ? new Icon(icon) : new Icon(Achievement.DefaultIcon)).Classes("os-lead-lg"));
            var title = Ui.Box("os-col", "os-grow");
            // TRANSLATORS: A label in the celebration hud (element os-tiny). Short text: keep the translation short too
            title.Add(a != null ? Ui.Text("Achievement unlocked", "os-tiny", "os-faint")
                // TRANSLATORS: A label in the celebration hud (element os-tiny). Short text: keep the translation short too
                : custom != null ? Ui.Raw(custom.Kicker, "os-tiny", "os-faint") : Ui.Text("Opening ceremony", "os-tiny", "os-faint"));
            title.Add(Ui.Raw(a != null ? Translations.TP(a.PackageId, a.Name) : custom != null ? custom.Title : earned.Opening.Title(), "os-celebration-title"));
            header.Add(title);
            // TRANSLATORS: A button label in the celebration hud, beside the close icon. Short text: keep the translation short too
            header.Add(Ui.IconButton(IconKind.Close, "Close", () =>
            {
                m_Queue.Dismiss();
                m_Changed = true;
            }, "os-quiet"));
            m_Root.Add(header);

            if (custom != null)
            {
                if (!string.IsNullOrEmpty(custom.Text)) m_Root.Add(Ui.Raw(custom.Text, "os-celebration-text"));
                if (custom.Pictures.Length > 0)
                {
                    var pictures = Ui.Box("os-row", "os-wrap-items");
                    foreach (string p in custom.Pictures) pictures.Add(new Icon(p).Classes("os-lead-sm"));
                    m_Root.Add(pictures);
                }

                if (custom.Action != null)
                {
                    m_Root.Add(Ui.Box("os-row", "os-celebration-buttons").With(Ui.Box("os-grow"), Ui.Plain(new Button(custom.Action) { text = custom.ActionLabel })));
                }
            }
            else if (a == null) m_Root.Add(Ui.Text("The ribbon is cut and people come to see it open.", "os-celebration-text"));
            else if (!string.IsNullOrEmpty(a.Description)) m_Root.Add(Ui.Raw(Translations.TP(a.PackageId, a.Description), "os-celebration-text"));
            if (a != null && a.Unlocks.Count > 0)
            {
                // TRANSLATORS: A text in the celebration hud (element os-tiny). {0} is a list of names, joined with commas
                m_Root.Add(Ui.Raw(Translations.T("Unlocks: {0}", string.Join(", ", a.Unlocks.Select(GameAchievements.UnlockName))), "os-tiny"));
            }

            if (m_Queue.More > 0)
            {
                // TRANSLATORS: A text in the celebration hud (element os-tiny). {0} is the count
                m_Root.Add(Ui.Raw(Translations.N(m_Queue.More, "And {0} more, on the timeline.", "And {0} more, on the timeline."), "os-tiny", "os-faint"));
            }

            if (earned.Cause.HasValue)
            {
                float3 cause = earned.Cause.Value;
                // TRANSLATORS: A button label in the celebration hud (element os-quiet). Short text: keep the translation short too
                m_Stay = Ui.Button("Stay here", () => m_Glance.Stay(), "os-quiet");
                // TRANSLATORS: A button label in the celebration hud (element os-quiet). Short text: keep the translation short too
                m_Back = Ui.Button("Go back", () =>
                {
                    m_Glance.Stay();
                    if (m_Camera != null) m_Camera.GoTo(m_Home);
                }, "os-quiet");
                // TRANSLATORS: A button label in the celebration hud (element os-quiet). Short text: keep the translation short too
                m_Show = Ui.Button("Show me", () =>
                {
                    if (FindCamera()) m_Camera.GoTo(ViewOf(cause, m_Camera.CurrentView));
                }, "os-quiet");
                m_Root.Add(Ui.Box("os-row", "os-celebration-buttons").With(Ui.Box("os-grow"), m_Stay, m_Back, m_Show));
            }

            // The sound and the glance come once for each, not again when the language changes.
            if (ReferenceEquals(m_Announced.What, earned.What)) return;
            m_Announced = earned;
            UiSounds.Play(Sound);
            Glance(earned.Cause);
        }

        bool FindCamera()
        {
            if (m_Camera == null) m_Camera = FindAnyObjectByType<RtsCameraController>();
            return m_Camera != null;
        }

        void Glance(float3? cause)
        {
            if (!FindCamera()) return;
            bool taken = m_Camera.IsFollowing || m_Camera.IsPicking || m_Camera.Scripted || m_Camera.PhotoMode;
            bool tool = HudRegistry.Tools.Any(t => t.IsActive());
            if (!CameraGlance.May(UserSettings.Current.AchievementCameraGlance, cause.HasValue, taken, tool)) return;

            CameraView home = m_Camera.CurrentView;
            m_Camera.GoTo(ViewOf(cause.Value, home));
            m_Glance.Begin(Of(home), Of(m_Camera.CurrentView));
            if (m_Glance.Home.Same(Of(home))) m_Home = home;
        }

        static CameraView ViewOf(float3 cause, CameraView from)
        {
            from.Focus = cause;
            from.Distance = CameraGlance.Distance;
            return from;
        }

        static GlanceView Of(CameraView v) => new GlanceView(v.Focus.x, v.Focus.z, v.Yaw, v.Distance, v.Tilt);
    }
}
