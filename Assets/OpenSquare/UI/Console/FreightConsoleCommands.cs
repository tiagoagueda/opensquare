using System.Collections.Generic;
using System.Globalization;
using System.Text;
using OpenSquare.Commands;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Transport;
using OpenSquare.Simulation.Freight;
using OpenSquare.Simulation.Traffic;
using OpenSquare.Simulation.Transport;
using Unity.Entities;

namespace OpenSquare.UI
{
    /// <summary>The <c>freight</c> console command (#1363; docs/COMMANDS.md): the freight terminals, what they hold, old yards converted and the distances kept from dangerous goods.</summary>
    static partial class FreightConsoleCommands
    {
        internal static void Register()
        {
            ConsoleCommands.Register(new ConsoleCommand
            {
                Name = "freight",
                Usage = "list | sidings | stock <number> | convert <number|all> | zones | dangerous <number> <on|off> | sorting <number> <on|off> | flags [dangerous|chilled on|off] | product [oil|chemicals|food]",
                Help = "Freight terminals: freight list shows each with its number, then the old freight yards with theirs; freight sidings lists the firms' own sidings, whose each is, why one is closed and who pays for it; freight stock <number> what a terminal holds; freight convert <number|all> turns old freight yards into terminals; freight zones lists the places and stores of dangerous goods and the distances kept from them; freight dangerous <number> <on|off> says whether a terminal takes dangerous goods, at each part that can and stands far enough from others; freight sorting <number> <on|off> says whether single wagons are sorted into new trains on its tracks; freight flags <dangerous|chilled> <on|off> sets the marks of the loading places and stores drawn next, and freight product <oil|chemicals|food> what the tanks and racks drawn next are for.",
                Run = Run,
            });
        }

        static string Run(string[] args)
        {
            string verb = args.Length > 0 ? args[0].ToLowerInvariant() : "list";
            bool numbered = verb == "stock" || verb == "convert" || verb == "dangerous" || verb == "sorting";
            if ((!numbered && verb != "list" && verb != "sidings" && verb != "zones" && verb != "flags" && verb != "product") || (numbered && args.Length < 2) || ((verb == "dangerous" || verb == "sorting") && (args.Length < 3 || (args[2].ToLowerInvariant() != "on" && args[2].ToLowerInvariant() != "off"))))
            {
                // TRANSLATORS: console answer when the freight command is not understood; list, sidings, stock, convert, all, zones, flags, dangerous, chilled, on, off, product, oil, chemicals and food are typed as they are.
                return Translations.T("Use: freight list, freight sidings, freight stock <number>, freight convert <number|all>, freight zones, freight dangerous <number> <on|off>, freight sorting <number> <on|off>, freight flags <dangerous|chilled> <on|off> or freight product <oil|chemicals|food>.");
            }

            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null) return Translations.T("No city is open.");
            EntityManager em = world.EntityManager;
            if (verb == "convert") return Convert(em, args[1]);
            if (verb == "list") return List(em);
            if (verb == "sidings") return Sidings(em);
            if (verb == "zones") return Zones(em);
            if (verb == "flags") return Flags(args);
            if (verb == "product") return Product(args);
            if (!FreightQueries.Any(em)) return None();
            if (verb == "sorting") return Sorting(em, args[1], args[2].ToLowerInvariant() == "on");
            return verb == "dangerous" ? Dangerous(em, args[1], args[2].ToLowerInvariant() == "on") : Stock(world, args[1]);
        }

        // TRANSLATORS: console answer of the freight command when the city has no freight terminal (tracks, loading places and stores where goods change between train and lorry).
        static string None() => Translations.T("There are no freight terminals.");

        static bool Number(string text, out int number) => int.TryParse(text.TrimStart('#'), NumberStyles.Integer, CultureInfo.InvariantCulture, out number);

        static string List(EntityManager em)
        {
            var text = new StringBuilder();
            var models = new List<TerminalModel>();
            FreightQueries.Models(em, models);
            models.Sort((a, b) => a.Number.CompareTo(b.Number));
            foreach (TerminalModel m in models)
            {
                FreightTerminal t = em.GetComponentData<FreightTerminal>(FreightQueries.TerminalByNumber(em, m.Number));
                // TRANSLATORS: Console output of freight list, a line for each goods terminal. {0} is its number; {1} its name; {2} how many loading places, {3} how many stores and {4} how many lorry gate lanes it has.
                text.Append(Translations.T("{0}: {1} · loading places {2} · stores {3} · gate lanes {4}", m.Number, FreightQueries.NameOf(t), m.Places.Count, m.Stores.Count, m.GateLanes));
                string missing = RollingRoadLines.GoodsMissing(m);
                if (missing != null) text.Append(" · ").Append(Translations.T(missing));
                if (m.HasRamp) text.Append(" · ").Append(RollingRoadFacts.State(m, RollingRoadCard.Runs(em.World, m.Key)));
                text.Append('\n');
            }

            if (models.Count == 0) text.Append(None()).Append('\n');
            List<Entity> yards = Yards(em, out List<bool> old);
            if (!old.Contains(true)) return text.ToString().TrimEnd();
            // TRANSLATORS: Console output of freight list, a heading: the freight yards that are not terminals yet; "freight convert" is typed as it is.
            text.Append(Translations.T("Old freight yards, for freight convert:")).Append('\n');
            for (int i = 0; i < yards.Count; i++)
            {
                if (old[i]) text.Append(YardLine(i, NameOf(em, yards[i]))).Append('\n');
            }

            return text.ToString().TrimEnd();
        }

