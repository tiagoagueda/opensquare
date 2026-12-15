using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using OpenSquare.Core.Localization;

namespace OpenSquare.Core.Pins
{
    /// <summary>One note on the map (#806).</summary>
    public sealed class MapPin
    {
        public int Id;

        /// <summary>Map position in metres (the map is centred on 0, 0).</summary>
        public float X;

        public float Z;

        /// <summary>What it says; cleaned by <see cref="MapPinBook.CleanText"/>. Written by a player, so shown only as plain text.</summary>
        public string Text = "";

        /// <summary>The player who put it up (the issuer of the command).</summary>
        public int Owner;

        /// <summary>For every player to see; otherwise only its owner sees it.</summary>
        public bool Shared;

        /// <summary>Colour choice, 0 to <see cref="MapPinBook.Colours"/> minus 1.</summary>
        public byte Colour;
    }

    /// <summary>
    /// The notes on the map, kept by every machine of a game alike: each is put up
    /// or taken down by a command, so the book is the same on all of them (and is
    /// saved, hashed and sent to a joiner with the city). A note not marked shared
    /// is drawn only for its owner; it is not secret from the other machines, which
    /// hold it too. Unity-free; the order is the order the notes were put up, never
    /// a dictionary's. See docs/UI.md, "Map pins".
    /// </summary>
    public sealed class MapPinBook
    {
        public const int MaxPins = 256;
        public const int MaxPerOwner = 64;
        public const int MaxTextChars = 120;
        public const int Colours = 6;

        /// <summary>Pins are kept within this many metres of the map's centre (the map is 4000 m across).</summary>
        public const float MapHalfSizeMetres = 2000f;

        const int FormatVersion = 1;

        readonly List<MapPin> m_Pins = new List<MapPin>();
        int m_NextId = 1;

        public IReadOnlyList<MapPin> Pins => m_Pins;

        public int NextId => m_NextId;

        public void Clear()
        {
            m_Pins.Clear();
            m_NextId = 1;
        }

        /// <summary>
        /// Text as it is kept: control characters (line breaks, tabs) become spaces, format characters (a right-to-left override) are dropped, runs of
        /// spaces one, the ends trimmed, and at most <see cref="MaxTextChars"/> characters
        /// (never cutting a surrogate pair). Null gives "".
        /// </summary>
        public static string CleanText(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return "";
            }

            var sb = new StringBuilder(Math.Min(text.Length, MaxTextChars));
            bool space = true; // swallows leading spaces
            foreach (char c in text)
            {
                if (char.GetUnicodeCategory(c) == System.Globalization.UnicodeCategory.Format)
                {
                    continue; // direction overrides and zero-width marks: text that reads backwards or hides
                }

                bool blank = char.IsControl(c) || char.IsWhiteSpace(c);
                if (blank)
                {
                    if (!space)
                    {
                        sb.Append(' ');
                        space = true;
                    }

                    continue;
                }

                sb.Append(c);
                space = false;
            }

            if (sb.Length > 0 && sb[sb.Length - 1] == ' ')
            {
                sb.Length--;
            }

            if (sb.Length > MaxTextChars)
            {
                int n = MaxTextChars;
                if (char.IsHighSurrogate(sb[n - 1]))
                {
                    n--;
                }

                sb.Length = n;
                while (sb.Length > 0 && sb[sb.Length - 1] == ' ')
                {
                    sb.Length--;
                }
            }

            return sb.ToString();
        }

        public MapPin Find(int id)
        {
            foreach (MapPin p in m_Pins)
            {
                if (p.Id == id)
                {
                    return p;
                }
            }

            return null;
        }

        public int CountOf(int owner)
        {
            int n = 0;
            foreach (MapPin p in m_Pins)
            {
                if (p.Owner == owner)
                {
                    n++;
                }
            }

            return n;
        }

        /// <summary>Whether <paramref name="viewer"/> sees <paramref name="pin"/>: its owner, or anyone when it is shared.</summary>
        public static bool IsVisibleTo(MapPin pin, int viewer) => pin.Shared || pin.Owner == viewer;

        /// <summary>
        /// Why a note cannot be put up (English, translatable: shown to the player), or null when it can: a position
        /// off the map or not a number, a note with no words, a full book, a full owner.
        /// </summary>
        public string Problem(int owner, float x, float z, string text, byte colour)
        {
            if (float.IsNaN(x) || float.IsNaN(z) || float.IsInfinity(x) || float.IsInfinity(z) ||
                Math.Abs(x) > MapHalfSizeMetres || Math.Abs(z) > MapHalfSizeMetres)
            {
                return Translations.Mark("That place is off the map.");
            }

            if (CleanText(text).Length == 0)
            {
                return Translations.Mark("A pin needs a few words.");
            }

            if (colour >= Colours)
            {
                return Translations.Mark("That colour is not one of the pins'.");
            }

            if (m_Pins.Count >= MaxPins)
            {
                return Translations.Mark("The map has as many pins as it can hold.");
            }

            if (CountOf(owner) >= MaxPerOwner)
            {
                return Translations.Mark("You have as many pins as one player may have.");
            }

            return null;
        }

