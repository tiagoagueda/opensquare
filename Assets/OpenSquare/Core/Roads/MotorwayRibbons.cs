using System;
using System.Collections.Generic;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using Unity.Mathematics;

namespace OpenSquare.Core.Roads
{
    /// <summary>
    /// How imported motorways and trunk roads are laid for drawing, so that every piece meets the next (#1250, #1251):
    /// each one-way piece is a ribbon (its own centre line and the line across it at each point), and the ribbons are moved a
    /// little where roads fork and where the lanes change.
    /// <list type="bullet">
    /// <item><b>In line</b> (two pieces end to end): both narrow or widen to the strips they have in common
    /// (<see cref="LaneTaper.Meet"/>) and end on one line across the road, so their edges are the same points.</item>
    /// <item><b>Forks</b> (<see cref="MotorwayForks"/>): the carriageway runs through the node, its edge away from the slip
    /// road in line. A run of pieces through its nodes is laid as one smooth line (<see cref="LayCarriageways"/>). The slip road
    /// follows its own line: where that line still lies over the carriageway only what sticks out beyond the carriageway's
    /// edge is drawn, so the slip road grows out of the edge as it does on the map, however many pieces that takes. Where the
    /// single carriageway has lanes of the slip road's already, it keeps beside the carriageway in full until its line leaves.</item>
    /// </list>
    /// <para>Nodes that keep their plates metres apart are gathered into one surface (<see cref="Crossroads"/>).</para>
    /// Only the drawing changes. Nothing assumes a side of the road. Plain maths, no Unity, no order but the input's.
    /// </summary>
    public sealed partial class MotorwayRibbons
    {
        /// <summary>One piece of imported motorway or trunk road, one-way (a slip road too) or two-way (<see cref="TwoWay"/>).</summary>
        public sealed class Piece
        {
            public int Start, End;
            public Bezier3 Curve;
            public float Length;

            /// <summary>Its cross-section looking from Start to End.</summary>
            public CrossSection Section;

            /// <summary>Lanes both ways: drawn as it is but where one-way roads run into it. Set by <see cref="Solve"/>.</summary>
            public bool TwoWay;

            /// <summary>On a deck or in a tunnel, so never part of a <see cref="Crossroads"/>.</summary>
            public bool OffGround;

            /// <summary>On a deck.</summary>
            public bool Deck;

            /// <summary>A landmark's deck (<see cref="IsTwoWayDeck"/>): its model is the road, so it is neither laid nor drawn here; the roads at its ends are led to it.</summary>
            public bool Fixed;

            /// <summary>How far from each end the junction's plate reaches, metres; looked at only where the plate stays.</summary>
            public float StartTrim, EndTrim;
        }

        /// <summary>Where the pieces meet.</summary>
        public struct Node
        {
            public float3 Position;

            /// <summary>Roads meeting here that are not among <see cref="Pieces"/> (a side street, a two-way road): the node keeps its plate and nothing moves there.</summary>
            public int Others;
        }

        public readonly List<Piece> Pieces = new List<Piece>();
        public readonly List<Node> Nodes = new List<Node>();
        public TrafficSide Side = TrafficSide.Right;

        /// <summary>Points along a ribbon are this far apart at most, metres.</summary>
        public const float Step = 2f;

        /// <summary>Two arms are in line, and a fork's carriageway goes on, within this many degrees of straight on.</summary>
        public const float StraightDegrees = 35f;

        /// <summary>The carriageway may turn off this many degrees at a fork where the slip road goes straight on (a ring road and its exit, #1238).</summary>
        const float TurningMainDegrees = 60f;

        /// <summary>The slip road leaves at less than this many degrees; a sharper one keeps its plate. One of a single lane may turn off more sharply.</summary>
        public const float MaxLinkDegrees = 50f, MaxSingleLinkDegrees = 75f;

        /// <summary>The gore is paved and painted until it is this wide, metres.</summary>
        public const float NoseWidth = 2f;

        /// <summary>A slip road's push fades over this many metres along for each metre across, between <see cref="FadeLeast"/> and <see cref="FadeMost"/>.</summary>
        public const float FadeRatio = 25f, FadeLeast = 30f, FadeMost = 80f;

        /// <summary>A slip road is followed this far for the place where it parts from the carriageway, metres.</summary>
        public const float LinkReach = 400f;

        /// <summary>The slip road's surface laps this far over the carriageway's edge, metres, over its edge line.</summary>
        public const float Lap = 0.1f;

        /// <summary>Roads this far apart in height are not side by side, metres.</summary>
        const float SameLevel = 2.5f;

        /// <summary>An edge other surfaces are cut at: points along it; the side that is kept is to its right looking along it, times <see cref="Sign"/>.</summary>
        public sealed class Cut
        {
            public float2[] Points;
            public float Sign;

            /// <summary>Whether what lies before the first point is cut too (beyond the last it never is).</summary>
            public bool Before;

            /// <summary>How far on the kept side of the edge a point is, metres; negative where it is cut.</summary>
            public float Beyond(float2 p)
            {
                int best = -1, first = -1, last = -1;
                float bestD = float.MaxValue, along = 0f, across = 0f, length = 0f;
                for (int i = 0; i + 1 < Points.Length; i++)
                {
                    float2 d = Points[i + 1] - Points[i];
                    float l = math.length(d);
                    if (l < 1e-4f) continue;
                    if (first < 0) first = i;
                    last = i;
                    d /= l;
                    float2 r = p - Points[i];
                    float a = math.dot(r, d), c = math.dot(r, new float2(d.y, -d.x));
                    float off = math.max(0f, math.max(-a, a - l)), distance = off * off + c * c;
                    if (distance >= bestD) continue;
                    bestD = distance;
                    best = i;
                    along = a;
                    across = c;
                    length = l;
                }

                if (best < 0) return 1f;
                if (best == last && along > length) return 1f;
                if (best == first && along < 0f) return Before ? along : 1f;
                return across * Sign;
            }
        }

        /// <summary>A stretch of a slip road laid in its carriageway's surface instead of its own: as far as it lies over that carriageway's shoulder.</summary>
        public struct Patch
        {
            public Surface Own, As;

            /// <summary>The stretch, in points of the piece and parts of the way between them, from its Start (<see cref="Ribbon.PointOf"/>).</summary>
            public float From, To;
        }

        /// <summary>How one piece is drawn.</summary>
        public sealed class Ribbon
        {
            /// <summary>The piece's own points and lines across (to its right, looking from Start to End), and where they are laid.</summary>
            public float2[] From, FromRight, To, ToRight;

            /// <summary>Whether any point is laid elsewhere than it is.</summary>
            public bool Moved;

            /// <summary>The strips beyond the outermost driving lane on one side (past offset <see cref="BandAt"/>, to the side of <see cref="BandSign"/>) are this many times as wide at each point; null for none.</summary>
            public float[] Band;
            public float BandAt, BandSign;

            /// <summary>The whole surface is cut at the first, the raised strips (pavements, verges) at the second.</summary>
            public readonly List<Cut> Cuts = new List<Cut>(), RaisedCuts = new List<Cut>();

            /// <summary>Stretches laid in another road's surface (<see cref="Patch"/>).</summary>
            public readonly List<Patch> Patches = new List<Patch>();

            /// <summary>How far the surface is raised so that the right road lies on top, metres; negative to leave it to the road's rank.</summary>
            public float Lift = -1f;

            /// <summary>The lanes' tapers at each end (null for none) and their lengths.</summary>
            public LaneTaper StartTaper, EndTaper;
            public float StartTaperLength, EndTaperLength;

            /// <summary>Its Start and End are joined to the next piece with no plate: it is drawn right up to them.</summary>
            public bool StartOpen, EndOpen;

            /// <summary>Changes with anything above, so the mesh is made again only when it must be.</summary>
            public int Stamp;

            /// <summary>The stretch the last point was found on: the next one is mostly near it.</summary>
            int m_Near;

            /// <summary>
            /// Where a point of the piece's mesh is laid, on the ground plane: it keeps its offset on the line across the piece that
            /// goes through it, so a point of the end's line across lands on the laid end's exactly and two pieces leave no crack.
            /// </summary>
            public float2 Lay(float2 p)
            {
                if (!Moved && Band == null) return p;
                Find(p, out int best, out float u);
                float2 right = math.normalizesafe(math.lerp(FromRight[best], FromRight[best + 1], u));
                float2 rest = p - math.lerp(From[best], From[best + 1], u);
                float across = math.dot(rest, right);
                float2 along = rest - right * across;
                if (Band != null)
                {
                    float past = (across - BandAt) * BandSign;
                    if (past > 0f) across += BandSign * past * (math.lerp(Band[best], Band[best + 1], u) - 1f);
                }

                return math.lerp(To[best], To[best + 1], u) + math.normalizesafe(math.lerp(ToRight[best], ToRight[best + 1], u)) * across + along;
            }

            /// <summary>Which line across the piece goes through a place of its mesh, before it is laid: the point and the part of the way to the next.</summary>
            public float PointOf(float2 p)
            {
                Find(p, out int best, out float u);
                return best + u;
            }

            void Find(float2 p, out int best, out float u)
            {
                best = -1;
                u = 0f;
                for (int i = math.max(0, m_Near - 2); best < 0 && i <= m_Near + 2 && i + 1 < From.Length; i++)
                {
                    if (Through(i, p, out float k) && math.distancesq(p, math.lerp(From[i], From[i + 1], k)) < 400f)
                    {
                        best = i;
                        u = k;
                    }
                }

                if (best < 0)
                {
                    float bestD = float.MaxValue;
                    for (int i = 0; i + 1 < From.Length; i++)
                    {
                        if (!Through(i, p, out float k)) continue;
                        float distance = math.distancesq(p, math.lerp(From[i], From[i + 1], k));
                        if (distance >= bestD) continue;
                        bestD = distance;
                        best = i;
                        u = k;
                    }

                    // Beyond either end.
                    int last = From.Length - 1;
                    if (math.distancesq(p, From[0]) < bestD && Before(0, p) < 0f)
                    {
                        bestD = math.distancesq(p, From[0]);
                        best = 0;
                        u = 0f;
                    }

                    if (best < 0 || math.distancesq(p, From[last]) < bestD && Before(last, p) > 0f)
                    {
                        best = last - 1;
                        u = 1f;
                    }

                    m_Near = best;
                }
            }

            /// <summary>How far past the line across at point <paramref name="i"/> a place is, metres along the piece.</summary>
            float Before(int i, float2 p) => math.dot(p - From[i], new float2(-FromRight[i].y, FromRight[i].x));

            /// <summary>Whether a place lies between the lines across at point <paramref name="i"/> and the next, and how far between.</summary>
            bool Through(int i, float2 p, out float u)
            {
                float a = Before(i, p), b = Before(i + 1, p);
                u = 0f;
                if (a < 0f || b > 0f) return false;
                u = a - b > 1e-9f ? a / (a - b) : 0f;
                for (int pass = 0; pass < 2; pass++)
                {
                    // The line across turns between the two points: onto the one that goes through the place.
                    float2 right = math.lerp(FromRight[i], FromRight[i + 1], u), d = From[i + 1] - From[i];
                    float off = math.dot(p - math.lerp(From[i], From[i + 1], u), new float2(-right.y, right.x));
                    float2 turn = FromRight[i + 1] - FromRight[i];
                    float slope = -math.dot(d, new float2(-right.y, right.x)) + math.dot(p - math.lerp(From[i], From[i + 1], u), new float2(-turn.y, turn.x));
                    if (math.abs(slope) < 1e-6f) break;
                    u = math.clamp(u - off / slope, 0f, 1f);
                }

                return true;
            }
        }

        /// <summary>One cross-section of a fork, from the node out along the carriageway beside the slip road.</summary>
        public struct Station
        {
            /// <summary>The carriageway's edge line on the slip road's side, as laid, with its height.</summary>
            public float3 Edge;

            /// <summary>Unit direction across, towards the slip road.</summary>
            public float2 Out;

            /// <summary>What the carriageway is laid in there, and so the paving up to the slip road.</summary>
            public Surface Surface;

            /// <summary>Metres from the edge to the slip road's near and far driving edges, and to where the carriageway's own surface ends (its hard shoulder).</summary>
            public float Near, Far, Shoulder;

            /// <summary>The carriageway's piece here.</summary>
            public int Piece;
        }

        /// <summary>A diverge or merge drawn with no plate.</summary>
        public sealed class ForkPlan
        {
            public int Node;

            /// <summary>The arms by piece: the single carriageway, the one that goes on beside the slip road, and the slip road.</summary>
            public int StemPiece, MainPiece, LinkPiece;

