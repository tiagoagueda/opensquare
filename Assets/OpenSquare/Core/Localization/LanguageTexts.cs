using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Localization
{
    /// <summary>
    /// Texts a screen sets straight from <see cref="Translations"/> (a tooltip
    /// written with <c>Translations.T</c> rather than with the <c>Ui</c>
    /// builders), kept so they can be written again when the language changes,
    /// instead of building the screen again (#817). Each setter runs once when
    /// it is added and again at every <see cref="RedoAll"/>, in the order they
    /// were added. Main thread only, like <see cref="Translations"/>.
    /// </summary>
    public sealed class LanguageTexts
    {
        readonly List<Action> m_Setters = new List<Action>();

        /// <summary>How many texts are kept.</summary>
        public int Count => m_Setters.Count;

        /// <summary>Writes the text now, and again after each language change.</summary>
        public void Keep(Action setter)
        {
            if (setter == null)
            {
                return;
            }

            setter();
            m_Setters.Add(setter);
        }

        /// <summary>Forgets every text (the screen they belong to is built again or gone).</summary>
        public void Clear() => m_Setters.Clear();

        /// <summary>
        /// Writes every kept text again, in the language now in use. One that
        /// throws (its element gone) is dropped, and the rest still run; returns
        /// how many were written.
        /// </summary>
        public int RedoAll()
        {
            int written = 0;
            for (int i = 0; i < m_Setters.Count; i++)
            {
                try
                {
                    m_Setters[i]();
                    written++;
                }
                catch (Exception)
                {
                    m_Setters.RemoveAt(i);
                    i--;
                }
            }

            return written;
        }
    }
}
