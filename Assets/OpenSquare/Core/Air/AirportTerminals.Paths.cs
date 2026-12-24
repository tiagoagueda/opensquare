using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Air
{
    /// <summary>A point of a way through a terminal (<see cref="GatePath"/>), and how the leg that ends at it is covered.</summary>
    public readonly struct PathPoint
    {
        public readonly float X, Z;

        /// <summary>The hall, pier, connector or satellite the leg to it runs through (null: outdoors).</summary>
        public readonly AirportPart Area;

        public PathPoint(float x, float z, AirportPart area)
        {
            X = x;
            Z = z;
            Area = area;
        }

        /// <summary>The leg to it is ridden on a people mover, not walked.</summary>
        public bool Ride => Area != null && Area.Kind == AirportPartKind.Connector && Area.Has(AirportPart.PeopleMover);

        /// <summary>The leg to it runs under the ground.</summary>
        public bool Under => Area != null && Area.Kind == AirportPartKind.Connector && Area.Has(AirportPart.Tunnel);

        public override string ToString() => $"({X:0.#}, {Z:0.#}) {Area?.Kind}";
    }

    /// <summary>The way from a hall to a gate, leg by leg (issue #1451): the shortest walk <see cref="AirportTerminals.Walks"/> measures.</summary>
    public sealed class GatePath
    {
        public AirportPart Hall, Gate;

        /// <summary>From the hall's middle to the gate.</summary>
        public readonly List<PathPoint> Points = new List<PathPoint>();

        /// <summary>How many of <see cref="Points"/>, from the first, lie in the hall; the last of them is where the way leaves it (or the gate itself).</summary>
        public int InHall;

        /// <summary>Metres on foot and on people movers.</summary>
        public double WalkM, RideM;
    }

    public static partial class AirportTerminals
    {
        /// <summary>The way from the hall to every gate joined to it on a day, in the parts' order (issue #1451).</summary>
        public static List<GatePath> Paths(AirportPlan plan, long day = long.MinValue)
        {
            var result = new List<GatePath>();
            if (plan == null) return result;
            List<AreaState> areas = Explore(plan, day);
            var chain = new List<AreaState>();
            foreach (AirportPart g in plan.Parts)
            {
                if (!IsGate(g.Kind) || !Open(g, day)) continue;
                AreaState last = AreaOf(areas, g, out double _);
                if (last == null) continue;
                chain.Clear();
                for (AreaState s = last; s != null; s = s.From) chain.Insert(0, s);
                var path = new GatePath { Hall = chain[0].Part, Gate = g };
                path.Points.Add(new PathPoint(chain[0].Entry.x, chain[0].Entry.z, chain[0].Part));
                for (int i = 0; i < chain.Count; i++)
                {
                    Cross(path.Points, chain[i], i + 1 < chain.Count ? chain[i + 1].Entry : g.At);
                    if (i == 0) path.InHall = path.Points.Count;
                }

                for (int i = 1; i < path.Points.Count; i++)
                {
                    PathPoint a = path.Points[i - 1], b = path.Points[i];
                    double d = Dist((a.X, a.Z), (b.X, b.Z));
                    if (b.Ride) path.RideM += d;
                    else path.WalkM += d;
                }

                result.Add(path);
            }

            return result;
        }

        /// <summary>The legs through an area from where it is entered to <paramref name="to"/>: across then ahead in a building; along its line in a pier or connector.</summary>
        static void Cross(List<PathPoint> into, AreaState s, (float x, float z) to)
        {
            AirportPart p = s.Part;
            void Go((float x, float z) q)
            {
                PathPoint last = into[into.Count - 1];
                if (Dist((last.X, last.Z), q) > 0.05) into.Add(new PathPoint(q.x, q.z, p));
            }

            if (IsTerminalBuilding(p.Kind))
            {
                (float _, float ahead) = Local(p, s.Entry);
                (float across, float _) = Local(p, to);
                Go(World(p, across, ahead));
                Go(to);
                return;
            }

            DistanceToLine(s.Entry, p.Points, out double from);
            DistanceToLine(to, p.Points, out double until);
            Go(AlongLine(p.Points, from));
            double run = 0;
            var corners = new List<(double at, (float x, float z) q)>();
            for (int i = 1; i + 1 < p.Points.Count; i++)
            {
                run += Dist(p.Points[i - 1], p.Points[i]);
                if (run > Math.Min(from, until) && run < Math.Max(from, until)) corners.Add((run, p.Points[i]));
            }

            if (until < from) corners.Reverse();
            foreach ((double _, (float x, float z) q) in corners) Go(q);
            Go(AlongLine(p.Points, until));
            if (p.Kind == AirportPartKind.Pier) Go(to);
        }

        /// <summary>The point of a polyline so many metres along it.</summary>
        static (float x, float z) AlongLine(IReadOnlyList<(float x, float z)> line, double along)
        {
            for (int i = 0; i + 1 < line.Count; i++)
            {
                double seg = Dist(line[i], line[i + 1]);
                if (along <= seg || i + 2 == line.Count)
                {
                    float t = seg > 1e-6 ? (float)Math.Max(0, Math.Min(1, along / seg)) : 0f;
                    return (line[i].x + (line[i + 1].x - line[i].x) * t, line[i].z + (line[i + 1].z - line[i].z) * t);
                }

                along -= seg;
            }

            return line[0];
        }
    }
}
