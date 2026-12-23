using System;
using System.Collections.Generic;
using System.Linq;
using Lua;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Modding;
using OpenSquare.Core.Notifications;
using OpenSquare.Core.Rules;
using OpenSquare.Simulation;
using Unity.Entities;

namespace OpenSquare.Scripting
{
    /// <summary>
    /// A general Lua plugin: a file listed under <c>plugins</c> in a package
    /// manifest, run in its own <see cref="LuaSandbox"/> with the same
    /// <c>game.*</c> API as rulesets. The file returns a table:
    /// <code>
    /// return {
    ///   id = "hello",                                -- optional; defaults to the file name
    ///   name = "Hello",                              -- optional
    ///   on_load = function() game.log("hi") end,     -- once, when the game's packages load
    ///   on_new_day = function(date) end,             -- the calendar hooks rulesets have
    ///   on_new_month = function(date) end,
    ///   on_new_year = function(date) end,
    ///   on_unload = function() end,                  -- once, when the packages are replaced
    ///   tools = { { id = "survey", on_click = function(at, keys) end } },  -- toolbar tools (PluginTool, #366)
    ///   on = { building_finished = function(e) end },  -- event handlers (PluginEventHooks, #364)
    ///   on_event = function(e) end,                  -- every event
    ///   goals = { { id = "leafy", name = "A leafy town", at_least = { green_space = 0.4 } } },  -- goals, challenges, modifiers (PluginGoals, #811)
    /// }
    /// </code>
    /// on_load and on_unload may not issue commands: they also run when a
    /// save is opened or left, so a command there would change the world twice.
    /// A plugin keeps no state of its own (docs/SAVES.md): anything it must
    /// remember lives in the world, changed through <c>game.command</c>.
    /// </summary>
    public sealed partial class Plugin : IDisposable
    {
        public string PackageId { get; private set; }
        public string Id { get; private set; }
        /// <summary><c>package/id</c>.</summary>
        public string FullId { get; private set; }
        public string Name { get; private set; }
        /// <summary>The file inside the package.</summary>
        public string Path { get; private set; }

        /// <summary>Instructions all of a plugin's hooks and event handlers may run in one tick (#512).</summary>
        public const long TickBudget = 10_000_000;

        /// <summary>Instructions all of a plugin's panel draws, buttons and tool callbacks may run in one frame (#512).</summary>
        public const long FrameBudget = 4_000_000;

        /// <summary>Budget stops in a row after which a plugin's hooks and handlers are turned off (#512).</summary>
        public const int MaxBudgetFailures = 3;

        readonly LuaSandbox m_Sandbox;
        LuaSandbox m_Ui;
        CalendarHooks m_Hooks;
        LuaValue m_OnLoad;
        LuaValue m_OnUnload;
        LuaValue m_UiOnLoad;
        LuaValue m_UiOnUnload;
        int m_UiBudgetFailures;

        Plugin(LuaSandbox sandbox)
        {
            m_Sandbox = sandbox;
        }

        /// <summary>For tests and tools: where this plugin's game.command and print go (its hooks and event handlers).</summary>
        public LuaSandbox Sandbox => m_Sandbox;

        /// <summary>
        /// Where its panels and tools run (issue #513): a second Lua state
        /// made from the same file when the plugin has any, so what a panel
        /// draw or a tool keeps in a global never reaches the hooks and
        /// handlers, which run on every machine and must agree. The same
        /// state as <see cref="Sandbox"/> for a plugin without panels or tools.
        /// </summary>
        public LuaSandbox UiSandbox => m_Ui ?? m_Sandbox;

        /// <summary>Budget stops in a row of its hooks and handlers (saved, PluginSaveSection).</summary>
        public int BudgetFailures { get; internal set; }

        /// <summary>
        /// True once its hooks and event handlers ran over their budget
        /// <see cref="MaxBudgetFailures"/> times in a row: they are no
        /// longer called in this game (saved, so a loaded game and a joiner
        /// agree). Its panels and tools keep working.
        /// </summary>
        public bool HandlersOff { get; internal set; }

