using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Audit;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Roads.Osm;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Traffic;
using OpenSquare.Simulation.Traffic;
using Unity.Mathematics;
using NVector2 = System.Numerics.Vector2;

namespace OpenSquare.Tests.JunctionFixtures
{
    /// <summary>
    /// One junction fixture (a clip cut from OSM by Tools/osm/cut_clips.py, issue #1242) imported as the game
    /// imports streets, without Unity: <see cref="OsmStreetNetwork.Load"/> over the clip's box, each piece one
    /// road segment with its cross-section (<see cref="OsmStreetSections"/>), the junctions shaped from the
    /// roads' widths (<see cref="NetworkInput.ShapeJunctions"/>), the lanes built (<see cref="LaneNetworkBuilder"/>),
    /// the traffic's network made from them (<see cref="TrafficNetworkAdapter"/>) and routed over
    /// (<see cref="Pathfinder"/>).
    ///
    /// What the game does between the pieces and its road segments (the road editor's plan, grading, bridges,
    /// refusals and its snap of ends) is not here: a piece ending within <see cref="Snap"/> of another's end
    /// shares its node, as the editor's endpoint snap joins them. So a failure here is in the street network,
    /// the lanes or the traffic network, not in the road editor.
    /// </summary>
    public sealed class ImportedJunction
    {
        /// <summary>The folder the clips are copied to beside the test assembly.</summary>
        public static string Folder => Path.Combine(AppContext.BaseDirectory, "Fixtures", "Osm");

        /// <summary>Piece ends nearer each other than this, metres, are one node (the road editor's endpoint snap is wider).</summary>
        public const float Snap = 0.5f;

        /// <summary>How high one level of a bridge or tunnel stands, metres: enough to keep levels apart, nothing more.</summary>
        const float LevelHeight = 8f;

        /// <summary>How near a game junction must be to a place in OSM's road graph to stand for it, metres (the audit's sample snap).</summary>
        const float PlaceSnap = 30f;

        /// <summary>The audit's road graph snap: ends nearer than this are one place (<see cref="OsmRoadGraph"/>).</summary>
        const float GraphSnap = 1.5f;

        /// <summary>Car speed the routes are asked at, m/s (the audit's).</summary>
        const float RouteSpeed = 40f;

        public readonly string Name;

        /// <summary>The side traffic keeps to: the clip imported as in a country that drives on that side.</summary>
        public readonly TrafficSide Side;
        public readonly double CentreLatitude, CentreLongitude;
        public readonly NVector2 Min, Max;
        public readonly OsmStreetNetwork Streets;
        public readonly NetworkInput Input = new NetworkInput();
        public readonly LaneNetwork Lanes;
        public readonly TrafficNetwork Traffic;
        public readonly int[] TrafficLaneOf;

        /// <summary>The pieces built, by segment (rail and footways left out, as a motorway clip has none).</summary>
        public readonly List<OsmStreetPiece> SegmentPiece = new List<OsmStreetPiece>();

        /// <summary>How many segment ends meet at each node.</summary>
        public readonly int[] NodeDegree;

        static readonly Dictionary<string, ImportedJunction> s_Loaded = new Dictionary<string, ImportedJunction>();

        /// <summary>The fixture's import, made once per test run.</summary>
        public static ImportedJunction Of(string name) => Of(name, SideOf(name));

        /// <summary>The clips cut where traffic keeps left (#1238: Kent); the others keep right.</summary>
        static readonly HashSet<string> s_LeftHand = new HashSet<string>(StringComparer.Ordinal)
        {
            "split-a2-roundabout-strood", "teardrop-m2-strood", "gyratory-m20-j9-ashford", "widening-a2070-ashford", "dual-end-m20-ashford", "loop-knot-m20-ashford",
            "loop-stub-m25-m26-chevening", "lane-drop-m20-ashford", "loop-meet-m20-ashford",
        };

        /// <summary>The side traffic keeps to where a clip was cut.</summary>
        public static TrafficSide SideOf(string name) => s_LeftHand.Contains(name) ? TrafficSide.Left : TrafficSide.Right;

