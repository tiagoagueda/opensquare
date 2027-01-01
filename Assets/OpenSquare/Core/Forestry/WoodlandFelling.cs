using System;

namespace OpenSquare.Core.Forestry
{
    /// <summary>
    /// What felling wood costs and brings, the same for every way of doing it (issue #1823): clearing an area with the
    /// bulldozer, a road or railway through it, a building, a dam or an airport on it. The fee is the ruleset's for
    /// replanting, by the hectare; roads, rail and other works need the state's permit above <see cref="PermitHectares"/>;
    /// the logs are sold at the price of logs. Pure, tested in .NET.
    /// </summary>
    public static class WoodlandFelling
    {
        /// <summary>Hectares of wood one work may fell without a permit.</summary>
        public const double PermitHectares = 1.0;

        /// <summary>The good the timber is sold as (core.economy's goods.lua).</summary>
        public const string Good = "logs";

        /// <summary>The budget's line for timber sold and for the felling fee.</summary>
        public const string TimberLine = "sale:timber", FeeLine = "construction:woodland";

        /// <summary>The fee for felling that many hectares, cents.</summary>
        public static long FeeCents(double hectares, long centsPerHectare) =>
            !(hectares > 0) || centsPerHectare <= 0 ? 0 : (long)Math.Round(hectares * centsPerHectare);

        /// <summary>What that many tonnes of logs sell for, cents.</summary>
        public static long TimberCents(double tonnes, long centsPerTonne) =>
            !(tonnes > 0) || centsPerTonne <= 0 ? 0 : (long)Math.Round(tonnes * centsPerTonne);

        /// <summary>Whether a work felling this needs the state's permit first: more than <see cref="PermitHectares"/> not allowed yet.</summary>
        public static bool NeedsPermit(ForestStands.Felling felling) => felling != null && NeedsPermit(felling.UnpermittedHectares);

        /// <summary>The same from the hectares not allowed yet.</summary>
        public static bool NeedsPermit(double unpermittedHectares) => unpermittedHectares > PermitHectares + 1e-9;
    }
}