        /// <summary>True once its panels and tools ran over their budget <see cref="MaxBudgetFailures"/> times in a row; until the game is loaded again.</summary>
        public bool UiOff { get; private set; }

        static LuaSandbox NewSandbox(string owner)
        {
            var log = new PluginLog(owner);
            return new LuaSandbox(owner)
            {
                // A plugin, not the rules (plugin API, docs/PLUGINS.md): only what it declares, acting for the host.
                Caller = ScriptCaller.Plugin,
                Grants = PluginGrants.None,
                ActorSource = () => PluginActors.Host,
                Log = log.Write, // print and game.log, limited (#1065)
            };
        }

        /// <summary>
        /// Where a plugin's print and game.log go (#1065, F75): each line cut
        /// to <see cref="MaxLineLength"/> characters with its line breaks
        /// shown as text (a plugin cannot write a line that looks like the
        /// game's own), and at most <see cref="MaxLinesPerFrame"/> lines a
        /// frame and <see cref="MaxLines"/> in all, then one notice and silence.
        /// </summary>
        public sealed class PluginLog
        {
            public const int MaxLineLength = 500;
            public const int MaxLinesPerFrame = 10;
            public const int MaxLines = 2000;

            readonly string m_Owner;
            readonly Action<string> m_Sink;
            readonly Func<long> m_Frame;
            long m_FrameSeen = -1;
            int m_InFrame;
            int m_Total;

            public PluginLog(string owner, Action<string> sink = null, Func<long> frame = null)
            {
                m_Owner = owner;
                m_Sink = sink ?? (line => UnityEngine.Debug.Log(line));
                m_Frame = frame ?? (() => UnityEngine.Time.frameCount);
            }

            /// <summary>Lines let through so far.</summary>
            public int Written => m_Total;

            public void Write(string message)
            {
                long frame = m_Frame();
                if (frame != m_FrameSeen)
                {
                    m_FrameSeen = frame;
                    m_InFrame = 0;
                }

                if (m_Total > MaxLines || m_InFrame >= MaxLinesPerFrame)
                {
                    return;
                }

                if (m_Total == MaxLines)
                {
                    m_Total++;
                    m_Sink($"[{m_Owner}] this plugin has written {MaxLines} log lines; the rest are dropped");
                    return;
                }

                m_Total++;
                m_InFrame++;
                m_Sink($"[{m_Owner}] {Clean(message)}");
            }

            /// <summary>The text with line breaks and other control characters shown as escapes, cut to <see cref="MaxLineLength"/>.</summary>
            public static string Clean(string message)
            {
                if (string.IsNullOrEmpty(message)) return string.Empty;
                var b = new System.Text.StringBuilder();
                int limit = Math.Min(message.Length, MaxLineLength);
                for (int i = 0; i < limit; i++)
                {
                    char c = message[i];
                    if (c == '\n') b.Append("\\n");
                    else if (c == '\r') b.Append("\\r");
                    else if (c < ' ' && c != '\t') b.Append(' ');
                    else b.Append(c);
                }

                if (message.Length > limit) b.Append("... (").Append(message.Length - limit).Append(" more characters)");
                return b.ToString();
            }
        }

        /// <summary>Runs the plugin file in <paramref name="sandbox"/>: the table it returns. It may not issue commands.</summary>
        static LuaTable ReadFile(LuaSandbox sandbox, string packageId, string source, string path, in SimClock clock)
        {
            sandbox.Enter(clock);
            Action<ISimCommand> sink = sandbox.CommandSink;
            bool commanded = false;
            sandbox.CommandSink = _ => commanded = true;
            LuaValue[] returned;
            try
            {
                // Refused before anything else, its permission included, and even when the file catches it.
                returned = sandbox.RunWithoutCommands(source, path);
            }
            finally
            {
                sandbox.CommandSink = sink;
            }

            if (commanded)
            {
                // Reading the file also happens when a save is opened: a command here would change the world twice.
                throw new ScriptException($"{packageId}: {path} may not call game.command while it is read; change the world from a hook");
            }

            if (returned.Length == 0 || !returned[0].TryRead(out LuaTable table))
            {
                throw new ScriptException($"{packageId}: {path} must return a table");
            }

            return table;
        }

