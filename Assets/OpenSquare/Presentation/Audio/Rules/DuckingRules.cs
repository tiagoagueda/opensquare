using System;

namespace OpenSquare.Presentation.Audio
{
    /// <summary>
    /// How far music and city sounds are lowered to leave room for a warning
    /// (issue #1933). A critical alert lowers the music and the whole city for
    /// about two seconds. A warning siren lowers the music and the background
    /// only, for as long as it is heard, because the siren is a city sound
    /// itself. Everything comes back smoothly.
    ///
    /// It counts down the time it is given and keeps no clock time, so a new
    /// game, a pause or a long loading pause cannot leave the sound lowered.
    /// Unity-free so it can be tested. Presentation only.
    /// </summary>
    public sealed class DuckingRules
    {
        /// <summary>How much quieter music and city become, decibels: a little less than half as loud to the ear.</summary>
        public const float Depth = 8f;

        /// <summary>How long a critical alert keeps the rest lowered before it comes back, seconds.</summary>
        public const float AlertSeconds = 2f;

        /// <summary>Time to go all the way down, and all the way back up, seconds.</summary>
        public const float DownSeconds = 0.15f, UpSeconds = 1f;

        /// <summary>A siren fainter than the first lowers nothing; one as loud as the second lowers fully.</summary>
        public const float SirenFaint = 0.02f, SirenClear = 0.1f;

        float m_AlertLeft;
        float m_Alert, m_Siren;

        /// <summary>A critical alert sounds now.</summary>
        public void CriticalAlert() => m_AlertLeft = AlertSeconds;

        /// <summary>Forgets everything at once: nothing is lowered.</summary>
        public void Reset() => m_AlertLeft = m_Alert = m_Siren = 0f;

        /// <summary>
        /// Moves on by <paramref name="seconds"/> of real time.
        /// <paramref name="siren"/> is how loud the loudest warning siren is
        /// heard, 0 to 1. With <paramref name="enabled"/> false everything
        /// returns to its full level.
        /// </summary>
        public void Step(float seconds, float siren, bool enabled)
        {
            if (!(seconds > 0f)) return;
            if (!enabled) m_AlertLeft = 0f;
            m_Alert = Move(m_Alert, m_AlertLeft > 0f ? 1f : 0f, seconds);
            m_AlertLeft = Math.Max(0f, m_AlertLeft - seconds);
            m_Siren = Move(m_Siren, enabled ? SirenShare(siren) : 0f, seconds);
        }

        /// <summary>Change of the music's level, decibels (0 or less).</summary>
        public float Music => -Depth * Math.Max(Smooth(m_Alert), Smooth(m_Siren));

        /// <summary>Change of all city sounds, the background included, decibels (0 or less).</summary>
        public float World => -Depth * Smooth(m_Alert);

        /// <summary>Further change of the background, on top of <see cref="World"/>, decibels: never lowered twice.</summary>
        public float Ambience => Music - World;

        /// <summary>How much of the lowering a siren of this loudness asks for, 0 to 1.</summary>
        public static float SirenShare(float siren) =>
            siren > SirenFaint ? Math.Min(1f, (siren - SirenFaint) / (SirenClear - SirenFaint)) : 0f;

        static float Move(float from, float to, float seconds) =>
            to > from ? Math.Min(to, from + seconds / DownSeconds) : Math.Max(to, from - seconds / UpSeconds);

        static float Smooth(float t) => t * t * (3f - 2f * t);
    }
}
