using System.Collections.Generic;
using OpenSquare.Core.Roads;
using Unity.Mathematics;

namespace OpenSquare.Presentation.Roads
{
    /// <summary>
    /// Imported motorways and trunk roads laid as ribbons (#1250, #1251, <see cref="MotorwayRibbons"/>): while
    /// <see cref="Ribbon"/> is set, every point of the mesh is laid where the ribbon has it and the surface is cut at the
    /// edges the ribbon names, so a slip road comes out from under its carriageway's edge and no piece lies over another's
    /// lanes. The paint between a carriageway and its slip road, the lane line and the gore with its chevrons, is
    /// <see cref="AddMotorwayFork"/>'s.
    /// </summary>
    public sealed partial class RoadMeshBuilder
    {
        /// <summary>How the segment being drawn is laid; null as it is. Cleared with the mesh.</summary>
        public MotorwayRibbons.Ribbon Ribbon;

        /// <summary>Whether the ribbon's cuts are made (not for what stands under a deck).</summary>
        public bool RibbonCuts = true;

        /// <summary>The strip being drawn is raised (a pavement, a verge): it is cut at the ribbon's <see cref="MotorwayRibbons.Ribbon.RaisedCuts"/> too.</summary>
        bool m_Raised;

        /// <summary>The gore's surface keeps this far off the edge lines beside it, metres.</summary>
        const float GoreInset = 0.1f;

        /// <summary>The slip road is marked off from the carriageway once it is this wide, metres; both edge lines lie within <see cref="LinesHalf"/> of the carriageway's edge.</summary>
        const float LaneLineFrom = 1f, LinesHalf = 0.32f;

        readonly List<float3> m_CutA = new List<float3>(8), m_CutB = new List<float3>(8);

        /// <summary>A triangle of a piece laid as a ribbon: each corner moved, then what lies beyond the ribbon's cuts taken away.</summary>
        void AddRibbonTriangle(int subMesh, float3 p0, float3 p1, float3 p2, float3 normal)
        {
            if (Ribbon.Patches.Count > 0) AddRibbonPart(subMesh, p0, p1, p2, Ribbon.PointOf(p0.xz), Ribbon.PointOf(p1.xz), Ribbon.PointOf(p2.xz), normal);
            else LayRibbonTriangle(subMesh, p0, p1, p2, normal);
        }

        /// <summary>
        /// A triangle of a piece with stretches laid in its carriageway's surface (<see cref="MotorwayRibbons.Patch"/>), split on the
        /// line across the piece where one ends. <paramref name="a"/>, <paramref name="b"/> and <paramref name="c"/>: the corners along the piece.
        /// </summary>
        void AddRibbonPart(int subMesh, float3 p0, float3 p1, float3 p2, float a, float b, float c, float3 normal)
        {
            foreach (MotorwayRibbons.Patch patch in Ribbon.Patches)
            {
                if (subMesh != SurfaceSubMesh(patch.Own)) continue;
                var along = new float3(a, b, c);
                if (math.cmax(along) <= patch.From + 1e-3f || math.cmin(along) >= patch.To - 1e-3f) continue;
                if (SplitAt(patch.From, subMesh, p0, p1, p2, a, b, c, normal) || SplitAt(patch.To, subMesh, p0, p1, p2, a, b, c, normal)) return;
                subMesh = SurfaceSubMesh(patch.As);
                break;
            }

            LayRibbonTriangle(subMesh, p0, p1, p2, normal);
        }

