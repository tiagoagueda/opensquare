using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Transit;
using Unity.Mathematics;

namespace OpenSquare.Presentation.Roads
{
    /// <summary>
    /// A street drawn round its tram stops (#1286), from the shape its lanes are built with
    /// (<see cref="TramStopShape"/>): strips narrower and moved over round an island, the tracks and their
    /// rails spread round a central platform, a kerb laid flat where the cars cross it onto the track at a cape,
    /// and the lane lines along the strips' edges as they are there.
    /// </summary>
    public sealed partial class RoadMeshBuilder
    {
        /// <summary>The shape of the next segment added, or null; the caller sets and clears it as <see cref="Pockets"/>.</summary>
        public TramStopShape StopShape;

        /// <summary>The places on the segment's whole curve its drawn part starts and ends at (the parameters its junctions trim it to).</summary>
        public float2 StopShapeSpan = new float2(0f, 1f);

        /// <summary>Strips narrower than this get no line beside them, metres.</summary>
        const float LeastLinedWidth = 1f;

        /// <summary>What <see cref="ShiftAt"/> follows while a strip's rails or a line are drawn: the strip, and its lane's path or one of its edges.</summary>
        enum Follow : byte { Nothing, Path, LeftEdge, RightEdge }
        Follow m_Follow;
        int m_FollowStrip;

        void FollowStrip(int strip, Follow what)
        {
            m_FollowStrip = strip;
            m_Follow = StopShape != null && StopShape.Moves(strip) ? what : Follow.Nothing;
        }

        float StreetMetres(float t) => StopShape.MetresAt(math.lerp(StopShapeSpan.x, StopShapeSpan.y, t));

        /// <summary>How far what is drawn lies from its usual line at <paramref name="t"/> along the segment, metres to the right.</summary>
        float ShiftAt(float t)
        {
            if (m_Follow == Follow.Nothing) return 0f;
            float metres = StreetMetres(t);
            return m_Follow switch
            {
                Follow.Path => StopShape.PathShift(m_FollowStrip, metres),
                Follow.LeftEdge => StopShape.Edges(m_FollowStrip, metres).x - StopShape.Usual(m_FollowStrip).x,
                _ => StopShape.Edges(m_FollowStrip, metres).y - StopShape.Usual(m_FollowStrip).y,
            };
        }

        /// <summary>Whether the line at strip <paramref name="k"/>'s left edge has a lane to each side there: not where a stop took one.</summary>
        bool LineShown(int k, float t)
        {
            if (StopShape == null || k <= 0 || !StopShape.Moves(k) && !StopShape.Moves(k - 1)) return true;
            float metres = StreetMetres(t);
            float2 left = StopShape.Edges(k - 1, metres), right = StopShape.Edges(k, metres);
            return left.y - left.x >= LeastLinedWidth && right.y - right.x >= LeastLinedWidth && right.x - left.y < 0.01f;
        }

        /// <summary>One slice of every strip of a street with stops, from <paramref name="i"/> - 1 to i of the slice points, and asphalt in the room between strips that moved apart.</summary>
        void AddStopSlice(int i, float t0, float t1, float2[] edges, bool[] raised, int[] subMesh)
        {
            float3 p0 = m_SliceP[i - 1], r0 = m_SliceR[i - 1], p1 = m_SliceP[i], r1 = m_SliceR[i];
            float a = StreetMetres(t0), b = StreetMetres(t1), middle = (a + b) * 0.5f, step = b - a;
            int lanes = edges.Length;
            bool Up(int k, float at) => k >= 0 && k < lanes && raised[k] && !StopShape.IsFlat(k, at);
            for (int k = 0; k < lanes; k++)
            {
                float2 e0 = StopShape.Edges(k, a), e1 = StopShape.Edges(k, b);
                float2 left0 = k > 0 ? StopShape.Edges(k - 1, a) : e0, left1 = k > 0 ? StopShape.Edges(k - 1, b) : e1;
                bool apart = k > 0 && math.max(e0.x - left0.y, e1.x - left1.y) > 0.01f;
                if (apart)
                {
                    AddLaneSlice(p0, r0, p1, r1, FitEdges(new float2(left0.y, e0.x), i - 1), FitEdges(new float2(left1.y, e1.x), i), false, false, false, false, false, AsphaltSubMesh);
                }

                if (math.max(e0.y - e0.x, e1.y - e1.x) < 0.01f) continue; // taken by a stop
                // A turn pocket cut into a median (#563): stops keep clear of it, along the same street.
                if (raised[k] && Pockets.Count > 0 && PocketOf(k, out PocketCut cut) &&
                    AddPocketSlice(cut, t0, t1, p0, r0, p1, r1, e0, k > 0 && raised[k - 1], k < lanes - 1 && raised[k + 1], k == 0, k == lanes - 1, subMesh[k]))
                {
                    continue;
                }

                bool up = Up(k, middle);
                bool gapRight = k < lanes - 1 && math.max(StopShape.Edges(k + 1, a).x - e0.y, StopShape.Edges(k + 1, b).x - e1.y) > 0.01f;
                e0 = FitEdges(e0, i - 1);
                e1 = FitEdges(e1, i);
                AddLaneSlice(p0, r0, p1, r1, e0, e1, up, !apart && Up(k - 1, middle), !gapRight && Up(k + 1, middle), k == 0, k == lanes - 1,
                    raised[k] && !up ? AsphaltSubMesh : subMesh[k]);

                // The end of a kerb laid flat from here on, or up to here.
                if (!up || i == 1) continue;
                float3 along = p1 - p0;
                if (!Up(k, middle - step)) AddWall(p0 + r0 * e0.x, p0 + r0 * e0.y, -along);
                if (!Up(k, middle + step)) AddWall(p1 + r1 * e1.x, p1 + r1 * e1.y, along);
            }
        }
    }
}
