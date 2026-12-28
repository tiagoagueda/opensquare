using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Terrain;
using Unity.Mathematics;

namespace OpenSquare.Presentation.Roads
{
    /// <summary>
    /// Arches of every kind that need a drawing of their own (#1765): vaults of stone and brick, slender ribs, arches
    /// through and over the deck, and troughs that carry a canal. Their lines are <see cref="BridgeArchShape"/>'s, which
    /// clearance and height limits go by too.
    /// </summary>
    public sealed partial class RoadMeshBuilder
    {
        /// <summary>The water in a canal bridge's trough.</summary>
        public const int WaterSubMesh = 23;

        /// <summary>
        /// The drawing of an arch or a canal bridge that is not its family's first; false for any other design. One case for each
        /// <see cref="BridgeForm"/> whose <see cref="BridgeFormSpec.Drawn"/> is set.
        /// </summary>
        bool AddArchForm(SpanFrame f)
        {
            switch (f.Span.Form)
            {
                case BridgeForm.StoneArch:
                case BridgeForm.BrickArch:
                    AddVault(f);
                    return true;
                case BridgeForm.ConcreteDeckArch:
                case BridgeForm.SteelDeckArch:
                case BridgeForm.GlulamArch:
                    AddRibsUnder(f);
                    return true;
                case BridgeForm.HalfThroughArch:
                case BridgeForm.TiedArch:
                case BridgeForm.NetworkArch:
                    AddRibsOver(f);
                    return true;
                case BridgeForm.CanalBridgeConcrete:
                case BridgeForm.CanalBridgeSteel:
                    AddCanalTrough(f);
                    return true;
                default:
                    return false;
            }
        }

        // ------------------------------------------------------------------ vaults

        /// <summary>How far masonry stands out beside the deck it carries, and its string course and ring beside its walls, metres.</summary>
        const float MasonryOut = 0.1f, CourseOut = 0.14f, RingOut = 0.06f;

        /// <summary>
        /// A vault of stone or brick under the whole width of the road: its underside, the ring of its stones, the walls
        /// from it up to the road, and a string course under the parapet (<see cref="AddDeckEdges"/>).
        /// </summary>
        void AddVault(SpanFrame f)
        {
            BridgeSpan span = f.Span;
            float length = span.Length, rise = f.Rules.ArchRise(length, span.Form), depth = f.Rules.DepthAt(span.Type, length, span.Form);
            float half = length * 0.5f - BridgeArchShape.VaultPierHalf(span.Form, length), middle = (span.From + span.To) * 0.5f;
            float wall = f.HalfWidth + MasonryOut, ring = math.min(BridgeArchShape.RingDepth(span.Form, length), depth - 0.3f);
            bool round = rise > half * 0.6f;
            int steps = 2 * math.clamp((int)math.ceil(length / 4f), 5, 8);

            // Along the span and down from the road, at each joint of the underside; closer together where a round vault turns down.
            var across = new float[steps + 1];
            var under = new float[steps + 1];
            for (int k = 0; k <= steps; k++)
            {
                float t = 2f * k / steps - 1f;
                across[k] = half * (round ? math.sin(t * math.PI * 0.5f) : t);
                under[k] = depth + (k == 0 || k == steps ? rise : BridgeArchShape.VaultDrop(span.Form, length, rise, 2f * across[k] / length));
            }

            for (int k = 1; k <= steps; k++)
            {
                (float3 a, float3 ra) = At(across[k - 1]);
                (float3 b, float3 rb) = At(across[k]);
                float3 la = a - ra * wall + Up(-under[k - 1]), lb = b - rb * wall + Up(-under[k]);
                float3 qa = a + ra * wall + Up(-under[k - 1]), qb = b + rb * wall + Up(-under[k]);
                float3 normal = math.normalizesafe(math.cross(lb - la, ra), Up(-1f));
                AddQuadFacing(f.Deck, la, lb, qb, qa, normal.y > 0f ? -normal : normal);
                Wall(a, ra, b, rb, under[k - 1], under[k]);
            }

            // Over the piers the walls go down to where the vault springs; the pier goes on from there.
            foreach (float side in new[] { -1f, 1f })
            {
                (float3 a, float3 ra) = At(side * length * 0.5f);
                (float3 b, float3 rb) = At(side * half);
                Wall(a, ra, b, rb, depth + rise, depth + rise);
            }

            AddCourse(f, span.From, span.To, wall, -0.32f, AsphaltY + 0.02f);
            BeginLevelOfDetail(far: false);
            foreach (float side in new[] { -1f, 1f })
            {
                float3 inner0 = default, outer0 = default;
                for (int k = 0; k <= steps; k++)
                {
                    // The ring is as deep all round, square to the vault's line.
                    int p = math.max(0, k - 1), n = math.min(steps, k + 1);
                    float2 line = math.normalizesafe(new float2(across[n] - across[p], under[p] - under[n]), new float2(1f, 0f));
                    if (round && (k == 0 || k == steps)) line = new float2(0f, k == 0 ? 1f : -1f);
                    float2 back = new float2(-line.y, line.x) * ring;
                    (float3 a, float3 ra) = At(across[k]);
                    (float3 b, float3 rb) = At(across[k] + back.x);
                    float3 face = ra * side;
                    float3 inner = a + face * (wall + RingOut) + Up(-under[k]), outer = b + rb * (side * (wall + RingOut)) + Up(math.min(-0.3f, back.y - under[k]));
                    if (k > 0)
                    {
                        AddQuadFacing(f.Deck, inner0, inner, outer, outer0, face);
                        AddQuadFacing(f.Deck, inner0, inner, inner - face * RingOut, inner0 - face * RingOut, math.normalizesafe(inner0 + inner - outer0 - outer));
                        AddQuadFacing(f.Deck, outer0, outer, outer - face * RingOut, outer0 - face * RingOut, math.normalizesafe(outer0 + outer - inner0 - inner));
                    }

                    (inner0, outer0) = (inner, outer);
                }
            }

            EndLevelOfDetail();

            (float3 p, float3 right) At(float x)
            {
                float along = middle + x;
                return (f.Path.PositionAt(along), Bezier3.RightOf(f.Path.DirectionAt(along)));
            }

            void Wall(float3 a, float3 ra, float3 b, float3 rb, float downA, float downB)
            {
                foreach (float side in new[] { -1f, 1f })
                {
                    float3 wa = a + ra * (side * wall), wb = b + rb * (side * wall);
                    AddQuadFacing(f.Deck, wa + Up(AsphaltY), wb + Up(AsphaltY), wb + Up(-downB), wa + Up(-downA), ra * side);
                }
            }
        }

