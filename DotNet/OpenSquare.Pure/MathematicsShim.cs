// A stand-in for the small part of Unity.Mathematics the lane network and the
// traffic network use (issue #1242), so LaneNetworkBuilder and TrafficNetwork
// build as plain .NET and a test can import a junction, build its lanes and
// route over them without Unity. Only used by DotNet/; Unity never sees this
// file, and it is written from the API's documented behaviour, not copied.
//
// Keep it to plain values with the same results as Unity.Mathematics outside
// Burst: single-precision maths, normalizesafe's threshold, hash's constants
// (lane keys hash with it). Add a member when a linked file needs one.
using System;

namespace Unity.Mathematics
{
    public struct float2 : IEquatable<float2>
    {
        public float x, y;

        public float2(float x, float y)
        {
            this.x = x;
            this.y = y;
        }

        public float2(float v)
        {
            x = y = v;
        }

        public static readonly float2 zero = default;

        public float this[int i]
        {
            readonly get => i == 0 ? x : i == 1 ? y : throw new IndexOutOfRangeException();
            set
            {
                if (i == 0) x = value;
                else if (i == 1) y = value;
                else throw new IndexOutOfRangeException();
            }
        }

        public float2 yx => new float2(y, x);

        public static implicit operator float2(float v) => new float2(v);

        public static float2 operator +(float2 a, float2 b) => new float2(a.x + b.x, a.y + b.y);
        public static float2 operator -(float2 a, float2 b) => new float2(a.x - b.x, a.y - b.y);
        public static float2 operator *(float2 a, float2 b) => new float2(a.x * b.x, a.y * b.y);
        public static float2 operator /(float2 a, float2 b) => new float2(a.x / b.x, a.y / b.y);
        public static float2 operator *(float2 a, float b) => new float2(a.x * b, a.y * b);
        public static float2 operator *(float a, float2 b) => new float2(a * b.x, a * b.y);
        public static float2 operator /(float2 a, float b) => new float2(a.x / b, a.y / b);
        public static float2 operator +(float2 a, float b) => new float2(a.x + b, a.y + b);
        public static float2 operator -(float2 a, float b) => new float2(a.x - b, a.y - b);
        public static float2 operator -(float2 a) => new float2(-a.x, -a.y);

        public readonly bool Equals(float2 o) => x == o.x && y == o.y;
        public override readonly bool Equals(object o) => o is float2 v && Equals(v);
        public override readonly int GetHashCode() => (int)math.hash(this);
        public override readonly string ToString() => $"float2({x}f, {y}f)";
    }

    public struct float3 : IEquatable<float3>
    {
        public float x, y, z;

        public float3(float x, float y, float z)
        {
            this.x = x;
            this.y = y;
            this.z = z;
        }

        public float3(float2 xy, float z)
        {
            x = xy.x;
            y = xy.y;
            this.z = z;
        }

        public float3(float x, float2 yz)
        {
            this.x = x;
            y = yz.x;
            z = yz.y;
        }

        public float3(float v)
        {
            x = y = z = v;
        }

        public static readonly float3 zero = default;

        public float this[int i]
        {
            readonly get => i == 0 ? x : i == 1 ? y : i == 2 ? z : throw new IndexOutOfRangeException();
            set
            {
                if (i == 0) x = value;
                else if (i == 1) y = value;
                else if (i == 2) z = value;
                else throw new IndexOutOfRangeException();
            }
        }

        public float2 xz
        {
            readonly get => new float2(x, z);
            set
            {
                x = value.x;
                z = value.y;
            }
        }

        public float2 xy
        {
            readonly get => new float2(x, y);
            set
            {
                x = value.x;
                y = value.y;
            }
        }

        public readonly float2 zx => new float2(z, x);
        public readonly float2 yz => new float2(y, z);

        public static implicit operator float3(float v) => new float3(v);

