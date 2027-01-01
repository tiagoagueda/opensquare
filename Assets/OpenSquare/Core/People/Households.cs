using System.Collections.Generic;
using OpenSquare.Core.Economy;
using Unity.Collections;
using Unity.Mathematics;

namespace OpenSquare.Core.People
{
    /// <summary>Rules about whole households: what kind they are, what they need, what they earn.</summary>
    public static class HouseholdRules
    {
        /// <summary>Gross wages people expect for each skill when they decide whether to move here, in cents a month (Portugal 2025).</summary>
        public static int ExpectedWage(SkillLevel skill) => skill switch
        {
            SkillLevel.Basic => 870_00,
            SkillLevel.Skilled => 1100_00,
            SkillLevel.Professional => 1600_00,
            _ => 2600_00,
        };

        /// <summary>Monthly pension, in cents: about 60% of the wage of the person's skill.</summary>
        public static int Pension(SkillLevel skill) => ExpectedWage(skill) * 60 / 100;

        public static bool IsAdult(in Person p, int today) => Demography.AgeOn(p.BirthDay, today) >= Demography.AdultAge;

        /// <summary>
        /// The kind of household by its members' roles (issue #1866): a son or
        /// daughter who has grown up is still the family's child, so a couple
        /// with a 19-year-old is a couple with children.
        /// </summary>
        public static HouseholdKind Classify(NativeArray<Person> members, int today)
        {
            if (members.Length == 1 && IsAdult(members[0], today)) return HouseholdKind.Single;
            int parents = 0, children = 0, others = 0;
            for (int i = 0; i < members.Length; i++)
            {
                switch (members[i].Role)
                {
                    case HouseholdRole.Head:
                    case HouseholdRole.Partner: parents++; break;
                    case HouseholdRole.Child: children++; break;
                    default: others++; break;
                }
            }

            if (others > 0 || parents == 0 || parents > 2) return HouseholdKind.Other;
            if (parents == 2) return children > 0 ? HouseholdKind.CoupleWithChildren : HouseholdKind.Couple;
            return children > 0 ? HouseholdKind.SingleParent : HouseholdKind.Single;
        }

        /// <summary>
        /// Makes sure a grown-up heads the household (issue #1866), after a
        /// death or a separation: the head if there is one, else the partner,
        /// else the oldest other adult, else the oldest grown-up child. False
        /// when no adult is left, only children (or nobody).
        /// </summary>
        public static bool EnsureHead(NativeArray<Person> members, int today)
        {
            int best = -1, bestRank = int.MaxValue;
            for (int i = 0; i < members.Length; i++)
            {
                Person p = members[i];
                if (!IsAdult(p, today)) continue;
                int rank = p.Role == HouseholdRole.Head ? 0 : p.Role == HouseholdRole.Partner ? 1 : p.Role == HouseholdRole.Other ? 2 : 3;
                if (best >= 0)
                {
                    Person b = members[best];
                    bool older = p.BirthDay < b.BirthDay || (p.BirthDay == b.BirthDay && p.Id < b.Id);
                    if (rank > bestRank || (rank == bestRank && !older)) continue;
                }

                best = i;
                bestRank = rank;
            }

            if (best < 0) return false;
            if (bestRank > 0)
            {
                Person head = members[best];
                head.Role = HouseholdRole.Head;
                members[best] = head;
            }

            return true;
        }

        /// <summary>Bedrooms a household wants: one for the couple or each other adult, one per two children.</summary>
        public static int BedroomsNeeded(NativeArray<Person> members, int today)
        {
            CountRooms(members, today, out int adultRooms, out int children);
            return math.clamp(adultRooms + (children + 1) / 2, 1, 4);
        }

        /// <summary>How many more children a home of this many bedrooms has beds for, two to a room, with these people in it.</summary>
        public static int SpareBeds(NativeArray<Person> members, int today, int bedrooms)
        {
            CountRooms(members, today, out int adultRooms, out int children);
            return math.max(0, (bedrooms - adultRooms) * 2 - children);
        }

        static void CountRooms(NativeArray<Person> members, int today, out int adultRooms, out int children)
        {
            adultRooms = 0;
            children = 0;
            bool couple = false;
            for (int i = 0; i < members.Length; i++)
            {
                Person p = members[i];
                if (p.Role == HouseholdRole.Child && !IsAdult(p, today)) children++;
                else if (p.Role == HouseholdRole.Partner) couple = true;
                else adultRooms++;
            }

            if (couple && adultRooms == 0) adultRooms = 1;
        }

