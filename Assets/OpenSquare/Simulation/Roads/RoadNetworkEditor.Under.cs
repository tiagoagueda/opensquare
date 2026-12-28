using System.Collections.Generic;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Zoning;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Roads
{
    /// <summary>
    /// What lies under a bridge over its whole width, and what a road passes under over its own (#1765): roads and tracks
    /// that run along or slant under a deck as well as those that cross it, places for piers among them, the supports at the
    /// ends of a piece, and the piers and undersides of the bridges a road runs below. A city import keeps to the
    /// crossings alone: its heights are planned before what is below is known.
    /// </summary>
    public static partial class RoadNetworkEditor
    {
        /// <summary>How finely a road is followed along another, metres, and the longest stretch of road below given one height.</summary>
        const float UnderStep = 2f, UnderChunk = 8f;

        /// <summary>Below this sine (30 degrees) two roads run along each other: followed step by step, not as a crossing.</summary>
        const float SlantedSine = 0.5f;

        /// <summary>Half the width of the widest road looked for beside another, metres.</summary>
        const float WidestHalf = 40f;

        /// <summary>A road or railway near a bridge, as it is looked at.</summary>
        struct RoadNear
        {
            public Entity Entity;
            public RoadSegment Data;
            public CrossSection Section;
            public float Half;

            /// <summary>The clear height it needs above it.</summary>
            public float Needs;
            public float4 Bounds;
        }

        /// <summary>The road segments whose bounds meet a box, in the city's order, the same on every machine (#1017).</summary>
        static List<(Entity entity, RoadSegment data)> SegmentsNear(EntityManager em, float4 box)
        {
            var near = new List<(Entity entity, RoadSegment data)>();
            if (Indexed(em))
            {
                var keys = new List<int>();
                s_SegmentGrid.Query(box.x - IndexPad, box.y - IndexPad, box.z + IndexPad, box.w + IndexPad, keys);
                foreach (int key in keys)
                {
                    Entity e = s_SegmentOf[key];
                    if (em.Exists(e) && em.HasComponent<RoadSegment>(e)) near.Add((e, em.GetComponentData<RoadSegment>(e)));
                }
            }
            else
            {
                using var query = em.CreateEntityQuery(typeof(RoadSegment));
                using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
                using NativeArray<RoadSegment> segments = query.ToComponentDataArray<RoadSegment>(Allocator.Temp);
                for (int i = 0; i < segments.Length; i++)
                {
                    float4 b = segments[i].Curve.BoundsXZ();
                    if (b.z >= box.x - IndexPad && b.x <= box.z + IndexPad && b.w >= box.y - IndexPad && b.y <= box.w + IndexPad) near.Add((entities[i], segments[i]));
                }
            }

            if (s_AsIfGone.Count > 0) near.RemoveAll(n => s_AsIfGone.Contains(n.entity));   // #1765
            near.Sort((x, y) => CompareOrder(em, x.entity, y.entity));
            return near;
        }

        static float4 Padded(float4 box, float by) => box + new float4(-by, -by, by, by);

        static bool Holds(float4 box, float2 p, float reach) => p.x >= box.x - reach && p.x <= box.z + reach && p.y >= box.y - reach && p.y <= box.w + reach;

        /// <summary>
        /// Whether a slab across a road at <paramref name="p"/> (facing <paramref name="dir"/>, <paramref name="half"/>
        /// metres each side, <paramref name="halfAlong"/> along it) lies over or under another road's strip, and where on that road.
        /// </summary>
        static bool Beside(float3 p, float3 dir, float half, float halfAlong, in RoadNear other, out float t, out float sine)
        {
            t = sine = 0f;
            float reach = half + halfAlong + other.Half;
            if (!Holds(other.Bounds, p.xz, reach)) return false;
            t = other.Data.Curve.ClosestT(p);
            float3 c = other.Data.Curve.Position(t), q = other.Data.Curve.Direction(t), n = Bezier3.RightOf(q), right = Bezier3.RightOf(dir);
            float3 d = p - c;
            sine = Sine(dir, q);
            return math.abs(d.x * n.x + d.z * n.z) < other.Half + half * math.abs(math.dot(right, n)) + halfAlong * math.abs(math.dot(dir, n)) &&
                   math.abs(d.x * q.x + d.z * q.z) < half * math.abs(math.dot(right, q)) + halfAlong * math.abs(math.dot(dir, q)) + 0.05f;
        }

        // ------------------------------------------------------------------ what a bridge runs over

        /// <summary>
        /// The roads and railways under a road, as obstacles to its bridge. <paramref name="whole"/> looks at the deck's
        /// whole width and all along it, and lists the roads near it in <paramref name="near"/> for its piers; without it only
        /// centre lines that cross count, away from the road's own ends.
        /// </summary>
        static void AddRoadsBelow(EntityManager em, in Bezier3 curve, BridgePath path, float halfWidth, Entity self, bool[] inTunnel, bool whole,
            List<BridgeObstacle> obstacles, List<RoadNear> near)
        {
            float length = path.Length;
            float4 box = curve.BoundsXZ();
            var found = new List<RoadGeometry.Crossing>();
            var crossed = new List<(int road, float from, float to)>();
            foreach ((Entity other, RoadSegment data) in SegmentsNear(em, whole ? Padded(box, halfWidth + WidestHalf) : box))
            {
                // Itself, or another deck of its own structure (#34), is not in its way.
                if (other == self || (self != Entity.Null && SameStructure(em, self, other))) continue;
                CrossSection section = SegmentCrossSection.Read(em, other);
                float halfBelow = KeptBridges.DeckHalf(em, other, SegmentCrossSection.HalfWidth(em, other)), needs = ClearanceUnderNew(em, other, section);
                if (whole)
                {
                    near.Add(new RoadNear { Entity = other, Data = data, Section = section, Half = halfBelow, Needs = needs, Bounds = data.Curve.BoundsXZ() });
                }

                found.Clear();
                RoadGeometry.FindCrossings(curve, length, data.Curve, data.Length, found);
                foreach (RoadGeometry.Crossing c in found)
                {
                    float along = path.AlongAt(c.TA);
                    float below = data.Curve.Position(c.TB).y, over = path.PositionAt(along).y - below;
                    bool atEnd = along < RoadSpec.SnapRadius || length - along < RoadSpec.SnapRadius;
                    // A junction at its own end, or anywhere on its level, or this road passes under that one.
                    if (over <= RoadEngineering.JoinTolerance || (atEnd && (!whole || over <= LandmarkDeckJoinHeight))) continue;
                    float sine = Sine(path.DirectionAt(along), data.Curve.Direction(c.TB)), half = KeptBridges.HalfAlong(halfBelow, sine);
                    if (whole)
                    {
                        if (sine < SlantedSine) continue; // followed below
                        half = (halfBelow + halfWidth * math.sqrt(math.max(0f, 1f - sine * sine))) / sine; // a pier is as wide as the deck
                        crossed.Add((near.Count - 1, along - half - UnderStep, along + half + UnderStep));
                    }

                    obstacles.Add(new BridgeObstacle(KindOf(section), along - half, along + half, below + math.max(needs, whole ? StandsOver(em, other, data, c.TB) : 0f), noPiers: true));
                }
            }

            if (whole) AddRoadsAlong(em, path, halfWidth, inTunnel, near, crossed, obstacles);
        }

        static ObstacleKind KindOf(CrossSection section) => section?.Network == TrackNetwork.Rail ? ObstacleKind.Rail : ObstacleKind.Road;

        /// <summary>What a bridge below has standing over its own deck at a place, metres: its towers, cables or arch, or its leaves when it opens.</summary>
        static float StandsOver(EntityManager em, Entity segment, in RoadSegment data, float t)
        {
            DynamicBuffer<RoadBridgeSpan> spans = KeptBridges.Of(em, segment);
            int i = KeptBridges.IndexAt(spans, t);
            if (i < 0) return 0f;
            var metres = new List<BridgeSpan>(spans.Length); // its neighbours say which of its ends has a tower
            foreach (RoadBridgeSpan s in spans) metres.Add(KeptBridges.InMetres(s, data.Length));
            return BridgeTowers.SuperstructureAt(BridgeRules.Current, metres, i, (t - spans[i].T0) * data.Length);
        }

        /// <summary>
        /// The roads that run along or slant under a deck, followed every <see cref="UnderStep"/> metres. A road that
        /// climbs away from one it joins lies over it, or over the next piece of it, until it is clear beside it or high
        /// enough above it: that is its ramp, not a bridge too low.
        /// </summary>
        static void AddRoadsAlong(EntityManager em, BridgePath path, float halfWidth, bool[] inTunnel, List<RoadNear> near, List<(int road, float from, float to)> crossed,
            List<BridgeObstacle> obstacles)
        {
            int steps = math.max(1, (int)math.ceil(path.Length / UnderStep));
            float step = path.Length / steps, reach = math.max(1f, halfWidth - 0.5f); // under the deck, not merely beside it
            var over = new float[near.Count, steps + 1]; // its height over each road there; NaN where it is not over it
            var ramp = new bool[steps + 1];              // over or on one of them, too low to pass
            for (int i = 0; i <= steps; i++)
            {
                float along = i * step;
                float3 p = path.PositionAt(along), dir = path.DirectionAt(along);
                bool below = InTunnel(inTunnel, (int)math.round(path.TAt(along) * (path.Points.Length - 1)));
                for (int r = 0; r < near.Count; r++)
                {
                    over[r, i] = float.NaN;
                    if (below || !Beside(p, dir, reach, step * 0.5f, near[r], out float t, out _)) continue;
                    float rise = p.y - near[r].Data.Curve.Position(t).y;
                    if (rise < -RoadEngineering.JoinTolerance) continue; // under it
                    ramp[i] |= rise < near[r].Needs + RoadEngineering.DeckDepth;
                    if (rise > RoadEngineering.JoinTolerance) over[r, i] = rise;
                }
            }

            int first = 0, last = steps;
            while (first <= steps && ramp[first] && Joins(path, near, atStart: true)) first++;
            while (last >= first && ramp[last] && Joins(path, near, atStart: false)) last--;
            for (int r = 0; r < near.Count; r++)
            {
                for (int i = first; i <= last;)
                {
                    float along = i * step;
                    int road = r;
                    if (float.IsNaN(over[r, i]) || crossed.Exists(c => c.road == road && along >= c.from && along <= c.to))
                    {
                        i++;
                        continue;
                    }

                    // One stretch, cut so that a sloping road below keeps its own height along it.
                    float top = float.MinValue;
                    int k = i;
                    for (; k <= last && !float.IsNaN(over[r, k]) && (k - i) * step < UnderChunk; k++)
                    {
                        float3 p = path.PositionAt(k * step);
                        float t = near[r].Data.Curve.ClosestT(p);
                        top = math.max(top, p.y - over[r, k] + math.max(near[r].Needs, StandsOver(em, near[r].Entity, near[r].Data, t)));
                    }

                    obstacles.Add(new BridgeObstacle(KindOf(near[r].Section), math.max(0f, along - step * 0.5f), math.min(path.Length, (k - 0.5f) * step), top, noPiers: true));
                    i = k;
                }
            }
        }

        /// <summary>Whether a road ends at one of the roads near it, on its level.</summary>
        static bool Joins(BridgePath path, List<RoadNear> near, bool atStart)
        {
            float along = atStart ? 0f : path.Length;
            float3 p = path.PositionAt(along), dir = path.DirectionAt(along);
            foreach (RoadNear road in near)
            {
                if (Beside(p, dir, 0.5f, 0.5f, road, out float t, out _) && math.abs(p.y - road.Data.Curve.Position(t).y) <= RoadEngineering.JoinTolerance) return true;
            }

            return false;
        }

        // ------------------------------------------------------------------ places for piers

        /// <summary>The footprints that <see cref="AddUnder"/> is asked about, for the legs of piers beside the deck; null when nobody collects them.</summary>
        static List<Rect2> s_Footprints;

        /// <summary>The places for piers among the roads under a new bridge: in a median, beside the kerbs or astride them (<see cref="PierRoom"/>).</summary>
        sealed class PierSites : IPierSites
        {
            readonly BridgePath m_Path;
            readonly TerrainMap m_Map;
            readonly float m_Half;

            /// <summary>How deep the deck is taken to be over the piers looked for, metres.</summary>
            readonly float m_Deck;
            readonly bool[] m_InTunnel;
            readonly List<RoadNear> m_Near;
            readonly List<BridgeObstacle> m_Obstacles;
            readonly List<Rect2> m_Footprints;
            readonly List<PierRoom.Strip> m_Strips = new List<PierRoom.Strip>(), m_Own = new List<PierRoom.Strip>();
            readonly List<(float from, float to, float top)> m_Tops = new List<(float from, float to, float top)>();

            public PierSites(BridgePath path, TerrainMap map, float halfWidth, float deckDepth, bool[] inTunnel, List<RoadNear> near, List<BridgeObstacle> obstacles, List<Rect2> footprints)
            {
                m_Path = path;
                m_Map = map;
                m_Half = halfWidth;
                m_Deck = deckDepth;
                m_InTunnel = inTunnel;
                m_Near = near;
                m_Obstacles = obstacles;
                m_Footprints = footprints;
            }

            public bool At(float along, out PlacedPier pier)
            {
                pier = default;
                BridgeRules rules = BridgeRules.Current;
                foreach (BridgeObstacle o in m_Obstacles)
                {
                    bool road = o.Kind == ObstacleKind.Road || o.Kind == ObstacleKind.Rail;
                    if (o.NoPiers && !road && along > o.From - rules.PierMargin && along < o.To + rules.PierMargin) return false;
                }

                if (RoadNetworkEditor.InTunnel(m_InTunnel, (int)math.round(m_Path.TAt(along) * (m_Path.Points.Length - 1)))) return false;
                float3 p = m_Path.PositionAt(along), dir = m_Path.DirectionAt(along), right = Bezier3.RightOf(dir);
                float reach = rules.PortalClear + 2f * PlacedPier.HalfAcross;
                float under = p.y - m_Deck;
                m_Strips.Clear();
                m_Tops.Clear();
                foreach (RoadNear road in m_Near)
                {
                    if (!Holds(road.Bounds, p.xz, reach + road.Half)) continue;
                    float t = road.Data.Curve.ClosestT(p);
                    float3 c = road.Data.Curve.Position(t), q = road.Data.Curve.Direction(t), n = Bezier3.RightOf(q), d = p - c;
                    if (p.y - c.y <= LandmarkDeckJoinHeight || math.abs(d.x * q.x + d.z * q.z) > reach) continue; // on its level or above it, or past its end
                    float k = math.dot(right, n), off = d.x * n.x + d.z * n.z;
                    if (math.abs(k) < 0.3f)
                    {
                        // It runs across the deck here: under the pier, or clear of it along the bridge.
                        if (math.abs(off) < road.Half + rules.PierMargin) return false;
                        continue;
                    }

                    m_Tops.Add((-off / k - road.Half / math.abs(k), -off / k + road.Half / math.abs(k), c.y + road.Needs));
                    m_Own.Clear();
                    PierRoom.Strips(road.Section, rules.PierMargin, m_Own);
                    if (road.Half > road.Section.HalfWidth + 0.1f) m_Own.Add(new PierRoom.Strip(-road.Half - PlacedPier.HalfAcross, road.Half + PlacedPier.HalfAcross)); // the planted deck of a green bridge
                    float slant = PlacedPier.HalfAlong * math.sqrt(math.max(0f, 1f - k * k));
                    foreach (PierRoom.Strip s in m_Own)
                    {
                        float a = (s.From - slant - off) / k, b = (s.To + slant - off) / k;
                        m_Strips.Add(new PierRoom.Strip(math.min(a, b), math.max(a, b)));
                    }
                }

                bool Stands(float across)
                {
                    float2 at = (p + right * across).xz;
                    if (m_Map != null && m_Map.IsWater(at)) return false;
                    foreach (Rect2 f in m_Footprints)
                    {
                        if (Under(f, at, PlacedPier.HalfAcross)) return false;
                    }

                    return true;
                }

                // The beam hangs over everything between its legs, and over what lies under the rest of the deck.
                float Room(float a, float b)
                {
                    float room = float.PositiveInfinity, from = math.min(a, -m_Half), to = math.max(b, m_Half);
                    foreach ((float from, float to, float top) road in m_Tops)
                    {
                        if (road.to > from && road.from < to) room = math.min(room, under - road.top);
                    }

                    return room;
                }

                float ground = m_Map != null ? m_Map.HeightAt(p.xz) : 0f;
                System.Func<float, float, float> beam = under - ground <= rules.PortalHeight ? Room : (System.Func<float, float, float>)null;
                if (!PierRoom.Find(m_Strips, m_Half, rules, beam, Stands, out PierForm form, out float left, out float rightLeg, Room)) return false;
                pier = new PlacedPier(along, form, left, rightLeg);
                pier.DeckRoom = m_Deck + Room(left, rightLeg) - PierRoom.Beam(form, left, rightLeg, rules);
                return true;
            }
        }

        // ------------------------------------------------------------------ the ends of a piece

        /// <summary>
        /// What stands at the ends of a new road's piece between two of its <paramref name="stops"/>: a pier of the bridge
        /// it joins, one it shares with the piece before it, or nothing yet.
        /// </summary>
        static BridgeEnds PlanEnds(EntityManager em, List<(float t, float height)> stops, int i, List<(Entity segment, float tOnSegment, float tOnRoad, float3 point)> crossings,
            Entity startNode, Entity startSplit, float startSplitT, Entity endNode, Entity endSplit, float endSplitT)
        {
            BridgeEnd At(Entity node, Entity split, float t) =>
                node != Entity.Null ? StandsAt(em, node, Entity.Null)
                : split != Entity.Null && OnSupport(em, split, t) ? BridgeEnd.Shared
                : BridgeEnd.New;

            BridgeEnd Between(float t)
            {
                foreach (var c in crossings)
                {
                    if (c.tOnRoad == t && OnSupport(em, c.segment, c.tOnSegment)) return BridgeEnd.Shared;
                }

                return BridgeEnd.New;
            }

            return new BridgeEnds(i == 1 ? At(startNode, startSplit, startSplitT) : BridgeEnd.Shared,
                i == stops.Count - 1 ? At(endNode, endSplit, endSplitT) : Between(stops[i].t));
        }

        /// <summary>
        /// The nodes where the road being built cut a kept span away from its supports (#1765): the joint stands on a new
        /// one, which the first piece that ends there pays for. Null outside <see cref="BuildRoad(EntityManager, Bezier3)"/>.
        /// </summary>
        static HashSet<Entity> s_NewSupports;

        /// <summary>Closer than this to a support a joint uses that one, metres (as <see cref="BridgeSplitRefusal"/>).</summary>
        const float AtSupport = 0.5f;

        /// <summary>Whether cutting a road <paramref name="length"/> metres long at <paramref name="t"/> cuts one of its spans away from the supports.</summary>
        static bool NewSupport(List<RoadBridgeSpan> spans, float t, float length)
        {
            if (spans == null) return false;
            foreach (RoadBridgeSpan s in spans)
            {
                if ((t - s.T0) * length > AtSupport && (s.T1 - t) * length > AtSupport) return true;
            }

            return false;
        }

        /// <summary>Whether a bridge has a support at <paramref name="t"/> of a segment already, or at the end of it a joint there would move to.</summary>
        static bool OnSupport(EntityManager em, Entity segment, float t)
        {
            DynamicBuffer<RoadBridgeSpan> spans = KeptBridges.Of(em, segment);
            if (!KeptBridges.Covers(spans, t)) return false;
            float length = em.GetComponentData<RoadSegment>(segment).Length;
            if (math.min(t, 1f - t) * length < RoadSpec.JunctionMergeRadius) return true;
            foreach (RoadBridgeSpan s in spans)
            {
                if (math.min(math.abs(t - s.T0), math.abs(s.T1 - t)) * length <= AtSupport) return true;
            }

            return false;
        }

        /// <summary>What stands at a node for a bridge that ends there: a pier or a landmark's deck, or nothing yet. <paramref name="self"/> does not count.</summary>
        static BridgeEnd StandsAt(EntityManager em, Entity node, Entity self)
        {
            if (!em.HasBuffer<NodeSegment>(node)) return BridgeEnd.New;
            if (s_NewSupports != null && s_NewSupports.Remove(node)) return BridgeEnd.New; // a span cut here just now: the first piece of the new road pays its support
            foreach (NodeSegment s in em.GetBuffer<NodeSegment>(node, isReadOnly: true))
            {
                if (s.Segment != self && em.Exists(s.Segment) && (em.HasComponent<LandmarkDeck>(s.Segment) || BridgeSupports.SpanMeets(em, s.Segment, node))) return BridgeEnd.Standing;
            }

            return BridgeEnd.New;
        }

        /// <summary>The ends of a built segment, for the price of its bridge.</summary>
        static BridgeEnds EndsOf(EntityManager em, Entity segment)
        {
            RoadSegment data = em.GetComponentData<RoadSegment>(segment);
            return new BridgeEnds(StandsAt(em, data.Start, segment), StandsAt(em, data.End, segment));
        }

        /// <summary>Whether trains of a section can run over a span that opens: not a maglev's guideway, whose stators run through, nor a vacuum tube, which is closed (#1765).</summary>
        public static bool CanOpen(CrossSection section)
        {
            RailCrossSection rail = RailSections.RailOf(section);
            return rail == null || RailRules.Current.LookOf(rail.Kind) == TrackLook.Ballasted;
        }

        /// <summary>
        /// Why nothing may join a bridge at <paramref name="t"/> of a segment, or null (#1765): the main span of an arch, a
        /// cable-stayed or a suspension bridge is one piece between its supports, and a span that opens moves. The city
        /// import joins as the map says.
        /// </summary>
        public static string BridgeSplitRefusal(EntityManager em, Entity segment, float t)
        {
            if (ImportsAsMapped || segment == Entity.Null || !em.HasBuffer<RoadBridgeSpan>(segment)) return null;
            DynamicBuffer<RoadBridgeSpan> spans = KeptBridges.Of(em, segment);
            float length = em.GetComponentData<RoadSegment>(segment).Length;
            foreach (RoadBridgeSpan s in spans)
            {
                bool whole = s.Type.IsMovable() || s.Type == BridgeType.Arch || s.Type == BridgeType.CableStayed || s.Type == BridgeType.Suspension;
                if (whole && (t - s.T0) * length > 0.5f && (s.T1 - t) * length > 0.5f) return BridgeRefusals.NoJunction;
            }

            return null;
        }

        // ------------------------------------------------------------------ what a road runs under

        /// <summary>What is wrong under the bridges over a road: how far it is short of the room it needs, metres, and whether it runs into a pier.</summary>
        struct UnderBridges
        {
            public float Short;
            public bool Pier;
        }

        /// <summary>
        /// A new road against the bridges it runs under, all along it and over its whole width (#1765): not only where
        /// centre lines cross, so one that slants or runs along under a deck, or ends there, keeps clear of its piers and its
        /// underside. A tunnel passes below; its own clash with foundations is the tunnel's (#1686).
        /// </summary>
        static void CheckUnderBridges(EntityManager em, RoadPlan plan, CrossSection section)
        {
            if (ImportsAsMapped || plan.Profile.Count < 2) return;
            UnderBridges under = Under(em, PlanPoints(plan), section, Entity.Null);
            if (under.Pier)
            {
                plan.Issue = RoadPlan.Problem.Pier;
            }
            else if (under.Short > OverheadClearance.Tolerance)
            {
                plan.Issue = RoadPlan.Problem.CrossingHeight;
                plan.ClearanceShort = under.Short;
            }
        }

        /// <summary>The planned road's centre line, a step apart; what is in a tunnel far below everything.</summary>
        static List<(float3 p, float3 dir)> PlanPoints(RoadPlan plan)
        {
            var points = new List<(float3 p, float3 dir)>();
            for (int k = 1; k < plan.Profile.Count; k++)
            {
                if (plan.PieceStarts.Contains(k)) continue;
                bool tunnel = k < plan.InTunnel.Count && (plan.InTunnel[k] || plan.InTunnel[k - 1]);
                Along(points, plan.Profile[k - 1], plan.Profile[k], tunnel);
            }

            return points;
        }

        /// <summary>Adds the points of a straight bit of road, a step apart; those in a tunnel far below everything.</summary>
        static void Along(List<(float3 p, float3 dir)> into, float3 a, float3 b, bool tunnel)
        {
            float3 dir = math.normalizesafe(new float3(b.x - a.x, 0f, b.z - a.z), new float3(0f, 0f, 1f));
            int steps = math.max(1, (int)math.ceil(math.distance(a.xz, b.xz) / UnderStep));
            for (int k = 0; k <= steps; k++)
            {
                float3 p = math.lerp(a, b, k / (float)steps);
                if (tunnel) p.y = float.MinValue;
                into.Add((p, dir));
            }
        }

        /// <summary>
        /// The bridges over a line of points of a road with this section. From an end level with a bridge the line is
        /// left alone until it is clear of every bridge there: a ramp comes down beside the deck it leaves.
        /// </summary>
        static UnderBridges Under(EntityManager em, List<(float3 p, float3 dir)> points, CrossSection section, Entity self)
        {
            var worst = new UnderBridges();
            if (points.Count == 0) return worst;
            float half = section.HalfWidth, needs = SectionClearance.Over(section), margin = BridgeRules.Current.PierMargin;
            float4 box = new float4(float.MaxValue, float.MaxValue, float.MinValue, float.MinValue);
            foreach ((float3 p, float3 _) in points) box = new float4(math.min(box.x, p.x), math.min(box.y, p.z), math.max(box.z, p.x), math.max(box.w, p.z));
            var bridges = new List<(RoadNear road, List<SupportBox> supports)>();
            var beams = new List<OverheadDeck>();
            foreach ((Entity other, RoadSegment data) in SegmentsNear(em, Padded(box, half + WidestHalf)))
            {
                if (other == self || !data.Vertical.Elevates() || !em.HasBuffer<RoadBridgeSpan>(other) || (self != Entity.Null && SameStructure(em, self, other))) continue;
                float wide = KeptBridges.DeckHalf(em, other, SegmentCrossSection.HalfWidth(em, other));
                var supports = new List<SupportBox>();
                if (!IsCarriedDeck(em, other, out _))
                {
                    BridgeSupports.Of(em, other, data, wide, supports);
                    BridgeSupports.Beams(em, other, data, wide, beams);
                }

                bridges.Add((new RoadNear { Entity = other, Data = data, Half = math.max(1f, wide - 0.5f), Bounds = data.Curve.BoundsXZ() }, supports));
            }

            if (bridges.Count == 0) return worst;
            var strips = new List<PierRoom.Strip>();
            PierRoom.Strips(section, PlacedPier.HalfAcross, strips);
            var at = new UnderBridges[points.Count];
            var ramp = new bool[points.Count];
            bool startsLevel = false, endsLevel = false;
            for (int i = 0; i < points.Count; i++)
            {
                (float3 p, float3 dir) = points[i];
                if (p.y == float.MinValue) continue;
                foreach ((RoadNear road, List<SupportBox> supports) in bridges)
                {
                    if (Beside(p, dir, half, UnderStep * 0.5f, road, out float t, out float sine))
                    {
                        float deck = road.Data.Curve.Position(t).y;
                        bool level = math.abs(p.y - deck) <= LandmarkDeckJoinHeight;
                        ramp[i] |= level;
                        startsLevel |= level && i == 0;
                        endsLevel |= level && i == points.Count - 1;
                        if (!level && p.y < deck && KeptBridges.Covers(KeptBridges.Of(em, road.Entity), t))
                        {
                            float along = half * math.sqrt(math.max(0f, 1f - sine * sine)) + UnderStep * 0.5f;
                            float shortBy = p.y + needs - KeptBridges.LowestUnderside(em, road.Entity, road.Data, t, sine >= SlantedSine ? KeptBridges.HalfAlong(half, sine) : along);
                            if (shortBy > OverheadClearance.Tolerance)
                            {
                                ramp[i] = true;
                                at[i].Short = math.max(at[i].Short, shortBy);
                            }
                        }
                    }

                    foreach (SupportBox s in supports)
                    {
                        if (p.y >= s.Top - LandmarkDeckJoinHeight || !Meets(s, p, dir, half, strips, margin)) continue;
                        ramp[i] = true;
                        at[i].Pier = true;
                    }
                }
            }

            // A portal's beam and a column's head hang lower than the deck on them; the beam reaches past it.
            for (int i = 0; beams.Count > 0 && i < points.Count; i++)
            {
                (float3 p, float3 dir) = points[i];
                if (p.y == float.MinValue) continue;
                var box1 = new PlanBox(new System.Numerics.Vector2(p.x, p.z), new System.Numerics.Vector2(dir.x, dir.z), UnderStep * 0.5f, half);
                foreach (OverheadDeck beam in beams)
                {
                    float shortBy = p.y + needs - beam.Underside;
                    if (p.y >= beam.Underside || shortBy <= OverheadClearance.Tolerance || !PlanBox.Overlap(box1, beam.Plan)) continue;
                    ramp[i] = true;
                    at[i].Short = math.max(at[i].Short, shortBy);
                }
            }

            int first = 0, last = points.Count - 1;
            while (startsLevel && first <= last && ramp[first]) first++;
            while (endsLevel && last >= first && ramp[last]) last--;
            for (int i = first; i <= last; i++)
            {
                worst.Short = math.max(worst.Short, at[i].Short);
                worst.Pier |= at[i].Pier;
            }

            return worst;
        }

        /// <summary>
        /// Whether a road at a point runs into a support: an ordinary pier keeps the margin from the whole road where the road
        /// crosses the bridge, and stands beside it where the two run along each other; a placed leg may stand on its
        /// median or its footway, off what vehicles use.
        /// </summary>
        static bool Meets(in SupportBox s, float3 p, float3 dir, float half, List<PierRoom.Strip> strips, float margin)
        {
            float3 right = Bezier3.RightOf(dir);
            var d = new float2(s.Plan.Centre.X - p.x, s.Plan.Centre.Y - p.z);
            float2 axis = new float2(s.Plan.Axis.X, s.Plan.Axis.Y), wide = new float2(axis.y, -axis.x);
            float along = math.abs(math.dot(d, dir.xz)), across = math.dot(d, right.xz);
            float reachAlong = s.Plan.HalfAlong * math.abs(math.dot(axis, dir.xz)) + s.Plan.HalfAcross * math.abs(math.dot(wide, dir.xz));
            if (along >= reachAlong + UnderStep * 0.5f) return false;
            float reach = s.Plan.HalfAlong * math.abs(math.dot(axis, right.xz)) + s.Plan.HalfAcross * math.abs(math.dot(wide, right.xz));
            if (!s.Placed)
            {
                bool crosses = math.abs(math.dot(axis, right.xz)) >= SlantedSine;
                return math.abs(across) < half + reach + (crosses ? margin : 0f) - 0.05f;
            }

            foreach (PierRoom.Strip strip in strips)
            {
                if (across > strip.From + 0.05f && across < strip.To - 0.05f) return true;
            }

            return false;
        }
    }
}
