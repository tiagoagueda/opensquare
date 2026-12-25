using System.Collections.Generic;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Zoning;
using Unity.Entities;

namespace OpenSquare.Simulation.Freight
{
    /// <summary>What a store is to the dangerous goods round it (#1363), for its check, its card and the lines drawn while one is in hand.</summary>
    public static partial class FreightQueries
    {
        // What a store would hold, for the distances dangerous goods keep, as for a place.
        static void Sorts(EntityManager em, Entity terminal, ref StorageRequest r)
        {
            r.Terminal = (long)PersistentIds.Of(em, terminal);
            IReadOnlyList<GoodDef> goods = EconomySession.Catalog?.Goods;
            FreightStorageKind kind = r.Kind;
            TankProduct product = r.Product;
            r.Classes = FreightPlaceRules.Current.ClassesOf(kind, r.Flags, product, goods);
            r.Food = HandlesFood(goods, g => FreightStorageKinds.Keeps(kind, product, StockClasses.Of(g, false)) || (g.Containerised && FreightStorageKinds.Keeps(kind, product, StockClass.Box)));
        }

        /// <summary>A store being drawn, as <see cref="CheckStorage"/> judges it.</summary>
        public static HazardSite SiteOf(EntityManager em, in StorageRequest request)
        {
            StorageRequest r = request;
            r.Ground = FreightPartChecks.GroundOf(r.Kind, r.Step, r.Ground);
            Entity terminal = Sane(r.Ground) ? Joins(em, new List<Rect2> { r.Ground }, FreightPartChecks.JoinReach, parcelsToo: r.Kind == FreightStorageKind.Shed) : Entity.Null;
            Sorts(em, terminal, ref r);
            return FreightPartChecks.SiteOf(r, r.Ground);
        }

        // A store that stands, against the sites round it.
        static Judgement ZoneOf(EntityManager em, Entity store, in FreightStorage s, in Rect2 ground)
        {
            var r = new StorageRequest { Kind = s.Kind, Flags = s.Flags & ~(PlaceFlags.Legacy | PlaceFlags.FirmOwned), Product = s.Product, Step = s.Step, Ground = ground };
            Sorts(em, s.Terminal, ref r);
            HazardSite site = FreightPartChecks.SiteOf(r, ground);
            site.Id = (long)PersistentIds.Of(em, store);
            return HazardZones.Site(site, Sites(em));
        }
    }
}
