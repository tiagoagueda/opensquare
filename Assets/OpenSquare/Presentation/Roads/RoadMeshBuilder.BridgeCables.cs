using System;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Terrain;
using OpenSquare.Simulation.Roads;
using Unity.Mathematics;

namespace OpenSquare.Presentation.Roads
{
    /// <summary>
    /// The cable bridges that are not their family's first design (#1765): low towers with flat stays that help a deep girder, one
    /// pylon, a row of pylons, a suspension bridge held by its own deck, a light footbridge, a hanging concrete band, and roads on
    /// pontoons. The bridges that open in a way of their own are in RoadMeshBuilder.BridgeMovables.cs.
    /// </summary>
    public sealed partial class RoadMeshBuilder
    {
        /// <summary>
        /// The drawing of a cable, hanging, floating or opening design that is not its family's first; false for any other
        /// design. One case for each <see cref="BridgeForm"/> whose <see cref="BridgeFormSpec.Drawn"/> is set.
        /// </summary>
        bool AddCableForm(SpanFrame f)
        {
            switch (f.Span.Form)
            {
                case BridgeForm.Extradosed:
                    AddExtradosed(f);
                    return true;
                case BridgeForm.OnePylon:
                    AddOnePylon(f);
                    return true;
                case BridgeForm.SeveralPylons:
                    AddSeveralPylons(f);
                    return true;
                case BridgeForm.SelfAnchored:
                    AddSelfAnchored(f);
                    return true;
                case BridgeForm.SuspensionFootbridge:
                    AddSuspensionFootbridge(f);
                    return true;
                case BridgeForm.StressRibbon:
                    AddStressRibbon(f);
                    return true;
                case BridgeForm.Floating:
                    AddDeckBox(f, 0.6f);
                    return true;
                default:
                    return AddMovableForm(f);
            }
        }

        /// <summary>A point beside or over the road: metres along it, right of its middle and over its surface.</summary>
        static float3 Beside(SpanFrame f, float along, float across, float up) =>
            f.Path.PositionAt(along) + Bezier3.RightOf(f.Path.DirectionAt(along)) * across + Up(up);

        /// <summary>A bar that follows the road, <paramref name="across"/> metres right of its middle, its own middle <paramref name="up"/> metres over the surface.</summary>
        void AddRun(SpanFrame f, int subMesh, float from, float to, float across, float up, float halfSide, float halfUp, float step = 8f)
        {
            if (to - from < 0.01f) return;
            int steps = math.max(1, (int)math.ceil((to - from) / step));
            float3 previous = Beside(f, from, across, up);
            for (int k = 1; k <= steps; k++)
            {
                float3 next = Beside(f, math.lerp(from, to, k / (float)steps), across, up);
                AddBar(subMesh, previous, next, halfSide, halfUp);
                previous = next;
            }
        }

        // ------------------------------------------------------------------ stays

        /// <summary>Stays that come down to the deck from over the road's middle are clear of its edges up to this high, metres (a lorry; a train under its wires is further in).</summary>
        const float StayClearance = 6f;

        /// <summary>A pylon whose legs meet in a mast over the road is at least this high over it; a lower one keeps two upright legs, metres.</summary>
        const float MastFrom = 28f;

        /// <summary>Where a pylon's legs meet, as a share of its height over the road.</summary>
        const float MastMeets = 0.62f;

        /// <summary>
        /// Where a stay from <paramref name="anchor"/> holds the deck: at its edge, or on a bracket so far beyond it that the stay
        /// passes beside what runs on the road.
        /// </summary>
        float3 StayFoot(SpanFrame f, float along, float side, float3 anchor)
        {
            float3 edge = DeckEdge(f, along, side), p = f.Path.PositionAt(along), right = Bezier3.RightOf(f.Path.DirectionAt(along));
            float height = math.max(1.6f * StayClearance, anchor.y - p.y), least = f.HalfWidth + 0.15f, share = StayClearance / height;
            float over = math.dot((anchor - p).xz, right.xz) * side, across = math.max(least, (least - over * share) / (1f - share));
            if (across < least + 0.2f) return edge;
            float3 foot = p + right * (side * across);
            BeginLevelOfDetail(far: false);
            AddBar(f.Deck, p + right * (side * f.HalfWidth * 0.8f) + Up(-0.35f), foot + Up(-0.35f), 0.2f, 0.3f);
            EndLevelOfDetail();
            return foot;
        }

