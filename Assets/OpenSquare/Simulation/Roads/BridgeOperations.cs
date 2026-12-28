using System;
using System.Collections.Generic;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transport;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Roads
{
    /// <summary>
    /// Bridges as wholes (#1765, docs/ROADS.md "Bridge upkeep"): the bridged segments that run into each other end to end
    /// and the decks they carry (<see cref="BridgeStretches"/>), as <c>TunnelOperationsSystem.Tunnel</c> is for tunnels.
    /// Upkeep, works, limits, the card and the console all go by these. The state is kept by segment
    /// (<see cref="BridgeUpkeepSession"/>), so that splitting or joining roads needs no numbering of bridges.
    /// Deterministic: everything in persistent-id order.
    /// </summary>
    public static partial class BridgeOperations
    {
        /// <summary>One segment's part of a bridge.</summary>
        public sealed class Piece
        {
            public Entity Segment;
            public ulong Id;
            public CrossSection Section;

            /// <summary>Metres of it on spans, and across it.</summary>
            public float Length, Width;

            /// <summary>Its deck, square metres; of it, on spans longer than a plain viaduct's.</summary>
            public double DeckArea, LongSpanDeckArea;

            /// <summary>
            /// Its deck by the design whose rates it pays, in order along it, each once. A second deck pays a plain deck's: the structure that carries it,
            /// its cables, towers and machinery, is kept with the deck it was built for. One of an older save pays the rates of its own spans, as before (<see cref="BridgeCell.AsBefore"/>).
            /// </summary>
            public readonly List<(BridgeType type, BridgeForm form, double area)> Decks = new List<(BridgeType type, BridgeForm form, double area)>();

            internal void AddDeck(BridgeType type, BridgeForm form, double area)
            {
                int i = Decks.FindIndex(d => d.type == type && d.form == form);
                if (i < 0) Decks.Add((type, form, area));
                else Decks[i] = (type, form, Decks[i].area + area);
            }

            /// <summary>What its decks cost to keep a year, cents, <paramref name="ageYears"/> after they were laid.</summary>
            public long UpkeepPerYearCents(BridgeUpkeep rules, double ageYears)
            {
                long cents = 0;
                foreach ((BridgeType type, BridgeForm form, double area) in Decks) cents += rules.UpkeepPerYearCents(type, area, ageYears, form);
                return cents;
            }

            /// <summary>The city pays for it, not the state.</summary>
            public bool Municipal;

            /// <summary>There are road works on it; and it is still being built.</summary>
            public bool UnderWorks, Building;

            /// <summary>It is a second deck carried by another piece.</summary>
            public bool Carried;

            /// <summary>Its spans, as kept on the segment.</summary>
            public List<RoadBridgeSpan> Spans;

            /// <summary>One of them opens for boats.</summary>
            public bool MovableSpan => Spans.Exists(s => s.Type.IsMovable());

            public float3 At;
        }

        /// <summary>A bridge: its pieces, and what they add up to.</summary>
        public sealed class Bridge
        {
            /// <summary>In persistent-id order.</summary>
            public readonly List<Piece> Pieces = new List<Piece>();

            /// <summary>The least persistent id of its pieces: tells it apart, in rolls and in order.</summary>
            public ulong Key;

            /// <summary>Metres on spans, second decks not counted.</summary>
            public float Length;

            public double DeckArea, LongSpanDeckArea;

            /// <summary>Metres of joint across each end: the widest of its own decks and every deck it carries.</summary>
            public double JointWidth;

            /// <summary>Its main span, that span's type and design, and the form of its piers: the longest that is not a plain viaduct's, else the longest.</summary>
            public float MainSpan;
            public BridgeType Type;
            public BridgeForm Form;
            public BridgePierForm Pier;

            /// <summary>Bascule, swing and lift spans.</summary>
            public int MovableSpans;

            /// <summary>Some of it is still being built; some of it has road works.</summary>
            public bool Building, UnderWorks;

            /// <summary>Some of it is the city's to pay for.</summary>
            public bool Municipal;

            /// <summary>It carries a deck on or beside its own.</summary>
            public bool Carries;

            /// <summary>Its middle piece's middle, for notices.</summary>
            public float3 At;

            public Entity First => Pieces[0].Segment;

            /// <summary>Years it lasts without repairs: as long as the design of it that lasts least.</summary>
            public double LifeYears(BridgeUpkeep rules)
            {
                double least = double.MaxValue;
                foreach (Piece p in Pieces)
                {
                    foreach ((BridgeType type, BridgeForm form, double _) in p.Decks) least = Math.Min(least, BridgeRules.Current.LifeYearsOf(type, form, rules.LifeYears));
                }

                return least == double.MaxValue ? rules.LifeYears : least;
            }

            public bool Has(Entity segment)
            {
                foreach (Piece p in Pieces)
                {
                    if (p.Segment == segment) return true;
                }

                return false;
            }
        }

        /// <summary>Every bridge, in key order. Those still being built are left out unless <paramref name="building"/>.</summary>
        public static List<Bridge> Bridges(EntityManager em, bool building = false)
        {
            List<Piece> pieces = Pieces(em, building);
            var index = new Dictionary<Entity, int>(pieces.Count);
            for (int i = 0; i < pieces.Count; i++) index[pieces[i].Segment] = i;
            var nodes = new Dictionary<Entity, int>();
            int Node(Entity n)
            {
                if (!nodes.TryGetValue(n, out int number)) nodes[n] = number = nodes.Count;
                return number;
            }

            var plain = new List<BridgePiece>(pieces.Count);
            foreach (Piece p in pieces)
            {
                RoadSegment s = em.GetComponentData<RoadSegment>(p.Segment);
                float near = math.min(0.5f, 1f / math.max(1f, s.Length)); // a metre short of the junction is still up to it
                bool start = false, end = false;
                foreach (RoadBridgeSpan span in p.Spans)
                {
                    start |= span.T0 <= near;
                    end |= span.T1 >= 1f - near;
                }

                float2 out0 = math.normalizesafe(s.Curve.Direction(0f).xz), out1 = -math.normalizesafe(s.Curve.Direction(1f).xz);
                int carrier = -1;
                if (p.Carried && index.TryGetValue(em.GetComponentData<SharedStructure>(p.Segment).Host, out int host)) carrier = host;
                plain.Add(new BridgePiece
                {
                    Start = Node(s.Start), End = Node(s.End), ReachesStart = start, ReachesEnd = end,
                    StartX = out0.x, StartZ = out0.y, EndX = out1.x, EndZ = out1.y, Carrier = carrier,
                });
            }

            int[] of = BridgeStretches.Group(plain);
            var bridges = new List<Bridge>();
            var at = new Dictionary<int, Bridge>();
            for (int i = 0; i < pieces.Count; i++)
            {
                if (!at.TryGetValue(of[i], out Bridge b))
                {
                    at[of[i]] = b = new Bridge { Key = pieces[i].Id };
                    bridges.Add(b);
                }

                b.Pieces.Add(pieces[i]);
            }

            foreach (Bridge b in bridges) Sum(em, b);
            return bridges;
        }

        /// <summary>The bridge a segment is part of, still being built or not; null when it is on none.</summary>
        public static Bridge BridgeOf(EntityManager em, Entity segment)
        {
            if (segment == Entity.Null || !em.Exists(segment) || !em.HasBuffer<RoadBridgeSpan>(segment)) return null;
            foreach (Bridge b in Bridges(em, building: true))
            {
                if (b.Has(segment)) return b;
            }

            return null;
        }

        /// <summary>
        /// The bridge with a span nearest <paramref name="point"/> on the map within <paramref name="radius"/>, or null; of
        /// decks as near as each other, the one nearest the point's height.
        /// </summary>
        public static Bridge Find(EntityManager em, float3 point, float radius) => Find(em, point, radius, out _);

        /// <summary>The same, and the deck it was found by.</summary>
        public static Bridge Find(EntityManager em, float3 point, float radius, out Entity deck)
        {
            Piece best = null;
            float bestAway = radius, bestOver = 0f;
            foreach (Piece p in Pieces(em, building: true))
            {
                Bezier3 curve = em.GetComponentData<RoadSegment>(p.Segment).Curve;
                float4 box = curve.BoundsXZ();
                if (point.x < box.x - radius || point.z < box.y - radius || point.x > box.z + radius || point.z > box.w + radius) continue;
                float t = curve.ClosestT(point);
                bool on = false;
                foreach (RoadBridgeSpan s in p.Spans) on |= t >= s.T0 - 1e-3f && t <= s.T1 + 1e-3f;
                if (!on) continue;
                float3 there = curve.Position(t);
                float away = math.max(0f, math.distance(there.xz, point.xz) - p.Width * 0.5f), over = math.abs(there.y - point.y);
                if (away > radius || (best != null && (away > bestAway + 0.01f || (away > bestAway - 0.01f && over >= bestOver)))) continue;
                (best, bestAway, bestOver) = (p, away, over);
            }

            deck = best?.Segment ?? Entity.Null;
            return best == null ? null : BridgeOf(em, best.Segment);
        }

        /// <summary>Whether a segment is on spans kept on it.</summary>
        public static bool IsBridged(EntityManager em, Entity segment) =>
            em.HasBuffer<RoadBridgeSpan>(segment) && em.GetBuffer<RoadBridgeSpan>(segment, isReadOnly: true).Length > 0;

        /// <summary>Whether a segment's structure carries a second deck.</summary>
        public static bool CarriesDeck(EntityManager em, Entity segment)
        {
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<SharedStructure>());
            using NativeArray<SharedStructure> shares = query.ToComponentDataArray<SharedStructure>(Allocator.Temp);
            foreach (SharedStructure s in shares)
            {
                if (s.Host == segment) return true;
            }

            return false;
        }

        // ------------------------------------------------------------------ state

        /// <summary>The state of a bridge as a whole: the worst of its pieces (<see cref="BridgeCell.Worse"/>).</summary>
        public static BridgeCell StateOf(Bridge b, long day)
        {
            BridgeCell all = default;
            bool any = false;
            foreach (Piece p in b.Pieces)
            {
                if (!BridgeUpkeepSession.TryGet(p.Segment, out BridgeCell c)) c = BridgeCell.New(day);
                all = any ? BridgeCell.Worse(all, c) : c;
                any = true;
            }

            return all;
        }

        /// <summary>Changes the state of every piece of a bridge.</summary>
        public delegate void Change(ref BridgeCell cell, Piece piece);

        public static void Each(Bridge b, long day, Change change)
        {
            foreach (Piece p in b.Pieces)
            {
                if (!BridgeUpkeepSession.TryGet(p.Segment, out BridgeCell c)) c = BridgeCell.New(day);
                change(ref c, p);
                BridgeUpkeepSession.Put(p.Segment, c);
            }
        }

        /// <summary>The pieces of a split or cut segment keep its bridges' age, inspections, limits and works (#1765).</summary>
        public static void CarryOver(Entity old, Entity piece)
        {
            if (BridgeUpkeepSession.TryGet(old, out BridgeCell c)) BridgeUpkeepSession.Put(piece, c);
        }

        /// <summary>Two pieces joined again keep the worse of their states.</summary>
        public static void Join(Entity first, Entity second, Entity joined)
        {
            bool a = BridgeUpkeepSession.TryGet(first, out BridgeCell x), b = BridgeUpkeepSession.TryGet(second, out BridgeCell y);
            if (a || b) BridgeUpkeepSession.Put(joined, a && b ? BridgeCell.Worse(x, y) : a ? x : y);
        }

        /// <summary>The calendar day it is; 0 without a clock.</summary>
        public static long Today(EntityManager em)
        {
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<Core.SimClock>());
            return q.CalculateEntityCount() == 1 ? q.GetSingleton<Core.SimClock>().CalendarMs / Core.Calendar.GameCalendar.MsPerDay : 0;
        }

        // ------------------------------------------------------------------ measures

        /// <summary>How a bridge stands over what is under it, metres: the highest its deck gets over the ground or water, and over each.</summary>
        public struct Measures
        {
            /// <summary>The deck's greatest height over the ground, or the water where there is any.</summary>
            public float Height;

            /// <summary>The least room under the main span's middle, from the ground or water to the underside.</summary>
            public float Clearance;

            /// <summary>Piers in water; of them, those no guards are ordered for (<see cref="BridgeCell.GuardsDay"/>).</summary>
            public int WetPiers, UnguardedPiers;
        }

        /// <summary>Measures a bridge against the map as it is now.</summary>
        public static Measures Measure(EntityManager em, Bridge b)
        {
            var m = new Measures();
            if (!MapSession.HasMap) return m;
            TerrainMap map = MapSession.Current;
            BridgeRules rules = BridgeRules.Current;
            float longest = 0f;
            foreach (Piece p in b.Pieces)
            {
                RoadSegment s = em.GetComponentData<RoadSegment>(p.Segment);
                int wet = WetPiers(em, p);
                m.WetPiers += wet;
                if (!BridgeUpkeepSession.TryGet(p.Segment, out BridgeCell cell) || cell.GuardsDay == 0) m.UnguardedPiers += wet;
                for (int k = 0; k < p.Spans.Count; k++)
                {
                    RoadBridgeSpan span = p.Spans[k];
                    float length = (span.T1 - span.T0) * s.Length;
                    int steps = math.clamp((int)math.ceil(length / 10f), 2, 200);
                    for (int i = 0; i <= steps; i++)
                    {
                        float3 at = s.Curve.Position(math.lerp(span.T0, span.T1, i / (float)steps));
                        float under = Under(map, at.xz);
                        if (!p.Carried) m.Height = math.max(m.Height, at.y - under);
                    }

                    if (p.Carried) continue;
                    bool main = span.Type == b.Type && span.Form == b.Form;
                    if (main && length > longest)
                    {
                        longest = length;
                        float3 middle = s.Curve.Position((span.T0 + span.T1) * 0.5f);
                        m.Clearance = math.max(0f, middle.y - Under(map, middle.xz) - rules.DepthAt(span.Type, length, span.Form));
                    }
                }
            }

            return m;
        }

        /// <summary>
        /// The piers of a piece's own that stand in water, one under its end in the air among them where another piece goes
        /// on from there or it stops (<see cref="BridgeSupports.OwnsEnd"/>: one of the pieces that meet has it).
        /// </summary>
        public static int WetPiers(EntityManager em, Piece p)
        {
            if (p.Carried || !MapSession.HasMap) return 0;
            RoadSegment s = em.GetComponentData<RoadSegment>(p.Segment);
            Func<float, bool> wetAt = WetPierAt(em, p, s);
            int wet = 0;
            for (int k = 1; k < p.Spans.Count; k++)
            {
                if (math.abs(p.Spans[k].T0 - p.Spans[k - 1].T1) < 1e-4f && wetAt(p.Spans[k].T0)) wet++;
            }

            if (p.Spans.Count == 0) return 0;
            if (EndInWater(p.Spans[0].T0, 0f)) wet++;
            if (EndInWater(p.Spans[p.Spans.Count - 1].T1, 1f)) wet++;
            return wet;

            bool EndInWater(float t, float end)
            {
                if (math.abs(t - end) > KeptBridges.Tolerance) return false;
                float3 at = s.Curve.Position(end);
                return wetAt(t) && ViaductRamps.Aloft(at.y, MapSession.Current.HeightAt(at.xz), BridgeRules.Current) && BridgeSupports.OwnsEnd(em, p.Segment, atStart: end < 0.5f);
            }
        }

        /// <summary>
        /// Tells whether a pier of a piece stands in water at a share of its road. A pontoon is no pier: it gives way with
        /// the water, and nothing washes out under it (#1765). Only while a map is open.
        /// </summary>
        static Func<float, bool> WetPierAt(EntityManager em, Piece p, RoadSegment s)
        {
            var spans = new List<BridgeSpan>(p.Spans.Count);
            foreach (RoadBridgeSpan span in p.Spans) spans.Add(KeptBridges.InMetres(span, s.Length));
            float width = 2f * KeptBridges.DeckHalf(em, p.Segment, SegmentCrossSection.HalfWidth(em, p.Segment));
            return t =>
            {
                float2 at = s.Curve.Position(t).xz;
                return MapSession.Current.IsWater(at) && !BridgePontoon.Floats(spans, t * s.Length, width, MapSession.Current.LowWaterDepthAt(at));
            };
        }

        /// <summary>Whether a bridge stands in water, and guards keep ships off every pier of it there on <paramref name="day"/>.</summary>
        static bool InWater(EntityManager em, Bridge b, long day, out bool guarded)
        {
            bool any = false;
            guarded = true;
            foreach (Piece p in b.Pieces)
            {
                if (WetPiers(em, p) == 0) continue;
                any = true;
                guarded &= BridgeUpkeepSession.TryGet(p.Segment, out BridgeCell c) && c.Guarded(day);
            }

            return any;
        }

        /// <summary>How much of a piece's deck is over water, square metres.</summary>
        public static double OverWater(EntityManager em, Piece p)
        {
            if (!MapSession.HasMap) return 0.0;
            RoadSegment s = em.GetComponentData<RoadSegment>(p.Segment);
            double area = 0.0;
            foreach (RoadBridgeSpan span in p.Spans)
            {
                float length = (span.T1 - span.T0) * s.Length;
                int steps = math.clamp((int)math.ceil(length / 10f), 2, 200), wet = 0;
                for (int i = 0; i <= steps; i++) wet += MapSession.Current.IsWater(s.Curve.Position(math.lerp(span.T0, span.T1, i / (float)steps)).xz) ? 1 : 0;
                area += length * (double)p.Width * wet / (steps + 1);
            }

            return area;
        }

        /// <summary>The height of the ground at a point, or of the water over it.</summary>
        static float Under(TerrainMap map, float2 p)
        {
            float ground = map.HeightAt(p);
            return map.IsWater(p) ? math.max(ground, map.WaterSurfaceAt(p)) : ground;
        }

        // ------------------------------------------------------------------ gathering

        static List<Piece> Pieces(EntityManager em, bool building)
        {
            var list = new List<Piece>();
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<RoadSegment>(), ComponentType.ReadOnly<RoadBridgeSpan>());
            using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
            foreach (Entity e in entities)
            {
                bool underWorks = em.HasComponent<RoadWorks>(e);
                bool built = !underWorks || em.GetComponentData<RoadWorks>(e).Kind != RoadWorksKind.Construction;
                DynamicBuffer<RoadBridgeSpan> spans = em.GetBuffer<RoadBridgeSpan>(e, isReadOnly: true);
                if (spans.Length == 0 || (!built && !building)) continue;

                RoadSegment segment = em.GetComponentData<RoadSegment>(e);
                CrossSection section = SegmentCrossSection.Read(em, e);
                bool carried = RoadNetworkEditor.IsCarriedDeck(em, e, out _);
                bool plainRates = carried && !(BridgeUpkeepSession.TryGet(e, out BridgeCell cell) && cell.AsBefore);
                var p = new Piece
                {
                    Segment = e,
                    Id = PersistentIds.Of(em, e),
                    Section = section,
                    Width = 2f * KeptBridges.DeckHalf(em, e, section?.HalfWidth ?? SegmentCrossSection.HalfWidth(em, e)),
                    Municipal = section == null || RoadCosts.OwnerOf(section) == TransportOwner.Municipal,
                    UnderWorks = underWorks,
                    Building = !built,
                    Carried = carried,
                    Spans = new List<RoadBridgeSpan>(spans.Length),
                    At = segment.Curve.Position(0.5f),
                };
                for (int i = 0; i < spans.Length; i++)
                {
                    float length = math.max(0f, spans[i].T1 - spans[i].T0) * segment.Length;
                    double area = length * (double)p.Width;
                    p.Spans.Add(spans[i]);
                    p.Length += length;
                    p.DeckArea += area;
                    if (plainRates) p.AddDeck(BridgeType.Viaduct, BridgeForm.Standard, area);
                    else p.AddDeck(spans[i].Type, spans[i].Form, area);
                    if (spans[i].Type != BridgeType.Viaduct) p.LongSpanDeckArea += area;
                }

                list.Add(p);
            }

            list.Sort((x, y) => x.Id.CompareTo(y.Id)); // unique, and kept in the save
            return list;
        }

        static void Sum(EntityManager em, Bridge b)
        {
            float own = 0f, plain = 0f;
            RoadBridgeSpan longest = default;
            var decks = new Dictionary<int, float>();
            foreach (Piece p in b.Pieces)
            {
                b.DeckArea += p.DeckArea;
                b.LongSpanDeckArea += p.LongSpanDeckArea;
                b.Building |= p.Building;
                b.UnderWorks |= p.UnderWorks;
                b.Municipal |= p.Municipal;
                if (p.Carried)
                {
                    b.Carries = true;
                    SharedStructure share = em.GetComponentData<SharedStructure>(p.Segment);
                    int place = (int)share.Level * 2 + (share.Offset < 0f ? 1 : 0);
                    decks.TryGetValue(place, out float widest);
                    decks[place] = math.max(widest, p.Width);
                    continue;
                }

                own = math.max(own, p.Width);
                b.Length += p.Length;
                float length = em.GetComponentData<RoadSegment>(p.Segment).Length;
                for (int i = 0; i < p.Spans.Count; i++)
                {
                    RoadBridgeSpan span = p.Spans[i];
                    float metres = (span.T1 - span.T0) * length;
                    if (span.Type.IsMovable()) b.MovableSpans++;
                    if (span.Type == BridgeType.Viaduct)
                    {
                        if (metres > plain) (plain, longest) = (metres, span);
                    }
                    else if (metres > b.MainSpan)
                    {
                        (b.MainSpan, b.Type, b.Form, b.Pier) = (metres, span.Type, span.Form, span.Pier);
                    }
                }
            }

            if (b.MainSpan <= 0f) (b.MainSpan, b.Type, b.Form, b.Pier) = (plain, BridgeType.Viaduct, longest.Form, longest.Pier);
            b.JointWidth = own;
            for (int place = 0; place < 6; place++)
            {
                if (decks.TryGetValue(place, out float width)) b.JointWidth += width;
            }

            b.At = b.Pieces[b.Pieces.Count / 2].At;
        }
    }
}
