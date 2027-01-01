using System.Collections.Generic;
using OpenSquare.Core.People;
using OpenSquare.Core.Services;
using OpenSquare.Simulation.Services;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.People
{
    /// <summary>Someone who died, where they lay, and the household they leave.</summary>
    public struct PersonDeath
    {
        public Entity Household;
        public ulong PersonId;
        public float X, Z;
    }

    /// <summary>
    /// What happens to a household after any death in it (issue #1866), whoever
    /// reports it: the life table (<see cref="LifeCycleSystem"/>), the hospitals
    /// (<see cref="HealthSystem"/>), a disease (<see cref="DiseaseSystem"/>), a
    /// disaster or a crash (<c>DisasterCasualties</c>). A grown-up who is left
    /// heads the household (<see cref="HouseholdRules.EnsureHead"/>). Children
    /// left without one are taken in by a household of the city, family first
    /// (<see cref="FindGuardian"/>), with what their parents leave them; with
    /// nobody here they go to relatives outside. Always on the main thread after
    /// the parallel jobs, in household id order, without a random draw, so every
    /// machine of a shared game does the same.
    /// </summary>
    public static class HouseholdLosses
    {
        /// <summary>Ages of the head of a household that takes in children it is not related to.</summary>
        public const int GuardianFrom = 25, GuardianTo = 64;

        /// <summary>What became of the households that lost someone.</summary>
        public struct Report
        {
            /// <summary>Children a household of the city took in.</summary>
            public int TakenIn;

            /// <summary>Children who went to relatives outside.</summary>
            public int LeftCity;
        }

        /// <summary>
        /// Takes the dead out of their households: their jobs are given back,
        /// the population's deaths counted and the city's deathcare told, once
        /// each (someone named twice dies once). <paramref name="settle"/> false
        /// leaves the households as they are for <see cref="Settle(EntityManager, int)"/>
        /// later (one call after all of a disaster's blows). <paramref name="died"/>
        /// gets, when given, the indices in <paramref name="dead"/> of those who
        /// really died. Returns how many. The life table's own deaths do not
        /// come through here: its job takes them out itself.
        /// </summary>
        public static int Die(EntityManager em, IReadOnlyList<PersonDeath> dead, int today, bool settle = true, List<int> died = null)
        {
            if (dead == null || dead.Count == 0) return 0;
            DeathcareLedger deathcare = DeathcareSystem.Of(em.World);
            int n = 0;
            for (int k = 0; k < dead.Count; k++)
            {
                PersonDeath d = dead[k];
                if (!em.Exists(d.Household) || !em.HasComponent<Household>(d.Household) || !em.HasBuffer<Person>(d.Household)) continue;
                DynamicBuffer<Person> members = em.GetBuffer<Person>(d.Household);
                for (int i = 0; i < members.Length; i++)
                {
                    if (members[i].Id != d.PersonId) continue;
                    if (members[i].JobId >= 0) CityMarkets.Jobs.Release(members[i].JobId, d.PersonId);
                    members.RemoveAt(i);
                    Household h = em.GetComponentData<Household>(d.Household);
                    h.LostMember = true;
                    em.SetComponentData(d.Household, h);
                    deathcare?.Died(d.X, d.Z, today, h.Id);
                    died?.Add(k);
                    n++;
                    break;
                }
            }

            if (n == 0) return 0;
            using (EntityQuery q = em.CreateEntityQuery(typeof(PopulationStats)))
            {
                if (q.TryGetSingletonEntity<PopulationStats>(out Entity statsEntity))
                {
                    PopulationStats stats = em.GetComponentData<PopulationStats>(statsEntity);
                    stats.DeathsThisMonth += n;
                    stats.DeathsThisYear += n;
                    em.SetComponentData(statsEntity, stats);
                }
            }

            if (settle) Settle(em, today);
            return n;
        }

        /// <summary>
        /// Puts the households that lost someone this month in order
        /// (<see cref="Household.LostMember"/>), and removes those nobody is left
        /// in, giving their homes back. Structural changes: outside any loop over
        /// households.
        /// </summary>
        public static Report Settle(EntityManager em, int today)
        {
            HouseholdOps.RemoveEmptyHouseholds(em);
            var lost = new List<(uint id, Entity e)>();
            using (EntityQuery query = em.CreateEntityQuery(ComponentType.ReadWrite<Household>(), ComponentType.ReadWrite<Person>()))
            using (NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp))
            using (NativeArray<Household> households = query.ToComponentDataArray<Household>(Allocator.Temp))
            {
                for (int i = 0; i < entities.Length; i++)
                {
                    if (households[i].LostMember) lost.Add((households[i].Id, entities[i]));
                }
            }

            if (lost.Count == 0) return default;
            lost.Sort((a, b) => a.id.CompareTo(b.id));
            var children = new List<Entity>();
            foreach ((uint _, Entity e) in lost)
            {
                NativeArray<Person> members = em.GetBuffer<Person>(e).AsNativeArray();
                if (!HouseholdRules.EnsureHead(members, today))
                {
                    children.Add(e);
                    continue;
                }

                Household h = em.GetComponentData<Household>(e);
                h.Kind = HouseholdRules.Classify(members, today);
                em.SetComponentData(e, h);
            }

            return HouseChildren(em, children, today);
        }

        /// <summary>
        /// Finds a home for the children of households with no grown-up left
        /// (in household id order): with <see cref="FindGuardian"/>'s household, which gets
        /// what they owned too (<see cref="HouseholdSavings.Join"/>), or outside
        /// the city, counted with those who leave it.
        /// </summary>
        internal static Report HouseChildren(EntityManager em, List<Entity> orphaned, int today)
        {
            var report = new Report();
            if (orphaned.Count == 0) return report;
            Entity singleton = PeopleWorld.Ensure(em);
            PeopleSettings settings = em.GetComponentData<PeopleSettings>(singleton);
            List<Guardian> guardians = null;
            int householdsLeft = 0;
            foreach (Entity e in orphaned)
            {
                if (!em.Exists(e)) continue;
                int count = em.GetBuffer<Person>(e, true).Length;
                if (count == 0) continue;
                guardians ??= Guardians(em, settings, today);
                Household left = em.GetComponentData<Household>(e);
                int at = FindGuardian(guardians, left, em.GetBuffer<Person>(e, true), settings.LivingCostChildCents);
                if (at < 0)
                {
                    HouseholdOps.Remove(em, e);
                    report.LeftCity += count;
                    householdsLeft++;
                    continue;
                }

                Guardian g = guardians[at];
                Household h = em.GetComponentData<Household>(g.Entity);
                HouseholdSavings.Join(CityMarkets.Housing, ref left, ref h);
                em.SetComponentData(e, left);
                DynamicBuffer<Person> from = em.GetBuffer<Person>(e);
                DynamicBuffer<Person> to = em.GetBuffer<Person>(g.Entity);
                for (int i = 0; i < count; i++)
                {
                    Person child = from[i];
                    child.Role = HouseholdRole.Child;
                    to.Add(child);
                }

                from.Clear();
                h.Kind = HouseholdRules.Classify(to.AsNativeArray(), today);
                HouseholdOps.UsePlaces(ref h, to, today); // the schools near their new home
                em.SetComponentData(g.Entity, h);
                HouseholdOps.Remove(em, e);
                g.SpareBeds = math.max(0, g.SpareBeds - count);
                g.SpareCents -= (long)settings.LivingCostChildCents * count;
                g.CashCents = h.CashCents;
                report.TakenIn += count;
            }

            if (report.LeftCity > 0)
            {
                PopulationStats stats = em.GetComponentData<PopulationStats>(singleton);
                stats.DeparturesThisMonth += report.LeftCity;
                stats.DeparturesThisYear += report.LeftCity;
                stats.HouseholdsLeftThisMonth += householdsLeft;
                em.SetComponentData(singleton, stats);
            }

            return report;
        }

        /// <summary>A household that could take children in.</summary>
        sealed class Guardian
        {
            public Entity Entity;
            public uint Id;
            public float3 Home;

            /// <summary>The households its grown-ups were first counted in (<see cref="PersonIds"/>), by which a child knows its family.</summary>
            public readonly List<uint> Families = new List<uint>(2);

            /// <summary>Its head is of an age to take in children of others.</summary>
            public bool OfAge;

            /// <summary>Children its home has beds for, and what is left of a month's income after rent and living costs, cents.</summary>
            public int SpareBeds;
            public long SpareCents;
            public long CashCents;
        }

        /// <summary>The households with a home and a grown-up, in household id order.</summary>
        static List<Guardian> Guardians(EntityManager em, in PeopleSettings settings, int today)
        {
            var list = new List<Guardian>();
            IHousingMarket market = CityMarkets.Housing;
            using NativeArray<Entity> households = HouseholdOps.SortedHouseholds(em, Allocator.Temp);
            foreach (Entity e in households)
            {
                Household h = em.GetComponentData<Household>(e);
                if (h.IsHomeless) continue;
                NativeArray<Person> members = em.GetBuffer<Person>(e, true).AsNativeArray();
                Guardian g = null;
                for (int i = 0; i < members.Length; i++)
                {
                    Person p = members[i];
                    if (!HouseholdRules.IsAdult(p, today)) continue;
                    g ??= new Guardian { Entity = e, Id = h.Id, Home = h.HomePosition };
                    uint family = PersonIds.FirstHousehold(p.Id);
                    if (!g.Families.Contains(family)) g.Families.Add(family);
                    int age = Demography.AgeOn(p.BirthDay, today);
                    if (p.Role == HouseholdRole.Head) g.OfAge = age >= GuardianFrom && age <= GuardianTo;
                }

                if (g == null) continue;
                HomeOffer home = market.Get(h.HomeId);
                g.SpareBeds = home.HomeId == h.HomeId ? HouseholdRules.SpareBeds(members, today, home.Bedrooms) : 0;
                g.SpareCents = (long)h.MonthlyIncomeCents - h.MonthlyRentCents - HouseholdRules.LivingCosts(members, today, settings);
                g.CashCents = h.CashCents;
                list.Add(g);
            }

            return list;
        }

        /// <summary>
        /// Who takes the children in, or -1. Family first: a parent who had
        /// moved out, or a grown-up brother or sister, whatever room they have.
        /// Then a household with a head of 25 to 64, beds and money for all of
        /// them (brothers and sisters stay together) and no debt. Each time
        /// the nearest to the children's home, so they keep their school and
        /// friends if they can; the lower household id on a tie.
        /// </summary>
        static int FindGuardian(List<Guardian> guardians, in Household home, DynamicBuffer<Person> children, int childCents)
        {
            var families = new List<uint>(2);
            for (int i = 0; i < children.Length; i++)
            {
                uint family = PersonIds.FirstHousehold(children[i].Id);
                if (!families.Contains(family)) families.Add(family);
            }

            int best = -1;
            bool bestRelated = false;
            float bestDistance = float.MaxValue;
            for (int i = 0; i < guardians.Count; i++)
            {
                Guardian g = guardians[i];
                bool related = false;
                foreach (uint family in g.Families) related |= families.Contains(family);
                if (bestRelated && !related) continue;
                if (!related && (!g.OfAge || g.CashCents < 0 || g.SpareBeds < children.Length || g.SpareCents < (long)childCents * children.Length)) continue;
                float distance = math.distancesq(g.Home.xz, home.HomePosition.xz);
                if (related == bestRelated && best >= 0 && distance >= bestDistance) continue;
                best = i;
                bestRelated = related;
                bestDistance = distance;
            }

            return best;
        }
    }
}
