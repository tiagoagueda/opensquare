using System.Collections.Generic;
using OpenSquare.Core.Roads;
using Unity.Mathematics;

namespace OpenSquare.Presentation.Roads
{
    /// <summary>
    /// Roads leaving a node at a sharp angle drawn as a fork (#1125,
    /// <see cref="RoadForks"/>): each road of the fork is pushed sideways near
    /// the node (<see cref="ForkWarps"/>, applied to every point of its mesh), so
    /// the two run side by side until they part; the node's plate meets them as
    /// one wide arm (<see cref="RoadForkLayout"/>); the gore between them is
    /// painted with chevrons while it is narrow, a kerbed island where there is
    /// room (<see cref="AddForkGore"/>), or pavement where both roads have a
    /// pavement on that side. Where only the two roads meet, a hairpin, their
    /// ends are joined by a turning apron (<see cref="AddForkTip"/>).
    /// </summary>
    public sealed partial class RoadMeshBuilder
    {
        /// <summary>One end of a segment in a fork: the node, the arm's direction away from it, and how it is pushed.</summary>
        public struct ForkWarp
        {
            public float2 Node;
            public float2 Along;
            public RoadForks.Side Side;
        }

        /// <summary>The fork pushes of the segment being drawn (none, one per end in a fork); cleared by the caller.</summary>
        public readonly List<ForkWarp> ForkWarps = new List<ForkWarp>();

        /// <summary>A gore at least this wide is a kerbed island; narrower, it is painted, metres.</summary>
        public const float GoreIslandWidth = 2f;

        /// <summary>Chevrons across a painted gore, every this many metres.</summary>
        const float ChevronSpacing = 4f;

        /// <summary>A point of a forked segment, pushed sideways by its forks.</summary>
        float3 Warp(float3 p)
        {
            for (int i = 0; i < ForkWarps.Count; i++)
            {
                p = Pushed(ForkWarps[i], p);
            }

            return p;
        }

        /// <summary>A point pushed sideways by one fork, as a forked segment's mesh is.</summary>
        public static float3 Pushed(in ForkWarp w, float3 p)
        {
            float distance = math.dot(p.xz - w.Node, w.Along);
            float shift = RoadForks.Shift(w.Side, distance);
            if (shift > 0f)
            {
                p.x += w.Side.Push.X * shift;
                p.z += w.Side.Push.Y * shift;
            }

            return p;
        }

