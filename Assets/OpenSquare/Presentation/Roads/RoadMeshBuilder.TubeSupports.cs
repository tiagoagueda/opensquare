using System.Collections.Generic;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Simulation.Roads;
using Unity.Mathematics;

namespace OpenSquare.Presentation.Roads
{
    /// <summary>
    /// What holds a vacuum tube up and stands along it (#1179): no track bed
    /// and no deck, but twin tubes on shared pylons (a column, or a portal
    /// under a wide pair, with a cross-head and a saddle under each tube) where
    /// the line is in the air, a low concrete plinth where it is near the
    /// ground, and nothing where it is below it (the tunnel's bore is drawn by
    /// TunnelPresenter). Along the line, vacuum pump stations beside it joined
    /// by a pipe, and emergency exits: an airlock door with a stair down from
    /// the pylons or a ladder down from the plinth. Where they go is
    /// <see cref="TubeLineParts"/> (Unity-free, tested); this only draws them,
    /// in the segment's own mesh, so they are batched with the road chunks as
    /// piers are. The tubes themselves are RoadMeshBuilder.Guideways.cs.
    /// </summary>
    public sealed partial class RoadMeshBuilder
    {
        /// <summary>
        /// The tube's radius and how high its underside stands over the formation,
        /// metres, from the tube's profile (<see cref="TubeProfile"/>): what the
        /// saddles and the plinth are sized to. The underside is below the
        /// formation (0.3 m): the tube's floor is at the running level, its round
        /// bottom under it.
        /// </summary>
        static (float radius, float underside) TubeSize() => (TubeProfile.Radius, TubeProfile.CentreHeight - TubeProfile.Radius);

        /// <summary>The plinth reaches this far past the tubes on each side, metres.</summary>
        const float PlinthMargin = 0.4f;

        /// <summary>
        /// The plinth's top over the formation, metres: the round tubes' bottoms
        /// (<see cref="TubeSize"/>, just under the formation) are bedded in it, so
        /// it stands clear of the ground rather than lying buried under the tubes.
        /// </summary>
        const float PlinthRise = 0.3f;

        /// <summary>A pylon's cross-head and column, half their size along the line and the column's across, metres.</summary>
        const float PylonHalfAlong = 0.7f, ColumnHalfAcross = 0.9f;

        /// <summary>A pair of tubes this wide or wider stands on a portal of two columns, not one, metres.</summary>
        const float PortalFrom = 14f;

        /// <summary>A pump station: half its length along the line and its depth, its height, and its gap from the tube, metres.</summary>
        const float PumpHalfAlong = 5f, PumpHalfAcross = 4f, PumpHeight = 4.5f, PumpGap = 8f, PipeHalf = 0.35f;

        /// <summary>An exit's stair tower, half its side, metres.</summary>
        const float StairHalf = 1.6f;

        /// <summary>Whether a section is drawn as a vacuum tube: tubes on pylons or a plinth, not track on a bed.</summary>
        internal static bool IsTube(CrossSection section) => TrackLookOf(section) == TrackLook.Tube;

        /// <summary>The tubes' centres across a section, metres to the right of its centre line: one a track.</summary>
        static List<float> TubeMiddles(CrossSection section)
        {
            var middles = new List<float>();
            for (int k = 0; k < section.Lanes.Count; k++)
            {
                if (section.Lanes[k].Type != LaneType.Rail) continue;
                float2 edges = section.LaneEdges(k);
                middles.Add((edges.x + edges.y) * 0.5f);
            }

            return middles;
        }

        /// <summary>The outer faces of the outermost tubes, metres to the right of the centre line (lo negative, to the left).</summary>
        static float2 TubeReach(List<float> middles, float radius)
        {
            float lo = float.MaxValue, hi = float.MinValue;
            foreach (float m in middles)
            {
                lo = math.min(lo, m);
                hi = math.max(hi, m);
            }

            return new float2(lo - radius, hi + radius);
        }