        /// <summary>The stone that dresses masonry, brick too: its courses and copings.</summary>
        static int Stone(SpanFrame f) => f.One >= 0 ? f.One : StoneSubMesh;

        /// <summary>A course of stones along both sides of a deck, standing out from its walls.</summary>
        void AddCourse(SpanFrame f, float from, float to, float wall, float bottom, float top)
        {
            int steps = math.max(1, (int)math.ceil((to - from) / 6f));
            foreach (float side in new[] { -1f, 1f })
            {
                float3 previous = default;
                for (int k = 0; k <= steps; k++)
                {
                    float along = math.lerp(from, to, k / (float)steps);
                    float3 p = f.Path.PositionAt(along) + Bezier3.RightOf(f.Path.DirectionAt(along)) * (side * (wall + (CourseOut - MasonryOut) * 0.5f)) + Up((bottom + top) * 0.5f);
                    if (k > 0) AddBar(Stone(f), previous, p, (CourseOut + MasonryOut) * 0.5f, (top - bottom) * 0.5f);
                    previous = p;
                }
            }
        }

        /// <summary>
        /// What vaults stand on: between two, a pier as wide as they are, wider towards its foot, with a course of stones
        /// where they spring and a cutwater to each side in a river; at the bank, an abutment.
        /// </summary>
        void AddVaultSupport(SpanFrame f, float along, bool end, bool bank, in BridgeSpan other)
        {
            float3 p = f.Path.PositionAt(along), dir = f.Path.DirectionAt(along), right = Bezier3.RightOf(dir);
            float ground = MapSession.GroundHeight(p.x, p.z), wall = f.HalfWidth + MasonryOut;
            int solid = IsVaultSpan(f.Span) || f.One >= 0 ? f.Solid : SubMeshOf(f.Rules.FormOf(other.Type, other.Form).PierMaterial);
            float half = math.max(PierHalfOf(f.Span), PierHalfOf(other)), springs = math.min(SpringsAt(f.Span), SpringsAt(other)), level = p.y - springs;
            if (bank)
            {
                float top = p.y - f.Slab;
                float3 c = p + dir * ((end ? 1f : -1f) * (1.5f - half) * 0.5f);
                if (top - ground >= 0.5f) AddBox(solid, new float3(c.x, 0f, c.z), dir * ((1.5f + half) * 0.5f), right * (wall - 0.02f), ground - 0.5f, top);
                return;
            }

            // Up inside the walls to the road, where the next span is no vault and leaves its end open.
            if (!IsVaultSpan(f.Span) || !IsVaultSpan(other)) AddBox(solid, new float3(p.x, 0f, p.z), dir * half, right * (wall - 0.02f), level, p.y - f.Slab);
            float height = level - ground;
            if (height < 0.3f) return;
            float wider = height * BridgeArchShape.PierBatter, foot = math.min(math.max(half, BridgeArchShape.PierFootMost), half + wider);
            AddFrustum(solid, new float3(p.x, ground - 0.5f, p.z), new float2(wall + math.min(1f, wider), foot), new float3(p.x, level, p.z), new float2(wall, half), right, dir);
            AddCutwaters(solid, p, dir, right, ground, foot, wall + math.min(1f, wider), level);
            if (height < 1.5f) return;
            BeginLevelOfDetail(far: false);
            AddBox(Stone(f), new float3(p.x, 0f, p.z), dir * (half + 0.12f), right * (wall + 0.12f), level - 0.35f, level);
            AddQuadUp(Stone(f), Corner(-1f, -1f), Corner(1f, -1f), Corner(1f, 1f), Corner(-1f, 1f));
            EndLevelOfDetail();

            float3 Corner(float a, float b) => new float3(p.x, level, p.z) + dir * (a * (half + 0.12f)) + right * (b * (wall + 0.12f));

            float PierHalfOf(in BridgeSpan s) => IsVaultSpan(s) ? BridgeArchShape.VaultPierHalf(s.Form, s.Length) : 0f;

            float SpringsAt(in BridgeSpan s) => IsVaultSpan(s) ? f.Rules.DepthAt(s.Type, s.Length, s.Form) + f.Rules.ArchRise(s.Length, s.Form) : float.MaxValue;
        }

