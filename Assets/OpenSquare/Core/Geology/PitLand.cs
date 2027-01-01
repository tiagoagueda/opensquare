using System;
using System.IO;

namespace OpenSquare.Core.Geology
{
    /// <summary>
    /// The land a pit bought outside its own plot, terrain sample by sample
    /// (issue #1811): each stands for the square of ground round it. What was
    /// never bought is not in it, however close to the pit.
    /// </summary>
    public sealed class PitLand
    {
        /// <summary>More samples than any map has: a save that says so is damaged.</summary>
        const long MostSamples = 1L << 30;

        readonly float m_MinX, m_MinZ, m_Cell;
        int m_I0, m_J0, m_Width, m_Height;
        byte[] m_Bits = Array.Empty<byte>();

        /// <param name="minX">World position of terrain sample (0, 0).</param>
        /// <param name="minZ">World position of terrain sample (0, 0).</param>
        /// <param name="cell">Metres between samples.</param>
        public PitLand(float minX, float minZ, float cell)
        {
            m_MinX = minX;
            m_MinZ = minZ;
            m_Cell = cell;
        }

        /// <summary>Samples bought.</summary>
        public int Count { get; private set; }

        public double SquareMetres => Count * (double)m_Cell * m_Cell;

        public bool Has(int i, int j)
        {
            int a = i - m_I0, b = j - m_J0;
            if (a < 0 || b < 0 || a >= m_Width || b >= m_Height) return false;
            long n = (long)b * m_Width + a;
            return (m_Bits[n >> 3] & (1 << (int)(n & 7))) != 0;
        }

        /// <summary>Whether a point lies on the ground of a sample bought.</summary>
        public bool Contains(float x, float z) =>
            Count > 0 && Has((int)Math.Floor((x - m_MinX) / m_Cell + 0.5f), (int)Math.Floor((z - m_MinZ) / m_Cell + 0.5f));

        /// <summary>Makes room for samples up to these corners, so that adding them one by one stays quick.</summary>
        public void Reserve(int i0, int j0, int i1, int j1)
        {
            if (m_Width > 0)
            {
                i0 = Math.Min(i0, m_I0);
                j0 = Math.Min(j0, m_J0);
                i1 = Math.Max(i1, m_I0 + m_Width - 1);
                j1 = Math.Max(j1, m_J0 + m_Height - 1);
                if (i0 == m_I0 && j0 == m_J0 && i1 == m_I0 + m_Width - 1 && j1 == m_J0 + m_Height - 1) return;
            }

            var old = (m_I0, m_J0, m_Width, m_Height, m_Bits);
            m_I0 = i0;
            m_J0 = j0;
            m_Width = i1 - i0 + 1;
            m_Height = j1 - j0 + 1;
            m_Bits = new byte[Bytes(m_Width, m_Height)];
            for (int b = 0; b < old.m_Height; b++)
            {
                for (int a = 0; a < old.m_Width; a++)
                {
                    long n = (long)b * old.m_Width + a;
                    if ((old.m_Bits[n >> 3] & (1 << (int)(n & 7))) != 0) Set(old.m_I0 + a, old.m_J0 + b);
                }
            }
        }

        public void Add(int i, int j)
        {
            if (Has(i, j)) return;
            Reserve(i, j, i, j);
            Set(i, j);
            Count++;
        }

        void Set(int i, int j)
        {
            long n = (long)(j - m_J0) * m_Width + i - m_I0;
            m_Bits[n >> 3] |= (byte)(1 << (int)(n & 7));
        }

        static int Bytes(int width, int height) => (int)(((long)width * height + 7) >> 3);

        public void Write(BinaryWriter w)
        {
            w.Write(m_MinX);
            w.Write(m_MinZ);
            w.Write(m_Cell);
            w.Write(m_I0);
            w.Write(m_J0);
            w.Write(m_Width);
            w.Write(m_Height);
            w.Write(m_Bits);
        }

        public static PitLand Read(BinaryReader r)
        {
            var land = new PitLand(r.ReadSingle(), r.ReadSingle(), r.ReadSingle())
            {
                m_I0 = r.ReadInt32(), m_J0 = r.ReadInt32(), m_Width = r.ReadInt32(), m_Height = r.ReadInt32(),
            };
            if (!(land.m_Cell > 0f) || land.m_Width < 0 || land.m_Height < 0 || (long)land.m_Width * land.m_Height > MostSamples)
                throw new InvalidDataException("The land of an open pit cannot be read.");
            int bytes = Bytes(land.m_Width, land.m_Height);
            land.m_Bits = r.ReadBytes(bytes);
            if (land.m_Bits.Length != bytes) throw new InvalidDataException("The land of an open pit is cut short.");
            foreach (byte b in land.m_Bits)
            {
                for (int bits = b; bits != 0; bits &= bits - 1) land.Count++;
            }

            return land;
        }
    }
}