        /// <summary>Income the household can count on: wages, pensions, benefits, or what its skills would earn here.</summary>
        public static int MonthlyIncome(NativeArray<Person> members, in PeopleSettings settings, bool expected)
        {
            int income = 0;
            for (int i = 0; i < members.Length; i++)
            {
                Person p = members[i];
                switch (p.Activity)
                {
                    case Activity.Working: income += p.MonthlyWageCents; break;
                    case Activity.Retired: income += Pension(p.Skill); break;
                    case Activity.JobSeeking: income += expected ? ExpectedWage(p.Skill) : settings.UnemploymentBenefitCents; break;
                }
            }

            return income;
        }

        /// <summary>Pensions and unemployment benefits, in cents: what the state pays the household each month.</summary>
        public static int Transfers(NativeArray<Person> members, in PeopleSettings settings)
        {
            int income = 0;
            for (int i = 0; i < members.Length; i++)
            {
                if (members[i].Activity == Activity.Retired) income += Pension(members[i].Skill);
                else if (members[i].Activity == Activity.JobSeeking) income += settings.UnemploymentBenefitCents;
            }

            return income;
        }

        public static int LivingCosts(NativeArray<Person> members, int today, in PeopleSettings settings)
        {
            int costs = 0;
            for (int i = 0; i < members.Length; i++)
            {
                costs += IsAdult(members[i], today) ? settings.LivingCostAdultCents : settings.LivingCostChildCents;
            }

            return costs;
        }

        /// <summary>Most rent a household will pay, in cents: 40% of its income.</summary>
        public static int AffordableRent(int monthlyIncomeCents) => (int)((long)monthlyIncomeCents * 40 / 100);

        /// <summary>
        /// How happy a household is where it lives, 0 to 100. Jobs, money,
        /// quality of life, commute, health and, for religious people, a place
        /// of worship nearby all count.
        /// </summary>
        public static int Satisfaction(NativeArray<Person> members, in Household household, int today, int qualityOfLife, bool religiousServiceNear) =>
            SatisfactionPartsOf(members, household, qualityOfLife, religiousServiceNear).Score;

        /// <summary>
        /// <see cref="Satisfaction"/> in its parts (issue #664): the very terms
        /// the score adds, for the why card and the residents' thoughts. The
        /// score is their clamped sum, so the two cannot drift apart.
        /// </summary>
        public static SatisfactionParts SatisfactionPartsOf(NativeArray<Person> members, in Household household, int qualityOfLife, bool religiousServiceNear)
        {
            if (household.IsHomeless)
            {
                // Sleeping rough or in a shelter (issue #268).
                return SatisfactionParts.OfHomeless(Homelessness.Satisfaction(household.HomelessState));
            }

            int workingAge = 0, seeking = 0, religious = 0, health = 0;
            for (int i = 0; i < members.Length; i++)
            {
                Person p = members[i];
                if (p.Activity == Activity.Working || p.Activity == Activity.JobSeeking) workingAge++;
                if (p.Activity == Activity.JobSeeking) seeking++;
                if (p.IsReligious) religious++;
                health += p.Health;
            }

            return SatisfactionParts.Of(members.Length, workingAge, seeking, religious, health,
                household.MonthlyIncomeCents, household.MonthlyRentCents, household.CashCents, household.CommuteMinutes, qualityOfLife, religiousServiceNear);
        }

        /// <summary>Monthly chance (out of 10 000) that a household leaves the city.</summary>
        public static int LeaveChancePer10000(int satisfaction, bool homeless) =>
            homeless ? 2500 : 15 + math.max(0, 50 - satisfaction) * 6;

        /// <summary>
        /// Monthly chance (out of 10 000) that this household leaves the city:
        /// by its satisfaction, or, homeless, by whether it sleeps rough or in a
        /// shelter and for how long (issue #268, <see cref="Homelessness.LeaveChancePer10000"/>).
        /// </summary>
        public static int LeaveChancePer10000(in Household household) =>
            household.IsHomeless
                ? Homelessness.LeaveChancePer10000(household.HomelessState, household.HomelessMonths, household.OnNotice)
                : LeaveChancePer10000(household.Satisfaction, false);
    }

    /// <summary>
    /// Makes realistic households for newcomers and for a starting population:
    /// household types, ages, education and religion follow Portuguese 2021
    /// census proportions, younger and more mobile for migrants.
    /// </summary>
    public static class HouseholdGenerator
    {
        /// <summary>Random stream for new households.</summary>
        public const uint StreamId = 0x50454F02u;

