using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Keys
{
    /// <summary>
    /// A key with the modifiers held with it ("F3", "Ctrl+F", "Shift+Tab"). The key is named as the Input
    /// System names a <c>Key</c> ("Digit1", "LeftBracket", "PageUp"), so the game reads it without a table;
    /// the type itself is Unity-free and tested in .NET (M12 H2, #485).
    /// </summary>
    public readonly struct KeyChord : IEquatable<KeyChord>
    {
        public readonly string Key;
        public readonly bool Ctrl, Shift, Alt;

        public KeyChord(string key, bool ctrl = false, bool shift = false, bool alt = false)
        {
            Key = key ?? string.Empty;
            Ctrl = ctrl;
            Shift = shift;
            Alt = alt;
        }

        public bool IsEmpty => string.IsNullOrEmpty(Key);

        /// <summary>The keys that can be bound: letters, digits, F1 to F12, and the usual punctuation and movement keys.</summary>
        public static readonly HashSet<string> KnownKeys = BuildKnownKeys();

        static HashSet<string> BuildKnownKeys()
        {
            var keys = new HashSet<string>(StringComparer.Ordinal)
            {
                "Space", "Tab", "Enter", "Backspace", "Delete", "Insert", "Home", "End", "PageUp", "PageDown",
                "UpArrow", "DownArrow", "LeftArrow", "RightArrow", "Comma", "Period", "Slash", "Backslash", "Semicolon",
                "Quote", "LeftBracket", "RightBracket", "Minus", "Equals", "Backquote",
            };
            for (char c = 'A'; c <= 'Z'; c++) keys.Add(c.ToString());
            for (int i = 0; i <= 9; i++)
            {
                keys.Add("Digit" + i);
                keys.Add("Numpad" + i);
            }

            for (int i = 1; i <= 12; i++) keys.Add("F" + i);
            return keys;
        }

        /// <summary>Whether a key's name is one that can be bound.</summary>
        public static bool IsKnownKey(string key) => key != null && KnownKeys.Contains(key);

        /// <summary>Reads "Ctrl+Shift+F3". False for an empty text, an unknown key or a repeated modifier.</summary>
        public static bool TryParse(string text, out KeyChord chord)
        {
            chord = default;
            if (string.IsNullOrWhiteSpace(text)) return false;
            bool ctrl = false, shift = false, alt = false;
            string[] parts = text.Trim().Split('+');
            for (int i = 0; i < parts.Length - 1; i++)
            {
                switch (parts[i].Trim())
                {
                    case "Ctrl" when !ctrl: ctrl = true; break;
                    case "Shift" when !shift: shift = true; break;
                    case "Alt" when !alt: alt = true; break;
                    default: return false;
                }
            }

            string key = parts[parts.Length - 1].Trim();
            if (!IsKnownKey(key)) return false;
            chord = new KeyChord(key, ctrl, shift, alt);
            return true;
        }

        /// <summary>The text <see cref="TryParse"/> reads back: "Ctrl+Shift+F3".</summary>
        public override string ToString()
        {
            if (IsEmpty) return string.Empty;
            return (Ctrl ? "Ctrl+" : string.Empty) + (Alt ? "Alt+" : string.Empty) + (Shift ? "Shift+" : string.Empty) + Key;
        }

        /// <summary>
        /// The chord as the player reads it on a keyboard ("Ctrl+F", "Shift+1", "["). Modifiers are in the
        /// order Ctrl, Alt, Shift, which <see cref="ToString"/> writes too, so one chord has one text.
        /// </summary>
        public string Display()
        {
            if (IsEmpty) return string.Empty;
            return (Ctrl ? "Ctrl+" : string.Empty) + (Alt ? "Alt+" : string.Empty) + (Shift ? "Shift+" : string.Empty) + KeyLabel(Key);
        }

        /// <summary>The label a key has on a keyboard: "Digit1" is "1", "LeftBracket" is "[".</summary>
        public static string KeyLabel(string key)
        {
            if (key == null) return string.Empty;
            switch (key)
            {
                case "LeftBracket": return "[";
                case "RightBracket": return "]";
                case "Comma": return ",";
                case "Period": return ".";
                case "Slash": return "/";
                case "Backslash": return "\\";
                case "Semicolon": return ";";
                case "Quote": return "'";
                case "Minus": return "-";
                case "Equals": return "=";
                case "Backquote": return "`";
                case "UpArrow": return "Up";
                case "DownArrow": return "Down";
                case "LeftArrow": return "Left";
                case "RightArrow": return "Right";
            }

            if (key.StartsWith("Digit", StringComparison.Ordinal) && key.Length == 6) return key.Substring(5);
            if (key.StartsWith("Numpad", StringComparison.Ordinal) && key.Length == 7) return "Num " + key.Substring(6);
            return key;
        }

        /// <summary>
        /// Whether pressing this chord also presses <paramref name="other"/>: the same key and Ctrl and Alt, and the
        /// same Shift unless one of them lets Shift pass (a key that Shift only changes the direction of).
        /// </summary>
        public bool Collides(KeyChord other, bool thisAnyShift, bool otherAnyShift) =>
            !IsEmpty && Key == other.Key && Ctrl == other.Ctrl && Alt == other.Alt &&
            (Shift == other.Shift || thisAnyShift || otherAnyShift);

        public bool Equals(KeyChord other) => Key == other.Key && Ctrl == other.Ctrl && Shift == other.Shift && Alt == other.Alt;
        public override bool Equals(object obj) => obj is KeyChord other && Equals(other);
        public override int GetHashCode() => (Key ?? string.Empty).GetHashCode() ^ (Ctrl ? 1 : 0) ^ (Shift ? 2 : 0) ^ (Alt ? 4 : 0);
        public static bool operator ==(KeyChord a, KeyChord b) => a.Equals(b);
        public static bool operator !=(KeyChord a, KeyChord b) => !a.Equals(b);
    }
}
