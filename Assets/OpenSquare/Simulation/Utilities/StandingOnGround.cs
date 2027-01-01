using System;
using System.Collections.Generic;
using OpenSquare.Core.Air;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Services;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Core.Underground;
using OpenSquare.Core.Utilities;
using OpenSquare.Core.Zoning;
using OpenSquare.Simulation.Assets;
using OpenSquare.Simulation.Freight;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Services;
using OpenSquare.Simulation.Stations;
using OpenSquare.Simulation.Transport;
using OpenSquare.Simulation.Underground;
using OpenSquare.Simulation.Zoning;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Utilities
{
    /// <summary>
    /// The city's part of <see cref="GroundStanding"/> (issue #1808): gathers
    /// what stands on and under an area. Everything that moves ground asks it
    /// and nobody is exempt, not the scenario editor nor god mode:
    /// <code>
    /// GroundStanding standing = StandingOnGround.Near(em, bounds);     // min.x, min.z, max.x, max.z
    /// GroundVerdict verdict = standing.Judge(moved, heightAt);         // or JudgeStrip, or WhyNotDig point by point
    /// if (!verdict.Allowed) { Reason = verdict.Reason; return; }
    /// // ... move the ground ...
    /// StandingOnGround.Follow(em, standing, moved);                    // roads, tracks, poles and trees go along
    /// </code>
    /// </summary>
    public static partial class StandingOnGround
    {
        /// <summary>Wider than any road's half, metres: how far from the area a centre line is looked for.</summary>
        const float WidestM = 60f;

        /// <summary>Metres between the points of a road.</summary>
        const float RoadStepM = 4f;

        // TRANSLATORS: Why the ground may not be dug or raised at a place. Short and kind
        static string BuildingThere => Translations.Mark("A building stands there, so its ground cannot move.");
        static string StopThere => Translations.Mark("A station, stop or depot stands there, so its ground cannot move.");
        static string AirportThere => Translations.Mark("An airport is there, so its ground cannot move.");
        static string UtilityThere => Translations.Mark("A plant or substation stands there, so its ground cannot move.");
        static string GoodsThere => Translations.Mark("A goods yard is there, so its ground cannot move.");
        static string LineThere => Translations.Mark("A cable car, lift or ferry stands there, so its ground cannot move.");
        static string DamThere => Translations.Mark("A dam stands there, so its ground cannot move.");
        static string WallThere => Translations.Mark("A wall or levee stands there, so its ground cannot move.");
        static string CanalThere => Translations.Mark("A canal runs there: change it with the canal tool.");

        static string LandmarkBelow => Translations.Mark("A landmark reaches below the ground there.");
        static string MonorailBelow => Translations.Mark("A monorail has its foundations there.");
        static string BridgeBelow => Translations.Mark("A bridge has its foundations there.");
        static string CellarBelow => Translations.Mark("A building has its cellar just below there.");
        static string CarParkBelow => Translations.Mark("An underground car park lies just below there.");
        static string TunnelBelow => Translations.Mark("A tunnel lies just below there.");
        static string StationBelow => Translations.Mark("A station lies just below there.");
        static string GalleryBelow => Translations.Mark("A utility gallery lies just below there.");
        static string SomethingBelow => Translations.Mark("Something lies just below the ground there.");

        /// <summary>
        /// What stands on and under the area (min.x, min.z, max.x, max.z). The
        /// verdict is the same on every machine, whatever order its entities are in.
        /// </summary>
        /// <param name="works">Whether walls, levees, quays and canals count: not for a new one of those, which may join them.</param>
        /// <param name="roads">Whether roads and tracks count: not when an undo puts back what stood among them.</param>
        public static GroundStanding Near(EntityManager em, float4 bounds, bool works = true, bool roads = true) =>
            Near(em, bounds, new Asking { Walls = works, Canals = works, Roads = roads });

        /// <summary>What works being planned leave out of what stands: themselves, what they join, and what stood with them before an undo.</summary>
        sealed class Asking
        {
            public bool Walls = true, Canals = true, Roads = true;

            /// <summary>The wall or canal being reshaped or taken away, 0 for none.</summary>
            public int Work;

            /// <summary>The works' line and how far their earth reaches from it: they may join others there (<see cref="WorksJoins"/>).</summary>
            public float[] Xs, Zs;
            public float ReachM;

            public StoodBefore Before;
        }

        // The brush asks at every step while it is held: the road editor's index of where
        // roads lie is kept in between, so only those near are read, not the whole city's.
        static GroundStanding Near(EntityManager em, float4 bounds, Asking asking) =>
            RoadNetworkEditor.WithSpatialIndex(em, () => Gather(em, bounds, asking), keep: true);

        static GroundStanding Gather(EntityManager em, float4 bounds, Asking asking)
        {
            var standing = new GroundStanding();
            var near = new Gathering { Into = standing, Bounds = bounds };
            AddBuildings(em, near);
            AddTransport(em, near);
            AddAirports(em, near);
            AddLines(em, near);
            AddWaterworks(near, asking);
            AddBelow(em, near);
            if (asking.Roads)
            {
                AddRoads(em, near, asking.Before);
                AddLineBridges(em, near, asking.Before);
            }

            return standing;
        }

        sealed class Gathering
        {
            public GroundStanding Into;
            public float4 Bounds;

            public bool Meets(float4 b, float reach = 0f) =>
                b.z + reach >= Bounds.x && b.x - reach <= Bounds.z && b.w + reach >= Bounds.y && b.y - reach <= Bounds.w;

            public void Add(string reason, in Rect2 r)
            {
                if (!Meets(r.Bounds())) return;
                (float[] xs, float[] zs) = Outline(r);
                Into.AddSite(reason, xs, zs);
            }

            /// <summary>A building on its plot: the building stands in the way of works, and the brush spares all the plot.</summary>
            public void Add(string reason, in Rect2 building, in Rect2 plot)
            {
                float4 a = building.Bounds(), b = plot.Bounds();
                if (!Meets(new float4(math.min(a.xy, b.xy), math.max(a.zw, b.zw)))) return;
                (float[] xs, float[] zs) = Outline(building);
                (float[] plotXs, float[] plotZs) = Outline(plot);
                Into.AddSite(reason, xs, zs, plotXs, plotZs);
            }

            static (float[] xs, float[] zs) Outline(in Rect2 r)
            {
                Span<float2> c = stackalloc float2[4];
                r.Corners(c);
                return (new[] { c[0].x, c[1].x, c[2].x, c[3].x }, new[] { c[0].y, c[1].y, c[2].y, c[3].y });
            }

            /// <param name="refuses">Whether the brush is refused there too, instead of working around it.</param>
            public void AddLine(string reason, float[] xs, float[] zs, float halfWidth, bool refuses = false)
            {
                if (xs == null || zs == null || xs.Length == 0) return;
                var b = new float4(xs[0], zs[0], xs[0], zs[0]);
                for (int k = 1; k < math.min(xs.Length, zs.Length); k++)
                {
                    b.xy = math.min(b.xy, new float2(xs[k], zs[k]));
                    b.zw = math.max(b.zw, new float2(xs[k], zs[k]));
                }

                if (Meets(b, halfWidth)) Into.AddLine(reason, xs, zs, halfWidth, refuses);
            }
        }

        // ------------------------------------------------------------------ on the ground

        static void AddBuildings(EntityManager em, Gathering near)
        {
            using (EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<Building>()))
            using (NativeArray<Building> all = q.ToComponentDataArray<Building>(Allocator.Temp))
            {
                foreach (Building b in all)
                {
                    if (math.all(b.Plot.HalfSize > 0f)) near.Add(BuildingThere, b.Footprint, b.Plot);
                    else near.Add(BuildingThere, b.Footprint);
                }
            }

            foreach (ServiceBuilding b in ServiceBuildings.All(em))
            {
                float3 size = ServiceExtensionSite.SizeOf(b);
                near.Add(BuildingThere, FreightQueries.GroundOf(b.Position, size.xz, b.Yaw));
                for (int w = 1; w <= b.Wings; w++) near.Add(BuildingThere, ServiceGrowth.WingFootprint(size, b.Position, b.Yaw, w));
            }

            using (EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<UtilityFacility>()))
            using (NativeArray<Entity> all = q.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity e in all)
                {
                    if (em.HasBuffer<SolarSiteCorner>(e))
                    {
                        DynamicBuffer<SolarSiteCorner> corners = em.GetBuffer<SolarSiteCorner>(e, true);
                        var xs = new float[corners.Length];
                        var zs = new float[corners.Length];
                        for (int k = 0; k < corners.Length; k++) (xs[k], zs[k]) = (corners[k].Xz.x, corners[k].Xz.y);
                        near.Into.AddSite(UtilityThere, xs, zs);
                        continue;
                    }

                    UtilityFacility f = em.GetComponentData<UtilityFacility>(e);
                    float size = UtilityCatalog.Facility(f.Type.ToString())?.Size ?? 0f;
                    if (size > 0f) near.Add(UtilityThere, new Rect2(f.Position.xz, new float2(math.sin(f.Yaw), math.cos(f.Yaw)), new float2(size, size) * 0.5f));
                }
            }

            // Landmarks and other placed buildings; a prop or a tree stands wherever the ground is, and a structure of decks says its foundations.
            AssetCatalog catalog = AssetCatalog.Current;
            if (catalog == null) return;
            var kinds = new Dictionary<uint, AssetDefinition>();
            using EntityQuery placed = em.CreateEntityQuery(ComponentType.ReadOnly<PlacedAsset>());
            using NativeArray<PlacedAsset> assets = placed.ToComponentDataArray<PlacedAsset>(Allocator.Temp);
            foreach (PlacedAsset a in assets)
            {
                if (!kinds.TryGetValue(a.AssetKey, out AssetDefinition d))
                {
                    d = catalog.Find(a.AssetKey)?.Definition;
                    kinds[a.AssetKey] = d = d != null && FreightZones.IsBuilding(d) && d.Decks.Count == 0 && d.Clearance == null && d.WidthMetres > 0 && d.DepthMetres > 0 ? d : null;
                }

                if (d != null) near.Add(BuildingThere, FreightQueries.GroundOf(a.Position, new float2((float)d.WidthMetres, (float)d.DepthMetres), a.Yaw));
            }
        }

        static void AddTransport(EntityManager em, Gathering near)
        {
            HashSet<Entity> converted = YardConversion.ConvertedFacilities(em); // its parts are sites themselves
            foreach ((Entity e, TransportFacility f) in TransportEditor.Facilities(em))
            {
                TransportFacilityType type = TransportCatalog.Type(f.Type.ToString());
                if (type == null || type.IsUnderground || type.IsUndergroundStation || converted.Contains(e)) continue; // below: the underground index has it
                near.Add(StopThere, f.Footprint(type));
            }

            using (EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<StationPart>()))
            using (NativeArray<StationPart> all = q.ToComponentDataArray<StationPart>(Allocator.Temp))
            {
                foreach (StationPart p in all)
                {
                    if (FreightZones.StandsAsBuilding(p)) near.Add(StopThere, FreightZones.GroundOf(p));
                }
            }

            var ground = new List<Rect2>();
            void Goods<T>() where T : unmanaged, IComponentData
            {
                using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<T>());
                using NativeArray<Entity> all = q.ToEntityArray(Allocator.Temp);
                foreach (Entity e in all)
                {
                    if (!FreightQueries.MayReach(em, e, near.Bounds, 0f)) continue;
                    ground.Clear();
                    FreightQueries.Footprint(em, e, ground);
                    foreach (Rect2 r in ground) near.Add(GoodsThere, r);
                }
            }

            Goods<LoadingPlace>();
            Goods<FreightStorage>();
            Goods<TerminalPart>();

            using (EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<StationEntrance>()))
            using (NativeArray<Entity> stations = q.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity e in stations)
                {
                    foreach (StationEntrance s in em.GetBuffer<StationEntrance>(e, true)) near.Add(StopThere, UndergroundStationEditor.EntranceFootprint(s.Position.xz, s.Yaw));
                }
            }
        }

        static void AddAirports(EntityManager em, Gathering near)
        {
            foreach (Airport a in AirportEditor.Book(em).All)
            {
                if (a.IsLegacy) near.Add(AirportThere, AirportEditor.Footprint(a.WholeLayout));
                else AddParts(near, a.Plan);
            }

            HeliShuttleSystem heliports = HeliShuttleSystem.Of(em.World);
            if (heliports != null)
            {
                foreach (Heliport h in heliports.Heliports.All) AddParts(near, h.Plan);
            }

            SeaplaneSystem seaplanes = SeaplaneSystem.Of(em.World);
            if (seaplanes != null)
            {
                foreach (SeaplaneBase b in seaplanes.Book.Bases)
                {
                    foreach (AirportPart p in b.Plan.Parts)
                    {
                        if (!SeaplanePartCatalog.IsWaterPart(p.Kind) && p.Points.Count > 0) near.Add(AirportThere, AirportEditor.FootprintOf(p));
                    }
                }
            }

            foreach ((Entity _, AirTourSite site) in AirTourEditor.Sites(em))
            {
                if (AirTourCatalog.Type(site.TypeId) is AirTourType type) near.Add(AirportThere, AirTourEditor.Footprint(type, site.Position, site.Heading));
            }
        }

        /// <summary>An airport's paving and buildings: aircraft need its ground as even as it was laid.</summary>
        static void AddParts(Gathering near, AirportPlan plan)
        {
            if (plan == null) return;
            foreach (AirportPart p in plan.Parts)
            {
                bool paved = p.Kind == AirportPartKind.Runway || p.Kind == AirportPartKind.Taxiway;
                if (p.Points.Count > 1 && (paved || p.Kind == AirportPartKind.Apron))
                {
                    var xs = new float[p.Points.Count];
                    var zs = new float[p.Points.Count];
                    for (int k = 0; k < xs.Length; k++) (xs[k], zs[k]) = p.Points[k];
                    if (paved) near.AddLine(AirportThere, xs, zs, AirportPartCatalog.PavedWidthOf(p) * 0.5f);
                    else near.Into.AddSite(AirportThere, xs, zs);
                }
                else if (p.Points.Count == 1 && p.Kind != AirportPartKind.RailHub && p.Kind != AirportPartKind.Windsock && p.Kind != AirportPartKind.HeliApproach)
                {
                    near.Add(AirportThere, AirportEditor.FootprintOf(p));
                }
            }
        }

        // The masts and buildings of cable cars, monorails, funiculars, lifts, malls, ferries and ski runs.
        static void AddLines(EntityManager em, Gathering near)
        {
            foreach ((Entity e, CableCarLine line) in RopewayEditor.Lines(em))
            {
                RopewayType type = RopewayCatalog.Type(line.TypeId);
                if (type == null) continue;
                List<RopewaySupport> supports = RopewayEditor.Supports(em, e);
                for (int i = 0; i < supports.Count; i++)
                {
                    near.Add(LineThere, supports[i].Building
                        ? RopewayEditor.BuildingFootprint(type, supports, i)
                        : new Rect2(new float2(supports[i].X, supports[i].Z), new float2(0f, 1f), new float2(2f, 2f)));
                }
            }

            foreach ((Entity e, MonorailDepot _) in MonorailDepotEditor.Depots(em))
            {
                if (MonorailDepotEditor.Built(em, e) is MonorailDepotLayout depot) near.Add(StopThere, MonorailDepotEditor.YardRect(depot));
            }

            foreach ((Entity _, UndergroundMall mall) in UndergroundMallEditor.Malls(em))
            {
                if (!(UndergroundMalls.Type(mall.Type.ToString()) is MallType type)) continue;
                foreach (Rect2 pavilion in UndergroundMallEditor.Pavilions(type, mall)) near.Add(BuildingThere, pavilion);
            }

            foreach ((Entity _, StreetLift lift) in StreetLiftEditor.Lifts(em))
            {
                if (StreetLifts.Type(lift.Type.ToString()) is StreetLiftType type) near.Add(LineThere, StreetLiftEditor.TowerGround(type, lift.Bottom, lift.Top));
            }

            foreach ((Entity e, Funicular line) in FunicularLines.All(em))
            {
                if (!(line.TypeInfo is FunicularType type)) continue;
                foreach (Rect2 station in FunicularLines.StationFootprints(type, line.Bottom, line.Top, FunicularLines.Track(em, e, line), out _)) near.Add(LineThere, station);
            }

            foreach ((Entity e, FerryLine line) in FerryEditor.Lines(em))
            {
                FerryType type = FerryCatalog.Type(line.TypeId);
                FerryRoute route = FerryEditor.Route(em, e);
                if (type == null || route.Points.Count < 2) continue;
                List<long> berths = FerryEditor.PierBerths(em, e);
                for (int i = 0; i < route.Piers && i < berths.Count; i++)
                {
                    if (berths[i] == 0) near.Add(LineThere, FerryEditor.Footprint(type, route, i)); // at a berth it is the port's
                }
            }

            foreach ((Entity e, SkiRun run) in SkiRunEditor.Runs(em))
            {
                if (!run.Snowmaking) continue;
                List<float3> points = SkiRunEditor.Points(em, e);
                if (points.Count > 0) near.Add(UtilityThere, SkiRunEditor.PumpHouse(points[points.Count - 1]));
            }
        }

        static void AddWaterworks(Gathering near, Asking asking)
        {
            DamWorks dams = DamSession.Current;
            if (dams != null)
            {
                foreach (Dam d in dams.Dams) near.AddLine(DamThere, d.Xs, d.Zs, 3f, refuses: true);
            }

            Waterworks built = WaterworksSession.Current;
            if (built == null) return;
            bool Asked(int id) => id != asking.Work && !(id < asking.Before?.NextWork);
            void Add(string reason, float[] xs, float[] zs, float half)
            {
                if (asking.Xs == null) near.AddLine(reason, xs, zs, half, refuses: true);
                else foreach ((float[] px, float[] pz) in WorksJoins.Apart(xs, zs, half, asking.Xs, asking.Zs, asking.ReachM)) near.AddLine(reason, px, pz, half);
            }

            if (asking.Walls)
            {
                foreach (WaterWall w in built.Walls)
                {
                    if (Asked(w.Id)) Add(WallThere, w.Xs, w.Zs, w.Kind == WallKind.Levee ? LeveeHalfWidth(w.MaxHeightM) : 0.5f);
                }
            }

            if (!asking.Canals) return;
            foreach (WaterCanal c in built.Canals)
            {
                if (Asked(c.Id)) Add(CanalThere, c.Xs, c.Zs, HalfWidth(c.Widths, c.MinWidthM));
            }
        }

        /// <summary>Half a levee's foot at its highest, metres: its crest and both slopes.</summary>
        static float LeveeHalfWidth(float heightM) => WaterworksDesign.LeveeCrestWidthM * 0.5f + WaterworksDesign.LeveeSlope * math.max(0f, heightM);

        /// <summary>Half a canal's width at its widest, metres.</summary>
        static float HalfWidth(float[] widths, float least)
        {
            float most = least;
            if (widths != null)
            {
                foreach (float w in widths) most = math.max(most, w);
            }

            return most * 0.5f;
        }

        // ------------------------------------------------------------------ below the ground

        /// <summary>How far from its road's bounds what a road has below the ground can lie, metres, as the road editor has it.</summary>
        const float BelowReachM = 300f;

        static void AddBelow(EntityManager em, Gathering near)
        {
            // Everything there is, also where new works may be exempt (god mode, the editor, a map being imported).
            using (PlacedUnderground.Shown())
            {
                foreach (UndergroundVolume v in UndergroundIndex.CollectNear(em, near.Bounds, BelowReachM, ClashCheck.AllKinds & ~ClashCheck.Mask(UndergroundKind.UtilityLine)))
                {
                    if (v.Kind == UndergroundKind.UtilityLine) continue; // pipes and cables follow the ground, as their poles do
                    if (near.Meets(new float4(math.min(v.A.X, v.B.X), math.min(v.A.Z, v.B.Z), math.max(v.A.X, v.B.X), math.max(v.A.Z, v.B.Z)), v.HalfWidth)) near.Into.AddBelow(v, WhyBelow(v.Owner));
                }
            }
        }

        static string WhyBelow(UndergroundOwner owner)
        {
            if (AssetUnderground.IsLandmark(owner)) return LandmarkBelow;
            if (BridgeUnderground.IsMonorail(owner)) return MonorailBelow;
            if (AssetUnderground.IsBridge(owner)) return BridgeBelow;
            return owner.Kind switch
            {
                UndergroundKind.Foundation => CellarBelow,
                UndergroundKind.CarPark => CarParkBelow,
                UndergroundKind.Tunnel => TunnelBelow,
                UndergroundKind.Station => StationBelow,
                UndergroundKind.Gallery => GalleryBelow,
                _ => SomethingBelow,
            };
        }

        // ------------------------------------------------------------------ roads and tracks

        static void AddRoads(EntityManager em, Gathering near, StoodBefore before)
        {
            TerrainMap map = MapSession.Current;
            if (map == null) return;
            var segments = new List<Entity>();
            var held = new HashSet<Entity>(); // nodes where a bridge or a tunnel begins
            RoadNetworkEditor.NearSegments(em, near.Bounds + new float4(-WidestM, -WidestM, WidestM, WidestM), segments); // under the index of Near
            segments.RemoveAll(e => !near.Meets(em.GetComponentData<RoadSegment>(e).Curve.BoundsXZ(), WidestM));
            if (segments.Count == 0) return;
            segments.Sort((a, b) => RoadNetworkEditor.CompareOrder(em, a, b));
            var roads = new List<(RoadSegment s, RoadOnGround road)>();
            foreach (Entity e in segments)
            {
                RoadSegment s = em.GetComponentData<RoadSegment>(e);
                RoadOnGround road = RoadOf(em, map, e, s, out bool apart);
                roads.Add((s, road));
                if (!apart) continue;
                road.Fixed = true;
                held.Add(s.Start);
                held.Add(s.End);
            }

            var platforms = new HashSet<Entity>();
            foreach (Entity p in StationQueries.Platforms(em)) platforms.Add(em.GetComponentData<Platform>(p).Segment);
            foreach ((RoadSegment s, RoadOnGround road) in roads)
            {
                road.Stood = PersistentIds.Of(em, (Entity)road.Owner) is ulong id && id != 0 && id < before?.NextRoad;
                road.Fixed |= held.Contains(s.Start) || held.Contains(s.End) || platforms.Contains((Entity)road.Owner);
                near.Into.AddRoad(road);
            }
        }

        /// <summary>The bridges of canals, funiculars and monorails (#1765): the ground may not rise into their girders and arches either.</summary>
        static void AddLineBridges(EntityManager em, Gathering near, StoodBefore before)
        {
            if (MapSession.Current == null) return;
            foreach (OtherLinePart p in OtherLines.BridgesNear(em, near.Bounds, before?.NextRoad ?? 0))
            {
                near.Into.AddDeck(new System.Numerics.Vector3(p.A.x, p.A.y - p.Below, p.A.z), new System.Numerics.Vector3(p.B.x, p.B.y - p.Below, p.B.z), p.Half);
            }
        }

        /// <param name="apart">Whether it leaves the ground anywhere: over a bridge or into a tunnel.</param>
        static RoadOnGround RoadOf(EntityManager em, TerrainMap map, Entity e, in RoadSegment s, out bool apart)
        {
            CrossSection section = SegmentCrossSection.Read(em, e);
            int last = math.clamp((int)math.ceil(s.Length / RoadStepM), 2, 2000);
            var road = new RoadOnGround
            {
                Xs = new float[last + 1], Zs = new float[last + 1], Ys = new float[last + 1], Ts = new float[last + 1], Beds = new RoadOnGround.Bed[last + 1],
                HalfWidth = section.HalfWidth, MaxGrade = MaxGrade(section), EvenGrade = s.Vertical != RoadVerticalMode.FollowTerrain, Owner = e,
            };
            bool deck = em.HasComponent<LandmarkDeck>(e), spans = BridgeOperations.IsBridged(em, e);
            // A viaduct that came nearer to the ground than this would be an embankment.
            if (!deck && !spans && s.Vertical.Elevates()) road.ClearM = RoadEngineering.ViaductFrom + 0.05f;
            DynamicBuffer<RoadBridgeSpan> kept = KeptBridges.Of(em, e);
            float tunnelFrom = s.Vertical.Tunnels() ? UndergroundTunnels.TunnelFrom(em, e) : 0f;
            apart = false;
            for (int k = 0; k <= last; k++)
            {
                float t = k / (float)last;
                float3 p = s.Curve.Position(t);
                float ground = map.HeightAt(p.xz);
                RoadOnGround.Bed bed = deck || KeptBridges.OnStructure(em, e, s, t, ground) || spans && BridgeOperations.OnSpan(em, e, t) ? RoadOnGround.Bed.Deck
                    : s.InTunnelAt(t, ground, tunnelFrom) ? RoadOnGround.Bed.Below : RoadOnGround.Bed.Ground;
                apart |= bed != RoadOnGround.Bed.Ground;
                if (spans && bed == RoadOnGround.Bed.Deck) road.ClearM = math.max(road.ClearM, KeptBridges.DepthAt(kept, s.Length, t, Core.Roads.Bridges.BridgeRules.Current)); // its own girders and arches (#1765)
                road.Xs[k] = p.x;
                road.Zs[k] = p.z;
                road.Ts[k] = t;
                road.Beds[k] = bed;
                road.Ys[k] = road.EvenGrade || bed != RoadOnGround.Bed.Ground ? p.y : ground;
            }

            return road;
        }

        /// <summary>The steepest a road or track of its type is built at, as the road tools have it.</summary>
        static float MaxGrade(CrossSection section) => RailSections.RailOf(section) is RailCrossSection rail
            ? RailRules.Current.MaxGradeOf(rail)
            : section.IsStairs ? OpenSquare.Core.Roads.StairRules.MaxGrade
            : RoadEngineering.MaxGrade(section.Class, section.Link);
    }
}
