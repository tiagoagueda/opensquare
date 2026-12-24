using System;
using System.Collections.Generic;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using Unity.Mathematics;

namespace OpenSquare.Core.Transit
{
    /// <summary>
    /// The stretches of road raised at kerbside tram stops (#1561), so what drives over them is drawn on top and not sunk
    /// in: how much higher a point of the map lies there (<see cref="RiseAt"/>, from <see cref="StreetStopDrawing.RoadRiseAt"/>).
    /// Filled by the road presenter with the roads it draws; for drawing only. Unity-free.
    /// </summary>
    public sealed class RaisedRoads
    {
        /// <summary>The stretch is followed in straight pieces about this long, metres.</summary>
        const float Piece = 2f;

        /// <summary>A stretch on a deck counts only for what is drawn within this much of its height, metres: not what passes under it.</summary>
        const float DeckReach = 1.5f;

        sealed class Stretch
        {
            public CrossSection Section;
            public StreetStopLook Stop;
            public bool Deck;
            public float[] Along;
            public float3[] Line;
            public float2 Low, High;
        }

        readonly List<Stretch> m_Stretches = new List<Stretch>();

        public int Count => m_Stretches.Count;

        public void Clear() => m_Stretches.Clear();

        /// <summary>Adds a stop on a street along <paramref name="curve"/> (whole, from its start); nothing when it raises no road.</summary>
        public void Add(in Bezier3 curve, CrossSection section, in StreetStopLook stop, bool deck)
        {
            if (section == null || stop.Layout != StreetStopLayout.Kerbside || !(stop.RaisedRoadWidth > 0.01f) || !(stop.Height > 0f)) return;
            var arc = new ArcLength(curve);
            float from = Math.Max(0f, stop.RaisedFrom), to = Math.Min(arc.Length, stop.RaisedTo);
            if (!(to > from)) return;
            int n = Math.Max(1, (int)Math.Ceiling((to - from) / Piece));
            var s = new Stretch
            {
                Section = section, Stop = stop, Deck = deck, Along = new float[n + 1], Line = new float3[n + 1],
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
        }

        /// <summary>
        /// How much higher than its road a point is drawn, m; 0 off the raised stretches. <paramref name="onDeck"/>: it is
        /// drawn at its own height <paramref name="p"/>.y (a viaduct), not on the ground.
        /// </summary>
        public float RiseAt(float3 p, bool onDeck)
        {
            for (int k = 0; k < m_Stretches.Count; k++)
            {
                Stretch s = m_Stretches[k];
                if (s.Deck != onDeck || p.x < s.Low.x || p.z < s.Low.y || p.x > s.High.x || p.z > s.High.y) continue;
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
                    float rise = StreetStopDrawing.RoadRiseAt(s.Section, s.Stop, math.lerp(s.Along[i - 1], s.Along[i], share), from.x * way.y - from.y * way.x);
                    if (rise > 0f) return rise;
                }
            }

            return 0f;
        }
    }
}
