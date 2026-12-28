using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
using Unity.Mathematics;

namespace OpenSquare.Presentation.Roads
{
    /// <summary>
    /// Trusses (#1765): the sides that every truss of the game is made of, the road through them (<see cref="BridgeForm.ThroughTruss"/>)
    /// or on top of them (<see cref="BridgeForm.DeckTruss"/>). The sides of a double deck are the same
    /// (RoadMeshBuilder.SharedDecks.cs). Also the place of the other beams, frames and trestles that need a drawing of their own.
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

        /// <summary>The road through two trusses beside it, joined overhead: chords, sloping end posts, the beams of the floor from side to side, and braces between the upper chords.</summary>
        void AddThroughTruss(SpanFrame f)
        {
            BridgeSpan span = f.Span;
            float length = span.Length, height = f.Spec.HeightAt(length), depth = f.Rules.DepthAt(span.Type, length, span.Form);
            float chord = ChordHalfOf(length), web = chord * 0.6f, side = f.HalfWidth + chord + 0.1f;
            int bays = BaysOf(length, height);
            var bottom = new[] { new float3[bays + 1], new float3[bays + 1] };
            var top = new[] { new float3[bays + 1], new float3[bays + 1] };
            for (int k = 0; k <= bays; k++)
            {
                float along = math.lerp(span.From, span.To, k / (float)bays), v = 2f * k / bays - 1f;
                float3 p = f.Path.PositionAt(along), right = Bezier3.RightOf(f.Path.DirectionAt(along));
                float high = length > CurvedChordFrom ? math.max(f.Spec.HeightLeast, height * (1f - 0.3f * v * v)) : height;
                for (int n = 0; n < 2; n++)
                {
                    float3 at = p + right * (n == 0 ? -side : side);
                    bottom[n][k] = at + Up(chord - depth);
                    top[n][k] = k == 0 || k == bays ? bottom[n][k] : at + Up(high - chord);
                }
            }

            TrussPattern pattern = length > CutBaysFrom ? TrussPattern.Petit : TrussPattern.Pratt;
            for (int n = 0; n < 2; n++) AddTrussSide(f.Deck, bottom[n], top[n], pattern, chord, web);
            AddTrussFloor(f, bottom[0], bottom[1], math.max(math.min(f.Slab + 0.2f, depth), depth - 0.3f), pattern == TrussPattern.Petit);

            // Over the road: a strut at each joint, crosses between them, and a deeper portal with knees at both ends.
            BeginLevelOfDetail(far: false);
            for (int k = 1; k < bays; k++)
            {
                float3 l = top[0][k], r = top[1][k];
                bool portal = k == 1 || k == bays - 1;
                AddBar(f.Deck, l, r, web, portal ? chord : web);
                if (portal)
                {
                    float3 in0 = math.normalizesafe(r - l);
                    float knee = math.min(1.5f, side * 0.4f);
                    AddBeam(f.Deck, l + in0 * knee, l + Up(-knee), web * 0.8f);
                    AddBeam(f.Deck, r - in0 * knee, r + Up(-knee), web * 0.8f);
                }

                if (k == bays - 1) continue;
                AddBeam(f.Deck, l, top[1][k + 1], web * 0.6f);
                AddBeam(f.Deck, r, top[0][k + 1], web * 0.6f);
            }

            EndLevelOfDetail();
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
