using System.Collections.Generic;
using OpenSquare.Core.Notifications;

namespace OpenSquare.Presentation.Audio
{
    /// <summary>
    /// When a refusal makes a sound (#1931): a refused command never sounds like
    /// a finished one, and the error sound is not repeated while a held tool
    /// keeps being refused. The caller gives the clock, in real seconds.
    /// </summary>
    public sealed class RefusalSoundRules
    {
        /// <summary>The shortest time between two error sounds.</summary>
        public const double Gap = 0.6;

        /// <summary>The shortest time between two error sounds for the same text.</summary>
        public const double SameTextGap = 3.0;

        readonly Dictionary<string, double> m_Texts = new Dictionary<string, double>();
        double m_Last = double.NegativeInfinity;

        /// <summary>Whether an applied command plays its own sound: not when it says why it was refused.</summary>
        public static bool CommandSounds(object command) => CommandRefusalText.Of(command) == null;

        /// <summary>Whether a refusal shown now plays the error sound.</summary>
        public bool Sounds(string text, double now)
        {
            if (string.IsNullOrEmpty(text) || now - m_Last < Gap
                || (m_Texts.TryGetValue(text, out double said) && now - said < SameTextGap))
            {
                return false;
            }

            if (m_Texts.Count >= 32) m_Texts.Clear(); // texts with sums in them would pile up
            m_Texts[text] = now;
            m_Last = now;
            return true;
        }
    }
}