        void LayRibbonTriangle(int subMesh, float3 p0, float3 p1, float3 p2, float3 normal)
        {
            p0.xz = Ribbon.Lay(p0.xz);
            p1.xz = Ribbon.Lay(p1.xz);
            p2.xz = Ribbon.Lay(p2.xz);
            if (!RibbonCuts || (Ribbon.Cuts.Count == 0 && !(m_Raised && Ribbon.RaisedCuts.Count > 0)))
            {
                Place(subMesh, p0, p1, p2, normal);
                return;
            }

            m_CutA.Clear();
            m_CutA.Add(p0);
            m_CutA.Add(p1);
            m_CutA.Add(p2);
            // Over the carriageway's edge line by a little, so the line between the two roads is the fork's own.
            foreach (MotorwayRibbons.Cut cut in Ribbon.Cuts) CutBy(cut, MotorwayRibbons.Lap);
            if (m_Raised)
            {
                foreach (MotorwayRibbons.Cut cut in Ribbon.RaisedCuts) CutBy(cut, 0.02f);
            }

            for (int i = 2; i < m_CutA.Count; i++)
            {
                Place(subMesh, m_CutA[0], m_CutA[i - 1], m_CutA[i], normal);
            }
        }

        /// <summary>Adds a triangle in two parts, on each side of a line across the piece; false where it lies on one side.</summary>
        bool SplitAt(float line, int subMesh, float3 p0, float3 p1, float3 p2, float a, float b, float c, float3 normal)
        {
            if (math.cmin(new float3(a, b, c)) >= line - 1e-3f || math.cmax(new float3(a, b, c)) <= line + 1e-3f) return false;
            // The corner alone on its side first.
            bool beyondA = a > line, beyondB = b > line, beyondC = c > line;
            if (beyondB != beyondA && beyondB != beyondC) (p0, p1, p2, a, b, c) = (p1, p2, p0, b, c, a);
            else if (beyondC != beyondA && beyondC != beyondB) (p0, p1, p2, a, b, c) = (p2, p0, p1, c, a, b);
            float3 ab = math.lerp(p0, p1, math.saturate((line - a) / (b - a))), ac = math.lerp(p0, p2, math.saturate((line - a) / (c - a)));
            AddRibbonPart(subMesh, p0, ab, ac, a, line, line, normal);
            AddRibbonPart(subMesh, ab, p1, p2, line, b, c, normal);
            AddRibbonPart(subMesh, ab, p2, ac, line, c, line, normal);
            return true;
        }

        /// <summary>Keeps the part of the polygon in <see cref="m_CutA"/> that lies on a cut's kept side, or within <paramref name="lap"/> metres of its edge.</summary>
        void CutBy(MotorwayRibbons.Cut cut, float lap)
        {
            int n = m_CutA.Count;
            if (n < 3) return;
            m_CutB.Clear();
            float3 previous = m_CutA[n - 1];
            float before = cut.Beyond(previous.xz) + lap;
            for (int i = 0; i < n; i++)
            {
                float3 p = m_CutA[i];
                float beyond = cut.Beyond(p.xz) + lap;
                if (beyond >= 0f != before >= 0f) m_CutB.Add(math.lerp(previous, p, before / (before - beyond)));
                if (beyond >= 0f) m_CutB.Add(p);
                previous = p;
                before = beyond;
            }

            m_CutA.Clear();
            m_CutA.AddRange(m_CutB);
        }