        /// <summary>
        /// The stays from the tower at one end of a span: <paramref name="count"/> on each side, from <paramref name="near"/> to
        /// <paramref name="reach"/> metres out along the span, and as many behind it, closer together over a short side span, or to
        /// blocks in the ground where the bridge ends there. Where the span behind has stays of its own, none.
        /// </summary>
        void AddStays(SpanFrame f, bool end, Func<float, float, float3> anchor, int count, float near, float reach, float half, float offset)
        {
            float at = end ? f.Span.To : f.Span.From, toward = end ? -1f : 1f, height = f.TowerAt(end);
            float room = end ? f.StructureTo - at : at - f.StructureFrom, back = math.min(1f, room * 0.97f / reach);
            bool beyond = f.CablesBeyond(end), grounded = room < 1f;
            foreach (float side in new[] { -1f, 1f })
            {
                for (int s = 0; s < count; s++)
                {
                    float share = count > 1 ? s / (count - 1f) : 1f, away = math.lerp(near, reach, share);
                    float3 top = anchor(side, share);
                    AddBeam(f.Cable, top, StayFoot(f, at + toward * away, side, top), half);
                    if (beyond) continue;
                    AddBeam(f.Cable, top, grounded ? GroundBehind(f, end, height * (0.6f + 0.4f * share), side * offset) + Up(0.5f)
                        : StayFoot(f, at - toward * away * back, side, top), half);
                }

                if (!beyond && grounded) AddGroundAnchor(f, end, height * 0.8f, height * 0.25f, side * offset);
            }
        }

        /// <summary>Half the width of a leg of an extradosed bridge's tower: short and stout.</summary>
        static float StoutLegHalf(float height) => math.clamp(0.6f + 0.025f * height, 0.7f, 1.6f);

        /// <summary>
        /// A deep girder, deeper over its piers, helped by flat stays from low towers: they begin well away from the tower and end well short of
        /// the middle, and go as far over the spans beside it.
        /// </summary>
        void AddExtradosed(SpanFrame f)
        {
            AddDeckBox(f, 0.75f);
            float reach = 0.4f * f.Length, near = 0.16f * f.Length;
            int count = math.clamp((int)math.round((reach - near) / 5f) + 1, 3, 12);
            foreach (bool end in new[] { false, true })
            {
                float height = f.TowerAt(end), offset = f.HalfWidth + StoutLegHalf(height) + 0.25f, at = end ? f.Span.To : f.Span.From;
                AddStays(f, end, (side, share) => Beside(f, at, side * offset, height * math.lerp(0.5f, 0.93f, share)), count, near, reach, 1.4f * StayHalf(f.Length), offset);
            }
        }

        /// <summary>The deck held from one pylon at one of the span's ends, and the stays behind it.</summary>
        void AddOnePylon(SpanFrame f)
        {
            AddDeckBox(f, 0.75f);
            AddMastStays(f, f.Span.Above, 0.95f * f.Length);
        }

        /// <summary>A span of a row: held from the pylons at both ends, or a side span from the one it shares.</summary>
        void AddSeveralPylons(SpanFrame f)
        {
            AddDeckBox(f, 0.75f);
            foreach (bool end in new[] { false, true })
            {
                if (!BridgeTowers.HeldFrom(f.Spans, f.Index, end)) continue;
                AddMastStays(f, end, BridgeTowers.IsSide(f.Span) ? 0.92f * f.Length : 0.475f * f.Length);
            }
        }

