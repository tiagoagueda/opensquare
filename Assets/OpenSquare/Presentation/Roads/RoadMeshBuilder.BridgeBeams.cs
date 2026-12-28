using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Terrain;
using OpenSquare.Simulation.Roads;
using Unity.Mathematics;

namespace OpenSquare.Presentation.Roads
{
    /// <summary>
    /// Slabs, frames, girders, boxes and trestles (#1765): decks held from below by something of one cross-section, which is
    /// swept along the road (<see cref="AddSweep"/>), so that it follows its curves and climbs with it and may grow deeper
    /// over the piers. Chosen in <see cref="AddBeamForm"/> (RoadMeshBuilder.BridgeTrusses.cs).
    /// </summary>
    public sealed partial class RoadMeshBuilder
    {
        /// <summary>
        /// The right half of a cross-section at a distance along the road, from its top to its foot: x metres right of its
        /// own middle, y metres over the road (under it, negative). The left half is its mirror image.
        /// </summary>
        delegate void HalfOutline(float along, float2[] corners);

        /// <summary>
        /// A solid of one cross-section, the same on both sides of its middle, along the road between two points of it, with
        /// its middle <paramref name="across"/> metres right of the road's. <paramref name="top"/>: its top is seen; else
        /// something lies on it. Closed at both ends.
        /// </summary>
        void AddSweep(int subMesh, SpanFrame f, float from, float to, int steps, float across, int corners, HalfOutline outline, bool top = false, bool ends = true)
        {
            if (to - from < 0.005f) return;
            var half = new float2[corners];
            int n = 2 * corners;
            var previous = new float3[n];
            var now = new float3[n];
            for (int k = 0; k <= steps; k++)
            {
                float along = math.lerp(from, to, k / (float)steps);
                outline(along, half);
                float3 dir = f.Path.DirectionAt(along), right = Bezier3.RightOf(dir), middle = f.Path.PositionAt(along) + right * across;
                for (int i = 0; i < corners; i++)
                {
                    now[i] = middle + right * half[i].x + Up(half[i].y);
                    now[n - 1 - i] = middle - right * half[i].x + Up(half[i].y);
                }

                if (k > 0)
                {
                    for (int i = 0; i < n; i++)
                    {
                        if (i == n - 1 && !top) continue;
                        int j = (i + 1) % n;
                        float3 edge = now[j] - now[i];
                        if (math.lengthsq(edge) < 1e-6f) continue;

                        // Down the right side, across the foot and up the left: clockwise, seen along the road.
                        float3 outward = Up(math.dot(edge, right)) - right * edge.y;
                        float3 normal = math.normalizesafe(math.cross(edge, now[i] - previous[i]), outward);
                        AddQuadFacing(subMesh, previous[i], now[i], now[j], previous[j], math.dot(normal, outward) < 0f ? -normal : normal);
                    }
                }

                if (ends && (k == 0 || k == steps))
                {
                    for (int i = 0; i < corners - 1; i++) AddQuadFacing(subMesh, now[i], now[i + 1], now[n - 2 - i], now[n - 1 - i], k == 0 ? -dir : dir);
                }

                (previous, now) = (now, previous);
            }
        }

        /// <summary>Pieces a sweep between two points takes: one where the road is straight and the shape stays the same, else one for about every <paramref name="piece"/> metres.</summary>
        static int SweepSteps(SpanFrame f, float from, float to, bool changes = false, float piece = 6f)
        {
            int full = math.max(changes ? 8 : 1, (int)math.ceil((to - from) / piece));
            if (changes || full == 1) return full;
            float3 a = f.Path.PositionAt(from), b = f.Path.PositionAt(to);
            for (int k = 1; k < 8; k++)
            {
                if (math.distance(f.Path.PositionAt(math.lerp(from, to, k / 8f)), math.lerp(a, b, k / 8f)) > 0.03f) return full;
            }

            return 1;
        }

