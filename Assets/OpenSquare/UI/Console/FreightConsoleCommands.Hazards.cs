using System.Collections.Generic;
using OpenSquare.Commands;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Localization;
using OpenSquare.Presentation.Transport;
using OpenSquare.Simulation.Freight;
using Unity.Entities;
using UnityEngine;

namespace OpenSquare.UI
{
    /// <summary>Dangerous goods in the <c>freight</c> console command (#1363): the sites that keep others at a distance, and what the places, stores and tanks drawn next are for.</summary>
    static partial class FreightConsoleCommands
    {
        static string Zones(EntityManager em)
        {
            var sites = new List<HazardSite>();
            FreightQueries.HazardSites(em, sites);
            var names = new Dictionary<long, string>();
            var models = new List<TerminalModel>();
            FreightQueries.Models(em, models);
            foreach (TerminalModel m in models)
            {
                string terminal = FreightQueries.NameOf(em.GetComponentData<FreightTerminal>(FreightQueries.TerminalByNumber(em, m.Number)));
                // TRANSLATORS: Console output of freight zones: a part of a railway goods terminal. {0} is the terminal's name, {1} the part, such as "Storage tank".
                void Name(long id, string part) => names[id] = Translations.T("{0}, {1}", terminal, Translations.T(part));
                foreach (TerminalPlace p in m.Places) Name(p.Id, LoadingPlaceKinds.Name(p.Kind));
                foreach (TerminalStore s in m.Stores) Name(s.Id, FreightStorageKinds.Name(s.Kind));
            }

            return HazardFacts.Zones(sites, s => names.TryGetValue(s.Id, out string name) ? name : null);
        }

        static FreightTool Tool() => Object.FindAnyObjectByType<FreightTool>();

        static string Flags(string[] args)
        {
            FreightTool tool = Tool();
            // TRANSLATORS: console answer when a city tool is asked for while no city is open.
            if (tool == null) return Translations.T("No city is open.");
            if (args.Length > 1)
            {
                PlaceFlags flag = args[1].ToLowerInvariant() switch
                {
                    "dangerous" => PlaceFlags.DangerousGoods,
                    "chilled" => PlaceFlags.Reefer,
                    _ => PlaceFlags.None,
                };
                string to = args.Length > 2 ? args[2].ToLowerInvariant() : string.Empty;
                // TRANSLATORS: console answer when the freight flags command is not understood; everything after "Use:" is typed as it is, one of the words in each pair of brackets.
                if (flag == PlaceFlags.None || (to != "on" && to != "off")) return Translations.T("Use: freight flags <dangerous|chilled> <on|off>.");
                tool.Draft.Set(flag, to == "on");
                tool.Again();
            }

            return (tool.Draft.Has(PlaceFlags.DangerousGoods)
                       // TRANSLATORS: Console output of freight flags: what a player draws next at a railway goods terminal.
                       ? Translations.T("Places and stores drawn next take dangerous goods, where their kind can.")
                       // TRANSLATORS: Console output of freight flags: what a player draws next at a railway goods terminal.
                       : Translations.T("Places and stores drawn next take no dangerous goods.")) + "\n" +
                   (tool.Draft.Has(PlaceFlags.Reefer)
                       // TRANSLATORS: Console output of freight flags: what a player draws next at a railway goods terminal.
                       ? Translations.T("Places and stores drawn next take chilled goods, where their kind can.")
                       // TRANSLATORS: Console output of freight flags: what a player draws next at a railway goods terminal.
                       : Translations.T("Places and stores drawn next take no chilled goods."));
        }

        // Whether a terminal that stands takes dangerous goods (#1695), as the switch on its card.
        static string Dangerous(EntityManager em, string which, bool takes)
        {
            Entity terminal = Number(which, out int number) ? FreightQueries.TerminalByNumber(em, number) : Entity.Null;
            if (terminal == Entity.Null) return Translations.T("There is no freight terminal {0}: see freight list.", which);
            string name = FreightQueries.NameOf(em.GetComponentData<FreightTerminal>(terminal));
            DangerousMarks marks = FreightQueries.MarksOf(em, terminal);
            if (marks.Able == 0) return Translations.T(FreightQueries.NothingToMark);
            if (takes && marks.Free == 0 && marks.Marked < marks.Able) return Translations.T(marks.Reason);
            CommandQueue.Enqueue(new SetDangerousGoodsCommand(number, takes));
            return takes
                // TRANSLATORS: Console output of freight dangerous on. {0} is a railway goods terminal's name, {1} how many of its loading places and stores can take dangerous goods, {2} how many it has whose kind could.
                ? Translations.T("{0}: {1} of {2} places and stores can take dangerous goods", name, marks.Marked + marks.Free, marks.Able)
                // TRANSLATORS: Console output of freight dangerous off. {0} is a railway goods terminal's name.
                : Translations.T("{0} takes no dangerous goods", name);
        }

        static string Product(string[] args)
        {
            FreightTool tool = Tool();
            if (tool == null) return Translations.T("No city is open.");
            if (args.Length > 1)
            {
                TankProduct product = args[1].ToLowerInvariant() switch
                {
                    "oil" => TankProduct.Oil,
                    "chemicals" => TankProduct.Chemicals,
                    "food" => TankProduct.Food,
                    _ => TankProduct.None,
                };
                // TRANSLATORS: console answer when the freight product command is not understood; everything after "Use:" is typed as it is, one of the words in the brackets.
                if (product == TankProduct.None) return Translations.T("Use: freight product <oil|chemicals|food>.");
                tool.Draft.Tank = product;
                tool.Again();
            }

            // TRANSLATORS: Console output of freight product: what a player draws next at a railway goods terminal. {0} is what they are for, such as "For chemicals".
            return Translations.T("Tanks and tank wagon racks drawn next: {0}", HazardFacts.Product(tool.Draft.Tank));
        }
    }
}
