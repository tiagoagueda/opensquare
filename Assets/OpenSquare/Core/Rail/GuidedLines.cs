using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Rail
{
    /// <summary>
    /// One real guided tram line (#1282): where it is and how OpenStreetMap names its ways, so the city
    /// import lays its track with a central guide rail though nothing in its tags says so
    /// (<see cref="GuidedLines"/>; the ruleset's <c>rail.guided_lines</c>, docs/RULESETS.md).
    /// </summary>
    public sealed class GuidedLine
    {
        /// <summary>Its key in the ruleset, such as "paris_t5".</summary>
        public string Key;

        /// <summary>Off: the line is left as its tags say (a ruleset takes a line the game knows out of the list).</summary>
        public bool Enabled = true;

        /// <summary>The middle of the place it is in, degrees.</summary>
        public double Latitude, Longitude;

        /// <summary>How far from there its track lies, kilometres.</summary>
        public double RadiusKm = 10;

        /// <summary>Its numbers: a way whose <c>ref</c> is one of them (one of several, parted by ;) or whose name has one as a word.</summary>
        public string[] Lines = Array.Empty<string>();

        /// <summary>Words of its ways' names where they carry no number ("Ayacucho").</summary>
        public string[] Names = Array.Empty<string>();

        /// <summary>Operators that run no other tram in the place: every tram way of theirs there is the line's (its depot's and crossovers' ways often have no name).</summary>
        public string[] Operators = Array.Empty<string>();

        public GuidedLine Clone() => new GuidedLine
        {
            Key = Key, Enabled = Enabled, Latitude = Latitude, Longitude = Longitude, RadiusKm = RadiusKm,
            Lines = (string[])Lines.Clone(), Names = (string[])Names.Clone(), Operators = (string[])Operators.Clone(),
        };

        /// <summary>Whether a point is in the line's place.</summary>
        public bool Covers(double latitude, double longitude)
        {
            const double kmPerDegree = 111.32;
            double dLon = longitude - Longitude;
            if (dLon > 180) dLon -= 360;
            else if (dLon < -180) dLon += 360;
            double y = (latitude - Latitude) * kmPerDegree, x = dLon * kmPerDegree * Math.Cos(Latitude * Math.PI / 180.0);
            return x * x + y * y <= RadiusKm * RadiusKm;
        }
    }

    /// <summary>
    /// The guided (Translohr) tram lines the game knows (#1282). Padua and Venice-Mestre are tagged
    /// <c>guide_rail=centre</c> in OpenStreetMap; Paris T5 and T6, Clermont-Ferrand's line A and Medellín's
    /// Ayacucho line are not, and their ways look like any tram's. Places and tags below were read from
    /// OpenStreetMap on 19 Dec 2026. No network access: the list is the ruleset's.
    /// </summary>
    public static class GuidedLines
    {
        /// <summary>The lines known without a ruleset, as core.rules lists them.</summary>
        public static GuidedLine[] Default() => new[]
        {
            new GuidedLine { Key = "paris_t5", Latitude = 48.960, Longitude = 2.374, RadiusKm = 4, Lines = new[] { "T5" } },
            new GuidedLine { Key = "paris_t6", Latitude = 48.793, Longitude = 2.231, RadiusKm = 8, Lines = new[] { "T6" } },
            new GuidedLine { Key = "clermont_ferrand_a", Latitude = 45.788, Longitude = 3.108, RadiusKm = 8, Lines = new[] { "A" }, Operators = new[] { "T2C" } },
            new GuidedLine { Key = "medellin_ayacucho", Latitude = 6.243, Longitude = -75.556, RadiusKm = 4, Lines = new[] { "T-A" }, Names = new[] { "Ayacucho" } },
        };

        /// <summary>
        /// The listed line a tram way belongs to, by its place and its tags, or null. A way that says what
        /// track it has is never one: a <c>gauge</c> in millimetres (the steel lines round Paris T5 and T6
        /// all carry <c>gauge=1435</c>), or any <c>guide_rail</c>, <c>rubber_tires</c> of its own.
        /// </summary>
        public static GuidedLine Find(IReadOnlyList<GuidedLine> lines, IReadOnlyDictionary<string, string> tags, double latitude, double longitude)
        {
            if (lines == null || tags == null || !tags.TryGetValue("railway", out string railway) || railway != "tram") return null;
            if (tags.ContainsKey("guide_rail") || tags.ContainsKey("rubber_tires") || NamesAGauge(tags)) return null;
            foreach (GuidedLine line in lines)
            {
                if (line.Enabled && line.Covers(latitude, longitude) && IsOf(line, tags)) return line;
            }

            return null;
        }

        static bool NamesAGauge(IReadOnlyDictionary<string, string> tags)
        {
            if (!tags.TryGetValue("gauge", out string gauge) || gauge == null) return false;
            foreach (char c in gauge)
            {
                if (c >= '1' && c <= '9') return true;
            }

            return false;
        }

        static bool IsOf(GuidedLine line, IReadOnlyDictionary<string, string> tags)
        {
            if (tags.TryGetValue("operator", out string op) && Array.Exists(line.Operators, o => Same(o, op))) return true;
            bool street = tags.ContainsKey("highway"); // a street with the track in it: its ref and name are the street's
            if (!street && tags.TryGetValue("ref", out string refs) && refs != null)
            {
                foreach (string r in refs.Split(';'))
                {
                    if (Array.Exists(line.Lines, l => Same(l, r))) return true;
                }
            }

            foreach (string key in new[] { "name", "official_name" })
            {
                if (!tags.TryGetValue(key, out string name)) continue;
                if (!street && Array.Exists(line.Lines, l => HasWord(name, l))) return true;
                if (!street && Array.Exists(line.Names, n => HasWord(name, n))) return true;
            }

            return false;
        }

        static bool Same(string a, string b) => string.Equals(a?.Trim(), b?.Trim(), StringComparison.OrdinalIgnoreCase);

        /// <summary>Whether a text has a word (or words) by itself: "T5" is in "Tram T5", not in "Tram T51".</summary>
        public static bool HasWord(string text, string word)
        {
            if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(word)) return false;
            for (int at = text.IndexOf(word, StringComparison.OrdinalIgnoreCase); at >= 0; at = text.IndexOf(word, at + 1, StringComparison.OrdinalIgnoreCase))
            {
                int end = at + word.Length;
                if ((at == 0 || !char.IsLetterOrDigit(text[at - 1])) && (end == text.Length || !char.IsLetterOrDigit(text[end]))) return true;
            }

            return false;
        }
    }
}
