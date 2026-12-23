using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Assets
{
    /// <summary>
    /// One end of a placed structure's deck that what is built up to it joins
    /// (issue #925): where it stands, at its own height, which way the deck runs
    /// out of it (<see cref="HeadingX"/>, <see cref="HeadingZ"/>: away from the
    /// structure, along the ground) and how steeply.
    /// </summary>
    public readonly struct DeckEnd
    {
        /// <summary>Which of the asset's decks (its index in <see cref="AssetDefinition.Decks"/>).</summary>
        public readonly int Deck;

        /// <summary>The deck line's start (else its end).</summary>
        public readonly bool AtStart;

        public readonly DeckNetwork Network;

        /// <summary>World position: on the running surface, at the deck's height.</summary>
        public readonly double X, Y, Z;

        /// <summary>Unit direction across the ground, out of the deck: the way an approach carries on.</summary>
        public readonly double HeadingX, HeadingZ;

        /// <summary>Rise per metre across the ground, going out of the deck.</summary>
        public readonly double Grade;

        public DeckEnd(int deck, bool atStart, DeckNetwork network, double x, double y, double z, double headingX, double headingZ, double grade)
        {
            Deck = deck;
            AtStart = atStart;
            Network = network;
            X = x;
            Y = y;
            Z = z;
            HeadingX = headingX;
            HeadingZ = headingZ;
            Grade = grade;
        }
    }

    /// <summary>
    /// Where the road, rail and path tools and the map import join a placed
    /// structure's decks (issue #925): the ends of its decks, picked within a
    /// radius at their own height; the curve that carries an approach on at the
    /// deck's heading; and a real map's approach road fitted to them. Free of
    /// Unity, so it is tested in plain .NET; the road editor and the tools use it.
    /// </summary>
    public static class DeckEnds
    {
        /// <summary>How far across the ground from a deck end the road tool's cursor snaps to it, metres.</summary>
        public const double SnapRadius = 16.0;

        /// <summary>How near on the screen a deck end standing high above the cursor's ground point still snaps, pixels.</summary>
        public const double ScreenRadius = 28.0;

        /// <summary>
        /// How far across the ground, and up or down, a node may stand from a deck's end
        /// and still be joined when the structure is placed or moved: the road
        /// editor's snap radius and <c>RoadNetworkEditor.LandmarkDeckJoinHeight</c>.
        /// </summary>
        public const double JoinRadius = 8.0, JoinHeight = 2.0;

        /// <summary>How far from a deck end a real map's approach road may end and still be joined to it, metres.</summary>
        public const double ImportRadius = 30.0;

        /// <summary>How far to either side of a deck's line a real map's street still runs along it, beyond the deck's half width, metres.</summary>
        public const double ImportReach = 6.0;

        /// <summary>The most a real map's street may turn from a deck's line and still run along it, degrees.</summary>
        public const double AlongDegrees = 30.0;

        /// <summary>
        /// The joining ends of an asset's road, rail and path decks, placed as
        /// <see cref="StructureDeck.Place"/> places them; with <paramref name="ground"/>,
        /// an end under the ground cut back to where it comes out of it, as the
        /// game builds it (<see cref="StructureDeck.TrimToGround"/>). Utility and
        /// monorail decks have none.
        /// </summary>
        public static List<DeckEnd> Of(AssetDefinition asset, double x, double z, double yawDegrees, double baseY, Func<double, double, double> ground = null)
        {
            var ends = new List<DeckEnd>();
            if (asset == null || asset.Decks == null) return ends;
            for (int d = 0; d < asset.Decks.Count && d < StructureDeck.MaxDecks; d++)
            {
                StructureDeck deck = asset.Decks[d];
                if (deck.Network == DeckNetwork.Utility || deck.Network == DeckNetwork.Monorail) continue;
                List<(double X, double Y, double Z)> points = deck.Place(x, z, yawDegrees, baseY);
                if (ground != null) points = StructureDeck.TrimToGround(points, ground, deck.JoinStart, deck.JoinEnd);
                if (points == null || points.Count < 2) continue;
                var pieces = StructureDeck.Pieces(points);
                if (pieces.Count == 0) continue;
                if (deck.JoinStart)
                {
                    var first = pieces[0];
                    ends.Add(Make(d, true, deck.Network, first.A, first.B, points[1]));
                }

                if (deck.JoinEnd)
                {
                    var last = pieces[pieces.Count - 1];
                    ends.Add(Make(d, false, deck.Network, last.D, last.C, points[points.Count - 2]));
                }
            }

            return ends;
        }

        /// <summary>The end at <paramref name="at"/>, heading away from its handle (or, when that is on it, from the next point in).</summary>
        static DeckEnd Make(int deck, bool atStart, DeckNetwork network, (double X, double Y, double Z) at, (double X, double Y, double Z) handle,
            (double X, double Y, double Z) inward)
        {
            double hx = at.X - handle.X, hy = at.Y - handle.Y, hz = at.Z - handle.Z;
            if (hx * hx + hz * hz < 1e-12)
            {
                hx = at.X - inward.X;
                hy = at.Y - inward.Y;
                hz = at.Z - inward.Z;
            }

            double run = Math.Sqrt(hx * hx + hz * hz);
            if (run < 1e-9) return new DeckEnd(deck, atStart, network, at.X, at.Y, at.Z, 0, 1, 0);
            return new DeckEnd(deck, atStart, network, at.X, at.Y, at.Z, hx / run, hz / run, hy / run);
        }

        /// <summary>
        /// Which deck end the cursor picks, or -1: of the ends whose distance on the
        /// screen is given and within <paramref name="screenRadius"/> (a deck end high
        /// over the ground lies on the screen far from the ground point under it), the
        /// nearest there; else the nearest within <paramref name="radius"/> across the
        /// ground of the cursor's ground point (x, z). Ties go to the first listed, so
        /// every machine picks the same.
        /// </summary>
        public static int Pick(IReadOnlyList<DeckEnd> ends, double x, double z, double radius, IReadOnlyList<double> screenDistances = null,
            double screenRadius = ScreenRadius)
        {
            if (ends == null) return -1;
            int best = -1;
            if (screenDistances != null)
            {
                double bestScreen = screenRadius;
                for (int i = 0; i < ends.Count && i < screenDistances.Count; i++)
                {
                    double s = screenDistances[i];
                    if (double.IsNaN(s) || s > screenRadius) continue;
                    if (best < 0 || s < bestScreen)
                    {
                        best = i;
                        bestScreen = s;
                    }
                }

                if (best >= 0) return best;
            }

            double bestSq = radius * radius;
            for (int i = 0; i < ends.Count; i++)
            {
                double dx = ends[i].X - x, dz = ends[i].Z - z, d = dx * dx + dz * dz;
                if (d > radius * radius) continue;
                if (best < 0 || d < bestSq)
                {
                    best = i;
                    bestSq = d;
                }
            }

            return best;
        }

        /// <summary>
        /// Whether a node at (x, y, z) joins the deck end: within <paramref name="radius"/>
        /// across the ground and <paramref name="height"/> up or down (as a structure placed
        /// or moved joins what is built up to its ends).
        /// </summary>
        public static bool Joins(in DeckEnd end, double x, double y, double z, double radius = JoinRadius, double height = JoinHeight)
        {
            double dx = end.X - x, dz = end.Z - z;
            return dx * dx + dz * dz <= radius * radius && Math.Abs(end.Y - y) <= height;
        }

        /// <summary>
        /// Whether a deck end at <paramref name="height"/> lies under the ground at
        /// <paramref name="ground"/>, deeper than <see cref="JoinHeight"/>: what is
        /// built up to it comes out of a tunnel there (a deck in the air is
        /// <c>ViaductRamps.Aloft</c>).
        /// </summary>
        public static bool Buried(double height, double ground) => height < ground - JoinHeight;

        /// <summary>
        /// Whether a road, railway or path drawn to keep out of the ground (following
        /// it, graded, or elevated where high) must tunnel where deep instead, because
        /// one of its ends joins a deck end under the ground (<see cref="Buried"/>): it
        /// comes out of a tunnel at the deck's height, as one built on from there does.
        /// </summary>
        public static bool MustTunnel(bool tunnels, bool startBuried, bool endBuried) => !tunnels && (startBuried || endBuried);

        /// <summary>
        /// The two inner control points of a cubic Bézier from a to d (across the
        /// ground) that leaves a along <paramref name="aHeading"/> and arrives at d
        /// running against <paramref name="dHeading"/>, when each is given: a deck
        /// end's heading out of its deck, so the approach carries the deck straight
        /// on. Without a heading, a third of the way along the chord, as a straight line.
        /// </summary>
        public static ((double X, double Z) B, (double X, double Z) C) Handles((double X, double Z) a, (double X, double Z)? aHeading,
            (double X, double Z) d, (double X, double Z)? dHeading)
        {
            double cx = d.X - a.X, cz = d.Z - a.Z;
            double third = Math.Sqrt(cx * cx + cz * cz) / 3.0;
            (double X, double Z) b = aHeading.HasValue
                ? (a.X + aHeading.Value.X * third, a.Z + aHeading.Value.Z * third)
                : (a.X + cx / 3.0, a.Z + cz / 3.0);
            (double X, double Z) c = dHeading.HasValue
                ? (d.X + dHeading.Value.X * third, d.Z + dHeading.Value.Z * third)
                : (d.X - cx / 3.0, d.Z - cz / 3.0);
            return (b, c);
        }

        /// <summary>A deck's placed line, for <see cref="FitApproach"/>: its network, its points and how far to either side a street runs along it.</summary>
        public sealed class Line
        {
            public DeckNetwork Network;
            public List<(double X, double Y, double Z)> Points = new List<(double X, double Y, double Z)>();
            public double Reach = ImportReach;
        }

        /// <summary>What <see cref="FitApproach"/> made of a real map's street.</summary>
        public sealed class Fit
        {
            /// <summary>The street's line, its ends joined to the decks; null when a deck carries all of it (the deck is the street).</summary>
            public List<(double X, double Z)> Points;

            /// <summary>The deck end (index in the ends given) its start and its end join, or -1.</summary>
            public int StartEnd = -1, EndEnd = -1;

            /// <summary>Whether anything was changed: a part along a deck cut off, or an end moved onto a deck end.</summary>
            public bool Changed;

            /// <summary>Whether a part of it a deck carries was cut off (the rest kept).</summary>
            public bool Cut;

            /// <summary>
            /// Where the street leaves a deck from its side, away from the deck's ends (issue #1238): the place on the
            /// deck's line, at the deck's height, that its start or its end is joined to (the first or last of
            /// <see cref="Points"/>); null where it does not.
            /// </summary>
            public (double X, double Y, double Z)? StartOn, EndOn;

            /// <summary>The deck (index in the decks given) that <see cref="StartOn"/> and <see cref="EndOn"/> lie on, or -1.</summary>
            public int StartOnDeck = -1, EndOnDeck = -1;

            /// <summary>What was done to the street: left out, cut at a deck, joined to a deck's end, or nothing.</summary>
            public ImportChange Change =>
                !Changed ? ImportChange.None
                : Points == null ? ImportChange.Dropped
                : Cut ? ImportChange.Cut
                : StartEnd >= 0 || EndEnd >= 0 ? ImportChange.Joined
                : ImportChange.None;
        }

        /// <summary>What <see cref="FitApproach"/> did to a real map's street, for the import's count.</summary>
        public enum ImportChange
        {
            None,

            /// <summary>Left out: a deck carries all of it.</summary>
            Dropped,

            /// <summary>The part a deck carries cut off, the rest joined to the deck's end.</summary>
            Cut,

            /// <summary>An end moved onto a deck's end.</summary>
            Joined,
        }

        /// <summary>
        /// A real map's street of a network (issue #925) fitted to the placed decks
        /// of that network, as the tools join an approach: the part of it a deck
        /// carries (running along the deck's line, within its reach, turning at most
        /// <see cref="AlongDegrees"/> from it, at the deck's level: a street on the
        /// ground passes under a high deck) is cut off, the deck end there taking
        /// its place; and an end within <paramref name="joinRadius"/> of a deck end is
        /// moved onto it. Points is null when a deck carries the whole street.
        /// <paramref name="elevated"/>: the street is a bridge, a viaduct or lifted;
        /// <paramref name="ground"/> gives the ground's height (null for 0);
        /// <paramref name="joinStart"/>, <paramref name="joinEnd"/>: whether an end no deck
        /// carries is joined to one near it (<c>OsmDeckJoins</c> says which).
        /// <paramref name="sideJoins"/> (issue #1238): a street whose cut-off part ran onto no
        /// deck end (none in reach, or one more than <paramref name="joinRadius"/> behind what is
        /// kept, which it would double back from) and that leaves the deck's line more than
        /// <paramref name="joinRadius"/> from every deck end is joined to the deck there, from its
        /// side (<see cref="Fit.StartOn"/>, <see cref="Fit.EndOn"/>): a slip road on a long bridge.
        /// </summary>
        public static Fit FitApproach(IReadOnlyList<(double X, double Z)> points, DeckNetwork network, bool elevated, IReadOnlyList<Line> decks,
            IReadOnlyList<DeckEnd> ends, double joinRadius = ImportRadius, Func<double, double, double> ground = null,
            bool joinStart = true, bool joinEnd = true, bool sideJoins = false)
        {
            var fit = new Fit();
            if (points == null || points.Count < 2)
            {
                fit.Points = points == null ? null : new List<(double X, double Z)>(points);
                return fit;
            }

            int n = points.Count;
            var carried = new bool[n];
            bool all = true;
            for (int i = 0; i < n; i++)
            {
                (double X, double Z) p = points[i];
                (double X, double Z) towards = i + 1 < n ? points[i + 1] : points[i - 1];
                carried[i] = Carried(p, towards, network, elevated, decks, ground);
                all &= carried[i];
            }

            if (all)
            {
                fit.Changed = true;
                return fit;
            }

            int lead = 0;
            while (lead < n && carried[lead]) lead++;
            int tail = 0;
            while (tail < n && carried[n - 1 - tail]) tail++;
            var kept = new List<(double X, double Z)>();
            for (int i = lead; i < n - tail; i++) kept.Add(points[i]);
            fit.Changed = fit.Cut = lead > 0 || tail > 0;

            // The start: the deck end the cut-off part ran onto, or a deck end the street ends near.
            double startReach = lead > 0 ? joinRadius + Distance(points[lead - 1], points[lead]) : joinRadius;
            fit.StartEnd = joinStart || lead > 0 ? Nearest(ends, network, kept[0], startReach, -1) : -1;

            // A slip road on the deck, far from its ends: joined where it leaves the deck's line, not doubled back from an end (#1238).
            if (sideJoins && lead > 0 && (fit.StartEnd < 0 || Behind(ends[fit.StartEnd], kept[0]) > joinRadius)
                && Side(points[lead - 1], network, decks, ends, joinRadius, out (double X, double Y, double Z) startOn, out int startDeck))
            {
                fit.StartEnd = -1;
                fit.StartOn = startOn;
                fit.StartOnDeck = startDeck;
            }

            double endReach = tail > 0 ? joinRadius + Distance(points[n - tail], points[n - 1 - tail]) : joinRadius;
            fit.EndEnd = joinEnd || tail > 0 ? Nearest(ends, network, kept[kept.Count - 1], endReach, fit.StartEnd) : -1;
            if (sideJoins && tail > 0 && (fit.EndEnd < 0 || Behind(ends[fit.EndEnd], kept[kept.Count - 1]) > joinRadius)
                && Side(points[n - tail], network, decks, ends, joinRadius, out (double X, double Y, double Z) endOn, out int endDeck))
            {
                fit.EndEnd = -1;
                fit.EndOn = endOn;
                fit.EndOnDeck = endDeck;
            }

            if (fit.StartEnd >= 0)
            {
                Place(kept, ends[fit.StartEnd], atFront: true, replace: lead == 0);
                fit.Changed = true;
            }
            else if (fit.StartOn.HasValue)
            {
                Place(kept, (fit.StartOn.Value.X, fit.StartOn.Value.Z), atFront: true, replace: false);
            }

            if (fit.EndEnd >= 0)
            {
                Place(kept, ends[fit.EndEnd], atFront: false, replace: tail == 0);
                fit.Changed = true;
            }
            else if (fit.EndOn.HasValue)
            {
                Place(kept, (fit.EndOn.Value.X, fit.EndOn.Value.Z), atFront: false, replace: false);
            }

            if (kept.Count < 2 || Length(kept) < StructureDeck.MinPointSpacing)
            {
                fit.Points = null;
                fit.Cut = false;
                fit.StartEnd = fit.EndEnd = -1;
                fit.StartOn = fit.EndOn = null;
                fit.StartOnDeck = fit.EndOnDeck = -1;
                return fit;
            }

            fit.Points = kept;
            return fit;
        }

        /// <summary>Puts the deck end at the front or back of the line.</summary>
        static void Place(List<(double X, double Z)> line, in DeckEnd end, bool atFront, bool replace) => Place(line, (end.X, end.Z), atFront, replace);

        /// <summary>Puts a place at the front or back of the line: in place of that end point, or before it (dropping a point closer than a metre to it).</summary>
        static void Place(List<(double X, double Z)> line, (double X, double Z) at, bool atFront, bool replace)
        {
            int i = atFront ? 0 : line.Count - 1;
            if (replace || Distance(line[i], at) < StructureDeck.MinPointSpacing)
            {
                line[i] = at;
            }
            else if (atFront)
            {
                line.Insert(0, at);
            }
            else
            {
                line.Add(at);
            }
        }

        /// <summary>How far behind a deck end a place lies: against the end's heading, into the deck's length, metres (negative ahead of it).</summary>
        static double Behind(in DeckEnd end, (double X, double Z) p) => -((p.X - end.X) * end.HeadingX + (p.Z - end.Z) * end.HeadingZ);

        /// <summary>
        /// Where a street leaves a deck from its side (issue #1238): the place on the nearest deck line of the network that
        /// has <paramref name="p"/>, the last of the street's points a deck carries, within its reach; at the deck's height.
        /// Not within <paramref name="joinRadius"/> of a deck end of the network: there the street joins the end.
        /// </summary>
        static bool Side((double X, double Z) p, DeckNetwork network, IReadOnlyList<Line> decks, IReadOnlyList<DeckEnd> ends, double joinRadius,
            out (double X, double Y, double Z) on, out int deck)
        {
            on = default;
            deck = -1;
            if (decks == null) return false;
            double best = double.MaxValue;
            for (int d = 0; d < decks.Count; d++)
            {
                Line line = decks[d];
                if (line == null || line.Network != network || line.Points == null) continue;
                if (!Foot(line.Points, p.X, p.Z, line.Reach, out (double X, double Y, double Z) foot, out double distanceSq) || distanceSq >= best) continue;
                best = distanceSq;
                on = foot;
                deck = d;
            }

            if (deck < 0) return false;
            if (ends != null)
            {
                for (int i = 0; i < ends.Count; i++)
                {
                    if (ends[i].Network != network) continue;
                    double dx = ends[i].X - on.X, dz = ends[i].Z - on.Z;
                    if (dx * dx + dz * dz <= joinRadius * joinRadius)
                    {
                        deck = -1;
                        return false;
                    }
                }
            }

            return true;
        }

        /// <summary>The point of the line nearest (x, z) across the ground, when within <paramref name="reach"/>, and its distance squared.</summary>
        static bool Foot(IReadOnlyList<(double X, double Y, double Z)> line, double x, double z, double reach, out (double X, double Y, double Z) foot,
            out double distanceSq)
        {
            foot = default;
            distanceSq = reach * reach;
            bool found = false;
            for (int i = 1; i < line.Count; i++)
            {
                (double ax, double ay, double az) = line[i - 1];
                (double bx, double by, double bz) = line[i];
                double ux = bx - ax, uz = bz - az, lengthSq = ux * ux + uz * uz;
                if (lengthSq <= 0) continue;
                double f = Math.Max(0, Math.Min(1, ((x - ax) * ux + (z - az) * uz) / lengthSq));
                double ex = ax + ux * f - x, ez = az + uz * f - z, d = ex * ex + ez * ez;
                if (d > distanceSq) continue;
                distanceSq = d;
                foot = (ax + ux * f, ay + (by - ay) * f, az + uz * f);
                found = true;
            }

            return found;
        }

        /// <summary>The nearest end of the network within <paramref name="reach"/> of p, other than <paramref name="not"/>; -1 for none.</summary>
        static int Nearest(IReadOnlyList<DeckEnd> ends, DeckNetwork network, (double X, double Z) p, double reach, int not)
        {
            int best = -1;
            double bestSq = reach * reach;
            if (ends == null) return best;
            for (int i = 0; i < ends.Count; i++)
            {
                if (i == not || ends[i].Network != network) continue;
                double dx = ends[i].X - p.X, dz = ends[i].Z - p.Z, d = dx * dx + dz * dz;
                if (d <= bestSq && (best < 0 || d < bestSq))
                {
                    best = i;
                    bestSq = d;
                }
            }

            return best;
        }

        /// <summary>Whether a deck of the network carries the point: along its line, within reach, heading its way, at its level.</summary>
        static bool Carried((double X, double Z) p, (double X, double Z) towards, DeckNetwork network, bool elevated, IReadOnlyList<Line> decks,
            Func<double, double, double> ground)
        {
            if (decks == null) return false;
            double sx = towards.X - p.X, sz = towards.Z - p.Z, sl = Math.Sqrt(sx * sx + sz * sz);
            double cosLimit = Math.Cos(AlongDegrees * Math.PI / 180.0);
            foreach (Line deck in decks)
            {
                if (deck == null || deck.Network != network || deck.Points == null) continue;
                if (!Along(deck.Points, p.X, p.Z, deck.Reach, out double y, out double dx, out double dz)) continue;
                if (sl > 1e-6 && Math.Abs((sx * dx + sz * dz) / sl) < cosLimit) continue;
                double g = ground != null ? ground(p.X, p.Z) : 0.0;
                if (!elevated && y - g > JoinHeight + 3.0) continue; // a street on the ground passes under a high deck
                return true;
            }

            return false;
        }

        /// <summary>
        /// Whether (x, z) lies within <paramref name="reach"/> of the line across the ground,
        /// and there the line's height and its unit direction.
        /// </summary>
        static bool Along(IReadOnlyList<(double X, double Y, double Z)> line, double x, double z, double reach, out double y, out double dx, out double dz)
        {
            y = 0;
            dx = 0;
            dz = 1;
            double best = reach * reach;
            bool found = false;
            for (int i = 1; i < line.Count; i++)
            {
                (double ax, double ay, double az) = line[i - 1];
                (double bx, double by, double bz) = line[i];
                double ux = bx - ax, uz = bz - az, lengthSq = ux * ux + uz * uz;
                if (lengthSq <= 0) continue;
                double f = Math.Max(0, Math.Min(1, ((x - ax) * ux + (z - az) * uz) / lengthSq));
                double ex = ax + ux * f - x, ez = az + uz * f - z, d = ex * ex + ez * ez;
                if (d > best) continue;
                best = d;
                y = ay + (by - ay) * f;
                double l = Math.Sqrt(lengthSq);
                dx = ux / l;
                dz = uz / l;
                found = true;
            }

            return found;
        }

        static double Distance((double X, double Z) a, (double X, double Z) b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Z - b.Z) * (a.Z - b.Z));

        static double Length(List<(double X, double Z)> line)
        {
            double length = 0;
            for (int i = 1; i < line.Count; i++) length += Distance(line[i - 1], line[i]);
            return length;
        }
    }

    /// <summary>
    /// The ways of a real map the street import changed for the landmarks' decks
    /// (issue #925), counted once each over all its batches: left out because a
    /// deck carries them, cut at a deck, or joined to a deck's end. A way counts
    /// once, as the most it had done to it (left out, then cut, then joined).
    /// </summary>
    public sealed class DeckImportTally
    {
        readonly HashSet<long> m_Dropped = new HashSet<long>();
        readonly HashSet<long> m_Cut = new HashSet<long>();
        readonly HashSet<long> m_Joined = new HashSet<long>();

        /// <summary>Notes what was done to a piece of the way.</summary>
        public void Note(long wayId, DeckEnds.ImportChange change)
        {
            switch (change)
            {
                case DeckEnds.ImportChange.Dropped:
                    m_Dropped.Add(wayId);
                    break;
                case DeckEnds.ImportChange.Cut:
                    m_Cut.Add(wayId);
                    break;
                case DeckEnds.ImportChange.Joined:
                    m_Joined.Add(wayId);
                    break;
            }
        }

        /// <summary>Adds a batch's ways.</summary>
        public void Add(IEnumerable<long> dropped, IEnumerable<long> cut, IEnumerable<long> joined)
        {
            if (dropped != null) m_Dropped.UnionWith(dropped);
            if (cut != null) m_Cut.UnionWith(cut);
            if (joined != null) m_Joined.UnionWith(joined);
        }

        /// <summary>Ways left out: a deck carries them.</summary>
        public int Dropped => m_Dropped.Count;

        /// <summary>Ways cut where a deck takes over (none of them left out).</summary>
        public int Cut
        {
            get
            {
                int n = 0;
                foreach (long way in m_Cut)
                {
                    if (!m_Dropped.Contains(way)) n++;
                }

                return n;
            }
        }

        /// <summary>Ways joined to a deck's end (none of them left out or cut).</summary>
        public int Joined
        {
            get
            {
                int n = 0;
                foreach (long way in m_Joined)
                {
                    if (!m_Dropped.Contains(way) && !m_Cut.Contains(way)) n++;
                }

                return n;
            }
        }

        /// <summary>Whether any way was changed for a deck.</summary>
        public bool Any => m_Dropped.Count + m_Cut.Count + m_Joined.Count > 0;

        public IReadOnlyCollection<long> DroppedWays => m_Dropped;
        public IReadOnlyCollection<long> CutWays => m_Cut;
        public IReadOnlyCollection<long> JoinedWays => m_Joined;
    }
}
