using System;
using System.Collections.Generic;
using Unity.Mathematics;

namespace OpenSquare.Core.Roads.Bridges
{
    /// <summary>A piece of a path as it is to be built: on the ground, or raised between the heights of its two ends.</summary>
    public struct FreePathPiece
    {
        public Bezier3 Curve;

        /// <summary>It climbs, crosses or comes down: a constant slope between its ends, on a bridge where it stands high enough.</summary>
        public bool Raised;

        /// <summary>It is the level piece over what is crossed: a bridge from end to end.</summary>
        public bool Crossing;

        /// <summary>World heights of its ends, where <see cref="Raised"/>.</summary>
        public float StartHeight, EndHeight;
    }

    /// <summary>A path over what is in its way.</summary>
    public sealed class FreePathPlan
    {
        public readonly List<FreePathPiece> Pieces = new List<FreePathPiece>();

        /// <summary>Metres of it that are raised, ramps included.</summary>
        public float RaisedLength;

        /// <summary>How many more metres of path it needs before or after a crossing to climb over it; 0 where there is room.</summary>
        public float Short;

        public bool Ok => Short <= 0f;
    }

    /// <summary>
    /// A path drawn in many short curves taken over a road, a railway or water (#1765): it leaves the ground as late as its
    /// steepest grade allows, crosses on one straight-edged curve with no bend in its height, and comes down as soon.
    /// Crossings too close to come down between are passed over together. Unity-free.
    /// </summary>
    public static class FreePathOver
    {
        /// <summary>Times the crossing is raised for the depth its spans turn out to need, and for the banks beside it.</summary>
        const int Rounds = 20;

        /// <summary>How deep a ramp may cut into the ground before the crossing is raised instead, metres.</summary>
        const float Cutting = 0.5f;

        struct Crossing
        {
            public float From, To, Top;

            /// <summary>The room between what is below and the walking surface: the deck's depth.</summary>
            public float Deck;

            /// <summary>The least height it crosses at for the banks beside it: a path goes from rim to rim, not down through them.</summary>
            public float Rim;

            /// <summary>Where the path leaves the ground and is back on it.</summary>
            public float Leaves, Lands;

            public readonly float Height => math.max(Top + Deck, Rim);
        }

        /// <summary>The path's line at every metre or so.</summary>
        sealed class Line
        {
            public readonly List<float> Along = new List<float>();
            public readonly List<float2> At = new List<float2>(), Heading = new List<float2>();
            public readonly List<float> Joints = new List<float>();

            public float Length => Along[Along.Count - 1];

            public Line(IReadOnlyList<Bezier3> pieces)
            {
                foreach (Bezier3 piece in pieces)
                {
                    int steps = math.max(2, (int)math.ceil(piece.Length()));
                    for (int k = Along.Count == 0 ? 0 : 1; k <= steps; k++)
                    {
                        float t = k / (float)steps;
                        float2 p = piece.Position(t).xz;
                        Along.Add(Along.Count == 0 ? 0f : Length + math.distance(At[At.Count - 1], p));
                        At.Add(p);
                        Heading.Add(math.normalizesafe(piece.Direction(t).xz, new float2(0f, 1f)));
                    }

                    Joints.Add(Length);
                }
            }

            public void Point(float s, out float2 at, out float2 heading)
            {
                int k = Along.BinarySearch(s);
                if (k < 0) k = ~k;
                k = math.clamp(k, 1, Along.Count - 1);
                float f = math.saturate((s - Along[k - 1]) / math.max(1e-4f, Along[k] - Along[k - 1]));
                at = math.lerp(At[k - 1], At[k], f);
                heading = math.normalizesafe(math.lerp(Heading[k - 1], Heading[k], f), Heading[k]);
            }

            /// <summary>One curve along it between two places, level at height 0, with its own directions there.</summary>
            public Bezier3 Curve(float from, float to)
            {
                Point(from, out float2 a, out float2 da);
                Point(to, out float2 d, out float2 dd);
                float third = math.distance(a, d) / 3f;
                float2 b = a + da * third, c = d - dd * third;
                return new Bezier3(new float3(a.x, 0f, a.y), new float3(b.x, 0f, b.y), new float3(c.x, 0f, c.y), new float3(d.x, 0f, d.y));
            }
        }

