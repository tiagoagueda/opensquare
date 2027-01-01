using System;
using System.Collections.Generic;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Services;
using Unity.Collections;
using Unity.Mathematics;
using Random = Unity.Mathematics.Random;

namespace OpenSquare.Core.People
{
    /// <summary>
    /// Sends the day's shopping and going-out trips to real places (issues
    /// #297 and #1863). <see cref="DayPlanner"/> plans them to the household's
    /// places (<see cref="Household.Shops"/>, <see cref="Household.Leisure"/>);
    /// this pass, run once the day's trips are sorted, gives each its own, and
    /// the trip home after it leaves from there:
    /// <list type="bullet">
    /// <item>Shopping: a shop that sells to households, open when the person gets there (<see cref="TripVenues.TryPick"/>);
    /// with none, out of the map by the road or railway nearest home.</item>
    /// <item>Night outs (leaving from 22:00, or before 06:00): a bar or club, else a restaurant still open.</item>
    /// <item>Evening outings (from 18:00): half of them (<see cref="EveningOutPercent"/>, a draw by person and day)
    /// to a restaurant, else a bar; the others as by day.</item>
    /// <item>Daytime outings: a park, sports ground, library... in reach (<see cref="LeisurePlaces.TryPick"/>).</item>
    /// <item>With none of these, a walk near home (<see cref="WalkNear"/>), on foot; so too a shopping trip on a map with no way out.</item>
    /// </list>
    /// So no trip goes to a place that is not there. School trips already go
    /// to the school of each child (<see cref="Person.School"/>). The trips
    /// are saved with the schedule, so nothing else is.
    /// </summary>
    public static class TripDestinations
    {
        /// <summary>Stream of the draw that sends an evening outing to a restaurant rather than the park.</summary>
        public const uint StreamId = 0x50454F11u;

        /// <summary>Stream of where a walk near home goes.</summary>
        public const uint WalkStreamId = 0x50454F17u;

        /// <summary>
        /// The id of a household's shops or leisure place when none is in
        /// reach: the place is at home, and each trip there finds its own. Also
        /// the id of a walk near home.
        /// </summary>
        public const int NoPlace = -1;

        /// <summary>How far a walk near home goes, metres.</summary>
        public const int WalkFromMetres = 250, WalkToMetres = 600;

        public const int EveningMinute = 18 * 60;
        public const int NightMinute = 22 * 60;

        /// <summary>Night outs leaving before this minute (after midnight) count as night outs too.</summary>
        public const int EarlyMorningMinute = 6 * 60;

        /// <summary>Share of evening outings that go to a restaurant or bar rather than the park.</summary>
        public const int EveningOutPercent = 50;

        /// <summary>
        /// Rewrites the shopping and leisure trips of <paramref name="trips"/>
        /// (sorted by <see cref="DayPlanner.DepartureOrder"/>, so the picks and
        /// the venues' load never depend on job order) and their trips home.
        /// <paramref name="leisure"/>: the city's parks and the like, if any.
        /// <paramref name="wayOut"/>: where someone leaves the map from a home,
        /// <see cref="PlaceRef.None"/> when they cannot. <paramref name="dry"/>:
        /// whether a walk can go to a place (all of them by default).
        /// Returns how many outbound trips found a shop, a venue or a leisure place.
        /// </summary>
        public static int Resolve(NativeArray<TripRequest> trips, TripVenues venues, uint worldSeed, LeisurePlaces leisure = null,
            Func<float3, PlaceRef> wayOut = null, Func<float2, bool> dry = null)
        {
            var pending = new Dictionary<(ulong, uint, PlaceKind), (PlaceRef place, bool walk)>();
            int moved = 0;
            for (int i = 0; i < trips.Length; i++)
            {
                TripRequest t = trips[i];
                if (t.Purpose == TripPurpose.Home)
                {
                    var back = (t.PersonId, t.HouseholdId, t.From.Kind);
                    if ((t.From.Kind == PlaceKind.Shops || t.From.Kind == PlaceKind.Leisure) && pending.TryGetValue(back, out (PlaceRef place, bool walk) from))
                    {
                        t.From = from.place;
                        if (from.walk) t.CarAvailable = 0;
                        trips[i] = t;
                        pending.Remove(back);
                    }

                    continue;
                }

                bool shopping = t.Purpose == TripPurpose.Shopping && t.To.Kind == PlaceKind.Shops;
                bool outing = t.Purpose == TripPurpose.Leisure && t.To.Kind == PlaceKind.Leisure;
                if (!shopping && !outing) continue;

                var key = (t.PersonId, t.HouseholdId, t.To.Kind);
                bool walk = false;
                if (venues != null && TryVenue(t, venues, worldSeed, out PlaceRef place))
                {
                    moved++;
                }
                else if (shopping)
                {
                    place = wayOut?.Invoke(t.From.Position) ?? PlaceRef.None;
                    walk = !place.IsSet;
                }
                else if (leisure != null && !IsNight(t)
                    && leisure.TryPick(t.From.Position.x, t.From.Position.z, t.PersonId, worldSeed, math.max(1, (int)t.Weight), out ServicePoint park))
                {
                    place = new PlaceRef(PlaceKind.Leisure, park.Id, new float3(park.X, 0f, park.Z));
                    moved++;
                }
                else
                {
                    place = default;
                    walk = true;
                }

                if (walk)
                {
                    place = new PlaceRef(t.To.Kind, NoPlace, WalkNear(t.From.Position, GameCalendar.DayNumber(t.DepartCalendarMs), t.PersonId, worldSeed, dry));
                    t.CarAvailable = 0;
                }

                t.To = place;
                trips[i] = t;
                pending[key] = (place, walk);
            }

            return moved;
        }

