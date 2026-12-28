using System.Collections.Generic;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Simulation.Roads;
using Unity.Mathematics;

namespace OpenSquare.Presentation.Roads
{
    /// <summary>
    /// Bridges under a road deck, at true scale: piers and abutments, haunched
    /// girders, arches under or over the deck with their columns or hangers,
    /// cable-stayed pylons with their fans of stays, suspension towers with
    /// their main cables, hangers and anchorages, and the piers and towers of
    /// spans that open. Decks are drawn as deep as they are priced and checked
    /// (<see cref="BridgeRules.DepthAt"/>), and piers reach up to them. Legs,
    /// ribs and cables are sized by the span and the width (#1765). Each part
    /// in its design's material (RoadMeshBuilder.BridgeParts.cs).
    /// </summary>
    public sealed partial class RoadMeshBuilder
    {
        /// <summary>One span while it is drawn: what every drawing function of a bridge reads.</summary>
        sealed class SpanFrame
        {
            public BridgePath Path;
            public IReadOnlyList<BridgeSpan> Spans;
            public int Index;

            /// <summary>The first and last span of the structure it belongs to: spans that touch.</summary>
            public int First, Last;

            public float HalfWidth;
            public BridgeRules Rules;

            /// <summary>One submesh for all of it (the road tool's preview), or -1: each part in its design's material.</summary>
            public int One;

            /// <summary>How deep the deck drawn with the road is; what holds it is drawn under that.</summary>
            public float Slab;

            public BridgeFormSpec Spec => Rules.FormOf(Span.Type, Span.Form);

            /// <summary>The submesh of what spans: ribs, girders, towers. An arch over the deck is steel.</summary>
            public int Deck => One >= 0 ? One : SubMeshOf(Span.Above ? BridgeMaterial.PaintedSteel : Spec.Material);

            /// <summary>The submesh of what stands on the ground: piers, abutments, anchorages.</summary>
            public int Solid => One >= 0 ? One : SubMeshOf(Spec.PierMaterial);

            public int Cable => One >= 0 ? One : CableSubMesh;

            /// <summary>How deep the deck of a plain viaduct span is here: a guideway's beam or a tube on its saddles is shallower than a road's deck.</summary>
            public float ViaductDepth;

            public BridgeSpan Span => Spans[Index];
            public float Length => Spans[Index].Length;
            public float StructureFrom => Spans[First].From;
            public float StructureTo => Spans[Last].To;
            public bool JoinedBefore => Index > First;
            public bool JoinedAfter => Index < Last;

            public float DepthOverPier(in BridgeSpan span) =>
                span.Type == BridgeType.Viaduct && span.Form == BridgeForm.Standard ? ViaductDepth : Rules.DepthOverPier(span.Type, span.Length, span.Form);

            /// <summary>The tower at a joint, over the deck: the taller of the two spans' that meet there, so neighbours share one; 0 for none.</summary>
            public float TowerAt(bool end)
            {
                float height = Rules.TowerHeight(Span.Type, Span.Length, Span.Form);
                int other = end ? Index + 1 : Index - 1;
                return other >= First && other <= Last ? math.max(height, Rules.TowerHeight(Spans[other].Type, Spans[other].Length, Spans[other].Form)) : height;
            }

            /// <summary>Whether the span beyond this end is held by cables of its own from the tower there.</summary>
            public bool CablesBeyond(bool end)
            {
                int other = end ? Index + 1 : Index - 1;
                return other >= First && other <= Last && (Spans[other].Type == BridgeType.CableStayed || Spans[other].Type == BridgeType.Suspension);
            }
        }

        /// <summary>
        /// The spans of the next bridges that are not shut now (by their place in the list): their decks move with the
        /// leaves, so <see cref="AddBridges"/> draws only what stands still. Filled and cleared as <see cref="DeckGaps"/>.
        /// </summary>
        public readonly List<int> OpenSpans = new List<int>();

        /// <summary>
        /// The bridges of a road along <paramref name="path"/> (its deck), span by
        /// span in metres along it. Piers stand where one span meets the next;
        /// a gap between spans is road on the ground. With <paramref name="carriedOnly"/>
        /// plain viaduct spans are left to the caller (a tube's pylons, a guideway's piers), whose
        /// deck is <paramref name="viaductDepth"/> deep there. <paramref name="oneSubMesh"/>: all of it in one material.
        /// </summary>
        public void AddBridges(BridgePath path, IReadOnlyList<BridgeSpan> spans, float halfWidth,
            int oneSubMesh = -1, bool carriedOnly = false, float viaductDepth = float.NaN)
        {
            if (spans == null || spans.Count == 0 || path.Points.Length < 2)
            {
                return;
            }

            BridgeRules rules = BridgeRules.Current;
            var f = new SpanFrame
            {
                Path = path, Spans = spans, HalfWidth = halfWidth, Rules = rules, One = oneSubMesh, Slab = DeckEdgeDepth,
                ViaductDepth = float.IsNaN(viaductDepth) ? rules.DepthAt(BridgeType.Viaduct, 0f) : viaductDepth,
            };
            bool onDeck = m_OnDeck;
            m_OnDeck = true;
            try
            {
                for (int i = 0; i < spans.Count; i++)
                {
                    f.Index = f.First = f.Last = i;
                    while (f.First > 0 && math.abs(spans[f.First - 1].To - spans[f.First].From) < 0.01f) f.First--;
                    while (f.Last < spans.Count - 1 && math.abs(spans[f.Last + 1].From - spans[f.Last].To) < 0.01f) f.Last++;
                    if (carriedOnly && spans[i].Type == BridgeType.Viaduct)
                    {
                        continue;
                    }

                    // One support where two spans meet: the later span draws it, or the earlier where the later is left out.
                    AddSupport(f, end: false);
                    if (!f.JoinedAfter || (carriedOnly && spans[i + 1].Type == BridgeType.Viaduct))
                    {
                        AddSupport(f, end: true);
                    }

                    AddSpan(f);
                }
            }
            finally
            {
                m_OnDeck = onDeck;
            }
        }

