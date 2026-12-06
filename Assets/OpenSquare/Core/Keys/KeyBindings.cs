using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Keys
{
    /// <summary>
    /// The keys one player has chosen on top of <see cref="KeyMap"/>'s defaults (issue #486). Only the keys that
    /// differ are kept, so a new default reaches a player who never changed it. Saved as "id=Chord" lines in the
    /// user settings. Unity-free; the Keys tab of the settings edits <see cref="Current"/>.
    /// </summary>
    public sealed class KeyBindings
    {
        /// <summary>The bindings in force. The settings put the saved ones here when they are applied.</summary>
        public static KeyBindings Current { get; set; } = new KeyBindings();

        readonly Dictionary<string, KeyChord> m_Changed = new Dictionary<string, KeyChord>(StringComparer.Ordinal);

        /// <summary>Bumped on every change, so a reader that caches a key can tell.</summary>
        public int Version { get; private set; }

        /// <summary>The key an action has: the player's, else the default. An id the map does not know has none.</summary>
        public KeyChord ChordOf(string id)
        {
            if (id != null && m_Changed.TryGetValue(id, out KeyChord chord)) return chord;
            return KeyMap.Find(id)?.Default ?? default;
        }

        public KeyChord ChordOf(KeyAction action) => action == null ? default : ChordOf(action.Id);

        public bool IsChanged(string id) => id != null && m_Changed.ContainsKey(id);

        public bool AnyChanged => m_Changed.Count > 0;

        /// <summary>Gives an action a key. A key that is its default is forgotten. False for an action or key the map does not know.</summary>
        public bool Rebind(string id, KeyChord chord)
        {
            KeyAction action = KeyMap.Find(id);
            if (action == null || !action.Wired || !KeyChord.IsKnownKey(chord.Key)) return false;
            if (chord == action.Default) m_Changed.Remove(id);
            else m_Changed[id] = chord;
            Version++;
            return true;
        }

        /// <summary>Gives an action its default key back.</summary>
        public void Reset(string id)
        {
            if (id != null && m_Changed.Remove(id)) Version++;
        }

        public void ResetAll()
        {
            if (m_Changed.Count == 0) return;
            m_Changed.Clear();
            Version++;
        }

        /// <summary>The other actions that would answer the same key press as this one, on the keys in force.</summary>
        public List<KeyAction> ClashesOf(string id)
        {
            var found = new List<KeyAction>();
            KeyAction action = KeyMap.Find(id);
            if (action == null) return found;
            KeyChord chord = ChordOf(action);
            foreach (KeyAction other in KeyMap.All)
            {
                if (KeyMap.Clash(action, chord, other, ChordOf(other))) found.Add(other);
            }

            return found;
        }

        /// <summary>The same, if this action had <paramref name="chord"/>: what it would clash with.</summary>
        public List<KeyAction> ClashesWith(string id, KeyChord chord)
        {
            var found = new List<KeyAction>();
            KeyAction action = KeyMap.Find(id);
            if (action == null) return found;
            foreach (KeyAction other in KeyMap.All)
            {
                if (KeyMap.Clash(action, chord, other, ChordOf(other))) found.Add(other);
            }

            return found;
        }

        /// <summary>Every action that shares its key with another, now.</summary>
        public int ClashCount() => KeyMap.Clashes(ChordOf).Count;

        /// <summary>The "id=Chord" lines to save: only what differs from the defaults, in the map's order.</summary>
        public string[] ToSettings()
        {
            var lines = new List<string>();
            foreach (KeyAction action in KeyMap.All)
            {
                if (m_Changed.TryGetValue(action.Id, out KeyChord chord)) lines.Add(action.Id + "=" + chord);
            }

            return lines.ToArray();
        }

        /// <summary>The bindings a settings file holds. A line for an action that is gone, a key that is not known or a key that is the default is dropped.</summary>
        public static KeyBindings FromSettings(string[] lines)
        {
            var bindings = new KeyBindings();
            if (lines == null) return bindings;
            foreach (string line in lines)
            {
                int at = line?.IndexOf('=') ?? -1;
                if (at <= 0) continue;
                if (!KeyChord.TryParse(line.Substring(at + 1), out KeyChord chord)) continue;
                bindings.Rebind(line.Substring(0, at), chord);
            }

            bindings.Version = 0;
            return bindings;
        }

        /// <summary>A settings list as it should be kept: what <see cref="FromSettings"/> and <see cref="ToSettings"/> make of it.</summary>
        public static string[] Clean(string[] lines) => FromSettings(lines).ToSettings();
    }
}
