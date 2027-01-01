using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Terrain
{
    /// <summary>
    /// Finds what lies near a point without looking at everything there is:
    /// squares of <see cref="SquareM"/>, each filled the first time a point in it
    /// is asked for, in the order the things were added in. For checks that ask
    /// about many points of an area, as an open pit does (issue #1811).
    /// </summary>
    public sealed class GroundIndex
    {
        const float SquareM = 32f;

        readonly struct Box
        {
            public readonly float MinX, MinZ, MaxX, MaxZ;
            public readonly int Part;

            public Box(float minX, float minZ, float maxX, float maxZ, int part)
            {
                MinX = minX;
                MinZ = minZ;
                MaxX = maxX;
                MaxZ = maxZ;
                Part = part;
            }

            public bool Meets(float minX, float minZ, float maxX, float maxZ) => MaxX >= minX && MinX <= maxX && MaxZ >= minZ && MinZ <= maxZ;
        }

        readonly List<(Box whole, Box[] parts)> m_Things = new List<(Box, Box[])>();
        readonly Dictionary<(int, int), (int thing, int part)[]> m_Squares = new Dictionary<(int, int), (int, int)[]>();

        /// <summary>Adds the next thing, whose number is how many were added before it.</summary>
        public void Add(float minX, float minZ, float maxX, float maxZ)
        {
            m_Things.Add((new Box(minX, minZ, maxX, maxZ, 0), null));
            m_Squares.Clear();
        }

        /// <summary>Adds the next thing, made of discs: a road's points.</summary>
        public void Add(IReadOnlyList<(float x, float z, float radius, int part)> discs)
        {
            float minX = float.PositiveInfinity, minZ = minX, maxX = float.NegativeInfinity, maxZ = maxX;
            var parts = new Box[discs.Count];
            for (int k = 0; k < parts.Length; k++)
            {
                (float x, float z, float r, int part) = discs[k];
                parts[k] = new Box(x - r, z - r, x + r, z + r, part);
                minX = Math.Min(minX, x - r);
                minZ = Math.Min(minZ, z - r);
                maxX = Math.Max(maxX, x + r);
                maxZ = Math.Max(maxZ, z + r);
            }

            m_Things.Add((new Box(minX, minZ, maxX, maxZ, 0), parts));
            m_Squares.Clear();
        }

        /// <summary>What may lie at a point, by number and part, in the order added.</summary>
        public (int thing, int part)[] Near(float x, float z)
        {
            int a = (int)Math.Floor(x / SquareM), b = (int)Math.Floor(z / SquareM);
            if (m_Squares.TryGetValue((a, b), out (int, int)[] found)) return found;
            const float slack = 0.01f;
            float minX = a * SquareM - slack, minZ = b * SquareM - slack, maxX = minX + SquareM + 2f * slack, maxZ = minZ + SquareM + 2f * slack;
            var near = new List<(int, int)>();
            for (int n = 0; n < m_Things.Count; n++)
            {
                (Box whole, Box[] parts) = m_Things[n];
                if (!whole.Meets(minX, minZ, maxX, maxZ)) continue;
                if (parts == null)
                {
                    near.Add((n, 0));
                    continue;
                }

                foreach (Box part in parts)
                {
                    if (part.Meets(minX, minZ, maxX, maxZ)) near.Add((n, part.Part));
                }
            }

            found = near.ToArray();
            m_Squares.Add((a, b), found);
            return found;
        }
    }
}
