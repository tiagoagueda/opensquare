using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using NUnit.Framework;

namespace OpenSquare.Tests
{
    /// <summary>
    /// <c>Translations.N</c> fills in the count as <c>{0}</c> itself and the
    /// further values from <c>{1}</c> on. A call that passes the count again
    /// moves every figure after it one place (#2120). This reads the sources
    /// and counts the values of every call whose two texts are written out.
    /// </summary>
    public class CountedTextCallTests
    {
        /// <summary>A call still to be put right with other work; take it out of here then.</summary>
        static readonly string[] s_Waiting = { "{0} basement levels, {1} spaces, {2} deep ([ and ] change it)." };

        static readonly Regex s_Call = new Regex(@"(?<![\w])Translations\s*\.\s*(NC|N)\s*\(", RegexOptions.CultureInvariant);
        static readonly Regex s_Literal = new Regex("\\G\\s*(?:@\"(?<t>(?:[^\"]|\"\")*)\"|\"(?<t>(?:[^\"\\\\]|\\\\.)*)\")\\s*(?<more>\\+|$)", RegexOptions.CultureInvariant);
        static readonly Regex s_Place = new Regex(@"(?<!\{)(?:\{\{)*\{(\d+)", RegexOptions.CultureInvariant);

        [Test]
        public void NoCountedTextIsGivenMoreValuesThanItHasPlacesFor()
        {
            string sources = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(FreightFixtures.Packages)), "OpenSquare");
            var wrong = new List<string>();
            int read = 0;
            foreach (string file in Directory.GetFiles(sources, "*.cs", SearchOption.AllDirectories).OrderBy(f => f, StringComparer.Ordinal))
            {
                string name = file.Substring(sources.Length + 1).Replace('\\', '/');
                if (name.StartsWith("Tests/", StringComparison.Ordinal)) continue;
                foreach ((int line, string why, string text) in Faults(File.ReadAllText(file), ref read))
                {
                    if (!s_Waiting.Contains(text)) wrong.Add($"{name}:{line}: {why}: \"{text}\"");
                }
            }

