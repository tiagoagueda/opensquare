using System;
using System.Collections.Generic;
using System.Numerics;
using OpenSquare.Core.Roads.Bridges;

namespace OpenSquare.Core.Roads.Osm
{
    /// <summary>
    /// What an imported motorway or trunk road must clear (#1238), planned before anything is built so the road editor
    /// does not refuse it: a bridge is raised over the water, the boats (<see cref="ImportLimits.MostForBoats"/> at most)
    /// and the lower bridges under it; a road over water OSM does not tag as a bridge stands over the water there, on a
    /// bridge the import builds; and a road under a deck already built goes down until it fits. Their approaches follow
    /// at their grade. A node already built keeps its height.
    /// </summary>
    public sealed partial class ImportHeightPlan
    {
        /// <summary>A deck already built over a road on the ground: where it crosses, how far along the road it reaches, and the most the road may stand at there.</summary>
        public readonly struct Overhead
        {
            public readonly double X, Z, Reach, Most;

            public Overhead(double x, double z, double reach, double most)
            {
                X = x;
                Z = z;
                Reach = reach;
                Most = most;
            }
        }

        /// <summary>How deep a short bridge's deck is, metres, and how near its ends another bridge may cross it and be a join, metres.</summary>
        const double ShortDeck = 1.5, NearEnd = 1.0;

        /// <summary>The rounds of raising bridges over water and each other: each may lift one over the next.</summary>
        const int RaiseRounds = 4;

        static bool IsWet(Rules rules, double x, double z) =>
            rules?.Water != null && rules.Water(x, z) is double surface && surface > rules.Ground(x, z) + 0.05;

        /// <summary>A vertex of a road on the ground in water: its bed is no ground of the road's, and the road stands clear over the water.</summary>
        void StandOverWater(int i, Rules rules)
        {
            Vertex v = m_Vertices[i];
            if (!IsWet(rules, v.X, v.Z)) return;
            v.Wet = true;
            v.Raw = double.NaN;
            SetLeast(i, rules.Water(v.X, v.Z).Value + BridgeRules.Current.Freeboard + ShortDeck + ImportLimits.RaiseMargin);
        }

        /// <summary>Keeps a road on the ground under the decks already built over it (<see cref="Rules.Overheads"/>).</summary>
        void KeepUnderDecks(OsmStreetPiece p, List<int> line, Rules rules)
        {
            IReadOnlyList<Overhead> decks = rules.Overheads?.Invoke(p);
            if (decks == null) return;
            foreach (Overhead deck in decks)
            {
                int nearest = -1;
                double best = double.MaxValue;
                foreach (int i in line)
                {
                    Vertex v = m_Vertices[i];
                    double d = Math.Sqrt((v.X - deck.X) * (v.X - deck.X) + (v.Z - deck.Z) * (v.Z - deck.Z));
                    if (d <= deck.Reach) SetMost(i, deck.Most);
                    if (d >= best) continue;
                    best = d;
                    nearest = i;
                }

                if (nearest >= 0) SetMost(nearest, deck.Most);
            }
        }

        void SetMost(int i, double most)
        {
            Vertex v = m_Vertices[i];
            v.Most = double.IsNaN(v.Most) ? most : Math.Min(v.Most, most);
        }

        /// <summary>The highest line of each road's grade under the decks over it (<see cref="Vertex.Most"/>), NaN where none reaches; null with no deck.</summary>
        double[] UnderDecks()
        {
            bool any = false;
            var most = new double[m_Vertices.Count];
            for (int i = 0; i < most.Length; i++)
            {
                most[i] = m_Vertices[i].Most;
                any |= !double.IsNaN(most[i]);
            }

            return any ? Spread(most, highest: false) : null;
        }

        /// <summary>Raises the motorway and trunk bridges until they clear what is under them, as far as <see cref="ImportLimits.Raise"/> asks. True when any was.</summary>
        bool RaiseBridges(Rules rules)
        {
            if (rules.Water == null && rules.Clearance == null) return false;
            bool raised = false;
            for (int round = 0; round < RaiseRounds && RaiseBridgesOnce(rules); round++)
            {
                Solve();
                raised = true;
            }

            return raised;
        }

        bool RaiseBridgesOnce(Rules rules)
        {
            bool raised = false;
            foreach (StructureEdge edge in m_Structures)
            {
                OsmStreetPiece p = edge.Piece;
                if (edge.Heights != null || p.Profile.Rail != null || !ImportLimits.KeepsWhole(p.Profile.Class)) continue;
                Vertex a = m_Vertices[edge.A], b = m_Vertices[edge.B];
                if (double.IsNaN(a.Height) || double.IsNaN(b.Height)) continue;
                bool startFree = double.IsNaN(a.Pinned), endFree = double.IsNaN(b.Pinned);
                if (!startFree && !endFree) continue;

                List<BridgeStation> stations = Stations(edge, a.Height, b.Height, rules, out bool wet);
                List<BridgeObstacle> under = BridgesUnder(edge, a.Height, b.Height, rules);
                if (stations.Count < 2 || (!wet && under.Count == 0)) continue;
                BridgeDesign design = BridgeDesigner.Design(stations, under, p.Profile.TotalWidth, StyleOf(p));
                float raise = ImportLimits.Raise(design.Issues, out float at);
                if (raise <= 0f) continue;
                (float start, float end) = ImportLimits.Ends(raise, (float)(at / Math.Max(p.EdgeLength, 0.01)), startFree, endFree);
                if (start > 0f) SetLeast(edge.A, a.Height + start);
                if (end > 0f) SetLeast(edge.B, b.Height + end);
                raised = true;
            }

            return raised;
        }

