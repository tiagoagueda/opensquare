using System.Collections.Generic;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
using Unity.Mathematics;

namespace OpenSquare.Presentation.Roads
{
    /// <summary>
    /// Trusses (#1765): the sides that every truss of the game is made of, the road through them (<see cref="BridgeForm.ThroughTruss"/>)
    /// or on top of them (<see cref="BridgeForm.DeckTruss"/>). The sides of a double deck are the same
    /// (RoadMeshBuilder.SharedDecks.cs). Slabs, girders, boxes and trestles are in
    /// RoadMeshBuilder.BridgeBeams.cs.
    /// </summary>
    public sealed partial class RoadMeshBuilder
    {
        /// <summary>How the members between a truss's chords lean.</summary>
        enum TrussPattern : byte
        {
            /// <summary>One way and the other, bay by bay.</summary>
            Warren,

            /// <summary>Down towards the middle of the span.</summary>
            Pratt,

            /// <summary>As Pratt, each long bay cut in half by a short post under the middle of its diagonal.</summary>
            Petit,
        }

        /// <summary>A bay's length by its height, so that the diagonals lean 55 degrees (50 to 60: docs/RULESETS.md, deck truss).</summary>
        const float BayByHeight = 0.7f;

        /// <summary>Spans over this have a curved top chord, and over the other their bays cut in half, metres (Camelback and Petit, standards of 1908: docs/RULESETS.md, through truss).</summary>
        const float CurvedChordFrom = 51f, CutBaysFrom = 67f;

        /// <summary>What a road on trusses or between them lies on: how far its long beams go under the slab, metres.</summary>
        const float FloorBeams = 0.6f;

