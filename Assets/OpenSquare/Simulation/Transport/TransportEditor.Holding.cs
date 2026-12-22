using OpenSquare.Core.Localization;
using OpenSquare.Core.Transit;
using Unity.Entities;

namespace OpenSquare.Simulation.Transport
{
    public static partial class TransportEditor
    {
        /// <summary>
        /// Turns headway holding on or off for a line (#718, <see cref="HeadwayBalancing"/>): on, a vehicle
        /// close behind another stands a little longer at its stop so they spread out; off, each runs on its
        /// own. Only for the modes it applies to. Null when done, else why not (English, marked for translation).
        /// </summary>
        public static string SetLineHeadwayHolding(EntityManager em, int number, bool on)
        {
            Entity e = FindLine(em, number);
            if (e == Entity.Null)
            {
                return Translations.Mark("There is no such line.");
            }

            BusLine line = em.GetComponentData<BusLine>(e);
            TransitVehicleType type = TransitVehicleCatalog.Type(line.VehicleTypeId);
            if (type == null || !HeadwayBalancing.Applies(type.Mode) || TransitSystems.Of(type.Mode).Freight)
            {
                return Translations.Mark("This line's vehicles keep their own times: they are not held to spread out.");
            }

            byte off = on ? (byte)0 : (byte)1;
            if (line.HoldingOff == off) return null;
            line.HoldingOff = off;
            em.SetComponentData(e, line);
            Bump(em);
            return null;
        }
    }
}
