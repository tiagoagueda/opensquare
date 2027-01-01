using System;
using System.Collections.Generic;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Transport;

namespace OpenSquare.Core.Transit
{
    /// <summary>
    /// A van or lorry with goods, loading or on the road (#1358): its traffic agent, the shipment it carries a part of, the good's
    /// id and the weight. One that is not drawn (#1694) has no agent, and so no route of its own: the kind of vehicle and its two ends instead (#2131).
    /// </summary>
    public readonly struct CargoLorry
    {
        public readonly int Agent;
        public readonly long Shipment;
        public readonly string Good;
        public readonly long MassKg;

        /// <summary>Of one that is not drawn: what it is, where it set off (null when the game was loaded since) and where it goes.</summary>
        public readonly DeliveryVehicle Vehicle;
        public readonly MapPoint? From;
        public readonly MapPoint To;

        public bool Drawn => Agent >= 0;

        public CargoLorry(int agent, long shipment, string good, long massKg)
        {
            Agent = agent;
            Shipment = shipment;
            Good = good;
            MassKg = massKg;
            Vehicle = default;
            From = null;
            To = default;
        }

        /// <summary>One that is not drawn.</summary>
        public CargoLorry(long shipment, string good, long massKg, DeliveryVehicle vehicle, MapPoint? from, MapPoint to)
        {
            Agent = -1;
            Shipment = shipment;
            Good = good;
            MassKg = massKg;
            Vehicle = vehicle;
            From = from;
            To = to;
        }
    }

    /// <summary>A part of a shipment that goes by freight train (#1358), or came by one and is on its lorry now: the freight service's line.</summary>
    public readonly struct CargoByTrain
    {
        public readonly int Line;
        public readonly long Shipment;
        public readonly string Good;
        public readonly long MassKg;

        public CargoByTrain(int line, long shipment, string good, long massKg)
        {
            Line = line;
            Shipment = shipment;
            Good = good;
            MassKg = massKg;
        }
    }

    /// <summary>A stretch of one way with the same goods all along it: what one band of the goods lens is drawn for (<see cref="CargoBands"/>).</summary>
    public readonly struct CargoStretch : IEquatable<CargoStretch>
    {
        public readonly int Way;
        public readonly TransportMode Carrier;

        /// <summary>Where it starts and ends along the way, 0 to 1.</summary>
        public readonly float From, To;
        public readonly long MassKg;

        public CargoStretch(int way, TransportMode carrier, float from, float to, long massKg)
        {
            Way = way;
            Carrier = carrier;
            From = from;
            To = to;
            MassKg = massKg;
        }

        public bool Equals(CargoStretch o) => Way == o.Way && Carrier == o.Carrier && From == o.From && To == o.To && MassKg == o.MassKg;
        public override bool Equals(object obj) => obj is CargoStretch o && Equals(o);
        public override int GetHashCode() => HashCode.Combine(Way, (int)Carrier, From, To, MassKg);
    }

    /// <summary>
    /// The goods lens's bands (#1358): for each road, railway, sea lane or pipe, and each carrier on it, the
    /// tonnes of all the goods whose route uses it, whichever way they go. A way is a number the caller gives
    /// (a road from node to node, a piece of a sea lane); a route may use only a part of its first and last
    /// way. The same goods give the same stretches, in whatever order they are added. Pure.
    /// </summary>
    public sealed class CargoBands
    {
        /// <summary>Parts a way is told apart by: ends of routes are rounded to them.</summary>
        public const int Parts = 1024;

        /// <summary>The half width of the thinnest and the widest band, metres on the ground seen from near.</summary>
        public const float ThinnestHalfWidth = 1f, WidestHalfWidth = 5f;

        /// <summary>Camera height, metres, up to which bands have their own width; above it they are drawn twice as wide each time it doubles.</summary>
        public const float NearMetres = 800f;

        /// <summary>The most the width doubles.</summary>
        public const int MaxZoomStep = 5;

        sealed class Load
        {
            /// <summary>Goods that go the whole way.</summary>
            public long WholeKg;

            /// <summary>Where goods that go a part of it start (their weight) and stop (less their weight).</summary>
            public SortedDictionary<int, long> Ends;
        }