        /// <summary>The id a plugin gets when its table names none: the file name without its extension.</summary>
        public static string DefaultId(string path)
        {
            string file = path.Substring(path.LastIndexOf('/') + 1);
            int dot = file.LastIndexOf('.');
            return dot > 0 ? file.Substring(0, dot) : file;
        }

        /// <summary>What a plugin file says it is and may do, for the Content page (#587).</summary>
        public sealed class Declaration
        {
            public string Path;
            public string Name;
            public IReadOnlyList<string> Permissions = Array.Empty<string>();

            /// <summary>The challenge modifiers it offers a new game (#811).</summary>
            public IReadOnlyList<Core.Goals.GoalModifier> Modifiers = Array.Empty<Core.Goals.GoalModifier>();

            /// <summary>Why it could not be read, or null.</summary>
            public string Error;

            /// <summary>True when the file was not run yet: the listing's limits (#1065) stopped before it. It is read on a later visit.</summary>
            public bool Pending;
        }

        /// <summary>The most plugin files of one package the Content page runs to list its permissions (#1065, F78).</summary>
        public const int MaxListedPerPackage = 16;

        /// <summary>The most milliseconds the Content page spends running plugin files for its listing, in one window of <see cref="ListingWindowMs"/> (#1065, F78).</summary>
        public const long ListingBudgetMs = 3000;

        /// <summary>How long one listing window lasts (#1065).</summary>
        public const long ListingWindowMs = 10_000;

        const int MaxCachedDeclarations = 256;

        static readonly Dictionary<string, Declaration> s_Declarations = new Dictionary<string, Declaration>(StringComparer.Ordinal);
        static readonly Queue<string> s_DeclarationOrder = new Queue<string>();
        static long s_ListingWindowStart = long.MinValue;
        static long s_ListingSpentMs;

        /// <summary>
        /// The answer for one file, run at most once while it stays cached
        /// (failures too, so a file that stops at its budget is not run again
        /// on every visit); the oldest answer goes when the cache is full.
        /// </summary>
        static Declaration Shown(string packageId, string source, string path)
        {
            string key = packageId + "\n" + path + "\n" + source;
            if (s_Declarations.TryGetValue(key, out Declaration d))
            {
                return d;
            }

            d = Declare(packageId, source, path);
            if (s_Declarations.Count >= MaxCachedDeclarations && s_DeclarationOrder.Count > 0)
            {
                s_Declarations.Remove(s_DeclarationOrder.Dequeue());
            }

            s_Declarations[key] = d;
            s_DeclarationOrder.Enqueue(key);
            return d;
        }

        // Environment.TickCount64 is not in Unity's .NET Standard 2.1.
        static readonly System.Diagnostics.Stopwatch s_ListingClock = System.Diagnostics.Stopwatch.StartNew();

        static long ListingClockMs => s_ListingClock.ElapsedMilliseconds;

        /// <summary>
        /// The name and declared permissions of each Lua plugin of a package
        /// (#587), read before it is switched on: each file runs in a fresh
        /// sandbox with commands refused and the usual budgets, and nothing of
        /// it is kept but the answer (cached by the file's text). Untrusted
        /// Lua runs here, so the listing is limited (#1065): at most
        /// <see cref="MaxListedPerPackage"/> files of a package, and
        /// <see cref="ListingBudgetMs"/> of running in a window for all
        /// packages; what is left over is <see cref="Declaration.Pending"/>.
        /// What a plugin is granted when the game loads must match this answer
        /// (<see cref="RequireShown"/>).
        /// </summary>
        public static List<Declaration> Declarations(ModPackage package)
        {
            var result = new List<Declaration>();
            int listed = 0;
            foreach (string path in package.Manifest.Plugins)
            {
                if (++listed > MaxListedPerPackage)
                {
                    result.Add(new Declaration
                    {
                        Path = path, Name = DefaultId(path),
                        Error = $"this package lists more than {MaxListedPerPackage} plugin files; the rest are not read before it is enabled",
                    });
                    continue;
                }

                string source;
                try
                {
                    source = package.ReadText(path);
                }
                catch (Exception e) when (e is ModException || e is System.IO.IOException || e is UnauthorizedAccessException)
                {
                    result.Add(new Declaration { Path = path, Name = DefaultId(path), Error = e.Message });
                    continue;
                }

                string key = package.Id + "\n" + path + "\n" + source;
                if (!s_Declarations.ContainsKey(key))
                {
                    long now = ListingClockMs;
                    if (s_ListingWindowStart == long.MinValue || now - s_ListingWindowStart > ListingWindowMs)
                    {
                        s_ListingWindowStart = now;
                        s_ListingSpentMs = 0;
                    }

                    if (s_ListingSpentMs >= ListingBudgetMs)
                    {
                        result.Add(new Declaration { Path = path, Name = DefaultId(path), Pending = true });
                        continue;
                    }

                    Declaration fresh = Shown(package.Id, source, path);
                    s_ListingSpentMs += Math.Max(1, ListingClockMs - now);
                    result.Add(fresh);
                    continue;
                }

                result.Add(Shown(package.Id, source, path));
            }

            return result;
        }

