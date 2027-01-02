using System;
using System.Collections.Generic;
using OpenSquare.Core.Modding;

namespace OpenSquare.Core.Tutorials
{
    /// <summary>A point on the map in metres from its centre (x east, z north), as the game's world X and Z.</summary>
    public readonly struct TutorialPoint : IEquatable<TutorialPoint>
    {
        public readonly float X;
        public readonly float Z;

        public TutorialPoint(float x, float z)
        {
            X = x;
            Z = z;
        }

        public float DistanceSquaredTo(TutorialPoint other)
        {
            float dx = X - other.X, dz = Z - other.Z;
            return dx * dx + dz * dz;
        }

        public bool Equals(TutorialPoint other) => X == other.X && Z == other.Z;

        public override bool Equals(object obj) => obj is TutorialPoint p && Equals(p);

        public override int GetHashCode() => X.GetHashCode() * 397 ^ Z.GetHashCode();

        public override string ToString() => $"({X}, {Z})";
    }

    /// <summary>
    /// Where a step points (<c>place = "river"</c> or <c>place = [x, z]</c>):
    /// a named place (<see cref="TutorialPlaces.Names"/>), found in the city
    /// when the step begins, or a point in metres from the map's centre.
    /// </summary>
    public sealed class TutorialPlace
    {
        /// <summary>Farthest a written point may be from the map's centre, metres (half the largest map side).</summary>
        public const float MaxOffset = 100_000f;

        /// <summary>The place's name, or null for a written point.</summary>
        public string Name { get; private set; }

        /// <summary>The written point; meaningless for a named place.</summary>
        public TutorialPoint Point { get; private set; }

        public bool IsPoint => Name == null;

        public static TutorialPlace Named(string name) => new TutorialPlace { Name = name };

        public static TutorialPlace At(float x, float z) => new TutorialPlace { Point = new TutorialPoint(x, z) };

        public override string ToString() => Name ?? Point.ToString();

        /// <summary>Reads a step's <c>place</c>: a known name, or two numbers. Throws <see cref="ModException"/> otherwise.</summary>
        public static TutorialPlace Parse(object value, string where)
        {
            if (value is string name)
            {
                if (Array.IndexOf(TutorialPlaces.Names, name) < 0)
                {
                    throw new ModException($"{where}: \"place\" = \"{name}\" is not a place the game knows; use one of {string.Join(", ", TutorialPlaces.Names)}, or [x, z] in metres");
                }

                return Named(name);
            }

            if (value is List<object> pair && pair.Count == 2 && Number(pair[0], out double x) && Number(pair[1], out double z)
                && Math.Abs(x) <= MaxOffset && Math.Abs(z) <= MaxOffset)
            {
                return At((float)x, (float)z);
            }

            throw new ModException($"{where}: \"place\" must be a place's name, such as \"river\", or [x, z] in metres from the map's centre");
        }

        static bool Number(object o, out double value)
        {
            switch (o)
            {
                case long l:
                    value = l;
                    return true;
                case double d when !double.IsNaN(d) && !double.IsInfinity(d):
                    value = d;
                    return true;
                default:
                    value = 0;
                    return false;
            }
        }
    }

    /// <summary>
    /// What the city knows about the places tutorials point at, filled by the
    /// interface (<c>TutorialPlaceFinder</c>) from the map and the world. A
    /// place it cannot find is null.
    /// </summary>
    public interface ITutorialPlaceFacts
    {
        /// <summary>
        /// A named place other than <c>river</c>: <c>start</c> (where the road
        /// to the outside ends in town; null falls back to the map's centre),
        /// <c>last-road</c>, <c>zone-here</c>, <c>zone-here-jobs</c>, <c>power-in</c>, <c>water-in</c>,
        /// <c>unpowered</c>, <c>dry</c>.
        /// </summary>
        TutorialPoint? Find(string name);

        /// <summary>The map's rivers, canals and streams, each its centre line.</summary>
        IReadOnlyList<TutorialPoint[]> Rivers { get; }
    }

    /// <summary>
    /// Where a step's place is (issue #642). Resolved once when the step
    /// begins, so a pointer does not wander while the player works; a place
    /// that cannot be found (no river on this map) gives no pointer, and the
    /// step works all the same. Unity-free; the facts come from the city.
    /// </summary>
    public static class TutorialPlaces
    {
        public const string River = "river";
        public const string Start = "start";
        public const string LastRoad = "last-road";
        public const string ZoneHere = "zone-here";
        public const string ZoneHereJobs = "zone-here-jobs";
        public const string PowerIn = "power-in";
        public const string WaterIn = "water-in";
        public const string Unpowered = "unpowered";
        public const string Dry = "dry";

