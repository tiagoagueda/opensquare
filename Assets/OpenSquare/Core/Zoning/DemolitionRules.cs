using System;
using OpenSquare.Core.Economy;

namespace OpenSquare.Core.Zoning
{
    /// <summary>What is known of a building the city wants to pull down (<see cref="DemolitionRules"/>).</summary>
    public struct DemolitionFacts
    {
        public OwnerKind Owner;

        /// <summary>It is finished: a building site has nobody in it and is not paid for.</summary>
        public bool Finished;

        /// <summary>A household lives in it or a firm works in it.</summary>
        public bool InUse;

        /// <summary>It is abandoned, burnt out or destroyed.</summary>
        public bool Ruin;

        public float FloorAreaM2;
        public float PlotAreaM2;
    }

    /// <summary>
    /// What the city owes the owner of a building it pulls down (issue #1792,
    /// decided 28 December 2026; docs/design/LAND.md, "Demolition"): a finished
    /// private building in use is paid at its value (<see cref="LandSale.PriceCents"/>,
    /// as the city would sell it; an expropriation adds its procedure). Public,
    /// empty, abandoned and ruined buildings and building sites cost nothing.
    /// Pure.
    /// </summary>
    public static class DemolitionRules
    {
        /// <summary>The budget's line for what owners are paid.</summary>
        public const string Line = "property:demolition";

        /// <summary>What the owner is owed, cents; 0 for a building that comes down free.</summary>
        public static long CompensationCents(in DemolitionFacts b) =>
            b.Finished && b.InUse && !b.Ruin && BuildingOwnership.KeepsAccount(b.Owner) ? LandSale.PriceCents(b.FloorAreaM2, b.PlotAreaM2) : 0;

        /// <summary>
        /// What each home of an owner-occupied building brings its owner, cents:
        /// the value shared over its <paramref name="homes"/> (never fewer than
        /// the <paramref name="owners"/> living there). What is left over, for
        /// the flats let or empty and the rounding, goes to the building's account.
        /// </summary>
        public static long ShareCents(long compensationCents, int homes, int owners) =>
            Math.Max(0, compensationCents) / Math.Max(1, Math.Max(homes, owners));

        /// <summary>What an owner keeps of its share once the bank has its mortgage back; a bank owed more than that writes the rest off, so nobody pays to lose a home.</summary>
        public static long ToOwnerCents(long shareCents, long mortgageCents) => Math.Max(0, HomeSales.Equity(shareCents, mortgageCents));
    }
}