        /// <summary>
        /// The gore between the two roads of a fork, from the mouth out: the inner
        /// edge of the road on the right (<paramref name="rightEdge"/>) and of the
        /// one on the left, point for point. Raised throughout where both roads
        /// have a raised strip on that side (<paramref name="raised"/>); otherwise
        /// painted chevrons in the arms' surface (<paramref name="surfaceSubMesh"/>)
        /// until it is <see cref="GoreIslandWidth"/> wide, a kerbed island beyond.
        /// </summary>
        public void AddForkGore(IReadOnlyList<float3> rightEdge, IReadOnlyList<float3> leftEdge, bool raised, int surfaceSubMesh)
        {
            int n = math.min(rightEdge.Count, leftEdge.Count);
            if (n < 2)
            {
                return;
            }

            float sinceChevron = ChevronSpacing * 0.5f;
            bool wasIsland = false;
            for (int i = 1; i < n; i++)
            {
                float3 r0 = Flat(rightEdge[i - 1]), l0 = Flat(leftEdge[i - 1]), r1 = Flat(rightEdge[i]), l1 = Flat(leftEdge[i]);
                float3 towardsRight = r0 - l0, out0 = (r1 + l1) * 0.5f - (r0 + l0) * 0.5f;
                // Signed across the way out: where the two edges have crossed, the roads overlap and there is no gore
                // there, neither island nor paint (it lay grey over the lanes).
                float3 across = Bezier3.RightOf(math.normalizesafe(new float3(out0.x, 0f, out0.z), new float3(0f, 0f, 1f)));
                float width = math.dot((r1 - l1).xz, across.xz);
                if (width <= 0f || math.dot((r0 - l0).xz, across.xz) < 0f)
                {
                    wasIsland = false;
                    continue;
                }

                bool island = raised || width >= GoreIslandWidth;
                if (island)
                {
                    AddQuadUp(PavementSubMesh, r0 + Up(PavementY), l0 + Up(PavementY), l1 + Up(PavementY), r1 + Up(PavementY));
                    if (!raised)
                    {
                        // Kerbs facing each road, and the island's nose.
                        AddWall(r0, r1, towardsRight);
                        AddWall(l0, l1, -towardsRight);
                        if (!wasIsland) AddWall(r0, l0, -out0);
                    }

                    wasIsland = true;
                    continue;
                }

                AddQuadUp(surfaceSubMesh, r0 + Up(AsphaltY), l0 + Up(AsphaltY), l1 + Up(AsphaltY), r1 + Up(AsphaltY));
                AddMarkingLine(r0, r1);
                AddMarkingLine(l0, l1);
                sinceChevron += math.distance((r0 + l0).xz * 0.5f, (r1 + l1).xz * 0.5f);
                if (sinceChevron >= ChevronSpacing && width > 0.6f)
                {
                    // A chevron pointing back to the mouth: from each edge out to the middle further on.
                    sinceChevron = 0f;
                    float3 middle = (r1 + l1) * 0.5f;
                    AddMarkingLine(math.lerp(r0, r1, 0.2f), middle, MarkingHalfWidth * 2f);
                    AddMarkingLine(math.lerp(l0, l1, 0.2f), middle, MarkingHalfWidth * 2f);
                }
            }

            // Where the gore ends and the roads go their own ways, the island comes down to the ground.
            if (wasIsland || raised)
            {
                float3 r = Flat(rightEdge[n - 1]), l = Flat(leftEdge[n - 1]);
                AddWall(r, l, (r + l) * 0.5f - Flat(rightEdge[n - 2] + leftEdge[n - 2]) * 0.5f, 0f, PavementY);
            }
        }

        /// <summary>
        /// Where only the two roads of a fork meet (a hairpin): a turning apron
        /// across both, from the node out to the roads' ends,
        /// <paramref name="depth"/> metres along the line halving the fork
        /// (<paramref name="along"/>), the carriageway in the middle and the
        /// pavements beside it, edges as offsets to the right of that line.
        /// </summary>
        public void AddForkTip(float3 node, float3 along, float2 carriageway, float2 outer, float depth)
        {
            along.y = 0f;
            along = math.normalizesafe(along, new float3(0f, 0f, 1f));
            if (depth < 0.1f)
            {
                return;
            }

            PatternAlong(along);
            float3 right = Bezier3.RightOf(along), p0 = Flat(node), p1 = Flat(node) + along * depth;
            AddQuadUp(AsphaltSubMesh, p0 + right * carriageway.x + Up(AsphaltY), p0 + right * carriageway.y + Up(AsphaltY),
                p1 + right * carriageway.y + Up(AsphaltY), p1 + right * carriageway.x + Up(AsphaltY));
            AddWall(p0 + right * carriageway.x, p0 + right * carriageway.y, -along, 0f, AsphaltY);
            foreach (float2 side in new[] { new float2(outer.x, carriageway.x), new float2(carriageway.y, outer.y) })
            {
                if (side.y - side.x < 0.05f) continue;
                AddQuadUp(PavementSubMesh, p0 + right * side.x + Up(PavementY), p0 + right * side.y + Up(PavementY),
                    p1 + right * side.y + Up(PavementY), p1 + right * side.x + Up(PavementY));
                AddWall(p0 + right * side.x, p0 + right * side.y, -along, 0f, PavementY);
                bool inner = side.x == outer.x;
                float edge = inner ? side.y : side.x;
                AddWall(p0 + right * edge, p1 + right * edge, inner ? right : -right);
                AddWall(p0 + right * (inner ? side.x : side.y), p1 + right * (inner ? side.x : side.y), inner ? -right : right, 0f, PavementY);
            }
        }
    }
}
