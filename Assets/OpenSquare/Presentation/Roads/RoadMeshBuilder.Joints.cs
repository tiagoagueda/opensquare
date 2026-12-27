using System;
using System.Collections.Generic;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Roads.Markings;
using Unity.Mathematics;
using V2 = System.Numerics.Vector2;

namespace OpenSquare.Presentation.Roads
{
    /// <summary>
    /// A road carried through its node strip by strip, not under a junction
    /// plate (<see cref="StripJoints"/>): where two arms of a road meet at a
    /// bend (#1130), its median, kerbs, pavements, cycle lanes and lane lines
    /// run on, mitred, with no opening; where it crosses track on the level
    /// (#1141), its whole cross-section runs over the track, the pavements and
    /// median dropping to the crossing's level over the track only, and the
    /// track's panels and rails (<see cref="AddTrackThrough(in Bezier3, float, bool, bool)"/>)
    /// lie flush in it. Where the strips do not line up one to one, or the bend
    /// is too sharp, the junction keeps its plate.
    /// </summary>
    public sealed partial class RoadMeshBuilder
    {
        /// <summary>The ballast under a level crossing lies this far below the road carried over it.</summary>
        const float CrossingBedDrop = 0.03f;

        /// <summary>One strip of a carried road, in the direction of travel: its edges at the end it comes in by and the end it leaves by.</summary>
        struct CarriedStrip
        {
            public float2 EdgeIn, EdgeOut;
            public LaneSpec In, Out;
            public bool Raised;
            public int SubIn, SubOut;
        }

        readonly List<CarriedStrip> m_Carried = new List<CarriedStrip>();
        readonly List<int> m_KindsIn = new List<int>(), m_KindsOut = new List<int>();
        readonly List<bool> m_RaisedIn = new List<bool>(), m_RaisedOut = new List<bool>();

        static V2 Plan(float3 p) => new V2(p.x, p.z);

