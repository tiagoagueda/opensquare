using System.Collections.Generic;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Simulation.Roads;
using Unity.Mathematics;

namespace OpenSquare.Presentation.Roads
{
    /// <summary>
    /// Decks carried by another structure (issue #34): the barrier between a
    /// deck and the structure's own beside it, and the trusses joining the two
    /// levels of a double deck.
    /// </summary>
    public sealed partial class RoadMeshBuilder
    {
        const float TrussPanel = 8f, ChordHalf = 0.35f, WebHalf = 0.2f;

        /// <summary>
        /// What joins a carried deck (along <paramref name="path"/>, over
        /// <paramref name="spans"/>) to its structure: beside it, a barrier
        /// wall with a fence along the edge facing the structure's own deck;
        /// on another level, a truss each side from one deck to the other.
        /// <paramref name="offset"/> is <see cref="SharedStructure.Offset"/>.
        /// </summary>
        public void AddSharedDeck(BridgePath path, IReadOnlyList<BridgeSpan> spans, float halfWidth, StructureLevel level, float offset,
            float hostHalfWidth, int subMesh = PavementSubMesh)
        {
            if (spans == null || spans.Count == 0 || path.Points.Length < 2)
            {
                return;
            }

            float from = float.MaxValue, to = float.MinValue;
            foreach (BridgeSpan s in spans)
            {
                // The lower road of a double-deck truss lies on the beams between its trusses (#1765): nothing more to draw.
                if (level == StructureLevel.Below && s.Type == BridgeType.Girder && s.Form == BridgeForm.DoubleDeckTruss) continue;
                from = math.min(from, s.From);
                to = math.max(to, s.To);
            }

            if (from >= to) return;

            int steps = math.max(1, (int)math.ceil((to - from) / TrussPanel));
            if (level == StructureLevel.Beside)
            {
                // The structure's deck is on the left of a deck to its right, and the other way round.
                float lateral = (offset > 0f ? -1f : 1f) * (halfWidth + SharedStructures.Barrier * 0.5f);
                float3 previous = default, previousRail = default;
                for (int k = 0; k <= steps; k++)
                {
                    float along = math.lerp(from, to, k / (float)steps);
                    float3 p = path.PositionAt(along) + Bezier3.RightOf(path.DirectionAt(along)) * lateral;
                    float3 wall = p + Up(-0.5f + 0.6f), rail = p + Up(1.4f);
                    if (k > 0)
                    {
                        AddBeam(subMesh, previous, wall, SharedStructures.Barrier * 0.5f);
                        AddBeam(subMesh, previousRail, rail, 0.05f);
                    }

                    previous = wall;
                    previousRail = rail;
                }

                return;
            }

            // Inside a design made for two decks, whose own trusses join them (#1765).
            if (BridgeRules.Current.FormOf(spans[0].Type, spans[0].Form).TwoDecks) return;

            // Two levels: the lower deck's underside to the upper deck's underside, a truss each side.
            float lower = level == StructureLevel.Below ? 0f : -offset;
            float upper = level == StructureLevel.Below ? -offset : 0f;
            float reach = math.max(halfWidth, hostHalfWidth) + 0.4f;
            foreach (float side in new[] { -1f, 1f })
            {
                float3[] bottom = new float3[steps + 1], top = new float3[steps + 1];
                for (int k = 0; k <= steps; k++)
                {
                    float along = math.lerp(from, to, k / (float)steps);
                    float3 p = path.PositionAt(along) + Bezier3.RightOf(path.DirectionAt(along)) * (side * reach);
                    bottom[k] = p + Up(lower - RoadEngineering.DeckDepth);
                    top[k] = p + Up(upper - RoadEngineering.DeckDepth);
                }

                AddTrussSide(subMesh, bottom, top, TrussPattern.Warren, ChordHalf, WebHalf);
            }
        }
    }
}
