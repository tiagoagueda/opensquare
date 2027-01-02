using System.Collections.Generic;
using System.Linq;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Modding;
using OpenSquare.Simulation;
using UnityEngine;

namespace OpenSquare.Scripting
{
    /// <summary>
    /// Finds packages, resolves the set for a game and puts its ruleset in
    /// force. A game nobody chose packages for (the one at boot) uses the
    /// core packages and those switched on (latest compatible versions) and
    /// the default ruleset.
    /// </summary>
    public static class GameContent
    {
        /// <summary>The packages of the running game, in load order.</summary>
        public static ModResolution Loaded { get; private set; }

        /// <summary>Assets of the loaded packages that could not be read, with the reason.</summary>
        public static List<string> AssetErrors { get; } = new List<string>();

        /// <summary>
        /// Every package in the base and user folders, except those whose
        /// signature is broken (changed after signing, #361), which are
        /// reported in <paramref name="errors"/> instead. The packages are the
        /// process's shared set (<see cref="InstalledPackages"/>, #1011),
        /// opened again only when the folders change; disposing them is
        /// harmless.
        /// </summary>
        public static List<ModPackage> FindInstalled(List<string> errors)
        {
            List<ModPackage> all = InstalledPackages.Open(errors);
            List<ModPackage> valid = ModSigning.DropInvalid(all, ModTrust.Current, errors);
            PackageLanguages.SeeInstalled(valid); // their text is translated before they are part of a game (#821)
            return valid;
        }

        /// <summary>
        /// Resolves <paramref name="requests"/> (or, when null, the core
        /// packages and those switched on in <see cref="Core.Setup.GameSetup.Current"/>),
        /// loads their rulesets and activates the scenario's, the player's,
        /// that of the map's country (<paramref name="country"/>, #1795) or
        /// the default one. Returns false and fills <paramref name="errors"/>
        /// when the set cannot be loaded, or while content is being installed
        /// or updated from git (#517).
        /// </summary>
        public static bool StartGame(IEnumerable<ModRequest> requests, string scenarioRulesetId, string playerRulesetId, List<string> errors, string country = null)
        {
            if (GitInstaller.AnyJobRunning)
            {
                errors.Add(Core.Localization.Translations.T("Content is being installed or updated from git; start the game when it is done."));
                return false;
            }

            return StartGameNow(requests, scenarioRulesetId, playerRulesetId, errors, country);
        }

        static bool StartGameNow(IEnumerable<ModRequest> requests, string scenarioRulesetId, string playerRulesetId, List<string> errors, string country)
        {
            int firstInstallError = errors.Count;
            List<ModPackage> installed = FindInstalled(errors);
            // Packages that could not be opened are left out; the notice and the Content page say so (#1025).
            List<string> installErrors = errors.Skip(firstInstallError).ToList();
            requests ??= ModRequest.Enabled(installed, Core.Setup.GameSetup.Current.EnabledMods);
            ModResolution resolution = ModResolver.Resolve(installed, requests);
            if (!resolution.Success)
            {
                errors.AddRange(resolution.Errors);
                return false;
            }

            // Only now that the set is known to resolve: a refused load leaves the running scenario in force (#1038).
            Scenarios.Clear();
            return StartResolved(resolution, scenarioRulesetId, playerRulesetId, errors, installErrors: installErrors, country: country);
        }

