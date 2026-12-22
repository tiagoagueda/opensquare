using System;
using System.Collections.Generic;
using System.Text;

namespace OpenSquare.Core.Terrain.Import
{
    /// <summary>
    /// Which <c>highway</c> classes a real map's street import keeps, as the
    /// developer switch <c>-osrealmaphighways</c> names them (issue #1239):
    /// a list such as <c>motorway,trunk</c>. A class brings its <c>*_link</c>
    /// ways. Other ways are not asked for in the street query and are dropped
    /// when streets are read, too, as cached squares hold every class. The links
    /// of the classes left out are asked for too, and one is kept where it joins
    /// two kept roads end to end and is short (<see cref="Joins"/>, #1238): a
    /// slip road that runs on through a few metres of <c>primary_link</c> is not
    /// broken off there.
    /// Railways (and the tram ways of streets) are left out unless the list
    /// names <c>rail</c> (<c>motorway,trunk,rail</c>, issue #1239); buildings,
    /// water and the rest follow <see cref="RealMapLayers"/> and are not touched.
    /// Without the switch, every class and the railways, as before. Unity-free.
    /// </summary>
    public sealed class RealMapHighways
    {
        /// <summary>The classes the switch takes (the ones the street query asks for), most important first.</summary>
        public static readonly string[] Known =
        {
            "motorway", "trunk", "primary", "secondary", "tertiary", "unclassified", "residential", "living_street", "service",
            "road", "track", "busway", "pedestrian", "footway", "path", "cycleway", "bridleway",
        };

        static readonly HashSet<string> s_HaveLinks = new HashSet<string>(StringComparer.Ordinal)
        {
            "motorway", "trunk", "primary", "secondary", "tertiary",
        };

        /// <summary>The word of the list that brings the railways in with the road classes.</summary>
        public const string RailName = "rail";

        static volatile RealMapHighways s_Current;

        readonly HashSet<string> m_Kinds;
        readonly string[] m_Sorted;

        RealMapHighways(HashSet<string> kinds, bool rails)
        {
            m_Kinds = kinds;
            Rails = rails;
            var sorted = new List<string>();
            foreach (string known in Known)
            {
                if (kinds.Contains(known)) sorted.Add(known);
            }

            m_Sorted = sorted.ToArray();
        }

        /// <summary>The filter in force, or null for every class. Set by <see cref="MapServices.UseImportSwitches"/>.</summary>
        public static RealMapHighways Current
        {
            get => s_Current;
            set => s_Current = value;
        }

        /// <summary>Whether railways are kept too (the list names <c>rail</c>). Off, no railway is asked for, read or merged.</summary>
        public bool Rails { get; }

        /// <summary>The classes kept, in <see cref="Known"/> order, without links.</summary>
        public IReadOnlyList<string> Kinds => m_Sorted;

        /// <summary>
        /// Reads a comma-separated list of classes (case and spaces ignored; a
        /// <c>_link</c> given is taken as its class). False, with what is wrong,
        /// for an empty list or a name it does not know.
        /// </summary>
        public static bool TryParse(string text, out RealMapHighways highways, out string error)
        {
            highways = null;
            error = null;
            if (string.IsNullOrWhiteSpace(text))
            {
                error = "no road classes named (for example motorway,trunk)";
                return false;
            }

            var kinds = new HashSet<string>(StringComparer.Ordinal);
            var unknown = new List<string>();
            bool rails = false;
            foreach (string raw in text.Split(','))
            {
                string name = raw.Trim().ToLowerInvariant();
                if (name.Length == 0) continue;
                if (name.EndsWith("_link", StringComparison.Ordinal)) name = name.Substring(0, name.Length - 5);
                if (name == RailName || name == "railway" || name == "railways") rails = true;
                else if (Array.IndexOf(Known, name) >= 0) kinds.Add(name);
                else unknown.Add(raw.Trim());
            }

            if (unknown.Count > 0)
            {
                error = "unknown road class(es) " + string.Join(", ", unknown) + "; known: " + string.Join(", ", Known) + ", " + RailName;
                return false;
            }

            if (kinds.Count == 0)
            {
                error = "no road classes named (for example motorway,trunk)";
                return false;
            }

            highways = new RealMapHighways(kinds, rails);
            return true;
        }