            /// <summary>+1 when the slip road lies to the right of the carriageway looking away from the node.</summary>
            public int Side;
            public bool Diverge;

            /// <summary>How much of the slip road's width the single carriageway already carries, metres.</summary>
            public float StartWidth;

            /// <summary>The cross-sections from the node to the nose.</summary>
            public readonly List<Station> Stations = new List<Station>();

            /// <summary>The height the paint between the two roads is laid at above the ground or deck's asphalt: over both surfaces and their lines.</summary>
            public float Lift;
            public int Stamp;

            internal int Stem, Main, Link;
        }

        /// <summary>By piece, after <see cref="Solve"/>; null where the piece is drawn as it is.</summary>
        public Ribbon[] Ribbons;

        /// <summary>By node, after <see cref="Solve"/>: the fork drawn there, null for none.</summary>
        public ForkPlan[] Forks;

        /// <summary>By node: no plate is drawn there (a fork, or two pieces in line).</summary>
        public bool[] Open;

        /// <summary>By node, after <see cref="Solve"/>: the crossroads it is part of (the lowest node of the group), -1 for none.</summary>
        public int[] Crossroads;

        /// <summary>Nodes that keep a plate and are joined by a piece no longer than this are one crossroads, metres.</summary>
        public const float CrossroadsPiece = 20f;

        /// <summary>A crossroads of more nodes than this is left as the junctions it is made of.</summary>
        const int CrossroadsNodes = 5;

        /// <summary>Whether a piece lies within a crossroads, so that nothing of it is drawn.</summary>
        public bool Within(int piece)
        {
            int c = Crossroads[Pieces[piece].Start];
            return c >= 0 && c == Crossroads[Pieces[piece].End] && Links(Pieces[piece]);
        }

        // ---------------------------------------------------------------- working state

        List<(int piece, bool atStart)>[] m_Arms;
        float2[][] m_From, m_Right, m_Move;
        float[][] m_Height;

        /// <summary>The line across the road every arm of an open node ends on, by node.</summary>
        float2[] m_Across;
        Ribbon[] m_Work;
        float[] m_Lift;

        struct Way
        {
            public int Piece;
            public bool Forward;

            public Way(int piece, bool forward)
            {
                Piece = piece;
                Forward = forward;
            }
        }

        /// <summary>A point of a walk along the roads: its place as laid so far, its right looking along the walk, and the edges as offsets to that right.</summary>
        struct Point
        {
            public float S;
            public float2 At, Right;
            public float Height, DrivingLeft, DrivingRight, OuterLeft, OuterRight;
            public int Piece, Index;
        }

        /// <summary>Works out every ribbon and fork.</summary>
        public void Solve()
        {
            int pieces = Pieces.Count, nodes = Nodes.Count;
            Ribbons = new Ribbon[pieces];
            Forks = new ForkPlan[nodes];
            Open = new bool[nodes];
            m_Work = new Ribbon[pieces];
            m_Lift = new float[pieces];
            m_From = new float2[pieces][];
            m_Right = new float2[pieces][];
            m_Move = new float2[pieces][];
            m_Height = new float[pieces][];
            m_Across = new float2[nodes];
            m_Bends = new bool[nodes];
            m_Squared = new bool[nodes];
            m_Merges.Clear();
            m_Beside.Clear();
            m_Arms = new List<(int, bool)>[nodes];
            for (int n = 0; n < nodes; n++) m_Arms[n] = new List<(int, bool)>(3);
            for (int i = 0; i < pieces; i++)
            {
                Pieces[i].TwoWay = !OneWay(Pieces[i].Section, out _);
                m_Arms[Pieces[i].Start].Add((i, true));
                m_Arms[Pieces[i].End].Add((i, false));
                Sample(i);
            }

            for (int n = 0; n < nodes; n++) Join(n);
            FindBends();
            SpanTapers();
            LayCarriageways();
            LayBends();
            var state = new byte[nodes];
            for (int n = 0; n < nodes; n++) Part(n, state);
            KeepClear();
            CutTouching();
            CutBeside();
            for (int i = 0; i < pieces; i++) Finish(i);
            for (int n = 0; n < nodes; n++) Measure(n);
            Gather();
            // Only the results are kept (an edited city keeps them for as long as the roads stand).
            m_Arms = null;
            m_Bends = m_Squared = null;
            m_Right = m_Move = null;
            m_Height = null;
            m_Work = null;
            m_Lift = null;
            m_From = null;
        }

        /// <summary>The layout it belongs to (<see cref="MotorwayRibbonLayout.Version"/>), 0 for one of its own.</summary>
        public int Generation;

        /// <summary>
        /// Whether a piece joins the plates at its two ends into one crossroads: one of <see cref="CrossroadsPiece"/> or less, or one the
        /// plates leave no more than <see cref="CrossroadsGap"/> of between them (#1238, Ashford: a 20.1 m stub of the bridge road between
        /// two junctions at the lights, 9 m of it left between their plates as a loose slab).
        /// </summary>
        static bool Links(Piece p) =>
            (p.Length <= CrossroadsPiece || p.Length - p.StartTrim - p.EndTrim <= CrossroadsGap) && p.Start != p.End && !p.OffGround;

        /// <summary>A piece the plates at its ends leave no more of than this between them, metres, joins them into one crossroads.</summary>
        public const float CrossroadsGap = 10f;

        /// <summary>
        /// Finds the crossroads: where roads cross on the level the map has a node for each pair of carriageways, metres apart.
        /// Their plates would lie over each other with scraps of road and islands between; each group is one surface instead.
        /// </summary>
        void Gather()
        {
            int nodes = Nodes.Count;
            Crossroads = new int[nodes];
            for (int n = 0; n < nodes; n++) Crossroads[n] = -1;
            var group = new List<int>();
            var seen = new bool[nodes];
            for (int n = 0; n < nodes; n++)
            {
                if (seen[n] || !Plated(n)) continue;
                group.Clear();
                group.Add(n);
                seen[n] = true;
                int most = 0;
                for (int g = 0; g < group.Count; g++)
                {
                    most = math.max(most, m_Arms[group[g]].Count);
                    foreach ((int piece, bool atStart) in m_Arms[group[g]])
                    {
                        int other = atStart ? Pieces[piece].End : Pieces[piece].Start;
                        if (!Links(Pieces[piece]) || seen[other] || !Plated(other)) continue;
                        seen[other] = true;
                        group.Add(other);
                    }
                }

                if (group.Count < 2 && !Touching(n) || group.Count > CrossroadsNodes || most < 3) continue;
                foreach (int g in group) Crossroads[g] = n;
            }

            // Two short pieces in line between two nodes of one crossroads lie within it too (#1238, Ashford: where the A28 opens
            // into two carriageways just before the lights, one of them runs 16 m and 11 m through a node to the bridge road).
            for (int m = 0; m < nodes; m++)
            {
                if (!Open[m] || Forks[m] != null || Crossroads[m] >= 0 || m_Arms[m].Count != 2) continue;
                (int piece, bool atStart) a = m_Arms[m][0], b = m_Arms[m][1];
                Piece pa = Pieces[a.piece], pb = Pieces[b.piece];
                if (a.piece == b.piece || pa.OffGround || pb.OffGround || pa.Length > CrossroadsPiece || pb.Length > CrossroadsPiece) continue;
                int c = Crossroads[a.atStart ? pa.End : pa.Start];
                if (c >= 0 && c == Crossroads[b.atStart ? pb.End : pb.Start]) Crossroads[m] = c;
            }
        }

        /// <summary>Two arms of one node closer than this, degrees, overlap a long way: the plate's fan between them is no shape for it.</summary>
        public const float TouchDegrees = 40f;

        /// <summary>
        /// Whether a node on its own is a crossroads: four or more one-way roads where carriageways touch and part again at one point, some of
        /// them leaving it side by side (#1238, Kent: the M20's slip road and the A20 at Ashford, a light-controlled junction of two roads in
        /// and two out). A plate's fan cut each pair back far and left each road's end as a slab of its own beside the other's.
        /// </summary>
        bool Touching(int n)
        {
            List<(int piece, bool atStart)> arms = m_Arms[n];
            if (arms.Count < 4) return false;
            if (IsKnot(n)) return true;
            float close = Cos(TouchDegrees);
            for (int a = 0; a < arms.Count; a++)
            {
                for (int b = a + 1; b < arms.Count; b++)
                {
                    if (math.dot(Away(arms[a].piece, arms[a].atStart), Away(arms[b].piece, arms[b].atStart)) > close) return true;
                }
            }

            return false;
        }

        /// <summary>How far apart, at most, the two roads into a knot are, and the two out of it (<see cref="IsKnot"/>), degrees.</summary>
        public const float KnotDegrees = 60f;

        /// <summary>
        /// Whether a node is a knot: two one-way carriageways come into it and two leave it, the two in close together and the two
        /// out too, so it merges and parts again at one point (#1238, Ashford: a loop of the M20's junction 9 where the map joins two
        /// trunk carriageways over a 2 m piece, three and two lanes in, four and two out, about 50 degrees apart). It is laid with no plate
        /// (<see cref="JoinKnot"/>); one whose roads do not go together that way is a crossroads.
        /// </summary>
        bool IsKnot(int n)
        {
            List<(int piece, bool atStart)> arms = m_Arms[n];
            if (arms.Count != 4) return false;
            var ins = new List<float2>(2);
            var outs = new List<float2>(2);
            foreach ((int piece, bool atStart) in arms)
            {
                if (!OneWay(Seen(piece, atStart), out bool leaving)) return false;
                (leaving ? outs : ins).Add(Away(piece, atStart));
            }

            float close = Cos(KnotDegrees);
            return ins.Count == 2 && outs.Count == 2 && math.dot(ins[0], ins[1]) > close && math.dot(outs[0], outs[1]) > close;
        }

        /// <summary>How far along two touching carriageways the lesser is looked at for where it lies over the greater, metres.</summary>
        public const float TouchReach = 80f;

        /// <summary>
        /// Where carriageways touch and part again at one node (<see cref="Touching"/>), two that leave it, or come into it, side by side
        /// lie over each other well past the junction's surface: the map has them cross at a point (#1238, Ashford: the M20's slip road
        /// and the A20 at the lights, 15 to 32 degrees apart, overlapping 18 to 30 m along). Their lane lines crossed over the asphalt
        /// beside the surface. The one with fewer lanes is cut at the other's edge, as a slip road is at its carriageway's, over as far as
        /// it lies over it, so it grows out of that edge.
        /// </summary>
        void CutTouching()
        {
            float close = Cos(TouchDegrees);
            for (int n = 0; n < Nodes.Count; n++)
            {
                if (!Plated(n) || !Touching(n)) continue;
                float near = IsKnot(n) ? Cos(KnotDegrees) : close;
                List<(int piece, bool atStart)> arms = m_Arms[n];
                for (int a = 0; a < arms.Count; a++)
                {
                    for (int b = a + 1; b < arms.Count; b++)
                    {
                        (int piece, bool atStart) x = arms[a], y = arms[b];
                        if (math.dot(Away(x.piece, x.atStart), Away(y.piece, y.atStart)) <= near) continue;
                        int lx = MovingLanes(Pieces[x.piece].Section).Count, ly = MovingLanes(Pieces[y.piece].Section).Count;
                        bool xGreater = lx != ly ? lx > ly : Pieces[x.piece].Section.HalfWidth != Pieces[y.piece].Section.HalfWidth
                            ? Pieces[x.piece].Section.HalfWidth > Pieces[y.piece].Section.HalfWidth : x.piece < y.piece;
                        if (xGreater) CutAt(x, y);
                        else CutAt(y, x);
                    }
                }
            }
        }

