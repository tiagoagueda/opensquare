using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using OpenSquare.Core.Achievements;
using OpenSquare.Core.Modding;

namespace OpenSquare.Core.Tutorials
{
    /// <summary>
    /// One step of a tutorial: what to tell the player, which control to
    /// light up, and when the step is done. A step with neither
    /// <see cref="Tool"/> nor <see cref="Condition"/> waits for the player to
    /// press Next.
    /// </summary>
    public sealed class TutorialStep
    {
        /// <summary>Id within the tutorial (the table name).</summary>
        public string Id { get; internal set; }

        /// <summary>Short heading, English; may be empty.</summary>
        public string Title { get; internal set; } = string.Empty;

        /// <summary>What to do, English; translated when shown.</summary>
        public string Text { get; internal set; }

        /// <summary>
        /// HUD elements to light up: toolbar tool ids (<c>road.straight</c>;
        /// the folded menu holding it lights up too), panel ids
        /// (<c>politics</c>) or <c>overlays</c>. Empty for none.
        /// </summary>
        public IReadOnlyList<string> Highlight { get; internal set; } = Array.Empty<string>();

        /// <summary>A toolbar tool id: the step is done once that tool has been turned on. Null when not needed.</summary>
        public string Tool { get; internal set; }

        /// <summary>
        /// Comparisons of statistics, in the achievements' language
        /// (<see cref="AchievementCondition"/>): rule statistics and the ones
        /// tutorials add (<see cref="TutorialStats"/>). Null when not needed.
        /// </summary>
        public AchievementCondition Condition { get; internal set; }

        /// <summary>
        /// A HUD panel id (<c>economy.budget</c>), a tab
        /// name (<c>economy.budget/treasury</c>) or a map mode's legend
        /// (<c>power.legend</c>): the step is done once it is open. Null when
        /// not needed.
        /// </summary>
        public string Open { get; internal set; }

        /// <summary>
        /// A command's type name (<c>AddBusLineCommand</c>): the step is done
        /// once the local player's command of that type is applied and not
        /// refused. Null when not needed.
        /// </summary>
        public string Command { get; internal set; }

        /// <summary>A place on the map the step points at, or null (<see cref="TutorialPlaces"/>).</summary>
        public TutorialPlace Place { get; internal set; }

        /// <summary>True when the camera flies to <see cref="Place"/> as the step begins (unless a tool is in hand).</summary>
        public bool Camera { get; internal set; }

        /// <summary>
        /// The step is left out when this holds as it begins
        /// (<c>skip_if = "power_sources &gt;= 1"</c>): the city has what it
        /// teaches already. Null when the step is always shown.
        /// </summary>
        public AchievementCondition SkipIf { get; internal set; }

        /// <summary>True when the land-use plan is drawn on the map while the step shows (<c>plan = true</c>).</summary>
        public bool ShowPlan { get; internal set; }

        /// <summary>True when the card shows the keys and mouse moves of the camera as pictures (<c>camera_keys = true</c>).</summary>
        public bool CameraKeys { get; internal set; }

        /// <summary>A hint, English, shown only when the player asks for it (the bulb on the card); empty for none.</summary>
        public string Hint { get; internal set; } = string.Empty;

        /// <summary>The step's own pictogram (a glyph name) in the card's picture; null keeps the tutorial's.</summary>
        public string Icon { get; internal set; }

        /// <summary>True when the player moves on by pressing Next.</summary>
        public bool Manual => Tool == null && Condition == null && Open == null && Command == null;

        public override string ToString() => Id;
    }

    /// <summary>
    /// A tutorial, read from a package. A package lists its tutorial files in
    /// its manifest (<c>tutorials = ["tutorials/first-town.toml"]</c>); each
    /// file is one tutorial, its id the file name without <c>.toml</c>. The
    /// keys at the top describe it, and each [table] after them is a step, in
    /// the order written:
    /// <code>
    /// name = "Your first town"
    /// description = "Roads, zones, power and water."
    /// order = 1
    ///
    /// [road]
    /// text = "Open the road tools and draw a road."
    /// highlight = "road.straight"
    /// condition = "roads_built &gt;= 1"
    /// </code>
    /// See docs/TUTORIALS.md. Keys this version does not know are ignored.
    /// </summary>
    public sealed class Tutorial
    {
        public const string DefaultIcon = "graduation-cap";

        static readonly Regex s_LocalId = new Regex("^[a-z0-9][a-z0-9_-]*$", RegexOptions.CultureInvariant);

        public string PackageId { get; private set; }

        /// <summary>Id within the package: the file name without .toml.</summary>
        public string Id { get; private set; }

        /// <summary>"package/id": what the player's progress records.</summary>
        public string FullId => PackageId + "/" + Id;

        /// <summary>English name; translated through the package's own language files.</summary>
        public string Name { get; private set; }

        public string Description { get; private set; } = string.Empty;

