using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using OpenSquare.Core.Modding;

namespace OpenSquare.Core.Guide
{
    /// <summary>One figure of a page's small table: a label and a value ("A building connects", "12 hours").</summary>
    public sealed class GuideFigure
    {
        public string Label { get; internal set; }

        public string Value { get; internal set; }
    }

    /// <summary>One section of a page: a heading (may be empty), short paragraphs and the figures that matter.</summary>
    public sealed class GuideSection
    {
        public string Title { get; internal set; } = string.Empty;

        /// <summary>English; paragraphs are separated by a line break. <c>**bold**</c> and <c>[link](page-id)</c> only.</summary>
        public string Text { get; internal set; } = string.Empty;

        public IReadOnlyList<GuideFigure> Figures { get; internal set; } = Array.Empty<GuideFigure>();
    }

    /// <summary>
    /// A page of the game guide (issue #673, docs/GUIDE.md), read from a package. A
    /// package lists its page files in its manifest
    /// (<c>guide = ["guide/budget.toml"]</c>); each file is one page, its id the file
    /// name without <c>.toml</c>:
    /// <code>
    /// title = "The budget"
    /// summary = "Where the money comes from and goes."
    /// keywords = ["tax", "loan", "money"]
    /// panels = ["economy.budget"]
    /// related = ["loans"]
    /// picture = "coins"
    ///
    /// [[section]]
    /// title = "Taxes"
    /// text = "Taxes are set by {rule:tax_approver}.\nSee [loans](loans)."
    ///
    /// [[section.figures]]
    /// label = "Debt limit"
    /// value = "{rule:debt_limit}"
    /// </code>
    /// Keys this version does not know are ignored.
    /// </summary>
    public sealed class GuidePage
    {
        public const string DefaultPicture = "book-open";

        /// <summary>Limits that keep a hostile or careless file from filling the panel.</summary>
        public const int MaxSections = 40, MaxFigures = 40, MaxTextLength = 6000, MaxTitleLength = 120, MaxList = 64;

        static readonly Regex s_LocalId = new Regex("^[a-z0-9][a-z0-9_-]*$", RegexOptions.CultureInvariant);

        public string PackageId { get; private set; }

        /// <summary>Id within the package: the file name without .toml. Links name it.</summary>
        public string Id { get; private set; }

        /// <summary>"package/id".</summary>
        public string FullId => PackageId + "/" + Id;

        /// <summary>English; translated through the package's own language files.</summary>
        public string Title { get; private set; }

        public string Summary { get; private set; } = string.Empty;

        /// <summary>Extra words the search finds the page by (English).</summary>
        public IReadOnlyList<string> Keywords { get; private set; } = Array.Empty<string>();

        /// <summary>
        /// HUD panel ids this page explains (<c>economy.budget</c>), where the panel's "?" opens it; a
        /// map mode's legend asks by its lens id (<c>power</c>). Empty for a page of a mechanic.
        /// </summary>
        public IReadOnlyList<string> Panels { get; private set; } = Array.Empty<string>();

        /// <summary>Ids of pages to read next, shown at the foot.</summary>
        public IReadOnlyList<string> Related { get; private set; } = Array.Empty<string>();

        /// <summary>A glyph name (a Lucide or game icon); an open book otherwise.</summary>
        public string Picture { get; private set; } = DefaultPicture;

        /// <summary>Where it sits in the contents (lower first); 100 when not given.</summary>
        public long Order { get; private set; } = 100;

        public IReadOnlyList<GuideSection> Sections { get; private set; } = Array.Empty<GuideSection>();

        GuidePage()
        {
        }

        public override string ToString() => FullId;

        /// <summary>The page's id for a file path: its name without folders or .toml.</summary>
        public static string IdOf(string path)
        {
            string name = (path ?? string.Empty).Replace('\\', '/');
            int slash = name.LastIndexOf('/');
            if (slash >= 0) name = name.Substring(slash + 1);
            return name.EndsWith(".toml", StringComparison.OrdinalIgnoreCase) ? name.Substring(0, name.Length - 5) : name;
        }