        readonly Dictionary<(int way, TransportMode carrier), Load> m_Loads = new Dictionary<(int, TransportMode), Load>();

        public void Clear() => m_Loads.Clear();

        /// <summary>Goods over a whole way.</summary>
        public void Add(int way, TransportMode carrier, long massKg) => Add(way, carrier, 0f, 1f, massKg);

        /// <summary>Goods over the part of a way between two places on it (0 to 1, in either order).</summary>
        public void Add(int way, TransportMode carrier, float from, float to, long massKg)
        {
            int a = Part(from), b = Part(to);
            if (a > b) (a, b) = (b, a);
            if (massKg <= 0 || a == b) return;
            if (!m_Loads.TryGetValue((way, carrier), out Load load)) m_Loads[(way, carrier)] = load = new Load();
            if (a == 0 && b == Parts)
            {
                load.WholeKg += massKg;
                return;
            }

            load.Ends ??= new SortedDictionary<int, long>();
            load.Ends.TryGetValue(a, out long starts);
            load.Ends[a] = starts + massKg;
            load.Ends.TryGetValue(b, out long stops);
            load.Ends[b] = stops - massKg;
        }

        static int Part(float along) => (int)Math.Round(Math.Clamp(along, 0f, 1f) * Parts);

        /// <summary>The stretches, by way, carrier and place: neighbours never weigh the same, and none is empty.</summary>
        public List<CargoStretch> Stretches()
        {
            var keys = new List<(int way, TransportMode carrier)>(m_Loads.Keys);
            keys.Sort((x, y) => x.way != y.way ? x.way.CompareTo(y.way) : x.carrier.CompareTo(y.carrier));
            var list = new List<CargoStretch>(keys.Count);
            foreach ((int way, TransportMode carrier) key in keys)
            {
                Load load = m_Loads[key];
                long kg = load.WholeKg;
                int start = 0;
                if (load.Ends != null)
                {
                    foreach (KeyValuePair<int, long> end in load.Ends)
                    {
                        if (end.Value == 0) continue; // as much stops here as starts
                        if (kg > 0 && end.Key > start) list.Add(new CargoStretch(key.way, key.carrier, start / (float)Parts, end.Key / (float)Parts, kg));
                        start = end.Key;
                        kg += end.Value;
                    }
                }

                if (kg > 0 && start < Parts) list.Add(new CargoStretch(key.way, key.carrier, start / (float)Parts, 1f, kg));
            }

            return list;
        }

        /// <summary>The heaviest stretch's weight; 0 for none.</summary>
        public static long Heaviest(IReadOnlyList<CargoStretch> stretches)
        {
            long most = 0;
            if (stretches != null)
            {
                for (int i = 0; i < stretches.Count; i++) most = Math.Max(most, stretches[i].MassKg);
            }

            return most;
        }

        /// <summary>
        /// A band's half width, metres: by the square root of its share of the heaviest band's weight, in quarters
        /// of a metre so a few tonnes more or less change nothing drawn, and wider seen from high up (<see cref="ZoomStep"/>).
        /// </summary>
        public static float HalfWidth(long massKg, long heaviestKg, int zoomStep)
        {
            double share = heaviestKg <= 0 ? 0.0 : Math.Sqrt(Math.Clamp(massKg / (double)heaviestKg, 0.0, 1.0));
            double metres = ThinnestHalfWidth + (WidestHalfWidth - ThinnestHalfWidth) * share;
            return (float)(Math.Round(metres * 4.0) / 4.0) * (1 << Math.Clamp(zoomStep, 0, MaxZoomStep));
        }

        /// <summary>
        /// How many times bands double their width with the camera <paramref name="height"/> metres up, so a whole city's still
        /// show. <paramref name="current"/> is the step drawn now, kept until the camera is well past the line between two.
        /// </summary>
        public static int ZoomStep(float height, int current)
        {
            int step = Math.Clamp(current, 0, MaxZoomStep);
            while (step < MaxZoomStep && height > NearMetres * (1 << step) * 1.15f) step++;
            while (step > 0 && height < NearMetres * (1 << (step - 1)) * 0.85f) step--;
            return step;
        }
    }

