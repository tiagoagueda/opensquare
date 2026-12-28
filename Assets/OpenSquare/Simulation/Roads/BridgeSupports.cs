using System.Collections.Generic;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using Unity.Entities;
using Unity.Mathematics;
using Vector2 = System.Numerics.Vector2;

namespace OpenSquare.Simulation.Roads
{
    /// <summary>A pier, tower leg or abutment of a built bridge on the ground plan, and the height it reaches (#1765).</summary>
    public struct SupportBox
    {
        public PlanBox Plan;

        /// <summary>World Y of its top: the deck's surface, or the top of a tower beside it.</summary>
        public float Top;

        /// <summary>A leg placed for the street below: it may stand in a median or on a verge.</summary>
        public bool Placed;
    }

    /// <summary>
    /// Where the supports of a segment's bridge stand (#1765), for whatever passes or is put below it: one place for
    /// roads, buildings and foundations to ask. Derived from the kept spans and placed piers; never saved.
    /// </summary>
    public static class BridgeSupports
    {
        /// <summary>How far a tower's legs stand outside the deck's edge, metres, their own thickness counted (as <c>RoadMeshBuilder</c> draws them).</summary>
        public const float TowerOutside = 1.75f;

        // Scratch, for one segment at a time.
        static readonly List<PierFoot> s_Feet = new List<PierFoot>();
        static readonly PierShape s_Shape = new PierShape();

        /// <summary>
        /// Adds the supports of a segment's bridges, <paramref name="half"/> metres wide each side, in order along it: each
        /// foot of a pier in its own form (<see cref="BridgePiers"/>), an arch's springings, towers' legs and abutments. A
        /// second deck beside a structure has the piers it stands on there; one over or under it stands on the structure's.
        /// </summary>
        public static void Of(EntityManager em, Entity segment, in RoadSegment data, float half, List<SupportBox> into)
        {
            DynamicBuffer<RoadBridgeSpan> spans = KeptBridges.Of(em, segment);
            if (!spans.IsCreated || spans.Length == 0) return;
            bool carried = RoadNetworkEditor.IsCarriedDeck(em, segment, out SharedStructure share);
            if (carried && share.Level != StructureLevel.Beside) return;
            bool guideway = !carried && IsGuideway(em, segment);
            foreach (Joint joint in Joints(spans, data, carried, half))
            {
                if (carried && HostPier(em, share, joint.At, out _, out _)) continue; // it hangs on that pier's beam
                Add(data, KeptBridges.PiersOf(em, segment), joint, half, guideway, into);
            }

            if (carried) return;
            foreach (RoadBridgeSpan s in spans)
            {
                if (s.Type != BridgeType.Swing) continue; // the round pier it turns on, or one for each of two arms
                float radius = BridgePiers.PivotRadius(half), length = (s.T1 - s.T0) * data.Length;
                float aside = s.Form == BridgeForm.DoubleSwing && length > 0f ? MovableMotion.Pivot(length, half) / length : 0.5f;
                Pivot(data, math.lerp(s.T0, s.T1, aside), radius, into);
                if (aside < 0.5f) Pivot(data, math.lerp(s.T0, s.T1, 1f - aside), radius, into);
            }
        }

        static void Pivot(in RoadSegment data, float t, float radius, List<SupportBox> into)
        {
            float3 at = data.Curve.Position(t);
            into.Add(Foot(at, Along(data, t), new PierFoot(0f, 0f, radius, radius), at.y));
        }