        /// <summary>Fills <paramref name="people"/> with a new household's members and returns its starting savings, in cents.</summary>
        public static long Generate(uint householdId, int today, bool migrant, in PeopleSettings settings, ref Random random, List<Person> people)
        {
            people.Clear();
            ushort serial = 0;
            int roll = random.NextInt(0, 100);
            // Census 2021 shares (residents) or a younger mix (migrants).
            HouseholdKind kind = migrant
                ? roll < 35 ? HouseholdKind.Single : roll < 60 ? HouseholdKind.Couple : roll < 88 ? HouseholdKind.CoupleWithChildren : roll < 95 ? HouseholdKind.SingleParent : HouseholdKind.Other
                : roll < 25 ? HouseholdKind.Single : roll < 51 ? HouseholdKind.Couple : roll < 83 ? HouseholdKind.CoupleWithChildren : roll < 94 ? HouseholdKind.SingleParent : HouseholdKind.Other;

            int headAge = kind switch
            {
                HouseholdKind.Single => migrant ? random.NextInt(20, 46) : ResidentAge(ref random, 22),
                HouseholdKind.Couple => migrant ? random.NextInt(23, 50) : ResidentAge(ref random, 25),
                HouseholdKind.CoupleWithChildren => random.NextInt(26, 56),
                HouseholdKind.SingleParent => random.NextInt(24, 56),
                _ => random.NextInt(20, 70),
            };

            Sex headSex = random.NextBool() ? Sex.Male : Sex.Female;
            if (kind == HouseholdKind.SingleParent)
            {
                headSex = random.NextInt(0, 100) < 85 ? Sex.Female : Sex.Male;
            }

            Person head = Adult(householdId, ++serial, headAge, headSex, HouseholdRole.Head, today, settings, ref random);
            people.Add(head);

            if (kind == HouseholdKind.Couple || kind == HouseholdKind.CoupleWithChildren)
            {
                int partnerAge = math.max(Demography.AdultAge, headAge + random.NextInt(-5, 6));
                Sex partnerSex = random.NextInt(0, 100) < 98 ? (headSex == Sex.Male ? Sex.Female : Sex.Male) : headSex;
                Person partner = Adult(householdId, ++serial, partnerAge, partnerSex, HouseholdRole.Partner, today, settings, ref random);
                people.Add(partner);
            }

            if (kind == HouseholdKind.CoupleWithChildren || kind == HouseholdKind.SingleParent)
            {
                int r = random.NextInt(0, 100);
                int count = r < 55 ? 1 : r < 90 ? 2 : 3;
                int oldest = math.min(17, headAge - 20);
                for (int c = 0; c < count; c++)
                {
                    int age = random.NextInt(0, oldest + 1);
                    people.Add(Child(householdId, ++serial, age, today, head.IsReligious, ref random));
                }
            }

            if (kind == HouseholdKind.Other)
            {
                int extra = random.NextInt(1, 3);
                for (int c = 0; c < extra; c++)
                {
                    int age = math.clamp(headAge + random.NextInt(-10, 11), Demography.AdultAge, 95);
                    people.Add(Adult(householdId, ++serial, age, random.NextBool() ? Sex.Male : Sex.Female, HouseholdRole.Other, today, settings, ref random));
                }
            }

            int adults = 0;
            foreach (Person p in people)
            {
                if (p.Role != HouseholdRole.Child) adults++;
            }

            return adults * (long)random.NextInt(migrant ? 1500 : 3000, migrant ? 9000 : 30000) * 100;
        }

        /// <summary>
        /// Fills <paramref name="people"/> with a resident household drawn from
        /// a census (<see cref="CensusHouseholds.Draw"/>: roles and ages); the
        /// rest (sex, education, work, health, religion) as for any resident.
        /// Grown-up children stay children of the household. Returns its
        /// starting savings, in cents.
        /// </summary>
        public static long FromCensus(uint householdId, int today, List<CensusMember> members, in PeopleSettings settings, ref Random random, List<Person> people)
        {
            people.Clear();
            ushort serial = 0;
            Sex headSex = random.NextBool() ? Sex.Male : Sex.Female;
            bool hasPartner = false;
            foreach (CensusMember m in members) hasPartner |= m.Role == CensusRole.Partner;
            if (!hasPartner && members.Count > 1 && members[1].Role == CensusRole.Child)
            {
                headSex = random.NextInt(0, 100) < 85 ? Sex.Female : Sex.Male;
            }

            bool religious = false;
            int adults = 0;
            foreach (CensusMember m in members)
            {
                Person p;
                switch (m.Role)
                {
                    case CensusRole.Head:
                        p = Adult(householdId, ++serial, m.Age, headSex, HouseholdRole.Head, today, settings, ref random);
                        religious = p.IsReligious;
                        break;
                    case CensusRole.Partner:
                        Sex partnerSex = random.NextInt(0, 100) < 98 ? (headSex == Sex.Male ? Sex.Female : Sex.Male) : headSex;
                        p = Adult(householdId, ++serial, m.Age, partnerSex, HouseholdRole.Partner, today, settings, ref random);
                        break;
                    case CensusRole.Child when m.Age < Demography.AdultAge:
                        p = Child(householdId, ++serial, m.Age, today, religious, ref random);
                        break;
                    case CensusRole.Child:
                        p = Adult(householdId, ++serial, m.Age, random.NextBool() ? Sex.Male : Sex.Female, HouseholdRole.Child, today, settings, ref random);
                        break;
                    default:
                        p = Adult(householdId, ++serial, m.Age, random.NextBool() ? Sex.Male : Sex.Female, HouseholdRole.Other, today, settings, ref random);
                        break;
                }

                if (p.Role != HouseholdRole.Child) adults++;
                people.Add(p);
            }

            return math.max(1, adults) * (long)random.NextInt(3000, 30000) * 100;
        }

