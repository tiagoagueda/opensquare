using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Keys;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Notifications;
using OpenSquare.Core.Saving;
using OpenSquare.Presentation.Tools;
using OpenSquare.Simulation;
using Unity.Entities;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace OpenSquare.UI
{
    /// <summary>
    /// Lives in the city: autosaves every few minutes of play (time while the
    /// game is not paused, <see cref="UserSettings.AutosaveMinutes"/>) into the
    /// city's rotating slots, and handles quicksave (F5) and quickload (F8, which asks
    /// to save the running city first when it has changed).
    /// </summary>
    public sealed class SaveGameController : MonoBehaviour
    {
        float m_PlaySeconds;

        // An autosave came due while the city import ran: taken when it ends (#1023).
        bool m_Held;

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
            if (SceneManager.GetActiveScene().name != GameFlow.CityScene || FindAnyObjectByType<SaveGameController>() != null)
            {
                return;
            }

            new GameObject("Saves").AddComponent<SaveGameController>();
        }

        // A city that has just opened (new or loaded) has nothing to save yet.
        void Start() => SaveGames.MarkSaved();

        void Update()
        {
            SaveGames.ReportFinished(); // saves written in the background (#798)
            Keyboard keyboard = GameConsole.OwnsKeyboard || ToolCoordinator.TextInputActive ? null : Keyboard.current;
            if (keyboard != null)
            {
                if (KeyInput.Pressed(KeyIds.QuickSave, keyboard))
                {
                    Quicksave();
                }
                else if (KeyInput.Pressed(KeyIds.QuickLoad, keyboard))
                {
                    Quickload();
                }
            }

            int minutes = NoSaves.Active ? 0 : UserSettings.Current.AutosaveMinutes; // -osnoautosave (#975): no autosave at all
            if (minutes <= 0 || GameSpeed.Paused)
            {
                return;
            }

            m_PlaySeconds += Time.unscaledDeltaTime;
            if (CityImport.Active)
            {
                // A save now would keep a half-imported city that is not resumed on load (#1023); one is taken when it ends.
                if (m_PlaySeconds >= minutes * 60f) m_Held = true;
                return;
            }

            if (m_Held || m_PlaySeconds >= minutes * 60f)
            {
                m_Held = false;
                m_PlaySeconds = 0f;
                var errors = new List<string>();
                // Captured now, written in the background (#798): a failure is told when the writing ends.
                string path = SaveGames.Autosave(errors, UserSettings.Current.AutosaveSlots, (_, failed) =>
                {
                    // TRANSLATORS: "Autosave failed": A message to the player in the save game controller. Short text: keep the translation short too | "Could not save: {0}": A message to the player in the save game controller. {0} is the message
                    if (failed != null) Notify(Importance.Warning, Translations.T("Autosave failed"), Translations.T("Could not save: {0}", failed.Message));
                });
                if (path == null)
                {
                    // TRANSLATORS: A message to the player in the save game controller. Short text: keep the translation short too
                    Notify(Importance.Warning, Translations.T("Autosave failed"), string.Join(" ", errors));
                }
            }
        }

        public static void Quicksave()
        {
            var errors = new List<string>();
            // Captured now, written in the background (#798): told when the file is written.
            if (SaveGames.Save(SaveGames.QuicksaveTitle, errors, done: (_, failed) =>
                {
                    // TRANSLATORS: A message to the player in the save game controller. {0} is the quicksave title
                    if (failed == null) Notify(Importance.Info, Translations.T("Saved {0}", SaveGames.QuicksaveTitle));
                    // TRANSLATORS: A message to the player in the save game controller. {0} is the message
                    else Notify(Importance.Warning, Translations.T("Could not save"), Translations.T("Could not save: {0}", failed.Message));
                }) == null)
            {
                Notify(Importance.Warning, Translations.T("Could not save"), string.Join(" ", errors));
            }
        }

        public static void Quickload()
        {
            string path = SaveGames.QuickloadPath();
            if (path == null)
            {
                Notify(Importance.Info, Translations.T("No quicksave yet. F5 makes one."));
                return;
            }

            var errors = new List<string>();
            if (!GameFlow.AskThenLoadGame(path, SaveGames.QuicksaveTitle, errors))
            {
                // TRANSLATORS: A message to the player in the save game controller. {0} is the quicksave title
                Notify(Importance.Warning, Translations.T("Could not open {0}", SaveGames.QuicksaveTitle), string.Join(" ", errors));
            }
        }

        static void Notify(Importance importance, string title, string body = null)
        {
            long now = 0;
            World world = World.DefaultGameObjectInjectionWorld;
            if (world != null && world.IsCreated)
            {
                using EntityQuery query = world.EntityManager.CreateEntityQuery(typeof(SimClock));
                if (query.TryGetSingleton(out SimClock clock)) now = clock.CalendarMs;
            }

            NotificationFeed.Post(now, NotificationArea.General, importance, title, body);
        }
    }
}