        /// <summary>
        /// Cuts <paramref name="lesser"/> at the edge of <paramref name="greater"/> facing it, both arms of one node, as far as it lies over it.
        /// Neither is followed onto a road the two share: where they are the two arms of one fork further on, both walks ran on along
        /// its single carriageway, which was then cut at its own edge line and left with one shoulder (#1238, Sacavém: a one-lane slip
        /// road of the Avenida Cidade do Porto forks in two, and the two meet again at one junction 56 m on; the last 24 m before the
        /// fork were not drawn). That fork has cut its slip road at its carriageway's edge already, so here its carriageway is the
        /// greater whatever their lanes: with each cut at the other's edge, neither drew the ground both lie over.
        /// <paramref name="lies"/>: the way the lesser lies from the greater, where their directions at the node do not tell.
        /// </summary>
        void CutAt((int piece, bool atStart) greater, (int piece, bool atStart) lesser, float2? lies = null)
        {
            List<Point> main = Walk(new Way(greater.piece, greater.atStart), TouchReach, false, out _);
            List<Point> points = Walk(new Way(lesser.piece, lesser.atStart), TouchReach, false, out _);
            int again = EndWhereOne(main, points);
            if (main.Count < 2 || points.Count < 2) return;
            if (again >= 0 && Forks[again] != null && m_Arms[again][Forks[again].Main].piece == points[points.Count - 1].Piece)
            {
                (greater, lesser) = (lesser, greater);
                (main, points) = (points, main);
                lies = -lies;
            }

            int side = math.dot(main[0].Right, lies ?? Away(lesser.piece, lesser.atStart)) > 0f ? 1 : -1;
            var edge = new List<float2>();
            var outer = new List<float2>();
            float top = 0f;
            foreach (Point m in main)
            {
                edge.Add(m.At + m.Right * (side > 0 ? m.DrivingRight : m.DrivingLeft));
                outer.Add(m.At + m.Right * (side > 0 ? m.OuterRight : m.OuterLeft));
                top = math.max(top, m_Lift[m.Piece]);
            }

            // From a little before the node: the lesser road's end there is square to its own line, and a corner of it would be left on the lanes.
            edge.Insert(0, edge[0] - math.normalizesafe(edge[1] - edge[0]) * 3f);
            outer.Insert(0, outer[0] - math.normalizesafe(outer[1] - outer[0]) * 3f);
            var cut = new Cut { Points = edge.ToArray(), Sign = side, Before = true };

            // As far as the lesser road's edge facing the greater lies over it, and a little more; nothing where it does not.
            int over = -1;
            for (int j = 0; j < points.Count; j++)
            {
                Point p = points[j];
                if (cut.Beyond(p.At + p.Right * (side > 0 ? p.DrivingLeft : p.DrivingRight)) < 0f) over = j;
            }

            if (over < 0) return;
            float until = points[over].S + 10f;
            int keep = 1;
            while (keep < edge.Count - 1 && math.distance(edge[keep], points[0].At) < until + 10f) keep++;
            cut.Points = edge.GetRange(0, keep + 1).ToArray();
            var raised = new Cut { Points = outer.GetRange(0, math.min(outer.Count, keep + 1)).ToArray(), Sign = side, Before = true };
            int last = -1;
            for (int j = 0; j < points.Count && points[j].S <= until; j++)
            {
                if (points[j].Piece == last) continue;
                last = points[j].Piece;
                m_Work[last].Cuts.Add(cut);
                m_Work[last].RaisedCuts.Add(raised);
                m_Lift[last] = math.max(m_Lift[last], top + RoadSurfaceOrder.Step * 2f);
                m_Work[last].Lift = m_Lift[last];
            }
        }

        /// <summary>
        /// Ends two walks from one node where they come onto a piece the other has too (from the two arms of a fork onto its single
        /// carriageway, or round a loop onto the other's road): each keeps its points up to the node there. Returns the node the
        /// second walk ends at for it, -1 where the two share no piece.
        /// </summary>
        int EndWhereOne(List<Point> a, List<Point> b)
        {
            var ofA = new HashSet<int>();
            var ofB = new HashSet<int>();
            foreach (Point p in a) ofA.Add(p.Piece);
            foreach (Point p in b) ofB.Add(p.Piece);
            int endA = FirstOn(a, ofB), endB = FirstOn(b, ofA);
            int node = endB > 0 ? NodeBetween(b[endB - 1].Piece, b[endB].Piece, b[endB - 1].Index) : -1;
            if (endA >= 0) a.RemoveRange(endA, a.Count - endA);
            if (endB >= 0) b.RemoveRange(endB, b.Count - endB);
            return node;
        }

        /// <summary>Whether a walk comes to a node too: over one of its arms other than <paramref name="but"/>.</summary>
        bool MeetsAgain(List<Point> walk, int node, int but)
        {
            foreach ((int piece, bool _) in m_Arms[node])
            {
                if (piece == but) continue;
                foreach (Point p in walk)
                {
                    if (p.Piece == piece) return true;
                }
            }

            return false;
        }

        /// <summary>The first point of a walk on one of <paramref name="pieces"/> other than the piece it began on; -1 for none.</summary>
        static int FirstOn(List<Point> walk, HashSet<int> pieces)
        {
            for (int j = 1; j < walk.Count; j++)
            {
                if (walk[j].Piece != walk[0].Piece && pieces.Contains(walk[j].Piece)) return j;
            }

            return -1;
        }

        /// <summary>One line of a carriageway's paint across a crossroads' surface, from the road's end to where it goes on.</summary>
        public struct CrossLine
        {
            public float3 A, B;
            public bool Dashed;

            /// <summary>The road's limit, m/s, for the length of the dashes.</summary>
            public float Speed;
        }

        /// <summary>
        /// The lines of each carriageway that runs straight on through a crossroads (#1238, Lumiar: a slip road crossing an avenue's two
        /// carriageways to the far one, drawn as one surface with no paint): its edge lines and the lines between its lanes, straight
        /// from its end to where it goes on, so the carriageways read through and the road crossing them reads as crossing.
        /// </summary>
        public List<CrossLine> CrossroadsLines(int group)
        {
            var lines = new List<CrossLine>();
            if (Crossroads == null) return lines;
            StraightLines(group, lines, new HashSet<(int, int)>());
            int across = lines.Count;
            var bands = new List<List<float2>>();
            List<Turn> turns = Turns(group);
            foreach (Turn turn in turns)
            {
                // A carriageway that turns less, or has fewer lanes, stops at the edge of one already drawn: no paint over its lanes.
                foreach (List<float3> edge in new[] { turn.Left, turn.Right }) AddOutside(edge, bands, Pieces[turn.Into].Section.SpeedLimit, lines);
                bands.Add(Band(turn.Left, turn.Right));
            }

            // A carriageway the crossroads leads on nowhere (a U-turn, or a road whose way on another carriageway takes) keeps its edges up to the
            // first carriageway's edge it meets, straight on from its end, so it reads as joining that one; none where it meets none.
            if (bands.Count == 0) return lines;
            var drawn = new HashSet<int>();
            foreach (Turn turn in turns)
            {
                drawn.Add(turn.Into);
                drawn.Add(turn.Exit);
            }

            for (int piece = 0; piece < Pieces.Count; piece++)
            {
                if (Within(piece) || !Carriageway(piece) || drawn.Contains(piece)) continue;
                bool into = Crossroads[Pieces[piece].End] == group, outOf = Crossroads[Pieces[piece].Start] == group;
                if (into == outOf || Straight(group, piece, into)) continue;
                CrossSection s = Pieces[piece].Section;
                float2 edges = LaneTaper.DrivingEdges(s);
                End(piece, !into, out float3 at, out float3 right, out float3 along);
                if (!into) along = -along;
                foreach (float side in new[] { edges.x, edges.y })
                {
                    var stub = new List<CrossLine>();
                    float3 from = at + right * side;
                    bool met = false;
                    for (float s0 = 0f; s0 < StubReach && !met; s0 += CrossStep)
                    {
                        float3 a = from + along * s0, b = from + along * (s0 + CrossStep);
                        if (Inside((a.xz + b.xz) * 0.5f, bands)) met = true;
                        else stub.Add(new CrossLine { A = a, B = b, Speed = s.SpeedLimit });
                    }

                    if (met && !CrossesAny(stub, lines, across)) lines.AddRange(stub);
                }
            }

            return lines;
        }

        /// <summary>Lines and edges round a turn are drawn in parts this long, metres (paint shorter than half a metre is not drawn); a stub of a road's edges reaches this far at most.</summary>
        const float CrossStep = 0.75f, StubReach = 25f;

        /// <summary>A road's end at a crossroads, as the junction trims it: its middle, the line across to its right, and its way along.</summary>
        void End(int piece, bool atStart, out float3 at, out float3 right, out float3 along)
        {
            Piece p = Pieces[piece];
            float t = atStart ? math.saturate(p.StartTrim / math.max(0.1f, p.Length)) : 1f - math.saturate(p.EndTrim / math.max(0.1f, p.Length));
            at = p.Curve.Position(t);
            right = Flat(p.Curve.Right(t));
            along = Flat(p.Curve.Direction(t));
        }

        bool Straight(int group, int piece, bool into)
        {
            var pairs = new HashSet<(int, int)>();
            StraightLines(group, new List<CrossLine>(), pairs);
            foreach ((int a, int b) in pairs)
            {
                if ((into ? a : b) == piece) return true;
            }

            return false;
        }

        void StraightLines(int group, List<CrossLine> lines, HashSet<(int, int)> straight)
        {
            for (int into = 0; into < Pieces.Count; into++)
            {
                int n = Pieces[into].End;
                if (Crossroads[n] != group || Within(into)) continue;
                for (int onto = 0; onto < Pieces.Count; onto++)
                {
                    if (Pieces[onto].Start != n || onto == into || Within(onto)) continue;
                    CrossSection a = Pieces[into].Section, b = Pieces[onto].Section;
                    if (a.Link || b.Link || !OneWay(a, out bool aOn) || !aOn ||
                        !OneWay(b, out bool bOn) || !bOn) continue;
                    if (math.dot(Away(into, false), Away(onto, true)) > ThroughCos) continue;
                    List<int> la = MovingLanes(a), lb = MovingLanes(b);
                    if (la.Count != lb.Count) continue;
                    End(into, false, out float3 pa, out float3 ra, out _);
                    End(onto, true, out float3 pb, out float3 rb, out _);
                    for (int k = 0; k <= la.Count; k++)
                    {
                        float oa = k == 0 ? a.LaneEdges(la[0]).x : a.LaneEdges(la[k - 1]).y, ob = k == 0 ? b.LaneEdges(lb[0]).x : b.LaneEdges(lb[k - 1]).y;
                        bool between = k > 0 && k < la.Count;
                        bool bus = between && (a.Lanes[la[k - 1]].Type == LaneType.Bus || a.Lanes[la[k]].Type == LaneType.Bus);
                        lines.Add(new CrossLine { A = pa + ra * oa, B = pb + rb * ob, Dashed = between && !bus, Speed = a.SpeedLimit });
                    }

                    straight.Add((into, onto));
                }
            }
        }

        /// <summary>A carriageway is followed through a crossroads on the piece that turns least off it, up to this many degrees at each node.</summary>
        const float FollowDegrees = 120f;

        /// <summary>Its way out of the crossroads heads no more than this many degrees off its way in: further, it turns back (a U-turn).</summary>
        const float TurnDegrees = 110f;

        /// <summary>A carriageway turning through a crossroads: the road in, the road out, the short pieces it goes over, and its driving and paved edges round the turn.</summary>
        sealed class Turn
        {
            public int Into, Exit, Lanes;
            public float Dot;
            public readonly List<int> Via = new List<int>();
            public List<float3> Left, Right, PavedLeft, PavedRight;
        }

        /// <summary>
        /// Each carriageway that turns through a crossroads, or crosses it over several nodes or onto a road with more lanes or fewer
        /// (#1238, Sacavém: a dual carriageway turning a hard corner past a turning loop): it goes on on the one-way road that turns least
        /// at each node, over the crossroads' short pieces, so long as it ends up within <see cref="TurnDegrees"/> of its way in; where two
        /// come to the same road, only the one that turns less; none whose edges would cross the lines of a carriageway that runs straight on.
        /// Most lanes first, then least turned.
        /// </summary>
        List<Turn> Turns(int group)
        {
            var turns = new List<Turn>();
            if (Crossroads == null) return turns;
            var straightLines = new List<CrossLine>();
            var straight = new HashSet<(int, int)>();
            StraightLines(group, straightLines, straight);
            float follow = math.cos(math.radians(FollowDegrees)), most = math.cos(math.radians(TurnDegrees));
            var best = new Dictionary<int, Turn>();
            var via = new List<int>();
            for (int into = 0; into < Pieces.Count; into++)
            {
                if (Crossroads[Pieces[into].End] != group || Within(into) || !Carriageway(into)) continue;
                Turn found = null;
                float dot = most;
                via.Clear();
                Follow(into, into, 0);
                if (found == null || straight.Contains((into, found.Exit))) continue;
                if (best.TryGetValue(found.Exit, out Turn had) && had.Dot >= found.Dot) continue;
                best[found.Exit] = found;

                void Follow(int at, int from, int depth)
                {
                    int n = Pieces[at].End;
                    float2 heading = -Away(at, false);
                    for (int onto = 0; onto < Pieces.Count; onto++)
                    {
                        if (Pieces[onto].Start != n || onto == at || onto == from || !Carriageway(onto) || math.dot(heading, Away(onto, true)) < follow) continue;
                        if (Within(onto))
                        {
                            if (depth >= CrossroadsNodes || via.Contains(onto)) continue;
                            via.Add(onto);
                            Follow(onto, at, depth + 1);
                            via.RemoveAt(via.Count - 1);
                            continue;
                        }

                        float t = math.dot(-Away(into, false), Away(onto, true));
                        if (t < dot) continue;
                        dot = t;
                        found = new Turn { Into = into, Exit = onto, Dot = t };
                        found.Via.AddRange(via);
                    }
                }
            }

            foreach (Turn turn in best.Values)
            {
                CrossSection a = Pieces[turn.Into].Section, b = Pieces[turn.Exit].Section;
                float2 da = LaneTaper.DrivingEdges(a), db = LaneTaper.DrivingEdges(b), pa = Paved(a), pb = Paved(b);
                turn.Lanes = MovingLanes(a).Count;
                turn.Left = Round(turn.Into, turn.Exit, da.x, db.x);
                turn.Right = Round(turn.Into, turn.Exit, da.y, db.y);
                turn.PavedLeft = Round(turn.Into, turn.Exit, pa.x, pb.x);
                turn.PavedRight = Round(turn.Into, turn.Exit, pa.y, pb.y);
                if (!CrossesAny(Chords(turn.Left), straightLines, straightLines.Count) && !CrossesAny(Chords(turn.Right), straightLines, straightLines.Count)) turns.Add(turn);
            }

            turns.Sort((x, y) => x.Lanes != y.Lanes ? y.Lanes.CompareTo(x.Lanes) : x.Dot != y.Dot ? y.Dot.CompareTo(x.Dot) : x.Into.CompareTo(y.Into));
            return turns;
        }

