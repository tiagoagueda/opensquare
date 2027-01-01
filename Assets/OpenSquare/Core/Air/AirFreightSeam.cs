using System;
using System.IO;

namespace OpenSquare.Core.Air
{
    /// <summary>
    /// How a kilogram of air cargo is handled (issue #1421). The values after
    /// <see cref="General"/> are <see cref="Economy.AirShares.Keys"/> in order, one
    /// higher. Part of the save format (by value): append only.
    /// </summary>
    public enum AirTreatment : byte
    {
        General = 0,
        Express = 1,
        Mail = 2,
        Perishables = 3,
        Pharma = 4,
        LiveAnimals = 5,
        Valuables = 6,
        Dangerous = 7,
        Outsize = 8,
    }

    /// <summary>What <see cref="AirTreatment"/> asks for.</summary>
    public static class AirTreatments
    {
        public const int Count = 9;

        /// <summary>The treatment of a place in <see cref="Economy.AirShares.Keys"/>.</summary>
        public static AirTreatment OfKey(int key) => (AirTreatment)(key + 1);

        /// <summary>The room a treatment cannot do without (decision AK4), or null: its goods go with the general cargo.</summary>
        public static AirportPartKind? RoomOf(AirTreatment t)
        {
            switch (t)
            {
                case AirTreatment.Perishables:
                case AirTreatment.Pharma: return AirportPartKind.ColdRoom;
                case AirTreatment.LiveAnimals: return AirportPartKind.AnimalCentre;
                case AirTreatment.Valuables: return AirportPartKind.Vault;
                case AirTreatment.Dangerous: return AirportPartKind.DangerousGoodsRoom;
                default: return null;
            }
        }

        /// <summary>Whether a treatment's goods go in freighters only: outsize pieces, and dangerous goods, which passenger planes may not carry (goods.lua, <c>cargo_aircraft_only</c>).</summary>
        public static bool ByFreighter(AirTreatment t) => t == AirTreatment.Outsize || t == AirTreatment.Dangerous;
    }

    /// <summary>Kilograms of air cargo by treatment: what waits, what a flight carries. Whole kilograms, never below 0.</summary>
    public sealed class AirCargoLoad
    {
        readonly long[] m_Kg = new long[AirTreatments.Count];

        public long this[AirTreatment t]
        {
            get => (int)t < m_Kg.Length ? m_Kg[(int)t] : 0;
            set => m_Kg[(int)t] = Math.Max(0, value);
        }

        public long TotalKg
        {
            get
            {
                long sum = 0;
                foreach (long kg in m_Kg) sum += kg;
                return sum;
            }
        }

        public bool IsEmpty => TotalKg == 0;

        public void Add(AirCargoLoad other)
        {
            if (other == null) return;
            for (int i = 0; i < m_Kg.Length; i++) m_Kg[i] += other.m_Kg[i];
        }

        public void Clear() => Array.Clear(m_Kg, 0, m_Kg.Length);

        public AirCargoLoad Clone()
        {
            var copy = new AirCargoLoad();
            copy.Add(this);
            return copy;
        }

        /// <summary>Writes the number of treatments, then each one's kilograms.</summary>
        public void Write(BinaryWriter w)
        {
            w.Write((byte)m_Kg.Length);
            foreach (long kg in m_Kg) w.Write(kg);
        }

        /// <summary>Reads what <see cref="Write"/> wrote, also with fewer treatments than today's; those it does not know join the general cargo.</summary>
        public static AirCargoLoad Read(BinaryReader r)
        {
            var load = new AirCargoLoad();
            int n = r.ReadByte();
            for (int i = 0; i < n; i++)
            {
                long kg = Math.Max(0, r.ReadInt64());
                load.m_Kg[i < load.m_Kg.Length ? i : 0] += kg;
            }

            return load;
        }

        public override string ToString() => TotalKg + " kg";
    }

    /// <summary>Which of the waiting goods a flight asks for.</summary>
    public enum AirCargoOffer : byte
    {
        /// <summary>What a passenger plane's hold may take: not outsize, not goods for cargo aircraft only.</summary>
        Belly = 0,

        /// <summary>Everything, on a freighter.</summary>
        Freighter = 1,

        /// <summary>Only what needs a freighter: outsize and goods for cargo aircraft only.</summary>
        FreighterOnly = 2,
    }

    /// <summary>A flight as the freight sees it.</summary>
    public struct AirFlight
    {
        /// <summary>The plane's id in the air traffic (saved with it).</summary>
        public long PlaneId;

        /// <summary><see cref="Airport.Number"/>.</summary>
        public int Airport;

        public bool Freighter;

        /// <summary>Whether it is one of an integrator's night wave.</summary>
        public MovementClass Class;

