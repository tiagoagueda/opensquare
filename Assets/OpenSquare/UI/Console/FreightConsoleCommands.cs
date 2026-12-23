using OpenSquare.Core.Localization;
using OpenSquare.Simulation.Freight;
using Unity.Entities;

namespace OpenSquare.UI
{
    /// <summary>The <c>freight</c> console command (#1363; docs/COMMANDS.md): the freight terminals, what they hold, old yards converted and the distances kept from dangerous goods.</summary>
    static class FreightConsoleCommands
    {
        internal static void Register()
        {
            ConsoleCommands.Register(new ConsoleCommand
            {
                Name = "freight",
                Usage = "list | stock <number> | convert <number|all> | zones",
                Help = "Freight terminals: freight list shows each with its number; freight stock <number> what one holds; freight convert <number|all> turns old freight yards into terminals; freight zones lists the places and stores of dangerous goods and the distances kept from them.",
                Run = Run,
            });
        }

        static string Run(string[] args)
        {
            string verb = args.Length > 0 ? args[0].ToLowerInvariant() : "list";
            bool numbered = verb == "stock" || verb == "convert";
            if ((!numbered && verb != "list" && verb != "zones") || (numbered && args.Length < 2))
            {
                // TRANSLATORS: console answer when the freight command is not understood; list, stock, convert, all and zones are typed as they are.
                return Translations.T("Use: freight list, freight stock <number>, freight convert <number|all> or freight zones.");
            }

            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null) return Translations.T("No city is open.");
            // TRANSLATORS: console answer of the freight convert command when no old freight yard can become a freight terminal.
            if (verb == "convert") return Translations.T("There is no freight yard to convert.");
            // TRANSLATORS: console answer of the freight command when the city has no freight terminal (tracks, loading places and stores where goods change between train and lorry).
            if (!FreightQueries.Any(world.EntityManager)) return Translations.T("There are no freight terminals.");
            return FreightEditor.NotBuilt;
        }
    }
}