        static bool IsVaultSpan(in BridgeSpan span) => span.Type == BridgeType.Arch && !span.Above && BridgeArchShape.IsVault(span.Form);

        /// <summary>The pointed ends of a masonry pier that stands in water, up to a metre over it.</summary>
        void AddCutwaters(int solid, float3 p, float3 dir, float3 right, float ground, float half, float wall, float level)
        {
            if (!MapSession.HasMap || !(MapSession.Current.WaterDepthAt(p.xz) > 0.3f)) return;
            float top = math.min(level - 0.4f, MapSession.Current.WaterSurfaceAt(p.xz) + 1f);
            if (top - ground < 0.5f) return;
            foreach (float side in new[] { -1f, 1f })
            {
                float3 root = new float3(p.x, 0f, p.z) + right * (side * (wall - 0.3f)), a = root - dir * half, b = root + dir * half, nose = root + right * (side * (half + 0.3f));
                foreach ((float3 from, float3 way) in new[] { (a, -dir), (b, dir) })
                {
                    AddQuadFacing(solid, from + Up(ground - 0.5f), nose + Up(ground - 0.5f), nose + Up(top), from + Up(top), math.normalizesafe(way + right * side));
                }

                AddTriangleUp(solid, a + Up(top), b + Up(top), nose + Up(top));
            }
        }

        // ------------------------------------------------------------------ ribs

        /// <summary>How deep an arch's rib is at <paramref name="v"/> along it (-1 to 1), square to its line: concrete, trusses and arches through the deck get deeper towards their springings.</summary>
        static float RibDepthAt(BridgeFormSpec spec, float span, float v)
        {
            float rib = spec.RibAt(span), w = math.abs(v);
            switch (spec.Form)
            {
                case BridgeForm.ConcreteDeckArch: return rib * (1f + 0.8f * w * w); // 1/72 of the span at the crown, 1/40 at the springings (Bixby Creek)
                case BridgeForm.SteelDeckArch when spec.TrussRibsAt(span): return rib * (1f + 0.5f * w * w);
                case BridgeForm.HalfThroughArch: // 3 m over the deck, up to 4.5 m under it (Dongping)
                    float crossing = math.sqrt(1f - spec.BelowShare);
                    return rib * (1f + 0.5f * math.saturate((w - crossing) / math.max(0.05f, 1f - crossing)));
                default: return rib;
            }
        }

        /// <summary>How tall a rib is upright at <paramref name="v"/>, where its line falls by <paramref name="fall"/> metres from the crown to each end.</summary>
        static float RibHeightAt(BridgeFormSpec spec, float span, float fall, float v)
        {
            float slope = 4f * fall * v / math.max(1f, span);
            return RibDepthAt(spec, span, v) * math.sqrt(1f + slope * slope);
        }

        /// <summary>An even number of straight pieces for an arch that falls so far, so that none lies more than 4 cm off its line, and the joints are raised by that much.</summary>
        static int ArchSteps(float fall, out float raised)
        {
            int steps = 2 * math.clamp((int)math.ceil(0.5f * math.sqrt(math.max(0f, fall) / 0.04f)), 4, 40);
            raised = fall / (steps * (float)steps);
            return steps;
        }