        /// <summary>The stays from a pylon whose legs meet in a mast, or from its two legs where it is low.</summary>
        void AddMastStays(SpanFrame f, bool end, float reach)
        {
            float height = f.TowerAt(end), at = end ? f.Span.To : f.Span.From, leg = TowerLegHalf(height), offset = TowerLegOffset(height, f.HalfWidth);
            bool mast = height >= MastFrom;
            AddStays(f, end, (side, share) => Beside(f, at, side * (mast ? leg * 0.8f : offset), height * math.lerp(mast ? 0.67f : 0.55f, 0.97f, share)),
                math.clamp((int)(reach / 12f), 3, 22), math.min(0.12f * reach, 12f), reach, StayHalf(f.Length), offset);
        }

        // ------------------------------------------------------------------ towers

        /// <summary>The tower at one end of a span in the form its design has, <paramref name="depth"/> metres of deck resting on it.</summary>
        void AddTowerOf(SpanFrame f, bool end, float along, float height, float depth)
        {
            int subMesh = TowerSubMesh(f, end);
            BridgeSpan owner = BridgeTowers.Stands(f.Span, end) ? f.Span : f.Spans[f.Index + (end ? 1 : -1)];
            switch (owner.Form)
            {
                case BridgeForm.Extradosed:
                    AddStoutTower(f, along, height, depth, subMesh);
                    break;
                case BridgeForm.OnePylon when height >= MastFrom:
                    AddMastTower(f, along, height, depth, four: false, subMesh);
                    break;
                case BridgeForm.SeveralPylons when height >= MastFrom:
                    AddMastTower(f, along, height, depth, four: true, subMesh);
                    break;
                case BridgeForm.SuspensionFootbridge:
                    AddFootTower(f, along, height, depth, subMesh);
                    break;
                default:
                    AddTower(f.Path, along, height, depth, f.HalfWidth, subMesh);
                    break;
            }
        }

        /// <summary>Two short stout legs beside the deck, free at their tops, and the beam between them that carries it.</summary>
        void AddStoutTower(SpanFrame f, float along, float height, float depth, int subMesh)
        {
            float3 p = f.Path.PositionAt(along), dir = f.Path.DirectionAt(along), right = Bezier3.RightOf(dir);
            float leg = StoutLegHalf(height), offset = f.HalfWidth + leg + 0.25f, ground = MapSession.GroundHeight(p.x, p.z), beam = 1f, built = PierTop(ground, p.y + height);
            foreach (float side in new[] { -1f, 1f })
            {
                float3 c = p + right * (side * offset);
                AddSolid(subMesh, new float3(c.x, 0f, c.z), dir * leg * 1.9f, right * leg, ground - 0.5f, built);
            }

            float y = p.y - depth - beam;
            if (y + beam < ground || y + beam > built) return;
            float3 at = new float3(p.x, y, p.z);
            AddBar(subMesh, at - right * (offset - leg), at + right * (offset - leg), leg * 1.5f, beam);
        }

        /// <summary>
        /// A pylon whose legs lean together over the road and meet in one mast: two legs, or four that stand apart along the road too. They
        /// are clear of the road up to <see cref="BracingClearance"/>; under the deck they stand on shafts with a beam between them.
        /// </summary>
        void AddMastTower(SpanFrame f, float along, float height, float depth, bool four, int subMesh)
        {
            float3 p = f.Path.PositionAt(along), dir = f.Path.DirectionAt(along), right = Bezier3.RightOf(dir);
            float leg = TowerLegHalf(height), meets = MastMeets * height, beam = math.max(0.8f, leg * 0.8f), foot = -depth - 2f * beam;
            float offset = (f.HalfWidth + leg + 0.3f) * (meets - foot) / (meets - BracingClearance), apart = four ? 0.12f * height : 0f;
            float ground = MapSession.GroundHeight(p.x, p.z), built = PierTop(ground, p.y + height);
            foreach (float side in new[] { -1f, 1f })
            {
                float3 shaft = p + right * (side * offset);
                AddSolid(subMesh, new float3(shaft.x, 0f, shaft.z), dir * (apart + leg * 1.5f), right * leg * 1.2f, ground - 0.5f, math.min(p.y + foot + 0.2f, built));
                foreach (float way in four ? new[] { -1f, 1f } : new[] { 0f })
                {
                    AddFrustumUpTo(built, subMesh, shaft + dir * (way * apart) + Up(foot), new float2(leg, leg * (four ? 1f : 1.5f)),
                        p + right * (side * leg * 0.6f) + dir * (way * leg * 0.7f) + Up(meets), new float2(leg * 0.6f, leg * (four ? 0.7f : 1.3f)), right, dir);
                }
            }

            AddFrustumUpTo(built, subMesh, p + Up(meets - 1.5f * leg), new float2(leg * 1.25f, leg * 1.5f), p + Up(height), new float2(leg * 0.8f, leg * 1.1f), right, dir);
            float3 under = p + Up(-depth - beam);
            if (under.y + beam > ground && under.y + beam <= built) AddBar(subMesh, under - right * offset, under + right * offset, leg * 1.2f, beam);
        }

