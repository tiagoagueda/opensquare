using System;
using System.Collections.Generic;
using OpenSquare.Core.Localization;

namespace OpenSquare.Core.Utilities
{
    /// <summary>
    /// One concessionaire's offer to build and run a project (M13 decision 6): who bids, for how
    /// many years, and its total margin on the building price over that term. The city pays the
    /// price and the margin back in equal monthly fees (<see cref="UtilityConcessions.ProjectFee"/>).
    /// </summary>
    public struct ConcessionBid : IEquatable<ConcessionBid>
    {
        /// <summary>The bidder, 1 to <see cref="ConcessionBids.BidderCount"/> (<see cref="ConcessionBids.BidderName"/>); 0 for none named (the ruleset's own terms).</summary>
        public int Bidder;

        /// <summary>The term, years.</summary>
        public int TermYears;

        /// <summary>What the project costs the city over the term on top of the building price, basis points.</summary>
        public int MarginBp;

        public ConcessionBid(int bidder, int termYears, int marginBp)
        {
            Bidder = bidder;
            TermYears = termYears;
            MarginBp = marginBp;
        }

        /// <summary>The monthly fee for a project that cost <paramref name="builtCents"/> to build, cents.</summary>
        public readonly long FeeCents(long builtCents) => UtilityConcessions.ProjectFee(builtCents, MarginBp, TermYears);

        /// <summary>What the city pays over the whole term, cents.</summary>
        public readonly long TotalCents(long builtCents) => FeeCents(builtCents) * Math.Max(1, TermYears) * 12L;

        public readonly bool Equals(ConcessionBid other) => Bidder == other.Bidder && TermYears == other.TermYears && MarginBp == other.MarginBp;

        public override readonly bool Equals(object obj) => obj is ConcessionBid other && Equals(other);

        public override readonly int GetHashCode() => (Bidder * 397 ^ TermYears) * 397 ^ MarginBp;
    }

    /// <summary>
    /// The offers concessionaires make for a project concession (M13 decision 6): two or three
    /// bidders, each with its own term and margin around the ruleset's (<see cref="ConcessionTerms.ProjectTermYears"/>,
    /// <see cref="ConcessionTerms.ProjectMarginBp"/>): a short deal, dear by the month but cheaper in all;
    /// one on the ruleset's terms; a long one, cheaper by the month but dearer in all. Drawn from a seed
    /// made of the world's seed, the facility and its site (<see cref="Seed"/>), with integer arithmetic only,
    /// so every machine of a game draws the same offers and a command can check that the bid it carries
    /// was one of them. Unity-free.
    /// </summary>
    public static class ConcessionBids
    {
        const int BasisPoints = 10_000;
        const int MaxYears = 99;

        /// <summary>How many bidders there are to draw from.</summary>
        public const int BidderCount = 6;

        /// <summary>The bidder that is the game's own utility company, bidding on its player's terms (issue #1412); its name is the governance file's.</summary>
        public const int CompanyBidder = 100;

        /// <summary>The bidders' names, in English marked for translation: generic, from no country.</summary>
        static readonly string[] s_Names =
        {
            // TRANSLATORS: A name or label in the concession bids. Short text: keep the translation short too
            Translations.Mark("Cornerstone Infrastructure"),
            // TRANSLATORS: A name or label in the concession bids. Short text: keep the translation short too
            Translations.Mark("Riverside Works"),
            // TRANSLATORS: A name or label in the concession bids. Short text: keep the translation short too
            Translations.Mark("Keystone Utilities"),
            // TRANSLATORS: A name or label in the concession bids. Short text: keep the translation short too
            Translations.Mark("Meridian Partners"),
            // TRANSLATORS: A name or label in the concession bids. Short text: keep the translation short too
            Translations.Mark("Summit Concessions"),
            // TRANSLATORS: A name or label in the concession bids. Short text: keep the translation short too
            Translations.Mark("Greenfield Holdings"),
        };

        /// <summary>A bidder's name, in English marked for translation; "A concessionaire" for none named.</summary>
        public static string BidderName(int bidder) =>
            // TRANSLATORS: A name or label in the concession bids. Short text: keep the translation short too
            bidder >= 1 && bidder <= s_Names.Length ? s_Names[bidder - 1] : Translations.Mark("A concessionaire");