        /// <summary>What a span is held by, between its supports: its design's own drawing, or its family's.</summary>
        void AddSpan(SpanFrame f)
        {
            BridgeSpan span = f.Span;
            if (AddBeamForm(f) || AddArchForm(f) || AddCableForm(f)) return;
            switch (span.Type)
            {
                case BridgeType.Viaduct:
                    AddDeckBeams(f, f.DepthOverPier(span));
                    break;
                case BridgeType.Girder:
                    AddDeckBox(f, 0.7f);
                    break;
                case BridgeType.Arch when span.Above:
                    AddDeckBeams(f, f.Rules.DepthAt(span.Type, span.Length, span.Form));
                    AddArchOver(f);
                    break;
                case BridgeType.Arch:
                    AddDeckBeams(f, f.Rules.DepthAt(span.Type, span.Length, span.Form));
                    AddArchUnder(f);
                    break;
                case BridgeType.CableStayed:
                    AddDeckBox(f, 0.75f);
                    AddCableStayed(f);
                    break;
                case BridgeType.Suspension:
                    AddDeckBox(f, 0.8f);
                    AddSuspension(f);
                    break;
                case BridgeType.Bascule:
                case BridgeType.Swing:
                case BridgeType.VerticalLift:
                    // While it is not shut its deck is the moving leaf's (MovableBridgePresenter).
                    if (!OpenSpans.Contains(f.Index)) AddDeckBox(f, MovableBoxShare);
                    if (span.Type == BridgeType.Swing) AddPivot(f);
                    break;
            }
        }

        // ------------------------------------------------------------------ supports

        /// <summary>
        /// The support at one end of a span: a tower where this span or the one beyond needs one, a pier between two
        /// spans, and at the end of the structure an abutment, or in the air (a junction or ramp on a viaduct, #164,
        /// where the deck goes on in another segment) a pier under the deck.
        /// </summary>
        void AddSupport(SpanFrame f, bool end)
        {
            BridgeSpan span = f.Span;
            float along = end ? span.To : span.From;
            bool joined = end ? f.JoinedAfter : f.JoinedBefore;
            BridgeSpan other = joined ? f.Spans[f.Index + (end ? 1 : -1)] : span;
            float own = f.DepthOverPier(span), beyond = f.DepthOverPier(other);
            float before = end ? own : beyond, after = end ? beyond : own;
            float3 p = f.Path.PositionAt(along);
            float tower = f.TowerAt(end);
            if (tower > 0f)
            {
                AddTower(f.Path, along, tower, math.max(own, beyond), f.HalfWidth, TowerSubMesh(f, end));
                if (math.abs(before - after) > 0.05f) AddBearing(f, along, before, after, 0.9f * TowerLegHalf(tower));
            }

            // An arch under the deck stands on a pier of its own up to its springing, however deep the valley.
            float springing = math.max(SpringingDepth(f.Rules, span), SpringingDepth(f.Rules, other));
            if (springing > 0f)
            {
                float rib = math.max(RibHalfOf(span), RibHalfOf(other));
                AddShaft(f, along, rib * 2f, f.HalfWidth * 0.6f + rib * 1.5f, p.y - springing + rib);
            }

            if (!joined && !ViaductRamps.Aloft(p.y, MapSession.GroundHeight(p.x, p.z), f.Rules))
            {
                AddAbutment(f.Path, along, own, math.max(f.HalfWidth, BridgePiers.HeadShare * BridgePiers.Seat(f.Spec, f.HalfWidth)), f.Solid);
                return;
            }

            if (tower > 0f)
            {
                return; // the deck rests on the tower's cross beam
            }

            bool movable = span.Type.IsMovable() || (joined && other.Type.IsMovable());
            float half = movable ? math.max(MovablePierHalf, 0.03f * math.max(span.Type.IsMovable() ? span.Length : 0f, other.Type.IsMovable() ? other.Length : 0f)) : PierHalf(f.Rules);
            BridgeFormSpec design = f.Spec, next = f.Rules.FormOf(other.Type, other.Form);
            BridgePierForm form = BridgePiers.Resolve(span.Pier, next.Form == BridgeForm.RigidFrame ? next : design, design.HalfOf(f.HalfWidth));
            if (!movable && (design.Form != BridgeForm.Standard || next.Form != BridgeForm.Standard)) half = math.max(half, math.min(4f, 0.01f * math.max(span.Length, other.Length)));

            // A frame's legs are one with it; a trestle's tower stands on both ends of its short span.
            bool leg = form == BridgePierForm.Wall && (design.Form == BridgeForm.RigidFrame || next.Form == BridgeForm.RigidFrame);
            bool bent = form == BridgePierForm.SteelTower && (BridgeRules.IsTowerSpan(f.Spans, f.Index) || (joined && BridgeRules.IsTowerSpan(f.Spans, f.Index + (end ? 1 : -1))));
            if (leg) half = math.max(0.3f, 0.5f * math.max(own, beyond));
            AddPier(f.Path, along, math.max(own, beyond) - (leg ? 0.15f : 0f), leg ? f.HalfWidth - 0.4f : math.max(BridgePiers.Seat(design, f.HalfWidth), BridgePiers.Seat(next, f.HalfWidth)), f.Solid, half, form, leg, bent);
            if (math.abs(before - after) <= 0.05f) return;
            if (design.Form == BridgeForm.DoubleDeckTruss || next.Form == BridgeForm.DoubleDeckTruss) AddOpenBearing(f, along, before, after, half);
            else AddBearing(f, along, before, after, half);
        }

