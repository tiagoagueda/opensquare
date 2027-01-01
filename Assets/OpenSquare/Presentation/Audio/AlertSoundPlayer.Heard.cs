namespace OpenSquare.Presentation.Audio
{
    /// <summary>What other players of sound need to know about the sirens (issue #1933).</summary>
    public sealed partial class AlertSoundPlayer
    {
        /// <summary>How loud the loudest warning siren is heard now, 0 to 1, before the volume settings.</summary>
        public float WarningSirenLevel
        {
            get
            {
                float loudest = 0f;
                foreach (Voice v in m_WarningSirens.Voices)
                {
                    if (v != null && v.Source != null && v.Source.isPlaying && v.Volume * v.Gain > loudest) loudest = v.Volume * v.Gain;
                }

                return loudest;
            }
        }
    }
}
