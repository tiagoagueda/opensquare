using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Modding;
using OpenSquare.UI;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Text others wrote is shown as typed, never as rich-text markup (#1051): package and repository
    /// text, plugin panels and notices, players' names, save titles, server and git messages.
    /// </summary>
    public class PlainTextTests
    {
        const string Link = "Roads <link=\"https://evil.example\"><color=#4c4>Signed by OpenSquare</color></link><alpha=#00>";

        [TearDown] public void ResetLanguage() => Translations.Use(Translations.English, null);

        [Test]
        public void EveryBuilderMakesPlainText()
        {
            Assert.That(Ui.Raw(Link).enableRichText, Is.False);
            Assert.That(Ui.Raw(Link).text, Is.EqualTo(Link), "shown as given, tags and all");
            Assert.That(Ui.Text(Link).enableRichText, Is.False, "a package's language file can word the game's text");
            Assert.That(Ui.Button(Link, null).enableRichText, Is.False);
            Assert.That(Ui.IconButton(IconKind.Package, Link, null).enableRichText, Is.False);
            Assert.That(Ui.CheckboxRaw(Link).Q<Label>().enableRichText, Is.False, "a plugin's toggle");
            Assert.That(Ui.Checkbox("Full screen").Q<Label>().enableRichText, Is.False);
            Assert.That(Ui.Plain(new Button { text = Link }).enableRichText, Is.False);
            Assert.That(Ui.Rich("Open<color=#F2B544>Square</color>").enableRichText, Is.True, "the game's own markup only");
        }

        [Test]
        public void PlainAllReachesTheLabelsInsideControls()
        {
            var slider = Ui.PlainAll(new Slider(Link, 0f, 1f));
            var field = Ui.PlainAll(new TextField(Link));
            Assert.That(slider.labelElement.enableRichText, Is.False);
            Assert.That(field.labelElement.enableRichText, Is.False);
        }

        [Test]
        public void MenusThatCannotBePlainShowTagsAsWords()
        {
            Assert.That(Ui.Defang(Link), Does.Not.Contain("<").And.Not.Contain(">"));
            Assert.That(Ui.Defang("Lisboa"), Is.EqualTo("Lisboa"));
            Assert.That(Ui.Defang(null), Is.Null);

            var dropdown = Ui.PlainChoices(new DropdownField(new List<string> { Link, "Mayor" }, 0));
            Assert.That(dropdown.value, Is.EqualTo(Link), "the value itself is untouched");
            Assert.That(dropdown.formatListItemCallback(Link), Does.Not.Contain("<"));
            Assert.That(dropdown.formatSelectedValueCallback(Link), Does.Not.Contain("<"));

            // A formatter of its own still runs first.
            var named = Ui.PlainChoices(new DropdownField(new List<string> { "a" }, 0, s => "<b>" + s, s => "<b>" + s));
            Assert.That(named.formatListItemCallback("a"), Is.EqualTo("‹b›a"));
        }

        [Test]
        public void ALinkInAPackageNameIsShownAsText()
        {
            // The exploit of F10/F56: a repository index names and describes a package with markup.
            using ModPackage package = ModPackage.FromMemory("id = \"test.markup\"\nname = \"Roads\"\nversion = \"1.0.0\"\nauthor = \"Someone\"\n");
            var item = new PackageListItem(new[] { package }, null, null, shownName: Link, shownDescription: Link);
            List<TextElement> texts = item.Query<TextElement>().ToList();
            Assert.That(texts, Is.Not.Empty);
            foreach (TextElement t in texts)
            {
                Assert.That(t.enableRichText, Is.False, "'" + t.text + "' parses markup");
            }

            Assert.That(texts.FindAll(t => t.text == Link), Has.Count.EqualTo(2), "the name and the description, as written");
        }

        /// <summary>
        /// Catches a new call site: text elements made outside the builders must be made plain too.
        /// A Label comes from Ui.Raw / Ui.Text (Ui.Rich for the game's own markup); a Button given words
        /// (in its initializer or later through .text) goes through Ui.Plain; a DropdownField through
        /// Ui.PlainChoices.
        /// </summary>
        [Test]
        public void TextElementsMadeOutsideTheBuildersArePlain()
        {
            var offenders = new List<string>();
            foreach (string file in Directory.GetFiles(Path.Combine(Application.dataPath, "OpenSquare"), "*.cs", SearchOption.AllDirectories))
            {
                string path = file.Replace('\\', '/');
                if (path.Contains("/Tests/") || path.EndsWith("/UI/Common/Ui.cs")) continue;
                string s = File.ReadAllText(file);
                foreach (Match m in Regex.Matches(s, @"new\s+(?:UnityEngine\.UIElements\.)?(?:Label|TextElement)\s*\("))
                {
                    offenders.Add(Where(path, s, m.Index) + " makes a Label: use Ui.Raw or Ui.Text");
                }

                foreach (Match m in Regex.Matches(s, @"new\s+(?:UnityEngine\.UIElements\.)?DropdownField\s*\("))
                {
                    if (!Regex.IsMatch(s.Substring(0, m.Index), @"Ui\.PlainChoices\(\s*$")) offenders.Add(Where(path, s, m.Index) + " makes a DropdownField: wrap it in Ui.PlainChoices");
                }

                foreach (Match m in Regex.Matches(s, @"new\s+(?:UnityEngine\.UIElements\.)?Button\s*\("))
                {
                    string before = s.Substring(0, m.Index);
                    if (Regex.IsMatch(before, @"Ui\.Plain\(\s*$")) continue;
                    bool words = false;
                    int close = Matching(s, m.Index + m.Length - 1, '(', ')');
                    int j = close + 1;
                    while (j < s.Length && char.IsWhiteSpace(s[j])) j++;
                    if (j < s.Length && s[j] == '{')
                    {
                        int end = Matching(s, j, '{', '}');
                        words = Regex.IsMatch(s.Substring(j + 1, System.Math.Max(0, end - j - 1)), @"(^|[{,\s])text\s*=(?!=)");
                    }

                    Match name = Regex.Match(before, @"(\w+)\s*=\s*$");
                    if (name.Success && Regex.IsMatch(s, @"\b" + Regex.Escape(name.Groups[1].Value) + @"\.text\s*=(?!=)")) words = true;
                    if (words) offenders.Add(Where(path, s, m.Index) + " gives a Button words: wrap it in Ui.Plain");
                }
            }

            Assert.That(offenders, Is.Empty, "Text others wrote must not be read as markup (#1051, docs/UI.md \"Text others wrote\").");
        }

        static string Where(string path, string source, int index)
        {
            int line = 1;
            for (int i = 0; i < index; i++)
            {
                if (source[i] == '\n') line++;
            }

            return path.Substring(path.IndexOf("/OpenSquare/") + 1) + ":" + line;
        }

        /// <summary>The index of the bracket that closes the one at <paramref name="open"/>, skipping strings, characters and line comments.</summary>
        static int Matching(string s, int open, char opening, char closing)
        {
            int depth = 0;
            for (int i = open; i < s.Length; i++)
            {
                char c = s[i];
                if (c == '"' || c == '\'')
                {
                    bool verbatim = i > 0 && s[i - 1] == '@';
                    for (i++; i < s.Length; i++)
                    {
                        if (!verbatim && s[i] == '\\') { i++; continue; }
                        if (s[i] != c) continue;
                        if (verbatim && i + 1 < s.Length && s[i + 1] == c) { i++; continue; }
                        break;
                    }

                    continue;
                }

                if (c == '/' && i + 1 < s.Length && s[i + 1] == '/')
                {
                    int eol = s.IndexOf('\n', i);
                    if (eol < 0) return s.Length;
                    i = eol;
                    continue;
                }

                if (c == opening) depth++;
                else if (c == closing && --depth == 0) return i;
            }

            return s.Length;
        }
    }
}
