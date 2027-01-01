using System.Collections.Generic;
using System.Numerics;

namespace OpenSquare.Core.Underground
{
    /// <summary>What a face of a tunnel is made of: a material each.</summary>
    public enum TunnelPart : byte
    {
        Concrete,
        Stone,

        /// <summary>Openings, louvres and gaps that show dark.</summary>
        Dark,

        /// <summary>Painted steel: screens, collars, rails.</summary>
        Steel,

        /// <summary>Earth laid over the works, drawn as the ground is.</summary>
        Earth,
    }

    /// <summary>Triangles by part, before they are a mesh. Every face looks along its normal: wound as Unity draws it (left-handed, clockwise).</summary>
    public sealed class TunnelMesh
    {
        public const int Parts = 5;

        public readonly List<Vector3> Vertices = new List<Vector3>();
        public readonly List<Vector3> Normals = new List<Vector3>();
        public readonly List<int>[] Triangles = new List<int>[Parts];

        public TunnelMesh()
        {
            for (int i = 0; i < Parts; i++) Triangles[i] = new List<int>();
        }

        public void Clear()
        {
            Vertices.Clear();
            Normals.Clear();
            foreach (List<int> t in Triangles) t.Clear();
        }

        public void Triangle(TunnelPart part, Vector3 a, Vector3 b, Vector3 c, Vector3 normal)
        {
            Vector3 cross = Vector3.Cross(b - a, c - a);
            if (cross.LengthSquared() < 1e-10f) return;
            if (Vector3.Dot(cross, normal) < 0f) (b, c) = (c, b);
            int i = Vertices.Count;
            Vertices.Add(a);
            Vertices.Add(b);
            Vertices.Add(c);
            for (int k = 0; k < 3; k++)
            {
                Normals.Add(normal);
                Triangles[(int)part].Add(i + k);
            }
        }

        /// <summary>A flat quad, its corners in order round it, facing <paramref name="normal"/>.</summary>
        public void Quad(TunnelPart part, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 normal)
        {
            Triangle(part, a, b, c, normal);
            Triangle(part, a, c, d, normal);
        }

        /// <summary>A block between two corners, its underside left out unless asked for.</summary>
        public void Box(TunnelPart part, Vector3 lo, Vector3 hi, bool under = false)
        {
            if (hi.X <= lo.X || hi.Y <= lo.Y || hi.Z <= lo.Z) return;
            Vector3 P(float x, float y, float z) => new Vector3(x, y, z);
            Quad(part, P(lo.X, lo.Y, lo.Z), P(hi.X, lo.Y, lo.Z), P(hi.X, hi.Y, lo.Z), P(lo.X, hi.Y, lo.Z), -Vector3.UnitZ);
            Quad(part, P(lo.X, lo.Y, hi.Z), P(hi.X, lo.Y, hi.Z), P(hi.X, hi.Y, hi.Z), P(lo.X, hi.Y, hi.Z), Vector3.UnitZ);
            Quad(part, P(lo.X, lo.Y, lo.Z), P(lo.X, lo.Y, hi.Z), P(lo.X, hi.Y, hi.Z), P(lo.X, hi.Y, lo.Z), -Vector3.UnitX);
            Quad(part, P(hi.X, lo.Y, lo.Z), P(hi.X, lo.Y, hi.Z), P(hi.X, hi.Y, hi.Z), P(hi.X, hi.Y, lo.Z), Vector3.UnitX);
            Quad(part, P(lo.X, hi.Y, lo.Z), P(hi.X, hi.Y, lo.Z), P(hi.X, hi.Y, hi.Z), P(lo.X, hi.Y, hi.Z), Vector3.UnitY);
            if (under) Quad(part, P(lo.X, lo.Y, lo.Z), P(hi.X, lo.Y, lo.Z), P(hi.X, lo.Y, hi.Z), P(lo.X, lo.Y, hi.Z), -Vector3.UnitY);
        }
    }
}
