using System;
using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Underground;
using OpenSquare.Simulation.Underground;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Vector3 = System.Numerics.Vector3;

namespace OpenSquare.Simulation.Roads
{
    /// <summary>What changing how a line comes to a built tunnel's mouth would do (#1763), changing nothing.</summary>
    public sealed class TunnelMouthChange
    {
        /// <summary>Why it cannot be, an English text marked for translation; null when it can.</summary>
        public string Problem;

        /// <summary>Only not now: other works are in the way.</summary>
        public bool Busy;

        /// <summary>The mouth: a tunnelled segment and which end of it.</summary>
        public Entity Segment;
        public bool AtEnd;

        /// <summary>How the line comes to it now, and will.</summary>
        public MouthApproach From, To;

        /// <summary>What the game would pick there; Auto where that was not looked at, as nothing can be changed.</summary>
        public MouthApproach Pick;

        /// <summary>Metres of tunnel built before the mouth, or taken down behind it; 0 where only the entrance is rebuilt.</summary>
        public float Metres;

        /// <summary>The entrance it gets, with its hood.</summary>
        public TunnelPortalKind Kind;
        public float Hood;

        /// <summary>Its price, and the days it takes at the game's construction speed.</summary>
        public long Cents;
        public int Days;

        /// <summary>The road from the mouth to where it will be, segment by segment: outwards for a tunnel made longer, else inwards.</summary>
        internal List<RoadNetworkEditor.MouthLeg> Legs;
        internal float Along;

        /// <summary>The hillside as it was before the cutting, by x and z; and the way out of the mouth.</summary>
        internal Func<float2, float> Natural;
        internal float2 Way;
        
        /// <summary>How deep the road or rails run where the bore has its cover, metres.</summary>
        internal float CoverFrom;
    }

    public static partial class RoadNetworkEditor
    {
        // ------------------------------------------------------------------ a road being planned

        /// <summary>The tunnels of a planned road with their mouths in the ground (#1763): the points of each piece that are in one, and each group of pieces a tunnel runs through as one.</summary>
        sealed class TunnelMouthPlans
        {
            /// <summary>By the stop a piece ends at; null for one too short to plan.</summary>
            public bool[][] Tunnel;
            public readonly List<TunnelMouthPlan> Groups = new List<TunnelMouthPlan>();
            int m_Next;

            /// <summary>The next group along the road; null when there are no more.</summary>
            public TunnelMouthPlan Next() => m_Next < Groups.Count ? Groups[m_Next++] : null;
        }

        /// <summary>Finds a planned road's tunnels and puts their mouths where the ground and the player want them. The pieces are the ones <see cref="Plan"/> goes through;
        /// <paramref name="depth"/>, when over 0, is how deep the tunnel starts instead of the bores' own depth (<see cref="RoadPlan.DipFrom"/>).</summary>
        static TunnelMouthPlans PlaceMouths(EntityManager em, TerrainMap map, in Bezier3 curve, List<(float t, float height)> stops, HashSet<float> dives, CrossSection section,
            RoadVerticalMode mode, float maxGrade, DigMethod? dig, in TunnelWish wish, float depth, Entity startNode, Entity startSplit, Entity endNode, Entity endSplit)
        {
            var plans = new TunnelMouthPlans { Tunnel = new bool[stops.Count][] };
            bool freeStart = startSplit == Entity.Null && ArmsOf(em, startNode) <= 1, freeEnd = endSplit == Entity.Null && ArmsOf(em, endNode) <= 1;
            TunnelOverhead overhead = UndergroundTunnels.OverheadOf(section, wish);
            bool wide = UndergroundTunnels.WideOf(section, wish);
            TunnelMouthPlan group = null;
            bool first = true;
            for (int i = 1; i < stops.Count; i++)
            {
                if (stops[i].t - stops[i - 1].t < 1e-4f) continue;
                float3[] profile = PieceProfile(map, curve.Sub(stops[i - 1].t, stops[i].t), stops[i - 1].height, stops[i].height, mode, maxGrade);
                bool[] tunnel = UndergroundTunnels.InTunnel(map, profile, section, dig, wish.Form, overhead, wide, depth: depth);
                plans.Tunnel[i] = tunnel;
                if (group == null) plans.Groups.Add(group = new TunnelMouthPlan());
                group.Add(profile, tunnel);
                if (i < stops.Count - 1 && dives.Contains(stops[i].t)) continue;
                group.Place(map, section, dig, wish, first && freeStart, i == stops.Count - 1 && freeEnd, depth);
                group = null;
                first = false;
            }

            group?.Place(map, section, dig, wish, first && freeStart, freeEnd, depth);   // the last piece was too short to plan
            return plans;
        }