        /// <summary>
        /// The paint of a diverge or merge, in place of a plate: along the carriageway's edge, the dashed lane line
        /// while the slip road runs beside it, then the gore opening between the two, paved, with chevrons, until it is
        /// <see cref="MotorwayRibbons.NoseWidth"/> wide. <paramref name="decks"/> says for each station whether the
        /// carriageway is on a deck there (the station's own height).
        /// </summary>
        public void AddMotorwayFork(MotorwayRibbons.ForkPlan fork, IReadOnlyList<bool> decks)
        {
            List<MotorwayRibbons.Station> stations = fork.Stations;
            if (stations.Count < 2) return;
            bool onDeck = m_OnDeck;
            float bias = SurfaceBias;
            SurfaceBias = fork.Lift;
            try
            {
                PatternAlong(stations[stations.Count - 1].Edge - stations[0].Edge);
                float sinceChevron = ChevronSpacing * 0.5f, along = 0f;
                for (int i = 1; i < stations.Count; i++)
                {
                    MotorwayRibbons.Station a = stations[i - 1], b = stations[i];
                    m_OnDeck = decks[i - 1] && decks[i];
                    int surfaceSubMesh = SurfaceSubMesh(a.Surface);
                    float3 outA = new float3(a.Out.x, 0f, a.Out.y), outB = new float3(b.Out.x, 0f, b.Out.y);
                    float3 ea = PieceLevel(a.Edge), eb = PieceLevel(b.Edge);
                    float length = math.distance(ea.xz, eb.xz);
                    if (length < 1e-3f) continue;
                    if (b.Near <= MotorwayRibbons.Lap)
                    {
                        // Beside the carriageway: the two roads' edge lines give way to one lane line between them, dashed as a segment's.
                        if (b.Far > LaneLineFrom) AddQuadUp(surfaceSubMesh, ea - outA * LinesHalf + Up(AsphaltY), ea + outA * LinesHalf + Up(AsphaltY), eb + outB * LinesHalf + Up(AsphaltY), eb - outB * LinesHalf + Up(AsphaltY));
                        float from = along, to = along + length, period = DashLength + DashGap;
                        for (float start = math.floor(from / period) * period; start < to && b.Far > LaneLineFrom; start += period)
                        {
                            float d0 = math.max(start, from), d1 = math.min(start + DashLength, to);
                            if (d1 - d0 < 0.05f) continue;
                            AddMarkingLine(math.lerp(ea, eb, (d0 - from) / length), math.lerp(ea, eb, (d1 - from) / length));
                        }
                    }
                    else
                    {
                        float na = math.max(0f, a.Near), nb = b.Near;
                        float ia = math.min(GoreInset, na * 0.5f), ib = math.min(GoreInset, nb * 0.5f);
                        float3 a0 = ea + outA * ia, a1 = ea + outA * (na - ia), b0 = eb + outB * ib, b1 = eb + outB * (nb - ib);
                        AddQuadUp(surfaceSubMesh, a0 + Up(AsphaltY), a1 + Up(AsphaltY), b1 + Up(AsphaltY), b0 + Up(AsphaltY));
                        if (m_OnDeck)
                        {
                            float3 down = Up(-RoadEngineering.DeckDepth);
                            AddTriangleDown(PavementSubMesh, a0 + down, a1 + down, b1 + down);
                            AddTriangleDown(PavementSubMesh, a0 + down, b1 + down, b0 + down);
                        }

                        sinceChevron += length;
                        if (sinceChevron >= ChevronSpacing && nb > 0.6f)
                        {
                            // A chevron pointing back to the node: from each edge out to the middle further on.
                            sinceChevron = 0f;
                            float3 middle = (b0 + b1) * 0.5f;
                            AddMarkingLine(math.lerp(a0, b0, 0.2f), middle, MarkingHalfWidth * 2f);
                            AddMarkingLine(math.lerp(a1, b1, 0.2f), middle, MarkingHalfWidth * 2f);
                        }
                    }

                    along += length;
                }
            }
            finally
            {
                m_OnDeck = onDeck;
                SurfaceBias = bias;
            }
        }

        /// <summary>A plain surface on the ground within a convex ring of points, for a crossroads drawn as one; the roads' own ends lie over it.</summary>
        public void AddSurface(IReadOnlyList<System.Numerics.Vector2> ring, int surfaceSubMesh)
        {
            float3 At(int i) => new float3(ring[i].X, AsphaltY, ring[i].Y);
            for (int i = 2; i < ring.Count; i++) AddTriangleUp(surfaceSubMesh, At(0), At(i - 1), At(i));
        }

        /// <summary>A point as a fork lays it: at its own height on a deck, else on the ground.</summary>
        float3 PieceLevel(float3 p) => m_OnDeck ? p : Flat(p);
    }
}