        /// <summary>The fixture's import with traffic on the left or the right, made once per test run.</summary>
        public static ImportedJunction Of(string name, bool leftHand) => Of(name, leftHand ? TrafficSide.Left : TrafficSide.Right);

        /// <summary>The fixture's import with traffic on the given side, made once per test run (#1238: the Kent clips drive on the left).</summary>
        public static ImportedJunction Of(string name, TrafficSide side)
        {
            lock (s_Loaded)
            {
                string key = side == TrafficSide.Left ? "left:" + name : name;
                if (!s_Loaded.TryGetValue(key, out ImportedJunction j)) s_Loaded[key] = j = new ImportedJunction(name, 0, side);
                return j;
            }
        }

        /// <summary>
        /// The fixture imported with one OSM way's pieces left out of the roads built, as if the road editor had refused
        /// them; OSM's side of the route checks still has them. For tests of the checks themselves.
        /// </summary>
        public static ImportedJunction Without(string name, long wayId) => new ImportedJunction(name, wayId);

        /// <summary>Every clip in the folder, by name, in order.</summary>
        public static IEnumerable<string> Names() =>
            Directory.GetFiles(Folder, "*.osm").Select(Path.GetFileNameWithoutExtension).OrderBy(n => n, StringComparer.Ordinal);

        ImportedJunction(string name, long leaveOut = 0, TrafficSide side = TrafficSide.Right)
        {
            Name = name;
            Side = side;
            Input.Side = side;
            string path = Path.Combine(Folder, name + ".osm");
            ReadBounds(path, out double south, out double west, out double north, out double east);
            CentreLatitude = (south + north) * 0.5;
            CentreLongitude = (west + east) * 0.5;
            Min = OsmStreetNetwork.Project(CentreLatitude, CentreLongitude, west, south);
            Max = OsmStreetNetwork.Project(CentreLatitude, CentreLongitude, east, north);
            Streets = OsmStreetNetwork.Load(path, CentreLatitude, CentreLongitude, Min, Max, leftHandTraffic: side == TrafficSide.Left);

            var sections = new OsmStreetSections();
            var nodes = new List<NVector2>();
            int NodeAt(NVector2 p, int level)
            {
                for (int i = 0; i < nodes.Count; i++)
                {
                    if (NVector2.Distance(nodes[i], p) <= Snap) return i;
                }

                nodes.Add(p);
                Input.Nodes.Add(new NetworkInput.Node { Position = new float3(p.X, level * LevelHeight, p.Y) });
                return nodes.Count - 1;
            }

            foreach (OsmStreetPiece piece in Streets.Pieces)
            {
                if (!IsStreet(piece) || piece.WayId == leaveOut) continue;
                int start = NodeAt(piece.A, piece.StartLevel), end = NodeAt(piece.D, piece.EndLevel);
                if (start == end) continue;
                float ya = piece.StartLevel * LevelHeight, yd = piece.EndLevel * LevelHeight;
                Input.Segments.Add(new NetworkInput.Segment
                {
                    Key = (ulong)(Input.Segments.Count + 1),
                    Start = start,
                    End = end,
                    Curve = new Bezier3(At(piece.A, ya), At(piece.B, math.lerp(ya, yd, 1f / 3f)), At(piece.C, math.lerp(ya, yd, 2f / 3f)), At(piece.D, yd)),
                    Section = sections.For(piece.Profile),
                    Tunnel = piece.Tunnel,
                });
                SegmentPiece.Add(piece);
            }

            NodeDegree = new int[Input.Nodes.Count];
            foreach (NetworkInput.Segment s in Input.Segments)
            {
                NodeDegree[s.Start]++;
                NodeDegree[s.End]++;
            }

            Input.ShapeJunctions();
            Lanes = LaneNetworkBuilder.Build(Input);
            TrafficNetworkAdapter.Result built = TrafficNetworkAdapter.Build(Lanes);
            Traffic = built.Network;
            TrafficLaneOf = built.TrafficLane;
        }

        static float3 At(NVector2 p, float y) => new float3(p.X, y, p.Y);

        static bool IsStreet(OsmStreetPiece piece) => piece.Profile != null && piece.Profile.Rail == null && piece.Profile.Class != RoadClass.Footway;