        public static float3 operator +(float3 a, float3 b) => new float3(a.x + b.x, a.y + b.y, a.z + b.z);
        public static float3 operator -(float3 a, float3 b) => new float3(a.x - b.x, a.y - b.y, a.z - b.z);
        public static float3 operator *(float3 a, float3 b) => new float3(a.x * b.x, a.y * b.y, a.z * b.z);
        public static float3 operator /(float3 a, float3 b) => new float3(a.x / b.x, a.y / b.y, a.z / b.z);
        public static float3 operator *(float3 a, float b) => new float3(a.x * b, a.y * b, a.z * b);
        public static float3 operator *(float a, float3 b) => new float3(a * b.x, a * b.y, a * b.z);
        public static float3 operator /(float3 a, float b) => new float3(a.x / b, a.y / b, a.z / b);
        public static float3 operator +(float3 a, float b) => new float3(a.x + b, a.y + b, a.z + b);
        public static float3 operator -(float3 a, float b) => new float3(a.x - b, a.y - b, a.z - b);
        public static float3 operator -(float3 a) => new float3(-a.x, -a.y, -a.z);

        public readonly bool Equals(float3 o) => x == o.x && y == o.y && z == o.z;
        public override readonly bool Equals(object o) => o is float3 v && Equals(v);
        public override readonly int GetHashCode() => (int)math.hash(this);
        public override readonly string ToString() => $"float3({x}f, {y}f, {z}f)";
    }

    public struct float4 : IEquatable<float4>
    {
        public float x, y, z, w;

        public float4(float x, float y, float z, float w)
        {
            this.x = x;
            this.y = y;
            this.z = z;
            this.w = w;
        }

        public float4(float2 xy, float2 zw)
        {
            x = xy.x;
            y = xy.y;
            z = zw.x;
            w = zw.y;
        }

        public float4(float3 xyz, float w)
        {
            x = xyz.x;
            y = xyz.y;
            z = xyz.z;
            this.w = w;
        }

        public readonly float2 xy => new float2(x, y);
        public readonly float2 zw => new float2(z, w);

        public readonly bool Equals(float4 o) => x == o.x && y == o.y && z == o.z && w == o.w;
        public override readonly bool Equals(object o) => o is float4 v && Equals(v);
        public override readonly int GetHashCode() => unchecked((int)(math.asuint(x) * 31u + math.asuint(y) * 17u + math.asuint(z) * 7u + math.asuint(w)));
        public override readonly string ToString() => $"float4({x}f, {y}f, {z}f, {w}f)";
    }

    public struct int2 : IEquatable<int2>
    {
        public int x, y;

        public int2(int x, int y)
        {
            this.x = x;
            this.y = y;
        }

        public readonly bool Equals(int2 o) => x == o.x && y == o.y;
        public override readonly bool Equals(object o) => o is int2 v && Equals(v);
        public override readonly int GetHashCode() => (int)math.hash(this);
    }

    public struct uint4 : IEquatable<uint4>
    {
        public uint x, y, z, w;

        public uint4(uint x, uint y, uint z, uint w)
        {
            this.x = x;
            this.y = y;
            this.z = z;
            this.w = w;
        }

        public static uint4 operator ^(uint4 a, uint b) => new uint4(a.x ^ b, a.y ^ b, a.z ^ b, a.w ^ b);

        public readonly bool Equals(uint4 o) => x == o.x && y == o.y && z == o.z && w == o.w;
        public override readonly bool Equals(object o) => o is uint4 v && Equals(v);
        public override readonly int GetHashCode() => (int)math.hash(this);
    }

    public static class math
    {
        public const float PI = 3.14159265358979323846f;
        public const float EPSILON = 1.1920928955078125e-7f;
        public const float FLT_MIN_NORMAL = 1.175494351e-38f;
        public const float TODEGREES = 57.29577951308232f;
        public const float TORADIANS = 0.017453292519943296f;

        // ---------------------------------------------------------------- scalars