        /// <summary>Puts a note up; null (and no change) with <paramref name="problem"/> set when <see cref="Problem"/> says no.</summary>
        public MapPin Add(int owner, float x, float z, string text, bool shared, byte colour, out string problem)
        {
            problem = Problem(owner, x, z, text, colour);
            if (problem != null)
            {
                return null;
            }

            var pin = new MapPin { Id = m_NextId++, X = x, Z = z, Text = CleanText(text), Owner = owner, Shared = shared, Colour = colour };
            m_Pins.Add(pin);
            return pin;
        }

        /// <summary>
        /// Takes a note down: its owner may, and so may <paramref name="mayRemoveAny"/> (the head
        /// of a game, for a shared note). Returns null when done, else why not (English, translatable).
        /// </summary>
        public string Remove(int id, int by, bool mayRemoveAny)
        {
            MapPin pin = Find(id);
            if (pin == null)
            {
                return Translations.Mark("That pin is gone.");
            }

            if (pin.Owner != by && !(mayRemoveAny && pin.Shared))
            {
                return Translations.Mark("That pin is not yours.");
            }

            m_Pins.Remove(pin);
            return null;
        }

        /// <summary>The nearest note <paramref name="viewer"/> sees within <paramref name="radius"/> metres of a point, or null.</summary>
        public MapPin Nearest(float x, float z, float radius, int viewer)
        {
            MapPin best = null;
            float bestSq = radius * radius;
            foreach (MapPin p in m_Pins)
            {
                if (!IsVisibleTo(p, viewer))
                {
                    continue;
                }

                float dx = p.X - x, dz = p.Z - z;
                float d = dx * dx + dz * dz;
                if (d <= bestSq)
                {
                    bestSq = d;
                    best = p;
                }
            }

            return best;
        }

        // ---------------------------------------------------------------- saving

        public void Write(BinaryWriter o)
        {
            o.Write(m_NextId);
            o.Write(m_Pins.Count);
            foreach (MapPin p in m_Pins)
            {
                o.Write(p.Id);
                o.Write(p.X);
                o.Write(p.Z);
                o.Write(p.Owner);
                o.Write(p.Shared);
                o.Write(p.Colour);
                o.Write(p.Text);
            }
        }

        /// <summary>Reads what <see cref="Write"/> wrote; throws <see cref="InvalidDataException"/> for a count or a value out of bounds. The book is changed only when the whole read succeeds.</summary>
        public void Read(BinaryReader i, int version)
        {
            if (version < 1 || version > FormatVersion)
            {
                throw new InvalidDataException("The save's map pins are of a version this game does not know (" + version + ").");
            }

            int next = i.ReadInt32();
            int count = i.ReadInt32();
            if (count < 0 || count > MaxPins)
            {
                throw new InvalidDataException("The save's map pins number " + count + " (at most " + MaxPins + ").");
            }

            var pins = new List<MapPin>(count);
            for (int k = 0; k < count; k++)
            {
                var p = new MapPin { Id = i.ReadInt32(), X = i.ReadSingle(), Z = i.ReadSingle(), Owner = i.ReadInt32(), Shared = i.ReadBoolean(), Colour = i.ReadByte() };
                string text = i.ReadString();
                if (float.IsNaN(p.X) || float.IsNaN(p.Z) || Math.Abs(p.X) > MapHalfSizeMetres || Math.Abs(p.Z) > MapHalfSizeMetres)
                {
                    throw new InvalidDataException("A saved map pin is off the map.");
                }

                p.Colour = (byte)Math.Min((int)p.Colour, Colours - 1);
                p.Text = CleanText(text);
                if (p.Id < 1 || p.Id >= next)
                {
                    throw new InvalidDataException("A saved map pin has a number the book has not given out.");
                }

                pins.Add(p);
            }

            m_Pins.Clear();
            m_Pins.AddRange(pins);
            m_NextId = Math.Max(1, next);
        }
    }

    /// <summary>The game's one book of map pins.</summary>
    public static class MapPins
    {
        /// <summary>Raised after a pin is put up or taken down, and after a load.</summary>
        public static event Action Changed;

        public static MapPinBook Current { get; private set; } = new MapPinBook();

        /// <summary>Starts a new, empty book (a new game, a load without pins).</summary>
        public static void Reset()
        {
            Current = new MapPinBook();
            Changed?.Invoke();
        }

        /// <summary>Takes <paramref name="book"/> as the game's (a load).</summary>
        public static void Replace(MapPinBook book)
        {
            Current = book ?? new MapPinBook();
            Changed?.Invoke();
        }

        public static void RaiseChanged() => Changed?.Invoke();
    }
}
