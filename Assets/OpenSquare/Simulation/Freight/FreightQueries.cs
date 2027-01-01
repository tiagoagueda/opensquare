using System.Collections.Generic;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Traffic;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Zoning;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Stations;
using OpenSquare.Simulation.Transport;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Freight
{
    /// <summary>
    /// What the other systems, the tools and the cards ask about freight terminals (#1363). A city without any pays one
    /// empty query. Lists are in persistent-id order, so every machine has the same.
    /// </summary>
    public static partial class FreightQueries
    {
        /// <summary>Changes with every edit of a terminal, its places, stores, parts and tracks, and with one of the railway that changes its tracks or its way to the line.</summary>
        public static int Version { get; private set; }

        /// <summary>Notes an edit: whoever kept something worked out from the terminals works it out again.</summary>
        internal static void Changed() => Version++;

        public static bool Any(EntityManager em)
        {
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<FreightTerminal>());
            return !q.IsEmptyIgnoreFilter;
        }

        // ---------------------------------------------------------------- lists

        /// <summary>Everything with a component, by persistent id.</summary>
        public static List<Entity> All<T>(EntityManager em) where T : unmanaged, IComponentData
        {
            var list = new List<Entity>();
            using (EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<T>()))
            using (NativeArray<Entity> found = q.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity e in found) list.Add(e);
            }

            list.Sort((a, b) => PersistentIds.Of(em, a).CompareTo(PersistentIds.Of(em, b)));
            return list;
        }

        /// <summary>The loading places beside a segment.</summary>
        public static void PlacesOn(EntityManager em, Entity segment, List<Entity> into)
        {
            into.Clear();
            if (segment == Entity.Null) return;
            foreach (Entity e in All<LoadingPlace>(em))
            {
                LoadingPlace p = em.GetComponentData<LoadingPlace>(e);
                if (p.Segment == segment && p.Host == LoadingHost.Track) into.Add(e);
            }
        }

        /// <summary>
        /// A loading place beside a segment on a side that a platform from <paramref name="from"/> to <paramref name="to"/>
        /// would stand on; null for none. Never a parcel place: that is on a platform itself, which must stay free to change.
        /// </summary>
        public static Entity Overlapping(EntityManager em, Entity segment, int side, float from, float to) =>
            Overlapping(em, segment, side < 0 ? -1 : 1, from, to, Entity.Null);

        /// <summary>The same for a loading place, whose side may be 0 (both), other than <paramref name="except"/>.</summary>
        public static Entity Overlapping(EntityManager em, Entity segment, int side, float from, float to, Entity except)
        {
            var places = new List<Entity>();
            PlacesOn(em, segment, places);
            foreach (Entity e in places)
            {
                LoadingPlace p = em.GetComponentData<LoadingPlace>(e);
                if (e != except && FreightSpans.Clash(side, from, to, p.Side, p.From, p.To)) return e;
            }

            return Entity.Null;
        }

        /// <summary>The parts of a terminal of one sort.</summary>
        public static List<Entity> Of<T>(EntityManager em, Entity terminal) where T : unmanaged, IComponentData
        {
            List<Entity> list = All<T>(em);
            list.RemoveAll(e => TerminalOf(em, e) != terminal);
            return list;
        }

        /// <summary>The terminal a place, a store or a part belongs to.</summary>
        public static Entity TerminalOf(EntityManager em, Entity e) =>
            e == Entity.Null || !em.Exists(e) ? Entity.Null
            : em.HasComponent<LoadingPlace>(e) ? em.GetComponentData<LoadingPlace>(e).Terminal
            : em.HasComponent<FreightStorage>(e) ? em.GetComponentData<FreightStorage>(e).Terminal
            : em.HasComponent<TerminalPart>(e) ? em.GetComponentData<TerminalPart>(e).Terminal
            : em.HasComponent<FreightTerminal>(e) ? e : Entity.Null;

        /// <summary>The terminal with a number, or null.</summary>
        public static Entity TerminalByNumber(EntityManager em, int number)
        {
            foreach (Entity e in All<FreightTerminal>(em))
            {
                if (em.GetComponentData<FreightTerminal>(e).Number == number) return e;
            }

            return Entity.Null;
        }

        /// <summary>A terminal's name as shown, or "Freight terminal {number}" when it has none.</summary>
        public static string NameOf(in FreightTerminal t) =>
            // TRANSLATORS: The name of a railway goods terminal the player has not named. {0} is its number
            t.Name.Length > 0 ? t.Name.ToString() : Translations.T("Freight terminal {0}", t.Number);

        // ---------------------------------------------------------------- where things are

        /// <summary>A rectangle by its centre, its size (along its front, then its depth) and its yaw in degrees.</summary>
        public static Rect2 GroundOf(float2 centre, float2 size, float yaw)
        {
            Core.Terrain.Layers.GreenCover.SinCosDegrees(yaw, out float sin, out float cos); // the wood under it is saved: the same on every machine
            return new Rect2(centre, new float2(sin, cos), size * 0.5f);
        }

        /// <summary>The ground a stretch beside a track covers, in pieces that follow its bends.</summary>
        internal static void Strip(PlatformTrack track, float from, float to, int side, float width, List<Rect2> into)
        {
            if (track == null || !(to > from)) return;
            int pieces = math.clamp((int)math.ceil((to - from) / 10f), 1, 1_000);
            for (int i = 0; i < pieces; i++)
            {
                into.Add(LoadingPlaceChecks.StretchOf(track, track.Arc.TAt(math.lerp(from, to, i / (float)pieces)), track.Arc.TAt(math.lerp(from, to, (i + 1) / (float)pieces)), side, width));
            }
        }

        /// <summary>The ground a place, a store or a part covers.</summary>
        public static void Footprint(EntityManager em, Entity e, List<Rect2> into)
        {
            if (em.HasComponent<LoadingPlace>(e))
            {
                LoadingPlace p = em.GetComponentData<LoadingPlace>(e);
                if (p.Host == LoadingHost.Ground) into.Add(GroundOf(p.Centre, p.Size, p.Yaw));
                else if (p.Host == LoadingHost.Platform) ParcelGround(em, p, into);
                else Strip(StationQueries.Track(em, p.Segment), p.From, p.To, p.Side, p.Width, into);
            }
            else if (em.HasComponent<FreightStorage>(e))
            {
                FreightStorage s = em.GetComponentData<FreightStorage>(e);
                into.Add(GroundOf(s.Centre, s.Size, s.Yaw));
            }
            else if (em.HasComponent<TerminalPart>(e))
            {
                TerminalPart p = em.GetComponentData<TerminalPart>(e);
                into.Add(FreightPartChecks.GateGround(p.Centre, GroundOf(p.Centre, default, p.Yaw).Forward, p.Lanes));
            }
        }

        /// <summary>Whether a part may have ground within some metres of a box (min x, min z, max x, max z): one beside a track far off is told without working its ground out.</summary>
        internal static bool MayReach(EntityManager em, Entity e, float4 box, float within)
        {
            if (!em.HasComponent<LoadingPlace>(e)) return true;
            LoadingPlace p = em.GetComponentData<LoadingPlace>(e);
            if (p.Host == LoadingHost.Ground) return true;
            if (p.Host == LoadingHost.Platform) return ParcelsMayReach(p, box, within);
            if (p.Segment == Entity.Null || !em.Exists(p.Segment) || !em.HasComponent<RoadSegment>(p.Segment)) return false;
            return PlatformGeometry.Gap(box, em.GetComponentData<RoadSegment>(p.Segment).Curve.BoundsXZ()) <= p.Width + 30f + within;
        }

        /// <summary>Whether any part of a terminal stands on a rectangle; a parcel place does not count, the platform it is on does by itself.</summary>
        public static bool PartOn(EntityManager em, in Rect2 footprint)
        {
            Rect2 site = footprint;
            return PartOn(em, site.Bounds(), r => Rect2.Overlap(r, site));
        }

        /// <summary>The same for ground of any shape within <paramref name="box"/> (min x, min z, max x, max z): whether a part's footprint is <paramref name="over"/> it.</summary>
        internal static bool PartOn(EntityManager em, float4 box, System.Func<Rect2, bool> over)
        {
            if (!Any(em)) return false;
            var ground = new List<Rect2>();
            bool On<T>() where T : unmanaged, IComponentData
            {
                using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<T>());
                using NativeArray<Entity> found = q.ToEntityArray(Allocator.Temp);
                foreach (Entity e in found)
                {
                    if (!MayReach(em, e, box, 0f) || IsOnPlatform(em, e)) continue;
                    ground.Clear();
                    Footprint(em, e, ground);
                    foreach (Rect2 r in ground)
                    {
                        if (over(r)) return true;
                    }
                }

                return false;
            }

            return On<LoadingPlace>() || On<FreightStorage>() || On<TerminalPart>();
        }

        /// <summary>The middle of a place, a store or a part, on the ground: what its undo names it by.</summary>
        public static float3 Middle(EntityManager em, Entity e)
        {
            float2 at = float2.zero;
            if (em.HasComponent<LoadingPlace>(e) && em.GetComponentData<LoadingPlace>(e) is var p && p.Host == LoadingHost.Track)
            {
                PlatformTrack track = StationQueries.Track(em, p.Segment);
                if (track == null) return float3.zero;
                float t = track.Arc.TAt((p.From + p.To) * 0.5f);
                at = LoadingPlaceChecks.StretchOf(track, t, t, p.Side, p.Width).Centre;
            }
            else
            {
                var ground = new List<Rect2>(1);
                Footprint(em, e, ground);
                if (ground.Count > 0) at = ground[ground.Count / 2].Centre;
            }

            return new float3(at.x, MapSession.GroundHeight(at.x, at.y), at.y);
        }

        /// <summary>
        /// The place, store or part (<typeparamref name="T"/>) at a point: the one it lies in or nearest to, no further than
        /// <paramref name="reach"/>; of several the one whose middle is nearest.
        /// </summary>
        public static Entity At<T>(EntityManager em, float3 point, float reach) where T : unmanaged, IComponentData
        {
            Entity best = Entity.Null;
            float bestOff = float.PositiveInfinity, bestMiddle = float.PositiveInfinity;
            var ground = new List<Rect2>();
            var box = new float4(point.xz, point.xz);
            foreach (Entity e in All<T>(em))
            {
                if (!MayReach(em, e, box, reach)) continue;
                ground.Clear();
                Footprint(em, e, ground);
                float off = float.PositiveInfinity;
                foreach (Rect2 r in ground) off = math.min(off, HazardZones.Distance(r, point.xz));
                if (off > reach) continue;
                float middle = math.distance(Middle(em, e).xz, point.xz);
                if (off < bestOff || (off == bestOff && middle < bestMiddle))
                {
                    best = e;
                    bestOff = off;
                    bestMiddle = middle;
                }
            }

            return best;
        }

        // ---------------------------------------------------------------- the tracks

        /// <summary>
        /// The tracks with a freight role or a loading place, <paramref name="also"/> those given, and every railway joined
        /// to them that freight trains run on.
        /// </summary>
        /// <param name="roleOf">A role to count a track with instead of its own.</param>
        internal static YardTracks TracksFrom(EntityManager em, IEnumerable<Entity> also = null, IReadOnlyDictionary<Entity, FreightTrackRole> roleOf = null)
        {
            var arcs = new List<YardArc>();
            var seen = new HashSet<Entity>();
            var open = new Stack<Entity>();
            void Visit(Entity e)
            {
                if (e != Entity.Null && em.Exists(e) && em.HasComponent<RoadSegment>(e) && seen.Add(e)) open.Push(e);
            }

            foreach (Entity e in All<FreightTrack>(em)) Visit(e);
            foreach (Entity e in All<LoadingPlace>(em)) Visit(TrackUnder(em, em.GetComponentData<LoadingPlace>(e)));
            if (also != null)
            {
                foreach (Entity e in also) Visit(e);
            }

            while (open.Count > 0)
            {
                Entity e = open.Pop();
                CrossSection section = SegmentCrossSection.Read(em, e);
                if (section.Network == TrackNetwork.Road) continue;
                RoadSegment s = em.GetComponentData<RoadSegment>(e);
                RailCrossSection rail = RailSections.RailOf(section);
                FreightTrackRole role = RoleOf(em, e);
                if (roleOf != null && roleOf.TryGetValue(e, out FreightTrackRole given)) role = given;
                var arc = new YardArc
                {
                    Segment = (long)PersistentIds.Of(em, e), Start = (long)PersistentIds.Of(em, s.Start), End = (long)PersistentIds.Of(em, s.End), Role = role,
                    Freight = rail != null && (rail.Kind == RailKind.Heavy || rail.Kind == RailKind.Commuter), Metres = s.Length,
                };
                arcs.Add(arc);
                if (!arc.Freight && role == FreightTrackRole.None) continue;
                foreach (NodeSegment n in em.GetBuffer<NodeSegment>(s.Start, true)) Visit(n.Segment);
                foreach (NodeSegment n in em.GetBuffer<NodeSegment>(s.End, true)) Visit(n.Segment);
            }

            return new YardTracks(arcs);
        }

        /// <summary>A track's freight role; None for ordinary track.</summary>
        public static FreightTrackRole RoleOf(EntityManager em, Entity segment) =>
            segment != Entity.Null && em.Exists(segment) && em.HasComponent<FreightTrack>(segment) ? em.GetComponentData<FreightTrack>(segment).Role : FreightTrackRole.None;

        /// <summary>Loading tracks joined to a segment by track with roles, the segment itself counted as one.</summary>
        internal static int LoadingTracksWith(EntityManager em, Entity segment)
        {
            YardTracks all = TracksFrom(em, null, new Dictionary<Entity, FreightTrackRole> { { segment, FreightTrackRole.Loading } });
            long id = (long)PersistentIds.Of(em, segment);
            if (!all.TracksOf(new[] { (id, 1) }).TryGetValue(1, out List<long> own)) return 1;
            var arcs = new List<YardArc>();
            foreach (long s in own)
            {
                if (all.TryArc(s, out YardArc arc)) arcs.Add(arc);
            }

            return math.max(1, new YardTracks(arcs).Tracks(FreightTrackRole.Loading));
        }

        // ---------------------------------------------------------------- terminals as data

        /// <summary>Every terminal as the economy and the trains know it, by key.</summary>
        /// <param name="roleOf">Roles to read tracks with instead of their own, for a tool that would give them.</param>
        public static void Models(EntityManager em, List<TerminalModel> into, IReadOnlyDictionary<Entity, FreightTrackRole> roleOf = null)
        {
            into.Clear();
            if (!Any(em)) return;
            foreach ((Entity _, TerminalModel m) in ModelsOf(em, roleOf)) into.Add(m);
            into.Sort((a, b) => a.Key.CompareTo(b.Key));
        }

        public static bool TryModel(EntityManager em, Entity terminal, out TerminalModel model)
        {
            model = null;
            if (terminal == Entity.Null || !em.Exists(terminal) || !em.HasComponent<FreightTerminal>(terminal)) return false;
            foreach ((Entity e, TerminalModel m) in ModelsOf(em))
            {
                if (e == terminal) model = m;
            }

            return model != null;
        }

        internal static List<(Entity terminal, TerminalModel model)> ModelsOf(EntityManager em, IReadOnlyDictionary<Entity, FreightTrackRole> roleOf = null)
        {
            FreightPlaceRules rules = FreightPlaceRules.Current;
            IReadOnlyList<GoodDef> goods = EconomySession.Catalog?.Goods;
            var models = new List<(Entity, TerminalModel)>();
            var of = new Dictionary<Entity, TerminalModel>();
            foreach (Entity e in All<FreightTerminal>(em))
            {
                FreightTerminal t = em.GetComponentData<FreightTerminal>(e);
                long facility = (long)PersistentIds.Of(em, t.Facility);
                var m = new TerminalModel
                {
                    // A converted yard keeps the key its goods and trains know it by.
                    Key = facility != 0 ? facility : (long)PersistentIds.Of(em, e), Number = t.Number, Gate = new MapPoint(t.GateX, t.GateZ), Facility = facility, Firm = t.FirmBuilding,
                    Connection = t.Connection, LegacyAccess = t.LegacyAccess != 0,
                    Yard = t.Yard != 0, Sorts = t.Sorts != 0,
                };
                of[e] = m;
                models.Add((e, m));
            }

            var beside = new List<(long segment, int terminal)>();
            var placed = new HashSet<(long, int)>();
            var ramps = new HashSet<(long, int)>();
            var boxes = new List<(TerminalModel model, LoadingPlaceKind kind, float2 at)>();
            var stops = new List<(TerminalModel model, Entity segment, long id, bool ramp, float middle)>();
            var segments = new Dictionary<long, Entity>();
            var parcels = new List<(TerminalModel model, ParcelStretch on)>();
            foreach (Entity e in All<LoadingPlace>(em))
            {
                LoadingPlace p = em.GetComponentData<LoadingPlace>(e);
                if (!of.TryGetValue(p.Terminal, out TerminalModel m)) continue;
                float3 at = Middle(em, e);
                bool onPlatform = p.Host == LoadingHost.Platform;
                ParcelStretch on = onPlatform ? ParcelsOn(em, p) : default;
                float length = p.Host == LoadingHost.Ground ? p.Size.x : onPlatform ? on.Length + 0.05f : p.To - p.From;
                m.Places.Add(new TerminalPlace
                {
                    Id = (long)PersistentIds.Of(em, e), Kind = p.Kind, Flags = p.Flags, Product = p.Product, X = at.x, Z = at.z,
                    Positions = on.Closed != null ? 0 : p.Positions > 0 ? p.Positions : rules.Of(p.Kind)?.Positions(length) ?? 1,
                });
                m.Parcels |= p.Kind == LoadingPlaceKind.ParcelPlatform;
                if (onPlatform) parcels.Add((m, on));
                if (LoadingPlaceKinds.IsContainer(p.Kind)) boxes.Add((m, p.Kind, at.xz));
                if (p.Host != LoadingHost.Track || p.Segment == Entity.Null) continue;
                long segment = (long)PersistentIds.Of(em, p.Segment);
                segments[segment] = p.Segment;
                beside.Add((segment, m.Number));
                bool ramp = p.Kind == LoadingPlaceKind.RollingRoadRamp;
                if (LoadingPlaceKinds.WorksTrains(p.Kind)) placed.Add((segment, m.Number));
                else if (ramp) ramps.Add((segment, m.Number));
                else continue;
                stops.Add((m, p.Segment, segment, ramp, (p.From + p.To) * 0.5f));
            }

            foreach (Entity e in All<FreightStorage>(em))
            {
                FreightStorage s = em.GetComponentData<FreightStorage>(e);
                if (!of.TryGetValue(s.Terminal, out TerminalModel m)) continue;
                float area = s.Size.x * s.Size.y;
                LoadingPlaceKind served = LoadingPlaceKind.None;
                float nearest = float.PositiveInfinity;
                foreach ((TerminalModel model, LoadingPlaceKind kind, float2 at) in boxes)
                {
                    float d = math.distance(at, s.Centre);
                    if (model != m || d >= nearest) continue;
                    nearest = d;
                    served = kind;
                }

                m.Stores.Add(new TerminalStore
                {
                    Id = (long)PersistentIds.Of(em, e), Kind = s.Kind, Flags = s.Flags, Product = s.Product, Classes = rules.ClassesOf(s.Kind, s.Flags, s.Product, goods),
                    CapKg = s.CapTonnes > 0 ? s.CapTonnes * 1_000L : rules.StorageKg(s.Kind, area, s.Step, served, s.Product),
                    Bays = s.Kind == FreightStorageKind.LorryPark ? rules.LorryBays(area) : 0,
                });
            }

            foreach (Entity e in All<TerminalPart>(em))
            {
                TerminalPart p = em.GetComponentData<TerminalPart>(e);
                if (p.Kind == TerminalPartKind.Gate && of.TryGetValue(p.Terminal, out TerminalModel m)) m.GateLanes += math.max(1, (int)p.Lanes);
            }

            foreach (Entity e in All<FreightTrack>(em)) segments[(long)PersistentIds.Of(em, e)] = e;
            if (roleOf != null)
            {
                foreach (Entity e in roleOf.Keys) segments[(long)PersistentIds.Of(em, e)] = e;
            }

            YardTracks tracks = TracksFrom(em, roleOf?.Keys, roleOf);
            var sidings = new HashSet<int>();
            foreach ((Entity _, TerminalModel m) in models)
            {
                if (m.Firm != 0) sidings.Add(m.Number);
            }

            Dictionary<int, List<long>> own = OwnTracks(em, tracks, beside, sidings);   // a sorting yard's too: FreightQueries.Yards.cs
            var ends = new List<long>();
            foreach ((long id, float _, float _) in TransportEditor.MapEdgeEnds(em, TrackNetwork.Rail)) ends.Add(id);
            HashSet<long> reached = tracks.Reached(ends);
            PutParcels(em, parcels, reached);
            // Trains stop at the first place whose track they can reach, at a ramp only where there is no place for goods; on the track itself, for
            // the middle of the pad may be as near to the next one. The places are in id order.
            for (int pass = 0; pass < 4; pass++)
            {
                bool joined = pass < 2, atRamp = pass % 2 == 1;
                foreach ((TerminalModel model, Entity segment, long id, bool ramp, float middle) in stops)
                {
                    if (model.HasStop || ramp != atRamp || reached.Contains(id) != joined || (ramp && model.HasGoodsPlaces)) continue;
                    PlatformTrack track = StationQueries.Track(em, segment);
                    if (track != null) PutStop(model, track.Curve.Position(track.Arc.TAt(middle)).xz);
                }
            }

            RampStops(em, stops, reached);   // the rolling road's: FreightQueries.RollingRoad.cs
            Dictionary<(long, int), TrackPlaces> worked = PlacesByTrack(em);   // where trains stand: FreightQueries.Stands.cs
            List<(int terminal, long node)> busy = BusyNodes(em, tracks, beside, ends);

            foreach ((Entity _, TerminalModel m) in models)
            {
                if (!own.TryGetValue(m.Number, out List<long> list)) continue;
                foreach (long id in list)
                {
                    if (!tracks.TryArc(id, out YardArc arc) || !segments.TryGetValue(id, out Entity segment)) continue;
                    var track = new TerminalTrack
                    {
                        Segment = id, Role = arc.Role, Length = em.GetComponentData<RoadSegment>(segment).Length, HasPlace = placed.Contains((id, m.Number)), HasRamp = ramps.Contains((id, m.Number)),
                        Track = tracks.TrackOf(id), Start = arc.Start, End = arc.End,
                    };
                    if (worked.TryGetValue((id, m.Number), out TrackPlaces places)) places.Put(em, segment, ref track);
                    track.OnLine = (track.HasPlace || track.HasRamp) && tracks.CutsLine(id, BusyFor(busy, m.Number));
                    m.Tracks.Add(track);
                    m.Connected |= track.HasPlace && reached.Contains(id);
                    m.ArrivalsConnected |= arc.Role == FreightTrackRole.Arrival && reached.Contains(id);
                    m.RampConnected |= track.HasRamp && reached.Contains(id);
                }

                // A ready-made terminal's price has no connection in it: it opens when one is bought.
                m.NeedsConnection = m.Connection == YardConnection.None && !m.Parcels;
            }

            foreach ((Entity e, TerminalModel m) in models)
            {
                // Until tracks of its own reach the line, a converted yard's trains come in where the yard's did.
                if (!m.LegacyAccess || m.Connected) continue;
                Entity facility = em.GetComponentData<FreightTerminal>(e).Facility;
                if (facility != Entity.Null && em.Exists(facility) && em.HasComponent<TransportFacility>(facility)) PutStop(m, OldStop(em, em.GetComponentData<TransportFacility>(facility).Position.xz, ends));
            }

            FirmsOf(em, models);
            return models;
        }

        static void PutStop(TerminalModel m, float2 at)
        {
            m.HasStop = true;
            m.StopX = FreightSpans.Round(at.x);
            m.StopZ = FreightSpans.Round(at.y);
        }

        /// <summary>
        /// Where the trains of a converted yard stop while they still come in as before: on the line nearest its middle, in the
        /// reach the yard's stop had, never on yard track, for its own new sidings lie nearer than the line and lead nowhere
        /// yet. The middle itself when there is no line.
        /// </summary>
        static float2 OldStop(EntityManager em, float2 middle, List<long> ends)
        {
            var near = new List<(float off, long id, Entity segment, float2 at)>();
            using (EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<RoadSegment>()))
            using (NativeArray<Entity> all = q.ToEntityArray(Allocator.Temp))
            {
                var box = new float4(middle, middle);
                foreach (Entity s in all)
                {
                    Bezier3 curve = em.GetComponentData<RoadSegment>(s).Curve;
                    if (PlatformGeometry.Gap(box, curve.BoundsXZ()) > BusService.StopReach || RoleOf(em, s) != FreightTrackRole.None) continue;
                    CrossSection section = SegmentCrossSection.Read(em, s);
                    RailCrossSection rail = section.Network == TrackNetwork.Road ? null : RailSections.RailOf(section);
                    if (rail == null || (rail.Kind != RailKind.Heavy && rail.Kind != RailKind.Commuter)) continue;
                    float2 at = curve.Position(curve.ClosestT(new float3(middle.x, 0f, middle.y))).xz;
                    float off = math.distance(at, middle);
                    if (off <= BusService.StopReach) near.Add((off, (long)PersistentIds.Of(em, s), s, at));
                }
            }

            if (near.Count == 0) return middle;
            near.Sort((a, b) => a.off != b.off ? a.off.CompareTo(b.off) : a.id.CompareTo(b.id));
            HashSet<long> reached = TracksFrom(em, near.ConvertAll(n => n.segment)).Reached(ends);
            foreach ((float off, long id, Entity segment, float2 at) in near)
            {
                if (reached.Contains(id)) return at;
            }

            return near[0].at;
        }

        // ---------------------------------------------------------------- noise

        const float NoiseHeight = 2f;

        /// <summary>The noise of the cranes, the shunting and the loading, for the noise map: a line for each terminal, through its longest place, as loud as all of it (<see cref="TerminalBudget.NoiseDb"/>).</summary>
        public static void AddNoise(EntityManager em, List<NoiseLine> into)
        {
            if (!Any(em)) return;
            FreightPartCosts costs = FreightPartCosts.Current;
            var ground = new List<Rect2>();
            foreach ((Entity terminal, TerminalModel model) in ModelsOf(em))
            {
                float longest = 0f;
                float2 a = default, b = default;
                void Along(Entity e)
                {
                    ground.Clear();
                    Footprint(em, e, ground);
                    if (ground.Count == 0) return;
                    Rect2 first = ground[0], last = ground[ground.Count - 1];
                    // Beside a track a piece's length is its depth; on the ground it is its front.
                    bool strip = em.HasComponent<LoadingPlace>(e) && em.GetComponentData<LoadingPlace>(e).Host != LoadingHost.Ground;
                    float2 p = strip ? first.Centre - first.Forward * first.HalfSize.y : first.Centre - first.Right * first.HalfSize.x;
                    float2 q = strip ? last.Centre + last.Forward * last.HalfSize.y : last.Centre + last.Right * last.HalfSize.x;
                    float length = math.distance(p, q);
                    if (length <= longest) return;
                    longest = length;
                    a = p;
                    b = q;
                }

                foreach (Entity e in Of<LoadingPlace>(em, terminal)) Along(e);
                foreach (Entity e in Of<FreightStorage>(em, terminal)) Along(e);
                if (longest <= 0f && model.IsYard) longest = AlongYard(em, model, out a, out b);
                float power = TerminalBudget.NoiseDb(model, costs);
                if (power <= 0f || longest <= 0f) continue;
                into.Add(new NoiseLine(a.x, MapSession.GroundHeight(a.x, a.y) + NoiseHeight, a.y, b.x, MapSession.GroundHeight(b.x, b.y) + NoiseHeight, b.y, power - 10f * math.log10(math.max(1f, longest))));
            }
        }
    }
}
