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
    /// The spans that open in a way of their own (#1765, <see cref="MovableMotion"/>): what of them stands still, and each piece of the deck with
    /// what moves with it. A shut span is drawn with the road, piece by piece where each lies; while it opens the same pieces are meshes of
    /// their own (<see cref="AddMovablePiece"/>), which MovableBridgePresenter moves.
    /// </summary>
    public sealed partial class RoadMeshBuilder
    {
        /// <summary>A span's own frame in the world: from its start straight to its end, for what turns with it as one stiff piece.</summary>
        public readonly struct SpanAxes
        {
            public readonly float3 Origin, Right, Up, Along;

            public SpanAxes(BridgePath path, in BridgeSpan span)
            {
                Origin = path.PositionAt(span.From);
                float3 to = path.PositionAt(span.To) - Origin;
                Along = math.normalizesafe(to, path.DirectionAt(span.From));
                Right = math.normalizesafe(Bezier3.RightOf(Along), new float3(1f, 0f, 0f));
                Up = math.cross(Along, Right);
            }

            /// <summary>A point given right of the road, over it and along it.</summary>
            public float3 At(float x, float y, float z) => Origin + Right * x + Up * y + Along * z;
        }

        /// <summary>What <see cref="MovableMotion"/> needs to know of a span.</summary>
        public static MovableFrame FrameOf(BridgePath path, in BridgeSpan span, float halfWidth, BridgeRules rules)
        {
            var axes = new SpanAxes(path, span);
            float bow = math.dot(path.PositionAt((span.From + span.To) * 0.5f) - axes.Origin, axes.Right);
            return new MovableFrame(span.Form, span.Length, halfWidth, rules.DepthAt(span.Type, span.Length, span.Form), bow);
        }

        readonly List<(float From, float To)> m_Pieces = new List<(float From, float To)>();
        readonly List<(System.Numerics.Vector3 From, System.Numerics.Vector3 To)> m_MovingCables = new List<(System.Numerics.Vector3 From, System.Numerics.Vector3 To)>();

        /// <summary>Half the thickness of the cables of a folding bridge, metres.</summary>
        public const float MovingCableHalf = 0.035f;

        /// <summary>The drawing of a span that opens in a way of its own; false for any other design.</summary>
        bool AddMovableForm(SpanFrame f)
        {
            if (!MovableMotion.Has(f.Span.Form)) return false;
            MovableFrame frame = FrameOf(f.Path, f.Span, f.HalfWidth, f.Rules);
            var axes = new SpanAxes(f.Path, f.Span);
            AddMovableFixed(f, frame, axes);
            if (OpenSpans.Contains(f.Index)) return true; // its pieces are the presenter's now
            MovableMotion.Pieces(frame, m_Pieces);
            for (int i = 0; i < m_Pieces.Count; i++) AddMovablePart(f, frame, axes, i, m_Pieces[i].From, m_Pieces[i].To);
            foreach (float side in new[] { -1f, 1f })
            {
                MovableMotion.Cables(frame, 0f, side, m_MovingCables);
                foreach ((System.Numerics.Vector3 a, System.Numerics.Vector3 b) in m_MovingCables) AddBeam(f.Cable, axes.At(a.X, a.Y, a.Z), axes.At(b.X, b.Y, b.Z), MovingCableHalf);
            }

            return true;
        }

        /// <summary>
        /// One piece of a span that opens in a way of its own, as it lies shut: the road of <paramref name="section"/> along <paramref name="curve"/>,
        /// from <paramref name="from"/> to <paramref name="to"/> metres after the span's start, its edges, its ends, and what moves with it.
        /// </summary>
        public void AddMovablePiece(BridgePath path, in Bezier3 curve, CrossSection section, in BridgeSpan span, int piece, float from, float to)
        {
            BridgeRules rules = BridgeRules.Current;
            AddSegment(curve, math.max(0.1f, curve.Length()), section, deck: true, piers: false);
            m_OnDeck = true;
            try
            {
                var f = new SpanFrame
                {
                    Path = path, Spans = new[] { span }, HalfWidth = section.HalfWidth, Rules = rules, One = -1, Slab = DeckEdgeDepth, ViaductDepth = rules.DepthAt(BridgeType.Viaduct, 0f),
                };
                AddMovablePart(f, FrameOf(path, span, section.HalfWidth, rules), new SpanAxes(path, span), piece, from, to);
                if (HasRailings(span.Form))
                {
                    AddDeckEdges(path, section, span.From + from, span.From + to, left: section.NoiseWalls != NoiseWallSides.Left && section.NoiseWalls != NoiseWallSides.Both,
                        right: section.NoiseWalls != NoiseWallSides.Right && section.NoiseWalls != NoiseWallSides.Both);
                }

                AddSlabEnds(path, section.HalfWidth, span.From + from, span.From + to);
            }
            finally
            {
                m_OnDeck = false;
            }
        }

        /// <summary>Whether the usual railings stand along a design's edges; a curling bridge has its own, which curl with it.</summary>
        static bool HasRailings(BridgeForm form) => form != BridgeForm.Curling;

        /// <summary>The ends of a piece's slab, seen when it leaves its place.</summary>
        void AddSlabEnds(BridgePath path, float half, float from, float to)
        {
            foreach (float end in new[] { from, to })
            {
                float3 p = path.PositionAt(end), dir = path.DirectionAt(end), right = Bezier3.RightOf(dir) * half;
                AddQuadFacing(PavementSubMesh, p - right + Up(AsphaltY), p + right + Up(AsphaltY), p + right + Up(-DeckEdgeDepth), p - right + Up(-DeckEdgeDepth), end == from ? -dir : dir);
            }
        }

        // ------------------------------------------------------------------ what stands still

        void AddMovableFixed(SpanFrame f, in MovableFrame frame, in SpanAxes axes)
        {
            switch (f.Span.Form)
            {
                case BridgeForm.SingleBascule:
                    AddCounterweightChamber(f, frame);
                    break;
                case BridgeForm.RollingBascule:
                    AddRollingTracks(f, frame);
                    break;
                case BridgeForm.DoubleSwing:
                    AddPivotAt(f, f.Span.From + MovableMotion.Pivot(frame));
                    AddPivotAt(f, f.Span.To - MovableMotion.Pivot(frame));
                    break;
                case BridgeForm.Folding:
                    AddFoldingMasts(f, frame, axes);
                    break;
                case BridgeForm.FloatingDraw:
                    AddDrawPontoons(f, frame);
                    break;
            }
        }

        /// <summary>
        /// The hollow pier a single leaf turns in: walls round the room its counterweight goes down into, from the bed up to the deck, and the keeper's
        /// cabin beside the road.
        /// </summary>
        void AddCounterweightChamber(SpanFrame f, in MovableFrame frame)
        {
            float heel = MovableMotion.Heel(frame), front = heel + frame.Depth + 1.2f, middle = f.Span.From + front * 0.5f;
            float3 p = f.Path.PositionAt(middle), dir = f.Path.DirectionAt(middle), right = Bezier3.RightOf(dir);
            float ground = MapSession.GroundHeight(p.x, p.z), wide = f.HalfWidth * 0.96f, floor = p.y - heel - frame.Depth - 1.4f;
            if (floor > ground) AddSolid(f.Solid, new float3(p.x, 0f, p.z), dir * (front * 0.5f), right * wide, ground - 0.5f, floor);
            float from = math.max(ground, floor) - 0.5f;
            foreach (float side in new[] { -1f, 1f })
            {
                float3 c = p + right * (side * (wide - 0.3f));
                AddSolid(f.Solid, new float3(c.x, 0f, c.z), dir * (front * 0.5f), right * 0.3f, from, p.y - f.Slab - 0.02f);
            }

            float3 wall = p + dir * (front * 0.5f - 0.3f);
            AddSolid(f.Solid, new float3(wall.x, 0f, wall.z), dir * 0.3f, right * (wide - 0.6f), from, wall.y - frame.Depth - 0.15f);
            AddCabin(f, f.Span.From + heel * 0.5f, f.HalfWidth + 2f, ground);
        }

        /// <summary>The bridge keeper's cabin: a small house on a pillar beside the road, with windows all round under its roof.</summary>
        void AddCabin(SpanFrame f, float along, float across, float ground)
        {
            float3 dir = f.Path.DirectionAt(along), right = Bezier3.RightOf(dir), p = Beside(f, along, across, 0f);
            var at = new float3(p.x, 0f, p.z);
            AddSolid(f.Solid, at, dir * 0.9f, right * 0.9f, ground - 0.5f, p.y - 0.1f);
            AddSolid(f.Solid, at, dir * 1.7f, right * 1.6f, p.y - 0.3f, p.y + 1.1f);
            AddSolid(f.Cable, at, dir * 1.5f, right * 1.4f, p.y + 1.1f, p.y + 2.3f);
            AddSolid(f.Deck, at, dir * 2f, right * 1.9f, p.y + 2.3f, p.y + 2.55f);
            AddQuadFacing(f.Deck, p + dir * 2f + right * 1.9f + Up(2.3f), p + dir * 2f - right * 1.9f + Up(2.3f), p - dir * 2f - right * 1.9f + Up(2.3f), p - dir * 2f + right * 1.9f + Up(2.3f), Up(-1f));
        }

        /// <summary>Half the width of the heels of a rolling leaf and the tracks they roll on, and how far beside the road they are.</summary>
        const float HeelHalf = 0.35f;

        static float HeelOffset(in MovableFrame frame) => frame.HalfWidth + HeelHalf + 0.25f;

        /// <summary>The tracks a rolling leaf goes back on: a girder on each side of the road behind the span, on posts of its own.</summary>
        void AddRollingTracks(SpanFrame f, in MovableFrame frame)
        {
            float back = MovableMotion.Radius(frame) * math.radians(MovableMotion.LeafTurn) + 1f, from = math.max(0f, f.Span.From - back), to = f.Span.From + 0.8f;
            int posts = math.max(1, (int)math.round(back / 6f));
            foreach (float side in new[] { -1f, 1f })
            {
                float across = side * HeelOffset(frame);
                AddRun(f, f.Deck, from, to, across, -0.45f, HeelHalf + 0.1f, 0.45f, 4f);
                for (int k = 0; k <= posts; k++)
                {
                    float along = math.lerp(from + 0.5f, f.Span.From, k / (float)posts);
                    float3 p = Beside(f, along, across, -0.9f), dir = f.Path.DirectionAt(along);
                    float ground = MapSession.GroundHeight(p.x, p.z);
                    if (p.y - ground > 0.3f) AddSolid(f.Solid, new float3(p.x, 0f, p.z), dir * 0.5f, Bezier3.RightOf(dir) * 0.5f, ground - 0.5f, p.y);
                }
            }
        }

        /// <summary>The round pier under one arm of a double swing bridge.</summary>
        void AddPivotAt(SpanFrame f, float along)
        {
            float3 p = f.Path.PositionAt(along);
            float under = p.y - f.Rules.DepthAt(f.Span.Type, f.Length, f.Span.Form), ground = MapSession.GroundHeight(p.x, p.z);
            if (under - ground < 0.5f) return;
            float radius = math.max(2.5f, f.HalfWidth * 0.8f), ring = math.min(0.8f, (under - ground) * 0.25f);
            AddDrum(f.Solid, p, radius, ground - 0.5f, under - ring);
            AddDrum(f.Deck, p, radius * 0.8f, under - ring, under);
        }

        /// <summary>The two masts of a folding bridge, joined over the path, and the cables that hold them back.</summary>
        void AddFoldingMasts(SpanFrame f, in MovableFrame frame, in SpanAxes axes)
        {
            float height = MovableMotion.MastHeight(frame), offset = MovableMotion.MastOffset(frame), z = MovableMotion.MastAlong;
            const float half = 0.16f;
            foreach (float side in new[] { -1f, 1f })
            {
                AddFrustum(f.Deck, axes.At(side * offset, -frame.Depth - 0.4f, z), new float2(half, half * 1.5f), axes.At(side * offset, height + 0.2f, z), new float2(half * 0.7f, half), axes.Right, axes.Along);
                float behind = math.max(0f, f.Span.From + z - 0.7f * height);
                float3 hold = Beside(f, behind, side * offset, -0.25f);
                AddBeam(f.Cable, axes.At(side * offset, height, z), hold, MovingCableHalf);
                AddBar(f.Deck, Beside(f, behind, side * f.HalfWidth * 0.8f, -0.3f), hold + Up(-0.05f), 0.12f, 0.12f);
            }

            AddBar(f.Deck, axes.At(-offset, height - 0.2f, z), axes.At(offset, height - 0.2f, z), 0.1f, 0.14f);
            AddBar(f.Deck, axes.At(-offset, -frame.Depth - 0.25f, z), axes.At(offset, -frame.Depth - 0.25f, z), 0.2f, 0.2f);
        }

        /// <summary>How far beside the road the lifting ends of a floating bridge are held, and half a side pontoon's width.</summary>
        const float GuideOffset = 2.9f, SideHullHalf = 2f;

        /// <summary>
        /// Beside each lifting end of a floating bridge, a long pontoon on each side (the middle floats back between them), with the posts the end goes up along. In water
        /// too shallow for them the posts stand on the ground.
        /// </summary>
        void AddDrawPontoons(SpanFrame f, in MovableFrame frame)
        {
            float quarter = f.Length * 0.25f, clear = JointHalf(f, frame) + 1f;
            var size = new BridgePontoon(f.HalfWidth * 2f, f.Length);
            foreach (bool end in new[] { false, true })
            {
                float from = clear, to = quarter - 0.5f, middle = Along((from + to) * 0.5f);
                if (to - from < 4f) (from, to, middle) = (1.5f, quarter - 0.5f, Along(quarter * 0.5f));
                foreach (float side in new[] { -1f, 1f })
                {
                    float3 p = Beside(f, middle, side * (f.HalfWidth + GuideOffset + 0.6f), 0f), dir = f.Path.DirectionAt(middle), right = Bezier3.RightOf(dir);
                    bool floats = Afloat(p, size, out float water);
                    float rise = 0f;
                    RoadMeshBuilder sea = floats ? Floating(water, out rise) : this;
                    float top = floats ? size.TopAt(water, p.y - frame.Depth, rise) : 0f;
                    // Posts on a hull go down with it: at the lowest tide they still reach the deck that lies shut.
                    float over = math.max(MovableMotion.Drop(frame) + 0.8f, rise);
                    if (floats) sea.AddHull(f.Solid, p, dir, right, (to - from) * 0.5f, SideHullHalf, water - size.Draught, top);
                    foreach (float z in new[] { from + 1.5f, to - 1.5f })
                    {
                        float3 q = Beside(f, Along(z), side * (f.HalfWidth + GuideOffset), 0f);
                        sea.AddSolid(f.Deck, new float3(q.x, 0f, q.z), dir * 0.4f, right * 0.4f, floats ? top - 0.2f : MapSession.GroundHeight(q.x, q.z) - 0.5f, q.y + over);
                    }
                }

                float Along(float z) => end ? f.Span.To - z : f.Span.From + z;
            }
        }

        /// <summary>Whether a pontoon of this size floats at a place, and the water's surface there.</summary>
        static bool Afloat(float3 p, in BridgePontoon size, out float water)
        {
            water = MapSession.HasMap ? MapSession.Current.WaterSurfaceAt(p.xz) : 0f;
            return MapSession.HasMap && MapSession.Current.LowWaterDepthAt(p.xz) >= size.LeastDepth;
        }

        /// <summary>Half the length along the road of the pontoon or pier a floating draw span ends on.</summary>
        static float JointHalf(SpanFrame f, in MovableFrame frame) => math.max(BridgePiers.MovableHalf, new BridgePontoon(f.HalfWidth * 2f, f.Length).Along * 0.5f);

        // ------------------------------------------------------------------ what moves

        /// <summary>What of a piece of the deck is under, beside and over its road, as it lies shut; <paramref name="a"/> and <paramref name="b"/> in metres from the span's start.</summary>
        void AddMovablePart(SpanFrame f, in MovableFrame frame, in SpanAxes axes, int piece, float a, float b)
        {
            float depth = frame.Depth, start = f.Span.From, l = f.Length;
            switch (f.Span.Form)
            {
                case BridgeForm.SingleBascule when piece == 0:
                    break; // its counterweight hangs under it: the slab alone
                case BridgeForm.SingleBascule:
                    AddLeafGirders(f, start + a, start + b, depth, math.max(f.Slab + 0.25f, 0.55f * depth));
                    AddTail(f, axes, a, depth);
                    break;
                case BridgeForm.RollingBascule:
                    AddLeafGirders(f, start + a, start + b, depth, math.max(f.Slab + 0.25f, 0.7f * depth));
                    AddRollingLeaf(f, frame, axes);
                    break;
                case BridgeForm.DoubleSwing:
                    AddSwingArm(f, frame, piece);
                    break;
                case BridgeForm.Retractable:
                {
                    float shallow = math.max(f.Slab + 0.2f, 0.45f * depth), middle = 0.5f * l;
                    float Deep(float z) => math.lerp(depth, shallow, 1f - math.abs(z - middle) / middle);
                    AddLeafGirders(f, start + a, start + b, Deep(a), Deep(b));
                    break;
                }
                case BridgeForm.Folding:
                    AddLeafGirders(f, start + a, start + b, depth, depth);
                    AddPanelSides(f, axes, a, b, depth);
                    break;
                case BridgeForm.Curling:
                    AddCurlingPanel(f, axes, a, b);
                    break;
                case BridgeForm.Tilt:
                    AddTiltArch(f, frame, axes);
                    break;
                case BridgeForm.FloatingDraw:
                    AddFloatingPart(f, frame, piece, a, b);
                    break;
            }
        }

        /// <summary>
        /// The two girders under a leaf that opens, with beams from side to side between them: from the slab down to one depth at its start and another at its
        /// end. Far off, one block.
        /// </summary>
        void AddLeafGirders(SpanFrame f, float from, float to, float depthFrom, float depthTo)
        {
            if (to - from < 0.05f || math.max(depthFrom, depthTo) < f.Slab + 0.05f) return;
            int steps = math.max(1, (int)math.ceil((to - from) / 8f));
            float reach = f.HalfWidth * MovableBoxShare, girder = math.min(0.22f, reach * 0.3f);
            float Depth(float along) => math.max(f.Slab + 0.02f, math.lerp(depthFrom, depthTo, (along - from) / (to - from)));
            BeginLevelOfDetail(far: true);
            Trough(-reach, reach);
            EndLevelOfDetail();
            BeginLevelOfDetail(far: false);
            Trough(-reach, 2f * girder - reach);
            Trough(reach - 2f * girder, reach);
            int beams = math.max(1, (int)math.round((to - from) / 4f));
            for (int k = 0; k <= beams; k++)
            {
                float along = math.lerp(from + 0.2f, to - 0.2f, k / (float)beams), high = (Depth(along) - f.Slab) * 0.32f;
                AddBar(f.Deck, Beside(f, along, -reach, -f.Slab - high), Beside(f, along, reach, -f.Slab - high), 0.12f, high);
                if (k > 0 && f.HalfWidth > 3f)
                {
                    float before = math.lerp(from + 0.2f, to - 0.2f, (k - 1) / (float)beams);
                    AddBeam(f.Deck, Beside(f, before, k % 2 == 0 ? -reach : reach, -Depth(before) + 0.12f), Beside(f, along, k % 2 == 0 ? reach : -reach, -Depth(along) + 0.12f), 0.08f);
                }
            }

            EndLevelOfDetail();

            // The faces of one girder, or of the block, between two lines beside the road's middle.
            void Trough(float left, float right)
            {
                for (int k = 0; k <= steps; k++)
                {
                    float along = math.lerp(from, to, k / (float)steps), deep = Depth(along);
                    float3 dir = f.Path.DirectionAt(along), side = Bezier3.RightOf(dir);
                    float3 l0 = Beside(f, along, left, -f.Slab), r0 = Beside(f, along, right, -f.Slab), l1 = l0 + Up(f.Slab - deep), r1 = r0 + Up(f.Slab - deep);
                    if (k == 0 || k == steps) AddQuadFacing(f.Deck, l0, r0, r1, l1, k == 0 ? -dir : dir);
                    if (k == 0) continue;
                    float before = math.lerp(from, to, (k - 1) / (float)steps), was = Depth(before);
                    float3 pl0 = Beside(f, before, left, -f.Slab), pr0 = Beside(f, before, right, -f.Slab), pl1 = pl0 + Up(f.Slab - was), pr1 = pr0 + Up(f.Slab - was);
                    AddQuadFacing(f.Deck, pl0, l0, l1, pl1, -side);
                    AddQuadFacing(f.Deck, pr0, r0, r1, pr1, side);
                    AddQuadFacing(f.Deck, pl1, l1, r1, pr1, Up(-1f));
                }
            }
        }

        /// <summary>A block that turns with a piece: from one corner to the other in the span's own frame.</summary>
        void AddRigidBlock(int subMesh, in SpanAxes axes, float3 low, float3 high)
        {
            float3 half = (high - low) * 0.5f, m = (high + low) * 0.5f;
            AddQuadFacing(subMesh, axes.At(low.x, low.y, low.z), axes.At(low.x, high.y, low.z), axes.At(high.x, high.y, low.z), axes.At(high.x, low.y, low.z), -axes.Along);
            AddQuadFacing(subMesh, axes.At(low.x, low.y, high.z), axes.At(low.x, high.y, high.z), axes.At(high.x, high.y, high.z), axes.At(high.x, low.y, high.z), axes.Along);
            foreach (float side in new[] { -1f, 1f })
            {
                float x = m.x + side * half.x, y = m.y + side * half.y;
                AddQuadFacing(subMesh, axes.At(x, low.y, low.z), axes.At(x, high.y, low.z), axes.At(x, high.y, high.z), axes.At(x, low.y, high.z), axes.Right * side);
                AddQuadFacing(subMesh, axes.At(low.x, y, low.z), axes.At(high.x, y, low.z), axes.At(high.x, y, high.z), axes.At(low.x, y, high.z), axes.Up * side);
            }
        }

        /// <summary>The short end of a single leaf behind its hinge: two arms under the fixed deck, and the counterweight between them.</summary>
        void AddTail(SpanFrame f, in SpanAxes axes, float heel, float depth)
        {
            float reach = f.HalfWidth * MovableBoxShare, top = -f.Slab - 0.12f, back = 0.4f, block = math.max(1f, 0.35f * (heel - back));
            foreach (float side in new[] { -1f, 1f })
            {
                float x = side * (reach - 0.22f);
                AddRigidBlock(f.Deck, axes, new float3(x - 0.2f, -depth, back), new float3(x + 0.2f, top, heel + 0.1f));
            }

            AddRigidBlock(f.One >= 0 ? f.One : PavementSubMesh, axes, new float3(0.42f - reach, -depth - 0.6f, back), new float3(reach - 0.42f, top, back + block));
        }

        /// <summary>
        /// What a rolling leaf has beside and over its road: on each side a rounded heel that rolls on the track, a truss that comes down from it to the tip, and
        /// between the two, behind the heels and high over the road, the counterweight.
        /// </summary>
        void AddRollingLeaf(SpanFrame f, in MovableFrame frame, SpanAxes axes)
        {
            float r = MovableMotion.Radius(frame), l = f.Length, x = HeelOffset(frame), chord = 0.24f, web = 0.15f;
            (float cy, float cz, float ch, float ca) = MovableMotion.Counterweight(frame);
            float high = 1.3f * r, low = math.max(1.4f, 0.22f * r);
            int bays = 2 * math.max(2, (int)math.round(l / (2f * 0.55f * r)));
            float3[] previousTop = null;
            foreach (float side in new[] { -1f, 1f })
            {
                float s = side * x;
                var bottom = new float3[bays + 1];
                var top = new float3[bays + 1];
                for (int k = 0; k <= bays; k++)
                {
                    float u = k / (float)bays;
                    bottom[k] = axes.At(s, -0.35f, l * u);
                    top[k] = k == bays ? bottom[k] : axes.At(s, math.lerp(high, low, math.pow(u, 0.85f)), l * u);
                }

                AddTrussSide(f.Deck, bottom, top, TrussPattern.Warren, chord, web);

                // The rim, from just ahead of where it stands to where it stands when the leaf is up, and its spokes.
                const int parts = 9;
                float3 Rim(float degrees)
                {
                    math.sincos(math.radians(degrees), out float sin, out float cos);
                    return axes.At(s, r - (r - 0.3f) * cos, -(r - 0.3f) * sin);
                }

                float3 middle = axes.At(s, r, 0f);
                for (int k = 0; k < parts; k++) AddBar(f.Deck, Rim(math.lerp(-8f, 88f, k / (float)parts)), Rim(math.lerp(-8f, 88f, (k + 1f) / parts)), HeelHalf, 0.3f);
                foreach (float at in new[] { 0f, 30f, 60f, 88f }) AddBeam(f.Deck, middle, Rim(at), web);
                AddBeam(f.Deck, Rim(-8f), axes.At(s, r, 0.4f), web);

                // Up to the counterweight.
                float3 hold = axes.At(s, cy, cz);
                AddBeam(f.Deck, middle, hold, chord);
                AddBeam(f.Deck, top[0], hold, chord);
                AddBeam(f.Deck, Rim(88f), hold, chord);
                if (previousTop != null)
                {
                    BeginLevelOfDetail(far: false);
                    for (int k = 0; k < bays; k++)
                    {
                        if (math.dot(top[k] - axes.Origin, axes.Up) > BracingClearance) AddBeam(f.Deck, previousTop[k], top[k], web);
                    }

                    EndLevelOfDetail();
                }

                previousTop = top;
            }

            AddRigidBlock(f.One >= 0 ? f.One : PavementSubMesh, axes, new float3(-x - HeelHalf, cy - ch, cz - ca), new float3(x + HeelHalf, cy + ch, cz + ca));
        }

        /// <summary>
        /// One arm of a double swing bridge: the road between two trusses, highest over the pivot and lower towards the tip and the short end behind it. Where the trusses are
        /// high enough they are joined over the road.
        /// </summary>
        void AddSwingArm(SpanFrame f, in MovableFrame frame, int piece)
        {
            float l = f.Length, arm = 0.5f * l, pivot = MovableMotion.Pivot(frame), high = f.Spec.HeightAt(l), depth = frame.Depth;
            float chord = ChordHalfOf(l), web = chord * 0.6f, side = f.HalfWidth + chord + 0.1f, floor = math.max(f.Slab + 0.2f, depth - 0.3f);
            float At(float z) => piece == 0 ? f.Span.From + z : f.Span.To - z;
            AddDeckBox(f.Path, math.min(At(0f), At(arm)), math.max(At(0f), At(arm)), f.Span.From, f.Span.To, floor, floor, f.HalfWidth * MovableBoxShare, f.Deck, f.Slab);
            int rear = math.max(1, (int)math.round(pivot / math.max(3f, 0.45f * high))), fore = 2 * math.max(2, (int)math.round((arm - pivot) / math.max(6f, 0.7f * high))), bays = rear + fore;
            var bottom = new[] { new float3[bays + 1], new float3[bays + 1] };
            var top = new[] { new float3[bays + 1], new float3[bays + 1] };
            for (int k = 0; k <= bays; k++)
            {
                float z = k <= rear ? pivot * k / rear : math.lerp(pivot, arm, (k - rear) / (float)fore);
                float u = k <= rear ? 1f - k / (float)rear : (k - rear) / (float)fore;
                float over = k <= rear ? math.lerp(high, 0.45f * high, u) : math.lerp(high, 0.25f * high, 1f - (1f - u) * (1f - u));
                for (int n = 0; n < 2; n++)
                {
                    bottom[n][k] = Beside(f, At(z), n == 0 ? -side : side, chord - depth);
                    top[n][k] = Beside(f, At(z), n == 0 ? -side : side, math.max(1.2f, over) - chord);
                }
            }

            for (int n = 0; n < 2; n++) AddTrussSide(f.Deck, bottom[n], top[n], TrussPattern.Warren, chord, web);
            BeginLevelOfDetail(far: false);
            for (int k = 0; k <= bays; k++)
            {
                AddBeam(f.Deck, bottom[0][k], bottom[1][k], web);
                float road = f.Path.PositionAt(At(k <= rear ? pivot * k / rear : math.lerp(pivot, arm, (k - rear) / (float)fore))).y;
                bool braced = top[0][k].y - road > BracingClearance + web;
                if (!braced) continue;
                AddBar(f.Deck, top[0][k], top[1][k], web, k == rear ? chord : web);
                if (k < bays && top[0][k + 1].y - road > BracingClearance + web)
                {
                    AddBeam(f.Deck, top[0][k], top[1][k + 1], web * 0.7f);
                    AddBeam(f.Deck, top[1][k], top[0][k + 1], web * 0.7f);
                }
            }

            EndLevelOfDetail();
        }

        /// <summary>A folding panel's edge beams, and the hinges at its far end.</summary>
        void AddPanelSides(SpanFrame f, in SpanAxes axes, float a, float b, float depth)
        {
            foreach (float side in new[] { -1f, 1f })
            {
                float x = side * (f.HalfWidth + 0.08f);
                AddRigidBlock(f.Deck, axes, new float3(x - 0.08f, -depth, a + 0.08f), new float3(x + 0.08f, 0.12f, b - 0.08f));
                AddRigidBlock(f.Deck, axes, new float3(x - 0.14f, -0.22f, a - 0.16f), new float3(x + 0.14f, 0.16f, a + 0.16f));
            }
        }

        /// <summary>A panel of a curling bridge: on each side a triangle that is its railing too, whose tip comes to the middle of the ring when it is rolled up.</summary>
        void AddCurlingPanel(SpanFrame f, in SpanAxes axes, float a, float b)
        {
            float panel = b - a, middle = (a + b) * 0.5f, high = math.min(1.1f, 0.72f * panel), half = 0.045f;
            foreach (float side in new[] { -1f, 1f })
            {
                float x = side * (f.HalfWidth - 0.06f);
                float3 l = axes.At(x, 0.08f, a + 0.05f), r = axes.At(x, 0.08f, b - 0.05f), top = axes.At(x, high, middle);
                AddBeam(f.Deck, l, r, half * 1.5f);
                AddBeam(f.Deck, l, top, half);
                AddBeam(f.Deck, r, top, half);
                AddBeam(f.Deck, axes.At(x, 0.08f, middle), top, half * 0.7f);
                BeginLevelOfDetail(far: false);
                foreach (float share in new[] { 0.33f, 0.62f }) AddBeam(f.Deck, math.lerp(l, top, share), math.lerp(r, top, share), half * 0.5f);
                EndLevelOfDetail();
            }
        }

        /// <summary>
        /// The arch of a tilting bridge, which leans away from its bowed deck, the cables from it to the deck's inner edge, and the axle at each bank they
        /// turn on together.
        /// </summary>
        void AddTiltArch(SpanFrame f, in MovableFrame frame, in SpanAxes axes)
        {
            float l = f.Length, away = frame.Bow < 0f ? 1f : -1f, foot = f.HalfWidth + 0.7f;
            math.sincos(math.radians(MovableMotion.TiltArchLean), out float sin, out float cos);
            const int steps = 24;
            float3 previous = default;
            float Half(float u) => math.lerp(0.012f * l, 0.006f * l, 4f * u * (1f - u));
            for (int k = 0; k <= steps; k++)
            {
                float u = k / (float)steps, rise = MovableMotion.TiltArchShare * l * 4f * u * (1f - u);
                float3 p = axes.At(away * (foot + rise * sin), rise * cos, l * u);
                if (k > 0) AddBar(f.Deck, previous, p, Half(u), Half(u) * 0.8f);
                if (k > 1 && k < steps - 1) AddBeam(f.Cable, p, Beside(f, f.Span.From + l * u, away * f.HalfWidth, -0.1f), 0.03f);
                previous = p;
            }

            foreach (float z in new[] { 0.5f, l - 0.5f })
            {
                AddRigidBlock(f.Deck, axes, new float3(math.min(away * (foot + 0.6f), -away * f.HalfWidth * 0.8f), -f.Slab - 0.45f, z - 0.5f),
                    new float3(math.max(away * (foot + 0.6f), -away * f.HalfWidth * 0.8f), -f.Slab, z + 0.5f));
            }
        }

        /// <summary>
        /// A piece of a floating bridge that opens: an end that lifts, on beams out to its posts, or half of the middle, on columns on a hull that floats back with it.
        /// </summary>
        void AddFloatingPart(SpanFrame f, in MovableFrame frame, int piece, float a, float b)
        {
            float start = f.Span.From, depth = frame.Depth;
            AddLeafGirders(f, start + a, start + b, depth, depth);
            bool outer = piece == 0 || piece == 3;
            if (outer)
            {
                float clear = JointHalf(f, frame) + 1f, near = b - a - 0.5f - clear < 4f ? 3f : clear + 1.5f;
                foreach (float z in new[] { near, b - a - 2f })
                {
                    float along = piece == 0 ? start + a + z : start + b - z;
                    AddBar(f.Deck, Beside(f, along, -f.HalfWidth - GuideOffset + 0.4f, -f.Slab - 0.45f), Beside(f, along, f.HalfWidth + GuideOffset - 0.4f, -f.Slab - 0.45f), 0.35f, 0.4f);
                }

                return;
            }

            // It stops clear of the pontoon at the span's end when it has gone back.
            float inset = JointHalf(f, frame) + 1f, from = piece == 1 ? a + inset : a + 0.6f, to = piece == 1 ? b - 0.6f : b - inset;
            float middle = start + (from + to) * 0.5f;
            float3 p = f.Path.PositionAt(middle), dir = f.Path.DirectionAt(middle), right = Bezier3.RightOf(dir);
            var size = new BridgePontoon(f.HalfWidth * 2f, f.Length);
            if (to - from < 4f || !Afloat(p, size, out float water)) return;
            RoadMeshBuilder sea = Floating(water, out float rise);
            float top = size.TopAt(water, p.y - depth, rise), halfAcross = f.HalfWidth + 0.8f;
            var c = new float3(p.x, 0f, p.z);
            sea.AddSolid(f.Solid, c, dir * ((to - from) * 0.5f), right * halfAcross, water - size.Draught, top);
            int rows = math.max(2, (int)math.round((to - from) / 14f) + 1);
            if (p.y - depth - top < 0.1f) return;
            for (int k = 0; k < rows; k++)
            {
                float along = start + math.lerp(from + 1.5f, to - 1.5f, k / (rows - 1f));
                float3 q = Beside(f, along, 0f, 0f);
                AddSolid(f.Solid, new float3(q.x, 0f, q.z), dir * 0.4f, right * (f.HalfWidth * MovableBoxShare), top - 0.1f - rise, q.y - depth); // down to the hull at the lowest tide too
            }
        }
    }
}