        /// <summary>A Lucide icon name; a graduation cap otherwise.</summary>
        public string Icon { get; private set; } = DefaultIcon;

        /// <summary>Where it sits in the list (lower first); 100 when not given.</summary>
        public long Order { get; private set; } = 100;

        public IReadOnlyList<TutorialStep> Steps { get; private set; }

        /// <summary>
        /// True for a lesson (<c>lesson = true</c>): a short tutorial on one
        /// system, listed under Lessons, that may start in a running city.
        /// </summary>
        public bool Lesson { get; private set; }

        /// <summary>The HUD panel whose guide page offers this lesson (<c>panel = "economy.budget"</c>); null for none.</summary>
        public string Panel { get; private set; }

        /// <summary>
        /// What the city needs before the lesson makes sense
        /// (<c>needs = "population &gt;= 300"</c>), in the achievements'
        /// condition language; null for nothing. Read in a running city only:
        /// the lesson's button is greyed with the reason while it does not hold.
        /// </summary>
        public AchievementCondition Needs { get; private set; }

        Tutorial()
        {
        }

        public override string ToString() => FullId;

        /// <summary>The tutorial's id for a file path: its name without folders or .toml.</summary>
        public static string IdOf(string path)
        {
            string name = (path ?? string.Empty).Replace('\\', '/');
            int slash = name.LastIndexOf('/');
            if (slash >= 0) name = name.Substring(slash + 1);
            return name.EndsWith(".toml", StringComparison.OrdinalIgnoreCase) ? name.Substring(0, name.Length - 5) : name;
        }

        /// <summary>
        /// Reads one tutorial file. Throws <see cref="ModException"/> naming
        /// the file and step when something is wrong. <paramref name="isCommand"/>
        /// says whether a <c>command</c> step names a command the game knows
        /// (null: any well-formed name is taken).
        /// </summary>
        public static Tutorial ParseFile(string packageId, string path, string tomlText, Func<string, bool> isCommand = null)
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
                throw new ModException($"{where}: the file name must be lower-case letters, digits, '-' and '_', such as \"first-town.toml\"");
            }

            var t = new Tutorial { PackageId = packageId, Id = id };
            t.Name = ReadString(toml, "name", where) ?? throw new ModException($"{where}: needs a \"name\"");
            t.Description = ReadString(toml, "description", where) ?? string.Empty;
            t.Icon = ReadString(toml, "icon", where) ?? DefaultIcon;
            if (toml.TryGetValue("order", out object order))
            {
                t.Order = order is long l ? l : throw new ModException($"{where}: \"order\" must be a whole number");
            }

            t.Lesson = ReadBool(toml, "lesson", where);
            t.Panel = ReadString(toml, "panel", where);
            string needs = ReadString(toml, "needs", where);
            if (needs != null)
            {
                try
                {
                    t.Needs = AchievementCondition.Parse(needs);
                }
                catch (FormatException e)
                {
                    throw new ModException($"{where}: needs: {e.Message}");
                }
            }

            var steps = new List<TutorialStep>();
            foreach (KeyValuePair<string, object> entry in toml)
            {
                if (entry.Value is Dictionary<string, object> table)
                {
                    steps.Add(ParseStep($"{where}: [{entry.Key}]", entry.Key, table, isCommand));
                }
            }

            if (steps.Count == 0)
            {
                throw new ModException($"{where}: has no steps; write each step as a [table] after the tutorial's name");
            }