        static float2 Paved(CrossSection s)
        {
            float2 paved = s.CarriagewayEdges();
            return paved.x == 0f && paved.y == 0f ? new float2(-s.HalfWidth, s.HalfWidth) : paved;
        }

        /// <summary>A line at one offset across, round one circle's arc from a road's end to where the next one goes on, in parts of <see cref="CrossStep"/>.</summary>
        List<float3> Round(int into, int exit, float offsetIn, float offsetOut)
        {
            End(into, false, out float3 pa, out float3 ra, out float3 da);
            End(exit, true, out float3 pb, out float3 rb, out float3 db);
            float3 from = pa + ra * offsetIn, to = pb + rb * offsetOut;
            float chord = math.distance(from.xz, to.xz);
            float angle = math.acos(math.clamp(math.dot(da.xz, db.xz), -1f, 1f));
            float handle = angle < 1e-3f ? chord / 3f : 4f / 3f * math.tan(angle / 4f) * chord / (2f * math.sin(angle / 2f));
            var curve = new Bezier3(from, from + da * handle, to - db * handle, to);
            // Evenly along it: a part shorter than half a metre is not painted.
            var points = new List<float3> { from };
            float3 last = from;
            const int fine = 256;
            for (int k = 1; k <= fine; k++)
            {
                float3 p = curve.Position(k / (float)fine);
                if (math.distance(p.xz, last.xz) < CrossStep && k < fine) continue;
                if (k == fine && points.Count > 1 && math.distance(p.xz, last.xz) < CrossStep) points[points.Count - 1] = p;
                else points.Add(p);
                last = p;
            }

            return points;
        }

        static List<CrossLine> Chords(List<float3> points)
        {
            var chords = new List<CrossLine>();
            for (int k = 0; k + 1 < points.Count; k++) chords.Add(new CrossLine { A = points[k], B = points[k + 1] });
            return chords;
        }

        static List<float2> Band(List<float3> left, List<float3> right)
        {
            var band = new List<float2>();
            foreach (float3 p in left) band.Add(p.xz);
            for (int k = right.Count - 1; k >= 0; k--) band.Add(right[k].xz);
            return band;
        }

        static bool Inside(float2 p, List<List<float2>> bands)
        {
            foreach (List<float2> band in bands)
            {
                bool inside = false;
                for (int i = 0, j = band.Count - 1; i < band.Count; j = i++)
                {
                    float2 a = band[i], b = band[j];
                    if (a.y > p.y != b.y > p.y && p.x < (b.x - a.x) * (p.y - a.y) / (b.y - a.y) + a.x) inside = !inside;
                }

                if (inside) return true;
            }

            return false;
        }

        /// <summary>The parts of a line that lie outside every band, as solid lines.</summary>
        static void AddOutside(List<float3> line, List<List<float2>> bands, float speed, List<CrossLine> lines)
        {
            for (int k = 0; k + 1 < line.Count; k++)
            {
                if (Inside((line[k].xz + line[k + 1].xz) * 0.5f, bands)) continue;
                lines.Add(new CrossLine { A = line[k], B = line[k + 1], Speed = speed });
            }
        }

        static bool CrossesAny(List<CrossLine> path, List<CrossLine> lines, int count)
        {
            foreach (CrossLine p in path)
            {
                for (int i = 0; i < count; i++)
                {
                    if (Cross(p.A.xz, p.B.xz, lines[i].A.xz, lines[i].B.xz)) return true;
                }
            }

            return false;

            static float Side(float2 a, float2 b, float2 c) => (b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x);
            static bool Cross(float2 a, float2 b, float2 c, float2 d) => Side(a, b, c) * Side(a, b, d) < 0f && Side(c, d, a) * Side(c, d, b) < 0f;
        }

        bool Carriageway(int piece) => OneWay(Pieces[piece].Section, out bool on) && on;

        static float3 Flat(float3 v) => math.normalizesafe(new float3(v.x, 0f, v.z));

        /// <summary>Two roads at a node run straight on from one to the other within about 20 degrees.</summary>
        const float ThroughCos = -0.94f;

        static List<int> MovingLanes(CrossSection s)
        {
            var lanes = new List<int>();
            for (int i = 0; i < s.Lanes.Count; i++)
            {
                if (LaneTaper.Moving(s.Lanes[i].Type)) lanes.Add(i);
            }

            return lanes;
        }

        /// <summary>How far a road's edge is run on into a crossroads to meet the next one's, metres.</summary>
        const float OutlineReach = 40f;

        /// <summary>
        /// The outline of a crossroads' surface, counter-clockwise: round the ends of the roads that lead into it and the short
        /// pieces within it, where traffic drives. Where the next road round turns off by more than half a turn (the outside of a
        /// bend) the edge swings from the one to the other, in line with both; a straight cut there chopped the corner off (#1238).
        /// </summary>
        public List<System.Numerics.Vector2> CrossroadsOutline(int group)
        {
            var points = new List<System.Numerics.Vector2>();
            var inwards = new Dictionary<System.Numerics.Vector2, float2>();
            var inner = new HashSet<System.Numerics.Vector2>();
            // A carriageway turning through it is paved round its turn: the short pieces it goes over are not paved to their corners,
            // which stood out past the turn's outside in a point (#1238, Sacavém).
            var rounded = new HashSet<int>();
            foreach (Turn turn in Turns(group))
            {
                rounded.UnionWith(turn.Via);
                foreach (List<float3> edge in new[] { turn.PavedLeft, turn.PavedRight })
                {
                    for (int k = 0; k < edge.Count; k++)
                    {
                        float2 along = math.normalizesafe(edge[math.min(k + 1, edge.Count - 1)].xz - edge[math.max(k - 1, 0)].xz);
                        var point = new System.Numerics.Vector2(edge[k].x, edge[k].z);
                        points.Add(point);
                        inwards[point] = along;
                    }
                }
            }

            for (int i = 0; i < Pieces.Count; i++)
            {
                Piece p = Pieces[i];
                bool within = Within(i);
                if (rounded.Contains(i)) continue;
                if (within ? Crossroads[p.Start] != group : Crossroads[p.Start] != group && Crossroads[p.End] != group) continue;
                for (int end = 0; end < 2; end++)
                {
                    bool atStart = end == 0;
                    if (Crossroads[atStart ? p.Start : p.End] != group) continue;
                    // A little way under the road's end, so no crack shows between the two.
                    float t = math.saturate(((atStart ? p.StartTrim : p.EndTrim) + (within ? 0f : 0.5f)) / math.max(0.1f, p.Length));
                    if (!atStart) t = 1f - t;
                    float3 at = p.Curve.Position(t), right = p.Curve.Right(t);
                    float2 across = math.normalizesafe(right.xz), forward = new float2(-across.y, across.x);
                    // Out to the paved edges: a verge or footway beside the road is not paved over (#1238, Lumiar).
                    float2 paved = p.Section.CarriagewayEdges();
                    if (paved.x == 0f && paved.y == 0f) paved = new float2(-p.Section.HalfWidth, p.Section.HalfWidth);
                    foreach (float side in new[] { -1f, 1f })
                    {
                        float2 corner = at.xz + across * (side < 0f ? paved.x : paved.y);
                        var point = new System.Numerics.Vector2(corner.x, corner.y);
                        points.Add(point);
                        inwards[point] = atStart ? -forward : forward;
                        if (within) inner.Add(point);
                    }
                }
            }

            List<System.Numerics.Vector2> ring = Underground.TunnelJunctions.ConvexHull(points);
            for (int i = 0; i < ring.Count; i++)
            {
                System.Numerics.Vector2 p = ring[i], q = ring[(i + 1) % ring.Count];
                float2 a = new float2(p.X, p.Y), b = new float2(q.X, q.Y), da = inwards[p], db = inwards[q], ab = b - a;
                float cross = da.x * db.y - da.y * db.x;
                if (math.abs(cross) < 0.05f) continue;
                float s = (ab.x * db.y - ab.y * db.x) / cross, u = (ab.x * da.y - ab.y * da.x) / cross;
                if (s < 0.5f || u < 0.5f || s > OutlineReach || u > OutlineReach) continue;
                // Between two short pieces traffic cuts the corner, so the edge does too, rather than stand out as a square block.
                float2 meet = a + da * s;
                if (inner.Contains(p) && inner.Contains(q)) meet = math.lerp((a + b) * 0.5f, meet, 0.4f);
                for (int k = 1; k < 8; k++)
                {
                    float f = k / 8f;
                    float2 at = math.lerp(math.lerp(a, meet, f), math.lerp(meet, b, f), f);
                    points.Add(new System.Numerics.Vector2(at.x, at.y));
                }
            }

            return Underground.TunnelJunctions.ConvexHull(points);
        }

        /// <summary>Whether a node keeps a plate of its own where only these roads meet, all on the ground.</summary>
        bool Plated(int n)
        {
            // A two-way road may be among them (#1238, Ashford: the bridge road where the A28's dual carriageway ends on it at the
            // lights): its plate is then part of a crossroads, not two slabs.
            if (Open[n] || Nodes[n].Others > 0 || m_Arms[n].Count < 2) return false;
            foreach ((int piece, bool _) in m_Arms[n])
            {
                if (Pieces[piece].OffGround) return false;
            }

            return true;
        }

        void Sample(int i)
        {
            Piece p = Pieces[i];
            int count = math.max(3, (int)math.ceil(p.Length / Step) + 1);
            m_From[i] = new float2[count];
            m_Right[i] = new float2[count];
            m_Move[i] = new float2[count];
            m_Height[i] = new float[count];
            for (int k = 0; k < count; k++)
            {
                float t = k / (float)(count - 1);
                float3 at = p.Curve.Position(t), right = p.Curve.Right(t);
                m_From[i][k] = new float2(at.x, at.z);
                m_Right[i][k] = math.normalizesafe(new float2(right.x, right.z));
                m_Height[i][k] = at.y;
            }

            m_Work[i] = new Ribbon();
            int lanes = p.Section.Count(LaneType.Driving, LaneDirection.Forward) + p.Section.Count(LaneType.Driving, LaneDirection.Backward);
            m_Lift[i] = RoadSurfaceOrder.Bias(RoadSurfaceOrder.Rank(p.Section.Class, lanes, p.Section.Link));
        }

        static float2 RightOf(float2 d) => new float2(d.y, -d.x);

        static float Cos(float degrees) => (float)Math.Cos(degrees * Math.PI / 180.0);

        /// <summary>The way out of a node along an arm, as a unit vector.</summary>
        float2 Away(int piece, bool atStart)
        {
            float3 d = atStart ? Pieces[piece].Curve.Direction(0f) : -Pieces[piece].Curve.Direction(1f);
            return math.normalizesafe(new float2(d.x, d.z));
        }

        CrossSection Seen(int piece, bool atStart) => atStart ? Pieces[piece].Section : Pieces[piece].Section.Reversed();

        // ---------------------------------------------------------------- what each node is

