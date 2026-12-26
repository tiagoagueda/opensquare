using System;
using System.Collections.Generic;
using OpenSquare.Core.Air;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Core.Zoning;
using OpenSquare.Simulation.Assets;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Stations;
using OpenSquare.Simulation.Transport;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Freight
{
    /// <summary>
    /// The one list of what dangerous goods keep apart (#1363): every place and store of the freight terminals, and the
    /// tank farms, jetties and fuel farms of ports and airports. Kept until something it is made from changes, for a drag
    /// and every growing building ask it.
    /// </summary>
    public static partial class FreightQueries
    {
        /// <summary>A place or a store as a site. A place beside track that bends is several with one id.</summary>
        internal struct HazardPart
        {
            public Entity Part;
            public HazardSite Site;

            /// <summary>Part of a converted yard, reshaped since or not: it was not asked to keep its distance to what stood there, so an undo does not ask about it.</summary>
            public bool Converted;
        }

        const PlaceFlags Old = PlaceFlags.Exempt | PlaceFlags.Legacy;

        // What the lists were made from. Edits of the terminals count up Version; the counts of entities tell a load.
        static (ulong world, int version, int places, int stores, uint roads, TerrainMap map, uint ground, IReadOnlyList<GoodDef> goods, FreightPlaceRules rules) s_FreightKey;
        static (ulong world, uint placed, int assets, AirportBook airports, int airportVersion, TerrainMap map, uint ground, IReadOnlyList<GoodDef> goods, AssetCatalog catalog) s_OtherKey;
        static readonly List<HazardPart> s_Freight = new List<HazardPart>();
        static readonly List<Entity> s_Parcels = new List<Entity>();
        static readonly List<HazardSite> s_Others = new List<HazardSite>();
        static (ulong world, AirportBook airports, int airportVersion, TerrainMap map, uint ground) s_FuelKey;
        static readonly List<(Airport airport, HazardSite site)> s_Fuel = new List<(Airport, HazardSite)>();

        /// <summary>
        /// Every place and store of the freight terminals, by persistent id, then the port tank farms and jetties and the
        /// airports' fuel farms and fuel racks, whose <see cref="HazardSite.Terminal"/> is 0. One that holds nothing dangerous
        /// has no <see cref="HazardSite.Classes"/> and no zone of its own, but is there, for others keep off it.
        /// </summary>
        public static void HazardSites(EntityManager em, List<HazardSite> into)
        {
            foreach (HazardPart p in FreightHazards(em)) into.Add(p.Site);
            AddParcels(em, into);
            into.AddRange(OtherHazards(em));
        }

        /// <summary>The sites of the freight terminals but the parcel places, which lie on platforms and have nothing dangerous.</summary>
        internal static List<HazardPart> FreightHazards(EntityManager em)
        {
            IReadOnlyList<GoodDef> goods = EconomySession.Catalog?.Goods;
            FreightPlaceRules rules = FreightPlaceRules.Current;
            TerrainMap map = MapSession.HasMap ? MapSession.Current : null;
            var key = (em.World.SequenceNumber, Version, em.GetComponentOrderVersion<LoadingPlace>(), em.GetComponentOrderVersion<FreightStorage>(), RoadNetworkEditor.GetVersion(em),
                map, map?.DeltaRevision ?? 0u, goods, rules);
            if (key.Equals(s_FreightKey)) return s_Freight;
            s_FreightKey = key;
            s_Freight.Clear();
            s_Parcels.Clear();
            if (!Any(em)) return s_Freight;
            var sorts = new Dictionary<(int, PlaceFlags, TankProduct), (uint classes, bool food)>();
            var ground = new List<Rect2>();
            var whole = new List<Rect2>();
            void Add(Entity e, HazardSite site, PlaceFlags flags)
            {
                ground.Clear();
                whole.Clear();
                Footprint(em, e, ground);
                HazardSources.AddWhole(ground, whole);
                site.Id = (long)PersistentIds.Of(em, e);
                foreach (Rect2 r in whole)
                {
                    site.Footprint = r;
                    site.GroundY = MapSession.GroundHeight(r.Centre.x, r.Centre.y);
                    s_Freight.Add(new HazardPart { Part = e, Site = site, Converted = (flags & Old) != 0 });
                }
            }

            foreach (Entity e in All<LoadingPlace>(em))
            {
                LoadingPlace p = em.GetComponentData<LoadingPlace>(e);
                if (p.Host == LoadingHost.Platform)
                {
                    s_Parcels.Add(e);
                    continue;
                }

                var sort = ((int)p.Kind, p.Flags, p.Product);
                if (!sorts.TryGetValue(sort, out (uint classes, bool food) handles)) sorts[sort] = handles = HandledBy(p.Kind, p.Flags, p.Product, goods, rules);
                Add(e, LikePlace(p, (long)PersistentIds.Of(em, p.Terminal), handles), p.Flags);
            }

            foreach (Entity e in All<FreightStorage>(em))
            {
                FreightStorage s = em.GetComponentData<FreightStorage>(e);
                var sort = (-1 - (int)s.Kind, s.Flags, s.Product);
                if (!sorts.TryGetValue(sort, out (uint classes, bool food) handles)) sorts[sort] = handles = HandledBy(s.Kind, s.Flags, s.Product, goods, rules);
                Add(e, LikeStore(s, (long)PersistentIds.Of(em, s.Terminal), handles), s.Flags);
            }

            return s_Freight;
        }

        /// <summary>A place as a site, without its ground.</summary>
        internal static HazardSite LikePlace(in LoadingPlace p, long terminal, (uint classes, bool food) handles) => new HazardSite
        {
            Kind = p.Kind == LoadingPlaceKind.TankRack || p.Kind == LoadingPlaceKind.GasRack ? HazardSiteKind.Rack : HazardSiteKind.Place,
            Terminal = terminal, Classes = handles.classes, Food = handles.food, Product = p.Product,
        };

        /// <summary>A standing place as a site, without its ground.</summary>
        internal static HazardSite SiteLike(EntityManager em, in LoadingPlace p) =>
            LikePlace(p, (long)PersistentIds.Of(em, p.Terminal), HandledBy(p.Kind, p.Flags, p.Product, EconomySession.Catalog?.Goods, FreightPlaceRules.Current));

        /// <summary>The same for a store.</summary>
        internal static HazardSite SiteLike(EntityManager em, in FreightStorage s) =>
            LikeStore(s, (long)PersistentIds.Of(em, s.Terminal), HandledBy(s.Kind, s.Flags, s.Product, EconomySession.Catalog?.Goods, FreightPlaceRules.Current));

        /// <summary>A store as a site, without its ground.</summary>
        internal static HazardSite LikeStore(in FreightStorage s, long terminal, (uint classes, bool food) handles) => new HazardSite
        {
            Kind = s.Kind == FreightStorageKind.Tank || s.Kind == FreightStorageKind.GasTank ? HazardSiteKind.Tank : HazardSiteKind.Other,
            Terminal = terminal, Classes = handles.classes, Food = handles.food, Product = s.Product,
        };

        internal static (uint classes, bool food) HandledBy(LoadingPlaceKind kind, PlaceFlags flags, TankProduct product, IReadOnlyList<GoodDef> goods, FreightPlaceRules rules)
        {
            PlaceRule rule = LoadingPlaceKinds.IsValid(kind) ? rules.Of(kind) : null;
            return rule == null ? default : (rules.ClassesOf(kind, flags, product, goods), HandlesFood(goods, g => rule.Takes(g, flags, product)));
        }

        internal static (uint classes, bool food) HandledBy(FreightStorageKind kind, PlaceFlags flags, TankProduct product, IReadOnlyList<GoodDef> goods, FreightPlaceRules rules) =>
            (rules.ClassesOf(kind, flags, product, goods),
             HandlesFood(goods, g => FreightStorageKinds.Keeps(kind, product, StockClasses.Of(g, false)) || (g.Containerised && FreightStorageKinds.Keeps(kind, product, StockClass.Box))));

        // Where a parcel place lies follows its platform, whose edits nobody counts here.
        static void AddParcels(EntityManager em, List<HazardSite> into)
        {
            if (s_Parcels.Count == 0) return;
            var ground = new List<Rect2>();
            foreach (Entity e in s_Parcels)
            {
                LoadingPlace p = em.GetComponentData<LoadingPlace>(e);
                HazardSite site = LikePlace(p, (long)PersistentIds.Of(em, p.Terminal), default);
                site.Id = (long)PersistentIds.Of(em, e);
                ground.Clear();
                Footprint(em, e, ground);
                foreach (Rect2 r in ground)
                {
                    site.Footprint = r;
                    site.GroundY = MapSession.GroundHeight(r.Centre.x, r.Centre.y);
                    into.Add(site);
                }
            }
        }

        /// <summary>The dangerous sites of ports and airports, whoever owns them [D5]; none of a terminal.</summary>
        internal static List<HazardSite> OtherHazards(EntityManager em)
        {
            IReadOnlyList<GoodDef> goods = EconomySession.Catalog?.Goods;
            AssetCatalog catalog = AssetCatalog.Current;
            AirportBook airports = AirportEditor.Book(em);
            TerrainMap map = MapSession.HasMap ? MapSession.Current : null;
            var key = (em.World.SequenceNumber, PlacedAssets.Version(em), em.GetComponentOrderVersion<PlacedAsset>(), airports, airports.Version, map, map?.DeltaRevision ?? 0u, goods, catalog);
            if (key.Equals(s_OtherKey)) return s_Others;
            s_OtherKey = key;
            s_Others.Clear();
            if (catalog != null && goods != null) AddPorts(em, catalog, goods);
            foreach ((Airport _, HazardSite site) in AirportFuel(em)) s_Others.Add(site);
            return s_Others;
        }

        /// <summary>The fuel farms and fuel racks of the airports as sites, each with its airport (#1728).</summary>
        internal static List<(Airport airport, HazardSite site)> AirportFuel(EntityManager em)
        {
            AirportBook airports = AirportEditor.Book(em);
            TerrainMap map = MapSession.HasMap ? MapSession.Current : null;
            var key = (em.World.SequenceNumber, airports, airports.Version, map, map?.DeltaRevision ?? 0u);
            if (key.Equals(s_FuelKey)) return s_Fuel;
            s_FuelKey = key;
            s_Fuel.Clear();
            foreach (Airport a in airports.All)
            {
                if (a.Plan == null) continue;
                foreach (AirportPart p in a.Plan.Parts)
                {
                    if (IsFuel(p)) s_Fuel.Add((a, FuelSite(p)));
                }
            }

            return s_Fuel;
        }

        /// <summary>Whether an airport's part holds fuel.</summary>
        internal static bool IsFuel(AirportPart p) => p.Kind == AirportPartKind.FuelFarm || p.Kind == AirportPartKind.FuelRack;

        /// <summary>An airport's fuel farm or fuel rack as a site.</summary>
        internal static HazardSite FuelSite(AirportPart part) => OtherSite(AirportEditor.FootprintOf(part), HazardSources.JetFuel, false);

        /// <summary>A port's tank farm or jetty at a point as a site; false for anything else, and for one with nothing dangerous and no food.</summary>
        internal static bool PortSite(AssetDefinition d, float2 position, float yawDegrees, IReadOnlyList<GoodDef> goods, out HazardSite site)
        {
            (uint classes, bool food) = HazardSources.OfPort(d?.Port, goods);
            bool any = (classes != 0 || food) && d.WidthMetres > 0 && d.DepthMetres > 0;
            site = any ? OtherSite(GroundOf(position, new float2((float)d.WidthMetres, (float)d.DepthMetres), yawDegrees), classes, food) : default;
            return any;
        }

        static HazardSite OtherSite(in Rect2 ground, uint classes, bool food) => new HazardSite
        {
            Kind = HazardSiteKind.Other, Footprint = ground, GroundY = MapSession.GroundHeight(ground.Centre.x, ground.Centre.y), Classes = classes, Food = food,
        };

        static void AddPorts(EntityManager em, AssetCatalog catalog, IReadOnlyList<GoodDef> goods)
        {
            // A city has many trees and few tank farms: each kind of asset is looked up once.
            var kinds = new Dictionary<uint, AssetDefinition>();
            var found = new List<(int id, HazardSite site)>();
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<PlacedAsset>());
            using NativeArray<PlacedAsset> placed = query.ToComponentDataArray<PlacedAsset>(Allocator.Temp);
            foreach (PlacedAsset a in placed)
            {
                if (!kinds.TryGetValue(a.AssetKey, out AssetDefinition d))
                {
                    d = catalog.Find(a.AssetKey)?.Definition;
                    kinds[a.AssetKey] = d = d?.Port != null ? d : null;
                }

                if (d != null && PortSite(d, a.Position, a.Yaw, goods, out HazardSite site)) found.Add((a.Id, site));
            }

            found.Sort((a, b) => a.id.CompareTo(b.id));
            foreach ((int _, HazardSite site) in found) s_Others.Add(site);
        }

        // ---------------------------------------------------------------- drawing

        /// <summary>
        /// The sites a place or store is judged against as it is drawn. One being reshaped is not asked again about those it
        /// stands nearer to already: a converted yard's own parts, or its other half where its track was cut.
        /// </summary>
        static List<HazardSite> SitesFor(EntityManager em, Entity self)
        {
            var sites = new List<HazardSite>();
            HazardSites(em, sites);
            if (self == Entity.Null) return sites;
            List<HazardSite> now = SitesOf(em, self);
            sites.RemoveAll(s => now.Exists(n => HazardSources.TooNear(n, s)));
            return sites;
        }

        /// <summary>A place or store that stands, as sites.</summary>
        static List<HazardSite> SitesOf(EntityManager em, Entity part)
        {
            var own = new List<HazardSite>();
            foreach (HazardPart p in FreightHazards(em))
            {
                if (p.Part == part) own.Add(p.Site);
            }

            return own;
        }

        /// <summary>Says of each stretch of a place with dangerous goods what stands too near it: a building, or a road people drive on.</summary>
        static void SayAround(EntityManager em, LoadingPlacePlan plan, PlatformTrack track, Entity self)
        {
            LoadingPlaceRequest r = plan.Request;
            if (r.Classes == 0 || !plan.Allowed) return;
            var ground = new List<Rect2>();
            foreach ((float from, float to, Judgement _) in plan.Stretches)
            {
                ground.Add(r.Host == LoadingHost.Ground ? r.Ground : LoadingPlaceChecks.StretchOf(track, track.Arc.TAt(from), track.Arc.TAt(to), r.Side, r.Width));
            }

            FreightSurroundings around = FreightSurroundings.Of(em, ground, self == Entity.Null ? null : SitesOf(em, self));
            for (int i = 0; i < ground.Count; i++) plan.SayOn(i, around.Judge(ground[i]));
        }

        /// <summary>
        /// Why a place or store may not stand on its ground again (undo): what was built since stands too near for dangerous
        /// goods. Only the limit counts. Never for a part of a converted yard, and such parts are not asked about either:
        /// they stood nearer already. Null when it may.
        /// </summary>
        /// <param name="like">What it handles, and its terminal; its ground is <paramref name="ground"/>.</param>
        /// <param name="self">The place itself where it stands (a resize undone).</param>
        internal static string BackRefusal(EntityManager em, HazardSite like, List<Rect2> ground, PlaceFlags flags, Entity self = default)
        {
            if ((flags & Old) != 0) return null;
            like.Id = 0;
            List<HazardSite> now = self == Entity.Null ? null : SitesOf(em, self);
            var sites = new List<HazardSite>();
            foreach (HazardPart p in FreightHazards(em))
            {
                if (!p.Converted && p.Part != self) sites.Add(p.Site);
            }

            AddParcels(em, sites);
            sites.AddRange(OtherHazards(em));
            if (now != null) sites.RemoveAll(s => now.Exists(n => HazardSources.TooNear(n, s)));
            // Not platforms: one of an older city may have stood nearer, and cannot be told from a newer one (#1728).
            FreightSurroundings around = like.Classes != 0 ? FreightSurroundings.Of(em, ground, now, platforms: false) : null;
            foreach (Rect2 r in ground)
            {
                // A hand's breadth of grace, for its strip is measured in other pieces than when it was drawn.
                like.Footprint = r;
                like.Footprint.HalfSize = math.max(r.HalfSize - 0.1f, 0.05f);
                foreach (HazardSite s in sites)
                {
                    // The other half of a place whose track was cut touches it.
                    bool half = s.Terminal == like.Terminal && s.Terminal != 0 && s.Kind == like.Kind && s.Product == like.Product && s.Classes == like.Classes && HazardZones.Distance(r, s.Footprint) < 0.6f;
                    if (!half && HazardSources.TooNear(like, s)) return FreightPlaceRules.TooNearDanger;
                }

                if (around == null) continue;
                Judgement others = around.Judge(like.Footprint);
                if (others.IsRefused) return others.Reason;
            }

            return null;
        }

        /// <summary>The flags a part of a ready-made terminal has: all but dangerous goods, whose zone the player asks for by drawing.</summary>
        internal static PlaceFlags ReadyMade(PlaceFlags flags) => flags & ~PlaceFlags.DangerousGoods;
    }
}
