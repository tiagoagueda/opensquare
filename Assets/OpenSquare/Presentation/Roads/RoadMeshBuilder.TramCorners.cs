using System;
using System.Collections.Generic;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Roads.Markings;
using Unity.Mathematics;
using V2 = System.Numerics.Vector2;

namespace OpenSquare.Presentation.Roads
{
    /// <summary>
    /// Tram corners (#1325, <see cref="TramKerbs"/>): the kerb and the pavement
    /// inside a turn are rounded off where a tram would cross them, and a street
    /// or tram track that bends at a node has its strips on arcs, its bed of
    /// grass, setts or ballast along the rails.
    /// </summary>
    public sealed partial class RoadMeshBuilder
    {
        readonly List<IntersectionGeometry.Arm> m_TramArms = new List<IntersectionGeometry.Arm>();
        readonly List<float> m_TramTrims = new List<float>();
        readonly List<float> m_BendIn = new List<float>(), m_BendOut = new List<float>();
        readonly List<List<V2>> m_BendLines = new List<List<V2>>();

        /// <summary>The centre lines of the tracks trams turn on through a junction, from its arms' ends (their paths in <see cref="m_Paths"/>); null where none turn.</summary>
        List<List<V2>> TramTurnLines(List<JunctionArm> arms)
        {
            m_TramArms.Clear();
            m_TramTrims.Clear();
            int trams = 0;
            for (int i = 0; i < arms.Count; i++)
            {
                List<V2> path = m_Paths[i];
                var centre = new float2[path.Count];
                for (int k = 0; k < centre.Length; k++) centre[k] = new float2(path[k].X, path[k].Y);
                IntersectionGeometry.Arm arm = IntersectionGeometry.WithTram(new IntersectionGeometry.Arm
                {
                    Centre = centre, LeftHalfWidth = -arms[i].Outer.x, RightHalfWidth = arms[i].Outer.y, TrackRadius = arms[i].Track ? 1f : 0f,
                }, arms[i].Section);
                if (arm.TramRadius > 0f) trams++;
                m_TramArms.Add(arm);
                m_TramTrims.Add(JunctionPlate.Length(path));
            }

            return trams < 2 ? null : IntersectionGeometry.TramCurvesThrough(m_TramArms, m_TramTrims);
        }

        /// <summary>One end of a bend for <see cref="TramKerbs.Bend"/>, in the direction of travel: its section is seen from the node, so the end it comes in by is read backwards. False where it has no tram track.</summary>
        static bool BendEnd(in JunctionArm arm, float3 at, bool into, out TramKerbs.End end, out bool bedDrivable)
        {
            IntersectionGeometry.Arm tram = IntersectionGeometry.WithTram(default, arm.Section);
            bedDrivable = tram.TramBedDrivable;
            float2 tracks = into ? -tram.TramTracks.yx : tram.TramTracks, kerbs = into ? -arm.Carriageway.yx : arm.Carriageway;
            V2 away = V2.Normalize(Plan(arm.Direction));
            end = new TramKerbs.End { Point = Plan(at), Along = into ? -away : away, Tracks = new V2(tracks.x, tracks.y), Kerbs = new V2(kerbs.x, kerbs.y) };
            return tram.TramRadius > 0f;
        }

        /// <summary>Whether a tram's track is laid as a corner's curve between two arms, not as a joint in one line (<see cref="RailBends.SwitchDegrees"/>).</summary>
        static bool TramBends(in JunctionArm a, in JunctionArm b)
        {
            float turn = TrackJunctionRoom.TurnDegrees(math.normalizesafe(a.Direction.xz), math.normalizesafe(b.Direction.xz));
            return turn >= RailBends.SwitchDegrees - RailBends.AngleTolerance && turn <= RailBends.TramMaxTurnDegrees + RailBends.AngleTolerance;
        }

