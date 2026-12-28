using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Simulation.Underground;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Roads
{
    /// <summary>What changes on a bridge that stands (#1765): made wider, replaced by another design, joined again after a split.</summary>
    public static partial class RoadNetworkEditor
    {
        // ------------------------------------------------------------------ wider

        /// <summary>
        /// The deck a standing bridge gains when its road goes from one width to another, metres: none where it was built
        /// that wide before and made narrower since (#1765).
        /// </summary>
        static float ExtraDeck(EntityManager em, Entity segment, float oldHalfWidth, float newHalfWidth)
        {
            (oldHalfWidth, newHalfWidth) = (KeptBridges.DeckHalf(em, segment, oldHalfWidth), KeptBridges.DeckHalf(em, segment, newHalfWidth));
            float built = BridgeUpkeepSession.TryGet(segment, out BridgeCell c) ? c.BuiltWidth : 0f;
            return math.max(0f, newHalfWidth * 2f - math.max(oldHalfWidth * 2f, built));
        }

        /// <summary>Notes how wide a bridge was built when it is made narrower, and forgets it once it is wider than that.</summary>
        static void NoteWidth(EntityManager em, Entity segment, float oldHalfWidth, float newHalfWidth)
        {
            if (!BridgeOperations.IsBridged(em, segment)) return;
            bool known = BridgeUpkeepSession.TryGet(segment, out BridgeCell c);
            if (!known) c = BridgeCell.New(BridgeOperations.Today(em));
            BridgeCell was = c;
            c.Resize(oldHalfWidth * 2f, newHalfWidth * 2f);
            if (c.BuiltWidth == was.BuiltWidth && c.WidenedTo == was.WidenedTo && c.BuiltBefore == was.BuiltBefore) return;
            BridgeUpkeepSession.Put(segment, c);
        }

        /// <summary>What making a bridge's spans <paramref name="extraWidth"/> metres wider involves: that much deck, and every pier and abutment widened.</summary>
        static BridgeQuantities WideningQuantities(IReadOnlyList<RoadBridgeSpan> spans, BridgePath path, BridgeStation[] stations, float extraWidth, float width)
        {
            var q = new BridgeQuantities();
            for (int i = 0; i < spans.Count; i++)
            {
                float a = path.AlongAt(spans[i].T0), b = path.AlongAt(spans[i].T1);
                double area = (b - a) * (double)extraWidth;
                q.Length += b - a;
                q.DeckArea += area;
                if (spans[i].Type != BridgeType.Viaduct) q.LongSpanDeckArea += area;
                q.Take(spans[i].Type, spans[i].Form);
                if (i == 0 || math.abs(spans[i].T0 - spans[i - 1].T1) > 1e-4f)
                {
                    q.Count++;
                    continue;
                }

                q.Piers++;
                if (stations == null) continue;
                int k = 0;
                while (k < stations.Length - 1 && stations[k].Along < a) k++;
                if (stations[k].Wet && BridgePontoon.Floats(spans[i - 1].Along(path.AlongAt(spans[i - 1].T0), a), spans[i].Along(a, b), width, stations[k].Water - stations[k].Ground)) continue; // a pontoon, no pier
                q.PierMetres += math.max(0f, stations[k].Deck - stations[k].Ground);
                if (stations[k].Wet) q.PiersInWater++;
            }

            return q;
        }

        /// <summary>What the extra deck of a bridge costs now for a road made wider from one section to another, cents; the most an undo gives back for it.</summary>
        public static long WiderDeckCents(EntityManager em, Entity segment, CrossSection was, CrossSection became)
        {
            float extra = (KeptBridges.DeckHalf(em, segment, became.HalfWidth) - KeptBridges.DeckHalf(em, segment, was.HalfWidth)) * 2f;
            if (extra <= 0.01f || !MapSession.HasMap || !BridgeOperations.IsBridged(em, segment)) return 0;
            WidenBridges(em, segment, MapSession.Current, RoadGrading.CurveProfile(em.GetComponentData<RoadSegment>(segment).Curve), extra, BridgeTraffic.Of(became), TerraformContext.Game,
                out RoadGrading.StructureResult price);
            return (long)math.round(price.Cost * 100.0);
        }

        /// <summary>What building the bridges of a segment as they stand comes to now, for a disaster's damage: their quantities, and their price in euros.</summary>
        public static BridgeQuantities StructureOf(EntityManager em, Entity segment, out double cost)
        {
            cost = 0.0;
            List<RoadBridgeSpan> spans = ReadBridgeSpans(em, segment);
            if (spans == null) return default;
            var path = new BridgePath(RoadGrading.CurveProfile(em.GetComponentData<RoadSegment>(segment).Curve));
            BridgeStation[] stations = MapSession.HasMap ? path.Stations(MapSession.Current) : null;
            float width = 2f * KeptBridges.DeckHalf(em, segment, SegmentCrossSection.HalfWidth(em, segment));
            bool carried = IsCarriedDeck(em, segment, out SharedStructure share);
            BridgeLoads loads = BridgeTraffic.Of(SegmentCrossSection.Read(em, segment));
            BridgeQuantities q = WideningQuantities(spans, path, stations, width, width);
            if (carried && share.Level != StructureLevel.Beside) (q.Piers, q.PierMetres, q.PiersInWater) = (0, 0.0, 0);
            foreach (RoadBridgeSpan span in spans)
            {
                float a = path.AlongAt(span.T0), b = path.AlongAt(span.T1), high = stations != null ? BridgeDesigner.MeanHeight(stations, a, b) : 0f;
                cost += carried ? SharedStructures.SpanCost(BridgeRules.Current, span.Type, b - a, width, high, share.Level, span.Form, loads)
                    : BridgeRules.Current.SpanCost(span.Type, b - a, width, high, span.Form, loads);
                if (span.Type != BridgeType.Viaduct) q.MainSpan = System.Math.Max(q.MainSpan, b - a);
            }

            return q;
        }

        /// <summary>
        /// Why a bridge cannot take <paramref name="becomes"/> on its deck, in English, or null (#1765): a movable span's leaf
        /// or lift is one machine, a worn structure is repaired first, and a second deck keeps its room, its clearance,
        /// its grade and its curve. Only what the change makes worse counts.
        /// </summary>
        static string StructureRefusal(EntityManager em, Entity segment, CrossSection old, CrossSection becomes)
        {
            if (!BridgeOperations.IsBridged(em, segment)) return null;
            if (BridgeOperations.ComingDown(em, segment)) return Translations.Mark("This bridge is being taken down already.");
            if (ExtraDeck(em, segment, old.HalfWidth, becomes.HalfWidth) > 0.01f)
            {
                foreach (RoadBridgeSpan s in em.GetBuffer<RoadBridgeSpan>(segment, isReadOnly: true))
                {
                    if (s.Type.IsMovable()) return Translations.Mark("A bascule, swing or lift span cannot be made wider. Replace the bridge instead.");
                }

                if (BridgeUpkeepSession.TryGet(segment, out BridgeCell cell) && BridgeUpkeep.Rating(BridgeUpkeep.Condition(cell)) < BridgeUpkeep.Current.WideningRating)
                {
                    return Translations.Mark("This bridge is too worn to be made wider. Repair it first.");
                }
            }

            if (IsCarriedDeck(em, segment, out SharedStructure own))
            {
                RoadSegment under = em.GetComponentData<RoadSegment>(own.Host);
                CrossSection carrier = SegmentCrossSection.Read(em, own.Host);
                if (SharedRefusal(em, own, under, carrier, becomes) is string carried && SharedRefusal(em, own, under, carrier, old) == null) return carried;
            }

            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<SharedStructure>(), ComponentType.ReadOnly<RoadSegment>());
            using NativeArray<Entity> decks = query.ToEntityArray(Allocator.Temp);
            foreach (Entity deck in decks)
            {
                SharedStructure share = em.GetComponentData<SharedStructure>(deck);
                if (share.Host != segment) continue;
                RoadSegment host = em.GetComponentData<RoadSegment>(segment);
                CrossSection second = SegmentCrossSection.Read(em, deck);
                if (SharedRefusal(em, share, host, becomes, second) is string why && SharedRefusal(em, share, host, old, second) == null) return why;
            }

            return null;
        }

        /// <summary>Why a structure's own deck and the one it carries cannot have these sections, or null.</summary>
        static string SharedRefusal(EntityManager em, in SharedStructure share, in RoadSegment host, CrossSection hostSection, CrossSection guestSection)
        {
            if (hostSection == null || guestSection == null) return null;
            DeckUse a = DeckUseOf(hostSection), b = DeckUseOf(guestSection);
            if (share.Level == StructureLevel.Beside)
            {
                if (SharedStructures.SideOffset(hostSection.TotalWidth, guestSection.TotalWidth) > math.abs(share.Offset) + 0.05f)
                    return Translations.Mark("There is no room for that beside the bridge's other deck.");
            }
            else if (math.abs(SharedStructures.Rise(a, b, share.Level, RoadEngineering.DeckDepth)) > math.abs(share.Offset) + 0.05f)
            {
                return Translations.Mark("That needs more height than there is between the bridge's two decks.");
            }

            return SharedStructures.CheckLine(a, b, RoadGrading.SteepestGrade(RoadGrading.CurveProfile(host.Curve)), RailSections.MinRadius(host.Curve)) switch
            {
                ShareProblem.TooSteep => Translations.Mark("The structure is too steep for what it would carry."),
                ShareProblem.TooTight => Translations.Mark("The structure curves too tightly for what it would carry."),
                _ => null,
            };
        }

        // ------------------------------------------------------------------ replaced

        /// <summary>A new bridge in the place of one that stands, planned and priced.</summary>
        public sealed class BridgeReplacement
        {
            /// <summary>Why it cannot be, in English or already translated; null when it can.</summary>
            public string Refusal;

            /// <summary>Taking the old bridge down and building the new one, by who pays.</summary>
            public BridgeOperations.Cents Removal, Building;

            /// <summary>Realistic days: taking down, then building.</summary>
            public int RemovalDays, BuildDays;

            /// <summary>The new bridge: its main type, design and span.</summary>
            public BridgeType Type;
            public BridgeForm Form;
            public float MainSpan;

            internal readonly List<(Entity segment, BridgePath path, BridgeDesign design)> Designs = new List<(Entity, BridgePath, BridgeDesign)>();
        }

        /// <summary>
        /// Plans a new bridge of <paramref name="style"/>, of a design within it and with piers of a form, on the line of one
        /// that stands (#1765): designed as for a new road, for what it carries and what is under it now, at the full price of a
        /// new bridge and of taking the old one down, in the game's year. Changes nothing.
        /// </summary>
        public static BridgeReplacement PlanReplacement(EntityManager em, BridgeOperations.Bridge bridge, BridgeStyle style,
            BridgeForm form = BridgeForm.Standard, BridgePierForm piers = BridgePierForm.Auto)
        {
            var plan = new BridgeReplacement();
            if (!MapSession.HasMap)
            {
                plan.Refusal = Translations.Mark("There is no map.");
                return plan;
            }

            if (bridge.Carries)
            {
                plan.Refusal = Translations.Mark("This bridge carries another deck. Remove that deck first.");
                return plan;
            }

            TerrainMap map = MapSession.Current;
            BridgeUpkeep upkeep = BridgeUpkeep.Current;
            var quantities = new BridgeQuantities();
            var shape = new RoadShape(style) { BridgeForm = form, Piers = piers };
            var joints = new HashSet<Entity>(); // nodes where an earlier piece pays for the pier
            foreach (BridgeOperations.Piece p in bridge.Pieces)
            {
                RoadSegment data = em.GetComponentData<RoadSegment>(p.Segment);
                float3[] profile = RoadGrading.CurveProfile(data.Curve);
                bool[] inTunnel = data.Vertical.Tunnels() ? UndergroundTunnels.InTunnel(em, p.Segment, map, profile) : null;
                BridgeEnds ends = new BridgeEnds(EndOf(data.Start, p.Segment), EndOf(data.End, p.Segment));
                WaterCrossing was = s_Crossing;
                BridgeDesign design;
                BridgePath path;
                try
                {
                    s_Crossing = CrossingOf(em, map, data.Curve, data.Start, Entity.Null, data.End, Entity.Null, self: p.Segment);
                    design = DesignBridges(em, map, data.Curve, profile, p.Section?.HalfWidth ?? SegmentCrossSection.HalfWidth(em, p.Segment), WishOf(em, shape, p.Section, TerraformContext.Game), p.Segment, out path, inTunnel, ends);
                }
                finally
                {
                    s_Crossing = was;
                }

                if (!design.Valid)
                {
                    plan.Refusal = RoadPlanText.Why(new RoadPlan { Issue = RoadPlan.Problem.Bridge, BridgeIssue = Worst(design) }, p.Section);
                    return plan;
                }

                plan.Designs.Add((p.Segment, path, design));
                quantities += design.Quantities;
                BridgeSpan main = design.Main;
                if (main.Length > plan.MainSpan) (plan.MainSpan, plan.Type, plan.Form) = (main.Length, main.Type, main.Form);
                plan.Building.Add((long)math.round(design.Cost * 100.0), p.Municipal);
                plan.Removal.Add(upkeep.RemovalCents(p.DeckArea, BridgeOperations.OverWater(em, p)), p.Municipal);
            }

            plan.Refusal = BridgeOperations.LinesRefusal(em, bridge, plan);
            if (plan.Refusal != null) return plan;

            // One site: its pieces are not bridges apart.
            quantities.Count = 1;
            plan.RemovalDays = upkeep.RemovalDays(bridge.DeckArea);
            plan.BuildDays = (int)math.ceil(RoadWorksRules.Current.StructureDays(quantities));
            return plan;

            // The old bridge's own piers go with it: between two pieces of it one new pier stands, which the first pays for.
            BridgeEnd EndOf(Entity node, Entity self)
            {
                foreach (NodeSegment s in em.GetBuffer<NodeSegment>(node, isReadOnly: true))
                {
                    if (s.Segment != self && bridge.Has(s.Segment) && BridgeSupports.SpanMeets(em, s.Segment, node)) return joints.Add(node) ? BridgeEnd.New : BridgeEnd.Shared;
                }

                return StandsAt(em, node, self);
            }
        }

        /// <summary>Puts a planned replacement's spans on the roads. The caller starts the works that close them.</summary>
        internal static void Replace(EntityManager em, BridgeReplacement plan)
        {
            foreach ((Entity segment, BridgePath path, BridgeDesign design) in plan.Designs) StoreBridges(em, segment, path, design);
        }

        // ------------------------------------------------------------------ joined again

        /// <summary>The spans of two pieces on the whole they are joined to at <paramref name="t"/>; the span the split cut is one again.</summary>
        static List<RoadBridgeSpan> JoinSpans(List<RoadBridgeSpan> first, List<RoadBridgeSpan> second, float t, float length)
        {
            if (first == null && second == null) return null;
            var spans = new List<RoadBridgeSpan>();
            foreach (RoadBridgeSpan s in first ?? new List<RoadBridgeSpan>())
            {
                RoadBridgeSpan on = s;
                on.T0 = s.T0 * t;
                on.T1 = s.T1 * t;
                spans.Add(on);
            }

            foreach (RoadBridgeSpan s in second ?? new List<RoadBridgeSpan>())
            {
                RoadBridgeSpan on = s;
                on.T0 = t + s.T0 * (1f - t);
                on.T1 = t + s.T1 * (1f - t);
                int last = spans.Count - 1;
                if (last >= 0 && s.T0 <= 1e-4f && math.abs(spans[last].T1 - t) <= 1e-4f && spans[last].Type == s.Type && spans[last].Above == s.Above
                    && spans[last].Form == s.Form && spans[last].Pier == s.Pier // the same design on the same piers
                    && (on.T1 - spans[last].T0) * length <= BridgeRules.Current.MaxSpanOf(s.Type, s.Form) + 0.5f)
                {
                    RoadBridgeSpan whole = spans[last];
                    whole.T1 = on.T1;
                    spans[last] = whole;
                    continue;
                }

                spans.Add(on);
            }

            return spans;
        }

        /// <summary>
        /// The placed piers of two pieces on the whole they are joined to at <paramref name="t"/>: each once, and only where
        /// one of its <paramref name="spans"/> still ends, so not under a span that is one again.
        /// </summary>
        static List<RoadBridgePier> JoinPiers(DynamicBuffer<RoadBridgePier> first, DynamicBuffer<RoadBridgePier> second, float t, List<RoadBridgeSpan> spans)
        {
            var piers = new List<RoadBridgePier>();
            void Add(RoadBridgePier p, float at)
            {
                p.T = at;
                if (!spans.Exists(s => math.abs(s.T0 - at) <= KeptBridges.Tolerance || math.abs(s.T1 - at) <= KeptBridges.Tolerance)) return;
                if (!piers.Exists(o => math.abs(o.T - at) <= KeptBridges.Tolerance)) piers.Add(p);
            }

            for (int i = 0; first.IsCreated && i < first.Length; i++) Add(first[i], first[i].T * t);
            for (int i = 0; second.IsCreated && i < second.Length; i++) Add(second[i], t + second[i].T * (1f - t));
            return piers;
        }

        /// <summary>Gives a joined road the bridges of its two pieces, their piers, their state and the decks they carry.</summary>
        static void JoinBridges(EntityManager em, Entity first, Entity second, Entity joined, List<RoadBridgeSpan> spans, List<RoadBridgePier> piers)
        {
            if (spans != null)
            {
                DynamicBuffer<RoadBridgeSpan> buffer = em.HasBuffer<RoadBridgeSpan>(joined) ? em.GetBuffer<RoadBridgeSpan>(joined) : em.AddBuffer<RoadBridgeSpan>(joined);
                buffer.Clear();
                foreach (RoadBridgeSpan s in spans) buffer.Add(s);
                if (piers != null && piers.Count > 0)
                {
                    DynamicBuffer<RoadBridgePier> placed = em.HasBuffer<RoadBridgePier>(joined) ? em.GetBuffer<RoadBridgePier>(joined) : em.AddBuffer<RoadBridgePier>(joined);
                    placed.Clear();
                    foreach (RoadBridgePier p in piers) placed.Add(p);
                }

                BridgeOperations.Join(first, second, joined);
            }

            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<SharedStructure>());
            using NativeArray<Entity> decks = query.ToEntityArray(Allocator.Temp);
            foreach (Entity deck in decks)
            {
                SharedStructure share = em.GetComponentData<SharedStructure>(deck);
                if (share.Host != first && share.Host != second) continue;
                share.Host = joined;
                em.SetComponentData(deck, share);
            }
        }
    }
}