        /// <summary>Every English text of the page, to search and to check.</summary>
        public IEnumerable<string> Texts()
        {
            yield return Title;
            yield return Summary;
            foreach (string k in Keywords) yield return k;
            foreach (GuideSection s in Sections)
            {
                yield return s.Title;
                yield return s.Text;
                foreach (GuideFigure f in s.Figures)
                {
                    yield return f.Label;
                    yield return f.Value;
                }
            }
        }

        /// <summary>Reads one page file. Throws <see cref="ModException"/> naming the file when something is wrong.</summary>
        public static GuidePage ParseFile(string packageId, string path, string tomlText)
        {
            Dictionary<string, object> toml;
            try
            {
                toml = TomlLite.Parse(tomlText);
            }
            catch (TomlLite.ParseException e)
            {
                throw new ModException($"{packageId}: {path}: {e.Message}");
            }

            string where = $"{packageId}: {path}";
            string id = IdOf(path);
            if (!s_LocalId.IsMatch(id) || id.Length > 64)
            {
                throw new ModException($"{where}: the file name must be lower-case letters, digits, '-' and '_', such as \"budget.toml\"");
            }

            var page = new GuidePage { PackageId = packageId, Id = id };
            page.Title = Text(toml, "title", where, MaxTitleLength) ?? throw new ModException($"{where}: needs a \"title\"");
            page.Summary = Text(toml, "summary", where, MaxTextLength) ?? string.Empty;
            page.Picture = Text(toml, "picture", where, MaxTitleLength) ?? DefaultPicture;
            page.Keywords = Strings(toml, "keywords", where);
            page.Panels = Strings(toml, "panels", where);
            page.Related = Strings(toml, "related", where);
            if (toml.TryGetValue("order", out object order))
            {
                page.Order = order is long l ? l : throw new ModException($"{where}: \"order\" must be a whole number");
            }

            var sections = new List<GuideSection>();
            if (toml.TryGetValue("section", out object raw))
            {
                if (!(raw is List<object> list) || list.Any(x => !(x is Dictionary<string, object>)))
                {
                    throw new ModException($"{where}: write each section as [[section]]");
                }

                if (list.Count > MaxSections)
                {
                    throw new ModException($"{where}: has {list.Count} sections; the most is {MaxSections}");
                }

                for (int i = 0; i < list.Count; i++) sections.Add(ParseSection($"{where}: section {i + 1}", (Dictionary<string, object>)list[i]));
            }

            if (sections.Count == 0 && page.Summary.Length == 0)
            {
                throw new ModException($"{where}: has no text; add a \"summary\" or a [[section]] with a \"text\"");
            }

            page.Sections = sections;
            return page;
        }

        static GuideSection ParseSection(string where, Dictionary<string, object> table)
        {
            var section = new GuideSection
            {
                Title = Text(table, "title", where, MaxTitleLength) ?? string.Empty,
                Text = Text(table, "text", where, MaxTextLength) ?? string.Empty,
            };
            var figures = new List<GuideFigure>();
            if (table.TryGetValue("figures", out object raw))
            {
                if (!(raw is List<object> list) || list.Any(x => !(x is Dictionary<string, object>)))
                {
                    throw new ModException($"{where}: write each figure as [[section.figures]]");
                }

                if (list.Count > MaxFigures)
                {
                    throw new ModException($"{where}: has {list.Count} figures; the most is {MaxFigures}");
                }

                foreach (Dictionary<string, object> figure in list.Cast<Dictionary<string, object>>())
                {
                    figures.Add(new GuideFigure
                    {
                        Label = Text(figure, "label", where, MaxTitleLength) ?? throw new ModException($"{where}: a figure needs a \"label\""),
                        Value = Text(figure, "value", where, MaxTitleLength) ?? throw new ModException($"{where}: a figure needs a \"value\""),
                    });
                }
            }

            if (section.Text.Length == 0 && figures.Count == 0)
            {
                throw new ModException($"{where}: needs a \"text\" or figures");
            }

            section.Figures = figures;
            return section;
        }

        static string Text(Dictionary<string, object> table, string key, string where, int max)
        {
            if (!table.TryGetValue(key, out object value)) return null;
            string text = value as string ?? throw new ModException($"{where}: \"{key}\" must be a string");
            if (text.Length > max) throw new ModException($"{where}: \"{key}\" is {text.Length} characters long; the most is {max}");
            return text;
        }

