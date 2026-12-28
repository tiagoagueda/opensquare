using System.IO;
using System.Linq;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Services;
using Unity.Collections;
using Unity.Entities;

namespace OpenSquare.Simulation.Services
{
    /// <summary>Singleton holding the world's service level per category (<see cref="ServiceLevels"/>, issue #282).</summary>
    public sealed class ServiceLevelState : IComponentData
    {
        public ServiceLevels Levels = new ServiceLevels();
    }

    /// <summary>
    /// The service level of each category (docs/design/SERVICES.md): read by
    /// the monthly staffing and the upkeep, changed by <c>SetServiceLevelCommand</c>.
    /// </summary>
    public static class ServiceLevelStore
    {
        /// <summary>The world's levels (all at full service until one is set).</summary>
        public static ServiceLevels Of(EntityManager em) => State(em).Levels;

        /// <summary>
        /// Sets a category's level (clamped to 0..10 000 basis points) and
        /// staffs its open buildings to it at once; its upkeep is booked again
        /// on the next tick. False when the level was already that.
        /// </summary>
        public static bool Set(EntityManager em, string categoryId, int levelBp)
        {
            ServiceLevels levels = Of(em);
            if (!levels.Set(categoryId, levelBp)) return false;
            int departmentBp = EconomySession.Current?.Budget.ServiceLevelBp(Departments.Services) ?? EconomyMath.BasisPoints;
            using (EntityQuery q = em.CreateEntityQuery(typeof(ServiceBuilding)))
            using (NativeArray<Entity> entities = q.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity e in entities)
                {
                    ServiceBuilding b = em.GetComponentData<ServiceBuilding>(e);
                    ServiceType type = ServiceGrowth.Of(ServiceRegistry.Current.Find(b.TypeKey), b.Wings);
                    if (!b.Open || type == null || type.CategoryId != categoryId) continue;
                    ServiceMonthSystem.Staff(ref b, type, levels.StaffingBp(categoryId, departmentBp), EconomySession.Current);
                    em.SetComponentData(e, b);
                }
            }

            ServiceBuildings.Bump(em);
            return true;
        }

        internal static void Replace(EntityManager em, ServiceLevels levels) => State(em).Levels = levels ?? new ServiceLevels();

        static ServiceLevelState State(EntityManager em)
        {
            using EntityQuery q = em.CreateEntityQuery(typeof(ServiceLevelState));
            if (!q.IsEmpty) return em.GetComponentData<ServiceLevelState>(q.GetSingletonEntity());
            Entity e = em.CreateEntity();
            em.SetName(e, "ServiceLevels"); // i18n-ignore: entity name for the debugger
            var state = new ServiceLevelState();
            em.AddComponentData(e, state);
            return state;
        }
    }

    /// <summary>
    /// Saves the service levels set below full service, by category id
    /// (<see cref="ServiceLevels.Write"/>). A save without it opens with every
    /// category at full service.
    /// </summary>
    [SaveSection]
    public sealed class ServiceLevelSaveSection : SaveSection
    {
        public override string Id => "services.levels";
        // 2: written since the ruleset decides who runs schools and universities (#1583); the layout is version 1's.
        public override int Version => 2;

        /// <summary>Right after the service buildings (430).</summary>
        public override int Order => 431;

        public override void Write(SaveWriter w) => ServiceLevelStore.Of(w.EntityManager).Write(w.Out);

        public override void Read(SaveReader r)
        {
            BinaryReader i = r.In;
            ServiceLevels levels = ServiceLevels.Read(i);
            if (r.Version < 2)
            {
                foreach (string id in levels.Reduced.Select(l => l.Key).Where(ServiceBuildingSaveSection.PassedToTheState).ToList()) levels.Set(id, ServiceLevels.FullBp);
            }

            ServiceLevelStore.Replace(r.EntityManager, levels);
        }

        public override void ReadMissing(SaveReader r) => ServiceLevelStore.Replace(r.EntityManager, new ServiceLevels());
    }
}