        /// <summary>Weights of ten-year bands from 25 for people living alone or as a couple without children (Portugal, census 2021): older than average.</summary>
        static readonly int[] s_ResidentBands = { 12, 13, 14, 18, 20, 16, 7 };

        /// <summary>An age for a resident living alone or as a couple: young adults to the very old, weighted like a census.</summary>
        static int ResidentAge(ref Random random, int youngest)
        {
            int total = 0;
            foreach (int w in s_ResidentBands) total += w;
            int r = random.NextInt(0, total);
            for (int band = 0; band < s_ResidentBands.Length; band++)
            {
                if (r < s_ResidentBands[band])
                {
                    return math.max(youngest, 25 + band * 10 + random.NextInt(0, 10));
                }

                r -= s_ResidentBands[band];
            }

            return 60;
        }

        static Person Adult(uint householdId, ushort serial, int age, Sex sex, HouseholdRole role, int today, in PeopleSettings settings, ref Random random)
        {
            Education education = EducationFor(age, ref random);
            Activity activity = Demography.DefaultActivity(age, education, settings.RetirementAge);
            if (activity == Activity.JobSeeking && age < Demography.DegreeAge && education == Education.Secondary && random.NextInt(0, 100) < 50)
            {
                activity = Activity.Student;
            }

            int entryAge = education == Education.Tertiary ? Demography.DegreeAge : Demography.AdultAge;
            int daysWorked = math.max(0, math.min(age, settings.RetirementAge) - entryAge) * 365 * 85 / 100;
            int religiousPercent = math.clamp(settings.ReligiousPercent - 20 + age / 3, 5, 95);
            return new Person
            {
                Id = PersonIds.Make(householdId, serial),
                BirthDay = Demography.BirthDayForAge(today, age, ref random),
                Sex = sex,
                Role = role,
                Education = education,
                Skill = Demography.SkillFor(education, daysWorked),
                Activity = activity,
                Health = (byte)math.clamp(Demography.ExpectedHealth(age) + random.NextInt(-10, 11), 5, 100),
                Religious = (byte)(random.NextInt(0, 100) < religiousPercent ? 1 : 0),
                JobId = -1,
                DaysWorked = daysWorked,
            };
        }

        static Person Child(uint householdId, ushort serial, int age, int today, bool religiousParent, ref Random random) =>
            new Person
            {
                Id = PersonIds.Make(householdId, serial),
                BirthDay = Demography.BirthDayForAge(today, age, ref random),
                Sex = random.NextInt(0, 100 + Demography.BoysPer100Girls) < Demography.BoysPer100Girls ? Sex.Male : Sex.Female,
                Role = HouseholdRole.Child,
                Education = age >= Demography.BasicSchoolEndAge ? Education.Basic : Education.None,
                Skill = SkillLevel.Basic,
                Activity = age < Demography.SchoolAge ? Activity.Infant : Activity.Pupil,
                Health = (byte)random.NextInt(80, 101),
                Religious = (byte)(religiousParent && random.NextInt(0, 100) < 85 ? 1 : 0),
                JobId = -1,
            };

        /// <summary>Education by birth cohort: younger generations studied longer (Portugal, census 2021).</summary>
        static Education EducationFor(int age, ref Random random)
        {
            int r = random.NextInt(0, 100);
            int tertiary, secondary, none;
            if (age < 25) { tertiary = 15; secondary = 70; none = 0; }
            else if (age < 35) { tertiary = 40; secondary = 37; none = 0; }
            else if (age < 45) { tertiary = 33; secondary = 32; none = 0; }
            else if (age < 55) { tertiary = 22; secondary = 27; none = 1; }
            else if (age < 65) { tertiary = 15; secondary = 20; none = 3; }
            else { tertiary = 8; secondary = 12; none = 15; }

            if (r < tertiary) return Education.Tertiary;
            if (r < tertiary + secondary) return Education.Secondary;
            if (r < tertiary + secondary + none) return Education.None;
            return Education.Basic;
        }
    }
}