        static int ArmsOf(EntityManager em, Entity node) => node == Entity.Null || !em.HasBuffer<NodeSegment>(node) ? 0 : em.GetBuffer<NodeSegment>(node, isReadOnly: true).Length;

        /// <summary>Keeps on a new piece of tunnel which of its mouths go straight into the hillside.</summary>
        static void KeepApproaches(EntityManager em, Entity segment, MouthApproach start, MouthApproach end)
        {
            if (start != MouthApproach.Straight && end != MouthApproach.Straight) return;
            TunnelRunning running = TunnelRunning.Of(em, segment);
            if (start == MouthApproach.Straight) running.ApproachStart = start;
            if (end == MouthApproach.Straight) running.ApproachEnd = end;
            TunnelRunning.Put(em, segment, running);
        }

        // ------------------------------------------------------------------ a built mouth

        /// <summary>A segment on the way from a mouth: which end is nearest the mouth, and the metres along to its two ends.</summary>
        internal struct MouthLeg
        {
            public Entity Segment;
            public bool Forward;
            public float From, To;
        }

        /// <summary>A tunnel is at least this long after works on its mouth, metres.</summary>
        const float LeastTunnel = 12f;

        /// <summary>A mouth moved by less than this stays at its node, and one this near another node goes to it, metres.</summary>
        const float LeastMove = 3f;

        // TRANSLATORS: Why the way to a tunnel's entrance cannot be changed: with a cutting dug down to it, hardly any tunnel would remain
        static readonly string s_TooLittleTunnel = Translations.Mark("Too little of the tunnel would be left for a cutting there.");
        // TRANSLATORS: Why the way to a tunnel's entrance cannot be changed: another road or track runs over the works
        static readonly string s_CrossedThere = Translations.Mark("Another road or track crosses there: it is in the way of the works.");
        // TRANSLATORS: Why the way to a tunnel's entrance cannot be changed: two roads or tracks lie in one tunnel
        static readonly string s_SharedTunnel = Translations.Mark("Two lines share this tunnel: its entrances stay as they are.");