        public static float min(float a, float b) => float.IsNaN(b) || a < b ? a : b;
        public static float max(float a, float b) => float.IsNaN(b) || a > b ? a : b;
        public static int min(int a, int b) => a < b ? a : b;
        public static int max(int a, int b) => a > b ? a : b;
        public static uint min(uint a, uint b) => a < b ? a : b;
        public static uint max(uint a, uint b) => a > b ? a : b;
        public static long min(long a, long b) => a < b ? a : b;
        public static long max(long a, long b) => a > b ? a : b;
        public static ulong min(ulong a, ulong b) => a < b ? a : b;
        public static ulong max(ulong a, ulong b) => a > b ? a : b;
        public static double min(double a, double b) => double.IsNaN(b) || a < b ? a : b;
        public static double max(double a, double b) => double.IsNaN(b) || a > b ? a : b;
        public static float abs(float a) => Math.Abs(a);
        public static int abs(int a) => Math.Abs(a);
        public static double abs(double a) => Math.Abs(a);
        public static float clamp(float v, float lo, float hi) => max(lo, min(hi, v));
        public static int clamp(int v, int lo, int hi) => max(lo, min(hi, v));
        public static double clamp(double v, double lo, double hi) => max(lo, min(hi, v));
        public static float saturate(float v) => clamp(v, 0f, 1f);
        public static float lerp(float a, float b, float t) => a + t * (b - a);
        public static double lerp(double a, double b, double t) => a + t * (b - a);
        public static float unlerp(float a, float b, float x) => (x - a) / (b - a);
        public static float smoothstep(float xMin, float xMax, float x)
        {
            float t = saturate((x - xMin) / (xMax - xMin));
            return t * t * (3f - 2f * t);
        }

        public static float sqrt(float v) => (float)Math.Sqrt(v);
        public static double sqrt(double v) => Math.Sqrt(v);
        public static float rsqrt(float v) => 1f / sqrt(v);
        public static float sin(float v) => (float)Math.Sin(v);
        public static float cos(float v) => (float)Math.Cos(v);
        public static float tan(float v) => (float)Math.Tan(v);
        public static float asin(float v) => (float)Math.Asin(v);
        public static float acos(float v) => (float)Math.Acos(v);
        public static float atan(float v) => (float)Math.Atan(v);
        public static float atan2(float y, float x) => (float)Math.Atan2(y, x);
        public static double sin(double v) => Math.Sin(v);
        public static double cos(double v) => Math.Cos(v);
        public static double atan2(double y, double x) => Math.Atan2(y, x);
        public static float degrees(float radians) => radians * TODEGREES;
        public static float radians(float degrees) => degrees * TORADIANS;
        public static float round(float v) => (float)Math.Round(v, MidpointRounding.ToEven);
        public static double round(double v) => Math.Round(v, MidpointRounding.ToEven);
        public static float floor(float v) => (float)Math.Floor(v);
        public static float ceil(float v) => (float)Math.Ceiling(v);
        public static double floor(double v) => Math.Floor(v);
        public static double ceil(double v) => Math.Ceiling(v);
        public static float sign(float v) => v > 0f ? 1f : v < 0f ? -1f : 0f;
        public static float pow(float a, float b) => (float)Math.Pow(a, b);
        public static float exp(float v) => (float)Math.Exp(v);
        public static float log(float v) => (float)Math.Log(v);
        public static float select(float a, float b, bool c) => c ? b : a;
        public static int select(int a, int b, bool c) => c ? b : a;
        public static bool isfinite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);
        public static bool isnan(float v) => float.IsNaN(v);
        public static float frac(float v) => v - floor(v);
        public static float fmod(float a, float b) => a % b;

        public static unsafe uint asuint(float v) => *(uint*)&v;
        public static unsafe float asfloat(uint v) => *(float*)&v;
        public static uint asuint(int v) => unchecked((uint)v);

        // ---------------------------------------------------------------- float2