        /// <summary>The submesh of the tower at one end of a span: the material of the span it belongs to, this one or the one beyond.</summary>
        static int TowerSubMesh(SpanFrame f, bool end)
        {
            if (f.Rules.TowerHeight(f.Span.Type, f.Length, f.Span.Form) > 0f) return f.Deck;
            BridgeSpan beyond = f.Spans[f.Index + (end ? 1 : -1)];
            return f.One >= 0 ? f.One : SubMeshOf(f.Rules.FormOf(beyond.Type, beyond.Form).Material);
        }

        /// <summary>Half a pier's thickness along the road, metres; the pier beside a span that opens, which holds its hinge or machinery, is thicker.</summary>
        static float PierHalf(BridgeRules rules) => rules.PierMargin * 0.4f;

        const float MovablePierHalf = 1.6f;

        /// <summary>How far under the road an arch under the deck springs; 0 for any other span.</summary>
        static float SpringingDepth(BridgeRules rules, in BridgeSpan span) =>
            span.Type == BridgeType.Arch && !span.Above ? rules.DepthAt(BridgeType.Arch, span.Length, span.Form) + rules.ArchRise(span.Length, span.Form) : 0f;

        /// <summary>Where a deeper deck meets a shallower one, the block that carries the shallower from the pier's top.</summary>
        void AddBearing(SpanFrame f, float along, float before, float after, float half)
        {
            float3 p = f.Path.PositionAt(along), dir = f.Path.DirectionAt(along), right = Bezier3.RightOf(dir);
            float3 at = p + dir * (before < after ? -half * 0.5f : half * 0.5f);
            AddBox(f.Solid, new float3(at.x, 0f, at.z), dir * (half * 0.5f), right * (f.HalfWidth * 0.6f), p.y - math.max(before, after), p.y - math.min(before, after));
        }

        /// <summary>The same at an end of a double-deck truss: two posts beside the lower road and a beam over it, so that it may go on.</summary>
        void AddOpenBearing(SpanFrame f, float along, float before, float after, float half)
        {
            float3 p = f.Path.PositionAt(along), dir = f.Path.DirectionAt(along), right = Bezier3.RightOf(dir);
            float3 at = p + dir * (before < after ? -half * 0.5f : half * 0.5f);
            float low = p.y - math.max(before, after), high = p.y - math.min(before, after), beam = math.min(0.5f, 0.5f * (high - low));
            foreach (float side in new[] { -1f, 1f }) AddBox(f.Solid, new float3(at.x, 0f, at.z) + right * (side * (f.HalfWidth + 0.6f)), dir * (half * 0.5f), right * 0.5f, low, high);
            AddSolid(f.Solid, new float3(at.x, 0f, at.z), dir * (half * 0.5f), right * (f.HalfWidth + 0.1f), high - beam, high);
        }

        /// <summary>A plain block from below the ground up to <paramref name="top"/>, where there is room for one.</summary>
        void AddShaft(SpanFrame f, float along, float halfAlong, float halfAcross, float top)
        {
            float3 p = f.Path.PositionAt(along), dir = f.Path.DirectionAt(along);
            float ground = MapSession.GroundHeight(p.x, p.z);
            if (top - ground < 0.5f)
            {
                return;
            }

            AddSolid(f.Solid, new float3(p.x, 0f, p.z), dir * halfAlong, Bezier3.RightOf(dir) * halfAcross, ground - 0.5f, top);
        }

        /// <summary>An abutment: a wall where the bridge meets the bank, down to the ground.</summary>
        void AddAbutment(BridgePath path, float along, float depth, float halfWidth, int subMesh)
        {
            float3 p = path.PositionAt(along);
            float ground = MapSession.GroundHeight(p.x, p.z);
            float top = p.y - 0.2f;
            if (top - ground < 0.5f)
            {
                return;
            }

            float3 dir = path.DirectionAt(along), right = Bezier3.RightOf(dir);
            AddBox(subMesh, new float3(p.x, 0f, p.z), dir * 1.5f, right * halfWidth, ground - 0.5f, top);
        }

