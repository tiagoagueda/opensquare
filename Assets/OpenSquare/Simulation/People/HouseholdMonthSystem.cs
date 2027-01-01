using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.People;
using OpenSquare.Core.Transport;
using OpenSquare.Core.Utilities;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.People
{
    /// <summary>
    /// Once a calendar month, every household settles its money, looks for
    /// work, checks how happy it is here and may leave; young adults leave
    /// home, couples form and split; and newcomers arrive if the city has
    /// homes, jobs and a good quality of life compared with outside.
    ///
    /// <para>Runs on the main thread in household id order, because it talks
    /// to the housing and job markets (<see cref="CityMarkets"/>), which belong
    /// to other systems. Random draws come from per-household streams, so the
    /// result does not depend on that order beyond who gets a scarce home or
    /// job first.</para>
    /// </summary>
    [UpdateInGroup(typeof(PeopleSystemGroup))]
    [UpdateAfter(typeof(LifeCycleSystem))]
    public partial class HouseholdMonthSystem : SystemBase
    {
        public const uint StreamId = 0x50454F04u;

        /// <summary>Monthly chance (out of 10 000) that a worker loses their job.</summary>
        public const int JobLossPer10000 = 80;

        protected override void OnCreate()
        {
            RequireForUpdate<SimClock>();
        }

        protected override void OnUpdate()
        {
            SimClock clock = SystemAPI.GetSingleton<SimClock>();
            if (!clock.StartedNewMonth)
            {
                return;
            }

            CompleteDependency();
            // A town under EarlyNewcomers.SmallTownResidents gets its newcomers every day (EarlyNewcomerSystem, #975):
            // the month leaves them out, so a month's share is not counted twice.
            int residents = EntityManager.GetComponentData<PopulationStats>(PeopleWorld.Ensure(EntityManager)).Residents;
            RunMonth(EntityManager, clock, !EarlyNewcomers.Applies(residents));
        }

        /// <summary>One month of household decisions. Public so tests and commands can run it; <paramref name="newcomers"/> false leaves the month's arrivals out (the daily phase of a small town, #975).</summary>
        public static void RunMonth(EntityManager em, SimClock clock, bool newcomers = true)
        {
            Entity singleton = PeopleWorld.Ensure(em);
            PeopleSettings settings = em.GetComponentData<PeopleSettings>(singleton);
            int today = (int)clock.DayNumber;
            long month = GameCalendar.MonthNumber(clock.CalendarMs);
            GameCalendar.CivilFromDays(today, out int year, out _, out _);
            uint seed = clock.WorldSeed;

            var leaving = new List<Entity>();
            OpenSquare.Simulation.Utilities.RooftopSolarOps.BeginMonth(em);
            OpenSquare.Simulation.Transport.PortSession.Refresh(em); // the tanker terminals' safety distances as placed now (#428)
            // Schools shut by an epidemic teach less (issue #1869).
            bool schoolsShut = Core.Services.EpidemicRules.SchoolsShut(
                OpenSquare.Simulation.Services.DiseaseSystem.Of(em.World)?.Response ?? Core.Services.EpidemicResponse.None);
            var movers = new List<Mover>();
            // Children found living alone (an older save, issue #1866).
            var alone = new List<Entity>();
            long qualitySum = 0;
            int qualityCount = 0;
            int departures = 0;
            long socialRents = 0;
            // What residents paid each building's owner this month (issue #274).
            var ownerPayments = new Dictionary<Entity, long>();
            // Last month's unemployment, which households compare with the neighbours'.
            int unemploymentPermille = em.GetComponentData<PopulationStats>(singleton).UnemploymentPermille;
            // Shelter beds still free this month (issue #268).
            int shelterBeds = CityMarkets.Shelters?.Beds ?? 0;
            // What a car costs a km: mode choice's own figure, so a trip and the month's bill agree (issue #575).
            long perKmCents = HouseholdCarBills.PerKmCents;
            // The kilometres each household's car trips drove this month (null: nobody counted, a fixed figure a car).
            CarMileage mileage = HouseholdCarBills.MileageOf(em.World);
            var carBills = new List<(float3 home, CarBill bill)>();

            using (NativeArray<Entity> households = HouseholdOps.SortedHouseholds(em, Allocator.Temp))
            {
                foreach (Entity e in households)
                {
                    Household h = em.GetComponentData<Household>(e);
                    DynamicBuffer<Person> members = em.GetBuffer<Person>(e);
                    Random random = SimRandom.ForKey(seed, StreamId, month, h.Id);
                    // A household of an older save may have lost its head (issue #1866); since then every loss is settled the same day.
                    if (members.Length > 0 && !HouseholdRules.EnsureHead(members.AsNativeArray(), today)) alone.Add(e);

                    // Homeless households stay in the city (issue #268): a shelter bed for each member while beds last,
                    // in household id order, otherwise they sleep rough; the months homeless count up.
                    if (h.IsHomeless)
                    {
                        h.HomelessMonths = Homelessness.NextMonth(h.HomelessMonths);
                        h.Sheltered = Homelessness.TryShelter(members.Length, ref shelterBeds);
                    }
                    else
                    {
                        h.HomelessMonths = 0;
                        h.Sheltered = false;
                    }

                    Homelessness.State homeless = h.HomelessState;
                    Jobs(ref h, members, ref random, today, Homelessness.ExtraJobLossPer10000(homeless));
                    HouseholdOps.UsePlaces(ref h, members, today, true, schoolsShut);
                    HomeHazards hazards = CityMarkets.Hazards.At(h.HomePosition);
                    // Air pollution at home (issue #112) takes health too.
                    int airPenalty = h.IsHomeless ? 0 : OpenSquare.Simulation.Air.AirPollutionSession.HealthPenaltyAt(h.HomePosition);
                    // So does living by polluted water: chronic illness (issue #290).
                    if (!h.IsHomeless) airPenalty += OpenSquare.Simulation.Services.DiseaseSession.ChronicPenaltyAt(h.HomePosition);
                    // A health plan with a private clinic (issue #298) is as good as its points.
                    Health(members, OpenSquare.Core.Economy.PrivateServices.HealthcareFor((int)h.Id, CityMarkets.Life.HealthcareAccess(h.HomePosition)), hazards.HealthPenalty + Homelessness.HealthPenalty(homeless) + airPenalty, ref random, today);

                    // Money.
                    NativeArray<Person> array = members.AsNativeArray();
                    // A social home's rent follows last month's income and goes to the municipality (issue #267).
                    h.MonthlyRentCents = ZonedHousingMarket.MonthlyRent(CityMarkets.Housing, h.HomeId, h.MonthlyIncomeCents, out bool socialTenant);
                    if (socialTenant) socialRents += h.MonthlyRentCents;
                    // Owner-occupiers pay their own costs instead of rent; tenants' rents reach the building's owner (issue #274).
                    // Each by its own deed (issue #275): an owner's upkeep and mortgage instalment, a tenant's rent.
                    h.MonthlyRentCents = OpenSquare.Simulation.Zoning.BuildingOwners.ResidentPays(em, ref h, h.MonthlyRentCents, socialTenant, ownerPayments);
                    if (PeopleEconomy.External)
                    {
                        // The economy paid wages and charged shopping during the month; pensions and benefits come from here.
                        int transfers = HouseholdRules.Transfers(array, settings);
                        h.MonthlyIncomeCents = h.IncomeThisMonthCents + transfers;
                        h.CashCents += transfers - h.MonthlyRentCents;
                    }
                    else
                    {
                        h.MonthlyIncomeCents = HouseholdRules.MonthlyIncome(array, settings, false);
                        h.CashCents += h.MonthlyIncomeCents - h.MonthlyRentCents - HouseholdRules.LivingCosts(array, today, settings);
                    }

                    h.IncomeThisMonthCents = 0;

                    // Sewage backing up, cesspits, spills and floods spoil the place (see SanitationField).
                    // So does traffic noise at the home (issue #110), and crime around it (issue #287).
                    int quality = HomeQuality(h, hazards);
                    qualitySum += quality;
                    qualityCount++;
                    h.Satisfaction = (byte)HouseholdRules.Satisfaction(array, h, today, quality, CityMarkets.Life.ReligiousServiceNear(h.HomePosition));
                    h.Kind = HouseholdRules.Classify(array, today);

                    // Cars: bought and sold as income and the family change and as the household can afford them (issue #575),
                    // replaced by electric ones over the years. The month's driving, insurance, upkeep and owning are paid,
                    // with the deposit for a car bought, less what a car sold fetched.
                    var carsBefore = new CarOwnership.Fleet(h.Cars, h.ElectricCars);
                    long roadMetres = mileage != null ? mileage.Take(h.Id) : -1;
                    long carCents = CarCosts.Bill(carsBefore, carsBefore, year, perKmCents, roadMetres).Running;
                    long spare = (long)h.MonthlyIncomeCents - h.MonthlyRentCents - HouseholdRules.LivingCosts(array, today, settings) - carCents;
                    CarOwnership.Fleet carsAfter = CarOwnership.MonthlyStep(carsBefore, HouseholdOps.CarTarget(h, array, today), h.CashCents - carCents,
                        year, CarOwnership.HouseholdSeed(h.Id), month, spare, perKmCents);
                    CarBill carBill = CarCosts.Bill(carsBefore, carsAfter, year, perKmCents, roadMetres);
                    h.CashCents -= carBill.Total;
                    if (carBill.Running > 0 || carBill.Deposit > 0) carBills.Add((h.HomePosition, carBill));
                    HouseholdOps.SetCars(ref h, carsAfter);

                    // Rooftop solar (issue #36): panels, solar thermal and a heat pump on the home, with any subsidy.
                    OpenSquare.Simulation.Utilities.RooftopSolarOps.MonthlyStep(em, ref h, array, today, year, month);

                    // Evicted households on notice keep looking here instead of leaving (issue #266); the notice runs down.
                    bool onNotice = h.OnNotice;
                    if (h.IsHomeless && h.NoticeMonths > 0) h.NoticeMonths--;
                    em.SetComponentData(e, h);

                    // Better or worse neighbours make leaving likelier or rarer (issue #271).
                    int leaveChance = NeighbourMigration.ScaleLeaveChance(HouseholdRules.LeaveChancePer10000(h),
                        NeighbourMigration.LeaveChancePercent(CityMarkets.Neighbours, unemploymentPermille, quality));
                    if (random.NextInt(0, 10000) < (onNotice ? 0 : leaveChance))
                    {
                        leaving.Add(e);
                        departures += members.Length;
                        // Leaving while the home costs more than it can afford counts as displaced (issue #754).
                        if (!h.IsHomeless && HomeMoving.RentTooHigh(h.MonthlyRentCents, h.MonthlyIncomeCents, h.CashCents))
                        {
                            DisplacementLog.Record(em, today, h.HomePosition, DisplacementKind.LeftForCost);
                        }

                        continue;
                    }

                    if (LeaveHome(h, members, ref random, today, movers))
                    {
                        h.LostMember = true;
                        em.SetComponentData(e, h);
                    }
                }

                PairUp(em, households, leaving, today, seed, month);
            }

            // The car bills' money reaches the city's fuel stations and car dealers, in household id order (issue #575);
            // what households that left drove this month goes with them.
            foreach ((float3 home, CarBill bill) in carBills)
            {
                HouseholdCarBills.Spend(EconomySession.Current, home, bill);
            }

            mileage?.Clear();

            // Social housing tenants' rents are the municipality's income (issue #267).
            EconomySession.Current?.Budget?.Receive(SocialHousingRules.RentLine, socialRents);
            OpenSquare.Simulation.Zoning.BuildingOwners.BookResidentPayments(em, ownerPayments);

            // Structural changes from here on.
            // Buildings whose first homes put up rooftop solar this month (issue #36).
            OpenSquare.Simulation.Utilities.RooftopSolarOps.EndMonth(em);
            foreach (Entity e in leaving)
            {
                HouseholdOps.Remove(em, e);
            }

            int moved = SettleMovers(em, movers, today, settings);
            HouseholdOps.RemoveEmptyHouseholds(em);
            HouseholdLosses.HouseChildren(em, alone, today);
            MoveHomes(em, today, seed, month, out int movedHome, out int rehoused);

            PopulationStats stats = em.GetComponentData<PopulationStats>(singleton);
            stats.DeparturesThisMonth += departures;
            stats.DeparturesThisYear += departures;
            stats.HouseholdsLeftThisMonth += leaving.Count;
            // What the city is judged by until the next monthly step (issue #1865): newcomers, the demand for homes and the region.
            stats.AverageHomeQuality = qualityCount > 0 ? (int)(qualitySum / qualityCount) : 0;
            stats.HomeQualityHouseholds = qualityCount;
            em.SetComponentData(singleton, stats);

            int newcomerCount = newcomers ? NewcomerHouseholds(em, settings) : 0;
            int arrived = HouseholdOps.Settle(em, newcomerCount, true, today, seed, month, out int arrivedHouseholds);
            stats = em.GetComponentData<PopulationStats>(singleton);
            stats.ArrivalsThisMonth += arrived;
            stats.ArrivalsThisYear += arrived;
            stats.HouseholdsArrivedThisMonth += arrivedHouseholds;
            em.SetComponentData(singleton, stats);
            LastMonth = new MonthReport
            {
                Departed = departures, Arrived = arrived, MovedOut = moved, HouseholdsArrived = arrivedHouseholds, HouseholdsLeft = leaving.Count,
                MovedHome = movedHome, Rehoused = rehoused,
            };
        }

        /// <summary>What the last month did, for tests and the console.</summary>
        public struct MonthReport
        {
            public int Arrived;
            public int Departed;
            public int HouseholdsArrived;
            public int HouseholdsLeft;

            /// <summary>Young adults and separated partners who moved into a home of their own.</summary>
            public int MovedOut;

            /// <summary>Households that moved to a better home within the city (issue #266).</summary>
            public int MovedHome;

            /// <summary>Homeless households (evicted or not) that found a home in the city.</summary>
            public int Rehoused;
        }

        public static MonthReport LastMonth;

        /// <summary>
        /// The quality of life where a household lives, 0 to 100, as its
        /// satisfaction counts it: the place's, a little more for a well-served home, less hazards, noise, cleared
        /// woodland, a tanker terminal's safety distance and crime (what a
        /// security firm leaves of it). Read only; the household card's why
        /// card (#664) asks it too.
        /// </summary>
        public static int HomeQuality(in Household h, HomeHazards hazards) =>
            math.clamp(CityMarkets.Life.QualityOfLife(h.HomePosition) - hazards.QualityPenalty
                // A well-served home, looked after accordingly (issue #660).
                + (h.IsHomeless || !(CityMarkets.Housing is ZonedHousingMarket homes) ? 0 : OpenSquare.Core.Zoning.HomeStandards.QualityPerLevel * (int)homes.LevelOf(h.HomeId))
                - OpenSquare.Simulation.Traffic.NoiseSession.QualityPenaltyAt(h.HomePosition)
                // Natural woodland cleared next door, while it regrows (M13 wave 2).
                - (h.IsHomeless ? 0 : OpenSquare.Simulation.Zoning.ForestrySession.QualityPenaltyAt(h.HomePosition))
                // Living inside a tanker jetty's or tank farm's safety distance (issue #428).
                - (h.IsHomeless ? 0 : OpenSquare.Simulation.Transport.TankerSession.QualityPenaltyAt(h.HomePosition))
                // A private security firm (issue #298) takes its share of the crime penalty away.
                - OpenSquare.Core.Economy.PrivateServices.CrimePenaltyFor((int)h.Id, CrimeSession.QualityPenaltyAt(h.HomePosition)), 0, 100);

        /// <summary><see cref="HomeQuality(in Household, HomeHazards)"/> with the hazards at the home.</summary>
        public static int HomeQuality(in Household h) => HomeQuality(h, CityMarkets.Hazards.At(h.HomePosition));

        static void Jobs(ref Household h, DynamicBuffer<Person> members, ref Random random, int today, int extraJobLossPer10000)
        {
            for (int i = 0; i < members.Length; i++)
            {
                Person p = members[i];
                p.Skill = p.Activity == Activity.Working || p.Activity == Activity.JobSeeking ? Demography.SkillFor(p.Education, p.DaysWorked) : p.Skill;
                // Anyone holding a job they no longer go to gives it back.
                if (p.JobId >= 0 && p.Activity != Activity.Working)
                {
                    HouseholdOps.LoseJob(ref p);
                }
                else if (p.Activity == Activity.Working && random.NextInt(0, 10000) < JobLossPer10000 + extraJobLossPer10000)
                {
                    HouseholdOps.LoseJob(ref p);
                }

                members[i] = p;
            }

            HouseholdOps.FindJobs(ref h, members, today);
        }

        /// <summary>
        /// Health drifts towards what is normal for the age, better with good
        /// healthcare, worse where sewage, dirty wells or floods spread disease
        /// (<paramref name="hazardPenalty"/>).
        /// </summary>
        static void Health(DynamicBuffer<Person> members, int healthcare, int hazardPenalty, ref Random random, int today)
        {
            for (int i = 0; i < members.Length; i++)
            {
                Person p = members[i];
                int target = math.clamp(Demography.ExpectedHealth(Demography.AgeOn(p.BirthDay, today)) + (healthcare - 50) / 5 - hazardPenalty, 1, 100);
                if (p.Health < target && random.NextInt(0, 3) == 0) p.Health++;
                else if (p.Health > target && random.NextInt(0, 3) == 0) p.Health--;
                members[i] = p;
            }
        }

        /// <summary>Someone who left their household this month and looks for a home of their own.</summary>
        internal struct Mover
        {
            public Person Person;
            public uint FromHousehold;

            /// <summary>A partner who separated, and takes half of the savings; not a grown-up child.</summary>
            public bool Separated;
        }

        /// <summary>
        /// Grown-up children with work move out; some couples separate. Nobody
        /// goes when no other grown-up stays (issue #1866): a widowed parent
        /// does not leave the children, nor does the last one here move out of
        /// their own home. Returns whether anyone left.
        /// </summary>
        internal static bool LeaveHome(in Household h, DynamicBuffer<Person> members, ref Random random, int today, List<Mover> movers)
        {
            int adults = 0;
            for (int i = 0; i < members.Length; i++)
            {
                if (HouseholdRules.IsAdult(members[i], today)) adults++;
            }

            bool left = false;
            for (int i = members.Length - 1; i >= 0; i--)
            {
                Person p = members[i];
                int age = Demography.AgeOn(p.BirthDay, today);
                bool youngAdult = p.Role == HouseholdRole.Child && age >= Demography.AdultAge && p.Activity == Activity.Working
                    && random.NextInt(0, 10000) < (age >= 30 ? 500 : 250);
                // About 1% of couples a year separate.
                bool separates = p.Role == HouseholdRole.Partner && random.NextInt(0, 10000) < 8;
                if ((youngAdult || separates) && adults > 1)
                {
                    movers.Add(new Mover { Person = p, FromHousehold = h.Id, Separated = separates });
                    members.RemoveAt(i);
                    adults--;
                    left = true;
                }
            }

            return left;
        }

        /// <summary>
        /// People living alone, aged 22 to 45, may move in with a partner: some
        /// join the pool each month and are paired in id order. The one from the
        /// newer household moves with their savings (or debt) and cars
        /// (<see cref="HouseholdSavings.Join"/>); their old home becomes vacant.
        /// Who lost someone since the last step, or whose partner or child is
        /// just looking for a home (<see cref="Household.LostMember"/>, cleared
        /// here), waits a month (issue #1866): the one who left may come back.
        /// </summary>
        internal static void PairUp(EntityManager em, NativeArray<Entity> households, List<Entity> leaving, int today, uint seed, long month)
        {
            var gone = new HashSet<Entity>(leaving);
            var women = new List<(uint id, Entity e)>();
            var men = new List<(uint id, Entity e)>();
            foreach (Entity e in households)
            {
                if (gone.Contains(e)) continue;
                Household h = em.GetComponentData<Household>(e);
                if (h.LostMember)
                {
                    h.LostMember = false;
                    em.SetComponentData(e, h);
                    continue;
                }

                DynamicBuffer<Person> members = em.GetBuffer<Person>(e, true);
                if (members.Length != 1) continue;
                Person p = members[0];
                int age = Demography.AgeOn(p.BirthDay, today);
                if (age < 22 || age > 45) continue;
                Random random = SimRandom.ForKey(seed, StreamId ^ 0x5Au, month, p.Id);
                if (random.NextInt(0, 100) >= 4) continue;
                (p.Sex == Sex.Female ? women : men).Add((h.Id, e));
            }

            int pairs = math.min(women.Count, men.Count);
            for (int i = 0; i < pairs; i++)
            {
                (uint aId, Entity a) = women[i];
                (uint bId, Entity b) = men[i];
                Entity stays = aId < bId ? a : b;
                Entity moves = aId < bId ? b : a;
                DynamicBuffer<Person> from = em.GetBuffer<Person>(moves);
                Person mover = from[0];
                from.Clear();
                // A home the mover owned is sold, and savings, debt and cars move in too (issues #275, #1788).
                Household left = em.GetComponentData<Household>(moves);
                Household h = em.GetComponentData<Household>(stays);
                HouseholdSavings.Join(CityMarkets.Housing, ref left, ref h);
                em.SetComponentData(moves, left);
                mover.Role = HouseholdRole.Partner;
                DynamicBuffer<Person> couple = em.GetBuffer<Person>(stays);
                couple.Add(mover);
                HouseholdRules.EnsureHead(couple.AsNativeArray(), today);
                h.Kind = HouseholdKind.Couple;
                em.SetComponentData(stays, h);
            }
        }

        /// <summary>
        /// Moving within the city (issue #266), in household id order after
        /// the leavers have gone and before newcomers arrive, so residents get
        /// first pick. Homeless households (evicted or not) look for a home
        /// (<see cref="HouseholdOps.TryRehouse"/>). A household settled in its
        /// home for half a year with a reason to move (<see cref="HomeMoving.Why"/>:
        /// too few bedrooms, rent too high, a long commute) looks with a monthly
        /// chance from its own random stream; it reserves the home the market
        /// offers and moves only if that home is better for its reason,
        /// otherwise it gives it back.
        /// </summary>
        public static void MoveHomes(EntityManager em, int today, uint seed, long month, out int moved, out int rehoused)
        {
            moved = rehoused = 0;
            IHousingMarket market = CityMarkets.Housing;
            using NativeArray<Entity> households = HouseholdOps.SortedHouseholds(em, Allocator.Temp);
            foreach (Entity e in households)
            {
                Household h = em.GetComponentData<Household>(e);
                if (h.IsHomeless)
                {
                    if (HouseholdOps.TryRehouse(em, e, market, today)) rehoused++;
                    continue;
                }

                if (!HomeMoving.Settled(h.MovedInDay, today))
                {
                    continue;
                }

                HomeOffer current = market.Get(h.HomeId);
                if (current.HomeId != h.HomeId || current.Bedrooms <= 0)
                {
                    continue;
                }

                DynamicBuffer<Person> members = em.GetBuffer<Person>(e);
                int needed = HouseholdRules.BedroomsNeeded(members.AsNativeArray(), today);
                bool hasWork = HouseholdOps.TryWorkPosition(members, out float3 work);
                HomeMoving.Reason reason = HomeMoving.Why(current.Bedrooms, needed, h.MonthlyRentCents, h.MonthlyIncomeCents, h.CashCents, h.CommuteMinutes, hasWork);
                if (reason == HomeMoving.Reason.None)
                {
                    continue;
                }

                Random random = SimRandom.ForKey(seed, HomeMoving.StreamId, month, h.Id);
                if (random.NextInt(0, 10000) >= HomeMoving.ChancePer10000(reason))
                {
                    continue;
                }

                var search = new HomeSearch
                {
                    HouseholdId = h.Id,
                    MaxRentCents = HomeMoving.MaxRentFor(reason, h.MonthlyRentCents, h.MonthlyIncomeCents, h.CashCents),
                    MinBedrooms = reason == HomeMoving.Reason.Crowded ? current.Bedrooms + 1 : needed,
                    NearPosition = work,
                    HasNearPosition = hasWork,
                    IncomeCents = h.MonthlyIncomeCents,
                    Members = members.Length,
                };
                if (!market.TryMoveIn(search, out HomeOffer offer))
                {
                    continue;
                }

                float distance = hasWork ? math.distance(current.Position.xz, work.xz) : 0f;
                float offerDistance = hasWork ? math.distance(offer.Position.xz, work.xz) : 0f;
                if (offer.HomeId == h.HomeId || !HomeMoving.IsBetter(reason, needed, current.Bedrooms, h.MonthlyRentCents, distance,
                        offer.Bedrooms, offer.RentCents, offerDistance))
                {
                    market.MoveOut(offer.HomeId, h.Id);
                    continue;
                }

                market.MoveOut(h.HomeId, h.Id);
                float3 oldHome = h.HomePosition;
                HouseholdOps.MoveInto(ref h, members, offer, today, market);
                em.SetComponentData(e, h);
                // A move for a cheaper home counts as displaced from the old one (issue #754).
                if (reason == HomeMoving.Reason.RentTooHigh) DisplacementLog.Record(em, today, oldHome, DisplacementKind.MovedForCost);
                moved++;
            }
        }

        /// <summary>
        /// People who left their household find a home of their own, or stay
        /// where they were. A partner who separates takes half of the savings
        /// (<see cref="HouseholdSavings.TakeHalf"/>); a grown-up child starts with none.
        /// </summary>
        internal static int SettleMovers(EntityManager em, List<Mover> movers, int today, in PeopleSettings settings)
        {
            if (movers.Count == 0)
            {
                return 0;
            }

            // Where each mover came from, to put them back when no home is found.
            var origin = new Dictionary<uint, Entity>();
            using (EntityQuery query = em.CreateEntityQuery(typeof(Household)))
            using (NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity e in entities)
                {
                    origin[em.GetComponentData<Household>(e).Id] = e;
                }
            }

            int moved = 0;
            var alone = new List<Person>(1);
            foreach (Mover mover in movers)
            {
                Person p = mover.Person;
                bool hasOrigin = origin.TryGetValue(mover.FromHousehold, out Entity back) && em.Exists(back);
                p.Role = HouseholdRole.Head;
                uint id = HouseholdOps.NextHouseholdId(em);
                var search = new HomeSearch
                {
                    HouseholdId = id,
                    MaxRentCents = HouseholdRules.AffordableRent(math.max(p.MonthlyWageCents, HouseholdRules.ExpectedWage(p.Skill))),
                    MinBedrooms = 1,
                    IncomeCents = p.MonthlyWageCents,
                    Members = 1,
                };
                if (CityMarkets.Housing.TryMoveIn(search, out HomeOffer home))
                {
                    alone.Clear();
                    alone.Add(p);
                    long savings = 0;
                    if (hasOrigin)
                    {
                        Household left = em.GetComponentData<Household>(back);
                        if (mover.Separated) savings = HouseholdSavings.TakeHalf(ref left);
                        left.Kind = HouseholdRules.Classify(em.GetBuffer<Person>(back, true).AsNativeArray(), today);
                        em.SetComponentData(back, left);
                    }

                    Entity spawned = HouseholdOps.Spawn(em, id, alone, home, savings, today, false, 0, settings);
                    // Someone leaving home with no savings rents; the rules decide (issue #275).
                    OpenSquare.Simulation.Zoning.HomeSalesOps.Settled(em, spawned, CityMarkets.Housing, true);
                    moved++;
                }
                else if (hasOrigin)
                {
                    em.GetBuffer<Person>(back).Add(mover.Person);
                }
            }

            return moved;
        }

        /// <summary>
        /// How many households try to move in this month. Newcomers compare
        /// jobs, quality of life and taxes here with outside; homes must be vacant.
        /// </summary>
        static int NewcomerHouseholds(EntityManager em, in PeopleSettings settings)
        {
            int vacant = CityMarkets.Housing.VacantHomes;
            if (vacant == 0)
            {
                return 0;
            }

            return NewcomerHouseholds(em, settings, vacant, out _, out _);
        }

        /// <summary>
        /// The month's newcomers (<see cref="NeighbourMigration.NewcomerHouseholds"/>); also, through the outs,
        /// the month's share before the minimum of one and the city's attraction, which the daily phase of a small
        /// town cuts into days (#975). The quality of life is the last monthly step's average
        /// (<see cref="PopulationStats.HomeQuality"/>).
        /// </summary>
        internal static int NewcomerHouseholds(EntityManager em, in PeopleSettings settings, int vacant, out int monthlyShare, out int attraction)
        {
            PopulationStats stats = em.GetComponentData<PopulationStats>(PeopleWorld.Ensure(em));
            attraction = Attraction(settings, stats.UnemploymentPermille, stats.HomeQuality, OpenJobs(), stats.JobSeekers);
            // The game's difficulty says how many want to come (#645); taxes heavier than the region's own keep some away, lighter ones bring a few more (#1787).
            return NeighbourMigration.NewcomerHouseholds(vacant, attraction, OpenSquare.Core.Setup.GameSetup.Current.DemandPercent,
                OpenSquare.Core.Economy.TaxBurden.ArrivalsPermille(OpenSquare.Core.Economy.TaxBurden.HouseholdsBp(EconomySession.Current?.Budget)), out monthlyShare);
        }

        /// <summary>The open jobs of every skill, as people who think of moving here count them: the job market's, which with an economy are its firms' and the public services' vacancies (issue #1865).</summary>
        public static int OpenJobs()
        {
            IJobMarket jobs = CityMarkets.Jobs;
            if (jobs == null) return 0;
            int open = 0;
            for (int s = 0; s <= (int)SkillLevel.Expert; s++) open += jobs.OpenJobs((SkillLevel)s);
            return open;
        }

        /// <summary>
        /// 0 to 100: how attractive the city is to people deciding where to
        /// live, against outside (the settings) and the neighbouring
        /// municipalities (<see cref="CityMarkets.Neighbours"/>, issue #271).
        /// </summary>
        public static int Attraction(in PeopleSettings settings, int unemploymentPermille, int qualityOfLife, int openJobs, int jobSeekers)
        {
            NeighbourMigration.Reference(settings.OutsideUnemploymentPermille, settings.OutsideQualityOfLife, CityMarkets.Neighbours,
                out int referenceUnemployment, out int referenceQuality);
            return NeighbourMigration.Attraction(referenceUnemployment, referenceQuality, unemploymentPermille, qualityOfLife, openJobs, jobSeekers);
        }
    }
}