        void Join(int n)
        {
            List<(int piece, bool atStart)> arms = m_Arms[n];
            if (Nodes[n].Others > 0 || arms.Count < 2) return;
            foreach ((int piece, bool _) in arms)
            {
                if (Pieces[piece].Start == Pieces[piece].End) return;
            }

            if (AnyTwoWay(n))
            {
                // As many roads as a landmark's deck has beside its carriageways (the end of the Vasco da Gama Bridge's
                // north viaduct: two carriageways and three slip roads); anywhere else it lays one road each way at most.
                JoinTwoWay(n);
                return;
            }

            if (arms.Count > 5) return;
            if (arms.Count == 2)
            {
                JoinInLine(n, arms[0], arms[1]);
                return;
            }

            if (IsKnot(n))
            {
                JoinKnot(n);
                return;
            }

            if (arms.Count > 3)
            {
                JoinSideBySide(n);
                return;
            }

            var shared = new MotorwayForks.Arm[3];
            for (int i = 0; i < 3; i++)
            {
                (int piece, bool atStart) = arms[i];
                CrossSection seen = Seen(piece, atStart);
                float2 driving = LaneTaper.DrivingEdges(seen);
                shared[i] = new MotorwayForks.Arm
                {
                    Direction = Away(piece, atStart),
                    Section = seen,
                    Ahead = MotorwayForks.AheadOnCurve(Pieces[piece].Curve, Pieces[piece].Length, atStart, (driving.x + driving.y) * 0.5f),
                };
            }

            MotorwayForks.Fork fork = MotorwayForks.Classify(shared, Side);
            if (!fork.IsFork) return;
            float2 main = shared[fork.Main].Direction, stem = shared[fork.Stem].Direction, link = shared[fork.Link].Direction;
            bool turning = -math.dot(link, stem) >= Cos(StraightDegrees) && -math.dot(main, stem) >= Cos(TurningMainDegrees);
            if (-math.dot(main, stem) < Cos(StraightDegrees) && !turning || math.dot(main, link) < Cos(fork.LinkLanes == 1 ? MaxSingleLinkDegrees : MaxLinkDegrees)) return;
            bool diverge = fork.Kind == MotorwayForks.ForkKind.Diverge;
            (int mp, bool ms) = arms[fork.Main];
            (int sp, bool ss) = arms[fork.Stem];
            (int lp, bool ls) = arms[fork.Link];
            if (OpensIntoJunction(lp, ls)) return;
            var plan = new ForkPlan
            {
                Node = n, Stem = fork.Stem, Main = fork.Main, Link = fork.Link, StemPiece = sp, MainPiece = mp, LinkPiece = lp, Diverge = diverge,
                // Looking away from the node along the main: with the traffic at a diverge, against it at a merge.
                Side = fork.LinkOnRight == diverge ? 1 : -1,
            };

            // The lanes of the two pieces of carriageway are shared out from the edge away from the slip road.
            if (!LaneTaper.MeetAtFork(Seen(mp, ms), Seen(sp, ss).Reversed(), Seen(lp, ls), plan.Side, out LaneTaper forMain, out LaneTaper forStem)) return;
            Forks[n] = plan;
            Open[n] = true;
            m_Across[n] = RightOf(math.normalizesafe(main - stem));
            SetTaper(mp, ms, ms ? forMain : forMain?.Reversed());
            SetTaper(sp, ss, ss ? forStem?.Reversed() : forStem);
            OpenEnd(mp, ms);
            OpenEnd(sp, ss);
            OpenEnd(lp, ls);
        }

        /// <summary>
        /// Whether a fork's other carriageway is no slip road but a carriageway of its own that runs a few metres into a junction
        /// of a two-way road, or of four roads or more: the carriageway opens into two just before that junction, and the fork is
        /// part of its surface (<see cref="Crossroads"/>). Laid as a slip road, it was pushed out beside the other and back in
        /// over 20 m, and its lanes came out of the cut as a square block (#1238, Ashford: the A28's two lanes open into two and
        /// two 21 m before the lights where it ends on the bridge road).
        /// </summary>
        bool OpensIntoJunction(int piece, bool atStart)
        {
            Piece p = Pieces[piece];
            if (p.Section.Link || p.OffGround || p.Length > CrossroadsPiece + CrossroadsGap) return false;
            int far = atStart ? p.End : p.Start;
            return far != (atStart ? p.Start : p.End) && Nodes[far].Others == 0 && (AnyTwoWay(far) || m_Arms[far].Count >= 4);
        }

        void JoinInLine(int n, (int piece, bool atStart) a, (int piece, bool atStart) b)
        {
            if (a.piece == b.piece) return;
            float2 da = Away(a.piece, a.atStart), db = Away(b.piece, b.atStart);
            if (-math.dot(da, db) < Cos(StraightDegrees)) return;
            // Both looking along a's way out.
            CrossSection sa = Seen(a.piece, a.atStart), sb = Seen(b.piece, b.atStart).Reversed();
            if (!OneWay(sa, out bool la) || !OneWay(sb, out bool lb) || la != lb) return;
            if (!LaneTaper.Meet(sa, sb, Side, out LaneTaper forA, out LaneTaper forB)) return;
            Open[n] = true;
            m_Across[n] = RightOf(math.normalizesafe(da - db));
            SetTaper(a.piece, a.atStart, a.atStart ? forA : forA?.Reversed());
            SetTaper(b.piece, b.atStart, b.atStart ? forB?.Reversed() : forB);
            OpenEnd(a.piece, a.atStart);
            OpenEnd(b.piece, b.atStart);
        }

        void OpenEnd(int piece, bool atStart)
        {
            if (atStart) m_Work[piece].StartOpen = true;
            else m_Work[piece].EndOpen = true;
        }

        void SetTaper(int piece, bool atStart, LaneTaper taper)
        {
            if (taper == null) return;
            Ribbon r = m_Work[piece];
            if (atStart) r.StartTaper = taper;
            else r.EndTaper = taper;
            float length = Pieces[piece].Length * 0.95f;
            float a = r.StartTaper?.Length ?? 0f, b = r.EndTaper?.Length ?? 0f;
            // Both tapers fit on the piece, the room shared as they need it.
            float scale = a + b > length ? length / (a + b) : 1f;
            r.StartTaperLength = a * scale;
            r.EndTaperLength = b * scale;
        }

        /// <summary>The offsets of a piece's edges at point <paramref name="k"/> along it, tapers applied: driving left and right, whole road left and right.</summary>
        void Edges(int piece, int k, out float dl, out float dr, out float ol, out float or)
        {
            Piece p = Pieces[piece];
            Ribbon r = m_Work[piece];
            float s = p.Length * k / (m_From[piece].Length - 1);
            dl = ol = float.MaxValue;
            dr = or = float.MinValue;
            for (int i = 0; i < p.Section.Lanes.Count; i++)
            {
                float2 e = p.Section.LaneEdges(i);
                e = Tapered(r, p.Length, i, e, s);
                ol = math.min(ol, e.x);
                or = math.max(or, e.y);
                if (!LaneTaper.Moving(p.Section.Lanes[i].Type)) continue;
                dl = math.min(dl, e.x);
                dr = math.max(dr, e.y);
            }
        }

        /// <summary>A strip's edges at <paramref name="s"/> metres along a piece, its tapers applied.</summary>
        float2 EdgesOf(int piece, int strip, float s)
        {
            Piece p = Pieces[piece];
            Ribbon r = Ribbons[piece];
            return Tapered(r, p.Length, strip, p.Section.LaneEdges(strip), s);
        }

        static float2 Tapered(Ribbon r, float length, int strip, float2 e, float s)
        {
            if (Reaches(r.StartTaper, s, r.StartTaperLength)) e = r.StartTaper.At(strip, e, s, r.StartTaperLength);
            if (Reaches(r.EndTaper, length - s, r.EndTaperLength)) e = r.EndTaper.At(strip, e, length - s, r.EndTaperLength);
            return e;
        }

        /// <summary>Whether a taper has a say this far from its end; one that is part of a longer one also right at its other end.</summary>
        static bool Reaches(LaneTaper taper, float fromEnd, float length) => taper != null && (fromEnd < length || taper.From != null && fromEnd <= length + 0.01f);

        /// <summary>
        /// Where a vehicle in a lane is on the ribbon of a piece (one that has one), <paramref name="t"/> of the way along its
        /// curve: in the middle of the lane as it is painted; where the lane runs out, over in the lane beside it by the time it
        /// is too narrow to drive in (<see cref="PaintedLanes.Drivable"/>).
        /// </summary>
        public float2 Driven(int piece, int strip, float t)
        {
            Ribbon r = Ribbons[piece];
            float s = math.saturate(t) * Pieces[piece].Length;
            float across = DrivenAcross(piece, strip, s, false);
            float at = math.saturate(t) * (r.To.Length - 1);
            int k = math.min(r.To.Length - 2, (int)at);
            float u = at - k;
            return math.lerp(r.To[k], r.To[k + 1], u) + math.normalizesafe(math.lerp(r.ToRight[k], r.ToRight[k + 1], u)) * across;
        }

        /// <summary>How far across the road a lane is driven (<see cref="Driven"/>). <paramref name="beside"/>: asked for the lane beside one that runs out, itself no longer led to one that does.</summary>
        float DrivenAcross(int piece, int strip, float s, bool beside)
        {
            CrossSection section = Pieces[piece].Section;
            float2 e = EdgesOf(piece, strip, s);
            float across = (e.x + e.y) * 0.5f, width = e.y - e.x;
            if (width >= PaintedLanes.Drivable || !LaneTaper.Moving(section.Lanes[strip].Type)) return across;
            Ribbon r = Ribbons[piece];
            LaneTaper taper = Reaches(r.StartTaper, s, r.StartTaperLength) && RunsOut(r.StartTaper, strip) ? r.StartTaper : r.EndTaper;
            int to = taper != null && RunsOut(taper, strip) ? LaneBeside(section, taper, strip, beside) : -1;
            return to >= 0 ? math.lerp(across, DrivenAcross(piece, to, s, true), Ease(width / PaintedLanes.Drivable)) : across;
        }

        /// <summary>Whether a lane is on its way to nothing: too narrow to drive in at an end of the taper, which may be one piece's part of a longer one.</summary>
        static bool RunsOut(LaneTaper taper, int strip) =>
            Width(taper.Target, strip) < PaintedLanes.Drivable || taper.From != null && Width(taper.From, strip) < PaintedLanes.Drivable;

        static float Width(float2[] edges, int strip) => edges[strip].y - edges[strip].x;

        /// <summary>
        /// The driving lane nearest to one that runs out; -1 for none. One wider than it at an end of the taper will do, as it
        /// may itself open along the way; with <paramref name="whole"/> only one that goes on at both ends.
        /// </summary>
        static int LaneBeside(CrossSection section, LaneTaper taper, int strip, bool whole)
        {
            int best = -1;
            float bestD = float.MaxValue, at = (taper.Target[strip].x + taper.Target[strip].y) * 0.5f;
            for (int i = 0; i < section.Lanes.Count; i++)
            {
                if (i == strip || !LaneTaper.Moving(section.Lanes[i].Type) || section.Lanes[i].Direction != section.Lanes[strip].Direction) continue;
                bool wider = Width(taper.Target, i) > Width(taper.Target, strip) + 0.5f || taper.From != null && Width(taper.From, i) > Width(taper.From, strip) + 0.5f;
                if (whole ? RunsOut(taper, i) : !wider) continue;
                float d = math.abs((taper.Target[i].x + taper.Target[i].y) * 0.5f - at) + 0.001f * math.abs(i - strip);
                if (d >= bestD) continue;
                bestD = d;
                best = i;
            }

            return best;
        }

        // ---------------------------------------------------------------- walking along the roads

        int NodeAhead(Way w) => w.Forward ? Pieces[w.Piece].End : Pieces[w.Piece].Start;

        Way ArmWay(int n, int arm) => new Way(m_Arms[n][arm].piece, m_Arms[n][arm].atStart);

        /// <summary>The piece a walk goes on along past the node ahead: the other one in line, the carriageway through a fork, and from a slip road on to the single carriageway.</summary>
        bool Next(Way w, out Way next)
        {
            next = default;
            int n = NodeAhead(w);
            // Not through one-way roads side by side into one (JoinSideBySide): none goes on as one of the others.
            if (!Open[n] || AnyTwoWay(n) || Forks[n] == null && m_Arms[n].Count > 2) return false;
            List<(int piece, bool atStart)> arms = m_Arms[n];
            int came = -1;
            for (int i = 0; i < arms.Count; i++)
            {
                if (arms[i].piece == w.Piece && arms[i].atStart != w.Forward) came = i;
            }

            if (came < 0) return false;
            int on = Forks[n] == null ? 1 - came : came == Forks[n].Stem ? Forks[n].Main : Forks[n].Stem;
            next = new Way(arms[on].piece, arms[on].atStart);
            return true;
        }

