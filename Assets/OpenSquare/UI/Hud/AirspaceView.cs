using System.Collections.Generic;
using OpenSquare.Core.Air;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Presentation.Rendering;
using OpenSquare.Presentation.Utilities;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.UI
{
    /// <summary>
    /// Draws the airspace map mode (<see cref="AirspaceOverlay"/>, issue #1447)
    /// while it is shown: the edge of each zone as a band on the ground, and the
    /// line between each pair of runways, a ring where two cross. The mesh is
    /// built again when what is shown or the ground changes.
    /// </summary>
    public sealed class AirspaceView : MonoBehaviour
    {
        internal const int ZoneBucket = 0, TerminalBucket = 1, ProhibitedBucket = 2, RestrictedBucket = 3, DangerBucket = 4, FreeBucket = 5, HeldBucket = 6, RefusedBucket = 7;

        /// <summary>Each bucket's meaning in the palette, also the legend's.</summary>
        internal static readonly ViewTone[] Tones =
        {
            ViewTone.Mark, ViewTone.Guide, ViewTone.Bad, ViewTone.Warn, ViewTone.Special, ViewTone.Good, ViewTone.Warn, ViewTone.Bad,
        };

        /// <summary>Half the width of the bands and of the pairs' lines, metres.</summary>
        const float EdgeHalfWidth = 15f, TerminalHalfWidth = 8f;
        internal const float PairHalfWidth = 6f;

        const float CrossingRingM = 80f;

        /// <summary>About the most pieces of ribbon the zones' edges are drawn in.</summary>
        const int EdgePieces = 40_000;

        readonly UtilityMeshBuilder m_Builder = new UtilityMeshBuilder(Tones.Length);
        Mesh m_Mesh;
        Material[] m_Materials;
        int m_Revision = -1;
        uint m_Terrain = uint.MaxValue;

        void Awake()
        {
            m_Mesh = new Mesh { name = "Airspace" };
            m_Mesh.MarkDynamic();
            m_Materials = new Material[Tones.Length];
            for (int i = 0; i < Tones.Length; i++) m_Materials[i] = ViewColours.Unlit(Tones[i]);
        }

        void OnDestroy() => Destroy(m_Mesh);

        void LateUpdate()
        {
            if (!AirspaceOverlay.Shown) return;
            uint terrain = MapSession.Current.DeltaRevision;
            if (m_Revision != AirspaceOverlay.Revision || m_Terrain != terrain)
            {
                m_Revision = AirspaceOverlay.Revision;
                m_Terrain = terrain;
                Build();
            }

            for (int i = 0; i < m_Materials.Length; i++)
            {
                if (i >= m_Mesh.subMeshCount || m_Mesh.GetSubMesh(i).indexCount == 0) continue;
                var rp = new RenderParams(m_Materials[i]) { shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off };
                Graphics.RenderMesh(rp, m_Mesh, i, Matrix4x4.identity);
            }
        }

        static int BucketOf(AirspaceShape s) => s.Kind switch
        {
            AirspaceShapeKind.ControlZone => ZoneBucket,
            AirspaceShapeKind.TerminalArea => TerminalBucket,
            _ => s.Restriction == RestrictedAreaKind.Prohibited ? ProhibitedBucket : s.Restriction == RestrictedAreaKind.Restricted ? RestrictedBucket : DangerBucket,
        };

        void Build()
        {
            m_Builder.Clear();
            // A few airports' terminal areas are thousands of kilometres of edge: drawn in pieces as long as that asks.
            var edges = new List<(int bucket, List<PlacingLine> lines)>();
            double total = 0;
            foreach (AirspaceShape s in AirspaceOverlay.Shapes)
            {
                List<PlacingLine> lines = AirspaceLines.EdgeOf(s);
                foreach (PlacingLine l in lines) total += l.Length;
                edges.Add((BucketOf(s), lines));
            }

            float step = AirspaceLines.StepFor(total, EdgePieces), lift = AirspaceLines.LiftFor(step);
            foreach ((int bucket, List<PlacingLine> lines) in edges)
            {
                float half = bucket == TerminalBucket ? TerminalHalfWidth : EdgeHalfWidth;
                foreach (PlacingLine l in lines) m_Builder.AddRibbon(bucket, new float3(l.X0, 0f, l.Z0), new float3(l.X1, 0f, l.Z1), half, 1f + bucket * 0.1f + lift, step);
            }

            foreach (RunwayPairMark p in AirspaceOverlay.Pairs)
            {
                int bucket = p.Standing == PairStanding.Free ? FreeBucket : p.Standing == PairStanding.Held ? HeldBucket : RefusedBucket;
                PlacingLine l = p.Line;
                if (l.Length < 1) m_Builder.AddRing(bucket, new float2(l.X0, l.Z0), CrossingRingM, PairHalfWidth, 1.8f);
                else m_Builder.AddRibbon(bucket, new float3(l.X0, 0f, l.Z0), new float3(l.X1, 0f, l.Z1), PairHalfWidth, 1.8f);
            }

            m_Builder.ToMesh(m_Mesh);
        }
    }
}
