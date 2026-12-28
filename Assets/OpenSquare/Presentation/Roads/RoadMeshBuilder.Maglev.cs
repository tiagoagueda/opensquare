using System.Collections.Generic;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Simulation.Roads;
using Unity.Mathematics;

namespace OpenSquare.Presentation.Roads
{
    /// <summary>
    /// A maglev's guideway (issue #1178, <see cref="MaglevGuideway"/>): on a
    /// viaduct, each track's slim box beam with its T top, stator packs and
    /// guidance rails, banked into curves, with joints over its piers, on
    /// single piers (a shared one with a crosshead under a double line) and no
    /// deck, so the ground under it stays free; on the ground, the same beam
    /// standing on the formation. The running surface is at the same height
    /// either way, so the trains sit on it as before.
    /// </summary>
    public sealed partial class RoadMeshBuilder
    {
        /// <summary>How long a joint between two beams is drawn, metres along.</summary>
        const float MaglevJointLength = 0.12f;

        /// <summary>
        /// An elevated maglev segment: its beams and piers, in place of the
        /// deck and its strips (<paramref name="piers"/> false: a bridge
        /// carries it, and the beams stand on its deck as on the ground).
        /// </summary>
        void AddMaglevViaduct(in Bezier3 centre, float length, CrossSection section, bool piers)
        {
            List<float> middles = TubeMiddles(section);
            float speed = MaglevSpeed(RailSections.RailOf(section) is RailCrossSection rail ? rail.Kind : RailKind.Maglev);
            bool trough = IsTrough(section);
            foreach (float middle in middles)
            {
                AddMaglevBeam(centre, length, middle, elevated: piers, speed, trough: trough);
            }

            if (piers && middles.Count > 0)
            {
                AddMaglevPiers(centre, length, middles, trough);
            }
        }

        /// <summary>
        /// An elevated maglev segment with planned spans (#1765), instead of its strips and <see cref="AddBridges"/>: on
        /// plain viaduct spans its beams are in the air on their own piers, one wherever the spans meet, as the designer
        /// keeps them off what is below; where no span is planned they stand on evenly spaced piers; a span of any other
        /// type keeps its own structure, with a slab on which the beams stand as on the ground.
        /// <paramref name="centre"/> is the segment's curve between its trims (from <paramref name="startT"/> to
        /// <paramref name="endT"/> of the whole curve, which <paramref name="path"/> follows).
        /// </summary>
        public void AddMaglevBridges(BridgePath path, in Bezier3 centre, float length, float startT, float endT, IReadOnlyList<BridgeSpan> spans, CrossSection section)
        {
            List<float> middles = TubeMiddles(section);
            if (spans == null || spans.Count == 0 || middles.Count == 0 || length <= 0f || path.Points.Length < 2) return;
            float speed = MaglevSpeed(RailSections.RailOf(section) is RailCrossSection rail ? rail.Kind : RailKind.Maglev);
            bool trough = IsTrough(section);
            float lift = AsphaltY + MaglevGuideway.UndersideHeight, range = math.max(1e-4f, endT - startT);
            AddBridges(path, spans, section.HalfWidth, carriedOnly: true, viaductDepth: -lift);

            // The stretches of the trimmed curve, 0 to 1: under each span its own, and what lies between two spans.
            var stretches = new List<(float From, float To, BridgeType? Type)>();
            float at = 0f;
            foreach (BridgeSpan span in spans)
            {
                float t0 = math.saturate((path.TAt(span.From) - startT) / range), t1 = math.saturate((path.TAt(span.To) - startT) / range);
                if (t0 > at + 1e-4f) stretches.Add((at, t0, null));
                if (t1 > t0 + 1e-4f) stretches.Add((t0, t1, span.Type));
                at = math.max(at, t1);
            }

            if (at < 1f - 1e-4f) stretches.Add((at, 1f, null));
            List<float> joints = TubeLineParts.SpanPylons(spans);
            bool onDeck = m_OnDeck;
            m_OnDeck = true;
            try
            {
                for (int i = 0; i < spans.Count; i++)
                {
                    BridgeSpan span = spans[i];
                    if (span.Type != BridgeType.Viaduct && !SpanMissing(i)) AddGuidewaySlab(path, span.From, span.To, new float2(-section.HalfWidth, section.HalfWidth));
                }

                var bands = new List<float>();
                foreach ((float from, float to, BridgeType? type) in stretches)
                {
                    if (InDeckGap(from, to)) continue;
                    bool elevated = type == null || type == BridgeType.Viaduct;
                    bands.Clear();
                    if (type == null)
                    {
                        // Piers of its own, evenly along the stretch.
                        float run = (to - from) * length;
                        int count = MaglevGuideway.PierCount(run);
                        for (int i = 0; i < count; i++) bands.Add(from * length + MaglevGuideway.PierAlong(i, count, run));
                        foreach (float d in bands) AddMaglevPier(centre, math.saturate(d / length), middles, trough);
                    }
                    else if (elevated)
                    {
                        foreach (float joint in joints)
                        {
                            float t = (path.TAt(joint) - startT) / range;
                            if (t >= from - 1e-4f && t < to - 1e-4f) bands.Add(math.saturate(t) * length);
                        }
                    }

                    foreach (float middle in middles) AddMaglevBeam(centre, length, middle, elevated, speed, trough: trough, t0: from, t1: to, joints: bands);
                }

                foreach (float joint in joints)
                {
                    float t = (path.TAt(joint) - startT) / range;
                    if (t < -1e-3f || t > 1f + 1e-3f || AddPlacedPier(path, joint, -lift, section.HalfWidth, PavementSubMesh)) continue; // #1765: as the street below needs it
                    AddMaglevPier(centre, math.saturate(t), middles, trough);
                }
            }
            finally
            {
                m_OnDeck = onDeck;
            }
        }

