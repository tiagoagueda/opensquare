using System;

namespace OpenSquare.Core.Assets
{
    /// <summary>
    /// Which rail units may run coupled as one train (#932, #933): each declares
    /// the coupler at its ends (<c>[vehicle] coupler</c>, <see cref="VehicleSpec.Coupler"/>),
    /// a type ("scharfenberg-10") or a family name ("pendolino"). Two units couple
    /// when both declare one and they are the same, case aside; a unit that
    /// declares none couples only with units of its own model. Pure rules.
    /// </summary>
    public static class Couplers
    {
        /// <summary>
        /// Whether a unit of asset <paramref name="assetA"/> with coupler
        /// <paramref name="couplerA"/> couples with one of <paramref name="assetB"/>
        /// with <paramref name="couplerB"/> (asset ids as the catalog keeps them,
        /// package and id).
        /// </summary>
        public static bool CanCouple(string assetA, string couplerA, string assetB, string couplerB)
        {
            string a = couplerA?.Trim() ?? string.Empty, b = couplerB?.Trim() ?? string.Empty;
            if (a.Length > 0 && b.Length > 0)
            {
                return string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
            }

            return !string.IsNullOrEmpty(assetA) && string.Equals(assetA, assetB, StringComparison.Ordinal);
        }

        /// <summary>The same for two vehicles' specs.</summary>
        public static bool CanCouple(string assetA, VehicleSpec a, string assetB, VehicleSpec b) =>
            CanCouple(assetA, a?.Coupler, assetB, b?.Coupler);
    }
}
