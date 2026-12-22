using System;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Presentation.Cameras;
using OpenSquare.Simulation;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace OpenSquare.UI
{
    /// <summary>
    /// Draws fewer frames when nobody is looking (issues #1013, #1268), as the player chose on the settings page
    /// (<see cref="UserSettings.BackgroundFrameRate"/>, <see cref="UserSettings.ReduceIdleFrames"/>):
    /// <list type="bullet">
    /// <item>while another window is in front, at most 5, 15 or 30 frames a second, without vertical sync: the
    /// game keeps running (<c>runInBackground</c>) but stops heating a laptop the player has switched away from;</item>
    /// <item>in a paused city that nobody touches (no key, no mouse, the camera still), one frame in n is drawn
    /// (<see cref="OnDemandRendering.renderFrameInterval"/>), about 20 a second; the game still reads input
    /// every frame, so a key, the mouse or the camera moving draws every frame again at once.</item>
    /// </list>
    /// Back to normal, the frame cap and vertical sync are the player's settings as they are now (changed in the
    /// meantime too). <see cref="FramePacing"/> decides; this gathers what it needs and puts its answer in force.
    /// Not in the editor, a batch run, a multiplayer session, where every machine must keep up with the ticks, a
    /// scripted run, or while the scenario town builder runs (#652) and sets its own pace.
    /// </summary>
    [DefaultExecutionOrder(-10000)] // reads input before the tools do, so the frame a key goes down is not held back
    public sealed class BackgroundFrameCap : MonoBehaviour
    {
        static BackgroundFrameCap s_Instance;
        static bool s_Scripted;

        bool m_Focused = true;
        bool m_InMenu = true;
        float m_LastActivity;
        FramePacing.Mode m_Mode = FramePacing.Mode.Normal;
        FramePacing.Pace m_Put;
        bool m_PutAgain;

        Vector2 m_Mouse;
        Vector3 m_CameraAt;
        Quaternion m_CameraTurn;
        float m_CameraFov;
        int m_ScreenWidth;
        int m_ScreenHeight;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => s_Instance = null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Install()
        {
            if (Application.isEditor || Application.isBatchMode) return;
            s_Scripted = FramePacing.IsScriptedRun(Environment.GetCommandLineArgs());
            var go = new GameObject("Frame pacer") { hideFlags = HideFlags.HideAndDontSave };
            DontDestroyOnLoad(go);
            s_Instance = go.AddComponent<BackgroundFrameCap>();
        }

        /// <summary>
        /// The graphics settings were just put in force (<see cref="GraphicsOptions.Apply"/>): while the game is
        /// in the background or idle, its own pace goes back over them at the next frame; the player's are
        /// restored, as the settings say then, when it ends. (Not at once: this may run while the settings load.)
        /// </summary>
        public static void SettingsApplied()
        {
            if (s_Instance != null) s_Instance.m_PutAgain = true;
        }

        void OnEnable()
        {
            SceneManager.activeSceneChanged += SceneChanged;
            m_InMenu = SceneManager.GetActiveScene().name == GameFlow.MenuScene;
            m_LastActivity = Time.unscaledTime;
        }

        void OnDisable()
        {
            SceneManager.activeSceneChanged -= SceneChanged;
            OnDemandRendering.renderFrameInterval = 1;
        }

        void SceneChanged(Scene from, Scene to)
        {
            m_InMenu = to.name == GameFlow.MenuScene;
            m_LastActivity = Time.unscaledTime;
        }

        void OnApplicationFocus(bool focused)
        {
            m_Focused = focused;
            m_LastActivity = Time.unscaledTime;
            Step();
        }

        void Update()
        {
            if (Touched()) m_LastActivity = Time.unscaledTime;
            Step();
        }

        void Step()
        {
            UserSettings s = UserSettings.Current;
            var inputs = new FramePacing.Inputs
            {
                Focused = m_Focused,
                Paused = GameSpeed.Paused,
                InCity = !m_InMenu && MapSession.HasMap,
                IdleSeconds = Time.unscaledTime - m_LastActivity,
                Multiplayer = OpenSquare.Commands.Multiplayer.MultiplayerRuntime.InSession,
                Scripted = s_Scripted,
                BuilderBusy = ScenarioTownBuilder.Busy,
                Animating = Screenshots.Busy || CityImport.Active || Presentation.Sky.FireworksPresenter.Showing || TutorialPlaying(),
                BackgroundRate = s.BackgroundFrameRate,
                ReduceIdle = s.ReduceIdleFrames,
                FrameRateCap = s.FrameRateCap,
                VSync = s.VSync,
                RefreshRate = Screen.currentResolution.refreshRateRatio.value,
            };
            Put(FramePacing.Decide(inputs));
        }

        void Put(FramePacing.Pace pace)
        {
            if (pace.Mode == FramePacing.Mode.Normal)
            {
                if (m_Mode != FramePacing.Mode.Normal)
                {
                    // The player's pace as the settings say now, unless something else (the town builder) has
                    // set its own meanwhile: that one stays.
                    if (Application.targetFrameRate == m_Put.TargetFrameRate && QualitySettings.vSyncCount == m_Put.VSyncCount)
                    {
                        QualitySettings.vSyncCount = pace.VSyncCount;
                        Application.targetFrameRate = pace.TargetFrameRate;
                    }

                    OnDemandRendering.renderFrameInterval = 1;
                    m_Mode = FramePacing.Mode.Normal;
                }

                m_PutAgain = false;
                return;
            }

            if (m_PutAgain || m_Mode != pace.Mode || !pace.Equals(m_Put))
            {
                QualitySettings.vSyncCount = pace.VSyncCount;
                Application.targetFrameRate = pace.TargetFrameRate;
                OnDemandRendering.renderFrameInterval = pace.RenderInterval;
                m_Put = pace;
                m_Mode = pace.Mode;
                m_PutAgain = false;
            }
        }

        static bool TutorialPlaying() => TutorialSession.Active is { } run && !run.Finished && !run.Abandoned;

        /// <summary>
        /// Whether the player or the camera did anything since the last frame: a key or mouse button held, the
        /// mouse moved or scrolled, the camera moved or zoomed, the window resized.
        /// </summary>
        bool Touched()
        {
            bool touched = false;
            Keyboard keyboard = Keyboard.current;
            if (keyboard != null && keyboard.anyKey.isPressed) touched = true;

            Mouse mouse = Mouse.current;
            if (mouse != null)
            {
                Vector2 at = mouse.position.ReadValue();
                if (at != m_Mouse)
                {
                    m_Mouse = at;
                    touched = true;
                }

                if (mouse.scroll.ReadValue() != Vector2.zero || mouse.leftButton.isPressed || mouse.rightButton.isPressed || mouse.middleButton.isPressed)
                {
                    touched = true;
                }
            }

            Camera camera = Camera.main;
            if (camera != null)
            {
                Transform t = camera.transform;
                Vector3 position = t.position;
                Quaternion rotation = t.rotation;
                float fov = camera.fieldOfView;
                if (position != m_CameraAt || rotation != m_CameraTurn || fov != m_CameraFov)
                {
                    m_CameraAt = position;
                    m_CameraTurn = rotation;
                    m_CameraFov = fov;
                    touched = true;
                }
            }

            if (Screen.width != m_ScreenWidth || Screen.height != m_ScreenHeight)
            {
                m_ScreenWidth = Screen.width;
                m_ScreenHeight = Screen.height;
                touched = true;
            }

            return touched;
        }
    }
}