        /// <summary>Whether span <paramref name="i"/> of a bridge is not there to stand on: open for a boat, or not built yet, fallen or taken down (#1765).</summary>
        bool SpanMissing(int i) => OpenSpans.Contains(i) || (Stages is { } stages && !stages.Stands(i));

        /// <summary>
        /// One track's beam along a section, <paramref name="middle"/> to the
        /// right of its centre line: concrete, or steel for a switch's bending
        /// beam (<paramref name="beamSubMesh"/>); a T-topped beam, or a trough
        /// (<paramref name="trough"/>, #1178). Near, with all its parts; far off,
        /// one plain box swept in long steps (levels of detail, #1178). From
        /// <paramref name="t0"/> to <paramref name="t1"/> of the section, with the
        /// joints between beams at <paramref name="joints"/> metres along it
        /// (left out: over evenly spaced piers).
        /// </summary>
        void AddMaglevBeam(in Bezier3 centre, float length, float middle, bool elevated, float speedMs, int beamSubMesh = ConcreteSubMesh, bool trough = false,
            float t0 = 0f, float t1 = 1f, IReadOnlyList<float> joints = null)
        {
            BeginLevelOfDetail(far: true);
            SweepMaglev(centre, t0, t1, length, middle, MaglevGuideway.CoarseOutline(elevated, trough), closed: true, beamSubMesh, speedMs, MaglevGuideway.CoarseStep);
            EndLevelOfDetail();
            BeginLevelOfDetail(far: false);
            try
            {
                if (trough)
                {
                    AddMaglevTrough(centre, length, middle, elevated, speedMs, beamSubMesh, t0, t1, joints);
                    return;
                }

                AddMaglevTBeam(centre, length, middle, elevated, speedMs, beamSubMesh, t0, t1, joints);
            }
            finally
            {
                EndLevelOfDetail();
            }
        }

        /// <summary>The trough (#1178): its U-shaped channel, the coil panels on its walls' inner faces, and joints over its piers.</summary>
        void AddMaglevTrough(in Bezier3 centre, float length, float middle, bool elevated, float speedMs, int beamSubMesh, float t0, float t1, IReadOnlyList<float> joints)
        {
            SweepMaglev(centre, t0, t1, length, middle, MaglevGuideway.TroughOutline(elevated), closed: elevated, beamSubMesh, speedMs);
            SweepMaglev(centre, t0, t1, length, middle, MaglevGuideway.CoilPanel(-1), closed: false, RailSubMesh, speedMs);
            SweepMaglev(centre, t0, t1, length, middle, MaglevGuideway.CoilPanel(1), closed: false, RailSubMesh, speedMs);
            if (!elevated) return;
            float w = MaglevGuideway.TroughOuterHalfWidth + 0.01f, top = MaglevGuideway.TroughWallTop + 0.01f;
            (float X, float Y)[] band = { (-w, top - 0.4f), (-w, top), (w, top), (w, top - 0.4f) };
            foreach (float d in joints ?? MaglevJoints(length))
            {
                SweepMaglev(centre, (d - MaglevJointLength * 0.5f) / length, (d + MaglevJointLength * 0.5f) / length, length, middle, band,
                    closed: false, RailSubMesh, speedMs);
            }
        }

