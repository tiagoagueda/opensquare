using System;
using System.Collections.Generic;
using System.Linq;

namespace OpenSquare.Core.Transport
{
    /// <summary>
    /// How high the decks of quays stand (#2125). A deck is level from its back to the water and slopes along the quay: where two
    /// sections of a row (<see cref="PortFacilities.Joined"/>) meet they have one height, a little over the ground there, and each
    /// runs straight from one end to the other, raised until no ground under it shows. So a row follows the shore without a step,
    /// however long it is. A section with a road on it stays under that road's surface, with a small step to its neighbours where
    /// it must. For drawing only: the ground is left as it is, so it is there again when the quay goes. Unity-free.
    /// </summary>
    public sealed class QuayDecks
    {
        /// <summary>How far a deck stands over the ground under it, metres: its rails and lines stay clear of the ground from afar too.</summary>
        public const float Lift = 0.12f;

        /// <summary>The most a deck rises over the ground at its middle line, metres: on a steeper shore the ground keeps the back of it.</summary>
        public const float MostAboveMiddle = 2f;

        /// <summary>The ground is read this often under a deck, metres.</summary>
        public const float SampleMetres = 2.5f;

        /// <summary>A joint takes its height from the ground within this of it, metres.</summary>
        const float JointMetres = 3f;

        /// <summary>How far a deck stays under a road's surface on it, metres.</summary>
        const float RoadClear = 0.03f;

        sealed class Section
        {
            public PortFacility Quay;

            /// <summary>The highest ground (or water) across the deck, from its -X end to its +X end.</summary>
            public float[] High;

            /// <summary>The roads' surfaces on it that showed over a deck at the ground of its middle: how far along (0 to 1), how high.</summary>
            public readonly List<(float along, float height)> Roads = new List<(float, float)>();
        }

        readonly struct Deck
        {
            public readonly PortFacility Quay;

            /// <summary>Its height at its -X end and at its +X end.</summary>
            public readonly float Left, Right;

            public Deck(PortFacility quay, float left, float right)
            {
                Quay = quay;
                Left = left;
                Right = right;
            }
        }

        readonly List<Section> m_Sections = new List<Section>();
        readonly List<Deck> m_Decks = new List<Deck>();

        // The box round them all: most of what is placed on a map stands on none.
        float m_MinX = float.MaxValue, m_MinZ = float.MaxValue, m_MaxX = float.MinValue, m_MaxZ = float.MinValue;

        /// <param name="facilities">The quays among them have a deck.</param>
        /// <param name="ground">The height of the ground at a map point, or of the water where that is higher.</param>
        /// <param name="roads">Points of the roads on a quay: map x and z, and the height of the surface there; null for none.</param>
        public QuayDecks(IEnumerable<PortFacility> facilities, Func<float, float, float> ground, Func<PortFacility, IEnumerable<(float x, float z, float height)>> roads = null)
        {
            foreach (PortFacility f in facilities)
            {
                if (IsQuay(f)) m_Sections.Add(Read(f, ground, roads));
            }

            Build();
        }

        QuayDecks(IEnumerable<Section> sections)
        {
            m_Sections.AddRange(sections);
            Build();
        }

        /// <summary>The decks there would be with more quays beside these, and without the one with id <paramref name="without"/> (the one being moved); the ground under those that stand is not read again.</summary>
        public QuayDecks With(IEnumerable<PortFacility> more, int without, Func<float, float, float> ground) =>
            new QuayDecks(m_Sections.Where(s => s.Quay.Id != without).Concat(more.Where(IsQuay).Select(f => Read(f, ground, null))));

        static bool IsQuay(PortFacility f) => f?.Spec != null && f.Kind == PortKind.Quay;

        static Section Read(PortFacility f, Func<float, float, float> ground, Func<PortFacility, IEnumerable<(float x, float z, float height)>> roads)
        {
            int nx = Math.Max(1, (int)Math.Ceiling(f.WidthMetres / SampleMetres)), nz = Math.Max(1, (int)Math.Ceiling(f.DepthMetres / SampleMetres));
            var s = new Section { Quay = f, High = new float[nx + 1] };
            for (int i = 0; i <= nx; i++)
            {
                double along = ((double)i / nx - 0.5) * f.WidthMetres;
                (float mx, float mz) = f.ToMap(along, 0);
                float middle = ground(mx, mz), high = middle;
                for (int j = 0; j <= nz; j++)
                {
                    (float x, float z) = f.ToMap(along, ((double)j / nz - 0.5) * f.DepthMetres);
                    high = Math.Max(high, ground(x, z));
                }

                s.High[i] = Math.Min(high, middle + MostAboveMiddle);
            }

            if (roads == null) return s;
            float at = ground(f.X, f.Z);
            foreach ((float x, float z, float height) in roads(f))
            {
                if (height > at && f.Covers(x, z)) s.Roads.Add(((float)(f.ToLocal(x, z).x / f.WidthMetres + 0.5), height));
            }

            return s;
        }

