using UnityEngine;

namespace OpenSquare.UI
{
    /// <summary>
    /// While the game is not the window in front, it draws at most
    /// <see cref="FramesPerSecond"/> frames a second (issue #1013): it keeps
    /// running (<c>runInBackground</c>) but stops heating a laptop the
    /// player has switched away from. Back in front, the frame cap and
    /// vertical sync are as they were. Not in the editor, a batch run, a
    /// multiplayer session, where every machine must keep up with the ticks,
    /// or while the scenario town builder runs (#652), left in the background.
    /// </summary>
    public sealed class BackgroundFrameCap : MonoBehaviour
    {
        public const int FramesPerSecond = 15;

        bool m_Capped;
        int m_FrameRate;
        int m_VSync;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Install()
        {
            if (Application.isEditor || Application.isBatchMode) return;
            var go = new GameObject("Background frame cap") { hideFlags = HideFlags.HideAndDontSave };
            DontDestroyOnLoad(go);
            go.AddComponent<BackgroundFrameCap>();
        }

        void OnApplicationFocus(bool focused)
        {
            if (!focused && !m_Capped && !OpenSquare.Commands.Multiplayer.MultiplayerRuntime.InSession && !ScenarioTownBuilder.Busy)
            {
                m_FrameRate = Application.targetFrameRate;
                m_VSync = QualitySettings.vSyncCount;
                QualitySettings.vSyncCount = 0;
                Application.targetFrameRate = FramesPerSecond;
                m_Capped = true;
            }
            else if (focused && m_Capped)
            {
                QualitySettings.vSyncCount = m_VSync;
                Application.targetFrameRate = m_FrameRate;
                m_Capped = false;
            }
        }
    }
}
