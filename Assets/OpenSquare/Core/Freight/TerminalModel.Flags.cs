using System;
using OpenSquare.Core.Economy;

namespace OpenSquare.Core.Freight
{
    /// <summary>What goods ask of the places and stores they pass through (#1363, 2.11): sockets for chilled ones, the dangerous goods flag for dangerous ones.</summary>
    public static class FlaggedGoods
    {
        /// <summary>
        /// The flags a place and a store need for a good travelling as <paramref name="stock"/>. Liquids and gas in tanks need
        /// none: their rack and tank are built for one product. A good that is not known asks for what its class says.
        /// </summary>
        public static PlaceFlags NeedsOf(GoodDef good, StockClass stock)
        {
            if (StockClasses.ProductOf(stock) != TankProduct.None) return PlaceFlags.None;
            PlaceFlags needs = stock == StockClass.Chilled || good?.Cargo == CargoClass.Refrigerated ? PlaceFlags.Reefer : PlaceFlags.None;
            return good != null && good.IsDangerous ? needs | PlaceFlags.DangerousGoods : needs;
        }

        // The two flags as a number from 0 to 3, and sets of such numbers as bits (1 << number): what TerminalStock counts by.
        internal const int Kinds = 4;

        internal static int KindOf(PlaceFlags flags) => ((flags & PlaceFlags.Reefer) != 0 ? 1 : 0) | ((flags & PlaceFlags.DangerousGoods) != 0 ? 2 : 0);

        /// <summary>Whether a place or store with these flags may hold any of a set of kinds of goods.</summary>
        internal static bool HoldsAny(PlaceFlags flags, int kinds)
        {
            int has = KindOf(flags);
            for (int kind = 0; kind < Kinds; kind++)
            {
                if ((kinds & (1 << kind)) != 0 && (has & kind) == kind) return true;
            }

            return false;
        }
    }

    /// <summary>Why a terminal does not take a good whole, the nearest to taking it last.</summary>
    public enum GoodRefusal : byte
    {
        /// <summary>It does take it.</summary>
        None = 0,
        NoPlace = 1,
        /// <summary>A place there takes it, but no wagon carries it on this gauge.</summary>
        NoWagon = 2,
        /// <summary>A place takes it and a wagon carries it, but the track is too short for a train with that wagon (<see cref="TerminalModel.IsTooLong"/>).</summary>
        TooLong = 3,
        /// <summary>A place takes it and a wagon carries it, but its stores lack the flags it needs, or it has no pens for animals.</summary>
        NoStore = 4,
    }

    public sealed partial class TerminalModel
    {
        /// <summary>
        /// Whether its stores allow a good to be taken as a class: always but for dangerous goods, which need the flag at a store
        /// of the class too. With no such store at all, what stands beside the place itself is enough. Animals (#1365) always
        /// need pens: none wait on the ramp.
        /// </summary>
        public bool StoresTake(GoodDef good, StockClass stock)
        {
            if (stock == StockClass.Livestock) return HasPens;
            PlaceFlags needs = FlaggedGoods.NeedsOf(good, stock);
            if ((needs & PlaceFlags.DangerousGoods) == 0) return true;
            bool any = false;
            foreach (TerminalStore s in Stores)
            {
                if (s.CapKg <= 0 || !FreightStorageKinds.Keeps(s.Kind, s.Product, stock, Parcels)) continue;
                if ((s.Flags & needs) == needs) return true;
                any = true;
            }

            return !any;
        }

        /// <summary>Whether animals can wait there for their train or lorry (#1365).</summary>
        public bool HasPens
        {
            get
            {
                foreach (TerminalStore s in Stores)
                {
                    if (s.CapKg > 0 && FreightStorageKinds.Keeps(s.Kind, s.Product, StockClass.Livestock, Parcels)) return true;
                }

                return false;
            }
        }

        /// <summary>Whether it takes a good whole as this very class, one way.</summary>
        public bool TakesAs(GoodDef good, StockClass stock, FreightDirection direction) =>
            good != null && !Parcels && stock != StockClass.None && HasWagon(stock) && AnyPlace(good, stock, direction) && StoresTake(good, stock);