        /// <summary>
        /// The path of <paramref name="pieces"/>, laid end to end, over every one of <paramref name="crossed"/> (metres along it;
        /// their tops are what its underside must clear; a design that opens for ships clears a channel only closed). <paramref name="stations"/> give the ground and water along it.
        /// Pieces of it are at least <paramref name="least"/> metres long. <see cref="FreePathPlan.Short"/> says how much
        /// path is missing where <paramref name="maxGrade"/> leaves no room for a ramp.
        /// </summary>
        public static FreePathPlan Plan(IReadOnlyList<Bezier3> pieces, IReadOnlyList<BridgeStation> stations, IReadOnlyList<BridgeObstacle> crossed, float width, in BridgeWish wish,
            float maxGrade, float least, BridgeRules rules = null)
        {
            rules ??= BridgeRules.Current;
            var plan = new FreePathPlan();
            if (crossed.Count == 0 || pieces.Count == 0)
            {
                foreach (Bezier3 piece in pieces) plan.Pieces.Add(new FreePathPiece { Curve = piece });
                return plan;
            }

            var line = new Line(pieces);
            var heights = new List<BridgeObstacle>(crossed);
            if (wish.Style.IsMovable()) BridgeDesigner.OpenForBoats(heights, rules); // it opens for the ships that do not fit under it
            List<Crossing> crossings = Together(heights, rules, least);
            for (int round = 0; round < Rounds; round++)
            {
                plan.Short = 0f;
                bool buried = false;
                for (int i = 0; i < crossings.Count; i++)
                {
                    Crossing c = crossings[i];
                    float height = c.Height;
                    float before = Foot(line, stations, c.From, height, -1, maxGrade, least, out c.Leaves), after = Foot(line, stations, c.To, height, 1, maxGrade, least, out c.Lands);
                    float over = Buried(line, stations, c, before > 0f, after > 0f, maxGrade);
                    if (over > Cutting)
                    {
                        c.Rim = height + over;
                        buried = true;
                    }

                    plan.Short = math.max(plan.Short, math.max(before, after));
                    crossings[i] = c;
                }

                if (buried && round < Rounds - 1) continue; // its ramps start elsewhere now
                if (!plan.Ok) return plan;
                if (Merge(crossings, least)) continue;
                bool low = false;
                for (int i = 0; i < crossings.Count; i++)
                {
                    Crossing c = crossings[i];
                    float more = Low(stations, crossed, c, width, wish, rules);
                    if (more <= OverheadClearance.Tolerance) continue;
                    c.Deck = c.Height - c.Top + more + 0.02f;
                    crossings[i] = c;
                    low = true;
                }

                if (!low) break;
            }

            Cut(line, stations, crossings, pieces, least, plan);
            return plan;
        }

        /// <summary>What is crossed, with room for the supports to each side; what lies too close for two crossings is one.</summary>
        static List<Crossing> Together(IReadOnlyList<BridgeObstacle> crossed, BridgeRules rules, float least)
        {
            float clear = rules.PierMargin + 1f;
            var list = new List<Crossing>();
            foreach (BridgeObstacle o in crossed) list.Add(new Crossing { From = o.From - clear, To = o.To + clear, Top = o.Top, Deck = 0.5f, Rim = float.NegativeInfinity });
            list.Sort((a, b) => a.From != b.From ? a.From.CompareTo(b.From) : a.To.CompareTo(b.To));
            for (int i = 0; i < list.Count; i++)
            {
                Crossing c = list[i];
                float missing = least - (c.To - c.From);
                if (missing > 0f) (c.From, c.To) = (c.From - missing * 0.5f, c.To + missing * 0.5f);
                list[i] = c;
            }

            for (int i = 1; i < list.Count;)
            {
                if (list[i].From - list[i - 1].To >= least) i++;
                else Join(list, i);
            }

            return list;
        }