        /// <summary>A rib with upright sides from joint to joint, between its upper and lower line; closed at both ends.</summary>
        void AddRib(int subMesh, float3[] top, float3[] bottom, float3[] right, float half)
        {
            int last = top.Length - 1;
            for (int k = 1; k <= last; k++)
            {
                float3 a = right[k - 1] * half, b = right[k] * half;
                AddQuadFacing(subMesh, top[k - 1] - a, top[k] - b, bottom[k] - b, bottom[k - 1] - a, -right[k]);
                AddQuadFacing(subMesh, top[k - 1] + a, top[k] + b, bottom[k] + b, bottom[k - 1] + a, right[k]);
                float3 up = math.normalizesafe(math.cross(top[k] - top[k - 1], right[k]), Up(1f)), down = math.normalizesafe(math.cross(bottom[k] - bottom[k - 1], right[k]), Up(1f));
                AddQuadFacing(subMesh, top[k - 1] - a, top[k] - b, top[k] + b, top[k - 1] + a, up.y < 0f ? -up : up);
                AddQuadFacing(subMesh, bottom[k - 1] - a, bottom[k] - b, bottom[k] + b, bottom[k - 1] + a, down.y < 0f ? down : -down);
            }

            for (int e = 0; e <= last; e += last)
            {
                float3 a = right[e] * half;
                AddQuadFacing(subMesh, top[e] - a, top[e] + a, bottom[e] + a, bottom[e] - a, Bezier3.RightOf(right[e]) * (e == 0 ? 1f : -1f));
            }
        }