        /// <summary>Why it does not take a good whole, one way (<see cref="Takes"/>): for its card.</summary>
        public GoodRefusal WhyNot(GoodDef good, FreightDirection direction)
        {
            if (Takes(good, direction)) return GoodRefusal.None;
            GoodRefusal why = GoodRefusal.NoPlace;
            if (good == null || Parcels) return why;
            foreach (StockClass s in new[] { StockClass.Box, StockClass.Trailer, StockClasses.Of(good, false) })
            {
                if (s == StockClass.None || !AnyPlace(good, s, direction)) continue;
                GoodRefusal here = HasWagon(s) ? GoodRefusal.NoStore : IsTooLong(s) ? GoodRefusal.TooLong : GoodRefusal.NoWagon;
                if (here > why) why = here;
            }

            return why;
        }

        /// <summary>Whether one of its places takes a good, but every store of the classes the place works lacks the flags for it: for that place's card.</summary>
        public bool LacksStoreFor(in TerminalPlace place, GoodDef good)
        {
            PlaceRule rule = FreightPlaceRules.Current.Of(place.Kind);
            if (rule == null || !rule.Takes(good, place.Flags, place.Product)) return false;
            bool refused = false;
            foreach (StockClass s in new[] { StockClass.Box, StockClass.Trailer, StockClasses.Of(good, false) })
            {
                if (s == StockClass.None || !rule.Works(s, place.Product)) continue;
                if (StoresTake(good, s)) return false;
                refused = true;
            }

            return refused;
        }

        /// <summary>
        /// Whether lorries with dangerous goods may ride its rolling road (never explosives): a ramp and a lorry park where they
        /// wait both have the flag. Without a lorry park they may not: there is nowhere for them to stand.
        /// </summary>
        public bool RollingRoadTakesDangerous
        {
            get
            {
                bool ramp = false, park = false;
                foreach (TerminalPlace p in Places) ramp |= p.Kind == LoadingPlaceKind.RollingRoadRamp && (p.Flags & PlaceFlags.DangerousGoods) != 0;
                foreach (TerminalStore s in Stores) park |= s.Kind == FreightStorageKind.LorryPark && s.Bays > 0 && (s.Flags & PlaceFlags.DangerousGoods) != 0;
                return ramp && park;
            }
        }

        /// <summary>As <see cref="CapKg"/>, counting only the stores and places that may hold any of these kinds of goods (<see cref="FlaggedGoods"/>).</summary>
        internal long CapKgFor(StockClass stock, int kinds)
        {
            long kg = 0;
            foreach (TerminalStore s in Stores)
            {
                if (FreightStorageKinds.Keeps(s.Kind, s.Product, stock, Parcels) && FlaggedGoods.HoldsAny(s.Flags, kinds)) kg += s.CapKg;
            }

            foreach (TerminalPlace p in Places)
            {
                PlaceRule rule = FreightPlaceRules.Current.Of(p.Kind);
                if (rule != null && rule.Works(stock, p.Product) && FlaggedGoods.HoldsAny(p.Flags, kinds)) kg += FreightPlaceRules.BufferKg(p.Kind) * Math.Max(0, p.Positions);
            }

            return kg;
        }

        /// <summary>
        /// Kilograms of the stores and places that may hold goods of a class of these kinds, or of the class that shares its
        /// stores (<see cref="FreightStorageKinds.SharesWith"/>) of those: each counted once (#1695).
        /// </summary>
        internal long CapKgShared(StockClass stock, int kinds, StockClass other, int otherKinds)
        {
            long kg = 0;
            foreach (TerminalStore s in Stores)
            {
                if ((FreightStorageKinds.Keeps(s.Kind, s.Product, stock, Parcels) && FlaggedGoods.HoldsAny(s.Flags, kinds)) ||
                    (FreightStorageKinds.Keeps(s.Kind, s.Product, other, Parcels) && FlaggedGoods.HoldsAny(s.Flags, otherKinds))) kg += s.CapKg;
            }

            foreach (TerminalPlace p in Places)
            {
                PlaceRule rule = FreightPlaceRules.Current.Of(p.Kind);
                if (rule == null) continue;
                if ((rule.Works(stock, p.Product) && FlaggedGoods.HoldsAny(p.Flags, kinds)) || (rule.Works(other, p.Product) && FlaggedGoods.HoldsAny(p.Flags, otherKinds)))
                    kg += FreightPlaceRules.BufferKg(p.Kind) * Math.Max(0, p.Positions);
            }

            return kg;
        }
    }
}