        /// <summary>
        /// Refuses a plugin whose permissions at load are not exactly the ones
        /// the Content page showed (#1065, F33): the file runs once for the page
        /// and again at load, and a file can behave differently in the two
        /// runs. What the player was shown is what they consented to.
        /// </summary>
        static void RequireShown(string packageId, string source, string path, PluginGrants loaded)
        {
            Declaration shown = Shown(packageId, source, path);
            if (shown.Error != null)
            {
                throw new ScriptException($"{packageId}: {path} could not be read for the Content page ({shown.Error}), so its permissions were not shown; not loaded");
            }

            foreach (string g in loaded.Declared)
            {
                if (!shown.Permissions.Contains(g))
                {
                    throw new ScriptException($"{packageId}: {path} asks for the permission '{g}' now that was not in the list the Content page showed; not loaded");
                }
            }
        }

        static Declaration Declare(string packageId, string source, string path)
        {
            var d = new Declaration { Path = path, Name = DefaultId(path) };
            using LuaSandbox sandbox = NewSandbox(packageId + "/" + DefaultId(path));
            sandbox.Log = _ => { };
            try
            {
                LuaTable table = ReadFile(sandbox, packageId, source, path, SimClock.Create(1, Core.Calendar.GameCalendar.DefaultStartMs));
                var reader = new LuaTableReader(table, $"{packageId}: {path}");
                d.Name = reader.String("name", reader.String("id", d.Name));
                d.Permissions = PluginGrants.Parse(reader.Strings("permissions")).Declared;
                d.Modifiers = ReadModifiers(reader, packageId, packageId + "/" + reader.String("id", DefaultId(path))); // PluginGoals.cs
            }
            catch (Exception e) when (e is ScriptException || e is ArgumentException)
            {
                d.Error = e.Message;
            }

            return d;
        }

