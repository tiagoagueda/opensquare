using System.Collections.Generic;
using OpenSquare.Core.Air;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.People;
using OpenSquare.Core.Politics.Policies;
using OpenSquare.Core.Sky;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Terrain.Layers;
using OpenSquare.Core.Zoning;
using Unity.Collections;
using Unity.Entities;

namespace OpenSquare.Simulation.Transport
{
    /// <summary>
    /// The city's airport noise (issue #1422; docs/AVIATION.md "Noise, curfews and zoning"): the
    /// curfew and movement cap the policies put in force, held to by the planes through
    /// <see cref="Gate"/> and <see cref="ArrivalShare"/>, with the daily traffic profile (#1436); the Lden (or DNL) contours built from the airports' logged traffic
    /// into the layer <see cref="AirportNoise.LayerName"/>; the insulation programme's share and
    /// its monthly cost. Derived from the airports, the types on offer and the policies in
    /// force, all saved, so a loaded game builds the same contours. Thin: the rules are in
    /// <c>Core/Air</c> and are tested there.
    /// </summary>
    public static class AirportNoiseSession
    {
        /// <summary>What the planes of <see cref="AirTrafficSession.Traffic"/> ask of the curfew.</summary>
        public static readonly CurfewGate Gate = new CurfewGate { UsualPerHour = UsualPerHour };

        static AirportCurfew s_Curfew = AirportCurfew.None;
        static int s_Insulation;
        static NoiseRules s_Rules;
        static string s_Stamp = string.Empty;
        static bool s_Dirty = true;
        static NumberLayerSet s_BuiltOn;
        static IReadOnlyList<AircraftType> s_BuiltTypes;
        static Climate s_BuiltClimate;
        static double[] s_Profile = DailyTraffic.Profile();
        static int s_Hour;

        /// <summary>The share of an airport's busy-hour arrivals that come this hour (<see cref="AirTraffic.ArrivalShare"/>): the daily profile, less the curfew's quota and the cap.</summary>
        public static readonly System.Func<long, double> ArrivalShare = ArrivalShareOf;

        /// <summary>The calendar's hour of the day, 0 to 23.</summary>
        public static int HourOfDay => s_Hour;

        /// <summary>The curfew and cap in force now.</summary>
        public static AirportCurfew Curfew => s_Curfew;

        /// <summary>The share of homes inside the refusal level the city insulates, per cent.</summary>
        public static int InsulationPercent => s_Insulation;

        /// <summary>The homes inside the refusal level as of the last count (<see cref="CountHomes"/>).</summary>
        public static int HomesInside { get; private set; }

        static double UsualPerHour(long airfieldId)
        {
            Airfield f = AirTrafficSession.Find(airfieldId);
            if (f == null) return 0;
            return f.MovementsPerHourOrDefault * s_Profile[s_Hour] + (AirportIntegrator.InWave(s_Hour) ? f.NightWavePerHour : 0);   // and an integrator's night wave (#1421)
        }

        static double ArrivalShareOf(long airfieldId)
        {
            double busy = AirTrafficSession.Find(airfieldId)?.MovementsPerHourOrDefault ?? 0;
            return busy > 0 ? s_Curfew.AllowedPerHour(s_Hour, busy * s_Profile[s_Hour]) / busy : 0;
        }

        /// <summary>
        /// Reads the policies and the calendar's hour: the gate's time, the curfew in force, the insulation's
        /// share. Returns true when the ordinances or the rules changed since the last call (the contours
        /// must be built again).
        /// </summary>
        public static bool Refresh(long calendarMs)
        {
            NoiseRules rules = AerodromeRules.NoiseNow;
            AirportCurfew curfew = PolicyEffects.AirportCurfewOf(PolicySession.Book, PolicySession.Catalog, rules);
            int insulation = PolicyEffects.AirportInsulationPercent(PolicySession.Book, PolicySession.Catalog);
            long hour = GameCalendar.FloorDiv(calendarMs, GameCalendar.MsPerHour);
            s_Hour = GameCalendar.ToDate(calendarMs).Hour % 24;
            Gate.SetTime(s_Hour, hour);
            if (!ReferenceEquals(rules, s_Rules)) s_Profile = DailyTraffic.Profile(rules.DailyProfileBp);
            Gate.Curfew = curfew;
            AirportNoise.InsulatedShare = insulation / 100.0;

            string stamp = (int)curfew.Scheme + ":" + curfew.CapPerHour + ":" + insulation + ":" + rules.MetricName;
            bool changed = stamp != s_Stamp || !ReferenceEquals(rules, s_Rules);
            if (changed) s_Dirty = true;
            s_Stamp = stamp;
            s_Rules = rules;
            s_Curfew = curfew;
            s_Insulation = insulation;
            return changed;
        }

