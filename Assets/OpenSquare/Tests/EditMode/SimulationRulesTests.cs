using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The simulation's rules (CONTRIBUTING.md, "How the code is organised"; issue #1022), kept by a test that reads the
    /// sources and not by review alone. Unity-free: it fails when a file under <c>Simulation/</c>, <c>Commands/</c> or
    /// <c>Core/</c> orders entities by <c>Entity.Index</c>, reads the clock, the current culture or an unseeded generator,
    /// when the interface writes a static of the simulation, when two random streams share an id, or when an assembly
    /// definition references one above it.
    /// A hit that is allowed is listed below with its file, how many times, and why. A new hit, or a listed one that
    /// has gone, fails the test: fix the code, or add the exception here with its reason.
    /// </summary>
    public class SimulationRulesTests
    {
        // ---- Entity.Index order (the index differs from one machine, and one load, to the next) ----

        static readonly Regex IndexOrder = new Regex(@"\.Index\.CompareTo|\.Index\s*<(?!<)|\bId\s*=\s*[\w.\[\]()]+\.Index\b", RegexOptions.Compiled);

        static readonly Dictionary<string, (int count, string why)> AllowedIndexOrder = new Dictionary<string, (int, string)>
        {
            ["Simulation/Chronicle/ChronicleSystem.cs"] = (2, "picks the works entity of lowest index to point a chronicle entry at: a display choice, to move to a persistent id (#1016)"),
            ["Simulation/Roads/BridgeUpkeepSaveSection.cs"] = (1, "tie-break after the persistent id, which is unique; the index decides nothing"),
            ["Simulation/Roads/BridgeUpkeepSystem.cs"] = (1, "tie-break after the persistent id, which is unique; the index decides nothing"),
            ["Simulation/Shipping/CanalLockSession.cs"] = (1, "not an entity: the index of a lock within its canal"),
            ["Simulation/Shipping/ShippingSystem.cs"] = (1, "tie-break after the persistent id, which is unique; the index decides nothing"),
            ["Simulation/Transport/FunicularLines.cs"] = (1, "tie-break after the persistent id, which is unique; the index decides nothing"),
            ["Simulation/Transport/StreetLiftEditor.cs"] = (1, "tie-break after the persistent id, which is unique; the index decides nothing"),
            ["Simulation/Transport/TransportEditor.Stops.cs"] = (1, "tie-break between two stops of exactly equal score, in the editor's pick of a segment (#1016)"),
            ["Simulation/Underground/TunnelOperationsSystem.cs"] = (2, "tie-break after the persistent id, which is unique; the index decides nothing"),
            ["Simulation/Utilities/TractionPower.cs"] = (1, "tie-break after the persistent id, which is unique; the index decides nothing"),
        };

        // ---- Clock, culture and unseeded random ----

        // A dot before Time keeps World.Time.DeltaTime (the tick group's frame delta, which only decides how many fixed ticks run) out.
        static readonly Regex Banned = new Regex(
            @"\bCurrentCulture\b|\bUnityEngine\.Random\b|\bSystem\.Random\b|\bnew\s+Random\s*\(\s*\)|\bDateTime\.(?:Now|UtcNow)\b|(?<![\w.])(?:UnityEngine\.)?Time\.[A-Za-z]",
            RegexOptions.Compiled);

        static readonly Dictionary<string, (int count, string why)> AllowedBanned = new Dictionary<string, (int, string)>
        {
            ["Simulation/Multiplayer/MultiplayerDesync.cs"] = (1, "the time a desync report was written: a label on a file, no state"),
            ["Simulation/People/AffordabilitySession.cs"] = (2, "refresh timer of a lens's cache: reads and draws only, no state"),
            ["Simulation/People/WellbeingSession.cs"] = (2, "refresh timer of a lens's cache: reads and draws only, no state"),
            ["Simulation/Transport/ParkingLensSession.cs"] = (2, "refresh timer of a lens's cache: reads and draws only, no state"),
            ["Commands/Multiplayer/MultiplayerRuntime.cs"] = (4, "network timers: when to try to rejoin, and how long the game was paused; they send and decide nothing in the simulation"),
            ["Core/Modding/ModVerification.cs"] = (1, "the date a package's certificate is checked against, passed in by tests; no simulation"),
            ["Core/Politics/Proposal.cs"] = (1, "capitalises the first letter of a translated sentence for display, in the player's language"),
            ["Core/Reports/ErrorTally.cs"] = (1, "a stamp in a log file"),
            ["Core/Saving/SaveQueue.cs"] = (2, "a timeout while waiting for the save writer's thread; writing a file, no simulation"),
            ["Core/Terrain/Import/GeofabrikSource.cs"] = (1, "the download's clock, passed in by tests; map import, no simulation"),
            ["Core/Terrain/Import/OverpassClient.cs"] = (2, "the download's clock and its back-off jitter, both passed in by tests; map import, no simulation"),
            ["Core/Terrain/Import/RealMapBuilder.cs"] = (2, "ages the marker files of cached downloads (here and for ElevationTiles); map import, no simulation"),
        };

        // ---- The interface writes no static of the simulation ----

        // Statics of the simulation that the interface sets on purpose: the file, how many assignments, and why.
        static readonly Dictionary<string, (int count, string why)> AllowedStaticWrites = new Dictionary<string, (int, string)>();

        // ---- Assemblies point downwards ----

        // The layers, lowest first. An assembly may reference only those of a lower rank.
        static readonly Dictionary<string, int> Rank = new Dictionary<string, int>
        {
            ["OpenSquare.Core"] = 0,
            ["OpenSquare.Simulation"] = 1,
            ["OpenSquare.Commands"] = 2,
            ["OpenSquare.Presentation"] = 3,
            ["OpenSquare.Scripting"] = 3,
            ["OpenSquare.Editor"] = 4,
            ["OpenSquare.UI"] = 4,
            ["OpenSquare.AssetEditor"] = 5,
        };

        // ---- Random streams ----

        // A constant that names a stream and is written as a number: "StreamId", "DayCareStreamId", "SpreadStream" ...
        static readonly Regex StreamConst = new Regex(@"\bconst\s+uint\s+(\w*Stream\w*)\s*=\s*(0[xX][0-9A-Fa-f]+|\d+)[uU]?\s*;", RegexOptions.Compiled);
        // A stream derived in place from another: "StreamId ^ 0x5Au", "DisasterScheduler.StreamId + 1".
        static readonly Regex DerivedStream = new Regex(@"(?:\b(\w+)\.)?\b(\w*Stream\w*)\s*([\^+])\s*(0[xX][0-9A-Fa-f]+|\d+)[uU]?", RegexOptions.Compiled);
        static readonly Regex TypeName = new Regex(@"\b(?:class|struct)\s+(\w+)", RegexOptions.Compiled);

        // Streams that may share an id, each pair with the reason. Streams of different generators never meet.
        static readonly string[][] AllowedSharedStreams = new string[0][];

        // ------------------------------------------------------------------------------------------------

        static string Root()
        {
            foreach (string begin in new[] { TestContext.CurrentContext.TestDirectory, Directory.GetCurrentDirectory() })
            {
                for (string d = Path.GetFullPath(begin); d != null; d = Path.GetDirectoryName(d))
                {
                    string candidate = Path.Combine(d, "Assets", "OpenSquare");
                    if (Directory.Exists(candidate)) return candidate;
                }
            }

            Assert.Fail("Assets/OpenSquare not found");
            return null;
        }

        static IEnumerable<(string rel, string text)> Sources(params string[] folders)
        {
            string root = Root();
            foreach (string folder in folders)
            {
                string dir = Path.Combine(root, folder);
                Assert.That(Directory.Exists(dir), Is.True, folder + " not found");
                foreach (string file in Directory.GetFiles(dir, "*.cs", SearchOption.AllDirectories).OrderBy(f => f, StringComparer.Ordinal))
                {
                    yield return (file.Substring(root.Length + 1).Replace('\\', '/'), WithoutCommentsAndStrings(File.ReadAllText(file)));
                }
            }
        }

        // One pass, so a "//" inside a string is not a comment and a quote inside a comment is not a string.
        static readonly Regex Tokens = new Regex(@"/\*.*?\*/|//[^\n]*|@""(?:[^""]|"""")*""|""(?:[^""\\\n]|\\.)*""|'(?:[^'\\\n]|\\.)'", RegexOptions.Singleline | RegexOptions.Compiled);

        static string WithoutCommentsAndStrings(string text) => Tokens.Replace(text, m =>
            m.Value.StartsWith("/", StringComparison.Ordinal) ? string.Empty : (m.Value[0] == '\'' ? m.Value : "\"\""));

        static void ExpectExactly(Dictionary<string, int> found, Dictionary<string, (int count, string why)> allowed, string rule)
        {
            var problems = new List<string>();
            foreach (KeyValuePair<string, int> hit in found.OrderBy(kv => kv.Key, StringComparer.Ordinal))
            {
                if (!allowed.TryGetValue(hit.Key, out var entry)) problems.Add($"{hit.Key}: {hit.Value} new (not in the allow-list)");
                else if (entry.count != hit.Value) problems.Add($"{hit.Key}: {hit.Value} found, {entry.count} allowed");
            }

            foreach (KeyValuePair<string, (int count, string why)> entry in allowed.OrderBy(kv => kv.Key, StringComparer.Ordinal))
            {
                if (!found.ContainsKey(entry.Key)) problems.Add($"{entry.Key}: listed ({entry.Value.why}) but no longer found; remove it");
            }

            Assert.That(problems, Is.Empty, rule);
        }

        [Test]
        public void SimulationAndCommandsNeverOrderEntitiesByIndex()
        {
            var found = new Dictionary<string, int>();
            int files = 0;
            foreach ((string rel, string text) in Sources("Simulation", "Commands"))
            {
                files++;
                int n = IndexOrder.Matches(text).Count;
                if (n > 0) found[rel] = n;
            }

            Assert.That(files, Is.GreaterThan(100), "the scan should see the simulation's files");
            ExpectExactly(found, AllowedIndexOrder,
                "Entity.Index differs from one machine to the next: order by the persistent id (PersistentIds.Of), and list only a tie-break after a unique id.");
        }

        [Test]
        public void SimulationCommandsAndCoreReadNeitherClockNorCultureNorUnseededRandom()
        {
            var found = new Dictionary<string, int>();
            int files = 0;
            foreach ((string rel, string text) in Sources("Simulation", "Commands", "Core"))
            {
                files++;
                int n = Banned.Matches(text).Count;
                if (n > 0) found[rel] = n;
            }

            Assert.That(files, Is.GreaterThan(500), "the scan should see the simulation's files");
            ExpectExactly(found, AllowedBanned,
                "Use SimRandom with a stream id, the invariant culture, and the simulation's tick, not the wall clock or the current culture.");
        }

        [Test]
        public void TheInterfaceNeverAssignsAStaticOfTheSimulation()
        {
            // Every mutable static member of every type declared under Simulation/, by type name.
            var statics = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
            var member = new Regex(@"\bstatic\s+(?!readonly\b|class\b|extern\b|void\b)(?:[\w<>\[\],.?()]+\s+)+?(\w+)\s*(?:=|;|\{\s*get)", RegexOptions.Compiled);
            foreach ((string rel, string text) in Sources("Simulation"))
            {
                MatchCollection types = TypeName.Matches(text);
                if (types.Count == 0) continue;
                var names = new HashSet<string>(StringComparer.Ordinal);
                foreach (Match m in member.Matches(text))
                {
                    // A local or a method's parameter is not a static member: the member must start a line.
                    int lineStart = text.LastIndexOf('\n', m.Index) + 1;
                    if (text.Substring(lineStart, m.Index - lineStart).Trim().Length > 0 && !text.Substring(lineStart, m.Index - lineStart).Trim().StartsWith("[", StringComparison.Ordinal)) continue;
                    if (m.Value.Contains("const ")) continue;
                    names.Add(m.Groups[1].Value);
                }

                if (names.Count == 0) continue;
                foreach (Match t in types)
                {
                    if (!statics.TryGetValue(t.Groups[1].Value, out HashSet<string> set)) statics[t.Groups[1].Value] = set = new HashSet<string>(StringComparer.Ordinal);
                    set.UnionWith(names);
                }
            }

            Assert.That(statics.Count, Is.GreaterThan(50), "the scan should find the simulation's statics");

            var found = new Dictionary<string, int>();
            var detail = new List<string>();
            foreach ((string rel, string text) in Sources("UI", "Presentation"))
            {
                foreach (Match m in Regex.Matches(text, @"\b([A-Z]\w*)\.([A-Za-z_]\w*)\s*(?:=(?!=)|\+=|-=|\*=|/=|\|=|&=|\+\+|--)"))
                {
                    if (statics.TryGetValue(m.Groups[1].Value, out HashSet<string> set) && set.Contains(m.Groups[2].Value))
                    {
                        found[rel] = found.TryGetValue(rel, out int n) ? n + 1 : 1;
                        detail.Add(rel + ": " + m.Value.Trim());
                    }
                }
            }

            ExpectExactly(found, AllowedStaticWrites,
                "The interface sends commands; it never writes simulation state. Hits: " + string.Join("; ", detail));
        }

        [Test]
        public void AssemblyDefinitionsOnlyReferenceThoseBelowThem()
        {
            string root = Root();
            var problems = new List<string>();
            var seen = new HashSet<string>();
            foreach (string file in Directory.GetFiles(root, "*.asmdef", SearchOption.AllDirectories))
            {
                string text = File.ReadAllText(file);
                string name = Regex.Match(text, @"""name""\s*:\s*""([^""]+)""").Groups[1].Value;
                if (name.Contains(".Tests.")) continue;
                if (!Rank.TryGetValue(name, out int mine))
                {
                    problems.Add(name + " has no rank: add it to Rank in this test");
                    continue;
                }

                seen.Add(name);
                Match refs = Regex.Match(text, @"""references""\s*:\s*\[(.*?)\]", RegexOptions.Singleline);
                foreach (Match r in Regex.Matches(refs.Groups[1].Value, @"""([^""]+)"""))
                {
                    string other = r.Groups[1].Value;
                    if (!other.StartsWith("OpenSquare.", StringComparison.Ordinal)) continue;
                    if (!Rank.TryGetValue(other, out int theirs)) problems.Add(name + " references " + other + ", which has no rank");
                    else if (theirs >= mine) problems.Add(name + " (rank " + mine + ") references " + other + " (rank " + theirs + "), which is not below it");
                }
            }

            foreach (string name in Rank.Keys.Where(k => !seen.Contains(k))) problems.Add(name + " is in Rank but has no assembly definition");
            Assert.That(problems, Is.Empty, "Assemblies point downwards: Core, Simulation, Commands, then the layers that draw and show them.");
        }

        sealed class StreamUse
        {
            public string Name;
            public string File;
            public uint Value;
            public bool Derived;
        }

        [Test]
        [Category(TestCategories.Slow)]
        public void EveryRandomStreamHasItsOwnId()
        {
            var streams = new List<StreamUse>();
            var byKey = new Dictionary<string, uint>(StringComparer.Ordinal);
            var texts = Sources("Simulation", "Commands", "Core", "Scripting").ToList();

            foreach ((string rel, string text) in texts)
            {
                MatchCollection types = TypeName.Matches(text);
                foreach (Match m in StreamConst.Matches(text))
                {
                    string type = TypeAt(types, m.Index);
                    uint value = Parse(m.Groups[2].Value);
                    byKey[type + "." + m.Groups[1].Value] = value;
                    streams.Add(new StreamUse { Name = type + "." + m.Groups[1].Value, File = rel, Value = value });
                }
            }

            Assert.That(streams.Count, Is.GreaterThan(30), "the scan should find the random streams");

            foreach ((string rel, string text) in texts)
            {
                MatchCollection types = TypeName.Matches(text);
                foreach (Match m in DerivedStream.Matches(text))
                {
                    string type = m.Groups[1].Success ? m.Groups[1].Value : TypeAt(types, m.Index);
                    if (!byKey.TryGetValue(type + "." + m.Groups[2].Value, out uint baseValue)) continue;
                    uint literal = Parse(m.Groups[4].Value);
                    uint value = m.Groups[3].Value == "^" ? baseValue ^ literal : unchecked(baseValue + literal);
                    streams.Add(new StreamUse { Name = m.Value, File = rel, Value = value, Derived = true });
                }
            }

            // The same derivation written twice is one stream; the same constant seen in two files of a partial type is one too.
            var distinct = streams.GroupBy(s => s.Name + "|" + s.Value, StringComparer.Ordinal).Select(g => g.First()).ToList();
            var problems = new List<string>();
            foreach (IGrouping<uint, StreamUse> group in distinct.GroupBy(s => s.Value).Where(g => g.Count() > 1).OrderBy(g => g.Key))
            {
                string names = string.Join(", ", group.Select(s => s.Name + " (" + s.File + ")").OrderBy(s => s, StringComparer.Ordinal));
                if (AllowedSharedStreams.Any(pair => pair.Take(pair.Length - 1).All(n => group.Any(s => s.Name == n)))) continue;
                problems.Add("0x" + group.Key.ToString("X8", CultureInfo.InvariantCulture) + ": " + names);
            }

            Assert.That(problems, Is.Empty, "Two systems drawing from one stream get correlated numbers: give each its own id.");
        }

        static string TypeAt(MatchCollection types, int index)
        {
            string name = "?";
            foreach (Match t in types)
            {
                if (t.Index > index) break;
                name = t.Groups[1].Value;
            }

            return name;
        }

        static uint Parse(string s) => s.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
            ? uint.Parse(s.Substring(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture)
            : uint.Parse(s, CultureInfo.InvariantCulture);
    }
}
