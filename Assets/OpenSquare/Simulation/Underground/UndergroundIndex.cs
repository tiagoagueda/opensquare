using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transport;
using OpenSquare.Core.Underground;
using OpenSquare.Core.Utilities;
using OpenSquare.Core.Zoning;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Transport;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Vector2 = System.Numerics.Vector2;
using Vector3 = System.Numerics.Vector3;

namespace OpenSquare.Simulation.Underground
{
    /// <summary>
    /// Everything below ground in the city, as clearance envelopes at true
    /// scale: utility lines under roads and on their own, building basements
    /// and foundations, underground car parks and tunnels. Built on demand
    /// from the entities (nothing here is saved); the underground view draws
    /// it and the tools check new works against it. Main thread only.
    /// </summary>
    public static class UndergroundIndex
    {
        /// <summary>Raft and blinding under the lowest basement, metres.</summary>
        public const float FoundationRaft = 0.5f;

        /// <summary>Road modules are cut into straight pieces about this long, metres.</summary>
        public const float ModulePiece = 10f;

        /// <summary>Adds the volumes of one kind of underground works, in a fixed order (by persistent id, <see cref="InOrder"/>).</summary>
        public delegate void Source(EntityManager em, List<UndergroundVolume> into);

        readonly struct Registered
        {
            public readonly Source Add;
            public readonly uint Kinds;

            public Registered(Source add, uint kinds)
            {
                Add = add;
                Kinds = kinds;
            }
        }

        /// <summary>The sources, run in ordinal key order so every machine lists the volumes the same way.</summary>
        static readonly SortedList<string, Registered> s_Sources = new SortedList<string, Registered>(System.StringComparer.Ordinal);

        static UndergroundIndex()
        {
            // The built-in sources. New underground works (galleries, malls, service lines...) add theirs
            // here or with Register, with a key that puts them where they belong in the order.
            Register("10 road modules", AddRoadModules, UndergroundKind.UtilityLine);
            Register("20 buried lines", AddBuriedLines, UndergroundKind.UtilityLine);
            Register("30 car parks", AddCarParks, UndergroundKind.CarPark);
            Register("40 foundations", AddFoundations, UndergroundKind.Foundation);
            Register("45 placed assets", PlacedUnderground.AddVolumes, UndergroundKind.Foundation);   // #1684
            Register("46 bridge foundations", BuiltBridgeFoundations.AddVolumes, UndergroundKind.Foundation);   // #1686
            Register("47 monorail foundations", MonorailFoundations.AddVolumes, UndergroundKind.Foundation);   // #1716
            Register("48 public services", ServiceUnderground.AddVolumes, UndergroundKind.Foundation);   // #1688
            Register("48 canal bridge foundations", Shipping.CanalBridgeLines.AddFoundations, UndergroundKind.Foundation);   // #1765
            Register("50 road tunnels", UndergroundTunnels.AddVolumes, UndergroundKind.Tunnel);
            Register("55 tunnel works", UndergroundTunnels.AddWorkVolumes, UndergroundKind.Tunnel);
            Register("60 utility galleries", UtilityGalleryEditor.AddVolumes, UndergroundKind.Gallery);
            Register("70 underground malls", UndergroundMallEditor.AddVolumes, UndergroundKind.Station);
            Register("75 underground stations", UndergroundStationEditor.AddVolumes, UndergroundKind.Station);
            Register("76 drawn station boxes", Stations.StationBoxes.AddVolumes, UndergroundKind.Station);   // #1390
            Register("77 tunnel halls", TunnelHallEditor.AddVolumes, UndergroundKind.Station);   // #1679
        }

        /// <summary>
        /// Adds (or, with the same key, replaces) a source of underground volumes:
        /// everything the index collects, the underground view draws and new works
        /// are checked against (<see cref="Judge"/>). <paramref name="kinds"/> are
        /// the kinds it adds, so a check that does not care about them skips it.
        /// Sources run in ordinal order of <paramref name="key"/>.
        /// </summary>
        public static void Register(string key, Source add, params UndergroundKind[] kinds)
        {
            uint mask = 0;
            foreach (UndergroundKind k in kinds)
            {
                mask |= ClashCheck.Mask(k);
            }

            s_Sources[key] = new Registered(add, kinds.Length == 0 ? ClashCheck.AllKinds : mask);
        }