        /// <summary>The T-topped beam (#1178): its outline, stator packs, guidance rails and joints over its piers.</summary>
        void AddMaglevTBeam(in Bezier3 centre, float length, float middle, bool elevated, float speedMs, int beamSubMesh, float t0, float t1, IReadOnlyList<float> joints)
        {
            (float X, float Y)[] outline = MaglevGuideway.Outline(elevated);
            SweepMaglev(centre, t0, t1, length, middle, outline, closed: elevated, beamSubMesh, speedMs);

            // The stator packs under the lips, and the guidance rails on their outer faces: dark steel.
            float lip = MaglevGuideway.RunningHeight - MaglevGuideway.LipDepth;
            float rail = MaglevGuideway.TopHalfWidth + MaglevGuideway.GuidanceRailThickness;
            foreach (float side in new[] { -1f, 1f })
            {
                float inner = side * MaglevGuideway.StatorInner, outer = side * MaglevGuideway.StatorOuter;
                // Clockwise as the beam's outline: down its right face, back along its underside, up its left face.
                (float X, float Y)[] stator = side < 0f
                    ? new[] { (inner, lip), (inner, lip - MaglevGuideway.StatorDepth), (outer, lip - MaglevGuideway.StatorDepth), (outer, lip) }
                    : new[] { (outer, lip), (outer, lip - MaglevGuideway.StatorDepth), (inner, lip - MaglevGuideway.StatorDepth), (inner, lip) };
                SweepMaglev(centre, t0, t1, length, middle, stator, closed: false, RailSubMesh, speedMs);
                (float X, float Y)[] guide = side < 0f
                    ? new[] { (-rail, lip + 0.05f), (-rail, MaglevGuideway.RunningHeight - 0.05f) }
                    : new[] { (rail, MaglevGuideway.RunningHeight - 0.05f), (rail, lip + 0.05f) };
                SweepMaglev(centre, t0, t1, length, middle, guide, closed: false, RailSubMesh, speedMs);
            }

            // Joints between the beams, over each pier: a thin dark band round the top.
            if (elevated)
            {
                (float X, float Y)[] band =
                {
                    (-MaglevGuideway.TopHalfWidth - 0.01f, lip), (-MaglevGuideway.TopHalfWidth - 0.01f, MaglevGuideway.RunningHeight + 0.01f),
                    (MaglevGuideway.TopHalfWidth + 0.01f, MaglevGuideway.RunningHeight + 0.01f), (MaglevGuideway.TopHalfWidth + 0.01f, lip),
                };
                foreach (float d in joints ?? MaglevJoints(length))
                {
                    SweepMaglev(centre, (d - MaglevJointLength * 0.5f) / length, (d + MaglevJointLength * 0.5f) / length, length, middle, band,
                        closed: false, RailSubMesh, speedMs);
                }
            }
        }

        /// <summary>The joints of a beam on evenly spaced piers, metres along it.</summary>
        static List<float> MaglevJoints(float length)
        {
            int piers = MaglevGuideway.PierCount(length);
            var joints = new List<float>(piers);
            for (int i = 0; i < piers; i++) joints.Add(MaglevGuideway.PierAlong(i, piers, length));
            return joints;
        }

