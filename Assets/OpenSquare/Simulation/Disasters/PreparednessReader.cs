using System;
using System.Collections.Generic;
using OpenSquare.Core.Disasters;
using OpenSquare.Core.Goals;
using OpenSquare.Core.People;
using OpenSquare.Core.Services;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Terrain.Layers;
using OpenSquare.Core.Zoning;
using OpenSquare.Simulation.People;
using OpenSquare.Simulation.Services;
using OpenSquare.Simulation.Utilities;
using Unity.Collections;
using Unity.Entities;

namespace OpenSquare.Simulation.Disasters
{
    /// <summary>
    /// The city's figures for <see cref="Preparedness"/> (issue #770): the
    /// risks this game and map can have, and for each factor where the city
    /// stands. Only reads; changes nothing. Main thread.
    /// </summary>
    public static class PreparednessReader
    {
        /// <summary>Homes this close to a river or the coast count as near the water, and as protected this close to a flood wall or levee.</summary>
        const float NearWaterM = 200f, ProtectedM = 150f;

        /// <summary>A home on ground with fire spread risk under this is away from the fuel.</summary>
        const float SafeFireRisk = 0.5f;

        /// <summary>
        /// The readiness for every risk, in the disasters' order.
        /// <paramref name="waterSuppliedBp"/> is the share of water demand met,
        /// or null when not known.
        /// </summary>
        public static List<RiskReadiness> Read(EntityManager em, int? waterSuppliedBp)
        {
            var list = new List<RiskReadiness>();
            DisasterScheduler scheduler = DisasterSession.Scheduler;
            // Before the disasters' first step there is no site yet; building it here would change the game from a view.
            DisasterSite site = scheduler?.Site;
            if (site == null) return list;
            var city = new City(em, site, waterSuppliedBp);
            foreach (DisasterKind kind in DisasterRegistry.Default.All)
            {
                if (kind.GodModeOnly || !scheduler.Allows(kind.Id) || !kind.AllowedAt(site)) continue;
                RiskReadiness risk = Preparedness.Score(kind.Id, f => city.Figure(kind.Id, f));
                if (risk != null) list.Add(risk);
            }

            return list;
        }

        /// <summary>What the factors read, each worked out once.</summary>
        sealed class City
        {
            readonly EntityManager m_Em;
            readonly DisasterSite m_Site;
            readonly int? m_WaterBp;
            readonly List<EvacuationHome> m_Homes;
            readonly long m_Residents;
            readonly float m_X, m_Z;
            readonly WarningNetwork m_Warnings;
            readonly Dictionary<ReadinessFactor, int?> m_Figures = new Dictionary<ReadinessFactor, int?>();

            public City(EntityManager em, DisasterSite site, int? waterBp)
            {
                m_Em = em;
                m_Site = site;
                m_WaterBp = waterBp;
                m_Homes = EvacuationSystem.Homes(em);
                double x = 0, z = 0;
                foreach (EvacuationHome h in m_Homes)
                {
                    m_Residents += h.People;
                    x += (double)h.X * h.People;
                    z += (double)h.Z * h.People;
                }

                if (m_Residents > 0)
                {
                    m_X = (float)(x / m_Residents);
                    m_Z = (float)(z / m_Residents);
                }

                m_Warnings = WarningNetwork.From(ServiceBuildings.Points(em), ServiceRegistry.Current);
            }

            public int? Figure(string kindId, ReadinessFactor factor)
            {
                // The warning and the safe ground differ by kind; the rest do not.
                if (factor == ReadinessFactor.Warning) return Warning(kindId);
                if (factor == ReadinessFactor.SafeGround) return SafeGround(kindId);
                if (!m_Figures.TryGetValue(factor, out int? bp)) m_Figures[factor] = bp = Work(factor);
                return bp;
            }

            int? Work(ReadinessFactor factor)
            {
                switch (factor)
                {
                    case ReadinessFactor.Shelter:
                    {
                        if (m_Residents == 0) return null;
                        long places = 0;
                        foreach (ShelterPlace s in EvacuationSystem.Shelters(m_Em)) places += s.Places;
                        return Preparedness.ShelterBp(places, m_Residents);
                    }

                    case ReadinessFactor.FireCover: return Served("served_fire");
                    case ReadinessFactor.HealthCover: return Served("served_health");
                    case ReadinessFactor.BuildingCodes: return BuildingCodes();
                    case ReadinessFactor.FloodWalls: return FloodWalls();
                    case ReadinessFactor.TrimmedLines: return StormSession.Lines.Readiness.TrimmedLines ? 10_000 : 0;
                    case ReadinessFactor.LineCrews: return StormSession.Lines.Readiness.StandbyCrews ? 10_000 : 0;
                    case ReadinessFactor.DamUpkeep:
                    case ReadinessFactor.DamPlans: return Dams(factor);
                    case ReadinessFactor.Water: return m_WaterBp;
                    default: return null;
                }
            }