        /// <summary>Removes a source added with <see cref="Register"/>; false when there was none under that key.</summary>
        public static bool Unregister(string key) => s_Sources.Remove(key);

        /// <summary>
        /// Every volume below ground, in a fixed order (roads, lines, car parks,
        /// buildings, placed landmarks and buildings, bridge and monorail foundations, public services, tunnels, then what else is registered; each by persistent id).
        /// <see cref="UndergroundOwner.Id"/> is the owning entity's <see cref="OwnerId"/>,
        /// the same on every machine (#1077); for a line under a road
        /// <see cref="UndergroundOwner.Detail"/> is its <see cref="UtilityKind"/> plus one.
        /// </summary>
        public static List<UndergroundVolume> Collect(EntityManager em, List<UndergroundVolume> into = null) =>
            Collect(em, into, ClashCheck.AllKinds);

        /// <summary>The window a <see cref="CollectNear"/> is running for (min.x, min.z, max.x, max.z), when it is.</summary>
        static bool s_Windowed;
        static float4 s_Window;

        /// <summary>
        /// The volumes of the road sources (road modules, bridge foundations, road tunnels and their works) and of the
        /// buildings that can come within <paramref name="reach"/> metres of <paramref name="bounds"/> (min.x, min.z,
        /// max.x, max.z), the rest as <see cref="Collect(EntityManager, List{UndergroundVolume})"/>
        /// gives them, in the same order (issue #566). Under the road editor's spatial index
        /// (<c>RoadNetworkEditor.WithSpatialIndex</c>) the road sources look only at the segments near
        /// the window instead of at every road; without it they give every road's.
        /// </summary>
        public static List<UndergroundVolume> CollectNear(EntityManager em, float4 bounds, float reach) => CollectNear(em, bounds, reach, ClashCheck.AllKinds);

        /// <summary>The same for the kinds in <paramref name="kinds"/> (a <see cref="ClashCheck.Mask"/> mask) only.</summary>
        public static List<UndergroundVolume> CollectNear(EntityManager em, float4 bounds, float reach, uint kinds)
        {
            s_Window = new float4(bounds.x - reach, bounds.y - reach, bounds.z + reach, bounds.w + reach);
            s_Windowed = true;
            try
            {
                return Collect(em, null, kinds);
            }
            finally
            {
                s_Windowed = false;
            }
        }

        /// <summary>
        /// The road segments a source has to look at, in persistent-id order, when a
        /// <see cref="CollectNear"/> runs under the spatial index; null when it does not
        /// (the source then takes every segment).
        /// </summary>
        internal static List<Entity> WindowSegments(EntityManager em)
        {
            if (!s_Windowed)
            {
                return null;
            }

            var near = new List<Entity>();
            if (!RoadNetworkEditor.NearSegments(em, s_Window, near))
            {
                return null;
            }

            near.Sort((a, b) => RoadNetworkEditor.CompareOrder(em, a, b)); // the same on every machine (#1017)
            return near;
        }

        /// <summary>The volumes of the kinds in <paramref name="kinds"/> (a <see cref="ClashCheck.Mask"/> mask) only, in the same order.</summary>
        public static List<UndergroundVolume> Collect(EntityManager em, List<UndergroundVolume> into, uint kinds)
        {
            into ??= new List<UndergroundVolume>();
            into.Clear();
            foreach (Registered source in s_Sources.Values)
            {
                if ((source.Kinds & kinds) == 0)
                {
                    continue;
                }

                int start = into.Count;
                source.Add(em, into);
                if ((source.Kinds & ~kinds) == 0)
                {
                    continue;
                }

                // A source of several kinds: keep only those asked for.
                int kept = start;
                for (int i = start; i < into.Count; i++)
                {
                    if ((ClashCheck.Mask(into[i].Kind) & kinds) != 0)
                    {
                        into[kept++] = into[i];
                    }
                }

                into.RemoveRange(kept, into.Count - kept);
            }

            return into;
        }

