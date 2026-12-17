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
    /// meet; paving where only paths with no carriageway meet (a pedestrian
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

        /// <summary>
        /// The junction's surface, a fan from the node to its outline (each arm's
        /// carriageway at its end, then the kerb line of the corner to the next
        /// arm), and the pavement and kerb of every corner. Arms are sorted
        /// counter-clockwise; <paramref name="centre"/> is at the base height.
        /// </summary>
        void AddPlateAndCorners(float3 centre, List<JunctionArm> arms, Func<float3, float3> level, bool allTrack)
        {
            // Where only paths meet, the junction is paved as they are, at the pavement's height, with no kerbs.
            bool paved = !allTrack && arms.TrueForAll(a => a.Track || IsFootway(a)) && arms.Exists(a => IsFootway(a));
            int plate = allTrack ? SurfaceSubMesh(TrackSurface(arms)) : paved ? PavementSubMesh : SurfaceSubMesh(JunctionSurface(arms));
            m_PlateKind = plate; // tram turns across it get a band of their corridor's surface where it differs (#1134)
            float plateY = paved ? PavementY : AsphaltY;
            V2 node = Plan(centre);

            m_Plate.Clear();
            int n = arms.Count;
            for (int i = 0; i < n; i++)
            {
                JunctionArm arm = arms[i], next = arms[(i + 1) % n];
                float3 endA = level(arm.End), endB = level(next.End);
                float3 r = Bezier3.RightOf(arm.Direction), rn = Bezier3.RightOf(next.Direction);
                m_Plate.Add(endA + r * arm.Carriageway.y);
                m_Plate.Add(endA + r * arm.Carriageway.x);

                JunctionCorners.Side a = JunctionCorners.LeftSide(Plan(endA), Plan(arm.Direction), arm.Carriageway.x, arm.Outer.x);
                JunctionCorners.Side b = JunctionCorners.RightSide(Plan(endB), Plan(next.Direction), next.Carriageway.y, next.Outer.y);
                float gap = JunctionCorners.Gap(Plan(arm.Direction), Plan(next.Direction));
                bool nose = n == 2 || gap < math.radians(JunctionCorners.NoseGapDegrees);
                JunctionCorners.Corner(a, b, node, gap, nose, m_KerbLine, m_BackLine);

                float y = (endA.y + endB.y) * 0.5f;
                for (int j = 1; j < m_KerbLine.Count - 1; j++)
                {
                    m_Plate.Add(new float3(m_KerbLine[j].X, y, m_KerbLine[j].Y));
                }

                AddCornerPavement(centre, endA.y, endB.y, paved);
            }

            for (int i = 0; i < m_Plate.Count; i++)
            {
                AddTriangleUp(plate, centre + Up(plateY), m_Plate[i] + Up(plateY), m_Plate[(i + 1) % m_Plate.Count] + Up(plateY));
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