        static void ReadBounds(string path, out double south, out double west, out double north, out double east)
        {
            using XmlReader xml = XmlReader.Create(path, new XmlReaderSettings { IgnoreWhitespace = true, DtdProcessing = DtdProcessing.Ignore });
            while (xml.Read())
            {
                if (xml.NodeType != XmlNodeType.Element || xml.Name != "bounds") continue;
                south = double.Parse(xml.GetAttribute("minlat"), CultureInfo.InvariantCulture);
                west = double.Parse(xml.GetAttribute("minlon"), CultureInfo.InvariantCulture);
                north = double.Parse(xml.GetAttribute("maxlat"), CultureInfo.InvariantCulture);
                east = double.Parse(xml.GetAttribute("maxlon"), CultureInfo.InvariantCulture);
                return;
            }

            throw new InvalidDataException(path + ": no <bounds>");
        }

        // ---------------------------------------------------------------- the street network: joins and arms

        /// <summary>
        /// Where OSM joins ways (a node two or more ways share, or a way's node another way ends at) inside the box,
        /// read from the clip itself; each with how many way ends meet there.
        /// </summary>
        public List<(long node, NVector2 at, int arms)> OsmJoins()
        {
            var positions = new Dictionary<long, NVector2>();
            var ways = new List<(List<long> nodes, bool street)>();
            using (XmlReader xml = XmlReader.Create(Path.Combine(Folder, Name + ".osm"), new XmlReaderSettings { IgnoreWhitespace = true, DtdProcessing = DtdProcessing.Ignore }))
            {
                List<long> current = null;
                while (xml.Read())
                {
                    if (xml.NodeType == XmlNodeType.Element && xml.Name == "node")
                    {
                        long id = long.Parse(xml.GetAttribute("id"), CultureInfo.InvariantCulture);
                        double lat = double.Parse(xml.GetAttribute("lat"), CultureInfo.InvariantCulture);
                        double lon = double.Parse(xml.GetAttribute("lon"), CultureInfo.InvariantCulture);
                        positions[id] = OsmStreetNetwork.Project(CentreLatitude, CentreLongitude, lon, lat);
                    }
                    else if (xml.NodeType == XmlNodeType.Element && xml.Name == "way")
                    {
                        current = new List<long>();
                        ways.Add((current, true));
                    }
                    else if (xml.NodeType == XmlNodeType.Element && xml.Name == "nd" && current != null)
                    {
                        current.Add(long.Parse(xml.GetAttribute("ref"), CultureInfo.InvariantCulture));
                    }
                }
            }

            // Arms at each node: an end of a way is one arm, a node in a way's middle two.
            var arms = new Dictionary<long, int>();
            var uses = new Dictionary<long, int>();
            foreach ((List<long> list, bool _) in ways)
            {
                for (int i = 0; i < list.Count; i++)
                {
                    long n = list[i];
                    uses[n] = uses.TryGetValue(n, out int u) ? u + 1 : 1;
                    arms[n] = (arms.TryGetValue(n, out int a) ? a : 0) + (i == 0 || i == list.Count - 1 ? 1 : 2);
                }
            }

            var joins = new List<(long, NVector2, int)>();
            foreach (KeyValuePair<long, int> kv in uses.OrderBy(kv => kv.Key))
            {
                if (kv.Value < 2 || !positions.TryGetValue(kv.Key, out NVector2 p)) continue;
                if (p.X < Min.X || p.X > Max.X || p.Y < Min.Y || p.Y > Max.Y) continue;
                if (arms[kv.Key] < 2) continue;
                joins.Add((kv.Key, p, arms[kv.Key]));
            }

            return joins;
        }

        /// <summary>One segment end at a node: its OSM way and kind, whether traffic arrives by it, and its car lanes that way.</summary>
        public struct Arm
        {
            public long WayId;
            public string Highway;
            public bool Arriving;
            public int Lanes;
            public int Level;
        }

        /// <summary>How far a built junction may stand from OSM's node, metres: moved so the roads' driving lanes sit on OSM's lines (#1252).</summary>
        public const float PlacedSnap = 4f;

