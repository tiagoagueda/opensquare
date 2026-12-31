using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace OpenSquare.Core.Terrain.Import
{
    /// <summary>
    /// The hash of what a real map was built from beside its ground: its
    /// climate and its inland water (issue #1819). <c>map.json</c> keeps it as
    /// "Data", so that players who built the same place on different days, or
    /// with different versions of the game, are not taken to have the same map.
    /// Plan positions count to a decimetre and water levels not at all: those
    /// come from sums whose last digit may differ between machines.
    /// Unity-free, tested in .NET.
    /// </summary>
    public sealed class BuiltData
    {
        const string Version = "1";

        ulong m_Hash = 14695981039346656037UL;

        void Byte(byte b) => m_Hash = unchecked((m_Hash ^ b) * 1099511628211UL);

        public void Add(int value)
        {
            for (int i = 0; i < 4; i++) Byte((byte)(value >> (8 * i)));
        }

        /// <summary>A length or position, metres.</summary>
        public void Add(float metres) => Add((int)Math.Round((double)metres * 10));

        /// <summary>A text; its line endings do not count, and none is not the same as an empty one.</summary>
        public void Add(string text)
        {
            if (text == null)
            {
                Add(-1);
                return;
            }

            text = text.Replace("\r", string.Empty);
            Add(text.Length);
            foreach (char c in text)
            {
                Byte((byte)c);
                Byte((byte)(c >> 8));
            }
        }

        /// <summary>The outlines of lakes or ponds.</summary>
        public void Add(IReadOnlyList<WaterPond> ponds)
        {
            Add(ponds.Count);
            foreach (WaterPond pond in ponds)
            {
                Add(pond.Rings.Count);
                foreach (float[] ring in pond.Rings)
                {
                    Add(ring.Length);
                    foreach (float v in ring) Add(v);
                }
            }
        }

        public override string ToString() => Version + "-" + m_Hash.ToString("x16", CultureInfo.InvariantCulture);

        // "Data" is the last of map.json's values, or in a map built before not there at all.
        static readonly Regex s_Field = new Regex(",\\s*\"Data\"\\s*:\\s*\"[^\"]*\"", RegexOptions.CultureInvariant);

        /// <summary>Whether two <c>map.json</c> texts are the same map but for what it was built from: another climate or other rivers.</summary>
        public static bool DiffersInDataOnly(string one, string other) =>
            one != null && other != null && Plain(one) != Plain(other) && Without(one) == Without(other);

        static string Plain(string text) => text.Replace("\r", string.Empty);

        static string Without(string text) => s_Field.Replace(Plain(text), string.Empty);
    }
}