        /// <summary>How deep a span is at a point along the road: as deep as it is checked at in its middle, and down to its depth over the piers at its ends.</summary>
        static float DepthNow(SpanFrame f, float along)
        {
            BridgeSpan span = f.Span;
            float mid = f.Rules.DepthAt(span.Type, span.Length, span.Form), pier = f.Rules.DepthOverPier(span.Type, span.Length, span.Form);
            float v = 2f * (along - span.From) / math.max(0.01f, span.Length) - 1f;
            return mid + (pier - mid) * v * v;
        }

        static bool Haunched(SpanFrame f) => f.Rules.DepthOverPier(f.Span.Type, f.Length, f.Span.Form) > f.Rules.DepthAt(f.Span.Type, f.Length, f.Span.Form) + 0.01f;

        static float Deepest(SpanFrame f) => math.max(f.Rules.DepthAt(f.Span.Type, f.Length, f.Span.Form), f.Rules.DepthOverPier(f.Span.Type, f.Length, f.Span.Form));

        // ------------------------------------------------------------------ slabs and frames

        /// <summary>A concrete slab as wide as the road, its edges slanting in; for a frame (<see cref="BridgeForm.RigidFrame"/>) thicker towards its legs, which it is one with.</summary>
        void AddSolidSlab(SpanFrame f)
        {
            if (Deepest(f) <= f.Slab + 0.02f) return;
            bool haunched = Haunched(f);
            float edge = f.HalfWidth - 0.02f;
            AddSweep(f.Deck, f, f.Span.From, f.Span.To, SweepSteps(f, f.Span.From, f.Span.To, haunched, 3f), 0f, 2, (along, c) =>
            {
                float under = math.max(f.Slab, DepthNow(f, along));
                c[0] = new float2(edge, -f.Slab);
                c[1] = new float2(edge - math.min(0.4f, 0.5f * (under - f.Slab)), -under);
            });
        }

        /// <summary>How high the screens along a green bridge stand over its path, and its soil over the path at them and beside it, metres.</summary>
        const float GreenScreen = 2f, GreenSoilAtScreen = 0.55f, GreenSoil = 0.15f;