        /// <summary>
        /// The drawing of a beam, truss, frame or trestle that is not its family's first; false for any other design.
        /// One case for each <see cref="BridgeForm"/> whose <see cref="BridgeFormSpec.Drawn"/> is set.
        /// </summary>
        bool AddBeamForm(SpanFrame f)
        {
            switch (f.Span.Form)
            {
                case BridgeForm.DeckTruss:
                    AddDeckTruss(f);
                    return true;
                case BridgeForm.ThroughTruss:
                    AddThroughTruss(f);
                    return true;
                case BridgeForm.PonyTruss:
                    AddPonyTruss(f);
                    return true;
                case BridgeForm.GlulamTruss:
                    AddGlulamTruss(f);
                    return true;
                case BridgeForm.CantileverTruss:
                    AddCantileverTruss(f);
                    return true;
                case BridgeForm.DoubleDeckTruss:
                    AddDoubleDeckTruss(f);
                    return true;
                case BridgeForm.PanelBridge:
                    AddPanelBridge(f);
                    return true;
                case BridgeForm.CoveredBridge:
                    AddCoveredBridge(f);
                    return true;
                case BridgeForm.ConcreteSlab:
                case BridgeForm.RigidFrame:
                    AddSolidSlab(f);
                    return true;
                case BridgeForm.IntegralBeam:
                    AddIntegralBeams(f);
                    return true;
                case BridgeForm.PlateGirder:
                    AddPlateGirders(f);
                    return true;
                case BridgeForm.HalfThroughGirder:
                    AddHalfThroughGirders(f);
                    return true;
                case BridgeForm.BoxGirder:
                    AddBoxGirder(f, lean: 0.25f, piece: 0f);
                    return true;
                case BridgeForm.CantileverBox:
                    AddBoxGirder(f, lean: 0.05f, piece: 4.5f);
                    return true;
                case BridgeForm.SegmentalBox:
                    AddBoxGirder(f, lean: 0.35f, piece: 3f);
                    return true;
                case BridgeForm.GreenBridge:
                    AddGreenBridge(f);
                    return true;
                case BridgeForm.TimberBeam:
                case BridgeForm.TimberTrestle:
                    AddTimberBeams(f);
                    return true;
                case BridgeForm.SteelTrestle:
                    AddSteelTrestle(f);
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>Half the thickness of a truss's chords by its span; the members between them have six tenths of it.</summary>
        static float ChordHalfOf(float span) => math.clamp(span / 250f, 0.2f, 0.7f);

        /// <summary>An even number of bays for a truss this long and high.</summary>
        static int BaysOf(float span, float height) => 2 * math.max(2, (int)math.round(span / (2f * BayByHeight * math.max(1f, height))));

        /// <summary>
        /// One side of a truss between its joints, which are as many above as below: the chords, a post at each joint and a
        /// diagonal in each bay. Where the upper joint lies on the lower one (the ends of a truss the road runs through)
        /// the chord comes down as the sloping end post, and that bay has no diagonal. Far off, no posts.
        /// </summary>
        void AddTrussSide(int subMesh, float3[] bottom, float3[] top, TrussPattern pattern, float chord, float web)
        {
            int bays = bottom.Length - 1;
            for (int k = 1; k <= bays; k++)
            {
                AddBeam(subMesh, bottom[k - 1], bottom[k], chord);
                AddBeam(subMesh, top[k - 1], top[k], chord);
                if (!Open(k - 1) || !Open(k)) continue;
                (float3 a, float3 b) = Diagonal(k);
                AddBeam(subMesh, a, b, web);
            }

            BeginLevelOfDetail(far: false);
            for (int k = 0; k <= bays; k++)
            {
                if (Open(k)) AddBeam(subMesh, bottom[k], top[k], web);
                if (pattern != TrussPattern.Petit || k == 0) continue;
                float3 upper = Open(k - 1) && Open(k) ? Middle(Diagonal(k)) : (top[k - 1] + top[k]) * 0.5f;
                AddBeam(subMesh, (bottom[k - 1] + bottom[k]) * 0.5f, upper, web * 0.8f);
            }

            EndLevelOfDetail();

            bool Open(int k) => top[k].y - bottom[k].y > chord;
            static float3 Middle((float3 a, float3 b) d) => (d.a + d.b) * 0.5f;

            // The diagonal of the bay before a joint: from which corner to which.
            (float3, float3) Diagonal(int k)
            {
                bool down = pattern == TrussPattern.Warren ? k % 2 == 0 : 2 * k <= bays;
                return down ? (top[k - 1], bottom[k]) : (bottom[k - 1], top[k]);
            }
        }

        /// <summary>How a truss beside the road looks: half its chords' and other members' thickness, their pattern, and how much lower its top is at the ends, as a share.</summary>
        readonly struct TrussLook
        {
            public readonly float Chord, Web, Bow;
            public readonly TrussPattern Pattern;

            public TrussLook(float chord, float web, TrussPattern pattern, float bow)
            {
                Chord = chord;
                Web = web;
                Pattern = pattern;
                Bow = bow;
            }
        }

        /// <summary>The road through two trusses beside it, joined overhead: chords, sloping end posts, the beams of the floor from side to side, and braces between the upper chords.</summary>
        void AddThroughTruss(SpanFrame f)
        {
            TrussLook look = LookOf(f.Spec, f.Length, out int bays);
            AddOverhead(f, AddSideTrusses(f, look, f.Spec.HeightAt(f.Length), bays, f.Spec.HeightLeast), look);
        }

        /// <summary>The members and bays of a truss that is joined over the road, by its span: heavier and fewer of timber.</summary>
        static TrussLook LookOf(BridgeFormSpec spec, float length, out int bays)
        {
            float height = spec.HeightAt(length), chord = ChordHalfOf(length);
            if (spec.Form == BridgeForm.GlulamTruss)
            {
                chord = math.clamp(length / 150f, 0.28f, 0.45f);
                bays = BaysOf(length, 1.5f * height);
                return new TrussLook(chord, chord * 0.75f, TrussPattern.Warren, 0.3f);
            }

            bays = BaysOf(length, height);
            return new TrussLook(chord, chord * 0.6f, length > CutBaysFrom ? TrussPattern.Petit : TrussPattern.Pratt, length > CurvedChordFrom ? 0.3f : 0f);
        }

        /// <summary>How high a truss with a bowed upper chord is over the road; <paramref name="v"/> goes from -1 at one end of the span to 1 at the other.</summary>
        static float HighOf(in TrussLook look, float height, float least, float v) => math.max(math.min(least, height), height * (1f - look.Bow * v * v));

        /// <summary>
        /// How high over the road the underside of the strut at each joint of a span is, for the wires that hang from it
        /// (<c>OverheadWirePresenter</c>); null where nothing joins its sides overhead. <paramref name="carriedUnder"/>: for
        /// a road under another on the same truss, how far under it; else 0. The two ends have none: they are as their neighbours.
        /// </summary>
        public static float[] StrutsOver(BridgeRules rules, IReadOnlyList<BridgeSpan> spans, int index, float carriedUnder)
        {
            BridgeSpan span = spans[index];
            if (span.Type != BridgeType.Girder) return null;
            BridgeFormSpec spec = rules.FormOf(span.Type, span.Form);
            float[] under;
            switch (span.Form)
            {
                case BridgeForm.ThroughTruss:
                case BridgeForm.GlulamTruss:
                    TrussLook look = LookOf(spec, span.Length, out int bays);
                    under = new float[bays + 1];
                    for (int k = 1; k < bays; k++) under[k] = HighOf(look, spec.HeightAt(span.Length), spec.HeightLeast, 2f * k / bays - 1f) - 2f * look.Chord;
                    break;
                case BridgeForm.CantileverTruss:
                    float longest = CantileverLongest(spans, index), chord = CantileverChord(longest);
                    under = new float[CantileverBays(span.Length, longest) + 1];
                    for (int k = 1; k < under.Length - 1; k++)
                    {
                        float strut = rules.TrussTop(spans, index, span.Length * k / (under.Length - 1)) - chord;
                        under[k] = (strut - BracingClearance < 5f ? strut : BracingClearance) - chord * 0.6f;
                    }

                    break;
                case BridgeForm.CoveredBridge:
                    under = new float[CoveredBays(rules, span) + 1];
                    for (int k = 1; k < under.Length - 1; k++) under[k] = spec.HeightAt(span.Length) - BridgeFormSpec.RoofRise - 0.3f;
                    break;
                case BridgeForm.DoubleDeckTruss when carriedUnder > SharedStructures.UpperFloor:
                    under = new float[DoubleDeckBays(rules, span) + 1];
                    for (int k = 1; k < under.Length - 1; k++) under[k] = carriedUnder - SharedStructures.UpperFloor;
                    break;
                default:
                    return null;
            }

            under[0] = under[1];
            under[under.Length - 1] = under[under.Length - 2];
            return under;
        }

        /// <summary>Glued timber trusses joined overhead (<see cref="BridgeForm.GlulamTruss"/>): few heavy members, the upper chord a curve.</summary>
        void AddGlulamTruss(SpanFrame f)
        {
            AddThroughTruss(f);
            AddTimberEdges(f, f.Span.From, f.Span.To, SweepSteps(f, f.Span.From, f.Span.To, piece: 4f));
        }

        /// <summary>
        /// Two low trusses beside the road with nothing across (<see cref="BridgeForm.PonyTruss"/>): their upper chords are held
        /// upright by braces outside them, from the ends of the floor's beams.
        /// </summary>
        void AddPonyTruss(SpanFrame f)
        {
            float length = f.Length, height = f.Spec.HeightAt(length), depth = f.Rules.DepthAt(f.Span.Type, length, f.Span.Form);
            const float chord = 0.17f, web = 0.11f;
            var look = new TrussLook(chord, web, TrussPattern.Warren, 0f);
            int bays = BaysOf(length, 1.3f * (height + depth));
            float3[][] top = AddSideTrusses(f, look, height, bays, height);
            BeginLevelOfDetail(far: false);
            for (int k = 1; k < bays; k++)
            {
                float along = math.lerp(f.Span.From, f.Span.To, k / (float)bays);
                float3 right = Bezier3.RightOf(f.Path.DirectionAt(along));
                for (int n = 0; n < 2; n++)
                {
                    float3 low = top[n][k] - Up(height + depth - 2f * chord), foot = low + right * ((n == 0 ? -1f : 1f) * 0.9f);
                    AddBeam(f.Deck, low, foot, web * 0.8f);
                    AddBeam(f.Deck, foot, top[n][k] - Up(0.35f * (height + depth)), web * 0.7f);
                }
            }

            EndLevelOfDetail();
        }

        /// <summary>
        /// The two trusses beside a road and the floor between them, from its underside to <paramref name="height"/> over the
        /// road (nowhere under <paramref name="least"/> where the upper chord is bowed). Returns the joints of the upper chords, left and right.
        /// </summary>
        float3[][] AddSideTrusses(SpanFrame f, TrussLook look, float height, int bays, float least)
        {
            BridgeSpan span = f.Span;
            float length = span.Length, depth = f.Rules.DepthAt(span.Type, length, span.Form), side = SideOf(f, look.Chord);
            var bottom = new[] { new float3[bays + 1], new float3[bays + 1] };
            var top = new[] { new float3[bays + 1], new float3[bays + 1] };
            for (int k = 0; k <= bays; k++)
            {
                float along = math.lerp(span.From, span.To, k / (float)bays), v = 2f * k / bays - 1f;
                float3 p = f.Path.PositionAt(along), right = Bezier3.RightOf(f.Path.DirectionAt(along));
                float high = HighOf(look, height, least, v);
                for (int n = 0; n < 2; n++)
                {
                    float3 at = p + right * (n == 0 ? -side : side);
                    bottom[n][k] = at + Up(look.Chord - depth);
                    top[n][k] = k == 0 || k == bays ? bottom[n][k] : at + Up(high - look.Chord);
                }
            }

            for (int n = 0; n < 2; n++) AddTrussSide(f.Deck, bottom[n], top[n], look.Pattern, look.Chord, look.Web);
            AddTrussFloor(f, bottom[0], bottom[1], math.max(math.min(f.Slab + 0.2f, depth), depth - 0.3f), look.Pattern == TrussPattern.Petit);
            return top;
        }

        /// <summary>Over the road between two trusses: a strut at each joint, crosses between them, and a deeper portal with knees at both ends.</summary>
        void AddOverhead(SpanFrame f, float3[][] top, TrussLook look)
        {
            int bays = top[0].Length - 1;
            BeginLevelOfDetail(far: false);
            for (int k = 1; k < bays; k++)
            {
                float3 l = top[0][k], r = top[1][k];
                bool portal = k == 1 || k == bays - 1;
                AddBar(f.Deck, l, r, look.Web, portal ? look.Chord : look.Web);
                if (portal) AddKnees(f, l, r, look.Web * 0.8f);
                if (k == bays - 1) continue;
                AddBeam(f.Deck, l, top[1][k + 1], look.Web * 0.6f);
                AddBeam(f.Deck, r, top[0][k + 1], look.Web * 0.6f);
            }

            EndLevelOfDetail();
        }

        /// <summary>Short braces from a strut over the road down to the posts at its ends.</summary>
        void AddKnees(SpanFrame f, float3 l, float3 r, float half)
        {
            float3 across = math.normalizesafe(r - l);
            float knee = math.min(1.5f, math.distance(l, r) * 0.2f);
            AddBeam(f.Deck, l + across * knee, l + Up(-knee), half);
            AddBeam(f.Deck, r - across * knee, r + Up(-knee), half);
        }

        // ------------------------------------------------------------------ cantilever trusses

        /// <summary>A bay of a cantilever truss is about this long, metres (Quebec's 15 to 17).</summary>
        const float CantileverBay = 16f;

        /// <summary>The length that decides a cantilever span's members and bays: its own, or that of a longer neighbour of its kind.</summary>
        static float CantileverLongest(IReadOnlyList<BridgeSpan> spans, int index)
        {
            float longest = spans[index].Length;
            for (int other = index - 1; other <= index + 1; other += 2)
            {
                if (other < 0 || other >= spans.Count || spans[other].Type != BridgeType.Girder || spans[other].Form != BridgeForm.CantileverTruss) continue;
                if (math.abs(other < index ? spans[other].To - spans[index].From : spans[other].From - spans[index].To) < 0.01f) longest = math.max(longest, spans[other].Length);
            }

            return longest;
        }

        static float CantileverChord(float longest) => math.clamp(longest / 450f, 0.35f, 1f);

        static int CantileverBays(float length, float longest) => 2 * math.max(2, (int)math.round(length / (2f * math.clamp(longest / 20f, 6f, CantileverBay))));

        /// <summary>
        /// One span of a cantilever bridge (<see cref="BridgeForm.CantileverTruss"/>): the road between two trusses which are
        /// tallest over the piers they reach out from and lowest in the middle, where a lighter span hangs between their arms;
        /// a side span comes down to the pier or bank that holds it. How tall: <see cref="BridgeRules.TrussTop"/>.
        /// </summary>
        void AddCantileverTruss(SpanFrame f)
        {
            BridgeSpan span = f.Span;
            float length = span.Length, depth = f.Rules.DepthAt(span.Type, length, span.Form);
            bool towerFrom = SameForm(f, -1), towerTo = SameForm(f, 1);
            float longest = CantileverLongest(f.Spans, f.Index), chord = CantileverChord(longest), web = chord * 0.6f, side = SideOf(f, chord);
            int bays = CantileverBays(length, longest);
            var bottom = new[] { new float3[bays + 1], new float3[bays + 1] };
            var top = new[] { new float3[bays + 1], new float3[bays + 1] };
            for (int k = 0; k <= bays; k++)
            {
                float along = math.lerp(span.From, span.To, k / (float)bays);
                float3 p = f.Path.PositionAt(along), right = Bezier3.RightOf(f.Path.DirectionAt(along));
                float high = f.Rules.TrussTop(f.Spans, f.Index, along - span.From);
                bool foot = (k == 0 && !towerFrom) || (k == bays && !towerTo);
                for (int n = 0; n < 2; n++)
                {
                    float3 at = p + right * (n == 0 ? -side : side);
                    bottom[n][k] = at + Up(chord - depth);
                    top[n][k] = foot ? bottom[n][k] : at + Up(high - chord);
                }
            }

            float bay = length / bays;
            for (int n = 0; n < 2; n++) AddCantileverSide(f.Deck, bottom[n], top[n], bay, chord, web);

            // The posts over the piers, which carry it all; the later span draws the one it shares.
            for (int n = 0; n < 2; n++)
            {
                if (towerFrom) AddBar(f.Deck, bottom[n][0] - Up(chord), top[n][0] + Up(chord), chord * 1.3f, chord * 1.3f);
            }

            AddTrussFloor(f, bottom[0], bottom[1], depth - 0.1f, halves: true);
            BeginLevelOfDetail(far: false);
            for (int k = 0; k <= bays; k++)
            {
                float3 l = top[0][k], r = top[1][k], road = f.Path.PositionAt(math.lerp(span.From, span.To, k / (float)bays));
                bool open = l.y - bottom[0][k].y > chord;
                if (open && (k < bays || !towerTo))
                {
                    AddBar(f.Deck, l, r, web, web);

                    // Tall posts are held apart by more struts, with crosses between, well over the road.
                    float low = road.y + BracingClearance;
                    int storeys = (int)((l.y - low) / 14f);
                    float3 l1 = l, r1 = r;
                    for (int s = 1; s <= storeys + 1; s++)
                    {
                        if (l.y - low < 5f) break;
                        float y = math.lerp(l.y, low, s / (storeys + 1f));
                        float3 l0 = new float3(l.x, y, l.z), r0 = new float3(r.x, y, r.z);
                        AddBar(f.Deck, l0, r0, web * 0.8f, web * 0.8f);
                        if (k % 2 == 0 || k == bays)
                        {
                            AddBeam(f.Deck, l0, r1, web * 0.5f);
                            AddBeam(f.Deck, r0, l1, web * 0.5f);
                        }

                        (l1, r1) = (l0, r0);
                    }
                }

                if (k == bays || !open || top[0][k + 1].y - bottom[0][k + 1].y <= chord) continue;
                AddBeam(f.Deck, l, top[1][k + 1], web * 0.5f);
                AddBeam(f.Deck, r, top[0][k + 1], web * 0.5f);
            }

            EndLevelOfDetail();
        }

        /// <summary>One side of a cantilever truss: chords and posts, single diagonals where it is low, and a K in each bay where it is more than one and a half times as tall as the bay is long.</summary>
        void AddCantileverSide(int subMesh, float3[] bottom, float3[] top, float bay, float chord, float web)
        {
            int bays = bottom.Length - 1;
            float High(int k) => top[k].y - bottom[k].y;
            for (int k = 0; k <= bays; k++)
            {
                if (k > 0)
                {
                    AddBeam(subMesh, bottom[k - 1], bottom[k], chord);
                    AddBeam(subMesh, top[k - 1], top[k], chord);
                }

                if (High(k) > chord && k < bays) AddBeam(subMesh, bottom[k], top[k], web);
                if (k == 0 || High(k) <= chord || High(k - 1) <= chord) continue;

                // From the taller post's ends, or its middle, to the lower's.
                (int tall, int small) = High(k) > High(k - 1) + 0.01f || (math.abs(High(k) - High(k - 1)) <= 0.01f && 2 * k > bays) ? (k, k - 1) : (k - 1, k);
                if (High(small) > 1.5f * bay)
                {
                    float3 middle = (bottom[small] + top[small]) * 0.5f;
                    AddBeam(subMesh, top[tall], middle, web * 0.8f);
                    AddBeam(subMesh, bottom[tall], middle, web * 0.8f);
                }
                else
                {
                    AddBeam(subMesh, top[tall], bottom[small], web * 0.8f);
                }
            }
        }

        // ------------------------------------------------------------------ double decks

        static int DoubleDeckBays(BridgeRules rules, in BridgeSpan span) => BaysOf(span.Length, 1.7f * rules.DepthAt(span.Type, span.Length, span.Form));

        /// <summary>
        /// Trusses under the edges of a wide upper road and beside a lower one (<see cref="BridgeForm.DoubleDeckTruss"/>):
        /// beams from side to side at both levels, and nothing between them, so that a road or railway added below
        /// (<see cref="StructureLevel.Below"/>) runs through on the lower ones.
        /// </summary>
        void AddDoubleDeckTruss(SpanFrame f)
        {
            BridgeSpan span = f.Span;
            float length = span.Length, depth = f.Rules.DepthAt(span.Type, length, span.Form), chord = math.clamp(length / 250f, 0.3f, 0.6f), web = chord * 0.65f;
            float side = SideOf(f, chord), under = SharedStructures.UpperFloor;
            if (depth < under + 2f)
            {
                AddDeckBox(f, 0.7f); // a short span: too shallow for a truss
                return;
            }

            int bays = DoubleDeckBays(f.Rules, span);
            var bottom = new[] { new float3[bays + 1], new float3[bays + 1] };
            var top = new[] { new float3[bays + 1], new float3[bays + 1] };
            for (int k = 0; k <= bays; k++)
            {
                float along = math.lerp(span.From, span.To, k / (float)bays);
                float3 p = f.Path.PositionAt(along), right = Bezier3.RightOf(f.Path.DirectionAt(along));
                for (int n = 0; n < 2; n++)
                {
                    float3 at = p + right * (n == 0 ? -side : side);
                    bottom[n][k] = at + Up(chord - depth);
                    top[n][k] = at + Up(-chord);
                }
            }

            for (int n = 0; n < 2; n++) AddTrussSide(f.Deck, bottom[n], top[n], TrussPattern.Warren, chord, web);
            AddTrussFloor(f, top[0], top[1], under, halves: true);

            // The lower floor: a beam at each joint and halfway, two long ones under each half, and crosses against the wind.
            BeginLevelOfDetail(far: false);
            for (int k = 0; k <= 2 * bays; k++)
            {
                float3 l = math.lerp(bottom[0][k / 2], bottom[0][math.min(bays, (k + 1) / 2)], 0.5f), r = math.lerp(bottom[1][k / 2], bottom[1][math.min(bays, (k + 1) / 2)], 0.5f);
                AddBar(f.Deck, l, r, 0.18f, chord);
                if (k % 2 != 0 || k == 2 * bays) continue;
                AddBeam(f.Deck, l, bottom[1][k / 2 + 1], web * 0.5f);
                AddBeam(f.Deck, r, bottom[0][k / 2 + 1], web * 0.5f);
                foreach (float share in new[] { 0.2f, 0.4f, 0.6f, 0.8f }) AddBar(f.Deck, math.lerp(l, r, share), math.lerp(bottom[0][k / 2 + 1], bottom[1][k / 2 + 1], share), 0.12f, chord * 0.6f);
            }

            EndLevelOfDetail();
        }

        // ------------------------------------------------------------------ panels

        /// <summary>
        /// Steel panels pinned together in walls beside the road (<see cref="BridgeForm.PanelBridge"/>), side by side and in
        /// storeys as the span asks (<see cref="BridgePanels"/>), on cross beams that reach out to the braces that hold them upright.
        /// </summary>
        void AddPanelBridge(SpanFrame f)
        {
            BridgeSpan span = f.Span;
            float length = span.Length, depth = Deepest(f), panel = f.Spec.HeightLeast;
            (int walls, int storeys) = BridgePanels.Of(length);
            const float chord = 0.06f, web = 0.035f, apart = 0.45f;
            float inner = SideOf(f, chord), foot = BridgePanels.Foot;
            int panels = math.max(2, (int)math.round(length / BridgePanels.Length));
            for (int n = 0; n < 2 * walls; n++)
            {
                float side = (n % 2 == 0 ? -1f : 1f) * (inner + n / 2 * apart);
                for (int k = 0; k < panels; k++)
                {
                    float3 a0 = Foot(k / (float)panels, side), a1 = Foot((k + 1f) / panels, side), middle = (a0 + a1) * 0.5f;
                    for (int s = 0; s < storeys; s++)
                    {
                        float low = s * panel + chord, high = (s + 1) * panel - chord;
                        AddBeam(f.Deck, a0 + Up(low), a1 + Up(low), chord);
                        AddBeam(f.Deck, a0 + Up(high), a1 + Up(high), chord);

                        // Two diamonds in each panel; behind the outer wall they are only seen from near by.
                        if (n / 2 < walls - 1) BeginLevelOfDetail(far: false);
                        float centre = (low + high) * 0.5f;
                        for (int d = 0; d < 2; d++)
                        {
                            float3 p0 = math.lerp(a0, a1, d * 0.5f), p1 = math.lerp(a0, a1, (d + 1) * 0.5f), m = (p0 + p1) * 0.5f;
                            AddBeam(f.Deck, p0 + Up(centre), m + Up(high), web);
                            AddBeam(f.Deck, m + Up(high), p1 + Up(centre), web);
                            AddBeam(f.Deck, p1 + Up(centre), m + Up(low), web);
                            AddBeam(f.Deck, m + Up(low), p0 + Up(centre), web);
                        }

                        AddBeam(f.Deck, a0 + Up(low), a0 + Up(high), web * 1.3f);
                        AddBeam(f.Deck, middle + Up(low), middle + Up(high), web);
                        if (k == panels - 1) AddBeam(f.Deck, a1 + Up(low), a1 + Up(high), web * 1.3f);
                        if (n / 2 < walls - 1) EndLevelOfDetail();
                    }
                }
            }

            // Cross beams under the road out past the walls, a brace up to the top of the first storey at each, and the blocks its ends stand on.
            float outer = inner + (walls - 1) * apart, reach = outer + 0.75f, beam = -(f.Slab + foot) * 0.5f;
            BeginLevelOfDetail(far: false);
            for (int k = 0; k <= 2 * panels; k++)
            {
                float share = k / (2f * panels);
                float3 l = Foot(share, -reach), r = Foot(share, reach);
                AddBar(f.Deck, l + Up(foot + beam), r + Up(foot + beam), 0.07f, math.max(0.08f, (foot - f.Slab) * 0.5f));
                if (k % 2 != 0) continue;
                foreach (float s in new[] { -1f, 1f }) AddBeam(f.Deck, Foot(share, s * reach) + Up(foot + beam), Foot(share, s * (outer + chord)) + Up(panel - chord), 0.045f);
            }

            EndLevelOfDetail();
            if (depth - foot < 0.1f) return;
            foreach (float at in new[] { span.From + 0.45f, span.To - 0.45f })
            {
                float3 p = f.Path.PositionAt(at), dir = f.Path.DirectionAt(at), right = Bezier3.RightOf(dir);
                foreach (float s in new[] { -1f, 1f })
                {
                    float3 c = p + right * (s * (inner + outer) * 0.5f);
                    AddSolid(f.Deck, new float3(c.x, 0f, c.z), dir * 0.3f, right * ((outer - inner) * 0.5f + 0.2f), p.y - depth, p.y - foot);
                }
            }

            float3 Foot(float share, float across)
            {
                float along = math.lerp(span.From, span.To, share);
                return f.Path.PositionAt(along) + Bezier3.RightOf(f.Path.DirectionAt(along)) * across + Up(-foot);
            }
        }

        // ------------------------------------------------------------------ covered bridges

        static int CoveredBays(BridgeRules rules, in BridgeSpan span) =>
            BaysOf(span.Length, rules.FormOf(span.Type, span.Form).HeightAt(span.Length) - BridgeFormSpec.RoofRise + rules.DepthAt(span.Type, span.Length, span.Form));

        /// <summary>
        /// Timber trusses behind boards and under a pitched roof (<see cref="BridgeForm.CoveredBridge"/>), with an opening
        /// for light under the eaves and a gable at each end of a run of them.
        /// </summary>
        void AddCoveredBridge(SpanFrame f)
        {
            BridgeSpan span = f.Span;
            float length = span.Length, height = f.Spec.HeightAt(length), eaves = height - BridgeFormSpec.RoofRise, depth = Deepest(f);
            const float chord = 0.2f, web = 0.13f, opening = 1f;
            var look = new TrussLook(chord, web, TrussPattern.Pratt, 0f);
            float side = SideOf(f, chord), wall = side + chord + 0.05f, overhang = wall + 0.6f, tie = eaves - 0.15f;
            int bays = CoveredBays(f.Rules, span), steps = SweepSteps(f, span.From, span.To);

            // Its trusses are seen in the opening and from inside.
            BeginLevelOfDetail(far: false);
            for (int n = 0; n < 2; n++)
            {
                float s = n == 0 ? -side : side;
                for (int k = 0; k <= bays; k++)
                {
                    float3 p = At(k / (float)bays, s);
                    AddBeam(f.Deck, p + Up(-depth + 0.1f), p + Up(tie), web);
                    if (k == bays) continue;
                    float3 q = At((k + 1f) / bays, s);
                    bool down = 2 * k < bays;
                    AddBeam(f.Deck, (down ? q : p) + Up(chord - depth), (down ? p : q) + Up(tie), web);
                }
            }

            for (int k = 0; k <= bays; k++)
            {
                float3 l = At(k / (float)bays, -side) + Up(tie), r = At(k / (float)bays, side) + Up(tie), ridge = (l + r) * 0.5f + Up(BridgeFormSpec.RoofRise - 0.15f);
                AddBar(f.Deck, l, r, 0.1f, 0.15f);
                AddBeam(f.Deck, l, ridge, 0.08f);
                AddBeam(f.Deck, r, ridge, 0.08f);
            }

            EndLevelOfDetail();
            AddTrussFloor(f, Joints(-side), Joints(side), depth - 0.2f, halves: false);
            foreach (float s in new[] { -1f, 1f })
            {
                // The boards, from the lower chord to the opening, and the chords along both.
                Board(s * wall, 0.03f, eaves - opening, -depth + 0.05f);
                Board(s * side, chord, 2f * chord - depth, -depth);
                Board(s * side, chord, eaves, eaves - 0.35f);
            }

            // The roof reaches a little out over the road at both ends of a run of them.
            float from = span.From - (SameForm(f, -1) ? 0f : 0.8f), to = span.To + (SameForm(f, 1) ? 0f : 0.8f);
            from = math.max(0f, from);
            to = math.min(f.Path.Length, to);
            int roof = SweepSteps(f, from, to);
            float drop = 0.6f * BridgeFormSpec.RoofRise / wall;
            foreach (float s in new[] { -1f, 1f }) AddRoofSide(s);
            foreach (int end in new[] { -1, 1 })
            {
                if (SameForm(f, end)) continue;
                float along = end < 0 ? span.From : span.To;
                float3 p = f.Path.PositionAt(along), dir = f.Path.DirectionAt(along), right = Bezier3.RightOf(dir) * wall;
                float3 l = p - right + Up(eaves - 0.35f), r = p + right + Up(eaves - 0.35f), l1 = p - right + Up(eaves), r1 = p + right + Up(eaves), ridge = p + Up(height - 0.1f);
                foreach (float3 way in new[] { dir, -dir })
                {
                    AddQuadFacing(f.Deck, l, r, r1, l1, way);
                    AddFacing(f.Deck, l1, r1, ridge, way);

                    // The boards come round the corner beside the way in.
                    foreach (float s in new[] { -1f, 1f })
                    {
                        float3 o = p + right * s, i = p + right * (s * (f.HalfWidth + 0.05f) / wall);
                        AddQuadFacing(f.Deck, o + Up(-depth + 0.05f), i + Up(-depth + 0.05f), i + Up(eaves - 0.35f), o + Up(eaves - 0.35f), way);
                    }
                }
            }

            float3 At(float share, float across)
            {
                float along = math.lerp(span.From, span.To, share);
                return f.Path.PositionAt(along) + Bezier3.RightOf(f.Path.DirectionAt(along)) * across;
            }

            float3[] Joints(float across)
            {
                var joints = new float3[bays + 1];
                for (int k = 0; k <= bays; k++) joints[k] = At(k / (float)bays, across);
                return joints;
            }

            void Board(float across, float half, float high, float low) => AddSweep(f.Deck, f, span.From, span.To, steps, across, 2, (along, c) =>
            {
                c[0] = new float2(half, high);
                c[1] = new float2(half, low);
            }, top: true);

            // One slope of the roof, a hand thick, seen from above, below and its edges.
            void AddRoofSide(float s)
            {
                const float thick = 0.12f;
                float3 previousRidge = default, previousEave = default;
                for (int k = 0; k <= roof; k++)
                {
                    float along = math.lerp(from, to, k / (float)roof);
                    float3 p = f.Path.PositionAt(along), dir = f.Path.DirectionAt(along), right = Bezier3.RightOf(dir);
                    float3 ridge = p + Up(height), eave = p + right * (s * overhang) + Up(eaves - drop + 0.05f);
                    float3 up = math.normalizesafe(Up(1f) * overhang + right * (s * (height - eaves + drop)));
                    if (k > 0)
                    {
                        AddQuadFacing(f.Deck, previousRidge, ridge, eave, previousEave, up);
                        AddQuadFacing(f.Deck, previousRidge - Up(thick), ridge - Up(thick), eave - Up(thick), previousEave - Up(thick), -up);
                        AddQuadFacing(f.Deck, previousEave, eave, eave - Up(thick), previousEave - Up(thick), right * s);
                    }

                    if (k == 0 || k == roof) AddQuadFacing(f.Deck, ridge, eave, eave - Up(thick), ridge - Up(thick), k == 0 ? -dir : dir);
                    (previousRidge, previousEave) = (ridge, eave);
                }
            }
        }

        /// <summary>A triangle facing <paramref name="normal"/>, whatever order its corners come in.</summary>
        void AddFacing(int subMesh, float3 p0, float3 p1, float3 p2, float3 normal)
        {
            if (math.dot(math.cross(p1 - p0, p2 - p0), normal) < 0f) (p1, p2) = (p2, p1);
            AddTriangle(subMesh, p0, p1, p2, normal);
        }

        /// <summary>The road on top of its trusses: two under a deck up to about 22 m wide, three under a wider one, braced against each other, down to the depth the span is priced and checked at.</summary>
        void AddDeckTruss(SpanFrame f)
        {
            BridgeSpan span = f.Span;
            float length = span.Length, depth = f.Rules.DepthAt(span.Type, length, span.Form), chord = ChordHalfOf(length), web = chord * 0.6f;
            float under = f.Slab + FloorBeams, high = depth - under;
            if (high < 1.5f)
            {
                AddDeckBox(f, 0.7f); // a short span: too shallow for a truss
                return;
            }

            int bays = BaysOf(length, high), sides = f.HalfWidth <= 11.5f ? 2 : 3;
            var bottom = new float3[sides][];
            var top = new float3[sides][];
            for (int n = 0; n < sides; n++)
            {
                (bottom[n], top[n]) = (new float3[bays + 1], new float3[bays + 1]);
                float across = math.lerp(-0.6f, 0.6f, n / (float)(sides - 1)) * f.HalfWidth;
                for (int k = 0; k <= bays; k++)
                {
                    float along = math.lerp(span.From, span.To, k / (float)bays);
                    float3 p = f.Path.PositionAt(along) + Bezier3.RightOf(f.Path.DirectionAt(along)) * across;
                    bottom[n][k] = p + Up(chord - depth);
                    top[n][k] = p + Up(-under - chord);
                }

                AddTrussSide(f.Deck, bottom[n], top[n], TrussPattern.Pratt, chord, web);
            }

            AddTrussFloor(f, top[0], top[sides - 1], under, halves: false);
            BeginLevelOfDetail(far: false);
            for (int n = 1; n < sides; n++)
            {
                for (int k = 0; k <= bays; k++)
                {
                    AddBeam(f.Deck, bottom[n - 1][k], bottom[n][k], web * 0.8f);
                    if (k < bays) AddBeam(f.Deck, bottom[n - 1][k], bottom[n][k + 1], web * 0.6f);
                    if (k == 0 || k == bays) continue; // the pier's head stands there
                    AddBeam(f.Deck, bottom[n - 1][k], top[n][k], web * 0.6f);
                    AddBeam(f.Deck, top[n - 1][k], bottom[n][k], web * 0.6f);
                }
            }

            EndLevelOfDetail();
        }

        /// <summary>
        /// The floor of a road on or between trusses: long beams under the slab, and one from side to side at each joint
        /// (and halfway between with <paramref name="halves"/>), down to <paramref name="depth"/> under the road and out to
        /// the outer trusses or the deck's edge, whichever is further.
        /// </summary>
        void AddTrussFloor(SpanFrame f, float3[] left, float3[] right, float depth, bool halves)
        {
            if (depth < f.Slab + 0.1f) return; // the slab is as deep as the floor
            AddDeckBeams(f, f.Slab + (depth - f.Slab) * 0.7f);
            BeginLevelOfDetail(far: false);
            int bays = left.Length - 1, beams = halves ? 2 * bays : bays;
            for (int k = 0; k <= beams; k++)
            {
                float along = math.lerp(f.Span.From, f.Span.To, k / (float)beams);
                float3 p = f.Path.PositionAt(along), across = Bezier3.RightOf(f.Path.DirectionAt(along));
                int joint = halves ? k / 2 : k;
                float reach = math.max(f.HalfWidth * BridgePiers.HeadShare, math.max(math.distance(p.xz, left[joint].xz), math.distance(p.xz, right[joint].xz)));
                if (halves && k % 2 == 1) reach = f.HalfWidth * BridgePiers.HeadShare;
                float middle = -(f.Slab + depth) * 0.5f;
                AddBar(f.Deck, p - across * reach + Up(middle), p + across * reach + Up(middle), 0.2f, (depth - f.Slab) * 0.5f);
            }

            EndLevelOfDetail();
        }
    }
}
