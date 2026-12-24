using System;
using OpenSquare.Core.Economy;

namespace OpenSquare.Core.Freight
{
    /// <summary>
    /// Parcels and mail by rail (#1363, 2.19): shares of the goods there are, the same that fly as express and mail
    /// (<see cref="AirShares"/>). Dangerous goods never go as parcels.
    /// </summary>
    public static class ParcelTraffic
    {
        /// <summary>The share of a good's trade that goes as parcels or mail, basis points.</summary>
        public static int ShareBp(GoodDef good) => good == null || good.IsService || good.IsDangerous ? 0 : Math.Min(10_000, good.Air.ExpressBp + good.Air.MailBp);

        /// <summary>Kilograms of a load that go as parcels where there is room for <paramref name="roomKg"/>.</summary>
        public static long PartKg(GoodDef good, long wantedKg, long roomKg) => Math.Max(0, Math.Min(roomKg, EconomyMath.ApplyBp(Math.Max(0, wantedKg), ShareBp(good))));
    }
}