        /// <summary>
        /// A path in the middle of a wide planted deck (<see cref="BridgeForm.GreenBridge"/>), as wide as
        /// <see cref="BridgeFormSpec.HalfOf"/> says: a solid slab, soil that rises to a timber screen along each edge, and from
        /// near by shrubs on it.
        /// </summary>
        void AddGreenBridge(SpanFrame f)
        {
            BridgeSpan span = f.Span;
            float half = f.Spec.HalfOf(f.HalfWidth), depth = math.max(f.Slab + 0.1f, Deepest(f)), beside = (half - f.HalfWidth) * 0.5f;
            int steps = SweepSteps(f, span.From, span.To, piece: 4f), grass = f.One >= 0 ? f.One : GrassSubMesh, timber = f.One >= 0 ? f.One : TimberSubMesh;
            AddSweep(f.Deck, f, span.From, span.To, steps, 0f, 2, (along, c) =>
            {
                c[0] = new float2(half, -f.Slab);
                c[1] = new float2(half, -depth);
            }, top: true);
            if (beside < 0.3f) return;
            foreach (float side in new[] { -1f, 1f })
            {
                AddSweep(f.Deck, f, span.From, span.To, steps, side * (half - 0.15f), 2, (along, c) =>
                {
                    c[0] = new float2(0.15f, GreenSoilAtScreen + 0.1f);
                    c[1] = new float2(0.15f, -f.Slab);
                }, top: true);
                AddSweep(timber, f, span.From, span.To, steps, side * (half - 0.15f), 2, (along, c) =>
                {
                    c[0] = new float2(0.06f, AsphaltY + GreenScreen);
                    c[1] = new float2(0.06f, GreenSoilAtScreen + 0.1f);
                }, top: true);
                for (int k = 0; k < steps; k++)
                {
                    float a = math.lerp(span.From, span.To, k / (float)steps), b = math.lerp(span.From, span.To, (k + 1f) / steps);
                    AddQuadFacing(grass, Soil(a, side, 0f), Soil(b, side, 0f), Soil(b, side, 1f), Soil(a, side, 1f), Up(1f));
                }

                // The soil's cut face, seen where the ground at an end is lower.
                foreach (float along in new[] { span.From, span.To })
                {
                    float3 low = Soil(along, side, 0f), high = Soil(along, side, 1f);
                    AddQuadFacing(f.Deck, low, high, high + Up(-GreenSoilAtScreen - f.Slab), low + Up(-GreenSoil - f.Slab), f.Path.DirectionAt(along) * (along > span.From ? 1f : -1f));
                }
            }

            if (f.One >= 0) return;
            BeginLevelOfDetail(far: false);
            int shrubs = (int)(span.Length * beside * 2f / 14f);
            var random = new Random(0x9E3779B9u ^ (uint)(f.Index + 1) * 7919u);
            for (int n = 0; n < 2 * shrubs; n++)
            {
                // More of them towards the screens, none in the way of the path.
                float share = math.sqrt(random.NextFloat(0.06f, 0.85f)), size = random.NextFloat(0.5f, 1.1f), turn = random.NextFloat(0f, math.PI);
                float3 at = Soil(random.NextFloat(span.From + 1f, span.To - 1f), n % 2 == 0 ? -1f : 1f, share), x = new float3(math.cos(turn), 0f, math.sin(turn)), z = new float3(-x.z, 0f, x.x);
                size = math.min(size, 2f * beside * math.min(share, 1f - share) * 0.7f);
                AddFrustum(grass, at + Up(-0.1f), size * 0.7f, at + Up(size * 0.6f), size, x, z);
                AddFrustum(grass, at + Up(size * 0.6f), size, at + Up(size * 1.5f), size * 0.35f, x, z);
            }

            EndLevelOfDetail();

            float3 Soil(float along, float side, float share) => f.Path.PositionAt(along) +
                Bezier3.RightOf(f.Path.DirectionAt(along)) * (side * math.lerp(f.HalfWidth, half - 0.3f, share)) + Up(math.lerp(GreenSoil, GreenSoilAtScreen, share));
        }

        // ------------------------------------------------------------------ beams

        /// <summary>
        /// Prestressed beams without joints (<see cref="BridgeForm.IntegralBeam"/>): I-shaped, side by side under the slab,
        /// cast into a wall as deep as they are at both ends of the span. Far off, one block.
        /// </summary>
        void AddIntegralBeams(SpanFrame f)
        {
            float depth = Deepest(f), from = f.Span.From, to = f.Span.To, reach = BridgePiers.HeadShare * f.HalfWidth;
            if (depth <= f.Slab + 0.1f) return;
            float wall = math.min(0.6f, f.Length * 0.1f);
            foreach (bool end in new[] { false, true })
            {
                AddSweep(f.Deck, f, end ? to - wall : from, end ? to : from + wall, 1, 0f, 2, (along, c) =>
                {
                    c[0] = new float2(f.HalfWidth - 0.05f, -f.Slab);
                    c[1] = new float2(f.HalfWidth - 0.05f, -depth);
                });
            }

            Beams(f, depth, reach, BeamSpacing, 0.36f, 0.1f, 0.22f, wall);
        }