        /// <summary>
        /// Carries a road through the node instead of a plate, when it can: two
        /// arms of roads whose strips line up (a bend), or two such arms and one
        /// or two of track (a level crossing), or two arms of track on grass (a
        /// bend). Arms are sorted, their edges filled in.
        /// </summary>
        bool TryCarryThrough(List<JunctionArm> arms, Func<float3, float3> level)
        {
            int a = -1, b = -1, tracks = 0, trackA = -1, trackB = -1;
            // A bend of tram track on grass carries its grass and edging through like a road (#1128); ballast keeps its bed.
            bool trackBend = arms.Count == 2 && arms[0].Track && arms[1].Track && TrackSurface(arms) != Surface.Ballast;
            for (int i = 0; i < arms.Count; i++)
            {
                if (arms[i].Track && !trackBend)
                {
                    if (tracks == 0) trackA = i;
                    else trackB = i;
                    tracks++;
                    continue;
                }

                if (arms[i].Section == null || b >= 0) return false;
                if (a < 0) a = i;
                else b = i;
            }

            if (b < 0 || tracks > 2 || (tracks == 0 && arms.Count != 2))
            {
                return false;
            }

            JunctionArm inArm = arms[a], outArm = arms[b];
            if (inArm.OtherSide != outArm.OtherSide && SideChanges.IsTwoWay(inArm.Section) && SideChanges.IsTwoWay(outArm.Section))
            {
                return false; // each way crosses the middle here (#1729): no median or line runs on through it
            }

            if (!CarriedStrips(inArm.Section, outArm.Section))
            {
                return false;
            }

            float3 pIn = level(inArm.End), pOut = level(outArm.End);
            if (tracks == 0 && TryCarryTramBend(inArm, outArm, pIn, pOut)) return true; // a tram corner, on arcs (#1325, RoadMeshBuilder.TramCorners.cs)
            float3 into = -inArm.Direction, outOf = outArm.Direction;
            into.y = outOf.y = 0f;
            if (!StripJoints.Mitre(Plan(pIn), Plan(into), Plan(pOut), Plan(outOf), out V2 corner2, out V2 across2))
            {
                return false;
            }

            CarriedStrip first = m_Carried[0], last = m_Carried[m_Carried.Count - 1];
            if (!StripJoints.Unfolded(Plan(pIn), Plan(into), Plan(pOut), Plan(outOf), corner2, across2, first.EdgeIn.x, first.EdgeOut.x) ||
                !StripJoints.Unfolded(Plan(pIn), Plan(into), Plan(pOut), Plan(outOf), corner2, across2, last.EdgeIn.y, last.EdgeOut.y))
            {
                return false;
            }

            float3 corner = new float3(corner2.X, (pIn.y + pOut.y) * 0.5f, corner2.Y);
            float3 across = new float3(across2.X, 0f, across2.Y);
            float3 rIn = Bezier3.RightOf(math.normalizesafe(into)), rOut = Bezier3.RightOf(math.normalizesafe(outOf));

            // A level crossing: the track's bed under the whole node, and the band of the track across the road.
            bool band = tracks > 0;
            V2 bandPoint = default, bandAlong = default;
            float bandHalf = 0f;
            if (band)
            {
                List<float3> bed = Ring(arms, x => x.Outer, level);
                float3 middle = float3.zero;
                foreach (float3 p in bed) middle += p;
                middle /= math.max(1, bed.Count);
                for (int i = 0; i < bed.Count; i++)
                {
                    AddTriangleUp(BallastSubMesh, middle + Up(AsphaltY - CrossingBedDrop), bed[i] + Up(AsphaltY - CrossingBedDrop), bed[(i + 1) % bed.Count] + Up(AsphaltY - CrossingBedDrop));
                }

                JunctionArm t0 = arms[trackA];
                float3 along = trackB >= 0 ? t0.Direction - arms[trackB].Direction : t0.Direction;
                bandAlong = V2.Normalize(Plan(math.lengthsq(along.xz) > 1e-6f ? along : t0.Direction));
                bandPoint = Plan(level(t0.End));
                bandPoint -= bandAlong * V2.Dot(bandPoint - corner2, bandAlong); // the point of the track's line nearest the node
                bandHalf = TrackHalf(t0);
                if (trackB >= 0) bandHalf = math.max(bandHalf, TrackHalf(arms[trackB]));
            }

            for (int k = 0; k < m_Carried.Count; k++)
            {
                CarriedStrip s = m_Carried[k];
                float2 mid = (s.EdgeIn + s.EdgeOut) * 0.5f;
                bool leftRaised = k > 0 && m_Carried[k - 1].Raised, rightRaised = k < m_Carried.Count - 1 && m_Carried[k + 1].Raised;
                bool outerLeft = k == 0, outerRight = k == m_Carried.Count - 1;
                CarryPiece(pIn + rIn * s.EdgeIn.x, pIn + rIn * s.EdgeIn.y, corner + across * mid.x, corner + across * mid.y,
                    s.Raised, leftRaised, rightRaised, outerLeft, outerRight, s.SubIn, band, bandPoint, bandAlong, bandHalf);
                CarryPiece(corner + across * mid.x, corner + across * mid.y, pOut + rOut * s.EdgeOut.x, pOut + rOut * s.EdgeOut.y,
                    s.Raised, leftRaised, rightRaised, outerLeft, outerRight, s.SubOut, band, bandPoint, bandAlong, bandHalf);
            }

            // Lane lines between lanes going the same way run on through the node (centre lines are the markings' own).
            for (int k = 1; k < m_Carried.Count; k++)
            {
                LaneSpec left = m_Carried[k - 1].In, right = m_Carried[k].In;
                if (!left.Type.IsForMovingVehicles() || !right.Type.IsForMovingVehicles() || left.Type.IsTrack() || right.Type.IsTrack() ||
                    left.Direction != right.Direction || left.Direction == LaneDirection.Both)
                {
                    continue;
                }

                CarriedStrokes(k, outArm.Section);
                foreach (MarkingStroke stroke in m_Strokes)
                {
                    float oIn = m_Carried[k].EdgeIn.x + stroke.Offset, oOut = m_Carried[k].EdgeOut.x + stroke.Offset;
                    AddStrokedPolyline(pIn + rIn * oIn, corner + across * ((oIn + oOut) * 0.5f), pOut + rOut * oOut, stroke);
                }
            }

            return true;
        }