        /// <summary>
        /// Arches under the road, on columns that carry the deck from them: concrete ribs, or one broad one under a narrow
        /// deck, that run into the deck at the crown; steel boxes, or trusses over <see cref="BridgeFormSpec.TrussRibsFrom"/>,
        /// with braced bents; ribs of glued timber on steel shoes, with timber posts.
        /// </summary>
        void AddRibsUnder(SpanFrame f)
        {
            BridgeSpan span = f.Span;
            BridgeFormSpec spec = f.Spec;
            float length = span.Length, rise = spec.RiseAt(length), depth = spec.DepthAt(length), rib = spec.RibAt(length), hw = f.HalfWidth;
            bool concrete = spec.Form == BridgeForm.ConcreteDeckArch, timber = spec.Form == BridgeForm.GlulamArch, truss = spec.TrussRibsAt(length);
            int ribs = timber ? math.clamp((int)math.round(1.2f * hw / 2.5f) + 1, 2, 7) : concrete && hw <= 4f ? 1 : hw <= 10f ? 2 : hw <= 15f ? 3 : 4;
            float ribHalf = timber ? math.clamp(rib * 0.2f, 0.1f, 0.2f) : concrete ? ribs == 1 ? hw * 0.6f : math.clamp(rib * 0.75f, 0.35f, hw * 0.25f) : math.clamp(rib * 0.22f, 0.2f, 0.9f);
            float reach = ribs == 1 ? 0f : 0.6f * hw;
            AddDeckBeams(f, depth);

            // As many joints in the arch as panels between the columns, or a whole number of times that.
            float wanted = timber ? math.clamp(length / 9f, 3f, 6f) : concrete ? length / 9f : math.clamp(length / 16f, 6f, 24f);
            int panels = 2 * math.max(2, (int)math.round(length / (2f * wanted)));
            int steps = ArchSteps(rise, out _), each = math.max(1, (int)math.ceil(steps / (float)panels));
            if (truss) each = math.max(each, (int)math.round(length / panels / (0.9f * rib)));
            steps = panels * each;
            float raised = rise / (steps * (float)steps);

            var right = new float3[steps + 1];
            var road = new float3[steps + 1];
            var low = new float[steps + 1];
            var high = new float[steps + 1];
            for (int k = 0; k <= steps; k++)
            {
                float v = 2f * k / steps - 1f, along = math.lerp(span.From, span.To, k / (float)steps);
                road[k] = f.Path.PositionAt(along);
                right[k] = Bezier3.RightOf(f.Path.DirectionAt(along));
                low[k] = raised - depth - rib - rise * v * v;
                high[k] = math.min(-depth, low[k] + RibHeightAt(spec, length, rise, v));
                if (concrete && -depth - high[k] < 0.5f) high[k] = -depth; // the crown is one with the deck
            }

            float chord = math.clamp(length / 600f, 0.4f, 0.9f);
            var top = new float3[ribs][];
            var bottom = new float3[ribs][];
            for (int n = 0; n < ribs; n++)
            {
                (top[n], bottom[n]) = (new float3[steps + 1], new float3[steps + 1]);
                float across = ribs == 1 ? 0f : math.lerp(-reach, reach, n / (float)(ribs - 1));
                for (int k = 0; k <= steps; k++)
                {
                    float in0 = truss ? chord * RibHeightAt(spec, length, rise, 2f * k / steps - 1f) / RibDepthAt(spec, length, 2f * k / steps - 1f) : 0f;
                    top[n][k] = road[k] + right[k] * across + Up(high[k] - in0);
                    bottom[n][k] = road[k] + right[k] * across + Up(low[k] + in0);
                }

                if (truss) AddTrussSide(f.Deck, bottom[n], top[n], TrussPattern.Pratt, chord, chord * 0.55f);
                else AddRib(f.Deck, top[n], bottom[n], right, ribHalf);
            }

            float column = timber ? 0.15f : concrete ? math.clamp(length / 260f, 0.25f, 0.6f) : math.clamp(length / 900f, 0.18f, 0.5f);
            for (int p = 1; p < panels; p++)
            {
                int k = p * each;
                if (-depth - high[k] < 0.5f) continue;
                for (int n = 0; n < ribs; n++)
                {
                    float3 foot = top[n][k] - Up(0.1f), head = new float3(foot.x, road[k].y - depth, foot.z);
                    float wide = ribs == 1 ? ribHalf * 0.8f : column;
                    AddSolid(f.Deck, new float3(foot.x, 0f, foot.z), math.cross(right[k], Up(1f)) * column, right[k] * wide, foot.y, head.y);
                }
            }

            BeginLevelOfDetail(far: false);
            for (int p = 1; p < panels; p++)
            {
                int k = p * each;
                float room = -depth - high[k];
                if (room >= 1.2f && ribs > 1)
                {
                    // A beam under the deck over the columns' heads, out to its outer beams.
                    float cap = math.min(0.45f, room * 0.25f), out0 = math.max(reach + column, hw * BridgePiers.HeadShare);
                    AddBar(f.Deck, road[k] - right[k] * out0 + Up(cap - depth), road[k] + right[k] * out0 + Up(cap - depth), column, cap);
                }

                for (int n = 1; n < ribs; n++)
                {
                    float3 a = (top[n - 1][k] + bottom[n - 1][k]) * 0.5f, b = (top[n][k] + bottom[n][k]) * 0.5f;
                    if (concrete)
                    {
                        AddBar(f.Deck, a, b, column, math.min(0.5f, rib * 0.4f)); // a strut between the ribs
                        if (room > 14f) AddBar(f.Deck, Up(room * 0.5f) + top[n - 1][k], Up(room * 0.5f) + top[n][k], column * 0.8f, column * 0.8f);
                        continue;
                    }

                    float brace = math.max(0.06f, column * (timber ? 0.5f : 0.4f));
                    AddBeam(f.Deck, a, b, brace * 1.3f);
                    if (truss) AddBeam(f.Deck, bottom[n - 1][k], top[n][k], brace);
                    if (room > 3f)
                    {
                        // The bent is braced crosswise, in one or more tiers.
                        int tiers = math.clamp((int)math.round(room / math.max(4f, 2f * reach / (ribs - 1))), 1, 5);
                        for (int t = 0; t < tiers; t++)
                        {
                            float3 y0 = Up((room - 0.9f) * t / tiers), y1 = Up((room - 0.9f) * (t + 1) / tiers);
                            AddBeam(f.Deck, top[n - 1][k] + y0, top[n][k] + y1, brace);
                            AddBeam(f.Deck, top[n][k] + y0, top[n - 1][k] + y1, brace);
                            if (t > 0) AddBeam(f.Deck, top[n - 1][k] + y0, top[n][k] + y0, brace);
                        }
                    }
                }
            }

            // Against the wind: crosses between the ribs from one bent to the next.
            for (int p = 1; p <= panels && !concrete; p++)
            {
                int j = (p - 1) * each, k = p * each;
                for (int n = 1; n < ribs; n++)
                {
                    float brace = math.max(0.06f, column * 0.4f);
                    AddBeam(f.Deck, Mid(n - 1, j), Mid(n, k), brace);
                    AddBeam(f.Deck, Mid(n, j), Mid(n - 1, k), brace);
                }
            }

            if (timber)
            {
                // Steel shoes where the ribs spring, and a plate over the hinge at the crown.
                int steel = f.One >= 0 ? f.One : PaintedSteelSubMesh;
                for (int n = 0; n < ribs; n++)
                {
                    AddBeam(steel, Mid(n, 0), math.lerp(Mid(n, 0), Mid(n, 1), 0.35f), ribHalf + rib * 0.3f);
                    AddBeam(steel, Mid(n, steps), math.lerp(Mid(n, steps), Mid(n, steps - 1), 0.35f), ribHalf + rib * 0.3f);
                    if (steps % 2 == 0) AddBar(steel, math.lerp(Mid(n, steps / 2), Mid(n, steps / 2 - 1), 0.1f), math.lerp(Mid(n, steps / 2), Mid(n, steps / 2 + 1), 0.1f), ribHalf + 0.03f, rib * 0.3f);
                }
            }

            EndLevelOfDetail();

            float3 Mid(int n, int k) => (top[n][k] + bottom[n][k]) * 0.5f;
        }