        /// <summary>Runs a plugin file and reads its table. Does not call on_load.</summary>
        public static Plugin FromSource(string packageId, string source, string path, in SimClock clock)
        {
            string id = DefaultId(path);
            LuaSandbox sandbox = NewSandbox(packageId + "/" + id);
            // Hooks and handlers share one allowance per tick (#512), counted the same on every machine.
            sandbox.Allowance = new LuaAllowance(TickBudget, () => (long)sandbox.Tick) { PeriodName = "tick" };
            LuaSandbox ui = null;
            try
            {
                LuaTable table = ReadFile(sandbox, packageId, source, path, clock);
                var reader = new LuaTableReader(table, $"{packageId}: {path}");
                var p = new Plugin(sandbox) { PackageId = packageId, Path = path };
                p.Id = reader.String("id", id);
                p.FullId = packageId + "/" + p.Id;
                p.Name = reader.String("name", p.Id);
                p.ReadApi(reader); // plugin API: api_level and permissions (#365), PluginApi.cs
                RequireShown(packageId, source, path, p.Grants); // only what the Content page showed (#1065)
                p.m_OnLoad = reader.Function("on_load");
                p.m_OnUnload = reader.Function("on_unload");
                p.m_Hooks = new CalendarHooks(reader);
                p.ReadEvents(reader); // event handlers (#364), PluginEventHooks.cs
                p.ReadGoals(reader); // goals, challenges and modifiers (#811), PluginGoals.cs

                LuaTable uiTable = table;
                if (table["panels"].Type != LuaValueType.Nil || table["tools"].Type != LuaValueType.Nil)
                {
                    // Panels and tools run in a state of their own, read from the same file (#513).
                    ui = NewSandbox(packageId + "/" + id);
                    ui.Grants = sandbox.Grants;
                    ui.Allowance = new LuaAllowance(FrameBudget, () => UnityEngine.Time.frameCount) { PeriodName = "frame" };
                    uiTable = ReadFile(ui, packageId, source, path, clock);
                    p.m_Ui = ui;
                    var uiReader = new LuaTableReader(uiTable, $"{packageId}: {path}");
                    p.m_UiOnLoad = uiReader.Function("on_load");
                    p.m_UiOnUnload = uiReader.Function("on_unload");
                }

                p.ReadPanels(uiTable); // UI panels (#367), PluginPanels.cs
                p.ReadTools(new LuaTableReader(uiTable, $"{packageId}: {path}")); // toolbar tools (#366), PluginTool.cs
                return p;
            }
            catch
            {
                sandbox.Dispose();
                ui?.Dispose();
                throw;
            }
        }

        /// <summary>Calls on_load, if the plugin has one. Throws <see cref="ScriptException"/> when it fails or issues a command.</summary>
        public void Load(in SimClock clock)
        {
            CallWithoutCommands(m_Sandbox, m_OnLoad, "on_load", clock);
            // The panels' and tools' state starts as the hooks' does.
            if (m_Ui != null) CallWithoutCommands(m_Ui, m_UiOnLoad, "on_load", clock);
        }

        /// <summary>Calls on_unload, if the plugin has one. Throws <see cref="ScriptException"/> when it fails or issues a command.</summary>
        public void Unload(in SimClock clock)
        {
            CallWithoutCommands(m_Sandbox, m_OnUnload, "on_unload", clock);
            if (m_Ui != null) CallWithoutCommands(m_Ui, m_UiOnUnload, "on_unload", clock);
        }

        /// <summary>Runs the calendar hooks that apply this tick. Called by <see cref="PluginHookSystem"/>.</summary>
        public void RunCalendarHooks(in SimClock clock)
        {
            SimClock now = clock;
            RunHandlers(() => m_Hooks?.Run(m_Sandbox, now));
        }

        /// <summary>
        /// Runs hooks or handlers (#512): nothing once <see cref="HandlersOff"/>;
        /// a budget stop counts towards it, an entry that finishes starts
        /// the count again. Everything counted here is the same on every
        /// machine but the wall-clock watchdog's stops.
        /// </summary>
        void RunHandlers(Action run)
        {
            if (HandlersOff) return;
            long before = m_Sandbox.CompletedEntries;
            try
            {
                run();
            }
            catch (ScriptException e) when (e.Stop == LuaStop.Memory)
            {
                // Its state grew past the cap (#511): stopped at once, and the state rebuilt to let the memory go.
                BudgetFailures = MaxBudgetFailures;
                HandlersOff = true;
                StopSimState();
                throw new ScriptException($"{e.Message}. {FullId}'s hooks and event handlers are off for the rest of this game", e.Stop, e);
            }
            catch (ScriptException e) when (e.OverBudget && e.Stop != LuaStop.Allowance)
            {
                if (++BudgetFailures < MaxBudgetFailures) throw;
                HandlersOff = true;
                throw new ScriptException($"{e.Message}. {FullId} ran over its budget {MaxBudgetFailures} times in a row: its hooks and event handlers are off for the rest of this game", e.Stop, e);
            }

            if (m_Sandbox.CompletedEntries > before) BudgetFailures = 0;
        }

