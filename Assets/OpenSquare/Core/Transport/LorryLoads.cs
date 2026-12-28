using System;
using OpenSquare.Core.Economy;

namespace OpenSquare.Core.Transport
{
    /// <summary>
    /// How a road lorry shows what it carries (#944, #943): the share of its payload aboard, for the
    /// <c>load-*</c> parts of its model (<see cref="Assets.ModelMotion.LoadShown"/>), and the timber
    /// lorries logs go in. Ordinary lorries, vans, tankers and refuse lorries carry what cannot be seen
    /// (a box body, a tank) and have no load parts; the timber lorries show theirs layer by layer and the
    /// livestock lorries (#1365) pen by pen.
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

        /// <summary>
        /// The model milk and other food liquids travel in by road (#1363): the first road vehicle by full id with a food-grade
        /// tank; null when none is loaded. They then go in a plain lorry, never in one drawn as a fuel tanker.
        /// </summary>
        public static string FoodTankAsset(Assets.AssetCatalog catalog)
        {
            string first = null;
            if (catalog == null) return null;
            foreach (Assets.CatalogAsset a in catalog.Vehicles)
            {
                if (a.Definition.Mode != Assets.VehicleMode.Road || !a.Definition.Spec.FoodGrade || a.Definition.Spec.CargoKind != "liquid") continue;
                if (first == null || string.CompareOrdinal(a.FullId, first) < 0) first = a.FullId;
            }

            return first;
        }

        /// <summary>
        /// The model live animals travel in by road (#1365): a road vehicle that carries livestock (<c>cargo_kind</c>, of any
        /// role but the ordinary lorries') and is as long as <paramref name="vehicle"/>, of the game's regions, their own first
        /// (<see cref="Regions.ActiveRegions"/>); of several, one by <paramref name="seed"/>, the same on every machine. Null for
        /// a van, and when none is loaded: the animals then go in a plain one.
        /// </summary>
        public static string LivestockAsset(Assets.AssetCatalog catalog, DeliveryVehicle vehicle, Setup.TrafficSide side = Setup.TrafficSide.Right, long seed = 0)
        {
            if (catalog == null || (vehicle != DeliveryVehicle.RigidLorry && vehicle != DeliveryVehicle.ArticulatedLorry)) return null;
            // With the slack ordinary lorries' models have in the lane; one that fits a rigid lorry's room is no articulated one.
            static double Longest(DeliveryVehicle v) => Deliveries.LengthMetres(v) * 1.1 + 0.5;
            double least = vehicle == DeliveryVehicle.ArticulatedLorry ? Longest(DeliveryVehicle.RigidLorry) : 0;
            var fit = new System.Collections.Generic.List<Assets.CatalogAsset>();
            foreach (Assets.CatalogAsset a in catalog.Vehicles)
            {
                Assets.AssetDefinition d = a.Definition;
                if (d.Mode != Assets.VehicleMode.Road || d.Spec.CargoKind != "livestock" || Assets.AssetCatalog.RoleOf(d) == "lorry") continue;
                if (d.DepthMetres <= least || d.DepthMetres > Longest(vehicle) || !Assets.AssetCatalog.FitsSide(a, side) || !Regions.ActiveRegions.Shows(d)) continue;
                fit.Add(a);
            }

            Regions.ActiveRegions.KeepOwnFirst(fit, a => a.Definition);
            if (fit.Count == 0) return null;
            fit.Sort((x, y) => string.CompareOrdinal(x.FullId, y.FullId));
            uint h = unchecked((uint)seed * 2654435761u);
            return fit[(int)((h >> 16) % (uint)fit.Count)].FullId;
        }

        /// <summary>How full a vehicle is, 0 to 1: <paramref name="massKg"/> aboard out of what its type takes (<see cref="Deliveries.PayloadKg"/>).</summary>
        public static float Share(DeliveryVehicle vehicle, long massKg)
        {
            long payload = Deliveries.PayloadKg(vehicle);
            if (payload <= 0 || massKg <= 0) return 0f;
            return Math.Min(1f, massKg / (float)payload);
        }

