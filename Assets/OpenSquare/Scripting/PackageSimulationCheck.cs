using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Modding;
using OpenSquare.Core.Notifications;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Terrain;
using OpenSquare.Simulation;
using OpenSquare.Simulation.Utilities;
using OpenSquare.Simulation.Zoning;
using Unity.Core;
using Unity.Entities;
using UnityEngine;

namespace OpenSquare.Scripting
{
    /// <summary>
    /// The headless simulation tick of verified compatibility (#409): puts a
    /// package's content in force as a game start does
    /// (<see cref="GameContent.StartResolved"/>: rulesets, assets, presets,
    /// catalogues, policies, Lua plugins), with the core packages and what it
    /// depends on, in a throwaway world on an empty small flat map, and runs
    /// <c>ticks</c> simulation ticks of every game system (simulation,
    /// commands, scripting), catching exceptions and the errors systems log.
    /// The clock starts so that a new year begins half way, so day, month and
    /// year hooks all run (#592).
    /// The same run without the package goes first, and what fails there too
    /// is not counted against it.
    ///
    /// <para>Unity only, and slow next to <see cref="ModVerification"/>: it
    /// runs from the test (PackageSimulationCheckTests), the editor menu and
    /// <c>-executeMethod OpenSquare.Editor.PackageCheckMenu.RunFromCommandLine</c>,
    /// never on install. A trusted C# plugin's code (#592) runs in the check's
    /// world, its systems ticking with the game's, when it may run for whoever
    /// runs the check (signed by a key they trust and allowed, as in a game),
    /// or when they ask for it (<c>runCSharp</c>, <c>-osruncsharp</c>): the
    /// code is not sandboxed, so a repository's maintainer never runs it
    /// unasked. Not covered: presentation
    /// (rendering, audio, UI panels), and what only a built city reaches
    /// (an empty map has no roads, buildings or people for the content to act on).
    /// It replaces the content in force, so it refuses to run in play mode;
    /// afterwards the sessions are reset and no game is loaded.</para>
    /// </summary>
    public static class PackageSimulationCheck
    {
        public const int DefaultTicks = 300;
        public const int MaxTicks = 20_000;

        /// <summary>Most failures reported (a system failing every tick would give thousands).</summary>
        public const int MaxFailures = 50;

        static readonly string[] GameAssemblies = { "OpenSquare.Simulation", "OpenSquare.Commands", "OpenSquare.Scripting" };

        /// <summary>
        /// Runs the check. Returns the failures (empty when it passes), in the
        /// form of <see cref="ModVerification.Check"/>, and adds what was run to <paramref name="log"/>.
        /// </summary>
        /// <param name="installed">Packages to take the core packages and dependencies from; the package itself need not be among them.</param>
        /// <param name="runCSharp">
        /// Run the package's C# code even when it is unsigned or not allowed
        /// (its author checking a build; whoever runs the check vouches for
        /// it). False: it runs only when it would load in a game here.
        /// </param>
        /// <param name="loadAssembly">Tests: replaces <see cref="Assembly.Load(byte[])"/> (<see cref="TrustedPlugins.Load"/>).</param>
        public static List<string> Run(ModPackage package, IReadOnlyCollection<ModPackage> installed, int ticks, List<string> log,
            bool runCSharp = false, Func<byte[], Assembly> loadAssembly = null)
        {
            if (package == null) throw new ArgumentNullException(nameof(package));
            log ??= new List<string>();
            if (Application.isPlaying)
            {
                return new List<string> { $"{package.Id}: the simulation check replaces the game's content, so it does not run while a game is playing" };
            }

            if (MapSession.HasMap)
            {
                return new List<string> { $"{package.Id}: the simulation check needs no map open (it opens its own)" };
            }

            ticks = Math.Max(1, Math.Min(MaxTicks, ticks));
            List<ModPackage> pool = (installed ?? Array.Empty<ModPackage>())
                .Where(p => p.Id != package.Id)
                .Append(package)
                .ToList();
            List<ModRequest> core = pool.Where(p => p.Manifest.IsCore && p.Id != package.Id).Select(p => p.Id).Distinct().Select(id => new ModRequest(id)).ToList();

            ModResolution withPackage = ModResolver.Resolve(pool, core.Append(ModRequest.Exactly(package.Id, package.Version)));
            if (!withPackage.Success)
            {
                return withPackage.Errors.Select(e => $"{package.Id}: simulation check: {e}").Take(MaxFailures).ToList();
            }

            ModResolution baseline = ModResolver.Resolve(pool, core);
            List<string> before = baseline.Success ? RunOnce(baseline, ticks, null, null) : new List<string>();
            List<string> ids = withPackage.LoadOrder.Select(p => p.Id).ToList();
            var known = new HashSet<string>(before, StringComparer.Ordinal);
            CSharpCode code = CSharpCode.For(package, runCSharp, loadAssembly);
            List<string> failures = RunOnce(withPackage, ticks, package.Id, code)
                .Where(f => !known.Contains(f))
                .Where(f => ModRuntimeErrors.Attribute(f, ids) == null || ModRuntimeErrors.Attribute(f, ids) == package.Id)
                .Distinct()
                .Take(MaxFailures)
                .ToList();
            log.Add($"simulation: {ticks} ticks of every game system on an empty {MapSide:0} m map with {string.Join(", ", ids)}, across a new year{code.Note}"
                    + (before.Count > 0 ? $"; {before.Count} problems of the core packages alone were not counted" : string.Empty));
            return failures;
        }