        /// <summary>Half the width of a track arm's track (its carriageway: the rails and their cess), metres.</summary>
        static float TrackHalf(in JunctionArm arm) => math.max(math.abs(arm.Carriageway.x), math.abs(arm.Carriageway.y));

        /// <summary>
        /// The strips of two arms in the direction of travel (in along the first,
        /// whose section is seen from the node, so reversed; out along the second),
        /// into <see cref="m_Carried"/>; false when they do not line up.
        /// </summary>
        bool CarriedStrips(CrossSection inSection, CrossSection outSection)
        {
            m_Carried.Clear();
            m_KindsIn.Clear();
            m_KindsOut.Clear();
            m_RaisedIn.Clear();
            m_RaisedOut.Clear();
            int n = inSection.Lanes.Count;
            if (n == 0 || n != outSection.Lanes.Count)
            {
                return CarriedGroups(inSection, outSection);
            }

            for (int k = 0; k < n; k++)
            {
                int i = n - 1 - k;
                LaneSpec lin = inSection.Lanes[i], lout = outSection.Lanes[k];
                float2 e = inSection.LaneEdges(i);
                bool rin = IsRaisedStrip(inSection, i), rout = IsRaisedStrip(outSection, k);
                m_KindsIn.Add((int)lin.Type);
                m_KindsOut.Add((int)lout.Type);
                m_RaisedIn.Add(rin);
                m_RaisedOut.Add(rout);
                m_Carried.Add(new CarriedStrip
                {
                    EdgeIn = new float2(-e.y, -e.x),
                    EdgeOut = outSection.LaneEdges(k),
                    In = lin,
                    Out = lout,
                    Raised = rin,
                    SubIn = StripSubMesh(inSection, i),
                    SubOut = StripSubMesh(outSection, k),
                });
            }

            return StripJoints.LineUp(m_KindsIn, m_KindsOut, m_RaisedIn, m_RaisedOut) || CarriedGroups(inSection, outSection);
        }

        readonly List<CarriedStrip> m_GroupsIn = new List<CarriedStrip>(), m_GroupsOut = new List<CarriedStrip>();

        /// <summary>
        /// Where the strips do not line up one to one (a lane more or fewer, a
        /// wider shoulder: two pieces of an imported road, #1103), the raised
        /// strips still may: each run of low strips between them is carried as
        /// one, in the surface of its widest strip, so a median or a pavement
        /// tapers through the node instead of stopping. False when the raised
        /// strips differ too.
        /// </summary>
        bool CarriedGroups(CrossSection inSection, CrossSection outSection)
        {
            Groups(inSection, reversed: true, m_GroupsIn);
            Groups(outSection, reversed: false, m_GroupsOut);
            if (m_GroupsIn.Count == 0 || m_GroupsIn.Count != m_GroupsOut.Count)
            {
                return false;
            }

            m_Carried.Clear();
            for (int k = 0; k < m_GroupsIn.Count; k++)
            {
                CarriedStrip a = m_GroupsIn[k], b = m_GroupsOut[k];
                if (a.Raised != b.Raised || (a.Raised && a.In.Type != b.In.Type))
                {
                    m_Carried.Clear();
                    return false;
                }

                m_Carried.Add(new CarriedStrip { EdgeIn = a.EdgeIn, EdgeOut = b.EdgeIn, In = a.In, Out = b.In, Raised = a.Raised, SubIn = a.SubIn, SubOut = b.SubIn });
            }

            return true;
        }

