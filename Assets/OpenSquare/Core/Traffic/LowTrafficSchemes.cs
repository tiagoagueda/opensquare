using System;
using System.Collections.Generic;
using System.IO;

namespace OpenSquare.Core.Traffic
{
    /// <summary>A modal filter a low-traffic scheme put up: the road and which end, the node it stands at, and whether buses pass.</summary>
    public struct LowTrafficFilter : IEquatable<LowTrafficFilter>
    {
        /// <summary>The road's persistent key, as when the filter went up.</summary>
        public ulong Road;

        public bool AtStart;

        /// <summary>The persistent key of the junction it stands at, by which it is found when a new junction cut the road in two.</summary>
        public ulong Node;

        /// <summary>A bus gate, letting buses by; otherwise bollards.</summary>
        public bool BusGate;

        public bool Equals(LowTrafficFilter o) => Road == o.Road && AtStart == o.AtStart && Node == o.Node && BusGate == o.BusGate;
        public override bool Equals(object obj) => obj is LowTrafficFilter o && Equals(o);
        public override int GetHashCode() => Road.GetHashCode() * 397 ^ Node.GetHashCode() ^ (AtStart ? 1 : 0) ^ (BusGate ? 2 : 0);
    }

    /// <summary>The traffic on some streets: vehicles past an average point of them in an hour.</summary>
    public struct StreetFlow
    {
        /// <summary>Cars, vans and motorcycles an hour; lorries and buses an hour.</summary>
        public float Light;
        public float Heavy;

        public readonly float Total => Light + Heavy;

        /// <summary>Adds up <see cref="StreetFlow"/> over streets.</summary>
        public struct Sum
        {
            double m_Light, m_Heavy, m_Metres;

            /// <summary>A street of <paramref name="metres"/> with this many vehicles on it at a time, going <paramref name="speed"/> m/s.</summary>
            public void Add(float metres, float speed, float light, float heavy)
            {
                if (!(metres > 0f)) return;
                // Vehicles passing a point in an hour are those on the street, over its length, times what they drive in an hour.
                m_Light += Math.Max(0f, light) * speed * 3600.0;
                m_Heavy += Math.Max(0f, heavy) * speed * 3600.0;
                m_Metres += metres;
            }

            /// <summary>The mean over the streets, the longer ones counting for more.</summary>
            public readonly StreetFlow Mean => m_Metres > 0.0
                ? new StreetFlow { Light = (float)(m_Light / m_Metres), Heavy = (float)(m_Heavy / m_Metres) }
                : default;
        }
    }

    /// <summary>
    /// A drawn low-traffic neighbourhood (issue #735): the area, the filters it put up and the
    /// traffic its streets had then, to set against now.
    /// </summary>
    public sealed class LowTrafficScheme
    {
        /// <summary>Its number, never used again on this map.</summary>
        public int Id;

        /// <summary>The area's corners in order, world metres.</summary>
        public readonly List<(float x, float z)> Points = new List<(float x, float z)>();

        public readonly List<LowTrafficFilter> Filters = new List<LowTrafficFilter>();

        /// <summary>The calendar day it was made.</summary>
        public long Day;

        /// <summary>The traffic on its streets when it was made.</summary>
        public StreetFlow Before;

        public bool Contains(float x, float z) => Contains(Points, x, z);

        /// <summary>The middle of its corners.</summary>
        public (float x, float z) Middle
        {
            get
            {
                float x = 0f, z = 0f;
                foreach ((float px, float pz) in Points)
                {
                    x += px;
                    z += pz;
                }

                return Points.Count == 0 ? (0f, 0f) : (x / Points.Count, z / Points.Count);
            }
        }

        /// <summary>Whether a point is inside an area given by its corners (a crossed outline counts by the even-odd rule).</summary>
        public static bool Contains(IReadOnlyList<(float x, float z)> points, float x, float z)
        {
            bool inside = false;
            for (int i = 0, j = (points?.Count ?? 0) - 1; j >= 0 && i < points.Count; j = i++)
            {
                (float ax, float az) = points[i];
                (float bx, float bz) = points[j];
                if ((az > z) != (bz > z) && x < (bx - ax) * (z - az) / (bz - az) + ax) inside = !inside;
            }

            return inside;
        }
    }

