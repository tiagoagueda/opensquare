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
        int m_LastPress;

        /// <summary>Whether an applied command plays its own sound: when it did something, if only in part.</summary>
        public static bool CommandSounds(object command) => CommandRefusalText.DidSomething(command);

        /// <summary>
        /// Whether what the player just pressed is a new press. A key counts only while the mouse button is up:
        /// moving the camera with the keys does not make a held brush a new click.
        /// </summary>
        public static bool NewPress(bool clicked, bool held, bool key) => clicked || (key && !held);

        /// <summary>
        /// Whether a refusal shown now plays the error sound. <paramref name="press"/>
        /// names the last press of the mouse button or a key: the same one as at the last
        /// sound is a held tool, another one is a new click, which is answered
        /// even when the text is the same.
        /// </summary>
        public bool Sounds(string text, double now, int press = 0)
        {
            if (string.IsNullOrEmpty(text) || now - m_Last < Gap
                || (press == m_LastPress && m_Texts.TryGetValue(text, out double said) && now - said < SameTextGap))
            {
                return false;
            }

            if (m_Texts.Count >= 32) m_Texts.Clear(); // texts with sums in them would pile up
            m_Texts[text] = now;
            m_Last = now;
            m_LastPress = press;
            return true;
        }
    }
}
