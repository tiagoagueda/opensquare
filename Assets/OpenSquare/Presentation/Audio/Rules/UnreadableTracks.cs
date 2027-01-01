using System;
using System.Collections.Generic;

namespace OpenSquare.Presentation.Audio
{
    /// <summary>
    /// Music tracks whose file could not be read (#1935): they stay out of the
    /// playlist when it is read again, until their package or file changes or
    /// the player asks for a new look, so a damaged one is not tried over and over.
    /// </summary>
    public sealed class UnreadableTracks
    {
        readonly Dictionary<string, string> m_Stamps = new Dictionary<string, string>(StringComparer.Ordinal);

        /// <summary>Remembers that the track failed; <paramref name="stamp"/> says which version of it did.</summary>
        public void Add(string key, string stamp) => m_Stamps[key] = stamp;

        /// <summary>The player asks for a new look: one that was only locked may be read now.</summary>
        public void Clear() => m_Stamps.Clear();

        /// <summary>Whether a clip that arrived cannot be played: it failed to load, or it loaded with no length.</summary>
        /// <param name="loaded">Still false while a streamed clip loads, which may not know its length yet.</param>
        public static bool Broken(bool failed, bool loaded, float length) => failed || (loaded && !(length > 0f));

        /// <summary>Whether this version of the track already failed.</summary>
        public bool Skips(string key, string stamp) => m_Stamps.TryGetValue(key, out string failed) && failed == stamp;
    }
}
