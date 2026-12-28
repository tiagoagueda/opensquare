using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Roads.Bridges
{
    /// <summary>
    /// A bridge that climbs from a low bank, clears the water's channel and comes down again, drawn in one stroke (#1765).
    /// Where the straight line between a road's ends is too low over the water, the road gets bends in its height: the lowest
    /// line over everything it must clear, taut as a string, no steeper than its limit, each bend a support clear of the channel.
    /// Unity-free.
    /// </summary>
    public static class BridgeCrest
    {
        /// <summary>Times the line is raised for the depth its spans turn out to need.</summary>
        const int Rounds = 8;

        /// <summary>
        /// The bends in the height of a road along <paramref name="stations"/> over <paramref name="water"/>, as metres along it
        /// and heights; empty when it needs none, or when no line within <paramref name="maxGrade"/> clears the water (its
        /// refusal then says how much is missing). Bends keep <paramref name="least"/> metres from each other and the ends.
        /// </summary>
        public static List<(float along, float height)> Plan(IReadOnlyList<BridgeStation> stations, IReadOnlyList<BridgeObstacle> water, float width, BridgeStyle style,
            float maxGrade, float least, BridgeRules rules = null)
        {
            rules ??= BridgeRules.Current;
            var none = new List<(float along, float height)>();
            int n = stations?.Count ?? 0;
            if (n < 3 || water == null || water.Count == 0 || maxGrade <= 0f) return none;
            var start = (s: stations[0].Along, h: stations[0].Deck);
            var end = (s: stations[n - 1].Along, h: stations[n - 1].Deck);
            var line = new List<(float s, float h)> { start, end };
            var needs = new float[water.Count];
            for (int i = 0; i < needs.Length; i++) needs[i] = float.NaN;
            bool towers = false;
            for (int round = 0; round < Rounds; round++)
            {
                bool low = false, was = towers;
                for (int p = 1; p < line.Count; p++)
                {
                    BridgeDesign piece = Piece(stations, water, line[p - 1], line[p], width, style, rules);
                    foreach (BridgeIssue issue in piece.Issues)
                    {
                        if (issue.Kind != BridgeIssueKind.LowClearance) continue;
                        float at = line[p - 1].s + issue.At, need = HeightAt(line, at) + issue.Short + 0.05f;
                        for (int i = 0; i < needs.Length; i++)
                        {
                            if (water[i].Kind != issue.Over || at < water[i].From - 0.05f || at > water[i].To + 0.05f) continue;
                            if (float.IsNaN(needs[i]) || need > needs[i]) needs[i] = need;
                            low = true;
                        }
                    }

                    foreach (BridgeStructure s in piece.Structures)
                    {
                        foreach (BridgeSpan span in s.Spans) towers |= span.Type == BridgeType.CableStayed || span.Type == BridgeType.Suspension;
                    }
                }

                if (!low && (round == 0 || towers == was))
                {
                    line.RemoveAt(line.Count - 1);
                    line.RemoveAt(0);
                    foreach ((float s, float h) in line) none.Add((s, h));
                    return none;
                }

                line = Over(water, needs, start, end, maxGrade, least, towers, rules);
                if (line == null) return none;
            }

            return none;
        }

        /// <summary>The bridges of a straight piece of the line, designed over the water alone, in metres from the piece's start.</summary>
        static BridgeDesign Piece(IReadOnlyList<BridgeStation> stations, IReadOnlyList<BridgeObstacle> water, (float s, float h) a, (float s, float h) b, float width, BridgeStyle style, BridgeRules rules)
        {
            var piece = new List<BridgeStation>();
            float DeckAt(float s) => a.h + (b.h - a.h) * (s - a.s) / Math.Max(1e-3f, b.s - a.s);
            BridgeStation Near(float s)
            {
                BridgeStation best = stations[0];
                foreach (BridgeStation x in stations) if (Math.Abs(x.Along - s) < Math.Abs(best.Along - s)) best = x;
                return new BridgeStation(s - a.s, DeckAt(s), best.Ground, best.Water);
            }

            piece.Add(Near(a.s));
            foreach (BridgeStation x in stations)
            {
                if (x.Along > a.s + 0.5f && x.Along < b.s - 0.5f) piece.Add(new BridgeStation(x.Along - a.s, DeckAt(x.Along), x.Ground, x.Water));
            }

            piece.Add(Near(b.s));
            var below = new List<BridgeObstacle>();
            foreach (BridgeObstacle o in water)
            {
                if (o.To > a.s - rules.PierMargin && o.From < b.s + rules.PierMargin) below.Add(new BridgeObstacle(o.Kind, o.From - a.s, o.To - a.s, o.Top, o.NoPiers));
            }

            return BridgeDesigner.Design(piece, null, width, style, rules, water: below);
        }

        static float HeightAt(List<(float s, float h)> line, float s)
        {
            for (int i = 1; i < line.Count; i++)
            {
                if (s > line[i].s && i < line.Count - 1) continue;
                float run = line[i].s - line[i - 1].s;
                return run > 1e-3f ? line[i - 1].h + (line[i].h - line[i - 1].h) * Math.Max(0f, Math.Min(1f, (s - line[i - 1].s) / run)) : line[i].h;
            }

            return line[line.Count - 1].h;
        }

        /// <summary>
        /// The lowest line from start to end over every need, or null when it is steeper than the limit. A span hung from
        /// towers gets its level part as long as the limit allows, so its side spans and stays have a deck of their own height.
        /// </summary>
        static List<(float s, float h)> Over(IReadOnlyList<BridgeObstacle> water, float[] needs, (float s, float h) start, (float s, float h) end, float maxGrade, float least, bool towers, BridgeRules rules)
        {
            float clear = rules.PierMargin + 1f; // a bend is a support: it keeps out of what no pier may stand in
            var points = new List<(float s, float h)> { start };
            for (int i = 0; i < needs.Length; i++)
            {
                if (float.IsNaN(needs[i])) continue;
                float a = water[i].From - clear, b = water[i].To + clear, need = needs[i];
                if (b - a < least) (a, b) = ((a + b - least) * 0.5f, (a + b + least) * 0.5f);
                bool wide = towers && water[i].Kind == ObstacleKind.Channel;
                if (start.h < need)
                {
                    if (wide) a = Math.Min(a, start.s + Math.Max(least, (need - start.h) / maxGrade * 1.001f));
                    if (a < start.s + least) return null;
                    points.Add((a, need));
                }

                if (end.h < need)
                {
                    if (wide) b = Math.Max(b, end.s - Math.Max(least, (need - end.h) / maxGrade * 1.001f));
                    if (b > end.s - least) return null;
                    points.Add((b, need));
                }
            }

            points.Add(end);
            List<(float s, float h)> line = Taut(points);
            for (int i = 1; i + 2 < line.Count; i++)
            {
                if (line[i + 1].s - line[i].s >= least) continue;
                // Two bends too close for a piece of road between them: one, where the outer stands and as high as the inner.
                (float s, float h) p = line[i], q = line[i + 1];
                points.Remove(p);
                points.Remove(q);
                points.Insert(points.Count - 1, q.h >= p.h ? (p.s, q.h) : (q.s, p.h));
                line = Taut(points);
                i = 0;
            }

            for (int i = 1; i < line.Count; i++)
            {
                float run = line[i].s - line[i - 1].s;
                if (run < least - 0.01f || Math.Abs(line[i].h - line[i - 1].h) > run * maxGrade + 1e-3f) return null;
            }

            return line;
        }

        /// <summary>The string pulled taut over the points, from the first to the last along the road.</summary>
        static List<(float s, float h)> Taut(List<(float s, float h)> points)
        {
            var sorted = new List<(float s, float h)>(points);
            sorted.Sort((x, y) => x.s != y.s ? x.s.CompareTo(y.s) : x.h.CompareTo(y.h));
            var line = new List<(float s, float h)>();
            foreach ((float s, float h) p in sorted)
            {
                while (line.Count >= 2)
                {
                    (float s, float h) a = line[line.Count - 2], b = line[line.Count - 1];
                    if ((b.h - a.h) * (p.s - a.s) > (p.h - a.h) * (b.s - a.s) + 1e-3f) break; // b lies above the line past it
                    line.RemoveAt(line.Count - 1);
                }

                line.Add(p);
            }

            return line;
        }
    }
}