        /// <summary>
        /// Adds the supports of a bridge that carries no road, a canal's (<c>CanalBridgeShape</c>): its spans in metres along
        /// its path, piers where one meets the next and an abutment at each end.
        /// </summary>
        public static void Of(IReadOnlyList<BridgeSpan> spans, BridgePath path, float half, BridgeRules rules, List<SupportBox> into)
        {
            for (int k = 0; k <= spans.Count; k++)
            {
                bool joined = k > 0 && k < spans.Count && math.abs(spans[k].From - spans[k - 1].To) < 0.01f;
                if (k > 0 && !joined) End(spans[k - 1].To);
                if (k == spans.Count) break;
                if (!joined)
                {
                    End(spans[k].From);
                    continue;
                }

                float3 at = path.PositionAt(spans[k].From);
                BridgePierForm form = BridgePiers.Between(spans[k], spans[k - 1], half, at.y - (MapSession.HasMap ? MapSession.GroundHeight(at.x, at.z) : 0f), rules, out PierBrief brief);
                BridgePiers.Solids(form, brief, s_Feet);
                foreach (PierFoot foot in s_Feet) into.Add(Foot(at, path.DirectionAt(spans[k].From).xz, foot, at.y));
                if (s_Feet.Count == 0) End(spans[k].From);
            }

            void End(float along)
            {
                float3 at = path.PositionAt(along);
                into.Add(Foot(at, path.DirectionAt(along).xz, new PierFoot(0f, 0f, half, OverheadStructures.PierHalfThickness), at.y));
            }
        }

        /// <summary>One place where a segment's bridge stands on the ground.</summary>
        struct Joint
        {
            /// <summary>The parameter on the curve, the point of the road and the ground under it.</summary>
            public float T;
            public float3 At;
            public float Ground;

            /// <summary>The spans that meet there, in metres: the later, whose pier it is, and the earlier; the same twice at an end.</summary>
            public BridgeSpan Span, Other;
            public bool Joined;

            /// <summary>One of its spans is the short one over a trestle's tower (<see cref="BridgeRules.IsTowerSpan"/>), and, where that is the later one, how long it is, else 0.</summary>
            public bool Trestle;
            public float TowerSpan;

            /// <summary>It is where the last of the spans ends, not where <see cref="Span"/> starts.</summary>
            public bool Last;

            /// <summary>How high the tower or pylon there stands over the deck, metres; 0 for none.</summary>
            public readonly float Tower => math.max(BridgeTowers.HeightAt(BridgeRules.Current, Span, end: Last), Joined ? BridgeTowers.HeightAt(BridgeRules.Current, Other, end: true) : 0f);

            /// <summary>Whether a pontoon floats there and no pier stands (<see cref="BridgePontoon"/>).</summary>
            public readonly bool Afloat(float width) => MapSession.HasMap && BridgePontoon.Floats(Span, Other, width, MapSession.Current.LowWaterDepthAt(At.xz));
        }

        static IEnumerable<Joint> Joints(DynamicBuffer<RoadBridgeSpan> kept, RoadSegment data, bool carried, float half)
        {
            var spans = new List<RoadBridgeSpan>(kept.Length);
            var metres = new List<BridgeSpan>(kept.Length);
            foreach (RoadBridgeSpan s in kept)
            {
                spans.Add(s);
                metres.Add(InMetres(s, data.Length, carried, half));
            }

            for (int k = 0; k < spans.Count; k++)
            {
                BridgeSpan span = metres[k];
                bool joined = k > 0 && math.abs(spans[k].T0 - spans[k - 1].T1) <= KeptBridges.Tolerance;
                Joint start = At(data, spans[k].T0, span, joined ? metres[k - 1] : span, joined);
                bool tower = BridgeRules.IsTowerSpan(metres, k);
                start.Trestle = tower || (k > 0 && BridgeRules.IsTowerSpan(metres, k - 1));
                start.TowerSpan = tower ? span.Length : 0f;
                yield return start;
                bool ends = k == spans.Count - 1 || math.abs(spans[k + 1].T0 - spans[k].T1) > KeptBridges.Tolerance;
                if (!ends) continue;
                Joint last = At(data, spans[k].T1, span, span, false);
                last.Last = true;
                yield return last;
            }
        }

        static Joint At(in RoadSegment data, float t, in BridgeSpan span, in BridgeSpan other, bool joined)
        {
            float3 at = data.Curve.Position(t);
            return new Joint { T = t, At = at, Ground = MapSession.HasMap ? MapSession.GroundHeight(at.x, at.z) : 0f, Span = span, Other = other, Joined = joined };
        }