        /// <summary>
        /// What changing the way a line comes to a built mouth would do, cost and take: <see cref="MouthApproach.Auto"/> asks for what the
        /// game picks for the ground. In a cutting's place the tunnel is built on to the hill's foot and the earth put back; the other
        /// way round its first metres are taken down and a cutting dug to where the bore has its cover.
        /// </summary>
        public static TunnelMouthChange PlanMouthChange(EntityManager em, Entity segment, bool atEnd, MouthApproach asked, TunnelRules rules, bool working = false)
        {
            var change = new TunnelMouthChange { Segment = segment, AtEnd = atEnd };
            RoadTunnel how = em.GetComponentData<RoadTunnel>(segment);
            TunnelRunning running = TunnelRunning.Of(em, segment);
            bool straight = (atEnd ? running.ApproachEnd : running.ApproachStart) == MouthApproach.Straight;
            change.From = change.To = straight ? MouthApproach.Straight : MouthApproach.Cutting;
            if (!MapSession.HasMap)
            {
                change.Problem = Translations.Mark("There is no map.");
                return change;
            }

            if (!how.Stretch)
            {
                change.Problem = Translations.Mark("This old tunnel is one piece with its approaches: build it again for that.");
                return change;
            }

            if (how.UnderConstruction || em.HasComponent<RoadWorks>(segment))
            {
                change.Problem = Translations.Mark("Works are under way in the tunnel.");
                change.Busy = true;
                return change;
            }

            if ((atEnd ? running.EndUntilMs : running.StartUntilMs) != 0 || (!working && (atEnd ? running.ApproachEndUntilMs : running.ApproachStartUntilMs) != 0))
            {
                change.Problem = Translations.Mark("This entrance is being rebuilt already.");
                change.Busy = true;
                return change;
            }

            if (UndergroundTunnels.DeckSplitRefusal(em, segment) != null || Shares(em, segment))
            {
                change.Problem = s_SharedTunnel;
                return change;
            }

            TerrainMap map = MapSession.Current;
            CrossSection section = SegmentCrossSection.Read(em, segment);
            float from = UndergroundTunnels.TunnelFrom(section, how);
            RoadSegment data = em.GetComponentData<RoadSegment>(segment);
            Entity node = atEnd ? data.End : data.Start;
            List<MouthLeg> inwards = Walk(em, node, segment, section, atEnd, tunnel: true, 110f, out _);
            List<MouthLeg> outwards = Walk(em, node, segment, section, atEnd, tunnel: false, TunnelMouthPlacing.Farthest + 20f, out bool open);
            if (inwards.Count == 0)
            {
                change.Problem = s_TooLittleTunnel;
                return change;
            }

            // The line from inside the tunnel out through the mouth, and the hillside over it: what a cutting took from it is taken from beside the cutting.
            var route = new List<Vector3>();
            for (int i = inwards.Count - 1; i >= 0; i--) Append(em, route, inwards[i], outward: false);
            float[] sofar = LineTunnelPlanner.Along(route);
            float mouth = sofar[sofar.Length - 1];
            foreach (MouthLeg leg in outwards) Append(em, route, leg, outward: true);
            float[] along = LineTunnelPlanner.Along(route);
            Vector3 at = LineTunnelPlanner.At(route, along, mouth), behind = LineTunnelPlanner.At(route, along, math.max(0f, mouth - 4f));
            float2 origin = new float2(at.X, at.Z), way = math.normalizesafe(origin - new float2(behind.X, behind.Z), new float2(0f, 1f));
            change.Way = way;
            change.CoverFrom = from;
            change.Natural = straight ? p => map.HeightAt(p) : NaturalGround(map, origin, way, section.HalfWidth, math.max(from, map.HeightAt(origin) - at.Y));
            Func<float2, float> natural = change.Natural;
            var site = new MouthSite
            {
                Route = route, Along = along, Mouth = mouth, Outwards = 1, Limit = along[along.Length - 1], OpenLimit = open, From = from, Method = how.Method,
                Surface = (x, z) => natural(new float2(x, z)), Water = UndergroundTunnels.WaterAt,
            };
            if (straight)
            {
                // Where its cutting would end: the bore has its cover.
                float s = mouth;
                while (s > 0f && Under(natural, route, along, s) < from) s -= 0.5f;
                if (s < LeastTunnel)
                {
                    if (asked != MouthApproach.Straight) change.Problem = s_TooLittleTunnel;
                    else change.Problem = Translations.Mark("The entrance is like that already.");
                    return change;
                }

                site.Mouth = s;
            }

            MouthPlace place = TunnelMouthPlacing.Place(site, asked, rules.Mouths);
            change.Pick = asked == MouthApproach.Auto ? place.Approach : TunnelMouthPlacing.Place(site, MouthApproach.Auto, rules.Mouths).Approach;
            change.To = place.Approach;
            if (place.Problem != null && !straight)
            {
                change.Problem = place.Problem;
                return change;
            }

            if (straight ? asked == MouthApproach.Straight || place.Approach == MouthApproach.Straight : place.Approach != MouthApproach.Straight)
            {
                change.To = change.From;
                change.Problem = Translations.Mark("The entrance is like that already.");
                return change;
            }

            float metres = straight ? mouth - site.Mouth : math.max(0f, place.Along - mouth);
            change.Legs = straight ? inwards : outwards;
            metres = Snap(em, change.Legs, metres, straight, natural);
            change.Metres = change.Along = metres;
            change.Problem = InTheWay(em, change, out change.Busy);
            if (change.Problem != null) return change;

            // The entrance at the new mouth: the one it has, where it can stand there.
            change.Kind = atEnd ? how.PortalEnd : how.PortalStart;
            change.Hood = atEnd ? how.HoodEnd : how.HoodStart;
            TunnelUse use = UndergroundTunnels.UseOf(section);
            bool moves = change.To == MouthApproach.Straight
                ? change.Kind == TunnelPortalKind.Auto || change.Kind == TunnelPortalKind.Sloped || TunnelPortals.OnRamp(change.Kind)
                : change.Kind == TunnelPortalKind.Auto || change.Kind == TunnelPortalKind.CliffFace;
            if (moves)
            {
                float2 inside = origin - way * 3f;
                bool cliff = change.To == MouthApproach.Straight && place.FaceSlope >= TunnelPortals.CliffSlope && GroundModel.Current.DigClassAt(inside.x, inside.y, 3f) != DigClass.Soil;
                change.Kind = cliff && TunnelPortals.Allows(use, TunnelPortalKind.CliffFace) ? TunnelPortalKind.CliffFace
                    : use == TunnelUse.VacuumTube ? TunnelPortalKind.TubeCollar : TunnelPortalKind.Headwall;
            }

            TunnelSection bores = UndergroundTunnels.SectionOf(em, segment, section, how, data.Length);
            double earth = metres < LeastMove ? 0.0 : straight ? OpenGround(em, change, map, section.HalfWidth) : Refill(change, map, origin, section.HalfWidth, apply: false).Cost;
            change.Cents = TunnelMouthWorks.CostCents(rules, DigRates.Current, use, change.To == MouthApproach.Straight, metres, bores.TotalWidth, bores.OuterHeight,
                (long)math.round(earth * 100.0), TunnelEntranceWorks.PriceCents(rules, use, change.Kind, change.Hood, bores.TotalWidth));
            // Works on a standing tunnel go at the game's construction speed, like building one.
            change.Days = ConstructionSpeeds.NowDays(TunnelMouthWorks.Days(rules, metres));
            return change;
        }