        /// <summary>
        /// I-shaped beams along a span from its slab down to <paramref name="depth"/>, or where the span is haunched to its depth
        /// at each point, about <paramref name="apart"/> metres apart. Far off, one block.
        /// </summary>
        int Beams(SpanFrame f, float depth, float reach, float apart, float flangeHalf, float webHalf, float flange, float inset = 0f)
        {
            float from = f.Span.From + inset, to = f.Span.To - inset;
            int beams = math.max(2, (int)math.round(2f * (reach - flangeHalf) / apart) + 1);
            BeginLevelOfDetail(far: true);
            AddDeckBox(f, BridgePiers.HeadShare);
            EndLevelOfDetail();
            BeginLevelOfDetail(far: false);
            int steps = SweepSteps(f, from, to, Haunched(f));
            for (int n = 0; n < beams; n++)
            {
                AddSweep(f.Deck, f, from, to, steps, math.lerp(-1f, 1f, n / (float)(beams - 1)) * (reach - flangeHalf), 6, (along, c) =>
                {
                    float under = math.max(f.Slab + 2.2f * flange, Haunched(f) ? DepthNow(f, along) : depth);
                    c[0] = new float2(flangeHalf, -f.Slab);
                    c[1] = new float2(flangeHalf, -f.Slab - flange);
                    c[2] = new float2(webHalf, -f.Slab - flange);
                    c[3] = new float2(webHalf, -under + flange);
                    c[4] = new float2(flangeHalf, -under + flange);
                    c[5] = new float2(flangeHalf, -under);
                });
            }

            EndLevelOfDetail();
            return beams;
        }

        /// <summary>How far apart plate girders stand, metres (about 3.5 m under roads: docs/RULESETS.md, plate girder), and half the width of their flanges.</summary>
        const float GirderSpacing = 3.5f, GirderFlangeHalf = 0.28f;

        /// <summary>Steel plate girders under the slab, with stiffeners on their outer webs and crossed frames between them. Far off, one block.</summary>
        void AddPlateGirders(SpanFrame f)
        {
            float deepest = Deepest(f), reach = BridgePiers.HeadShare * f.HalfWidth;
            if (deepest <= f.Slab + 0.1f) return;
            if (f.One >= 0)
            {
                AddDeckBox(f, BridgePiers.HeadShare);
                return;
            }

            int girders = Beams(f, deepest, reach, GirderSpacing, GirderFlangeHalf, 0.03f, 0.06f);
            BeginLevelOfDetail(far: false);
            BridgeSpan span = f.Span;
            float outer = reach - GirderFlangeHalf;
            int stiffeners = math.max(2, (int)math.round(span.Length / math.clamp(1.2f * deepest, 1.8f, 4f)));
            for (int k = 0; k <= stiffeners; k++)
            {
                float along = math.lerp(span.From + 0.15f, span.To - 0.15f, k / (float)stiffeners), under = DepthNow(f, along) - 0.05f;
                float3 p = f.Path.PositionAt(along), dir = f.Path.DirectionAt(along), right = Bezier3.RightOf(dir);
                foreach (float side in new[] { -1f, 1f })
                {
                    float3 web = p + right * (side * outer), edge = web + right * (side * 0.22f);
                    AddQuadFacing(f.Deck, web + Up(-f.Slab), edge + Up(-f.Slab), edge + Up(-under), web + Up(-under), dir);
                    AddQuadFacing(f.Deck, web + Up(-f.Slab), edge + Up(-f.Slab), edge + Up(-under), web + Up(-under), -dir);
                }
            }

            int frames = math.max(2, (int)math.round(span.Length / 7f));
            for (int k = 0; k <= frames; k++)
            {
                float along = math.lerp(span.From + 0.3f, span.To - 0.3f, k / (float)frames), under = DepthNow(f, along) - 0.15f;
                float3 p = f.Path.PositionAt(along), right = Bezier3.RightOf(f.Path.DirectionAt(along));
                for (int n = 1; n < girders; n++)
                {
                    float3 l = p + right * (math.lerp(-1f, 1f, (n - 1) / (float)(girders - 1)) * outer), r = p + right * (math.lerp(-1f, 1f, n / (float)(girders - 1)) * outer);
                    AddBeam(f.Deck, l + Up(-under), r + Up(-under), 0.06f);
                    if (under - f.Slab < 0.7f) continue;
                    AddBeam(f.Deck, l + Up(-under), r + Up(-f.Slab - 0.1f), 0.05f);
                    AddBeam(f.Deck, r + Up(-under), l + Up(-f.Slab - 0.1f), 0.05f);
                }
            }

            EndLevelOfDetail();
        }

