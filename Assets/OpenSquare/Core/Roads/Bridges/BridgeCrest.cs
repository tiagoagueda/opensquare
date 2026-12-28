using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Roads.Bridges
{
    /// <summary>
    /// A bridge that climbs over what is in its way and comes down again, drawn in one stroke (#1765): a shipping channel, a
    /// road or railway, a building. Where the straight line between a road's ends is too low, the road gets bends in its
    /// height: it leaves that line as late as its steepest grade lets it, runs taut as a string over everything it must clear,
    /// and comes back to it as soon. Each bend is a support clear of what no pier may stand in.
    /// Unity-free.
    /// </summary>
    public static class BridgeCrest
    {
        /// <summary>Times the line is raised for the depth its spans turn out to need.</summary>
        const int Rounds = 8;

        /// <summary>
        /// The bends in the height of a road along <paramref name="stations"/> over the <paramref name="obstacles"/> below it, as
        /// metres along it and heights; empty when it needs none, or when no line within <paramref name="maxGrade"/> clears them
        /// (its refusal then says how much is missing). Bends keep <paramref name="least"/> metres from each other, the ends and the
        /// <paramref name="joints"/>, where it meets other roads on their level.
        /// </summary>
        public static List<(float along, float height)> Plan(IReadOnlyList<BridgeStation> stations, IReadOnlyList<BridgeObstacle> obstacles, float width, in BridgeWish wish,
            float maxGrade, float least, BridgeRules rules = null, IReadOnlyList<float> joints = null)
        {
            rules ??= BridgeRules.Current;
            var none = new List<(float along, float height)>();
            int n = stations?.Count ?? 0;
            if (n < 3 || obstacles == null || obstacles.Count == 0 || maxGrade <= 0f) return none;
            var start = (s: stations[0].Along, h: stations[0].Deck);
            var end = (s: stations[n - 1].Along, h: stations[n - 1].Deck);
            var line = new List<(float s, float h)> { start, end };
            var needs = new float[obstacles.Count];
            for (int i = 0; i < needs.Length; i++) needs[i] = float.NaN;
            bool towers = false;
            for (int round = 0; round < Rounds; round++)
            {
                bool low = false, was = towers;
                for (int p = 1; p < line.Count; p++)
                {
                    BridgeDesign piece = Piece(stations, obstacles, line[p - 1], line[p], width, wish, rules);
                    foreach (BridgeIssue issue in piece.Issues)
                    {
                        if (issue.Kind != BridgeIssueKind.LowClearance) continue;
                        float at = line[p - 1].s + issue.At, need = HeightAt(line, at) + issue.Short + 0.05f;
                        for (int i = 0; i < needs.Length; i++)
                        {
                            if (obstacles[i].Kind != issue.Over || at < obstacles[i].From - 0.05f || at > obstacles[i].To + 0.05f) continue;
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

                line = Over(obstacles, needs, start, end, maxGrade, least, towers, rules, joints);
                if (line == null) return none;
            }

            return none;
        }

        /// <summary>The bridges of a straight piece of the line, designed over what is below it, in metres from the piece's start.</summary>
        static BridgeDesign Piece(IReadOnlyList<BridgeStation> stations, IReadOnlyList<BridgeObstacle> obstacles, (float s, float h) a, (float s, float h) b, float width, in BridgeWish wish, BridgeRules rules)
        {
            var piece = new List<BridgeStation>();
            float DeckAt(float s) => a.h + (b.h - a.h) * (s - a.s) / Math.Max(1e-3f, b.s - a.s);
            BridgeStation Near(float s)
            {
                BridgeStation best = stations[0];
                foreach (BridgeStation x in stations) if (Math.Abs(x.Along - s) < Math.Abs(best.Along - s)) best = x;
                return new BridgeStation(s - a.s, DeckAt(s), best.Ground, best.Water, best.X, best.Z, best.Fall);
            }

            piece.Add(Near(a.s));
            foreach (BridgeStation x in stations)
            {
                if (x.Along > a.s + 0.5f && x.Along < b.s - 0.5f) piece.Add(new BridgeStation(x.Along - a.s, DeckAt(x.Along), x.Ground, x.Water, x.X, x.Z, x.Fall));
            }

            piece.Add(Near(b.s));
            var below = new List<BridgeObstacle>();
            foreach (BridgeObstacle o in obstacles)
            {
                if (o.To > a.s - rules.PierMargin && o.From < b.s + rules.PierMargin) below.Add(new BridgeObstacle(o.Kind, o.From - a.s, o.To - a.s, o.Top, o.NoPiers));
            }

            return BridgeDesigner.Design(piece, null, width, wish, rules, water: below);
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
        /// The line from start to end over every need, or null when it is steeper than the limit: on the straight line until the
        /// steepest climb must begin, and back on it as soon; where there is no room for that, climbing from its very end.
        /// </summary>
        static List<(float s, float h)> Over(IReadOnlyList<BridgeObstacle> obstacles, float[] needs, (float s, float h) start, (float s, float h) end, float maxGrade, float least, bool towers,
            BridgeRules rules, IReadOnlyList<float> joints)
        {
            List<(float s, float h)> points = Points(obstacles, needs, start, end, maxGrade, least, towers, rules, joints);
            if (points == null) return null;
            return Line(points, Foot(obstacles, points, start, end, maxGrade, least, rules, joints, -1), Foot(obstacles, points, start, end, maxGrade, least, rules, joints, 1), start, end, maxGrade, least)
                ?? Line(points, null, null, start, end, maxGrade, least);
        }

        /// <summary>
        /// The points the line must pass at or over, either side of each obstacle. A span hung from towers gets its level part as
        /// long as the limit allows, so its side spans and stays have a deck of their own height.
        /// </summary>
        static List<(float s, float h)> Points(IReadOnlyList<BridgeObstacle> obstacles, float[] needs, (float s, float h) start, (float s, float h) end, float maxGrade, float least, bool towers,
            BridgeRules rules, IReadOnlyList<float> joints)
        {
            float clear = rules.PierMargin + 1f;
            var points = new List<(float s, float h)>();
            for (int i = 0; i < needs.Length; i++)
            {
                if (float.IsNaN(needs[i])) continue;
                float a = obstacles[i].From - clear, b = obstacles[i].To + clear, need = needs[i];
                if (b - a < least) (a, b) = ((a + b - least) * 0.5f, (a + b + least) * 0.5f);
                bool wide = towers && obstacles[i].Kind == ObstacleKind.Channel;
                if (start.h < need)
                {
                    if (wide) a = Math.Min(a, start.s + Math.Max(least, (need - start.h) / maxGrade * 1.001f));
                    a = Outside(obstacles, joints, a, -1, least, rules);
                    if (a < start.s + least) return null;
                    points.Add((a, need));
                }

                if (end.h < need)
                {
                    if (wide) b = Math.Max(b, end.s - Math.Max(least, (need - end.h) / maxGrade * 1.001f));
                    b = Outside(obstacles, joints, b, 1, least, rules);
                    if (b > end.s - least) return null;
                    points.Add((b, need));
                }
            }

            return points;
        }

        /// <summary>The nearest place from <paramref name="s"/> on, backwards or forwards, where a bend may stand: a bend is a support, clear of what no pier may stand in, and no nearer to a joint than a piece of road is long.</summary>
        static float Outside(IReadOnlyList<BridgeObstacle> obstacles, IReadOnlyList<float> joints, float s, int way, float least, BridgeRules rules)
        {
            float clear = rules.PierMargin + 1f;
            for (bool moved = true; moved;)
            {
                moved = false;
                foreach (BridgeObstacle o in obstacles)
                {
                    if (!o.NoPiers || s <= o.From - clear + 1e-2f || s >= o.To + clear - 1e-2f) continue;
                    s = way < 0 ? o.From - clear : o.To + clear;
                    moved = true;
                }

                for (int i = 0; joints != null && i < joints.Count; i++)
                {
                    if (Math.Abs(s - joints[i]) >= least - 1e-2f) continue;
                    s = joints[i] + way * least;
                    moved = true;
                }
            }

            return s;
        }

        /// <summary>
        /// Where the line leaves the straight one between the ends (<paramref name="way"/> -1) or comes back to it (1) at the
        /// steepest grade over every point; null where that is not between the end and the points.
        /// </summary>
        static (float s, float h)? Foot(IReadOnlyList<BridgeObstacle> obstacles, List<(float s, float h)> points, (float s, float h) start, (float s, float h) end, float maxGrade, float least,
            BridgeRules rules, IReadOnlyList<float> joints, int way)
        {
            float slope = (end.h - start.h) / Math.Max(1e-3f, end.s - start.s), closing = maxGrade * 0.999f + slope * way;
            if (points.Count == 0 || closing <= 1e-4f) return null;
            float foot = way < 0 ? float.MaxValue : float.MinValue;
            foreach ((float s, float h) p in points)
            {
                float above = p.h - (start.h + slope * (p.s - start.s));
                if (above <= 0f) continue;
                float at = p.s + way * Math.Max(least, above / closing);
                foot = way < 0 ? Math.Min(foot, at) : Math.Max(foot, at);
            }

            if (Math.Abs(foot) == float.MaxValue) return null;
            foot = Outside(obstacles, joints, foot, way, least, rules);
            return foot >= start.s + least && foot <= end.s - least ? (foot, start.h + slope * (foot - start.s)) : ((float s, float h)?)null;
        }

        /// <summary>The line through its feet, or from its ends where it has none, pulled taut over the points; null when it is steeper than the limit.</summary>
        static List<(float s, float h)> Line(List<(float s, float h)> over, (float s, float h)? first, (float s, float h)? last, (float s, float h) start, (float s, float h) end, float maxGrade, float least)
        {
            var points = new List<(float s, float h)> { first ?? start };
            points.AddRange(over);
            points.Add(last ?? end);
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

            if (first.HasValue) line.Insert(0, start);
            if (last.HasValue) line.Add(end);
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
