using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;
using OpenSquare.Simulation.Freight;
using Unity.Entities;

namespace OpenSquare.Presentation.Transport
{
    /// <summary>A part within reach of several goods terminals makes them one (#2123): said before the click.</summary>
    public sealed partial class FreightToolDraft
    {
        void Joins(EntityManager em, int[] terminals)
        {
            if (!Offer.Allowed || terminals.Length < 2) return;
            Entity stays = FreightQueries.TerminalByNumber(em, terminals[0]);
            if (stays != Entity.Null) Offer.Note += "\n" + FreightToolText.Joins(terminals.Length, FreightQueries.NameOf(em.GetComponentData<FreightTerminal>(stays)));
        }
    }

    public static partial class FreightToolText
    {
        /// <summary>That a part makes this many terminals one, and the name of the one that stays.</summary>
        public static string Joins(int terminals, string name) =>
            // TRANSLATORS: By the cursor while a part of a railway goods terminal is drawn near several terminals (#2123): building it makes them a single one. {0} is how many there are, two or more; {1} is the name the single one has then, such as "Goods terminal 1"
            Translations.N(terminals, "Joins {0} goods terminal into one: {1}", "Joins {0} goods terminals into one: {1}", DisplayUnits.Count(terminals), name);
    }
}
