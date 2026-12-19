using System;
using Unity.Mathematics;

namespace OpenSquare.Core.Zoning
{
    /// <summary>An oriented rectangle on the ground (X/Z), for plots, footprints and overlap tests.</summary>
    public struct Rect2
    {
        public float2 Centre;

        /// <summary>Unit direction of the rectangle's depth axis. For a plot it points from the plot to its street.</summary>
        public float2 Forward;

        /// <summary>Half the width (across Forward) and half the depth (along Forward).</summary>
        public float2 HalfSize;

        public Rect2(float2 centre, float2 forward, float2 halfSize)
        {
            Centre = centre;
            Forward = math.normalizesafe(forward, new float2(0f, 1f));
            HalfSize = halfSize;
        }

        /// <summary>Unit direction across the rectangle, to the right of Forward.</summary>
        public readonly float2 Right => new float2(Forward.y, -Forward.x);

        public readonly float Area => HalfSize.x * HalfSize.y * 4f;

        /// <summary>A point given in the rectangle's own axes (x across, y along Forward).</summary>
        public readonly float2 Point(float2 local) => Centre + Right * local.x + Forward * local.y;

        public readonly void Corners(Span<float2> corners)
        {
            corners[0] = Point(new float2(-HalfSize.x, -HalfSize.y));
            corners[1] = Point(new float2(HalfSize.x, -HalfSize.y));
            corners[2] = Point(new float2(HalfSize.x, HalfSize.y));
            corners[3] = Point(new float2(-HalfSize.x, HalfSize.y));
        }

        public readonly bool Contains(float2 p, float margin = 0f)
        {
            float2 d = p - Centre;
            return math.abs(math.dot(d, Right)) <= HalfSize.x + margin && math.abs(math.dot(d, Forward)) <= HalfSize.y + margin;
        }

        /// <summary>Bounds on X/Z as (min.x, min.z, max.x, max.z).</summary>
        public readonly float4 Bounds()
        {
            float2 extent = math.abs(Right) * HalfSize.x + math.abs(Forward) * HalfSize.y;
            return new float4(Centre - extent, Centre + extent);
        }

        /// <summary>Whether two rectangles overlap by more than a sliver (separating axis test).</summary>
        public static bool Overlap(in Rect2 a, in Rect2 b, float tolerance = 0.05f)
        {
            return !Separated(a, b, a.Right, tolerance) && !Separated(a, b, a.Forward, tolerance) &&
                   !Separated(a, b, b.Right, tolerance) && !Separated(a, b, b.Forward, tolerance);
        }

        static bool Separated(in Rect2 a, in Rect2 b, float2 axis, float tolerance)
        {
            float ra = math.abs(math.dot(a.Right, axis)) * a.HalfSize.x + math.abs(math.dot(a.Forward, axis)) * a.HalfSize.y;
            float rb = math.abs(math.dot(b.Right, axis)) * b.HalfSize.x + math.abs(math.dot(b.Forward, axis)) * b.HalfSize.y;
            return math.abs(math.dot(b.Centre - a.Centre, axis)) >= ra + rb - tolerance;
        }
    }
}