        /// <summary>
        /// Two arches beside the road and over it. Tied: they end on the deck, whose edge beams hold them together, with
        /// upright hangers, or crossing ones (a network arch). Through the deck: they spring from blocks on the ground
        /// below it, carry it on columns near its ends and by hangers between. Beams and crosses join the two where they
        /// are high enough over the traffic.
        /// </summary>
        void AddRibsOver(SpanFrame f)
        {
            BridgeSpan span = f.Span;
            BridgeFormSpec spec = f.Spec;
            bool network = spec.Form == BridgeForm.NetworkArch, through = spec.Form == BridgeForm.HalfThroughArch;
            float length = span.Length, depth = spec.DepthAt(length), rib = spec.RibAt(length), crown = BridgeArchShape.Crown(spec, length) - rib;
            float ribHalf = through ? math.clamp(length / 500f, 0.35f, 0.9f) : math.clamp(length / (network ? 330f : 235f), 0.25f, 1.1f), side = f.HalfWidth + ribHalf + 0.15f;
            int panels = 2 * math.max(3, (int)math.round(length / (2f * math.clamp(length / 18f, 4f, 13f))));

            // How far under the road the arch's underside ends: at the tie, or on the ground, no deeper than it is checked at.
            float3 start = f.Path.PositionAt(span.From), finish = f.Path.PositionAt(span.To);
            float deepest = BridgeArchShape.Under(spec, length, true, 1f);
            float endFrom = through ? Springing(start) : depth - 0.2f, endTo = through ? Springing(finish) : depth - 0.2f;
            int steps = ArchSteps(crown + math.max(endFrom, endTo), out _), each = math.max(1, (int)math.ceil(steps / (float)panels));
            steps = panels * each;

            var right = new float3[steps + 1];
            var road = new float3[steps + 1];
            var low = new float[steps + 1];
            var high = new float[steps + 1];
            for (int k = 0; k <= steps; k++)
            {
                float along = math.lerp(span.From, span.To, k / (float)steps), v = 2f * k / steps - 1f;
                road[k] = f.Path.PositionAt(along);
                right[k] = Bezier3.RightOf(f.Path.DirectionAt(along));
                low[k] = LineAt(v);
                high[k] = low[k] + RibHeightAt(spec, length, crown + (v < 0f ? endFrom : endTo), v);
            }

            var top = new[] { new float3[steps + 1], new float3[steps + 1] };
            var bottom = new[] { new float3[steps + 1], new float3[steps + 1] };
            var tie = new[] { new float3[panels + 1], new float3[panels + 1] };
            float tieDeep = through ? 0.7f : network ? math.max(0.6f, length / 138f) : math.max(1f, length / 84f), tieHalf = through ? 0.3f : ribHalf * 0.9f;
            float tieTop = network || through ? -0.05f : tieDeep - depth;
            for (int n = 0; n < 2; n++)
            {
                for (int k = 0; k <= steps; k++)
                {
                    float3 at = road[k] + right[k] * (n == 0 ? -side : side);
                    top[n][k] = at + Up(high[k]);
                    bottom[n][k] = at + Up(low[k]);
                    if (k % each != 0) continue;
                    tie[n][k / each] = at + Up(tieTop - tieDeep * 0.5f);
                }

                AddRib(f.Deck, top[n], bottom[n], right, ribHalf);
                for (int p = 1; p <= panels; p++) AddBar(f.Deck, tie[n][p - 1], tie[n][p], tieHalf, tieDeep * 0.5f);
            }

            AddTrussFloor(f, tie[0], tie[1], math.max(f.Slab, depth - 0.1f), halves: false);
            float hanger = HangerHalf(length);
            if (network) AddNetworkHangers();
            else
            {
                for (int p = 1; p < panels; p++)
                {
                    int k = p * each;
                    for (int n = 0; n < 2; n++)
                    {
                        float3 deck = tie[n][p] + Up(tieDeep * 0.5f);
                        if (low[k] > tieTop + 0.8f) AddBeam(f.Cable, bottom[n][k], deck, hanger);
                        else if (high[k] < tieTop - tieDeep - 0.5f) AddBar(f.Deck, top[n][k] - Up(0.2f), deck - Up(tieDeep), math.max(0.25f, ribHalf * 0.5f), math.max(0.25f, ribHalf * 0.5f));
                    }
                }
            }

            // Against the wind, where the arches are high enough over the road: a beam at every second panel, crosses between.
            int every = network || panels > 12 ? 2 : 1, last = -1;
            float strut = math.max(0.15f, ribHalf * (network ? 0.35f : 0.5f));
            for (int p = 1; p < panels; p++)
            {
                int k = p * each;
                if (low[k] < BracingClearance || (p - panels / 2) % every != 0) continue;
                AddBar(f.Deck, Mid(0, k), Mid(1, k), strut, last < 0 || low[math.min(steps, k + every * each)] < BracingClearance ? rib * 0.35f : strut);
                if (last >= 0)
                {
                    BeginLevelOfDetail(far: false);
                    AddBeam(f.Deck, Mid(0, last), Mid(1, k), strut * 0.6f);
                    AddBeam(f.Deck, Mid(1, last), Mid(0, k), strut * 0.6f);
                    EndLevelOfDetail();
                }

                last = k;
            }

            if (!through) return;
            foreach (bool end in new[] { false, true })
            {
                // A block under each arch, from the ground to where it springs; a pillar over a deep valley.
                int k = end ? steps : 0;
                float3 inward = math.cross(right[k], Up(1f)) * (end ? -1f : 1f);
                inward = math.dot(inward, road[steps / 2] - road[k]) < 0f ? -inward : inward;
                float tall = high[k] - low[k];
                for (int n = 0; n < 2; n++)
                {
                    float3 c = road[k] + right[k] * (n == 0 ? -side : side) - inward * (tall * 0.35f);
                    float ground = MapSession.GroundHeight(c.x, c.z);
                    AddSolid(f.Solid, new float3(c.x, 0f, c.z), inward * (tall * 0.75f), right[k] * (ribHalf + 0.5f), ground - 0.5f, math.max(ground + 0.3f, road[k].y + high[k] + 0.2f));
                }
            }

            float Springing(float3 at) => math.clamp(at.y - MapSession.GroundHeight(at.x, at.z) - 0.3f, math.min(depth, deepest), deepest);

            float LineAt(float v) => crown - (crown + (v < 0f ? endFrom : endTo)) * v * v;

            float3 Mid(int n, int k) => (top[n][k] + bottom[n][k]) * 0.5f;

            // From points along each tie, one hanger leans forward and one back, so that each crosses several others. Far off, only a few.
            void AddNetworkHangers()
            {
                int points = 2 * math.clamp((int)math.round(length / 11f), 4, 20);
                foreach (bool far in new[] { false, true })
                {
                    BeginLevelOfDetail(far);
                    for (int j = 1; j < points; j += far ? 3 : 1)
                    {
                        float x = length * (j / (float)points - 0.5f);
                        for (int way = -1; way <= 1; way += 2)
                        {
                            // Up the hanger's line, leaning 62 degrees, until it meets the arch.
                            float lo = 0f, hi = crown;
                            for (int i = 0; i < 20; i++)
                            {
                                float y = (lo + hi) * 0.5f;
                                if (LineAt(math.clamp((x + way * y * 0.53f) / (length * 0.5f), -1f, 1f)) > y) lo = y;
                                else hi = y;
                            }

                            if (lo < 2f) continue;
                            for (int n = 0; n < 2; n++)
                            {
                                float offset = (n == 0 ? -side : side) + way * hanger * 1.2f;
                                AddBeam(f.Cable, On(x, offset, tieTop), On(x + way * lo * 0.53f, offset, lo + 0.05f), hanger);
                            }
                        }
                    }

                    EndLevelOfDetail();
                }
            }

            float3 On(float x, float across, float up)
            {
                float along = (span.From + span.To) * 0.5f + x;
                return f.Path.PositionAt(along) + Bezier3.RightOf(f.Path.DirectionAt(along)) * across + Up(up);
            }
        }

