using System;
using System.Collections.Generic;
using System.IO;

namespace OpenSquare.Core.Transit
{
    /// <summary>
    /// Where players dragged stations of the network diagram to (issue #675;
    /// docs/TRANSIT.md, "Network diagram"): by a stop's key, the place on the
    /// map (metres) in whose cell its station is drawn. In metres rather than
    /// cells, so a place holds when the network grows and the cells with it.
    /// Part of the city: saved, and changed by commands only. Nothing in the
    /// simulation reads it.
    /// </summary>
    public sealed class DiagramPlaces
    {
        public const int SaveVersion = 1;

        /// <summary>Stations that may be placed by hand at most.</summary>
        public const int MaxPlaces = 4096;

        /// <summary>How far from the map's middle a place may be, metres: the largest map's half side, and room round it to draw in.</summary>
        public const float MaxMetres = 400_000f;

        readonly SortedDictionary<long, (float x, float z)> m_Places = new SortedDictionary<long, (float x, float z)>();

        /// <summary>The places by stop key, for <see cref="NetworkDiagram.Build"/>.</summary>
        public IReadOnlyDictionary<long, (float x, float z)> Places => m_Places;

        public int Count => m_Places.Count;

        /// <summary>Changes whenever a place does.</summary>
        public uint Version { get; private set; }

        /// <summary>Puts a stop's station at a place; false when the place is no place, or there are too many already.</summary>
        public bool Set(long key, float x, float z)
        {
            if (!Valid(x) || !Valid(z)) return false;
            bool known = m_Places.TryGetValue(key, out (float x, float z) old);
            if (!known && m_Places.Count >= MaxPlaces) return false;
            if (known && old == (x, z)) return true;
            m_Places[key] = (x, z);
            Version++;
            return true;
        }

        /// <summary>Lets a stop's station go where the layout puts it; false when it had no place.</summary>
        public bool Release(long key)
        {
            if (!m_Places.Remove(key)) return false;
            Version++;
            return true;
        }

        public void Clear()
        {
            if (m_Places.Count == 0) return;
            m_Places.Clear();
            Version++;
        }

        /// <summary>
        /// The key a station's place is kept under: the one it already has a place by, else its first. The layout reads
        /// the same one first (<see cref="NetworkDiagram.Build"/>).
        /// </summary>
        public long KeyOf(DiagramStation station)
        {
            foreach (long key in station.Keys)
            {
                if (m_Places.ContainsKey(key)) return key;
            }

            return station.Keys[0];
        }

        static bool Valid(float metres) => Math.Abs(metres) <= MaxMetres;   // NaN is not

        public void Write(BinaryWriter w)
        {
            w.Write(m_Places.Count);
            foreach (KeyValuePair<long, (float x, float z)> p in m_Places)
            {
                w.Write(p.Key);
                w.Write(p.Value.x);
                w.Write(p.Value.z);
            }
        }

        /// <summary>Reads what <see cref="Write"/> wrote (version <paramref name="version"/>), replacing the places. One that is no place is left out.</summary>
        public void Read(BinaryReader r, int version)
        {
            m_Places.Clear();
            int count = r.ReadInt32();
            if (count < 0 || count > MaxPlaces) throw new InvalidDataException($"{count} places of diagram stations");
            for (int i = 0; i < count; i++)
            {
                long key = r.ReadInt64();
                float x = r.ReadSingle(), z = r.ReadSingle();
                if (Valid(x) && Valid(z)) m_Places[key] = (x, z);
            }

            Version++;
        }
    }
}