        /// <summary>
        /// Changes a mouth as <see cref="PlanMouthChange"/> found: the segments between the old mouth and the new become tunnel, or stop
        /// being one, and the ground is put back over them or cut open. The tunnel's parts keep their shares of its upkeep and equipment by length.
        /// </summary>
        public static void ChangeMouth(EntityManager em, TunnelMouthChange change, TunnelRules rules)
        {
            var touched = new HashSet<Entity>();
            Entity segment = change.Segment;
            bool atEnd = change.AtEnd, toStraight = change.To == MouthApproach.Straight;
            RoadSegment data = em.GetComponentData<RoadSegment>(segment);
            touched.Add(data.Start);
            touched.Add(data.End);
            float2 origin = em.GetComponentData<RoadNode>(atEnd ? data.End : data.Start).Position.xz;
            CrossSection section = SegmentCrossSection.Read(em, segment);
            RoadTunnel how = em.GetComponentData<RoadTunnel>(segment);
            float width = UndergroundTunnels.SectionOf(em, segment, section, how, data.Length).TotalWidth;
            Entity last = segment;   // the piece that opens at the new mouth
            if (change.Along >= LeastMove)
            {
                Underground.PathTunnelHours? hours = em.HasComponent<Underground.PathTunnelHours>(segment) ? em.GetComponentData<Underground.PathTunnelHours>(segment) : (Underground.PathTunnelHours?)null;
                var pieces = new List<Entity>();
                Entity kept = Entity.Null;
                foreach (MouthLeg leg in change.Legs)
                {
                    if (leg.From >= change.Along - 0.01f)
                    {
                        if (kept == Entity.Null) kept = leg.Segment;
                        break;
                    }

                    if (leg.To <= change.Along + 0.01f)
                    {
                        pieces.Add(leg.Segment);
                        continue;
                    }

                    // The mouth comes on this one: it is cut there, and the part nearer the old mouth changes.
                    RoadSegment cut = em.GetComponentData<RoadSegment>(leg.Segment);
                    float share = (change.Along - leg.From) / (leg.To - leg.From);
                    var arc = new ArcLength(cut.Curve);
                    Entity middle = SplitSegment(em, leg.Segment, arc.TAt(arc.Length * (leg.Forward ? share : 1f - share)), touched);
                    Entity left = SegmentBetween(em, middle, cut.Start), right = SegmentBetween(em, middle, cut.End);
                    pieces.Add(leg.Forward ? left : right);
                    kept = leg.Forward ? right : left;
                    break;
                }

                if (toStraight)
                {
                    TunnelRunning running = TunnelRunning.Of(em, segment);
                    if (atEnd) (running.ApproachEnd, running.ApproachEndUntilMs) = (MouthApproach.Auto, 0);
                    else (running.ApproachStart, running.ApproachStartUntilMs) = (MouthApproach.Auto, 0);
                    TunnelRunning.Put(em, segment, running);
                    TakeEntrance(em, segment, atEnd, rules, width);
                    foreach (Entity piece in pieces)
                    {
                        RemoveRoadWalls(em, piece);
                        RoadSegment p = em.GetComponentData<RoadSegment>(piece);
                        p.Vertical = RoadVerticalMode.ConstantSlopeTunnel;
                        em.SetComponentData(piece, p);
                        SegmentCrossSection.Write(em, piece, section);
                        RoadTunnel part = how;
                        double share = p.Length / math.max(1.0, data.Length);
                        part.UpkeepPerYearCents = (long)math.round(how.UpkeepPerYearCents * share);
                        part.LoadKw = (float)(how.LoadKw * share);
                        part.EquipmentCents = (long)math.round(how.EquipmentCents * share);
                        part.PortalsCents = 0;
                        (part.PortalStart, part.PortalEnd, part.HoodStart, part.HoodEnd) = (TunnelPortalKind.Auto, TunnelPortalKind.Auto, 0f, 0f);
                        if (em.HasComponent<RoadTunnel>(piece)) em.SetComponentData(piece, part);
                        else em.AddComponentData(piece, part);
                        if (hours is Underground.PathTunnelHours h) em.AddComponentData(piece, h);
                        touched.Add(p.Start);
                        touched.Add(p.End);
                        last = piece;
                    }

                    Refill(change, MapSession.Current, origin, section.HalfWidth, apply: true);
                }
                else
                {
                    // The road before the mouth goes on into the hill as it is there; with none, as the tunnel is.
                    CrossSection open = section;
                    bool walls = false;
                    if (Walk(em, atEnd ? data.End : data.Start, segment, section, atEnd, tunnel: false, 1f, out _) is List<MouthLeg> before && before.Count > 0)
                    {
                        open = SegmentCrossSection.Read(em, before[0].Segment);
                        walls = IsWalled(em, before[0].Segment);
                    }

                    last = kept;
                    foreach (Entity piece in pieces)
                    {
                        if (em.HasComponent<TunnelRunning>(piece)) em.RemoveComponent<TunnelRunning>(piece);
                        if (em.HasComponent<Underground.PathTunnelHours>(piece)) em.RemoveComponent<Underground.PathTunnelHours>(piece);
                        em.RemoveComponent<RoadTunnel>(piece);
                        RoadSegment p = em.GetComponentData<RoadSegment>(piece);
                        p.Vertical = RoadVerticalMode.ConstantSlopeElevated;
                        em.SetComponentData(piece, p);
                        SegmentCrossSection.Write(em, piece, open);
                        TerraformResult grading = default;
                        RoadGrading.StructureResult structures = default;
                        GradeSegment(em, piece, open.HalfWidth, open.TotalWidth, TerraformContext.Game, ref grading, ref structures, newRoad: true, walls: walls);
                        touched.Add(p.Start);
                        touched.Add(p.End);
                    }
                }
            }

            RoadTunnel mouth = em.GetComponentData<RoadTunnel>(last);
            TunnelUse use = UndergroundTunnels.UseOf(section);
            mouth.PortalsCents = Math.Max(0, mouth.PortalsCents - (last == segment ? TunnelEntranceWorks.PriceCents(rules, use, atEnd ? mouth.PortalEnd : mouth.PortalStart, atEnd ? mouth.HoodEnd : mouth.HoodStart, width) : 0))
                + TunnelEntranceWorks.PriceCents(rules, use, change.Kind, change.Hood, width);
            if (atEnd) (mouth.PortalEnd, mouth.HoodEnd) = (change.Kind, change.Hood);
            else (mouth.PortalStart, mouth.HoodStart) = (change.Kind, change.Hood);
            em.SetComponentData(last, mouth);
            TunnelRunning now = TunnelRunning.Of(em, last);
            if (atEnd) (now.ApproachEnd, now.ApproachEndUntilMs) = (toStraight ? MouthApproach.Straight : MouthApproach.Auto, 0);
            else (now.ApproachStart, now.ApproachStartUntilMs) = (toStraight ? MouthApproach.Straight : MouthApproach.Auto, 0);
            TunnelRunning.Put(em, last, now);
            Commit(em, touched);
        }