        /// <summary>A section's strips left to right in the direction of travel (reversed: seen from the node, so read backwards), each run of low strips made one.</summary>
        static void Groups(CrossSection section, bool reversed, List<CarriedStrip> groups)
        {
            groups.Clear();
            int n = section.Lanes.Count;
            float widest = 0f;
            for (int k = 0; k < n; k++)
            {
                int i = reversed ? n - 1 - k : k;
                LaneSpec lane = section.Lanes[i];
                float2 e = section.LaneEdges(i);
                if (reversed) e = new float2(-e.y, -e.x);
                bool raised = IsRaisedStrip(section, i);
                bool joins = !raised && groups.Count > 0 && !groups[groups.Count - 1].Raised;
                if (!joins)
                {
                    widest = 0f;
                    groups.Add(new CarriedStrip { EdgeIn = e, In = lane, Raised = raised, SubIn = StripSubMesh(section, i) });
                }

                CarriedStrip g = groups[groups.Count - 1];
                g.EdgeIn = new float2(math.min(g.EdgeIn.x, e.x), math.max(g.EdgeIn.y, e.y));
                if (!raised && e.y - e.x > widest)
                {
                    widest = e.y - e.x;
                    g.In = lane;
                    g.SubIn = SurfaceSubMesh(lane.Surface);
                }

                groups[groups.Count - 1] = g;
            }
        }

        /// <summary>
        /// One piece of a carried strip, between its corners at one end (left,
        /// right) and the other; over a crossing's track band, the strip drops to
        /// the carriageway's level (in concrete where it was raised) with a kerb
        /// where it comes down.
        /// </summary>
        void CarryPiece(float3 l0, float3 r0, float3 l1, float3 r1, bool raised, bool leftRaised, bool rightRaised, bool outerLeft, bool outerRight, int subMesh,
            bool band, V2 bandPoint, V2 bandAlong, float bandHalf)
        {
            if (math.distancesq(l0.xz, l1.xz) < 1e-6f && math.distancesq(r0.xz, r1.xz) < 1e-6f)
            {
                return;
            }

            float le = 0f, ll = 0f, re = 0f, rl = 0f;
            bool crosses = band && StripJoints.Band(Plan(l0), Plan(l1), bandPoint, bandAlong, bandHalf, out le, out ll) &&
                           StripJoints.Band(Plan(r0), Plan(r1), bandPoint, bandAlong, bandHalf, out re, out rl) &&
                           (ll > le || rl > re);
            if (!crosses)
            {
                Quad(l0, r0, l1, r1, raised, leftRaised, rightRaised, outerLeft, outerRight, subMesh);
                return;
            }

            float3 le3 = math.lerp(l0, l1, le), re3 = math.lerp(r0, r1, re), ll3 = math.lerp(l0, l1, ll), rl3 = math.lerp(r0, r1, rl);
            Quad(l0, r0, le3, re3, raised, leftRaised, rightRaised, outerLeft, outerRight, subMesh);
            Quad(le3, re3, ll3, rl3, false, false, false, outerLeft, outerRight, raised ? ConcreteSubMesh : subMesh);
            Quad(ll3, rl3, l1, r1, raised, leftRaised, rightRaised, outerLeft, outerRight, subMesh);
            if (raised)
            {
                // The kerbs where the pavement (or median) comes down to the track and goes up again.
                float3 along = l1 - l0;
                if (math.distancesq(le3.xz, l0.xz) > 1e-6f || math.distancesq(re3.xz, r0.xz) > 1e-6f) AddWall(le3, re3, along);
                if (math.distancesq(ll3.xz, l1.xz) > 1e-6f || math.distancesq(rl3.xz, r1.xz) > 1e-6f) AddWall(ll3, rl3, -along);
            }
        }

