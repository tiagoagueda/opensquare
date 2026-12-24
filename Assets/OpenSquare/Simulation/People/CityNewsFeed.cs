using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Notifications;
using OpenSquare.Core.People;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Terrain.Layers;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.People
{
    /// <summary>
    /// The citizens' news in the running game (issues #759, #789): the systems
    /// offer what happens to <see cref="LifeNews.Teller"/>, and once a day the
    /// due life event and the rare surprise (<see cref="RareSurprises"/>) go to
    /// the feed. Output only, of the game's own world: a second world (the
    /// before and after replay) offers nothing.
    /// </summary>
    public static class CityNewsFeed
    {
        static bool Ours(World world) => world == World.DefaultGameObjectInjectionWorld;

        /// <summary>A household that has come to the city.</summary>
        public static void MovedIn(EntityManager em, uint householdId, IReadOnlyList<Person> people, float3 home, int today, uint seed)
        {
            if (!Ours(em.World)) return;
            bool children = false;
            foreach (Person p in people) children |= p.Role == HouseholdRole.Child;
            LifeNews.Teller.Offer(new LifeNewsItem
            {
                Kind = LifeNewsKind.MovedIn, Day = today, Key = householdId, People = people.Count, Children = children,
                X = home.x, Y = home.y, Z = home.z,
            }, seed);
        }

        /// <summary>Someone finishing secondary school or university, when they passed.</summary>
        public static void Graduated(World world, in LifeEvent e, long today, uint seed)
        {
            if (!Ours(world) || e.Passed == 0) return;
            LifeNews.Teller.Offer(new LifeNewsItem
            {
                Kind = LifeNewsKind.Graduated, Day = today, Key = e.PersonId, University = e.Kind == LifeEventKind.Graduated,
                X = e.Home.x, Y = e.Home.y, Z = e.Home.z,
            }, seed);
        }

        /// <summary>A new business, at <paramref name="at"/>.</summary>
        public static void FirmOpened(World world, string industry, MapPoint at, long today, uint seed)
        {
            if (!Ours(world)) return;
            LifeNews.Teller.Offer(new LifeNewsItem
            {
                Kind = LifeNewsKind.FirmOpened, Day = today, Key = ((ulong)(uint)at.X << 32) | (uint)at.Z, Industry = industry,
                X = at.X, Y = MapSession.GroundHeight(at.X, at.Z), Z = at.Z,
            }, seed);
        }

        /// <summary>The day's lines, called as a new day starts.</summary>
        public static void TellDay(EntityManager em, in SimClock clock)
        {
            TellLifeNews(clock);
            TellSurprise(em, clock);
        }

        static void TellLifeNews(in SimClock clock)
        {
            // Taken from the teller even when unwanted, so turning the lines on again tells no backlog.
            if (!LifeNews.Teller.TryTell(clock.WorldSeed, clock.DayNumber, out LifeNewsItem item) || !LifeNews.IsWanted) return;
            var place = new float3(item.X, item.Y, item.Z);
            string district = DistrictName(place);
            // TRANSLATORS: Under a line of the citizens' news. {0} is the district's name
            string body = district == null ? null : Translations.T("In {0}.", district);
            NotificationFeed.Post(clock.CalendarMs, NotificationArea.Citizens, Importance.Info, item.Title(), body, place, "people");
        }

        static string DistrictName(float3 at)
        {
            TerrainMap map = MapSession.Current;
            return map == null ? null : map.Districts.Find(DistrictLayer.At(map, at.xz))?.Name;
        }

        /// <summary>What this map offers a surprise.</summary>
        public static SurpriseSite Site() => new SurpriseSite
        {
            Latitude = Core.Sky.SkySession.Latitude,
            Sea = Utilities.UtilityEditor.MapHasSea(),
        };

        public static int Residents(EntityManager em)
        {
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<PopulationStats>());
            return q.TryGetSingleton(out PopulationStats stats) ? stats.Residents : 0;
        }

        static void TellSurprise(EntityManager em, in SimClock clock)
        {
            if (!LifeNews.IsWanted || Residents(em) < RareSurprises.MinResidents) return;
            SurpriseSite site = Site();
            if (RareSurprises.TryEnded(clock.WorldSeed, clock.DayNumber, site, out Surprise ended) && ended.Kind.EndTitle != null)
            {
                NotificationFeed.Post(clock.CalendarMs, NotificationArea.Citizens, Importance.Info,
                    new LocalText(ended.Kind.EndTitle), null, null, "people");
            }

            if (RareSurprises.TryOn(clock.WorldSeed, clock.DayNumber, site, out Surprise on) && on.StartDay == clock.DayNumber)
            {
                Announce(em, clock, on);
            }
        }

        /// <summary>The line that a surprise has started, with where. Public for the console's preview.</summary>
        public static void Announce(EntityManager em, in SimClock clock, in Surprise surprise)
        {
            float3? place = surprise.Kind.HasPlace ? Place(em, clock.WorldSeed, surprise.StartDay) : null;
            NotificationFeed.Post(clock.CalendarMs, NotificationArea.Citizens, Importance.Notable,
                new LocalText(surprise.Kind.Title), Translations.T(surprise.Kind.Body), place, "people");
        }

        // One of the city's viewpoints and sights; nowhere in particular when it has none.
        static float3? Place(EntityManager em, uint seed, long day)
        {
            var places = new List<float2>();
            foreach (Viewpoint v in ViewpointSession.Current.All) places.Add(new float2(v.X, v.Z));
            em.CompleteAllTrackedJobs();
            foreach (Attraction a in TourismSystem.Attractions(em)) places.Add(new float2(a.Position.X, a.Position.Z));
            if (places.Count == 0) return null;
            float2 at = places[(int)(NewsDraw.Of(seed, day, 4) % (uint)places.Count)];
            return new float3(at.x, MapSession.GroundHeight(at.x, at.y), at.y);
        }
    }
}
