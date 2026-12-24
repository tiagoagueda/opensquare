using System.Collections.Generic;

namespace OpenSquare.Core.Routing
{
    /// <summary>How a stretch of a drawn trip is made.</summary>
    public enum WayKind : byte
    {
        Walk,
        Bike,
        Drive,

        /// <summary>Riding a line (<see cref="WayPiece.Line"/>).</summary>
        Ride,
    }

    /// <summary>A stretch of a trip made one way, as a line over the ground.</summary>
    public sealed class WayPiece
    {
        public WayKind Kind;

        /// <summary>For a ride: the line's id and the places in its round it is boarded and left at (as <see cref="RouteLeg"/>).</summary>
        public int Line = -1;
        public int BoardAt = -1;
        public int AlightAt = -1;
        public readonly List<(float x, float z)> Points = new List<(float x, float z)>();

        /// <summary>Adds a point unless it is where the piece ends already.</summary>
        public void Add(float x, float z)
        {
            int n = Points.Count;
            if (n == 0 || Points[n - 1].x != x || Points[n - 1].z != z) Points.Add((x, z));
        }
    }

    /// <summary>
    /// A found trip as lines over the ground, for drawing it (the journey
    /// planner, issue #717): from the door through the nodes each leg passes
    /// (<see cref="RouteQuery.KeepPath"/>) to the other door. Waits have no
    /// piece; getting a vehicle out or leaving it belongs to the stretch
    /// made in it. A ride runs straight from stop to stop: whoever knows the
    /// line's streets draws those instead.
    /// </summary>
    public static class RouteWays
    {
        public static List<WayPiece> Of(RouteGraph graph, RouteResult route, float fromX, float fromZ, float toX, float toZ)
        {
            var pieces = new List<WayPiece>();
            if (graph == null || route?.PathNodes == null) return pieces;
            WayPiece at = null;
            foreach (RouteLeg leg in route.Legs)
            {
                if (leg.Kind == RouteEdgeKind.Board || leg.Kind == RouteEdgeKind.Alight) continue;
                WayKind kind = KindOf(leg.Kind);
                if (at == null || at.Kind != kind || kind == WayKind.Ride)
                {
                    var next = new WayPiece { Kind = kind };
                    if (kind == WayKind.Ride)
                    {
                        next.Line = leg.LineId;
                        next.BoardAt = leg.BoardAt;
                        next.AlightAt = leg.AlightAt;
                    }

                    // The stretches join up: the first at the door, the others where the last ended.
                    if (at == null) next.Add(fromX, fromZ);
                    else if (at.Points.Count > 0) next.Add(at.Points[at.Points.Count - 1].x, at.Points[at.Points.Count - 1].z);
                    pieces.Add(next);
                    at = next;
                }

                for (int i = leg.PathStart; i < leg.PathStart + leg.PathCount; i++)
                {
                    int node = route.PathNodes[i];
                    at.Add(graph.X(node), graph.Z(node));
                }
            }

            at?.Add(toX, toZ);
            pieces.RemoveAll(p => p.Points.Count < 2);
            return pieces;
        }

        /// <summary>One straight stretch from door to door, where no streets were searched.</summary>
        public static List<WayPiece> Straight(WayKind kind, float fromX, float fromZ, float toX, float toZ)
        {
            var piece = new WayPiece { Kind = kind };
            piece.Add(fromX, fromZ);
            piece.Add(toX, toZ);
            return new List<WayPiece> { piece };
        }

        static WayKind KindOf(RouteEdgeKind kind) => kind switch
        {
            RouteEdgeKind.Bike => WayKind.Bike,
            RouteEdgeKind.UnlockBike => WayKind.Bike,
            RouteEdgeKind.LockBike => WayKind.Bike,
            RouteEdgeKind.Drive => WayKind.Drive,
            RouteEdgeKind.Unpark => WayKind.Drive,
            RouteEdgeKind.Park => WayKind.Drive,
            RouteEdgeKind.Ride => WayKind.Ride,
            _ => WayKind.Walk,
        };
    }
}