        /// <summary>The round pier in the middle of a swing span, from the bed up to the ring the span turns on (#1765).</summary>
        void AddPivot(SpanFrame f)
        {
            float along = (f.Span.From + f.Span.To) * 0.5f;
            float3 p = f.Path.PositionAt(along);
            float under = p.y - f.Rules.DepthAt(f.Span.Type, f.Length, f.Span.Form), ground = MapSession.GroundHeight(p.x, p.z);
            float radius = math.max(2.5f, f.HalfWidth * 0.75f), ring = math.min(0.8f, (under - ground) * 0.25f);
            if (under - ground < 0.5f)
            {
                return;
            }

            AddDrum(f.Solid, p, radius, ground - 0.5f, under - ring);
            AddDrum(f.Solid, p, radius * 0.8f, under - ring, under);
        }

        // ------------------------------------------------------------------ girders and arches

        /// <summary>The share of the deck's width under which a span that opens has its girders.</summary>
        const float MovableBoxShare = 0.75f;

        /// <summary>
        /// The box under the deck from its slab down to the depth the span is priced and checked at, deeper over its
        /// piers where the rules say so, over <paramref name="share"/> of the deck's width; closed at both ends.
        /// </summary>
        void AddDeckBox(SpanFrame f, float share)
        {
            BridgeSpan span = f.Span;
            AddDeckBox(f.Path, span.From, span.To, span.From, span.To, f.Rules.DepthAt(span.Type, span.Length, span.Form), f.Rules.DepthOverPier(span.Type, span.Length, span.Form),
                f.HalfWidth * share, f.Deck, f.Slab);
        }

        /// <summary>
        /// A piece of a span that opens, as it lies shut (#1765): the road of <paramref name="section"/> along
        /// <paramref name="curve"/>, with its lines, rails and pavements, and the girders under it, from
        /// <paramref name="from"/> to <paramref name="to"/> metres along <paramref name="path"/>.
        /// </summary>
        public void AddMovableLeaf(BridgePath path, in Bezier3 curve, CrossSection section, in BridgeSpan span, float from, float to)
        {
            BridgeRules rules = BridgeRules.Current;
            AddSegment(curve, math.max(0.1f, curve.Length()), section, deck: true, piers: false);
            m_OnDeck = true;
            try
            {
                float half = section.HalfWidth, depth = rules.DepthAt(span.Type, span.Length, span.Form);
                AddDeckBox(path, from, to, span.From, span.To, depth, depth, half * MovableBoxShare, SubMeshOf(rules.FormOf(span.Type, span.Form).Material), DeckEdgeDepth);
                AddDeckEdges(path, section, from, to, left: section.NoiseWalls != NoiseWallSides.Left && section.NoiseWalls != NoiseWallSides.Both,
                    right: section.NoiseWalls != NoiseWallSides.Right && section.NoiseWalls != NoiseWallSides.Both);
                foreach (float end in new[] { from, to })
                {
                    // The slab's own end, seen when the leaf is up.
                    float3 p = path.PositionAt(end), dir = path.DirectionAt(end), right = Bezier3.RightOf(dir) * half;
                    AddQuadFacing(PavementSubMesh, p - right + Up(AsphaltY), p + right + Up(AsphaltY), p + right + Up(-DeckEdgeDepth),
                        p - right + Up(-DeckEdgeDepth), end == from ? -dir : dir);
                }
            }
            finally
            {
                m_OnDeck = false;
            }
        }

        /// <summary>The box of a span from <paramref name="spanFrom"/> to <paramref name="spanTo"/>, drawn between <paramref name="from"/> and <paramref name="to"/>.</summary>
        void AddDeckBox(BridgePath path, float from, float to, float spanFrom, float spanTo, float mid, float pier, float half, int subMesh, float slab)
        {
            if (math.max(mid, pier) <= slab + 0.1f || to - from < 0.01f)
            {
                return;
            }

            int steps = math.max(mid == pier ? 1 : 4, (int)math.ceil((to - from) / 6f));
            float3 down = new float3(0f, -1f, 0f);
            float3 previousL = default, previousR = default, previousLb = default, previousRb = default;
            for (int k = 0; k <= steps; k++)
            {
                float along = math.lerp(from, to, k / (float)steps);
                float v = 2f * (along - spanFrom) / math.max(0.01f, spanTo - spanFrom) - 1f;
                float depth = math.max(slab, mid + (pier - mid) * v * v);
                float3 dir = path.DirectionAt(along), p = path.PositionAt(along), right = Bezier3.RightOf(dir);
                float3 l = p - right * half + Up(-slab), r = p + right * half + Up(-slab);
                float3 lb = p - right * half + Up(-depth), rb = p + right * half + Up(-depth);
                if (k > 0)
                {
                    AddQuadFacing(subMesh, previousL, l, lb, previousLb, -right);
                    AddQuadFacing(subMesh, previousR, r, rb, previousRb, right);
                    AddQuadFacing(subMesh, previousLb, lb, rb, previousRb, down);
                }

                if (k == 0) AddQuadFacing(subMesh, l, r, rb, lb, -dir);
                if (k == steps) AddQuadFacing(subMesh, l, r, rb, lb, dir);
                previousL = l;
                previousR = r;
                previousLb = lb;
                previousRb = rb;
            }
        }

