namespace OpenSquare.Core.Utilities
{
    /// <summary>One telecom operator's month with the network and customers it has now (issue #1412).</summary>
    public struct TelecomOperatorMonth
    {
        /// <summary>Premises its cables reach and light, and phones its masts serve best (thousandths).</summary>
        public long PremisesReached, PhonesReachedMilli;

        /// <summary>Those that subscribe, thousandths.</summary>
        public long FibreMilli, MobileMilli;

        /// <summary>What subscribers pay, cents.</summary>
        public long BillingCents;

        /// <summary>Keeping up and running its masts and cables: upkeep, site staff and electricity, cents.</summary>
        public long NetworkCents;

        public int Masts;
        public double CableMetres;

        public readonly long SubscribersMilli => FibreMilli + MobileMilli;

        /// <summary>What the backbone's owner charges and what serving its subscribers costs, cents.</summary>
        public readonly long ServiceCents(TelecomOperatorRules rules) =>
            (FibreMilli * (rules.BackbonePerLineCents + rules.StaffPerSubscriberCents) +
             MobileMilli * (rules.BackbonePerMobileCents + rules.StaffPerSubscriberCents)) / 1000;

        /// <summary>All it costs to run, cents.</summary>
        public readonly long CostCents(TelecomOperatorRules rules) => NetworkCents + ServiceCents(rules);

        /// <summary>Counts what a building takes from operator <paramref name="id"/> at <paramref name="prices"/>.</summary>
        public void Add(in TelecomCustomer c, string id, TelecomPrices prices, TelecomOperatorRules rules)
        {
            if (c.FibreOperator == id)
            {
                long milli = TelecomSubscribers.FibreMilli(c, prices, rules);
                PremisesReached += c.Premises;
                FibreMilli += milli;
                BillingCents += milli * prices.FibreCents / 1000;
            }

            if (c.MobileOperator == id)
            {
                long milli = TelecomSubscribers.MobileMilli(c, prices, rules);
                PhonesReachedMilli += c.PhonesMilli;
                MobileMilli += milli;
                BillingCents += milli * prices.MobileCents / 1000;
            }
        }
    }
}
