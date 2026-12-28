using System;
using System.Collections.Generic;
using OpenSquare.Core.Disasters;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Zoning;
using OpenSquare.Simulation.Services;
using OpenSquare.Simulation.Zoning;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Disasters
{
    /// <summary>
    /// The dead and hurt of a volcano, a landslide, a storm and a wildfire
    /// (issue #1817), taken where people are at that time of day and never from
    /// those evacuated (<see cref="DisasterCasualties"/>), by the rates of
    /// <see cref="NaturalCasualtyRates"/>. Main thread, the same on every machine.
    /// </summary>
    public static class NaturalCasualties
    {
        /// <summary>Random streams of who is taken. Never reuse them.</summary>
        const uint LandslideStream = 0x1817_0001u, LavaStream = 0x1817_0002u, RoofStream = 0x1817_0003u, WildfireStream = 0x1817_0004u, StormStream = 0x1817_0005u;

        /// <summary>Floors a service building is taken to have (a school, a clinic), and half its side, metres.</summary>
        const int ServiceFloors = 2;
        const float ServiceHalfM = GroundSettling.ServiceHalfM;

        /// <summary>
        /// The buildings and service buildings <paramref name="chanceAt"/> gives a chance at their centre (x, z, floors),
        /// within the area (min x, min z, max x, max z), in persistent-id order.
        /// </summary>
        static BuildingHits HitsWhere(EntityManager em, Func<float, float, int, CasualtyChance> chanceAt, float4 area)
        {
            var hits = new BuildingHits();
            bool In(float x, float z) => x >= area.x && x <= area.z && z >= area.y && z <= area.w;
            foreach (Entity e in ById(em, ComponentType.ReadOnly<Building>()))
            {
                if (em.HasComponent<UnderConstruction>(e) || em.HasComponent<UnderDemolition>(e)) continue;
                Building b = em.GetComponentData<Building>(e);
                float2 c = b.Footprint.Centre;
                if (In(c.x, c.y)) hits.Add(e, c.x, c.y, math.cmax(b.Footprint.HalfSize), chanceAt(c.x, c.y, math.max(1, (int)b.Floors)));
            }

            foreach (Entity e in ById(em, ComponentType.ReadOnly<ServiceBuilding>()))
            {
                float2 p = em.GetComponentData<ServiceBuilding>(e).Position;
                if (In(p.x, p.y)) hits.Add(e, p.x, p.y, ServiceHalfM, chanceAt(p.x, p.y, ServiceFloors));
            }

            return hits;
        }

        static List<Entity> ById(EntityManager em, ComponentType type)
        {
            using EntityQuery q = em.CreateEntityQuery(type, ComponentType.ReadOnly<PersistentId>());
            using NativeArray<Entity> entities = q.ToEntityArray(Allocator.Temp);
            using NativeArray<PersistentId> ids = q.ToComponentDataArray<PersistentId>(Allocator.Temp);
            var order = new List<(ulong id, Entity e)>(entities.Length);
            for (int i = 0; i < entities.Length; i++) order.Add((ids[i].Value, entities[i]));
            order.Sort((a, b) => a.id.CompareTo(b.id));
            return order.ConvertAll(o => o.e);
        }

        /// <summary>
        /// A landslide's: under its debris by how deep it lies (<see cref="NaturalCasualtyRates.Debris"/>), indoors and out;
        /// in a building on the ground that slid, by how much of it is ruined.
        /// <paramref name="changeAt"/> is how far the ground moves at a point (debris above 0), metres;
        /// <paramref name="ruinAt"/> how much it ruins there, thousandths. Call it before the ground moves.
        /// </summary>
        public static CasualtyCount Landslide(EntityManager em, int disasterId, Func<float, float, float> changeAt, Func<float, float, int> ruinAt, float4 area)
        {
            BuildingHits hits = HitsWhere(em, (x, z, floors) =>
            {
                float change = changeAt(x, z);
                return change > 0f ? NaturalCasualtyRates.Debris(change, floors) : BuildingCasualties.At(ruinAt(x, z));
            }, area);
            return DisasterCasualties.Take(em, disasterId, LandslideStream, 0, DisasterDamage.Clock(em), spot =>
                spot.Where == Whereabouts.Outdoors ? NaturalCasualtyRates.Debris(changeAt(spot.X, spot.Z)) : hits.At(spot));
        }

        /// <summary>People in the buildings lava has just buried. <paramref name="hour"/> tells one eruption's hours apart.</summary>
        public static CasualtyCount Lava(EntityManager em, int disasterId, Func<float, float, bool> buriedNow, float4 area, long hour)
        {
            BuildingHits hits = HitsWhere(em, (x, z, floors) => buriedNow(x, z) ? NaturalCasualtyRates.Lava : default, area);
            hits.OutdoorsShare = 0; // out of doors they see it come
            return DisasterCasualties.InBuildings(em, hits, disasterId, LavaStream, (ulong)hour, DisasterDamage.Clock(em));
        }

        /// <summary>
        /// People under the roofs the ash has just brought down, or damaged, by where each building stands
        /// (<paramref name="levels"/>: how hard it was hit, thousandths, <see cref="VolcanicAsh.RoofDamage"/>).
        /// </summary>
        public static CasualtyCount Roofs(EntityManager em, int disasterId, Dictionary<(float x, float z), int> levels, long hour)
        {
            if (levels.Count == 0) return default;
            BuildingHits hits = HitsWhere(em, (x, z, floors) => !levels.TryGetValue((x, z), out int level) ? default
                : level >= 1000 ? NaturalCasualtyRates.RoofCollapse(floors)
                : BuildingCasualties.At(level * DamageRules.VulnerabilityPermille(DamageTarget.Building, DisasterHazard.Ash) / 1000),
                new float4(float.MinValue, float.MinValue, float.MaxValue, float.MaxValue));
            hits.OutdoorsShare = 0; // a roof falls in, not into the street
            return DisasterCasualties.InBuildings(em, hits, disasterId, RoofStream, (ulong)hour, DisasterDamage.Clock(em));
        }

        /// <summary>People still in the buildings a wildfire has just set alight, and those out of doors beside them. The step's number tells one fire's blows apart.</summary>
        public static CasualtyCount Wildfire(EntityManager em, int disasterId, List<Entity> caught, ulong step)
        {
            if (caught.Count == 0) return default;
            var hits = new BuildingHits { OutdoorsShare = NaturalCasualtyRates.WildfireOutdoorsShare };
            foreach (Entity e in caught)
            {
                Building b = em.GetComponentData<Building>(e);
                hits.Add(e, b.Footprint.Centre.x, b.Footprint.Centre.y, math.cmax(b.Footprint.HalfSize), NaturalCasualtyRates.WildfireInside);
            }

            return DisasterCasualties.InBuildings(em, hits, disasterId, WildfireStream, step, DisasterDamage.Clock(em));
        }

        /// <summary>An hour of a storm: people in the buildings it damaged (<paramref name="hits"/>), and under what falls out of doors.</summary>
        public static CasualtyCount StormHour(EntityManager em, int disasterId, BuildingHits hits, float gustMs, bool warned, long hour)
        {
            CasualtyChance outdoors = NaturalCasualtyRates.StormOutdoors(gustMs, warned);
            if (hits.Count == 0 && outdoors.None) return default;
            return DisasterCasualties.Take(em, disasterId, StormStream, (ulong)hour, DisasterDamage.Clock(em), spot =>
            {
                CasualtyChance here = hits.At(spot);
                return spot.Where != Whereabouts.Outdoors ? here
                    : new CasualtyChance(Math.Max(here.Death, outdoors.Death), Math.Max(here.Injury, outdoors.Injury));
            });
        }

        /// <summary>A sentence on the dead and hurt for a notice, with a space before it; empty when there are none.</summary>
        public static string Sentence(int deaths, int injured) =>
            // TRANSLATORS: Ends a notice on a storm, a landslide, a wildfire or a volcano. {0} is how many people died; {1} is how many were hurt
            deaths + injured <= 0 ? string.Empty : " " + Translations.T("People killed: {0}; hurt: {1}.", DisplayUnits.Count(deaths), DisplayUnits.Count(injured));
    }
}