        /// <summary>Takes the entrance, and its price, off a segment's end that goes on underground now.</summary>
        static void TakeEntrance(EntityManager em, Entity segment, bool atEnd, TunnelRules rules, float width)
        {
            RoadTunnel t = em.GetComponentData<RoadTunnel>(segment);
            TunnelUse use = UndergroundTunnels.UseOf(SegmentCrossSection.Read(em, segment));
            t.PortalsCents = Math.Max(0, t.PortalsCents - TunnelEntranceWorks.PriceCents(rules, use, atEnd ? t.PortalEnd : t.PortalStart, atEnd ? t.HoodEnd : t.HoodStart, width));
            if (atEnd) (t.PortalEnd, t.HoodEnd) = (TunnelPortalKind.Auto, 0f);
            else (t.PortalStart, t.HoodStart) = (TunnelPortalKind.Auto, 0f);
            em.SetComponentData(segment, t);
        }

        /// <summary>Whether another road or track lies in the same tunnel (#34).</summary>
        static bool Shares(EntityManager em, Entity segment)
        {
            if (em.HasComponent<SharedStructure>(segment)) return true;
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<SharedStructure>());
            using NativeArray<SharedStructure> all = query.ToComponentDataArray<SharedStructure>(Allocator.Temp);
            foreach (SharedStructure s in all)
            {
                if (s.Host == segment) return true;
            }