        /// <summary>
        /// The supports and parts of a segment of tube, from <see cref="AddSegment(in Bezier3, float, CrossSection, bool, bool)"/>:
        /// the plinth where it is near the ground, pylons where it is in the air
        /// (evenly, unless <paramref name="pylons"/> is false: its bridge spans
        /// place them, <see cref="AddTubeBridges"/>), and its pumps and exits.
        /// </summary>
        void AddTubeSupports(in Bezier3 centre, float length, CrossSection section, bool pylons)
        {
            List<float> middles = TubeMiddles(section);
            if (middles.Count == 0 || length <= 0f) return;
            (float radius, float underside) = TubeSize();
            float2 reach = TubeReach(middles, radius);
            AddTubePlinth(centre, length, reach.x - PlinthMargin, reach.y + PlinthMargin, underside);

            // The rest at absolute heights: on the ground the line's points take the ground's.
            bool deck = m_OnDeck;
            int n = math.max(2, (int)math.ceil(length / 3f)) + 1;
            var points = new float3[n];
            for (int k = 0; k < n; k++)
            {
                float3 p = centre.Position(k / (float)(n - 1));
                if (!deck) p.y = Ground(p);
                points[k] = p;
            }

            var path = new BridgePath(points);
            m_OnDeck = true;
            try
            {
                if (deck && pylons)
                {
                    foreach (float along in TubeLineParts.Pylons(path.Length))
                    {
                        AddTubePylon(path.PositionAt(along), path.DirectionAt(along), reach, middles, radius, underside);
                    }
                }

                AddTubeParts(path, reach, underside, radius);
            }
            finally
            {
                m_OnDeck = deck;
            }
        }

        /// <summary>
        /// A tube's bridges along <paramref name="path"/> (its segment's whole
        /// curve), instead of <see cref="AddBridges"/>: on plain viaduct spans a
        /// pylon wherever a pier would stand (the designer keeps them off what
        /// is below); a span of any other type (a girder over a wide road, an
        /// arch, a cable-stayed or suspension span) keeps its own structure,
        /// with a slab under the tubes where a deck would be.
        /// </summary>
        public void AddTubeBridges(BridgePath path, IReadOnlyList<BridgeSpan> spans, CrossSection section)
        {
            List<float> middles = TubeMiddles(section);
            if (spans == null || spans.Count == 0 || middles.Count == 0 || path.Points.Length < 2) return;
            (float radius, float underside) = TubeSize();
            float2 reach = TubeReach(middles, radius);
            // Every span is passed on, so cables and towers know what lies beside them; the plain ones are left to the pylons.
            AddBridges(path, spans, section.HalfWidth, carriedOnly: true, viaductDepth: 0f);
            bool onDeck = m_OnDeck;
            m_OnDeck = true;
            try
            {
                for (int i = 0; i < spans.Count; i++)
                {
                    BridgeSpan span = spans[i];
                    if (span.Type != BridgeType.Viaduct && !SpanMissing(i)) AddGuidewaySlab(path, span.From, span.To, reach);
                }

                foreach (float along in TubeLineParts.SpanPylons(spans))
                {
                    float3 p = path.PositionAt(along), direction = path.DirectionAt(along);
                    if (!AddPlacedPier(path, along, -AsphaltY, section.HalfWidth, PavementSubMesh)) AddTubePylon(p, direction, reach, middles, radius, underside);
                    else if (PiersWhole) AddTubeSaddles(p, direction, middles, radius, underside); // on a pier placed for the street below (#1765)
                }
            }
            finally
            {
                m_OnDeck = onDeck;
            }
        }

        /// <summary>
        /// One pylon at the line's point <paramref name="p"/> (its formation
        /// height): a cross-head under the tubes, a saddle under each, and a
        /// column (a portal under a wide pair) down to its footing in the ground.
        /// Nothing where the tube is too low for one (it lies on its plinth).
        /// While it is built the columns rise as a bridge's piers do (<see cref="Stages"/>), and the head comes last.
        /// </summary>
        void AddTubePylon(float3 p, float3 direction, float2 reach, List<float> middles, float radius, float underside)
        {
            float3 right = Bezier3.RightOf(direction);
            float formation = p.y + AsphaltY;
            float3 c = p + right * ((reach.x + reach.y) * 0.5f);
            float ground = Ground(c);
            if (TubeLineParts.BedAt(formation, ground) != TubeBed.Pylon) return;

            TubePylon pylon = TubeLineParts.Pylon(formation, ground);
            float3 along = direction * PylonHalfAlong;
            if (PiersWhole)
            {
                AddSolid(PavementSubMesh, c, along, right * ((reach.y - reach.x) * 0.5f), pylon.Top, formation);
                AddTubeSaddles(p, direction, middles, radius, underside);
            }

            if (reach.y - reach.x < PortalFrom)
            {
                AddBox(PavementSubMesh, c, along * 0.85f, right * ColumnHalfAcross, pylon.Bottom, PierTop(pylon.Bottom, pylon.Top));
                return;
            }

            foreach (float x in new[] { reach.x + ColumnHalfAcross * 1.5f, reach.y - ColumnHalfAcross * 1.5f })
            {
                float3 q = p + right * x;
                TubePylon leg = TubeLineParts.Pylon(formation, Ground(q));
                if (leg.Stands) AddBox(PavementSubMesh, q, along * 0.85f, right * ColumnHalfAcross, leg.Bottom, PierTop(leg.Bottom, leg.Top));
            }
        }