        const float MapSide = 1024f;

        /// <summary>
        /// Whether and how the checked package's C# code runs (#592): with the
        /// player's own permissions and trusted keys, as in a game, or vouched
        /// for by whoever runs the check. <see cref="Note"/> is what the log says.
        /// </summary>
        sealed class CSharpCode
        {
            /// <summary>A key id for the check's own permission, never saved: who runs the check vouches for the code.</summary>
            const string VouchedKey = "package-check";

            ModPackage m_Package;
            TrustedCodeConsents m_Consents;
            Func<ModPackage, CodeSignature> m_Signatures;
            Func<byte[], Assembly> m_LoadAssembly;

            public string Note { get; private set; } = string.Empty;

            public bool Runs => m_Package != null;

            public static CSharpCode For(ModPackage package, bool vouched, Func<byte[], Assembly> loadAssembly)
            {
                var code = new CSharpCode();
                if (!TrustedCode.HasCode(package)) return code;
                if (!TrustedPlugins.Supported)
                {
                    code.Note = "; its C# code not run (this build cannot load C#)";
                    return code;
                }

                if (vouched)
                {
                    CodeSignature signature = CodeSignature.Trusted(VouchedKey, "package check");
                    var consents = new TrustedCodeConsents();
                    TrustedCodeCheck check = TrustedCode.Check(package, consents, signature);
                    if (!consents.Grant(check) && !check.CanLoad)
                    {
                        code.Note = "; its C# code not run: " + string.Join(" ", check.Reasons);
                        return code;
                    }

                    code.m_Consents = consents;
                    code.m_Signatures = _ => signature;
                    code.Note = "; its C# code run, as asked (not sandboxed)";
                }
                else
                {
                    TrustedCodeCheck check = TrustedCode.Check(package, TrustedPlugins.Consents);
                    if (!check.CanLoad)
                    {
                        code.Note = "; its C# code not run, as it would not load in a game here (" + string.Join(" ", check.Reasons)
                                    + "); -osruncsharp runs it anyway";
                        return code;
                    }

                    code.m_Consents = TrustedPlugins.Consents;
                    code.Note = "; its C# code run, allowed as in a game";
                }

                code.m_Package = package;
                code.m_LoadAssembly = loadAssembly;
                return code;
            }

            /// <summary>Loads the code into the check's world: its plugins' OnLoad runs, and the systems they add tick with the game's.</summary>
            public void Load(World world, List<string> failures, Action<string> log)
            {
                if (!Runs) return;
                var errors = new List<string>();
                TrustedPlugins.Load(new[] { m_Package }, errors, world, m_Consents, m_Signatures, log, m_LoadAssembly);
                failures.AddRange(errors);
            }
        }