        // ------------------------------------------------------------------ canals

        /// <summary>
        /// How much of a canal bridge's depth, from the water's surface to its underside, is water (Magdeburg: 4.25 m of
        /// 8.15), and how high its walls stand over the water, as a canal's banks do (docs/MAPS.md), metres.
        /// </summary>
        const float TroughWater = 0.52f, TroughFreeboard = 0.5f;

        /// <summary>
        /// A trough that carries a canal, whose water lies at the path's height: walls and floor, a towpath along both
        /// sides with railings, and what carries it: concrete beams from side to side every 4.5 m between deep edges, or
        /// steel plate girders along it. The whole deck is drawn here, as no road lies on it.
        /// </summary>
        void AddCanalTrough(SpanFrame f)
        {
            BridgeSpan span = f.Span;
            bool steel = span.Form == BridgeForm.CanalBridgeSteel;
            float length = span.Length, depth = f.Rules.DepthAt(span.Type, length, span.Form), bed = depth * TroughWater;
            float path = math.clamp(f.HalfWidth * 0.25f, 0.8f, 2.5f), wall = steel ? 0.15f : 0.4f, water = f.HalfWidth - path - wall, floor = bed + (steel ? 0.2f : 0.45f);
            int concrete = f.One >= 0 ? f.One : ConcreteSubMesh, sheet = f.One >= 0 ? f.One : WaterSubMesh;
            int steps = math.max(1, (int)math.ceil(length / 8f));
            for (int k = 1; k <= steps; k++)
            {
                (float3 a, float3 ra) = At((k - 1) / (float)steps);
                (float3 b, float3 rb) = At(k / (float)steps);
                Face(sheet, -water, 0f, water, 0f, Up(1f));
                Face(f.Deck, -(water + wall), -floor, water + wall, -floor, Up(-1f));
                foreach (float side in new[] { -1f, 1f })
                {
                    float3 away = (ra + rb) * (0.5f * side);
                    Face(f.Deck, side * water, -bed, side * water, TroughFreeboard, -away);                              // the wall over and under the water
                    Face(concrete, side * water, TroughFreeboard, side * f.HalfWidth, TroughFreeboard, Up(1f));          // the towpath
                    Face(concrete, side * f.HalfWidth, TroughFreeboard, side * f.HalfWidth, TroughFreeboard - 0.3f, away);
                    Face(concrete, side * f.HalfWidth, TroughFreeboard - 0.3f, side * (water + wall), TroughFreeboard - 0.3f, Up(-1f));
                    Face(f.Deck, side * (water + wall), TroughFreeboard - 0.3f, side * (water + wall), -floor, away);
                }

                void Face(int subMesh, float x0, float y0, float x1, float y1, float3 normal) =>
                    AddQuadFacing(subMesh, a + ra * x0 + Up(y0), b + rb * x0 + Up(y0), b + rb * x1 + Up(y1), a + ra * x1 + Up(y1), normal);
            }

            // The two girders under its walls, as deep as the bridge; between them more of steel, or beams across of concrete.
            float outer = water + wall - 0.3f;
            int girders = steel ? 2 * math.max(1, (int)math.round(outer / 4f)) + 1 : 2;
            for (int n = 0; n < girders; n++)
            {
                float across = math.lerp(-outer, outer, n / (float)(girders - 1)), wide = steel ? 0.2f : 0.5f;
                if (n > 0 && n < girders - 1) BeginLevelOfDetail(far: false);
                Along(f.Deck, across, -(floor + depth) * 0.5f, wide, (depth - floor) * 0.5f);
                EndLevelOfDetail();
            }

            BeginLevelOfDetail(far: false);
            int beams = math.max(1, (int)math.round(length / 4.5f));
            for (int k = 0; k <= beams; k++)
            {
                (float3 p, float3 r) = At(k / (float)beams);
                float deep = floor + (depth - floor) * 0.7f;
                AddBar(f.Deck, p - r * outer + Up(-(floor + deep) * 0.5f), p + r * outer + Up(-(floor + deep) * 0.5f), steel ? 0.12f : 0.3f, (deep - floor) * 0.5f);
                foreach (float side in new[] { -1f, 1f })
                {
                    // Under the towpath, a bracket from the wall, and on steel its stiffener.
                    float3 at = p + r * (side * (water + wall)), out0 = p + r * (side * (f.HalfWidth - 0.15f));
                    AddBeam(f.Deck, at + Up(TroughFreeboard - 0.4f - math.min(path, bed * 0.6f)), out0 + Up(TroughFreeboard - 0.4f), steel ? 0.08f : 0.15f);
                    if (steel) AddBar(f.Deck, at + Up(TroughFreeboard - 0.3f), at + Up(-floor), 0.08f, 0.08f);
                }
            }

            EndLevelOfDetail();
            foreach (float side in new[] { -1f, 1f })
            {
                float across = side * (f.HalfWidth - 0.12f);
                int rail = f.One >= 0 ? f.One : PaintedSteelSubMesh;
                Along(rail, across, TroughFreeboard + RailingHeight, 0.04f, 0.04f);
                BeginLevelOfDetail(far: false);
                Along(rail, across, TroughFreeboard + RailingHeight * 0.5f, 0.025f, 0.025f);
                int posts = math.max(1, (int)math.round(length / EdgePosts));
                for (int k = 0; k <= posts; k++)
                {
                    (float3 p, float3 r) = At(k / (float)posts);
                    AddBar(rail, p + r * across + Up(TroughFreeboard), p + r * across + Up(TroughFreeboard + RailingHeight), 0.035f, 0.035f);
                }

                EndLevelOfDetail();
            }

            (float3 p, float3 right) At(float share)
            {
                float along = math.lerp(span.From, span.To, share);
                return (f.Path.PositionAt(along), Bezier3.RightOf(f.Path.DirectionAt(along)));
            }

            void Along(int subMesh, float across, float up, float halfSide, float halfUp)
            {
                float3 previous = default;
                for (int k = 0; k <= steps; k++)
                {
                    (float3 p, float3 r) = At(k / (float)steps);
                    float3 next = p + r * across + Up(up);
                    if (k > 0) AddBar(subMesh, previous, next, halfSide, halfUp);
                    previous = next;
                }
            }
        }
    }
}