        /// <summary>The bridge type the import builds a piece as (<c>ImportStreetsCommand</c>'s).</summary>
        static BridgeStyle StyleOf(OsmStreetPiece p) => p.Profile.Movable switch
        {
            MovableKind.Bascule => BridgeStyle.Bascule,
            MovableKind.Swing => BridgeStyle.Swing,
            MovableKind.VerticalLift => BridgeStyle.VerticalLift,
            _ => BridgeStyle.Auto,
        };

        /// <summary>A bridge's profile on the even grade between its ends, with the ground and the water under it.</summary>
        static List<BridgeStation> Stations(StructureEdge edge, double start, double end, Rules rules, out bool wet)
        {
            wet = false;
            var order = new List<int>(edge.Ground.Count);
            for (int k = 0; k < edge.Ground.Count; k++) order.Add(k);
            order.Sort((x, y) => edge.Ground[x].T != edge.Ground[y].T ? edge.Ground[x].T.CompareTo(edge.Ground[y].T) : x.CompareTo(y));
            var stations = new List<BridgeStation>(order.Count);
            foreach (int k in order)
            {
                double t = Math.Max(0, Math.Min(1, edge.Ground[k].T));
                float along = (float)(t * edge.Piece.EdgeLength);
                if (stations.Count > 0 && along - stations[stations.Count - 1].Along < 0.01f) continue;
                double? water = rules.Water?.Invoke(edge.Where[k].X, edge.Where[k].Y);
                var station = new BridgeStation(along, (float)(start + (end - start) * t), (float)edge.Ground[k].Ground, water.HasValue ? (float)water.Value : float.NaN);
                wet |= station.Wet;
                stations.Add(station);
            }

            return stations;
        }

        /// <summary>The bridges and lifted streets of a lower OSM level that pass under a bridge away from its ends, as planned, as what it must clear.</summary>
        List<BridgeObstacle> BridgesUnder(StructureEdge edge, double start, double end, Rules rules)
        {
            var under = new List<BridgeObstacle>();
            if (rules.Clearance == null) return under;
            (Vector2 min, Vector2 max) = edge.Box();
            foreach (StructureEdge other in m_Structures)
            {
                if (other == edge || other.Piece.Profile.Rail != null || other.Piece.Profile.Level >= edge.Piece.Profile.Level) continue;
                (Vector2 low, Vector2 high) = other.Box();
                if (low.X > max.X || high.X < min.X || low.Y > max.Y || high.Y < min.Y) continue;
                Vertex a = m_Vertices[other.A], b = m_Vertices[other.B];
                if (double.IsNaN(a.Height) || double.IsNaN(b.Height)) continue;
                double length = edge.Piece.EdgeLength, clearance = rules.Clearance(other.Piece);
                for (int k = 1; k < edge.Where.Count; k++)
                {
                    Vector2 p = edge.Where[k - 1], q = edge.Where[k];
                    if (Vector2.Distance(p, q) > 2 * rules.Spacing + 1) continue;   // two pieces apart, not one line
                    for (int m = 1; m < other.Where.Count; m++)
                    {
                        Vector2 v = other.Where[m - 1], w = other.Where[m];
                        if (Vector2.Distance(v, w) > 2 * rules.Spacing + 1) continue;
                        if (!Cross(p, q, v.X, v.Y, w.X, w.Y, out double s, out double u)) continue;
                        double t = edge.Ground[k - 1].T + (edge.Ground[k].T - edge.Ground[k - 1].T) * s;
                        double along = Math.Max(0, Math.Min(1, t)) * length;
                        if (along < NearEnd || length - along < NearEnd) continue;
                        double below = a.Height + (b.Height - a.Height) * Math.Max(0, Math.Min(1, other.Ground[m - 1].T + (other.Ground[m].T - other.Ground[m - 1].T) * u));
                        Vector2 d = Vector2.Normalize(q - p), e = Vector2.Normalize(w - v);
                        double sine = Math.Abs(d.X * e.Y - d.Y * e.X);
                        double half = other.Piece.Profile.TotalWidth * 0.5 / Math.Max(0.3, sine);
                        under.Add(new BridgeObstacle(ObstacleKind.Road, (float)(along - half), (float)(along + half), (float)(below + clearance), noPiers: true, (float)clearance));
                    }
                }
            }

            return under;
        }
    }
}