        /// <summary>The points of a walk from the start of <paramref name="first"/>, until <paramref name="reach"/> metres or where it cannot go on (or at a fork, where asked); <paramref name="last"/> is the piece it ended on.</summary>
        List<Point> Walk(Way first, float reach, bool stopAtForks, out Way last)
        {
            var points = new List<Point>();
            Way w = first;
            last = w;
            float s0 = 0f;
            for (int hops = 0; hops < 64; hops++)
            {
                last = w;
                int count = m_From[w.Piece].Length;
                float length = Pieces[w.Piece].Length;
                for (int j = hops == 0 ? 0 : 1; j < count; j++)
                {
                    points.Add(PointAt(w, w.Forward ? j : count - 1 - j, s0 + length * j / (count - 1)));
                    if (points[points.Count - 1].S >= reach) return points;
                }

                s0 += length;
                if (stopAtForks && Forks[NodeAhead(w)] != null) return points;
                if (!Next(w, out Way next)) return points;
                w = next;
            }

            return points;
        }

        Point PointAt(Way w, int k, float s)
        {
            Edges(w.Piece, k, out float dl, out float dr, out float ol, out float or);
            return new Point
            {
                S = s,
                At = m_From[w.Piece][k] + m_Move[w.Piece][k],
                Right = AcrossAt(w.Piece, k) * (w.Forward ? 1f : -1f),
                Height = m_Height[w.Piece][k],
                DrivingLeft = w.Forward ? dl : -dr,
                DrivingRight = w.Forward ? dr : -dl,
                OuterLeft = w.Forward ? ol : -or,
                OuterRight = w.Forward ? or : -ol,
                Piece = w.Piece,
                Index = k,
            };
        }

        Point FirstPoint(Way w) => PointAt(w, w.Forward ? 0 : m_From[w.Piece].Length - 1, 0f);

        /// <summary>The line across a piece at point <paramref name="k"/> (its right, Start to End), as laid: square to the laid line, turned to the node's shared line near an open end.</summary>
        float2 AcrossAt(int piece, int k)
        {
            float2[] from = m_From[piece], move = m_Move[piece];
            int count = from.Length, a = math.max(0, k - 1), b = math.min(count - 1, k + 1);
            float2 right = m_Right[piece][k];
            if (math.lengthsq(move[a]) + math.lengthsq(move[b]) + math.lengthsq(move[k]) > 1e-8f)
            {
                right = RightOf(math.normalizesafe(from[b] + move[b] - from[a] - move[a], new float2(-right.y, right.x)));
            }

            Piece p = Pieces[piece];
            float s = p.Length * k / (count - 1), turn = math.min(10f, p.Length * 0.45f);
            // Where the line itself is laid to go through the node squarely, only its last point needs telling.
            return Towards(Towards(right, p.Start, s, m_Squared[p.Start] ? 0.01f : turn), p.End, p.Length - s, m_Squared[p.End] ? 0.01f : turn);
        }

        float2 Towards(float2 right, int node, float distance, float over)
        {
            if (!Open[node] || distance >= over) return right;
            float2 shared = m_Across[node];
            if (math.dot(shared, right) < 0f) shared = -shared;
            return math.normalizesafe(math.lerp(right, shared, Ease(distance / over)));
        }

        /// <summary>1 at 0, falling smoothly to 0 at 1.</summary>
        static float Ease(float x)
        {
            x = math.clamp(x, 0f, 1f);
            return 1f - x * x * (3f - 2f * x);
        }

        /// <summary>Over how many metres a push of this many metres fades.</summary>
        static float FadeOver(float push) => math.clamp(math.abs(push) * FadeRatio, FadeLeast, FadeMost);

        /// <summary>Moves the roads from a node out along a walk by <paramref name="move"/>, fading to nothing, and every other road at the nodes passed likewise.</summary>
        void Spread(Way first, float2 move, float over, int depth)
        {
            if (math.lengthsq(move) < 1e-6f || Pieces[first.Piece].Fixed) return;
            float room = 0f;
            Way r = first;
            for (int hops = 0; hops < 64 && room < over; hops++)
            {
                room += Pieces[r.Piece].Length;
                if (!Next(r, out Way on)) break;
                r = on;
            }

            over = math.min(over, room);
            Way w = first;
            float s0 = 0f;
            for (int hops = 0; hops < 64; hops++)
            {
                int count = m_From[w.Piece].Length;
                float length = Pieces[w.Piece].Length;
                for (int j = 0; j < count; j++)
                {
                    m_Move[w.Piece][w.Forward ? j : count - 1 - j] += move * Ease((s0 + length * j / (count - 1)) / over);
                }

                s0 += length;
                if (s0 >= over - 0.01f || !Next(w, out Way next)) return;
                SpreadToOthers(w, next, move * Ease(s0 / over), depth);
                w = next;
            }
        }

        /// <summary>At the node ahead of <paramref name="from"/>, moves every other road but <paramref name="to"/> along.</summary>
        void SpreadToOthers(Way from, Way to, float2 move, int depth)
        {
            if (depth <= 0 || math.lengthsq(move) < 1e-6f) return;
            foreach ((int piece, bool atStart) in m_Arms[NodeAhead(from)])
            {
                if (piece == from.Piece && atStart != from.Forward || piece == to.Piece && atStart == to.Forward) continue;
                Spread(new Way(piece, atStart), move, FadeOver(math.length(move)), depth - 1);
            }
        }

        // ---------------------------------------------------------------- the carriageways in line

        /// <summary>One point of a carriageway being laid: the piece's point, its right along the walk, and the offset its reference line should have.</summary>
        struct Knot
        {
            public int Piece, Index;
            public float2 At, Right;
            public float Aim;

            /// <summary>Metres along the run; in double, for a run of many kilometres.</summary>
            public double S;

            /// <summary>The same place on the piece before it (at a node), or -1.</summary>
            public int PieceBefore, IndexBefore;
            public float AimBefore;
            public bool Held;
        }

        /// <summary>
        /// Lays each run of pieces that follow each other (through every fork along its carriageway) as one smooth line. Two
        /// things put a step in it: at a fork the edge away from the slip road must go on although the two pieces, of unlike
        /// width, share a centre line; and maps draw the line itself aside over a few metres where the lanes change. Both are
        /// spread out: the line bends as little as it can while it stays near the map's.
        /// </summary>
        void LayCarriageways()
        {
            var laid = new bool[Pieces.Count];
            for (int i = 0; i < Pieces.Count; i++)
            {
                if (laid[i]) continue;
                // Back to where the run begins, then along it.
                var first = new Way(i, true);
                for (int hops = 0; hops < Pieces.Count && Along(new Way(first.Piece, !first.Forward), out Way back); hops++)
                {
                    if (back.Piece == i) break; // a ring: it begins here
                    first = new Way(back.Piece, !back.Forward);
                }

                var run = new List<Way>();
                for (Way w = first; !laid[w.Piece];)
                {
                    laid[w.Piece] = true;
                    run.Add(w);
                    if (!Along(w, out Way next)) break;
                    w = next;
                }

                LayRun(run);
            }
        }

        /// <summary>The piece a run goes on with: like <see cref="Next"/>, but a slip road's run ends where it meets the carriageway.</summary>
        bool Along(Way w, out Way next)
        {
            next = default;
            int n = NodeAhead(w);
            return Open[n] && !m_Bends[n] && (Forks[n] == null || !IsLinkArm(n, w)) && Next(w, out next);
        }

        /// <summary>Along the map's line, the bends longer than this many metres are kept and the shorter ones smoothed out.</summary>
        const float SmoothOver = 28f, SmoothLeast = 5f;

        /// <summary>How far a real bend may be cut while it is smoothed, metres.</summary>
        const float CutCorner = 0.55f;

        void LayRun(List<Way> run)
        {
            var knots = new List<Knot>();
            double s0 = 0;
            float aim = 0f;
            bool needed = false;
            for (int r = 0; r < run.Count; r++)
            {
                Way w = run[r];
                int count = m_From[w.Piece].Length, node = r == 0 ? -1 : NodeAhead(run[r - 1]);
                float length = Pieces[w.Piece].Length, sign = w.Forward ? 1f : -1f, before = aim;
                if (node >= 0 && Forks[node] != null)
                {
                    // The edge away from the slip road is one line: the aim of the reference line jumps by what the two pieces differ.
                    Point here = FirstPoint(w), there = PointAt(run[r - 1], run[r - 1].Forward ? m_From[run[r - 1].Piece].Length - 1 : 0, 0f);
                    bool outAlongMain = m_Arms[node][Forks[node].Main].piece == w.Piece && m_Arms[node][Forks[node].Main].atStart == w.Forward;
                    bool linkOnRight = Forks[node].Side > 0 == outAlongMain;
                    aim += linkOnRight ? here.DrivingLeft - there.DrivingLeft : here.DrivingRight - there.DrivingRight;
                }

                for (int j = 0; j < count; j++)
                {
                    int k = w.Forward ? j : count - 1 - j;
                    var knot = new Knot { Piece = w.Piece, Index = k, At = m_From[w.Piece][k], Right = m_Right[w.Piece][k] * sign, S = s0 + (double)length * j / (count - 1), Aim = aim, PieceBefore = -1 };
                    if (j == 0 && node >= 0)
                    {
                        Knot last = knots[knots.Count - 1];
                        knot.PieceBefore = last.Piece;
                        knot.IndexBefore = last.Index;
                        knot.AimBefore = before;
                        knot.Right = math.dot(m_Across[node], knot.Right) < 0f ? -m_Across[node] : m_Across[node];
                        knots[knots.Count - 1] = knot;
                        needed = true;
                        continue;
                    }

                    knots.Add(knot);
                }

                s0 += length;
            }

            // A run of one piece has nothing to line up with.
            int n = knots.Count;
            if (!needed || n < 5) return;

            // Where the run ends at a node that keeps its plate, or on another carriageway, it stays in place.
            float still = HeldAt(new Way(run[0].Piece, !run[0].Forward)), stillEnd = HeldAt(run[run.Count - 1]);
            for (int i = 0; i < n; i++)
            {
                Knot k = knots[i];
                if (i > 1 && i < n - 2 && k.S > still && k.S < s0 - stillEnd) continue;
                k.Held = k.PieceBefore < 0;
                knots[i] = k;
            }

            // Least (bend² · over⁴ + offset²) along the line: a band matrix, solved directly.
            double[] d0 = new double[n], d1 = new double[n], d2 = new double[n], rhs = new double[n];
            for (int i = 0; i < n; i++)
            {
                Knot k = knots[i];
                double span = 0.5 * ((i > 0 ? k.S - knots[i - 1].S : 0) + (i < n - 1 ? knots[i + 1].S - k.S : 0)), hold = k.Held ? 1e7 : span;
                if (k.PieceBefore >= 0)
                {
                    d0[i] += hold;
                    rhs[i] += hold * 0.5 * (k.Aim + k.AimBefore);
                }
                else
                {
                    d0[i] += hold;
                    rhs[i] += hold * k.Aim;
                }
            }

            // The direction of the line, added up: on a loop it turns by more than half a circle.
            var heading = new float[n];
            for (int i = 1; i < n; i++)
            {
                float2 u = knots[i - 1].Right, v = knots[i].Right;
                heading[i] = heading[i - 1] + math.atan2(u.x * v.y - u.y * v.x, math.dot(u, v));
            }

            int from = 0, to = 0;
            for (int i = 1; i < n - 1; i++)
            {
                Knot k = knots[i];
                double h0 = math.max(0.05, k.S - knots[i - 1].S), h1 = math.max(0.05, knots[i + 1].S - k.S), half = 0.5 * (h0 + h1);
                // How sharply the road really turns here, over a stretch longer than any step.
                while (from < i && k.S - knots[from].S > 40f) from++;
                while (to < n - 1 && knots[to].S - k.S < 40f) to++;
                float turn = math.abs(heading[to] - heading[from]) / (float)math.max(1, knots[to].S - knots[from].S);
                double over = math.clamp((float)Math.Sqrt(CutCorner * 4f / math.max(1e-5f, turn)), SmoothLeast, SmoothOver), weight = over * over * over * over * half;
                double a = 1.0 / (h0 * half), c = 1.0 / (h1 * half), b = -(a + c);
                double bend = math.dot(knots[i - 1].At - k.At, k.Right) * a + math.dot(knots[i + 1].At - k.At, k.Right) * c;
                d0[i - 1] += weight * a * a;
                d0[i] += weight * b * b;
                d0[i + 1] += weight * c * c;
                d1[i - 1] += weight * a * b;
                d1[i] += weight * b * c;
                d2[i - 1] += weight * a * c;
                rhs[i - 1] -= weight * bend * a;
                rhs[i] -= weight * bend * b;
                rhs[i + 1] -= weight * bend * c;
            }

            SolveBand(d0, d1, d2, rhs);
            for (int i = 0; i < n; i++)
            {
                Knot k = knots[i];
                float v = (float)rhs[i];
                m_Move[k.Piece][k.Index] = k.Right * (v - k.Aim);
                if (k.PieceBefore >= 0) m_Move[k.PieceBefore][k.IndexBefore] = k.Right * (v - k.AimBefore);
            }
        }