        /// <summary>The part of a lorry's loading (or unloading), from its start (0) to its end (1), over which its crane lifts into work, or its ramp or doors open, and at the end fold away again (#943, #1365).</summary>
        public const float CraneEase = 0.08f;

        /// <summary>
        /// How far its crane is out while a timber lorry is loaded or unloaded, 0 folded to 1 working, at <paramref name="progress"/>
        /// of the way through the handling (0 to 1): unfolds over the first <see cref="CraneEase"/>, works, folds again over the last.
        /// A lorry not being handled (outside 0 to 1) has it folded. The same for whatever else a lorry works with that follows its
        /// doors (<see cref="Assets.ModelMotion.FollowsDoors"/>): a livestock lorry's ramp (#1365) is down before the first animal walks and up after the last.
        /// </summary>
        public static float CraneWork(float progress)
        {
            if (progress <= 0f || progress >= 1f) return 0f;
            return Math.Min(1f, Math.Min(progress, 1f - progress) / CraneEase);
        }

        /// <summary>
        /// How much of its load is on a timber lorry <paramref name="progress"/> of the way through loading it, 0 to 1 of what it is to carry
        /// (<paramref name="unloading"/>: through unloading it, so the logs go): the crane lifts the logs on or off while it is out
        /// (<see cref="CraneWork"/>), so none are on before it is, all are once it has folded.
        /// </summary>
        public static float Handled(float progress, bool unloading)
        {
            float p = Math.Max(0f, Math.Min(1f, (progress - CraneEase) / (1f - 2f * CraneEase)));
            return unloading ? 1f - p : p;
        }

        /// <summary>
        /// Whether a part of a lorry's model shows that it is being loaded or unloaded: a stage of its load, or something that opens
        /// for it (#1365). A lorry drawn as a model with any such part stands beside the road while it is worked; one without
        /// (a tank lorry) would only stand there, and is not shown.
        /// </summary>
        public static bool ShowsWork(Assets.PartMotion part) => part == Assets.PartMotion.Load || Assets.ModelMotion.FollowsDoors(part);

        /// <summary>The most lorries shown standing beside the road at one firm at once, loading or unloading (#1358); the others are handled unseen.</summary>
        public const int BaySlots = 3;

        /// <summary>The room each of them has along the road, metres: the longest lorry (16.5 m) and a gap, in which a ramp at its back (3 m) lies.</summary>
        public const float BaySlotMetres = 20f;

        /// <summary>How far along the road from the firm's own point the lorry in <paramref name="slot"/> stands: there (0), then one place behind it (1), then one ahead (2).</summary>
        public static float SlotAlong(int slot) => (slot % 2 == 1 ? -1 : 1) * ((slot + 1) / 2) * BaySlotMetres;

        /// <summary>
        /// Whether a lorry fits in <paramref name="slot"/> of a firm whose point is <paramref name="along"/> metres along a lane of
        /// <paramref name="laneLength"/>: wholly beside that lane, not in the junction at its end. The first always does, as short as the lane may be.
        /// </summary>
        public static bool SlotFits(int slot, float along, float laneLength)
        {
            if (slot == 0) return true;
            float front = along + SlotAlong(slot);
            return front >= Deliveries.LengthMetres(DeliveryVehicle.ArticulatedLorry) && front <= laneLength;
        }

        /// <summary>The first slot free and fitting (<see cref="SlotFits"/>) where <paramref name="taken"/> has a bit for each one taken; -1 when there is none.</summary>
        public static int FreeSlot(int taken, float along, float laneLength)
        {
            for (int slot = 0; slot < BaySlots; slot++)
            {
                if ((taken & (1 << slot)) == 0 && SlotFits(slot, along, laneLength)) return slot;
            }

            return -1;
        }

        /// <summary>How far through the handling it is at <paramref name="tick"/>, 0 to 1, of one that runs from tick <paramref name="from"/> to <paramref name="to"/>; below 0 before it starts and above 1 after it.</summary>
        public static float Progress(ulong tick, ulong from, ulong to)
        {
            if (to <= from) return tick >= to ? 1.5f : -0.5f;
            if (tick < from) return -0.5f;
            if (tick >= to) return 1.5f;
            return (tick - from) / (float)(to - from);
        }
    }
}