        /// <summary>
        /// Sweeps an outline along the section from <paramref name="t0"/> to
        /// <paramref name="t1"/>, about every 3 m, banked into its curves:
        /// each edge of the outline a strip facing out, and the last point
        /// joined to the first where <paramref name="closed"/>; in steps of
        /// <paramref name="step"/> metres instead (the far level of detail).
        /// </summary>
        void SweepMaglev(in Bezier3 centre, float t0, float t1, float length, float middle, (float X, float Y)[] outline, bool closed, int subMesh, float speedMs, float step = 3f)
        {
            int steps = math.max(1, (int)math.ceil(length * (t1 - t0) / step));
            int edges = closed ? outline.Length : outline.Length - 1;
            var previous = new float3[outline.Length];
            var current = new float3[outline.Length];
            for (int i = 0; i <= steps; i++)
            {
                float t = math.lerp(t0, t1, i / (float)steps);
                float3 p = centre.Position(t);
                p.y = m_OnDeck ? p.y : 0f;
                float3 r = centre.Right(t);
                float bank = MaglevGuideway.BankRadians(CurvatureAt(centre, t), speedMs);
                for (int k = 0; k < outline.Length; k++)
                {
                    MaglevGuideway.Bank(outline[k].X, outline[k].Y, bank, out float bx, out float by);
                    current[k] = p + r * (middle + bx) + Up(AsphaltY + by);
                }

                if (i > 0)
                {
                    for (int k = 0; k < edges; k++)
                    {
                        int j = (k + 1) % outline.Length;
                        float2 a = new float2(outline[k].X, outline[k].Y), b = new float2(outline[j].X, outline[j].Y);
                        // Outward: the outline runs clockwise (up the left side, over, down the right), unbanked here; the bank is small.
                        float2 n2 = math.normalizesafe(new float2(-(b.y - a.y), b.x - a.x));
                        float3 normal = math.normalizesafe(r * n2.x + new float3(0f, n2.y, 0f));
                        AddQuadFacing(subMesh, previous[k], current[k], current[j], previous[j], normal);
                    }
                }

                (previous, current) = (current, previous);
            }
        }

        /// <summary>The speed a guideway kind's curves are banked for (its design speed), m/s; 0 for any other kind.</summary>
        static float MaglevSpeed(RailKind kind) =>
            RailRules.Current.LookOf(kind) == TrackLook.Guideway ? RailRules.Current.Kind(kind).DesignSpeed : 0f;

        /// <summary>The curvature of a section's centre line on the map at <paramref name="t"/> (1 / radius, positive turning right).</summary>
        static float CurvatureAt(in Bezier3 c, float t)
        {
            float3 d = c.Derivative(t);
            float3 dd = 6f * (1f - t) * (c.C - 2f * c.B + c.A) + 6f * t * (c.D - 2f * c.C + c.B);
            return MaglevGuideway.Curvature(d.x, d.z, dd.x, dd.z);
        }

        /// <summary>
        /// The piers under an elevated guideway, evenly along it, where there
        /// is room under the beam: a single column under each beam, or under a
        /// double line one column between the beams carrying a crosshead under both.
        /// </summary>
        void AddMaglevPiers(in Bezier3 centre, float length, List<float> middles, bool trough = false)
        {
            foreach (float along in MaglevJoints(length)) AddMaglevPier(centre, math.saturate(along / length), middles, trough);
        }

        /// <summary>One pier of an elevated guideway at <paramref name="t"/> of its curve (<see cref="AddMaglevPiers"/>).</summary>
        void AddMaglevPier(in Bezier3 centre, float t, List<float> middles, bool trough)
        {
            float lo = middles[0], hi = middles[0];
            foreach (float m in middles)
            {
                lo = math.min(lo, m);
                hi = math.max(hi, m);
            }

            float3 p = centre.Position(t);
            float3 along = centre.Direction(t);
            float3 right = centre.Right(t);
            float underside = p.y + AsphaltY + MaglevGuideway.UndersideHeight;
            float3 mid = p + right * ((lo + hi) * 0.5f);
            float ground = MapSession.GroundHeight(mid.x, mid.z);
            if (MaglevGuideway.PierHeight(underside, ground) <= 0f) return;
            float top = underside;
            if (middles.Count > 1)
            {
                top = underside - MaglevGuideway.CrossheadDepth;
                float3 halfAcross = right * ((hi - lo) * 0.5f + MaglevGuideway.CrossheadReach + (trough ? MaglevGuideway.TroughOuterHalfWidth - MaglevGuideway.TopHalfWidth : 0f));
                float3 halfAlong = along * MaglevGuideway.CrossheadHalfAlong;
                if (PiersWhole) // it comes last while the bridge is built (#1765)
                {
                    AddBox(PavementSubMesh, new float3(mid.x, 0f, mid.z), halfAlong, halfAcross, math.max(ground, top), underside);
                    AddCapUnderside(mid, halfAlong, halfAcross, math.max(ground, top));
                }

                if (top <= ground) return;
            }

            AddBox(PavementSubMesh, new float3(mid.x, 0f, mid.z), along * MaglevGuideway.ColumnHalfAlong, right * MaglevGuideway.ColumnHalfAcross, ground - 0.5f, PierTop(ground - 0.5f, top));
        }

