using System.Collections.Generic;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Sky;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Utilities;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Utilities
{
    /// <summary>
    /// The rivers in the utility solve (issue #393): the weather moves them
    /// on (<see cref="RiverFlowSession"/>), producers with
    /// <see cref="OutputProfile.RiverFlow"/> read the flow at their own site,
    /// spills are diluted by the river they go into, and what intakes take
    /// and works and outfalls let out goes back into the rivers.
    /// </summary>
    public partial class UtilitySystem
    {
        /// <summary>Adds this solve's weather to the rivers: rain and melting snow, and the warmth.</summary>
        void AdvanceRivers(EntityManager em, long now, long elapsedMs, in WeatherSample weather)
        {
            double water = weather.RainMmPerHour;
            double rainOnWater = water, humidity = 0.7, wind = 3;
            if (!TestWeather.HasValue && m_Weather.TryGetSingleton(out WeatherNow w))
            {
                float rain = w.State.PrecipitationKind == PrecipitationKind.Snow ? 0f : math.max(0f, w.State.PrecipitationRate);
                float melt = w.State.SnowWater > 0f && w.State.Temperature > 0f ? math.min(w.State.SnowWater, 0.15f * w.State.Temperature) : 0f;
                water = rain + melt;
                rainOnWater = math.max(0f, w.State.PrecipitationRate);   // snow falling on a reservoir melts into it
                humidity = w.State.Humidity;
                wind = w.State.WindSpeed;
            }

            RiverFlowSession.AddWeather(em, now, elapsedMs, water, weather.TemperatureC);

            // Dams (issues #394, #395): building stages, the reservoirs' water account, what each chain lets out below.
            DamSession.Step(now, elapsedMs, new DamWeather(rainOnWater, weather.TemperatureC, humidity, wind), em);

            // River floods (issue #344): rivers over their banks once they have moved on, before the walls are checked against the water.
            RiverFloodSession.Step(now);

            // Waterworks (issue #38): high waters rise and fall with the tide; flood walls and levees overtopped or breached.
            // Coastal floods coming (issue #345): forecasts, warnings, gates closed, shelter; before the high waters move.
            OpenSquare.Simulation.Disasters.CoastalFloodSession.Step(em, now);
            WaterworksSession.Step(now, elapsedMs);

            // Ponds left behind flood defences (#571): rain fills them, the sun and the ground take a little; storm pumps drain them (SolveDrainage).
            if (MapSession.HasMap) MapSession.Current.PlayWater.StepPonds(elapsedMs / 1000d, water);
        }

        /// <summary>What a river producer shares its stretch with, for its card.</summary>
        struct RiverUse
        {
            public int Reach, Sharers, SharePermille;
            public bool Power;
            public long NeedMl;
            public float HeadM;
        }

        /// <summary>For tests: a river producer's share of its capacity from its stretch at the last solve, thousandths, before power and dirt.</summary>
        internal bool TryRiverShare(Entity facility, out int permille)
        {
            bool known = m_RiverUse.TryGetValue(facility, out RiverUse use);
            permille = use.SharePermille;
            return known;
        }

        /// <summary>Small hydro plants with neither a river nor a dam in reach at this solve.</summary>
        readonly HashSet<Entity> m_WithoutRiver = new HashSet<Entity>();

        readonly Dictionary<Entity, RiverUse> m_RiverUse = new Dictionary<Entity, RiverUse>();

        /// <summary>
        /// Each river producer's share of its capacity from the river at its site, thousandths, into
        /// <paramref name="riverAt"/> (issue #1813): the intakes on a stretch share what may be taken from it, the
        /// small hydro plants what they may divert, by what each needs at full capacity. Plants already given their
        /// share by a dam are left alone; waterworks with no river line near keep the stand-in season, and small hydro
        /// plants there have no fall to use and give nothing.
        /// </summary>
        void ShareRivers(List<FacilityRef> facilities, Dictionary<Entity, int> riverAt)
        {
            m_RiverUse.Clear();
            m_WithoutRiver.Clear();
            RiverFlow flow = RiverFlowSession.Current;
            if (MapSession.HasMap)
            {
                foreach (FacilityRef f in facilities)
                {
                    if (!HydroPower.IsHydro(f.Type) || f.Type.Output != OutputProfile.RiverFlow || riverAt.ContainsKey(f.Entity)) continue;
                    if (RiverIntakes.HasRiver(flow, f.Type, f.Data.Position.x, f.Data.Position.z)) continue;
                    riverAt[f.Entity] = 0;
                    // One at a dam still being built waits for it.
                    if (!HydroSession.TryGet(f.Data.Position.x, f.Data.Position.z, out Dam _, out HydroSite _)) m_WithoutRiver.Add(f.Entity);
                }
            }

            if (flow == null) return;

            var totals = new Dictionary<(int reach, bool power), (long needMl, int count)>();
            foreach (FacilityRef f in facilities)
            {
                if (f.Type.Role != FacilityRole.Producer || f.Type.Output != OutputProfile.RiverFlow || riverAt.ContainsKey(f.Entity)) continue;
                float x = f.Data.Position.x, z = f.Data.Position.z;
                int reach = flow.ReachAt(x, z, RiverIntakes.SiteReachM + f.Type.Size * 0.5f);
                if (reach < 0) continue;
                bool power = f.Type.Kind == UtilityKind.Power;
                double head = power ? RiverFall.HeadM(flow, reach, x, z, MapSession.Current.FixedLevelAt) : 0d;
                var use = new RiverUse { Reach = reach, Power = power, HeadM = (float)head, NeedMl = RiverIntakes.NeedMlPerS(f.Type, head) };
                m_RiverUse[f.Entity] = use;
                totals.TryGetValue((reach, power), out (long needMl, int count) t);
                totals[(reach, power)] = (t.needMl + use.NeedMl, t.count + 1);
            }

            int minimum = UtilityRules.Current.Rivers.MinimumFlowPermille;
            foreach (FacilityRef f in facilities)
            {
                if (!m_RiverUse.TryGetValue(f.Entity, out RiverUse use)) continue;
                RiverReach r = flow.Reach(use.Reach);
                (long needMl, int count) all = totals[(use.Reach, use.Power)];
                use.Sharers = all.count;
                // Hydro plants give the water back, so they use what the intakes leave; intakes read the flow before they took
                // theirs, so they do not chase themselves down. Below a dam it is what the dam lets out.
                long available = use.Power ? RiverIntakes.DivertedMlPerS(r.FlowM3s)
                    : RiverIntakes.AllowedMlPerS(r.Regulated ? r.FlowM3s : r.InflowM3s + r.TakenM3s, r.YearlyMeanM3s, minimum);
                riverAt[f.Entity] = use.SharePermille = RiverIntakes.SharePermille(available, all.needMl);
                m_RiverUse[f.Entity] = use;
            }
        }

        /// <summary>
        /// What goes into and out of the rivers: until the next solve water
        /// intakes take what they gave (their output); over this one
        /// (<paramref name="elapsedMs"/>) sewage works let out what they treated
        /// and spilled, storm outfalls and basins what they released, and the
        /// rain the drains took off each stretch's land does not run into it
        /// by itself as well (issue #1814).
        /// </summary>
        static void SetRiverExchanges(List<FacilityRef> facilities, Dictionary<Entity, int> waterSource, long[] sourceOutput, DrainageOutcome drainage, long elapsedMs)
        {
            RiverFlow flow = RiverFlowSession.Current;
            if (flow == null) return;

            var exchanges = new List<RiverExchange>();
            var town = new double[flow.Count];
            foreach (FacilityRef f in facilities)
            {
                long mlPerS = 0;
                if (f.Type.Kind == UtilityKind.Water && f.Type.Output == OutputProfile.RiverFlow &&
                    waterSource.TryGetValue(f.Entity, out int si) && sourceOutput[si] > 0)
                {
                    mlPerS = -sourceOutput[si];
                }
                else if (drainage.Facilities.TryGetValue(f.Entity, out FacilityStatus st))
                {
                    if (f.Type.Kind == UtilityKind.Sewage && f.Type.Role == FacilityRole.Treatment) mlPerS = st.Output + st.Overflow;
                    else if (f.Type.Kind == UtilityKind.Storm && f.Type.Role == FacilityRole.Outfall && !drainage.OutfallsIntoPonds.Contains(f.Entity)) mlPerS = st.Output;   // into a pond (#571): not the river
                    else if (f.Type.Kind == UtilityKind.Storm && f.Type.Role == FacilityRole.Basin && st.ReleasedTo == BasinOutlet.Water) mlPerS = st.Released;
                }

                if (mlPerS == 0) continue;
                int reach = flow.ReachAt(f.Data.Position.x, f.Data.Position.z, RiverIntakes.SiteReachM + f.Type.Size * 0.5f);
                if (reach < 0) continue;
                if (mlPerS > 0) RiverFlowSession.AddPut(reach, mlPerS, elapsedMs);
                else
                {
                    exchanges.Add(new RiverExchange(reach, mlPerS / 1e6d));
                    town[reach] -= mlPerS / 1e6d;
                }
            }

            RiverFlowSession.SetTownTakes(town);

            foreach (KeyValuePair<int, long> drained in drainage.Drained.MlPerS) RiverFlowSession.AddDrained(drained.Key, drained.Value, elapsedMs);

            // Canals (#571): what they take at their first point and give back at their last, storm water included.
            WaterworksSession.Current?.AddRiverExchanges((x, z) => flow.ReachAt(x, z, RiverIntakes.SiteReachM), exchanges);
            Zoning.IrrigationSession.AddRiverTakes(exchanges);   // irrigation intakes (#398)
            HydroSession.AddPumpExchanges(exchanges, flow);   // pumped storage lifts its water from the river at the dam (#396)
            RiverFloodSession.AddExchanges(exchanges);   // floods coming down from beyond the map (#344)
            RiverFlowSession.SetExchanges(exchanges);
        }

        /// <summary>The flow of the river a spill at a point goes into, m³/s; 0 (the pollution model's reference flow) where there is none.</summary>
        static float DilutionAt(float x, float z) =>
            RiverFlowSession.TryFlowAt(x, z, SurfaceWaterPollution.ReachM, out double m3s) ? (float)m3s : 0f;
    }
}
