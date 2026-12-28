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
    /// What bridges are made of and dressed with (#1765): the materials of their designs, the beams under a viaduct's deck,
    /// the parapets, railings and walkway rails along its edges, and piers in every form (<see cref="BridgePiers"/>).
    /// </summary>
    public sealed partial class RoadMeshBuilder
    {
        /// <summary>A bridge's steel, painted or left to weather, its masonry and timber, and its cables. Concrete is the pavement's grey.</summary>
        public const int PaintedSteelSubMesh = 17, WeatheringSteelSubMesh = 18, StoneSubMesh = 19, BrickSubMesh = 20, TimberSubMesh = 21, CableSubMesh = 22;

        /// <summary>The submesh a bridge's material is drawn in.</summary>
        public static int SubMeshOf(BridgeMaterial material) => material switch
        {
            BridgeMaterial.PaintedSteel => PaintedSteelSubMesh,
            BridgeMaterial.WeatheringSteel => WeatheringSteelSubMesh,
            BridgeMaterial.Stone => StoneSubMesh,
            BridgeMaterial.Brick => BrickSubMesh,
            BridgeMaterial.Timber => TimberSubMesh,
            _ => PavementSubMesh,
        };

        /// <summary>Whether a submesh's tile stands on walls (stone, brick, boards) rather than lying along the road.</summary>
        static bool Upright(int subMesh) => subMesh >= StoneSubMesh && subMesh <= TimberSubMesh;

        /// <summary>
        /// How far under the road the next segment's deck goes: its whole depth, or only its slab where
        /// <see cref="AddBridges"/> draws the beams under it. Set back by <see cref="Clear"/>.
        /// </summary>
        public float DeckEdgeDepth = RoadEngineering.DeckDepth;

        /// <summary>The slab of a deck on beams, metres; the beams go from it down to the depth the deck is priced and checked at.</summary>
        public const float SlabDepth = 0.5f;

        /// <summary>Spans shorter than this are one slab, without beams, metres (concrete slabs: 4.6 to 18 m, WisDOT Bridge Manual, figure 5.2-1).</summary>
        public const float SlabSpan = 18f;

        /// <summary>About how far apart the beams under a deck stand, and half their width, metres.</summary>
        const float BeamSpacing = 2.6f, BeamHalf = 0.3f;

        // ------------------------------------------------------------------ beams

        /// <summary>
        /// What is under the slab of a span whose deck is <paramref name="depth"/> deep: beams along the road, or one slab
        /// where the span is short. Far off, one block.
        /// </summary>
        void AddDeckBeams(SpanFrame f, float depth)
        {
            if (depth <= f.Slab + 0.1f) return;
            BridgeSpan span = f.Span;
            float reach = BridgePiers.HeadShare * f.HalfWidth;
            if (span.Length < SlabSpan || f.One >= 0)
            {
                AddDeckBox(f.Path, span.From, span.To, span.From, span.To, depth, depth, reach, f.Deck, f.Slab);
                return;
            }

            BeginLevelOfDetail(far: true);
            AddDeckBox(f.Path, span.From, span.To, span.From, span.To, depth, depth, reach, f.Deck, f.Slab);
            EndLevelOfDetail();
            BeginLevelOfDetail(far: false);
            int beams = BridgeLineLayout.BeamCount(reach, BeamHalf, BeamSpacing), steps = math.max(1, (int)math.ceil(span.Length / 10f));
            for (int n = 0; n < beams; n++)
            {
                float across = math.lerp(-1f, 1f, n / (float)(beams - 1)) * (reach - BeamHalf);
                float3 previousP = default, previousR = default;
                for (int k = 0; k <= steps; k++)
                {
                    float along = math.lerp(span.From, span.To, k / (float)steps);
                    float3 p = f.Path.PositionAt(along), r = Bezier3.RightOf(f.Path.DirectionAt(along));
                    if (k > 0)
                    {
                        float3 l0 = previousP + previousR * (across - BeamHalf), l1 = p + r * (across - BeamHalf);
                        float3 r0 = previousP + previousR * (across + BeamHalf), r1 = p + r * (across + BeamHalf);
                        AddQuadFacing(f.Deck, l0 + Up(-f.Slab), l1 + Up(-f.Slab), l1 + Up(-depth), l0 + Up(-depth), -r);
                        AddQuadFacing(f.Deck, r0 + Up(-f.Slab), r1 + Up(-f.Slab), r1 + Up(-depth), r0 + Up(-depth), r);
                        AddQuadFacing(f.Deck, l0 + Up(-depth), l1 + Up(-depth), r1 + Up(-depth), r0 + Up(-depth), Up(-1f));
                    }

                    previousP = p;
                    previousR = r;
                }
            }

            EndLevelOfDetail();
        }

        // ------------------------------------------------------------------ edges

        /// <summary>Railings and parapets stand as high as the street lifts' footbridge railing, a railway's as its fences; a parapet's wall reaches so high under its rail, metres.</summary>
        const float RailingHeight = 1.1f, ParapetWall = 0.8f, WalkwayUpstand = 0.3f, EdgePosts = 2.5f, EdgeInset = 0.18f;

        /// <summary>
        /// The edges of the decks of a road's bridges, from <paramref name="from"/> to <paramref name="to"/> metres along
        /// <paramref name="path"/> (between its junctions): what <see cref="BridgeEdges"/> says for the strip next to each.
        /// Left out where a span is open (its leaf has them) and on a side where something else stands
        /// (<paramref name="left"/>, <paramref name="right"/> false: a noise wall, a second deck).
        /// </summary>
        public void AddDeckEdges(BridgePath path, IReadOnlyList<BridgeSpan> spans, CrossSection section, float from, float to, bool left = true, bool right = true)
        {
            if (spans == null || section == null || path.Points.Length < 2) return;
            bool onDeck = m_OnDeck;
            m_OnDeck = true;
            try
            {
                for (int i = 0; i < spans.Count; i++)
                {
                    if (OpenSpans.Contains(i) || !HasRailings(spans[i].Form) || (Stages is { } stages && !stages.Stands(i))) continue;
                    BridgeFormSpec design = BridgeRules.Current.FormOf(spans[i].Type, spans[i].Form);
                    if (design.HalfOf(section.HalfWidth) > section.HalfWidth) continue; // the deck goes on beside the way
                    bool timber = design.Material == BridgeMaterial.Timber;
                    AddDeckEdges(path, section, math.max(from, spans[i].From), math.min(to, spans[i].To), left, right, timber, IsVaultSpan(spans[i]) ? spans[i].Form : BridgeForm.Standard);
                }
            }
            finally
            {
                m_OnDeck = onDeck;
            }
        }

        void AddDeckEdges(BridgePath path, CrossSection section, float from, float to, bool left, bool right, bool timber = false, BridgeForm vault = BridgeForm.Standard)
        {
            if (to - from < 0.5f) return;
            if (left) AddDeckEdge(path, BridgeEdges.Of(section, right: false), -(section.HalfWidth - EdgeInset), from, to, timber, vault);
            if (right) AddDeckEdge(path, BridgeEdges.Of(section, right: true), section.HalfWidth - EdgeInset, from, to, timber, vault);
        }

        /// <summary>
        /// One edge of a deck, <paramref name="across"/> metres right of the road's middle; on a timber bridge posts and rails
        /// of timber, on a <paramref name="vault"/> of stone or brick a wall of it under a coping.
        /// </summary>
        void AddDeckEdge(BridgePath path, BridgeEdge edge, float across, float from, float to, bool timber = false, BridgeForm vault = BridgeForm.Standard)
        {
            if (edge == BridgeEdge.None) return;
            if (timber)
            {
                AddTimberRail(path, across, from, to);
                return;
            }

            int posts = math.max(1, (int)math.round((to - from) / EdgePosts));
            if (vault != BridgeForm.Standard)
            {
                Run(vault == BridgeForm.BrickArch ? BrickSubMesh : StoneSubMesh, (RailingHeight - 0.12f) * 0.5f, 0.17f, (RailingHeight - 0.12f) * 0.5f, 2);
                Run(StoneSubMesh, RailingHeight - 0.06f, 0.21f, 0.06f, 2);
                return;
            }

            float height = edge == BridgeEdge.Walkway ? OpenSquare.Core.Rail.ThirdRailLayout.FenceHeight : RailingHeight;
            float foot = edge == BridgeEdge.Parapet ? ParapetWall : edge == BridgeEdge.Walkway ? WalkwayUpstand : 0f;
            if (foot > 0f) Run(PavementSubMesh, foot * 0.5f, edge == BridgeEdge.Parapet ? 0.16f : 0.1f, foot * 0.5f, 4);
            BeginLevelOfDetail(far: true);
            if (edge != BridgeEdge.Parapet) Run(PaintedSteelSubMesh, height - 0.04f, 0.04f, 0.04f, 4);
            EndLevelOfDetail();
            BeginLevelOfDetail(far: false);
            Run(PaintedSteelSubMesh, height - 0.04f, 0.04f, 0.04f, 1);
            if (edge == BridgeEdge.Railing) Run(PaintedSteelSubMesh, height * 0.33f, 0.025f, 0.025f, 1);
            if (edge != BridgeEdge.Parapet) Run(PaintedSteelSubMesh, height * 0.66f, 0.025f, 0.025f, 1);
            for (int k = 0; k <= posts; k++)
            {
                float3 p = At(math.lerp(from, to, k / (float)posts));
                AddBar(PaintedSteelSubMesh, p + Up(foot), p + Up(height), 0.035f, 0.035f);
            }

            EndLevelOfDetail();

            float3 At(float along) => path.PositionAt(along) + Bezier3.RightOf(path.DirectionAt(along)) * across + Up(AsphaltY);

            // A bar along the edge, its middle this high over the road, in pieces of so many bays.
            void Run(int subMesh, float middle, float halfSide, float halfUp, int bays)
            {
                float3 previous = At(from) + Up(middle);
                for (int k = 0; k < posts;)
                {
                    k = math.min(posts, k + bays);
                    float3 next = At(math.lerp(from, to, k / (float)posts)) + Up(middle);
                    AddBar(subMesh, previous, next, halfSide, halfUp);
                    previous = next;
                }
            }
        }

        // ------------------------------------------------------------------ piers

        readonly PierShape m_PierShape = new PierShape();

        /// <summary>A pier of any form from the ground (or the bed) to <paramref name="depth"/> under the road, its feet a little in the ground.</summary>
        void AddPier(BridgePath path, float along, float depth, int subMesh, BridgePierForm form, in PierBrief brief)
        {
            float3 p = path.PositionAt(along);
            float ground = MapSession.GroundHeight(p.x, p.z), height = p.y - depth - ground;
            if (height < 0.5f) return;
            float3 dir = path.DirectionAt(along), right = Bezier3.RightOf(dir);
            BridgePiers.Shape(form, new PierBrief(brief.HalfWidth, height, brief.HalfAlong, brief.Clear, brief.Whole, brief.Bent), m_PierShape);
            float built = PierTop(0f, height); // as far as it is (#1765)
            if (built <= 0.01f) return;
            foreach (PierPart whole in m_PierShape.Parts)
            {
                if (whole.Bottom.Y > 0f && whole.Bottom.Y >= built) continue;
                PierPart part = whole.UpTo(built);
                float3 low = At(part.Bottom), high = At(part.Top);
                float2 lowHalf = new float2(part.BottomHalf.X, part.BottomHalf.Y);
                if (part.Bottom.Y <= 1e-3f)
                {
                    // Into the ground, on the leg's own line.
                    float lift = math.max(0.01f, high.y - low.y);
                    low += (low - high) * (0.5f / lift);
                }

                AddFrustum(subMesh, low, lowHalf, high, new float2(part.TopHalf.X, part.TopHalf.Y), right, dir);
            }

            if (m_PierShape.Braces.Count == 0) return;
            BeginLevelOfDetail(far: false);
            foreach (PierBrace brace in m_PierShape.Braces)
            {
                if (math.max(brace.A.Y, brace.B.Y) <= built + 0.01f) AddBeam(subMesh, At(brace.A), At(brace.B), brace.Half);
            }

            EndLevelOfDetail();

            float3 At(System.Numerics.Vector3 v) => new float3(p.x, ground + v.Y, p.z) + right * v.X + dir * v.Z;
        }

        /// <summary>A solid between two level rectangles, closed at both ends; <paramref name="across"/> and <paramref name="along"/> are the ways of their halves.</summary>
        void AddFrustum(int subMesh, float3 bottom, float2 bottomHalf, float3 top, float2 topHalf, float3 across, float3 along)
        {
            float3 Corner(float3 c, float2 half, int i) => c + across * (i == 0 || i == 3 ? -half.x : half.x) + along * (i < 2 ? -half.y : half.y);
            for (int i = 0; i < 4; i++)
            {
                int j = (i + 1) % 4;
                float3 a = Corner(bottom, bottomHalf, i), b = Corner(bottom, bottomHalf, j), c = Corner(top, topHalf, j), d = Corner(top, topHalf, i);
                float3 outward = i == 0 ? -along : i == 1 ? across : i == 2 ? along : -across;
                float3 normal = math.normalizesafe(math.cross(b - a, d - a), outward);
                AddQuadFacing(subMesh, a, b, c, d, math.dot(normal, outward) < 0f ? -normal : normal);
            }

            AddQuadFacing(subMesh, Corner(top, topHalf, 0), Corner(top, topHalf, 1), Corner(top, topHalf, 2), Corner(top, topHalf, 3), Up(1f));
            AddQuadFacing(subMesh, Corner(bottom, bottomHalf, 0), Corner(bottom, bottomHalf, 1), Corner(bottom, bottomHalf, 2), Corner(bottom, bottomHalf, 3), Up(-1f));
        }
    }
}
