using System.Collections.Generic;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Transit;
using Unity.Collections;
using Unity.Entities;

namespace OpenSquare.Simulation.Transport
{
    public static partial class TransportEditor
    {
        /// <summary>What a drawn stop is drawn from (#1550, #1561): its <see cref="StreetStop"/> with the ramps, raised road, parking lane taken and signal it was built with.</summary>
        public static StreetStopLook StopLookOf(EntityManager em, Entity stop)
        {
            StreetStop s = em.GetComponentData<StreetStop>(stop);
            KerbsideStop kerb = em.HasComponent<KerbsideStop>(stop) ? em.GetComponentData<KerbsideStop>(stop) : new KerbsideStop { ParkingStrip = -1 };
            float ramp = StreetStopLayouts.InTheCarriageway(s.Layout)
                ? em.HasComponent<StreetStopIsland>(stop) ? em.GetComponentData<StreetStopIsland>(stop).RampMetres : 0f
                : kerb.RampMetres;
            return new StreetStopLook
            {
                Layout = s.Layout,
                Serves = s.Serves,
                Strip = s.Strip,
                Side = s.Side,
                Runs = s.Runs,
                From = s.From,
                To = s.To,
                Across = s.Across,
                PlatformWidth = s.PlatformWidth,
                Height = s.HeightMm / 1000f,
                RampMetres = ramp,
                KerbWidth = PlatformRules.Current.StreetStops.RampWidth,
                RaisedRoadWidth = kerb.RaisedRoadWidth,
                ParkingStrip = kerb.ParkingStrip,
                HoldSignal = kerb.HoldSignal,
            };
        }

        /// <summary>Every drawn stop's look by the road it is on, in persistent-id order.</summary>
        public static Dictionary<Entity, List<StreetStopLook>> StopLooks(EntityManager em)
        {
            var result = new Dictionary<Entity, List<StreetStopLook>>();
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<StreetStop>());
            if (query.IsEmptyIgnoreFilter) return result;
            using NativeArray<Entity> stops = query.ToEntityArray(Allocator.Temp);
            var sorted = new List<Entity>(stops.ToArray());
            sorted.Sort((a, b) => PersistentIds.Of(em, a).CompareTo(PersistentIds.Of(em, b)));
            foreach (Entity e in sorted)
            {
                if (!IsDrawnStreetStop(em, e)) continue;
                Entity segment = em.GetComponentData<StreetStop>(e).Segment;
                if (!result.TryGetValue(segment, out List<StreetStopLook> list)) result[segment] = list = new List<StreetStopLook>();
                list.Add(StopLookOf(em, e));
            }

            return result;
        }
    }
}
