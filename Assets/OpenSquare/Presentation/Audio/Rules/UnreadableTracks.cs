using System;
using System.Collections.Generic;

namespace OpenSquare.Presentation.Audio
{
    /// <summary>
    /// Music tracks whose file could not be read (#1935): they stay out of the
    /// playlist when it is read again, until their package or file changes, so
    /// a damaged one is not tried over and over.
    /// </summary>
    public sealed class UnreadableTracks
    {
        readonly Dictionary<string, string> m_Stamps = new Dictionary<string, string>(StringComparer.Ordinal);

        /// <summary>Remembers that the track failed; <paramref name="stamp"/> says which version of it did.</summary>
        public void Add(string key, string stamp) => m_Stamps[key] = stamp;

        /// <summary>Whether this version of the track already failed.</summary>
        public bool Skips(string key, string stamp) => m_Stamps.TryGetValue(key, out string failed) && failed == stamp;
    }
}