        static int MinuteOf(in TripRequest t) =>
            (int)((t.DepartCalendarMs - GameCalendar.DayNumber(t.DepartCalendarMs) * GameCalendar.MsPerDay) / GameCalendar.MsPerMinute);

        static bool IsNight(in TripRequest t)
        {
            int minute = MinuteOf(t);
            return minute >= NightMinute || minute < EarlyMorningMinute;
        }

        /// <summary>
        /// Where a walk near home goes: <see cref="WalkFromMetres"/> to
        /// <see cref="WalkToMetres"/> away, in a direction by person and day, or
        /// the first one clockwise from it that <paramref name="dry"/> allows;
        /// just round the corner when none is.
        /// </summary>
        public static float3 WalkNear(float3 home, long day, ulong person, uint worldSeed, Func<float2, bool> dry = null)
        {
            Random draw = SimRandom.ForKey(worldSeed, WalkStreamId, day, person);
            int first = draw.NextInt(0, s_Ways.Length);
            float metres = draw.NextInt(WalkFromMetres, WalkToMetres + 1);
            for (int k = 0; k < s_Ways.Length; k++)
            {
                float2 at = home.xz + s_Ways[(first + k) % s_Ways.Length] * metres;
                if (dry == null || dry(at)) return new float3(at.x, 0f, at.y);
            }

            return new float3(home.x + 20f, home.y, home.z);
        }

        // Eight directions, written out so that no peer's sine differs.
        static readonly float2[] s_Ways =
        {
            new float2(0f, 1f), new float2(0.7071f, 0.7071f), new float2(1f, 0f), new float2(0.7071f, -0.7071f),
            new float2(0f, -1f), new float2(-0.7071f, -0.7071f), new float2(-1f, 0f), new float2(-0.7071f, 0.7071f),
        };

        /// <summary>The real place for one outbound shopping or leisure trip among the economy's firms, or false when it is not for one or none is open.</summary>
        public static bool TryVenue(in TripRequest t, TripVenues venues, uint worldSeed, out PlaceRef place)
        {
            place = default;
            long day = GameCalendar.DayNumber(t.DepartCalendarMs);
            int minute = MinuteOf(t);
            var home = new MapPoint((int)math.round(t.From.Position.x), (int)math.round(t.From.Position.z));
            bool car = t.CarAvailable != 0;
            int weight = math.max(1, (int)t.Weight);
            Venue v;
            if (t.Purpose == TripPurpose.Shopping)
            {
                if (!venues.TryPick(VenueKind.Shop, home, t.DepartCalendarMs, car, t.PersonId, worldSeed, weight, out v)) return false;
                place = new PlaceRef(PlaceKind.Shops, v.FirmId, new float3(v.Position.X, 0f, v.Position.Z));
                return true;
            }

            VenueKind first, second;
            if (minute >= NightMinute || minute < EarlyMorningMinute)
            {
                first = VenueKind.Nightlife;
                second = VenueKind.Eatery;
            }
            else if (minute >= EveningMinute)
            {
                Random draw = SimRandom.ForKey(worldSeed, StreamId, day, t.PersonId);
                if (draw.NextInt(0, 100) >= EveningOutPercent) return false;
                first = VenueKind.Eatery;
                second = VenueKind.Nightlife;
            }
            else
            {
                return false;
            }

            if (!venues.TryPick(first, home, t.DepartCalendarMs, car, t.PersonId, worldSeed, weight, out v)
                && !venues.TryPick(second, home, t.DepartCalendarMs, car, t.PersonId, worldSeed, weight, out v))
            {
                return false;
            }

            place = new PlaceRef(PlaceKind.Leisure, v.FirmId, new float3(v.Position.X, 0f, v.Position.Z));
            return true;
        }
    }
}
