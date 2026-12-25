using System;
using System.Collections.Generic;
using System.Numerics;

namespace OpenSquare.Core.Underground
{
    /// <summary>An opening in a chamber's wall where a tunnel comes in.</summary>
    public struct ChamberOpening
    {
        /// <summary>Its two sides on the ground plane (x, z), on the chamber's wall or just inside it.</summary>
        public Vector2 Left, Right;

        /// <summary>The way out, along the tunnel.</summary>
        public Vector2 Direction;

        /// <summary>Absolute elevations of the tube's bottom and top there.</summary>
        public float Floor, Roof;
    }

    /// <summary>
    /// What to draw of a junction's chamber (#1679), as outlines on the ground plane (x, z) with heights: the outer
    /// wall, what stands inside it, the columns and the openings for the tunnels. The wall goes up from
    /// <see cref="Floor"/> to <see cref="Springing"/>; a cavern's roof then arches to <see cref="Roof"/>, a box's is flat.
    /// </summary>
    public sealed class ChamberOutline
    {
        public ChamberKind Kind;
        public ChamberCore Core;

        /// <summary>The outer wall, closed, anticlockwise seen with x to the right and z up.</summary>
        public readonly List<Vector2> Outer = new List<Vector2>();

        /// <summary>The rock pillar's or island's wall, closed, anticlockwise; empty with nothing standing there.</summary>
        public readonly List<Vector2> Inner = new List<Vector2>();

        public readonly List<Vector2> Columns = new List<Vector2>();
        public readonly List<ChamberOpening> Openings = new List<ChamberOpening>();

        /// <summary>Absolute elevations: the bottom, where the arch starts, and the crown or flat roof.</summary>
        public float Floor, Springing, Roof;
    }

    /// <summary>Outlines and wall faces of the chambers round junctions below ground (#1679), for the pictures. Free of Unity.</summary>
    public static class ChamberOutlines
    {
        /// <summary>Points round a ring's walls.</summary>
        public const int RingPoints = 72;

        /// <summary>Straight pieces across an arched roof.</summary>
        public const int ArchPieces = 10;

        /// <summary>The outline of a chamber, its arms in the order of its <see cref="JunctionChamber.Reach"/>; a ring's arms are given by <see cref="RingOpening"/>.</summary>
        public static ChamberOutline Of(in JunctionChamber chamber, float nodeHeight = 0f, IReadOnlyList<ChamberArm> arms = null)
        {
            var o = new ChamberOutline { Kind = chamber.Kind, Core = chamber.Core, Floor = chamber.Floor, Roof = chamber.Roof, Springing = chamber.Roof };
            if (!chamber.Exists)
            {
                return o;
            }

            if (chamber.IsRing)
            {
                Circle(chamber.Centre, chamber.OuterRadius, o.Outer);
                if (chamber.Core == ChamberCore.Columns) o.Columns.AddRange(RoundaboutCaverns.Columns(chamber));
                else Circle(chamber.Centre, chamber.CoreRadius, o.Inner);
                if (chamber.Kind == ChamberKind.Cavern) o.Springing -= TunnelJunctions.CrownRise(chamber.OuterRadius - chamber.CoreRadius);
                return o;
            }

            if (chamber.Kind == ChamberKind.Cavern) o.Springing -= TunnelJunctions.CrownRise(chamber.Width);
            if (chamber.Slices != null) Tapered(chamber.Slices, o.Outer);
            else Rectangle(chamber, o.Outer);

            for (int i = 0; arms != null && i < arms.Count && i < chamber.Reach.Length; i++)
            {
                ChamberArm a = arms[i];
                Vector2 at = chamber.Node + a.Direction * chamber.Reach[i], way = a.Direction;
                if (a.Path != null && a.Path.Length > 1 && chamber.Slices != null && chamber.Reach[i] > 0f)
                {
                    at = TunnelJunctions.PointAlong(a.Path, chamber.Reach[i]);
                    Vector2 d = at - TunnelJunctions.PointAlong(a.Path, Math.Max(0f, chamber.Reach[i] - 4f));
                    if (d.LengthSquared() > 1e-4f) way = Vector2.Normalize(d);
                }

                o.Openings.Add(Opening(at, way, a, nodeHeight));
            }

            return o;
        }

        /// <summary>The opening of an arm that meets a ring at <paramref name="node"/> (a node of the ring), in the ring's outer wall.</summary>
        public static ChamberOpening RingOpening(in JunctionChamber ring, Vector2 node, in ChamberArm arm, float nodeHeight) =>
            Opening(node + arm.Direction * RingReach(ring, node, arm.Direction), arm.Direction, arm, nodeHeight);

        /// <summary>How far from a node of a ring its tunnel's tube starts: where its middle line passes the outer wall, metres.</summary>
        public static float RingReach(in JunctionChamber ring, Vector2 node, Vector2 direction)
        {
            Vector2 d = node - ring.Centre;
            float along = Vector2.Dot(d, direction), c = d.LengthSquared() - ring.OuterRadius * ring.OuterRadius;
            float root = along * along - c;
            return c >= 0f || root <= 0f ? 0f : Math.Max(0f, -along + (float)Math.Sqrt(root));
        }

