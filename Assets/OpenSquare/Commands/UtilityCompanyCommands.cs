using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Notifications;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Utilities;
using OpenSquare.Simulation.Economy;
using OpenSquare.Simulation.Utilities;
using Unity.Entities;

namespace OpenSquare.Commands
{
    /// <summary>What the utility company's own decisions share (issue #1412): only its player takes them, and only on the layers it may hold.</summary>
    static class UtilityCompany
    {
        /// <summary>Why nobody decides this for the company on <paramref name="layer"/> now, or null.</summary>
        internal static string Refusal(UtilityLayer layer) =>
            CompanyBooks.IsPlayed(CompanyBooks.OfLayer(layer)) ? null : Translations.Mark("Nobody plays this company: it decides on its own.");

        /// <summary>The contract of <paramref name="layer"/> its player decides on, or why not.</summary>
        internal static string Contract(EntityManager em, UtilityLayer layer, out ConcessionContract contract)
        {
            contract = default;
            return Refusal(layer) ?? (ConcessionContracts.TryGet(em, layer, out contract) ? null : Translations.Mark("The company does not run this network."));
        }
    }

    /// <summary>
    /// How well a utility company keeps up a network it runs (issue #1412,
    /// <see cref="ConcessionUpkeep"/>): lean upkeep is cheaper and wears the
    /// network out, and a worn network interrupts customers, which the
    /// contract's service standard punishes.
    /// </summary>
    public sealed class SetConcessionUpkeepCommand : ISimCommand, IOwnedCommand, IValidatedCommand
    {
        public IReadOnlyList<string> OwnersIn(EntityManager em) => CommandOwners.UtilityConcessionaire(Layer);

        public readonly UtilityLayer Layer;
        public readonly ConcessionUpkeep Upkeep;

        /// <summary>Why nothing changed (English, marked for translation), or null.</summary>
        public string Reason { get; private set; }

        public SetConcessionUpkeepCommand(UtilityLayer layer, ConcessionUpkeep upkeep)
        {
            Layer = layer;
            Upkeep = upkeep;
        }

        public string Validate() => CommandLimits.First(
            Layer <= UtilityLayer.TelecomRadio ? null : "Layer is not one the game knows",
            Upkeep <= ConcessionUpkeep.Thorough ? null : "Upkeep is not one the game knows");

        public void Apply(EntityManager entityManager, ulong tick)
        {
            Reason = UtilityCompany.Contract(entityManager, Layer, out ConcessionContract c);
            if (Reason != null) return;
            c.Upkeep = Upkeep;
            ConcessionContracts.Set(entityManager, c);
        }
    }

    /// <summary>
    /// What a utility company says about another term of a concession it holds
    /// (issue #1412): it asks for one, declines one (the contract then ends,
    /// whatever the town chose), or leaves it open. Renewing stays the town's
    /// choice (<see cref="SetConcessionRenewalCommand"/>); it is told.
    /// </summary>
    public sealed class SetConcessionStanceCommand : ISimCommand, IOwnedCommand, IValidatedCommand
    {
        public IReadOnlyList<string> OwnersIn(EntityManager em) => CommandOwners.UtilityConcessionaire(Layer);

        public readonly UtilityLayer Layer;
        public readonly ConcessionStance Stance;

        /// <summary>Why nothing changed (English, marked for translation), or null.</summary>
        public string Reason { get; private set; }

        public SetConcessionStanceCommand(UtilityLayer layer, ConcessionStance stance)
        {
            Layer = layer;
            Stance = stance;
        }

        public string Validate() => CommandLimits.First(
            Layer <= UtilityLayer.TelecomRadio ? null : "Layer is not one the game knows",
            Stance <= ConcessionStance.Declines ? null : "Stance is not one the game knows");

        public void Apply(EntityManager entityManager, ulong tick)
        {
            Reason = UtilityCompany.Contract(entityManager, Layer, out ConcessionContract c);
            if (Reason != null) return;
            if (Stance == ConcessionStance.Asks && !UtilityConcessions.MayRenew(c))
            {
                Reason = c.InDefault
                    ? Translations.Mark("The concessionaire is in default: its contract cannot be renewed.")
                    : Translations.Mark("The rules do not let this contract be renewed.");
                return;
            }

            if (c.Stance == Stance) return;
            c.Stance = Stance;
            ConcessionContracts.Set(entityManager, c);
            if (Stance == ConcessionStance.Open) return;
            var network = new LocalText(UtilityConcessions.LayerName(Layer)); // i18n-ignore: marked in LayerName
            string company = CompanyBooks.OfLayer(Layer).Name;
            NotificationFeed.Post(ConcessionContracts.Now(entityManager) ?? 0, NotificationArea.Utilities, Importance.Notable,
                Stance == ConcessionStance.Asks
                    // TRANSLATORS: A notice to the town. {0} is a company's name (a proper name); {1} is a utility network ("Water supply")
                    ? new LocalText("{0} asks to renew its concession when it ends: {1}.", company, network)
                    // TRANSLATORS: A notice to the town. {0} is a company's name (a proper name); {1} is a utility network ("Water supply")
                    : new LocalText("{0} will not renew its concession when it ends: {1}.", company, network),
                source: "concessions");
        }
    }

    /// <summary>
    /// The bid a utility company stands ready to make for one facility of a
    /// layer (issue #1412): its term and its margin on the building price. It
    /// is among the offers the town sees for such a project
    /// (<see cref="ConcessionContracts.Offers"/>) while the company's cash
    /// pays for building it. A term of 0 withdraws it.
    /// </summary>
    public sealed class SetProjectBidCommand : ISimCommand, IOwnedCommand, IValidatedCommand
    {
        public IReadOnlyList<string> OwnersIn(EntityManager em) => CommandOwners.UtilityConcessionaire(Layer);

        public readonly UtilityLayer Layer;
        public readonly int TermYears;
        public readonly int MarginBp;

        /// <summary>Why nothing changed (English, marked for translation), or null.</summary>
        public string Reason { get; private set; }

        public SetProjectBidCommand(UtilityLayer layer, int termYears, int marginBp)
        {
            Layer = layer;
            TermYears = termYears;
            MarginBp = marginBp;
        }

        public string Validate() => CommandLimits.First(
            Layer <= UtilityLayer.TelecomRadio ? null : "Layer is not one the game knows",
            CommandLimits.Range("TermYears", TermYears, 0, ProjectBidTerms.MaxYears),
            CommandLimits.Range("MarginBp", MarginBp, 0, ProjectBidTerms.MaxMarginBp));

        public void Apply(EntityManager entityManager, ulong tick)
        {
            Reason = UtilityCompany.Refusal(Layer);
            if (Reason != null) return;
            UtilityLayerRule rule = UtilityRules.Current.Layer(Layer);
            if (TermYears > 0 && (rule == null || rule.Owner != UtilityOwner.Municipal || !rule.ConcessionAllowed))
            {
                Reason = Translations.Mark("The rules do not let the town hand this to a concessionaire.");
                return;
            }

            CompanyTerms.Current.SetBid(CommandOwners.LayerKey(Layer), TermYears > 0 ? new ProjectBidTerms { TermYears = TermYears, MarginBp = MarginBp } : (ProjectBidTerms?)null);
        }
    }
}