            int? Served(string stat)
            {
                ServedShareState state = ServedShareState.Find(m_Em);
                return m_Residents == 0 || state == null || !state.Known ? (int?)null : state.Read(stat);
            }

            // Reached by sirens, or by radio and phone beyond them; less when none of the city's own sensors sees it coming.
            int? Warning(string kindId)
            {
                if (m_Residents == 0 || !WarningRules.Applies(kindId)) return null;
                int broadcast = m_Warnings.HasCentre ? WarningRules.CentreBroadcastBp : WarningRules.BroadcastBp;
                long sum = 0;
                foreach (EvacuationHome h in m_Homes) sum += (long)h.People * (m_Warnings.HeardAt(h.X, h.Z) ? WarningRules.SirenBp : broadcast);
                long reach = sum / m_Residents;
                return (int)(m_Warnings.LeadFor(kindId, m_X, m_Z).Sensed ? reach : reach * 6 / 10);
            }

            // Each finished building by the seismic code in force when it was built.
            int? BuildingCodes()
            {
                using EntityQuery q = m_Em.CreateEntityQuery(ComponentType.ReadOnly<Building>());
                using NativeArray<Building> buildings = q.ToComponentDataArray<Building>(Allocator.Temp);
                EarthquakeRules rules = EarthquakeRules.InForce;
                long sum = 0;
                for (int i = 0; i < buildings.Length; i++)
                {
                    switch (rules.CodeFor(buildings[i].BuiltYear))
                    {
                        case SeismicCode.High: sum += 10_000; break;
                        case SeismicCode.Moderate: sum += 7_000; break;
                        case SeismicCode.Low: sum += 2_500; break;
                    }
                }

                return buildings.Length == 0 ? (int?)null : (int)(sum / buildings.Length);
            }

            int? FloodWalls()
            {
                if (m_Residents == 0 || m_Site == null) return null;
                Waterworks works = WaterworksSession.Current;
                long near = 0, safe = 0;
                foreach (EvacuationHome h in m_Homes)
                {
                    if (!NearSpot(DisasterFeatures.River, h) && !NearSpot(DisasterFeatures.Coast, h)) continue;
                    near += h.People;
                    if (works != null && Walled(works, h.X, h.Z)) safe += h.People;
                }

                return near == 0 ? 10_000 : (int)(safe * 10_000 / near);
            }

            bool NearSpot(string feature, in EvacuationHome h)
            {
                foreach (DisasterSpot s in m_Site.SpotsOf(feature))
                {
                    float dx = s.X - h.X, dz = s.Z - h.Z;
                    if (dx * dx + dz * dz <= NearWaterM * NearWaterM) return true;
                }

                return false;
            }

            static bool Walled(Waterworks works, float x, float z)
            {
                foreach (WaterWall w in works.Walls)
                {
                    if (w.Kind != WallKind.FloodWall && w.Kind != WallKind.Levee) continue;
                    for (int i = 0; i + 1 < w.Xs.Length; i++)
                    {
                        float ax = w.Xs[i], az = w.Zs[i], bx = w.Xs[i + 1] - ax, bz = w.Zs[i + 1] - az;
                        float length = bx * bx + bz * bz;
                        float t = length <= 0f ? 0f : Math.Max(0f, Math.Min(1f, ((x - ax) * bx + (z - az) * bz) / length));
                        float dx = ax + t * bx - x, dz = az + t * bz - z;
                        if (dx * dx + dz * dz <= ProtectedM * ProtectedM) return true;
                    }
                }

                return false;
            }

            // The residents whose homes are off the slopes that slide, or away from what burns.
            int? SafeGround(string kindId)
            {
                if (m_Residents == 0 || !MapSession.HasMap) return null;
                bool slide = kindId == DisasterIds.Landslide;
                NumberLayer layer = MapSession.Current.NumberLayers.Get(slide ? LandslideRisk.LayerName : FireRisk.LayerName);
                if (layer == null) return null;
                long safe = 0;
                foreach (EvacuationHome h in m_Homes)
                {
                    float risk = layer.Sample(h.X, h.Z);
                    if (slide ? LandslideRisk.ClassOf(risk) < LandslideRiskClass.High : risk < SafeFireRisk) safe += h.People;
                }

                return (int)(safe * 10_000 / m_Residents);
            }

            static int? Dams(ReadinessFactor factor)
            {
                DamSafetyWorks safety = DamSafetySession.Current;
                if (safety == null) return null;
                long sum = 0;
                int count = 0;
                foreach (DamSafety dam in safety.All)
                {
                    count++;
                    sum += factor == ReadinessFactor.DamPlans ? (dam.WarningPlan ? 10_000 : 0) : dam.ConditionPermille * 10;
                }

                return count == 0 ? (int?)null : (int)(sum / count);
            }
        }
    }
}