        /// <summary>Whether a section is track drawn as a maglev guideway in the rules in force (#1178).</summary>
        public static bool IsMaglevGuideway(CrossSection section) => TrackLookOf(section) == TrackLook.Guideway;

        /// <summary>Whether a section is maglev track laid as a trough (#1178).</summary>
        public static bool IsTrough(CrossSection section) =>
            section != null && section.Network == TrackNetwork.Rail && RailSections.RailOf(section) is RailCrossSection rail && rail.Trough;

        /// <summary>Whether every arm of a junction is maglev guideway.</summary>
        static bool MaglevOnly(List<JunctionArm> arms)
        {
            foreach (JunctionArm arm in arms)
            {
                if (TrackLookOf(arm.Section) != TrackLook.Guideway) return false;
            }

            return arms.Count > 0;
        }

        // ------------------------------------------------------------------ switches and ends (#1178)

        /// <summary>
        /// The guideway through a junction of maglev track, from its railway
        /// turns (their curves, and whether each takes a switch's diverging
        /// road): each track's beam once, and at a switch a single steel beam
        /// that bends, drawn lined up with the straight road and standing on
        /// its drives, not two beams lying over each other
        /// (<see cref="MaglevGuideway.BeamsThrough"/>). With
        /// <paramref name="deck"/> at the curves' own heights, in the air; as a
        /// trough with <paramref name="trough"/> (#1178).
        /// </summary>
        public void AddMaglevThrough(List<(Bezier3 Curve, bool Diverging)> turns, bool deck, bool trough = false)
        {
            if (turns == null || turns.Count == 0)
            {
                return;
            }

            var tracks = new List<SleeperTrack>(turns.Count);
            foreach ((Bezier3 curve, bool diverging) in turns)
            {
                var path = new List<System.Numerics.Vector3>(9);
                for (int i = 0; i <= 8; i++)
                {
                    float3 p = curve.Position(i / 8f);
                    path.Add(new System.Numerics.Vector3(p.x, p.y, p.z));
                }

                tracks.Add(new SleeperTrack { Path = path, Diverging = diverging, GaugeMetres = 1.435f });
            }

            bool onDeck = m_OnDeck;
            m_OnDeck = deck;
            try
            {
                float speed = MaglevSpeed(RailKind.Maglev);
                foreach (MaglevGuideway.ThroughBeam beam in MaglevGuideway.BeamsThrough(tracks))
                {
                    Bezier3 curve = turns[beam.Track].Curve;
                    float length = math.max(0.1f, curve.Length());
                    if (!beam.Switch)
                    {
                        AddMaglevBeam(curve, length, 0f, elevated: deck, speed, trough: trough);
                        continue;
                    }

                    AddMaglevBeam(curve, length, 0f, elevated: deck, speed, RailSubMesh, trough);
                    BeginLevelOfDetail(far: false);
                    AddMaglevDrives(curve, length, deck, trough);
                    EndLevelOfDetail();
                }
            }
            finally
            {
                m_OnDeck = onDeck;
            }
        }

