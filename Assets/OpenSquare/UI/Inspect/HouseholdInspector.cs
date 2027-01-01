using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Explain;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Naming;
using OpenSquare.Core.People;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Zoning;
using OpenSquare.Simulation.People;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// Inspects a household and its people (issue #89). A target with
    /// <see cref="InspectTarget.Id"/> 0 is the household: its kind, home,
    /// income, rent, savings, satisfaction, cars, members and the day's
    /// trips. A target whose id is a <see cref="Person.Id"/> is that person:
    /// age, health, schooling, skill, job or school, and their trips today.
    /// <para>
    /// Opened from the building panel (its residents, once homes are in
    /// zoned buildings), from the population panel (one household after
    /// another), and from a member row or the household link. Someone
    /// travelling is a vehicle or pedestrian of traffic, picked by that
    /// inspector, which can open the household with <see cref="Open"/>; so
    /// <see cref="TryPick"/> finds nothing and this inspector is not
    /// registered for clicks.
    /// </para>
    /// </summary>
    public sealed class HouseholdInspector : IInspector
    {
        public static readonly HouseholdInspector Instance = new HouseholdInspector();

        /// <summary>The household last opened from the population panel, to show the next one.</summary>
        static uint s_LastShown;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => s_LastShown = 0;

        public bool TryPick(EntityManager em, Ray ray, float groundDistance, out InspectTarget target, out float distance)
        {
            target = default;
            distance = float.MaxValue;
            return false;
        }

        public bool Exists(EntityManager em, in InspectTarget target)
        {
            if (!em.Exists(target.Entity) || !em.HasComponent<Household>(target.Entity) || !em.HasBuffer<Person>(target.Entity))
            {
                return false;
            }

            return target.Id == 0 || IndexOf(em.GetBuffer<Person>(target.Entity, true), (ulong)target.Id) >= 0;
        }

        public void Fill(EntityManager em, in InspectTarget target, InspectView view)
        {
            SimClock clock = Clock(em);
            int today = (int)clock.DayNumber;
            if (target.Id == 0)
            {
                FillHousehold(em, target.Entity, clock, today, view);
            }
            else
            {
                FillPerson(em, target.Entity, (ulong)target.Id, clock, today, view);
            }
        }

        // ---- Opening ----

        /// <summary>Opens the inspect panel on a household (<paramref name="personId"/> 0) or one of its people.</summary>
        public static void Open(Entity household, ulong personId = 0)
        {
            InspectPanel panel = Object.FindAnyObjectByType<InspectPanel>();
            if (panel != null) panel.Show(Instance, new InspectTarget(household, (long)personId));
        }

        /// <summary>Opens the inspect panel on a building, from a home, work or school link.</summary>
        static void OpenBuilding(Entity building)
        {
            InspectPanel panel = Object.FindAnyObjectByType<InspectPanel>();
            if (panel != null) panel.Show(BuildingInspector.Instance, new InspectTarget(building));
        }

        static void OpenServiceBuilding(Entity building)
        {
            InspectPanel panel = Object.FindAnyObjectByType<InspectPanel>();
            if (panel != null) panel.Show(ServiceBuildingInspector.Instance, new InspectTarget(building));
        }

        /// <summary>
        /// Opens the household after the one last opened this way, by id, back
        /// to the first after the last: the population panel's way in.
        /// Returns false when nobody lives in the city.
        /// </summary>
        public static bool OpenNext()
        {
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated)
            {
                return false;
            }

            EntityManager em = world.EntityManager;
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<Household>());
            using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
            using NativeArray<Household> households = query.ToComponentDataArray<Household>(Allocator.Temp);
            int next = -1, first = -1;
            for (int i = 0; i < households.Length; i++)
            {
                uint id = households[i].Id;
                if (first < 0 || id < households[first].Id) first = i;
                if (id > s_LastShown && (next < 0 || id < households[next].Id)) next = i;
            }

            int chosen = next >= 0 ? next : first;
            if (chosen < 0)
            {
                return false;
            }

            s_LastShown = households[chosen].Id;
            Open(entities[chosen]);
            return true;
        }

        /// <summary>
        /// The residents section of the building panel: who lives in the
        /// building's homes (<see cref="Household.HomeBuilding"/>), each a link
        /// to their household. While the city only has stand-in homes, which
        /// are not in buildings, says so instead.
        /// </summary>
        public static void Residents(EntityManager em, Entity buildingEntity, in Building building, InspectView view)
        {
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<Household>(), ComponentType.ReadOnly<Person>());
            using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
            using NativeArray<Household> households = query.ToComponentDataArray<Household>(Allocator.Temp);
            var living = new List<(uint id, int index)>();
            for (int i = 0; i < households.Length; i++)
            {
                Household h = households[i];
                if (!h.IsHomeless && h.HomeBuilding == buildingEntity)
                {
                    living.Add((h.Id, i));
                }
            }

            if (living.Count == 0)
            {
                if (CityMarkets.Housing is StubHousingMarket)
                {
                    view.Note(Translations.T("Who lives here is not known yet: households still live in stand-in homes that are not matched to buildings."));
                }
                else
                {
                    view.Row(IconKind.Vacant, Translations.T("Nobody lives here yet"));
                }

                return;
            }

            living.Sort((a, b) => a.id.CompareTo(b.id));
            int people = 0;
            foreach (var (_, index) in living)
            {
                people += em.GetBuffer<Person>(entities[index], true).Length;
            }

            // TRANSLATORS: "{0} living in {1}": A row in a panel in the household inspector, beside the residents icon. {0} is the n; {1} is the n | "{0} person": A row in a panel in the household inspector, beside the residents icon. {0} is the count | "{0} household": A row in a panel in the household inspector, beside the residents icon. {0} is the count
            view.Row(IconKind.Residents, Translations.T("{0} living in {1}", Translations.N(people, "{0} person", "{0} people"), Translations.N(living.Count, "{0} household", "{0} households")),
                // TRANSLATORS: A row in a panel in the household inspector, beside the residents icon. {0} is the count; {1} is the homes
                Translations.T("{0} of {1} homes taken", living.Count, building.Homes));

            int today = (int)Clock(em).DayNumber;
            foreach (var (_, index) in living)
            {
                Entity e = entities[index];
                Household h = households[index];
                DynamicBuffer<Person> members = em.GetBuffer<Person>(e, true);
                // TRANSLATORS: A row in a panel in the household inspector, beside the home icon. {0} is the t; {1} is the ages
                Link(view.Row(IconKind.Home, Translations.T("{0}: {1}", Translations.T(HouseholdFacts.Kind((int)h.Kind)), Ages(members, today)),
                    // TRANSLATORS: A row in a panel in the household inspector, beside the home icon. {0} is an amount of money; {1} is the satisfaction
                    Translations.T("{0} a month coming in, satisfaction {1} of 100. Click to look inside.", DisplayUnits.Money(h.MonthlyIncomeCents / 100.0), h.Satisfaction),
                    HouseholdFacts.Satisfaction(h.Satisfaction).Tone), () => Open(e));
            }
        }

        // ---- The household ----

        /// <summary>The wellbeing where a housed household lives (issue #126), or null (homeless, no map).</summary>
        static WellbeingBreakdown HomeWellbeing(EntityManager em, in Household h)
        {
            if (h.IsHomeless) return null;
            Wellbeing map = WellbeingSession.Current(em);
            return map?.At(h.HomePosition.x, h.HomePosition.z);
        }

        /// <summary>The wellbeing row: the index, and the weakest and strongest parts where they live.</summary>
        static void WellbeingRow(InspectView view, WellbeingBreakdown b)
        {
            int weakest = -1, strongest = -1;
            for (int p = 0; p < Wellbeing.PartCount; p++)
            {
                if (!b.Present[p]) continue;
                if (weakest < 0 || b.Grades[p] < b.Grades[weakest]) weakest = p;
                if (strongest < 0 || b.Grades[p] > b.Grades[strongest]) strongest = p;
            }

            string detail = weakest < 0 ? Translations.T("Nothing measured here yet")
                : weakest == strongest ? WellbeingOverlay.PartLine((WellbeingPart)weakest, b)
                // TRANSLATORS: A text in the household inspector. {0} is the part line; {1} is the part line
                : Translations.T("Weakest: {0}. Strongest: {1}", WellbeingOverlay.PartLine((WellbeingPart)weakest, b), WellbeingOverlay.PartLine((WellbeingPart)strongest, b));
            FactTone tone = b.Index >= 60f ? FactTone.Good : b.Index >= 45f ? FactTone.Normal : b.Index >= 30f ? FactTone.Warning : FactTone.Bad;
            // TRANSLATORS: A row in a panel in the household inspector, beside the health icon. {0} is the round to int; {1} is the t
            view.Row(IconKind.Health, Translations.T("Wellbeing where they live: {0} of 100, {1}", Mathf.RoundToInt(b.Index), Translations.T(Wellbeing.IndexLabel(b.Index))),
                detail, tone);
        }

        static void FillHousehold(EntityManager em, Entity e, in SimClock clock, int today, InspectView view)
        {
            // Before the buffers are read: building the wellbeing map may set up the services' singletons.
            WellbeingBreakdown wellbeing = HomeWellbeing(em, em.GetComponentData<Household>(e));
            Household h = em.GetComponentData<Household>(e);
            DynamicBuffer<Person> members = em.GetBuffer<Person>(e, true);
            PeopleSettings settings = Settings(em);

            // Headed by its family name (#758) where the culture gives one, else by its kind.
            string name = HouseholdFacts.HouseholdName(ResidentNames.Household(h.Id));
            view.Title(IconKind.Home, name ?? Translations.T(HouseholdFacts.Kind((int)h.Kind)),
                name == null
                    // TRANSLATORS: "{0} · here since {1}": A heading in the household inspector, beside the home icon. {0} is the n; {1} is the day | "{0} person": A heading in the household inspector, beside the home icon. {0} is the count
                    ? Translations.T("{0} · here since {1}", Translations.N(members.Length, "{0} person", "{0} people"), GameDates.Day(h.MovedInDay * GameCalendar.MsPerDay))
                    // TRANSLATORS: "{0} · {1} · here since {2}": A heading in the household inspector, beside the home icon. {0} is the t; {1} is the n; {2} is the day | "{0} person": A heading in the household inspector, beside the home icon. {0} is the count
                    : Translations.T("{0} · {1} · here since {2}", Translations.T(HouseholdFacts.Kind((int)h.Kind)), Translations.N(members.Length, "{0} person", "{0} people"),
                        GameDates.Day(h.MovedInDay * GameCalendar.MsPerDay)));

            // What they think (#680), in one sentence; its why glyph opens their satisfaction in parts (#664).
            Entity household = e;
            ThoughtRow(view, Thoughts.ForHousehold(ThoughtInputsOf(em, h, members)), () => SatisfactionWhy(em, household));

            // Home.
            if (h.IsHomeless)
            {
                // TRANSLATORS: A text in the household inspector. {0} is the count
                // Homelessness lasts (issue #268): in a shelter or sleeping rough, looking for a home every month.
                string months = h.HomelessMonths > 0 ? Translations.N(h.HomelessMonths, "homeless for {0} month", "homeless for {0} months") : Translations.T("homeless since this month");
                view.Row(IconKind.Home,
                    h.Sheltered ? Translations.T("Homeless, in a shelter: no home they can afford") : Translations.T("Homeless, sleeping rough: no home they can afford"),
                    // TRANSLATORS: "{0}; evicted, still looking fo": A row in a panel in the household inspector, beside the home icon. {0} is the months | "{0}; they look for a home ever": A row in a panel in the household inspector, beside the home icon. {0} is the months
                    h.OnNotice ? Translations.T("{0}; evicted, still looking for a home here", months) : Translations.T("{0}; they look for a home every month", months),
                    h.Sheltered ? FactTone.Warning : FactTone.Bad);
            }
            else
            {
                Entity home = h.HomeBuilding != Entity.Null && em.Exists(h.HomeBuilding) && em.HasComponent<Building>(h.HomeBuilding) ? h.HomeBuilding : Entity.Null;
                HomeOffer offer = CityMarkets.Housing.Get(h.HomeId);
                // TRANSLATORS: A text in the household inspector. {0} is the count
                string rooms = offer.Bedrooms > 0 ? Translations.N(offer.Bedrooms, "{0} bedroom", "{0} bedrooms") : null;
                // TRANSLATORS: A row in a panel in the household inspector, beside the home icon. {0} is the building name
                VisualElement row = view.Row(IconKind.Home, home != Entity.Null ? Translations.T("Home: {0}", BuildingName(em, home)) : Translations.T("Home: a stand-in flat"),
                    // TRANSLATORS: A row in a panel in the household inspector, beside the home icon. {0} is the rooms; {1} is the quality
                    rooms != null ? Translations.T("{0}, quality {1} of 100", rooms, offer.Quality) : null);
                if (home != Entity.Null) Link(row, () => OpenBuilding(home));
            }

            // Money.
            int costs = HouseholdRules.LivingCosts(members.AsNativeArray(), today, settings);
            view.Section(IconKind.Money, Translations.T("Money, last month"));
            // TRANSLATORS: A row in a panel in the household inspector, beside the income icon. {0} is an amount of money
            view.Row(IconKind.Income, Translations.T("Income: {0}", DisplayUnits.Money(h.MonthlyIncomeCents / 100.0)),
                // TRANSLATORS: A row in a panel in the household inspector, beside the income icon. {0} is an amount of money
                Translations.T("Wages, pensions and benefits. This month so far: {0}", DisplayUnits.Money(h.IncomeThisMonthCents / 100.0)));
            // TRANSLATORS: A row in a panel in the household inspector, beside the expense icon. {0} is an amount of money; {1} is a percentage
            view.Row(IconKind.Expense, Translations.T("Rent: {0} ({1} of income)", DisplayUnits.Money(h.MonthlyRentCents / 100.0),
                    DisplayUnits.Permille(HouseholdFacts.SharePermille(h.MonthlyRentCents, h.MonthlyIncomeCents))),
                Translations.T("Under 30% of income is easy; over 50% makes a household unhappy"),
                HouseholdFacts.RentTone(h.MonthlyRentCents, h.MonthlyIncomeCents));
            // TRANSLATORS: A row in a panel in the household inspector, beside the shop icon. {0} is an amount of money
            view.Row(IconKind.Shop, Translations.T("Living costs: {0}", DisplayUnits.Money(costs / 100.0)), Translations.T("Food, clothes and bills"));
            // The car bill (issue #575): this month so far, its kilometres as the household's car trips drove them.
            GameCalendar.CivilFromDays(today, out int carYear, out _, out _);
            OpenSquare.Core.Transport.CarBill cars = OpenSquare.Simulation.People.HouseholdCarBills.SoFar(em.World, h, carYear);
            if (h.Cars > 0 || cars.Running > 0)
            {
                // TRANSLATORS: A row in a panel in the household inspector, beside the traffic icon. {0} is an amount of money
                view.Row(IconKind.Traffic, Translations.T("Cars: {0} this month so far", DisplayUnits.Money(cars.Running / 100.0)),
                    // TRANSLATORS: A row in a panel in the household inspector, beside the traffic icon. {0} is an amount of money; {1} is an amount of money; {2} is an amount of money; {3} is an amount of money; {4} is an amount of money
                    Translations.T("Owning {0}, insurance and road tax {1}, upkeep {2}, fuel {3}, charging {4}",
                        DisplayUnits.Money(cars.Owning / 100.0), DisplayUnits.Money(cars.Insurance / 100.0), DisplayUnits.Money(cars.Upkeep / 100.0),
                        DisplayUnits.Money(cars.Fuel / 100.0), DisplayUnits.Money(cars.Charging / 100.0)));
            }
            // TRANSLATORS: "Debt: {0}": A row in a panel in the household inspector, beside the savings icon. {0} is an amount of money | "Savings: {0}": A row in a panel in the household inspector, beside the savings icon. {0} is an amount of money
            view.Row(IconKind.Savings, h.CashCents < 0 ? Translations.T("Debt: {0}", DisplayUnits.Money(-h.CashCents / 100.0)) : Translations.T("Savings: {0}", DisplayUnits.Money(h.CashCents / 100.0)),
                null, HouseholdFacts.SavingsTone(h.CashCents, costs + h.MonthlyRentCents));

            // TRANSLATORS: A text in the household inspector, beside the opinion icon. Short text: keep the translation short too
            // How they feel and get about.
            view.Section(IconKind.Opinion, Translations.T("Life here"));
            // TRANSLATORS: A row in a panel in the household inspector, beside the opinion icon. {0} is the t; {1} is the satisfaction
            view.Row(IconKind.Opinion, Translations.T("{0}: {1} of 100", Translations.T(HouseholdFacts.Satisfaction(h.Satisfaction).English), h.Satisfaction),
                Translations.T("Jobs, money, quality of life, commute, health and a place of worship nearby all count"),
                HouseholdFacts.Satisfaction(h.Satisfaction).Tone)
                .Add(WhyCard.Glyph(() => SatisfactionWhy(em, household), HudSlot.Selected));
            if (wellbeing != null) WellbeingRow(view, wellbeing);
            if (h.CommuteMinutes > 0)
            {
                // TRANSLATORS: A row in a panel in the household inspector, beside the clock icon. {0} is the commute minutes
                view.Row(IconKind.Clock, Translations.T("Commute: {0} min", h.CommuteMinutes), Translations.T("Average of its workers and pupils, from the last trips"),
                    h.CommuteMinutes > 45 ? FactTone.Warning : FactTone.Normal);
            }

            // TRANSLATORS: "No car": A row in a panel in the household inspector, beside the traffic icon. Short text: keep the translation short too | "{0}, {1} electric": A row in a panel in the household inspector, beside the traffic icon. {0} is the n; {1} is the electric cars | "{0} car": A row in a panel in the household inspector, beside the traffic icon. {0} is the count
            view.Row(IconKind.Traffic, h.Cars == 0 ? Translations.T("No car") : Translations.T("{0}, {1} electric", Translations.N(h.Cars, "{0} car", "{0} cars"), h.ElectricCars),
                Translations.T("Bought and sold as income changes; parked at home when nobody drives them"));

            // TRANSLATORS: A text in the household inspector, beside the residents icon. {0} is the count
            // Members.
            view.Section(IconKind.Residents, Translations.N(members.Length, "{0} person", "{0} people"));
            for (int i = 0; i < members.Length; i++)
            {
                Person p = members[i];
                ulong id = p.Id;
                string who = ResidentNames.Person(h.Id, p.Id, p.Sex, p.Role);
                // TRANSLATORS: A row in a panel in the household inspector. {0} is the is null or white space; {1} is the age on; {2} is the doing
                Link(view.Row(ActivityIcon(p.Activity), Translations.T("{0}, {1}: {2}", string.IsNullOrWhiteSpace(who) ? Translations.TC("household", HouseholdFacts.Role((int)p.Role)) : who,
                        Demography.AgeOn(p.BirthDay, today), Doing(p)),
                    // TRANSLATORS: A row in a panel in the household inspector. {0} is the tc
                    Translations.T("{0}. Click to look at this person", Translations.TC("household", HouseholdFacts.Role((int)p.Role)))), () => Open(e, id));
            }

            Trips(em, e, h, members, clock, 0, view);
        }

        // ---- Thoughts and why (#680, #664) ----

        /// <summary>The thought under the title: a speech bubble and one sentence, with the why glyph of their satisfaction.</summary>
        static void ThoughtRow(InspectView view, in Thought thought, System.Func<WhyParts> why)
        {
            VisualElement row = view.Row(IconKind.Opinion, HouseholdFacts.Say(thought), Translations.T("What they say. The why glyph shows what makes their satisfaction."),
                thought.Weight < 0 ? FactTone.Warning : thought.Weight > 0 ? FactTone.Good : FactTone.Normal);
            row.AddToClassList("os-thought");
            row.Add(WhyCard.Glyph(why, HudSlot.Selected));
        }

        /// <summary>The household's satisfaction parts as things stand now: the very terms its monthly score adds.</summary>
        static SatisfactionParts PartsNow(in Household h, DynamicBuffer<Person> members) =>
            HouseholdRules.SatisfactionPartsOf(members.AsNativeArray(), h, h.IsHomeless ? 0 : HouseholdMonthSystem.HomeQuality(h),
                !h.IsHomeless && CityMarkets.Life.ReligiousServiceNear(h.HomePosition));

        /// <summary>The satisfaction why card's parts for a household, read again each time the card refreshes; null once it has gone.</summary>
        static WhyParts SatisfactionWhy(EntityManager em, Entity e)
        {
            if (!em.Exists(e) || !em.HasComponent<Household>(e) || !em.HasBuffer<Person>(e)) return null;
            WhyParts why = WhyBuilders.Satisfaction(PartsNow(em.GetComponentData<Household>(e), em.GetBuffer<Person>(e, true)));
            why.NoteEnglish = Translations.Mark("As things stand now. Every household starts at 50; its score is worked out again each month, and below 50 it thinks of leaving the city.");
            return why;
        }

        /// <summary>What the household's thought is weighed from: its satisfaction's parts, its members and its own view of the town's topics.</summary>
        static ThoughtInputs ThoughtInputsOf(EntityManager em, in Household h, DynamicBuffer<Person> members)
        {
            int working = 0, seeking = 0;
            for (int i = 0; i < members.Length; i++)
            {
                if (members[i].Activity == Activity.Working) working++;
                else if (members[i].Activity == Activity.JobSeeking) seeking++;
            }

            int[] topics = null;
            Core.Politics.PoliticsWorld politics = Core.Politics.PoliticsSession.Current;
            if (politics != null && politics.Electorate.TryGet((int)h.Id, out Core.Politics.HouseholdOpinion opinion)) topics = opinion.Satisfaction;
            return new ThoughtInputs
            {
                HouseholdId = h.Id,
                Parts = PartsNow(h, members),
                Members = members.Length,
                Working = working,
                Seeking = seeking,
                CommuteMinutes = h.CommuteMinutes,
                Sheltered = h.Sheltered,
                OnNotice = h.OnNotice,
                HomelessMonths = h.HomelessMonths,
                TopicSatisfaction = topics,
            };
        }

        // ---- A person ----

        static void FillPerson(EntityManager em, Entity e, ulong personId, in SimClock clock, int today, InspectView view)
        {
            Household h = em.GetComponentData<Household>(e);
            DynamicBuffer<Person> members = em.GetBuffer<Person>(e, true);
            Person p = members[IndexOf(members, personId)];
            int age = Demography.AgeOn(p.BirthDay, today);

            // A full name (#758) where the culture gives one, else the role.
            string fullName = ResidentNames.Person(h.Id, p.Id, p.Sex, p.Role);
            // TRANSLATORS: A heading in the household inspector, beside the person icon. {0} is the is null or white space; {1} is the age
            view.Title(IconKind.Person, Translations.T("{0}, aged {1}", string.IsNullOrWhiteSpace(fullName) ? Translations.TC("household", HouseholdFacts.Role((int)p.Role)) : fullName, age),
                // TRANSLATORS: "{0} · born {1}": A heading in the household inspector, beside the person icon. {0} is the female; {1} is the day | "Woman": A heading in the household inspector, beside the person icon. Short text: keep the translation short too | "Man": A heading in the household inspector, beside the person icon. Short text: keep the translation short too
                Translations.T("{0} · born {1}", p.Sex == Sex.Female ? Translations.T("Woman") : Translations.T("Man"), GameDates.Day(p.BirthDay * GameCalendar.MsPerDay)));

            // Their own thought when one stands out, else the household's (#680).
            Entity household = e;
            Thought? own = Thoughts.ForPerson(p.Activity == Activity.Pupil && !p.School.IsSet, p.Activity == Activity.JobSeeking, p.MonthsSeeking, p.Health);
            ThoughtRow(view, own ?? Thoughts.ForHousehold(ThoughtInputsOf(em, h, members)), () => SatisfactionWhy(em, household));

            // TRANSLATORS: A row in a panel in the household inspector, beside the home icon. {0} is the t
            Link(view.Row(IconKind.Home, Translations.T("Household: {0}", Translations.T(HouseholdFacts.Kind((int)h.Kind))), Translations.T("Click to look at the whole household")),
                () => Open(e));

            view.Row(ActivityIcon(p.Activity), Doing(p));
            // TRANSLATORS: A row in a panel in the household inspector, beside the health icon. {0} is the health
            view.Row(IconKind.Health, Translations.T("Health: {0} of 100", p.Health), Translations.T("Moves with age and healthcare; poor health raises the chance of dying"),
                HouseholdFacts.HealthTone(p.Health));
            InHospital(em, p.Id, (int)clock.DayNumber, view);
            view.Row(IconKind.Graduate, Translations.T(HouseholdFacts.Education((int)p.Education)), Translations.T("Highest education completed"));
            if (age >= Demography.AdultAge)
            {
                // TRANSLATORS: A row in a panel in the household inspector, beside the work icon. {0} is the tc
                view.Row(IconKind.Work, Translations.T("Skill: {0}", Translations.TC("skill", HouseholdFacts.Skill((int)p.Skill))),
                    // TRANSLATORS: A row in a panel in the household inspector, beside the work icon. {0} is the count
                    Translations.N(p.DaysWorked, "Worked {0} day in all", "Worked {0} days in all"));
            }

            // TRANSLATORS: A row in a panel in the household inspector, beside the religious icon. Short text: keep the translation short too
            if (p.IsReligious) view.Row(IconKind.Religious, Translations.T("Religious"), Translations.T("Happier with a place of worship nearby"));

            if (p.HasJob)
            {
                // TRANSLATORS: A text in the household inspector, beside the work icon. Short text: keep the translation short too
                view.Section(IconKind.Work, Translations.T("Work"));
                // TRANSLATORS: "{0} a month": A row in a panel in the household inspector, beside the money icon. {0} is an amount of money | "Gross wage": A row in a panel in the household inspector, beside the money icon. Short text: keep the translation short too
                view.Row(IconKind.Money, Translations.T("{0} a month", DisplayUnits.Money(p.MonthlyWageCents / 100.0)), Translations.T("Gross wage"));
                // TRANSLATORS: A row in a panel in the household inspector, beside the clock icon. {0} is the clock
                view.Row(IconKind.Clock, Translations.T("Starts at {0}", Clock(p.ShiftStartMinute)));
                Place(em, h, p.Work, CityMarkets.Jobs is StubJobMarket, view);
            }
            else if (p.Activity == Activity.JobSeeking)
            {
                // TRANSLATORS: A row in a panel in the household inspector, beside the job seeking icon. {0} is the count
                view.Row(IconKind.JobSeeking, Translations.N(p.MonthsSeeking, "Looking for work for {0} month", "Looking for work for {0} months"),
                    null, p.MonthsSeeking >= 6 ? FactTone.Bad : FactTone.Warning);
            }

            if (p.Activity == Activity.Pupil && !p.School.IsSet)
            {
                // TRANSLATORS: A text in the household inspector, beside the pupil icon. Short text: keep the translation short too
                view.Section(IconKind.Pupil, Translations.T("School"));
                // TRANSLATORS: A row in a panel in the household inspector, beside the pupil icon: this child goes to no school
                view.Row(IconKind.Pupil, Translations.T("No place at a school"), Translations.T("No school within reach had a place for them when places were last given out, at the start of the month, and no road leads to another town"), FactTone.Bad);
            }
            else if (p.Activity == Activity.Pupil && p.School.Kind == PlaceKind.Outside)
            {
                // TRANSLATORS: A text in the household inspector, beside the pupil icon. Short text: keep the translation short too
                view.Section(IconKind.Pupil, Translations.T("School"));
                // TRANSLATORS: A row in a panel in the household inspector, beside the departures icon: this child's school is in another town
                view.Row(IconKind.Departures, Translations.T("In a neighbouring town"), Translations.T("No school of the city within reach had a place for them when places were last given out, at the start of the month"), FactTone.Warning);
            }
            else if ((p.Activity == Activity.Pupil || p.Activity == Activity.Student) && p.School.IsSet)
            {
                // TRANSLATORS: "School": A text in the household inspector, beside the pupil icon. Short text: keep the translation short too | "University": A text in the household inspector, beside the pupil icon. Short text: keep the translation short too
                view.Section(p.Activity == Activity.Pupil ? IconKind.Pupil : IconKind.Graduate, p.Activity == Activity.Pupil ? Translations.T("School") : Translations.T("University"));
                Place(em, h, p.School, p.School.Id >= 0 && Simulation.Services.ServiceCityLife.IsStandInPlace(p.School), view); // below 0: a private school's firm
            }

            Trips(em, e, h, members, clock, personId, view);
        }

        /// <summary>A row for someone in a hospital bed (issue #1869): until when, with a link to the hospital.</summary>
        static void InHospital(EntityManager em, ulong personId, int today, InspectView view)
        {
            Core.Services.HealthCare care = Simulation.Services.HealthSystem.CareOf(em.World);
            if (care == null) return;
            foreach (Core.Services.Inpatient patient in care.Inpatients)
            {
                if (patient.PersonId != personId || patient.UntilDay <= today) continue;
                // TRANSLATORS: A row in a panel in the household inspector, beside the health icon. {0} is the day they go home
                VisualElement row = view.Row(IconKind.Health, Translations.T("In hospital until {0}", GameDates.Day(patient.UntilDay * GameCalendar.MsPerDay)),
                    Translations.T("Makes no trips until then. Click to look at the hospital."), FactTone.Warning);
                if (Simulation.Services.ServiceBuildings.TryFind(em, patient.Hospital, out Entity hospital, out _)) Link(row, () => OpenServiceBuilding(hospital));
                return;
            }
        }

        /// <summary>Where someone works or studies: the building (a link) when it is one, else how far.</summary>
        static void Place(EntityManager em, in Household h, PlaceRef place, bool standIn, InspectView view)
        {
            if (place.Kind == PlaceKind.Outside)
            {
                view.Row(IconKind.Departures, Translations.T("Outside the city"), Translations.T("Commutes across the map edge"));
                return;
            }

            float metres = math.distance(h.HomePosition, place.Position);
            if (!standIn && place.Kind == PlaceKind.School && place.Id > 0
                && Simulation.Services.ServiceBuildings.TryFind(em, place.Id, out Entity school, out Simulation.Services.ServiceBuilding found))
            {
                Core.Services.ServiceType type = Core.Services.ServiceRegistry.Current.Find(found.TypeKey);
                // TRANSLATORS: A row in a panel in the household inspector, beside the building icon. {0} is a length
                Link(view.Row(IconKind.Building, type != null ? Translations.T(type.Name) : Translations.T("Public service building"),
                        Translations.T("{0} from home. Click to look at the building.", DisplayUnits.Length(metres))),
                    () => OpenServiceBuilding(school));
                return;
            }

            Entity building = standIn ? Entity.Null : BuildingAt(em, place.Position);
            if (building != Entity.Null)
            {
                // TRANSLATORS: A row in a panel in the household inspector, beside the building icon. {0} is a length
                Link(view.Row(IconKind.Building, BuildingName(em, building), Translations.T("{0} from home. Click to look at the building.", DisplayUnits.Length(metres))),
                    () => OpenBuilding(building));
            }
            else
            {
                // TRANSLATORS: A row in a panel in the household inspector, beside the building icon. {0} is a length
                view.Row(IconKind.Building, Translations.T("{0} from home", DisplayUnits.Length(metres)));
            }
        }

        // ---- Trips ----

        /// <summary>
        /// The day's trips of the household, or of one person: planned again
        /// as the morning's plan made them (same seed, every trip, not only the
        /// sample driven at fast paces; none of the ill and of hospital patients),
        /// those already begun in green. The shop or park of a trip may be another
        /// one: it is picked when they leave.
        /// </summary>
        static void Trips(EntityManager em, Entity e, in Household h, DynamicBuffer<Person> members, in SimClock clock, ulong personId, InspectView view)
        {
            HashSet<ulong> patients = Simulation.Services.HealthSystem.CareOf(em.World)?.InpatientPeople((int)clock.DayNumber);
            var queue = new NativeQueue<TripRequest>(Allocator.TempJob);
            List<TripRequest> trips;
            try
            {
                DayPlanner.Plan(e, h, members.AsNativeArray(), (int)clock.DayNumber, clock.WorldSeed, 1, SchoolCalendar.Current,
                    PublicHolidayCalendar.Current.At((int)clock.DayNumber), DrivingAge.Current, queue.AsParallelWriter());
                trips = new List<TripRequest>(queue.Count);
                while (queue.TryDequeue(out TripRequest t))
                {
                    if (Simulation.Services.DiseaseSession.IsIll(t.PersonId) || patients != null && patients.Contains(t.PersonId)) continue;
                    if (personId == 0 || t.PersonId == personId) trips.Add(t);
                }
            }
            finally
            {
                queue.Dispose();
            }

            trips.Sort(new DayPlanner.DepartureOrder());
            // TRANSLATORS: A text in the household inspector, beside the calendar icon. {0} is the count
            view.Section(IconKind.Calendar, Translations.N(trips.Count, "{0} trip today", "{0} trips today"));
            if (trips.Count == 0)
            {
                view.Note(h.IsHomeless ? Translations.T("Without a home there is nowhere to set out from.") : Translations.T("Staying in today."));
                return;
            }

            foreach (TripRequest t in trips)
            {
                bool begun = t.DepartCalendarMs <= clock.CalendarMs;
                float metres = math.distance(t.From.Position, t.To.Position);
                string who = personId != 0 ? null : Who(members, t.PersonId, (int)clock.DayNumber);
                string text = who == null
                    ? Translations.T("{0} {1}", GameDates.Time(t.DepartCalendarMs), Translations.T(HouseholdFacts.Purpose((int)t.Purpose)))
                    // TRANSLATORS: A text in the household inspector. {0} is a time; {1} is the t; {2} is the who
                    : Translations.T("{0} {1}: {2}", GameDates.Time(t.DepartCalendarMs), Translations.T(HouseholdFacts.Purpose((int)t.Purpose)), who);
                int minutes = DayPlanner.EstimateTravelSeconds(metres, t.CarAvailable != 0 && metres > 1500f) / 60;
                // No shop or park of its own near home: where to is found when they leave, so no distance is known.
                bool somewhere = Anywhere(t.To) || Anywhere(t.From);
                string tooltip = somewhere ? null : t.CarAvailable != 0
                    // TRANSLATORS: A text in the household inspector. {0} is a length; {1} is the minutes
                    ? Translations.T("{0}, about {1} min; a car is free for it", DisplayUnits.Length(metres), minutes)
                    // TRANSLATORS: A text in the household inspector. {0} is a length; {1} is the minutes
                    : Translations.T("{0}, about {1} min", DisplayUnits.Length(metres), minutes);
                view.Row(PurposeIcon(t.Purpose), text, tooltip, begun ? FactTone.Good : FactTone.Normal);
            }

            int sampleEvery = SampleEvery(em);
            if (sampleEvery > 1)
            {
                // TRANSLATORS: Note under a household's trips in its inspector. {0} is a number: one trip in that many is driven, set by the pace and the simulation detail.
                view.Note(Translations.T("At this pace and detail only one trip in {0} is driven on the roads; every trip is listed.", sampleEvery));
            }
        }

        static bool Anywhere(PlaceRef place) => place.Id == TripDestinations.NoPlace && (place.Kind == PlaceKind.Shops || place.Kind == PlaceKind.Leisure);

        // ---- Helpers ----

        /// <summary>A link row: clicking it opens something else in the panel.</summary>
        static void Link(VisualElement row, System.Action open)
        {
            row.Add(new Icon(IconKind.Next).Classes("os-lead-sm"));
            row.RegisterCallback<ClickEvent>(_ => open());
        }

        static string Doing(in Person p)
        {
            if (p.Activity == Activity.Working && p.Work.Kind == PlaceKind.Outside)
            {
                return Translations.T("Working outside the city");
            }

            return Translations.T(HouseholdFacts.Activity((int)p.Activity));
        }

        static string Who(DynamicBuffer<Person> members, ulong personId, int today)
        {
            int i = IndexOf(members, personId);
            return i < 0 ? Translations.T("someone who left") :
                // TRANSLATORS: A text in the household inspector. {0} is the tc; {1} is the age on
                Translations.T("{0}, {1}", Translations.TC("household", HouseholdFacts.Role((int)members[i].Role)), Demography.AgeOn(members[i].BirthDay, today));
        }

        /// <summary>The members' ages, eldest first: "42, 40, 9".</summary>
        static string Ages(DynamicBuffer<Person> members, int today)
        {
            var ages = new List<int>(members.Length);
            for (int i = 0; i < members.Length; i++) ages.Add(Demography.AgeOn(members[i].BirthDay, today));
            ages.Sort((a, b) => b.CompareTo(a));
            return string.Join(", ", ages);
        }

        static int IndexOf(DynamicBuffer<Person> members, ulong personId)
        {
            for (int i = 0; i < members.Length; i++)
            {
                if (members[i].Id == personId) return i;
            }

            return -1;
        }

        /// <summary>The building standing on a point, or Entity.Null.</summary>
        static Entity BuildingAt(EntityManager em, float3 position)
        {
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<Building>());
            using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
            using NativeArray<Building> buildings = query.ToComponentDataArray<Building>(Allocator.Temp);
            var p = new float2(position.x, position.z);
            for (int i = 0; i < buildings.Length; i++)
            {
                if (buildings[i].Footprint.Contains(p, 0.5f)) return entities[i];
            }

            return Entity.Null;
        }

        static string BuildingName(EntityManager em, Entity building)
        {
            Building b = em.GetComponentData<Building>(building);
            ZoneRules zone = ZoneCatalog.FromValue(b.Zone);
            // TRANSLATORS: A text in the household inspector. Short text: keep the translation short too
            return zone != null ? Translations.T(zone.Name) : Translations.T("Building");
        }

        static string Clock(int minuteOfDay) => $"{minuteOfDay / 60 % 24:00}:{minuteOfDay % 60:00}";

        static SimClock Clock(EntityManager em)
        {
            using EntityQuery query = em.CreateEntityQuery(typeof(SimClock));
            return query.TryGetSingleton(out SimClock clock) ? clock : default;
        }

        static PeopleSettings Settings(EntityManager em)
        {
            using EntityQuery query = em.CreateEntityQuery(typeof(PeopleSingleton), typeof(PeopleSettings));
            return query.TryGetSingleton(out PeopleSettings settings) ? settings : PeopleSettings.Default;
        }

        static int SampleEvery(EntityManager em)
        {
            using EntityQuery query = em.CreateEntityQuery(typeof(PeopleSingleton), typeof(TripExchange));
            return query.TryGetSingleton(out TripExchange exchange) ? exchange.SampleEvery : 1;
        }

        static IconKind ActivityIcon(Activity activity) => activity switch
        {
            Activity.Infant => IconKind.Infant,
            Activity.Pupil => IconKind.Pupil,
            Activity.Student => IconKind.Graduate,
            Activity.Working => IconKind.Work,
            Activity.JobSeeking => IconKind.JobSeeking,
            _ => IconKind.Retired,
        };

        static IconKind PurposeIcon(TripPurpose purpose) => purpose switch
        {
            TripPurpose.Work => IconKind.Work,
            TripPurpose.School => IconKind.Pupil,
            TripPurpose.Escort => IconKind.Pupil,
            TripPurpose.Shopping => IconKind.Shop,
            TripPurpose.Leisure => IconKind.Trees,
            _ => IconKind.Home,
        };
    }
}
