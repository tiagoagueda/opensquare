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
    /// nothing. When two blueprints share a unit's asset, the first in the catalogue's order has it. Unity-free.
    /// </summary>
    public sealed class LandmarkBlueprints
    {
        readonly List<BlueprintEntry> m_Entries = new List<BlueprintEntry>();
        readonly Dictionary<string, BlueprintEntry> m_ByUnit = new Dictionary<string, BlueprintEntry>(StringComparer.Ordinal);

        /// <summary>The landmarks, in the catalogue's order.</summary>
        public IReadOnlyList<BlueprintEntry> Entries => m_Entries;

        public LandmarkBlueprints(BlueprintCatalog blueprints, AssetCatalog assets)
        {
            if (blueprints == null || assets == null) return;
            foreach (BlueprintEntry e in blueprints.Entries)
            {
                Blueprint b = e.Blueprint;
                if (b == null || !b.UnitsCanStand(assets)) continue;
                m_Entries.Add(e);
                foreach (Blueprint.Unit u in b.Units)
                {
                    if (!m_ByUnit.ContainsKey(u.Asset)) m_ByUnit[u.Asset] = e;
                }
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

        /// <summary>Those of the game's catalogues now; worked out again when either catalogue changes.</summary>
        public static LandmarkBlueprints Current
        {
            get
            {
                if (s_Current == null || s_Blueprints != BlueprintCatalog.Generation || s_Assets != AssetCatalog.Generation)
                {
                    s_Blueprints = BlueprintCatalog.Generation;
                    s_Assets = AssetCatalog.Generation;
                    s_Current = new LandmarkBlueprints(BlueprintCatalog.Current, AssetCatalog.Current);
                }

                return s_Current;
            }
        }
    }
}
