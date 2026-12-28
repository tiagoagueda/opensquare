using System.Collections.Generic;
using System.IO;
using OpenSquare.Core.Politics.Policies;

namespace OpenSquare.Core.Economy
{
    /// <summary>
    /// Property tax rates that differ by place (issue #319, "taxes by zone"): a district's
    /// policy raises or cuts the rate on the homes and premises in it. The economy asks for
    /// each property tax it charges (<see cref="EconomyServices.TaxZones"/>); null charges
    /// the town's rate everywhere. What is charged is the change that was in force when the
    /// month began (<see cref="MunicipalBudget.ChargedPropertyRateBp"/>, issue #1786).
    /// </summary>
    public interface ITaxZones
    {
        /// <summary>The rate of a property tax on a home or premises at <paramref name="where"/> under the policies of this moment, basis points.</summary>
        int PropertyRateBp(in TaxRate tax, MapPoint where);

        /// <summary>The district at a place, 0 for none.</summary>
        byte DistrictAt(MapPoint where);

        /// <summary>
        /// Adds the changes in force now, per cent of the rate, by district: 0 for the town outside
        /// those listed. Empty: no change anywhere.
        /// </summary>
        void GetPropertyTaxChanges(SortedDictionary<byte, int> into);
    }

    /// <summary>The districts' changes to the property tax, kept from the start of the month like the rates (issue #1786).</summary>
    public sealed partial class MunicipalBudget
    {
        // Null when not known: before a first month has closed and in older saves (the policies of the moment count), or without tax zones.
        SortedDictionary<byte, int> m_MonthDistrictTaxes;

        // The month closed last's. Not saved: only asked for in the tick that closes it.
        SortedDictionary<byte, int> m_ClosedDistrictTaxes;

        /// <summary>
        /// What a property tax is charged at at a place, basis points: <paramref name="tax"/>'s own rate,
        /// changed as the district's policies had it when the month began.
        /// </summary>
        /// <param name="closedMonth">The month closed last, in the tick that closed it, instead of the one running.</param>
        public int ChargedPropertyRateBp(in TaxRate tax, MapPoint where, ITaxZones zones, bool closedMonth = false)
        {
            if (zones == null) return tax.RateBp;
            SortedDictionary<byte, int> kept = closedMonth ? m_ClosedDistrictTaxes : m_MonthDistrictTaxes;
            if (kept == null) return zones.PropertyRateBp(tax, where);
            if (tax.SetByState || kept.Count == 0) return tax.RateBp;
            if (!kept.TryGetValue(zones.DistrictAt(where), out int percent)) kept.TryGetValue(0, out percent);
            return PolicyEffects.AdjustedRateBp(tax.RateBp, tax.MinRateBp, tax.MaxRateBp, percent);
        }

        void KeepDistrictTaxes(ITaxZones zones)
        {
            m_ClosedDistrictTaxes = m_MonthDistrictTaxes ?? ChangesNow(zones);
            m_MonthDistrictTaxes = ChangesNow(zones);
        }

        static SortedDictionary<byte, int> ChangesNow(ITaxZones zones)
        {
            if (zones == null) return null;
            var changes = new SortedDictionary<byte, int>();
            zones.GetPropertyTaxChanges(changes);
            return changes;
        }

        void WriteDistrictTaxes(BinaryWriter w)
        {
            w.Write(m_MonthDistrictTaxes != null);
            if (m_MonthDistrictTaxes == null) return;
            w.Write(m_MonthDistrictTaxes.Count);
            foreach (KeyValuePair<byte, int> change in m_MonthDistrictTaxes)
            {
                w.Write(change.Key);
                w.Write(change.Value);
            }
        }

        void ReadDistrictTaxes(BinaryReader r)
        {
            ClearDistrictTaxes();
            if (!r.ReadBoolean()) return;
            m_MonthDistrictTaxes = new SortedDictionary<byte, int>();
            int n = Saving.BoundedRead.Count(r, 1 + 4, what: "the month's property tax by district");
            for (int i = 0; i < n; i++) m_MonthDistrictTaxes[r.ReadByte()] = r.ReadInt32();
        }

        void ClearDistrictTaxes() => m_MonthDistrictTaxes = m_ClosedDistrictTaxes = null;
    }
}