        /// <summary>A strip's quad from its corners, with its kerbs, as <see cref="AddLaneSlice"/> draws a segment's.</summary>
        void Quad(float3 l0, float3 r0, float3 l1, float3 r1, bool raised, bool leftRaised, bool rightRaised, bool outerLeft, bool outerRight, int subMesh)
        {
            if (math.distancesq(l0.xz, l1.xz) < 1e-6f && math.distancesq(r0.xz, r1.xz) < 1e-6f)
            {
                return;
            }

            AddLaneSlice(l0, r0 - l0, l1, r1 - l1, new float2(0f, 1f), raised, leftRaised, rightRaised, outerLeft, outerRight, subMesh);
        }

        /// <summary>
        /// The strokes of the line at carried strip <paramref name="k"/>'s left edge, into m_Strokes: what the region's rules give
        /// the road that leaves the joint (#1406), so its dashes, bans and colour run on through the node.
        /// </summary>
        void CarriedStrokes(int k, CrossSection section)
        {
            m_Facts.Clear();
            float carriageway = 0f;
            foreach (CarriedStrip s in m_Carried)
            {
                m_Facts.Add(new LaneFacts(s.Out.Type, s.Out.Direction, s.Out.Surface, s.Out.Change));
                if (s.Out.Type == LaneType.Driving || s.Out.Type == LaneType.Bus) carriageway += s.Out.Width;
            }

            m_Strokes.Clear();
            RoadLineRules.Between(MarkingStyle ?? CurrentStyle(), section.Class, section.SpeedLimit, carriageway, m_Facts, k, m_Strokes, section.CentreLine, section.EdgeLine);
        }

        /// <summary>A lane line along two straight pieces, a to m to b: continuous, or in dashes fitted as a segment's are (<see cref="StripJoints.Dashes"/>).</summary>
        void AddStrokedPolyline(float3 a, float3 m, float3 b, in MarkingStroke stroke)
        {
            int subMesh = PaintSubMesh(stroke.Colour);
            if (!stroke.Dashed)
            {
                AddMarkingLine(a, m, MarkingHalfWidth, subMesh);
                AddMarkingLine(m, b, MarkingHalfWidth, subMesh);
                return;
            }

            float first = math.distance(a.xz, m.xz), second = math.distance(m.xz, b.xz), length = first + second;
            foreach ((float from, float to) in StripJoints.Dashes(length, stroke.Dash, stroke.Gap))
            {
                float d0 = from * length, d1 = to * length;
                if (d0 < first)
                {
                    AddMarkingLine(math.lerp(a, m, d0 / math.max(first, 1e-4f)), math.lerp(a, m, math.min(d1, first) / math.max(first, 1e-4f)), MarkingHalfWidth, subMesh);
                }

                if (d1 > first)
                {
                    AddMarkingLine(math.lerp(m, b, math.max(0f, d0 - first) / math.max(second, 1e-4f)), math.lerp(m, b, (d1 - first) / math.max(second, 1e-4f)), MarkingHalfWidth, subMesh);
                }
            }
        }

        /// <summary>A painted line from a to b, <see cref="MarkingHalfWidth"/> to each side, <paramref name="halfWidth"/> wider where asked, in the paint of <paramref name="subMesh"/> (white unless told).</summary>
        void AddMarkingLine(float3 a, float3 b, float halfWidth = MarkingHalfWidth, int subMesh = MarkingSubMesh)
        {
            float3 d = b - a;
            d.y = 0f;
            if (math.lengthsq(d) < 1e-6f)
            {
                return;
            }

            float3 r = Bezier3.RightOf(math.normalize(d)) * halfWidth;
            a.y = m_OnDeck ? a.y + MarkingY : MarkingY;
            b.y = m_OnDeck ? b.y + MarkingY : MarkingY;
            AddQuadUp(subMesh, a - r, a + r, b + r, b - r);
        }
    }
}