        /// <summary>
        /// A railway between two plate girders (<see cref="BridgeForm.HalfThroughGirder"/>): they stand beside the deck from
        /// its underside up to the height they are checked at, rounded down at their ends, with a floor of cross beams between
        /// them and stiffeners outside.
        /// </summary>
        void AddHalfThroughGirders(SpanFrame f)
        {
            BridgeSpan span = f.Span;
            float depth = Deepest(f), high = f.Spec.HeightAt(span.Length), side = SideOf(f, GirderFlangeHalf);
            const float flange = 0.07f;
            float Top(float along)
            {
                // The top flange comes down in a quarter circle at the end of a run of them.
                float run = math.min(f.JoinedBefore && SameForm(f, -1) ? 1e3f : along - span.From, f.JoinedAfter && SameForm(f, 1) ? 1e3f : span.To - along);
                float round = math.min(1.2f, high + 0.3f), left = math.max(0f, 1f - run / round);
                return high - round * (1f - math.sqrt(math.max(0f, 1f - left * left)));
            }

            foreach (float s in new[] { -1f, 1f })
            {
                // Its round ends in short pieces, the rest in long ones.
                float end = math.min(1.2f, span.Length * 0.2f);
                Piece(span.From, span.From + end, SameForm(f, -1) ? 1 : 5, s, true);
                Piece(span.From + end, span.To - end, SweepSteps(f, span.From + end, span.To - end), s, false);
                Piece(span.To - end, span.To, SameForm(f, 1) ? 1 : 5, s, true);
            }

            void Piece(float from, float to, int steps, float s, bool ends) => AddSweep(f.Deck, f, from, to, steps, s * side, 6, (along, c) =>
            {
                float top = Top(along);
                c[0] = new float2(GirderFlangeHalf, top);
                c[1] = new float2(GirderFlangeHalf, top - flange);
                c[2] = new float2(0.03f, top - flange);
                c[3] = new float2(0.03f, -depth + flange);
                c[4] = new float2(GirderFlangeHalf, -depth + flange);
                c[5] = new float2(GirderFlangeHalf, -depth);
            }, top: true, ends: ends);

            AddCrossBeams(f, side, depth, 3f);
            if (f.One >= 0) return;
            BeginLevelOfDetail(far: false);
            int stiffeners = math.max(3, (int)math.round(span.Length / 1.8f));
            for (int k = 1; k < stiffeners; k++)
            {
                float along = math.lerp(span.From, span.To, k / (float)stiffeners), top = Top(along) - flange;
                float3 p = f.Path.PositionAt(along), dir = f.Path.DirectionAt(along), right = Bezier3.RightOf(dir);
                foreach (float s in new[] { -1f, 1f })
                {
                    float3 web = p + right * (s * side), edge = web + right * (s * 0.24f);
                    AddQuadFacing(f.Deck, web + Up(top), edge + Up(top), edge + Up(-depth), web + Up(-depth), dir);
                    AddQuadFacing(f.Deck, web + Up(top), edge + Up(top), edge + Up(-depth), web + Up(-depth), -dir);
                }
            }

            EndLevelOfDetail();
        }

        /// <summary>How far from the road's middle a girder or truss beside the deck stands, by half its own thickness.</summary>
        static float SideOf(SpanFrame f, float half) => f.HalfWidth + half + 0.1f;

        /// <summary>Whether the span before (-1) or after (1) this one, touching it, is of the same design.</summary>
        static bool SameForm(SpanFrame f, int step)
        {
            int other = f.Index + step;
            return other >= f.First && other <= f.Last && f.Spans[other].Form == f.Span.Form && f.Spans[other].Type == f.Span.Type;
        }