        /// <summary>Every name a <c>place</c> may give.</summary>
        public static readonly string[] Names = { River, Start, LastRoad, ZoneHere, ZoneHereJobs, PowerIn, WaterIn, Unpowered, Dry };

        /// <summary>How far beside a road <c>zone-here</c> points, metres: the depth of a first row of plots.</summary>
        public const float BesideRoad = 20f;

        /// <summary>The map's centre: where <c>start</c> falls back to.</summary>
        public static readonly TutorialPoint Centre = new TutorialPoint(0f, 0f);

        /// <summary>Where <paramref name="place"/> is in this city, or null when it cannot be found.</summary>
        public static TutorialPoint? Resolve(TutorialPlace place, ITutorialPlaceFacts facts)
        {
            if (place == null)
            {
                return null;
            }

            if (place.IsPoint)
            {
                return place.Point;
            }

            if (place.Name == Start)
            {
                return facts?.Find(Start) ?? Centre;
            }

            if (place.Name == River)
            {
                return facts == null ? (TutorialPoint?)null : NearestOnLines(facts.Rivers, facts.Find(Start) ?? Centre);
            }

            return facts?.Find(place.Name);
        }

        /// <summary>The point of <paramref name="lines"/> nearest <paramref name="to"/> (on a segment, not only at its ends); null when there are none.</summary>
        public static TutorialPoint? NearestOnLines(IReadOnlyList<TutorialPoint[]> lines, TutorialPoint to)
        {
            if (lines == null)
            {
                return null;
            }

            TutorialPoint? best = null;
            float bestD = float.MaxValue;
            foreach (TutorialPoint[] line in lines)
            {
                if (line == null || line.Length == 0)
                {
                    continue;
                }

                if (line.Length == 1)
                {
                    Consider(line[0]);
                    continue;
                }

                for (int i = 1; i < line.Length; i++)
                {
                    Consider(NearestOnSegment(line[i - 1], line[i], to));
                }
            }

            return best;

            void Consider(TutorialPoint p)
            {
                float d = p.DistanceSquaredTo(to);
                if (d < bestD)
                {
                    bestD = d;
                    best = p;
                }
            }
        }

        /// <summary>The point of segment a-b nearest <paramref name="p"/>.</summary>
        public static TutorialPoint NearestOnSegment(TutorialPoint a, TutorialPoint b, TutorialPoint p)
        {
            float dx = b.X - a.X, dz = b.Z - a.Z;
            float length2 = dx * dx + dz * dz;
            if (length2 <= 1e-6f)
            {
                return a;
            }

            float t = ((p.X - a.X) * dx + (p.Z - a.Z) * dz) / length2;
            t = Math.Max(0f, Math.Min(1f, t));
            return new TutorialPoint(a.X + t * dx, a.Z + t * dz);
        }

        /// <summary>
        /// Beside a road: <paramref name="metres"/> to the side of its middle
        /// (<paramref name="middle"/>, heading along (<paramref name="dirX"/>,
        /// <paramref name="dirZ"/>)) where the wanted zone may be painted
        /// (<paramref name="allowed"/>; anywhere when null) and no zone is yet,
        /// the right first; the first allowed side when every allowed one is
        /// zoned. Null for a road of no length, or when neither side allows it.
        /// </summary>
        public static TutorialPoint? Beside(TutorialPoint middle, float dirX, float dirZ, Func<float, float, bool> zoned, float metres = BesideRoad,
            Func<float, float, bool> allowed = null)
        {
            float length = (float)Math.Sqrt(dirX * dirX + dirZ * dirZ);
            if (length <= 1e-4f)
            {
                return null;
            }

            // The right of a heading (x, z) is (z, -x), as Bezier3.RightOf.
            float rx = dirZ / length * metres, rz = -dirX / length * metres;
            var right = new TutorialPoint(middle.X + rx, middle.Z + rz);
            var left = new TutorialPoint(middle.X - rx, middle.Z - rz);
            bool rightAllowed = allowed == null || allowed(right.X, right.Z);
            bool leftAllowed = allowed == null || allowed(left.X, left.Z);
            if (rightAllowed && (zoned == null || !zoned(right.X, right.Z)))
            {
                return right;
            }

            if (leftAllowed && (zoned == null || !zoned(left.X, left.Z)))
            {
                return left;
            }

            if (rightAllowed)
            {
                return right;
            }

            return leftAllowed ? left : (TutorialPoint?)null;
        }
    }
}