        /// <summary>
        /// Runs a panel or tool callback in <see cref="UiSandbox"/> (#512):
        /// refused once <see cref="UiOff"/>; budget stops in a row count
        /// towards it. Local to this machine, so not saved.
        /// </summary>
        internal T RunUi<T>(Func<T> run)
        {
            if (UiOff)
            {
                throw new ScriptException($"{FullId}: its panels and tools ran over their budget {MaxBudgetFailures} times in a row and are off until the game is loaded again");
            }

            T result;
            try
            {
                result = run();
            }
            catch (ScriptException e) when (e.Stop == LuaStop.Memory)
            {
                UiOff = true;
                if (m_Ui != null)
                {
                    m_Ui.Rebuild(); // lets the memory go; the panels' and tools' functions are dead now
                }
                else
                {
                    // Panels and tools share the hooks' state: both stop.
                    BudgetFailures = MaxBudgetFailures;
                    HandlersOff = true;
                    StopSimState();
                }

                throw new ScriptException($"{e.Message}. {FullId}'s panels and tools are off until the game is loaded again", e.Stop, e);
            }
            catch (ScriptException e) when (e.OverBudget && e.Stop != LuaStop.Allowance)
            {
                if (++m_UiBudgetFailures < MaxBudgetFailures) throw;
                UiOff = true;
                throw new ScriptException($"{e.Message}. {FullId} ran over its budget {MaxBudgetFailures} times in a row: its panels and tools are off until the game is loaded again", e.Stop, e);
            }

            m_UiBudgetFailures = 0;
            return result;
        }

        /// <summary>Forgets the hooks and handlers and rebuilds their Lua state (#511): what they had grown is let go.</summary>
        void StopSimState()
        {
            m_Hooks = null;
            m_OnLoad = default;
            m_OnUnload = default;
            m_On.Clear();
            m_OnEvent = default;
            m_Sandbox.Rebuild();
        }

        void CallWithoutCommands(LuaSandbox sandbox, LuaValue function, string what, in SimClock clock)
        {
            if (function.Type != LuaValueType.Function)
            {
                return;
            }

            Action<ISimCommand> sink = sandbox.CommandSink;
            bool refused = false;
            sandbox.CommandSink = _ => refused = true;
            try
            {
                sandbox.Enter(clock);
                sandbox.Call(function, what);
            }
            finally
            {
                sandbox.CommandSink = sink;
            }

            if (refused)
            {
                throw new ScriptException($"{FullId}: {what} may not call game.command (it also runs when a save is opened); change the world from a calendar hook");
            }
        }

        public void Dispose()
        {
            m_Sandbox.Dispose();
            m_Ui?.Dispose();
        }

        public override string ToString() => FullId;
    }

    /// <summary>
    /// The plugins of the running game, in package load order (then in the
    /// order each manifest lists them). A plugin that fails to load is left
    /// out and reported; the game goes on without it.
    /// </summary>
    public static class Plugins
    {
        static readonly List<Plugin> s_Loaded = new List<Plugin>();
        static SimClock s_LoadClock;

        public static IReadOnlyList<Plugin> Loaded => s_Loaded;

        /// <summary>Plugins of the loaded packages that could not be loaded, with the reason.</summary>
        public static List<string> Errors { get; } = new List<string>();

        /// <summary>Raised after <see cref="Load"/> and <see cref="Clear"/>, so what shows plugins' tools and panels can rebuild.</summary>
        public static event Action Changed;

        /// <summary>
        /// Unloads the current plugins, then reads every plugin of
        /// <paramref name="loadOrder"/> and calls on_load on each, in order.
        /// Failures go to <see cref="Errors"/> (and <paramref name="errors"/>
        /// when given); they never stop the others.
        /// </summary>
        public static void Load(IEnumerable<ModPackage> loadOrder, in SimClock clock, List<string> errors = null)
        {
            Clear();
            s_LoadClock = clock;
            var read = new List<Plugin>();
            foreach (ModPackage package in loadOrder)
            {
                foreach (string path in package.Manifest.Plugins)
                {
                    try
                    {
                        Plugin p = FromPackage(package, path, clock);
                        if (read.Any(other => other.FullId == p.FullId))
                        {
                            p.Dispose();
                            throw new ScriptException($"{package.Id}: {path}: plugin id '{p.Id}' is used twice in this package");
                        }

                        read.Add(p);
                    }
                    catch (Exception e) when (e is ScriptException || e is ModException)
                    {
                        Report(e.Message, errors);
                    }
                }
            }

            foreach (Plugin p in read)
            {
                try
                {
                    p.Load(clock);
                    s_Loaded.Add(p);
                }
                catch (ScriptException e)
                {
                    Report(e.Message, errors);
                    p.Dispose();
                }
            }

            Changed?.Invoke();
        }

