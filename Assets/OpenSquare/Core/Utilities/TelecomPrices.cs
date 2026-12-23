namespace OpenSquare.Core.Utilities
{
    /// <summary>What a telecom operator charges its subscribers, cents a month (issue #1412).</summary>
    public readonly struct TelecomPrices
    {
        /// <summary>For a fibre line into a home, a shop or a workplace.</summary>
        public readonly long FibreCents;

        /// <summary>For one mobile phone.</summary>
        public readonly long MobileCents;

        public TelecomPrices(long fibreCents, long mobileCents)
        {
            FibreCents = fibreCents;
            MobileCents = mobileCents;
        }
    }
}