        /// <summary>A tower of a light footbridge: two slim steel posts with a beam under the deck and one over the heads, on a plain pier where the ground is far below.</summary>
        void AddFootTower(SpanFrame f, float along, float height, float depth, int subMesh)
        {
            float3 p = f.Path.PositionAt(along), dir = f.Path.DirectionAt(along), right = Bezier3.RightOf(dir);
            float leg = FootLegHalf(height), offset = f.HalfWidth + leg + 0.1f, ground = MapSession.GroundHeight(p.x, p.z), foot = p.y - depth - 0.6f;
            float built = PierTop(ground, p.y + height);
            if (foot - ground > 0.5f) AddSolid(f.Solid, new float3(p.x, 0f, p.z), dir * 0.7f, right * (offset + 0.35f), ground - 0.5f, math.min(foot, built));
            else foot = ground - 0.5f;
            foreach (float side in new[] { -1f, 1f })
            {
                float3 c = p + right * (side * offset);
                AddSolid(subMesh, new float3(c.x, 0f, c.z), dir * leg * 1.4f, right * leg, foot, built);
            }

            Beam(-depth - 0.25f, 0.22f);
            if (height > FootHeadroom + 0.4f) Beam(height - 0.35f, 0.15f);
            if (height > 9f) Beam(math.max(FootHeadroom + 0.2f, height * 0.5f), 0.12f);

            void Beam(float up, float half)
            {
                if (p.y + up > ground && p.y + up + half <= built) AddBar(subMesh, p - right * offset + Up(up), p + right * offset + Up(up), leg, half);
            }
        }

        static float FootLegHalf(float height) => math.clamp(0.09f + 0.007f * height, 0.12f, 0.25f);

        /// <summary>Beams over a path stand at least this high over it, metres.</summary>
        const float FootHeadroom = 3f;

        // ------------------------------------------------------------------ hung from cables

        /// <summary>
        /// A suspension bridge whose cables end on its own deck: a girder along each edge that they press together, from where one cable is held
        /// to where the other is, and no anchorages. Where the bridge ends at a tower there is no deck to hold them, and blocks in the ground do.
        /// </summary>
        void AddSelfAnchored(SpanFrame f)
        {
            AddDeckBox(f, 0.8f);
            float edge = f.HalfWidth + 0.15f, sag = math.min(f.Rules.CableSag(f.Length, f.Span.Form), math.min(f.TowerAt(false), f.TowerAt(true)) - 1.5f);
            AddMainCables(f, sag, MainCableHalf(f.Length, f.HalfWidth), 10f);
            foreach (float side in new[] { -1f, 1f }) AddEdgeGirder(f, f.Span.From, f.Span.To, side * edge, f.Rules.DepthAt(f.Span.Type, f.Length, f.Span.Form));
            foreach (bool end in new[] { false, true })
            {
                if (f.CablesBeyond(end)) continue;
                float at = end ? f.Span.To : f.Span.From, held = AnchorAt(f, end, out _);
                if (math.abs(held - at) < 1f) continue;
                BridgeSpan next = f.Spans[f.Index + (end ? 1 : -1)];
                float depth = math.min(f.Rules.DepthAt(f.Span.Type, f.Length, f.Span.Form), math.max(f.Slab + 0.3f, f.Rules.DepthAt(next.Type, next.Length, next.Form)));
                foreach (float side in new[] { -1f, 1f }) AddEdgeGirder(f, math.min(at, held), math.max(at, held), side * edge, depth);
                AddDeckAnchor(f, held);
            }
        }