        /// <summary>
        /// The drives a switch's beam stands on, evenly along it: in the air
        /// each a steel head under the beam on its own column down to the
        /// ground; on the ground a low steel housing on each side of the beam.
        /// </summary>
        void AddMaglevDrives(in Bezier3 curve, float length, bool deck, bool trough = false)
        {
            float halfWidth = MaglevGuideway.HalfWidth(trough);
            int count = MaglevGuideway.SwitchDrives(length);
            for (int i = 0; i < count; i++)
            {
                float t = math.saturate(MaglevGuideway.DriveAlong(i, count, length) / length);
                float3 p = curve.Position(t);
                float3 along = curve.Direction(t) * MaglevGuideway.DriveHalfAlong;
                float3 right = curve.Right(t);
                if (!deck)
                {
                    foreach (float side in new[] { -1f, 1f })
                    {
                        float3 at = p + right * (side * (halfWidth + MaglevGuideway.DriveHalfAcross));
                        float g = MapSession.GroundHeight(at.x, at.z);
                        AddBox(RailSubMesh, new float3(at.x, 0f, at.z), along, right * MaglevGuideway.DriveHalfAcross, g, g + AsphaltY + MaglevGuideway.DriveHeight);
                    }

                    continue;
                }

                float underside = p.y + AsphaltY + MaglevGuideway.UndersideHeight;
                float head = underside - MaglevGuideway.DriveHeight;
                AddBox(RailSubMesh, new float3(p.x, 0f, p.z), along, right * (MaglevGuideway.FootHalfWidth + MaglevGuideway.DriveHalfAcross), head, underside);
                float ground = MapSession.GroundHeight(p.x, p.z);
                if (MaglevGuideway.PierHeight(head, ground) > 0f)
                {
                    AddBox(PavementSubMesh, new float3(p.x, 0f, p.z), curve.Direction(t) * MaglevGuideway.ColumnHalfAlong, right * MaglevGuideway.ColumnHalfAcross,
                        ground - 0.5f, head);
                }
            }
        }

        /// <summary>
        /// Where a maglev's guideway ends with nothing beyond (a junction of
        /// one arm), a closed concrete end block on the last metres of each
        /// beam, standing over the running surface, instead of a buffer stop
        /// (<see cref="OpenSquare.Core.Rail.TrackEnds.EndPieceFor"/> gives none).
        /// </summary>
        void AddMaglevEnd(JunctionArm arm, bool deck)
        {
            if (arm.Section == null)
            {
                return;
            }

            float3 dir = math.normalizesafe(new float3(arm.Direction.x, 0f, arm.Direction.z), new float3(0f, 0f, 1f));
            float3 right = Bezier3.RightOf(dir);
            float3 halfAlong = dir * (MaglevGuideway.EndBlockLength * 0.5f);
            bool trough = IsTrough(arm.Section);   // #1178: across the trough's walls
            float3 halfAcross = right * (MaglevGuideway.HalfWidth(trough) + MaglevGuideway.EndBlockOverhang);
            for (int k = 0; k < arm.Section.Lanes.Count; k++)
            {
                if (arm.Section.Lanes[k].Type != LaneType.Rail) continue;
                float2 edges = arm.Section.LaneEdges(k);
                float3 at = arm.End + right * ((edges.x + edges.y) * 0.5f) + halfAlong;
                // In the air at the beam's own height; on the ground standing on it, as the beam does.
                float baseY = deck ? arm.End.y : MapSession.GroundHeight(at.x, at.z);
                float top = baseY + AsphaltY + (trough ? MaglevGuideway.TroughWallTop : MaglevGuideway.RunningHeight) + MaglevGuideway.EndBlockRise;
                float bottom = deck ? baseY + AsphaltY + MaglevGuideway.UndersideHeight : baseY;
                AddBox(ConcreteSubMesh, new float3(at.x, 0f, at.z), halfAlong, halfAcross, bottom, top);
                AddCapTop(at, halfAlong, halfAcross, top);
            }
        }

        /// <summary>The top of a box, facing up.</summary>
        void AddCapTop(float3 mid, float3 halfAlong, float3 halfAcross, float y)
        {
            bool onDeck = m_OnDeck;
            m_OnDeck = true;
            float3 c = new float3(mid.x, y, mid.z);
            AddQuadUp(ConcreteSubMesh, c - halfAlong - halfAcross, c + halfAlong - halfAcross, c + halfAlong + halfAcross, c - halfAlong + halfAcross);
            m_OnDeck = onDeck;
        }

        /// <summary>The underside of a crosshead, facing down.</summary>
        void AddCapUnderside(float3 mid, float3 halfAlong, float3 halfAcross, float y)
        {
            bool onDeck = m_OnDeck;
            m_OnDeck = true;
            float3 c = new float3(mid.x, y, mid.z);
            AddQuadDown(PavementSubMesh, c - halfAlong - halfAcross, c + halfAlong - halfAcross, c + halfAlong + halfAcross, c - halfAlong + halfAcross);
            m_OnDeck = onDeck;
        }
    }
}
