using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using Unity.Mathematics;

namespace OpenSquare.Presentation.Roads
{
    /// <summary>
    /// Outdoor stairs (issue #701; <see cref="StairRules"/>): level treads and risers instead of a sloping
    /// strip, on the ground or, on a deck, at the curve's own heights. Both ends lie at the pavement's
    /// height over the ground, where they meet their junctions and the paths beyond.
    /// </summary>
    public sealed partial class RoadMeshBuilder
    {
        /// <summary>How far the sides of stairs on the ground reach below them, metres: the ground beside them may lie lower.</summary>
        const float StairSideDepth = 0.6f;

        void AddStairs(in Bezier3 centre, float length, CrossSection section)
        {
            bool deck = m_OnDeck;
            int samples = math.max(1, (int)math.ceil(length));
            var heights = new float[samples + 1];
            for (int i = 0; i <= samples; i++)
            {
                float3 p = centre.Position(i / (float)samples);
                heights[i] = deck ? p.y : Ground(p);
            }

            (float along, float height)[] treads = StairRules.Treads(heights, length);
            float half = section.HalfWidth;
            int paving = SurfaceSubMesh(section.Lanes[0].Surface);
            float bottom = deck ? EdgeBottom : -StairSideDepth;
            m_OnDeck = true; // the treads are level: laid at heights of their own, not draped
            try
            {
                for (int i = 0; i < treads.Length; i++)
                {
                    float from = treads[i].along, to = i + 1 < treads.Length ? treads[i + 1].along : length;
                    if (i > 0 && !InDeckGap(from / length, from / length))
                    {
                        // The riser faces down the slope.
                        float low = math.min(treads[i - 1].height, treads[i].height), high = math.max(treads[i - 1].height, treads[i].height);
                        StairEdge(centre, from / length, half, low, out float3 a, out float3 b);
                        float3 ahead = centre.Direction(from / length);
                        AddWall(a, b, treads[i].height > treads[i - 1].height ? -ahead : ahead, PavementY, PavementY + high - low);
                    }

                    if (to - from < 1e-3f) continue;
                    int pieces = math.max(1, (int)math.ceil((to - from) / 3f)); // a long landing follows the bend
                    StairEdge(centre, from / length, half, treads[i].height, out float3 left, out float3 right);
                    float3 outward = centre.Right(math.saturate(from / length));
                    for (int k = 1; k <= pieces; k++)
                    {
                        StairEdge(centre, math.lerp(from, to, k / (float)pieces) / length, half, treads[i].height, out float3 left2, out float3 right2);
                        if (!InDeckGap(math.lerp(from, to, (k - 1) / (float)pieces) / length, math.lerp(from, to, k / (float)pieces) / length))
                        {
                            AddQuadUp(paving, left + Up(PavementY), right + Up(PavementY), right2 + Up(PavementY), left2 + Up(PavementY));
                            AddWall(left, left2, -outward, bottom, PavementY);
                            AddWall(right, right2, outward, bottom, PavementY);
                        }

                        left = left2;
                        right = right2;
                    }
                }
            }
            finally
            {
                m_OnDeck = deck;
            }
        }

        /// <summary>The two edges of a tread at a point of the centre line, at this height.</summary>
        static void StairEdge(in Bezier3 centre, float t, float half, float height, out float3 left, out float3 right)
        {
            t = math.saturate(t);
            float3 p = centre.Position(t), r = centre.Right(t);
            p.y = height;
            r.y = 0f;
            left = p - r * half;
            right = p + r * half;
        }
    }
}