        /// <summary>
        /// Checks new works of kind <paramref name="works"/> against what is
        /// below the city now, by the rules of <see cref="ClashCheck.Action"/>
        /// (only the kinds that matter to them are collected).
        /// </summary>
        public static ClashVerdict Judge(EntityManager em, IReadOnlyList<UndergroundVolume> candidate, UndergroundKind works)
        {
            List<UndergroundVolume> existing = Collect(em, null, ClashCheck.Relevant(works));
            return ClashCheck.Judge(candidate, existing, works);
        }

        /// <summary>
        /// Why works cannot go where <paramref name="owner"/>'s volume is in the way (English, marked for translation):
        /// a placed landmark says so (#1684), a bridge, placed or built (#1686), and a monorail (#1716); a public service building by its name and street (#1688, already translated); everything else by its kind.
        /// </summary>
        public static string BlockedText(UndergroundOwner owner) => ServiceUnderground.BlockedText(owner) ?? (AssetUnderground.IsLandmark(owner)
            ? Translations.Mark("Runs into what a landmark keeps below ground.")
            : BridgeUnderground.IsMonorail(owner)
                ? Translations.Mark("Runs into the foundations of a monorail.")
            : AssetUnderground.IsBridge(owner)
                ? Translations.Mark("Runs into the foundations of a bridge.")
                : BlockedText(owner.Kind));

        /// <summary>Why works cannot go where <paramref name="kind"/> is in the way (English, marked for translation).</summary>
        public static string BlockedText(UndergroundKind kind) => kind switch
        {
            UndergroundKind.Foundation => Translations.Mark("Runs into the basement of a building."),
            UndergroundKind.CarPark => Translations.Mark("Runs into an underground car park."),
            UndergroundKind.Tunnel => Translations.Mark("Runs into another tunnel."),
            UndergroundKind.Station => Translations.Mark("Runs into a station."),
            UndergroundKind.Gallery => Translations.Mark("Runs into a utility gallery."),
            _ => Translations.Mark("Runs into something below ground."),
        };

        /// <summary>
        /// Why a new buried utility line of <paramref name="type"/> from
        /// <paramref name="a"/> to <paramref name="b"/> (where its ends will be)
        /// cannot go there, or null. It may cross other lines; it may not cut
        /// through a tunnel, car park, station, basement or bridge foundation, but
        /// for the one it ends at (#1686: a street's line at the end of a bridge). Overhead lines pass.
        /// </summary>
        public static string CheckBuriedLine(EntityManager em, LineType type, float3 a, float3 b)
        {
            if (type == null || type.Overhead)
            {
                return null;
            }

            var candidate = new List<UndergroundVolume>();
            BuriedLine(new UndergroundOwner(UndergroundKind.UtilityLine, -1, (int)type.Kind + 1), type.Kind, a, b, candidate);
            List<UndergroundVolume> existing = Collect(em, null, ClashCheck.Relevant(UndergroundKind.UtilityLine));
            existing.RemoveAll(v => BridgeUnderground.MeetsAt(v, a.x, a.z) || BridgeUnderground.MeetsAt(v, b.x, b.z));
            ClashVerdict verdict = ClashCheck.Judge(candidate, existing, UndergroundKind.UtilityLine);
            return verdict.Blocked ? BlockedText(verdict.BlockedBy) : null;
        }

        /// <summary>
        /// Checks a new underground car park: what is in the way, and the price
        /// of moving the lines through it (<paramref name="relocateCents"/>).
        /// Returns why it cannot go there, or null.
        /// </summary>
        public static string CheckCarPark(EntityManager em, TransportFacilityType type, float3 position, float2 forward, int levels, out long relocateCents)
        {
            relocateCents = 0;
            if (type == null || !type.IsUnderground)
            {
                return null;
            }

            ClashVerdict verdict = Judge(em, new[] { CarPark(-1, type, position, forward, levels) }, UndergroundKind.CarPark);
            if (verdict.Blocked)
            {
                return BlockedText(verdict.BlockedBy);
            }

            relocateCents = verdict.RelocateCents;
            return null;
        }