        /// <summary>
        /// Puts an already resolved set in force, as a game start does: its
        /// rulesets, assets, presets, catalogues, policies and plugins. For
        /// <see cref="PackageSimulationCheck"/> (#409), which checks a package
        /// that need not be installed; games go through <see cref="StartGame"/>.
        /// </summary>
        /// <param name="country">The map's country, whose rules are used when neither a scenario nor the player names any (<see cref="PlaceRuleset"/>); null for an invented map.</param>
        /// <param name="loadCSharp">False leaves trusted C# plugins out (the package check).</param>
        public static bool StartResolved(ModResolution resolution, string scenarioRulesetId, string playerRulesetId, List<string> errors, bool loadCSharp = true, IReadOnlyList<string> installErrors = null, string country = null)
        {
            // This game's content errors, attributed to their packages for the Content page (#406).
            ModRuntimeErrors.Clear();
            List<string> loadedIds = resolution.LoadOrder.Select(p => p.Id).ToList();
            // Packages that could not be read at all, found before the game's own content was loaded (#1025).
            ModRuntimeErrors.RecordAll("install", installErrors, loadedIds);
            int firstLoadError = errors.Count;

            // Rulesets read the clock only for seeded random numbers while loading.
            SimClock clock = SimClock.Create(SimClockSystem.DefaultWorldSeed, GameCalendar.DefaultStartMs);
            List<Ruleset> rulesets = Ruleset.LoadAll(resolution.LoadOrder, clock, errors);
            if (string.IsNullOrEmpty(scenarioRulesetId) && string.IsNullOrEmpty(playerRulesetId) && !string.IsNullOrEmpty(country))
            {
                Core.Regions.PlaceRuleset place = Core.Regions.PlaceRuleset.For(country, Core.Regions.RegionKitCatalog.Load(resolution.LoadOrder, null), rulesets.Select(r => (r.FullId, r.Country)));
                playerRulesetId = place.RulesetId;
                // TRANSLATORS: {0} is the id of the ruleset that is missing, {1} that of the one used instead ("package/ruleset")
                if (place.Missing != null) errors.Add(Core.Localization.Translations.T("The rules of the map's country ({0}) are not loaded: the game uses {1}.", place.Missing, place.RulesetId ?? Rules.DefaultRulesetId));
            }

            Ruleset chosen;
            bool imposed;
            try
            {
                chosen = Rules.Choose(rulesets, scenarioRulesetId, playerRulesetId, out imposed);
            }
            catch (ScriptException e)
            {
                errors.Add(e.Message);
                ModRuntimeErrors.RecordAll("rules", errors.Skip(firstLoadError), loadedIds);
                rulesets.ForEach(r => r.Dispose());
                return false;
            }

            rulesets.Where(r => r != chosen).ToList().ForEach(r => r.Dispose());
            Rules.Activate(chosen, imposed);
            Loaded = resolution;
            PackageLanguages.Use(resolution.LoadOrder);

            // Buildings, props and vehicles from every package. A broken asset is left out, not the game.
            // The same packages as the last game (the main menu's, say) keep its catalogue as it is (#1030).
            AssetErrors.Clear();
            Core.Assets.AssetCatalog.Use(Core.Assets.AssetCatalog.BuildOrReuse(resolution.LoadOrder, AssetErrors));
            // A fresh set of date rules for this game: the last game's go, the packages' [asset_dates] come in.
            Core.Assets.AssetDateOverrides.BeginGame(resolution.LoadOrder, AssetErrors);
            foreach (string e in AssetErrors) Debug.LogWarning("OpenSquare: " + e);

            // Road and railway presets from every package (core.roads has the base game's), after the
            // ruleset so railway presets are checked against its rules. A broken preset is left out and reported.
            var presetErrors = new List<string>();
            Core.Roads.Lanes.RoadPresetLoader.Load(resolution.LoadOrder, presetErrors);
            foreach (string e in presetErrors) Debug.LogWarning("OpenSquare: " + e);

            // Blueprints from every package that lists them (issue #688, docs/MODDING.md "Blueprint files"), after the
            // presets their roads are built from. A broken file is left out and reported.
            var blueprintErrors = new List<string>();
            Core.Blueprints.BlueprintCatalog.Current = Core.Blueprints.BlueprintCatalog.Load(resolution.LoadOrder, blueprintErrors);
            foreach (string e in blueprintErrors) Debug.LogWarning("OpenSquare: " + e);

            // Parallel-network templates from every package that lists them (issue #708, docs/MODDING.md "Parallel template
            // files"). A broken file is left out and reported; a strand whose preset or asset is missing says so when laid.
            var templateErrors = new List<string>();
            Core.Networks.Parallel.ParallelTemplates.UsePackages(Core.Networks.Parallel.ParallelTemplateCatalog.Load(resolution.LoadOrder, templateErrors));
            foreach (string e in templateErrors) Debug.LogWarning("OpenSquare: " + e);

            // Transport types and tunnel profiles from every package (issue #79; core.transport has the base
            // game's, always loaded first). A broken file or type is left out and reported.
            var transportErrors = new List<string>();
            Core.Transport.TransportContent.Current = Core.Transport.TransportContent.Load(resolution.LoadOrder, transportErrors);
            foreach (string e in transportErrors) Debug.LogWarning("OpenSquare: " + e);

            // The build dock's categories, tabs and where tools go (issue #459): the game's own, then each package's
            // dock files. A broken file or entry is left out and reported.
            var dockErrors = new List<string>();
            Core.Dock.DockCatalog.Current = Core.Dock.DockContent.Load(resolution.LoadOrder, dockErrors);
            foreach (string e in dockErrors) Debug.LogWarning("OpenSquare: " + e);

            // Pictures the packages ship for the dock, managers, lenses and advisors (issue #468).
            Core.Pictures.ShippedPictures.Use(resolution.LoadOrder);

            // City names by country (issue #626, docs/MAPS.md "City names"). A broken file is left out and reported.
            var nameErrors = new List<string>();
            Core.Naming.CityNameCatalog.Current = Core.Naming.CityNameCatalog.Load(resolution.LoadOrder, nameErrors);
            // Street names by country (issue #627, docs/MAPS.md "Street names"), the same way.
            Core.Naming.StreetNameCatalog.Current = Core.Naming.StreetNameCatalog.Load(resolution.LoadOrder, nameErrors);
            // Names of people, firms and districts by culture (#774) and region kits (#771, docs/MODDING.md "Region kits"), the same way.
            Core.Naming.CultureNameCatalog.Current = Core.Naming.CultureNameCatalog.Load(resolution.LoadOrder, nameErrors);
            // Which world region each country and place is in (#962, world-regions/places.toml), before the kits that use it.
            Core.Regions.RegionPlaces.Current = Core.Regions.RegionPlaces.Load(resolution.LoadOrder, nameErrors);
            // The building tradition of each country and time zone, and the sign conventions the kits pick from (#962).
            Core.Zoning.StylePlaces.Current = Core.Zoning.StylePlaces.Load(resolution.LoadOrder, nameErrors);
            Core.Roads.SignConventions.Current = Core.Roads.SignConventions.Load(resolution.LoadOrder, nameErrors);
            Core.Regions.RegionKitCatalog.Use(Core.Regions.RegionKitCatalog.Load(resolution.LoadOrder, nameErrors));
            // The regions' calendars of festive lights and city events (#761, #785, calendars/*.toml), which kits name.
            Core.Festivities.RegionCalendars.Use(Core.Festivities.RegionCalendars.Load(resolution.LoadOrder, nameErrors));
            // The wild plants of each kind of climate (#956, vegetation/*.toml), drawn over the land cover.
            Core.Terrain.VegetationCatalog.Current = Core.Terrain.VegetationCatalog.Load(resolution.LoadOrder, nameErrors);
            // The shapes of the ground each climate and rock makes on invented maps (#961, landforms/*.toml).
            Core.Terrain.LandformCatalog.Current = Core.Terrain.LandformCatalog.Load(resolution.LoadOrder, nameErrors);
            foreach (string e in nameErrors) Debug.LogWarning("OpenSquare: " + e);

            // Achievements from every package (docs/ACHIEVEMENTS.md). A broken file is left out and reported.
            var achievementErrors = new List<string>();
            Core.Achievements.AchievementCatalog.Current = Core.Achievements.AchievementCatalog.Build(resolution.LoadOrder, achievementErrors);
            foreach (string e in achievementErrors) Debug.LogWarning("OpenSquare: " + e);

            // The steps of a career game: the last package that names a career file decides (docs/RULESETS.md "Features"). A broken file is left out and reported.
            var careerErrors = new List<string>();
            Core.Setup.CareerMilestones.Use(Core.Setup.CareerMilestones.Load(resolution.LoadOrder, careerErrors));
            foreach (string e in careerErrors) Debug.LogWarning("OpenSquare: " + e);

            // Goods and industries from every package, and the economy's rules from the ruleset.
            int before = errors.Count;
            GoodsCatalog catalog = EconomyContent.LoadCatalog(resolution.LoadOrder, clock, errors);
            List<FiscalProfile> profiles = EconomyContent.LoadFiscalProfiles(resolution.LoadOrder, clock, errors);
            EconomySession.Reset();
            EconomySession.Prepare(errors.Count == before ? catalog : null,
                new RulesetFiscalRules(chosen, FiscalProfile.For(profiles, chosen.FullId), clock));
            EconomyContent.RegisterStats();

            // Public service types from every package (docs/design/SERVICES.md). A broken file is left out and reported.
            var serviceErrors = new List<string>();
            Core.Services.ServiceRegistry.Current = ServiceContent.LoadRegistry(resolution.LoadOrder, clock, serviceErrors);
            foreach (string e in serviceErrors) Debug.LogWarning("OpenSquare: " + e);

            // Utility line and facility types from every package (issue #78; core.utilities has the base game's).
            // A broken file is left out and reported; with none at all the built-in table stays.
            var utilityErrors = new List<string>();
            Core.Utilities.UtilityCatalog.Use(UtilityContent.Load(resolution.LoadOrder, clock, utilityErrors));
            foreach (string e in utilityErrors) Debug.LogWarning("OpenSquare: " + e);

            // Policies, built in and from every package (docs/POLITICS.md "Policies"); none in force until enacted
            // or read from the save. A broken file is left out and reported.
            var policyErrors = new List<string>();
            Core.Politics.Policies.PolicySession.BeginGame(PolicyContent.Load(resolution.LoadOrder, policyErrors));
            foreach (string e in policyErrors) Debug.LogWarning("OpenSquare: " + e);

            // General Lua plugins, in load order. A broken plugin is left out and reported, not the game.
            Plugins.Load(resolution.LoadOrder, clock);
            foreach (string e in Plugins.Errors) Debug.LogWarning("OpenSquare: " + e);

            // Trusted C# plugins (#368): only code signed by a key the player trusts, and allowed by them.
            // Anything else is reported on the Content page, never loaded quietly.
            if (loadCSharp)
            {
                TrustedPlugins.Load(resolution.LoadOrder);
                foreach (string e in TrustedPlugins.Errors) Debug.LogWarning("OpenSquare: " + e);
            }
            else
            {
                TrustedPlugins.Clear(); // the package check (#409) never runs C#: its references are checked from metadata
            }

            ModRuntimeErrors.RecordAll("rules", errors.Skip(firstLoadError), loadedIds); // rulesets, goods, fiscal profiles
            ModRuntimeErrors.RecordAll("assets", AssetErrors, loadedIds);
            ModRuntimeErrors.RecordAll("road presets", presetErrors, loadedIds);
            ModRuntimeErrors.RecordAll("transport types", transportErrors, loadedIds);
            ModRuntimeErrors.RecordAll("build dock", dockErrors, loadedIds);
            ModRuntimeErrors.RecordAll("city names", nameErrors, loadedIds);
            ModRuntimeErrors.RecordAll("achievements", achievementErrors, loadedIds);
            ModRuntimeErrors.RecordAll("services", serviceErrors, loadedIds);
            ModRuntimeErrors.RecordAll("utilities", utilityErrors, loadedIds);
            ModRuntimeErrors.RecordAll("policies", policyErrors, loadedIds);
            ModRuntimeErrors.RecordAll("plugins", Plugins.Errors, loadedIds);
            ModRuntimeErrors.RecordAll("plugins", TrustedPlugins.Errors, loadedIds);

            // Assets an achievement unlocks stay out of the pickers, growth and purchases until the
            // game has it (docs/ACHIEVEMENTS.md "Unlocks"). Last, after anything that resets the date
            // rules for the new game, and after them in deciding order: a date override speaks first.
            Core.Assets.AssetAvailability.AddRule(Core.Achievements.AchievementAssetRule.Instance);
            Core.Assets.AssetAvailability.RulesChanged();
            return true;
        }

