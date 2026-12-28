using System;
using System.Collections.Generic;
using OpenSquare.Core.Assets;

namespace OpenSquare.Core.Blueprints
{
    /// <summary>
    /// The real landmarks of the loaded packages that ship as a blueprint of units (#1665, #1623): the Vasco da Gama
    /// bridge and its eight pieces. Such a landmark is never put down by hand. It is built at its real place, as
    /// one: by a new game on a map that holds it, or proposed by the player from the props dock, which shows one
    /// entry for the whole and none for the assets that are its units. Only a landmark whose units can all stand
    /// counts (<see cref="Blueprint.UnitsCanStand"/>): one with a unit missing from the loaded packages hides
    /// nothing. When two blueprints share a unit's asset, the first in the catalogue's order has it.
    /// <para>A landmark that another stands in for (<see cref="LocatedBlueprints.GivingWay"/>: a package's own
    /// version of a shipped landmark names it under <c>stands_in_for</c>) is not offered and not proposed: the one
    /// that stands in for it is, and the replaced one's units lead to it. By date (#1677): on a given day only a
    /// landmark that stands then takes another's place, so the shipped bridge is offered until 2030 and the
    /// package's version dated 2030 from then on.</para>
    /// <para>A landmark that changed over time is one blueprint a stage (#1667), dated, the later ones naming all the
    /// earlier under <c>stands_in_for</c>. A stage that is what a loss left (<see cref="LandmarkInfo.Loss"/>) takes the
    /// earlier one's place on its day, but is offered to nobody.</para> Unity-free.
    /// </summary>
    public sealed class LandmarkBlueprints
    {
        readonly List<BlueprintEntry> m_Entries = new List<BlueprintEntry>();
        readonly Dictionary<string, BlueprintEntry> m_ByUnit = new Dictionary<string, BlueprintEntry>(StringComparer.Ordinal);
        readonly Dictionary<string, string> m_GivingWay = new Dictionary<string, string>(StringComparer.Ordinal);
        readonly Dictionary<string, BlueprintEntry> m_ByKey = new Dictionary<string, BlueprintEntry>(StringComparer.Ordinal);
        readonly HashSet<string> m_Wholes = new HashSet<string>(StringComparer.Ordinal);
        readonly HashSet<string> m_Gone = new HashSet<string>(StringComparer.Ordinal);

        /// <summary>The landmarks, in the catalogue's order: those no other stands in for on the day, without what a loss left.</summary>
        public IReadOnlyList<BlueprintEntry> Entries => m_Entries;

        /// <summary>The day the stand-ins were worked out for; null for no date: every landmark then counts as standing.</summary>
        public readonly AssetDate? Day;

        public LandmarkBlueprints(BlueprintCatalog blueprints, AssetCatalog assets, AssetDate? day = null)
        {
            Day = day;
            if (blueprints == null || assets == null) return;
            foreach (KeyValuePair<string, string> gone in LocatedBlueprints.GivingWay(blueprints, assets, day)) m_GivingWay[gone.Key] = gone.Value;
            var units = new List<BlueprintEntry>();
            foreach (BlueprintEntry e in blueprints.Entries)
            {
                if (e.Blueprint == null || !e.Blueprint.UnitsCanStand(assets)) continue;
                m_Wholes.Add(e.Key);
                if (day is AssetDate today && e.Blueprint.Landmark.Until is AssetDate until && AssetDate.CompareShared(today, until) >= 0) m_Gone.Add(e.Key);
                if (m_GivingWay.ContainsKey(e.Key)) continue;
                units.Add(e);
                if (e.Blueprint.Landmark.Loss) continue;
                m_Entries.Add(e);
                m_ByKey[e.Key] = e;
            }

            // The units of those that stand on the day first, then of those to come or gone; then the units of one
            // that gave way lead to the one in its place.
            for (int pass = 0; pass < 2; pass++)
            {
                foreach (BlueprintEntry e in units)
                {
                    bool stands = day == null || e.Blueprint.Landmark == null || e.Blueprint.Landmark.StandsOn(day.Value);
                    if (stands != (pass == 0)) continue;
                    foreach (Blueprint.Unit u in e.Blueprint.Units)
                    {
                        if (!m_ByUnit.ContainsKey(u.Asset)) m_ByUnit[u.Asset] = e;
                    }
                }
            }

            foreach (BlueprintEntry e in blueprints.Entries)
            {
                if (e.Blueprint == null || !GivesWay(e.Key, out BlueprintEntry to) || to == null) continue;
                foreach (Blueprint.Unit u in e.Blueprint.Units)
                {
                    if (!m_ByUnit.ContainsKey(u.Asset)) m_ByUnit[u.Asset] = to;
                }
            }
        }

