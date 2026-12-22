using System;
using System.Collections.Generic;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Services;

namespace OpenSquare.Core.Regions
{
    /// <summary>
    /// Service types and the world regions (#962): a region pack registers its
    /// own types (a kōban, a wat) pointing at its own models, and a type whose
    /// models are all of other regions is not offered, so a Lisbon map lists no
    /// kōban. A type none of whose models is loaded stays as it was. Pure.
    /// </summary>
    public static class ServiceRegions
    {
        /// <summary>The definition of each of a type's models the catalog has (full ids or bare ids, as the placement tool reads them).</summary>
        static IEnumerable<AssetDefinition> Models(ServiceType type, AssetCatalog catalog)
        {
            if (type == null || catalog == null) yield break;
            foreach (string id in type.AssetIds)
            {
                CatalogAsset a = catalog.Find(id) ?? catalog.FindLoose(id);
                if (a != null) yield return a.Definition;
            }
        }

        /// <summary>Whether a type is offered in the game's regions: one of its loaded models shows, or none of them is loaded.</summary>
        public static bool Shows(ServiceType type, AssetCatalog catalog = null)
        {
            if (type == null) return false;
            bool any = false;
            foreach (AssetDefinition d in Models(type, catalog ?? AssetCatalog.Current))
            {
                any = true;
                if (ActiveRegions.Shows(d)) return true;
            }

            return !any;
        }

        /// <summary>Whether a type is one of the game's regions' own: one of its models names an active region.</summary>
        public static bool IsOwn(ServiceType type, AssetCatalog catalog = null)
        {
            foreach (AssetDefinition d in Models(type, catalog ?? AssetCatalog.Current))
            {
                if (ActiveRegions.IsOwn(d)) return true;
            }

            return false;
        }

        /// <summary>
        /// The types of a list offered in the game's regions, region first: where some are the
        /// regions' own, the AI and other automatic choices take only those (<see cref="ActiveRegions.KeepOwnFirst"/>).
        /// </summary>
        public static void Filter(List<ServiceType> types, bool regionFirst, AssetCatalog catalog = null)
        {
            if (types == null) return;
            catalog = catalog ?? AssetCatalog.Current;
            types.RemoveAll(t => !Shows(t, catalog));
            if (!regionFirst || !ActiveRegions.PreferTagged || types.Count < 2) return;
            bool anyOwn = types.Exists(t => IsOwn(t, catalog));
            if (anyOwn) types.RemoveAll(t => !IsOwn(t, catalog));
        }
    }
}