        /// <summary>The saddle under each tube where a pier or pylon stands.</summary>
        void AddTubeSaddles(float3 p, float3 direction, List<float> middles, float radius, float underside)
        {
            float3 right = Bezier3.RightOf(direction), along = direction * (PylonHalfAlong * 0.8f);
            float formation = p.y + AsphaltY;
            foreach (float m in middles) AddSolid(PavementSubMesh, p + right * m, along, right * (radius * 0.6f), formation, formation + underside + 0.25f);
        }

        /// <summary>
        /// The low plinth under the tubes, from <paramref name="lo"/> to
        /// <paramref name="hi"/> across, its top where the tubes rest: along the
        /// whole segment on the ground, and on a viaduct's segment only where it
        /// runs near the ground (its ramps' foot).
        /// </summary>
        void AddTubePlinth(in Bezier3 centre, float length, float lo, float hi, float underside)
        {
            int steps = math.max(1, (int)math.ceil(length / 3f));
            float top = AsphaltY + math.max(underside, PlinthRise);
            for (int i = 0; i < steps; i++)
            {
                float t0 = i / (float)steps, t1 = (i + 1) / (float)steps;
                float3 p0 = centre.Position(t0), p1 = centre.Position(t1);
                if (m_OnDeck && (!OnPlinth(p0) || !OnPlinth(p1))) continue;
                if (!m_OnDeck)
                {
                    p0.y = 0f;
                    p1.y = 0f;
                }

                float3 r0 = centre.Right(t0), r1 = centre.Right(t1);
                AddQuadUp(ConcreteSubMesh, p0 + r0 * lo + Up(top), p0 + r0 * hi + Up(top), p1 + r1 * hi + Up(top), p1 + r1 * lo + Up(top));
                AddQuadFacing(PavementSubMesh, p0 + r0 * lo + Up(top), p1 + r1 * lo + Up(top), PlinthFoot(p1 + r1 * lo), PlinthFoot(p0 + r0 * lo), -r0);
                AddQuadFacing(PavementSubMesh, p0 + r0 * hi + Up(top), p1 + r1 * hi + Up(top), PlinthFoot(p1 + r1 * hi), PlinthFoot(p0 + r0 * hi), r0);
            }
        }

        /// <summary>Whether a point of a viaduct's line is near enough the ground for the plinth.</summary>
        static bool OnPlinth(float3 p) => TubeLineParts.BedAt(p.y + AsphaltY, Ground(p)) == TubeBed.Plinth;

        /// <summary>The plinth's foot under a point: a little into the ground (on the ground, as an offset; on a viaduct's segment, absolute).</summary>
        float3 PlinthFoot(float3 p) => m_OnDeck ? new float3(p.x, Ground(p) - 0.3f, p.z) : new float3(p.x, -0.3f, p.z);

        /// <summary>
        /// A slab under tubes or a maglev's beams along a span that carries them on its own structure (a girder, an arch,
        /// cables): its top is the formation, its underside where a road's deck would have its own.
        /// </summary>
        void AddGuidewaySlab(BridgePath path, float from, float to, float2 reach)
        {
            int steps = math.max(1, (int)math.ceil((to - from) / 6f));
            for (int i = 0; i < steps; i++)
            {
                float a = math.lerp(from, to, i / (float)steps), b = math.lerp(from, to, (i + 1) / (float)steps);
                float3 pa = path.PositionAt(a) + Up(AsphaltY), pb = path.PositionAt(b) + Up(AsphaltY);
                float3 ra = Bezier3.RightOf(path.DirectionAt(a)), rb = Bezier3.RightOf(path.DirectionAt(b));
                float3 down = Up(-RoadEngineering.DeckDepth - AsphaltY);
                AddQuadUp(PavementSubMesh, pa + ra * reach.x, pa + ra * reach.y, pb + rb * reach.y, pb + rb * reach.x);
                AddQuadDown(PavementSubMesh, pa + ra * reach.x + down, pa + ra * reach.y + down, pb + rb * reach.y + down, pb + rb * reach.x + down);
                AddQuadFacing(PavementSubMesh, pa + ra * reach.x, pb + rb * reach.x, pb + rb * reach.x + down, pa + ra * reach.x + down, -ra);
                AddQuadFacing(PavementSubMesh, pa + ra * reach.y, pb + rb * reach.y, pb + rb * reach.y + down, pa + ra * reach.y + down, ra);
            }
        }