        void AddEdgeGirder(SpanFrame f, float from, float to, float across, float depth) => AddRun(f, f.Deck, from, to, across, -0.5f * depth - 0.02f, 0.35f, 0.5f * depth - 0.02f);

        /// <summary>The main cables over a span's two towers with their hangers every <paramref name="spacing"/> metres, and down behind each tower.</summary>
        void AddMainCables(SpanFrame f, float sag, float half, float spacing)
        {
            int steps = math.max(8, (int)math.ceil(f.Length / spacing));
            foreach (float side in new[] { -1f, 1f })
            {
                float3 top0 = TowerTop(f, false, side), top1 = TowerTop(f, true, side);
                AddMainCable(f, top0, top1, f.Span.From, f.Span.To, sag, steps, side, half);
                foreach (bool end in new[] { false, true })
                {
                    if (!f.CablesBeyond(end)) AddSideCable(f, end, end ? top1 : top0, sag, side, half);
                }
            }
        }

        /// <summary>
        /// A light deck between two slim towers, hung from two thin cables by hangers close together. Behind each tower the cable comes
        /// straight down, to a small block in the ground beside the path, or to the deck's edge where the ground is far below.
        /// </summary>
        void AddSuspensionFootbridge(SpanFrame f)
        {
            float length = f.Length, half = math.clamp(0.02f + length / 4000f, 0.03f, 0.06f), hanger = 0.016f;
            float sag = math.min(f.Rules.CableSag(length, f.Span.Form), math.min(f.TowerAt(false), f.TowerAt(true)) - 0.5f);
            int coarse = math.max(8, (int)math.ceil(length / 6f)), hangers = math.max(8, (int)math.round(length / 2.4f));
            foreach (float side in new[] { -1f, 1f })
            {
                float3 previous = Cable(0f);
                for (int k = 1; k <= coarse; k++)
                {
                    float3 next = Cable(k / (float)coarse);
                    AddBeam(f.Cable, previous, next, half);
                    previous = next;
                }

                BeginLevelOfDetail(far: false);
                for (int k = 1; k < hangers; k++)
                {
                    float u = k / (float)hangers;
                    AddBeam(f.Cable, Cable(u), DeckEdge(f, math.lerp(f.Span.From, f.Span.To, u), side) + Up(-0.1f), hanger);
                }

                EndLevelOfDetail();
                foreach (bool end in new[] { false, true })
                {
                    if (f.CablesBeyond(end)) continue;
                    float height = f.TowerAt(end), at = end ? f.Span.To : f.Span.From, offset = side * FootCableOffset(f, height);
                    float3 top = Cable(end ? 1f : 0f), ground = GroundBehind(f, end, 1.8f * height, offset);
                    float room = end ? f.StructureTo - at : at - f.StructureFrom;
                    float3 deck = f.Path.PositionAt(at);
                    if (room >= 1f && deck.y - ground.y > height)
                    {
                        float held = at + (end ? 1f : -1f) * math.min(room * 0.95f, 1.8f * height);
                        float3 hold = Beside(f, held, offset, -0.2f);
                        AddBeam(f.Cable, top, hold, half);
                        AddBar(f.Deck, Beside(f, held, side * f.HalfWidth * 0.8f, -0.3f), hold + Up(-0.1f), 0.15f, 0.15f);
                        continue;
                    }

                    AddBeam(f.Cable, top, ground + Up(0.5f), half);
                    float3 dir = f.Path.DirectionAt(at);
                    AddSolid(f.Solid, new float3(ground.x, 0f, ground.z), dir * 1.1f, Bezier3.RightOf(dir) * 0.6f, ground.y - 0.5f, ground.y + 0.7f);
                }

                float3 Cable(float u)
                {
                    float v = 2f * u - 1f, along = math.lerp(f.Span.From, f.Span.To, u);
                    float across = math.lerp(f.HalfWidth + 0.15f, FootCableOffset(f, f.TowerAt(u > 0.5f)), v * v);
                    return Beside(f, along, side * across, math.lerp(f.TowerAt(false), f.TowerAt(true), u) - sag * (1f - v * v));
                }
            }
        }