    /// <summary>
    /// The low-traffic neighbourhoods drawn on the map (issue #735): traffic orders of the
    /// municipality's traffic office, as single filters are, kept with the map
    /// (<c>TerrainMap.LowTrafficSchemes</c>) and saved in <c>traffic.low-traffic-schemes</c>.
    /// The district policy <c>low_traffic</c> keeps its own filters (<c>PolicyBook</c>).
    /// </summary>
    public sealed class LowTrafficSchemes
    {
        /// <summary>The layout <see cref="Write"/> writes (the section's version).</summary>
        public const int Version = 1;

        public const int MinPoints = 3, MaxPoints = 32, MaxSchemes = 1000, MaxFilters = 10_000;

        readonly List<LowTrafficScheme> m_All = new List<LowTrafficScheme>();
        int m_Next = 1;

        /// <summary>The schemes, oldest first.</summary>
        public IReadOnlyList<LowTrafficScheme> All => m_All;

        /// <summary>Goes up whenever a scheme is made, removed or read from a save.</summary>
        public uint Revision { get; private set; }

        public LowTrafficScheme Find(int id) => m_All.Find(s => s.Id == id);

        /// <summary>The newest scheme over a point, or null.</summary>
        public LowTrafficScheme At(float x, float z)
        {
            for (int i = m_All.Count - 1; i >= 0; i--)
            {
                if (m_All[i].Contains(x, z)) return m_All[i];
            }

            return null;
        }

        /// <summary>Takes a scheme in and numbers it.</summary>
        public void Add(LowTrafficScheme scheme)
        {
            scheme.Id = m_Next++;
            m_All.Add(scheme);
            Revision++;
        }

        public bool Remove(int id)
        {
            if (m_All.RemoveAll(s => s.Id == id) == 0) return false;
            Revision++;
            return true;
        }

        public void Clear()
        {
            m_All.Clear();
            m_Next = 1;
            Revision++;
        }

        public void Write(BinaryWriter w)
        {
            w.Write(m_Next);
            w.Write(m_All.Count);
            foreach (LowTrafficScheme s in m_All)
            {
                w.Write(s.Id);
                w.Write(s.Day);
                w.Write(s.Before.Light);
                w.Write(s.Before.Heavy);
                w.Write(s.Points.Count);
                foreach ((float x, float z) in s.Points)
                {
                    w.Write(x);
                    w.Write(z);
                }

                w.Write(s.Filters.Count);
                foreach (LowTrafficFilter f in s.Filters)
                {
                    w.Write(f.Road);
                    w.Write(f.AtStart);
                    w.Write(f.Node);
                    w.Write(f.BusGate);
                }
            }
        }

        /// <summary>Replaces the schemes with those <see cref="Write"/> wrote (<paramref name="version"/>: the section's).</summary>
        public void Read(BinaryReader r, int version = Version)
        {
            int next = r.ReadInt32();
            int count = Limited(r.ReadInt32(), MaxSchemes, "low-traffic schemes");
            var read = new List<LowTrafficScheme>(count);
            for (int i = 0; i < count; i++)
            {
                var s = new LowTrafficScheme { Id = r.ReadInt32(), Day = r.ReadInt64() };
                s.Before = new StreetFlow { Light = Clean(r.ReadSingle()), Heavy = Clean(r.ReadSingle()) };
                int points = Limited(r.ReadInt32(), MaxPoints, "corners of a low-traffic scheme");
                for (int k = 0; k < points; k++) s.Points.Add((Finite(r.ReadSingle()), Finite(r.ReadSingle())));
                int filters = Limited(r.ReadInt32(), MaxFilters, "filters of a low-traffic scheme");
                for (int k = 0; k < filters; k++)
                {
                    s.Filters.Add(new LowTrafficFilter { Road = r.ReadUInt64(), AtStart = r.ReadBoolean(), Node = r.ReadUInt64(), BusGate = r.ReadBoolean() });
                }

                read.Add(s);
                next = Math.Max(next, s.Id + 1);
            }

            m_All.Clear();
            m_All.AddRange(read);
            m_Next = Math.Max(1, next);
            Revision++;
        }

        static int Limited(int count, int most, string what)
        {
            if (count < 0 || count > most) throw new InvalidDataException($"The save has {count} {what}.");
            return count;
        }

        static float Finite(float v) => float.IsNaN(v) || float.IsInfinity(v) ? 0f : v;

        static float Clean(float v) => Math.Max(0f, Finite(v));
    }
}
