using System;
using System.Collections.Generic;
using OpenSquare.Core.Economy;
using OpenSquare.Core.People;

namespace OpenSquare.Core.Air
{
    /// <summary>
    /// The guests of the hotels on airport land (issue #1451, decision AT6 "a
    /// hotel also takes guests"; docs/AVIATION.md "Terminals"). A few of the
    /// passengers who land (<see cref="AerodromeRules.HotelGuestPermille"/>)
    /// stay at the airport's hotels for one to three nights, as many as the
    /// rooms take, and spend their days in town as the city's hotel guests do
    /// (<see cref="Tourism.PlanDays"/>): sights, meals, shops and events. They
    /// come and leave by plane, so they make no trip to or from the hotel. A
    /// day's parties are drawn from the seed, the airport, the hotel and the
    /// day, so they are the same whenever they are asked for and nothing is saved.
    /// </summary>
    public static class AirportHotels
    {
        /// <summary>Rooms of a hotel that gives no count.</summary>
        public const int DefaultRooms = 300;

        /// <summary>The share of its rooms a hotel lets at most, percent [E].</summary>
        public const int OccupancyMaxPct = 85;

        /// <summary>The longest stay, nights; the average stay and party [E: 60 % one night, 30 % two, 10 % three; 55 % alone, 35 % two, 10 % three].</summary>
        public const int MaxNights = 3;
        public const double AverageNights = 1.5, AverageGuests = 1.55;

        /// <summary>The first of these parties' ids: far above the booking numbers of the city's hotels.</summary>
        public const long FirstPartyId = 1L << 58;

        /// <summary>The parties that come to a hotel a day: the airport's landed passengers' share, split over its open hotels, at most what its rooms take.</summary>
        public static int PartiesPerDay(Airport airport, AirportPart hotel, long day, AerodromeRules rules = null)
        {
            if (airport?.Plan == null || hotel == null || hotel.Kind != AirportPartKind.Hotel || !hotel.IsOpenOn(day)) return 0;
            AerodromeRules r = rules ?? AerodromeRules.Current;
            int hotels = 0;
            foreach (AirportPart p in airport.Plan.Of(AirportPartKind.Hotel))
            {
                if (p.IsOpenOn(day)) hotels++;
            }

            double guests = airport.Capacity.PassengersPerDay * 0.5 * r.HotelGuestPermille / 1_000.0 / hotels;
            int rooms = hotel.Count > 0 ? hotel.Count : DefaultRooms;
            double let = rooms * OccupancyMaxPct / 100.0 / AverageNights;
            return (int)Math.Min(guests / AverageGuests, Math.Min(let, ushort.MaxValue));
        }

        /// <summary>Adds the parties staying at an airport's hotels on a day, from the day they come to the day they leave, in the hotels' order.</summary>
        public static void InTown(Airport airport, int day, uint seed, List<TouristParty> into, AerodromeRules rules = null)
        {
            if (airport?.Plan == null) return;
            foreach (AirportPart hotel in airport.Plan.Of(AirportPartKind.Hotel))
            {
                for (int came = day - MaxNights; came <= day; came++)
                {
                    int n = PartiesPerDay(airport, hotel, came, rules);
                    for (int i = 0; i < n; i++)
                    {
                        ulong draw = Draw(seed, airport.Number, hotel.Id, came, i);
                        int stay = (int)(draw % 100), size = (int)((draw >> 8) % 100);
                        int nights = stay < 60 ? 1 : stay < 90 ? 2 : MaxNights;
                        if (came + nights < day) continue;
                        into.Add(new TouristParty
                        {
                            PartyId = FirstPartyId | (long)(airport.Number & 0x3FFF) << 44 | (long)(hotel.Id & 0x3FFF) << 30 | (long)(came & 0x3FFF) << 16 | (long)i,
                            HotelId = hotel.Id,
                            Hotel = new MapPoint((int)Math.Round(hotel.At.x), (int)Math.Round(hotel.At.z)),
                            Guests = size < 55 ? 1 : size < 90 ? 2 : 3,
                            Purpose = (draw >> 16) % 100 < 60 ? StayPurpose.Business : StayPurpose.Leisure,
                            ArrivesToday = came == day,
                            LeavesToday = came + nights == day,
                        });
                    }
                }
            }
        }

        /// <summary>The parties at the hotels of every airport on a day (<see cref="InTown(Airport, int, uint, List{TouristParty}, AerodromeRules)"/>), airport by airport.</summary>
        public static void InTown(AirportBook book, int day, uint seed, List<TouristParty> into)
        {
            if (book == null) return;
            foreach (Airport a in book.All) InTown(a, day, seed, into);
        }

        /// <summary>The guests who sleep at an airport's hotels the night that starts on a day.</summary>
        public static int GuestsTonight(Airport airport, int day, uint seed)
        {
            var let = new RoomsLet();
            AddNight(airport, day, seed, ref let);
            return let.Guests;
        }

        /// <summary>
        /// What the hotels of every airport let the night that starts on a day, for the tourist tax (issue #1728,
        /// <see cref="EconomyServices.AirportRooms"/>): a room a party, as their rooms are counted
        /// (<see cref="PartiesPerDay"/>), and none for who leaves that day.
        /// </summary>
        public static RoomsLet Night(AirportBook book, int day, uint seed)
        {
            var let = new RoomsLet();
            if (book == null) return let;
            foreach (Airport a in book.All) AddNight(a, day, seed, ref let);
            return let;
        }

        static void AddNight(Airport airport, int day, uint seed, ref RoomsLet let)
        {
            if (airport?.Plan == null) return;
            List<TouristParty> parties = null;
            foreach (AirportPart hotel in airport.Plan.Of(AirportPartKind.Hotel))
            {
                if (!hotel.IsOpenOn(day)) continue;
                if (parties == null) InTown(airport, day, seed, parties = new List<TouristParty>());
                int rooms = hotel.Count > 0 ? hotel.Count : DefaultRooms, taken = 0;
                foreach (TouristParty p in parties)
                {
                    if (p.HotelId != hotel.Id || p.LeavesToday) continue;
                    taken++;
                    let.Guests += p.Guests;
                }

                let.Hotels++;
                let.Rooms += rooms;
                let.OccupiedRooms += Math.Min(taken, rooms); // the draw may pass a very small hotel's rooms
            }
        }

        static ulong Draw(uint seed, int airport, int hotel, int day, int party)
        {
            unchecked
            {
                ulong h = seed * 0x9E3779B97F4A7C15UL + 0x632BE59BD9B4E019UL;
                foreach (int v in new[] { airport, hotel, day, party })
                {
                    h ^= (uint)v;
                    h *= 0xFF51AFD7ED558CCDUL;
                    h ^= h >> 33;
                }

                h *= 0xC4CEB9FE1A85EC53UL;
                return h ^ (h >> 33);
            }
        }
    }
}
