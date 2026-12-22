using OpenSquare.Core.People;
using OpenSquare.Simulation.People;
using Unity.Entities;

namespace OpenSquare.UI
{
    /// <summary>
    /// The population numbers a panel shows (#1016). The saved count is made
    /// once a day; a panel opened in the middle of the day asks for a fresh
    /// count with <see cref="Recount"/>, which <see cref="PopulationStatsSystem.Count"/>
    /// makes without writing anything, and shows it until the simulation's own
    /// count is newer. The month's and year's births, deaths and moves always
    /// come from the saved count, so they go on changing while the panel is open.
    /// </summary>
    sealed class PopulationView
    {
        EntityQuery m_Query;
        World m_QueryWorld;

        bool m_HasFresh;
        PopulationStats m_Fresh;
        PopulationStats m_SavedAtFresh;
        readonly AgePyramidBand[] m_FreshPyramid = new AgePyramidBand[AgePyramidBand.Count];
        readonly AgePyramidBand[] m_Pyramid = new AgePyramidBand[AgePyramidBand.Count];

        /// <summary>Counts the population now, for this view only.</summary>
        public void Recount()
        {
            m_HasFresh = false;
            if (!TrySingleton(out World world, out Entity e)) return;
            EntityManager em = world.EntityManager;
            if (!PopulationStatsSystem.Count(em, out m_Fresh, m_FreshPyramid)) return;
            m_SavedAtFresh = em.GetComponentData<PopulationStats>(e);
            m_HasFresh = true;
        }

        /// <summary>
        /// The numbers to show: the fresh count while the saved one has not
        /// been redone since, else the saved one. The pyramid array is this
        /// view's own and is overwritten by the next call.
        /// </summary>
        public bool TryRead(out PopulationStats stats, out AgePyramidBand[] pyramid, out DynamicBuffer<PopulationMonth> history)
        {
            stats = default;
            pyramid = m_Pyramid;
            history = default;
            if (!TrySingleton(out World world, out Entity e)) return false;
            EntityManager em = world.EntityManager;
            PopulationStats saved = em.GetComponentData<PopulationStats>(e);
            history = em.GetBuffer<PopulationMonth>(e, true);
            if (m_HasFresh && SameCount(saved, m_SavedAtFresh))
            {
                stats = m_Fresh;
                CarryEvents(ref stats, saved);
                System.Array.Copy(m_FreshPyramid, m_Pyramid, m_Pyramid.Length);
                return true;
            }

            m_HasFresh = false;
            stats = saved;
            DynamicBuffer<AgePyramidBand> bands = em.GetBuffer<AgePyramidBand>(e, true);
            for (int i = 0; i < m_Pyramid.Length; i++) m_Pyramid[i] = i < bands.Length ? bands[i] : default;
            return true;
        }

        bool TrySingleton(out World world, out Entity e)
        {
            e = Entity.Null;
            world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated)
            {
                m_HasFresh = false;
                return false;
            }

            if (m_QueryWorld != world)
            {
                m_Query = world.EntityManager.CreateEntityQuery(typeof(PeopleSingleton));
                m_QueryWorld = world;
                m_HasFresh = false;
            }

            return m_Query.TryGetSingletonEntity<PeopleSingleton>(out e);
        }

        /// <summary>Whether the saved count is still the one there was at the fresh count: not recounted since.</summary>
        static bool SameCount(in PopulationStats a, in PopulationStats b) =>
            a.Day == b.Day && a.Residents == b.Residents && a.Households == b.Households && a.Workers == b.Workers &&
            a.JobSeekers == b.JobSeekers && a.MedianHouseholdIncomeCents == b.MedianHouseholdIncomeCents && a.AverageHealth == b.AverageHealth;

        static void CarryEvents(ref PopulationStats s, in PopulationStats saved)
        {
            s.BirthsThisMonth = saved.BirthsThisMonth;
            s.DeathsThisMonth = saved.DeathsThisMonth;
            s.ArrivalsThisMonth = saved.ArrivalsThisMonth;
            s.DeparturesThisMonth = saved.DeparturesThisMonth;
            s.BirthsThisYear = saved.BirthsThisYear;
            s.DeathsThisYear = saved.DeathsThisYear;
            s.ArrivalsThisYear = saved.ArrivalsThisYear;
            s.DeparturesThisYear = saved.DeparturesThisYear;
            s.HouseholdsArrivedThisMonth = saved.HouseholdsArrivedThisMonth;
            s.HouseholdsLeftThisMonth = saved.HouseholdsLeftThisMonth;
        }
    }
}