        /// <summary>The arms of the built node at OSM's node <paramref name="osmNode"/> (the nearest within <see cref="PlacedSnap"/>); empty when none stands there.</summary>
        public List<Arm> ArmsAt(long osmNode)
        {
            var arms = new List<Arm>();
            foreach ((long node, NVector2 at, int _) in OsmJoins())
            {
                if (node != osmNode) continue;
                int n = NodeNear(at, PlacedSnap);
                if (n < 0) break;
                for (int s = 0; s < Input.Segments.Count; s++)
                {
                    NetworkInput.Segment seg = Input.Segments[s];
                    if (seg.Start != n && seg.End != n) continue;
                    int forward = 0, backward = 0;
                    foreach (LaneSpec lane in seg.Section.Lanes)
                    {
                        if (lane.Type != LaneType.Driving) continue;
                        if (lane.Direction == LaneDirection.Forward) forward++;
                        if (lane.Direction == LaneDirection.Backward) backward++;
                    }

                    bool arriving = seg.End == n ? forward > 0 : backward > 0;
                    OsmStreetPiece piece = SegmentPiece[s];
                    arms.Add(new Arm
                    {
                        WayId = piece.WayId,
                        Highway = piece.Profile.Highway,
                        Arriving = arriving,
                        Lanes = seg.End == n ? (arriving ? forward : backward) : (arriving ? backward : forward),
                        Level = seg.End == n ? piece.EndLevel : piece.StartLevel,
                    });
                }

                break;
            }

            return arms;
        }

        /// <summary>The total turn, degrees, along the pieces of OSM way <paramref name="wayId"/> (signed, left positive), from their fitted curves.</summary>
        public float TurnAlong(long wayId)
        {
            var points = new List<NVector2>();
            foreach (OsmStreetPiece p in Streets.Pieces)
            {
                if (p.WayId != wayId) continue;
                for (int k = 0; k <= 16; k++)
                {
                    NVector2 q = OsmStreetNetwork.Bezier(p.A, p.B, p.C, p.D, k / 16f);
                    if (points.Count == 0 || NVector2.Distance(points[points.Count - 1], q) > 0.01f) points.Add(q);
                }
            }

            double total = 0;
            for (int i = 2; i < points.Count; i++)
            {
                NVector2 d1 = points[i - 1] - points[i - 2], d2 = points[i] - points[i - 1];
                total += Math.Atan2(d1.X * d2.Y - d1.Y * d2.X, NVector2.Dot(d1, d2));
            }

            return (float)(total * 180.0 / Math.PI);
        }

        /// <summary>The node of the built network nearest <paramref name="at"/>, within <paramref name="within"/> metres; -1 for none.</summary>
        public int NodeNear(NVector2 at, float within)
        {
            int best = -1;
            float bestD = within;
            for (int i = 0; i < Input.Nodes.Count; i++)
            {
                float3 p = Input.Nodes[i].Position;
                float d = NVector2.Distance(new NVector2(p.x, p.z), at);
                if (d <= bestD)
                {
                    best = i;
                    bestD = d;
                }
            }

            return best;
        }

        /// <summary>
        /// OSM's joins the network lost: a join of two or more arms inside the box (clear of its edge) with no node of
        /// two or more segment ends near it, where the pieces meeting there would have joined. Near: within the
        /// import's junction merge (<see cref="OsmStreetNetwork.MinPiece"/>) and its tolerance.
        /// </summary>
        public List<string> LostJoins()
        {
            var lost = new List<string>();
            float reach = OsmStreetNetwork.MinPiece + 2f * OsmStreetNetwork.Tolerance;
            foreach ((long node, NVector2 at, int arms) in OsmJoins())
            {
                if (AtEdge(at.X, at.Y)) continue;
                bool joined = false;
                for (int i = 0; i < Input.Nodes.Count && !joined; i++)
                {
                    float3 p = Input.Nodes[i].Position;
                    joined = NodeDegree[i] >= 2 && NVector2.Distance(new NVector2(p.x, p.z), at) <= reach;
                }

                if (!joined) lost.Add(string.Format(CultureInfo.InvariantCulture, "OSM node {0} ({1} arms) at {2:0},{3:0}", node, arms, at.X, at.Y));
            }

            return lost;
        }

