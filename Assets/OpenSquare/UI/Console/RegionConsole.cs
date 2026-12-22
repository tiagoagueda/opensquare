using System;
using System.Collections.Generic;
using System.Linq;
using OpenSquare.Commands;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Regions;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;

namespace OpenSquare.UI
{
    /// <summary>
    /// The <c>regions</c> console command (#962): which world regions' content
    /// the game shows, and, in sandbox mode, showing more of them or every
    /// region (<see cref="SetWorldRegionsCommand"/>). Not a cheat: it is the
    /// new-game page's choice, made later.
    /// </summary>
    public static class RegionConsole
    {
        public static void Register() => ConsoleCommands.Register(new ConsoleCommand
        {
            Name = "regions",
            Usage = "[all|place|<region>,<region>...]",
            Help = "Shows which world regions' buildings and vehicles the game uses; in sandbox mode, adds regions to the place's (or every region), or goes back to the place's.",
            Run = Run,
        });

        // After the console's own commands (SubsystemRegistration).
        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.AfterAssembliesLoaded)]
        static void RegisterAtStart() => Register();

        /// <summary>A region's name in the player's language.</summary>
        public static string Name(string id) => id switch
        {
            // TRANSLATORS: The name of a world region whose buildings and vehicles a game uses (new-game page, regions command). Short text: keep the translation short too
            WorldRegions.Europe => Translations.T("Europe"),
            // TRANSLATORS: The name of a world region whose buildings and vehicles a game uses (new-game page, regions command). Short text: keep the translation short too
            WorldRegions.NorthAmerica => Translations.T("North America"),
            // TRANSLATORS: The name of a world region whose buildings and vehicles a game uses (new-game page, regions command). Short text: keep the translation short too
            WorldRegions.LatinAmerica => Translations.T("Latin America and the Caribbean"),
            // TRANSLATORS: The name of a world region whose buildings and vehicles a game uses (new-game page, regions command). Short text: keep the translation short too
            WorldRegions.EastAsia => Translations.T("East Asia"),
            // TRANSLATORS: The name of a world region whose buildings and vehicles a game uses (new-game page, regions command). Short text: keep the translation short too
            WorldRegions.SouthEastAsia => Translations.T("South-East Asia"),
            // TRANSLATORS: The name of a world region whose buildings and vehicles a game uses (new-game page, regions command). Short text: keep the translation short too
            WorldRegions.SouthAsia => Translations.T("South Asia"),
            // TRANSLATORS: The name of a world region whose buildings and vehicles a game uses (new-game page, regions command). Short text: keep the translation short too
            WorldRegions.MiddleEast => Translations.T("Middle East and North Africa"),
            // TRANSLATORS: The name of a world region whose buildings and vehicles a game uses (new-game page, regions command). Short text: keep the translation short too
            WorldRegions.Africa => Translations.T("Sub-Saharan Africa"),
            // TRANSLATORS: The name of a world region whose buildings and vehicles a game uses (new-game page, regions command). Short text: keep the translation short too
            WorldRegions.Oceania => Translations.T("Oceania"),
            _ => id ?? string.Empty,
        };

        /// <summary>The regions a game shows, in words: "every region" or their names.</summary>
        public static string Shown(GameSetup setup)
        {
            if (setup == null || setup.AllRegions || setup.Regions == null || setup.Regions.Length == 0 || setup.Regions.Length >= WorldRegions.Count)
            {
                // TRANSLATORS: Fills {0} of "This game uses the buildings and vehicles of {0}." when every world region is in use
                return Translations.T("every region");
            }

            return string.Join(", ", setup.Regions.Select(Name));
        }

        static string Run(string[] args)
        {
            if (!MapSession.HasMap) return Translations.T("No map is open.");
            GameSetup setup = GameSetup.Current;
            bool sandbox = setup.Mode == GameMode.Sandbox;
            if (args.Length == 0)
            {
                // TRANSLATORS: Console output of the regions command. {0} is a list of world regions, or "every region"
                string shown = Translations.T("This game uses the buildings and vehicles of {0}.", Shown(setup));
                string ids = string.Join(", ", WorldRegions.Ids);
                return sandbox
                    // TRANSLATORS: Console output of the regions command. {0} is a list of region ids such as europe, africa
                    ? shown + "\n" + Translations.T("Add regions with: regions all, or regions <id>,<id> ({0}); go back with: regions place.", ids)
                    : shown + "\n" + Translations.T("The map's place decides; only a sandbox game adds regions.");
            }

            string word = args[0].ToLowerInvariant();
            if (word == "place")
            {
                CommandQueue.Enqueue(new SetWorldRegionsCommand(Array.Empty<string>(), false, true));
                return Translations.T("Going back to the regions of the map's place.");
            }

            if (!sandbox) return Translations.T("The map's place decides; only a sandbox game adds regions.");
            if (word == "all")
            {
                CommandQueue.Enqueue(new SetWorldRegionsCommand(Array.Empty<string>(), true, false));
                return Translations.T("Using the buildings and vehicles of every region.");
            }

            var picks = new List<string>();
            foreach (string part in string.Join(",", args).Split(new[] { ',', ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string id = part.Trim().ToLowerInvariant();
                // TRANSLATORS: Console output of the regions command. {0} is what the player typed, {1} the region ids
                if (!WorldRegions.IsId(id)) return Translations.T("{0} is not a world region. Use one of: {1}.", part, string.Join(", ", WorldRegions.Ids));
                if (!picks.Contains(id)) picks.Add(id);
            }

            CommandQueue.Enqueue(new SetWorldRegionsCommand(picks.ToArray(), false, false));
            // TRANSLATORS: Console output of the regions command. {0} is a list of world regions
            return Translations.T("Adding {0} to the map's regions.", string.Join(", ", picks.Select(Name)));
        }
    }
}