        static float FootCableOffset(SpanFrame f, float height) => f.HalfWidth + FootLegHalf(height) + 0.1f;

        /// <summary>
        /// A thin concrete band: the road's own slab, which hangs with the path it is drawn along (<see cref="BridgePath.Hanging"/>). Here the
        /// saddles it leaves its supports on, and heavy blocks behind its ends, which its pull goes into.
        /// </summary>
        void AddStressRibbon(SpanFrame f)
        {
            float slab = math.min(f.Slab, f.Rules.DepthAt(f.Span.Type, f.Length, f.Span.Form)), saddle = math.min(f.Rules.PierMargin, 0.05f * f.Length);
            foreach (bool end in new[] { false, true })
            {
                float at = end ? f.Span.To : f.Span.From, toward = end ? -1f : 1f, half = f.HalfWidth * 0.92f;
                float3 dir = f.Path.DirectionAt(at), right = Bezier3.RightOf(dir) * half, p = f.Path.PositionAt(at), q = f.Path.PositionAt(at + toward * saddle);
                float3 a = p + Up(-slab), b = q + Up(-slab), c = p + Up(-slab - 0.7f);
                AddQuadFacing(f.Solid, b - right, b + right, c + right, c - right, Up(-1f));
                foreach (float side in new[] { -1f, 1f })
                {
                    AddQuadFacing(f.Solid, a + right * side, b + right * side, c + right * side, c + right * side, right * side);
                }

                float ground = MapSession.GroundHeight(p.x, p.z);
                if ((end ? f.JoinedAfter : f.JoinedBefore) || ViaductRamps.Aloft(p.y, ground, f.Rules)) continue;
                float3 behind = p - dir * (toward * 3f);
                AddSolid(f.Solid, new float3(behind.x, 0f, behind.z), dir * 3f, Bezier3.RightOf(dir) * (f.HalfWidth + 0.3f), ground - 1f, p.y - 0.15f);
            }
        }

        // ------------------------------------------------------------------ on pontoons

        /// <summary>
        /// Takes the hulls that float on the sea, with their lines and posts, drawn as they lie at mean water: the caller moves its mesh with
        /// the tide (<c>TideClock.RiseNow</c>), while the deck and what stands on the shore stay (#1765). Cleared with this one. Null: they are
        /// drawn with the rest, and lie still.
        /// </summary>
        public RoadMeshBuilder OnTide;

        /// <summary>
        /// Where a hull on water at this level is drawn: in <see cref="OnTide"/> where that is the sea, with how far the tide lifts and lowers it
        /// (<paramref name="rise"/>, metres), else here.
        /// </summary>
        RoadMeshBuilder Floating(float water, out float rise)
        {
            rise = 0f;
            if (OnTide == null || !MapSession.HasMap || !MapSession.Current.Definition.IsTidal(water)) return this;
            rise = MapSession.Current.Definition.Tide.MaxRise;
            OnTide.m_OnDeck = true;
            OnTide.SurfaceBias = SurfaceBias;
            OnTide.ForkWarps.Clear();
            OnTide.ForkWarps.AddRange(ForkWarps);
            return OnTide;
        }