        /// <summary>
        /// A road that stops short of another: a node only one segment reaches (a dead end), clear of the box's edge,
        /// within a lane's width of another node on its level. OSM's own side-by-side ways (both going on) are not one.
        /// </summary>
        public List<string> NearMisses(float within = 3.5f)
        {
            var misses = new List<string>();
            for (int a = 0; a < Input.Nodes.Count; a++)
            {
                for (int b = a + 1; b < Input.Nodes.Count; b++)
                {
                    if ((NodeDegree[a] != 1 && NodeDegree[b] != 1) || NodeAtEdge(a) || NodeAtEdge(b)) continue;
                    float3 pa = Input.Nodes[a].Position, pb = Input.Nodes[b].Position;
                    if (math.abs(pa.y - pb.y) > 0.5f) continue; // on other levels
                    float d = math.distance(pa.xz, pb.xz);
                    if (d <= within) misses.Add(string.Format(CultureInfo.InvariantCulture, "nodes {0} and {1} {2:0.0} m apart at {3:0},{4:0}", a, b, d, pa.x, pa.z));
                }
            }

            return misses;
        }

        // ---------------------------------------------------------------- lanes: a turn in and out

        static bool IsCarLane(in NetLane lane) =>
            (lane.Type == LaneType.Driving || lane.Type == LaneType.Bus) && (lane.Allowed & VehicleMask.Car) != 0 && lane.Direction != LaneDirection.Both;

        /// <summary>How near the box's edge a node is the clip's own end (the map edge in the game), metres.</summary>
        public const float Edge = 20f;

        /// <summary>Whether a point is within <see cref="Edge"/> of the box's edge, where the clip cut the roads.</summary>
        public bool AtEdge(float x, float z) => x - Min.X < Edge || Max.X - x < Edge || z - Min.Y < Edge || Max.Y - z < Edge;

        bool NodeAtEdge(int node) => AtEdge(Input.Nodes[node].Position.x, Input.Nodes[node].Position.z);

        /// <summary>A node where two or more segments meet, clear of the box's edge (where the clip cut ways that met beyond it).</summary>
        bool IsThroughNode(int junction)
        {
            if (junction < 0 || junction >= Lanes.Junctions.Length) return false;
            int node = Lanes.Junctions[junction].Node;
            return NodeDegree[node] >= 2 && !NodeAtEdge(node);
        }

        /// <summary>
        /// Car lanes no turn leaves at a node where two or more segments meet, and lanes no turn enters there (the
        /// audit's lane-no-exit and lane-no-entry). A dead end (one segment: the clip's edge or a real end) is fine.
        /// </summary>
        public (List<string> noExit, List<string> noEntry) LaneEnds()
        {
            var entered = new int[Lanes.Lanes.Length];
            foreach (NetTurn t in Lanes.Turns)
            {
                if (t.To >= 0 && (t.Allowed & VehicleMask.Car) != 0) entered[t.To]++;
            }

            var noExit = new List<string>();
            var noEntry = new List<string>();
            for (int i = 0; i < Lanes.Lanes.Length; i++)
            {
                NetLane lane = Lanes.Lanes[i];
                if (!IsCarLane(lane)) continue;
                int leaving = 0;
                foreach (int t in Lanes.TurnsFrom(i))
                {
                    if ((Lanes.Turns[t].Allowed & VehicleMask.Car) != 0) leaving++;
                }

                if (leaving == 0 && IsThroughNode(lane.ToJunction)) noExit.Add(Describe(i, lane.Curve.D));
                if (!lane.Pocket && entered[i] == 0 && IsThroughNode(lane.FromJunction)) noEntry.Add(Describe(i, lane.Curve.A));
            }

            return (noExit, noEntry);
        }

        string Describe(int lane, float3 at)
        {
            NetLane l = Lanes.Lanes[lane];
            OsmStreetPiece piece = SegmentPiece[l.Segment];
            return string.Format(CultureInfo.InvariantCulture, "lane {0} of segment {1} (way {2}, {3}) at {4:0},{5:0}",
                l.Index, l.Segment, piece.WayId, piece.Profile.Highway, at.x, at.z);
        }

        // ---------------------------------------------------------------- routes OSM joins