        /// <summary>A kept span as it stands: a second deck's is drawn as a plain viaduct's, on piers of its structure's form.</summary>
        static BridgeSpan InMetres(in RoadBridgeSpan span, float length, bool carried, float half)
        {
            BridgeSpan s = KeptBridges.InMetres(span, length);
            return carried ? CarriedSpan(s, half) : s;
        }

        /// <summary>A span of a deck beside another structure's, as it is drawn: a plain one, on piers of the form its structure's have.</summary>
        public static BridgeSpan CarriedSpan(in BridgeSpan span, float half) =>
            new BridgeSpan(span.From, span.To, BridgeType.Viaduct, false, BridgeForm.Standard, BridgePiers.Resolve(span.Pier, BridgeRules.Current.FormOf(span.Type, span.Form), half));

        /// <summary>Whether a segment's plain spans are a maglev's beams or a vacuum tube, on piers of their own.</summary>
        static bool IsGuideway(EntityManager em, Entity segment)
        {
            CrossSection section = SegmentCrossSection.Read(em, segment);
            return section.Network == TrackNetwork.Rail && RailSections.RailOf(section) is RailCrossSection rail && RailRules.Current.LookOf(rail.Kind) != TrackLook.Ballasted;
        }

        static void Add(in RoadSegment data, DynamicBuffer<RoadBridgePier> piers, in Joint joint, float half, bool guideway, List<SupportBox> into)
        {
            float3 at = joint.At;
            float2 along = Along(data, joint.T);
            float tower = joint.Tower;
            if (tower <= 0f && !joint.Afloat(2f * half) && KeptBridges.TryPier(piers, joint.T, out RoadBridgePier pier))
            {
                into.Add(Leg(at, along, pier.Left));
                if (pier.Form == PierForm.Portal) into.Add(Leg(at, along, pier.Right));
                return;
            }

            AddUnplaced(joint, along, half, guideway, into);
        }

        /// <summary>Adds the piers and towers of a bridge that carries a funicular or a monorail (#1765): where its spans meet, not its two ends.</summary>
        public static void OfLine(BridgePath path, IReadOnlyList<BridgeSpan> spans, float half, List<SupportBox> into)
        {
            for (int i = 1; i < spans.Count; i++)
            {
                bool tower = BridgeRules.IsTowerSpan(spans, i);
                float3 at = path.PositionAt(spans[i].From);
                float2 along = math.normalizesafe(path.DirectionAt(spans[i].From).xz, new float2(1f, 0f));
                var joint = new Joint { At = at, Ground = MapSession.HasMap ? MapSession.GroundHeight(at.x, at.z) : 0f, Span = spans[i], Other = spans[i - 1], Joined = true, Trestle = tower || BridgeRules.IsTowerSpan(spans, i - 1), TowerSpan = tower ? spans[i].Length : 0f };
                AddUnplaced(joint, along, half, false, into);
            }
        }

