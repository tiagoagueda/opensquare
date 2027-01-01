using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Air
{
    /// <summary>One of the measures an airport's cargo is limited by (<see cref="AirportCargoPanel.Bars"/>).</summary>
    public readonly struct CargoBar
    {
        public readonly AirCargoLimit Limit;
        public readonly long KgPerDay;

        /// <summary>Its length beside the largest of them, permille.</summary>
        public readonly int Permille;

        /// <summary>Whether this one holds the cargo back.</summary>
        public readonly bool Holds;

        public CargoBar(AirCargoLimit limit, long kgPerDay, int permille, bool holds)
        {
            Limit = limit;
            KgPerDay = kgPerDay;
            Permille = permille;
            Holds = holds;
        }
    }

    /// <summary>Whether an airport takes one kind of goods, and why not (<see cref="AirportCargoPanel.Goods"/>).</summary>
    public readonly struct CargoGoods
    {
        public readonly AirTreatment Treatment;
        public readonly bool Taken;

        /// <summary>The most of it in a day, were it alone, kilograms.</summary>
        public readonly long MostKg;

        /// <summary>The room whose lack refuses it (decision AK4); null when it is taken, or refused because nothing gets through.</summary>
        public readonly AirportPartKind? Needs;

        /// <summary>The room <see cref="Needs"/> names stands in a shed, but it or its shed does not work yet.</summary>
        public readonly bool Ordered;

        /// <summary>The sheds would take it, but only freighters carry it and none can come: it needs a freighter stand.</summary>
        public readonly bool NeedsFreighter;

        public CargoGoods(AirTreatment treatment, bool taken, long mostKg, AirportPartKind? needs, bool ordered = false, bool needsFreighter = false)
        {
            Ordered = ordered;
            NeedsFreighter = needsFreighter;
            Treatment = treatment;
            Taken = taken;
            MostKg = mostKg;
            Needs = needs;
        }
    }

    /// <summary>
    /// The cargo part of an airport's card as pictures (issue #1421;
    /// docs/AVIATION.md "Air cargo"): what limits it as bars on one scale, the day's
    /// use of the capacity, and each kind of goods lit or refused. The numbers are
    /// <see cref="AirportCargo.StatusOf"/>'s. Until a first shed has worked none of them
    /// decides anything (decision T11), so none is shown.
    /// </summary>
    public sealed class AirportCargoPanel
    {
        public AirportCargoStatus Status;

        /// <summary>Whether the airport has any cargo part or freighter stand, or had one that worked: without, the card only says what holds today.</summary>
        public bool HasParts;

        /// <summary>The floor, the docks, the front on the apron and the flights, in that order; empty with no cargo building working, and before a first shed has worked.</summary>
        public readonly List<CargoBar> Bars = new List<CargoBar>();

        /// <summary>The day's cargo over the capacity, permille, at most 1000.</summary>
        public int UsePermille;

        /// <summary>Each kind of goods; empty before a first shed has worked: goods go as before then, by their price (<see cref="Transit.AirFreightShares.FliesWhole"/>).</summary>
        public readonly List<CargoGoods> Goods = new List<CargoGoods>();

        /// <summary>A sort hub or mail centre works, but handles nothing of the city's trade before a first shed has worked.</summary>
        public bool WaitsForShed;

        /// <summary>Whether goods over a border are refused for want of a working bonded zone: the sheds decide, the rules ask for one, and none is open.</summary>
        public bool BondedRefuses;

        /// <summary>A bonded zone is there, but it or its shed does not work yet.</summary>
        public bool BondedOrdered;

        /// <summary>The cargo panel of an airport of parts, or null.</summary>
        public static AirportCargoPanel Of(Airport airport, AerodromeRules rules = null)
        {
            AirportCargoStatus s = AirportCargo.StatusOf(airport, rules);
            if (s == null) return null;
            var p = new AirportCargoPanel { Status = s, HasParts = s.ShedOpened || s.FreighterStandsOnly };
            foreach (AirportPart part in airport.Plan.Parts) p.HasParts |= AirportCargo.Is(part.Kind) || AirportCargo.IsFreighterStand(part);
            AirCargoCapacity c = s.Capacity;
            p.WaitsForShed = !s.ShedOpened && c.Buildings > 0;
            if (s.ShedOpened && c.Buildings > 0)
            {
                long lift = Math.Max(0, c.LiftKgPerDay), scale = Math.Max(Math.Max(c.FloorKgPerDay, c.DocksKgPerDay), Math.Max(c.AirsideKgPerDay, lift));
                void Bar(AirCargoLimit limit, long kg) => p.Bars.Add(new CargoBar(limit, kg, Permille(kg, scale), c.Limit == limit));
                Bar(AirCargoLimit.Floor, c.FloorKgPerDay);
                Bar(AirCargoLimit.TruckDocks, c.DocksKgPerDay);
                Bar(AirCargoLimit.AirsideFace, c.AirsideKgPerDay);
                Bar(AirCargoLimit.Lift, lift);
            }

            p.BondedRefuses = s.ShedOpened && !c.Bonded && (rules ?? AerodromeRules.Current).Cargo.NeedsBonded;
            p.BondedOrdered = !c.Bonded && airport.Plan.First(AirportPartKind.BondedZone) != null;
            if (!s.ShedOpened) return p;
            p.UsePermille = Permille(s.Use.KgPerDay, c.KgPerDay);
            long byFreighter = Transit.AirFreightBook.FreighterRoomOf(airport);
            for (int i = 0; i < AirTreatments.Count; i++)
            {
                var t = (AirTreatment)i;
                long most = c.MostKg(t);
                bool grounded = most > 0 && AirTreatments.ByFreighter(t) && byFreighter <= 0;
                if (AirTreatments.ByFreighter(t)) most = Math.Min(most, byFreighter);
                bool taken = most > 0;
                AirportPartKind? room = AirTreatments.RoomOf(t);
                // A room that is there but gets nothing (no flights, say) is no missing room.
                bool lacks = !taken && !grounded && room != null && c.PoolKg(AirCargoCapacity.PoolOf(t)) == 0;
                p.Goods.Add(new CargoGoods(t, taken, most, lacks ? room : null, lacks && airport.Plan.First(room.Value) != null, grounded));
            }

            return p;
        }

        static int Permille(long part, long whole) => whole <= 0 ? 0 : (int)Math.Max(0, Math.Min(1000, Math.Round(part * 1000.0 / whole)));
    }
}