        /// <summary>A place routes start or end at: OSM's road graph node, the game's junction there, the car lanes leaving and arriving.</summary>
        public sealed class Place
        {
            public int Osm, Junction;
            public float X, Z;

            /// <summary>Where a road enters or leaves the clip (one segment, at the box's edge) rather than an exit or entry inside.</summary>
            public bool ClipEnd;

            public readonly List<int> Departs = new List<int>(), Arrives = new List<int>();
        }

        OsmRoadGraph m_Osm;
        List<Place> m_Places;

        /// <summary>
        /// The places routes are asked between: where a road leaves the clip or ends, and the motorway's exits and entries
        /// (a slip road meeting another road, <see cref="OsmRoadGraph.ExitsAndEntries"/>), each with the game's junction
        /// there; and OSM's roads by their one-way rules (<see cref="OsmRoadGraph"/>, as the audit reads them), every
        /// piece OSM gives whether built or not.
        /// </summary>
        public List<Place> Places(out OsmRoadGraph osm)
        {
            if (m_Places != null)
            {
                osm = m_Osm;
                return m_Places;
            }

            osm = m_Osm = new OsmRoadGraph(GraphSnap);
            var ends = new Dictionary<int, int>();
            foreach (OsmStreetPiece piece in Streets.Pieces)
            {
                if (!IsStreet(piece)) continue;
                OsmStreetProfile p = piece.Profile;
                bool forward = false, backward = false;
                foreach (OsmLane lane in p.Lanes)
                {
                    if (lane.Type != LaneType.Driving) continue;
                    forward |= lane.Direction != LaneDirection.Backward;
                    backward |= lane.Direction != LaneDirection.Forward;
                }

                if (!forward && !backward) continue;
                osm.Add(piece.A.X, piece.A.Y, piece.D.X, piece.D.Y, forward, backward, ImportCurves.IsRamp(p.Highway), noTurningRound: LaneNetworkBuilder.NoTurningRound(p.Class));
                foreach (NVector2 e in new[] { piece.A, piece.D })
                {
                    int n = osm.Node(e.X, e.Y);
                    ends[n] = ends.TryGetValue(n, out int c) ? c + 1 : 1;
                }
            }

            var chosen = new SortedSet<int>(osm.ExitsAndEntries(Min.X, Min.Y, Max.X, Max.Y, Edge));
            foreach (KeyValuePair<int, int> kv in ends)
            {
                if (kv.Value == 1) chosen.Add(kv.Key);
            }

            var places = new List<Place>();
            var byJunction = new Dictionary<int, Place>();
            foreach (int n in chosen)
            {
                int j = JunctionNear(osm.X(n), osm.Z(n));
                if (j < 0 || byJunction.ContainsKey(j)) continue;
                var place = new Place { Osm = n, Junction = j, X = osm.X(n), Z = osm.Z(n) };
                place.ClipEnd = ends.TryGetValue(n, out int count) && count == 1 && AtEdge(place.X, place.Z);
                byJunction[j] = place;
                places.Add(place);
            }

            for (int i = 0; i < Traffic.Lanes.Count; i++)
            {
                Lane lane = Traffic.Lanes[i];
                if (lane.PocketOf >= 0 || !TrafficNetwork.Allows(lane, TravelMode.Car)) continue;
                if (byJunction.TryGetValue(lane.From, out Place leaving)) leaving.Departs.Add(i);
                if (byJunction.TryGetValue(lane.To, out Place coming)) coming.Arrives.Add(i);
            }

            return m_Places = places;
        }

        /// <summary>
        /// Routes the pathfinder finds from no lane to any where OSM's roads, by their one-way rules, join two places
        /// (<see cref="Places"/>). Also counts the pairs OSM joins.
        /// </summary>
        public List<string> MissingRoutes(out int joined)
        {
            List<Place> places = Places(out OsmRoadGraph osm);
            var finder = new Pathfinder(Traffic);
            var missing = new List<string>();
            joined = 0;
            foreach (Place a in places)
            {
                bool[] reach = osm.Reach(a.Osm);
                foreach (Place b in places)
                {
                    if (a == b || !reach[b.Osm] || a.Departs.Count == 0 || b.Arrives.Count == 0) continue;
                    joined++;
                    if (!a.Departs.Any(start => AnyRoute(finder, start, b.Arrives))) missing.Add(Pair(a, b));
                }
            }

            return missing;
        }