        /// <summary>What its hold takes, kilograms (<see cref="AirportCargo.HoldKg"/>).</summary>
        public long HoldKg;

        /// <summary>
        /// How many real flights the drawn one stands for: the planes keep the movement clock while the economy's
        /// day is a calendar day, so each carries the goods of several. At least 1.
        /// </summary>
        public int StandsFor;

        /// <summary>The most goods it may be given, kilograms.</summary>
        public readonly long RoomKg => HoldKg * Math.Max(1, StandsFor);
    }

    /// <summary>What an airport's cargo did (<see cref="IAirFreight.UseOf"/>): the last whole calendar day, and what waits now.</summary>
    public sealed class AirCargoUse
    {
        /// <summary>Handled in and out over the last whole day: where drawn planes come more than a day apart, a day's part of what they carry.</summary>
        public readonly AirCargoLoad In = new AirCargoLoad(), Out = new AirCargoLoad();

        /// <summary>What of them no plane took in time and went by road.</summary>
        public long ByRoadKg;

        /// <summary>In the sheds waiting for a flight, and how much of it only a freighter can take.</summary>
        public readonly AirCargoLoad Waiting = new AirCargoLoad();

        public long WaitingForFreighterKg;

        public long KgPerDay => In.TotalKg + Out.TotalKg;

        /// <summary>What of it flew.</summary>
        public long FlownKgPerDay => Math.Max(0, KgPerDay - ByRoadKg);
    }

    /// <summary>
    /// The seam between the air traffic and the air trade (issue #1421). The trade
    /// implements it and sets <see cref="AirFreight.Current"/>; the flights call it.
    /// Both run inside the simulation step, so the calls come in the same order on
    /// every machine: planes are asked for in id order. Goods are never made or
    /// lost by a call: what <see cref="Board"/> returned is the plane's until
    /// <see cref="Unload"/>, <see cref="Depart"/> or <see cref="Lost"/>.
    /// </summary>
    public interface IAirFreight
    {
        /// <summary>What waits for a flight at an airport, kilograms by treatment: goods in its sheds to leave, or (<paramref name="inbound"/>) goods beyond the map bound for it. A new object each time.</summary>
        AirCargoLoad Waiting(int airport, bool inbound, AirCargoOffer offer);

        /// <summary>
        /// Puts waiting goods aboard a flight, at most its <see cref="AirFlight.RoomKg"/>, and returns them:
        /// when an arrival is drawn (<paramref name="inbound"/>), or when a plane loads at its stand.
        /// </summary>
        AirCargoLoad Board(in AirFlight flight, bool inbound);

        /// <summary>The plane's inbound goods come off at its stand, at <see cref="AirFlight.Airport"/> (after a diversion not the one they were for).</summary>
        void Unload(in AirFlight flight);

        /// <summary>The plane has left the map with its outbound goods: they are sold.</summary>
        void Depart(in AirFlight flight);

        /// <summary>The plane is gone without landing or leaving (its airport was removed): its goods go back to waiting.</summary>
        void Lost(long planeId);

        /// <summary>What an airport's cargo did, for the panel.</summary>
        AirCargoUse UseOf(int airport);
    }

    /// <summary>Holds the air trade in force. Set by the simulation when a city starts and back to <see cref="None"/> when it ends.</summary>
    public static class AirFreight
    {
        /// <summary>No air trade: nothing waits, planes fly without cargo.</summary>
        public static readonly IAirFreight None = new NoAirFreight();

        static IAirFreight s_Current = None;

        /// <summary>The air trade in force, never null (setting null puts <see cref="None"/> back).</summary>
        public static IAirFreight Current
        {
            get => s_Current;
            set => s_Current = value ?? None;
        }

        sealed class NoAirFreight : IAirFreight
        {
            public AirCargoLoad Waiting(int airport, bool inbound, AirCargoOffer offer) => new AirCargoLoad();

            public AirCargoLoad Board(in AirFlight flight, bool inbound) => new AirCargoLoad();

            public void Unload(in AirFlight flight)
            {
            }

            public void Depart(in AirFlight flight)
            {
            }

            public void Lost(long planeId)
            {
            }

            public AirCargoUse UseOf(int airport) => new AirCargoUse();
        }
    }

    /// <summary>What an airport's flights can lift in a day, both ways (<see cref="AirportCargo.LiftOf"/>): what the flights tell the trade.</summary>
    public struct AirLift
    {
        public long BellyKgPerDay, FreighterKgPerDay;

        /// <summary>The usual movements (landings and take-offs) a calendar day that carry it.</summary>
        public int PassengerMovementsPerDay, FreighterMovementsPerDay;

        public readonly long KgPerDay => BellyKgPerDay + FreighterKgPerDay;
    }
}