        /// <summary>
        /// Starts a scenario: resolves the packages, finds the scenario
        /// (<c>package/id</c>), imposes its ruleset and queues the command that
        /// locks its features. Returns false and fills <paramref name="errors"/>
        /// when it cannot. The UI also applies <see cref="Scenario.StartCalendarMs"/>
        /// to the game setup.
        /// </summary>
        public static bool StartScenario(IEnumerable<ModRequest> requests, string scenarioId, List<string> errors)
        {
            if (GitInstaller.AnyJobRunning)
            {
                errors.Add(Core.Localization.Translations.T("Content is being installed or updated from git; start the game when it is done."));
                return false;
            }

            List<ModPackage> installed = FindInstalled(errors);
            requests ??= ModRequest.Enabled(installed, Core.Setup.GameSetup.Current.EnabledMods);
            ModResolution resolution = ModResolver.Resolve(installed, requests);
            if (!resolution.Success)
            {
                errors.AddRange(resolution.Errors);
                return false;
            }

            SimClock clock = SimClock.Create(SimClockSystem.DefaultWorldSeed, GameCalendar.DefaultStartMs);
            List<Scenario> scenarios = Scenario.LoadAll(resolution.LoadOrder, clock, errors);
            Scenario chosen = scenarios.FirstOrDefault(s => s.FullId == scenarioId);
            scenarios.Where(s => s != chosen).ToList().ForEach(s => s.Dispose());
            if (chosen == null)
            {
                errors.Add($"scenario '{scenarioId}' is not loaded (loaded: {(scenarios.Count == 0 ? "none" : string.Join(", ", scenarios.Select(s => s.FullId)))})");
                return false;
            }

            // Its own rules, seat and towns (issue #1414) are checked before anything of the running game is touched.
            if (!Fits(chosen, resolution.LoadOrder, clock, errors) ||
                !StartGame(resolution.LoadOrder.Select(p => new ModRequest(p.Id)), chosen.RulesetId, null, errors))
            {
                chosen.Dispose();
                return false;
            }

            Rules.ApplyScenario(chosen.ExtraRules);
            Scenarios.Activate(chosen);
            Scenarios.MarkStarting();
            // The scenario's asset_dates, in force from the first day (saved with the game from then on).
            Core.Assets.AssetDateOverrides.Game.Set(Core.Assets.AssetDateSource.Scenario, chosen.FullId, chosen.AssetDates);
            OpenSquare.Commands.CommandQueue.EnqueueFromRules(chosen.BeginCommand());
            return true;
        }