        /// <summary>
        /// Whether this blueprint is a real landmark built as one, offered or not on the day: one another stands in
        /// for is still no blueprint to put down by hand.
        /// </summary>
        public bool Holds(BlueprintEntry entry) => entry != null && m_Wholes.Contains(entry.Key);

        /// <summary>
        /// Whether another landmark stands in for this one, so it is neither offered nor proposed; <paramref name="to"/>
        /// is the offered landmark in its place, following a chain of stand-ins, or null when there is none to offer
        /// (an asset of another package stands in for a unit, the one in its place cannot stand, or it is what a loss left).
        /// </summary>
        public bool GivesWay(string key, out BlueprintEntry to)
        {
            to = null;
            if (key == null || !m_GivingWay.TryGetValue(key, out string by)) return false;
            for (int hops = 0; hops < 16 && !string.IsNullOrEmpty(by); hops++)
            {
                if (m_ByKey.TryGetValue(by, out to)) return true;
                if (!m_GivingWay.TryGetValue(by, out by)) break;
            }

            return true;
        }

        /// <summary>
        /// The landmarks that give way to <paramref name="entry"/>, directly or through a chain of stand-ins: what it
        /// takes the place of, and what it is built over as an upgrade when one of them stands (#1677). Those it names
        /// that were destroyed by the day count too (#1667): a tower lost in 1999 may still stand in this city, and the
        /// one of 2010 is then built over it.
        /// </summary>
        public IEnumerable<string> GaveWayTo(BlueprintEntry entry)
        {
            if (entry == null) yield break;
            if (Day is AssetDate day && entry.Blueprint?.Landmark != null && entry.Blueprint.Landmark.StandsOn(day))
            {
                foreach (string name in entry.Blueprint.Landmark.StandsInFor)
                {
                    if (name != entry.Key && m_Gone.Contains(name)) yield return name;
                }
            }

            foreach (KeyValuePair<string, string> gone in m_GivingWay)
            {
                if (GivesWay(gone.Key, out BlueprintEntry to) && to != null && to.Key == entry.Key) yield return gone.Key;
            }
        }

        /// <summary>The landmark an asset is a unit of, by the asset's full id; null for an asset that stands by itself.</summary>
        public BlueprintEntry Of(string assetFullId) =>
            assetFullId != null && m_ByUnit.TryGetValue(assetFullId, out BlueprintEntry e) ? e : null;

        /// <summary>Whether this asset is not offered by itself, because it is a unit of a landmark built as one.</summary>
        public bool IsUnit(string assetFullId) => Of(assetFullId) != null;

        /// <summary>The assets a landmark's units stand as, in the file's order.</summary>
        public static List<CatalogAsset> AssetsOf(BlueprintEntry entry, AssetCatalog assets)
        {
            var found = new List<CatalogAsset>();
            if (entry?.Blueprint == null || assets == null) return found;
            foreach (Blueprint.Unit u in entry.Blueprint.Units)
            {
                CatalogAsset a = assets.Find(u.Asset);
                if (a != null) found.Add(a);
            }

            return found;
        }

        /// <summary>The asset that stands for the whole where one picture is wanted (<see cref="Blueprint.LeadUnit"/>); null when none.</summary>
        public static CatalogAsset LeadAsset(BlueprintEntry entry, AssetCatalog assets)
        {
            int lead = entry?.Blueprint?.LeadUnit() ?? -1;
            return lead < 0 ? null : assets?.Find(entry.Blueprint.Units[lead].Asset);
        }

        static LandmarkBlueprints s_Current;
        static int s_Blueprints = -1, s_Assets = -1;

        /// <summary>
        /// Those of the game's catalogues on a day (null for no date); worked out again when either catalogue or the
        /// day changes. The game asks with its calendar's day (<c>AssetCalendar.Landmarks</c>).
        /// </summary>
        public static LandmarkBlueprints On(AssetDate? day)
        {
            if (s_Current == null || s_Blueprints != BlueprintCatalog.Generation || s_Assets != AssetCatalog.Generation || !Nullable.Equals(s_Current.Day, day))
            {
                s_Blueprints = BlueprintCatalog.Generation;
                s_Assets = AssetCatalog.Generation;
                s_Current = new LandmarkBlueprints(BlueprintCatalog.Current, AssetCatalog.Current, day);
            }

            return s_Current;
        }
    }
}