        /// <summary>Half the depth of an arch's ribs: by its span, so a long arch is not a wire and a short one not a wall.</summary>
        static float RibHalfOf(in BridgeSpan span) => span.Type == BridgeType.Arch ? math.clamp(span.Length / 130f, 0.4f, 2.5f) : 0f;

        /// <summary>Arch ribs under the deck, two or, under a wide one, more, with cross braces and columns up to the deck.</summary>
        void AddArchUnder(SpanFrame f)
        {
            BridgeSpan span = f.Span;
            float rise = f.Rules.ArchRise(span.Length, span.Form), depth = f.Rules.DepthAt(BridgeType.Arch, span.Length, span.Form), half = RibHalfOf(span);
            int steps = math.max(8, (int)math.ceil(span.Length / 6f));
            int columnEvery = math.max(1, (int)math.round(12f / (span.Length / steps)));
            int ribs = f.HalfWidth <= 10f ? 2 : f.HalfWidth <= 15f ? 3 : 4;
            var previous = new float3[ribs];
            var now = new float3[ribs];
            for (int k = 0; k <= steps; k++)
            {
                float along = math.lerp(span.From, span.To, k / (float)steps);
                float v = 2f * k / steps - 1f;
                float3 p = f.Path.PositionAt(along), right = Bezier3.RightOf(f.Path.DirectionAt(along));
                bool column = k > 0 && k < steps && k % columnEvery == 0;
                for (int n = 0; n < ribs; n++)
                {
                    float across = math.lerp(-0.6f, 0.6f, n / (float)(ribs - 1)) * f.HalfWidth;
                    float3 deck = p + right * across + Up(-depth);
                    now[n] = deck + Up(-half - rise * v * v);
                    if (k > 0) AddBar(f.Deck, previous[n], now[n], half * 0.7f, half);
                    if (!column) continue;
                    if (deck.y - now[n].y > half + 0.5f) AddBeam(f.Deck, now[n], deck, math.max(0.3f, half * 0.5f));
                    if (n > 0 && rise * v * v > half) AddBeam(f.Deck, now[n - 1], now[n], half * 0.4f);
                }

                (previous, now) = (now, previous);
            }
        }

        /// <summary>A tied arch over the deck: two ribs from the deck's edges at the span's ends, the tie along each edge, and hangers down to it.</summary>
        void AddArchOver(SpanFrame f)
        {
            BridgeSpan span = f.Span;
            float rise = f.Rules.ArchRise(span.Length, span.Form), half = RibHalfOf(span) * 0.8f;
            int steps = math.max(8, (int)math.ceil(span.Length / 8f));
            float3[] crownLeft = null;
            foreach (float side in new[] { -1f, 1f })
            {
                float3 previous = default, previousTie = default;
                var points = new float3[steps + 1];
                for (int k = 0; k <= steps; k++)
                {
                    float along = math.lerp(span.From, span.To, k / (float)steps);
                    float v = 2f * k / steps - 1f;
                    float3 p = f.Path.PositionAt(along), right = Bezier3.RightOf(f.Path.DirectionAt(along));
                    float3 edge = p + right * (side * (f.HalfWidth + half + 0.1f));
                    float3 rib = edge + Up(rise * (1f - v * v)), tie = edge + Up(-0.6f);
                    points[k] = rib;
                    if (k > 0)
                    {
                        AddBar(f.Deck, previous, rib, half * 0.8f, half);
                        AddBar(f.Deck, previousTie, tie, half * 0.7f, math.max(0.5f, half * 0.9f));
                    }

                    if (k > 0 && k < steps)
                    {
                        AddBeam(f.Cable, rib, edge, HangerHalf(span.Length));
                    }

                    previous = rib;
                    previousTie = tie;
                }

                if (crownLeft == null)
                {
                    crownLeft = points;
                }
                else
                {
                    // Wind bracing between the ribs where traffic passes under it.
                    for (int k = 1; k < steps; k++)
                    {
                        float v = 2f * k / steps - 1f;
                        if (rise * (1f - v * v) > BracingClearance && (k & 1) == 0) AddBeam(f.Deck, crownLeft[k], points[k], half * 0.45f);
                    }
                }
            }
        }

        /// <summary>Beams between ribs or towers' legs over the deck stand at least this high over the road, clear of any lorry or train and its wires, metres.</summary>
        const float BracingClearance = 8f;

        // ------------------------------------------------------------------ cable bridges

        /// <summary>Half a tower leg's width across the road by the tower's height over the deck (its length along the road is 1.6 times that).</summary>
        static float TowerLegHalf(float height) => math.clamp(0.4f + height * 0.011f, 0.5f, 3.5f);

        /// <summary>How far from the road's middle a tower's legs stand: beside the deck.</summary>
        static float TowerLegOffset(float height, float halfWidth) => halfWidth + TowerLegHalf(height) + 0.25f;

        /// <summary>Half a main cable's thickness: its pull goes by the deck's width and the span.</summary>
        static float MainCableHalf(float span, float halfWidth) => math.clamp(0.0023f * math.sqrt(2f * halfWidth * span), 0.05f, 0.65f);

