using System.Collections.Generic;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Zoning;
using OpenSquare.Simulation.Stations;
using OpenSquare.Simulation.Transport;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Freight
{
    /// <summary>
    /// Firms' own sidings (#1363): whose lot a loading place lies on, and which firm is in that building now. Only the
    /// building is kept with a siding (<see cref="FreightTerminal.FirmBuilding"/>); its firm is always asked of the building.
    /// </summary>
    public static partial class FreightQueries
    {
        /// <summary>
        /// The building on whose lot at least half of a place's ground lies and whose firm it would serve; null for none. The
        /// larger share wins, then the lower id. Not one being pulled down, nor one of homes or offices, unless a firm with
        /// goods is in the offices, nor one that no firm can move into.
        /// </summary>
        /// <param name="refusal">Why it is nobody's though it lies on a firm's lot: the firm there has no goods.</param>
        internal static Entity LotUnder(EntityManager em, List<Rect2> ground, out string refusal) => LotUnder(em, ground, false, out refusal);

        /// <summary>The building that takes over a siding whose own building is gone: by what it was built for alone, not by who is in it just now.</summary>
        internal static Entity NextLotUnder(EntityManager em, List<Rect2> ground) => LotUnder(em, ground, true, out _);

        static Entity LotUnder(EntityManager em, List<Rect2> ground, bool byUse, out string refusal)
        {
            refusal = null;
            if (ground.Count == 0) return Entity.Null;
            float4 all = ground[0].Bounds();
            foreach (Rect2 r in ground)
            {
                float4 b = r.Bounds();
                all = new float4(math.min(all.xy, b.xy), math.max(all.zw, b.zw));
            }

            Entity best = Entity.Null;
            double most = 0;
            ulong lowest = ulong.MaxValue;
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<Building>(), ComponentType.Exclude<UnderDemolition>());
            using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
            using NativeArray<Building> buildings = query.ToComponentDataArray<Building>(Allocator.Temp);
            for (int i = 0; i < entities.Length; i++)
            {
                float4 b = buildings[i].Plot.Bounds();
                if (b.z < all.x || b.x > all.z || b.w < all.y || b.y > all.w) continue;
                double share = FirmLots.Share(ground, buildings[i].Plot);
                if (!FirmLots.Enough(share) || share < most) continue;
                ulong id = PersistentIds.Of(em, entities[i]);
                if (id == 0 || (share == most && id > lowest)) continue;
                best = entities[i];
                most = share;
                lowest = id;
            }

            if (best == Entity.Null) return Entity.Null;
            Building at = em.GetComponentData<Building>(best);
            if (!FirmLots.TakesFirms(em.HasComponent<FirmSiteSlot>(best), at.Zone)) return Entity.Null;
            bool goods = FirmLots.ForGoods(at.HousingArea, at.ShopsArea, at.OfficesArea, at.IndustryArea, at.FarmingArea);
            if (byUse) return goods ? best : Entity.Null;
            if (FirmLots.MostlyHomes(at.HousingArea, at.ShopsArea, at.OfficesArea, at.IndustryArea, at.FarmingArea)) return Entity.Null;
            // Whoever is there counts; an empty building by what it was built for.
            if (!Occupied(em, best)) return goods ? best : Entity.Null;
            if (!FirmIn(em, best).Gone) return best;
            refusal = FirmLots.NoGoods;
            return Entity.Null;
        }

        static bool Occupied(EntityManager em, Entity building) => em.HasComponent<FirmSiteSlot>(building) && em.GetComponentData<FirmSiteSlot>(building).FirmId >= 0;

        /// <summary>
        /// Settles whose a place beside a track is before it is judged: a new one on a firm's lot is that firm's, in its
        /// terminal if it has one already; one being reshaped stays its building's. Returns why it may not be, or null.
        /// </summary>
        /// <param name="lot">The building whose siding it is; null for a public place, and for a siding whose building is gone.</param>
        static string OnFirmLot(EntityManager em, List<Rect2> ground, ref LoadingPlaceRequest r, ref Entity terminal, out Entity lot)
        {
            if (r.Id != 0)
            {
                lot = LotOf(em, terminal);
                return lot == Entity.Null || ground.Count == 0 || FirmLots.Enough(FirmLots.Share(ground, em.GetComponentData<Building>(lot).Plot)) ? null : FirmLots.OffLot;
            }

            lot = LotUnder(em, ground, out string refusal);
            if (lot == Entity.Null) return refusal;
            r.Flags |= PlaceFlags.FirmOwned;
            terminal = FreightEditor.FirmsTerminal(em, (long)PersistentIds.Of(em, lot));
            return null;
        }

        /// <summary>The points to the line that the first place of a firm's siding brings and pays for: worked by hand, for one train at a time calls there.</summary>
        internal static YardConnection SidingConnection(Entity terminal) => terminal == Entity.Null ? YardConnection.GroundFrame : YardConnection.None;

        /// <summary>The building whose siding a terminal is; null for a public terminal and when the building is gone.</summary>
        public static Entity LotOf(EntityManager em, Entity terminal) =>
            terminal == Entity.Null || !em.Exists(terminal) || !em.HasComponent<FreightTerminal>(terminal) ? Entity.Null : BuildingById(em, em.GetComponentData<FreightTerminal>(terminal).FirmBuilding);

        /// <summary>The building with a persistent id, or null.</summary>
        public static Entity BuildingById(EntityManager em, long id)
        {
            if (id == 0) return Entity.Null;
            return BuildingsById(em, new HashSet<long> { id }).TryGetValue(id, out Entity building) ? building : Entity.Null;
        }

        /// <summary>Those of the buildings named that still stand, in one look at the city.</summary>
        internal static Dictionary<long, Entity> BuildingsById(EntityManager em, HashSet<long> ids)
        {
            var found = new Dictionary<long, Entity>();
            if (ids.Count == 0) return found;
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<Building>(), ComponentType.ReadOnly<PersistentId>());
            using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
            using NativeArray<PersistentId> all = query.ToComponentDataArray<PersistentId>(Allocator.Temp);
            for (int i = 0; i < entities.Length; i++)
            {
                if (ids.Contains((long)all[i].Value)) found[(long)all[i].Value] = entities[i];
            }

            return found;
        }

        /// <summary>The premises of a building and whether a firm with goods is in them now; none for no building, and for one being pulled down.</summary>
        public static LotFirm FirmIn(EntityManager em, Entity building) => FirmIn(em, building, out _);

        /// <summary>The same with the firm there, open or not; null when there is none.</summary>
        public static LotFirm FirmIn(EntityManager em, Entity building, out Firm firm)
        {
            firm = null;
            if (building == Entity.Null || !em.Exists(building) || !em.HasComponent<FirmSiteSlot>(building) || em.HasComponent<UnderDemolition>(building)) return LotFirm.None;
            FirmSiteSlot slot = em.GetComponentData<FirmSiteSlot>(building);
            EconomyWorld economy = EconomySession.Current;
            firm = slot.FirmId >= 0 ? economy?.FirmById(slot.FirmId) : null;
            return FirmLots.FirmAt(slot.Id, firm, economy?.Catalog.Goods);
        }

        /// <summary>Tells the models of firms' sidings which firm is in their building now.</summary>
        static void FirmsOf(EntityManager em, List<(Entity terminal, TerminalModel model)> models)
        {
            var ids = new HashSet<long>();
            foreach ((Entity _, TerminalModel m) in models)
            {
                if (m.Firm != 0) ids.Add(m.Firm);
            }

            if (ids.Count == 0) return;
            Dictionary<long, Entity> buildings = BuildingsById(em, ids);
            foreach ((Entity _, TerminalModel m) in models)
            {
                if (m.Firm == 0) continue;
                LotFirm firm = FirmIn(em, buildings.TryGetValue(m.Firm, out Entity building) ? building : Entity.Null);
                m.FirmSite = firm.Site;
                m.FirmGone = firm.Gone;
            }
        }

        /// <summary>The siding of the firm in a building; null for none.</summary>
        public static Entity SidingAt(EntityManager em, Entity building)
        {
            long id = (long)PersistentIds.Of(em, building);
            return id == 0 || !Any(em) ? Entity.Null : FreightEditor.FirmsTerminal(em, id);
        }

        /// <summary>Whether a building is in the way: any other's lot, and of the one whose siding it is only the building itself.</summary>
        static bool OnBuilding(EntityManager em, in Rect2 ground, Entity lot)
        {
            if (lot == Entity.Null) return TransportEditor.OverlapsBuilding(em, ground);
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<Building>());
            using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
            using NativeArray<Building> buildings = query.ToComponentDataArray<Building>(Allocator.Temp);
            for (int i = 0; i < entities.Length; i++)
            {
                if (Rect2.Overlap(ground, entities[i] == lot ? buildings[i].Footprint : buildings[i].Plot)) return true;
            }

            return false;
        }

        /// <summary>Adds the lot a new place beside a track would take, for the offices that may build only in their own area.</summary>
        public static void LotPlaces(EntityManager em, Entity segment, in LoadingPlaceRequest request, List<float2> into)
        {
            if (segment == Entity.Null) return;
            var ground = new List<Rect2>();
            Strip(StationQueries.Track(em, segment), request.From, request.To, request.Side, request.Width, ground);
            AddLot(em, LotUnder(em, ground, out _), into);
        }

        /// <summary>The same for a place there is.</summary>
        public static void LotPlaces(EntityManager em, Entity place, List<float2> into) => AddLot(em, LotOf(em, TerminalOf(em, place)), into);

        static void AddLot(EntityManager em, Entity building, List<float2> into)
        {
            if (building != Entity.Null) into.AddRange(PlacesOf(em.GetComponentData<Building>(building).Plot));
        }
    }
}
