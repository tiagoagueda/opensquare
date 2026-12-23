namespace OpenSquare.Core.Utilities
{
    /// <summary>
    /// What a private telecom operator's customers and running costs are like
    /// (issue #1412), from a ruleset's <c>telecom_operator</c> table (see
    /// docs/RULESETS.md). Prices and costs are cents a month, shares basis
    /// points. The town's and the state's telecommunications do not read it.
    /// </summary>
    public sealed class TelecomOperatorRules
    {
        static TelecomOperatorRules s_Current;

        /// <summary>The running game's; the defaults without a ruleset.</summary>
        public static TelecomOperatorRules Current
        {
            get => s_Current ??= new TelecomOperatorRules();
            set => s_Current = value;
        }

        /// <summary>The customary monthly price of a fibre line: what a new operator charges, and what customers compare its price with.</summary>
        public long FibrePriceCents = 3_000;

        /// <summary>The customary monthly price of a mobile subscription.</summary>
        public long MobilePriceCents = 1_200;

        /// <summary>The most an operator may charge, as a share of the customary price (30 000: three times it).</summary>
        public int MaxPriceBp = 30_000;

        /// <summary>The share of the premises a lit cable reaches that take a line at the customary price.</summary>
        public int FibreTakeUpBp = 6_000;

        /// <summary>The share of the phones a mast serves best that subscribe at the customary price.</summary>
        public int MobileTakeUpBp = 9_000;

        /// <summary>How much of the take-up a price twice the customary one loses; a price half of it gains half as much.</summary>
        public int PriceSensitivityBp = 8_000;

        /// <summary>Phones in each home, thousandths, once everyone carries one.</summary>
        public int PhonesPerHomeMilli = 2_000;

        /// <summary>The share of the year's expected home internet speed that satisfies a mobile subscriber.</summary>
        public int MobileSpeedShareBp = 1_000;

        /// <summary>The share of the mobile take-up left where the cell gives hardly any speed: people still telephone.</summary>
        public int SlowTakeUpBp = 4_000;

        /// <summary>What the backbone's owner charges for each fibre line's traffic.</summary>
        public long BackbonePerLineCents = 400;

        /// <summary>What the backbone's owner charges for each mobile subscription's traffic.</summary>
        public long BackbonePerMobileCents = 100;

        /// <summary>Shops, customer service and billing, for each subscriber.</summary>
        public long StaffPerSubscriberCents = 300;

        public TelecomPrices CustomaryPrices => new TelecomPrices(FibrePriceCents, MobilePriceCents);

        /// <summary>The most either price may be.</summary>
        public TelecomPrices MaxPrices => new TelecomPrices(FibrePriceCents * MaxPriceBp / 10_000, MobilePriceCents * MaxPriceBp / 10_000);

        public TelecomOperatorRules Clone() => (TelecomOperatorRules)MemberwiseClone();
    }
}
