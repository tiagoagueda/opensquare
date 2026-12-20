using OpenSquare.Core.Localization;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Transit;
using Unity.Entities;

namespace OpenSquare.Simulation.Transport
{
    public static partial class TransportEditor
    {
        /// <summary>
        /// Sets a train line's top speed, km/h (#1002): its trains run no faster,
        /// wherever the track would let them. In steps of <see cref="RailSpeedLimits.StepKmh"/>
        /// (or of 5 mph where the <paramref name="units"/> are imperial),
        /// below its trains' own top speed (<see cref="RailSpeedLimits.TopSpeed"/>);
        /// 0, or as fast as they go, takes it away. Null when done, else why not
        /// (English, marked for translation).
        /// </summary>
        public static string SetLineTopSpeed(EntityManager em, int number, float kmh, UnitSystem units = UnitSystem.Metric)
        {
            Entity e = FindLine(em, number);
            if (e == Entity.Null)
            {
                return Translations.Mark("There is no such line.");
            }

            BusLine line = em.GetComponentData<BusLine>(e);
            TransitVehicleType type = TransitVehicleCatalog.Type(line.VehicleTypeId);
            if (type == null || TrainRoutes.KindOf(type.Mode) == null)
            {
                return Translations.Mark("Only a train line has a top speed of its own.");
            }

            // Kept to a whole km/h: 45 mph runs at 72 km/h (#1002).
            line.TopSpeedKmh = (ushort)System.Math.Round(RailSpeedLimits.TopSpeed(TopSpeedCeiling(em, e, type), kmh, units));
            em.SetComponentData(e, line);
            Bump(em);
            return null;
        }

        /// <summary>
        /// What a train line's top speed is set below, km/h: the fastest of its
        /// trains, its own type's and those of its mixed fleet (#190), so it never
        /// asks more of them than they can do.
        /// </summary>
        public static float TopSpeedCeiling(EntityManager em, Entity line, TransitVehicleType own)
        {
            float most = own?.MaxSpeedKmh ?? 0f;
            foreach ((string type, int _) in MixOf(em, line))
            {
                TransitVehicleType other = TransitVehicleCatalog.Type(type);
                if (other != null && other.MaxSpeedKmh > most) most = other.MaxSpeedKmh;
            }

            return most;
        }
    }
}
