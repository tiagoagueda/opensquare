using System;
using System.Numerics;

namespace OpenSquare.Core.Underground
{
    /// <summary>What an underground volume is, for the view's colours and for what a clash may do about it.</summary>
    public enum UndergroundKind : byte
    {
        /// <summary>A pipe, cable or duct (under a road or on its own), with its working room.</summary>
        UtilityLine,

        /// <summary>The basement and foundations of a building.</summary>
        Foundation,

        /// <summary>An underground car park.</summary>
        CarPark,

        /// <summary>A bored, blasted or cut-and-cover tunnel.</summary>
        Tunnel,

        /// <summary>A station box, underground hall or shopping level.</summary>
        Station,

        /// <summary>A walk-through utility gallery; the lines laid in it have no volume of their own.</summary>
        Gallery,
    }

    /// <summary>Who an underground volume belongs to, so a clash can name it and the view can pick it.</summary>
    public readonly struct UndergroundOwner : IEquatable<UndergroundOwner>
    {
        /// <summary>The kind of thing that owns it.</summary>
        public readonly UndergroundKind Kind;

        /// <summary>
        /// Who owns it, as every machine names it: the owning entity's persistent id
        /// for the city's works (never its entity index, which differs between
        /// machines and loads, #1077); -1 for works being placed. Not saved.
        /// </summary>
        public readonly long Id;

        /// <summary>Extra detail the source understands, such as the utility kind of a line under a road.</summary>
        public readonly int Detail;

        public UndergroundOwner(UndergroundKind kind, long id, int detail = 0)
        {
            Kind = kind;
            Id = id;
            Detail = detail;
        }

        public bool Equals(UndergroundOwner other) => Kind == other.Kind && Id == other.Id && Detail == other.Detail;
        public override bool Equals(object obj) => obj is UndergroundOwner o && Equals(o);
        public override int GetHashCode() => ((int)Kind * 397 ^ Id.GetHashCode()) * 397 ^ Detail;
        public override string ToString() => $"{Kind} #{Id}" + (Detail != 0 ? $"/{Detail}" : "");
    }

    /// <summary>
    /// A clearance envelope below ground at true scale: a box swept along a
    /// straight axis from <see cref="A"/> to <see cref="B"/> (map metres, y up,
    /// absolute elevation), <see cref="HalfWidth"/> to each side across the
    /// axis on the ground plane and <see cref="HalfHeight"/> above and below
    /// it. A pipe is a thin long one, a car park a short wide one; a tunnel
    /// that slopes or bends is several, one per straight piece.
    /// </summary>
    public readonly struct UndergroundVolume
    {
        public readonly UndergroundOwner Owner;
        public readonly Vector3 A;
        public readonly Vector3 B;
        public readonly float HalfWidth;
        public readonly float HalfHeight;

        /// <summary>
        /// How much higher the middle of an arched roof stands than its springing at the walls, metres; 0 for a flat one.
        /// The roof is half an ellipse across the axis (<see cref="RoofAt"/>), under <see cref="HalfHeight"/> everywhere (#1538).
        /// </summary>
        public readonly float CrownRise;

        public UndergroundVolume(UndergroundOwner owner, Vector3 a, Vector3 b, float halfWidth, float halfHeight, float crownRise = 0f)
        {
            Owner = owner;
            A = a;
            B = b;
            HalfWidth = Math.Max(0.01f, halfWidth);
            HalfHeight = Math.Max(0.01f, halfHeight);
            CrownRise = Math.Max(0f, Math.Min(2f * HalfHeight, crownRise));
        }

        /// <summary>The roof's height over the axis <paramref name="across"/> metres to a side of it: <see cref="HalfHeight"/> for a flat roof, less towards the walls of an arched one.</summary>
        public float RoofAt(float across)
        {
            if (CrownRise <= 0f) return HalfHeight;
            double x = Math.Min(1.0, Math.Abs(across) / HalfWidth);
            return HalfHeight - CrownRise * (float)(1.0 - Math.Sqrt(1.0 - x * x));
        }

        public UndergroundKind Kind => Owner.Kind;

        /// <summary>Length along the axis on the ground plane, metres.</summary>
        public float Length => new Vector2(B.X - A.X, B.Z - A.Z).Length();

        /// <summary>Highest point of the envelope (absolute elevation).</summary>
        public float Top => Math.Max(A.Y, B.Y) + HalfHeight;

        /// <summary>Lowest point of the envelope (absolute elevation).</summary>
        public float Bottom => Math.Min(A.Y, B.Y) - HalfHeight;

        /// <summary>
        /// A round line (pipe, cable, duct) between two points of its centre line,
        /// <paramref name="radius"/> being the line's own radius plus its working room.
        /// </summary>
        public static UndergroundVolume Line(UndergroundOwner owner, Vector3 a, Vector3 b, float radius) =>
            new UndergroundVolume(owner, a, b, radius, radius);

        /// <summary>
        /// A level box from <paramref name="top"/> down to <paramref name="bottom"/>
        /// (absolute elevations), centred on (x, z), <paramref name="length"/>
        /// along <paramref name="forward"/> (a unit vector on the ground plane,
        /// x and z) and <paramref name="width"/> across it, with an arched roof when <paramref name="crownRise"/> is given.
        /// </summary>
        public static UndergroundVolume Box(UndergroundOwner owner, float x, float z, Vector2 forward, float length, float width, float top, float bottom, float crownRise = 0f)
        {
            Vector2 f = forward.LengthSquared() > 1e-6f ? Vector2.Normalize(forward) : Vector2.UnitY;
            float mid = (top + bottom) * 0.5f;
            float half = length * 0.5f;
            var a = new Vector3(x - f.X * half, mid, z - f.Y * half);
            var b = new Vector3(x + f.X * half, mid, z + f.Y * half);
            return new UndergroundVolume(owner, a, b, width * 0.5f, Math.Abs(top - bottom) * 0.5f, crownRise);
        }

        /// <summary>The same envelope moved up (positive) or down (negative) by some metres.</summary>
        public UndergroundVolume Raised(float metres) =>
            new UndergroundVolume(Owner, A + new Vector3(0f, metres, 0f), B + new Vector3(0f, metres, 0f), HalfWidth, HalfHeight, CrownRise);

        /// <summary>The same envelope belonging to someone else.</summary>
        public UndergroundVolume OwnedBy(UndergroundOwner owner) => new UndergroundVolume(owner, A, B, HalfWidth, HalfHeight, CrownRise);

        public override string ToString() => $"{Owner} {A}->{B} ±{HalfWidth:0.##}x{HalfHeight:0.##}";
    }
}