            return false;
        }

        /// <summary>
        /// The segments that go on from a mouth, in the tunnel (from <paramref name="segment"/> itself) or before it, as far as they are one line with it:
        /// the same lanes the same way round, with nothing else meeting them. <paramref name="open"/>: the line ends there, and nothing goes on.
        /// </summary>
        static List<MouthLeg> Walk(EntityManager em, Entity node, Entity segment, CrossSection section, bool atEnd, bool tunnel, float most, out bool open)
        {
            var legs = new List<MouthLeg>();
            bool forward = tunnel ? !atEnd : atEnd;
            float along = 0f;
            Entity at = node, came = tunnel ? Entity.Null : segment;
            open = false;
            while (along < most)
            {
                Entity next = Entity.Null;
                if (tunnel && came == Entity.Null)
                {
                    next = segment;
                }
                else
                {
                    DynamicBuffer<NodeSegment> arms = em.GetBuffer<NodeSegment>(at, isReadOnly: true);
                    if (arms.Length == 1) open = true;
                    if (arms.Length != 2) break;
                    next = arms[0].Segment == came ? arms[1].Segment : arms[0].Segment;
                }

                RoadSegment s = em.GetComponentData<RoadSegment>(next);
                if ((forward ? s.Start : s.End) != at || em.HasComponent<LandmarkDeck>(next) || em.HasComponent<SharedStructure>(next) || em.HasComponent<TunnelHall>(next)) break;
                if (tunnel ? !UndergroundTunnels.IsStretch(em, next) : s.Vertical == RoadVerticalMode.FollowTerrain || em.HasComponent<RoadTunnel>(next) || em.HasBuffer<RoadBridgeSpan>(next) && em.GetBuffer<RoadBridgeSpan>(next, isReadOnly: true).Length > 0) break;
                if (next != segment && !SameLanes(section, SegmentCrossSection.Read(em, next))) break;
                float length = 0f;
                float3[] points = RoadGrading.CurveProfile(s.Curve);
                for (int k = 1; k < points.Length; k++) length += math.distance(points[k - 1].xz, points[k].xz);
                legs.Add(new MouthLeg { Segment = next, Forward = forward, From = along, To = along + length });
                along += length;
                at = forward ? s.End : s.Start;
                came = next;
                if (at == node) break;   // a ring
            }

            return legs;
        }