        /// <summary>Whether a scenario's own keys fit its ruleset (<see cref="Scenario.ApplyTo"/>), tried on a copy of the ruleset nobody plays with.</summary>
        static bool Fits(Scenario scenario, IReadOnlyList<ModPackage> packages, in SimClock clock, List<string> errors)
        {
            if (!scenario.HasOwnRules) return true;
            Ruleset trial = null;
            try
            {
                trial = NeighbourRules.Load(packages, scenario.RulesetId, clock);
                if (trial != null) scenario.ApplyTo(trial, packages, clock); // a ruleset that is not there is StartGame's error
                return true;
            }
            catch (System.Exception e) when (e is ScriptException || e is ModException)
            {
                errors.Add(e.Message);
                return false;
            }
            finally
            {
                trial?.Dispose();
            }
        }

        /// <summary>
        /// Puts a scenario's own rules (issue #1414) over the ruleset in force without starting the scenario: for the
        /// scenario editor, whose city may hold the scenario's company. False, with the reason in
        /// <paramref name="errors"/>, when they do not fit. A scenario that is not among the game's packages adds nothing.
        /// </summary>
        public static bool ApplyScenarioRules(string scenarioId, List<string> errors)
        {
            if (Loaded == null) return true;
            var unread = new List<string>();
            SimClock clock = SimClock.Create(SimClockSystem.DefaultWorldSeed, GameCalendar.DefaultStartMs);
            List<Scenario> scenarios = Scenario.LoadAll(Loaded.LoadOrder, clock, unread);
            try
            {
                Scenario chosen = scenarios.FirstOrDefault(s => s.FullId == scenarioId);
                if (chosen == null)
                {
                    Debug.LogWarning($"OpenSquare: scenario '{scenarioId}' is not loaded, so its own rules are not in force. {string.Join(" ", unread)}");
                    return true;
                }

                Rules.ApplyScenario(chosen.ExtraRules);
                return true;
            }
            catch (ScriptException e)
            {
                errors.Add(e.Message);
                return false;
            }
            finally
            {
                scenarios.ForEach(s => s.Dispose());
            }
        }