        /// <summary>The pump stations and emergency exits along a stretch of tube (absolute heights), where it is not below the ground.</summary>
        void AddTubeParts(BridgePath path, float2 reach, float underside, float radius)
        {
            var points = new List<System.Numerics.Vector3>(path.Points.Length);
            foreach (float3 p in path.Points) points.Add(new System.Numerics.Vector3(p.x, p.y, p.z));
            foreach (TubePart part in TubeLineParts.Parts(points))
            {
                float3 p = path.PositionAt(part.Along), direction = path.DirectionAt(part.Along);
                float formation = p.y + AsphaltY;
                TubeBed bed = TubeLineParts.BedAt(formation, Ground(p));
                if (bed == TubeBed.Below) continue;

                float3 side = Bezier3.RightOf(direction) * part.Side;
                float edge = part.Side > 0 ? reach.y : -reach.x;   // the outer tube's face, metres out on that side
                float axis = formation + underside + radius;       // the tube's centre height
                if (part.Kind == TubePartKind.PumpStation)
                {
                    // The pump house beside the line, and its pipe out to the tube at mid-height.
                    float3 house = p + side * (edge + PumpGap + PumpHalfAcross);
                    float floor = Ground(house);
                    AddSolid(PavementSubMesh, house, direction * PumpHalfAlong, side * PumpHalfAcross, floor - 0.3f, floor + PumpHeight);
                    float3 wall = p + side * (edge + PumpGap);
                    float outlet = floor + PumpHeight - 1f;
                    if (math.abs(axis - outlet) > 0.1f) AddBeam(RailSubMesh, new float3(wall.x, outlet, wall.z), new float3(wall.x, axis, wall.z), PipeHalf);
                    float3 tube = p + side * edge;
                    AddBeam(RailSubMesh, new float3(wall.x, axis, wall.z), new float3(tube.x, axis, tube.z), PipeHalf);
                    continue;
                }

                // An airlock door on the outer tube's side, then down to the ground: a stair tower from pylons, a ladder from the plinth.
                float3 door = p + side * (edge + 0.5f);
                AddSolid(RailSubMesh, door, direction * 1.2f, side * 0.5f, axis - 1.2f, axis + 1.2f);
                if (bed == TubeBed.Pylon)
                {
                    float3 tower = p + side * (edge + 1f + StairHalf);
                    AddSolid(PavementSubMesh, tower, direction * StairHalf, side * StairHalf, Ground(tower) - 0.3f, axis - 1.1f);
                }
                else
                {
                    foreach (float s in new[] { -0.25f, 0.25f })
                    {
                        float3 rail = p + side * (edge + 1.05f) + direction * s;
                        AddBeam(RailSubMesh, new float3(rail.x, axis - 1.2f, rail.z), new float3(rail.x, Ground(rail), rail.z), 0.04f);
                    }
                }
            }
        }

        /// <summary>An upright box with a roof, at absolute heights (as <see cref="AddBox"/>, which leaves the top open under a deck).</summary>
        void AddSolid(int subMesh, float3 centre, float3 halfAlong, float3 halfAcross, float bottom, float top)
        {
            if (top - bottom < 0.01f) return;
            AddBox(subMesh, centre, halfAlong, halfAcross, bottom, top);
            bool onDeck = m_OnDeck;
            m_OnDeck = true;
            float3 c = new float3(centre.x, top, centre.z);
            AddQuadUp(subMesh, c - halfAlong - halfAcross, c + halfAlong - halfAcross, c + halfAlong + halfAcross, c - halfAlong + halfAcross);
            m_OnDeck = onDeck;
        }
    }
}