        static IReadOnlyList<string> Strings(Dictionary<string, object> table, string key, string where)
        {
            if (!table.TryGetValue(key, out object value)) return Array.Empty<string>();
            if (value is string one) return new[] { one };
            if (value is List<object> many && many.All(x => x is string))
            {
                if (many.Count > MaxList) throw new ModException($"{where}: \"{key}\" has {many.Count} entries; the most is {MaxList}");
                return many.Cast<string>().ToList();
            }

            throw new ModException($"{where}: \"{key}\" must be a string or a list of strings");
        }
    }

    /// <summary>
    /// The guide pages of a set of packages, ordered by <see cref="GuidePage.Order"/> then load order.
    /// A broken file is reported and left out; the rest still load. Two pages with the same id keep the first.
    /// </summary>
    public sealed class GuideCatalog
    {
        public static readonly GuideCatalog Empty = new GuideCatalog(new List<GuidePage>());

        readonly List<GuidePage> m_All;

        GuideCatalog(List<GuidePage> all)
        {
            m_All = all;
        }

        public IReadOnlyList<GuidePage> All => m_All;

        public int Count => m_All.Count;

        /// <summary>A page by its full id ("core.guide/budget") or, in a link, by its id alone (the first package's page of that name).</summary>
        public GuidePage Find(string idOrFullId)
        {
            if (string.IsNullOrEmpty(idOrFullId)) return null;
            return m_All.FirstOrDefault(p => p.FullId == idOrFullId) ?? m_All.FirstOrDefault(p => p.Id == idOrFullId);
        }

        /// <summary>
        /// The page that explains HUD panel <paramref name="panelId"/>: the first whose <see cref="GuidePage.Panels"/>
        /// names it, else the page with that id. Null when none.
        /// </summary>
        public GuidePage ForPanel(string panelId)
        {
            if (string.IsNullOrEmpty(panelId)) return null;
            return m_All.FirstOrDefault(p => p.Panels.Contains(panelId)) ?? m_All.FirstOrDefault(p => p.Id == panelId);
        }

        /// <summary>The pages that link to or relate to nothing known: for the checks.</summary>
        public IEnumerable<string> BrokenLinks()
        {
            foreach (GuidePage page in m_All)
            {
                foreach (string related in page.Related)
                {
                    if (Find(related) == null) yield return $"{page.PackageId}: guide page '{page.Id}' lists related page '{related}', which is not loaded";
                }

                foreach (string text in page.Texts())
                {
                    foreach (GuideSpan span in GuideText.Spans(text))
                    {
                        if (span.Link != null && Find(span.Link) == null)
                        {
                            yield return $"{page.PackageId}: guide page '{page.Id}' links to page '{span.Link}', which is not loaded";
                        }
                    }
                }
            }
        }

        public static GuideCatalog Build(IEnumerable<ModPackage> packages, List<string> errors)
        {
            var all = new List<GuidePage>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (ModPackage package in packages)
            {
                foreach (string path in package.Manifest.Guide)
                {
                    try
                    {
                        if (!package.Exists(path))
                        {
                            throw new ModException($"{package.Id}: {path} is listed under guide but is not in the package");
                        }

                        GuidePage page = GuidePage.ParseFile(package.Id, path, package.ReadText(path));
                        foreach (string name in page.Texts().SelectMany(GuideFacts.Unknown).Distinct())
                        {
                            errors?.Add($"{package.Id}: {path}: unknown placeholder {{rule:{name}}}; it will show as written");
                        }

                        foreach (string problem in page.Texts().Select(Tutorials.TutorialText.Problem).Where(p => p != null).Distinct())
                        {
                            errors?.Add($"{package.Id}: {path}: {problem}");
                        }

                        if (seen.Add(page.FullId)) all.Add(page);
                        else errors?.Add($"{package.Id}: {path}: guide page '{page.Id}' is defined twice");
                    }
                    catch (ModException e)
                    {
                        errors?.Add(e.Message);
                    }
                }
            }

            // Stable: equal orders keep load order.
            var catalog = new GuideCatalog(all.Select((p, i) => (p, i)).OrderBy(x => x.p.Order).ThenBy(x => x.i).Select(x => x.p).ToList());
            if (errors != null) errors.AddRange(catalog.BrokenLinks().Distinct());
            return catalog;
        }
    }
}
