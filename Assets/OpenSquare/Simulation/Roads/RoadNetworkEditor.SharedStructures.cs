using System.Collections.Generic;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Underground;
using OpenSquare.Simulation.Underground;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Roads
{
    /// <summary>
    /// Structures carrying more than one kind of transport (issue #34): a
    /// second deck added to an existing bridge or tunnel stretch, beside its
    /// own deck (road and railway side by side, a barrier between; a second
    /// cell of a tunnel) or on a second level under or over it (a double-deck
    /// bridge). The new deck is a segment of its own network with ends of its
    /// own, so road lanes join roads and tracks join railways; it keeps
    /// <see cref="SharedStructure"/> naming the structure that carries it.
    /// </summary>
    public static partial class RoadNetworkEditor
    {
        /// <summary>What adding a deck did, or why it did not.</summary>
        public struct ShareOutcome
        {
            public ShareProblem Problem;

            /// <summary>The new deck's segment (Entity.Null when refused).</summary>
            public Entity Deck;

            /// <summary>Its length, metres, and the price of its share of the structure, euros (0 in the scenario editor).</summary>
            public double Length, Cost;

            /// <summary>Realistic days to build it, and of them those on the structure, which close half of the bridge that carries it (0 in a tunnel, #1765).</summary>
            public int Days, StructureDays;

            /// <summary>Height between the two decks' running surfaces, metres (0 beside).</summary>
            public float Rise;

            /// <summary>TooLow: metres short.</summary>
            public float Short;

            /// <summary>The deck's line as planned (set once the checks of its line pass), for the road tool's preview (#569).</summary>
            public Bezier3 Line;

            /// <summary>Whether <see cref="Line"/> was planned.</summary>
            public bool HasLine;

            public readonly bool Built => Problem == ShareProblem.None && Deck != Entity.Null;
        }

        /// <summary>
        /// What a cross-section asks of a structure carrying it: a railway its
        /// kind's clearance, grade and least radius; a road its class's, with
        /// room for trolleybus or tram wires.
        /// </summary>
        public static DeckUse DeckUseOf(CrossSection section)
        {
            RailCrossSection rail = RailSections.RailOf(section);
            if (rail != null)
            {
                return new DeckUse(true, section.TotalWidth, SectionClearance.Over(section), RailRules.Current.MaxGradeOf(rail), RailRules.Current.MinCurveRadius(rail.Kind, 0f, rail.GaugeMm));
            }

            if (section.Network == TrackNetwork.Rail)
            {
                // Track that is not a preset (a gauge changer): a main line's limits.
                RailKindRules heavy = RailRules.Current.Kind(RailKind.Heavy);
                return new DeckUse(true, section.TotalWidth, SectionClearance.Over(section), heavy.MaxGrade, RailRules.Current.MinCurveRadius(RailKind.Heavy, 0f));
            }

            return new DeckUse(false, section.TotalWidth, SectionClearance.Over(section), RoadEngineering.MaxGrade(section.Class, section.Link));
        }

        /// <summary>The deepest a structure's own deck or girder reaches below its road between two points of it, metres. Not the trusses of a design with two decks: the lower one goes inside them.</summary>
        static float DeepestDeck(List<RoadBridgeSpan> spans, float length, float t0, float t1)
        {
            float deepest = RoadEngineering.DeckDepth;
            BridgeRules rules = BridgeRules.Current;
            foreach (RoadBridgeSpan s in spans)
            {
                if (s.T1 <= t0 + 1e-5f || s.T0 >= t1 - 1e-5f) continue;
                if (rules.FormOf(s.Type, s.Form).TwoDecks) continue;
                BridgeSpan span = KeptBridges.InMetres(s, length);
                deepest = math.max(deepest, math.max(OverheadClearance.DepthUnder(span, 0f, rules), OverheadClearance.DepthUnder(span, 0.5f, rules)));
            }

            return deepest;
        }

        /// <summary>Whether a segment is a deck carried by a structure that still stands.</summary>
        public static bool IsCarriedDeck(EntityManager em, Entity segment, out SharedStructure share)
        {
            share = default;
            if (!em.HasComponent<SharedStructure>(segment))
            {
                return false;
            }

            share = em.GetComponentData<SharedStructure>(segment);
            return share.Host != Entity.Null && em.Exists(share.Host) && em.HasComponent<RoadSegment>(share.Host);
        }

        /// <summary>
        /// The stretch of a segment its structure covers, as curve parameters:
        /// the whole of a tunnel stretch, or the bridge (spans end to end) that
        /// holds its longest span. False when it is on no structure.
        /// </summary>
        public static bool StructureRange(EntityManager em, Entity segment, out float t0, out float t1, out bool tunnel)
        {
            t0 = t1 = 0f;
            tunnel = false;
            RoadSegment data = em.GetComponentData<RoadSegment>(segment);
            if (data.Vertical.Tunnels() && UndergroundTunnels.IsStretch(em, segment))
            {
                t1 = 1f;
                tunnel = true;
                return true;
            }

            if (!data.Vertical.Elevates())
            {
                return false;
            }

            List<RoadBridgeSpan> spans = BridgeSpans(em, segment);
            if (spans.Count == 0)
            {
                return false;
            }

            spans.Sort((a, b) => a.T0.CompareTo(b.T0));
            int longest = 0;
            for (int i = 1; i < spans.Count; i++)
            {
                if (spans[i].T1 - spans[i].T0 > spans[longest].T1 - spans[longest].T0) longest = i;
            }

            int first = longest, last = longest;
            while (first > 0 && math.abs(spans[first - 1].T1 - spans[first].T0) < 1e-4f) first--;
            while (last < spans.Count - 1 && math.abs(spans[last + 1].T0 - spans[last].T1) < 1e-4f) last++;
            t0 = spans[first].T0;
            t1 = spans[last].T1;
            return t1 - t0 > 1e-4f;
        }

        /// <summary>
        /// Adds a deck with <paramref name="section"/> to the bridge or tunnel
        /// of <paramref name="host"/>: beside it (on the right, or the left),
        /// under it or over it. The deck runs the length of the structure (a
        /// lower deck only where it stays clear of the ground and water), is
        /// checked against the strictest grade and curve of what the structure
        /// carries and against what passes under it, and is priced as a share
        /// of one structure (<see cref="SharedStructures"/>). Its ends are new
        /// nodes, for its own approaches. Nothing changes when refused.
        /// </summary>
        public static ShareOutcome AddToStructure(EntityManager em, Entity host, CrossSection section, StructureLevel level, bool left,
            TerraformContext context) => Deck(em, host, section, level, left, context, build: true);

        /// <summary>
        /// What <see cref="AddToStructure"/> would do, changing nothing: the
        /// same checks, and the deck's line (<see cref="ShareOutcome.Line"/>)
        /// when they pass (<see cref="ShareOutcome.Problem"/> None), for the
        /// road tool's preview of a second deck (issue #569).
        /// </summary>
        public static ShareOutcome PlanDeck(EntityManager em, Entity host, CrossSection section, StructureLevel level, bool left) =>
            Deck(em, host, section, level, left, TerraformContext.Game, build: false);

        static ShareOutcome Deck(EntityManager em, Entity host, CrossSection section, StructureLevel level, bool left,
            TerraformContext context, bool build)
        {
            var outcome = new ShareOutcome();
            if (host == Entity.Null || !em.Exists(host) || !em.HasComponent<RoadSegment>(host))
            {
                outcome.Problem = ShareProblem.NotAStructure;
                return outcome;
            }

            if (section == null || section.Validate().Count > 0)
            {
                outcome.Problem = ShareProblem.BadSection;
                return outcome;
            }

            if (em.HasComponent<SharedStructure>(host) || !StructureRange(em, host, out float t0, out float t1, out bool tunnel))
            {
                // A deck carried by another structure does not carry one in turn.
                outcome.Problem = em.HasComponent<SharedStructure>(host) ? ShareProblem.CannotCarryDeck : ShareProblem.NotAStructure;
                return outcome;
            }

            if (tunnel && level != StructureLevel.Beside)
            {
                outcome.Problem = ShareProblem.CannotCarryDeck;
                return outcome;
            }

            if (!tunnel && em.HasComponent<RoadWorks>(host) && em.GetComponentData<RoadWorks>(host).Kind is RoadWorksKind.BridgeDemolition or RoadWorksKind.BridgeReplacement)
            {
                outcome.Problem = ShareProblem.UnderWorks; // #1765
                return outcome;
            }

            RoadSegment hostData = em.GetComponentData<RoadSegment>(host);
            CrossSection hostSection = SegmentCrossSection.Read(em, host);
            DeckUse hostUse = DeckUseOf(hostSection), guestUse = DeckUseOf(section);
            float side = left ? -1f : 1f;
            float offset = level == StructureLevel.Beside ? side * SharedStructures.SideOffset(hostSection.TotalWidth, section.TotalWidth) : 0f;
            bool oneBox = false;
            if (tunnel)
            {
                offset = side * CellOffset(em, host, hostSection, section, math.abs(offset), out oneBox, out bool room);
                if (!room)
                {
                    outcome.Problem = ShareProblem.CannotCarryDeck;
                    return outcome;
                }
            }

            if (Taken(em, host, level, offset) || (level == StructureLevel.Beside && Stations.PlatformSites.PlatformOnSide(em, host, left)))
            {
                outcome.Problem = ShareProblem.Taken;
                return outcome;
            }

            // The line: the strictest grade and curve of both decks (a road-and-rail bridge keeps to the railway's).
            Bezier3 sub = hostData.Curve.Sub(t0, t1);
            outcome.Problem = SharedStructures.CheckLine(hostUse, guestUse, RoadGrading.SteepestGrade(RoadGrading.CurveProfile(sub)), RailSections.MinRadius(sub));
            if (outcome.Problem != ShareProblem.None)
            {
                return outcome;
            }

            List<RoadBridgeSpan> hostSpans = tunnel ? new List<RoadBridgeSpan>() : BridgeSpans(em, host);
            // A deck hung below keeps under the structure's girder where it is deepest, by its piers (#1765).
            float rise = SharedStructures.Rise(hostUse, guestUse, level, level == StructureLevel.Below ? DeepestDeck(hostSpans, hostData.Length, t0, t1) : RoadEngineering.DeckDepth);
            float needs = math.abs(rise) + RoadEngineering.DeckDepth;   // #1765: what the design of each span allows
            var over = new List<BridgeSpan>();
            bool inside = false;
            foreach (RoadBridgeSpan s in hostSpans)
            {
                if (s.T1 <= t0 + 1e-5f || s.T0 >= t1 - 1e-5f) continue;
                BridgeFormSpec design = BridgeRules.Current.FormOf(s.Type, s.Form);
                float spanLength = (s.T1 - s.T0) * hostData.Length;
                if (!SharedStructures.CanCarry(design, s.Above != 0, level, spanLength, needs, hostSection.TotalWidth + SharedStructures.Barrier + section.TotalWidth))
                {
                    outcome.Problem = ShareProblem.CannotCarryDeck;
                    return outcome;
                }

                over.Add(KeptBridges.InMetres(s, hostData.Length));
                inside |= design.TwoDecks;
            }

            if (level == StructureLevel.Below && inside)
            {
                // Inside a design with two decks it lies on the bottom chords of the shallowest trusses, no wider than the upper road; nowhere on spans of another design.
                float lower = SharedStructures.LowerRoad(over, BridgeRules.Current, guestUse.Clearance, RoadEngineering.DeckDepth);
                if (lower <= 0f || guestUse.Width > hostUse.Width + 1e-3f)
                {
                    outcome.Problem = ShareProblem.CannotCarryDeck;
                    return outcome;
                }

                rise = -lower;
            }

            if (level == StructureLevel.Beside)
            {
                foreach (RoadBridgeSpan s in hostSpans)
                {
                    if (s.T1 <= t0 + 1e-5f || s.T0 >= t1 - 1e-5f || !BridgeRules.Current.FormOf(s.Type, s.Form).HoldsEdge(s.Above != 0)) continue;
                    outcome.Problem = ShareProblem.EdgeTaken; // #1765
                    return outcome;
                }
            }

            // The new deck's line, and the part of the host's curve it runs along (g0 to g1).
            TerrainMap map = MapSession.HasMap ? MapSession.Current : null;
            float g0 = t0, g1 = t1;
            if (level == StructureLevel.Below && map != null)
            {
                var path = new BridgePath(RoadGrading.CurveProfile(sub));
                if (!SharedStructures.LowerDeckReach(path.Stations(map), 0f, path.Length, -rise, BridgeRules.Current.ViaductFrom, out float a, out float b))
                {
                    outcome.Problem = ShareProblem.NoRoomBelow;
                    return outcome;
                }

                g0 = math.lerp(t0, t1, path.TAt(a));
                g1 = math.lerp(t0, t1, path.TAt(b));
            }

            if (level == StructureLevel.Below && inside
                && ((g0 <= 1e-3f && PierBeyond(em, host, hostData, true, section, rise)) || (g1 >= 1f - 1e-3f && PierBeyond(em, host, hostData, false, section, rise))))
            {
                outcome.Problem = ShareProblem.PierBeyond;
                return outcome;
            }

            Bezier3 deck = hostData.Curve.Sub(g0, g1);
            deck = level == StructureLevel.Beside ? deck.Offset(offset) : Raised(deck, rise);
            outcome.Line = deck;      // a preview shows it, refused (too low) or not (#569)
            outcome.HasLine = true;
            float length = deck.Length();
            if (length < SharedStructures.MinLength)
            {
                outcome.Problem = level == StructureLevel.Below ? ShareProblem.NoRoomBelow : ShareProblem.NotAStructure;
                return outcome;
            }

            // A road's deck keeps its distance to dangerous goods below it, or beside its tunnel (#1363).
            if (section.Network == TrackNetwork.Road && Freight.FreightZones.RoadRefusal(em, deck, deck.A.y, deck.D.y, true, section.HalfWidth) != null)
            {
                outcome.Problem = ShareProblem.NearDanger;
                return outcome;
            }

            // What passes under the new deck: roads, roofs, boats.
            float3[] profile = RoadGrading.CurveProfile(deck);
            if (map != null && !tunnel)
            {
                BridgeDesign check = DesignBridges(em, map, deck, profile, section.HalfWidth, new BridgeWish { AsBefore = true }, host, out _);
                foreach (BridgeIssue issue in check.Issues)
                {
                    if (issue.Kind == BridgeIssueKind.LowClearance && issue.Short > outcome.Short)
                    {
                        outcome.Problem = ShareProblem.TooLow;
                        outcome.Short = issue.Short;
                    }
                }

                if (outcome.Problem != ShareProblem.None)
                {
                    return outcome;
                }
            }

            // Its structure: the part of its host's it shares, priced and timed whether it is built now or only planned (#1765).
            outcome.Length = length;
            outcome.Rise = rise;
            RoadTunnel how = em.HasComponent<RoadTunnel>(host) ? em.GetComponentData<RoadTunnel>(host) : new RoadTunnel { Method = DigMethod.TunnelBoring };
            if (oneBox) how.Form = TunnelForm.SharedBox; // one wide box with a wall in common (Øresund, #1679)
            var deckSpans = new List<RoadBridgeSpan>();
            bool game = context == TerraformContext.Game;
            if (tunnel && game)
            {
                var all = new bool[profile.Length];
                for (int k = 0; k < all.Length; k++) all[k] = true;
                UndergroundTunnels.Result own = UndergroundTunnels.Assess(profile, all, section, how.Method, how.Layout, null, null, priced: true);
                double basin = how.Method == DigMethod.ImmersedTube ? DigRates.Current.ImmersedSetupCents / 100.0 : 0.0;
                outcome.Cost = oneBox ? SharedStructures.SharedBoxCost(own.Cost, own.EquipmentCost, basin) : SharedStructures.TunnelCost(own.Cost, own.EquipmentCost);
            }
            else if (!tunnel)
            {
                float range = math.max(1e-5f, g1 - g0);
                foreach (RoadBridgeSpan s in hostSpans)
                {
                    if (s.T1 <= g0 + 1e-5f || s.T0 >= g1 - 1e-5f) continue;
                    deckSpans.Add(s.Over(math.saturate((math.max(s.T0, g0) - g0) / range), math.saturate((math.min(s.T1, g1) - g0) / range)));
                }

                if (game) PriceDeck(ref outcome, deckSpans, profile, map, section, level);
            }

            if (!build)
            {
                return outcome;
            }

            // Build it: its own ends, its own network, carried by the host's structure.
            var touched = new HashSet<Entity>();
            Entity n0 = CreateNode(em, deck.A), n1 = CreateNode(em, deck.D);
            touched.Add(n0);
            touched.Add(n1);
            section = SectionAt(section, deck.Position(0.5f).xz, out Core.Setup.TrafficSides sides);   // #1729: one side from end to end
            Entity segment = CreateSegment(em, n0, n1, deck, section, hostData.Vertical);
            SegmentSides.Set(em, segment, sides);
            em.AddComponentData(segment, new SharedStructure { Host = host, Level = level, Offset = level == StructureLevel.Beside ? offset : rise });
            if (tunnel)
            {
                if (oneBox && em.HasComponent<RoadTunnel>(host)) em.SetComponentData(host, how);

                // One tunnel: its lights, fans and safety works, upkeep and power, are the host's.
                em.AddComponentData(segment, new RoadTunnel
                {
                    Method = how.Method,
                    Layout = how.Layout,
                    Form = oneBox ? TunnelForm.SharedBox : TunnelForm.Plain,
                    Stretch = true,
                    WorksStartMs = how.WorksStartMs,
                    WorksDays = how.WorksDays,
                });
            }
            else
            {
                DynamicBuffer<RoadBridgeSpan> spans = em.AddBuffer<RoadBridgeSpan>(segment);
                foreach (RoadBridgeSpan s in deckSpans) spans.Add(s);
                if (game)
                {
                    // Built over the days its works take, closed meanwhile, like any new bridge (#152); half of the deck
                    // that carries it is closed for them, where it can stay half open (#1765).
                    RoadWorksSystem.Start(em, segment, RoadWorksKind.Construction, outcome.Days, phased: false, context);
                    if (outcome.StructureDays > 0) RoadWorksSystem.Start(em, host, RoadWorksKind.BridgeWidening, outcome.StructureDays, hostSection.Lanes.Count >= 2, context);
                }
            }

            Commit(em, touched);
            outcome.Deck = segment;
            return outcome;
        }

        /// <summary>How far past a double-deck truss its lower road is looked after: a bridge whose first span is longer leaves it room to turn away.</summary>
        const float WayOutReach = 60f;

        /// <summary>The cosine of the bend up to which a bridge beyond goes straight on (30 degrees).</summary>
        const float OnwardCosine = 0.87f;

        /// <summary>
        /// Whether the first pier of the bridge that goes straight on from one end of a structure stands in the way of a road
        /// that leaves it <paramref name="rise"/> metres off its deck, inside its trusses (#1765).
        /// </summary>
        static bool PierBeyond(EntityManager em, Entity host, in RoadSegment data, bool atStart, CrossSection section, float rise)
        {
            Entity node = atStart ? data.Start : data.End;
            if (node == Entity.Null || !em.Exists(node) || !em.HasBuffer<NodeSegment>(node)) return false;
            float2 outward = math.normalizesafe(data.Curve.Direction(atStart ? 0f : 1f).xz) * (atStart ? -1f : 1f);
            float3 end = data.Curve.Position(atStart ? 0f : 1f);
            var strips = new List<PierRoom.Strip>();
            PierRoom.Strips(section, PlacedPier.HalfAcross, strips);
            var supports = new List<SupportBox>();
            foreach (NodeSegment n in em.GetBuffer<NodeSegment>(node, isReadOnly: true))
            {
                if (n.Segment == host || !em.Exists(n.Segment) || !BridgeSupports.SpanMeets(em, n.Segment, node) || IsCarriedDeck(em, n.Segment, out _)) continue;
                RoadSegment other = em.GetComponentData<RoadSegment>(n.Segment);
                bool starts = other.Start == node;
                if (math.dot(outward, math.normalizesafe(other.Curve.Direction(starts ? 0f : 1f).xz) * (starts ? 1f : -1f)) < OnwardCosine) continue;
                DynamicBuffer<RoadBridgeSpan> spans = KeptBridges.Of(em, n.Segment);
                RoadBridgeSpan span = spans[starts ? 0 : spans.Length - 1];
                float first = (span.T1 - span.T0) * other.Length;
                if (first > WayOutReach) continue;

                // The pier at the node is the truss's own, which leaves the way free: only what stands farther on counts.
                supports.Clear();
                BridgeSupports.Of(em, n.Segment, other, KeptBridges.DeckHalf(em, n.Segment, SegmentCrossSection.HalfWidth(em, n.Segment)), supports);
                supports.RemoveAll(s => math.distance(new float2(s.Plan.Centre.X, s.Plan.Centre.Y), end.xz) < first * 0.5f);
                int steps = (int)math.ceil((first + UnderStep) / UnderStep);
                for (int k = 0; k <= steps; k++)
                {
                    float along = math.min(1f, k * UnderStep / math.max(1f, other.Length)), t = starts ? along : 1f - along;
                    float3 p = other.Curve.Position(t), dir = math.normalizesafe(new float3(1f, 0f, 1f) * other.Curve.Direction(t));
                    p.y += rise;
                    foreach (SupportBox s in supports)
                    {
                        if (p.y < s.Top - LandmarkDeckJoinHeight && Meets(s, p, dir, section.HalfWidth, strips, 0f)) return true;
                    }
                }
            }

            return false;
        }

        /// <summary>
        /// The price and days of a second deck on a bridge (#1765): along each span its share of the structure, timed as a
        /// new bridge of those spans. One beside the bridge widens every pier; one under or over it stands on them.
        /// </summary>
        static void PriceDeck(ref ShareOutcome outcome, List<RoadBridgeSpan> spans, float3[] profile, TerrainMap map, CrossSection section, StructureLevel level)
        {
            var path = new BridgePath(profile);
            BridgeStation[] stations = map != null ? path.Stations(map) : null;
            bool beside = level == StructureLevel.Beside;
            BridgeQuantities q = WideningQuantities(spans, path, stations, section.TotalWidth + (beside ? SharedStructures.Barrier : 0f), section.TotalWidth);
            if (!beside) (q.Piers, q.PierMetres, q.PiersInWater) = (0, 0.0, 0);
            foreach (RoadBridgeSpan span in spans)
            {
                float a = path.AlongAt(span.T0), b = path.AlongAt(span.T1);
                float high = stations != null ? BridgeDesigner.MeanHeight(stations, a, b) : 0f;
                outcome.Cost += SharedStructures.SpanCost(BridgeRules.Current, span.Type, b - a, section.TotalWidth, high, level, span.Form, BridgeTraffic.Of(section));
                if (span.Type != BridgeType.Viaduct) q.MainSpan = System.Math.Max(q.MainSpan, b - a);
            }

            outcome.StructureDays = (int)math.ceil(RoadWorksRules.Current.StructureDays(q));
            outcome.Days = RoadWorksRules.Current.BuildDays(new RoadBuildQuantities
            {
                Class = section.Class,
                Width = section.TotalWidth,
                Length = outcome.Length,
                StructureLength = outcome.Length,
                Structures = q,
                DigCostBp = 10_000,
            });
        }

        /// <summary>
        /// Distance between the centre lines of a tunnel's line and one added beside it (#1679), at least
        /// <paramref name="decks"/>, what their decks need: in one box where the method builds a box
        /// (<paramref name="oneBox"/>), their insides with a wall between; else two bores with ground between them.
        /// No <paramref name="room"/> beside a box that already has a form of its own.
        /// </summary>
        static float CellOffset(EntityManager em, Entity host, CrossSection hostSection, CrossSection section, float decks, out bool oneBox, out bool room)
        {
            RoadTunnel how = em.HasComponent<RoadTunnel>(host) ? em.GetComponentData<RoadTunnel>(host) : new RoadTunnel { Method = DigMethod.TunnelBoring };
            float length = em.GetComponentData<RoadSegment>(host).Curve.Length();
            TunnelSection a = UndergroundTunnels.SectionOf(hostSection, how, length);
            TunnelSection b = UndergroundTunnels.SectionOf(section, how.Method, how.Layout, length, DigClass.Soil);
            oneBox = a.Shape == TunnelShape.Box;
            room = how.Method != DigMethod.Floating
                && (!oneBox || how.Form == TunnelForm.Auto || how.Form == TunnelForm.Plain || how.Form == TunnelForm.SharedBox);
            float apart = oneBox ? TunnelProfiles.SharedOffset(a, b)
                : (a.TotalWidth + b.TotalWidth) * 0.5f + (a.HasService && a.ServiceOffset > 0f ? a.ServiceOffset + a.ServiceOuter * 0.5f - a.TotalWidth * 0.5f : 0f) + BoreGap;
            return math.max(decks, apart);
        }

        /// <summary>Ground left between a tunnel's bore and one added beside it, metres.</summary>
        const float BoreGap = 3f;

        /// <summary>A curve moved up (or down) by <paramref name="rise"/> metres.</summary>
        static Bezier3 Raised(in Bezier3 curve, float rise)
        {
            var up = new float3(0f, rise, 0f);
            return new Bezier3(curve.A + up, curve.B + up, curve.C + up, curve.D + up);
        }

        /// <summary>Whether the structure already carries a deck at this level (beside: on that side).</summary>
        static bool Taken(EntityManager em, Entity host, StructureLevel level, float offset)
        {
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<SharedStructure>());
            using NativeArray<SharedStructure> shares = query.ToComponentDataArray<SharedStructure>(Allocator.Temp);
            foreach (SharedStructure s in shares)
            {
                if (s.Host == host && s.Level == level && (level != StructureLevel.Beside || math.sign(s.Offset) == math.sign(offset)))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Whether two segments are decks of one structure (one carries the other), so neither is in the other's way.</summary>
        static bool SameStructure(EntityManager em, Entity a, Entity b) =>
            (em.HasComponent<SharedStructure>(a) && em.GetComponentData<SharedStructure>(a).Host == b) ||
            (em.HasComponent<SharedStructure>(b) && em.GetComponentData<SharedStructure>(b).Host == a);

        /// <summary>
        /// Keeps decks with their structure when a segment is split: the pieces
        /// of a carried deck are both carried by its host; the decks a split
        /// host carried go to the piece nearest them.
        /// </summary>
        static void CarrySharedStructure(EntityManager em, Entity old, bool carried, SharedStructure share, Entity left, Entity right)
        {
            if (carried)
            {
                em.AddComponentData(left, share);
                em.AddComponentData(right, share);
            }

            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<SharedStructure>(), ComponentType.ReadOnly<RoadSegment>());
            using NativeArray<Entity> decks = query.ToEntityArray(Allocator.Temp);
            if (decks.Length == 0)
            {
                return;
            }

            Bezier3 l = em.GetComponentData<RoadSegment>(left).Curve, r = em.GetComponentData<RoadSegment>(right).Curve;
            foreach (Entity deck in decks)
            {
                SharedStructure s = em.GetComponentData<SharedStructure>(deck);
                if (s.Host != old)
                {
                    continue;
                }

                float3 middle = em.GetComponentData<RoadSegment>(deck).Curve.Position(0.5f);
                s.Host = l.DistanceXZ(middle) <= r.DistanceXZ(middle) ? left : right;
                em.SetComponentData(deck, s);
            }
        }
    }
}
