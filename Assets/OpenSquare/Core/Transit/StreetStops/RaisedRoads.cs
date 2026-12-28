using System;
using System.Collections.Generic;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using Unity.Mathematics;

namespace OpenSquare.Core.Transit
{
    /// <summary>
    /// The stretches of street raised at drawn stops, so what moves over them is drawn on top and not sunk in: the road
    /// raised at kerbside tram stops (#1561), for what drives over it (<see cref="RiseAt"/>, from
    /// <see cref="StreetStopDrawing.RoadRiseAt"/>), and the raised kerbs and platforms, for who walks over them
    /// (<see cref="PavingAt"/>, from <see cref="StreetStopDrawing.Blocks"/>, #1746). Filled by the road presenter with
    /// the roads it draws; for drawing only. Unity-free.
    /// </summary>
    public sealed class RaisedRoads
    {
        /// <summary>The stretch is followed in straight pieces about this long, metres.</summary>
        const float Piece = 2f;

        /// <summary>A stretch on a deck counts only for what is drawn within this much of its height, metres: not what passes under it.</summary>
        const float DeckReach = 1.5f;

        /// <summary>Side of the squares the stretches are found by, metres: every vehicle and walker asks each frame.</summary>
        const float CellMetres = 64f;

        sealed class Stretch
        {
            public CrossSection Section;
            public StreetStopLook Stop;
            public bool Deck;

            /// <summary>Whether its road is raised from the kerb to the track.</summary>
            public bool Road;

            /// <summary>Its raised kerbs, platforms and ramps: every block but the raised road's.</summary>
            public StopBlock[] Paving;
            public float[] Along;
            public float3[] Line;
            public float2 Low, High;
        }

        readonly List<Stretch> m_Stretches = new List<Stretch>();
        readonly Dictionary<long, List<Stretch>> m_Cells = new Dictionary<long, List<Stretch>>();
        readonly List<StopBlock> m_Blocks = new List<StopBlock>();

        public int Count => m_Stretches.Count;

        public void Clear()
        {
            m_Stretches.Clear();
            m_Cells.Clear();
        }

        /// <summary>Adds a stop on a street along <paramref name="curve"/> (whole, from its start); nothing when it raises neither road nor paving.</summary>
        public void Add(in Bezier3 curve, CrossSection section, in StreetStopLook stop, bool deck)
        {
            if (section == null || !(stop.Height > 0f)) return;
            bool road = stop.Layout == StreetStopLayout.Kerbside && stop.RaisedRoadWidth > 0.01f;
            m_Blocks.Clear();
            StreetStopDrawing.Blocks(section, stop, m_Blocks);
            m_Blocks.RemoveAll(b => b.Paving == StopPaving.Road);
            if (!road && m_Blocks.Count == 0) return;
            var arc = new ArcLength(curve);
            float from = Math.Max(0f, stop.RaisedFrom), to = Math.Min(arc.Length, stop.RaisedTo);
            if (!(to > from)) return;
            int n = Math.Max(1, (int)Math.Ceiling((to - from) / Piece));
            var s = new Stretch
            {
                Section = section, Stop = stop, Deck = deck, Road = road, Paving = m_Blocks.ToArray(), Along = new float[n + 1], Line = new float3[n + 1],
                Low = new float2(float.MaxValue, float.MaxValue), High = new float2(float.MinValue, float.MinValue),
            };
            float reach = section.HalfWidth;
            for (int i = 0; i <= n; i++)
            {
                s.Along[i] = from + (to - from) * i / n;
                float3 p = curve.Position(arc.TAt(s.Along[i]));
                s.Line[i] = p;
                s.Low = math.min(s.Low, p.xz - reach);
                s.High = math.max(s.High, p.xz + reach);
            }

            m_Stretches.Add(s);
            int2 lo = CellAt(s.Low), hi = CellAt(s.High);
            for (int z = lo.y; z <= hi.y; z++)
            {
                for (int x = lo.x; x <= hi.x; x++)
                {
                    long key = KeyOf(new int2(x, z));
                    if (!m_Cells.TryGetValue(key, out List<Stretch> there)) m_Cells[key] = there = new List<Stretch>();
                    there.Add(s);
                }
            }
        }

        static int2 CellAt(float2 p) => new int2((int)Math.Floor(p.x / CellMetres), (int)Math.Floor(p.y / CellMetres));

        static long KeyOf(int2 cell) => ((long)cell.x << 32) ^ (uint)cell.y;

        /// <summary>
        /// How much higher than its road a point is drawn, m; 0 off the raised stretches. <paramref name="onDeck"/>: it is
        /// drawn at its own height <paramref name="p"/>.y (a viaduct), not on the ground.
        /// </summary>
        public float RiseAt(float3 p, bool onDeck) => TopAt(p, onDeck, paving: false);

        /// <summary>
        /// How high over the road's surface a stop's raised kerb, platform or ramp stands under a point, m; 0 off them
        /// (#1746: who walks there stands on it). <paramref name="onDeck"/> as for <see cref="RiseAt"/>.
        /// </summary>
        public float PavingAt(float3 p, bool onDeck) => TopAt(p, onDeck, paving: true);

        /// <summary>The raised road's top under a point, or the raised paving's (<paramref name="paving"/>), m over the road; 0 for none.</summary>
        float TopAt(float3 p, bool onDeck, bool paving)
        {
            if (m_Stretches.Count == 0 || !m_Cells.TryGetValue(KeyOf(CellAt(p.xz)), out List<Stretch> near)) return 0f;
            for (int k = 0; k < near.Count; k++)
            {
                Stretch s = near[k];
                if (s.Deck != onDeck || p.x < s.Low.x || p.z < s.Low.y || p.x > s.High.x || p.z > s.High.y) continue;
                if (paving ? s.Paving.Length == 0 : !s.Road) continue;
                for (int i = 1; i < s.Line.Length; i++)
                {
                    float3 a = s.Line[i - 1], b = s.Line[i];
                    float2 way = b.xz - a.xz;
                    float length = math.length(way);
                    if (length < 1e-4f) continue;
                    way /= length;
                    float2 from = p.xz - a.xz;
                    float along = math.dot(from, way);
                    if (along < 0f || along > length) continue;
                    float share = along / length;
                    if (onDeck && math.abs(p.y - math.lerp(a.y, b.y, share)) > DeckReach) continue;
                    float at = math.lerp(s.Along[i - 1], s.Along[i], share), across = from.x * way.y - from.y * way.x;
                    float top = paving ? PavingTop(s.Paving, at, across) : StreetStopDrawing.RoadRiseAt(s.Section, s.Stop, at, across);
                    if (top > 0f) return top;
                }
            }

            return 0f;
        }

        /// <summary>The highest of the blocks over a place of the street, m over the road; 0 for none there.</summary>
        static float PavingTop(StopBlock[] blocks, float along, float across)
        {
            float top = 0f;
            for (int i = 0; i < blocks.Length; i++)
            {
                StopBlock b = blocks[i];
                if (along < b.From || along > b.To || across < b.Left || across > b.Right) continue;
                top = Math.Max(top, b.TopAt(along));
            }

            return top;
        }
    }
}