        /// <summary>Beams from side to side under the slab, <paramref name="apart"/> metres apart, between girders <paramref name="side"/> metres from the middle. Far off, one block.</summary>
        void AddCrossBeams(SpanFrame f, float side, float depth, float apart)
        {
            if (depth <= f.Slab + 0.1f) return;
            float low = depth - 0.08f;
            BeginLevelOfDetail(far: true);
            AddDeckBox(f.Path, f.Span.From, f.Span.To, f.Span.From, f.Span.To, low, low, f.HalfWidth, f.Deck, f.Slab);
            EndLevelOfDetail();
            BeginLevelOfDetail(far: false);
            int beams = math.max(2, (int)math.round(f.Length / apart));
            for (int k = 0; k <= beams; k++)
            {
                float along = math.lerp(f.Span.From + 0.15f, f.Span.To - 0.15f, k / (float)beams);
                float3 p = f.Path.PositionAt(along) + Up(-(f.Slab + low) * 0.5f), right = Bezier3.RightOf(f.Path.DirectionAt(along)) * side;
                AddBar(f.Deck, p - right, p + right, 0.15f, (low - f.Slab) * 0.5f);
            }

            EndLevelOfDetail();
        }

        // ------------------------------------------------------------------ boxes

        /// <summary>
        /// One concrete box under a narrow deck, two or more side by side under a wide one (<see cref="BridgePiers.Boxes"/>),
        /// with the slab reaching out past its webs. <paramref name="lean"/>: how far its webs come in towards the foot, as a
        /// share of its depth. In pieces of <paramref name="piece"/> metres with their joints seen from near by; 0: cast in one.
        /// </summary>
        void AddBoxGirder(SpanFrame f, float lean, float piece)
        {
            float deepest = Deepest(f);
            if (deepest <= f.Slab + 0.1f) return;
            BridgeSpan span = f.Span;
            bool haunched = Haunched(f);
            int boxes = BridgePiers.Boxes(f.HalfWidth);
            float half = f.HalfWidth / boxes, foot = BridgePiers.BoxFoot * half;
            for (int n = 0; n < boxes; n++)
            {
                float across = (2f * n + 1f - boxes) * half;
                if (piece <= 0f || f.One >= 0)
                {
                    AddSweep(f.Deck, f, span.From, span.To, SweepSteps(f, span.From, span.To, haunched), across, 3, Outline(0f));
                    continue;
                }

                BeginLevelOfDetail(far: true);
                AddSweep(f.Deck, f, span.From, span.To, SweepSteps(f, span.From, span.To, haunched), across, 3, Outline(0f));
                EndLevelOfDetail();
                BeginLevelOfDetail(far: false);
                AddSweep(f.Deck, f, span.From, span.To, SweepSteps(f, span.From, span.To, haunched), across, 3, Outline(0.05f), ends: false);
                int pieces = math.max(2, (int)math.round(span.Length / piece));
                for (int k = 0; k < pieces; k++)
                {
                    float a = math.lerp(span.From, span.To, k / (float)pieces), b = math.lerp(span.From, span.To, (k + 1f) / pieces);
                    AddSweep(f.Deck, f, a + (k > 0 ? 0.025f : 0f), b - (k < pieces - 1 ? 0.025f : 0f), 1, across, 3, Outline(0f));
                }

                EndLevelOfDetail();
            }

            // The box a hand smaller all round for the bottom of its joints.
            HalfOutline Outline(float inside) => (along, c) =>
            {
                float under = math.max(f.Slab + 0.1f, haunched ? DepthNow(f, along) : deepest), wing = math.min(0.3f, 0.3f * (under - f.Slab));

                // The webs lean the same all along, so that a haunched box's foot is as wide as its piers only at its deepest.
                float bottom = foot + lean * (deepest - under), top = math.min(0.8f * half, foot + lean * (deepest - f.Slab - wing));
                c[0] = new float2(0.94f * half - inside, -f.Slab);
                c[1] = new float2(math.max(top, bottom) - inside, -f.Slab - wing + inside);
                c[2] = new float2(math.min(bottom, 0.8f * half) - inside, -under + inside);
            };
        }