        /// <summary>
        /// Lanes a car can't reach a place from where OSM joins it: from every car lane entering the clip at its edge
        /// (a car may come in on any lane, and changes lanes for its exit), to every place OSM's roads reach from there.
        /// Also counts the lanes and places tried.
        /// </summary>
        public List<string> LanesWithoutRoutes(out int tried)
        {
            List<Place> places = Places(out OsmRoadGraph osm);
            var finder = new Pathfinder(Traffic);
            var missing = new List<string>();
            tried = 0;
            foreach (Place a in places)
            {
                if (!a.ClipEnd) continue;
                bool[] reach = osm.Reach(a.Osm);
                foreach (Place b in places)
                {
                    if (a == b || !reach[b.Osm] || b.Arrives.Count == 0) continue;
                    foreach (int start in a.Departs)
                    {
                        tried++;
                        if (!AnyRoute(finder, start, b.Arrives)) missing.Add(string.Format(CultureInfo.InvariantCulture, "lane {0} of {1}", start, Pair(a, b)));
                    }
                }
            }

            return missing;
        }

        static string Pair(Place a, Place b) => string.Format(CultureInfo.InvariantCulture, "{0:0},{1:0} to {2:0},{3:0}", a.X, a.Z, b.X, b.Z);

        bool AnyRoute(Pathfinder finder, int start, List<int> to)
        {
            foreach (int end in to)
            {
                if (finder.Find(TravelMode.Car, RouteSpeed, start, 0f, end, Traffic.Lanes[end].Length) != null) return true;
            }

            return false;
        }

        int JunctionNear(float x, float z)
        {
            int best = -1;
            float bestD = PlaceSnap;
            for (int j = 0; j < Lanes.Junctions.Length; j++)
            {
                float3 p = Lanes.Junctions[j].Position;
                float d = math.distance(p.xz, new float2(x, z));
                if (d < bestD)
                {
                    best = j;
                    bestD = d;
                }
            }

            return best;
        }

        // ---------------------------------------------------------------- signals

        /// <summary>
        /// Diverges and merges of the motorway network with signals (#1243): nodes of three one-way motorway or trunk
        /// arms (links included), one in and two out or two in and one out, whose junction is signalled.
        /// </summary>
        public List<string> SignalledDivergesAndMerges(out int checkedNodes)
        {
            var found = new List<string>();
            checkedNodes = 0;
            foreach (NetJunction junction in Lanes.Junctions)
            {
                int node = junction.Node;
                if (NodeDegree[node] != 3 || NodeAtEdge(node)) continue;
                int ins = 0, outs = 0;
                bool motorway = true;
                for (int s = 0; s < Input.Segments.Count && motorway; s++)
                {
                    NetworkInput.Segment seg = Input.Segments[s];
                    if (seg.Start != node && seg.End != node) continue;
                    // By OSM's kind, not the section's class, so links count whatever class they are built with (#1244).
                    string highway = SegmentPiece[s].Profile.Highway;
                    motorway = highway == "motorway" || highway == "motorway_link" || highway == "trunk" || highway == "trunk_link";
                    bool forward = false, backward = false;
                    foreach (LaneSpec lane in seg.Section.Lanes)
                    {
                        if (lane.Type != LaneType.Driving) continue;
                        forward |= lane.Direction == LaneDirection.Forward;
                        backward |= lane.Direction == LaneDirection.Backward;
                    }

                    if (forward == backward) motorway = false; // two-way, or no driving lane
                    bool arriving = seg.End == node ? forward : backward;
                    if (arriving) ins++;
                    else outs++;
                }

                if (!motorway || !((ins == 1 && outs == 2) || (ins == 2 && outs == 1))) continue;
                checkedNodes++;
                if (junction.Control == Core.Roads.Lanes.IntersectionControl.Signal)
                {
                    float3 p = junction.Position;
                    found.Add(string.Format(CultureInfo.InvariantCulture, "{0} at {1:0},{2:0}", ins == 1 ? "diverge" : "merge", p.x, p.z));
                }
            }

            return found;
        }
    }
}
