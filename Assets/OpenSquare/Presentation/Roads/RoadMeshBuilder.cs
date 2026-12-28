using System;
using System.Collections.Generic;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Rendering;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.Presentation.Roads
{
    /// <summary>
    /// Builds road meshes from road data, one sub-mesh per material: 0 asphalt,
    /// 1 pavement and kerbs, 2 road markings, then ballast, rails, grass and the
    /// other carriageway surfaces (concrete, setts, gravel, dirt).
    ///
    /// Shapes are built at ground level with heights as offsets; every vertex is
    /// then lifted onto the open map's terrain, so roads drape over hills. Until
    /// roads grade the ground under them, the offsets are generous enough that
    /// the terrain does not poke through on gentle slopes.
    /// </summary>
    public sealed partial class RoadMeshBuilder
    {
        public const int AsphaltSubMesh = 0;
        public const int PavementSubMesh = 1;
        public const int MarkingSubMesh = 2;

        /// <summary>Railway ballast, rails and sleepers, and grass under tram track of its own.</summary>
        public const int BallastSubMesh = 3, RailSubMesh = 4, GrassSubMesh = 5;

        /// <summary>Carriageways and other low strips not laid in asphalt (submesh 0): concrete, setts, gravel, dirt.</summary>
        public const int ConcreteSubMesh = 6, SettsSubMesh = 7, GravelSubMesh = 8, DirtSubMesh = 9;

        /// <summary>Block pavers and calçada, each with a pattern of its own (#1134); after the yellow markings (10).</summary>
        public const int PaversSubMesh = 11, CalcadaSubMesh = 12;

        /// <summary>Top of the rails above the strip they lie on, and how wide a rail head is drawn, metres.</summary>
        const float RailHeight = 0.16f, RailHalfWidth = 0.05f;

        /// <summary>Half a sleeper's width along the track; where sleepers lie and how long they are is <see cref="SleeperLayout"/> (#1176).</summary>
        const float SleeperHalfDepth = SleeperLayout.Depth * 0.5f;

        public const float AsphaltY = 0.25f;
        public const float PavementY = 0.4f;
        const float MarkingY = AsphaltY + RoadSurfaceOrder.MarkingLift;
        const float MarkingHalfWidth = 0.08f;

        readonly List<Vector3> m_Vertices = new List<Vector3>();
        readonly List<Vector3> m_Normals = new List<Vector3>();

        /// <summary>Texture coordinates, metres across and along the road being drawn (<see cref="m_PatternAlong"/>): the setts' pattern (#592) lies along it.</summary>
        readonly List<Vector2> m_Uvs = new List<Vector2>();
        float2 m_PatternAlong = new float2(0f, 1f);
        readonly List<int>[] m_Triangles =
        {
            new List<int>(), new List<int>(), new List<int>(), new List<int>(), new List<int>(),
            new List<int>(), new List<int>(), new List<int>(), new List<int>(), new List<int>(),
            new List<int>(), // 10: yellow markings (RoadMeshBuilder.Markings.cs)
            new List<int>(), new List<int>(), // 11, 12: block pavers and calçada (#1134)
            new List<int>(), // 13: the glass tube's glass (#1179, RoadMeshBuilder.Tubes.cs)
            new List<int>(), new List<int>(), new List<int>(), // 14 to 16: red, green and blue lanes (#1406, RoadMeshBuilder.LanePaint.cs)
            new List<int>(), new List<int>(), new List<int>(), new List<int>(), new List<int>(), new List<int>(), // 17 to 22: bridges (#1765, RoadMeshBuilder.BridgeParts.cs)
            new List<int>(), // 23: the water of canal bridges (RoadMeshBuilder.BridgeArches.cs)
        };

        /// <summary>While true, points carry their own heights (a viaduct deck) instead of being laid on the ground.</summary>
        bool m_OnDeck;

        /// <summary>Where the outer edge of a road stops: the ground, or the underside of a deck.</summary>
        float EdgeBottom => m_OnDeck ? -DeckEdgeDepth : 0f;

        public void Clear()
        {
            m_Vertices.Clear();
            m_Normals.Clear();
            m_Uvs.Clear();
            m_PatternAlong = new float2(0f, 1f);
            ForkWarps.Clear();
            SurfaceBias = 0f;
            DeckEdgeDepth = RoadEngineering.DeckDepth;
            m_PlateKind = NoPlate;
            m_TubeRuns.Clear();
            foreach (List<int> list in m_Triangles)
            {
                list.Clear();
            }

            ClearLevelsOfDetail();   // #1178
            OnTide?.Clear();
        }

        /// <summary>The vertices built so far, laid on the ground (tests read the mesh without making a Unity mesh).</summary>
        public IReadOnlyList<Vector3> Vertices => m_Vertices;

        /// <summary>The vertices' normals, for tests.</summary>
        public IReadOnlyList<Vector3> Normals => m_Normals;

        /// <summary>The triangles of one submesh so far, three indices into <see cref="Vertices"/> each.</summary>
        public IReadOnlyList<int> TrianglesOf(int subMesh) => NearTriangles(subMesh);   // as drawn near (#1178)

        public void ToMesh(Mesh mesh)
        {
            mesh.Clear();
            mesh.indexFormat = m_Vertices.Count > 65000
                ? UnityEngine.Rendering.IndexFormat.UInt32
                : UnityEngine.Rendering.IndexFormat.UInt16;
            mesh.SetVertices(m_Vertices);
            mesh.SetNormals(m_Normals);
            mesh.SetUVs(0, m_Uvs);
            mesh.subMeshCount = m_Triangles.Length;
            for (int i = 0; i < m_Triangles.Length; i++)
            {
                mesh.SetTriangles(NearTriangles(i), i, calculateBounds: false);   // the near level of detail (#1178)
            }

            mesh.RecalculateBounds();
        }

        // ------------------------------------------------------------------ segments

        /// <summary>A road strip of the original 12 m road along a centre line, between its junction trims.</summary>
        public void AddSegment(in Bezier3 centre, float length) =>
            AddSegment(centre, length, RoadPresets.Get(RoadPresets.LocalStreet));

        /// <summary>
        /// A road along a centre line, between its junction trims, strip by strip
        /// from its cross-section: carriageway strips at asphalt height, sidewalks,
        /// verges and medians raised behind kerbs, dashed lines between traffic lanes.
        /// </summary>
        public void AddSegment(in Bezier3 centre, float length, CrossSection section) => AddSegment(centre, length, section, deck: false);

        /// <summary>
        /// As <see cref="AddSegment(in Bezier3, float, CrossSection)"/>; with <paramref name="deck"/>
        /// the road is laid at the curve's own heights instead of on the ground, on
        /// a deck <see cref="RoadEngineering.DeckDepth"/> deep, with piers down to the
        /// ground wherever there is room under it (unless <paramref name="piers"/> is
        /// false: the bridge's own supports are drawn by <see cref="AddBridges"/>).
        /// </summary>
        public void AddSegment(in Bezier3 centre, float length, CrossSection section, bool deck, bool piers = true)
        {
            m_OnDeck = deck;
            try
            {
                // A maglev in the air is its beams on their own piers, with no deck (#1178, RoadMeshBuilder.Maglev.cs).
                if (deck && TrackLookOf(section) == OpenSquare.Core.Rail.TrackLook.Guideway)
                {
                    AddMaglevViaduct(centre, length, section, piers);
                    return;
                }

                // A vacuum tube has no track bed and no deck: its tubes stand on pylons or lie on a plinth (#1179, RoadMeshBuilder.TubeSupports.cs).
                bool tube = IsTube(section);
                AddSegmentStrips(centre, length, section, trackBed: !tube);
                if (tube)
                {
                    AddTubeSupports(centre, length, section, piers);
                }
                else if (deck)
                {
                    AddDeckUnderside(centre, length, section.HalfWidth, DeckEdgeDepth);
                    if (piers)
                    {
                        AddPiers(centre, length, section.HalfWidth);
                    }
                }
            }
            finally
            {
                m_OnDeck = false;
            }
        }

        /// <summary>A section's strips, lines and track; without <paramref name="trackBed"/> only its track (a vacuum tube's tubes, #1179).</summary>
        void AddSegmentStrips(in Bezier3 centre, float length, CrossSection section, bool trackBed = true)
        {
            PatternAlong(centre.D - centre.A);
            if (section.IsStairs)
            {
                AddStairs(centre, length, section); // #701, RoadMeshBuilder.Stairs.cs
                return;
            }

            int lanes = section.Lanes.Count;
            var edges = new float2[lanes];
            var raised = new bool[lanes];
            var subMesh = new int[lanes];
            for (int k = 0; k < lanes; k++)
            {
                LaneSpec lane = section.Lanes[k];
                edges[k] = section.LaneEdges(k);
                // Ballast lies low, like the carriageway: no kerbs between a railway's strips, nor in a tram corridor (#1134).
                raised[k] = IsRaisedStrip(section, k);
                // Raised strips are pavement behind kerbs; low ones (carriageway, shoulders, track) show their surface.
                subMesh[k] = StripSubMesh(section, k);
            }

            int steps = math.max(1, (int)math.ceil(length / 3f));
            // Where it bends tighter than it is wide, an edge on the inside stops at the bend's centre, so no slice folds over (#1202).
            SlicePoints(centre, steps);
            float3 previousP = default, previousR = default;
            for (int i = 0; i <= steps; i++)
            {
                float t = i / (float)steps;
                float3 p = m_SliceP[i];
                float3 r = m_SliceR[i];
                // An open movable span leaves its stretch of the deck to the moving leaves (#564, RoadMeshBuilder.Pockets.cs).
                if (trackBed && i > 0 && !InDeckGap((i - 1) / (float)steps, t))
                {
                    bool stops = StopShape != null; // a street round its tram stops (#1286, RoadMeshBuilder.Stops.cs)
                    if (stops) AddStopSlice(i, (i - 1) / (float)steps, t, edges, raised, subMesh);
                    for (int k = 0; k < lanes && !stops; k++)
                    {
                        // A turn pocket cut into a median (#563, RoadMeshBuilder.Pockets.cs).
                        if (raised[k] && Pockets.Count > 0 && PocketOf(k, out PocketCut cut) &&
                            AddPocketSlice(cut, (i - 1) / (float)steps, t, previousP, previousR, p, r, edges[k],
                                k > 0 && raised[k - 1], k < lanes - 1 && raised[k + 1], k == 0, k == lanes - 1, subMesh[k]))
                        {
                            continue;
                        }

                        AddLaneSlice(previousP, previousR, p, r, FitEdges(edges[k], i - 1), FitEdges(edges[k], i), raised[k],
                            k > 0 && raised[k - 1], k < lanes - 1 && raised[k + 1], k == 0, k == lanes - 1, subMesh[k]);
                    }
                }

                previousP = p;
                previousR = r;
            }

            if (Pockets.Count > 0) AddPocketMarkings(centre, length, section, edges);

            // Lines by the region's rules: centre, lane and edge lines (RoadMeshBuilder.Markings.cs, #1139).
            if (trackBed) AddLaneLines(centre, length, section, edges);
            if (trackBed) AddLanePaint(centre, length, section, edges, raised); // coloured lanes and parking bays (#1406, RoadMeshBuilder.LanePaint.cs)

            // Track: two rails on every track, on sleepers where it is a railway.
            float gauge = OpenSquare.Core.Rail.TrackGauges.OrStandard(section.TrackGaugeMm) / 1000f;
            OpenSquare.Core.Rail.TrackLook look = TrackLookOf(section);
            bool glazed = GlazedOf(section);
            for (int k = 0; k < lanes; k++)
            {
                LaneType type = section.Lanes[k].Type;
                if (!type.IsTrack())
                {
                    continue;
                }

                float middle = (edges[k].x + edges[k].y) * 0.5f;
                FollowStrip(k, Follow.Path); // spread round a central platform (#1286)
                if (type == LaneType.Rail && look != OpenSquare.Core.Rail.TrackLook.Ballasted)
                {
                    // A maglev's guideway beam or a vacuum tube (#420), not rails on sleepers.
                    AddGuidewayTrack(centre, length, middle, look, glazed, IsTrough(section));
                    continue;
                }
                Surface surface = section.Lanes[k].Surface;
                if (OpenSquare.Core.Rail.CentralRail.Is(section.TrackGaugeMm))
                {
                    // Guided tram track (#1261), in a street or of its own (#1283): one rail in the slab between two tyre paths, no sleepers.
                    AddCentralRail(centre, length, middle, surface, 0f, 1f);
                    continue;
                }

                TramRailBed bed = type == LaneType.Rail ? TramRailBed.Sleepers : RailBedOf(surface);
                if (bed == TramRailBed.Sleepers)
                {
                    // As long as the gauge needs, evenly spaced half a step in from each end, so they run on through the junctions (#1176).
                    float sleeperHalf = SleeperLayout.LengthFor(gauge) * 0.5f;
                    int count = SleeperLayout.Count(length);
                    for (int s = 0; s < count; s++)
                    {
                        float d = SleeperLayout.Along(s, length);
                        AddOffsetStrip(centre, (d - SleeperHalfDepth) / length, (d + SleeperHalfDepth) / length, middle, sleeperHalf,
                            AsphaltY + SleeperLayout.Top, PavementSubMesh);
                    }
                }

                // In the street the rails lie flush with the paving, in grass their heads show, on ballast they stand on their sleepers (#1134).
                float railTop = type == LaneType.Rail
                    ? AsphaltY + (surface == Surface.Asphalt || surface == Surface.Setts ? 0.01f : RailHeight)
                    : AsphaltY + RailTopOver(bed);
                // Gauntlet tram track (#1263) has four rails, each way's pair interlaced with the other's.
                OpenSquare.Core.Rail.TramTrackForm form = type == LaneType.LightRail
                    ? section.TramForm(k)
                    : OpenSquare.Core.Rail.TramTrackForm.Double;
                foreach (float across in OpenSquare.Core.Rail.TramForms.RailOffsets(gauge, form))
                {
                    AddOffsetStrip(centre, 0f, 1f, middle + across, RailHalfWidth, railTop, RailSubMesh, length);
                }
            }

            m_Follow = Follow.Nothing;
        }

        /// <summary>
        /// Track through a junction along a turn's own curve, so it follows the
        /// track's direction however the roads meet it: two rails, standing on
        /// the sleepers where the junction is all railway (<paramref name="onBallast"/>;
        /// the sleepers themselves are laid once for the whole junction,
        /// <see cref="AddSleepers"/>), flush with crossing panels a little wider
        /// than the track where it crosses a road (<paramref name="crossing"/>).
        /// </summary>
        const float CrossingPanelLift = 0.06f;

        public void AddTrackThrough(in Bezier3 curve, float gaugeMetres, bool onBallast, bool crossing) =>
            AddTrackThrough(curve, gaugeMetres, onBallast, crossing, deck: false, OpenSquare.Core.Rail.TrackLook.Ballasted);

        /// <summary>
        /// As <see cref="AddTrackThrough(in Bezier3, float, bool, bool)"/>; with
        /// <paramref name="deck"/> at the curve's own heights, on a junction in the
        /// air (a viaduct's joint, #837), and a maglev's beam or a vacuum tube
        /// instead of rails where <paramref name="look"/> says so, as along its segments.
        /// </summary>
        public void AddTrackThrough(in Bezier3 curve, float gaugeMetres, bool onBallast, bool crossing, bool deck, OpenSquare.Core.Rail.TrackLook look) =>
            AddTrackThrough(curve, gaugeMetres, onBallast, crossing, deck, look, glazed: false);

        /// <summary>As above; a vacuum tube of glass above where <paramref name="glazed"/> (#1179), as along its segments.</summary>
        public void AddTrackThrough(in Bezier3 curve, float gaugeMetres, bool onBallast, bool crossing, bool deck, OpenSquare.Core.Rail.TrackLook look, bool glazed)
        {
            bool onDeck = m_OnDeck;
            m_OnDeck = deck;
            try
            {
                float length = math.max(0.1f, curve.Length());
                if (look != OpenSquare.Core.Rail.TrackLook.Ballasted)
                {
                    AddGuidewayTrack(curve, length, 0f, look, glazed);
                    return;
                }

                AddRailsThrough(curve, length, gaugeMetres, onBallast, crossing);
            }
            finally
            {
                m_OnDeck = onDeck;
            }
        }

        /// <summary>What the last junction built was surfaced with: its plate's submesh, or one of these.</summary>
        int m_PlateKind = NoPlate;
        const int NoPlate = -1, CarriedThrough = -2;

        /// <summary>
        /// Whether a tram turn through the last junction built gets a band of its
        /// corridor's surface under its rails (#1134), and in which submesh: where
        /// the plate is of another surface. A junction its roads are carried
        /// through (a bend) has the corridor already. Where roads cross the
        /// tracks (<paramref name="roadsCross"/>), grass and ballast stop at the
        /// crossing and the road's surface carries on, so cars can cross.
        /// </summary>
        public bool TramBand(Surface corridor, bool roadsCross, out int subMesh)
        {
            subMesh = SurfaceSubMesh(corridor);
            if (m_PlateKind == CarriedThrough || m_PlateKind == subMesh)
            {
                return false;
            }

            return !roadsCross || SurfaceInfo.Of(corridor).Drivable;
        }

        /// <summary>
        /// The tram corridor's surface along a turn through a junction (#1134), as
        /// wide as the track's bed and a little proud of the plate, as a level
        /// crossing's panels are, so the rails over it lie flush in it. Call after
        /// <see cref="AddJunction(float3, List{JunctionArm}, bool)"/> and before the rails;
        /// nothing where <see cref="TramBand"/> says none is needed.
        /// </summary>
        public void AddTramBand(in Bezier3 curve, float gaugeMetres, Surface corridor, bool roadsCross, bool deck)
        {
            if (!TramBand(corridor, roadsCross, out int subMesh))
            {
                return;
            }

            bool onDeck = m_OnDeck;
            m_OnDeck = deck;
            try
            {
                float length = math.max(0.1f, curve.Length());
                PatternAlong(curve.D - curve.A);
                AddOffsetStrip(curve, 0f, 1f, 0f, TramBandHalfWidth(gaugeMetres), AsphaltY + CrossingPanelLift, subMesh, length);
            }
            finally
            {
                m_OnDeck = onDeck;
            }
        }

        /// <summary>Half the width of a tram track's bed through a junction, metres: about half its strip's 3.2 m at standard gauge; a central rail's tyre paths and a margin (#1261).</summary>
        public static float TramBandHalfWidth(float gaugeMetres) =>
            OpenSquare.Core.Rail.CentralRail.IsMetres(gaugeMetres) ? OpenSquare.Core.Rail.CentralRail.BandHalfWidth : gaugeMetres * 0.5f + 0.85f;

        /// <summary>
        /// Tram track with a central guide rail (#1261) along part of a curve, <paramref name="offset"/> metres to its
        /// right: the tyre paths each side in concrete where the corridor is not asphalt or concrete
        /// (<see cref="OpenSquare.Core.Rail.CentralRail.TyrePathSurface"/>), along the whole curve, and the rail
        /// in the middle from <paramref name="railFrom"/> to <paramref name="railTo"/> (shares of the curve: a
        /// switch's road the blade is not set for has none over the blade, <see cref="OpenSquare.Core.Rail.CentralRail.FixedRail"/>).
        /// </summary>
        void AddCentralRail(in Bezier3 curve, float length, float offset, Surface corridor, float railFrom, float railTo)
        {
            if (OpenSquare.Core.Rail.CentralRail.TyrePathSurface(corridor) is Surface paths)
            {
                int subMesh = SurfaceSubMesh(paths);
                float half = OpenSquare.Core.Rail.CentralRail.TyrePathWidth * 0.5f;
                foreach (float side in new[] { -1f, 1f })
                {
                    AddOffsetStrip(curve, 0f, 1f, offset + side * OpenSquare.Core.Rail.CentralRail.TyrePathOffset, half, AsphaltY + 0.012f, subMesh, length);
                }
            }

            if (railTo > railFrom)
            {
                AddOffsetStrip(curve, railFrom, railTo, offset, OpenSquare.Core.Rail.CentralRail.RailHalfWidth, AsphaltY + 0.03f, RailSubMesh, length);
            }
        }

        /// <summary>
        /// A tram turn with a central guide rail through a junction (#1261): its tyre paths and its rail, the rail
        /// only from <paramref name="railFrom"/> to <paramref name="railTo"/> (see <see cref="AddCentralRail"/>).
        /// With <paramref name="deck"/> at the curve's own heights.
        /// </summary>
        public void AddCentralRailThrough(in Bezier3 curve, Surface corridor, bool deck, float railFrom, float railTo)
        {
            bool onDeck = m_OnDeck;
            m_OnDeck = deck;
            try
            {
                AddCentralRail(curve, math.max(0.1f, curve.Length()), 0f, corridor, railFrom, railTo);
            }
            finally
            {
                m_OnDeck = onDeck;
            }
        }

        /// <summary>
        /// The sleepers and switch timbers through a railway junction
        /// (<see cref="SleeperLayout.Through"/>, #1176): the same size, height,
        /// material and spacing as along its segments, long timbers square to
        /// the straight road under both roads of a switch. With
        /// <paramref name="deck"/> at the track's own heights (a viaduct's joint).
        /// </summary>
        public void AddSleepers(IReadOnlyList<Sleeper> sleepers, bool deck)
        {
            bool onDeck = m_OnDeck;
            m_OnDeck = deck;
            try
            {
                float3 lift = Up(AsphaltY + SleeperLayout.Top);
                foreach (Sleeper sleeper in sleepers)
                {
                    sleeper.Corners(out System.Numerics.Vector3 a, out System.Numerics.Vector3 b, out System.Numerics.Vector3 c, out System.Numerics.Vector3 d);
                    AddQuadUp(PavementSubMesh, OnBed(a) + lift, OnBed(b) + lift, OnBed(c) + lift, OnBed(d) + lift);
                }
            }
            finally
            {
                m_OnDeck = onDeck;
            }
        }

        /// <summary>A point of a sleeper laid out by <see cref="SleeperLayout"/>: on the ground (its height is the ground's), or at its own height on a deck.</summary>
        float3 OnBed(System.Numerics.Vector3 p) => new float3(p.X, m_OnDeck ? p.Y : 0f, p.Z);

        void AddRailsThrough(in Bezier3 curve, float length, float gaugeMetres, bool onBallast, bool crossing)
        {
            if (OpenSquare.Core.Rail.CentralRail.IsMetres(gaugeMetres))
            {
                AddCentralRail(curve, length, 0f, Surface.Asphalt, 0f, 1f); // a central guide rail (#1261): one rail, no crossing panels
                return;
            }

            if (crossing && !onBallast)
            {
                // A little proud of the junction's plate: it is draped at its corners only, so it can rise between them.
                AddOffsetStrip(curve, 0f, 1f, 0f, gaugeMetres * 0.5f + 0.6f, AsphaltY + CrossingPanelLift, PavementSubMesh, length);
            }

            float railTop = AsphaltY + (onBallast ? RailHeight : CrossingPanelLift + 0.02f);
            foreach (float side in new[] { -0.5f, 0.5f })
            {
                AddOffsetStrip(curve, 0f, 1f, side * gaugeMetres, RailHalfWidth, railTop, RailSubMesh, length);
            }
        }

        // The points a road's strips are sliced at, and how far out to each side its edges may lie at each (#1202).
        float3[] m_SliceP = new float3[0], m_SliceR = new float3[0];
        float[] m_SliceX = new float[0], m_SliceZ = new float[0], m_SliceRx = new float[0], m_SliceRz = new float[0];
        float[] m_RightLimit = new float[0], m_LeftLimit = new float[0];

        /// <summary>
        /// The centre line's points at <paramref name="steps"/> + 1 even steps of t (on the ground, or at their
        /// own heights on a deck), their right-hand vectors, and the furthest a strip's edge may lie to each
        /// side of each: inside a bend tighter than the road is wide, its centre (<see cref="RoadStripShape.InnerLimits"/>).
        /// </summary>
        void SlicePoints(in Bezier3 centre, int steps)
        {
            int count = steps + 1;
            if (m_SliceP.Length < count)
            {
                int size = math.max(count, m_SliceP.Length * 2);
                m_SliceP = new float3[size];
                m_SliceR = new float3[size];
                m_SliceX = new float[size];
                m_SliceZ = new float[size];
                m_SliceRx = new float[size];
                m_SliceRz = new float[size];
                m_RightLimit = new float[size];
                m_LeftLimit = new float[size];
            }

            for (int i = 0; i < count; i++)
            {
                float t = i / (float)steps;
                float3 p = centre.Position(t);
                p.y = m_OnDeck ? p.y : 0f;
                float3 r = centre.Right(t);
                m_SliceP[i] = p;
                m_SliceR[i] = r;
                m_SliceX[i] = p.x;
                m_SliceZ[i] = p.z;
                m_SliceRx[i] = r.x;
                m_SliceRz[i] = r.z;
            }

            RoadStripShape.InnerLimits(m_SliceX, m_SliceZ, m_SliceRx, m_SliceRz, count, m_RightLimit, m_LeftLimit);
        }

        /// <summary>A strip's edges (offsets to the right) at slice point <paramref name="i"/>, kept within that point's limits.</summary>
        float2 FitEdges(float2 edge, int i) =>
            new float2(RoadStripShape.Fit(edge.x, m_RightLimit[i], m_LeftLimit[i]), RoadStripShape.Fit(edge.y, m_RightLimit[i], m_LeftLimit[i]));

        /// <summary>A flat strip along part of a curve (t0 to t1), offset sideways, at a height above the road's base.</summary>
        void AddOffsetStrip(in Bezier3 centre, float t0, float t1, float offset, float halfWidth, float y, int subMesh, float length = 0f)
        {
            int steps = length > 0f ? math.max(1, (int)math.ceil(length * (t1 - t0) / 3f)) : 1;
            for (int i = 0; i < steps; i++)
            {
                float a = math.lerp(t0, t1, i / (float)steps), b = math.lerp(t0, t1, (i + 1) / (float)steps);
                if (InDeckGap(a, b)) continue; // rails and sleepers part at an open movable span (#1765)
                float3 pa = centre.Position(a), pb = centre.Position(b);
                float3 ra = centre.Right(a), rb = centre.Right(b);
                pa.y = m_OnDeck ? pa.y : 0f;
                pb.y = m_OnDeck ? pb.y : 0f;
                if (m_Follow != Follow.Nothing)
                {
                    pa += ra * ShiftAt(a); // #1286, RoadMeshBuilder.Stops.cs
                    pb += rb * ShiftAt(b);
                }

                AddQuadUp(subMesh,
                    pa + ra * (offset - halfWidth) + Up(y), pa + ra * (offset + halfWidth) + Up(y),
                    pb + rb * (offset + halfWidth) + Up(y), pb + rb * (offset - halfWidth) + Up(y));
            }
        }

        /// <summary>How a tram's rails lie in the surface of their strip (#1134).</summary>
        public enum TramRailBed : byte
        {
            /// <summary>Grooved rails flush with the paving: setts, asphalt, concrete, pavers, calçada.</summary>
            Flush,
            /// <summary>In grass, the rail heads showing a little above it.</summary>
            Grass,
            /// <summary>On sleepers in ballast (or gravel and dirt), the rails standing on them.</summary>
            Sleepers,
        }

        /// <summary>How tram rails lie in a strip of this surface.</summary>
        public static TramRailBed RailBedOf(Surface surface) => surface switch
        {
            Surface.Grass => TramRailBed.Grass,
            Surface.Ballast or Surface.Gravel or Surface.Dirt => TramRailBed.Sleepers,
            _ => TramRailBed.Flush,
        };

        /// <summary>How far the top of a tram's rails stands above its strip, metres: flush, the heads showing in grass, or on sleepers.</summary>
        public static float RailTopOver(TramRailBed bed) => bed switch
        {
            TramRailBed.Flush => 0.01f,
            TramRailBed.Grass => GrassRailHeads,
            _ => RailHeight,
        };

        /// <summary>How far a tram's rail heads stand out of the grass, metres.</summary>
        const float GrassRailHeads = 0.05f;

        /// <summary>
        /// Whether strip <paramref name="k"/> of a road sits on a kerb above the
        /// carriageway: pavements, verges and medians, but not ballast, and not
        /// a strip between two tram tracks, which is part of the track's bed,
        /// paved as the corridor is (#1134).
        /// </summary>
        public static bool IsRaisedStrip(CrossSection section, int k)
        {
            LaneSpec lane = section.Lanes[k];
            return IsRaised(lane.Type) && lane.Surface != Surface.Ballast && !section.InTramCorridor(k);
        }

        /// <summary>
        /// The submesh a low strip of this surface is drawn in. Block pavers and
        /// calçada each have their own pattern (#1134).
        /// </summary>
        public static int SurfaceSubMesh(Surface surface) => surface switch
        {
            Surface.Concrete => ConcreteSubMesh,
            Surface.Pavers => PaversSubMesh,
            Surface.Calcada => CalcadaSubMesh,
            Surface.Setts => SettsSubMesh,
            Surface.Gravel => GravelSubMesh,
            Surface.Dirt => DirtSubMesh,
            Surface.Grass => GrassSubMesh,
            Surface.Ballast => BallastSubMesh,
            _ => AsphaltSubMesh,
        };

        /// <summary>
        /// What a road's carriageway is mostly laid in: the surface covering the
        /// most width of its traffic lanes (not track). Asphalt when it has none.
        /// </summary>
        public static Surface CarriagewaySurface(CrossSection section)
        {
            Surface best = Surface.Asphalt;
            float bestWidth = 0f;
            for (int k = 0; k < section.Lanes.Count; k++)
            {
                LaneSpec lane = section.Lanes[k];
                if (!lane.Type.IsForMovingVehicles() || lane.Type.IsTrack())
                {
                    continue;
                }

                float width = 0f;
                for (int m = 0; m < section.Lanes.Count; m++)
                {
                    if (section.Lanes[m].Surface == lane.Surface && section.Lanes[m].Type.IsForMovingVehicles() && !section.Lanes[m].Type.IsTrack())
                    {
                        float2 edge = section.LaneEdges(m);
                        width += edge.y - edge.x;
                    }
                }

                if (width > bestWidth)
                {
                    best = lane.Surface;
                    bestWidth = width;
                }
            }

            return best;
        }

        /// <summary>
        /// The surface of a junction's plate where roads of different surfaces meet:
        /// the best-made of them (asphalt, then concrete, pavers, setts, calçada, gravel, dirt), as
        /// the bigger road is paved through the junction. Track arms do not count,
        /// nor paths with no carriageway (their paving is the pavement's, #1128).
        /// </summary>
        public static Surface JunctionSurface(List<JunctionArm> arms)
        {
            Surface best = Surface.Asphalt;
            int bestRank = int.MaxValue;
            foreach (JunctionArm arm in arms)
            {
                int rank = PavedRank(arm.Surface);
                if (!arm.Track && !IsFootway(arm) && rank < bestRank)
                {
                    best = arm.Surface;
                    bestRank = rank;
                }
            }

            return best;
        }

        static int PavedRank(Surface surface) => SurfaceSubMesh(surface) switch
        {
            AsphaltSubMesh => 0,
            ConcreteSubMesh => 1,
            PaversSubMesh => 2,
            SettsSubMesh => 3,
            CalcadaSubMesh => 4,
            GravelSubMesh => 5,
            DirtSubMesh => 6,
            _ => 7,
        };

        /// <summary>
        /// The submesh strip <paramref name="k"/> is drawn in: its surface when it lies low, pavement
        /// grey when it stands behind a kerb, except a walking strip of gravel or dirt, which shows
        /// its own surface so a footpath reads as a trail (#1138).
        /// </summary>
        public static int StripSubMesh(CrossSection section, int k)
        {
            LaneSpec lane = section.Lanes[k];
            if (!IsRaisedStrip(section, k)) return SurfaceSubMesh(lane.Surface);
            bool natural = lane.Type == LaneType.Sidewalk && (lane.Surface == Surface.Gravel || lane.Surface == Surface.Dirt);
            return natural ? SurfaceSubMesh(lane.Surface) : PavementSubMesh;
        }

        /// <summary>Strips that sit on a kerb above the carriageway.</summary>
        static bool IsRaised(LaneType type) =>
            type == LaneType.Sidewalk || type == LaneType.Planting || type == LaneType.Median || type == LaneType.Buffer;

        /// <summary>One slice of one strip between two cross sections, with kerbs where it meets lower strips.</summary>
        void AddLaneSlice(float3 p0, float3 r0, float3 p1, float3 r1, float2 edge, bool raised,
            bool leftRaised, bool rightRaised, bool outerLeft, bool outerRight, int subMesh) =>
            AddLaneSlice(p0, r0, p1, r1, edge, edge, raised, leftRaised, rightRaised, outerLeft, outerRight, subMesh);

        /// <summary>As above, the strip's edges at the slice's start (<paramref name="edge0"/>) and end (<paramref name="edge1"/>).</summary>
        void AddLaneSlice(float3 p0, float3 r0, float3 p1, float3 r1, float2 edge0, float2 edge1, bool raised,
            bool leftRaised, bool rightRaised, bool outerLeft, bool outerRight, int subMesh)
        {
            float y = raised ? PavementY : AsphaltY;
            AddQuadUp(subMesh,
                p0 + r0 * edge0.x + Up(y), p0 + r0 * edge0.y + Up(y),
                p1 + r1 * edge1.y + Up(y), p1 + r1 * edge1.x + Up(y));

            float3 right = (r0 + r1) * 0.5f;
            if (raised)
            {
                // Kerbs facing a lower strip beside it, and the outer edges down to the ground (or the deck's underside).
                if (!leftRaised)
                {
                    AddWall(p0 + r0 * edge0.x, p1 + r1 * edge1.x, -right, outerLeft ? EdgeBottom : AsphaltY);
                }

                if (!rightRaised)
                {
                    AddWall(p0 + r0 * edge0.y, p1 + r1 * edge1.y, right, outerRight ? EdgeBottom : AsphaltY);
                }
            }
            else
            {
                // A road with no sidewalk: the edge of the asphalt down to the ground.
                if (outerLeft)
                {
                    AddWall(p0 + r0 * edge0.x, p1 + r1 * edge1.x, -right, EdgeBottom, AsphaltY);
                }

                if (outerRight)
                {
                    AddWall(p0 + r0 * edge0.y, p1 + r1 * edge1.y, right, EdgeBottom, AsphaltY);
                }
            }
        }

        void AddMarking(in Bezier3 centre, float t0, float t1, float offset = 0f)
        {
            float3 p0 = centre.Position(t0) + centre.Right(t0) * offset;
            float3 p1 = centre.Position(t1) + centre.Right(t1) * offset;
            float3 r0 = centre.Right(t0) * MarkingHalfWidth;
            float3 r1 = centre.Right(t1) * MarkingHalfWidth;
            p0.y = m_OnDeck ? p0.y + MarkingY : MarkingY;
            p1.y = m_OnDeck ? p1.y + MarkingY : MarkingY;
            AddQuadUp(MarkingSubMesh, p0 - r0, p0 + r0, p1 + r1, p1 - r1);
        }

        // ------------------------------------------------------------------ junctions

        /// <summary>One road arriving at a junction, as the junction mesh needs it.</summary>
        public struct JunctionArm
        {
            /// <summary>Traffic on the road keeps to the other side than the map's (#1729): where a road changes side its middle is open, for each way to cross.</summary>
            public bool OtherSide;

            /// <summary>Point on the centre line where the segment's own mesh stops.</summary>
            public float3 End;

            /// <summary>Unit direction from the junction out along the segment.</summary>
            public float3 Direction;

            /// <summary>
            /// Edges of the carriageway and of the whole road, as offsets to the right of
            /// <see cref="Direction"/>; zero for the original 12 m road.
            /// </summary>
            public float2 Carriageway;
            public float2 Outer;

            /// <summary>A railway or tram track of its own: where only such arms meet, the junction is ballast, not asphalt.</summary>
            public bool Track;

            /// <summary>What the arm's carriageway is laid in (<see cref="CarriagewaySurface"/>); the plate takes the best-made of them.</summary>
            public Surface Surface;

            /// <summary>
            /// The arm's road seen from the junction (its strips left to right looking
            /// away from it: the segment's own where it starts here, reversed where it
            /// ends here), or null. With it, a bend or a level crossing carries the
            /// road's strips through instead of a plate (RoadMeshBuilder.Joints.cs).
            /// </summary>
            public CrossSection Section;

            /// <summary>
            /// The arm's centre line from the node out to <see cref="End"/>, where
            /// <see cref="HasStub"/>: the junction's surface follows it where the arm
            /// is cut back far (#1200, <see cref="JunctionPlate"/>). Without it, a
            /// straight line along <see cref="Direction"/>.
            /// </summary>
            public Bezier3 Stub;
            public bool HasStub;

            /// <summary>Where <see cref="HasWarp"/>, the arm is one piece of a carriageway splitting, pushed sideways as its mesh is (#1200): so is its stub.</summary>
            public ForkWarp Warp;
            public bool HasWarp;
        }

        /// <summary>
        /// Fills the space between trimmed segment ends: an asphalt polygon in the
        /// middle and pavement corners between neighbouring arms.
        /// </summary>
        public void AddJunction(float3 centre, List<JunctionArm> arms) => AddJunction(centre, arms, deck: false);

        /// <summary>
        /// As <see cref="AddJunction(float3, List{JunctionArm})"/>; with <paramref name="deck"/>
        /// the junction stands in the air at <paramref name="centre"/>'s height
        /// (where elevated roads meet), with a deck under it.
        /// </summary>
        public void AddJunction(float3 centre, List<JunctionArm> arms, bool deck)
        {
            // Where maglev beams meet in the air there is no deck: the beams run on through it (#1178).
            if (arms.Count < 2 || (deck && MaglevOnly(arms)))
            {
                // A maglev's dead end: a closed end block on each beam (RoadMeshBuilder.Maglev.cs).
                if (arms.Count == 1 && MaglevOnly(arms)) AddMaglevEnd(arms[0], deck);
                return;
            }

            float baseY = deck ? centre.y : 0f;
            float3 Level(float3 p) => deck ? p : new float3(p.x, 0f, p.z);
            PatternAlong(arms[0].Direction);
            bool onDeck = m_OnDeck;
            m_OnDeck = deck;
            m_FollowsDips = !deck;
            try
            {
                AddJunctionShape(centre, arms, baseY, Level);
                if (deck)
                {
                    // Under the plate as it stops each arm, and under the strips beyond it (#1200).
                    List<float3> ring = Ring(m_HasCut ? m_CutArms : arms, a => a.Outer, Level);
                    if (m_HasCut) AddStripDecks();

                    float3 under = new float3(centre.x, baseY - RoadEngineering.DeckDepth, centre.z);
                    for (int i = 0; i < ring.Count; i++)
                    {
                        AddTriangleDown(PavementSubMesh, under, ring[i] + Up(-RoadEngineering.DeckDepth), ring[(i + 1) % ring.Count] + Up(-RoadEngineering.DeckDepth));
                        AddWall(ring[i], ring[(i + 1) % ring.Count], ring[i] - under, -RoadEngineering.DeckDepth, AsphaltY);
                    }
                }
            }
            finally
            {
                m_OnDeck = onDeck;
                m_FollowsDips = false;
            }
        }

        void AddJunctionShape(float3 centre, List<JunctionArm> arms, float baseY, System.Func<float3, float3> level)
        {
            arms.Sort((x, y) => math.atan2(x.Direction.z, x.Direction.x).CompareTo(math.atan2(y.Direction.z, y.Direction.x)));

            centre.y = baseY;
            m_HasCut = false;
            for (int i = 0; i < arms.Count; i++)
            {
                JunctionArm arm = arms[i];
                if (math.all(arm.Outer == float2.zero))
                {
                    arm.Carriageway = new float2(-RoadSpec.AsphaltHalfWidth, RoadSpec.AsphaltHalfWidth);
                    arm.Outer = new float2(-RoadSpec.HalfWidth, RoadSpec.HalfWidth);
                    arms[i] = arm;
                }
            }

            // A bend of one road, or a road over track on the level: its strips run on through the node (#1130, #1141).
            m_PlateKind = NoPlate;
            if (TryCarryThrough(arms, level))
            {
                m_PlateKind = CarriedThrough;
                return;
            }

            bool allTrack = arms.Count > 0 && arms.TrueForAll(a => a.Track);
            if (!allTrack || TrackSurface(arms) != Surface.Ballast)
            {
                // Roads, paths, and track on grass: a surface inside the kerbs, pavements round its corners (RoadMeshBuilder.Corners.cs).
                AddPlateAndCorners(centre, arms, level, allTrack);
                return;
            }

            // The ballast shoulders continue through a track joint as well as the rails: only the ballast, no kerbed corners.
            m_PlateKind = BallastSubMesh;
            if (TryBallastTramBend(arms, level)) return; // along the rails (#1325)
            List<float3> ring = Ring(arms, a => a.Outer, level);
            for (int i = 0; i < ring.Count; i++)
            {
                AddTriangleUp(BallastSubMesh,
                    centre + Up(AsphaltY), ring[i] + Up(AsphaltY), ring[(i + 1) % ring.Count] + Up(AsphaltY));
            }
        }

        /// <summary>
        /// The corners of a junction's plate in counter-clockwise order, each
        /// arm's right edge then its left (looking away from the junction), at
        /// the edges <paramref name="edges"/> picks. Where only two arms meet (a
        /// joint, #837), the outside of the bend gets the corner where its edges
        /// meet, so no notch is cut across it.
        /// </summary>
        static List<float3> Ring(List<JunctionArm> arms, Func<JunctionArm, float2> edges, Func<float3, float3> level)
        {
            var ring = new List<float3>(arms.Count * 2 + 2);
            for (int i = 0; i < arms.Count; i++)
            {
                JunctionArm arm = arms[i];
                float2 e = edges(arm);
                float3 r = Bezier3.RightOf(arm.Direction);
                ring.Add(level(arm.End) + r * e.y);
                ring.Add(level(arm.End) + r * e.x);
                JunctionArm next = arms[(i + 1) % arms.Count];
                if (arms.Count == 2 && OuterCorner(arm, e.x, next, edges(next).y, level, out float3 corner))
                {
                    ring.Add(corner);
                }
            }

            return ring;
        }

        /// <summary>
        /// Where the edge <paramref name="leftEdge"/> of one arm (an offset to its
        /// right, on its left side) and the edge <paramref name="rightEdge"/> of the
        /// next arm counter-clockwise meet, run back from the arms' ends towards
        /// the junction: the outer corner of a bend (<see cref="IntersectionGeometry.Mitre"/>).
        /// </summary>
        static bool OuterCorner(in JunctionArm arm, float leftEdge, in JunctionArm next, float rightEdge, Func<float3, float3> level, out float3 corner)
        {
            corner = default;
            float3 p1 = level(arm.End) + Bezier3.RightOf(arm.Direction) * leftEdge;
            float3 p2 = level(next.End) + Bezier3.RightOf(next.Direction) * rightEdge;
            float reach = IntersectionGeometry.MitreReach * math.max(math.max(math.abs(arm.Outer.x), math.abs(arm.Outer.y)), math.max(math.abs(next.Outer.x), math.abs(next.Outer.y)));
            if (!IntersectionGeometry.Mitre(p1.xz, math.normalizesafe(arm.Direction.xz), p2.xz, math.normalizesafe(next.Direction.xz), reach, out float2 m))
            {
                return false;
            }

            corner = new float3(m.x, (p1.y + p2.y) * 0.5f, m.y);
            return true;
        }

        // ------------------------------------------------------------------ viaducts

        /// <summary>The underside of a deck, facing down, so the road is solid seen from below.</summary>
        void AddDeckUnderside(in Bezier3 centre, float length, float halfWidth, float depth = RoadEngineering.DeckDepth)
        {
            int steps = math.max(1, (int)math.ceil(length / 3f));
            float3 down = new float3(0f, -depth, 0f);
            for (int i = 0; i < steps; i++)
            {
                float t0 = i / (float)steps, t1 = (i + 1) / (float)steps;
                if (InDeckGap(t0, t1)) continue;
                float3 p0 = centre.Position(t0) + down, p1 = centre.Position(t1) + down;
                float3 r0 = centre.Right(t0) * halfWidth, r1 = centre.Right(t1) * halfWidth;
                AddQuadDown(PavementSubMesh, p0 - r0, p0 + r0, p1 + r1, p1 - r1);
            }
        }

        /// <summary>
        /// Piers every <see cref="RoadEngineering.PierSpacing"/> metres where the
        /// deck stands clear of the ground: concrete walls across the road, from a
        /// little below the ground to the deck's underside.
        /// </summary>
        void AddPiers(in Bezier3 centre, float length, float halfWidth)
        {
            // Evenly along the segment, half a span in from each end (#837): where two segments of one
            // viaduct meet, their last and first piers stand about a span apart, never side by side.
            int count = math.max(1, (int)math.round(length / RoadEngineering.PierSpacing));
            for (int i = 0; i < count; i++)
            {
                float t = math.saturate((i + 0.5f) / count);
                float3 p = centre.Position(t);
                float top = p.y - RoadEngineering.DeckDepth;
                float ground = MapSession.GroundHeight(p.x, p.z);
                if (top - ground < 1f)
                {
                    continue;
                }

                float3 along = centre.Direction(t) * (RoadEngineering.PierThickness * 0.5f);
                float3 across = centre.Right(t) * (halfWidth * 0.6f);
                AddBox(PavementSubMesh, new float3(p.x, 0f, p.z), along, across, ground - 0.5f, top);
            }
        }

        /// <summary>
        /// The road as planned, for the road tool: a strip at the profile's own
        /// heights, submesh 0 on the ground or graded, submesh 2 where it is on a
        /// viaduct (with its piers). Each piece starts at a <paramref name="pieceStarts"/> index.
        /// </summary>
        public void AddProfileStrip(IReadOnlyList<float3> profile, IReadOnlyList<bool> onStructure, IReadOnlyList<int> pieceStarts,
            float halfWidth, float lift, bool piers = true)
        {
            m_OnDeck = true;
            try
            {
                float sinceLastPier = RoadEngineering.PierSpacing;
                for (int k = 1; k < profile.Count; k++)
                {
                    if (Contains(pieceStarts, k))
                    {
                        continue;
                    }

                    float3 a = profile[k - 1], b = profile[k];
                    float3 dir = math.normalizesafe(new float3(b.x - a.x, 0f, b.z - a.z));
                    float3 r = Bezier3.RightOf(dir) * halfWidth;
                    bool structure = onStructure[k - 1] || onStructure[k];
                    int subMesh = structure ? MarkingSubMesh : AsphaltSubMesh;
                    AddQuadUp(subMesh, a - r + Up(lift), a + r + Up(lift), b + r + Up(lift), b - r + Up(lift));

                    sinceLastPier += math.distance(a.xz, b.xz);
                    if (piers && structure && sinceLastPier >= RoadEngineering.PierSpacing)
                    {
                        sinceLastPier = 0f;
                        float ground = MapSession.GroundHeight(b.x, b.z);
                        AddBox(MarkingSubMesh, new float3(b.x, 0f, b.z), dir * 0.5f, r * 0.15f, ground, b.y);
                    }
                }
            }
            finally
            {
                m_OnDeck = false;
            }
        }

        static bool Contains(IReadOnlyList<int> list, int value)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] == value)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>An upright box centred on <paramref name="centre"/> (XZ), half-extents along two horizontal axes, from bottom to top.</summary>
        void AddBox(int subMesh, float3 centre, float3 halfAlong, float3 halfAcross, float bottom, float top)
        {
            bool onDeck = m_OnDeck;
            m_OnDeck = true;
            float3 c0 = new float3(centre.x, bottom, centre.z), c1 = new float3(centre.x, top, centre.z);
            float3[] corners = { -halfAlong - halfAcross, halfAlong - halfAcross, halfAlong + halfAcross, -halfAlong + halfAcross };
            for (int i = 0; i < 4; i++)
            {
                float3 a = corners[i], b = corners[(i + 1) % 4];
                float3 normal = math.normalizesafe(a + b);
                float3 a0 = c0 + a, b0 = c0 + b, a1 = c1 + a, b1 = c1 + b;
                if (math.dot(math.cross(b0 - a0, a1 - a0), normal) < 0f)
                {
                    (a0, b0) = (b0, a0);
                    (a1, b1) = (b1, a1);
                }

                AddTriangle(subMesh, a0, b0, a1, normal);
                AddTriangle(subMesh, a1, b0, b1, normal);
            }

            m_OnDeck = onDeck;
        }

        /// <summary>Adds a quad facing down, whatever order the points come in.</summary>
        void AddQuadDown(int subMesh, float3 p0, float3 p1, float3 p2, float3 p3)
        {
            AddTriangleDown(subMesh, p0, p1, p2);
            AddTriangleDown(subMesh, p0, p2, p3);
        }

        void AddTriangleDown(int subMesh, float3 p0, float3 p1, float3 p2)
        {
            if (math.cross(p1 - p0, p2 - p0).y > 0f)
            {
                (p1, p2) = (p2, p1);
            }

            AddTriangle(subMesh, p0, p1, p2, new float3(0f, -1f, 0f));
        }

        // ------------------------------------------------------------------ previews

        /// <summary>A flat strip the width of the road, for tool previews and highlights.</summary>
        public void AddFlatStrip(in Bezier3 centre, float length, float y, float halfWidth, int subMesh = AsphaltSubMesh)
        {
            int steps = math.max(1, (int)math.ceil(length / 3f));
            for (int i = 0; i < steps; i++)
            {
                float t0 = i / (float)steps;
                float t1 = (i + 1) / (float)steps;
                float3 p0 = Flat(centre.Position(t0));
                float3 p1 = Flat(centre.Position(t1));
                float3 r0 = centre.Right(t0) * halfWidth;
                float3 r1 = centre.Right(t1) * halfWidth;
                AddQuadUp(subMesh, p0 - r0 + Up(y), p0 + r0 + Up(y), p1 + r1 + Up(y), p1 - r1 + Up(y));
            }
        }

        /// <summary>
        /// A patch between four points in turn, <paramref name="y"/> above the ground, or above the
        /// points themselves on a <paramref name="deck"/>: a road works' bed (#730).
        /// </summary>
        public void AddPatch(int subMesh, float3 a, float3 b, float3 c, float3 d, float y, bool deck)
        {
            bool was = m_OnDeck;
            m_OnDeck = deck;
            float3 P(float3 p) => (deck ? p : Flat(p)) + Up(y);
            try
            {
                AddQuadUp(subMesh, P(a), P(b), P(c), P(d));
            }
            finally
            {
                m_OnDeck = was;
            }
        }

        /// <summary>A flat disc, for snap markers.</summary>
        public void AddDisc(float3 centre, float radius, float y, int subMesh = AsphaltSubMesh)
        {
            const int sides = 24;
            centre = Flat(centre) + Up(y);
            for (int i = 0; i < sides; i++)
            {
                math.sincos(2f * math.PI * i / sides, out float s0, out float c0);
                math.sincos(2f * math.PI * (i + 1) / sides, out float s1, out float c1);
                AddTriangleUp(subMesh, centre, centre + new float3(c0, 0f, s0) * radius, centre + new float3(c1, 0f, s1) * radius);
            }
        }

        /// <summary>A flat ring at the centre's own height, not laid on the ground: a mark in the air (a sight line's).</summary>
        public void AddAloftRing(float3 centre, float radius, float width, int subMesh = AsphaltSubMesh)
        {
            bool was = m_OnDeck;
            m_OnDeck = true;
            try
            {
                AddRingAt(centre, radius, width, 0f, subMesh);
            }
            finally
            {
                m_OnDeck = was;
            }
        }

        /// <summary>
        /// A ring draped on the ground, <paramref name="y"/> above it (the centre's
        /// own height is not used), for brush outlines. Only its corners follow
        /// the ground: a very wide one cuts through hills between them.
        /// </summary>
        public void AddRing(float3 centre, float radius, float width, float y, int subMesh = AsphaltSubMesh) =>
            AddRingAt(Flat(centre), radius, width, y, subMesh);

        void AddRingAt(float3 centre, float radius, float width, float y, int subMesh)
        {
            int sides = math.clamp((int)(radius * 0.5f), 32, 128);
            float inner = math.max(0f, radius - width * 0.5f), outer = radius + width * 0.5f;
            for (int i = 0; i < sides; i++)
            {
                math.sincos(2f * math.PI * i / sides, out float s0, out float c0);
                math.sincos(2f * math.PI * (i + 1) / sides, out float s1, out float c1);
                float3 d0 = new float3(c0, 0f, s0), d1 = new float3(c1, 0f, s1);
                AddQuadUp(subMesh, centre + d0 * inner + Up(y), centre + d0 * outer + Up(y),
                    centre + d1 * outer + Up(y), centre + d1 * inner + Up(y));
            }
        }

        // ------------------------------------------------------------------ primitives

        static float3 Up(float y) => new float3(0f, y, 0f);
        static float3 Flat(float3 p) => new float3(p.x, 0f, p.z);

        /// <summary>Adds a triangle facing up, whatever order the points come in.</summary>
        void AddTriangleUp(int subMesh, float3 p0, float3 p1, float3 p2)
        {
            if (math.cross(p1 - p0, p2 - p0).y < 0f)
            {
                (p1, p2) = (p2, p1);
            }

            AddTriangle(subMesh, p0, p1, p2, new float3(0f, 1f, 0f));
        }

        void AddQuadUp(int subMesh, float3 p0, float3 p1, float3 p2, float3 p3)
        {
            AddTriangleUp(subMesh, p0, p1, p2);
            AddTriangleUp(subMesh, p0, p2, p3);
        }

        /// <summary>
        /// A vertical face between two ground points, from asphalt (or ground)
        /// height up to pavement height, facing <paramref name="facing"/>.
        /// </summary>
        void AddWall(float3 a, float3 b, float3 facing, float bottom = AsphaltY, float top = PavementY) => AddWall(a, b, facing, bottom, top, DrapeSplits(math.distance(a, b)));

        void AddWall(float3 a, float3 b, float3 facing, float bottom, float top, int splits)
        {
            float3 normal = math.normalizesafe(new float3(facing.x, 0f, facing.z));
            if (!m_OnDeck)
            {
                a = Flat(a);
                b = Flat(b);
                // Over a bump in the ground the wall follows it in pieces, as the strips beside it do (#1103).
                float3 m = (a + b) * 0.5f;
                if (splits > 0 && MapSession.HasMap &&
                    LeavesGround(Bulge(Ground(m), Ground(a), Ground(b))))
                {
                    AddWall(a, m, facing, bottom, top, splits - 1);
                    AddWall(m, b, facing, bottom, top, splits - 1);
                    return;
                }
            }

            float3 a0 = a + Up(bottom), a1 = a + Up(top);
            float3 b0 = b + Up(bottom), b1 = b + Up(top);

            // Unity's front faces wind clockwise, which makes cross(p1-p0, p2-p0) the outward normal.
            if (math.dot(math.cross(b0 - a0, a1 - a0), normal) < 0f)
            {
                (a0, b0) = (b0, a0);
                (a1, b1) = (b1, a1);
            }

            AddTriangle(PavementSubMesh, a0, b0, a1, normal);
            AddTriangle(PavementSubMesh, a1, b0, b1, normal);
        }

        /// <summary>Lays the surface pattern along this direction from now on (a road's, so setts lie across it).</summary>
        void PatternAlong(float3 direction) => m_PatternAlong = math.normalizesafe(direction.xz, new float2(0f, 1f));

        /// <summary>A point's texture coordinates: metres across and along <see cref="m_PatternAlong"/>.</summary>
        Vector2 PatternUv(float3 p) => new Vector2(p.x * m_PatternAlong.y - p.z * m_PatternAlong.x, p.x * m_PatternAlong.x + p.z * m_PatternAlong.y);

        /// <summary>
        /// How far everything drawn from now on is raised, metres: a road's rank
        /// (<see cref="RoadSurfaceOrder"/>, #1203), so where two pieces still
        /// overlap at a node the main road lies on top instead of flickering
        /// against the other. Cleared with the mesh.
        /// </summary>
        public float SurfaceBias;

        void AddTriangle(int subMesh, float3 p0, float3 p1, float3 p2, float3 normal)
        {
            if (SurfaceBias != 0f)
            {
                p0.y += SurfaceBias;
                p1.y += SurfaceBias;
                p2.y += SurfaceBias;
            }

            // A road in a fork is pushed aside near its node (#1125, RoadMeshBuilder.Forks.cs).
            if (ForkWarps.Count > 0)
            {
                p0 = Warp(p0);
                p1 = Warp(p1);
                p2 = Warp(p2);
            }

            if (!m_OnDeck)
            {
                if (normal.y > 0.5f && MapSession.HasMap)
                {
                    AddDraped(subMesh, p0, p1, p2, normal,
                        DrapeSplits(math.max(math.distance(p0, p1), math.max(math.distance(p1, p2), math.distance(p2, p0)))));
                    return;
                }

                p0.y += MapSession.GroundHeight(p0.x, p0.z);
                p1.y += MapSession.GroundHeight(p1.x, p1.z);
                p2.y += MapSession.GroundHeight(p2.x, p2.z);
            }

            Emit(subMesh, p0, p1, p2, normal);
        }

        /// <summary>How far the ground may rise above a surface laid flat between its draped corners before it is split, metres.</summary>
        const float DrapeTolerance = 0.03f;

        /// <summary>
        /// How far the ground may fall away under a junction's surface before that is split, metres: less than a
        /// sleeper stands above the ballast (<see cref="SleeperLayout.Top"/>), so no hollow hides the sleepers (#1750).
        /// </summary>
        const float DipTolerance = 0.04f;

        /// <summary>
        /// Whether what is drawn now follows the ground down into a hollow as well as up over a crest (#1750): a junction's
        /// surface, whose pieces reach from the node to its outline, 50 m and more where railway tracks cross. A road's
        /// strips are a few metres long and need not.
        /// </summary>
        bool m_FollowsDips;

        /// <summary>A surface on the ground is split in four at most this many times over (64 pieces), where it leaves the ground under it.</summary>
        const int MaxDrapeSplits = 3;

        /// <summary>
        /// A surface with a side longer than this may be split once more, metres: where railway tracks cross to the other
        /// side a junction's ballast has sides of 110 m, and pieces of 14 m still lay over a hollow (#1750).
        /// </summary>
        const float LongDrape = 60f;

        /// <summary>How many times over a surface with this longest side may be split.</summary>
        static int DrapeSplits(float longest) => longest > LongDrape ? MaxDrapeSplits + 1 : MaxDrapeSplits;

        static float Ground(float3 p) => MapSession.GroundHeight(p.x, p.z);

        /// <summary>How far the ground at a midpoint stands above the straight line between its two ends' ground.</summary>
        static float Bulge(float middle, float a, float b) => middle - (a + b) * 0.5f;

        /// <summary>Whether a surface laid straight over ground that bulges this much must be split: it would show through, or lie hollow in a junction.</summary>
        bool LeavesGround(float bulge) => bulge > DrapeTolerance || (m_FollowsDips && bulge < -DipTolerance);

        /// <summary>
        /// A surface laid on the ground, its corners lifted onto it; where the
        /// ground bulges up between them (a crest, rough ground a road follows
        /// ungraded), split in four and laid again, so the ground never shows
        /// through the road (#1103, #1108). A junction's is split over a hollow
        /// too, or it would hide what lies on the ground there (#1750).
        /// </summary>
        void AddDraped(int subMesh, float3 p0, float3 p1, float3 p2, float3 normal, int splits)
        {
            float g0 = Ground(p0), g1 = Ground(p1), g2 = Ground(p2);
            if (splits > 0)
            {
                float3 m01 = (p0 + p1) * 0.5f, m12 = (p1 + p2) * 0.5f, m20 = (p2 + p0) * 0.5f;
                float3 c = (p0 + p1 + p2) / 3f;
                if (LeavesGround(Bulge(Ground(m01), g0, g1)) || LeavesGround(Bulge(Ground(m12), g1, g2)) ||
                    LeavesGround(Bulge(Ground(m20), g2, g0)) || LeavesGround(Ground(c) - (g0 + g1 + g2) / 3f))
                {
                    AddDraped(subMesh, p0, m01, m20, normal, splits - 1);
                    AddDraped(subMesh, m01, p1, m12, normal, splits - 1);
                    AddDraped(subMesh, m20, m12, p2, normal, splits - 1);
                    AddDraped(subMesh, m01, m12, m20, normal, splits - 1);
                    return;
                }
            }

            Emit(subMesh, p0 + Up(g0), p1 + Up(g1), p2 + Up(g2), normal);
        }

        /// <summary>Texture coordinates on a wall: metres along it and up it.</summary>
        static Vector2 WallUv(float3 p, float3 normal)
        {
            float2 across = math.normalizesafe(new float2(-normal.z, normal.x), new float2(1f, 0f));
            return new Vector2(math.dot(p.xz, across), p.y);
        }

        void Emit(int subMesh, float3 p0, float3 p1, float3 p2, float3 normal)
        {
            // A point that is not a number would leave its whole chunk of roads without bounds, and undrawn (#1202).
            if (!RoadStripShape.Finite(p0.x, p0.y, p0.z) || !RoadStripShape.Finite(p1.x, p1.y, p1.z) || !RoadStripShape.Finite(p2.x, p2.y, p2.z))
            {
                return;
            }

            int index = m_Vertices.Count;
            m_Vertices.Add(p0);
            m_Vertices.Add(p1);
            m_Vertices.Add(p2);
            bool upright = Upright(subMesh) && math.abs(normal.y) < 0.7f;   // masonry's courses lie level on a wall (#1765)
            m_Uvs.Add(upright ? WallUv(p0, normal) : PatternUv(p0));
            m_Uvs.Add(upright ? WallUv(p1, normal) : PatternUv(p1));
            m_Uvs.Add(upright ? WallUv(p2, normal) : PatternUv(p2));
            m_Normals.Add(normal);
            m_Normals.Add(normal);
            m_Normals.Add(normal);
            List<int> triangles = m_Triangles[subMesh];
            triangles.Add(index);
            triangles.Add(index + 1);
            triangles.Add(index + 2);
        }
    }
}
