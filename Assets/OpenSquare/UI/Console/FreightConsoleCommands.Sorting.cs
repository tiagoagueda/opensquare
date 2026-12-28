using OpenSquare.Commands;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Localization;
using OpenSquare.Simulation.Freight;
using Unity.Entities;

namespace OpenSquare.UI
{
    /// <summary>The sorting of wagons in the <c>freight</c> console command (#1364), as the switch on the card.</summary>
    static partial class FreightConsoleCommands
    {
        static string Sorting(EntityManager em, string which, bool sorts)
        {
            Entity terminal = Number(which, out int number) ? FreightQueries.TerminalByNumber(em, number) : Entity.Null;
            if (terminal == Entity.Null || !FreightQueries.TryModel(em, terminal, out TerminalModel model)) return Translations.T("There is no freight terminal {0}: see freight list.", which);
            if (sorts && !model.CanSort) return Translations.T(TerminalModel.NoSorting);
            CommandQueue.Enqueue(new SetWagonSortingCommand(number, sorts));
            string name = FreightQueries.NameOf(em.GetComponentData<FreightTerminal>(terminal));
            return sorts
                // TRANSLATORS: Console output of freight sorting on. {0} is a railway yard's or goods terminal's name.
                ? Translations.T("{0} sorts wagons", name)
                // TRANSLATORS: Console output of freight sorting off. {0} is a railway yard's or goods terminal's name.
                : Translations.T("{0} sorts no wagons", name);
        }
    }
}