        /// <summary>
        /// Whether a building's basement and foundations clear everything below
        /// ground that they may not cut into (tunnels, car parks, stations...;
        /// see <see cref="ClashCheck.Action"/>). <paramref name="blockedBy"/> is
        /// the first thing in the way.
        /// </summary>
        public static bool BasementClear(EntityManager em, in Building b, out UndergroundKind blockedBy)
        {
            ClashVerdict verdict = Judge(em, new[] { Foundation(-1, b) }, UndergroundKind.Foundation);
            blockedBy = verdict.BlockedBy.Kind;
            return !verdict.Blocked;
        }

        static Vector3 V(float3 p) => new Vector3(p.x, p.y, p.z);

        static void AddRoadModules(EntityManager em, List<UndergroundVolume> into)
        {
            List<Entity> segments = WindowSegments(em);
            if (segments != null)
            {
                segments.RemoveAll(e => !em.HasComponent<SegmentUndergroundModule>(e));
            }
            else
            {
                using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<RoadSegment>(), ComponentType.ReadOnly<SegmentUndergroundModule>());
                using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
                segments = InOrder(em, entities);
            }

            foreach (Entity e in segments)
            {
                RoadSegment segment = em.GetComponentData<RoadSegment>(e);
                if (UndergroundTunnels.IsTunnel(em, e))
                {
                    // Lines through a road tunnel run in its own ducts; the tunnel's envelope holds them.
                    continue;
                }

                DynamicBuffer<SegmentUndergroundModule> modules = em.GetBuffer<SegmentUndergroundModule>(e, true);
                int steps = math.max(1, (int)math.ceil(segment.Length / ModulePiece));
                for (int m = 0; m < modules.Length; m++)
                {
                    UndergroundModule module = modules[m].Module;
                    float radius = UndergroundModuleDefaults.Clearance(module.Kind);
                    var owner = new UndergroundOwner(UndergroundKind.UtilityLine, OwnerId(em, e), (int)module.Kind + 1);
                    Bezier3 curve = segment.Curve.Offset(module.Offset);
                    float drop = module.Depth + radius;
                    float3 previous = curve.Position(0f) - new float3(0f, drop, 0f);
                    for (int s = 1; s <= steps; s++)
                    {
                        float3 p = curve.Position(s / (float)steps) - new float3(0f, drop, 0f);
                        // Under a bridge's deck they are not in the ground (#1765).
                        if (!Roads.BridgeOperations.OnSpan(em, e, (s - 0.5f) / steps)) into.Add(UndergroundVolume.Line(owner, V(previous), V(p), radius));
                        previous = p;
                    }
                }
            }
        }

