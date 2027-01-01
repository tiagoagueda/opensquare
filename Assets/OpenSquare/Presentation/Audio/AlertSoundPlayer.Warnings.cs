using OpenSquare.Core.Disasters;
using OpenSquare.Core.Terrain;
using OpenSquare.Simulation.Disasters;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.Presentation.Audio
{
    /// <summary>
    /// The sirens of disaster and dam warnings (issue #793; the rules are
    /// <see cref="WarningSirenRules"/>). Each siren that sounded for a warning
    /// in force wails from where it stands, fading with distance from the
    /// camera, in bursts. A package gives <c>alert.warning-siren</c> a file or
    /// silences it with an empty list; without one the loop is synthesised
    /// (<see cref="WarningSirenSynth"/>). Reads the warnings only: dam warnings
    /// and flood warnings go through the same centre.
    /// </summary>
    public sealed partial class AlertSoundPlayer
    {
        readonly LoopVoices m_WarningSirens = new LoopVoices(WarningSirenRules.Voices);
        static AudioClip s_WarningClip;

        static AudioClip WarningClip()
        {
            if (s_WarningClip == null)
            {
                float[] samples = WarningSirenSynth.Render();
                s_WarningClip = AudioClip.Create(WarningSirenRules.Sound + " (synthesised)", samples.Length, 1, WarningSirenSynth.SampleRate, false);
                s_WarningClip.SetData(samples, 0);
                s_WarningClip.hideFlags = HideFlags.DontUnloadUnusedAsset;
            }

            return s_WarningClip;
        }

        void LookAtWarnings(float3 at, float2 right)
        {
            if (WarningSirenRules.InBurst(Time.unscaledTimeAsDouble))
            {
                WarningCentre centre = WarningSession.Centre;
                foreach (DisasterWarning w in centre.Active)
                {
                    if (!WarningSirenRules.Sounding((int)w.Stage, w.WasIssued)) continue;
                    foreach (WarningSiren s in w.Sirens)
                    {
                        float2 offset = new float2(s.X, s.Z) - at.xz;
                        // From its own ground, not from sea level (#1932).
                        float distance = HeardUnderground.SirenDistance(offset.x, offset.y, at.y, MapSession.GroundHeight(s.X, s.Z));
                        float volume = WarningSirenRules.Volume(distance, s.Metres);
                        if (volume < VehicleSoundRules.Inaudible) continue;
                        int id = WarningSirenRules.VoiceId(s.Id);
                        m_WarningSirens.Mixer.Offer(new HeardVehicle
                        {
                            Id = id,
                            Volume = volume,
                            Pitch = 1f,
                            Pan = VehicleSoundRules.Pan(offset.x, offset.y, right.x, right.y, distance),
                        });
                    }
                }
            }

            Hand(m_WarningSirens, _ => WarningSirenRules.Sound);
        }
    }
}
