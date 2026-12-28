using System.Collections.Generic;
using OpenSquare.Core.Setup;
using Unity.Mathematics;

namespace OpenSquare.Core.Roads.Lanes
{
    /// <summary>
    /// Everything the lane builder needs about the road graph, with no ECS
    /// types, so the model can be built and tested on its own. The ECS adapter
    /// (Simulation/Roads/LaneNetworkSystem) fills it from the road entities.
    /// </summary>
    public sealed class NetworkInput
    {
        public sealed class Segment
        {
            /// <summary>Stable identity of the segment (entity index and version).</summary>
            public ulong Key;

            /// <summary>Indices into <see cref="Nodes"/>.</summary>
            public int Start;
            public int End;

            public Bezier3 Curve;
            public float StartTrim;
            public float EndTrim;
            public CrossSection Section;

            /// <summary>The sides its traffic keeps to where they are its own (#1729, <see cref="SegmentSides"/>); null for the map's.</summary>
            public TrafficSides? Sides;

            /// <summary>
            /// The segment runs in a road tunnel: its traffic keeps to its lanes and
            /// keeps longer gaps (<see cref="Underground.TunnelRules"/>). The whole
            /// segment counts while tunnel stretches are not split from their approaches.
            /// </summary>
            public bool Tunnel;

            /// <summary>The road lies on the ground, whatever heights its curve has (#1329: it follows the terrain and is no landmark's deck): traffic on it is drawn on the ground.</summary>
            public bool OnSurface;

            /// <summary>
            /// The segment is a landmark's deck, which the game does not draw (#591): its line is the model's running
            /// surface, so traffic on it is drawn at the line, not a road's paving above it (#1746).
            /// </summary>
            public bool ModelDeck;

            /// <summary>
            /// The heavy-traffic ban on the segment (issue #167, <see cref="Core.Traffic.LorryBans"/>):
            /// its own or its district's, whichever is stricter. Its lanes lose lorries
            /// (<see cref="Core.Traffic.LorryBan.All"/>) or take them for access only.
            /// </summary>
            public Core.Traffic.LorryBan Lorries;

            /// <summary>
            /// A road tunnel's dangerous-goods category (issue #235, <see cref="Underground.TunnelDangerousGoods"/>),
            /// resolved: its lanes are closed to the loads it keeps out. <see cref="Underground.TunnelAdr.Auto"/>
            /// or <see cref="Underground.TunnelAdr.A"/> (and any segment not in a tunnel): no restriction.
            /// </summary>
            public Underground.TunnelAdr DangerousGoods;

            /// <summary>In a two-deck tunnel (#1679): where each carriageway runs, and the tallest vehicle let in; null for every other road.</summary>
            public Underground.DeckLayout Decks;

            /// <summary>On a stress ribbon bridge (#1765): how its deck hangs below its curve, which everybody on it follows; null for every other road.</summary>
            public HungDeck Hung;

            /// <summary>
            /// The vehicles a modal filter stops where the segment meets its start node and its
            /// end node (issue #168, <see cref="ModalFilters"/>); none for no filter.
            /// </summary>
            public VehicleMask FilterAtStart;
            public VehicleMask FilterAtEnd;

            /// <summary>
            /// What drivers are asked to keep on it, m/s (issue #591: a landmark bridge's
            /// advisory speed in wind, below its limit); road traffic takes it as its target
            /// as on a tight curve. 0 for none; railway track keeps its limit.
            /// </summary>
            public float AdvisorySpeed;

            /// <summary>The tram stops standing in it or beside it, whose capes, islands and platforms move its lanes (#1286, <see cref="Transit.TramStopShape"/>); null for none.</summary>
            public List<Transit.StopOnStreet> Stops;

            /// <summary>The parking lanes drawn stops take on it, where no car parks (#1403, C9); null for none.</summary>
            public List<Transit.ParkingTaken> ParkingTaken;

            /// <summary>The tram tracks buses use along island stops they call at (#1558, C2); null for none.</summary>
            public List<Transit.BusTrack> BusTracks;

            /// <summary>The road raised to kerbside tram stops on it, where cars and buses slow (#1562, C1); null for none.</summary>
            public List<Transit.RaisedRoad> RaisedRoads;

            /// <summary>The tunnel entrances on it that trains slow down for (#1679), by shares of its length; null for none.</summary>
            public List<Underground.SlowMouth> Mouths;

            /// <summary>
            /// The section as built where works close some of its tracks (#1679), which <see cref="Section"/> then
            /// lacks: trains on the wrong line still find their track straight on through the works. Null otherwise.
            /// </summary>
            public CrossSection Built;
        }

        public sealed class Node
        {
            public float3 Position;

            /// <summary>Junction outline from the road editor, counter-clockwise; null to compute it here.</summary>
            public List<float2> Outline;

            /// <summary>What the player set at this junction; null for the game's own choices.</summary>
            public JunctionInput Junction;

            /// <summary>Hatched islands painted over the junction (#1406), as outlines on the map; null for none. Turns that cross one are closed.</summary>
            public List<float2[]> Hatched;
        }

