using System;
using System.Collections.Generic;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Services;
using OpenSquare.Core.Utilities;
using OpenSquare.Core.Zoning;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Presentation.Audio
{
    /// <summary>
    /// The hum of the works really standing and working near the camera (#1932);
    /// land only painted for industry is silent. A works is heard while it has
    /// a firm with people in it and electricity, and is not abandoned, burnt
    /// out or being pulled down; outside its firm's hours it is quieter.
    ///
    /// The buildings with industry in them are listed once for each
    /// <see cref="BuildingRegistry.Version"/>; after that only those near the
    /// camera are read, at most <see cref="MostRead"/> a look. It reads the
    /// city and changes nothing.
    /// </summary>
    public sealed class IndustryAmbience : IAmbienceSource
    {
        public static readonly IndustryAmbience Instance = new IndustryAmbience();

        /// <summary>Works whose state is read in one look; with more in view they take turns.</summary>
        public const int MostRead = 200;

        /// <summary>The list is made again at most this often, seconds, however fast the city grows.</summary>
        public const double ListInterval = 2.0;

        struct WorksPlace
        {
            public Entity Entity;
            public float2 At;
            public float Radius, Area, Loud;
        }

        static readonly Func<int, Firm> s_Firms = id => EconomySession.Current?.FirmById(id);

        readonly List<WorksPlace> m_Works = new List<WorksPlace>();
        readonly List<int> m_Near = new List<int>();
        readonly CarriedLevels<Entity> m_Carried = new CarriedLevels<Entity>();

        /// <summary>The works near the camera that sound: where, how far its plot reaches, how loud.</summary>
        readonly List<float4> m_Heard = new List<float4>();
        World m_World;
        EntityQuery m_Buildings, m_Registry;
        uint m_Version;
        bool m_Listed;
        double m_NextList;
        int m_Turn;

        /// <summary>Works near the camera that sound now.</summary>
        public int Heard => m_Heard.Count;

        public void Clear()
        {
            m_Works.Clear();
            m_Near.Clear();
            m_Heard.Clear();
            m_World = null;
            m_Listed = false;
            m_NextList = 0.0;
        }

        public void Listen(float2 xz, in AmbienceContext context, float[] levels)
        {
            float loudest = 0f;
            for (int i = 0; i < m_Heard.Count; i++)
            {
                float4 w = m_Heard[i];
                float reach = w.z + AmbienceRules.WorksReach;
                float d2 = math.distancesq(xz, w.xy);
                if (w.w <= loudest || d2 >= reach * reach) continue;
                loudest = math.max(loudest, w.w * AmbienceRules.WorksFrom(math.sqrt(d2) - w.z));
            }

            levels[(int)AmbienceLayer.Industry] += loudest;
        }

        /// <summary>Looks at the works within <paramref name="reach"/> metres of a place, at an hour of the shown day. <paramref name="now"/> is real time, seconds.</summary>
        public void Look(World world, float2 at, float reach, float hour, double now) => Look(world, at, reach, hour, now, s_Firms);

        /// <summary>As above, with the firms from elsewhere (tests).</summary>
        public void Look(World world, float2 at, float reach, float hour, double now, Func<int, Firm> firms)
        {
            m_Heard.Clear();
            if (world == null || !world.IsCreated)
            {
                Clear();
                return;
            }

            EntityManager em = world.EntityManager;
            List(world, em, now);
            m_Near.Clear();
            for (int i = 0; i < m_Works.Count; i++)
            {
                float far = reach + m_Works[i].Radius + AmbienceRules.WorksReach;
                if (math.distancesq(m_Works[i].At, at) < far * far) m_Near.Add(i);
            }

            int read = math.min(MostRead, m_Near.Count);
            if (m_Turn >= m_Near.Count) m_Turn = 0;
            for (int k = 0; k < read; k++)
            {
                int i = m_Near[(m_Turn + k) % m_Near.Count];
                WorksPlace w = m_Works[i];
                w.Loud = Loudness(em, w.Entity, w.Area, hour, firms);
                m_Works[i] = w;
            }

            m_Turn += read;
            for (int k = 0; k < m_Near.Count; k++)
            {
                WorksPlace w = m_Works[m_Near[k]];
                if (w.Loud > 0f) m_Heard.Add(new float4(w.At, w.Radius, w.Loud));
            }
        }

        void List(World world, EntityManager em, double now)
        {
            if (m_World != world)
            {
                Clear();
                m_World = world;
                m_Registry = em.CreateEntityQuery(ComponentType.ReadOnly<BuildingRegistry>());
                m_Buildings = em.CreateEntityQuery(ComponentType.ReadOnly<Building>(), ComponentType.ReadOnly<FirmSiteSlot>(), ComponentType.Exclude<UnderConstruction>());
            }

            uint version = m_Registry.TryGetSingleton(out BuildingRegistry registry) ? registry.Version : 0u;
            if (m_Listed && (version == m_Version || now < m_NextList)) return;
            m_Listed = true;
            m_Version = version;
            m_NextList = now + ListInterval;
            // Only MostRead are read a look: the others keep their loudness until their turn (#1932).
            m_Carried.Begin();
            for (int i = 0; i < m_Works.Count; i++) m_Carried.Keep(m_Works[i].Entity, m_Works[i].Loud);
            m_Works.Clear();
            if (m_Buildings.IsEmptyIgnoreFilter) return;

            // Read where they lie: a large city has tens of thousands, and few of them are works.
            m_Buildings.CompleteDependency();
            ComponentTypeHandle<Building> type = em.GetComponentTypeHandle<Building>(true);
            EntityTypeHandle entityType = em.GetEntityTypeHandle();
            using NativeArray<ArchetypeChunk> chunks = m_Buildings.ToArchetypeChunkArray(Allocator.Temp);
            foreach (ArchetypeChunk chunk in chunks)
            {
                NativeArray<Building> buildings = chunk.GetNativeArray(ref type);
                NativeArray<Entity> entities = chunk.GetNativeArray(entityType);
                for (int i = 0; i < buildings.Length; i++)
                {
                    if (buildings[i].IndustryArea <= 0f) continue;
                    Building b = buildings[i];
                    Rect2 lot = b.Plot.HalfSize.x > 0f ? b.Plot : b.Footprint;
                    m_Works.Add(new WorksPlace { Entity = entities[i], At = lot.Centre, Radius = math.length(lot.HalfSize), Area = b.IndustryArea, Loud = m_Carried.Of(entities[i]) });
                }
            }
        }

        /// <summary>How loud a works is now, 0 to 1: 0 unless it stands, has electricity and a firm with people in it.</summary>
        public static float Loudness(EntityManager em, Entity e, float area, float hour, Func<int, Firm> firms)
        {
            if (!em.Exists(e) || em.HasComponent<UnderDemolition>(e) || !em.HasComponent<FirmSiteSlot>(e)) return 0f;
            int id = em.GetComponentData<FirmSiteSlot>(e).FirmId;
            if (id < 0 || BuildingCondition.IsAbandoned(em, e) || BuildingFire.StateOf(em, e) == FireState.BurntOut) return 0f;
            if (em.HasComponent<UtilityService>(e) && !em.GetComponentData<UtilityService>(e).HasPower) return 0f;
            Firm firm = firms(id);
            if (firm?.Industry == null || firm.State != FirmState.Active || firm.Workers == 0) return 0f;
            // A shop or an office in a building that also has workshop floor does not hum.
            if (firm.Industry.Kind != IndustryKind.Producer && firm.Industry.LandUse != "industrial") return 0f;
            OpeningHours hours = firm.Hours;
            bool open = hours.AlwaysOpen || AmbienceRules.Open(hours.OpenMinute, hours.CloseMinute, hour);
            return AmbienceRules.Works(firm.Industry.PollutionClass, area, open, firm.WorkPermille / 1000f);
        }
    }
}
