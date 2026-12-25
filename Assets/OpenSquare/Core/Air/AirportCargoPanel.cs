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

        /// <summary>The most of it in a day, were it alone, kilograms; 0 while no shed decides.</summary>
        public readonly long MostKg;

        /// <summary>The room whose lack refuses it (decision AK4); null when it is taken, or refused because nothing gets through.</summary>
        public readonly AirportPartKind? Needs;

        /// <summary>The room <see cref="Needs"/> names stands in a shed, but it or its shed does not work yet.</summary>
        public readonly bool Ordered;

        public CargoGoods(AirTreatment treatment, bool taken, long mostKg, AirportPartKind? needs, bool ordered = false)
        {
            Ordered = ordered;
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
    /// <see cref="AirportCargo.StatusOf"/>'s. Until a first shed has worked every kind is
    /// taken as before (decision T11).
    /// </summary>
    public sealed class AirportCargoPanel
    {
        public AirportCargoStatus Status;

        /// <summary>Whether the airport has any cargo part or freighter stand, or had one that worked: without, the card only says what holds today.</summary>
        public bool HasParts;

        /// <summary>The floor, the docks, the front on the apron and the flights, in that order; empty with no cargo building working.</summary>
        public readonly List<CargoBar> Bars = new List<CargoBar>();

        /// <summary>The day's cargo over the capacity, permille, at most 1000.</summary>
        public int UsePermille;

        public readonly List<CargoGoods> Goods = new List<CargoGoods>();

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
            if (c.Buildings > 0)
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
            p.UsePermille = Permille(s.Use.KgPerDay, c.KgPerDay);
            for (int i = 0; i < AirTreatments.Count; i++)
            {
                var t = (AirTreatment)i;
                bool taken = !s.ShedOpened || c.Takes(t);
                AirportPartKind? room = AirTreatments.RoomOf(t);
                // A room that is there but gets nothing (no flights, say) is no missing room.
                bool lacks = !taken && room != null && c.PoolKg(AirCargoCapacity.PoolOf(t)) == 0;
                p.Goods.Add(new CargoGoods(t, taken, s.ShedOpened ? c.MostKg(t) : 0, lacks ? room : null, lacks && airport.Plan.First(room.Value) != null));
            }

            return p;
        }

        static int Permille(long part, long whole) => whole <= 0 ? 0 : (int)Math.Max(0, Math.Min(1000, Math.Round(part * 1000.0 / whole)));
    }
}
