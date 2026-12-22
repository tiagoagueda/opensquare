using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using OpenSquare.Core.Guide;
using OpenSquare.Core.Modding;
using OpenSquare.Core.Setup;
using OpenSquare.UI;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The game guide (issue #673, docs/GUIDE.md): the page format and its limits, arrays of tables in
    /// the TOML reader, the markup and the ruleset placeholders, back and forward, the search, and that every
    /// manager panel asks for its "?" and has a page. Unity-free.
    /// </summary>
    public class GuideTests
    {
        const string Manifest = "id = \"tiago.guide\"\nversion = \"1.0.0\"\nguide = [\"guide/budget.toml\", \"guide/loans.toml\"]\n";

        const string Budget =
            "title = \"The budget\"\nsummary = \"Where the money comes from.\"\nkeywords = [\"tax\", \"money\"]\n" +
            "panels = [\"economy.budget\", \"tax\"]\nrelated = [\"loans\"]\npicture = \"coins\"\norder = 5\n\n" +
            "[[section]]\ntitle = \"Taxes\"\ntext = \"Taxes are set by {rule:tax_approver}.\\nSee [loans](loans) and **save**.\"\n\n" +
            "[[section.figures]]\nlabel = \"Debt limit\"\nvalue = \"{rule:debt_limit}\"\n\n" +
            "[[section.figures]]\nlabel = \"Term\"\nvalue = \"4 years\"\n\n" +
            "[[section]]\ntext = \"Second.\"\n";

        const string Loans = "title = \"Loans\"\nsummary = \"Borrowing.\"\nkeywords = \"debt\"\n";

        static GuideCatalog Catalog(string budget = Budget, string loans = Loans, List<string> errors = null, string manifest = Manifest)
        {
            using ModPackage package = ModPackage.FromMemory(manifest, new Dictionary<string, string>
            {
                ["guide/budget.toml"] = budget,
                ["guide/loans.toml"] = loans,
            });
            return GuideCatalog.Build(new[] { package }, errors ?? new List<string>());
        }

        // ---------- The TOML reader ----------

        [Test]
        public void ArraysOfTablesReadInOrderWithTheirChildren()
        {
            Dictionary<string, object> toml = TomlLite.Parse(
                "name = \"x\"\n[[a]]\nv = 1\n[[a.kids]]\nk = \"p\"\n[[a.kids]]\nk = \"q\"\n[[a]]\nv = 2\n[[a.kids]]\nk = \"r\"\n");
            var a = (List<object>)toml["a"];
            Assert.That(a.Count, Is.EqualTo(2));
            var first = (Dictionary<string, object>)a[0];
            Assert.That(first["v"], Is.EqualTo(1L));
            var kids = (List<object>)first["kids"];
            Assert.That(kids.Select(k => ((Dictionary<string, object>)k)["k"]), Is.EqualTo(new object[] { "p", "q" }));
            Assert.That(((List<object>)((Dictionary<string, object>)a[1])["kids"]).Count, Is.EqualTo(1));
        }

        [Test]
        public void AChildArrayOfTablesNeedsItsParentAndAnArrayCannotBeATable()
        {
            Assert.Throws<TomlLite.ParseException>(() => TomlLite.Parse("[[a.kids]]\nk = 1\n"));
            Assert.Throws<TomlLite.ParseException>(() => TomlLite.Parse("[a]\nx = 1\n[[a]]\ny = 2\n"));
            Assert.Throws<TomlLite.ParseException>(() => TomlLite.Parse("[[a]]\nx = 1\n[a]\ny = 2\n"));
            Assert.Throws<TomlLite.ParseException>(() => TomlLite.Parse("a = 1\n[[a]]\nx = 1\n"));
            Assert.Throws<TomlLite.ParseException>(() => TomlLite.Parse("[[a]\nx = 1\n"));
            Assert.Throws<TomlLite.ParseException>(() => TomlLite.Parse("[[a.b.c]]\n"));
        }

        [Test]
        public void ATableWithAChildTableStillWorksForArrays()
        {
            Dictionary<string, object> toml = TomlLite.Parse("[a]\nx = 1\n[[a.kids]]\nk = 1\n");
            var a = (Dictionary<string, object>)toml["a"];
            Assert.That(((List<object>)a["kids"]).Count, Is.EqualTo(1));
        }

        // ---------- Pages ----------

        [Test]
        public void APageFileReadsItsKeysSectionsAndFigures()
        {
            var errors = new List<string>();
            GuideCatalog catalog = Catalog(errors: errors);
            Assert.That(errors, Is.Empty, string.Join("\n", errors));
            GuidePage page = catalog.Find("tiago.guide/budget");
            Assert.That(page, Is.Not.Null);
            Assert.That(page.Id, Is.EqualTo("budget"));
            Assert.That(page.Title, Is.EqualTo("The budget"));
            Assert.That(page.Summary, Is.EqualTo("Where the money comes from."));
            Assert.That(page.Keywords, Is.EqualTo(new[] { "tax", "money" }));
            Assert.That(page.Panels, Is.EqualTo(new[] { "economy.budget", "tax" }));
            Assert.That(page.Related, Is.EqualTo(new[] { "loans" }));
            Assert.That(page.Picture, Is.EqualTo("coins"));
            Assert.That(page.Order, Is.EqualTo(5));
            Assert.That(page.Sections.Count, Is.EqualTo(2));
            Assert.That(page.Sections[0].Title, Is.EqualTo("Taxes"));
            Assert.That(page.Sections[0].Figures.Select(f => f.Label + "=" + f.Value), Is.EqualTo(new[] { "Debt limit={rule:debt_limit}", "Term=4 years" }));
            Assert.That(page.Sections[1].Title, Is.Empty);
            Assert.That(page.Sections[1].Figures, Is.Empty);

            GuidePage loans = catalog.Find("loans");
            Assert.That(loans.Keywords, Is.EqualTo(new[] { "debt" }), "a single string is a list of one");
            Assert.That(loans.Picture, Is.EqualTo(GuidePage.DefaultPicture));
            Assert.That(loans.Order, Is.EqualTo(100));
            Assert.That(catalog.All.Select(p => p.Id), Is.EqualTo(new[] { "budget", "loans" }), "lower order first");
        }

        [TestCase("summary = \"No title.\"\n", "needs a \"title\"")]
        [TestCase("title = 3\n", "\"title\" must be a string")]
        [TestCase("title = \"T\"\n", "has no text")]
        [TestCase("title = \"T\"\nsummary = \"S\"\norder = \"x\"\n", "\"order\" must be a whole number")]
        [TestCase("title = \"T\"\nkeywords = [1, 2]\nsummary = \"S\"\n", "\"keywords\" must be a string or a list of strings")]
        [TestCase("title = \"T\"\nsection = 3\n", "write each section as [[section]]")]
        [TestCase("title = \"T\"\n[[section]]\ntitle = \"only a title\"\n", "needs a \"text\" or figures")]
        [TestCase("title = \"T\"\n[[section]]\ntext = \"x\"\n[[section.figures]]\nlabel = \"L\"\n", "a figure needs a \"value\"")]
        [TestCase("title = \"T\"\n[[section]]\ntext = \"x\"\n[[section.figures]]\nvalue = \"V\"\n", "a figure needs a \"label\"")]
        [TestCase("title = \"T\"\nsummary = \"S\n", "unterminated string")]
        public void ABrokenPageIsReportedAndLeftOut(string file, string reason)
        {
            var errors = new List<string>();
            GuideCatalog catalog = Catalog(budget: file, errors: errors);
            Assert.That(catalog.Find("budget"), Is.Null);
            Assert.That(catalog.Find("loans"), Is.Not.Null, "the other page still loads");
            Assert.That(errors.Any(e => e.Contains("tiago.guide") && e.Contains("budget.toml") && e.Contains(reason)), Is.True, string.Join("\n", errors));
        }

        [Test]
        public void APageFileTooBigIsRefused()
        {
            string longText = new string('x', GuidePage.MaxTextLength + 1);
            Assert.Throws<ModException>(() => GuidePage.ParseFile("p", "guide/a.toml", "title = \"T\"\nsummary = \"" + longText + "\"\n"));
            Assert.Throws<ModException>(() => GuidePage.ParseFile("p", "guide/a.toml", "title = \"" + new string('t', GuidePage.MaxTitleLength + 1) + "\"\nsummary = \"S\"\n"));

            var many = new System.Text.StringBuilder("title = \"T\"\n");
            for (int i = 0; i <= GuidePage.MaxSections; i++) many.Append("[[section]]\ntext = \"x\"\n");
            Assert.Throws<ModException>(() => GuidePage.ParseFile("p", "guide/a.toml", many.ToString()));

            var figures = new System.Text.StringBuilder("title = \"T\"\n[[section]]\ntext = \"x\"\n");
            for (int i = 0; i <= GuidePage.MaxFigures; i++) figures.Append("[[section.figures]]\nlabel = \"a\"\nvalue = \"b\"\n");
            Assert.Throws<ModException>(() => GuidePage.ParseFile("p", "guide/a.toml", figures.ToString()));

            var list = new System.Text.StringBuilder("title = \"T\"\nsummary = \"S\"\nkeywords = [");
            for (int i = 0; i <= GuidePage.MaxList; i++) list.Append("\"k\",");
            list.Append("]\n");
            Assert.Throws<ModException>(() => GuidePage.ParseFile("p", "guide/a.toml", list.ToString()));
        }

        [TestCase("guide/Budget.toml")]
        [TestCase("guide/two words.toml")]
        [TestCase("guide/-x.toml")]
        public void AFileNameThatIsNoSafeIdIsRefused(string path)
        {
            Assert.Throws<ModException>(() => GuidePage.ParseFile("p", path, "title = \"T\"\nsummary = \"S\"\n"));
        }

        [Test]
        public void APageListedButMissingIsReported()
        {
            using ModPackage package = ModPackage.FromMemory(Manifest, new Dictionary<string, string> { ["guide/loans.toml"] = Loans });
            var errors = new List<string>();
            GuideCatalog catalog = GuideCatalog.Build(new[] { package }, errors);
            Assert.That(catalog.Count, Is.EqualTo(1));
            Assert.That(errors.Any(e => e.Contains("guide/budget.toml") && e.Contains("not in the package")), Is.True);
        }

        [Test]
        public void TwoPagesWithTheSameIdKeepTheFirst()
        {
            using ModPackage package = ModPackage.FromMemory(
                "id = \"tiago.guide\"\nversion = \"1.0.0\"\nguide = [\"guide/loans.toml\", \"other/loans.toml\"]\n",
                new Dictionary<string, string> { ["guide/loans.toml"] = Loans, ["other/loans.toml"] = Loans.Replace("Loans", "Other") });
            var errors = new List<string>();
            GuideCatalog catalog = GuideCatalog.Build(new[] { package }, errors);
            Assert.That(catalog.Count, Is.EqualTo(1));
            Assert.That(catalog.Find("loans").Title, Is.EqualTo("Loans"));
            Assert.That(errors.Any(e => e.Contains("defined twice")), Is.True);
        }

        [Test]
        public void APanelFindsItsPageByPanelsThenById()
        {
            GuideCatalog catalog = Catalog();
            Assert.That(catalog.ForPanel("economy.budget").Id, Is.EqualTo("budget"));
            Assert.That(catalog.ForPanel("tax").Id, Is.EqualTo("budget"), "a map mode's legend");
            Assert.That(catalog.ForPanel("loans").Id, Is.EqualTo("loans"), "a panel whose id is a page's id");
            Assert.That(catalog.ForPanel("politics"), Is.Null);
            Assert.That(catalog.ForPanel(null), Is.Null);
            Assert.That(catalog.ForPanel(string.Empty), Is.Null);
            Assert.That(GuideCatalog.Empty.ForPanel("economy.budget"), Is.Null);
        }

        [Test]
        public void ALinkToAPageThatIsNotThereIsReportedAndUnknownPlaceholdersToo()
        {
            var errors = new List<string>();
            string page = "title = \"T\"\nrelated = [\"nowhere\"]\n[[section]]\ntext = \"See [x](missing) and {rule:made_up} and {rule:tax_approver}.\"\n";
            GuideCatalog catalog = Catalog(budget: page, errors: errors);
            Assert.That(catalog.Find("budget"), Is.Not.Null, "the page still loads");
            Assert.That(errors.Any(e => e.Contains("related page 'nowhere'")), Is.True, string.Join("\n", errors));
            Assert.That(errors.Any(e => e.Contains("links to page 'missing'")), Is.True);
            Assert.That(errors.Any(e => e.Contains("{rule:made_up}")), Is.True);
            Assert.That(errors.Any(e => e.Contains("{rule:tax_approver}")), Is.False, "a known placeholder is fine");
        }

        [Test]
        public void TheManifestListsGuidePagesAndKeepsThemInOrder()
        {
            ModManifest manifest = ModManifest.Parse(Manifest);
            Assert.That(manifest.Guide, Is.EqualTo(new[] { "guide/budget.toml", "guide/loans.toml" }));
            Assert.That(ModManifest.Parse("id = \"a.b\"\nversion = \"1.0.0\"\n").Guide, Is.Empty);
        }

        // ---------- Markup and placeholders ----------

        [Test]
        public void TextSplitsIntoParagraphsBoldAndLinks()
        {
            Assert.That(GuideText.Paragraphs("One.\n\n  Two.  \n"), Is.EqualTo(new[] { "One.", "Two." }));
            Assert.That(GuideText.Paragraphs(null), Is.Empty);

            List<GuideSpan> spans = GuideText.Spans("A **bold** word, see [the loans](loans).");
            Assert.That(spans.Select(s => s.Text), Is.EqualTo(new[] { "A ", "bold", " word, see ", "the loans", "." }));
            Assert.That(spans.Select(s => s.Bold), Is.EqualTo(new[] { false, true, false, false, false }));
            Assert.That(spans.Select(s => s.Link), Is.EqualTo(new string[] { null, null, null, "loans", null }));
        }

        [TestCase("<b>no tags</b> here", "<b>no tags</b> here")]
        [TestCase("<a href=\"http://x\">go</a>", "<a href=\"http://x\">go</a>")]
        [TestCase("[x](http://evil.example/)", "[x](http://evil.example/)")]
        [TestCase("[x](javascript:alert(1))", "[x](javascript:alert(1))")]
        [TestCase("[x] (loans)", "[x] (loans)")]
        [TestCase("an **unclosed bold", "an **unclosed bold")]
        [TestCase("empty **** bold", "empty **** bold")]
        [TestCase("[](loans) and [x]()", "[](loans) and [x]()")]
        public void MarkupThatIsNotOneOfTheTwoStaysAsWritten(string text, string shown)
        {
            List<GuideSpan> spans = GuideText.Spans(text);
            Assert.That(string.Concat(spans.Select(s => s.Text)), Is.EqualTo(shown));
            Assert.That(spans.All(s => s.Link == null), Is.True, "no link was made");
            Assert.That(spans.All(s => !s.Bold), Is.True);
        }

        [Test]
        public void PlainTextDropsTheMarkup()
        {
            Assert.That(GuideText.Plain("A **bold** [link](loans).\nNext."), Is.EqualTo("A bold link. Next."));
        }

        [Test]
        public void PlaceholdersAreFilledFromTheRulesetAndUnknownOnesStay()
        {
            var rules = new TipRuleset { Name = "Test rules", ElectionTermYears = 5, TaxNeedsAssembly = true, StateOwnsHeavyRail = true, DebtMultipleMilli = 1500 };
            GuideFacts facts = GuideFacts.From(rules);
            Assert.That(facts.Resolve("Every {rule:election_term}, taxes by {rule:tax_approver}."), Is.EqualTo("Every 5 years, taxes by the assembly's vote."));
            Assert.That(facts.Resolve("{rule:debt_limit} / {rule:heavy_rail_owner} / {rule:power_grid_owner} / {rule:ruleset_name}"),
                Is.EqualTo("1.5 times a year's revenue / the state / the city / Test rules"));
            Assert.That(facts.Resolve("{rule:made_up} and {rule:tax_approver"), Is.EqualTo("{rule:made_up} and {rule:tax_approver"));
            Assert.That(facts.Resolve("{0} stays, {rule:} too"), Is.EqualTo("{0} stays, {rule:} too"));
            Assert.That(facts.Resolve(null), Is.Null);

            var other = new TipRuleset { ElectionTermYears = 0, TaxNeedsAssembly = false, DebtMultipleMilli = 0 };
            GuideFacts facts2 = GuideFacts.From(other);
            Assert.That(facts2.Resolve("{rule:election_term}; {rule:debt_limit}; {rule:tax_approver}"), Is.EqualTo("no fixed term; no limit; the mayor"));
        }

        [Test]
        public void WithNoRulesetAPlaceholderStillReadsAsWords()
        {
            string shown = GuideFacts.From(null).Resolve("Taxes: {rule:tax_approver}.");
            Assert.That(shown, Does.Not.Contain("{"));
            Assert.That(shown, Does.Contain("ruleset"));
        }

        [Test]
        public void EveryPlaceholderNameHasAValueAndTheListIsFixed()
        {
            Assert.That(GuideFacts.Names, Is.EqualTo(new[] { "election_term", "debt_limit", "tax_approver", "heavy_rail_owner", "power_grid_owner", "ruleset_name" }));
            GuideFacts facts = GuideFacts.From(new TipRuleset());
            foreach (string name in GuideFacts.Names) Assert.That(facts.Value(name), Is.Not.Null, name);
            Assert.That(facts.Value("made_up"), Is.Null);
            Assert.That(GuideFacts.Unknown("{rule:a} {rule:tax_approver} {rule:b}"), Is.EqualTo(new[] { "a", "b" }));
            Assert.That(GuideFacts.Unknown("plain"), Is.Empty);
        }

        // ---------- Back and forward ----------

        [Test]
        public void HistoryGoesBackAndForwardAndDropsWhatWasAhead()
        {
            var history = new GuideHistory();
            Assert.That(history.Current, Is.Null);
            Assert.That(history.CanGoBack, Is.False);
            Assert.That(history.Back(), Is.False);

            history.Open(null);
            history.Open("a");
            history.Open("a");
            history.Open("b");
            Assert.That(history.Count, Is.EqualTo(3), "opening the page showing changes nothing");
            Assert.That(history.Current, Is.EqualTo("b"));
            Assert.That(history.Back(), Is.True);
            Assert.That(history.Current, Is.EqualTo("a"));
            Assert.That(history.CanGoForward, Is.True);
            history.Open("c");
            Assert.That(history.CanGoForward, Is.False, "b was ahead and is gone");
            Assert.That(history.Back(), Is.True);
            Assert.That(history.Current, Is.EqualTo("a"));
            Assert.That(history.Back(), Is.True);
            Assert.That(history.Current, Is.Null, "the contents");
            Assert.That(history.CanGoBack, Is.False);
            Assert.That(history.Forward(), Is.True);
            Assert.That(history.Current, Is.EqualTo("a"));
        }

        [Test]
        public void HistoryForgetsTheOldestPastItsLimit()
        {
            var history = new GuideHistory();
            for (int i = 0; i < GuideHistory.Limit + 10; i++) history.Open("p" + i);
            Assert.That(history.Count, Is.EqualTo(GuideHistory.Limit));
            Assert.That(history.Current, Is.EqualTo("p" + (GuideHistory.Limit + 9)));
            int back = 0;
            while (history.Back()) back++;
            Assert.That(back, Is.EqualTo(GuideHistory.Limit - 1));
        }

        // ---------- Search ----------

        static string Show(GuidePage page, string english) => english;

        static GuideCatalog Pages()
        {
            using ModPackage package = ModPackage.FromMemory(
                "id = \"tiago.guide\"\nversion = \"1.0.0\"\nguide = [\"guide/budget.toml\", \"guide/loans.toml\", \"guide/lamps.toml\"]\n",
                new Dictionary<string, string>
                {
                    ["guide/budget.toml"] = Budget,
                    ["guide/loans.toml"] = Loans + "[[section]]\ntext = \"A loan is repaid with **interest** over many months.\"\n",
                    ["guide/lamps.toml"] = "title = \"Street lamps\"\nsummary = \"Light the streets.\"\nkeywords = [\"lighting\"]\n[[section]]\ntext = \"Lamps burn at night.\"\n",
                });
            return GuideCatalog.Build(new[] { package }, new List<string>());
        }

        [Test]
        public void TheSearchFindsAPageByTitleKeywordAndText()
        {
            GuideCatalog catalog = Pages();
            Assert.That(GuideSearch.Find(catalog.All, "street lamps", 10, Show).Select(p => p.Id), Is.EqualTo(new[] { "lamps" }));
            Assert.That(GuideSearch.Find(catalog.All, "lighting", 10, Show).Select(p => p.Id), Is.EqualTo(new[] { "lamps" }), "a keyword");
            Assert.That(GuideSearch.Find(catalog.All, "interest", 10, Show).Select(p => p.Id), Is.EqualTo(new[] { "loans" }), "words in the text");
            Assert.That(GuideSearch.Find(catalog.All, "debt limit", 10, Show).Select(p => p.Id), Is.EqualTo(new[] { "budget" }), "a figure's label");
            Assert.That(GuideSearch.Find(catalog.All, "LAMPS night", 10, Show).Select(p => p.Id), Is.EqualTo(new[] { "lamps" }), "case does not matter, every word must be found");
            Assert.That(GuideSearch.Find(catalog.All, "lamps interest", 10, Show), Is.Empty);
            Assert.That(GuideSearch.Find(catalog.All, "   ", 10, Show), Is.Empty);
            Assert.That(GuideSearch.Find(catalog.All, "", 10, Show), Is.Empty);
            Assert.That(GuideSearch.Find(catalog.All, "zzzz", 10, Show), Is.Empty);
        }

        [Test]
        public void ATitleMatchComesBeforeAMentionInTheText()
        {
            GuideCatalog catalog = Pages();
            // "loan" is the title of loans, and appears in budget's related and loans' text only.
            Assert.That(GuideSearch.Find(catalog.All, "loan", 10, Show).First().Id, Is.EqualTo("loans"));
            Assert.That(GuideSearch.Find(catalog.All, "loan", 1, Show).Count, Is.EqualTo(1), "the limit");
        }

        [Test]
        public void TheSearchFindsBothTheTranslatedAndTheEnglishWords()
        {
            GuideCatalog catalog = Pages();
            string Translate(GuidePage page, string english) => english == "Street lamps" ? "Candeeiros de rua" : english == "Light the streets." ? "Ilumine as ruas." : english;
            Assert.That(GuideSearch.Find(catalog.All, "candeeiros", 10, Translate).Select(p => p.Id), Is.EqualTo(new[] { "lamps" }), "the player's language");
            Assert.That(GuideSearch.Find(catalog.All, "street", 10, Translate).Select(p => p.Id), Is.EqualTo(new[] { "lamps" }), "English too");
            Assert.That(GuideSearch.Find(catalog.All, "ilumine", 10, Translate).Select(p => p.Id), Is.EqualTo(new[] { "lamps" }), "its summary translated");
            Assert.That(GuideSearch.Find(catalog.All, "ruas", 10, Translate).Select(p => p.Id), Is.EqualTo(new[] { "lamps" }));
        }

        [Test]
        public void TheSearchIgnoresAccents()
        {
            using ModPackage package = ModPackage.FromMemory("id = \"a.b\"\nversion = \"1.0.0\"\nguide = [\"guide/x.toml\"]\n",
                new Dictionary<string, string> { ["guide/x.toml"] = "title = \"Elei\u00e7\u00f5es\"\nsummary = \"S\"\n" });
            GuideCatalog catalog = GuideCatalog.Build(new[] { package }, new List<string>());
            Assert.That(GuideSearch.Find(catalog.All, "eleicoes", 10, Show).Count, Is.EqualTo(1));
        }

        [Test]
        public void TheToolSearchFindsAPageByTitleKeywordAndSummaryButNotItsText()
        {
            GuideCatalog catalog = Pages();
            GuidePage lamps = catalog.Find("lamps");
            var entries = catalog.All.Select(p => GuideSearch.ToolSearchEntry(p, p.Title, "Guide")).ToList();
            Assert.That(entries.All(e => e.Kind == HudSearchKind.Guide && e.Group == "Guide" && e.Choosable), Is.True);
            Assert.That(HudSearch.Find(entries, "street lamps", 5).Select(e => e.Target), Is.EqualTo(new object[] { lamps }));
            Assert.That(HudSearch.Find(entries, "lighting", 5).Select(e => e.Target), Is.EqualTo(new object[] { lamps }), "a keyword");
            Assert.That(HudSearch.Find(entries, "light the streets", 5).Select(e => e.Target), Is.EqualTo(new object[] { lamps }), "the summary");
            Assert.That(HudSearch.Find(entries, "burn", 5), Is.Empty, "a word of a section's text is the guide's own search");
        }

        // ---------- The panels ----------

        static string UiFolder() =>
            Path.GetFullPath(Path.Combine(BasePackDatesTests.PackagesFolder(), "..", "..", "OpenSquare", "UI"));

        /// <summary>Manager panels with no page of their own in the guide: chat and the players list, short-lived reports, and generic hosts.</summary>
        static readonly HashSet<string> NoPage = new HashSet<string>
        {
            "ChatHud.cs", "ViewpointsPanel.cs", "CityMarkers.cs", "MultiplayerPlayersHud.cs", "SinceLastPlayedPanel.cs", "YearInReviewPanel.cs", "ScenarioEditorPanel.cs", "PluginPanelsHud.cs",
        };

        /// <summary>The text of constant <paramref name="name"/>: in <paramref name="source"/> first, following one that names another (<c>ManagerRail.Emergency</c>) through <paramref name="all"/>.</summary>
        static string ConstantText(string source, string name, string all)
        {
            for (int hops = 0; hops < 4 && name != null; hops++)
            {
                Match constant = Regex.Match(source, @"const string " + name + @" = (?:""(?<text>[^""]+)""|(?<other>[\w.]+));");
                if (!constant.Success) constant = Regex.Match(all, @"const string " + name + @" = (?:""(?<text>[^""]+)""|(?<other>[\w.]+));");
                if (!constant.Success) return null;
                if (constant.Groups["text"].Success) return constant.Groups["text"].Value;
                string other = constant.Groups["other"].Value;
                name = other.Substring(other.LastIndexOf('.') + 1);
            }

            return null;
        }

        /// <summary>The ids of the frames a UI source file opens in the Manage slot, by file name.</summary>
        static Dictionary<string, List<string>> ManagerFrames()
        {
            var found = new Dictionary<string, List<string>>();
            string all = string.Concat(Directory.GetFiles(UiFolder(), "*.cs", SearchOption.AllDirectories).Select(File.ReadAllText));
            foreach (string file in Directory.GetFiles(UiFolder(), "*.cs", SearchOption.AllDirectories))
            {
                string source = File.ReadAllText(file);
                foreach (Match frame in Regex.Matches(source, @"^(?!\s*///).*?new PanelFrame\(\s*(?<id>""[^""]+""|\w+)\s*,\s*HudSlot\.Manage", RegexOptions.Multiline))
                {
                    string id = frame.Groups["id"].Value;
                    if (id.StartsWith("\""))
                    {
                        id = id.Trim('"');
                    }
                    else
                    {
                        id = ConstantText(source, id, all);
                        Assert.That(id, Is.Not.Null, Path.GetFileName(file) + ": cannot find the id");
                    }

                    if (!found.TryGetValue(Path.GetFileName(file), out List<string> ids)) found[Path.GetFileName(file)] = ids = new List<string>();
                    ids.Add(id);
                }
            }

            Assert.That(found.Count, Is.GreaterThan(15), "the manager panels' sources");
            return found;
        }

        [Test]
        public void EveryManagerPanelAsksForItsHelpButton()
        {
            var missing = new List<string>();
            foreach (KeyValuePair<string, List<string>> file in ManagerFrames())
            {
                if (NoPage.Contains(file.Key)) continue;
                string source = File.ReadAllText(Directory.GetFiles(UiFolder(), file.Key, SearchOption.AllDirectories).Single());
                int calls = Regex.Matches(source, @"\.SetHelp\(").Count;
                if (calls < file.Value.Count) missing.Add(file.Key + " (" + string.Join(", ", file.Value) + ")");
            }

            Assert.That(missing, Is.Empty, "a manager panel needs frame.SetHelp() (docs/GUIDE.md): " + string.Join("; ", missing));
        }

        [Test]
        public void EveryMapLegendOffersItsHelpButton()
        {
            string legend = File.ReadAllText(Path.Combine(UiFolder(), "Hud", "MapLegend.cs"));
            Assert.That(legend, Does.Contain("IconKind.Help"));
            Assert.That(legend, Does.Contain("string helpPage = lens;"));
        }

        /// <summary>The game's own pages (<c>core.guide</c>), once the writers' package is there; null before.</summary>
        static GuideCatalog ShippedGuide(List<string> errors)
        {
            string folder = Path.Combine(BasePackDatesTests.PackagesFolder(), "core.guide");
            if (!File.Exists(Path.Combine(folder, ModManifest.FileName))) return null;
            using ModPackage package = ModPackage.Open(folder);
            return GuideCatalog.Build(new[] { package }, errors);
        }

        // A broken checkout must fail on CI, not skip quietly (#1041).
        static void IgnoreUnlessCi(string reason)
        {
            if (System.Environment.GetEnvironmentVariable("CI") != null) Assert.Fail(reason);
            Assert.Ignore(reason);
        }

        [Test]
        public void EveryShippedPageIsWellFormedAndItsLinksAndPlaceholdersResolve()
        {
            var errors = new List<string>();
            GuideCatalog catalog = ShippedGuide(errors);
            if (catalog == null) IgnoreUnlessCi("core.guide is not in this checkout yet");
            Assert.That(errors, Is.Empty, string.Join("\n", errors));
            Assert.That(catalog.Count, Is.GreaterThan(0));
            foreach (GuidePage page in catalog.All)
            {
                Assert.That(page.Texts().SelectMany(GuideFacts.Unknown), Is.Empty, page.Id);
            }
        }

        [Test]
        public void EveryManagerPanelHasAGuidePage()
        {
            GuideCatalog catalog = ShippedGuide(new List<string>());
            if (catalog == null || catalog.Count == 0) IgnoreUnlessCi("core.guide has no pages in this checkout yet");
            var missing = new List<string>();
            foreach (KeyValuePair<string, List<string>> file in ManagerFrames())
            {
                if (NoPage.Contains(file.Key)) continue;
                foreach (string id in file.Value)
                {
                    // The treasury and the district comparison ask for their parent's page (SetHelp("economy.budget") and so on).
                    string asked = id == "economy.treasury" ? "economy.budget" : id == "district_compare" ? "districts.compare" : id;
                    if (catalog.ForPanel(asked) == null) missing.Add(id);
                }
            }

            Assert.That(missing, Is.Empty, "no guide page lists these panels (panels = [...]): " + string.Join(", ", missing));
        }
    }
}
