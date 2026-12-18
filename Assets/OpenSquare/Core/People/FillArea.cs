using System;
using OpenSquare.Core.Roads;

namespace OpenSquare.Core.People
{
    /// <summary>
    /// The ground the fill cheat covers (issue #879): a disc round a building, or the
    /// rectangle a player dragged (<see cref="AreaSelection"/>, turned or not). Pure, so it is tested in .NET.
    /// </summary>
    public readonly struct FillArea
    {
        readonly float m_Cx, m_Cz, m_Reach;
        readonly bool m_Rect;
        readonly AreaSelection m_Selection;

        FillArea(float cx, float cz, float reach, bool rect, AreaSelection selection)
        {
            m_Cx = cx;
            m_Cz = cz;
            m_Reach = reach;
            m_Rect = rect;
            m_Selection = selection;
        }

        /// <summary>The centre, metres.</summary>
        public float CentreX => m_Cx;

        /// <summary>The centre, metres.</summary>
        public float CentreZ => m_Cz;

        /// <summary>The distance from the centre to the farthest point: the disc's radius, or half a rectangle's diagonal.</summary>
        public float Reach => m_Reach;

        public bool IsRectangle => m_Rect;

        public static FillArea Disc(float cx, float cz, float radius) =>
            new FillArea(cx, cz, Math.Max(0f, radius), false, default);

        /// <summary>The rectangle dragged from one corner to the opposite one, turned by <paramref name="angleDegrees"/> (as the area tools do).</summary>
        public static FillArea Rectangle(float fromX, float fromZ, float toX, float toZ, float angleDegrees)
        {
            AreaSelection s = AreaSelection.Drag(fromX, fromZ, toX, toZ, angleDegrees);
            float cx = (s.MinX + s.MaxX) * 0.5f, cz = (s.MinZ + s.MaxZ) * 0.5f;
            float half = (float)Math.Sqrt(s.Width * (double)s.Width + s.Depth * (double)s.Depth) * 0.5f;
            return new FillArea(cx, cz, half, true, s);
        }

        /// <summary>Whether a point lies inside (a disc's edge counts).</summary>
        public bool Contains(float x, float z)
        {
            if (m_Rect) return m_Selection.Contains(x, z);
            double dx = x - m_Cx, dz = z - m_Cz;
            return dx * dx + dz * dz <= (double)m_Reach * m_Reach;
        }
    }
}