        static bool Merge(List<Crossing> list, float least)
        {
            bool any = false;
            for (int i = 1; i < list.Count;)
            {
                if (list[i].Leaves - list[i - 1].Lands >= least || math.abs(list[i].Leaves - list[i - 1].Lands) < 0.01f) i++;
                else
                {
                    Join(list, i);
                    any = true;
                }
            }

            return any;
        }

        static void Join(List<Crossing> list, int i)
        {
            Crossing a = list[i - 1], b = list[i];
            a.To = math.max(a.To, b.To);
            a.Top = math.max(a.Top, b.Top);
            a.Deck = math.max(a.Deck, b.Deck);
            a.Rim = math.max(a.Rim, b.Rim);
            list[i - 1] = a;
            list.RemoveAt(i);
        }

        /// <summary>
        /// Where a ramp from <paramref name="from"/> at <paramref name="height"/> meets dry ground going <paramref name="way"/>, no
        /// nearer than <paramref name="least"/> metres to a joint it does not end at. Returns how much path is missing, or 0.
        /// </summary>
        static float Foot(Line line, IReadOnlyList<BridgeStation> stations, float from, float height, int way, float maxGrade, float least, out float foot)
        {
            float length = line.Length;
            for (float s = from + way * least; s >= -1e-3f && s <= length + 1e-3f; s += way)
            {
                float at = math.clamp(s, 0f, length);
                if (at < 1f) at = 0f;
                if (at > length - 1f) at = length;
                bool free = at == 0f || at == length || (at >= least && at <= length - least);
                foreach (float joint in line.Joints)
                {
                    float off = math.abs(joint - at);
                    if (off <= 0.5f) (at, free) = (joint, true);
                    else if (off < least && at > 0f && at < length) free = false;
                }

                if (!free || math.abs(from - at) < least - 0.5f) continue;
                Ground(stations, at, out float ground, out bool wet);
                if (wet || math.abs(height - ground) > math.abs(from - at) * maxGrade) continue;
                foot = at;
                return 0f;
            }

            foot = way < 0 ? 0f : length;
            Ground(stations, foot, out float last, out bool _);
            return math.max(1f, math.max(least, math.abs(height - last) / maxGrade) - (way < 0 ? from : length - from));
        }

        /// <summary>
        /// How far the ground stands over the crossing or its ramps at most, metres. Where a ramp finds no foot
        /// (<paramref name="noFootBefore"/>, <paramref name="noFootAfter"/>) because the path starts or ends higher than it
        /// crosses, as much as the crossing has to rise for the slope down to it.
        /// </summary>
        static float Buried(Line line, IReadOnlyList<BridgeStation> stations, in Crossing c, bool noFootBefore, bool noFootAfter, float maxGrade)
        {
            float most = 0f;
            foreach (BridgeStation s in stations)
            {
                if (s.Along >= c.Leaves && s.Along <= c.Lands) most = math.max(most, s.Ground - HeightAt(c, stations, s.Along));
            }

            foreach (float edge in new[] { c.From, c.To })
            {
                Ground(stations, math.clamp(edge, 0f, line.Length), out float bank, out bool _);
                most = math.max(most, bank - c.Height);
            }

            if (noFootBefore) most = math.max(most, Start(0f, c.From, c.Height));
            if (noFootAfter) most = math.max(most, Start(line.Length, line.Length - c.To, c.Height));
            return most;

            float Start(float at, float room, float height)
            {
                Ground(stations, at, out float ground, out bool wet);
                return wet ? 0f : ground - math.max(0f, room) * maxGrade - height;
            }
        }

        static void Ground(IReadOnlyList<BridgeStation> stations, float along, out float ground, out bool wet)
        {
            int k = 1;
            while (k < stations.Count - 1 && stations[k].Along < along) k++;
            BridgeStation a = stations[k - 1], b = stations[k];
            float f = math.saturate((along - a.Along) / math.max(1e-4f, b.Along - a.Along));
            ground = math.lerp(a.Ground, b.Ground, f);
            wet = !float.IsNaN((f < 0.5f ? a : b).Water);
        }