        static void AddBuriedLines(EntityManager em, List<UndergroundVolume> into)
        {
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<UtilityLine>());
            using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
            foreach (Entity e in InOrder(em, entities))
            {
                UtilityLine line = em.GetComponentData<UtilityLine>(e);
                LineType type = UtilityCatalog.Line(line.Type.ToString());
                if (type == null || type.Overhead || !em.Exists(line.A) || !em.Exists(line.B))
                {
                    continue;
                }

                if (em.HasComponent<InGallery>(e))
                {
                    // Laid in a utility gallery: the gallery's envelope holds it.
                    continue;
                }

                float radius = UndergroundModuleDefaults.Clearance(type.Kind);
                float drop = UndergroundModuleDefaults.Depth(type.Kind) + radius;
                var owner = new UndergroundOwner(UndergroundKind.UtilityLine, OwnerId(em, e), (int)type.Kind + 1);
                UtilityPoint pa = em.GetComponentData<UtilityPoint>(line.A);
                UtilityPoint pb = em.GetComponentData<UtilityPoint>(line.B);
                BuriedLine(owner, type.Kind, pa.Position, pb.Position, into);

                // Where an end joins a road's lines of the same kind, the joint to them.
                AddJoint(em, owner, pa, Buried(pa.Position, drop), type.Kind, type.Rating, radius, into);
                AddJoint(em, owner, pb, Buried(pb.Position, drop), type.Kind, type.Rating, radius, into);
            }
        }

        /// <summary>
        /// The envelope of a line of <paramref name="kind"/> buried between two
        /// points: along the ground at its depth, in short straight pieces, so it
        /// never rises out of a dip between its two ends.
        /// </summary>
        public static void BuriedLine(UndergroundOwner owner, UtilityKind kind, float3 a, float3 b, List<UndergroundVolume> into)
        {
            float radius = UndergroundModuleDefaults.Clearance(kind);
            float drop = UndergroundModuleDefaults.Depth(kind) + radius;
            float length = math.distance(a.xz, b.xz);
            int steps = math.max(1, (int)math.ceil(length / ModulePiece));
            float3 previous = Buried(a, drop);
            for (int s = 1; s <= steps; s++)
            {
                float3 p = Buried(math.lerp(a, b, s / (float)steps), drop);
                into.Add(UndergroundVolume.Line(owner, V(previous), V(p), radius));
                previous = p;
            }
        }

        /// <summary><paramref name="drop"/> metres under the ground at p (under p itself without a map).</summary>
        static float3 Buried(float3 p, float drop) =>
            new float3(p.x, (MapSession.HasMap ? MapSession.GroundHeight(p.x, p.z) : p.y) - drop, p.z);

        static void AddJoint(EntityManager em, UndergroundOwner owner, UtilityPoint point, float3 lineEnd, UtilityKind kind, ushort rating,
            float radius, List<UndergroundVolume> into)
        {
            if (point.RoadNode == Entity.Null || !RoadModuleEnd(em, point.RoadNode, kind, rating, lineEnd.xz, out float3 moduleEnd, out float moduleDrop))
            {
                return;
            }

            float3 joined = moduleEnd - new float3(0f, moduleDrop, 0f);
            if (math.distancesq(joined, lineEnd) > 0.01f)
            {
                into.Add(UndergroundVolume.Line(owner, V(lineEnd), V(joined), radius));
            }
        }

        /// <summary>
        /// Where a road's underground line of <paramref name="kind"/> ends at a
        /// junction: of the segments meeting at <paramref name="node"/> that
        /// carry one (the same rating first, for power), the end nearest
        /// <paramref name="near"/>. <paramref name="end"/> is on the road's
        /// surface, beside its centre by the line's offset; the line lies
        /// <paramref name="drop"/> metres below it (to its centre). False when
        /// no road there carries that kind, or it runs in a tunnel's ducts.
        /// </summary>
        public static bool RoadModuleEnd(EntityManager em, Entity node, UtilityKind kind, ushort rating, float2 near,
            out float3 end, out float drop)
        {
            end = default;
            drop = 0f;
            float best = float.MaxValue;
            bool bestSameRating = false;
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<RoadSegment>(), ComponentType.ReadOnly<SegmentUndergroundModule>());
            using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
            ulong bestKey = 0;
            foreach (Entity e in entities)
            {
                RoadSegment segment = em.GetComponentData<RoadSegment>(e);
                if ((segment.Start != node && segment.End != node) || InTunnel(em, e))
                {
                    continue;
                }

                float t = segment.Start == node ? 0f : 1f;
                foreach (SegmentUndergroundModule m in em.GetBuffer<SegmentUndergroundModule>(e, true))
                {
                    if (m.Module.Kind != kind)
                    {
                        continue;
                    }

                    bool sameRating = kind != UtilityKind.Power || m.Module.Rating == rating;
                    float3 p = segment.Curve.Offset(m.Module.Offset).Position(t);
                    float d = math.distancesq(p.xz, near);
                    // As near: the lower persistent id, so every machine joins the same line (#1077).
                    if ((sameRating && !bestSameRating) || (sameRating == bestSameRating
                            && (d < best || (d == best && RoadNetworkEditor.OrderKey(em, e) < bestKey))))
                    {
                        bestKey = RoadNetworkEditor.OrderKey(em, e);
                        best = d;
                        bestSameRating = sameRating;
                        end = p;
                        drop = m.Module.Depth + UndergroundModuleDefaults.Clearance(kind);
                    }
                }
            }

            return best < float.MaxValue;
        }

        static bool InTunnel(EntityManager em, Entity segment) => UndergroundTunnels.IsTunnel(em, segment);

        static void AddCarParks(EntityManager em, List<UndergroundVolume> into)
        {
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<TransportFacility>());
            using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
            foreach (Entity e in InOrder(em, entities))
            {
                TransportFacility f = em.GetComponentData<TransportFacility>(e);
                TransportFacilityType type = TransportCatalog.Type(f.Type.ToString());
                if (type == null || !type.IsUnderground)
                {
                    continue;
                }

                into.Add(CarPark(OwnerId(em, e), type, f.Position, f.Forward, f.Levels));
            }
        }

        /// <summary>The envelope of an underground car park (<paramref name="id"/>: its <see cref="OwnerId"/>; -1 for one being placed).</summary>
        public static UndergroundVolume CarPark(long id, TransportFacilityType type, float3 position, float2 forward, int levels)
        {
            float top = position.y;
            return UndergroundVolume.Box(new UndergroundOwner(UndergroundKind.CarPark, id), position.x, position.z,
                new Vector2(forward.x, forward.y), type.Depth, type.Width, top, top - type.DepthBelowGround(levels));
        }

        static void AddFoundations(EntityManager em, List<UndergroundVolume> into)
        {
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<Building>());
            using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
            if (!s_Windowed)
            {
                foreach (Entity e in InOrder(em, entities)) into.Add(Foundation(OwnerId(em, e), em.GetComponentData<Building>(e)));
                return;
            }

            // Only the buildings near the window, so a whole city's are not put in order for one tunnel's mouth (#1763).
            using NativeArray<Building> buildings = query.ToComponentDataArray<Building>(Allocator.Temp);
            var near = new List<(ulong key, long id, int at)>();
            for (int i = 0; i < entities.Length; i++)
            {
                float4 b = buildings[i].Footprint.Bounds();
                if (b.z >= s_Window.x && b.x <= s_Window.z && b.w >= s_Window.y && b.y <= s_Window.w) near.Add((RoadNetworkEditor.OrderKey(em, entities[i]), OwnerId(em, entities[i]), i));
            }

            near.Sort((x, y) => x.key.CompareTo(y.key));
            foreach ((ulong _, long id, int at) in near) into.Add(Foundation(id, buildings[at]));
        }

        /// <summary>The envelope of a building's basement and foundations (<paramref name="id"/>: its <see cref="OwnerId"/>; -1 for one about to grow).</summary>
        public static UndergroundVolume Foundation(long id, in Building b)
        {
            Rect2 f = b.Footprint;
            return UndergroundVolume.Box(new UndergroundOwner(UndergroundKind.Foundation, id), f.Centre.x, f.Centre.y,
                new Vector2(f.Forward.x, f.Forward.y), f.HalfSize.y * 2f, f.HalfSize.x * 2f,
                b.GroundLevel, b.GroundLevel - b.BasementDepth - FoundationRaft);
        }

        /// <summary>
        /// The id an underground volume's owner goes by (<see cref="UndergroundOwner.Id"/>):
        /// the entity's persistent id, which every machine and every load agree on (#1077).
        /// Entity indices differ between a host that reused freed ones and a player who
        /// joined from a snapshot, so they never name an owner. An entity without a
        /// persistent id (none the editors make) gets a negative id below -1, after
        /// <see cref="RoadNetworkEditor.OrderKey"/>.
        /// </summary>
        public static long OwnerId(EntityManager em, Entity e) => unchecked((long)RoadNetworkEditor.OrderKey(em, e));

        /// <summary>
        /// The entities in persistent-id order (<see cref="RoadNetworkEditor.OrderKey"/>), so
        /// every machine lists the volumes, and finds the first clash, the same way (#1077).
        /// </summary>
        public static List<Entity> InOrder(EntityManager em, NativeArray<Entity> entities)
        {
            var keyed = new List<(ulong key, Entity e)>(entities.Length);
            foreach (Entity e in entities) keyed.Add((RoadNetworkEditor.OrderKey(em, e), e));
            keyed.Sort((a, b) => a.key.CompareTo(b.key));
            var sorted = new List<Entity>(keyed.Count);
            foreach ((ulong key, Entity e) k in keyed) sorted.Add(k.e);
            return sorted;
        }
    }
}