        void Build()
        {
            int[] rowOf = PortFacilities.RowsOf(m_Sections.Select(s => s.Quay).ToList());
            foreach (IGrouping<int, int> row in Enumerable.Range(0, rowOf.Length).GroupBy(i => rowOf[i]))
            {
                PortFacility first = m_Sections[row.First()].Quay;
                List<Section> along = row.Select(i => m_Sections[i]).OrderBy(s => first.ToLocal(s.Quay.X, s.Quay.Z).x).ThenBy(s => s.Quay.Id).ToList();
                for (int from = 0, to; from < along.Count; from = to)
                {
                    to = from + 1;
                    while (to < along.Count && PortFacilities.Joined(along[to - 1].Quay, along[to].Quay)) to++;
                    Lay(along, from, to);
                }
            }
        }

        /// <summary>Lays the decks of sections that meet one after the other: joint k is at the -X end of section k.</summary>
        void Lay(List<Section> row, int from, int to)
        {
            int n = to - from;
            var joints = new float[n + 1];
            for (int k = 0; k <= n; k++) joints[k] = float.MinValue;
            for (int k = 0; k < n; k++)
            {
                Section s = row[from + k];
                int last = s.High.Length - 1, near = Math.Min(last, (int)(JointMetres / s.Quay.WidthMetres * last));
                for (int i = 0; i <= near; i++)
                {
                    joints[k] = Math.Max(joints[k], s.High[i]);
                    joints[k + 1] = Math.Max(joints[k + 1], s.High[last - i]);
                }
            }

            // Ground between its ends that stands over a deck raises both of them by as much.
            var raise = new float[n + 1];
            for (int k = 0; k < n; k++)
            {
                float[] high = row[from + k].High;
                float over = 0f;
                for (int i = 0; i < high.Length; i++) over = Math.Max(over, high[i] - At(joints[k], joints[k + 1], (float)i / (high.Length - 1)));
                raise[k] = Math.Max(raise[k], over);
                raise[k + 1] = Math.Max(raise[k + 1], over);
            }

            for (int k = 0; k <= n; k++) joints[k] += raise[k] + Lift;
            for (int k = 0; k < n; k++)
            {
                Section s = row[from + k];
                float over = 0f;
                foreach ((float along, float height) in s.Roads) over = Math.Max(over, At(joints[k], joints[k + 1], along) - (height - RoadClear));
                m_Decks.Add(new Deck(s.Quay, joints[k] - over, joints[k + 1] - over));
                (float minX, float minZ, float maxX, float maxZ) = Box(s.Quay);
                m_MinX = Math.Min(m_MinX, minX);
                m_MinZ = Math.Min(m_MinZ, minZ);
                m_MaxX = Math.Max(m_MaxX, maxX);
                m_MaxZ = Math.Max(m_MaxZ, maxZ);
            }
        }

        static float At(float left, float right, float along) => left + (right - left) * along;

        /// <summary>The map box round a facility's footprint.</summary>
        static (float minX, float minZ, float maxX, float maxZ) Box(PortFacility f)
        {
            (double rx, double rz) = f.Right;
            (double fx, double fz) = f.Front;
            double hx = (Math.Abs(rx) * f.WidthMetres + Math.Abs(fx) * f.DepthMetres) * 0.5, hz = (Math.Abs(rz) * f.WidthMetres + Math.Abs(fz) * f.DepthMetres) * 0.5;
            return ((float)(f.X - hx), (float)(f.Z - hz), (float)(f.X + hx), (float)(f.Z + hz));
        }

        /// <summary>Whether there is any deck.</summary>
        public bool Any => m_Decks.Count > 0;

        /// <summary>The height of the deck at a map point; false where there is none.</summary>
        public bool TryAt(float x, float z, out float level)
        {
            level = float.MinValue;
            if (x < m_MinX || x > m_MaxX || z < m_MinZ || z > m_MaxZ) return false;
            foreach (Deck d in m_Decks)
            {
                if (d.Quay.Covers(x, z)) level = Math.Max(level, At(d.Left, d.Right, (float)(d.Quay.ToLocal(x, z).x / d.Quay.WidthMetres + 0.5)));
            }

            return level > float.MinValue;
        }

        /// <summary>How a quay is drawn: the height of its middle, and how much it rises for each metre towards its +X end.</summary>
        public bool TryQuay(int id, out float level, out float slope)
        {
            level = slope = 0f;
            foreach (Deck d in m_Decks)
            {
                if (d.Quay.Id != id) continue;
                level = (d.Left + d.Right) * 0.5f;
                slope = (d.Right - d.Left) / Math.Max(1f, d.Quay.WidthMetres);
                return true;
            }

            return false;
        }

        /// <summary>Whether the same quays stand at the same heights.</summary>
        public bool SameAs(QuayDecks other)
        {
            if (other == null || other.m_Decks.Count != m_Decks.Count) return false;
            for (int i = 0; i < m_Decks.Count; i++)
            {
                Deck a = m_Decks[i], b = other.m_Decks[i];
                if (a.Quay.Id != b.Quay.Id || a.Left != b.Left || a.Right != b.Right) return false;
            }

            return true;
        }

        /// <summary>The map boxes whose ground the decks' heights come from, one a section.</summary>
        public IEnumerable<(float minX, float minZ, float maxX, float maxZ)> Boxes() => m_Sections.Select(s => Box(s.Quay));
    }
}
