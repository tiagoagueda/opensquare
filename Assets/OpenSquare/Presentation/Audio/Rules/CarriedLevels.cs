using System.Collections.Generic;

namespace OpenSquare.Presentation.Audio
{
    /// <summary>
    /// How loud each thing was when it was last read, kept over making a list of
    /// them again (#1932): where only a share is read in a look, the others must
    /// not fall silent until their turn. Unity-free; reused, so it allocates
    /// only as it grows.
    /// </summary>
    public sealed class CarriedLevels<TKey>
    {
        readonly Dictionary<TKey, float> m_Levels = new Dictionary<TKey, float>();

        /// <summary>Forgets the last list's levels.</summary>
        public void Begin() => m_Levels.Clear();

        public void Keep(TKey key, float level)
        {
            if (level > 0f) m_Levels[key] = level;
        }

        /// <summary>The level kept for this one, 0 for a new or silent one.</summary>
        public float Of(TKey key) => m_Levels.TryGetValue(key, out float level) ? level : 0f;
    }
}