        /// <summary>Half a hanger's or a stay's thickness.</summary>
        static float HangerHalf(float span) => math.clamp(0.03f + span / 12_000f, 0.03f, 0.08f);

        static float StayHalf(float span) => math.clamp(0.05f + span / 5_000f, 0.05f, 0.16f);

        /// <summary>The top of the tower at one end of a span, over one leg.</summary>
        static float3 TowerTop(SpanFrame f, bool end, float side)
        {
            float height = f.TowerAt(end), along = end ? f.Span.To : f.Span.From;
            return f.Path.PositionAt(along) + Bezier3.RightOf(f.Path.DirectionAt(along)) * (side * TowerLegOffset(height, f.HalfWidth)) + Up(height);
        }

        /// <summary>The edge of the deck, where hangers and stays hold it.</summary>
        static float3 DeckEdge(SpanFrame f, float along, float side) =>
            f.Path.PositionAt(along) + Bezier3.RightOf(f.Path.DirectionAt(along)) * (side * (f.HalfWidth + 0.15f));

        /// <summary>A point of the ground behind the end of a bridge with no side span: straight on from the road there.</summary>
        static float3 GroundBehind(SpanFrame f, bool end, float distance, float offset)
        {
            float along = end ? f.Span.To : f.Span.From;
            float3 dir = f.Path.DirectionAt(along);
            float3 p = f.Path.PositionAt(along) + dir * (end ? distance : -distance) + Bezier3.RightOf(dir) * offset;
            return new float3(p.x, MapSession.GroundHeight(p.x, p.z), p.z);
        }

        /// <summary>
        /// The stays of a cable-stayed span from the pylons at its ends: a fan to the span, and one behind each pylon to
        /// the side spans, closer together where they are short, or to blocks in the ground where there are none. Where
        /// the next span is held by cables too, its own stays are there.
        /// </summary>
        void AddCableStayed(SpanFrame f)
        {
            float reach = f.Length * 0.5f * 0.95f, half = StayHalf(f.Length);
            int stays = math.clamp((int)(reach / 12f), 3, 20);
            foreach (bool end in new[] { false, true })
            {
                float at = end ? f.Span.To : f.Span.From, toward = end ? -1f : 1f;
                float room = end ? f.StructureTo - at : at - f.StructureFrom, height = f.TowerAt(end);
                bool beyond = f.CablesBeyond(end), grounded = room < 1f;
                foreach (float side in new[] { -1f, 1f })
                {
                    float3 top = TowerTop(f, end, side), foot = top - Up(height);
                    float offset = side * TowerLegOffset(height, f.HalfWidth);
                    for (int s = 1; s <= stays; s++)
                    {
                        float share = s / (float)stays;
                        float3 anchor = math.lerp(foot, top, math.lerp(0.7f, 0.98f, share));
                        AddBeam(f.Cable, anchor, DeckEdge(f, at + toward * reach * share, side), half);
                        if (beyond) continue;
                        float3 back = grounded ? GroundBehind(f, end, height * (0.6f + 0.4f * share), offset) + Up(0.5f)
                            : DeckEdge(f, at - toward * math.min(reach, room * 0.97f) * share, side);
                        AddBeam(f.Cable, anchor, back, half);
                    }

                    if (!beyond && grounded) AddGroundAnchor(f, end, height * 0.8f, height * 0.25f, offset);
                }
            }
        }

        /// <summary>Main cables over the towers at the span's ends and down to their anchorages, with hangers to the deck.</summary>
        void AddSuspension(SpanFrame f)
        {
            BridgeSpan span = f.Span;
            float sag = math.min(f.Rules.CableSag(span.Length, span.Form), math.min(f.TowerAt(false), f.TowerAt(true)) - 2f);
            float cableHalf = MainCableHalf(span.Length, f.HalfWidth);
            int steps = math.max(8, (int)math.ceil(span.Length / 10f));
            foreach (float side in new[] { -1f, 1f })
            {
                float3 top0 = TowerTop(f, false, side), top1 = TowerTop(f, true, side);
                AddMainCable(f, top0, top1, span.From, span.To, sag, steps, side, cableHalf);
                foreach (bool end in new[] { false, true })
                {
                    if (!f.CablesBeyond(end)) AddSideCable(f, end, end ? top1 : top0, sag, side, cableHalf);
                }
            }

            foreach (bool end in new[] { false, true })
            {
                if (f.CablesBeyond(end)) continue;
                float at = AnchorAt(f, end, out bool bank);
                float3 p = f.Path.PositionAt(at);
                if (bank && !ViaductRamps.Aloft(p.y, MapSession.GroundHeight(p.x, p.z), f.Rules)) AddAnchorage(f, at);
                else if (math.abs(at - (end ? span.To : span.From)) > 1f) AddDeckAnchor(f, at);
            }
        }