    /// <summary>
    /// Straight pieces as ways of <see cref="CargoBands"/> (sea lanes, pipes): one between the same two points,
    /// to the metre, is the same way whichever end comes first, so ships that share a lane share its band. Their
    /// numbers run from -1 down, clear of the roads', which run from 0 up.
    /// </summary>
    public sealed class CargoPieces
    {
        readonly Dictionary<(int, int, int, int), int> m_Index = new Dictionary<(int, int, int, int), int>();
        readonly List<(float ax, float az, float bx, float bz)> m_Pieces = new List<(float, float, float, float)>();

        public void Clear()
        {
            m_Index.Clear();
            m_Pieces.Clear();
        }

        /// <summary>The way of a piece, new or known.</summary>
        public int WayOf(float ax, float az, float bx, float bz)
        {
            var a = ((int)Math.Round(ax), (int)Math.Round(az));
            var b = ((int)Math.Round(bx), (int)Math.Round(bz));
            var key = a.CompareTo(b) <= 0 ? (a.Item1, a.Item2, b.Item1, b.Item2) : (b.Item1, b.Item2, a.Item1, a.Item2);
            if (m_Index.TryGetValue(key, out int way)) return way;
            m_Pieces.Add((ax, az, bx, bz));
            way = -m_Pieces.Count;
            m_Index.Add(key, way);
            return way;
        }

        public (float ax, float az, float bx, float bz) this[int way] => m_Pieces[-1 - way];
    }

    /// <summary>The way goods take through an oil pipeline network (#1358), for the goods lens: the economy only knows which network carries them.</summary>
    public static class PipelineWays
    {
        /// <summary>
        /// The segments between the joint nearest <paramref name="from"/> and the one nearest <paramref name="to"/>, the shortest
        /// way through the network, in the order the goods pass them. Empty when both are at the same joint or there is no network.
        /// </summary>
        public static List<PipelineSegment> Between(IReadOnlyList<PipelineSegment> segments, PipelineNetwork network, MapPoint from, MapPoint to)
        {
            var way = new List<PipelineSegment>();
            if (segments == null || network == null || network.Nodes.Count == 0) return way;
            var pipes = new List<PipelineSegment>();
            foreach (PipelineSegment s in segments)
            {
                if (network.Segments.Contains(s.Id)) pipes.Add(s);
            }

            MapPoint start = Nearest(network.Nodes, from), end = Nearest(network.Nodes, to);

            // Networks are a handful of straight segments: the nearest open joint is looked for in all of them.
            var metres = new Dictionary<MapPoint, long> { [start] = 0 };
            var by = new Dictionary<MapPoint, PipelineSegment>();
            var done = new HashSet<MapPoint>();
            while (true)
            {
                bool found = false;
                MapPoint at = default;
                foreach (MapPoint node in network.Nodes)
                {
                    if (done.Contains(node) || !metres.TryGetValue(node, out long m) || (found && m >= metres[at])) continue;
                    found = true;
                    at = node;
                }

                if (!found) return way;
                if (at.Equals(end)) break;
                done.Add(at);
                foreach (PipelineSegment s in pipes)
                {
                    if (!s.A.Equals(at) && !s.B.Equals(at)) continue;
                    MapPoint next = s.A.Equals(at) ? s.B : s.A;
                    long m = metres[at] + s.LengthM;
                    if (metres.TryGetValue(next, out long known) && known <= m) continue;
                    metres[next] = m;
                    by[next] = s;
                }
            }

            for (MapPoint at = end; !at.Equals(start);)
            {
                PipelineSegment s = by[at];
                way.Add(s);
                at = s.A.Equals(at) ? s.B : s.A;
            }

            way.Reverse();
            return way;
        }

        static MapPoint Nearest(IReadOnlyList<MapPoint> nodes, MapPoint to)
        {
            MapPoint best = nodes[0];
            foreach (MapPoint n in nodes)
            {
                if (n.DistanceTo(to) < best.DistanceTo(to)) best = n;
            }

            return best;
        }
    }
}
