using System;
using System.Collections.Generic;
using System.Numerics;

namespace OpenSquare.Core.Underground
{
    /// <summary>What moved earth does to a road, a track or another line that runs over it (<see cref="MouthEarth.HarmTo"/>).</summary>
    public enum EarthHarm : byte
    {
        None,

        /// <summary>The ground is raised over it, or right up under it.</summary>
        Buried,

        /// <summary>The ground it lies on is dug away.</summary>
        Undermined,
    }

    /// <summary>
    /// The strip in which the hillside is put back over a tunnel built on through its cutting (#1763), on the ground plane: from a little
    /// behind the old mouth to short of the new one, and to each side as far as the cutting's slopes reached; and the ground behind that,
    /// as far as the cutting's end can have dug it away.
    /// </summary>
    public readonly struct MouthFill
    {
        /// <summary>It begins this far behind the old mouth, and ends this far before the new one, metres.</summary>
        public const float Behind = 4f, Short = 0.5f;

        /// <summary>How far behind the old mouth, and beside the bed there, the end of a cutting reaches, metres: a grading's furthest slope.</summary>
        public const float End = 48f;

        /// <summary>The middle of the old mouth, and the way out of it (a unit vector).</summary>
        public readonly Vector2 Origin, Way;

        /// <summary>Metres to each side, and from the old mouth out.</summary>
        public readonly float Side, Far;
        readonly float m_EndSide;

        /// <param name="half">Half the width of the road's or the line's bed.</param>
        /// <param name="coverFrom">How deep it runs where the bore has its cover.</param>
        /// <param name="along">Metres along the line from the old mouth to the new one.</param>
        /// <param name="reach">How far out of the old mouth the new one is, straight on: less than <paramref name="along"/> where the line bends.</param>
        public MouthFill(Vector2 origin, Vector2 way, float half, float coverFrom, float along, float reach)
        {
            Origin = origin;
            Way = way;
            Side = half + 1.5f * coverFrom + 3f;
            m_EndSide = Math.Max(Side, half + End);
            Far = Math.Min(along, reach) - Short;
        }

        public bool Holds(float x, float z)
        {
            var p = new Vector2(x - Origin.X, z - Origin.Y);
            float outside = Vector2.Dot(p, Way);
            return outside >= -End && outside <= Far && Math.Abs(p.X * Way.Y - p.Y * Way.X) <= (outside < -Behind ? m_EndSide : Side);
        }

        /// <summary>Its bounds: least x and z, most x and z.</summary>
        public Vector4 Bounds()
        {
            Vector2 a = Origin - Way * End, b = Origin + Way * Math.Max(Far, -Behind), side = new Vector2(Math.Abs(Way.Y), Math.Abs(Way.X)) * m_EndSide;
            Vector2 min = Vector2.Min(a, b) - side, max = Vector2.Max(a, b) + side;
            return new Vector4(min.X, min.Y, max.X, max.Y);
        }
    }

    /// <summary>
    /// The earth that works on a tunnel's mouth move (#1763), to its full reach: the ground as it is and as they leave it, and what
    /// that does to what stands on it, runs over it or lies below it. One check for roads, tracks and every other line, asked when the
    /// works are quoted and again when they end. Unity-free and in a fixed order: every machine gets the same answer.
    /// </summary>
    public sealed class MouthEarth
    {
        /// <summary>Ground that moves by less than this is left as it is, metres.</summary>
        public const float Least = 0.25f;

        /// <summary>Under a deck this much must stay free, and a road this near over the ground lies on it, metres: about a deck's depth.</summary>
        public const float Deck = 1.5f;

        /// <summary>The ground is looked at this far apart: under what stands on it, and along what runs over it, metres.</summary>
        const float Grid = 2f, Step = 3f;

        readonly Func<float, float, float> m_Now;
        readonly Func<float, float, float, float> m_After;

        /// <summary>No ground moves outside these bounds: least x and z, most x and z.</summary>
        public readonly Vector4 Bounds;

        /// <param name="now">The ground's height by x and z.</param>
        /// <param name="after">Its height when the works are done, by x, z and what it is now.</param>
        public MouthEarth(Func<float, float, float> now, Func<float, float, float, float> after, Vector4 bounds)
        {
            m_Now = now;
            m_After = after;
            Bounds = bounds;
        }

        /// <summary>The hillside put back: raised to <paramref name="natural"/> within the strip, lowered nowhere.</summary>
        public static MouthEarth Filled(Func<float, float, float> now, Func<float, float, float> natural, MouthFill fill) =>
            new MouthEarth(now, (x, z, ground) => fill.Holds(x, z) ? Math.Max(ground, natural(x, z)) : ground, fill.Bounds());

        /// <summary>Whether bounds (least x and z, most x and z) come near the earth that moves.</summary>
        public bool Near(float minX, float minZ, float maxX, float maxZ) =>
            maxX >= Bounds.X && minX <= Bounds.Z && maxZ >= Bounds.Y && minZ <= Bounds.W;

        /// <summary>Metres the ground rises at a point; less than 0 where it is dug away.</summary>
        public float Rise(float x, float z)
        {
            if (!Near(x, z, x, z)) return 0f;
            float now = m_Now(x, z);
            return m_After(x, z, now) - now;
        }

