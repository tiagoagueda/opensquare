using System.Collections.Generic;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Terrain;
using OpenSquare.Simulation.Roads;
using Unity.Mathematics;

namespace OpenSquare.Presentation.Roads
{
    /// <summary>The guards against ships round a bridge's piers in the water (#1765, <see cref="BridgeGuards"/>).</summary>
    public sealed partial class RoadMeshBuilder
    {
        /// <summary>Four stone-filled cells round every pier that stands in water, one of its own under an end in the air among them, as <c>BridgeOperations.Measure</c> counts them.</summary>
        public void AddPierGuards(BridgePath path, IReadOnlyList<BridgeSpan> spans, float halfWidth, int subMesh = PavementSubMesh)
        {
            if (!MapSession.HasMap || path.Points.Length < 2) return;
            TerrainMap map = MapSession.Current;
            for (int i = 0; i <= spans.Count; i++)
            {
                bool joined = i > 0 && i < spans.Count && math.abs(spans[i].From - spans[i - 1].To) <= 0.01f;
                bool start = i == 0 && spans.Count > 0 && spans[0].From < 0.01f && !SkipStartPier, end = i > 0 && i == spans.Count && spans[i - 1].To > path.Length - 0.01f && !SkipEndPier;
                if (!joined && !start && !end) continue;
                float at0 = end ? spans[i - 1].To : spans[i].From;
                float3 pier = path.PositionAt(at0);
                if (!map.IsWater(pier.xz) || (!joined && !ViaductRamps.Aloft(pier.y, map.HeightAt(pier.xz), BridgeRules.Current))) continue;
                float3 along = path.DirectionAt(at0), across = Bezier3.RightOf(along);
                float radius = BridgeGuards.RadiusAt(math.min(spans[math.min(i, spans.Count - 1)].Length, spans[math.max(i - 1, 0)].Length));
                for (int k = 0; k < BridgeGuards.PerPier; k++)
                {
                    (float a, float b) = BridgeGuards.At(k, radius, halfWidth);
                    float3 at = pier + along * a + across * b;
                    if (!map.IsWater(at.xz)) continue; // no ship comes there
                    // Never up against the deck of a low bridge.
                    float top = math.min(map.WaterSurfaceAt(at.xz) + BridgeGuards.OverWater, pier.y - RoadEngineering.DeckDepth);
                    AddDrum(subMesh, at, radius, map.HeightAt(at.xz) - 0.5f, top);
                }
            }
        }

        /// <summary>An upright cylinder with a flat top.</summary>
        void AddDrum(int subMesh, float3 centre, float radius, float bottom, float top)
        {
            const int Sides = 20;
            if (top - bottom < 0.1f) return;
            bool onDeck = m_OnDeck;
            m_OnDeck = true;
            var up = new float3(0f, 1f, 0f);
            float3 middle = new float3(centre.x, top, centre.z);
            for (int i = 0; i < Sides; i++)
            {
                float a = i * 2f * math.PI / Sides, b = (i + 1) * 2f * math.PI / Sides;
                float3 na = new float3(math.cos(a), 0f, math.sin(a)), nb = new float3(math.cos(b), 0f, math.sin(b));
                float3 a1 = middle + na * radius, b1 = middle + nb * radius;
                float3 a0 = new float3(a1.x, bottom, a1.z), b0 = new float3(b1.x, bottom, b1.z);
                float3 normal = math.normalizesafe(na + nb);
                // Going round anticlockwise seen from above, b comes before a when seen from outside.
                AddTriangle(subMesh, b0, a0, b1, normal);
                AddTriangle(subMesh, b1, a0, a1, normal);
                AddTriangle(subMesh, middle, b1, a1, up);
            }

            m_OnDeck = onDeck;
        }
    }
}