        // ------------------------------------------------------------------ timber

        /// <summary>
        /// Rows of glued beams, deep and narrow, close together under a deck of planks, with a board along each edge
        /// (<see cref="BridgeForm.TimberBeam"/>); on short spans (<see cref="BridgeForm.TimberTrestle"/>) the ends of the
        /// cross planks as well.
        /// </summary>
        void AddTimberBeams(SpanFrame f)
        {
            BridgeSpan span = f.Span;
            float depth = Deepest(f), reach = BridgePiers.HeadShare * f.HalfWidth;
            int steps = SweepSteps(f, span.From, span.To, piece: 4f);
            AddTimberEdges(f, span.From, span.To, steps);
            if (f.One < 0)
            {
                BeginLevelOfDetail(far: false);
                int planks = math.max(2, (int)math.round(span.Length / 0.75f));
                for (int k = 0; k < planks; k++)
                {
                    float along = math.lerp(span.From, span.To, (k + 0.5f) / planks);
                    float3 p = f.Path.PositionAt(along) + Up(-f.Slab * 0.5f), right = Bezier3.RightOf(f.Path.DirectionAt(along));
                    foreach (float side in new[] { -1f, 1f }) AddBar(f.Deck, p + right * (side * f.HalfWidth), p + right * (side * (f.HalfWidth + 0.22f)), 0.1f, 0.08f);
                }

                EndLevelOfDetail();
            }

            if (depth <= f.Slab + 0.05f) return;
            BeginLevelOfDetail(far: true);
            AddDeckBox(f.Path, span.From, span.To, span.From, span.To, depth, depth, reach, f.Deck, math.min(f.Slab, depth - 0.11f));
            EndLevelOfDetail();
            BeginLevelOfDetail(far: false);
            int beams = math.max(3, (int)math.round(2f * reach / 1.1f) + 1);
            for (int n = 0; n < beams; n++)
            {
                AddSweep(f.Deck, f, span.From, span.To, steps, math.lerp(-1f, 1f, n / (float)(beams - 1)) * (reach - 0.12f), 2, (along, c) =>
                {
                    c[0] = new float2(0.12f, -f.Slab);
                    c[1] = new float2(0.12f, -depth);
                });
            }

            EndLevelOfDetail();
        }

        /// <summary>A board along each edge of a timber deck, over the side of its slab.</summary>
        void AddTimberEdges(SpanFrame f, float from, float to, int steps)
        {
            foreach (float side in new[] { -1f, 1f })
            {
                AddSweep(f.Deck, f, from, to, steps, side * (f.HalfWidth + 0.05f), 2, (along, c) =>
                {
                    c[0] = new float2(0.05f, AsphaltY + 0.08f);
                    c[1] = new float2(0.05f, -f.Slab - 0.02f);
                }, top: true);
            }
        }