        /// <summary>How much of the end of a walk must stay where it is, metres: as far as the plate at the node ahead can reach along it.</summary>
        float HeldAt(Way w)
        {
            int n = NodeAhead(w);
            if (Open[n] || m_Arms[n].Count + Nodes[n].Others < 2) return 0f;
            Piece p = Pieces[w.Piece];
            float trim = (w.Forward ? p.EndTrim : p.StartTrim) + 2f;
            // Where roads part at a sharp angle the plate reaches further out (RoadForks).
            return m_Arms[n].Count + Nodes[n].Others > 2 ? math.max(trim, math.min(30f, p.Length * 0.3f)) : trim;
        }

        /// <summary>Solves a symmetric system with two bands beside the diagonal in place (LDLᵀ); the answer is left in <paramref name="x"/>.</summary>
        static void SolveBand(double[] d0, double[] d1, double[] d2, double[] x)
        {
            int n = x.Length;
            for (int i = 0; i < n; i++)
            {
                if (i + 1 < n)
                {
                    double l1 = d1[i] / d0[i];
                    d0[i + 1] -= l1 * d1[i];
                    if (i + 2 < n) d1[i + 1] -= l1 * d2[i];
                    x[i + 1] -= l1 * x[i];
                    d1[i] = l1;
                }

                if (i + 2 >= n) continue;
                double l2 = d2[i] / d0[i];
                d0[i + 2] -= l2 * d2[i];
                x[i + 2] -= l2 * x[i];
                d2[i] = l2;
            }

            for (int i = n - 1; i >= 0; i--)
            {
                x[i] /= d0[i];
                if (i + 1 < n) x[i] -= d1[i] * x[i + 1];
                if (i + 2 < n) x[i] -= d2[i] * x[i + 2];
            }
        }

        // ---------------------------------------------------------------- forks: the slip road

        /// <summary>The slip road's place beside the carriageway at one of its points.</summary>
        struct Beside
        {
            /// <summary>Metres along the carriageway from the node; metres from its edge to the slip road's near and far driving edges.</summary>
            public float Along, Near, Far;
            public float2 Out;
            public float Cos;
            public bool Level;
        }

        /// <summary>
        /// Where a point of the slip road lies beside the carriageway: beside the nearest point of its laid line, or with
        /// <paramref name="atNode"/> beside its first, on the node's line across (#1238, Strood: where the carriageway turns away
        /// from the node, its nearest point to the node lies a little along it, on a line across turned from the node's, and the
        /// slip road began 0.4 m out from the road in).
        /// </summary>
        static Beside BesideOf(List<Point> main, in Point p, int side, ref int hint, bool atNode = false)
        {
            int best = hint;
            float bestD = atNode ? float.MinValue : float.MaxValue, u = 0f;
            if (atNode) best = 0;
            for (int i = math.max(0, hint - 2); !atNode && i + 1 < main.Count && i < hint + 30; i++)
            {
                float2 d = main[i + 1].At - main[i].At, r = p.At - main[i].At;
                float k = math.clamp(math.dot(r, d) / math.max(1e-6f, math.dot(d, d)), 0f, 1f);
                float2 off = r - d * k;
                float distance = math.dot(off, off);
                if (distance >= bestD) continue;
                bestD = distance;
                best = i;
                u = k;
            }

            hint = best;
            Point a = main[best], b = main[best + 1];
            float2 right = math.normalizesafe(math.lerp(a.Right, b.Right, u)), outwards = right * side;
            float edge = side * math.lerp(side > 0 ? a.DrivingRight : a.DrivingLeft, side > 0 ? b.DrivingRight : b.DrivingLeft, u);
            float lateral = math.dot(p.At - math.lerp(a.At, b.At, u), outwards) - edge;
            float cos = math.max(0.3f, math.dot(p.Right, right));
            float far = side > 0 ? p.DrivingRight : -p.DrivingLeft, near = side > 0 ? p.DrivingLeft : -p.DrivingRight;
            return new Beside
            {
                Along = math.lerp(a.S, b.S, u), Near = lateral + near * cos, Far = lateral + far * cos, Out = outwards, Cos = cos,
                Level = math.abs(p.Height - math.lerp(a.Height, b.Height, u)) < SameLevel,
            };
        }

        /// <summary>A point of a walk, read again as it is laid now.</summary>
        Point Again(Point p)
        {
            float2 right = AcrossAt(p.Piece, p.Index);
            p.At = m_From[p.Piece][p.Index] + m_Move[p.Piece][p.Index];
            p.Right = math.dot(right, p.Right) < 0f ? -right : right;
            return p;
        }

        /// <summary>The larger of two, rounded off where they cross over <paramref name="k"/> metres.</summary>
        static float SmoothMax(float a, float b, float k)
        {
            if (k <= 1e-4f) return math.max(a, b);
            float h = math.max(k - math.abs(a - b), 0f) / k;
            return math.max(a, b) + h * h * k * 0.25f;
        }

        /// <summary>
        /// Lays the slip road of the fork at a node: its far edge starts where the single carriageway's is and goes out with its
        /// own line, never back in. A carriageway that is itself the slip road of another fork is laid first
        /// (<paramref name="state"/>: 1 begun, 2 done).
        /// </summary>
        void Part(int n, byte[] state)
        {
            ForkPlan fork = Forks[n];
            if (fork == null || state[n] != 0) return;
            state[n] = 1;
            Way link = ArmWay(n, fork.Link), mainWay = ArmWay(n, fork.Main), stemWay = ArmWay(n, fork.Stem);
            PartBefore(mainWay, state);
            PartBefore(stemWay, state);

            List<Point> main = Walk(mainWay, LinkReach + 60f, false, out _), points = Walk(link, LinkReach, true, out Way last);
            int count = points.Count;
            if (main.Count < 2 || count < 2) return;
            Point stem = FirstPoint(stemWay);
            float2 outwards = m_Across[n] * fork.Side;
            float stemNear = math.dot(stem.At - main[0].At, outwards) + (fork.Side > 0 ? -stem.DrivingLeft : stem.DrivingRight);
            float mainNear = fork.Side > 0 ? main[0].DrivingRight : -main[0].DrivingLeft;
            float carried = math.clamp(stemNear - mainNear, 0f, points[0].DrivingRight - points[0].DrivingLeft);
            fork.StartWidth = carried;

            // Where the walk ends at a node that does not move with it, the push is gone before it.
            float end = points[count - 1].S;
            bool whole = end < LinkReach - 0.01f;
            if (whole) end = math.max(end * 0.5f, end - HeldAt(last));
            int ahead = NodeAhead(last);
            bool carries = whole && Forks[ahead] != null && !IsLinkArm(ahead, last);

            float turn = TurnsOff(main, points, fork.Side, out float swing);
            swing = math.min(swing, end * 0.7f);
            float rounding = math.clamp(turn * 6f, 0.6f, 2.4f);
            var pushes = new float2[count];
            int hint = 0, parted = count - 1;
            float excess = 0f, letGo = -1f;
            float2 left = float2.zero;
            for (int j = 0; j < count; j++)
            {
                Beside b = BesideOf(main, points[j], fork.Side, ref hint, j == 0);
                float s = points[j].S;
                if (j == 0)
                {
                    excess = math.max(0f, b.Far - carried);
                    // Further in, it comes out from the edge later on, and is rounded off there.
                    if (b.Far < carried - 0.5f) swing = 0f;
                }

                if (letGo < 0f && j > 0 && (!b.Level || hint >= main.Count - 2))
                {
                    // Over or under the carriageway, or past its end: what push is left fades out from here.
                    letGo = s;
                    left = pushes[j - 1];
                    parted = math.min(parted, j);
                }

                float gone = whole && !carries ? Ease(1f - math.max(0f, end - s) / math.max(1f, math.min(30f, end * 0.4f))) :
                    // One still beside the carriageway at the end of the reach is let go over the last of it, never in one step.
                    whole ? 1f : Ease(1f - math.max(0f, end - s) / 60f);
                if (letGo >= 0f)
                {
                    pushes[j] = left * (Ease((s - letGo) / 40f) * gone);
                    continue;
                }

                float own = b.Far - excess * Ease(s / math.max(FadeLeast, excess * FadeRatio));
                // One that turns off sharply swings out to its own line in a curve: the edge had a notch at the node.
                if (s < swing) own -= turn * s * (1f - s / swing) * (1f - s / swing);
                float push = SmoothMax(carried, own, math.min(rounding, s * (swing > 0f ? 0.04f : rounding / 15f))) - b.Far;
                pushes[j] = b.Out * (push * gone);
                if (parted == count - 1 && b.Near + push > NoseWidth + 1f) parted = j;
            }

            for (int j = 0; j < count; j++)
            {
                int piece = points[j].Piece;
                m_Move[piece][points[j].Index] += pushes[j];
                if (j == 0 || piece == points[j - 1].Piece) continue;
                // The node between two pieces: the next one's own first point is the last one's last.
                int far = m_From[piece].Length - 1;
                m_Move[piece][points[j].Index == 1 && Pieces[piece].Start == NodeBetween(points[j - 1].Piece, piece, points[j - 1].Index) ? 0 : far] += pushes[j - 1];
            }

            if (carries) SpreadToOthers(last, new Way(-1, true), pushes[count - 1], 2);
            // Beside the carriageway all the way to a fork the carriageway comes to as well, the two are one road's halves
            // come together again (#1238, Palmela: a toll plaza's two pairs of lanes, 165 m), and each is the other's slip road
            // at one end. The fork there is no fork of the slip road's own: its arms are the carriageway itself and the road
            // both run into, and cut at the carriageway's edge line they were not drawn at all. Each end cuts its slip road
            // as far as half way, so neither is cut where it is the carriageway of the other end.
            bool again = carries && parted == count - 1 && MeetsAgain(main, ahead, last.Piece);
            int cutTo = parted;
            while (again && cutTo > 1 && points[cutTo - 1].S >= points[count - 1].S * 0.5f) cutTo--;
            CutSurfaces(fork, main, points, cutTo, carries && !again && parted == count - 1 ? ahead : -1);
            LayLike(main, points, parted);
            if (carries && !again && parted == count - 1)
            {
                // It forks again beside the carriageway: both its arms likewise, as far as they lie beside it.
                for (int i = 0; i < m_Arms[ahead].Count; i++)
                {
                    if (m_Arms[ahead][i].piece == last.Piece) continue;
                    List<Point> arm = Walk(ArmWay(ahead, i), 60f, true, out _);
                    int until = 0, near = 0;
                    while (until < arm.Count - 1 && BesideOf(main, arm[until], fork.Side, ref near) is Beside b && b.Level && b.Near <= NoseWidth + 1f) until++;
                    if (until > 0) LayLike(main, arm, until);
                }
            }

            StretchShoulder(fork, link, points[0], stem);
            // The carriageway's own on that side likewise: a single carriageway with none had its square end standing out
            // beside it (#1238, Chevening: the M25's two lanes with no hard shoulder where the slip road to the M26 leaves).
            StretchShoulder(fork, mainWay, main[0], stem);
            state[n] = 2;
        }

        /// <summary>A slip road that moves aside by more than this per metre along the carriageway, right from the node, is eased out (about 6°).</summary>
        const float SharpTurn = 0.1f;

        /// <summary>
        /// How fast a slip road moves away from its carriageway at the node, metres aside per metre along, and over how many
        /// metres it swings out to its own line (<paramref name="swing"/>); both 0 for one that leaves gently.
        /// </summary>
        static float TurnsOff(List<Point> main, List<Point> points, int side, out float swing)
        {
            swing = 0f;
            int hint = 0, at = 0;
            while (at < points.Count - 1 && points[at].S < 10f) at++;
            if (points[at].S < 5f) return 0f;
            float first = BesideOf(main, points[0], side, ref hint, true).Far;
            float turn = (BesideOf(main, points[at], side, ref hint).Far - first) / points[at].S;
            if (turn <= SharpTurn) return 0f;
            turn = math.min(turn, 0.6f);
            swing = turn * 120f;
            return turn;
        }

        /// <summary>The node a walk passed from one piece on to another, leaving the first at its point <paramref name="index"/>.</summary>
        int NodeBetween(int from, int to, int index) => index == 0 ? Pieces[from].Start : Pieces[from].End;