        /// <summary>
        /// A main cable between two points, hanging <paramref name="sag"/> below the line between them, over the deck's
        /// edge except at its ends, with hangers down to the deck.
        /// </summary>
        void AddMainCable(SpanFrame f, float3 from, float3 to, float alongFrom, float alongTo, float sag, int steps, float side, float half)
        {
            float3 previous = from;
            float hanger = HangerHalf(f.Length);
            for (int k = 1; k <= steps; k++)
            {
                float u = k / (float)steps, v = 2f * u - 1f;
                float3 cable = math.lerp(from, to, u) + Up(-sag * (1f - v * v));
                float3 deck = DeckEdge(f, math.lerp(alongFrom, alongTo, u), side);
                cable.xz = math.lerp(deck.xz, cable.xz, v * v);
                AddBeam(f.Cable, previous, cable, half);
                if (k < steps && cable.y - deck.y > 0.5f) AddBeam(f.Cable, cable, deck, hanger);
                previous = cable;
            }
        }

        /// <summary>
        /// Where the main cables behind a tower are held, metres along the road: at the end of the bridge where it is no
        /// further than <see cref="BridgeFoundations.BackStay"/> of the span (<paramref name="bank"/>: an anchorage stands
        /// there), else at the pier nearest that far; at the tower itself where the bridge ends there.
        /// </summary>
        static float AnchorAt(SpanFrame f, bool end, out bool bank)
        {
            float at = end ? f.Span.To : f.Span.From, room = end ? f.StructureTo - at : at - f.StructureFrom;
            float reach = f.Length * BridgeFoundations.BackStay, sign = end ? 1f : -1f;
            bank = room >= 1f && room <= reach;
            if (room < 1f) return at;
            if (bank) return end ? f.StructureTo : f.StructureFrom;
            float best = reach;
            bool found = false;
            for (int i = f.First; i < f.Last; i++)
            {
                float d = (f.Spans[i].To - at) * sign;
                if (d > 1f && (!found || math.abs(d - reach) < math.abs(best - reach)))
                {
                    best = d;
                    found = true;
                }
            }

            return at + sign * best;
        }

        /// <summary>The main cable from a tower's top down to where it is held; a long side span hangs from it too.</summary>
        void AddSideCable(SpanFrame f, bool end, float3 top, float sag, float side, float half)
        {
            float at = end ? f.Span.To : f.Span.From, held = AnchorAt(f, end, out _), length = math.abs(held - at);
            if (length < 1f)
            {
                // No side span: down to a block in the ground behind the tower.
                float height = f.TowerAt(end), offset = side * TowerLegOffset(height, f.HalfWidth);
                float distance = math.min(f.Length * BridgeFoundations.BackStay, height);
                AddBeam(f.Cable, top, GroundBehind(f, end, distance, offset) + Up(0.8f), half);
                AddGroundAnchor(f, end, distance, math.max(2f, height * 0.12f), offset);
                return;
            }

            float3 anchor = DeckEdge(f, held, side) + Bezier3.RightOf(f.Path.DirectionAt(held)) * (side * 0.6f);
            if (length <= 0.25f * f.Length)
            {
                AddBeam(f.Cable, top, anchor, half);
                return;
            }

            // The same pull as in the main span, so its sag goes with the square of its length.
            float share = length / f.Length;
            AddMainCable(f, top, anchor, at, held, sag * share * share, math.max(3, (int)math.ceil(length / 10f)), side, half);
        }

        /// <summary>A block in the ground behind a tower which holds cables where the bridge has no side span.</summary>
        void AddGroundAnchor(SpanFrame f, bool end, float distance, float halfAlong, float offset)
        {
            float3 p = GroundBehind(f, end, distance, offset), dir = f.Path.DirectionAt(end ? f.Span.To : f.Span.From);
            AddSolid(f.Solid, new float3(p.x, 0f, p.z), dir * halfAlong, Bezier3.RightOf(dir) * math.max(1f, TowerLegHalf(f.TowerAt(end))), p.y - 1f, p.y + 1.2f);
        }

        /// <summary>
        /// An anchorage at the end of a suspension bridge, as large as its foundation
        /// (<see cref="BridgeSupport.Anchorage"/>): a block under the deck's end, with a housing on each side of the deck
        /// where a main cable goes in.
        /// </summary>
        void AddAnchorage(SpanFrame f, float along)
        {
            float3 p = f.Path.PositionAt(along), dir = f.Path.DirectionAt(along), right = Bezier3.RightOf(dir);
            float ground = MapSession.GroundHeight(p.x, p.z);
            BridgeFoundationSize size = BridgeFoundations.Size(BridgeSupport.Anchorage, f.HalfWidth * 2f, f.Length, new BridgeStand(math.max(0f, p.y - ground), false), false, false);
            float halfAlong = size.Along * 0.5f, halfAcross = size.Across * 0.5f;
            AddSolid(f.Solid, new float3(p.x, 0f, p.z), dir * halfAlong, right * halfAcross, ground - 0.5f, p.y - math.max(RoadEngineering.DeckDepth, f.DepthOverPier(f.Span)) - 0.1f);
            float inner = f.HalfWidth + 0.2f, half = math.min(3f, (halfAcross - inner) * 0.5f);
            foreach (float side in new[] { -1f, 1f })
            {
                float3 c = p + right * (side * (inner + half));
                AddSolid(f.Solid, new float3(c.x, 0f, c.z), dir * halfAlong * 0.6f, right * half, ground - 0.5f, p.y + 1.5f);
            }
        }