        /// <summary>
        /// Draws the strips in <see cref="m_Carried"/> of a street with tram track, or of tram track on grass, round a
        /// bend on arcs. False, and nothing drawn, where the bend is none a tram's curve is laid round.
        /// </summary>
        bool TryCarryTramBend(in JunctionArm inArm, in JunctionArm outArm, float3 pIn, float3 pOut)
        {
            if (!TramBends(inArm, outArm) || !BendEnd(inArm, pIn, true, out TramKerbs.End into, out bool bedIn) ||
                !BendEnd(outArm, pOut, false, out TramKerbs.End outOf, out bool bedOut))
            {
                return false;
            }

            int n = m_Carried.Count;
            m_BendIn.Clear();
            m_BendOut.Clear();
            for (int k = 0; k <= n; k++)
            {
                // Strips lie side by side: each one's right edge is the next one's left.
                m_BendIn.Add(k < n ? m_Carried[k].EdgeIn.x : m_Carried[n - 1].EdgeIn.y);
                m_BendOut.Add(k < n ? m_Carried[k].EdgeOut.x : m_Carried[n - 1].EdgeOut.y);
            }

            bool own = inArm.Track && outArm.Track;
            if (!TramKerbs.Bend(into, outOf, m_BendIn, m_BendOut, own, bedIn && bedOut, OpenSquare.Core.Rail.TramCurves.CornerClearance, m_BendLines)) return false;

            for (int k = 0; k < n; k++)
            {
                CarriedStrip s = m_Carried[k];
                bool leftRaised = k > 0 && m_Carried[k - 1].Raised, rightRaised = k < n - 1 && m_Carried[k + 1].Raised;
                List<V2> left = m_BendLines[k], right = m_BendLines[k + 1];
                int pieces = left.Count - 1;
                for (int j = 0; j < pieces; j++)
                {
                    float y0 = math.lerp(pIn.y, pOut.y, j / (float)pieces), y1 = math.lerp(pIn.y, pOut.y, (j + 1) / (float)pieces);
                    Quad(At(left[j], y0), At(right[j], y0), At(left[j + 1], y1), At(right[j + 1], y1),
                        s.Raised, leftRaised, rightRaised, k == 0, k == n - 1, j < pieces / 2 ? s.SubIn : s.SubOut);
                }
            }

            for (int k = 1; k < n; k++)
            {
                if (!DashedBetween(m_Carried[k - 1].In, m_Carried[k].In)) continue;
                CarriedStrokes(k, outArm.Section); // in the region's style (#1406)
                foreach (MarkingStroke stroke in m_Strokes) AddStrokeAlong(m_BendLines[k], pIn.y, pOut.y, stroke);
            }

            return true;
        }

        /// <summary>Whether a lane line runs between two strips: lanes going the same way.</summary>
        static bool DashedBetween(in LaneSpec left, in LaneSpec right) =>
            left.Type.IsForMovingVehicles() && right.Type.IsForMovingVehicles() && !left.Type.IsTrack() && !right.Type.IsTrack() &&
            left.Direction == right.Direction && left.Direction != LaneDirection.Both;

        /// <summary>A lane line along points, its stroke's offset to their right: continuous, or in dashes fitted as a segment's are (<see cref="StripJoints.Dashes"/>).</summary>
        void AddStrokeAlong(List<V2> points, float y0, float y1, in MarkingStroke stroke)
        {
            float length = JunctionPlate.Length(points), offset = stroke.Offset;
            int subMesh = PaintSubMesh(stroke.Colour);
            float3 On(float share)
            {
                V2 p = JunctionPlate.At(points, share * length, out V2 along);
                V2 right = V2.Dot(along, along) > 1e-6f ? StripJoints.RightOf(V2.Normalize(along)) : default;
                return At(p + right * offset, math.lerp(y0, y1, share));
            }

            foreach ((float from, float to) in stroke.Dashed ? StripJoints.Dashes(length, stroke.Dash, stroke.Gap) : new List<(float From, float To)> { (0f, 1f) })
            {
                // Short pieces, so a dash bends with its line.
                int pieces = math.max(1, (int)math.ceil((to - from) * length));
                for (int j = 0; j < pieces; j++)
                {
                    float f0 = math.lerp(from, to, j / (float)pieces), f1 = math.lerp(from, to, (j + 1) / (float)pieces);
                    AddMarkingLine(On(f0), On(f1), MarkingHalfWidth, subMesh);
                }
            }
        }

        /// <summary>
        /// The ballast of tram track of its own round a bend, along the rails, not filled out to the corner. False on a
        /// deck, which keeps its full slab, and where two arms of tram track do not bend here.
        /// </summary>
        bool TryBallastTramBend(List<JunctionArm> arms, Func<float3, float3> level)
        {
            if (m_OnDeck || arms.Count != 2 || arms[0].Section == null || arms[1].Section == null || !TramBends(arms[0], arms[1])) return false;
            float3 pIn = level(arms[0].End), pOut = level(arms[1].End);
            if (!BendEnd(arms[0], pIn, true, out TramKerbs.End into, out _) || !BendEnd(arms[1], pOut, false, out TramKerbs.End outOf, out _)) return false;
            m_BendIn.Clear();
            m_BendOut.Clear();
            m_BendIn.Add(-arms[0].Outer.y);
            m_BendIn.Add(-arms[0].Outer.x);
            m_BendOut.Add(arms[1].Outer.x);
            m_BendOut.Add(arms[1].Outer.y);
            if (!TramKerbs.Bend(into, outOf, m_BendIn, m_BendOut, true, false, 0f, m_BendLines)) return false;
            List<V2> left = m_BendLines[0], right = m_BendLines[1];
            for (int j = 0; j + 1 < left.Count; j++)
            {
                float y0 = math.lerp(pIn.y, pOut.y, j / (float)(left.Count - 1)), y1 = math.lerp(pIn.y, pOut.y, (j + 1) / (float)(left.Count - 1));
                AddQuadUp(BallastSubMesh, At(left[j], y0) + Up(AsphaltY), At(right[j], y0) + Up(AsphaltY), At(right[j + 1], y1) + Up(AsphaltY), At(left[j + 1], y1) + Up(AsphaltY));
            }

            return true;
        }
    }
}