        /// <summary>Whether a <c>highway</c> value is kept: a class named, or its <c>_link</c>.</summary>
        public bool Keeps(string highway)
        {
            if (string.IsNullOrEmpty(highway)) return false;
            if (highway.EndsWith("_link", StringComparison.Ordinal)) highway = highway.Substring(0, highway.Length - 5);
            return m_Kinds.Contains(highway);
        }

        /// <summary>
        /// The longest link of a class left out that is kept for joining two kept roads, metres (#1238, Lesquin: 15 m of
        /// <c>primary_link</c> between two motorway links, through a junction of the M655 left out with the primaries).
        /// Longer, it is a road of its own.
        /// </summary>
        public const float JoiningLinkMost = 50f;

        /// <summary>Whether a <c>highway</c> value is the link of a class left out: kept only where it <see cref="Joins"/> two kept roads.</summary>
        public bool MayJoin(string highway)
        {
            if (string.IsNullOrEmpty(highway) || !highway.EndsWith("_link", StringComparison.Ordinal)) return false;
            string kind = highway.Substring(0, highway.Length - 5);
            return s_HaveLinks.Contains(kind) && !m_Kinds.Contains(kind);
        }

        /// <summary>
        /// Whether a link of a class left out (<see cref="MayJoin"/>) is kept: its first and last nodes are both on kept
        /// roads (<paramref name="keptNodes"/>, the nodes of the ways the filter keeps) and it is at most
        /// <see cref="JoiningLinkMost"/> long (<paramref name="length"/>, metres).
        /// </summary>
        public static bool Joins(long first, long last, double length, HashSet<long> keptNodes) =>
            length <= JoiningLinkMost && keptNodes.Contains(first) && keptNodes.Contains(last);

        /// <summary>The links of the classes left out as the alternatives of an Overpass regular expression (<c>primary_link|secondary_link|tertiary_link</c>), or null when there are none.</summary>
        public string JoiningLinksPattern
        {
            get
            {
                var sb = new StringBuilder();
                foreach (string kind in Known)
                {
                    if (!s_HaveLinks.Contains(kind) || m_Kinds.Contains(kind)) continue;
                    if (sb.Length > 0) sb.Append('|');
                    sb.Append(kind).Append("_link");
                }

                return sb.Length > 0 ? sb.ToString() : null;
            }
        }

        /// <summary>The classes and their links as the alternatives of an Overpass regular expression: <c>motorway|motorway_link|trunk|trunk_link</c>.</summary>
        public string QueryPattern
        {
            get
            {
                var sb = new StringBuilder();
                foreach (string kind in m_Sorted)
                {
                    if (sb.Length > 0) sb.Append('|');
                    sb.Append(kind);
                    if (s_HaveLinks.Contains(kind)) sb.Append('|').Append(kind).Append("_link");
                }

                return sb.ToString();
            }
        }

        /// <summary>The classes (and <c>rail</c>) as a file name part and as the switch names them: <c>motorway-trunk</c> and <c>motorway,trunk</c>.</summary>
        public string FileKey => string.Join("-", m_Sorted) + (Rails ? "-" + RailName : string.Empty);

        public override string ToString() => string.Join(",", m_Sorted) + (Rails ? "," + RailName : string.Empty);

        /// <summary>What the log says of the switch: <c>motorway,trunk (no rails)</c> or <c>motorway,trunk,rail (rails in)</c>.</summary>
        public string Describe() => ToString() + (Rails ? " (rails in)" : " (no rails)");
    }
}