        static ChamberOpening Opening(Vector2 at, Vector2 way, in ChamberArm arm, float nodeHeight)
        {
            var side = new Vector2(way.Y, -way.X) * arm.HalfWidth;
            float centre = nodeHeight + arm.CentreAbove;
            return new ChamberOpening { Left = at - side, Right = at + side, Direction = way, Floor = centre - arm.Height * 0.5f, Roof = centre + arm.Height * 0.5f };
        }

        static void Circle(Vector2 centre, float radius, List<Vector2> into)
        {
            for (int i = 0; i < RingPoints; i++)
            {
                double a = 2.0 * Math.PI * i / RingPoints;
                into.Add(centre + new Vector2((float)Math.Cos(a), (float)Math.Sin(a)) * radius);
            }
        }

        static void Rectangle(in JunctionChamber c, List<Vector2> into)
        {
            Vector2 f = c.Forward * c.Length * 0.5f, s = new Vector2(-c.Forward.Y, c.Forward.X) * c.Width * 0.5f;
            into.Add(c.Centre - f - s);
            into.Add(c.Centre + f - s);
            into.Add(c.Centre + f + s);
            into.Add(c.Centre - f + s);
        }

        /// <summary>Both sides of a cavern that widens piece by piece: up its right side and back down its left.</summary>
        static void Tapered(ChamberSlice[] slices, List<Vector2> into)
        {
            var left = new List<Vector2>();
            for (int i = 0; i <= slices.Length; i++)
            {
                ChamberSlice s = slices[Math.Min(i, slices.Length - 1)];
                Vector2 at = i < slices.Length ? s.A : s.B, d = s.B - s.A;
                if (i > 0 && i < slices.Length) d += slices[i - 1].B - slices[i - 1].A;
                d = d.LengthSquared() > 1e-8f ? Vector2.Normalize(d) : Vector2.UnitY;
                float half = i > 0 ? slices[i - 1].HalfWidth : s.HalfWidth;
                var side = new Vector2(d.Y, -d.X) * half;
                into.Add(at + side);
                left.Add(at - side);
            }

            left.Reverse();
            into.AddRange(left);
        }

        /// <summary>
        /// The faces of a ring's inside, in the world (x, y up, z): floor, outer wall with the openings left out, the
        /// pillar's or island's wall, and the roof, arched between the two walls in a cavern. Corners in order round each face.
        /// </summary>
        public static void RingFaces(in JunctionChamber ring, IReadOnlyList<ChamberOpening> openings, List<CavernShell.Quad> into)
        {
            if (!ring.IsRing)
            {
                return;
            }

            bool cavern = ring.Kind == ChamberKind.Cavern, open = ring.Core == ChamberCore.Columns;
            float inner = open ? 0f : ring.CoreRadius, outer = ring.OuterRadius;
            float rise = cavern ? TunnelJunctions.CrownRise(outer - inner) : 0f, springing = ring.Roof - rise;
            Vector2 centre = ring.Centre;
            Vector3 At(int i, float radius, float y)
            {
                double a = 2.0 * Math.PI * (i % RingPoints) / RingPoints;
                return new Vector3(centre.X + (float)Math.Cos(a) * radius, y, centre.Y + (float)Math.Sin(a) * radius);
            }

            int across = cavern ? ArchPieces : 1;
            for (int i = 0; i < RingPoints; i++)
            {
                into.Add(new CavernShell.Quad(At(i, inner, ring.Floor), At(i + 1, inner, ring.Floor), At(i + 1, outer, ring.Floor), At(i, outer, ring.Floor)));
                if (!open) into.Add(new CavernShell.Quad(At(i, inner, ring.Floor), At(i + 1, inner, ring.Floor), At(i + 1, inner, springing), At(i, inner, springing)));

                // The outer wall, only over the tunnel where one comes in.
                float from = ring.Floor;
                Vector3 m = (At(i, outer, 0f) + At(i + 1, outer, 0f)) * 0.5f;
                for (int k = 0; openings != null && k < openings.Count; k++)
                {
                    Vector2 d = new Vector2(m.X, m.Z) - (openings[k].Left + openings[k].Right) * 0.5f, way = openings[k].Direction;
                    float half = (openings[k].Right - openings[k].Left).Length() * 0.5f;
                    if (Math.Abs(way.X * d.Y - way.Y * d.X) < half && Math.Abs(Vector2.Dot(d, way)) < half + 2f) from = Math.Max(from, Math.Min(springing, openings[k].Roof));
                }

                if (from < springing) into.Add(new CavernShell.Quad(At(i, outer, from), At(i + 1, outer, from), At(i + 1, outer, springing), At(i, outer, springing)));

                for (int k = 0; k < across; k++)
                {
                    float u0 = k / (float)across, u1 = (k + 1) / (float)across;
                    float r0 = inner + (outer - inner) * u0, r1 = inner + (outer - inner) * u1;
                    float y0 = springing + rise * Arch(u0), y1 = springing + rise * Arch(u1);
                    into.Add(new CavernShell.Quad(At(i, r0, y0), At(i + 1, r0, y0), At(i + 1, r1, y1), At(i, r1, y1)));
                }
            }
        }

        static float Arch(float u)
        {
            float x = 2f * u - 1f;
            return (float)Math.Sqrt(Math.Max(0f, 1f - x * x));
        }
    }
}