        static Plugin FromPackage(ModPackage package, string path, in SimClock clock) =>
            Plugin.FromSource(package.Id, package.ReadText(path), path, clock);

        static void Report(string message, List<string> errors)
        {
            Errors.Add(message);
            errors?.Add(message);
        }

        /// <summary>
        /// Runs every plugin's calendar hooks, in load order. A plugin whose
        /// hook fails is reported through <paramref name="report"/> and keeps
        /// running on later days, exactly as it would in a game loaded from a
        /// save: dropping it would make the two differ.
        /// </summary>
        public static void RunCalendarHooks(in SimClock clock, Action<Plugin, ScriptException> report)
        {
            foreach (Plugin p in s_Loaded)
            {
                try
                {
                    p.RunCalendarHooks(clock);
                }
                catch (ScriptException e)
                {
                    report?.Invoke(p, e);
                }
            }
        }

        /// <summary>Calls on_unload on every plugin, last loaded first, and disposes them.</summary>
        public static void Clear()
        {
            for (int i = s_Loaded.Count - 1; i >= 0; i--)
            {
                try
                {
                    s_Loaded[i].Unload(s_LoadClock);
                }
                catch (ScriptException e)
                {
                    UnityEngine.Debug.LogWarning("OpenSquare: " + e.Message);
                }

                s_Loaded[i].Dispose();
            }

            s_Loaded.Clear();
            Errors.Clear();
            Changed?.Invoke();
        }

        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Changed = null;
            Clear();
        }
    }

    /// <summary>
    /// Runs the plugins' calendar hooks (on_new_day, on_new_month,
    /// on_new_year) on the main thread, after the ruleset, the scenario,
    /// politics and governance, in package load order. Commands a hook issues
    /// apply at the start of the next tick, like a player's. A failing hook is
    /// logged and posted to the timeline once per message; the city carries on.
    /// </summary>
    [UpdateInGroup(typeof(SimulationTickGroup))]
    [UpdateAfter(typeof(GovernanceSystem))]
    public partial class PluginHookSystem : SystemBase
    {
        readonly HashSet<string> m_Reported = new HashSet<string>(StringComparer.Ordinal);

        protected override void OnCreate()
        {
            RequireForUpdate<SimClock>();
        }

        protected override void OnUpdate()
        {
            if (Plugins.Loaded.Count == 0)
            {
                return;
            }

            SimClock clock = SystemAPI.GetSingleton<SimClock>();
            if (!clock.StartedNewDay)
            {
                return;
            }

            EntityManager em = EntityManager;
            RulesQueries.IsUnlocked = id => RulesStateAccess.IsUnlocked(em, id);
            ScriptWorld.Bind(em); // the plugin API's permission checks see this world (PluginApi.cs)
            long now = clock.CalendarMs;
            Plugins.RunCalendarHooks(clock, (plugin, e) =>
            {
                // Only the report is limited; the plugin keeps running (see Plugins.RunCalendarHooks).
                if (!m_Reported.Add(e.Message))
                {
                    return;
                }

                UnityEngine.Debug.LogError(e.Message);
                ModRuntimeErrors.Record(plugin.PackageId, "plugins", e.Message); // shown next to its package on the Content page (#406)
                NotificationFeed.Post(now, NotificationArea.General, Importance.Warning,
                    // TRANSLATORS: A text in the plugin hook system. {0} is a name (of the plugin)
                    Translations.T("Plugin {0} failed", plugin.Name), e.Message, source: "plugins");
            });
        }
    }
}