        /// <summary>One run: content in force, world made, ticks stepped, everything torn down. What failed, one line each.</summary>
        static List<string> RunOnce(ModResolution resolution, int ticks, string packageId, CSharpCode code)
        {
            var failures = new List<string>();
            void OnLog(string message, string stack, LogType type)
            {
                if ((type == LogType.Exception || type == LogType.Error) && failures.Count < MaxFailures * 4)
                {
                    failures.Add((message ?? string.Empty).Split('\n')[0]);
                }
            }

            World world = null;
            ResetSessions();
            Application.logMessageReceived += OnLog;
            try
            {
                var errors = new List<string>();
                if (!GameContent.StartResolved(resolution, null, null, errors, loadCSharp: false))
                {
                    failures.AddRange(errors);
                    return failures;
                }

                failures.AddRange(errors);
                foreach (ModRuntimeError e in ModRuntimeErrors.All) failures.Add(e.Message);

                MapSession.Open(new TerrainMap(MapDefinition.Create(MapSide, MapSide, 8f), new FlatHeightSource(10f)), "Package check");
                world = new World("Package check");
                List<Type> systems = DefaultWorldInitialization.GetAllSystems(WorldSystemFilterFlags.Default)
                    .Where(t => GameAssemblies.Contains(t.Assembly.GetName().Name)).ToList();
                DefaultWorldInitialization.AddSystemsToRootLevelSystemGroups(world, systems);
                world.GetExistingSystemManaged<SimulationTickGroup>().RateManager = null; // one tick per update
                SimulationSystemGroup group = world.GetExistingSystemManaged<SimulationSystemGroup>();
                group.SortSystems();

                // A new game's clock, set so that a year (and with it a month and a day) starts half way through the run.
                SimClock probe = SimClock.Create(SimClockSystem.DefaultWorldSeed, GameCalendar.DefaultStartMs);
                long midnight = GameCalendar.ToMilliseconds(GameCalendar.YearOf(GameCalendar.DefaultStartMs) + 1, 1, 1);
                long start = midnight - (long)probe.CalendarMsPerTick * (ticks / 2);
                EntityManager em = world.EntityManager;
                using (EntityQuery q = em.CreateEntityQuery(typeof(SimClock)))
                {
                    Entity clock = q.IsEmpty ? em.CreateEntity(typeof(SimClock)) : q.GetSingletonEntity();
                    em.SetComponentData(clock, SimClock.Create(SimClockSystem.DefaultWorldSeed, start));
                }

                // The package's C# plugins (#592), into this world: what OnLoad throws and what their systems throw counts.
                code?.Load(world, failures, m => { });

                double elapsed = 0;
                int errorsBefore = ModRuntimeErrors.All.Count;
                for (int i = 0; i < ticks && failures.Count < MaxFailures * 4; i++)
                {
                    elapsed += SimConstants.TickSeconds;
                    world.SetTime(new TimeData(elapsed, SimConstants.TickSeconds));
                    try
                    {
                        group.Update();
                    }
                    catch (Exception e)
                    {
                        failures.Add($"tick {i + 1}: {e.GetType().Name}: {e.Message.Split('\n')[0]}");
                        break; // a world that threw out of its update is not stepped further
                    }
                }

                // Plugin hooks that failed while ticking (#406).
                foreach (ModRuntimeError e in ModRuntimeErrors.All.Skip(errorsBefore))
                {
                    failures.Add(e.Message.StartsWith(e.PackageId ?? "\0", StringComparison.Ordinal) || e.PackageId == null ? e.Message : $"{e.PackageId}: {e.Message}");
                }
            }
            catch (Exception e) when (!(e is OutOfMemoryException))
            {
                failures.Add($"{packageId ?? "core"}: the simulation check failed: {e.GetType().Name}: {e.Message.Split('\n')[0]}");
            }
            finally
            {
                TrustedPlugins.Clear(); // OnUnload, and their systems out of the world, while it is still there
                Application.logMessageReceived -= OnLog;
                if (world != null && world.IsCreated) world.Dispose();
                Plugins.Clear();
                Scenarios.Clear();
                Rules.Clear();
                MapSession.Close();
                ResetSessions();
            }

            return failures;
        }

        /// <summary>What a new game and leaving a city reset (UI/GameFlow.cs), so a run starts as a new game and leaves nothing behind.</summary>
        static void ResetSessions()
        {
            CommandQueue.Clear();
            NotificationFeed.Clear();
            GameSession.IsScenarioEditor = false;
            GameSession.TerraformSpent = 0;
            Core.Rules.ScenarioDraft.Current = null;
            Core.Economy.EconomySession.Reset();
            Core.People.CityMarkets.Reset();
            Core.Territory.NeighbourSession.Clear();
            NationalAssets.Reset();
            CompanyAccounts.Reset();
            CompanyTerms.Reset();
            Core.Utilities.TelecomOperators.Reset();
            UtilityStatus.Clear();
            PoliticsSession.Reset();
            GovernanceSession.EndGame();
            PlotService.Clear();
            SanitationSession.Reset();
        }
    }
}