        static string Sidings(EntityManager em)
        {
            var lines = new List<string>();
            var models = new List<TerminalModel>();
            FreightQueries.Models(em, models);
            models.Sort((a, b) => a.Number.CompareTo(b.Number));
            foreach (TerminalModel m in models)
            {
                if (m.Firm == 0) continue;
                Entity building = FreightQueries.BuildingById(em, m.Firm);
                bool open = !FreightQueries.FirmIn(em, building, out Core.Economy.Firm firm).Gone;
                lines.Add(FirmSidingFacts.Line(m.Number, firm?.Industry?.Name, building != Entity.Null, open, m.Missing));
            }

            // TRANSLATORS: console answer of the freight sidings command when no firm in the city has a railway siding of its own.
            return lines.Count == 0 ? Translations.T("No firm has a siding of its own.") : string.Join("\n", lines);
        }

        static string YardLine(int index, string text) => $"{(index + 1).ToString(CultureInfo.InvariantCulture)}: {text}";

        static string NameOf(EntityManager em, Entity facility)
        {
            string id = em.GetComponentData<TransportFacility>(facility).Type.ToString();
            return Translations.T(TransportCatalog.Type(id)?.Name ?? id);
        }

        /// <summary>Every freight yard there ever was, by persistent id: a yard keeps its number when another is converted. <paramref name="old"/>: which can be.</summary>
        static List<Entity> Yards(EntityManager em, out List<bool> old)
        {
            var yards = new List<Entity>();
            foreach ((Entity e, TransportFacility f) in TransportEditor.Facilities(em))
            {
                if (TransportCatalog.Type(f.Type.ToString())?.IsFreightYard == true) yards.Add(e);
            }

            yards.Sort((a, b) => PersistentIds.Of(em, a).CompareTo(PersistentIds.Of(em, b)));
            old = yards.ConvertAll(e => YardConversion.CanConvert(em, e));
            return yards;
        }

        static string Stock(World world, string which)
        {
            EntityManager em = world.EntityManager;
            Entity terminal = Number(which, out int number) ? FreightQueries.TerminalByNumber(em, number) : Entity.Null;
            // TRANSLATORS: console answer when no goods terminal has the number typed. {0} is what was typed; "freight list" is typed as it is.
            if (terminal == Entity.Null || !FreightQueries.TryModel(em, terminal, out TerminalModel model)) return Translations.T("There is no freight terminal {0}: see freight list.", which);
            var uses = new List<TerminalUse>();
            var traffic = world.GetExistingSystemManaged<TrafficSystem>();
            traffic?.Freight?.Rooms.Uses(model, traffic.Tick, uses);
            return FreightQueries.NameOf(em.GetComponentData<FreightTerminal>(terminal)) + "\n" + FreightTerminalFacts.StockLines(uses);
        }

        static string Convert(EntityManager em, string which)
        {
            List<Entity> yards = Yards(em, out List<bool> old);
            // TRANSLATORS: console answer of the freight convert command when no old freight yard can become a freight terminal.
            if (!old.Contains(true)) return Translations.T("There is no freight yard to convert.");
            bool all = which.ToLowerInvariant() == "all";
            int one = all || !Number(which, out int number) ? -1 : FreightTerminalFacts.YardAt(old, number);
            // TRANSLATORS: console answer when no old freight yard has the number typed. {0} is what was typed; "freight list" is typed as it is.
            if (!all && one < 0) return Translations.T("There is no old freight yard {0}: see freight list.", which);
            var refused = new StringBuilder();
            int sent = 0;
            for (int i = 0; i < yards.Count; i++)
            {
                if (!old[i] || (!all && i != one)) continue;
                if (YardConversion.Preview(em, yards[i], out string reason) == null)
                {
                    refused.Append('\n').Append(YardLine(i, Translations.T(reason ?? string.Empty)));
                    continue;
                }

                CommandQueue.Enqueue(new ConvertYardCommand(em.GetComponentData<TransportFacility>(yards[i]).Position));
                sent++;
            }

            // TRANSLATORS: console answer of the freight convert command. {0} is how many old freight yards become goods terminals.
            return Translations.N(sent, "Converting {0} freight yard.", "Converting {0} freight yards.") + refused;
        }
    }
}
