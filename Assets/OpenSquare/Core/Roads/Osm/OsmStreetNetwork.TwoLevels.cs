using System;
using System.Collections.Generic;
using System.Numerics;

namespace OpenSquare.Core.Roads.Osm
{
    /// <summary>
    /// Slip roads that pass under one another and then run on side by side, between or beside the carriageways they join (#1205, #1238):
    /// for a hundred metres they lie metres apart in height, and OSM's lines are closer than the roads the game builds on them, so
    /// the lower one slid under the edge of the carriageway beside it, in a trench (the Eixo Norte-Sul in Lumiar, by 3 m). Roads at one
    /// height that overlap where they join are one surface; these are not, and a wall between them (<see cref="SideWalls"/>) needs them
    /// clear of each other. So such slip roads are moved outwards from the carriageway, the nearest first and the next one off that.
    /// </summary>
    public sealed partial class OsmStreetNetwork
    {
        /// <summary>The gap left between the edges of two roads at different heights, metres: a retaining wall's thickness.</summary>
        public const float LevelsApartGap = 2f * SideWalls.Offset;

        /// <summary>A slip road moved for this turns off its line by at most this many metres per metre along it (about 7°).</summary>
        const float LevelsApartSlope = 0.12f;

        /// <summary>Points of slip roads moved off a road beside them at another height (#1205).</summary>
        public int LevelsPushedApart;

        sealed class SlipBeside
        {
            public Way Way;
            public float Half, FromMain;
        }

        /// <summary>
        /// Moves the slip roads on the ground that pass under another slip road, and those that one goes on as, off the carriageways
        /// on the ground beside them and off each other, until their edges are <see cref="LevelsApartGap"/> apart: square to the road
        /// beside, by at most <see cref="ApartMost"/>, eased in and out along them (<see cref="LevelsApartSlope"/>), never at a node they
        /// share with a carriageway, nor near a fork of their own off one. Nearest the carriageway first; in the order of the ways.
        /// Never onto a slip road on the ground that is not moved itself (#1238): of three roads side by side into one node, the
        /// middle one, which a viaduct's slip road went on as, was moved off the carriageway onto the outer one's line.
        /// </summary>
        void KeepLevelsApart(List<Way> ways, Dictionary<long, Vector2> positions)
        {
            LevelsPushedApart = 0;
            var grid = new RoadSpatialGrid(SearchCell);
            var links = new List<Way>();
            var waysAt = new Dictionary<long, List<Way>>();
            foreach (Way way in ways)
            {
                if (way.Nodes == null || way.Profile == null || way.Nodes.Count < 2 || !AllPlaced(way, positions)) continue;
                foreach (long n in way.Nodes)
                {
                    if (!waysAt.TryGetValue(n, out List<Way> at)) waysAt[n] = at = new List<Way>();
                    if (!at.Contains(way)) at.Add(way);
                }

                if (way.Profile.Rail != null || !IsLink(way.Profile)) continue;
                Box(Points(way, positions).ToArray(), out Vector2 min, out Vector2 max);
                grid.Add(links.Count, min.X, min.Y, max.X, max.Y);
                links.Add(way);
            }

            // The slip roads on the ground that pass under another one, and those that other one goes on as.
            var chosen = new HashSet<Way>();
            var near = new List<int>();
            foreach (Way deck in links)
            {
                if (OnGround(deck)) continue;
                List<Vector2> line = Points(deck, positions);
                Box(line.ToArray(), out Vector2 min, out Vector2 max);
                grid.Query(min.X, min.Y, max.X, max.Y, near);
                bool over = false;
                foreach (int j in near)
                {
                    Way low = links[j];
                    if (!OnGround(low) || !Cross(line, Points(low, positions))) continue;
                    chosen.Add(low);
                    over = true;
                }

                if (!over) continue;
                foreach (long end in new[] { deck.Nodes[0], deck.Nodes[deck.Nodes.Count - 1] })
                {
                    foreach (Way on in waysAt[end])
                    {
                        if (on != deck && OnGround(on) && on.Profile.Rail == null && IsLink(on.Profile)) chosen.Add(on);
                    }
                }
            }

            if (chosen.Count == 0) return;

            // The carriageways near them stay where they are.
            var still = new List<(Way Way, Vector2[] Line, float Half)>();
            foreach (Way way in ways)
            {
                if (way.Nodes == null || way.Profile == null || way.Nodes.Count < 2 || !OnGround(way) || !OneWay(way.Profile, out _) || !AllPlaced(way, positions)) continue;
                still.Add((way, AsLaid(Points(way, positions).ToArray(), way.Profile.PlacementOffset), way.Profile.TotalWidth * 0.5f));
            }

            var order = new List<SlipBeside>();
            foreach (Way way in links)
            {
                if (!chosen.Contains(way)) continue;
                var link = new SlipBeside { Way = way, Half = way.Profile.TotalWidth * 0.5f };
                float sum = 0f;
                int count = 0;
                foreach (Vector2 p in Points(way, positions))
                {
                    float least = float.MaxValue;
                    foreach ((Way _, Vector2[] line, float half) in still) least = Math.Min(least, Vector2.Distance(p, NearestOnLine(p, line, (1, line.Length - 1), out _)));
                    if (least > 40f) continue;
                    sum += least;
                    count++;
                }

                if (count == 0) continue;   // no carriageway to keep clear of
                link.FromMain = sum / count;
                order.Add(link);
            }

            // The slip roads on the ground that are not moved: one that is moved keeps off them (#1238).
            var moving = new HashSet<Way>();
            foreach (SlipBeside link in order) moving.Add(link.Way);
            var stay = new List<(Way Way, Vector2[] Line, float Half, Vector2 Min, Vector2 Max)>();
            foreach (Way way in links)
            {
                if (moving.Contains(way) || !OnGround(way)) continue;
                Vector2[] line = AsLaid(Points(way, positions).ToArray(), way.Profile.PlacementOffset);
                Box(line, out Vector2 min, out Vector2 max);
                stay.Add((way, line, way.Profile.TotalWidth * 0.5f, min, max));
            }

            order.Sort((a, b) => a.FromMain != b.FromMain ? a.FromMain.CompareTo(b.FromMain) : a.Way.Id.CompareTo(b.Way.Id));
            foreach (SlipBeside link in order)
            {
                MoveOff(link, still, stay, waysAt, positions);
                still.Add((link.Way, AsLaid(Points(link.Way, positions).ToArray(), link.Way.Profile.PlacementOffset), link.Half));
            }
        }