        static bool SameLanes(CrossSection a, CrossSection b)
        {
            if (a.Lanes.Count != b.Lanes.Count || a.Network != b.Network || math.abs(a.TotalWidth - b.TotalWidth) > 0.05f) return false;
            for (int i = 0; i < a.Lanes.Count; i++)
            {
                if (a.Lanes[i].Type != b.Lanes[i].Type || a.Lanes[i].Direction != b.Lanes[i].Direction || math.abs(a.Lanes[i].Width - b.Lanes[i].Width) > 0.05f) return false;
            }

            return true;
        }

        /// <summary>Adds a leg's points to the line that runs out of the tunnel; <paramref name="outward"/>: the leg was walked that way.</summary>
        static void Append(EntityManager em, List<Vector3> route, in MouthLeg leg, bool outward)
        {
            float3[] points = RoadGrading.CurveProfile(em.GetComponentData<RoadSegment>(leg.Segment).Curve);
            if (leg.Forward != outward) Array.Reverse(points);
            for (int k = route.Count > 0 ? 1 : 0; k < points.Length; k++) route.Add(new Vector3(points[k].x, points[k].y, points[k].z));
        }

        /// <summary>The hillside before a mouth as it was without the cutting: the map's own ground, moved by what the player moved it beside the cutting.</summary>
        internal static Func<float2, float> NaturalGround(TerrainMap map, float2 origin, float2 way, float half, float depth)
        {
            float2 right = new float2(way.y, -way.x);
            float side = half + 2f * depth + 4f, sum = 0f;
            for (int k = 0; k < 3; k++)
            {
                float2 p = origin + way * (6f * k);
                for (int sign = -1; sign <= 1; sign += 2)
                {
                    float2 q = p + right * (side * sign);
                    sum += map.HeightAt(q) - map.BaseHeightAt(q);
                }
            }

            float moved = sum / 6f;
            return p =>
            {
                float ground = map.HeightAt(p);
                return math.dot(p - origin, way) > -4f ? math.max(ground, map.BaseHeightAt(p) + moved) : ground;
            };
        }

        static float Under(Func<float2, float> ground, List<Vector3> route, float[] along, float s)
        {
            Vector3 p = LineTunnelPlanner.At(route, along, s);
            return ground(new float2(p.X, p.Z)) - p.Y;
        }

        /// <summary>
        /// Where along the legs the new mouth stands, metres from the old one: at a node when one is near enough that only a scrap of road would lie
        /// between, and else where it was found. 0 when it hardly moves.
        /// </summary>
        static float Snap(EntityManager em, List<MouthLeg> legs, float metres, bool inwards, Func<float2, float> ground)
        {
            if (metres < LeastMove) return 0f;
            foreach (MouthLeg leg in legs)
            {
                if (metres > leg.To) continue;
                if (metres - leg.From < LeastMove) return leg.From;
                if (leg.To - metres >= TunnelMouthPlacing.LeastGap) return metres;
                RoadSegment s = em.GetComponentData<RoadSegment>(leg.Segment);
                float3 end = leg.Forward ? s.Curve.D : s.Curve.A;
                // Further in there is only more over it; further out the road must not lie on top of the ground.
                if (inwards || math.abs(ground(end.xz) - end.y) < TunnelMouthPlacing.EndDepth) return leg.To;
                return math.max(leg.From + LeastMove, math.min(metres, leg.To - LeastMove));
            }

            return legs.Count > 0 ? math.min(metres, legs[legs.Count - 1].To) : 0f;
        }

