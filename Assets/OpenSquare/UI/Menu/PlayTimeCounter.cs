using OpenSquare.Core.Licences;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace OpenSquare.UI
{
    /// <summary>
    /// Counts the minutes a city is open and the window has focus, for the
    /// menu's support heart (issue #863, <see cref="SupportHint"/>). The total
    /// is written to the settings when a city closes and when the game quits,
    /// never on a timer, and it stays on this machine (docs/PRIVACY.md). A
    /// scripted launch counts nothing.
    /// </summary>
    public sealed class PlayTimeCounter : MonoBehaviour
    {
        double m_Seconds;
        double m_Carry;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Install()
        {
            if (UserSettings.Fresh || Application.isBatchMode || FindAnyObjectByType<PlayTimeCounter>() != null) return;
            var go = new GameObject("Play time");
            go.hideFlags = HideFlags.HideInHierarchy;
            DontDestroyOnLoad(go);
            go.AddComponent<PlayTimeCounter>();
        }

        void OnEnable() => SceneManager.sceneUnloaded += OnSceneUnloaded;

        void OnDisable() => SceneManager.sceneUnloaded -= OnSceneUnloaded;

        void Update()
        {
            if (Application.isFocused && SceneManager.GetActiveScene().name == GameFlow.CityScene)
            {
                m_Seconds += Time.unscaledDeltaTime;
            }
        }

        void OnSceneUnloaded(Scene scene)
        {
            if (scene.name == GameFlow.CityScene) Flush();
        }

        void OnApplicationQuit() => Flush();

        void Flush()
        {
            if (m_Seconds <= 0) return;
            UserSettings settings = UserSettings.Current;
            settings.PlayMinutes = SupportHint.AddPlay(settings.PlayMinutes, m_Seconds, ref m_Carry);
            m_Seconds = 0;
            settings.Save();
        }
    }
}
