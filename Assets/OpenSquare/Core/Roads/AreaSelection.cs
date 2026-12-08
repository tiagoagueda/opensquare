using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Roads
{
    /// <summary>What an area bulldoze takes (issue #689).</summary>
    [Flags]
    public enum DemolitionFilter
    {
        None = 0,

        /// <summary>Roads and tracks on the ground or on bridges.</summary>
        Roads = 1,

        /// <summary>Zoned buildings and public service buildings.</summary>
        Buildings = 2,

        /// <summary>Placed props and landmarks, trees apart.</summary>
        Props = 4,

        /// <summary>Placed trees.</summary>
        Trees = 8,

        /// <summary>Road and rail tunnels, buried utility lines, utility galleries and underground malls.</summary>
        Underground = 16,

        /// <summary>Overhead lines, utility facilities and oil pipelines (issue #828).</summary>
        Utilities = 32,

        /// <summary>Transport stops, stations, depots and car parks (issue #828).</summary>
        Transport = 64,

        /// <summary>Retaining walls, flood walls, levees, quays and canals (issue #828).</summary>
        Waterworks = 128,

        /// <summary>Natural woodland, with a state permit (M13 wave 2).</summary>
        Woodland = 256,

        All = Roads | Buildings | Props | Trees | Utilities | Underground | Transport | Waterworks | Woodland,
    }

    /// <summary>
    /// The rectangle an area bulldoze is dragged over, in map metres (x, z),
    /// along the map's axes or turned by an angle (issue #828), and the bounds
    /// of one go (issue #689). Pure, so it is tested in .NET.
    /// </summary>
    public readonly struct AreaSelection
    {
        /// <summary>The longest a side may be dragged, metres.</summary>
        public const float MaxSide = 1000f;

        /// <summary>The most things one confirmation removes; the rest take another drag.</summary>
        public const int MaxItems = 500;

        /// <summary>The box round the rectangle, along the map's axes (the rectangle itself when it is not turned).</summary>
        public readonly float MinX, MinZ, MaxX, MaxZ;

        /// <summary>How far the rectangle is turned, degrees (0: along the axes).</summary>
        public readonly float AngleDegrees;

        // A turned rectangle: its centre, its half sides along (cos, sin) and (-sin, cos).
        readonly float m_Cx, m_Cz, m_Cos, m_Sin, m_HalfU, m_HalfV;
        readonly bool m_Turned;

        AreaSelection(float minX, float minZ, float maxX, float maxZ)
        {
            MinX = minX;
            MinZ = minZ;
            MaxX = maxX;
            MaxZ = maxZ;
            AngleDegrees = 0f;
            m_Cx = m_Cz = m_Cos = m_Sin = m_HalfU = m_HalfV = 0f;
            m_Turned = false;
        }

        AreaSelection(float cx, float cz, float halfU, float halfV, float cos, float sin, float angleDegrees)
        {
            m_Cx = cx;
            m_Cz = cz;
            m_HalfU = halfU;
            m_HalfV = halfV;
            m_Cos = cos;
            m_Sin = sin;
            AngleDegrees = angleDegrees;
            m_Turned = true;
            float ex = Math.Abs(cos) * halfU + Math.Abs(sin) * halfV;
            float ez = Math.Abs(sin) * halfU + Math.Abs(cos) * halfV;
            MinX = cx - ex;
            MaxX = cx + ex;
            MinZ = cz - ez;
            MaxZ = cz + ez;
        }

        /// <summary>The length of the side along the turned axis (the width when not turned), metres.</summary>
        public float Width => m_Turned ? 2f * m_HalfU : MaxX - MinX;

        /// <summary>The length of the other side, metres.</summary>
        public float Depth => m_Turned ? 2f * m_HalfV : MaxZ - MinZ;

        /// <summary>The rectangle from where the drag began to where it is, each side at most <see cref="MaxSide"/> from the start.</summary>
        public static AreaSelection Drag(float fromX, float fromZ, float toX, float toZ)
        {
            float x = fromX + Math.Max(-MaxSide, Math.Min(MaxSide, toX - fromX));
            float z = fromZ + Math.Max(-MaxSide, Math.Min(MaxSide, toZ - fromZ));
            return new AreaSelection(Math.Min(fromX, x), Math.Min(fromZ, z), Math.Max(fromX, x), Math.Max(fromZ, z));
        }

        /// <summary>
        /// As <see cref="Drag(float, float, float, float)"/>, the rectangle turned by <paramref name="angleDegrees"/>
        /// about where the drag began: the drag's two ends are opposite corners, measured along the turned sides.
        /// An angle of 0 is the rectangle along the axes.
        /// </summary>
        public static AreaSelection Drag(float fromX, float fromZ, float toX, float toZ, float angleDegrees)
        {
            float turn = angleDegrees % 360f;
            if (turn == 0f) return Drag(fromX, fromZ, toX, toZ);
            double rad = turn * Math.PI / 180.0;
            float cos = (float)Math.Cos(rad), sin = (float)Math.Sin(rad);
            float dx = toX - fromX, dz = toZ - fromZ;
            float u = Math.Max(-MaxSide, Math.Min(MaxSide, dx * cos + dz * sin));
            float v = Math.Max(-MaxSide, Math.Min(MaxSide, -dx * sin + dz * cos));
            float cx = fromX + (u * cos - v * sin) * 0.5f;
            float cz = fromZ + (u * sin + v * cos) * 0.5f;
            return new AreaSelection(cx, cz, Math.Abs(u) * 0.5f, Math.Abs(v) * 0.5f, cos, sin, turn);
        }

        public bool Contains(float x, float z)
        {
            if (!m_Turned) return x >= MinX && x <= MaxX && z >= MinZ && z <= MaxZ;
            float dx = x - m_Cx, dz = z - m_Cz;
            float u = dx * m_Cos + dz * m_Sin;
            float v = -dx * m_Sin + dz * m_Cos;
            return Math.Abs(u) <= m_HalfU + 1e-3f && Math.Abs(v) <= m_HalfV + 1e-3f;
        }

        /// <summary>The four corners in order round the rectangle, as (x, z).</summary>
        public void Corners(float[] xs, float[] zs)
        {
            if (!m_Turned)
            {
                xs[0] = MinX; zs[0] = MinZ;
                xs[1] = MaxX; zs[1] = MinZ;
                xs[2] = MaxX; zs[2] = MaxZ;
                xs[3] = MinX; zs[3] = MaxZ;
                return;
            }

            for (int k = 0; k < 4; k++)
            {
                float u = (k == 0 || k == 3) ? -m_HalfU : m_HalfU;
                float v = k < 2 ? -m_HalfV : m_HalfV;
                xs[k] = m_Cx + u * m_Cos - v * m_Sin;
                zs[k] = m_Cz + u * m_Sin + v * m_Cos;
            }
        }

        /// <summary>Cuts a list of what was found to the first <see cref="MaxItems"/>; returns how many were left out.</summary>
        public static int Bound<T>(List<T> items, int max = MaxItems)
        {
            int over = Math.Max(0, items.Count - max);
            if (over > 0) items.RemoveRange(max, over);
            return over;
        }
    }
}