            Assert.That(read, Is.GreaterThan(100), "the calls were not found");
            Assert.That(wrong, Is.Empty, string.Join("\n", wrong));
        }

        [TestCase("Translations.N(n, \"{0} road gives {1}\", \"{0} roads give {1}\", n, money)", false)]
        [TestCase("Translations.N(n, \"{0} road gives {1}\", \"{0} roads give {1}\", money)", true)]
        [TestCase("Translations.N(n, \"{0} road gives {1}\", \"{0} roads give {1}\")", false)]
        [TestCase("Translations.N(a + b, \"{0} stop: {1} built\", \"{0} stops: {1} \" + \"built\", Count(a, b), Count(b, a))", false)]
        [TestCase("Translations.NC(\"c\", n, \"one road\", \"{0} roads\", Count(n))", true)] // shows right: {0} is the count
        [TestCase("$\"({Translations.N(n, \"{0} at {1}\", \"{0} at {1}\", n, At(\"),\", 1))})\"", false)]
        [TestCase("// Translations.N(n, \"{0}\", \"{0}\", n, n)\n", true)]
        public void TheCheckReadsACall(string source, bool sound)
        {
            int read = 0;
            Assert.That(Faults(source, ref read).Count == 0, Is.EqualTo(sound));
        }

        static List<(int line, string why, string text)> Faults(string source, ref int read)
        {
            var faults = new List<(int, string, string)>();
            var code = new StringBuilder(source);
            Blank(source, code, 0, false);
            string shape = code.ToString();
            foreach (Match call in s_Call.Matches(shape))
            {
                // The arguments: cut at the commas of the call's own depth, where text and comments are blanked.
                var args = new List<string>();
                int depth = 0, start = call.Index + call.Length;
                for (int i = start; i < shape.Length && depth >= 0; i++)
                {
                    char c = shape[i];
                    if (c == '(' || c == '[' || c == '{') depth++;
                    else if (c == ')' || c == ']' || c == '}') depth--;
                    if (depth < 0 || (c == ',' && depth == 0))
                    {
                        args.Add(source.Substring(start, i - start).Trim());
                        start = i + 1;
                    }
                }

                int first = call.Groups[1].Value == "NC" ? 1 : 0;
                if (args.Count < first + 3) continue;
                string count = args[first], one = Text(args[first + 1]), many = Text(args[first + 2]);
                if (one == null || many == null) continue;
                read++;
                int places = s_Place.Matches(one + "\n" + many).Cast<Match>().Select(m => int.Parse(m.Groups[1].Value)).DefaultIfEmpty(0).Max();
                List<string> values = args.Skip(first + 3).ToList();
                // With {0} alone, the count said again lands nowhere and does no harm.
                bool harmless = places == 0 && values.Count == 1 && values[0].Contains(count);
                if (values.Count == places || harmless) continue;
                int line = source.Take(call.Index).Count(c => c == '\n') + 1;
                faults.Add((line, $"{values.Count} values for {places} places after the count", many));
            }

            return faults;
        }

        /// <summary>The text of an argument that is a literal, or literals joined with +; null for anything else.</summary>
        static string Text(string argument)
        {
            var text = new StringBuilder();
            for (int at = 0; ;)
            {
                Match m = s_Literal.Match(argument, at);
                if (!m.Success) return null;
                text.Append(m.Groups["t"].Value);
                if (m.Groups["more"].Value.Length == 0) return text.ToString();
                at = m.Index + m.Length;
            }
        }

        /// <summary>
        /// Overwrites comments and the insides of text and character literals with spaces, keeping the code in the holes
        /// of an interpolated string. Returns where it stopped: the end, or, in a hole, the brace that closes it.
        /// </summary>
        static int Blank(string s, StringBuilder code, int i, bool hole)
        {
            int braces = 0;
            while (i < s.Length)
            {
                char c = s[i], next = i + 1 < s.Length ? s[i + 1] : '\0';
                if (c == '/' && (next == '/' || next == '*'))
                {
                    int end = s.IndexOf(next == '/' ? "\n" : "*/", i + 2, StringComparison.Ordinal);
                    end = end < 0 ? s.Length : end + (next == '/' ? 0 : 2);
                    for (; i < end; i++) Space(code, i);
                    continue;
                }

                if (c == '\'')
                {
                    for (i++; i < s.Length && s[i] != '\''; i++)
                    {
                        if (s[i] == '\\') Space(code, i++);
                        Space(code, i);
                    }
                }
                else if (c == '"')
                {
                    i = BlankText(s, code, i);
                }
                else if (c == '{')
                {
                    braces++;
                }
                else if (c == '}')
                {
                    if (hole && braces == 0) return i;
                    braces--;
                }

                i++;
            }

            return i;
        }

        /// <summary>From the opening quote of a text to its closing quote, which is returned.</summary>
        static int BlankText(string s, StringBuilder code, int open)
        {
            bool interpolated = false, verbatim = false;
            for (int b = open - 1; b >= 0 && (s[b] == '$' || s[b] == '@'); b--)
            {
                interpolated |= s[b] == '$';
                verbatim |= s[b] == '@';
            }

            int quotes = 1;
            while (open + quotes < s.Length && s[open + quotes] == '"') quotes++;
            if (quotes >= 3) // a raw string: to the same run of quotes
            {
                int end = s.IndexOf(new string('"', quotes), open + quotes, StringComparison.Ordinal);
                for (int i = open + 1; i < end + quotes - 1; i++) Space(code, i);
                return end + quotes - 1;
            }

            for (int i = open + 1; i < s.Length; i++)
            {
                char c = s[i], next = i + 1 < s.Length ? s[i + 1] : '\0';
                if ((!verbatim && c == '\\') || (verbatim && c == '"' && next == '"') || (interpolated && (c == '{' || c == '}') && next == c))
                {
                    Space(code, i);
                    Space(code, ++i);
                }
                else if (c == '"')
                {
                    return i;
                }
                else if (interpolated && c == '{')
                {
                    i = Blank(s, code, i + 1, true);
                }
                else
                {
                    Space(code, i);
                }
            }

            return s.Length;
        }

        static void Space(StringBuilder code, int i)
        {
            if (i < code.Length && code[i] != '\n') code[i] = ' ';
        }
    }
}
