using UnityEngine;

namespace OpenSquare.Presentation.Audio
{
    /// <summary>
    /// Lowers the music and the city while a critical alert or a warning siren
    /// sounds (<see cref="DuckingRules"/>, issue #1933), if the player wants
    /// (<see cref="GameAudio.LowerForWarnings"/>). It lives for the whole
    /// session. In its Start it also sends all volumes to the mixer again:
    /// Unity does not promise to keep what is set before the first scene, when
    /// the saved settings are applied.
    /// </summary>
    public sealed class SoundDucking : MonoBehaviour
    {
        /// <summary>The sound of a critical alert; a package may silence it, then nothing is lowered.</summary>
        public const string CriticalSound = "ui.notify.critical";

        readonly DuckingRules m_Rules = new DuckingRules();
        AlertSoundPlayer m_Alerts;

        public static SoundDucking Instance { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Create()
        {
            if (Application.isPlaying) Install();
        }

        /// <summary>Makes the one object of this kind, if there is none.</summary>
        public static void Install()
        {
            if (Instance != null) return;
            var go = new GameObject("Sound ducking");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<SoundDucking>();
        }

        /// <summary>Call when the sound of a critical alert is played.</summary>
        public static void CriticalAlert()
        {
            if (Instance != null && GameAudio.Volume(AudioChannel.Interface) > 0f && GameSounds.Exists(CriticalSound)) Instance.m_Rules.CriticalAlert();
        }

        void Start() => GameAudio.SendVolumes();

        void Update()
        {
            if (m_Alerts == null && AudioSystem.Instance != null) m_Alerts = AudioSystem.Instance.GetComponent<AlertSoundPlayer>();
            float siren = m_Alerts != null ? m_Alerts.WarningSirenLevel * GameAudio.Volume(AudioChannel.Effects) : 0f;
            m_Rules.Step(Time.unscaledDeltaTime, siren, GameAudio.LowerForWarnings);
            GameAudio.Lower(m_Rules.Music, m_Rules.World, m_Rules.Ambience);
        }

        void OnDestroy()
        {
            if (Instance != this) return;
            Instance = null;
            GameAudio.Lower(0f, 0f, 0f);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Instance = null;
    }
}