        public readonly List<Segment> Segments = new List<Segment>();
        public readonly List<Node> Nodes = new List<Node>();
        public TrafficSide Side = TrafficSide.Right;

        /// <summary>The track trams keep to on a road with track both ways; normally the road's side.</summary>
        public TrafficSide TramSide = TrafficSide.Right;

        /// <summary>The side traffic keeps to on a segment (#1729).</summary>
        public TrafficSide SideOf(Segment segment) => segment.Sides?.Road ?? Side;

        /// <summary>The track trams keep to on a segment (#1729).</summary>
        public TrafficSide TramSideOf(Segment segment) => segment.Sides?.Tram ?? TramSide;

        /// <summary>The <c>RoadNetwork.Version</c> this input was read from.</summary>
        public uint RoadVersion;

        /// <summary>
        /// Sets every segment's trims and every node's outline from the widths of the
        /// roads that meet, as the road editor does. For inputs made by hand (tests,
        /// imports); the editor's own data already has them.
        /// </summary>
        public void ShapeJunctions()
        {
            var endsAt = new List<(Segment segment, bool atStart)>[Nodes.Count];
            var armsAt = new List<IntersectionGeometry.Arm>[Nodes.Count];
            for (int n = 0; n < Nodes.Count; n++)
            {
                endsAt[n] = new List<(Segment, bool)>();
                armsAt[n] = new List<IntersectionGeometry.Arm>();
            }

            foreach (Segment s in Segments)
            {
                endsAt[s.Start].Add((s, true));
                endsAt[s.End].Add((s, false));
            }

            for (int n = 0; n < Nodes.Count; n++)
            {
                bool ownSides = endsAt[n].Exists(e => e.segment.Sides.HasValue); // #1729
                foreach ((Segment s, bool atStart) in endsAt[n])
                {
                    armsAt[n].Add(LaneNetworkBuilder.WithRunning(IntersectionGeometry.WithTram(new IntersectionGeometry.Arm
                    {
                        Centre = IntersectionGeometry.Sample(s.Curve, !atStart),
                        LeftHalfWidth = s.Section.HalfWidth,
                        RightHalfWidth = s.Section.HalfWidth,
                        TrackRadius = TrackJunctionRoom.RadiusOf(s.Section), // #1154
                        SwitchRadius = TrackJunctionRoom.SwitchRadiusOf(s.Section), // #1147
                    }, atStart ? s.Section : s.Section.Reversed()), this, s, atStart, ownSides)); // tram corners (#1258), tracks that change sides (#1729)
                }
            }

            for (int n = 0; n < Nodes.Count; n++) LaneNetworkBuilder.AddSides(this, endsAt[n], armsAt[n]); // roads that change side (#1729)

            for (int n = 0; n < Nodes.Count; n++)
            {
                List<(Segment segment, bool atStart)> ends = endsAt[n];
                var arms = new List<IntersectionGeometry.Arm>(armsAt[n]);
                for (int i = 0; i < arms.Count; i++)
                {
                    // A short piece of street with a junction at its other end too (#1290).
                    (Segment s, bool atStart) = ends[i];
                    int far = atStart ? s.End : s.Start;
                    IntersectionGeometry.Arm arm = arms[i];
                    arm.FarRoom = IntersectionGeometry.FarRoom(armsAt[far], endsAt[far].IndexOf((s, !atStart)));
                    arms[i] = arm;
                }

                IntersectionGeometry.Result shape = IntersectionGeometry.Compute(arms);
                for (int i = 0; i < ends.Count; i++)
                {
                    if (ends[i].atStart)
                    {
                        ends[i].segment.StartTrim = shape.Trims[i];
                    }
                    else
                    {
                        ends[i].segment.EndTrim = shape.Trims[i];
                    }
                }

                Nodes[n].Outline = shape.Polygon;
            }
        }
    }

    /// <summary>
    /// The lane network: lanes, turns through junctions, the conflicts between
    /// turns, movements, and how each junction is controlled. Derived data,
    /// rebuilt from the road graph whenever it changes, in a deterministic order.
    /// Movement code (traffic, pathfinding) reads it and never changes it; it
    /// is the interface between roads and traffic. Flat arrays of plain structs,
    /// so they copy straight into NativeArrays or blobs for jobs.
    /// </summary>
    public sealed class LaneNetwork
    {
        public uint RoadVersion;

        /// <summary>The map's side; <see cref="SideOf"/> tells a segment's.</summary>
        public TrafficSide Side;

        /// <summary>The side traffic keeps to on each input segment (#1729); null where every one has the map's.</summary>
        public TrafficSide[] SegmentSides;

        /// <summary>The side traffic keeps to on an input segment (#1729).</summary>
        public TrafficSide SideOf(int segment) =>
            SegmentSides != null && segment >= 0 && segment < SegmentSides.Length ? SegmentSides[segment] : Side;

        public NetLane[] Lanes;
        public NetTurn[] Turns;

