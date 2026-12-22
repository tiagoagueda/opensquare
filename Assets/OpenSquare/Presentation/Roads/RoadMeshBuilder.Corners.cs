using System;
using System.Collections.Generic;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using Unity.Mathematics;
using V2 = System.Numerics.Vector2;

namespace OpenSquare.Presentation.Roads
{
    /// <summary>
    /// A junction's surface and the pavements round it (#1126, #1127, #1128,
    /// #1131): the surface lies inside the kerb line of every corner
    /// (<see cref="JunctionCorners"/>), and the pavement between the kerb line
    /// and the back of the pavement, so the surface never pokes out past a
    /// pavement, a sharp angle gets a gore of pavement, not road, and the
    /// pavements run on round the outside of a wide gap.
    ///
    /// The surface is the roads': the best-made carriageway of those that
    /// meet (<see cref="JunctionSurfaces"/>), a strip beyond the fan the
    /// arm's own; paving where only paths with no carriageway meet (a pedestrian
    /// street, a footpath); and grass where only tram track on grass meets,
    /// with its edging carried round (#1128).
    /// </summary>
    public sealed partial class RoadMeshBuilder
    {
        readonly List<V2> m_KerbLine = new List<V2>(), m_BackLine = new List<V2>();
        readonly List<float3> m_Plate = new List<float3>();

        /// <summary>A path with no carriageway, all pavement (the presenter gives it a hairline carriageway).</summary>
        static bool IsFootway(in JunctionArm arm) => !arm.Track && arm.Carriageway.y - arm.Carriageway.x < 0.05f;

        /// <summary>What a road's track is laid in: the surface of its first track lane; ballast where it has none.</summary>
        public static Surface TrackLaneSurface(CrossSection section)
        {
            if (section != null)
            {
                for (int k = 0; k < section.Lanes.Count; k++)
                {
                    if (section.Lanes[k].Type.IsTrack()) return section.Lanes[k].Surface;
                }
            }

            return Surface.Ballast;
        }

        /// <summary>What the track arms of a junction are laid in, where they agree; ballast where they do not, or none is known.</summary>
        static Surface TrackSurface(List<JunctionArm> arms)
        {
            Surface found = Surface.Ballast;
            bool any = false;
            foreach (JunctionArm arm in arms)
            {
                if (!arm.Track) continue;
                if (arm.Section == null) return Surface.Ballast;
                Surface surface = TrackLaneSurface(arm.Section);
                if (any && surface != found) return Surface.Ballast;
                found = surface;
                any = true;
            }

            return found;
        }

        readonly JunctionPlate.Shape m_Shape = new JunctionPlate.Shape();
        readonly List<JunctionPlate.Arm> m_PlateArms = new List<JunctionPlate.Arm>();
        readonly List<List<V2>> m_Paths = new List<List<V2>>();
        readonly List<List<float>> m_PathY = new List<List<float>>();

        /// <summary>The arms as the plate stops them (#1200): each at the end of the fan, square to its own line there; for a deck's underside.</summary>
        readonly List<JunctionArm> m_CutArms = new List<JunctionArm>();

        /// <summary>Whether the junction just drawn is a plate, with <see cref="m_CutArms"/> and <see cref="m_Shape"/> filled.</summary>
        bool m_HasCut;