        /// <summary>
        /// The seed of the offers for a facility of <paramref name="typeId"/> at a site (whole metres): the same
        /// on every machine (no string hash of the runtime's, which differs between runs).
        /// </summary>
        public static ulong Seed(uint worldSeed, string typeId, long xMetres, long zMetres)
        {
            ulong h = 14695981039346656037UL;   // FNV-1a
            if (typeId != null)
            {
                foreach (char ch in typeId)
                {
                    h ^= ch;
                    h *= 1099511628211UL;
                }
            }

            h ^= Mix(worldSeed + 0x9E3779B97F4A7C15UL);
            h = Mix(h ^ (ulong)xMetres);
            h = Mix(h ^ ((ulong)zMetres << 1));
            return h;
        }

        /// <summary>The offers, shortest term first: two or three, never two from the same bidder.</summary>
        public static List<ConcessionBid> Offers(ConcessionTerms terms, ulong seed)
        {
            terms ??= new ConcessionTerms();
            int years = Math.Max(1, Math.Min(MaxYears, terms.ProjectTermYears));
            int margin = Math.Max(0, terms.ProjectMarginBp);
            var draw = new Draw(seed);

            int[] bidders = new int[BidderCount];
            for (int i = 0; i < bidders.Length; i++) bidders[i] = i + 1;
            for (int i = bidders.Length - 1; i > 0; i--)
            {
                int j = draw.Next(i + 1);
                (bidders[i], bidders[j]) = (bidders[j], bidders[i]);
            }

            var offers = new List<ConcessionBid>(3);
            int shortYears = Math.Min(years - 1, Math.Max(1, years * 3 / 5 + draw.Next(3) - 1));
            int shortMargin = Jitter(margin * 3 / 5, ref draw);
            if (shortYears >= 1) offers.Add(new ConcessionBid(bidders[0], shortYears, shortMargin));

            offers.Add(new ConcessionBid(bidders[1], years, Jitter(margin, ref draw)));

            int longYears = Math.Min(MaxYears, Math.Max(years + 1, years * 3 / 2 + draw.Next(3) - 1));
            int longMargin = Jitter(margin * 8 / 5, ref draw);
            if (longYears > years) offers.Add(new ConcessionBid(bidders[2], longYears, longMargin));

            // One time in three only two bid: the short or the long deal is missing.
            if (offers.Count == 3 && draw.Next(3) == 0) offers.RemoveAt(draw.Next(2) == 0 ? 0 : 2);
            return offers;
        }

        /// <summary>Whether <paramref name="bid"/> is one of the offers.</summary>
        public static bool Offered(List<ConcessionBid> offers, in ConcessionBid bid)
        {
            if (offers == null) return false;
            foreach (ConcessionBid o in offers)
            {
                if (o.Equals(bid)) return true;
            }

            return false;
        }

        /// <summary>The offer with the lowest monthly fee for a project of this price; default when there are none.</summary>
        public static ConcessionBid Cheapest(List<ConcessionBid> offers, long builtCents)
        {
            ConcessionBid best = default;
            long fee = long.MaxValue;
            if (offers == null) return best;
            foreach (ConcessionBid o in offers)
            {
                long f = o.FeeCents(builtCents);
                if (f < fee)
                {
                    fee = f;
                    best = o;
                }
            }

            return best;
        }

        /// <summary>A margin within 15 % either way, to the nearest half per cent.</summary>
        static int Jitter(int marginBp, ref Draw draw)
        {
            long v = marginBp + (long)marginBp * (draw.Next(31) - 15) / 100;
            v = (v + 25) / 50 * 50;
            return (int)Math.Max(0, Math.Min(10 * BasisPoints, v));
        }

        static ulong Mix(ulong z)
        {
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return z ^ (z >> 31);
        }

        /// <summary>A SplitMix64 stream: the same numbers on every machine.</summary>
        struct Draw
        {
            ulong m_State;

            public Draw(ulong seed) => m_State = seed;

            /// <summary>A whole number from 0 to <paramref name="below"/> - 1.</summary>
            public int Next(int below)
            {
                m_State += 0x9E3779B97F4A7C15UL;
                return below <= 1 ? 0 : (int)(Mix(m_State) % (ulong)below);
            }
        }
    }
}