        /// <summary>Turn indices grouped by the lane they leave from (see <see cref="NetLane.TurnStart"/>).</summary>
        public int[] LaneTurns;

        /// <summary>Turn indices, grouped per turn (see <see cref="NetTurn.ConflictStart"/>).</summary>
        public int[] Conflicts;

        public NetMovement[] Movements;
        public NetArm[] Arms;
        public NetJunction[] Junctions;
        public float2[] Outlines;
        public SignalStage[] Stages;

        /// <summary>First lane of each input segment: lanes of segment s are SegmentLaneStart[s] .. SegmentLaneStart[s + 1].</summary>
        public int[] SegmentLaneStart;

        /// <summary>
        /// How each input segment is rebuilt round the tram stops in it (#1286), null for one that is not.
        /// The lanes above are the street's own, as if it had no stop, so nothing at its ends changes;
        /// the paths traffic moves on bend with the shape (<see cref="TrafficNetworkAdapter"/>).
        /// </summary>
        public Transit.TramStopShape[] StopShapes;

        /// <summary>The decks of each input segment in a two-deck tunnel (#1679), null for one that is not; null when no road has them.</summary>
        public Underground.DeckLayout[] Decks;

        /// <summary>The parking lanes drawn stops take on each input segment (#1403, C9, <see cref="Transit.StreetStopParking"/>), null for one without.</summary>
        public Transit.ParkingTaken[][] ParkingTaken;

        /// <summary>The tram tracks buses use along island stops on each input segment (#1558, <see cref="Transit.StreetStopBuses"/>), null for one without.</summary>
        public Transit.BusTrack[][] BusTracks;

        /// <summary>The road raised to kerbside tram stops on each input segment (#1562), null for one without.</summary>
        public Transit.RaisedRoad[][] RaisedRoads;

        /// <summary>The tunnel entrances trains slow down for on each input segment (#1679), by shares of its lanes' length, null for one without.</summary>
        public Underground.SlowMouth[][] TunnelMouths;

        /// <summary>Whether tram stops stand in or beside each input segment (<see cref="NetworkInput.Segment.Stops"/>): buses do not run on along its track (#1567).</summary>
        public bool[] TramStopsIn;

        /// <summary>Whether each input segment is a landmark's deck (<see cref="NetworkInput.Segment.ModelDeck"/>): its traffic is drawn at its line (#1746).</summary>
        public bool[] ModelDecks;

        public static LaneNetwork Empty => LaneNetworkBuilder.Build(new NetworkInput());

        public int LaneCount => Lanes.Length;

        /// <summary>Turns leaving a lane.</summary>
        public System.ArraySegment<int> TurnsFrom(int lane) => new System.ArraySegment<int>(LaneTurns, Lanes[lane].TurnStart, Lanes[lane].TurnCount);

        public System.ArraySegment<int> ConflictsOf(int turn) => new System.ArraySegment<int>(Conflicts, Turns[turn].ConflictStart, Turns[turn].ConflictCount);

        /// <summary>The lane with this key, or -1.</summary>
        public int FindLane(ulong key)
        {
            for (int i = 0; i < Lanes.Length; i++)
            {
                if (Lanes[i].Key == key)
                {
                    return i;
                }
            }

            return -1;
        }

        /// <summary>The lane closest to p on XZ that allows any of the given users, or -1. t is the curve parameter there.</summary>
        public int NearestLane(float3 p, VehicleMask users, out float t)
        {
            int best = -1;
            float bestSq = float.MaxValue;
            t = 0f;
            for (int i = 0; i < Lanes.Length; i++)
            {
                if ((Lanes[i].Allowed & users) == 0)
                {
                    continue;
                }

                if (Lanes[i].Path == null)
                {
                    float4 b = Lanes[i].Curve.BoundsXZ();
                    float dx = math.max(0f, math.max(b.x - p.x, p.x - b.z));
                    float dz = math.max(0f, math.max(b.y - p.z, p.z - b.w));
                    if (dx * dx + dz * dz > bestSq)
                    {
                        continue;
                    }
                }

                float d = Lanes[i].DistanceSqXZ(p, out float ct);
                if (d < bestSq)
                {
                    bestSq = d;
                    best = i;
                    t = ct;
                }
            }

            return best;
        }

        /// <summary>The junction's signal stage at a movement time (milliseconds since the start of the game), or -1 if unsignalled.</summary>
        public int StageAt(int junction, long movementMs)
        {
            NetJunction j = Junctions[junction];
            if (j.Control != IntersectionControl.Signal || j.StageCount == 0)
            {
                return -1;
            }

            long cycle = 0;
            for (int s = 0; s < j.StageCount; s++)
            {
                cycle += Stages[j.StageStart + s].TotalMs;
            }

            long local = ((movementMs + j.SignalOffsetMs) % cycle + cycle) % cycle;
            for (int s = 0; s < j.StageCount; s++)
            {
                int total = Stages[j.StageStart + s].TotalMs;
                if (local < total)
                {
                    return s;
                }

                local -= total;
            }

            return j.StageCount - 1;
        }
    }
}