        /// <summary>What is in the way of the works between the old mouth and the new one, or null.</summary>
        static string InTheWay(EntityManager em, TunnelMouthChange change, out bool busy)
        {
            busy = false;
            if (change.Along < LeastMove) return null;
            foreach (MouthLeg leg in change.Legs)
            {
                if (leg.From >= change.Along - 0.01f) break;
                if (em.HasComponent<RoadWorks>(leg.Segment))
                {
                    busy = true;
                    return Translations.Mark("Works are under way in the tunnel.");
                }

                RoadSegment s = em.GetComponentData<RoadSegment>(leg.Segment);
                float share = math.saturate((change.Along - leg.From) / math.max(0.01f, leg.To - leg.From));
                for (int k = 0; k <= 4; k++)
                {
                    float t = share * k / 4f;
                    if (!leg.Forward) t = 1f - t;
                    if ((Stations.PlatformGuard.SplitRefusal(em, leg.Segment, t) ?? Freight.FreightGuard.SplitRefusal(em, leg.Segment, t)) is string stop) return stop;
                }

                foreach ((Entity other, float tOther, float tOwn, float3 _) in CollectCrossings(em, s.Curve, s.Length, s.Start, s.End))
                {
                    if (other == leg.Segment || (leg.Forward ? tOwn > share + 0.05f : tOwn < 1f - share - 0.05f)) continue;
                    RoadSegment o = em.GetComponentData<RoadSegment>(other);
                    if (o.Start == s.Start || o.Start == s.End || o.End == s.Start || o.End == s.End) continue;
                    if (RoadHeight(em, other, o, tOther) > s.Curve.Position(tOwn).y) return s_CrossedThere;
                }
            }

            return null;
        }

        /// <summary>Puts the hillside back over the tunnel built in a cutting, between the old mouth and the new one.</summary>
        internal static TerraformResult Refill(TunnelMouthChange change, TerrainMap map, float2 origin, float half, bool apply)
        {
            if (change.Along < LeastMove) return default;
            float2 way = change.Way, right = new float2(way.y, -way.x);
            float side = half + 1.5f * change.CoverFrom + 3f, far = change.Along - 0.5f;
            float2 a = origin - way * 4f, b = origin + way * far;
            float4 bounds = new float4(math.min(a, b) - math.abs(right) * side, math.max(a, b) + math.abs(right) * side);
            Func<float2, float> natural = change.Natural;
            // The hillside is read before any of it is moved: beside the cutting it stays as it is, so moving it does not change what is read.
            return Terraformer.GradeArea(map, bounds, (p, ground) =>
            {
                float out1 = math.dot(p - origin, way);
                if (out1 < -4f || out1 > far || math.abs(math.dot(p - origin, right)) > side) return ground;
                return math.max(ground, natural(p));
            }, TerraformContext.Game, apply: apply);
        }

        /// <summary>What opening the ground over the tunnel's first metres costs, euros.</summary>
        static double OpenGround(EntityManager em, TunnelMouthChange change, TerrainMap map, float half)
        {
            double cost = 0.0;
            foreach (MouthLeg leg in change.Legs)
            {
                if (leg.From >= change.Along - 0.01f) break;
                RoadSegment s = em.GetComponentData<RoadSegment>(leg.Segment);
                float share = math.saturate((change.Along - leg.From) / math.max(0.01f, leg.To - leg.From));
                Bezier3 piece = leg.Forward ? s.Curve.Sub(0f, share) : s.Curve.Sub(1f - share, 1f);
                float3[] profile = RoadGrading.CurveProfile(piece);
                cost += RoadGrading.GradeOutsideTunnels(map, profile, null, null, half, TerraformContext.Game, apply: false).Cost;
            }

            return cost;
        }
    }
}