        /// <summary>Adds the support at a joint where no pier was placed for the street below.</summary>
        static void AddUnplaced(in Joint joint, float2 along, float half, bool guideway, List<SupportBox> into)
        {
            float3 at = joint.At;
            float tower = joint.Tower;
            if (joint.Afloat(2f * half))
            {
                var pontoon = new BridgePontoon(2f * half, math.min(joint.Span.Length, joint.Other.Length));
                into.Add(Foot(at, along, new PierFoot(0f, 0f, pontoon.Across * 0.5f, pontoon.Along * 0.5f), at.y));
                return;
            }

            BridgeRules rules = BridgeRules.Current;
            if (BridgePiers.ArchBlock(joint.Span, joint.Other, half, rules, out PierFoot block, out float under, at.y - joint.Ground))
            {
                // Vaults stand on masonry up to the road, with no other pier in it.
                bool vault = tower <= 0f && (BridgePiers.IsVault(joint.Span) || BridgePiers.IsVault(joint.Other));
                if (vault || at.y - under - joint.Ground >= 0.5f) into.Add(Foot(at, along, block, vault ? at.y : at.y - under));
                if (vault) return;
            }

            var whole = new PierFoot(0f, 0f, tower > 0f ? half + TowerOutside : half, OverheadStructures.PierHalfThickness);
            bool plain = joint.Span.Type == BridgeType.Viaduct && joint.Other.Type == BridgeType.Viaduct;
            if (tower <= 0f && !(guideway && plain) && (joint.Joined || ViaductRamps.Aloft(at.y, joint.Ground, rules)))
            {
                BridgePierForm form = BridgePiers.Between(joint.Span, joint.Other, half, at.y - joint.Ground, rules, out PierBrief brief, joint.Trestle);
                BridgePiers.Solids(form, brief, s_Feet);
                if (form == BridgePierForm.SteelTower && joint.TowerSpan > 0f && s_Feet.Count > 0)
                {
                    // The braces of a trestle's tower close the whole of its short span (#1765).
                    PierFoot legs = s_Feet[0];
                    s_Feet[0] = new PierFoot(legs.Across, joint.TowerSpan * 0.5f, legs.HalfAcross, joint.TowerSpan * 0.5f + legs.HalfAlong);
                }

                foreach (PierFoot foot in s_Feet) into.Add(Foot(at, along, foot, at.y));
                if (s_Feet.Count > 0) return;
            }

            into.Add(Foot(at, along, whole, at.y + tower));
        }

        static float2 Along(in RoadSegment data, float t) => math.normalizesafe(data.Curve.Direction(t).xz, new float2(1f, 0f));

        static SupportBox Foot(float3 at, float2 along, in PierFoot foot, float top)
        {
            float2 p = at.xz + new float2(along.y, -along.x) * foot.Across + along * foot.Along;
            return new SupportBox { Plan = new PlanBox(new Vector2(p.x, p.y), new Vector2(along.x, along.y), foot.HalfAlong, foot.HalfAcross), Top = top };
        }

        /// <summary>
        /// Adds what of a segment's piers hangs over the ground, <paramref name="half"/> metres of deck each side: the beams
        /// of its portals, which reach past the deck to their legs, the heads of its placed columns, those that carry a second deck beside the structure, and
        /// the heads and arms of its ordinary piers.
        /// </summary>
        public static void Beams(EntityManager em, Entity segment, in RoadSegment data, float half, List<OverheadDeck> into)
        {
            DynamicBuffer<RoadBridgeSpan> spans = KeptBridges.Of(em, segment);
            if (!spans.IsCreated || spans.Length == 0) return;
            BridgeRules rules = BridgeRules.Current;
            bool carried = RoadNetworkEditor.IsCarriedDeck(em, segment, out SharedStructure share);
            if (carried && share.Level != StructureLevel.Beside) return;
            bool guideway = !carried && IsGuideway(em, segment);
            DynamicBuffer<RoadBridgePier> piers = KeptBridges.PiersOf(em, segment);
            foreach (Joint joint in Joints(spans, data, carried, half))
            {
                float2 along = Along(data, joint.T);
                float deep = BridgePiers.DepthOver(joint.Span, joint.Other, rules);
                if (carried && HostPier(em, share, joint.At, out RoadBridgePier under, out float hostHalf))
                {
                    if (CarriedBeam(under, hostHalf, half, share.Offset, out float lo, out float hi)) into.Add(Beam(joint.At, along, lo, hi, PlacedPier.HalfAlong * 1.2f, joint.At.y - deep - PierRoom.Beam(under.Form, under.Left, under.Right, rules)));
                    continue;
                }

                if (joint.Tower > 0f || joint.Afloat(2f * half)) continue;
                if (KeptBridges.TryPier(piers, joint.T, out RoadBridgePier pier))
                {
                    float from = math.min(-half * PlacedPier.HeadShare, pier.Left - PlacedPier.HalfAcross), to = math.max(half * PlacedPier.HeadShare, pier.Right + PlacedPier.HalfAcross);
                    into.Add(Beam(joint.At, along, from, to, PlacedPier.HalfAlong * 1.2f, joint.At.y - deep - PierRoom.Beam(pier.Form, pier.Left, pier.Right, rules)));
                    continue;
                }

                if ((guideway && joint.Span.Type == BridgeType.Viaduct) || (!joint.Joined && !ViaductRamps.Aloft(joint.At.y, joint.Ground, rules))) continue;
                BridgePiers.Shape(BridgePiers.Between(joint.Span, joint.Other, half, joint.At.y - joint.Ground, rules, out PierBrief brief, joint.Trestle), brief, s_Shape);
                foreach (PierPart part in s_Shape.Parts)
                {
                    if (part.Bottom.Y <= 1e-3f) continue;
                    into.Add(Beam(joint.At, along, math.min(part.Bottom.X - part.BottomHalf.X, part.Top.X - part.TopHalf.X), math.max(part.Bottom.X + part.BottomHalf.X, part.Top.X + part.TopHalf.X),
                        math.max(part.BottomHalf.Y, part.TopHalf.Y), joint.Ground + part.Bottom.Y));
                }
            }
        }