        /// <summary>
        /// The pontoon under a joint of a floating road, where the water there is deep enough for it: a hull across the road with pointed ends, columns
        /// up to the deck, and the lines that hold it to the bed. False where it stands on an ordinary pier.
        /// </summary>
        bool AddPontoon(SpanFrame f, bool end, float along, float depth)
        {
            bool joined = end ? f.JoinedAfter : f.JoinedBefore;
            BridgeSpan other = joined ? f.Spans[f.Index + (end ? 1 : -1)] : f.Span;
            float3 p = f.Path.PositionAt(along);
            if (!MapSession.HasMap || !BridgePontoon.Of(f.Span) && !BridgePontoon.Of(other)) return false;
            float deep = MapSession.Current.LowWaterDepthAt(p.xz);
            if (!BridgePontoon.Floats(f.Span, other, f.HalfWidth * 2f, deep)) return false;
            var size = new BridgePontoon(f.HalfWidth * 2f, math.min(f.Length, other.Length));
            float water = MapSession.Current.WaterSurfaceAt(p.xz), under = p.y - depth;
            RoadMeshBuilder sea = Floating(water, out float rise);
            float top = size.TopAt(water, under, rise);
            float3 dir = f.Path.DirectionAt(along), right = Bezier3.RightOf(dir);
            sea.AddHull(f.Solid, p, right, dir, size.Across * 0.5f, size.Along * 0.5f, water - size.Draught, top);
            if (under - top > 0.05f)
            {
                // They stand still with the deck, and reach down to the hull at the lowest tide too.
                float half = math.clamp(0.09f * size.Along, 0.5f, 1.3f);
                foreach (float side in new[] { -1f, 1f })
                {
                    float3 c = p + right * (side * f.HalfWidth * 0.42f);
                    AddSolid(f.Solid, new float3(c.x, 0f, c.z), dir * half, right * math.max(half, f.HalfWidth * 0.14f), top - 0.2f - rise, under);
                }
            }

            sea.BeginLevelOfDetail(far: false);
            foreach (float side in new[] { -1f, 1f })
            {
                foreach (float way in new[] { -1f, 1f })
                {
                    float3 from = p + right * (side * size.Across * 0.4f) + dir * (way * size.Along * 0.3f);
                    float3 to = from + right * (side * math.min(40f, deep)) + dir * (way * math.min(40f, deep));
                    from.y = water - 0.5f;
                    to.y = MapSession.GroundHeight(to.x, to.z);
                    if (to.y >= from.y) continue;
                    // They go up and down with the hull, so they go on into the bed as far as that is.
                    to += (to - from) * (rise / (from.y - to.y));
                    sea.AddBeam(f.Cable, from, to, 0.06f);
                }
            }

            sea.EndLevelOfDetail();
            return true;
        }

        /// <summary>An upright hull, pointed at both of its ends across the road, with a deck.</summary>
        void AddHull(int subMesh, float3 centre, float3 right, float3 dir, float halfAcross, float halfAlong, float bottom, float top)
        {
            var c = new float3(centre.x, 0f, centre.z);
            float point = math.min(halfAcross * 0.5f, halfAlong * 0.9f);
            var corners = new[]
            {
                right * halfAcross + dir * (halfAlong * 0.35f), right * (halfAcross - point) + dir * halfAlong, right * (point - halfAcross) + dir * halfAlong,
                right * -halfAcross + dir * (halfAlong * 0.35f), right * -halfAcross - dir * (halfAlong * 0.35f), right * (point - halfAcross) - dir * halfAlong,
                right * (halfAcross - point) - dir * halfAlong, right * halfAcross - dir * (halfAlong * 0.35f),
            };
            for (int i = 0; i < corners.Length; i++)
            {
                float3 a = c + corners[i], b = c + corners[(i + 1) % corners.Length];
                float3 outward = math.normalizesafe(math.cross(b - a, Up(1f)));
                if (math.dot(outward, corners[i] + corners[(i + 1) % corners.Length]) < 0f) outward = -outward;
                AddQuadFacing(subMesh, a + Up(bottom), b + Up(bottom), b + Up(top), a + Up(top), outward);
                AddTriangleUp(subMesh, c + Up(top), a + Up(top), b + Up(top));
            }
        }
    }
}
