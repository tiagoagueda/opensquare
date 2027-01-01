using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.People;
using OpenSquare.Core.Services;
using Unity.Collections;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>The day's shopping and nights out go to real, open shops and bars, and home from there (issue #297); what the city does not have is left the map for, or is a walk near home (#1863).</summary>
    public class TripDestinationsTests
    {
        // 2 January 2026 was a Friday.
        static long At(int hour, int minute = 0) => GameCalendar.ToMilliseconds(2026, 1, 2, 0, 0, 0) + hour * GameCalendar.MsPerHour + minute * GameCalendar.MsPerMinute;

        static readonly PlaceRef Home = new PlaceRef(PlaceKind.Home, 3, new float3(0f, 0f, 0f));
        static readonly PlaceRef Shops = new PlaceRef(PlaceKind.Shops, 0, new float3(100f, 0f, 150f));
        static readonly PlaceRef Park = new PlaceRef(PlaceKind.Leisure, 9, new float3(-400f, 0f, 250f));

        static TripRequest Trip(ulong person, PlaceRef from, PlaceRef to, TripPurpose purpose, long departMs) => new TripRequest
        {
            HouseholdId = 1,
            PersonId = person,
            DepartCalendarMs = departMs,
            From = from,
            To = to,
            Purpose = purpose,
            Weight = 1,
        };

        static TripVenues Venues()
        {
            var venues = new TripVenues();
            venues.Add(new Venue { Kind = VenueKind.Shop, FirmId = 4, SiteId = 40, Position = new MapPoint(800, 0), Hours = new OpeningHours(9 * 60, 20 * 60, OpeningHours.MondayToSaturday), CapacityPerDay = 100 });
            venues.Add(new Venue { Kind = VenueKind.Nightlife, FirmId = 5, SiteId = 50, Position = new MapPoint(0, 900), Hours = new OpeningHours(21 * 60, 4 * 60, OpeningHours.EveryDay), CapacityPerDay = 100 });
            return venues;
        }

        /// <summary>A park, building 9, where the household's is, for everyone within 2 km.</summary>
        static LeisurePlaces Parks()
        {
            var r = new ServiceRegistry();
            r.Register(new ServiceCategory("parks", "Parks"));
            r.Register(new ServiceType { Id = "parks.town", CategoryId = "parks", Capacity = 5000, RangeMetres = 2000, Effects = { new ServiceEffect(ServiceEffects.Leisure, 60) } });
            var park = new ServicePoint { Id = 9, TypeKey = r.Find("parks.town").Key, X = Park.Position.x, Z = Park.Position.z, StaffingBp = 10_000, Open = true };
            return LeisurePlaces.From(ServiceCoverageMap.Empty(r, new List<ServicePoint> { park }));
        }

        [Test]
        public void ShoppingAndNightsOutGoToOpenFirms()
        {
            var trips = new NativeArray<TripRequest>(6, Allocator.Temp);
            trips[0] = Trip(1, Home, Park, TripPurpose.Leisure, At(10));
            trips[1] = Trip(2, Home, Shops, TripPurpose.Shopping, At(11));
            trips[2] = Trip(1, Park, Home, TripPurpose.Home, At(12));
            trips[3] = Trip(2, Shops, Home, TripPurpose.Home, At(12));
            trips[4] = Trip(1, Home, Park, TripPurpose.Leisure, At(22, 30));
            trips[5] = Trip(1, Park, Home, TripPurpose.Home, At(26));

            int moved = TripDestinations.Resolve(trips, Venues(), 7, Parks());
            Assert.That(moved, Is.EqualTo(3));
            Assert.That(trips[0].To.Id, Is.EqualTo(9), "a daytime outing goes to the park");
            Assert.That(trips[2].From.Id, Is.EqualTo(9));
            Assert.That(trips[1].To.Kind, Is.EqualTo(PlaceKind.Shops));
            Assert.That(trips[1].To.Id, Is.EqualTo(4), "the shop that is open");
            Assert.That(trips[1].To.Position.x, Is.EqualTo(800f));
            Assert.That(trips[3].From.Id, Is.EqualTo(4), "home from the shop");
            Assert.That(trips[3].From.Position.x, Is.EqualTo(800f));
            Assert.That(trips[4].To.Kind, Is.EqualTo(PlaceKind.Leisure));
            Assert.That(trips[4].To.Id, Is.EqualTo(5), "the bar");
            Assert.That(trips[5].From.Id, Is.EqualTo(5), "home from the bar after midnight");
            Assert.That(trips[5].From.Position.z, Is.EqualTo(900f));
            trips.Dispose();
        }

        [Test]
        public void WithoutAnOpenShopPeopleLeaveTheMapForOne()
        {
            var gate = new PlaceRef(PlaceKind.Outside, 6, new float3(9000f, 0f, 0f));
            foreach (TripVenues venues in new[] { Venues(), new TripVenues(), null })
            {
                var trips = new NativeArray<TripRequest>(2, Allocator.Temp);
                // Sunday: the shop is shut.
                trips[0] = Trip(2, Home, Shops, TripPurpose.Shopping, At(11) + 2 * GameCalendar.MsPerDay);
                trips[1] = Trip(2, Shops, Home, TripPurpose.Home, At(12) + 2 * GameCalendar.MsPerDay);
                Assert.That(TripDestinations.Resolve(trips, venues, 7, null, _ => gate), Is.EqualTo(0));
                Assert.That((trips[0].To.Kind, trips[0].To.Id, trips[0].To.Position.x), Is.EqualTo((PlaceKind.Outside, 6, 9000f)));
                Assert.That((trips[1].From.Kind, trips[1].From.Id, trips[1].From.Position.x), Is.EqualTo((PlaceKind.Outside, 6, 9000f)), "and come back by the same road");
                trips.Dispose();
            }
        }

        [Test]
        public void WithNowhereToGoPeopleWalkNearHomeNotToAFixedPoint()
        {
            var home = new PlaceRef(PlaceKind.Home, 3, new float3(7000f, 0f, -6000f));
            var trips = new NativeArray<TripRequest>(80, Allocator.Temp);
            for (int i = 0; i < 40; i++)
            {
                bool shopping = i % 2 == 0;
                TripRequest there = Trip((ulong)i + 1, home, shopping ? Shops : Park, shopping ? TripPurpose.Shopping : TripPurpose.Leisure, At(i % 3 == 0 ? 23 : 11));
                there.CarAvailable = 1;
                trips[i] = there;
                TripRequest back = Trip((ulong)i + 1, there.To, home, TripPurpose.Home, At(25));
                back.CarAvailable = 1;
                trips[40 + i] = back;
            }

            // No firms, no parks, no way out of the map; and nowhere to walk to west of home.
            Assert.That(TripDestinations.Resolve(trips, null, 7, null, null, at => at.x >= 7000f), Is.EqualTo(0));
            var places = new HashSet<float3>();
            for (int i = 0; i < 40; i++)
            {
                float away = math.distance(trips[i].To.Position.xz, home.Position.xz);
                Assert.That(away, Is.InRange(TripDestinations.WalkFromMetres - 1f, TripDestinations.WalkToMetres + 1f));
                Assert.That(trips[i].To.Position.x, Is.GreaterThanOrEqualTo(7000f), "on dry land");
                Assert.That(trips[i].To.Id, Is.EqualTo(TripDestinations.NoPlace));
                Assert.That(trips[i].CarAvailable, Is.EqualTo(0), "on foot");
                Assert.That(trips[40 + i].From, Is.EqualTo(trips[i].To), "home from there");
                Assert.That(trips[40 + i].CarAvailable, Is.EqualTo(0));
                places.Add(trips[i].To.Position);
            }

            Assert.That(places.Count, Is.GreaterThan(20), "each their own way");
            trips.Dispose();
        }
    }
}
