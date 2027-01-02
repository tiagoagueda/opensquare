using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using OpenSquare.Core.Modding;
using OpenSquare.Core.Tutorials;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The words of the learning content (docs/design/LEARNING.md, issues #643 and #673): the five lessons of
    /// <c>core.tutorials/lessons</c> and the pages of <c>core.guide</c>. Reads the shipped files as text and
    /// checks their shape, links and facts that can be checked without the game: ids, the keys a step may use,
    /// the command and statistic names, the guide's links, placeholders and pictures, and that every manager
    /// panel has a page. Unity-free.
    /// </summary>
    public class LearningContentTests
    {
        static readonly string[] LessonFiles = { "transport-lines", "utilities", "budget", "politics", "disasters" };

        /// <summary>The keys a lesson step may use (docs/design/LEARNING.md "#642", "#643").</summary>
        static readonly HashSet<string> StepKeys = new HashSet<string>(StringComparer.Ordinal)
        {
            "title", "text", "highlight", "tool", "condition", "open", "command", "place", "camera", "hint", "hint_after", "icon", "skip_if",
        };

        /// <summary>The command types the lessons wait for (each is a class in Assets/OpenSquare/Commands).</summary>
        static readonly HashSet<string> Commands = new HashSet<string>(StringComparer.Ordinal)
        {
            "AddBusLineCommand", "SetBusLineBusesCommand", "SetBusLineTimetableCommand", "SetBudgetSharesCommand",
            "SetTaxRateCommand", "EnactPolicyCommand", "DecideProposalCommand", "TakeLoanCommand", "OrderEvacuationCommand",
        };

        /// <summary>The ruleset placeholders a guide page may use.</summary>
        static readonly HashSet<string> Placeholders = new HashSet<string>(StringComparer.Ordinal)
        {
            "election_term", "debt_limit", "tax_approver",
        };

        /// <summary>The managers of the rail (<c>ManagerRail</c>): each needs a guide page.</summary>
        static readonly string[] Managers =
        {
            "economy.budget", "economy.economy", "politics.panel", "politics.team", "transport.lines.panel",
            "statistics", "planning.districts", "emergency", "notifications",
        };

        static readonly Regex Id = new Regex("^[a-z0-9_-]+$");
        static readonly Regex Link = new Regex(@"\]\(([^)]*)\)");
        static readonly Regex Holder = new Regex(@"\{([a-z]+):([a-z_]+)\}");

        // A figure with a unit written out: units come from the player's settings, so the pages leave them out.
        static readonly Regex WrittenUnit = new Regex(@"\b\d+([.,]\d+)?\s?(m|km|kV|kW|MW|dB|mph|ft|miles?|metres|kilometres)\b");

        static string Packages()
        {
            foreach (string begin in new[] { TestContext.CurrentContext.TestDirectory, Directory.GetCurrentDirectory() })
            {
                for (string d = Path.GetFullPath(begin); d != null; d = Path.GetDirectoryName(d))
                {
                    string candidate = Path.Combine(d, "Assets", "StreamingAssets", "Packages");
                    if (Directory.Exists(candidate)) return candidate;
                }
            }

            Assert.Fail("Assets/StreamingAssets/Packages not found");
            return null;
        }

        static IEnumerable<string> StringList(Dictionary<string, object> toml, string key) =>
            toml.TryGetValue(key, out object v) && v is List<object> l ? l.OfType<string>() : Enumerable.Empty<string>();

        // ---------- Lessons ----------

        [Test]
        public void TheCoreTutorialsManifestListsTheFirstTutorialAndTheFiveLessons()
        {
            string folder = Path.Combine(Packages(), "core.tutorials");
            Dictionary<string, object> manifest = TomlLite.Parse(File.ReadAllText(Path.Combine(folder, "manifest.toml")));
            string[] listed = StringList(manifest, "tutorials").ToArray();
            Assert.That(listed, Has.Member("tutorials/first-town.toml"));
            foreach (string lesson in LessonFiles)
            {
                Assert.That(listed, Has.Member("lessons/" + lesson + ".toml"));
            }

            Assert.That(listed.Distinct().Count(), Is.EqualTo(listed.Length), "no file is listed twice");
            foreach (string path in listed)
            {
                Assert.That(File.Exists(Path.Combine(folder, path)), Is.True, path + " is listed but missing");
            }

            string[] onDisk = Directory.GetFiles(Path.Combine(folder, "lessons"), "*.toml").Select(f => Path.GetFileNameWithoutExtension(f)).OrderBy(x => x, StringComparer.Ordinal).ToArray();
            Assert.That(onDisk, Is.EqualTo(LessonFiles.OrderBy(x => x, StringComparer.Ordinal).ToArray()), "every lesson on disk is one of the five");
        }

        [TestCaseSource(nameof(LessonFiles))]
        public void ALessonReadsAndHasTheKeysOfALesson(string name)
        {
            string path = Path.Combine(Packages(), "core.tutorials", "lessons", name + ".toml");
            string text = File.ReadAllText(path);
            Tutorial t = Tutorial.ParseFile("core.tutorials", "lessons/" + name + ".toml", text);
            Assert.That(t.Id, Is.EqualTo(name));
            Assert.That(t.Steps.Count, Is.InRange(4, 8), "a lesson is a few steps");
            Assert.That(t.Steps[t.Steps.Count - 1].Manual, Is.True, "it ends with a step to read");
            Assert.That(t.Description, Is.Not.Empty);

            Dictionary<string, object> toml = TomlLite.Parse(text);
            Assert.That(toml["lesson"], Is.EqualTo(true), "lesson = true");
            Assert.That(toml["panel"], Is.TypeOf<string>().And.Not.Empty, "the panel that offers it");
            Assert.That(toml["order"], Is.TypeOf<long>().And.GreaterThan(1L), "lessons list after the first tutorial");
            if (toml.TryGetValue("needs", out object needs))
            {
                Assert.That(needs, Is.TypeOf<string>());
                OpenSquare.Core.Achievements.AchievementCondition.Parse((string)needs);
            }

            var known = new HashSet<string>(TutorialStats.Names) { "population", "buildings", "homes", "jobs", "money" };
            foreach (KeyValuePair<string, object> entry in toml.Where(e => e.Value is Dictionary<string, object>))
            {
                var step = (Dictionary<string, object>)entry.Value;
                foreach (string key in step.Keys)
                {
                    Assert.That(StepKeys, Has.Member(key), name + ": [" + entry.Key + "] uses \"" + key + "\", which a step does not have");
                }

                string stepText = (string)step["text"];
                Assert.That(stepText.Length, Is.LessThan(800), name + ": [" + entry.Key + "] is too long to read at a glance");
                Assert.That(stepText, Does.Not.Contain("  "), name + ": [" + entry.Key + "]");
                Assert.That(WrittenUnit.IsMatch(stepText), Is.False, name + ": [" + entry.Key + "] writes a unit; leave measures out");
                Assert.That(Holder.IsMatch(stepText), Is.False, name + ": [" + entry.Key + "] has a placeholder; lessons do not take them");

                int triggers = new[] { "tool", "condition", "open", "command" }.Count(step.ContainsKey);
                Assert.That(triggers, Is.LessThanOrEqualTo(1), name + ": [" + entry.Key + "] waits for one thing only");
                if (step.TryGetValue("command", out object command))
                {
                    Assert.That(Commands, Has.Member(command), name + ": [" + entry.Key + "] names a command that is not known");
                }

                if (step.TryGetValue("highlight", out object lit))
                {
                    IEnumerable<string> ids = lit is string one ? new[] { one } : ((List<object>)lit).Cast<string>();
                    foreach (string id in ids)
                    {
                        Assert.That(id, Is.Not.Empty);
                        Assert.That(id.Trim(), Is.EqualTo(id));
                    }
                }
            }

            foreach (TutorialStep step in t.Steps)
            {
                IEnumerable<string> read = (step.Condition?.Stats ?? Enumerable.Empty<string>()).Concat(step.SkipIf?.Stats ?? Enumerable.Empty<string>());
                Assert.That(read.Where(s => !known.Contains(s)), Is.Empty, name + ": [" + step.Id + "] reads a statistic nothing measures");
            }
        }

        /// <summary>
        /// Everything a shipped step lights up, turns on or waits to see open is registered in the interface's code, read as
        /// text: a tool or panel renamed there fails here, not in front of a new player (#1998).
        /// </summary>
        [Test]
        public void EverythingAStepNamesExistsInTheInterface()
        {
            string source = Path.GetFullPath(Path.Combine(Packages(), "..", "..", "OpenSquare"));
            string Code(params string[] path) => File.ReadAllText(Path.Combine(source, Path.Combine(path)));
            string ui = string.Join("\n", Directory.GetFiles(Path.Combine(source, "UI"), "*.cs", SearchOption.AllDirectories)
                .Where(f => !f.Contains("Tutorial")).Select(f => File.ReadAllText(f)));
            string families = Code("Core", "Utilities", "UtilityFamilies.cs");
            string facilities = File.ReadAllText(Path.Combine(Packages(), "core.transport", "transport", "facilities.toml"));

            // The members of an enum, as tabs are named after them.
            string[] Members(string code, string name) => Regex.Replace(
                    Regex.Match(code, @"enum " + name + @"\s*\{([^}]*)\}").Groups[1].Value, @"//[^\n]*", string.Empty)
                .Split(',').Select(m => m.Trim().ToLowerInvariant()).Where(m => m.Length > 0).ToArray();
            var tabs = new Dictionary<string, string[]>
            {
                ["economy.budget/"] = Members(Code("UI", "Economy", "EconomyPanels.cs"), "FinanceTab"),
                ["emergency/"] = Members(Code("UI", "Hud", "EmergencyPanel.cs"), "Tab"),
                ["politics.tab."] = Members(Code("UI", "Politics", "PoliticsHud.cs"), "Tab"),
                ["utility-key-"] = Members(Code("Presentation", "Utilities", "UtilityView.cs"), "UtilityOverlay"),
            };

            bool Exists(string id)
            {
                if (id.StartsWith("zone:", StringComparison.Ordinal)) return new[] { "residential", "commercial", "industrial", "mixed" }.Contains(id.Substring(5));
                string name = id.TrimStart('#');
                foreach (KeyValuePair<string, string[]> owner in tabs)
                {
                    if (name.StartsWith(owner.Key, StringComparison.Ordinal)) return owner.Value.Contains(name.Substring(owner.Key.Length).ToLowerInvariant());
                }

                string quoted = "\"" + Regex.Escape(name) + "\"";
                return Regex.IsMatch(ui, @"(\bId = |const string \w+ = |\bRoad\(|\bModules\(|new PanelFrame\(|IsHighlighted\()" + quoted)
                       || Regex.IsMatch(families, "const string \\w+ = " + quoted)
                       || (name.StartsWith("transport.", StringComparison.Ordinal) && facilities.Contains("[\"" + name.Substring("transport.".Length) + "\"]"));
            }

            Assert.That(Exists("#economy.budget/no-such") || Exists("road.no-such") || Exists("transport.bus.no-such"), Is.False, "the test itself");
            string folder = Path.Combine(Packages(), "core.tutorials");
            foreach (string file in Directory.GetFiles(folder, "*.toml", SearchOption.AllDirectories).Where(f => Path.GetFileName(f) != "manifest.toml"))
            {
                Tutorial t = Tutorial.ParseFile("core.tutorials", "lessons/" + Path.GetFileName(file), File.ReadAllText(file));
                foreach (TutorialStep step in t.Steps)
                {
                    foreach (string id in step.Highlight.Append(step.Tool).Append(step.Open).Where(i => i != null))
                    {
                        Assert.That(Exists(id), Is.True, t.Id + ": [" + step.Id + "] names \"" + id + "\", which the interface does not have");
                    }
                }
            }

            // The one text that lists a panel's tabs lists them all (god mode's own apart).
            string emergency = File.ReadAllText(Path.Combine(folder, "lessons", "disasters.toml"));
            string[] listed = Regex.Match(emergency, @"Its tabs are ([^.]*)\.").Groups[1].Value.Replace(" and ", ", ").Split(new[] { ", " }, StringSplitOptions.None);
            string panel = Code("UI", "Hud", "EmergencyPanel.cs");
            string[] shown = Regex.Matches(panel.Substring(panel.IndexOf("s_Tabs =", StringComparison.Ordinal)), @"\(Tab\.\w+, Translations\.Mark\(""([^""]*)""\)\)")
                .Cast<Match>().Select(m => m.Groups[1].Value).Where(n => !n.Contains("god mode")).ToArray();
            Assert.That(listed, Is.EqualTo(shown), "the tabs of Emergency");
        }

        [Test]
        public void TheLessonsTeachTheirFiveSystemsAndAreHandedToTheirPanels()
        {
            string folder = Path.Combine(Packages(), "core.tutorials", "lessons");
            var panels = new Dictionary<string, string>();
            foreach (string lesson in LessonFiles)
            {
                Dictionary<string, object> toml = TomlLite.Parse(File.ReadAllText(Path.Combine(folder, lesson + ".toml")));
                panels[lesson] = (string)toml["panel"];
            }

            Assert.That(panels["transport-lines"], Is.EqualTo("transport.lines.panel"));
            Assert.That(panels["budget"], Is.EqualTo("economy.budget"));
            Assert.That(panels["politics"], Is.EqualTo("politics.panel"));
            Assert.That(panels["disasters"], Is.EqualTo("city.options"));
            Assert.That(panels["utilities"], Is.EqualTo("power"));

            // Each lesson's panel is one a guide page answers, so the "?" has a lesson to offer.
            HashSet<string> answered = GuidePages().SelectMany(p => StringList(p.Value, "panels")).ToHashSet(StringComparer.Ordinal);
            foreach (KeyValuePair<string, string> pair in panels)
            {
                Assert.That(answered, Has.Member(pair.Value), pair.Key + " is offered by a panel no guide page is for");
            }
        }

        // ---------- The guide ----------

        /// <summary>Every page of core.guide, by id: its header keys (read with TomlLite) and its text.</summary>
        static Dictionary<string, Dictionary<string, object>> GuidePages()
        {
            string folder = Path.Combine(Packages(), "core.guide", "guide");
            var pages = new Dictionary<string, Dictionary<string, object>>(StringComparer.Ordinal);
            foreach (string file in Directory.GetFiles(folder, "*.toml"))
            {
                string text = File.ReadAllText(file);
                int at = text.IndexOf("[[section]]", StringComparison.Ordinal);
                Assert.That(at, Is.GreaterThan(0), file + " has no section");
                pages[Path.GetFileNameWithoutExtension(file)] = TomlLite.Parse(text.Substring(0, at));
            }

            return pages;
        }

        /// <summary>The [[section]] and [[section.figures]] blocks of a page, each as its own keys.</summary>
        static List<(string kind, Dictionary<string, object> keys)> Blocks(string file)
        {
            var blocks = new List<(string, Dictionary<string, object>)>();
            string text = File.ReadAllText(file);
            int at = text.IndexOf("[[section]]", StringComparison.Ordinal);
            string rest = text.Substring(at);
            foreach (string chunk in Regex.Split(rest, @"(?m)^(?=\[\[section(?:\.figures)?\]\]\s*$)").Where(c => c.Trim().Length > 0))
            {
                int eol = chunk.IndexOf('\n');
                string kind = chunk.Substring(0, eol).Trim();
                blocks.Add((kind, TomlLite.Parse(chunk.Substring(eol + 1))));
            }

            return blocks;
        }

        [Test]
        public void TheGuideManifestListsEveryPage()
        {
            string folder = Path.Combine(Packages(), "core.guide");
            Dictionary<string, object> manifest = TomlLite.Parse(File.ReadAllText(Path.Combine(folder, "manifest.toml")));
            Assert.That(manifest["id"], Is.EqualTo("core.guide"));
            string[] listed = StringList(manifest, "guide").ToArray();
            string[] onDisk = Directory.GetFiles(Path.Combine(folder, "guide"), "*.toml").Select(f => "guide/" + Path.GetFileName(f)).ToArray();
            Assert.That(listed, Is.EquivalentTo(onDisk), "the manifest's guide key lists exactly the files");
            Assert.That(listed.Length, Is.InRange(30, 45), "about 35 pages in M14");
        }

        [Test]
        public void EveryPageHasTheKeysOfAPageAndShortText()
        {
            string folder = Path.Combine(Packages(), "core.guide", "guide");
            string glyphs = Path.Combine(Packages(), "core.pictures", "pictures", "glyph");
            foreach (KeyValuePair<string, Dictionary<string, object>> page in GuidePages())
            {
                string id = page.Key;
                Dictionary<string, object> head = page.Value;
                Assert.That(Id.IsMatch(id) && id.Length <= 64, Is.True, id + " is not a good page id");
                Assert.That(head["title"], Is.TypeOf<string>().And.Not.Empty, id);
                Assert.That(((string)head["title"]).Length, Is.LessThan(48), id + ": a title fits a contents row");
                Assert.That(head["summary"], Is.TypeOf<string>().And.Not.Empty, id);
                Assert.That(StringList(head, "keywords").Count(), Is.GreaterThanOrEqualTo(3), id + ": keywords are what search finds it by");
                Assert.That(head.ContainsKey("panels") && head.ContainsKey("related"), Is.True, id);
                Assert.That(Directory.Exists(glyphs) && File.Exists(Path.Combine(glyphs, (string)head["picture"] + ".png")), Is.True, id + ": no glyph named " + head["picture"]);

                List<(string kind, Dictionary<string, object> keys)> blocks = Blocks(Path.Combine(folder, id + ".toml"));
                var sections = blocks.Where(b => b.kind == "[[section]]").ToList();
                Assert.That(sections.Count, Is.InRange(2, 5), id + ": a page is a few short sections");
                int words = 0;
                foreach (var b in blocks)
                {
                    if (b.kind == "[[section]]")
                    {
                        Assert.That(b.keys["title"], Is.TypeOf<string>().And.Not.Empty, id);
                        Assert.That(b.keys["text"], Is.TypeOf<string>().And.Not.Empty, id);
                        Assert.That(((string)b.keys["text"]).Length, Is.LessThan(900), id + ": " + b.keys["title"] + " is too long");
                        words += ((string)b.keys["text"]).Split(' ').Length;
                    }
                    else
                    {
                        Assert.That(b.kind, Is.EqualTo("[[section.figures]]"), id);
                        Assert.That(b.keys["label"], Is.TypeOf<string>().And.Not.Empty, id);
                        Assert.That(b.keys["value"], Is.TypeOf<string>().And.Not.Empty, id);
                    }
                }

                Assert.That(words, Is.LessThan(420), id + ": a page is read in a minute");
            }
        }

        [Test]
        public void LinksRelatedPagesAndPlaceholdersAllResolve()
        {
            string folder = Path.Combine(Packages(), "core.guide", "guide");
            Dictionary<string, Dictionary<string, object>> pages = GuidePages();
            foreach (KeyValuePair<string, Dictionary<string, object>> page in pages)
            {
                foreach (string related in StringList(page.Value, "related"))
                {
                    Assert.That(pages.ContainsKey(related), Is.True, page.Key + " relates to " + related + ", which is no page");
                    Assert.That(related, Is.Not.EqualTo(page.Key), page.Key + " relates to itself");
                }

                foreach (var b in Blocks(Path.Combine(folder, page.Key + ".toml")))
                {
                    foreach (object value in b.keys.Values.OfType<string>())
                    {
                        string s = (string)value;
                        foreach (Match m in Link.Matches(s))
                        {
                            Assert.That(pages.ContainsKey(m.Groups[1].Value), Is.True, page.Key + " links to " + m.Groups[1].Value + ", which is no page");
                        }

                        foreach (Match m in Holder.Matches(s))
                        {
                            Assert.That(m.Groups[1].Value, Is.EqualTo("rule"), page.Key + ": " + m.Value);
                            Assert.That(Placeholders, Has.Member(m.Groups[2].Value), page.Key + ": " + m.Value + " is not a placeholder the game fills");
                        }

                        // Text allows **bold** and [link](page-id), nothing else; no unit written out; plain ASCII.
                        string plain = Regex.Replace(Regex.Replace(s, @"\*\*[^*]+\*\*", string.Empty), @"\[[^\]]+\]\([^)]+\)", string.Empty);
                        Assert.That(plain, Does.Not.Contain("*"), page.Key + ": only **bold** is allowed");
                        Assert.That(plain, Does.Not.Contain("`"), page.Key);
                        Assert.That(WrittenUnit.IsMatch(s), Is.False, page.Key + " writes a unit: " + s);
                        Assert.That(s.All(c => c < 128), Is.True, page.Key + " has a character outside plain ASCII: " + s);
                        Assert.That(s, Does.Not.Contain("  "), page.Key);
                    }
                }
            }
        }

        [Test]
        public void EveryManagerPanelHasAPageAndPagesDoNotShareAPanel()
        {
            Dictionary<string, Dictionary<string, object>> pages = GuidePages();
            var owner = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (KeyValuePair<string, Dictionary<string, object>> page in pages)
            {
                foreach (string panel in StringList(page.Value, "panels"))
                {
                    Assert.That(owner.TryGetValue(panel, out string other), Is.False, panel + " is claimed by " + page.Key + " and " + other);
                    owner[panel] = page.Key;
                }
            }

            foreach (string manager in Managers)
            {
                Assert.That(owner.ContainsKey(manager), Is.True, "no guide page is for the " + manager + " manager");
            }

            // The panels and map modes the lessons and the first-tutorial text lean on.
            foreach (string panel in new[] { "city.options", "city.problems", "city.repairs", "city.tourism", "people", "inspect", "weather.forecast", "next-goals", "power", "water" })
            {
                Assert.That(owner.ContainsKey(panel), Is.True, "no guide page is for " + panel);
            }
        }

        [Test]
        public void ThePagesNameWhatTheyAreAboutInTheirOwnWords()
        {
            // The guide is for players: no developer's names in the text (they belong in the comments).
            string folder = Path.Combine(Packages(), "core.guide", "guide");
            var banned = new[] { "Command", "ECS", "HudPanel", "PanelFrame", "TOML", ".cs", "toml", "Lua", "lua" };
            foreach (string file in Directory.GetFiles(folder, "*.toml"))
            {
                string id = Path.GetFileNameWithoutExtension(file);
                foreach (var b in Blocks(file))
                {
                    foreach (string s in b.keys.Values.OfType<string>())
                    {
                        foreach (string word in banned)
                        {
                            Assert.That(s, Does.Not.Contain(word), id + " uses the developer's word '" + word + "'");
                        }
                    }
                }
            }
        }
    }
}
