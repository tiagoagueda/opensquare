using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Terrain;
using OpenSquare.Simulation.Roads;
using Unity.Mathematics;

namespace OpenSquare.Presentation.Roads
{
    /// <summary>What a bridge that is not whole is drawn with (#1765): piers part way up, and the slabs of a span that fell.</summary>
    public sealed partial class RoadMeshBuilder
    {
        /// <summary>What stands of the next bridge added; null for all of it. The caller sets and clears it as <see cref="DeckGaps"/>.</summary>
        public BridgeStages? Stages;

        /// <summary>The top of a pier as far as it is built.</summary>
        float PierTop(float ground, float top) => Stages is { } s && s.Piers < BridgeStages.PierSteps ? math.lerp(ground, top, s.Piers / (float)BridgeStages.PierSteps) : top;

        /// <summary>Whether the piers are built to their tops.</summary>
        bool PiersWhole => !(Stages is { } s) || s.Piers >= BridgeStages.PierSteps;

        /// <summary><see cref="AddFrustum"/>, only as far up as is built: cut there, or nothing where it begins higher.</summary>
        void AddFrustumUpTo(float built, int subMesh, float3 bottom, float2 bottomHalf, float3 top, float2 topHalf, float3 across, float3 along)
        {
            if (bottom.y >= built) return;
            if (top.y > built)
            {
                float share = (built - bottom.y) / (top.y - bottom.y);
                (top, topHalf) = (math.lerp(bottom, top, share), math.lerp(bottomHalf, topHalf, share));
            }

            AddFrustum(subMesh, bottom, bottomHalf, top, topHalf, across, along);
        }

        /// <summary>A fallen span: its deck in slabs on the ground or the bed under it, each tipped by the ground it lies on.</summary>
        void AddFallen(BridgePath path, in BridgeSpan span, float halfWidth, int subMesh)
        {
            const float SlabMetres = 12f;
            int slabs = math.max(2, (int)math.ceil(span.Length / SlabMetres));
            for (int k = 0; k < slabs; k++)
            {
                float a = math.lerp(span.From, span.To, k / (float)slabs), b = math.lerp(span.From, span.To, (k + 1) / (float)slabs);
                float3 p = path.PositionAt((a + b) * 0.5f), dir = path.DirectionAt((a + b) * 0.5f), right = Bezier3.RightOf(dir);
                float ground = MapSession.GroundHeight(p.x, p.z);
                // Every other slab a little aside, as a broken deck lies.
                float3 at = p + right * (k % 2 == 0 ? 0.6f : -0.6f);
                AddBox(subMesh, new float3(at.x, 0f, at.z), dir * ((b - a) * 0.47f), right * halfWidth, ground - 0.3f, ground + RoadEngineering.DeckDepth);
            }
        }
    }
}