        static OverheadDeck Beam(float3 at, float2 along, float from, float to, float halfAlong, float underside)
        {
            float2 middle = at.xz + new float2(along.y, -along.x) * ((from + to) * 0.5f);
            return new OverheadDeck(new PlanBox(new Vector2(middle.x, middle.y), new Vector2(along.x, along.y), halfAlong, (to - from) * 0.5f), underside);
        }

        /// <summary>How near a joint of a second deck a placed pier of its structure is the one it stands on, metres along it.</summary>
        const float SamePier = 2f;

        /// <summary>
        /// The placed pier of the structure that carries a deck beside it, where one stands level with
        /// <paramref name="at"/> of that deck, and half the structure's own width.
        /// </summary>
        public static bool HostPier(EntityManager em, in SharedStructure share, float3 at, out RoadBridgePier pier, out float hostHalf)
        {
            pier = default;
            hostHalf = 0f;
            DynamicBuffer<RoadBridgePier> piers = KeptBridges.PiersOf(em, share.Host);
            if (!piers.IsCreated || piers.Length == 0) return false;
            RoadSegment host = em.GetComponentData<RoadSegment>(share.Host);
            float t = host.Curve.ClosestT(at), best = SamePier;
            foreach (RoadBridgePier p in piers)
            {
                float off = math.abs(p.T - t) * host.Length;
                if (off > best) continue;
                best = off;
                pier = p;
            }

            if (pier.Form == PierForm.Ordinary) return false;
            hostHalf = SegmentCrossSection.HalfWidth(em, share.Host);
            return true;
        }

        /// <summary>
        /// How far a placed pier's beam goes on under a deck beside its structure, metres right of that deck's middle: from
        /// where the structure's own beam ends; false where that one reaches under the whole of it.
        /// </summary>
        public static bool CarriedBeam(in RoadBridgePier pier, float hostHalf, float half, float offset, out float from, out float to)
        {
            float left = math.min(-hostHalf * PlacedPier.HeadShare, pier.Left - PlacedPier.HalfAcross) - offset, right = math.max(hostHalf * PlacedPier.HeadShare, pier.Right + PlacedPier.HalfAcross) - offset;
            from = offset > 0f ? right : -half * PlacedPier.HeadShare;
            to = offset > 0f ? half * PlacedPier.HeadShare : left;
            return to - from > 0.05f;
        }

