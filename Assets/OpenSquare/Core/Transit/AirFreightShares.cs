using System;
using System.Collections.Generic;
using OpenSquare.Core.Air;
using OpenSquare.Core.Economy;

namespace OpenSquare.Core.Transit
{
    /// <summary>A part of a trade in a good that is handled one way by air (<see cref="AirFreightShares.Of"/>).</summary>
    public readonly struct AirSlice
    {
        public readonly AirTreatment Treatment;

        /// <summary>Its share of the trade, basis points.</summary>
        public readonly int Bp;

        /// <summary>The rest of a good that flies whole: it flies only where flying is cheapest. The other slices are what is sent by air whatever the road costs.</summary>
        public readonly bool Rest;

        /// <summary>The handling all of the good needs besides (medicines by express are cold too); General for none.</summary>
        public readonly AirTreatment Whole;

        /// <summary>Goes on freighters only: outsize pieces and goods for cargo aircraft only.</summary>
        public readonly bool FreighterOnly;

        public AirSlice(AirTreatment treatment, int bp, bool rest, AirTreatment whole, bool freighterOnly)
        {
            Treatment = treatment;
            Bp = bp;
            Rest = rest;
            Whole = whole;
            FreighterOnly = freighterOnly;
        }

        /// <summary>The floor it takes: that of what the whole good needs, else its own.</summary>
        public AirCargoPool Pool => AirCargoCapacity.PoolOf(AirTreatments.RoomOf(Whole) != null ? Whole : Treatment);

        /// <summary>Whether it may lie on the general floor when its own is full or not there: express and mail that need no room.</summary>
        public bool Spills => AirTreatments.RoomOf(Whole) == null && AirTreatments.RoomOf(Treatment) == null;

        /// <summary>Whether an airport has every room it needs (decision AK4).</summary>
        public bool TakenBy(AirCargoCapacity c) =>
            c != null && c.KgPerDay > 0 && HasRoom(c, Whole) && HasRoom(c, Treatment) && c.PoolKg(Pool) + (Spills ? c.PoolKg(AirCargoPool.General) : 0) > 0;

        static bool HasRoom(AirCargoCapacity c, AirTreatment t) => AirTreatments.RoomOf(t) == null || c.PoolKg(AirCargoCapacity.PoolOf(t)) > 0;
    }

    /// <summary>
    /// What of a trade in a good flies from an airport with a cargo shed (issue
    /// #1421, decision T12; docs/ECONOMY.md "Air cargo"). A good worth
    /// <see cref="WholeCentsPerKg"/> a kilogram flies whole, as at every airport,
    /// and its <c>air</c> shares say what part needs which handling; a cheaper one
    /// flies in its listed shares only.
    /// </summary>
    public static class AirFreightShares
    {
        /// <summary>From this price a kilogram a good flies whole, cents.</summary>
        public const long WholeCentsPerKg = 20_00;

        const int All = 10_000;

        /// <summary>Whether a good is worth flying whole.</summary>
        public static bool FliesWhole(GoodDef good) => good.WorldPriceCents * 1000 / Math.Max(1, good.MassKgPerUnit) >= WholeCentsPerKg * 1000;

        /// <summary>What all of a good needs: the dangerous goods room for one with a UN class, else the treatment whose share is the whole good (medicines: the cold room).</summary>
        public static AirTreatment WholeOf(GoodDef good)
        {
            if (good.IsDangerous) return AirTreatment.Dangerous;
            for (int k = 0; k < AirShares.Keys.Length; k++)
            {
                if (good.Air.Get(k) >= All) return AirTreatments.OfKey(k);
            }

            return AirTreatment.General;
        }

        /// <summary>
        /// The slices of a trade in a good, in the order of <see cref="AirShares.Keys"/>, each part once: shares that
        /// together are more than the whole are cut at it. What the whole good needs comes last, with what is left of it.
        /// </summary>
        public static List<AirSlice> Of(GoodDef good)
        {
            var slices = new List<AirSlice>();
            if (good == null || good.IsService || good.Cargo == CargoClass.None) return slices;
            AirTreatment whole = WholeOf(good);
            int left = All, listed = 0;
            for (int k = 0; k < AirShares.Keys.Length; k++)
            {
                AirTreatment t = AirTreatments.OfKey(k);
                int bp = Math.Max(0, good.Air.Get(k));
                if (t == whole)
                {
                    listed = bp;
                    continue;
                }

                bp = Math.Min(bp, left);
                if (bp == 0) continue;
                left -= bp;
                slices.Add(new AirSlice(t, bp, false, whole, good.CargoAircraftOnly || t == AirTreatment.Outsize));
            }

            bool rest = FliesWhole(good);
            int last = rest ? left : Math.Min(left, listed);
            if (last > 0) slices.Add(new AirSlice(whole, last, rest, whole, good.CargoAircraftOnly || whole == AirTreatment.Outsize));
            return slices;
        }
    }

    /// <summary>
    /// The city's airports with a cargo shed as the economy asks them (issue
    /// #1421): what they take and how much more, before any money moves. An airport
    /// is its number (<see cref="ExternalLinkView.Airport"/>). Null in
    /// <see cref="EconomyServices"/>: every airport carries what is worth flying whole, by its runways.
    /// </summary>
    public interface IAirTrade
    {
        /// <summary>Whether it takes any of a good. <paramref name="abroad"/>: beyond the neighbouring regions, where all but the country's own share may need a bonded zone (<see cref="Air.AirCargoRules.DomesticShare"/>).</summary>
        bool Carries(int airport, GoodDef good, bool abroad);

        /// <summary>
        /// Kilograms of a trade of <paramref name="wantedKg"/> it takes now: the good's shares, each with its room, and of a good
        /// that flies whole the rest too, unless <paramref name="sharesOnly"/>. <paramref name="import"/>: flown in, not out.
        /// </summary>
        long RoomKg(int airport, GoodDef good, bool abroad, bool import, long wantedKg, bool sharesOnly);

        /// <summary>Books <paramref name="kg"/> of what <see cref="RoomKg"/> answered for the same trade. Returns how they are handled, <paramref name="kg"/> together.</summary>
        AirCargoLoad Book(int airport, GoodDef good, bool abroad, bool import, long kg, long wantedKg, bool sharesOnly);
    }
}
