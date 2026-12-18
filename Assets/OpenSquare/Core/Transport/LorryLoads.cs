using System;
using OpenSquare.Core.Economy;

namespace OpenSquare.Core.Transport
{
    /// <summary>
    /// How a road lorry shows what it carries (#944, #943): the share of its payload aboard, for the
    /// <c>load-*</c> parts of its model (<see cref="Assets.ModelMotion.LoadShown"/>), and the timber
    /// lorries logs go in. Ordinary lorries, vans, tankers and refuse lorries carry what cannot be seen
    /// (a box body, a tank) and have no load parts; only the timber lorries show a load, layer by layer.
    /// </summary>
    public static class LorryLoads
    {
        /// <summary>The rigid timber lorry's model in core.europe-vehicles: a stanchion bed and a folded knuckle crane.</summary>
        public const string TimberRigidAsset = "core.europe-vehicles/timber-lorry";

        /// <summary>The timber lorry with a semi-trailer's model.</summary>
        public const string TimberArticulatedAsset = "core.europe-vehicles/timber-lorry-artic";

        /// <summary>The model a vehicle carrying <paramref name="cargo"/> is drawn as when it is a timber lorry; null when it is not (a van, or other goods).</summary>
        public static string TimberAsset(DeliveryVehicle vehicle, CargoClass cargo)
        {
            if (cargo != CargoClass.Timber) return null;
            return vehicle switch
            {
                DeliveryVehicle.RigidLorry => TimberRigidAsset,
                DeliveryVehicle.ArticulatedLorry => TimberArticulatedAsset,
                _ => null,
            };
        }

        /// <summary>How full a vehicle is, 0 to 1: <paramref name="massKg"/> aboard out of what its type takes (<see cref="Deliveries.PayloadKg"/>).</summary>
        public static float Share(DeliveryVehicle vehicle, long massKg)
        {
            long payload = Deliveries.PayloadKg(vehicle);
            if (payload <= 0 || massKg <= 0) return 0f;
            return Math.Min(1f, massKg / (float)payload);
        }
    }
}