        /// <summary>Lays the fork a carriageway comes from as its slip road, when it does.</summary>
        void PartBefore(Way w, byte[] state)
        {
            for (float s = 0f; s < LinkReach;)
            {
                int at = NodeAhead(w);
                s += Pieces[w.Piece].Length;
                if (Forks[at] != null && IsLinkArm(at, w)) Part(at, state);
                if (Forks[at] != null || !Next(w, out Way next)) return;
                w = next;
            }
        }

        bool IsLinkArm(int n, Way arrived)
        {
            (int piece, bool atStart) = m_Arms[n][Forks[n].Link];
            return piece == arrived.Piece && atStart != arrived.Forward;
        }

        /// <summary>
        /// The slip road is cut at the carriageway's edge line, its pavements at the carriageway's outer edge, the carriageway's
        /// pavement where the slip road takes its place; and the slip road lies on top. Where the slip road forks again
        /// before it has parted (<paramref name="forksAt"/>, else -1), both its arms are cut too.
        /// </summary>
        void CutSurfaces(ForkPlan fork, List<Point> main, List<Point> points, int parted, int forksAt)
        {
            var beside = new List<Beside>(points.Count);
            float until = 0f;
            int hint = 0;
            for (int j = 0; j < points.Count; j++)
            {
                points[j] = Again(points[j]);
                beside.Add(BesideOf(main, points[j], fork.Side, ref hint, j == 0));
                if (j <= parted) until = math.max(until, beside[j].Along);
            }

            until += forksAt >= 0 ? 60f : 10f;
            var edge = new List<float2>();
            var outer = new List<float2>();
            float top = 0f;
            for (int i = 0; i < main.Count && (i < 2 || main[i - 1].S < until); i++)
            {
                Point m = main[i];
                edge.Add(m.At + m.Right * (fork.Side > 0 ? m.DrivingRight : m.DrivingLeft));
                outer.Add(m.At + m.Right * (fork.Side > 0 ? m.OuterRight : m.OuterLeft));
                top = math.max(top, m_Lift[m.Piece]);
            }

            // From a little before the node: the slip road's end there lies square to the stem, and a corner of it would be left on the lanes.
            if (edge.Count > 1)
            {
                edge.Insert(0, edge[0] - math.normalizesafe(edge[1] - edge[0]) * 3f);
                outer.Insert(0, outer[0] - math.normalizesafe(outer[1] - outer[0]) * 3f);
            }

            var cut = new Cut { Points = edge.ToArray(), Sign = fork.Side, Before = true };
            var raised = new Cut { Points = outer.ToArray(), Sign = fork.Side, Before = true };
            void CutPiece(int piece)
            {
                m_Work[piece].Cuts.Add(cut);
                m_Work[piece].RaisedCuts.Add(raised);
                m_Lift[piece] = math.max(m_Lift[piece], top + RoadSurfaceOrder.Step * 2f);
                m_Work[piece].Lift = m_Lift[piece];
            }

            int last = -1;
            for (int j = 0; j <= parted; j++)
            {
                if (points[j].Piece == last) continue;
                last = points[j].Piece;
                CutPiece(last);
            }

            if (forksAt >= 0)
            {
                foreach ((int piece, bool _) in m_Arms[forksAt])
                {
                    if (piece != last) CutPiece(piece);
                }
            }

            fork.Lift = math.max(top, m_Lift[points[0].Piece]) + RoadSurfaceOrder.MarkingLift * 1.5f;

            // The carriageway's raised strips end where the slip road's surface reaches them, and go on where it has passed.
            var inner = new List<float2>();
            for (int j = 0; j < points.Count && beside[j].Near <= 8f; j++)
            {
                Point p = points[j];
                if (beside[j].Far + 0.5f < ShoulderWidth(Pieces[main[0].Piece].Section)) continue;
                inner.Add(p.At + p.Right * (fork.Side > 0 ? p.DrivingLeft : p.DrivingRight) + beside[j].Out * math.max(0f, -beside[j].Near));
            }

            if (inner.Count < 2) return;
            var keep = new Cut { Points = inner.ToArray(), Sign = -fork.Side, Before = false };
            last = -1;
            for (int i = 0; i < main.Count && main[i].S < until + 40f; i++)
            {
                if (main[i].Piece == last) continue;
                last = main[i].Piece;
                if (HasRaised(Pieces[last].Section)) m_Work[last].RaisedCuts.Add(keep);
            }
        }

        /// <summary>
        /// Lays a slip road in its carriageway's surface as far as it has not parted from it (point <paramref name="until"/>):
        /// there it lies over the carriageway's shoulder, and asphalt on concrete showed as a black strip with a square end,
        /// torn where the paving between the two runs over it. Its own surface begins on one line across it.
        /// </summary>
        void LayLike(List<Point> main, List<Point> points, int until)
        {
            Surface surface = LaidIn(main[0].Piece, main[0].Index);
            for (int j = 0; j <= until;)
            {
                int piece = points[j].Piece, first = points[j].Index, end = j;
                while (end < until && points[end + 1].Piece == piece) end++;
                int last = m_From[piece].Length - 1;
                bool forward = first <= last / 2, through = end < until || end == points.Count - 1;
                float to = through ? (forward ? last : 0) : points[end].Index;
                Surface own = RoadSurfaceOrder.CarriagewaySurface(Pieces[piece].Section);
                if (own != surface && math.abs(to - (forward ? 0 : last)) > 0.01f)
                {
                    m_Work[piece].Patches.Add(new Patch { Own = own, As = surface, From = forward ? 0f : to, To = forward ? to : last });
                }

                j = end + 1;
            }
        }

        /// <summary>The surface a piece's carriageway is laid in at one of its points.</summary>
        Surface LaidIn(int piece, int index)
        {
            foreach (Patch patch in m_Work[piece].Patches)
            {
                if (index >= patch.From && index <= patch.To) return patch.As;
            }

            return RoadSurfaceOrder.CarriagewaySurface(Pieces[piece].Section);
        }

        static bool IsRaised(LaneType t) => t == LaneType.Sidewalk || t == LaneType.Planting || t == LaneType.Median || t == LaneType.Buffer;

        static bool HasRaised(CrossSection s)
        {
            for (int i = 0; i < s.Lanes.Count; i++)
            {
                if (IsRaised(s.Lanes[i].Type)) return true;
            }

            return false;
        }

        /// <summary>The wider of a road's two hard shoulders (low strips beyond its driving lanes), metres.</summary>
        static float ShoulderWidth(CrossSection s)
        {
            float2 driving = LaneTaper.DrivingEdges(s);
            float left = 0f, right = 0f;
            for (int i = 0; i < s.Lanes.Count; i++)
            {
                if (IsRaised(s.Lanes[i].Type) || LaneTaper.Moving(s.Lanes[i].Type)) continue;
                float2 e = s.LaneEdges(i);
                if (e.y <= driving.x + 1e-3f) left += e.y - e.x;
                if (e.x >= driving.y - 1e-3f) right += e.y - e.x;
            }

            return math.max(left, right);
        }

        /// <summary>
        /// The hard shoulder at the slip road's side of a piece out of the fork (the slip road, or the carriageway that goes on)
        /// starts as wide as the single carriageway's, none at all where it has none, and narrows (or widens) to its own.
        /// </summary>
        void StretchShoulder(ForkPlan fork, Way link, in Point first, in Point stem)
        {
            float own = fork.Side > 0 ? first.OuterRight - first.DrivingRight : first.DrivingLeft - first.OuterLeft;
            float theirs = math.max(0f, fork.Side > 0 ? stem.DrivingLeft - stem.OuterLeft : stem.OuterRight - stem.DrivingRight);
            Ribbon r = m_Work[link.Piece];
            if (own < 0.2f || math.abs(own - theirs) < 0.05f || r.Band != null || HasRaised(Pieces[link.Piece].Section)) return;
            int count = m_From[link.Piece].Length;
            float length = Pieces[link.Piece].Length, over = math.min(length, math.max(FadeLeast, math.abs(theirs - own) * FadeRatio));
            r.Band = new float[count];
            for (int k = 0; k < count; k++)
            {
                float s = length * (link.Forward ? k : count - 1 - k) / (count - 1);
                r.Band[k] = 1f + (theirs / own - 1f) * Ease(s / over);
            }

            bool right = fork.Side > 0 == link.Forward;
            float2 driving = LaneTaper.DrivingEdges(Pieces[link.Piece].Section);
            r.BandSign = right ? 1f : -1f;
            r.BandAt = right ? driving.y : driving.x;
        }

        // ---------------------------------------------------------------- the results

        void Finish(int i)
        {
            Ribbon r = m_Work[i];
            int count = m_From[i].Length;
            r.From = m_From[i];
            r.FromRight = m_Right[i];
            r.To = new float2[count];
            r.ToRight = new float2[count];
            int stamp = 17;
            void Mix(float v) => stamp = unchecked(stamp * 31 + (int)math.floor(v * 100f + 0.5f));
            for (int k = 0; k < count; k++)
            {
                r.To[k] = r.From[k] + m_Move[i][k];
                r.ToRight[k] = AcrossAt(i, k);
                if (math.lengthsq(m_Move[i][k]) <= 1e-6f && math.lengthsq(r.ToRight[k] - r.FromRight[k]) <= 1e-8f) continue;
                r.Moved = true;
                Mix(k);
                Mix(r.To[k].x);
                Mix(r.To[k].y);
                Mix(r.ToRight[k].x);
                Mix(r.ToRight[k].y);
            }

            for (int k = 0; r.Band != null && k < count; k++) Mix(r.Band[k]);
            foreach (Patch patch in r.Patches) Mix((int)patch.As * 1000f + patch.From * 31f + patch.To);
            Mix(r.Lift);
            Mix(r.StartTaperLength);
            Mix(r.EndTaperLength);
            Mix((r.StartOpen ? 1 : 0) + (r.EndOpen ? 2 : 0));
            foreach (List<Cut> cuts in new[] { r.Cuts, r.RaisedCuts })
            {
                foreach (Cut cut in cuts)
                {
                    foreach (float2 p in cut.Points) Mix(p.x + p.y);
                }
            }

            r.Stamp = stamp == 0 ? 1 : stamp;
            if (r.Moved || r.Band != null || r.Cuts.Count > 0 || r.RaisedCuts.Count > 0 || r.Patches.Count > 0 || r.StartOpen || r.EndOpen) Ribbons[i] = r;
        }

        /// <summary>The cross-sections of a fork as everything is laid in the end, for the paint between the two roads.</summary>
        void Measure(int n)
        {
            ForkPlan fork = Forks[n];
            if (fork == null) return;
            List<Point> main = Walk(ArmWay(n, fork.Main), LinkReach + 60f, false, out _), link = Walk(ArmWay(n, fork.Link), LinkReach, true, out _);
            if (main.Count < 2 || link.Count < 2) return;
            var beside = new List<Beside>();
            int hint = 0;
            foreach (Point p in link)
            {
                Beside b = BesideOf(main, p, fork.Side, ref hint, p.S <= 0f);
                if (!b.Level || hint >= main.Count - 2) break;
                if (beside.Count > 0 && b.Along <= beside[beside.Count - 1].Along + 0.01f) continue;
                beside.Add(b);
                if (b.Near > NoseWidth) break;
            }

            int stamp = 23;
            for (int i = 0, k = 1; i < main.Count && beside.Count > 1; i++)
            {
                Point m = main[i];
                while (k < beside.Count - 1 && beside[k].Along < m.S) k++;
                Beside a = beside[k - 1], b = beside[k];
                float u = (m.S - a.Along) / math.max(1e-4f, b.Along - a.Along);
                if (u > 1f) break;
                u = math.max(0f, u);
                float2 at = m.At + m.Right * (fork.Side > 0 ? m.DrivingRight : m.DrivingLeft);
                var station = new Station
                {
                    Edge = new float3(at.x, m.Height, at.y), Out = m.Right * fork.Side, Piece = m.Piece, Surface = LaidIn(m.Piece, m.Index),
                    Near = math.lerp(a.Near, b.Near, u), Far = math.lerp(a.Far, b.Far, u),
                    Shoulder = fork.Side > 0 ? m.OuterRight - m.DrivingRight : m.DrivingLeft - m.OuterLeft,
                };
                fork.Stations.Add(station);
                stamp = unchecked(stamp * 31 + (int)math.floor((at.x + station.Near) * 100f));
                stamp = unchecked(stamp * 31 + (int)math.floor((at.y + station.Far) * 100f) + (int)station.Surface * 7919);
                if (station.Near >= NoseWidth) break;
            }

            fork.Stamp = stamp == 0 ? 1 : stamp;
        }
    }
}