        public static float2 min(float2 a, float2 b) => new float2(min(a.x, b.x), min(a.y, b.y));
        public static float2 max(float2 a, float2 b) => new float2(max(a.x, b.x), max(a.y, b.y));
        public static float2 abs(float2 a) => new float2(abs(a.x), abs(a.y));
        public static float2 clamp(float2 v, float2 lo, float2 hi) => max(lo, min(hi, v));
        public static float2 saturate(float2 v) => clamp(v, 0f, 1f);
        public static float2 lerp(float2 a, float2 b, float t) => a + t * (b - a);
        public static float dot(float2 a, float2 b) => a.x * b.x + a.y * b.y;
        public static float lengthsq(float2 a) => dot(a, a);
        public static float length(float2 a) => sqrt(dot(a, a));
        public static float distancesq(float2 a, float2 b) => lengthsq(b - a);
        public static float distance(float2 a, float2 b) => length(b - a);
        public static float2 normalize(float2 a) => rsqrt(dot(a, a)) * a;
        public static float2 normalizesafe(float2 a, float2 defaultvalue = new float2())
        {
            float len = dot(a, a);
            return len > FLT_MIN_NORMAL ? a * rsqrt(len) : defaultvalue;
        }

        public static float2 select(float2 a, float2 b, bool c) => c ? b : a;
        public static float cmin(float2 a) => min(a.x, a.y);
        public static float cmax(float2 a) => max(a.x, a.y);
        public static float csum(float2 a) => a.x + a.y;
        public static float2 floor(float2 a) => new float2(floor(a.x), floor(a.y));
        public static float2 round(float2 a) => new float2(round(a.x), round(a.y));

        // ---------------------------------------------------------------- float3

        public static float3 min(float3 a, float3 b) => new float3(min(a.x, b.x), min(a.y, b.y), min(a.z, b.z));
        public static float3 max(float3 a, float3 b) => new float3(max(a.x, b.x), max(a.y, b.y), max(a.z, b.z));
        public static float3 abs(float3 a) => new float3(abs(a.x), abs(a.y), abs(a.z));
        public static float3 clamp(float3 v, float3 lo, float3 hi) => max(lo, min(hi, v));
        public static float3 saturate(float3 v) => clamp(v, 0f, 1f);
        public static float3 lerp(float3 a, float3 b, float t) => a + t * (b - a);
        public static float dot(float3 a, float3 b) => a.x * b.x + a.y * b.y + a.z * b.z;
        public static float3 cross(float3 a, float3 b) => new float3(a.y * b.z - a.z * b.y, a.z * b.x - a.x * b.z, a.x * b.y - a.y * b.x);
        public static float lengthsq(float3 a) => dot(a, a);
        public static float length(float3 a) => sqrt(dot(a, a));
        public static float distancesq(float3 a, float3 b) => lengthsq(b - a);
        public static float distance(float3 a, float3 b) => length(b - a);
        public static float3 normalize(float3 a) => rsqrt(dot(a, a)) * a;
        public static float3 normalizesafe(float3 a, float3 defaultvalue = new float3())
        {
            float len = dot(a, a);
            return len > FLT_MIN_NORMAL ? a * rsqrt(len) : defaultvalue;
        }

        public static float3 select(float3 a, float3 b, bool c) => c ? b : a;
        public static float cmin(float3 a) => min(min(a.x, a.y), a.z);
        public static float cmax(float3 a) => max(max(a.x, a.y), a.z);
        public static float csum(float3 a) => a.x + a.y + a.z;

        // ---------------------------------------------------------------- hashes (Unity.Mathematics' constants)

        public static uint hash(float2 v) => unchecked(asuint(v.x) * 0xFA3A3285u + asuint(v.y) * 0xAD55999Du + 0xDCDD5341u);
        public static uint hash(float3 v) => unchecked(asuint(v.x) * 0x9B13B92Du + asuint(v.y) * 0x4ABF0813u + asuint(v.z) * 0x86068063u + 0xD75513F9u);
        public static uint hash(int2 v) => unchecked(asuint(v.x) * 0x83B58237u + asuint(v.y) * 0x833E3E29u + 0xA9D919BFu);
        public static uint hash(uint4 v) => unchecked(v.x * 0xB492BF15u + v.y * 0xD37220E3u + v.z * 0x7AA2C2BDu + v.w * 0xE16BC89Du + 0x7AA07CD3u);
    }
}