        /// <summary>Whether the ground moves under a rectangle: its centre, the way its depth runs, and half its size across that and along it.</summary>
        public bool MovesUnder(Vector2 centre, Vector2 forward, float halfAcross, float halfAlong)
        {
            var right = new Vector2(forward.Y, -forward.X);
            float reachX = Math.Abs(right.X) * halfAcross + Math.Abs(forward.X) * halfAlong, reachZ = Math.Abs(right.Y) * halfAcross + Math.Abs(forward.Y) * halfAlong;
            if (!Near(centre.X - reachX, centre.Y - reachZ, centre.X + reachX, centre.Y + reachZ)) return false;
            int across = Pieces(2f * halfAcross, Grid), deep = Pieces(2f * halfAlong, Grid);
            for (int i = 0; i <= deep; i++)
            {
                for (int k = 0; k <= across; k++)
                {
                    Vector2 p = centre + forward * (halfAlong * (2f * i / deep - 1f)) + right * (halfAcross * (2f * k / across - 1f));
                    if (Math.Abs(Rise(p.X, p.Y)) > Least) return true;
                }
            }

            return false;
        }

        /// <summary>What the earth does to a straight piece of road, track or other line, its running surface at a and b, <paramref name="half"/> metres to each side.</summary>
        public EarthHarm HarmTo(Vector3 a, Vector3 b, float half)
        {
            if (!Near(Math.Min(a.X, b.X) - half, Math.Min(a.Z, b.Z) - half, Math.Max(a.X, b.X) + half, Math.Max(a.Z, b.Z) + half)) return EarthHarm.None;
            var way = new Vector2(b.X - a.X, b.Z - a.Z);
            float length = way.Length();
            Vector2 right = length > 1e-4f ? new Vector2(way.Y, -way.X) / length : Vector2.UnitX;
            int along = Pieces(length, Step), across = Pieces(2f * half, Step);
            for (int i = 0; i <= along; i++)
            {
                Vector3 p = Vector3.Lerp(a, b, i / (float)along);
                for (int k = 0; k <= across; k++)
                {
                    float side = half * (2f * k / across - 1f), x = p.X + right.X * side, z = p.Z + right.Y * side;
                    if (!Near(x, z, x, z)) continue;
                    float now = m_Now(x, z), after = m_After(x, z, now);
                    if (after > now + Least && after > p.Y - Deck) return EarthHarm.Buried;
                    if (after < now - Least && after < p.Y - Least && now > p.Y - Deck) return EarthHarm.Undermined;
                }
            }

            return EarthHarm.None;
        }

        /// <summary>Whether digging leaves less than <paramref name="cover"/> metres of earth over something below ground.</summary>
        public bool LaysBare(in UndergroundVolume v, float cover)
        {
            if (!Near(Math.Min(v.A.X, v.B.X) - v.HalfWidth, Math.Min(v.A.Z, v.B.Z) - v.HalfWidth, Math.Max(v.A.X, v.B.X) + v.HalfWidth, Math.Max(v.A.Z, v.B.Z) + v.HalfWidth)) return false;
            var way = new Vector2(v.B.X - v.A.X, v.B.Z - v.A.Z);
            float length = way.Length();
            Vector2 right = length > 1e-4f ? new Vector2(way.Y, -way.X) / length : Vector2.UnitX;
            int along = Pieces(length, Step), across = Pieces(2f * v.HalfWidth, Step);
            for (int i = 0; i <= along; i++)
            {
                Vector3 p = Vector3.Lerp(v.A, v.B, i / (float)along);
                for (int k = 0; k <= across; k++)
                {
                    float side = v.HalfWidth * (2f * k / across - 1f), x = p.X + right.X * side, z = p.Z + right.Y * side;
                    if (!Near(x, z, x, z)) continue;
                    float now = m_Now(x, z), after = m_After(x, z, now);
                    if (after < now - Least && after < p.Y + v.RoofAt(side) + cover) return true;
                }
            }

            return false;
        }

        /// <summary>
        /// What lies below ground when the works are done: the pipes and cables of <paramref name="there"/> go up and down with the
        /// ground they are buried under, everything else stays at its height.
        /// </summary>
        public List<UndergroundVolume> Settled(IReadOnlyList<UndergroundVolume> there)
        {
            var settled = new List<UndergroundVolume>(there.Count);
            foreach (UndergroundVolume v in there)
            {
                float a = v.Kind == UndergroundKind.UtilityLine ? Rise(v.A.X, v.A.Z) : 0f, b = v.Kind == UndergroundKind.UtilityLine ? Rise(v.B.X, v.B.Z) : 0f;
                settled.Add(a == 0f && b == 0f ? v
                    : new UndergroundVolume(v.Owner, v.A + new Vector3(0f, a, 0f), v.B + new Vector3(0f, b, 0f), v.HalfWidth, v.HalfHeight, v.CrownRise));
            }

            return settled;
        }

        static int Pieces(float length, float step) => Math.Max(1, (int)Math.Ceiling(length / step));
    }
}
