using System;
using System.Collections.Generic;
using System.Text;
using OpenSquare.Core.Assets;

namespace OpenSquare.Core.Transit
{
    /// <summary>
    /// Units of different models coupled as one train (#933): a formation, front
    /// to back, of units whose couplers match (<see cref="Couplers"/>: both
    /// declare one and it is the same), of one mode, gauge and power. Its id,
    /// which a line saves, is <see cref="MixMark"/> and a hash of its units'
    /// ids, since two ids rarely fit a line's save; <see cref="Type"/> finds it
    /// again by trying the formations the catalog's units can make. Units of one
    /// model stay <see cref="WithUnits"/>'s.
    /// </summary>
    public static partial class TransitVehicleCatalog
    {
        /// <summary>The first character of a formation of units of different models' id ("+1a2b3c4d").</summary>
        public const char MixMark = '+';

        /// <summary>The units of a train, front to back, each at no gauge of its own: one for a single unit, the model's units for <see cref="WithUnits"/>'s trains, each unit for a formation.</summary>
        public static List<TransitVehicleType> UnitsIn(TransitVehicleType type)
        {
            var units = new List<TransitVehicleType>();
            if (type == null) return units;
            if (type.UnitIds != null)
            {
                foreach (string id in type.UnitIds)
                {
                    TransitVehicleType unit = Type(id);
                    if (unit == null) return new List<TransitVehicleType> { type };
                    units.Add(unit);
                }

                return units;
            }

            TransitVehicleType one = UnitOf(type);
            TransitVehicleType bare = one != null && one.Id.IndexOf('@') >= 0 ? Type(WithoutGauge(one.Id)) ?? one : one;
            for (int i = 0, n = UnitsOf(type); i < n; i++) units.Add(bare);
            return units;
        }

        /// <summary>
        /// The train of <paramref name="units"/> coupled front to back, at the gauge
        /// <paramref name="like"/> runs at (the line's train; null: none of its
        /// own): <see cref="WithUnits"/>'s where they are all one model, else a
        /// formation of different models. Null where they do not couple
        /// (<see cref="MixRefusal"/>).
        /// </summary>
        public static TransitVehicleType Formation(IReadOnlyList<TransitVehicleType> units, TransitVehicleType like = null)
        {
            if (units == null || units.Count == 0) return null;
            int gauge = like != null && like.Id.IndexOf('@') >= 0 ? like.GaugeMm : OpenSquare.Core.Rail.TrackGauges.Unset;
            var bare = new List<TransitVehicleType>(units.Count);
            foreach (TransitVehicleType u in units)
            {
                TransitVehicleType b = u == null ? null : u.Id.IndexOf('@') >= 0 ? Type(WithoutGauge(u.Id)) : u;
                if (b == null || b.UnitIds != null) return null;
                bare.Add(UnitOf(b) ?? b);
            }

            TransitVehicleType made;
            if (bare.TrueForAll(b => b.Id == bare[0].Id))
            {
                made = WithUnits(bare[0], bare.Count);
            }
            else
            {
                if (MixRefusal(bare) != null) return null;
                string id = MixId(bare);
                if (!s_Coupled.TryGetValue(id, out made) || made.AssetId != bare[0].AssetId) s_Coupled[id] = made = Mixed(bare, id);
            }

            return made == null || !OpenSquare.Core.Rail.TrackGauges.IsSet(gauge) ? made : AtGauge(made, gauge);
        }

        /// <summary>
        /// Why <paramref name="units"/> (front to back, at no gauge of their own)
        /// cannot run coupled as one train of different models, English, marked for
        /// translation; null when they can: trains of one mode, gauge and power,
        /// every coupler matching the next, and no more units than any of their
        /// models runs in (<see cref="MaxUnits"/>, at most <see cref="MaxCoupledUnits"/>).
        /// </summary>
        public static string MixRefusal(IReadOnlyList<TransitVehicleType> units)
        {
            if (units == null || units.Count < 2) return Localization.Translations.Mark("A train of coupled units needs two or more.");
            TransitVehicleType first = units[0];
            int most = MaxCoupledUnits;
            foreach (TransitVehicleType u in units)
            {
                if (u == null || TrainRoutes.KindOf(u.Mode) == null) return Localization.Translations.Mark("Only trains couple.");
                most = Math.Min(most, MaxUnits(u));
            }

            if (units.Count > most) return Localization.Translations.Mark("That is more units than one of them may run coupled.");
            for (int i = 1; i < units.Count; i++)
            {
                TransitVehicleType u = units[i];
                if (u.Mode != first.Mode) return Localization.Translations.Mark("Units of different kinds of train do not run as one.");
                if (u.GaugeMm != first.GaugeMm || u.SecondGaugeMm != first.SecondGaugeMm) return Localization.Translations.Mark("The units run on different gauges.");
                if (u.Energy != first.Energy || u.SecondEnergy != first.SecondEnergy) return Localization.Translations.Mark("The units take their power differently.");
                if (!Couplers.CanCouple(units[i - 1].AssetId, units[i - 1].Spec, u.AssetId, u.Spec)) return Localization.Translations.Mark("Their couplers do not match.");
            }

            return null;
        }