        static float HeightAt(in Crossing c, IReadOnlyList<BridgeStation> stations, float along)
        {
            float top = c.Height;
            if (along >= c.From && along <= c.To) return top;
            float foot = along < c.From ? c.Leaves : c.Lands, edge = along < c.From ? c.From : c.To;
            Ground(stations, foot, out float ground, out bool _);
            return math.lerp(ground, top, math.saturate((along - foot) / (edge - foot)));
        }

        /// <summary>How much too low the crossing's own bridge is over what it crosses, metres, or 0.</summary>
        static float Low(IReadOnlyList<BridgeStation> stations, IReadOnlyList<BridgeObstacle> crossed, Crossing c, float width, in BridgeWish wish, BridgeRules rules)
        {
            var piece = new List<BridgeStation>();
            void Add(float s, in BridgeStation near)
            {
                Ground(stations, s, out float ground, out bool _);
                piece.Add(new BridgeStation(s - c.From, HeightAt(c, stations, s), ground, near.Water, near.X, near.Z, near.Fall));
            }

            BridgeStation Nearest(float s)
            {
                BridgeStation best = stations[0];
                foreach (BridgeStation x in stations) if (math.abs(x.Along - s) < math.abs(best.Along - s)) best = x;
                return best;
            }

            Add(c.From, Nearest(c.From));
            foreach (BridgeStation x in stations) if (x.Along > c.From + 0.5f && x.Along < c.To - 0.5f) Add(x.Along, x);
            Add(c.To, Nearest(c.To));
            var below = new List<BridgeObstacle>();
            foreach (BridgeObstacle o in crossed)
            {
                if (o.To > c.From && o.From < c.To) below.Add(new BridgeObstacle(o.Kind, o.From - c.From, o.To - c.From, o.Top, o.NoPiers));
            }

            float most = 0f;
            foreach (BridgeIssue issue in BridgeDesigner.Design(piece, null, width, wish, rules, water: below).Issues)
            {
                if (issue.Kind == BridgeIssueKind.LowClearance) most = math.max(most, issue.Short);
            }

            return most;
        }

        /// <summary>The path cut where its height bends: what is on the ground as drawn, the ramps and the crossings as curves of their own.</summary>
        static void Cut(Line line, IReadOnlyList<BridgeStation> stations, List<Crossing> crossings, IReadOnlyList<Bezier3> pieces, float least, FreePathPlan plan)
        {
            var cuts = new List<float> { 0f };
            void At(float s)
            {
                if (s - cuts[cuts.Count - 1] > 0.05f) cuts.Add(s);
            }

            // The drawn joints of a stretch, those too close to its ends left out.
            void Joints(float from, float to)
            {
                foreach (float joint in line.Joints) if (joint >= from + least && joint <= to - least) At(joint);
            }

            float gone = 0f;
            foreach (Crossing c in crossings)
            {
                Joints(gone, c.Leaves);
                At(c.Leaves);
                Joints(c.Leaves, c.From);
                At(c.From);
                At(c.To);
                Joints(c.To, c.Lands);
                At(c.Lands);
                gone = c.Lands;
            }

            Joints(gone, line.Length);
            At(line.Length);
            for (int i = 1; i < cuts.Count; i++)
            {
                float from = cuts[i - 1], to = cuts[i], middle = (from + to) * 0.5f;
                int drawn = -1;
                for (int k = 0; k < line.Joints.Count; k++)
                {
                    if (math.abs((k == 0 ? 0f : line.Joints[k - 1]) - from) < 0.05f && math.abs(line.Joints[k] - to) < 0.05f) drawn = k;
                }

                var piece = new FreePathPiece { Curve = drawn >= 0 ? pieces[drawn] : line.Curve(from, to) };
                foreach (Crossing c in crossings)
                {
                    if (middle < c.Leaves || middle > c.Lands) continue;
                    piece.Raised = true;
                    piece.Crossing = middle > c.From && middle < c.To;
                    piece.StartHeight = HeightAt(c, stations, from);
                    piece.EndHeight = HeightAt(c, stations, to);
                    plan.RaisedLength += to - from;
                }

                plan.Pieces.Add(piece);
            }
        }
    }
}
