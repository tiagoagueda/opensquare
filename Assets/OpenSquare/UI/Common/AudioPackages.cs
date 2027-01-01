using System;
using System.Collections.Generic;
using System.Linq;
using OpenSquare.Core.Modding;
using OpenSquare.Core.Setup;
using OpenSquare.Presentation.Audio;
using OpenSquare.Scripting;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace OpenSquare.UI
{
    /// <summary>
    /// Keeps the sounds and music those of the packages in use (#1935): in a
    /// city the packages it was loaded with (<see cref="GameContent.Loaded"/>),
    /// in the main menu the game's own and those switched on, also when that
    /// choice changes. It looks after each scene load, which every way into or
    /// out of a city ends with; <see cref="AudioSystem.Use"/> does nothing when
    /// the set is the same.
    /// </summary>
    [DefaultExecutionOrder(-60)] // before the music player picks its first track
    public sealed class AudioPackages : MonoBehaviour
    {
        /// <summary>
        /// The menu waits this long (seconds, and frames): it also opens for a
        /// moment between two cities, and several packages may be switched at once.
        /// </summary>
        const float MenuDelay = 0.5f;
        const int MenuFrames = 2;

        static AudioPackages s_Instance;

        bool m_InMenu, m_Asked;
        float m_NotBefore;
        int m_NotBeforeFrame;
        string[] m_Enabled, m_LoadLast;
        int m_Opened;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            if (s_Instance != null || !Application.isPlaying) return;
            var go = new GameObject("Audio packages");
            DontDestroyOnLoad(go);
            s_Instance = go.AddComponent<AudioPackages>();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => s_Instance = null;

        void OnEnable()
        {
            SceneManager.sceneLoaded += OnSceneLoaded;
            m_InMenu = GameFlow.InMenu;
            ChoiceChanged(); // from here on
            Ask(0f, 0); // the first scene: before anything is heard
        }

        void OnDisable() => SceneManager.sceneLoaded -= OnSceneLoaded;

        void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (mode != LoadSceneMode.Single) return;
            m_InMenu = scene.name == GameFlow.MenuScene;
            if (m_InMenu) Ask(MenuDelay, MenuFrames);
            else Ask(0f, 0);
        }

        void Ask(float delay, int frames)
        {
            m_Asked = true;
            m_NotBefore = Time.unscaledTime + delay;
            m_NotBeforeFrame = Time.frameCount + frames;
        }

        void Update()
        {
            if (m_InMenu && ChoiceChanged()) Ask(MenuDelay, MenuFrames);
            if (!m_Asked || Time.unscaledTime < m_NotBefore || Time.frameCount < m_NotBeforeFrame) return;
            m_Asked = false;
            Follow(false);
            ChoiceChanged(); // what this look opened itself is no change
        }

        /// <summary>Whether other packages are switched on than at the last look, or the installed ones were opened anew because their folders changed.</summary>
        bool ChoiceChanged()
        {
            GameSetup setup = UserSettings.Current.LastSetup;
            if (m_Enabled == setup.EnabledMods && m_LoadLast == setup.LoadLast && m_Opened == InstalledPackages.Opened) return false;
            bool changed = m_Opened != InstalledPackages.Opened || !Same(m_Enabled, setup.EnabledMods) || !Same(m_LoadLast, setup.LoadLast);
            m_Enabled = setup.EnabledMods;
            m_LoadLast = setup.LoadLast;
            m_Opened = InstalledPackages.Opened;
            return changed;
        }

        static bool Same(string[] a, string[] b) => (a ?? Array.Empty<string>()).SequenceEqual(b ?? Array.Empty<string>());

        /// <summary>
        /// Looks again for changed packages, and for tracks in the player's own
        /// music folders. What is playing goes on if it is still there.
        /// </summary>
        public static void LookAgain()
        {
            // Asked by hand: tracks that could not be read are tried again (#1935). Before the playlist is read.
            if (MusicPlayer.HasInstance) MusicPlayer.Instance.ForgetUnreadable();
            if (!Follow(true) && MusicPlayer.HasInstance) MusicPlayer.Instance.Rescan(); // a change has read the playlist already
        }

        /// <summary>Uses the packages of the city, or those of the menu. With <paramref name="fromDisk"/>, a city's packages as they are on disk now.</summary>
        static bool Follow(bool fromDisk)
        {
            ModResolution city = GameContent.Loaded;
            SoundSet set = SoundPackages.SetFor(GameFlow.InMenu, city != null, fromDisk);
            if (set == SoundSet.Menu)
            {
                GameSetup setup = UserSettings.Current.LastSetup;
                return AudioSystem.UseInstalled(setup.EnabledMods, setup.LoadLast);
            }

            if (set == SoundSet.City) return AudioSystem.Use(city.LoadOrder);
            var errors = new List<string>();
            return AudioSystem.Use(SoundPackages.Renewed(city.LoadOrder, InstalledPackages.Open(errors)), errors);
        }
    }
}
