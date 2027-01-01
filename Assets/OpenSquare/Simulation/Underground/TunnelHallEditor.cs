using System;
using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Core.Underground;
using OpenSquare.Core.Zoning;
using OpenSquare.Core.Calendar;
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
    /// Builds platforms in finished tunnels (#1679): bus stations and tram stops on a road below ground, with stairs and lifts to
    /// the street, and rescue platforms in long railway tunnels. The sums are Core's (<see cref="TunnelHalls"/>). Halls
    /// go by their place; which segment one is on is looked up. Deterministic: segments in persistent-id order.
    /// </summary>
    public static class TunnelHallEditor
    {
        /// <summary>How far from the point asked for the tunnel may be, metres on the ground plane.</summary>
        public const float Reach = 40f;

        /// <summary>Metres kept between a hall and the end of its stretch of tunnel (estimate).</summary>
        const float EndRoom = 5f;

        /// <summary>Metres between the points a hall's way is kept by.</summary>
        const float WayStep = 25f;

        /// <summary>How much further out than beside the hall its stairs are looked for, metres each side.</summary>
        static readonly float[] StairsFurther = { 0f, 15f, 30f, 45f };

        /// <summary>A gallery to stairs that do not stand over the hall: across and high, metres (estimate).</summary>
        const float GalleryWidth = 5f, GalleryHeight = 4f;

        /// <summary>A hall planned: where, what it takes, and why not.</summary>
        public sealed class Site
        {
            public Entity Segment;
            public CrossSection Section;
            public TunnelHallPlan Plan;
            public float3[] Way;
            public readonly List<StationEntrance> Stairs = new List<StationEntrance>();

            /// <summary>The stop that stands on each platform, and its price; null for rescue platforms.</summary>
            public TransportFacilityType Stop;
            public long StopsCents, RelocateCents;

            /// <summary>Why it cannot be built, in English, marked for translation; null when it can.</summary>
            public string Problem;

            public bool Valid => Problem == null && Segment != Entity.Null;
            public long TotalCents => Plan.TotalCents + StopsCents + RelocateCents;
            public float3 Middle => Way == null || Way.Length == 0 ? default : MiddleOf(Way);
        }

        static Vector3 V(float3 p) => new Vector3(p.x, p.y, p.z);

        static float GroundAt(float2 p, float fallback) => MapSession.HasMap ? MapSession.GroundHeight(p.x, p.y) : fallback;

        /// <summary>The point half way along a way kept in even steps.</summary>
        static float3 MiddleOf(float3[] way) => way.Length % 2 == 1 ? way[way.Length / 2] : (way[way.Length / 2 - 1] + way[way.Length / 2]) * 0.5f;

        // ------------------------------------------------------------------ planning

        /// <summary>The stop a tunnel gets when none is named: the first shelter at a kerb, else the first kerb stop.</summary>
        public static TransportFacilityType DefaultStop()
        {
            TransportFacilityType first = null;
            foreach (TransportFacilityType t in TransportCatalog.Types)
            {
                if (!KerbStop(t)) continue;
                if (t.AssetId != null && t.AssetId.Contains("shelter")) return t;
                first ??= t;
            }

            return first;
        }

        static bool KerbStop(TransportFacilityType t) => t != null && t.Kind == TransportFacilityKind.BusStop && !t.OffStreet && !t.LevelBoarding && t.ChargerKw == 0;

        /// <summary>Plans a bus station or tram stop in the road or tram tunnel nearest a point: <paramref name="length"/> metres of platform, 0 for the usual.</summary>
        public static Site PlanStop(EntityManager em, float3 point, TunnelHallKind kind, float length, TransportFacilityType stop, bool editor)
        {
            var site = new Site { Stop = stop ?? DefaultStop() };
            if (!TunnelHalls.IsStop(kind)) kind = TunnelHallKind.StopLanes;
            site.Segment = Nearest(em, point, BusStopRules.CarriesBuses, out float at, out float from, out float to);
            if (site.Segment == Entity.Null)
            {
                // TRANSLATORS: why a bus or tram stop in a tunnel cannot be built
                return Refuse(site, Translations.Mark("There is no road or tram tunnel here."));
            }

            // TRANSLATORS: why a bus or tram stop in a tunnel cannot be built
            if (!KerbStop(site.Stop)) return Refuse(site, Translations.Mark("Only an ordinary bus stop fits in a tunnel."));
            if (OpenSquare.Core.Rules.FeatureGate.Refusal(em, TransportEditor.FeatureOf(site.Stop), editor) is string locked) return Refuse(site, locked);
            if (!editor && TransportEditor.OwnerReason(TransportRules.Current.OwnerOf(site.Stop)) is string owner) return Refuse(site, owner);
            site.Section = SegmentCrossSection.Read(em, site.Segment);
            if (kind == TunnelHallKind.StopBays && !site.Section.Has(LaneType.Driving) && !site.Section.Has(LaneType.Bus))
            {
                // TRANSLATORS: why a stop with bays beside the road cannot be built in a tram tunnel
                return Refuse(site, Translations.Mark("Trams cannot pull into a bay. Build platforms beside the track."));
            }

            RoadSegment s = em.GetComponentData<RoadSegment>(site.Segment);
            if ((TransportEditor.StopRefusalAt(em, site.Segment, 0.5f, s.Curve.Position(0.5f)) & StopRefusal.NoStopping) != 0) return Refuse(site, BusStopRules.Message(StopRefusal.NoStopping));
            Lay(em, site, kind, TunnelHalls.ClampLength(kind, length, TunnelRules.Current), at, from, to);
            if (site.Problem != null) return site;
            if (MapSession.HasMap && site.Middle.y < MapSession.GroundHeight(site.Middle.x, site.Middle.z) - TunnelHalls.MostDepth)
            {
                // TRANSLATORS: why a bus or tram stop in a tunnel cannot be built here
                return Refuse(site, Translations.Mark("The tunnel is too deep here for stairs and lifts."));
            }

            FindStairs(em, site);
            if (site.Problem != null) return site;
            Clear(em, site);
            if (site.Problem != null) return site;
            TunnelHallShape shape = site.Plan.Shape;
            int platforms = (shape.PlatformLeft ? 1 : 0) + (shape.PlatformRight ? 1 : 0);
            site.StopsCents = platforms * TransportEditor.CostCents(site.Stop, site.Middle, 0);
            return site;
        }

        /// <summary>Plans a pair of rescue platforms in the railway tunnel nearest a point.</summary>
        public static Site PlanRescue(EntityManager em, float3 point)
        {
            var site = new Site();
            TunnelRules rules = TunnelRules.Current;
            site.Segment = Nearest(em, point, section => section.Network == TrackNetwork.Rail, out float at, out float from, out float to);
            TunnelOperationsSystem.Tunnel tunnel = TunnelOperationsSystem.TunnelOf(em, site.Segment);
            if (tunnel == null)
            {
                // TRANSLATORS: why rescue platforms cannot be built
                return Refuse(site, Translations.Mark("There is no railway tunnel here."));
            }

            site.Section = SegmentCrossSection.Read(em, site.Segment);
            if (!RescuePlatforms.Offered(rules, tunnel.Use, tunnel.Length))
            {
                // TRANSLATORS: why rescue platforms, where people leave a burning train, cannot be built
                return Refuse(site, Translations.Mark("Rescue platforms are for very long railway tunnels. Trains get out of this one."));
            }

            TunnelSection bores = BoresOf(em, site.Segment, site.Section);
            if (bores.Bores < 2 && !bores.HasService)
            {
                // TRANSLATORS: why rescue platforms, where people leave a burning train, cannot be built
                return Refuse(site, Translations.Mark("Rescue platforms need a second bore or a service bore for people to leave by."));
            }

            Lay(em, site, TunnelHallKind.Rescue, rules.Running.RescuePlatformLength, at, from, to);
            if (site.Problem == null) Clear(em, site);
            return site;
        }

        static Site Refuse(Site site, string problem)
        {
            site.Problem = problem;
            return site;
        }

        /// <summary>
        /// The tunnelled segment nearest a point that <paramref name="fits"/>, where on it the point is (metres along), and the
        /// stretch of it round there that is below ground.
        /// </summary>
        static Entity Nearest(EntityManager em, float3 p, Predicate<CrossSection> fits, out float at, out float from, out float to)
        {
            at = from = to = 0f;
            Entity best = Entity.Null;
            float nearest = Reach;
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<RoadSegment>(), ComponentType.ReadOnly<RoadTunnel>());
            using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
            foreach (Entity e in UndergroundIndex.InOrder(em, entities))
            {
                RoadSegment s = em.GetComponentData<RoadSegment>(e);
                float4 b = s.Curve.BoundsXZ();
                if (p.x < b.x - Reach || p.x > b.z + Reach || p.z < b.y - Reach || p.z > b.w + Reach) continue;
                if (!UndergroundTunnels.IsInTunnel(em, e) || !fits(SegmentCrossSection.Read(em, e))) continue;
                float t = s.Curve.ClosestT(p), d = math.sqrt(Bezier3.DistanceSqXZ(s.Curve.Position(t), p));
                if (d >= nearest || !Below(em, e, s, t, out float along, out float a, out float z)) continue;
                (best, nearest, at, from, to) = (e, d, along, a, z);
            }

            return best;
        }

        /// <summary>The stretch below ground round a place on a segment, metres along it; false when the place is in the open.</summary>
        static bool Below(EntityManager em, Entity e, in RoadSegment s, float t, out float at, out float from, out float to)
        {
            var arc = new ArcLength(s.Curve);
            at = s.Curve.Sub(0f, t).Length();
            from = 0f;
            to = arc.Length;
            if (!MapSession.HasMap || UndergroundTunnels.IsStretch(em, e)) return true;
            float3[] profile = RoadGrading.CurveProfile(s.Curve);
            bool[] inside = UndergroundTunnels.InTunnel(em, e, MapSession.Current, profile);
            float along = 0f;
            var way = new float[profile.Length];
            for (int k = 1; k < profile.Length; k++) way[k] = along += math.distance(profile[k - 1], profile[k]);
            foreach ((int first, int last) in UndergroundTunnels.Runs(inside))
            {
                if (at < way[first] - 1f || at > way[last] + 1f) continue;
                (from, to) = (way[first], way[last]);
                return true;
            }

            return false;
        }

        static TunnelSection BoresOf(EntityManager em, Entity segment, CrossSection section) =>
            UndergroundTunnels.SectionOf(em, segment, section, em.GetComponentData<RoadTunnel>(segment), em.GetComponentData<RoadSegment>(segment).Length);

        /// <summary>Puts a hall on its stretch of tunnel and plans it in the ground there.</summary>
        static void Lay(EntityManager em, Site site, TunnelHallKind kind, float length, float at, float from, float to)
        {
            if (UndergroundTunnels.HasTwoDecks(em, site.Segment, out _))
            {
                // TRANSLATORS: why platforms in a tunnel cannot be built: its two carriageways lie one over the other
                site.Problem = Translations.Mark("There is no room for platforms in a tunnel with two decks.");
                return;
            }

            float half = length * 0.5f + EndRoom;
            RoadTunnel how = em.GetComponentData<RoadTunnel>(site.Segment);
            if (how.Method == DigMethod.ImmersedTube || how.Method == DigMethod.Floating)
            {
                // TRANSLATORS: why platforms in a tunnel cannot be built: it is a tube laid on the sea bed or floating in the water
                site.Problem = Translations.Mark("A tube laid in the water cannot be widened.");
                return;
            }

            if (to - from < 2f * half)
            {
                // TRANSLATORS: why platforms in a tunnel cannot be built: between its entrances and junctions there is too little of it
                site.Problem = Translations.Mark("This stretch of tunnel is too short for platforms.");
                return;
            }

            at = math.clamp(at, from + half, to - half);
            Bezier3 curve = em.GetComponentData<RoadSegment>(site.Segment).Curve;
            var arc = new ArcLength(curve);
            int pieces = math.max(2, (int)math.ceil(length / WayStep));
            site.Way = new float3[pieces + 1];
            var way = new Vector3[pieces + 1];
            for (int i = 0; i <= pieces; i++)
            {
                site.Way[i] = curve.Position(arc.TAt(at + length * (i / (float)pieces - 0.5f)));
                way[i] = V(site.Way[i]);
            }

            TunnelSection bores = BoresOf(em, site.Segment, site.Section);
            var shape = new TunnelHallShape
            {
                Kind = kind, Length = length, WayHalf = site.Section.HalfWidth, BoreHalf = bores.OuterWidth * 0.5f, Spacing = bores.Bores > 1 ? bores.BoreSpacing : 0f,
                Bottom = bores.CentreAbove - bores.OuterHeight * 0.5f, Top = bores.CentreAbove + bores.OuterHeight * 0.5f,
            };
            if (kind == TunnelHallKind.Rescue) shape.PlatformLeft = shape.PlatformRight = true;
            else Sides(site.Section, SegmentSides.Of(em, site.Segment), out shape.PlatformLeft, out shape.PlatformRight); // the side its road keeps to (#1729)
            site.Plan = TunnelHalls.Plan(shape, way, how.Method == DigMethod.CutAndCover, RoadEngineering.TunnelMinCover, GroundModel.Current,
                (x, z) => GroundAt(new float2(x, z), way[0].Y), UndergroundTunnels.WaterAt);
            site.Problem = site.Plan.Problem;
        }

        /// <summary>The sides vehicles stop on: each direction's own kerb.</summary>
        static void Sides(CrossSection section, TrafficSides sides, out bool left, out bool right)
        {
            left = right = false;
            foreach (LaneSpec lane in section.Lanes)
            {
                bool tram = lane.Type == LaneType.LightRail;
                if (!tram && lane.Type != LaneType.Driving && lane.Type != LaneType.Bus) continue;
                bool keepsLeft = (tram ? sides.Tram : sides.Road) == TrafficSide.Left;
                if (lane.Direction == LaneDirection.Forward) (keepsLeft ? ref left : ref right) = true;
                else if (lane.Direction == LaneDirection.Backward) (keepsLeft ? ref right : ref left) = true;
                else left = right = true;
            }
        }

        /// <summary>A stair head at each end where one can stand by a street: beside the hall, or further off with a gallery to it.</summary>
        static void FindStairs(EntityManager em, Site site)
        {
            Across(site.Plan.Shape, out float left, out float right);
            float3 a = site.Way[0], b = site.Way[site.Way.Length - 1], middle = site.Middle;
            float2 along = math.normalizesafe((b - a).xz, new float2(0f, 1f));
            float width = 2f * math.max(-left, right) + 2f * UndergroundStations.Wall;
            string problem = null;
            for (int end = 0; end < 2; end++)
            {
                bool found = false;
                foreach (float further in StairsFurther)
                {
                    (List<StationEntranceSpot> minus, List<StationEntranceSpot> plus) = UndergroundStations.EntranceCandidates(middle.x, middle.z, new Vector2(along.x, along.y),
                        site.Plan.Shape.Length, width + 2f * further, 1);
                    foreach (StationEntranceSpot spot in end == 0 ? minus : plus)
                    {
                        var at = new float2(spot.X, spot.Z);
                        Rect2 footprint = UndergroundStationEditor.EntranceFootprint(at, spot.Yaw);
                        // A short hall's two ends lie close together: the second may not stand on the first.
                        string why = site.Stairs.Exists(x => Rect2.Overlap(footprint, UndergroundStationEditor.EntranceFootprint(x.Position.xz, x.Yaw)))
                            ? Translations.Mark("Its entrances have no room.") : UndergroundStationEditor.EntranceProblem(em, footprint);
                        if (why == null)
                        {
                            site.Stairs.Add(new StationEntrance { Position = new float3(spot.X, GroundAt(at, middle.y), spot.Z), Yaw = spot.Yaw });
                            found = true;
                            break;
                        }

                        problem ??= why;
                    }

                    if (found) break;
                }
            }

            if (site.Stairs.Count == 0)
            {
                site.Problem = problem;
                return;
            }

            float depth = 0f;
            foreach (StationEntrance x in site.Stairs) depth += math.max(0f, x.Position.y - middle.y) / site.Stairs.Count;
            TunnelHalls.AddWaysOut(ref site.Plan, site.Stairs.Count, depth);
        }

        static void Across(in TunnelHallShape shape, out float left, out float right)
        {
            List<TunnelHallPart> parts = TunnelHalls.Parts(shape);
            left = parts[0].Left;
            right = parts[parts.Count - 1].Right;
        }

        /// <summary>What is in the way below ground: utility lines move at a price, anything else but its own tunnel refuses it.</summary>
        static void Clear(EntityManager em, Site site)
        {
            List<UndergroundVolume> existing = UndergroundIndex.Collect(em, null, ClashCheck.Relevant(UndergroundKind.Station));
            long own = UndergroundIndex.OwnerId(em, site.Segment);
            existing.RemoveAll(v => v.Kind == UndergroundKind.Tunnel && v.Owner.Id == own);
            var volumes = new List<UndergroundVolume>();
            Volumes(-1, site.Plan.Shape, site.Way, site.Stairs, volumes);
            ClashVerdict verdict = ClashCheck.Judge(volumes, existing, UndergroundKind.Station);
            if (verdict.Blocked) site.Problem = UndergroundIndex.BlockedText(verdict.BlockedBy);
            else site.RelocateCents = verdict.RelocateCents;
        }

        // ------------------------------------------------------------------ building

        /// <summary>
        /// Builds a planned hall and its stops; the tunnel closes for the works, one bore at a time where the other can be used.
        /// Returns the hall. The caller has it paid for.
        /// </summary>
        public static Entity Build(EntityManager em, Site site, TerraformContext context)
        {
            if (!site.Valid) return Entity.Null;
            bool editor = context == TerraformContext.ScenarioEditor;
            RoadTunnel how = em.GetComponentData<RoadTunnel>(site.Segment);
            RoadWorksSystem.Schedule(em, context, ConstructionSpeeds.Days(site.Plan.Days, GameSetup.Current.ConstructionSpeed), out long start, out int days);
            var hall = new TunnelHall
            {
                Shape = site.Plan.Shape, CostCents = editor ? 0 : site.TotalCents, EquipmentCents = site.Plan.EquipmentCents, WorksUntilMs = days > 0 ? start + days * GameCalendar.MsPerDay : 0,
            };
            // Dug with the tunnel round it, it is ready no sooner.
            if (how.UnderConstruction) hall.WorksUntilMs = math.max(hall.WorksUntilMs, TunnelConstructionSystem.EndMs(how));
            Entity e = em.CreateEntity();
            PersistentIds.Assign(em, e);
            Fill(em, e, hall, site.Way, site.Stairs.ToArray());
            Share(em, site.Segment, site.Plan.EquipmentCents, site.Plan.UpkeepPerYearCents, site.Plan.LoadKw);
            if (days > 0 && !how.UnderConstruction)
            {
                TunnelOperationsSystem.Tunnel tunnel = TunnelOperationsSystem.UnitOf(em, site.Segment);
                RoadWorksSystem.Start(em, site.Segment, RoadWorksKind.Rebuild, site.Plan.Days, tunnel != null && TunnelOperationsSystem.HalfOpen(em, tunnel), context);
            }

            if (site.Stop != null) PlaceStops(em, site, editor);
            TransportEditor.Touch(em);
            RoadNetworkEditor.Touch(em, em.GetComponentData<RoadSegment>(site.Segment).Start);
            return e;
        }

        internal static void Fill(EntityManager em, Entity e, in TunnelHall hall, float3[] way, StationEntrance[] stairs)
        {
            em.AddComponentData(e, hall);
            DynamicBuffer<TunnelHallPoint> points = em.AddBuffer<TunnelHallPoint>(e);
            foreach (float3 p in way) points.Add(new TunnelHallPoint { Position = p });
            DynamicBuffer<StationEntrance> entrances = em.AddBuffer<StationEntrance>(e);
            foreach (StationEntrance x in stairs) entrances.Add(x);
        }

        /// <summary>Counts a hall's equipment, upkeep and power with its tunnel's: they are renewed and paid together.</summary>
        static void Share(EntityManager em, Entity segment, long equipment, long upkeep, float kw)
        {
            if (segment == Entity.Null) return;
            RoadTunnel t = em.GetComponentData<RoadTunnel>(segment);
            t.EquipmentCents = math.max(0L, t.EquipmentCents + equipment);
            t.UpkeepPerYearCents = math.max(0L, t.UpkeepPerYearCents + upkeep);
            t.LoadKw = math.max(0f, t.LoadKw + kw);
            em.SetComponentData(segment, t);
        }

        static void PlaceStops(EntityManager em, Site site, bool editor)
        {
            TunnelHallShape shape = site.Plan.Shape;
            float3 at = site.Middle;
            float2 along = math.normalizesafe((site.Way[site.Way.Length - 1] - site.Way[0]).xz, new float2(0f, 1f)), right = new float2(along.y, -along.x);
            float across = TunnelHalls.StopAcross(shape, TransportEditor.StopSetback);
            for (int side = -1; side <= 1; side += 2)
            {
                if (side < 0 ? !shape.PlatformLeft : !shape.PlatformRight) continue;
                float2 xz = at.xz + right * (side * across), facing = -right * side;
                Entity e = em.CreateEntity(typeof(TransportFacility));
                PersistentIds.Assign(em, e);
                em.SetComponentData(e, new TransportFacility
                {
                    Type = new FixedString64Bytes(site.Stop.Id), Position = new float3(xz.x, at.y, xz.y), Yaw = math.atan2(facing.x, facing.y), Levels = 1,
                    CostCents = editor ? 0 : TransportEditor.CostCents(site.Stop, at, 0),
                });
            }
        }

        // ------------------------------------------------------------------ what stands

        /// <summary>Every hall, in persistent-id order.</summary>
        public static List<Entity> All(EntityManager em)
        {
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<TunnelHall>());
            using NativeArray<Entity> halls = query.ToEntityArray(Allocator.Temp);
            return UndergroundIndex.InOrder(em, halls);
        }

        /// <summary>The running surface through a hall, end to end.</summary>
        public static float3[] WayOf(EntityManager em, Entity hall)
        {
            DynamicBuffer<TunnelHallPoint> points = em.GetBuffer<TunnelHallPoint>(hall, true);
            var way = new float3[points.Length];
            for (int i = 0; i < way.Length; i++) way[i] = points[i].Position;
            return way;
        }

        static List<StationEntrance> StairsOf(EntityManager em, Entity hall)
        {
            var stairs = new List<StationEntrance>();
            foreach (StationEntrance x in em.GetBuffer<StationEntrance>(hall, true)) stairs.Add(x);
            return stairs;
        }

        /// <summary>The hall a stop stands in, or Entity.Null: by its place and height.</summary>
        public static Entity HallOf(EntityManager em, Entity stop) => HallOf(em, All(em), stop);

        static Entity HallOf(EntityManager em, List<Entity> halls, Entity stop)
        {
            float3 p = em.GetComponentData<TransportFacility>(stop).Position;
            foreach (Entity e in halls)
            {
                TunnelHallShape shape = em.GetComponentData<TunnelHall>(e).Shape;
                if (!TunnelHalls.IsStop(shape.Kind)) continue;
                float3[] way = WayOf(em, e);
                float3 middle = MiddleOf(way);
                if (math.abs(p.y - middle.y) > BusStopRules.HeightSlack) continue;
                float2 along = math.normalizesafe((way[way.Length - 1] - way[0]).xz, new float2(0f, 1f)), d = p.xz - middle.xz;
                Across(shape, out float left, out float right);
                float across = math.dot(d, new float2(along.y, -along.x));
                if (math.abs(math.dot(d, along)) <= shape.Length * 0.5f && across >= left && across <= right) return e;
            }

            return Entity.Null;
        }

        /// <summary>The segment a hall is on now: the tunnel along its middle, or Entity.Null when it is gone.</summary>
        public static Entity SegmentOf(EntityManager em, Entity hall)
        {
            bool stop = TunnelHalls.IsStop(em.GetComponentData<TunnelHall>(hall).Shape.Kind);
            float3 middle = MiddleOf(WayOf(em, hall));
            Entity best = Entity.Null;
            float nearest = 1.5f;
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<RoadSegment>(), ComponentType.ReadOnly<RoadTunnel>());
            using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
            foreach (Entity e in UndergroundIndex.InOrder(em, entities))
            {
                Bezier3 curve = em.GetComponentData<RoadSegment>(e).Curve;
                float4 b = curve.BoundsXZ();
                if (middle.x < b.x - 2f || middle.x > b.z + 2f || middle.z < b.y - 2f || middle.z > b.w + 2f) continue;
                float d = math.distance(curve.Position(curve.ClosestT(middle)), middle);
                if (d >= nearest || (SegmentCrossSection.Read(em, e).Network == TrackNetwork.Rail) == stop) continue;
                (best, nearest) = (e, d);
            }

            return best;
        }

        /// <summary>For the transport system: the ways in of stops in halls, their berths, and the stops whose hall is not finished.</summary>
        public static void AddStops(EntityManager em, IReadOnlyDictionary<Entity, long> keys, IDictionary<long, List<TransitGraph.StopEntrance>> access,
            IDictionary<long, StopBerths> berths, ICollection<long> closed)
        {
            List<Entity> halls = All(em);
            if (halls.Count == 0) return;
            foreach ((Entity e, TransportFacility f) in TransportEditor.Facilities(em))
            {
                TransportFacilityType type = TransportCatalog.Type(f.Type.ToString());
                if (type == null || type.Kind != TransportFacilityKind.BusStop || !keys.TryGetValue(e, out long key)) continue;
                Entity of = HallOf(em, halls, e);
                if (of == Entity.Null) continue;
                TunnelHall hall = em.GetComponentData<TunnelHall>(of);
                if (!hall.Open && closed != null) closed.Add(key);
                if (berths != null)
                {
                    // Trams stand one behind the other along the platform; buses too, or in bays clear of the lane.
                    berths[key] = hall.Shape.Kind == TunnelHallKind.StopBays ? new StopBerths(TunnelHalls.Berths(hall.Shape.Length), true, StopBerths.Of(type).Boarding)
                        : StopBerths.Drawn(TunnelHalls.Berths(hall.Shape.Length), StopBerths.Of(type).Boarding);
                }

                if (access != null) access[key] = Access(em, of, f.Position);
            }
        }

        /// <summary>The stairs of a hall and the seconds from each to a platform at <paramref name="stop"/>.</summary>
        public static List<TransitGraph.StopEntrance> Access(EntityManager em, Entity hall, float3 stop)
        {
            var ways = new List<TransitGraph.StopEntrance>();
            float length = em.GetComponentData<TunnelHall>(hall).Shape.Length;
            float3[] way = WayOf(em, hall);
            float2 along = math.normalizesafe((way[way.Length - 1] - way[0]).xz, new float2(0f, 1f)), side = new float2(along.y, -along.x);
            foreach (StationEntrance x in em.GetBuffer<StationEntrance>(hall, true))
            {
                float2 d = x.Position.xz - stop.xz;
                ways.Add(new TransitGraph.StopEntrance(x.Position.x, x.Position.z, TunnelHalls.InsideSeconds(math.dot(d, along), math.dot(d, side), length, math.max(0f, x.Position.y - stop.y))));
            }

            return ways;
        }

        /// <summary>Whether a hall's stairs stand on a footprint at street level.</summary>
        public static bool WayOutAt(EntityManager em, in Rect2 footprint)
        {
            foreach (Entity e in All(em))
            {
                foreach (StationEntrance x in em.GetBuffer<StationEntrance>(e, true))
                {
                    if (Rect2.Overlap(footprint, UndergroundStationEditor.EntranceFootprint(x.Position.xz, x.Yaw))) return true;
                }
            }

            return false;
        }

        // ------------------------------------------------------------------ gone again

        /// <summary>A stop was taken away: a hall left without any is filled in, stairs and all. Nothing is paid back.</summary>
        public static void StopRemoved(EntityManager em, Entity stop)
        {
            List<Entity> halls = All(em);
            if (halls.Count == 0) return;
            Entity hall = HallOf(em, halls, stop);
            if (hall == Entity.Null) return;
            foreach ((Entity other, TransportFacility _) in TransportEditor.Facilities(em))
            {
                if (other != stop && HallOf(em, halls, other) == hall) return;
            }

            Drop(em, hall);
        }

        /// <summary>The hall of a kind whose middle is at a point, or Entity.Null.</summary>
        public static Entity HallAt(EntityManager em, float3 at, TunnelHallKind kind)
        {
            foreach (Entity e in All(em))
            {
                if (em.GetComponentData<TunnelHall>(e).Shape.Kind == kind && math.distance(MiddleOf(WayOf(em, e)), at) < 0.5f) return e;
            }

            return Entity.Null;
        }

        /// <summary>The stops that stand in a hall.</summary>
        public static List<Entity> StopsIn(EntityManager em, Entity hall)
        {
            var one = new List<Entity> { hall };
            var stops = new List<Entity>();
            foreach ((Entity stop, TransportFacility f) in TransportEditor.Facilities(em))
            {
                if (TransportCatalog.Type(f.Type.ToString())?.Kind == TransportFacilityKind.BusStop && HallOf(em, one, stop) == hall) stops.Add(stop);
            }

            return stops;
        }

        /// <summary>
        /// Fills a hall in as if it had never been dug (its undo): its stops, its share of the tunnel's equipment, upkeep and
        /// power, and the works begun for it at <paramref name="builtMs"/>. No line may call at its stops. Works that
        /// have become works on the tunnel's utility lines too (<see cref="TunnelOperationsSystem.WorksOnLines"/>) are
        /// left to run (#1745).
        /// </summary>
        public static void TakeBack(EntityManager em, Entity hall, Entity segment, long upkeep, float kw, long builtMs)
        {
            foreach (Entity stop in StopsIn(em, hall)) em.DestroyEntity(stop);
            Share(em, segment, -em.GetComponentData<TunnelHall>(hall).EquipmentCents, -upkeep, -kw);
            em.DestroyEntity(hall);
            if (em.HasComponent<RoadWorks>(segment))
            {
                RoadWorks works = em.GetComponentData<RoadWorks>(segment);
                if (works.Kind == RoadWorksKind.Rebuild && works.StartMs == builtMs && !TunnelOperationsSystem.WorksOnLines(em, segment)) em.RemoveComponent<RoadWorks>(segment);
            }

            TransportEditor.Touch(em);
            RoadNetworkEditor.Touch(em, em.GetComponentData<RoadSegment>(segment).Start);
        }

        static void Drop(EntityManager em, Entity hall)
        {
            TunnelHall h = em.GetComponentData<TunnelHall>(hall);
            // Its upkeep goes at the month's end, when the tunnel's is worked out again from its equipment.
            Share(em, SegmentOf(em, hall), -h.EquipmentCents, -(long)math.round(h.EquipmentCents * TunnelUpkeep.EquipmentShare), 0f);
            em.DestroyEntity(hall);
            TransportEditor.Touch(em);
        }

        /// <summary>Opens the halls whose works are done, and takes away those whose tunnel is gone, with their stops. Returns how many changed.</summary>
        public static int Update(EntityManager em, long nowMs)
        {
            int changed = 0;
            List<Entity> halls = All(em);
            foreach (Entity e in halls)
            {
                TunnelHall h = em.GetComponentData<TunnelHall>(e);
                if (SegmentOf(em, e) == Entity.Null)
                {
                    foreach ((Entity stop, TransportFacility f) in TransportEditor.Facilities(em))
                    {
                        if (TransportCatalog.Type(f.Type.ToString())?.Kind == TransportFacilityKind.BusStop && HallOf(em, new List<Entity> { e }, stop) == e) TransportEditor.Remove(em, stop);
                    }

                    if (em.Exists(e)) Drop(em, e);
                    changed++;
                }
                else if (!h.Open && nowMs >= h.WorksUntilMs)
                {
                    h.WorksUntilMs = 0;
                    em.SetComponentData(e, h);
                    changed++;
                }
            }

            if (changed > 0) TransportEditor.Touch(em);
            return changed;
        }

        // ------------------------------------------------------------------ rescue platforms

        /// <summary>The share of a railway tunnel from which a burning train reaches a rescue platform or gets out (<see cref="RescuePlatforms.Covered"/>); 0 without platforms.</summary>
        public static double RescueCover(EntityManager em, TunnelOperationsSystem.Tunnel tunnel, TunnelRules rules)
        {
            TunnelOperationsSystem.Tunnel whole = tunnel.Whole ?? tunnel;
            List<double> at = null;
            TunnelLine line = null;
            foreach (Entity e in All(em))
            {
                TunnelHall h = em.GetComponentData<TunnelHall>(e);
                if (h.Shape.Kind != TunnelHallKind.Rescue || !h.Open) continue;
                Entity segment = SegmentOf(em, e);
                if (segment == Entity.Null || !whole.Segments.Contains(segment)) continue;
                line ??= TunnelLine.Of(em, whole.Segments);
                Bezier3 curve = em.GetComponentData<RoadSegment>(segment).Curve;
                float place = line.At(em, segment, curve.ClosestT(MiddleOf(WayOf(em, e))));
                if (!float.IsNaN(place)) (at ??= new List<double>()).Add(place);
            }

            return at == null ? 0.0 : RescuePlatforms.Covered(math.max(line.Length, 1f), at, rules.Running.RescuePlatformReach);
        }

        // ------------------------------------------------------------------ shapes for others

        /// <summary>The envelopes of a hall and its stairs.</summary>
        static void Volumes(long id, in TunnelHallShape shape, float3[] way, IReadOnlyList<StationEntrance> stairs, List<UndergroundVolume> into)
        {
            var path = new Vector3[way.Length];
            for (int i = 0; i < way.Length; i++) path[i] = V(way[i]);
            var owner = new UndergroundOwner(UndergroundKind.Station, id, TunnelHalls.Detail);
            float roof = float.MinValue;
            foreach (JunctionChamber c in TunnelHalls.Chambers(shape, path))
            {
                float rise = shape.Box ? 0f : TunnelJunctions.CrownRise(c.Width);
                into.Add(UndergroundVolume.Box(owner, c.Centre.X, c.Centre.Y, c.Forward, c.Length, c.Width, c.Roof, c.Floor, rise));
                roof = math.max(roof, c.Roof);
            }

            if (stairs.Count == 0) return;
            float3 middle = MiddleOf(way);
            float2 along = math.normalizesafe((way[way.Length - 1] - way[0]).xz, new float2(0f, 1f)), side = new float2(along.y, -along.x);
            Across(shape, out float left, out float right);
            foreach (StationEntrance x in stairs)
            {
                var down = UndergroundStations.EntranceVolume(id, x.Position.x, x.Position.z, x.Yaw, x.Position.y, math.min(roof, middle.y + GalleryHeight));
                into.Add(new UndergroundVolume(new UndergroundOwner(UndergroundKind.Station, id, TunnelHalls.WayOutDetail), down.A, down.B, down.HalfWidth, down.HalfHeight));
                // The gallery from the foot of the stairs to the hall's wall.
                float across = math.dot(x.Position.xz - middle.xz, side), wall = across >= 0f ? right : left;
                float gap = math.abs(across - wall) - UndergroundStations.EntranceWidth * 0.5f;
                if (gap < 1f) continue;
                float2 at = x.Position.xz + side * ((wall - across) * 0.5f);
                into.Add(UndergroundVolume.Box(new UndergroundOwner(UndergroundKind.Station, id, TunnelHalls.WayOutDetail), at.x, at.y, new Vector2(side.x, side.y),
                    math.abs(across - wall), GalleryWidth, middle.y + GalleryHeight, middle.y - 1f));
            }
        }

        /// <summary>Adds every hall's envelopes, by persistent id (an <see cref="UndergroundIndex"/> source).</summary>
        public static void AddVolumes(EntityManager em, List<UndergroundVolume> into)
        {
            foreach (Entity e in All(em)) Volumes(UndergroundIndex.OwnerId(em, e), em.GetComponentData<TunnelHall>(e).Shape, WayOf(em, e), StairsOf(em, e), into);
        }

        /// <summary>Adds the halls as rooms for the tunnels' inside view (<see cref="StationHalls"/>).</summary>
        internal static void AddRooms(EntityManager em, List<StationHall> into)
        {
            foreach (Entity e in All(em))
            {
                TunnelHallShape s = em.GetComponentData<TunnelHall>(e).Shape;
                float3[] way = WayOf(em, e);
                bool stop = TunnelHalls.IsStop(s.Kind);
                foreach (TunnelHallPart p in TunnelHalls.Parts(s))
                {
                    var path = new Vector3[way.Length];
                    for (int i = 0; i < way.Length; i++) path[i] = V(way[i]);
                    float rise = TunnelHalls.Rise(s, p);
                    into.Add(new StationHall
                    {
                        Path = path, Left = p.Left, Right = p.Right, Roof = math.max(3f, s.Top - 0.5f + rise), Rise = rise,
                        PlatformLeft = p.PlatformLeft, PlatformRight = p.PlatformRight, PlatformHeight = stop ? TunnelHalls.PlatformHeight : TunnelHalls.RescueHeight,
                    });
                }
            }
        }
    }
}