        static bool OnGround(Way way) => way.Profile.Level == 0 && !way.Profile.Bridge && !way.Profile.Tunnel;

        static bool Cross(List<Vector2> a, List<Vector2> b)
        {
            for (int i = 1; i < a.Count; i++)
            {
                for (int j = 1; j < b.Count; j++)
                {
                    if (Crosses(a[i - 1], a[i], b[j - 1], b[j])) return true;
                }
            }

            return false;
        }

        /// <summary>Moves one slip road off the roads that stay, its joins left where they are.</summary>
        void MoveOff(SlipBeside link, List<(Way Way, Vector2[] Line, float Half)> still, List<(Way Way, Vector2[] Line, float Half, Vector2 Min, Vector2 Max)> stay,
            Dictionary<long, List<Way>> waysAt, Dictionary<long, Vector2> positions)
        {
            Way way = link.Way;
            List<Vector2> drawn = Points(way, positions);
            Vector2[] laid = AsLaid(drawn.ToArray(), way.Profile.PlacementOffset);

            // The slip roads that stay near enough for this one to be moved onto, those that move with it left out: they
            // share a node no carriageway holds in place.
            var beside = new List<(Vector2[] Line, float Half)>();
            Box(laid, out Vector2 low, out Vector2 high);
            foreach ((Way other, Vector2[] line, float half, Vector2 min, Vector2 max) in stay)
            {
                float reach = link.Half + half + ApartMost;
                if (min.X - reach > high.X || max.X + reach < low.X || min.Y - reach > high.Y || max.Y + reach < low.Y) continue;
                bool movesWith = false;
                foreach (long n in way.Nodes)
                {
                    List<Way> at = waysAt[n];
                    if (!at.Contains(other)) continue;
                    bool held = false;
                    foreach (Way there in at) held |= there.Profile.Rail != null || !IsLink(there.Profile);
                    movesWith |= !held;
                }

                if (!movesWith) beside.Add((line, half));
            }
            var run = new List<(long Node, int After, Vector2 At, float Along, Vector2 Push, float Most)>();
            float walked = 0f;
            for (int k = 0; k < laid.Length; k++)
            {
                if (k > 0)
                {
                    float length = Vector2.Distance(laid[k - 1], laid[k]);
                    int steps = (int)(length / ApartStep);
                    for (int s = 1; s < steps; s++)
                    {
                        float t = s / (float)steps;
                        Vector2 push = Off(Vector2.Lerp(laid[k - 1], laid[k], t), UnitOf(laid[k] - laid[k - 1]));
                        run.Add((0, k - 1, Vector2.Lerp(drawn[k - 1], drawn[k], t), walked + length * t, push, push.Length()));
                    }

                    walked += length;
                }

                // Where it meets a carriageway it stays; where it meets slip roads only, they move with it.
                bool fixedHere = false;
                foreach (Way other in waysAt[way.Nodes[k]]) fixedHere |= other != way && (other.Profile.Rail != null || !IsLink(other.Profile));
                Vector2 off = fixedHere ? Vector2.Zero : Off(laid[k], UnitOf(laid[Math.Min(k + 1, laid.Length - 1)] - laid[Math.Max(k - 1, 0)]));
                run.Add((way.Nodes[k], k, drawn[k], walked, off, off.Length()));
            }

            for (int x = 1; x < run.Count; x++) Ease(x, x - 1);
            for (int x = run.Count - 2; x >= 0; x--) Ease(x, x + 1);
            for (int x = run.Count - 1; x >= 0; x--)   // last first, so the places along the way still hold
            {
                (long node, int after, Vector2 at, float _, Vector2 push, float most) = run[x];
                if (most < 0.05f) continue;
                Vector2 to = at + push * (most / push.Length());
                LevelsPushedApart++;
                if (node != 0)
                {
                    positions[node] = to;
                    continue;
                }

                long id = m_NextApartNode--;
                way.Nodes.Insert(after + 1, id);
                positions[id] = to;
                waysAt[id] = new List<Way> { way };
            }

            void Ease(int x, int from)
            {
                (long node, int after, Vector2 at, float along, Vector2 push, float most) = run[x];
                run[x] = (node, after, at, along, push, Math.Min(most, run[from].Most + LevelsApartSlope * Math.Abs(along - run[from].Along)));
            }

            bool Forks(Way other, Vector2 p, float within)
            {
                foreach (long n in way.Nodes)
                {
                    if (waysAt[n].Contains(other) && Vector2.DistanceSquared(positions[n], p) < within * within) return true;
                }

                return false;
            }

            // As far as the road that needs the most; none at all between two that push opposite ways. Never onto a slip
            // road that stays on the far side: only as far as there is room, halved until it fits (as KeepApart does).
            Vector2 Off(Vector2 p, Vector2 along)
            {
                Vector2 push = Vector2.Zero;
                foreach ((Way other, Vector2[] line, float half) in still)
                {
                    float need = link.Half + half + LevelsApartGap;
                    Vector2 q = NearestOnLine(p, line, (1, line.Length - 1), out Vector2 direction);
                    float d = Vector2.Distance(p, q);
                    if (d >= need || d < TwinReach || need - d > ApartMost || Math.Abs(Vector2.Dot(along, direction)) < ApartCosine) continue;
                    if (Math.Abs(Vector2.Dot((p - q) / d, direction)) > 0.5f) continue;   // past its end, not beside it
                    if (!IsLink(other.Profile) && Forks(other, p, 2f * need)) continue;   // it leaves or joins that carriageway here: one surface
                    Vector2 off = (p - q) / d * (need - d);
                    if (Vector2.Dot(push, off) < 0f) return Vector2.Zero;
                    if (off.LengthSquared() > push.LengthSquared()) push = off;
                }

                if (push == Vector2.Zero || beside.Count == 0) return push;
                for (int halving = 0; halving < 4 && !Room(p + push); halving++) push *= 0.5f;
                return Room(p + push) ? push : Vector2.Zero;

                bool Room(Vector2 to)
                {
                    foreach ((Vector2[] line, float half) in beside)
                    {
                        float need = link.Half + half;   // at one height two roads may touch: nearer, they are drawn over each other
                        Vector2 q = NearestOnLine(p, line, (1, line.Length - 1), out Vector2 direction);
                        float now = Vector2.Distance(p, q);
                        if (now < 1e-3f || now >= need + ApartMost || Math.Abs(Vector2.Dot(along, direction)) < ApartCosine) continue;
                        if (Math.Abs(Vector2.Dot((p - q) / now, direction)) > 0.5f) continue;   // past its end, not beside it
                        float towards = Vector2.Dot(to - p, (q - p) / now);
                        if (towards <= 0f) continue;   // away from it
                        float then = Vector2.Distance(to, NearestOnLine(to, line, (1, line.Length - 1), out _));
                        if (towards >= now || then < need - 0.01f) return false;   // over its line, or onto the road
                    }

                    return true;
                }
            }
        }
    }
}
