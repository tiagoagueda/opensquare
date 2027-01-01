using System.Collections.Generic;
using OpenSquare.Core.People;
using OpenSquare.Core.Services;
using OpenSquare.Simulation.People;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Services
{
    /// <summary>
    /// <see cref="ICityLife"/> from the city's service buildings, for one world
    /// (installed in <see cref="CityMarkets.Life"/> by <see cref="ServiceMonthSystem"/>).
    /// Each answer comes from the coverage of the home (<see cref="ServiceCoverageMap"/>):
    /// <list type="bullet">
    /// <item>Quality of life: the stand-in's baseline plus the <c>quality</c> effect's points times <see cref="QualityWeightPercent"/>,
    /// plus a share of the <c>leisure</c> points (<see cref="LeisureEffects.QualityBonus"/>: parks, issue #294; plazas, issue #701),
    /// plus a share of the <c>post</c> points times the post office's reliability (<see cref="PostalRules.QualityBonus"/>, issue #296).</item>
    /// <item>Healthcare: the <c>healthcare</c> effect, never below the stand-in's (the region's health service),
    /// plus a share of the <c>leisure</c> points for an active life (<see cref="LeisureEffects.HealthBonus"/>).</item>
    /// <item>School and university: the building with that effect serving the home whose demand takes the person's level (<see cref="SchoolFor"/>: day care, primary, secondary, university);
    /// with none, a neighbouring town's, by the road or railway the household leaves the map by (<see cref="WayOut"/>, #1863).</item>
    /// <item>Leisure: the building the home has most of the <c>leisure</c> effect from; each outing finds its own place (<c>TripDestinations</c>).</item>
    /// <item>Shops: the nearest open shop within the economy's shopping distance (<see cref="Shops"/>, #1863), which tells how dense the place is; each shopping trip goes to a shop open at the time (<c>TripDestinations</c>, issue #297).</item>
    /// <item>Worship: a building with the <c>worship</c> effect in reach, or the stand-in's.</item>
    /// <item>Uncollected waste at the home's building (issue #283) takes off quality of life and healthcare (<see cref="WasteRules.QualityPenalty"/>, <see cref="WasteRules.HealthPenalty"/>);
    /// the smell and noise of a landfill, composting site or transfer station near the home take off quality of life (issue #284, <see cref="WasteFacilityRules.QualityPenalty"/>).</item>
    /// </list>
    /// Wherever the city has no building with a points effect, or none serves
    /// the home, the stand-in (<see cref="StubCityLife"/>) answers, so a city
    /// without services lives as before. Places never come from the stand-in:
    /// it knows none that is there.
    /// </summary>
    public sealed class ServiceCityLife : ICityLife, ISchoolPlaces
    {
        /// <summary>Share of the quality effect's points added to quality of life.</summary>
        public const int QualityWeightPercent = 40;

        readonly ICityLife m_Fallback;

        public ServiceCityLife(EntityManager em, ICityLife fallback)
        {
            EntityManager = em;
            m_Fallback = fallback ?? new StubCityLife();

            // The singletons exist from now on: creating them later, while the
            // people systems hold a household's buffer, would invalidate it.
            m_Registry = ServiceBuildings.Registry(em);
            m_State = ServiceBuildings.State(em);
            m_Post = PostalStore.State(em);
        }

        public EntityManager EntityManager { get; }

        /// <summary>What answers where the services do not.</summary>
        public ICityLife Fallback => m_Fallback;

        Entity m_Registry;
        ServiceCoverageState m_State;
        PostalState m_Post;

        /// <summary>The world's coverage; the singletons are looked up once, not for every household.</summary>
        ServiceCoverageMap Map
        {
            get
            {
                if (m_State == null || !EntityManager.Exists(m_Registry))
                {
                    m_Registry = ServiceBuildings.Registry(EntityManager);
                    m_State = ServiceBuildings.State(EntityManager);
                    m_Post = PostalStore.State(EntityManager);
                }

                return ServiceBuildings.Refresh(EntityManager, m_State, EntityManager.GetComponentData<ServiceBuildingRegistry>(m_Registry).Version);
            }
        }

        public int QualityOfLife(float3 home)
        {
            int baseline = m_Fallback.QualityOfLife(home);
            ServiceCoverageMap map = Map;
            int bonus = map.Score(home.x, home.z, ServiceEffects.Quality) * QualityWeightPercent / 100
                + LeisureEffects.QualityBonus(LeisureScore(map, home))
                + PostBonus(map, home)
                - WasteRules.QualityPenalty(WasteNuisance(home))
                - WasteFacilityRules.QualityPenalty(WasteFacilitySystem.NuisanceAt(EntityManager.World, home.x, home.z))
                - DeathcarePenalty(home)
                + Deathcare.QualityBonus(DeathcareSystem.Of(EntityManager.World)?.CareShare ?? 0);
            return math.clamp(baseline + bonus, 0, 100);
        }

        /// <summary>The post (issue #296): the home's <c>post</c> points times its office's reliability last month (<see cref="PostalRules.QualityBonus"/>).</summary>
        int PostBonus(ServiceCoverageMap map, float3 home)
        {
            int score = map.Score(home.x, home.z, PostalRules.Effect);
            if (score <= 0) return 0;
            int office = map.ServedBy(home.x, home.z, PostalRules.Category);
            return PostalRules.QualityBonus(score, m_Post.Ledger.ReliabilityBp(office));
        }

        /// <summary>
        /// Healthcare points the hospital serving the home loses while it is
        /// over full (issue #289, <see cref="HealthRules.CrowdingPenalty"/>).
        /// </summary>
        int HospitalCrowding(ServiceCoverageMap map, float3 home)
        {
            HealthCare health = HealthSystem.CareOf(EntityManager.World);
            if (health == null) return 0;
            int id = map.ServedBy(home.x, home.z, HealthRules.HospitalCategory);
            if (id == 0 || !TryPoint(map, id, out ServicePoint b)) return 0;
            ServiceType t = map.Registry.Find(b.TypeKey);
            if (t == null) return 0;
            int points = t.PointsOf(ServiceEffects.Healthcare) * math.min(b.StaffingBp, 10_000) / 10_000;
            return HealthRules.CrowdingPenalty(points, health.OccupancyBp(id));
        }

        public int HealthcareAccess(float3 home)
        {
            ServiceCoverageMap map = Map;
            int care = math.max(m_Fallback.HealthcareAccess(home), map.Score(home.x, home.z, ServiceEffects.Healthcare) - HospitalCrowding(map, home));
            return math.clamp(care + LeisureEffects.HealthBonus(LeisureScore(map, home))
                - WasteRules.HealthPenalty(WasteNuisance(home))
                - Deathcare.HealthPenalty(DeathcarePenalty(home)), 0, 100);
        }

        /// <summary>Quality of life points lost to the deceased left uncollected near a home (issue #291, <see cref="DeathcareLedger.PenaltyAt"/>).</summary>
        public int DeathcarePenalty(float3 home) => DeathcareSystem.Of(EntityManager.World)?.PenaltyAt(home.x, home.z) ?? 0;

        /// <summary>Uncollected waste piled up at a home's building, 0 to 100 (issue #283, <see cref="WasteLedger.NuisanceAt"/>).</summary>
        public int WasteNuisance(float3 home) => WasteCollectionSystem.Of(EntityManager.World)?.NuisanceAt(home.x, home.z) ?? 0;

        /// <summary>A school for a pupil of basic education (or a university for a student); <see cref="SchoolFor"/> chooses by age.</summary>
        public PlaceRef School(float3 home, bool university) =>
            SchoolFor(home, university ? SchoolLevel.University : SchoolLevel.Primary, out _);

        /// <summary>
        /// The place for someone of <paramref name="level"/> (issue #292): the
        /// open, staffed building serving the home, in any category, whose
        /// demand takes that level (<see cref="Schooling.Serves"/>) and which has
        /// the <c>school</c> effect (<c>university</c> for students); its quality
        /// is its points times its staffing, but never below the stand-in's
        /// (<see cref="Schooling.CityPlaceQuality"/>, #1869). With none (no school
        /// of that level, or all full) a place in a neighbouring town, at
        /// <see cref="Schooling.StandInQuality"/>: <see cref="PlaceKind.Outside"/>,
        /// where the household leaves the map (<see cref="WayOut"/>), or
        /// <see cref="PlaceRef.None"/> on a map with no way out. Pupils and
        /// students learn a little more near a library
        /// (<see cref="ServiceEffects.Learning"/>, #1864), wherever they go.
        /// </summary>
        public PlaceRef SchoolFor(float3 home, SchoolLevel level, out int quality)
        {
            quality = Schooling.StandInQuality;
            if (level == SchoolLevel.None) return PlaceRef.None;
            ServiceCoverageMap map = Map;
            PlaceRef place;
            if (map.TrySchool(home.x, home.z, level, out ServicePoint b, out ServiceType t))
            {
                quality = Schooling.CityPlaceQuality(t.PointsOf(Schooling.EffectOf(level)), b.StaffingBp);
                place = new PlaceRef(PlaceKind.School, b.Id, new float3(b.X, 0f, b.Z));
            }
            else
            {
                place = WayOut(home);
            }

            if (level != SchoolLevel.DayCare) quality = Schooling.LearningBonus(quality, map.Score(home.x, home.z, ServiceEffects.Learning));
            return place;
        }

        /// <summary>
        /// Where a household leaves the map for what the city does not have: the
        /// road or railway nearest its home that carries people to the
        /// neighbours and back, as those who work outside
        /// (<see cref="Core.Economy.EconomyWorld.TryWayOut"/>; the id is the link's).
        /// <see cref="PlaceRef.None"/> when there is none.
        /// </summary>
        public static PlaceRef WayOut(float3 home)
        {
            Core.Economy.EconomyWorld economy = Core.Economy.EconomySession.Current;
            return economy != null && economy.TryWayOut(PointOf(home), out int link, out Core.Economy.MapPoint gate)
                ? new PlaceRef(PlaceKind.Outside, link, new float3(gate.X, 0f, gate.Z))
                : PlaceRef.None;
        }

        static Core.Economy.MapPoint PointOf(float3 at) => new Core.Economy.MapPoint((int)math.round(at.x), (int)math.round(at.z));

        /// <summary>Why a home has no building of a category: full, or out of reach (<see cref="ServiceCoverageMap.GapAt"/>).</summary>
        public ServiceGap GapAt(in ServiceSite site, string category) => Map.GapAt(site, category);

        static bool TryPoint(ServiceCoverageMap map, int id, out ServicePoint point)
        {
            IReadOnlyList<ServicePoint> points = map.Points;
            int lo = 0, hi = points.Count - 1;
            while (lo <= hi)
            {
                int mid = (lo + hi) / 2;
                if (points[mid].Id == id)
                {
                    point = points[mid];
                    return true;
                }

                if (points[mid].Id < id) lo = mid + 1;
                else hi = mid - 1;
            }

            point = default;
            return false;
        }

        IReadOnlyList<Core.Surfaces.SurfaceItem> m_Plazas = System.Array.Empty<Core.Surfaces.SurfaceItem>();
        uint m_PlazaVersion;

        /// <summary>How well a home is off for leisure, 0 to 100: the best of the leisure services in reach and of the plazas near it (#701).</summary>
        int LeisureScore(ServiceCoverageMap map, float3 home)
        {
            Core.Surfaces.SurfaceLayer surfaces = Surfaces.SurfaceLayerState.Find(EntityManager);
            uint version = surfaces?.WalkableVersion ?? 0u;
            if (version != m_PlazaVersion)
            {
                m_PlazaVersion = version;
                m_Plazas = surfaces == null ? System.Array.Empty<Core.Surfaces.SurfaceItem>() : (IReadOnlyList<Core.Surfaces.SurfaceItem>)surfaces.Walkable();
            }

            int score = map.Score(home.x, home.z, ServiceEffects.Leisure);
            return m_Plazas.Count == 0 ? score : math.max(score, Core.Surfaces.PlazaRules.LeisureAt(m_Plazas, home.xz));
        }

        Core.Economy.TripVenues m_Shops;
        Core.Economy.EconomyWorld m_ShopsEconomy;
        ulong m_ShopsTick;
        EntityQuery m_Clock;
        bool m_HasClock;

        /// <summary>
        /// The economy's shops, listed once a tick: every household of the month
        /// asks in the same one. Never kept from one tick to the next, so a
        /// loaded game reads what the one never saved does.
        /// </summary>
        Core.Economy.TripVenues OpenShops()
        {
            if (!m_HasClock)
            {
                m_Clock = EntityManager.CreateEntityQuery(ComponentType.ReadOnly<Core.SimClock>());
                m_HasClock = true;
            }

            Core.Economy.EconomyWorld economy = Core.Economy.EconomySession.Current;
            bool timed = m_Clock.TryGetSingleton(out Core.SimClock clock);
            if (m_Shops == null || !timed || economy != m_ShopsEconomy || clock.Tick != m_ShopsTick)
            {
                m_Shops = Core.Economy.TripVenues.From(economy);
                m_ShopsEconomy = economy;
                m_ShopsTick = clock.Tick;
            }

            return m_Shops;
        }

        /// <summary>
        /// The nearest shop open for business within the economy's shopping
        /// distance: how near it is stands for how dense the place is
        /// (<see cref="HouseholdOps.CarTarget"/>). With none, home itself with
        /// the id <see cref="TripDestinations.NoPlace"/>.
        /// </summary>
        public PlaceRef Shops(float3 home)
        {
            Core.Economy.TripVenues shops = OpenShops();
            return shops.TryNearest(Core.Economy.VenueKind.Shop, PointOf(home), shops.MaxShopMetres, out Core.Economy.Venue shop)
                ? new PlaceRef(PlaceKind.Shops, shop.FirmId, new float3(shop.Position.X, 0f, shop.Position.Z))
                : new PlaceRef(PlaceKind.Shops, TripDestinations.NoPlace, home);
        }

        /// <summary>The building the home has most leisure from; with none, home itself with the id <see cref="TripDestinations.NoPlace"/>.</summary>
        public PlaceRef Leisure(float3 home) =>
            Map.TryServing(home.x, home.z, ServiceEffects.Leisure, out ServicePoint b)
                ? new PlaceRef(PlaceKind.Leisure, b.Id, new float3(b.X, 0f, b.Z))
                : new PlaceRef(PlaceKind.Leisure, TripDestinations.NoPlace, home);

        public bool ReligiousServiceNear(float3 home) =>
            Map.Score(home.x, home.z, ServiceEffects.Worship) > 0 || m_Fallback.ReligiousServiceNear(home);

        /// <summary>Whether a school or leisure place is not one of the city's service buildings (a neighbouring town's school, or an older save's stand-in).</summary>
        public bool IsStandIn(PlaceRef place)
        {
            foreach (ServicePoint b in Map.Points)
            {
                if (b.Id == place.Id && math.abs(b.X - place.Position.x) < 0.01f && math.abs(b.Z - place.Position.z) < 0.01f) return false;
            }

            return true;
        }

        /// <summary>Whether a place a household was given is a stand-in one, whatever <see cref="CityMarkets.Life"/> is now.</summary>
        public static bool IsStandInPlace(PlaceRef place) =>
            !(CityMarkets.Life is ServiceCityLife life) || life.IsStandIn(place);

        /// <summary>Any other effect at a home, 0 to 100 (safety, fire cover, waste collection...).</summary>
        public int Score(float3 home, string effect) => Map.Score(home.x, home.z, effect);
    }
}