        /// <summary>
        /// The beams under a segment's deck that go on from placed piers of the structure beside it, in metres along
        /// <paramref name="path"/>: a <see cref="PlacedPier"/> of no leg (<see cref="PierForm.Ordinary"/>) from its left to its
        /// right end. Where the structure's own beam reaches far enough its ends are the same.
        /// </summary>
        public static void CarriedBeams(EntityManager em, Entity segment, in SharedStructure share, BridgePath path, float half, List<(PlacedPier beam, float depth)> into)
        {
            DynamicBuffer<RoadBridgeSpan> spans = KeptBridges.Of(em, segment);
            if (!spans.IsCreated || share.Level != StructureLevel.Beside) return;
            foreach (Joint joint in Joints(spans, em.GetComponentData<RoadSegment>(segment), true, half))
            {
                if (!HostPier(em, share, joint.At, out RoadBridgePier pier, out float hostHalf)) continue;
                if (!CarriedBeam(pier, hostHalf, half, share.Offset, out float from, out float to)) from = to = 0f;
                into.Add((new PlacedPier(path.AlongAt(joint.T), PierForm.Ordinary, from, to), PierRoom.Beam(pier.Form, pier.Left, pier.Right, BridgeRules.Current)));
            }
        }

        static SupportBox Leg(float3 at, float2 along, float offset)
        {
            float2 p = at.xz + new float2(along.y, -along.x) * offset;
            return new SupportBox
            {
                Plan = new PlanBox(new Vector2(p.x, p.y), new Vector2(along.x, along.y), PlacedPier.HalfAlong, PlacedPier.HalfAcross),
                Top = at.y,
                Placed = true,
            };
        }

        /// <summary>
        /// Whether the pier under a segment's end in the air is this segment's to draw and found: pieces of one bridge
        /// that meet there share it: the one whose pier was placed for a street below has it, then the widest, then the
        /// first in the city's order.
        /// </summary>
        public static bool OwnsEnd(EntityManager em, Entity segment, bool atStart)
        {
            RoadSegment data = em.GetComponentData<RoadSegment>(segment);
            Entity node = atStart ? data.Start : data.End;
            if (node == Entity.Null || !em.Exists(node) || !em.HasBuffer<NodeSegment>(node) || RoadNetworkEditor.IsCarriedDeck(em, segment, out _)) return true;
            float half = KeptBridges.DeckHalf(em, segment, SegmentCrossSection.HalfWidth(em, segment));
            bool placed = PlacedAt(em, segment, atStart);
            foreach (NodeSegment s in em.GetBuffer<NodeSegment>(node, isReadOnly: true))
            {
                if (s.Segment == segment || !em.Exists(s.Segment) || !SpanMeets(em, s.Segment, node) || RoadNetworkEditor.IsCarriedDeck(em, s.Segment, out _)) continue;
                bool theirs = PlacedAt(em, s.Segment, em.GetComponentData<RoadSegment>(s.Segment).Start == node);
                if (theirs != placed)
                {
                    if (theirs) return false;
                    continue;
                }

                float other = KeptBridges.DeckHalf(em, s.Segment, SegmentCrossSection.HalfWidth(em, s.Segment));
                if (other > half + 0.01f || (math.abs(other - half) <= 0.01f && RoadNetworkEditor.CompareOrder(em, s.Segment, segment) < 0)) return false;
            }

            return true;
        }

        static bool PlacedAt(EntityManager em, Entity segment, bool atStart) => KeptBridges.TryPier(KeptBridges.PiersOf(em, segment), atStart ? 0f : 1f, out _);

        /// <summary>Whether a segment's bridge reaches one of its nodes.</summary>
        public static bool SpanMeets(EntityManager em, Entity segment, Entity node)
        {
            DynamicBuffer<RoadBridgeSpan> spans = KeptBridges.Of(em, segment);
            if (!spans.IsCreated || spans.Length == 0) return false;
            RoadSegment data = em.GetComponentData<RoadSegment>(segment);
            return (data.Start == node && spans[0].T0 <= KeptBridges.Tolerance) || (data.End == node && spans[spans.Length - 1].T1 >= 1f - KeptBridges.Tolerance);
        }
    }
}