        /// <summary>Builds the contours into the map's layers from the airports flying now (called when the noise layers are built).</summary>
        public static void BuildContours(NumberLayerSet layers, long calendarMs)
        {
            IReadOnlyList<AircraftType> types = AirTrafficSession.TypesOn(calendarMs);
            // The runways' ends are used by the map's wind over the year (#1436).
            Climate climate = MapSession.HasMap ? SkySession.Climate : null;
            // The contours cost a second or so: only when the airports, the planes on offer, the ordinances, the movement logs or the map changed, not with every road edit.
            if (!s_Dirty && ReferenceEquals(layers, s_BuiltOn) && ReferenceEquals(climate, s_BuiltClimate) && ReferenceEquals(types, s_BuiltTypes) && !(AirTrafficSession.Airfields.Count > 0 && AirportNoise.Layer(layers).IsEmpty)) return;
            s_Dirty = false;
            s_BuiltOn = layers;
            s_BuiltTypes = types;
            s_BuiltClimate = climate;
            NumberLayer layer = AirportNoise.Layer(layers);
            var sources = new List<AirportNoiseSource>();
            double FromAShare(Runway r)
            {
                r.Direction(true, out double ux, out double uz);
                return RunwayPerformance.FromAShare(climate, FlightPlans.BearingOf(ux, uz));
            }

            foreach (Airfield f in AirTrafficSession.Airfields)
            {
                sources.AddRange(AirportMovements.Sources(f, types, s_Curfew, s_Profile, AirTrafficSession.Traffic.StateOf(f.Id), FromAShare));
                // Its light aircraft (#1430), once for the airport: the airliners' sources, one a runway, do not count them.
                LightNoiseSource light = LightAircraftSession.NoiseOf(f, types, s_Curfew, calendarMs, FromAShare);
                if (light == null || f.Runways.Count == 0) continue;
                sources.Add(new AirportNoiseSource { Field = f, Movements = new List<TypeMovements>(), Light = light });
            }

            SeaplaneSystem.AddNoiseSources(World.DefaultGameObjectInjectionWorld, sources); // the seaplane bases' movements (#1438)
            AirportNoise.Build(sources, layer, AerodromeRules.NoiseNow);
        }

        /// <summary>The airports, their runways or their movement logs changed: the contours must be built again (<see cref="BuildContours"/>).</summary>
        public static void MarkDirty() => s_Dirty = true;

        /// <summary>The households whose home lies inside the refusal level of the contours, for the insulation programme's cost.</summary>
        public static int CountHomes(EntityManager em, NumberLayerSet layers)
        {
            NumberLayer layer = layers?.Get(AirportNoise.LayerName);
            int homes = 0;
            if (layer != null && !layer.IsEmpty)
            {
                double refuse = AerodromeRules.NoiseNow.ZoneRefuseDb;
                using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<Household>());
                using NativeArray<Household> households = query.ToComponentDataArray<Household>(Allocator.Temp);
                foreach (Household h in households)
                {
                    if (h.HomeBuilding == Entity.Null || !em.Exists(h.HomeBuilding) || !em.HasComponent<Building>(h.HomeBuilding)) continue;
                    var centre = em.GetComponentData<Building>(h.HomeBuilding).Footprint.Centre;
                    if (layer.Sample(centre.x, centre.y) >= refuse) homes++;
                }
            }

            HomesInside = homes;
            return homes;
        }

        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            s_Curfew = AirportCurfew.None;
            s_Insulation = 0;
            s_Rules = null;
            s_Stamp = string.Empty;
            s_Dirty = true;
            s_BuiltOn = null;
            s_BuiltTypes = null;
            s_BuiltClimate = null;
            s_Profile = DailyTraffic.Profile();
            s_Hour = 0;
            HomesInside = 0;
            AirportNoise.InsulatedShare = 0;
            Gate.Curfew = AirportCurfew.None;
        }
    }
}