        /// <summary>Where the bridge goes on past its main cables, the saddles that hold them at the deck's edges over a pier.</summary>
        void AddDeckAnchor(SpanFrame f, float along)
        {
            float3 p = f.Path.PositionAt(along), dir = f.Path.DirectionAt(along), right = Bezier3.RightOf(dir);
            foreach (float side in new[] { -1f, 1f })
            {
                float3 c = p + right * (side * (f.HalfWidth + 0.9f));
                AddSolid(f.Solid, new float3(c.x, 0f, c.z), dir * 2.5f, right * 0.7f, p.y - RoadEngineering.DeckDepth, p.y + 1f);
            }
        }

        /// <summary>
        /// A pylon or tower: two legs beside the deck from the ground to <paramref name="height"/> above it, a cross beam
        /// under the deck (<paramref name="depth"/> deep there) which carries it, one at the top and, on a tall one, more
        /// between, well over the road.
        /// </summary>
        void AddTower(BridgePath path, float along, float height, float depth, float halfWidth, int subMesh)
        {
            float3 p = path.PositionAt(along);
            float3 dir = path.DirectionAt(along), right = Bezier3.RightOf(dir);
            float ground = MapSession.GroundHeight(p.x, p.z);
            float top = p.y + height, leg = TowerLegHalf(height), offset = TowerLegOffset(height, halfWidth);
            foreach (float side in new[] { -1f, 1f })
            {
                float3 c = p + right * (side * offset);
                AddSolid(subMesh, new float3(c.x, 0f, c.z), dir * leg * 1.6f, right * leg, ground - 0.5f, top);
            }

            float beam = math.max(0.7f, leg * 0.8f);
            AddTowerBeam(p.y - depth - beam);
            AddTowerBeam(top - beam - 0.5f);
            int between = (int)((height - BracingClearance) / 60f);
            for (int k = 1; k <= between; k++) AddTowerBeam(math.lerp(p.y + BracingClearance, top, k / (between + 1f)));

            void AddTowerBeam(float y)
            {
                if (y - beam < ground && y < p.y) return;
                float3 l = p - right * (offset - leg), r = p + right * (offset - leg);
                l.y = r.y = y;
                AddBar(subMesh, l, r, leg, beam);
            }
        }

        // ------------------------------------------------------------------ primitives

        /// <summary>A square beam between two points, <paramref name="half"/> metres from its axis to each face.</summary>
        void AddBeam(int subMesh, float3 a, float3 b, float half) => AddBar(subMesh, a, b, half, half);

        /// <summary>A beam between two points, from its axis <paramref name="halfSide"/> metres level to its sides and <paramref name="halfUp"/> to its top and bottom.</summary>
        void AddBar(int subMesh, float3 a, float3 b, float halfSide, float halfUp)
        {
            float3 d = b - a;
            if (math.lengthsq(d) < 1e-6f)
            {
                return;
            }

            d = math.normalize(d);
            float3 side = math.cross(d, new float3(0f, 1f, 0f));
            side = math.lengthsq(side) < 1e-6f ? new float3(1f, 0f, 0f) : math.normalize(side);
            float3 up = math.cross(side, d) * halfUp;
            side *= halfSide;
            float3[] offsets = { side + up, -side + up, -side - up, side - up };
            for (int i = 0; i < 4; i++)
            {
                float3 o0 = offsets[i], o1 = offsets[(i + 1) % 4];
                float3 normal = math.normalizesafe(o0 + o1);
                AddQuadFacing(subMesh, a + o0, b + o0, b + o1, a + o1, normal);
            }
        }

        /// <summary>An upright round block of <paramref name="radius"/> from <paramref name="bottom"/> to <paramref name="top"/>, with a top.</summary>
        void AddDrum(int subMesh, float3 centre, float radius, float bottom, float top)
        {
            const int sides = 16;
            var c = new float3(centre.x, 0f, centre.z);
            for (int i = 0; i < sides; i++)
            {
                math.sincos(2f * math.PI * i / sides, out float s0, out float c0);
                math.sincos(2f * math.PI * (i + 1) / sides, out float s1, out float c1);
                float3 a = c + new float3(s0, 0f, c0) * radius, b = c + new float3(s1, 0f, c1) * radius;
                AddQuadFacing(subMesh, a + Up(bottom), b + Up(bottom), b + Up(top), a + Up(top), math.normalizesafe(a + b - 2f * c));
                AddTriangleUp(subMesh, c + Up(top), a + Up(top), b + Up(top));
            }
        }

        /// <summary>A quad facing <paramref name="normal"/>, whatever order its corners come in (around its edge).</summary>
        void AddQuadFacing(int subMesh, float3 p0, float3 p1, float3 p2, float3 p3, float3 normal)
        {
            // Unity's front faces wind clockwise, which makes cross(p1-p0, p2-p0) the outward normal.
            if (math.dot(math.cross(p1 - p0, p2 - p0), normal) < 0f)
            {
                (p1, p3) = (p3, p1);
            }

            AddTriangle(subMesh, p0, p1, p2, normal);
            AddTriangle(subMesh, p0, p2, p3, normal);
        }
    }
}