        /// <summary>
        /// The models a unit of <paramref name="type"/>'s train couples with besides
        /// its own (#933): trains in the catalog, at no gauge of their own, whose
        /// coupler matches its last unit's and that make a train with it
        /// (<see cref="MixRefusal"/>), in the catalog's order.
        /// </summary>
        public static List<TransitVehicleType> CouplesWith(TransitVehicleType type)
        {
            var found = new List<TransitVehicleType>();
            List<TransitVehicleType> units = UnitsIn(type);
            if (units.Count == 0 || TrainRoutes.KindOf(units[0].Mode) == null) return found;
            TransitVehicleType last = units[units.Count - 1];
            foreach (TransitVehicleType t in s_All)
            {
                if (t.UnitId != null || t.UnitIds != null || t.Id == last.Id || t.Id.IndexOf('@') >= 0) continue;
                if (string.IsNullOrWhiteSpace(t.Spec?.Coupler) || !Couplers.CanCouple(last.AssetId, last.Spec, t.AssetId, t.Spec)) continue;
                var pair = new List<TransitVehicleType> { last, t };
                if (MixRefusal(pair) == null) found.Add(t);
            }

            return found;
        }

        /// <summary>The id of a formation of different models: <see cref="MixMark"/> and the FNV-1a hash of its units' ids joined by '+', eight hex digits.</summary>
        static string MixId(IReadOnlyList<TransitVehicleType> units)
        {
            var joined = new StringBuilder();
            for (int i = 0; i < units.Count; i++)
            {
                if (i > 0) joined.Append(MixMark);
                joined.Append(units[i].Id);
            }

            uint hash = 2166136261;
            foreach (byte b in Encoding.UTF8.GetBytes(joined.ToString()))
            {
                hash = (hash ^ b) * 16777619;
            }

            return MixMark + hash.ToString("x8", System.Globalization.CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// A saved formation's train again, by its id: every formation of two to
        /// <see cref="MaxCoupledUnits"/> units the catalog's coupling trains make
        /// (models sharing a coupler, at no gauge of their own) is tried until one
        /// has that id. Null when none has.
        /// </summary>
        static TransitVehicleType FindMixed(string id)
        {
            var coupling = new List<TransitVehicleType>();
            foreach (TransitVehicleType t in s_All)
            {
                if (t.UnitId != null || t.UnitIds != null || t.Id.IndexOf('@') >= 0 || string.IsNullOrWhiteSpace(t.Spec?.Coupler)) continue;
                if (TrainRoutes.KindOf(t.Mode) != null && MaxUnits(t) >= 2) coupling.Add(t);
            }

            var units = new List<TransitVehicleType>();
            return Search(coupling, units, id);
        }

        static TransitVehicleType Search(List<TransitVehicleType> coupling, List<TransitVehicleType> units, string id)
        {
            if (units.Count >= 2 && !units.TrueForAll(u => u.Id == units[0].Id) && MixRefusal(units) == null && MixId(units) == id)
            {
                return Formation(units);
            }

            if (units.Count >= MaxCoupledUnits) return null;
            foreach (TransitVehicleType t in coupling)
            {
                if (units.Count > 0 && !Couplers.CanCouple(units[units.Count - 1].AssetId, units[units.Count - 1].Spec, t.AssetId, t.Spec)) continue;
                units.Add(t);
                TransitVehicleType found = Search(coupling, units, id);
                units.RemoveAt(units.Count - 1);
                if (found != null) return found;
            }

            return null;
        }

        /// <summary>
        /// Units of different models coupled as one train (#933): every car, place,
        /// door, price, maintenance and energy figure the sum of its units'; the
        /// slowest unit's top speed; one crew, so the front unit's hourly cost; the
        /// front unit's name and look, each unit drawn as its own (<see cref="TransitVehicleType.UnitIds"/>).
        /// </summary>
        static TransitVehicleType Mixed(IReadOnlyList<TransitVehicleType> units, string id)
        {
            TransitVehicleType lead = units[0];
            VehicleSpec s = (lead.Spec ?? new VehicleSpec()).Clone();
            float slowest = lead.MaxSpeedKmh, length = 0f;
            int cars = 0, unitCount = 0;
            var ids = new string[units.Count];
            for (int i = 0; i < units.Count; i++)
            {
                TransitVehicleType u = units[i];
                ids[i] = u.Id;
                cars += Math.Max(1, u.Cars);
                unitCount += Math.Max(1, u.Units);
                length += u.LengthMetres;
                slowest = Math.Min(slowest, u.MaxSpeedKmh);
                if (i == 0) continue;
                VehicleSpec o = u.Spec ?? new VehicleSpec();
                s.Seats += o.Seats;
                s.Standing += o.Standing;
                s.WheelchairSpaces += o.WheelchairSpaces;
                s.Doors += o.Doors;
                s.EmptyMassTonnes += o.EmptyMassTonnes;
                s.GrossMassTonnes += o.GrossMassTonnes;
                s.Axles += o.Axles;
                s.PowerKw += o.PowerKw;
                s.PriceEuros += o.PriceEuros;
                s.MaintenanceEurosPerKm += o.MaintenanceEurosPerKm;
                s.MaintenanceEurosPerYear += o.MaintenanceEurosPerYear;
                s.PrimaryPerKm += o.PrimaryPerKm;
                s.SecondaryPerKm += o.SecondaryPerKm;
                s.Co2GramsPerKm += o.Co2GramsPerKm;
                s.NoxGramsPerKm += o.NoxGramsPerKm;
                s.ParticulatesMgPerKm += o.ParticulatesMgPerKm;
            }

            TransitVehicleType t = FromSpec(id, lead.Name, lead.Mode, lead.AssetId, s);
            t.GaugeMm = lead.GaugeMm;
            t.SecondGaugeMm = lead.SecondGaugeMm;
            t.Cars = cars;
            t.EndCars = lead.EndCars;
            t.Units = unitCount;
            t.MiddleAssetId = lead.MiddleAssetId;
            t.LengthMetres = length;
            t.MaxSpeedKmh = slowest;
            t.CostPerHourCents = lead.CostPerHourCents;
            t.UnitId = WithoutGauge(lead.Id);
            t.UnitIds = ids;
            return t;
        }
    }
}