        /// <summary>
        /// The junction's surface, a fan from the node to its outline (each arm's
        /// carriageway where the fan stops, then the kerb line of the corner to
        /// the next arm), a strip of carriageway along each arm cut back further
        /// than the fan reaches, and the pavement and kerb of every corner
        /// (<see cref="JunctionPlate"/>, #1200). Arms are sorted counter-clockwise;
        /// <paramref name="centre"/> is at the base height.
        /// </summary>
        void AddPlateAndCorners(float3 centre, List<JunctionArm> arms, Func<float3, float3> level, bool allTrack)
        {
            // Where only paths meet, the junction is paved as they are, at the pavement's height, with no kerbs.
            bool paved = !allTrack && arms.TrueForAll(a => a.Track || IsFootway(a)) && arms.Exists(a => IsFootway(a));
            int plate = allTrack ? SurfaceSubMesh(TrackSurface(arms)) : paved ? PavementSubMesh : SurfaceSubMesh(JunctionSurface(arms));
            m_PlateKind = plate; // tram turns across it get a band of their corridor's surface where it differs (#1134)
            float plateY = paved ? PavementY : AsphaltY;
            V2 node = Plan(centre);

            int n = arms.Count;
            m_PlateArms.Clear();
            for (int i = 0; i < n; i++)
            {
                if (m_Paths.Count <= i)
                {
                    m_Paths.Add(new List<V2>());
                    m_PathY.Add(new List<float>());
                }

                JunctionArm arm = arms[i];
                FillPath(arm, centre, level, m_Paths[i], m_PathY[i]);
                m_PlateArms.Add(new JunctionPlate.Arm
                {
                    Path = m_Paths[i],
                    Direction = V2.Normalize(Plan(arm.Direction)),
                    Carriageway = new V2(arm.Carriageway.x, arm.Carriageway.y),
                    Outer = new V2(arm.Outer.x, arm.Outer.y),
                });
            }

            JunctionPlate.Build(node, m_PlateArms, m_Shape, TramTurnLines(arms), OpenSquare.Core.Rail.TramCurves.CornerClearance); // rounded off for trams (#1325)

            m_CutArms.Clear();
            for (int i = 0; i < n; i++)
            {
                JunctionArm cut = arms[i];
                V2 end = m_Shape.CutEnd[i], away = m_Shape.CutAway[i];
                cut.End = new float3(end.X, PathY(i, m_Shape.CutAlong[i]), end.Y);
                cut.Direction = new float3(away.X, 0f, away.Y);
                m_CutArms.Add(cut);
            }

            m_HasCut = true;

            m_Plate.Clear();
            for (int k = 0; k < m_Shape.Outline.Count; k++)
            {
                int owner = m_Shape.Owner[k];
                float y = owner < n ? CutY(owner) : (CutY(owner - n) + CutY((owner - n + 1) % n)) * 0.5f;
                m_Plate.Add(At(m_Shape.Outline[k], y));
            }

            for (int i = 0; i < m_Plate.Count; i++)
            {
                AddTriangleUp(plate, centre + Up(plateY), m_Plate[i] + Up(plateY), m_Plate[(i + 1) % m_Plate.Count] + Up(plateY));
            }

            // Beyond the fan, each arm cut back further runs on as a strip of carriageway along its own line, to where its mesh starts.
            for (int i = 0; i < n; i++)
            {
                int first = m_Shape.StripFirst[i], count = m_Shape.StripCount[i];
                // The arm's own carriageway, in its own surface: a concrete motorway's strip stays concrete where an asphalt slip road joins it (#1209).
                bool road = !allTrack && !paved && !arms[i].Track && !IsFootway(arms[i]);
                int strip = road ? SurfaceSubMesh(arms[i].Surface) : plate;
                for (int k = first; k + 1 < first + count; k++)
                {
                    float y0 = PathY(i, m_Shape.StripAlong[k]), y1 = PathY(i, m_Shape.StripAlong[k + 1]);
                    float3 r0 = At(m_Shape.StripRight[k], y0), l0 = At(m_Shape.StripLeft[k], y0);
                    float3 r1 = At(m_Shape.StripRight[k + 1], y1), l1 = At(m_Shape.StripLeft[k + 1], y1);
                    AddQuadUp(strip, r0 + Up(plateY), l0 + Up(plateY), l1 + Up(plateY), r1 + Up(plateY));
                    if (!paved)
                    {
                        float3 across = l0 - r0;
                        AddWall(r0, r1, -across, EdgeBottom, AsphaltY);
                        AddWall(l0, l1, across, EdgeBottom, AsphaltY);
                    }
                }
            }

            for (int i = 0; i < n; i++)
            {
                if (!m_Shape.CornerKerbed[i]) continue;
                m_KerbLine.Clear();
                m_BackLine.Clear();
                for (int k = m_Shape.CornerFirst[i]; k < m_Shape.CornerFirst[i] + m_Shape.CornerCount[i]; k++)
                {
                    m_KerbLine.Add(m_Shape.Kerbs[k]);
                    m_BackLine.Add(m_Shape.Backs[k]);
                }

                AddCornerPavement(centre, CutY(i), CutY((i + 1) % n), paved);
            }
        }

        /// <summary>An arm's centre line from the node to its end, on the plan, and its height along it: its stub, or a straight line along its direction.</summary>
        static void FillPath(in JunctionArm arm, float3 centre, Func<float3, float3> level, List<V2> path, List<float> heights)
        {
            path.Clear();
            heights.Clear();
            float3 end = level(arm.End);
            if (arm.HasStub && math.distancesq(arm.Stub.A.xz, arm.Stub.D.xz) > 1e-4f)
            {
                int steps = math.clamp((int)math.ceil(arm.Stub.Length() / JunctionPlate.StripStep), 1, 64);
                for (int k = 0; k < steps; k++)
                {
                    float3 p = level(arm.Stub.Position(k / (float)steps));
                    if (arm.HasWarp) p = Pushed(arm.Warp, p);
                    path.Add(Plan(p));
                    heights.Add(p.y);
                }

                path.Add(Plan(end));
                heights.Add(end.y);
                return;
            }

            float3 along = math.normalizesafe(new float3(arm.Direction.x, 0f, arm.Direction.z), new float3(1f, 0f, 0f));
            float back = math.max(0f, math.dot((end - centre).xz, along.xz));
            path.Add(Plan(end - along * back));
            heights.Add(end.y);
            path.Add(Plan(end));
            heights.Add(end.y);
        }

