using System;
using System.Collections.Generic;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Traffic;
using Unity.Entities;
using UnityEngine;

namespace OpenSquare.Simulation.Transport
{
    /// <summary>Lines refused for a street too steep (#1339): the reason with its slope and limit, where it is, and vehicles that climb it.</summary>
    public static partial class TransportEditor
    {
        /// <summary>The last refusals for a steep street and where each is, for the map (<see cref="SteepOf"/>). For drawing only: the simulation never reads it.</summary>
        static readonly List<(string reason, SteepStretch steep)> s_SteepRefusals = new List<(string, SteepStretch)>();
        const int KeptRefusals = 32;

        /// <summary>Where the street is that a lately given refusal names; null for any other reason.</summary>
        public static SteepStretch SteepOf(string reason)
        {
            for (int i = s_SteepRefusals.Count - 1; i >= 0; i--)
            {
                if (s_SteepRefusals[i].reason == reason) return s_SteepRefusals[i].steep;
            }

            return null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ForgetSteepRefusals() => s_SteepRefusals.Clear();

        /// <summary>Why a leg is cut when a street too steep cuts it, naming a vehicle on sale that climbs it; null when something else does.</summary>
        static string SteepReason(EntityManager em, TrafficSim sim, BusLineInput input, long from, long to, string vehicles, string fromName, string toName)
        {
            SteepStretch steep = BusService.BlockingGrade(sim, input, from, to);
            if (steep == null) return null;
            string reason = SteepStreets.Refusal(vehicles, steep, fromName, toName, TransitVehicleCatalog.Type(input.VehicleType), OnSaleToday(em));
            s_SteepRefusals.RemoveAll(r => r.reason == reason);
            if (s_SteepRefusals.Count >= KeptRefusals) s_SteepRefusals.RemoveAt(0);
            s_SteepRefusals.Add((reason, steep));
            return reason;
        }

        static Func<TransitVehicleType, bool> OnSaleToday(EntityManager em)
        {
            if (!TryNow(em, out long now)) return null;
            return t => TransitVehicleCatalog.Offered(t, now);
        }

        /// <summary>Most vehicles tried on a line for one that gets through.</summary>
        const int ClimbersTried = 4;

        /// <summary>
        /// A vehicle on sale that gets through where line <paramref name="number"/>'s own does not climb (its card offers it): the nearest
        /// to its own in capacity that serves every stop. Null when none does. Reads only.
        /// </summary>
        public static TransitVehicleType ClimberFor(EntityManager em, int number, SteepStretch steep)
        {
            Entity e = FindLine(em, number);
            if (e == Entity.Null || steep == null) return null;
            BusLine line = em.GetComponentData<BusLine>(e);
            var stops = new List<Entity>();
            foreach (BusLineStop s in em.GetBuffer<BusLineStop>(e, true)) stops.Add(s.Stop);
            int tried = 0;
            foreach (TransitVehicleType t in SteepStreets.Climbers(TransitVehicleCatalog.Type(line.VehicleTypeId), steep.GradePermille, OnSaleToday(em)))
            {
                if (tried++ == ClimbersTried) break;
                if (PlatformsTooShort(em, stops, t.Id) == null && CannotReach(em, line.Depot, stops, t.Id, (LineShape)line.Shape, OutsidePoint(em, line)) == null) return t;
            }

            return null;
        }
    }
}