        /// <summary>The edge of a timber deck: stout posts with a rail along their tops, one at knee height and one between.</summary>
        void AddTimberRail(BridgePath path, float across, float from, float to)
        {
            int posts = math.max(1, (int)math.round((to - from) / 2f));
            for (int rail = 0; rail < 3; rail++)
            {
                if (rail == 1) BeginLevelOfDetail(far: false);
                float middle = rail == 0 ? RailingHeight - 0.06f : rail == 1 ? RailingHeight * 0.35f : RailingHeight * 0.65f;
                float3 previous = At(from) + Up(middle);
                for (int k = 0; k < posts;)
                {
                    k = math.min(posts, k + 4);
                    float3 next = At(math.lerp(from, to, k / (float)posts)) + Up(middle);
                    AddBar(TimberSubMesh, previous, next, rail == 0 ? 0.09f : 0.05f, rail == 0 ? 0.06f : 0.09f);
                    previous = next;
                }
            }

            for (int k = 0; k <= posts; k++)
            {
                float3 p = At(math.lerp(from, to, k / (float)posts));
                AddBar(TimberSubMesh, p, p + Up(RailingHeight - 0.1f), 0.07f, 0.07f);
            }

            EndLevelOfDetail();

            float3 At(float along) => path.PositionAt(along) + Bezier3.RightOf(path.DirectionAt(along)) * across + Up(AsphaltY);
        }

        // ------------------------------------------------------------------ trestles

        /// <summary>
        /// Plate girders on braced steel towers (<see cref="BridgeForm.SteelTrestle"/>): a short span between the two bents of
        /// a tower (<see cref="BridgeRules.IsTowerSpan"/>) has the tower's braces along the road under it.
        /// </summary>
        void AddSteelTrestle(SpanFrame f)
        {
            AddPlateGirders(f);
            if (!BridgeRules.IsTowerSpan(f.Spans, f.Index)) return;
            BridgeSpan span = f.Span;
            float3 a = f.Path.PositionAt(span.From), b = f.Path.PositionAt(span.To);
            float underA = BentTop(f, f.Index), underB = BentTop(f, f.Index + 1);
            float groundA = MapSession.GroundHeight(a.x, a.z), groundB = MapSession.GroundHeight(b.x, b.z), highA = a.y - underA - groundA, highB = b.y - underB - groundB;
            if (math.min(highA, highB) < 2f) return;
            var shapeA = new PierShape();
            var shapeB = new PierShape();
            BridgePiers.Shape(BridgePierForm.SteelTower, new PierBrief(f.HalfWidth, highA, PierHalf(f.Rules), bent: true), shapeA);
            BridgePiers.Shape(BridgePierForm.SteelTower, new PierBrief(f.HalfWidth, highB, PierHalf(f.Rules), bent: true), shapeB);
            float3 rightA = Bezier3.RightOf(f.Path.DirectionAt(span.From)), rightB = Bezier3.RightOf(f.Path.DirectionAt(span.To));
            int storeys = math.max(1, (int)math.round(math.min(highA, highB) / 9f));
            float half = shapeA.Parts[0].TopHalf.X;
            foreach (int leg in new[] { 0, 1 })
            {
                PierPart legA = shapeA.Parts[leg], legB = shapeB.Parts[leg];
                float3 At(PierPart part, float3 p, float ground, float3 right, float share) =>
                    new float3(p.x, ground + math.lerp(part.Bottom.Y, part.Top.Y, share), p.z) + right * math.lerp(part.Bottom.X, part.Top.X, share);
                for (int k = 0; k < storeys; k++)
                {
                    float3 a0 = At(legA, a, groundA, rightA, k / (float)storeys), a1 = At(legA, a, groundA, rightA, (k + 1f) / storeys);
                    float3 b0 = At(legB, b, groundB, rightB, k / (float)storeys), b1 = At(legB, b, groundB, rightB, (k + 1f) / storeys);
                    AddBeam(f.Solid, a1, b1, 0.6f * half);
                    AddBeam(f.Solid, a0, b1, 0.5f * half);
                    AddBeam(f.Solid, b0, a1, 0.5f * half);
                }
            }
        }

        /// <summary>How far under the road the support before a span reaches: to the deeper of the two that meet there.</summary>
        static float BentTop(SpanFrame f, int index)
        {
            float before = index - 1 >= f.First ? f.DepthOverPier(f.Spans[index - 1]) : 0f, after = index <= f.Last ? f.DepthOverPier(f.Spans[index]) : 0f;
            return math.max(before, after);
        }
    }
}