        /// <summary>Arm i's height <paramref name="along"/> metres along its path.</summary>
        float PathY(int arm, float along)
        {
            List<V2> path = m_Paths[arm];
            List<float> heights = m_PathY[arm];
            float at = 0f;
            for (int k = 1; k < path.Count; k++)
            {
                float length = V2.Distance(path[k - 1], path[k]);
                if (at + length >= along && length > 1e-5f)
                {
                    return math.lerp(heights[k - 1], heights[k], math.saturate((along - at) / length));
                }

                at += length;
            }

            return heights[heights.Count - 1];
        }

        float CutY(int arm) => PathY(arm, m_Shape.CutAlong[arm]);

        /// <summary>A deck's underside, and its sides, under each strip beyond the plate (#1200), at the arm's outer edges.</summary>
        void AddStripDecks()
        {
            float3 down = Up(-RoadEngineering.DeckDepth);
            for (int i = 0; i < m_CutArms.Count; i++)
            {
                int first = m_Shape.StripFirst[i], count = m_Shape.StripCount[i];
                if (count < 2) continue;
                List<V2> path = m_Paths[i];
                float2 outer = m_CutArms[i].Outer;
                for (int k = first; k + 1 < first + count; k++)
                {
                    float a0 = m_Shape.StripAlong[k], a1 = m_Shape.StripAlong[k + 1];
                    V2 c0 = JunctionPlate.At(path, a0, out V2 d0), c1 = JunctionPlate.At(path, a1, out V2 d1);
                    V2 n0 = StripJoints.RightOf(d0), n1 = StripJoints.RightOf(d1);
                    float y0 = PathY(i, a0), y1 = PathY(i, a1);
                    float3 r0 = At(c0 + n0 * outer.y, y0), l0 = At(c0 + n0 * outer.x, y0);
                    float3 r1 = At(c1 + n1 * outer.y, y1), l1 = At(c1 + n1 * outer.x, y1);
                    AddTriangleDown(PavementSubMesh, r0 + down, l0 + down, l1 + down);
                    AddTriangleDown(PavementSubMesh, r0 + down, l1 + down, r1 + down);
                    float3 across = l0 - r0;
                    AddWall(r0, r1, -across, -RoadEngineering.DeckDepth, AsphaltY);
                    AddWall(l0, l1, across, -RoadEngineering.DeckDepth, AsphaltY);
                }
            }
        }

        /// <summary>
        /// The pavement of one corner, between <see cref="m_KerbLine"/> and
        /// <see cref="m_BackLine"/>, with its kerb facing the junction; where the
        /// roads have no pavement on that side, the edge of the surface down to
        /// the ground.
        /// </summary>
        void AddCornerPavement(float3 centre, float yA, float yB, bool paved)
        {
            int count = m_KerbLine.Count;
            for (int j = 0; j + 1 < count; j++)
            {
                float f0 = j / (float)(count - 1), f1 = (j + 1) / (float)(count - 1);
                float3 k0 = At(m_KerbLine[j], math.lerp(yA, yB, f0)), k1 = At(m_KerbLine[j + 1], math.lerp(yA, yB, f1));
                float3 b0 = At(m_BackLine[j], math.lerp(yA, yB, f0)), b1 = At(m_BackLine[j + 1], math.lerp(yA, yB, f1));
                bool kerbRuns = math.distancesq(k0.xz, k1.xz) > 1e-4f;
                bool pavement = math.distancesq(k0.xz, b0.xz) > 0.01f || math.distancesq(k1.xz, b1.xz) > 0.01f;
                if (!kerbRuns && !pavement)
                {
                    continue;
                }

                float3 towardsPlate = TowardsPlate(k0, k1, centre);
                if (!pavement)
                {
                    // No pavement: the edge of the surface, as along a road with none (AddLaneSlice).
                    if (!paved && kerbRuns) AddWall(k0, k1, -towardsPlate, EdgeBottom, AsphaltY);
                    continue;
                }

                AddQuadUp(PavementSubMesh, k0 + Up(PavementY), b0 + Up(PavementY), b1 + Up(PavementY), k1 + Up(PavementY));
                if (!paved && kerbRuns) AddWall(k0, k1, towardsPlate);
            }
        }

        static float3 At(V2 p, float y) => new float3(p.X, y, p.Y);

        /// <summary>Square to the kerb from <paramref name="a"/> to <paramref name="b"/>, on the side of the junction's node.</summary>
        static float3 TowardsPlate(float3 a, float3 b, float3 centre)
        {
            float3 along = b - a;
            along.y = 0f;
            float3 square = math.lengthsq(along) > 1e-8f ? Bezier3.RightOf(math.normalize(along)) : float3.zero;
            float3 toCentre = centre - (a + b) * 0.5f;
            toCentre.y = 0f;
            if (math.lengthsq(square) < 1e-8f) return toCentre;
            return math.dot(square, toCentre) >= 0f ? square : -square;
        }
    }
}