        /// <summary>
        /// The community packages the command line names for a game started without the menu
        /// (<c>-osmods</c>, #983), or null when it names none. Set by the UI, which reads the player's
        /// settings for <c>-osmods last</c>.
        /// </summary>
        public static System.Func<string[]> LaunchPackages = () => null;

        /// <summary>The parsed asset files are kept between launches (#1030), beside the thumbnails' cache.</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void UseAssetCache() => Core.Assets.ParsedAssetCache.Folder = System.IO.Path.Combine(Application.persistentDataPath, "Cache", "Assets");

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void StartDefaultGame()
        {
            if (Rules.Current != null)
            {
                return;
            }

            // -osmods (#983): -osmap, -osrealmap and -osnewmap load these packages as a new game from the
            // menu would; their asset dates and real-world landmarks follow from the same load order.
            string[] asked = LaunchPackages?.Invoke();
            if (asked != null) Core.Setup.GameSetup.Current.EnabledMods = asked;

            // Only the core packages and those switched on (#514): a package just installed from git or a
            // repository, still off, does not run. Not held back by a git job (the main menu may start its
            // update at the same moment): the game must have rules from the first frame. Signed folder
            // packages are read into memory by their signature check, so an update cannot change them under it.
            var errors = new List<string>();
            if (StartGameNow(null, null, null, errors, Core.Terrain.MapSession.Current?.Territory?.Country))
            {
                Core.Setup.GameSetup.Current.Achievements = GameAchievements.ForNewGame(false);
                Debug.Log($"OpenSquare: packages {string.Join(", ", Loaded.LoadOrder)}; rules {Rules.Current.FullId}");
            }

            if (asked != null)
            {
                var loaded = new HashSet<string>(Loaded?.LoadOrder.Select(p => p.Id) ?? Enumerable.Empty<string>());
                foreach (string id in asked.Where(id => !loaded.Contains(id)))
                {
                    Debug.LogWarning($"OpenSquare: -osmods: package '{id}' is not installed, so not loaded");
                }
            }

            foreach (string e in errors)
            {
                Debug.LogWarning("OpenSquare: " + e);
            }
        }
    }
}