            t.Steps = steps;
            return t;
        }

        static readonly Regex s_CommandName = new Regex("^[A-Za-z_][A-Za-z0-9_]*$", RegexOptions.CultureInvariant);

        static TutorialStep ParseStep(string where, string id, Dictionary<string, object> table, Func<string, bool> isCommand)
        {
            if (!s_LocalId.IsMatch(id) || id.Length > 64)
            {
                throw new ModException($"{where}: the step id must be lower-case letters, digits, '-' and '_', such as \"build-a-road\"");
            }

            var step = new TutorialStep { Id = id };
            step.Title = ReadString(table, "title", where) ?? string.Empty;
            step.Text = ReadString(table, "text", where) ?? throw new ModException($"{where}: needs a \"text\"");
            step.Tool = ReadString(table, "tool", where);
            if (table.TryGetValue("highlight", out object highlight))
            {
                if (highlight is string one)
                {
                    step.Highlight = new[] { one };
                }
                else if (highlight is List<object> many && many.All(x => x is string))
                {
                    step.Highlight = many.Cast<string>().ToList();
                }
                else
                {
                    throw new ModException($"{where}: \"highlight\" must be a string or a list of strings");
                }
            }

            string condition = ReadString(table, "condition", where);
            if (condition != null)
            {
                try
                {
                    step.Condition = AchievementCondition.Parse(condition);
                }
                catch (FormatException e)
                {
                    throw new ModException($"{where}: condition: {e.Message}");
                }
            }

            string skipIf = ReadString(table, "skip_if", where);
            if (skipIf != null)
            {
                try
                {
                    step.SkipIf = AchievementCondition.Parse(skipIf);
                }
                catch (FormatException e)
                {
                    throw new ModException($"{where}: skip_if: {e.Message}");
                }
            }

            step.ShowPlan = ReadBool(table, "plan", where);
            step.CameraKeys = ReadBool(table, "camera_keys", where);
            step.Open = ReadString(table, "open", where);
            if (step.Open != null && step.Open.Trim().Length == 0)
            {
                throw new ModException($"{where}: \"open\" must name a panel, such as \"economy.budget\"");
            }

            step.Command = ReadString(table, "command", where);
            if (step.Command != null)
            {
                if (!s_CommandName.IsMatch(step.Command))
                {
                    throw new ModException($"{where}: \"command\" must be a command's type name, such as \"AddBusLineCommand\"");
                }

                if (isCommand != null && !isCommand(step.Command))
                {
                    throw new ModException($"{where}: \"command\": the game has no command called {step.Command}");
                }
            }

            if (table.TryGetValue("place", out object place))
            {
                step.Place = TutorialPlace.Parse(place, where);
            }

            step.Camera = ReadBool(table, "camera", where);
            if (step.Camera && step.Place == null)
            {
                throw new ModException($"{where}: \"camera = true\" needs a \"place\" to fly to");
            }

            step.Hint = ReadString(table, "hint", where) ?? string.Empty;
            step.Icon = ReadString(table, "icon", where);
            foreach ((string key, string value) in new[] { ("title", step.Title), ("text", step.Text), ("hint", step.Hint) })
            {
                if (TutorialText.Problem(value) is string problem)
                {
                    throw new ModException($"{where}: \"{key}\": {problem}");
                }
            }

            return step;
        }

        static bool ReadBool(Dictionary<string, object> table, string key, string where)
        {
            if (!table.TryGetValue(key, out object value))
            {
                return false;
            }

            return value is bool b ? b : throw new ModException($"{where}: \"{key}\" must be true or false");
        }

        static string ReadString(Dictionary<string, object> table, string key, string where)
        {
            if (!table.TryGetValue(key, out object value))
            {
                return null;
            }

            return value as string ?? throw new ModException($"{where}: \"{key}\" must be a string");
        }
    }

    /// <summary>
    /// The tutorials of a set of packages, ordered by <see cref="Tutorial.Order"/>
    /// then load order. A broken file is reported and left out; the rest
    /// still load. Two tutorials with the same full id keep the first.
    /// </summary>
    public sealed class TutorialCatalog
    {
        public static readonly TutorialCatalog Empty = new TutorialCatalog(new List<Tutorial>());

        readonly List<Tutorial> m_All;

        TutorialCatalog(List<Tutorial> all)
        {
            m_All = all;
        }

        public IReadOnlyList<Tutorial> All => m_All;

        public int Count => m_All.Count;

        public Tutorial Find(string fullId) => m_All.FirstOrDefault(t => t.FullId == fullId);

        /// <summary>The tutorials that are not lessons, in order.</summary>
        public IEnumerable<Tutorial> Tutorials => m_All.Where(t => !t.Lesson);

        /// <summary>The lessons (<see cref="Tutorial.Lesson"/>), in order.</summary>
        public IEnumerable<Tutorial> Lessons => m_All.Where(t => t.Lesson);

        /// <summary>The first lesson a panel's guide page offers (<see cref="Tutorial.Panel"/>), or null.</summary>
        public Tutorial LessonFor(string panelId) =>
            string.IsNullOrEmpty(panelId) ? null : m_All.FirstOrDefault(t => t.Lesson && t.Panel == panelId);

        /// <param name="isCommand">Whether a step's <c>command</c> names a command the game knows; null takes any.</param>
        public static TutorialCatalog Build(IEnumerable<ModPackage> packages, List<string> errors, Func<string, bool> isCommand = null)
        {
            var all = new List<Tutorial>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (ModPackage package in packages)
            {
                foreach (string path in package.Manifest.Tutorials)
                {
                    try
                    {
                        if (!package.Exists(path))
                        {
                            throw new ModException($"{package.Id}: {path} is listed under tutorials but is not in the package");
                        }

                        Tutorial t = Tutorial.ParseFile(package.Id, path, package.ReadText(path), isCommand);
                        if (seen.Add(t.FullId))
                        {
                            all.Add(t);
                        }
                        else
                        {
                            errors?.Add($"{package.Id}: {path}: tutorial '{t.Id}' is defined twice");
                        }
                    }
                    catch (ModException e)
                    {
                        errors?.Add(e.Message);
                    }
                }
            }

            // Stable: equal orders keep load order.
            return new TutorialCatalog(all.Select((t, i) => (t, i)).OrderBy(x => x.t.Order).ThenBy(x => x.i).Select(x => x.t).ToList());
        }
    }
}
