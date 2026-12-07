using System;

namespace OpenSquare.Presentation.Audio
{
    /// <summary>
    /// How the warning sirens of disasters and dams are heard (issue #793,
    /// docs/AUDIO.md "Warning sirens"): each siren that sounded for a warning
    /// (<c>DisasterWarning.Sirens</c>) is a rising and falling wail, loud near
    /// it and fading out to the distance it is heard over, in bursts with rests
    /// between. Unity-free so it can be tested. Presentation only: it reads the
    /// warnings and never touches the simulation.
    /// </summary>
    public static class WarningSirenRules
    {
        /// <summary>The sound's id; a package replaces it by a file, or silences it with an empty list.</summary>
        public const string Sound = "alert.warning-siren";

        /// <summary>Sirens heard at once, at most.</summary>
        public const int Voices = 3;

        /// <summary>Full level within this many metres of a siren.</summary>
        public const float Near = 60f;

        public const float Loudness = 0.9f;

        /// <summary>The farthest a siren is heard whatever its reach, metres (a siren's own reach is used when shorter).</summary>
        public const float MaxRange = 3000f;

        /// <summary>The wail sounds this long, then rests, in real seconds.</summary>
        public const double OnSeconds = 40.0, OffSeconds = 20.0;

        /// <summary>The warning stages (<c>WarningStage</c>) in which sirens sound: out (1) and struck (2).</summary>
        public static bool Sounding(int stage, bool wasIssued) => wasIssued && (stage == 1 || stage == 2);

        /// <summary>Whether the sirens are in a burst at <paramref name="seconds"/> of real time.</summary>
        public static bool InBurst(double seconds)
        {
            double cycle = OnSeconds + OffSeconds;
            double t = seconds - Math.Floor(seconds / cycle) * cycle;
            return t < OnSeconds;
        }

        /// <summary>How far a siren of this reach is heard, metres.</summary>
        public static float Range(float reachMetres) => Math.Min(MaxRange, Math.Max(Near * 2f, reachMetres));

        /// <summary>The loudness at a distance from a siren of this reach, 0 to <see cref="Loudness"/>.</summary>
        public static float Volume(float distance, float reachMetres) =>
            Loudness * AlertSoundRules.Attenuation(distance, Near, Range(reachMetres));

        /// <summary>An id for the mixer that is the same for a siren whichever warning it sounds for.</summary>
        public static int VoiceId(int sirenBuildingId) => sirenBuildingId;
    }

    /// <summary>
    /// Synthesises the warning siren's loop: a wail rising and falling between
    /// 400 and 800 Hz over eight seconds, with two harmonics, as
    /// <see cref="SiteSynth"/> makes the cranes' (deterministic, seamless, CC0:
    /// no recording is used).
    /// </summary>
    public static class WarningSirenSynth
    {
        public const int SampleRate = VehicleSynth.SampleRate;

        /// <summary>Length of the loop, seconds.</summary>
        public const float Seconds = 8f;

        /// <summary>The wail's middle pitch and how far it swings, hertz. The middle times the loop is a whole number, so the loop joins without a click.</summary>
        public const float CentreHz = 600f, SwingHz = 200f;

        /// <summary>A mono loop, samples from -1 to 1.</summary>
        public static float[] Render(int sampleRate = SampleRate)
        {
            int n = (int)(sampleRate * Seconds);
            var samples = new float[n];
            double phase = 0;
            for (int i = 0; i < n; i++)
            {
                double t = i / (double)sampleRate;
                double hz = CentreHz - SwingHz * Math.Cos(2 * Math.PI * t / Seconds);
                phase += 2 * Math.PI * hz / sampleRate;
                samples[i] = (float)(Math.Sin(phase) + 0.35 * Math.Sin(2 * phase) + 0.2 * Math.Sin(3 * phase));
            }

            VehicleSynth.Normalise(samples, 0.8f);
            return samples;
        }
    }
}
