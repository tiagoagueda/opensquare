using System.Collections.Generic;
using OpenSquare.Core.Traffic;
using Unity.Mathematics;
using RoadControl = OpenSquare.Core.Roads.Lanes.IntersectionControl;
using TrafficControl = OpenSquare.Core.Traffic.IntersectionControl;
using TrafficSignalStage = OpenSquare.Core.Traffic.SignalStage;

namespace OpenSquare.Core.Roads.Lanes
{
    /// <summary>
    /// Turns the road code's <see cref="LaneNetwork"/> into the <see cref="TrafficNetwork"/>
    /// that traffic moves on: one intersection per road node, one lane per strip
    /// that something travels along (medians, verges and turn-waiting lanes are
    /// left out), the same turns, junction control and signal stages. Traffic
    /// calls this whenever the road version changes.
    /// </summary>
    public static partial class TrafficNetworkAdapter
    {
        /// <summary>Distance between points of a lane's path, in metres.</summary>
        const float Spacing = 2f;

        public sealed class Result
        {
            public TrafficNetwork Network;

            /// <summary>Traffic lane id of each lane-network lane, or -1 where it has none.</summary>
            public int[] TrafficLane;

            /// <summary>Lane-network lane of each traffic lane.</summary>
            public int[] RoadLane;

            /// <summary>
            /// The input segment each traffic lane runs on, by traffic lane; -1 for one on none (a lift, a way added between
            /// roads). Both lanes of a two-way single track are on its segment: <see cref="TrafficLane"/> names only the one
            /// from its start to its end (#2130).
            /// </summary>
            public int[] Segments(LaneNetwork lanes)
            {
                var segments = new int[Network.Lanes.Count];
                for (int lane = 0; lane < segments.Length; lane++)
                {
                    int road = lane < RoadLane.Length ? RoadLane[lane] : -1;
                    segments[lane] = (uint)road < (uint)lanes.Lanes.Length ? lanes.Lanes[road].Segment : -1;
                }

                return segments;
            }
        }

        /// <summary>The time-gap factor in road tunnels: the ruleset's <c>headway</c> share, never below the open road's.</summary>
        public static float TunnelHeadwayFactor(Underground.TunnelRules rules) =>
            rules == null ? 1f : math.clamp(rules.HeadwayBp / 10_000f, 1f, 3f);

        /// <param name="roundaboutEntriesGiveWay">
        /// The ruleset's roundabout rule: true (the usual rule) when traffic entering a
        /// roundabout gives way to traffic on it; false for the old rule where the ring
        /// gives way to entries, whatever <paramref name="priority"/> says.
        /// </param>
        /// <summary>Flipped in the key of a two-way track's lane the other way (flipped, not set: keys are hashes, and half have it already), so a rebuild finds each again (<see cref="Lane.RoadId"/>).</summary>
        public const ulong ReverseKeyBit = 1UL << 62;

        /// <param name="turnOnRed">The ruleset's <c>turn_on_red</c>; the near side follows the lanes' traffic side.</param>
        /// <param name="lifts">Street lifts to join to the walking network (<see cref="StreetLiftLinks"/>), or null.</param>
        /// <param name="halfMap">Half the map's size each way, metres, for the trams' way back beyond its edge (<see cref="TramEdgeLinks"/>, #1323); none: no edge.</param>
        /// <param name="plazas">Plazas people walk across (<see cref="PlazaLinks"/>, #701), or null.</param>
        /// <param name="style">The paint the stop lines are laid in (<see cref="ApproachLines"/>, #1625); null: the city's own.</param>
        public static Result Build(LaneNetwork lanes, PriorityRule priority = PriorityRule.YieldToRight, bool pedestriansFirstAtCrossings = true,
            bool roundaboutEntriesGiveWay = true, TurnOnRedRule turnOnRed = TurnOnRedRule.Never,
            IReadOnlyList<Transit.StreetLiftSpan> lifts = null, float2 halfMap = default,
            IReadOnlyList<Surfaces.SurfaceItem> plazas = null, Markings.RoadMarkingStyle style = null)
        {
            var builder = new TrafficNetworkBuilder
            {
                Priority = priority,
                PedestriansFirstAtCrossings = pedestriansFirstAtCrossings,
                TurnOnRed = turnOnRed,
                NearSideTurn = lanes.Side == Setup.TrafficSide.Left ? TurnKind.Left : TurnKind.Right,
            };

            foreach (NetJunction j in lanes.Junctions)
            {
                builder.AddIntersection(j.Position);
            }

            var trafficLane = new int[lanes.Lanes.Length];
            // A two-way track's lane the other way (End to Start), -1 for every other lane.
            var reverseLane = new int[lanes.Lanes.Length];
            var roadLane = new List<int>();
            Dictionary<int, Transport.KerbStretch[]> noParking = TramSweep.NoParking(lanes); // where a tram's body sweeps over the kerb lane (#1291)
            noParking = Transit.StreetStopParking.With(lanes, noParking); // and where a drawn stop took the parking lane (#1403)
            Dictionary<int, (float from, float to)> busTracks = Transit.StreetStopBuses.Lanes(lanes); // tram track buses use along island stops (#1558)
            HashSet<int> busesLeave = Transit.StreetStopBuses.Beyond(lanes, busTracks); // and the track past their crossing they come off on (#1567)
            for (int i = 0; i < lanes.Lanes.Length; i++)
            {
                NetLane lane = lanes.Lanes[i];
                reverseLane[i] = -1;
                // A turn pocket starts where its road does: traffic keeps to the lane it widens out of until the taper.
                int fromJunction = lane.Pocket ? lanes.Lanes[lane.PocketParent].FromJunction : lane.FromJunction;
                if (!KindOf(lane.Type, out LaneKind kind) || fromJunction < 0 || lane.ToJunction < 0)
                {
                    trafficLane[i] = -1;
                    continue;
                }

                // Rail vehicles run on their rails whatever lies between them, and slow for curves too tight for the line speed.
                float speed = lane.SpeedLimit * (lane.Type.IsTrack() ? 1f : SurfaceInfo.Of(lane.Surface).SpeedFactor);
                // Road traffic slows to the advised speed on a street curve tighter than its class's least radius.
                if ((kind == LaneKind.Driving || kind == LaneKind.Bus) && lane.CurveSpeed > 0f)
                {
                    speed = math.min(speed, lane.CurveSpeed);
                }

                if (kind == LaneKind.Rail && lane.RailKind > 0)
                {
                    speed = math.min(speed, Rail.RailRules.Current.CurveSpeed((Rail.RailKind)(lane.RailKind - 1), RailSections.MinRadius(lane.Curve, 16)));
                }

                // A tram slows for each curve of its street, not over the whole street (#1308): TrafficSim.TramCurves.cs.
                Rail.SpeedStretch[] tramCurves = kind == LaneKind.Tram ? TramTrackCurves.Stretches(lane.Curve, lane.Length, lane.GaugeMm, speed) : null;

                if (LaneNetworkBuilder.IsTwoWayTrack(lane))
                {
                    // A single or reversible track: a traffic lane each way on the same rails (the other way keyed apart).
                    reverseLane[i] = builder.AddLane(kind, lane.ToJunction, lane.FromJunction, ToPolyline(lane.Curve.Reversed(), lane.Length),
                        speed, (long)(lane.Key ^ ReverseKeyBit));
                    if (kind == LaneKind.Tram)
                    {
                        // A single or gauntlet tram track (#1263): the tram's own wire and gauge, no railway of its own.
                        builder.SetTraction(reverseLane[i], (lane.Overhead & OverheadWires.TramCatenary) != 0, lane.GaugeMm, lane.MappedTrack);
                        builder.SetCurves(reverseLane[i], TramTrackCurves.Stretches(lane.Curve.Reversed(), lane.Length, lane.GaugeMm, speed)); // #1308
                    }
                    else
                    {
                        builder.SetTraction(reverseLane[i], (lane.Overhead & OverheadWires.RailCatenary) != 0, lane.GaugeMm);
                        builder.SetRailway(reverseLane[i], lane.RailKind, (lane.Overhead & OverheadWires.ThirdRail) != 0, lane.GaugeChanger, lane.Power, lane.RubberTyred, lane.Trough);
                        if (Rail.TubeView.IsTube(lane.RailKind, Rail.RailRules.Current)) builder.SetTube(reverseLane[i], Rail.TubeView.HidesPods(lane.Glazed)); // #1179
                    }

                    if (lane.OnSurface) builder.SetOnSurface(reverseLane[i]); // #1329
                    if (!IsModelDeck(lanes, lane)) builder.SetSurfaceOverLine(reverseLane[i], RoadSurfaceLevels.OfLane(lane.Type, lane.Surface)); // #1746
                    roadLane.Add(i); // the traffic lane the other way is this lane's too (#1263: RoadLane keeps step with the traffic lanes)
                }

                // Sidewalks run Start to End; vehicle lanes run in their travel direction. Both match From and To.
                trafficLane[i] = builder.AddLane(kind, fromJunction, lane.ToJunction,
                    lane.Pocket ? PocketPath(lanes, lane) : lane.Path != null ? DeckPath(lane.Path) : ToPolyline(lane.Curve, lane.Length), speed, (long)lane.Key);
                builder.SetCurves(trafficLane[i], tramCurves);
                if (lane.OnSurface) builder.SetOnSurface(trafficLane[i]); // #1329
                // The paving it runs on, over the road's line (#1746); a landmark's deck is its model's, at the line.
                if (!IsModelDeck(lanes, lane)) builder.SetSurfaceOverLine(trafficLane[i], RoadSurfaceLevels.OfLane(lane.Type, lane.Surface));
                if (lanes.SideOf(lane.Segment) != lanes.Side) builder.SetOtherSide(trafficLane[i]); // #1729
                if (lane.StairPace > 0f && kind == LaneKind.Sidewalk) builder.SetWalkSpeedLimit(trafficLane[i], lane.StairPace); // #701
                if (!lane.Type.IsTrack()) builder.SetMud(trafficLane[i], OpenSquare.Core.Sky.RoadMud.ClassOf(lane.Surface)); // mud in the rain (#1138)
                if (lane.Pocket && trafficLane[lane.PocketParent] >= 0)
                {
                    // Vehicles change into it from the lane it widens out of, over its taper (#563).
                    float taperStart = math.max(0f, lanes.Lanes[lane.PocketParent].Length - lane.Length - lane.PocketTaper);
                    builder.SetPocket(trafficLane[i], trafficLane[lane.PocketParent], taperStart);
                }

                if (kind == LaneKind.Sidewalk) builder.SetPavement(trafficLane[i], lane.Width); // room for motorcycles (issue #935)
                if (kind == LaneKind.Parking)
                {
                    builder.SetKerbParking(trafficLane[i], lane.Kerb);
                    if (noParking != null && noParking.TryGetValue(i, out Transport.KerbStretch[] closed)) builder.SetNoParking(trafficLane[i], closed);
                }

                // Cyclists keep off lanes the road's rules close to them (a motorway's carriageway, BikeRules).
                if (kind == LaneKind.Driving && (lane.Allowed & VehicleMask.Bike) == 0)
                {
                    builder.SetNoBikes(trafficLane[i]);
                }

                // Lorries keep out of lanes the road's rules close to them (a motorway's overtaking lane, LorryRules, issue #166).
                // Bicycles keep to NoBikes above, so their routes still use the route hierarchy.
                if (kind == LaneKind.Driving || kind == LaneKind.Bus)
                {
                    VehicleClasses closed = ClassesOf(lane.Type.Allowed() & ~lane.Allowed) & ~VehicleClasses.Bike;
                    // A lane signed for some users (issue #926): motorcycles count as cars in the lane graph,
                    // so the class the lane is not for, of the two, is closed here. Not on a bus lane: its kind keeps
                    // both off, and closing one for cars would send every car's route past the route hierarchy (issue #935).
                    if (kind == LaneKind.Driving) closed |= OwnClosedTo(lane.Vehicles);
                    // Loads a tunnel's dangerous-goods category keeps out (issue #235, TunnelDangerousGoods).
                    closed |= DangerousGoodsClasses.ClosedIn(lane.DangerousGoods);
                    if (closed != VehicleClasses.None)
                    {
                        builder.SetLaneClosedTo(trafficLane[i], closed);
                    }

                    // Motorcycles on a bus lane signed for them, or where the region opens bus lanes to them (issue #935).
                    if (kind == LaneKind.Bus && (LaneRules.VehiclesOf(lane.Type, lane.Vehicles) & LaneVehicles.Motorcycle) != 0)
                    {
                        builder.SetLaneOpenTo(trafficLane[i], VehicleClasses.Motorcycle);
                    }

                    if (lane.MaxHeight > 0f) builder.SetLaneMaxHeight(trafficLane[i], lane.MaxHeight); // #1679

                    // Lorries drive in only to reach a place on a road banned to through lorries (issue #167, LorryBans).
                    VehicleClasses accessOnly = ClassesOf(lane.AccessOnly & lane.Allowed) & ~VehicleClasses.Bike;
                    if (accessOnly != VehicleClasses.None)
                    {
                        builder.SetLaneAccessOnlyFor(trafficLane[i], accessOnly);
                    }
                }

                // The road's class, for vehicles that prefer main roads (coaches, issue #431).
                if (kind == LaneKind.Driving || kind == LaneKind.Bus)
                {
                    builder.SetRoadClass(trafficLane[i], lane.Class);
                }

                // Lorries and buses keep to the road class's lower limit for them, slowed by the surface like the rest.
                if ((kind == LaneKind.Driving || kind == LaneKind.Bus) && lane.HeavySpeedLimit > 0f)
                {
                    builder.SetHeavySpeedLimit(trafficLane[i], lane.HeavySpeedLimit * SurfaceInfo.Of(lane.Surface).SpeedFactor);
                }

                // Solid lines on one side or both (OSM's change:lanes, issue #566).
                if (lane.Change != LaneChangeBan.None && (kind == LaneKind.Driving || kind == LaneKind.Bus))
                {
                    builder.SetChangeBan(trafficLane[i], lane.Change);
                }

                // In a road tunnel drivers keep to their lane (solid lines) and keep further apart.
                if (lane.Tunnel && (kind == LaneKind.Driving || kind == LaneKind.Bus || kind == LaneKind.Bike))
                {
                    Underground.TunnelRules tunnel = Underground.TunnelRules.Current;
                    if (tunnel.NoLaneChanges && kind != LaneKind.Bike)
                    {
                        // Broken before a junction below ground, or nobody could reach the lane of their turn (#1679).
                        if (TunnelApproaches.LeadsToChoice(lanes, lane)) builder.SetChangesAtEnd(trafficLane[i], TunnelApproaches.LaneChoiceMetres);
                        else builder.SetNoLaneChange(trafficLane[i]);
                    }

                    builder.SetHeadwayFactor(trafficLane[i], TunnelHeadwayFactor(tunnel));
                }

                bool wired = kind == LaneKind.Tram
                    ? (lane.Overhead & OverheadWires.TramCatenary) != 0
                    : kind == LaneKind.Rail
                        ? (lane.Overhead & OverheadWires.RailCatenary) != 0
                        : (kind == LaneKind.Driving || kind == LaneKind.Bus) && (lane.Overhead & OverheadWires.Trolleybus) != 0;
                if (wired || Rail.TrackGauges.IsSet(lane.GaugeMm))
                {
                    builder.SetTraction(trafficLane[i], wired, lane.GaugeMm, lane.MappedTrack);
                }

                if (kind == LaneKind.Rail)
                {
                    builder.SetRailway(trafficLane[i], lane.RailKind, (lane.Overhead & OverheadWires.ThirdRail) != 0, lane.GaugeChanger, lane.Power, lane.RubberTyred, lane.Trough);
                    if (Rail.TubeView.IsTube(lane.RailKind, Rail.RailRules.Current)) builder.SetTube(trafficLane[i], Rail.TubeView.HidesPods(lane.Glazed)); // #1179
                }

                // Buses use the track along an island stop they call at (#1558), not changing in or out along its boarding.
                if (kind == LaneKind.Tram && busTracks != null && busTracks.TryGetValue(i, out (float from, float to) boarding))
                {
                    builder.SetBusTrack(trafficLane[i], boarding.from, boarding.to);
                }
                else if (kind == LaneKind.Tram && busesLeave != null && busesLeave.Contains(i))
                {
                    builder.SetBusesLeaveOnly(trafficLane[i]); // past an island's crossing (#1567)
                }

                roadLane.Add(i);
            }

            // Each lane's turn pocket with a traffic lane, -1 for none; and the twin of each turn into a lane with one.
            var pocketOf = new int[lanes.Lanes.Length];
            for (int i = 0; i < pocketOf.Length; i++)
            {
                pocketOf[i] = -1;
            }

            for (int i = 0; i < lanes.Lanes.Length; i++)
            {
                if (lanes.Lanes[i].Pocket && trafficLane[i] >= 0)
                {
                    pocketOf[lanes.Lanes[i].PocketParent] = i;
                }
            }

            var trafficTurn = new int[lanes.Turns.Length];
            var pocketTwin = new int[lanes.Turns.Length];
            for (int t = 0; t < lanes.Turns.Length; t++)
            {
                NetTurn turn = lanes.Turns[t];
                pocketTwin[t] = -1;
                // A two-way track arrives by the lane that ends at the junction and leaves by the one that starts there.
                int from = reverseLane[turn.From] >= 0 && lanes.Lanes[turn.From].FromJunction == turn.Junction ? reverseLane[turn.From] : trafficLane[turn.From];
                int to = reverseLane[turn.To] >= 0 && lanes.Lanes[turn.To].ToJunction == turn.Junction ? reverseLane[turn.To] : trafficLane[turn.To];
                trafficTurn[t] = -1;
                if (from < 0 || to < 0)
                {
                    continue;
                }

                Polyline path = ToPolyline(turn.Curve, turn.Length);
                trafficTurn[t] = turn.Type switch
                {
                    TurnType.Crosswalk or TurnType.UnmarkedCrossing => builder.AddWalkingTurn(turn.Junction, from, to, TurnKind.Crosswalk, path,
                        marked: turn.Type == TurnType.Crosswalk),
                    TurnType.SidewalkCorner => builder.AddWalkingTurn(turn.Junction, from, to, TurnKind.SidewalkCorner, path),
                    // A railway turn's own speed: line speed straight on, its curve's or switch's when it turns (#1147).
                    _ => builder.AddTurn(from, to, path, KindOf(turn.Type), turn.SpeedLimit),
                };

                // A turn banned for some vehicles only (issue #161), or past a modal filter that stops
                // some (issue #168), is closed to them.
                VehicleClasses closedTo = VehicleClasses.None;
                if (!turn.Type.IsPedestrian())
                {
                    closedTo = ClassesOf(lanes.Lanes[turn.From].Allowed & lanes.Lanes[turn.To].Allowed & ~turn.Allowed);
                    if (closedTo != VehicleClasses.None)
                    {
                        builder.SetTurnClosedTo(trafficTurn[t], closedTo);
                    }
                }

                // A track turn's curve, for trams and trains that need a wider one (#1258). Not a U-turn: at the end of
                // the track it stands for the turning loop or crossover the vehicle turns on, not a curve to measure.
                if (!turn.Type.IsPedestrian() && turn.Type != TurnType.UTurn && lanes.Lanes[turn.From].Type.IsTrack() && lanes.Lanes[turn.To].Type.IsTrack())
                {
                    float drawn = RailSections.MinRadius(turn.Curve, 16);
                    // Tracks that change sides on a piece too short for their curves still carry the line's trains (#1729), slowly.
                    if (turn.ChangesOver) drawn = math.max(drawn, lanes.Lanes[turn.From].Type == LaneType.LightRail ? IntersectionGeometry.TramLoopRadius : ChangeOverRadius);
                    builder.SetTurnTrackRadius(trafficTurn[t], drawn);
                }

                // No way into a turn pocket from the junction before (#563): vehicles come in by the lane it
                // widens out of and change into it over its taper (TrafficNetworkBuilder links them).
            }

            LayTramCorners(builder, lanes, trafficTurn);

            // Then the trams' loops beyond the map's edge (#1323), and the street lifts last, so the roads' lanes and turns keep their numbers.
            TramEdgeLinks.Add(builder, lanes, trafficLane, halfMap);
            StreetLiftLinks.Add(builder, lanes, trafficLane, lifts);
            PlazaLinks.Add(builder, lanes, trafficLane, plazas); // #701

            TrafficNetwork network = builder.Build();

            for (int j = 0; j < lanes.Junctions.Length; j++)
            {
                ApplyControl(lanes, network, j, trafficLane, trafficTurn, pocketTwin, roundaboutEntriesGiveWay);
                network.SetTransitPriority(j, lanes.Junctions[j].TransitPriority); // #430
            }

            // Single and gauntlet tram track: the sections tram signals hold trams apart on (#1263, #1259).
            network.TramBlocks = TramBlockMap.Of(TramSections.Of(lanes), roadLane);
            BendRoundStops(lanes, network, trafficLane, reverseLane); // TrafficNetworkAdapter.Stops.cs (#1286)
            SlowOverRaisedRoads(lanes, network, trafficLane, reverseLane); // the same file (#1562)
            SlowBeforeTunnelJunctions(lanes, network, trafficLane); // TunnelApproaches.cs (#1679)
            SlowAtTunnelMouths(lanes, network, trafficLane, reverseLane); // the same file (#1679)
            SetStopLines(lanes, network, trafficLane, style ?? Markings.RoadMarkingStyles.Active); // TrafficNetworkAdapter.Lines.cs (#1625)
            return new Result { Network = network, TrafficLane = trafficLane, RoadLane = roadLane.ToArray() };
        }

        /// <summary>The curve a railway's track counts as laid to where it changes sides (#1729), metres, however short the piece: a 1:9 switch's.</summary>
        const float ChangeOverRadius = 190f;

        /// <summary>
        /// Tram track's turns are as wide as the track there is laid to (<see cref="OpenSquare.Core.Rail.TramCurves.LaidRadius"/>,
        /// #1272), never less than they are drawn: on imported streets, whose junctions lie metres apart, the drawn curves
        /// are tighter than the real track, and kept real trams off their own line. A corner that two junctions with
        /// next to no track between them cut in halves is one curve, and each half as wide as the whole.
        /// </summary>
        static void LayTramCorners(TrafficNetworkBuilder builder, LaneNetwork lanes, int[] trafficTurn)
        {
            bool IsTram(in NetTurn turn) => !turn.Type.IsPedestrian() && turn.Type != TurnType.UTurn &&
                                            lanes.Lanes[turn.From].Type == LaneType.LightRail && lanes.Lanes[turn.To].Type == LaneType.LightRail;

            float Room(int lane) => math.min(OpenSquare.Core.Rail.TramCurves.CurveRoom, lanes.Lanes[lane].Curve.Length() * 0.5f);

            float Laid(in NetTurn first, in NetTurn last)
            {
                float2 a = first.Curve.A.xz, b = last.Curve.D.xz;
                float2 into = math.normalizesafe(first.Curve.Direction(0f).xz), on = math.normalizesafe(last.Curve.Direction(1f).xz);
                return OpenSquare.Core.Rail.TramCurves.LaidRadius(new System.Numerics.Vector2(a.x, a.y), new System.Numerics.Vector2(into.x, into.y), Room(first.From),
                    new System.Numerics.Vector2(b.x, b.y), new System.Numerics.Vector2(on.x, on.y), Room(last.To));
            }

            var laid = new Dictionary<int, float>();
            var onFrom = new Dictionary<int, List<int>>(); // the tram turns out of each lane short enough to be a link
            for (int t = 0; t < lanes.Turns.Length; t++)
            {
                NetTurn turn = lanes.Turns[t];
                if (trafficTurn[t] < 0 || !IsTram(turn)) continue;
                laid[t] = math.max(Laid(turn, turn), RailSections.MinRadius(turn.Curve, 16));
                if (lanes.Lanes[turn.From].Curve.Length() > OpenSquare.Core.Rail.TramCurves.JoinedCornerLink) continue;
                if (!onFrom.TryGetValue(turn.From, out List<int> list)) onFrom[turn.From] = list = new List<int>();
                list.Add(t);
            }

            if (onFrom.Count > 0)
            {
                foreach (int a in new List<int>(laid.Keys))
                {
                    NetTurn first = lanes.Turns[a];
                    if (!onFrom.TryGetValue(first.To, out List<int> next)) continue;
                    foreach (int b in next)
                    {
                        NetTurn second = lanes.Turns[b];
                        // Round the same way: an S-bend is two curves.
                        if (first.Junction == second.Junction || Bend(first.Curve) * Bend(second.Curve) <= 0f) continue;
                        float whole = Laid(first, second);
                        laid[a] = math.max(laid[a], whole);
                        laid[b] = math.max(laid[b], whole);
                    }
                }
            }

            foreach (KeyValuePair<int, float> turn in laid) builder.SetTurnTrackRadius(trafficTurn[turn.Key], turn.Value);
        }

        /// <summary>How far a curve bends from its start to its end, radians, one sign for each way round.</summary>
        static float Bend(in Bezier3 curve)
        {
            float2 a = curve.Direction(0f).xz, b = curve.Direction(1f).xz;
            return math.atan2(a.x * b.y - a.y * b.x, math.dot(a, b));
        }

        static void ApplyControl(LaneNetwork lanes, TrafficNetwork network, int j, int[] trafficLane, int[] trafficTurn, int[] pocketTwin,
            bool roundaboutEntriesGiveWay)
        {
            NetJunction junction = lanes.Junctions[j];
            switch (junction.Control)
            {
                case RoadControl.Priority:
                case RoadControl.AllWayStop:
                {
                    // Approaches with a stop sign stop at the line, those with a yield sign
                    // slow down, and both give way to the major road.
                    var stop = new List<int>();
                    var yield = new List<int>();
                    for (int a = junction.ArmStart; a < junction.ArmStart + junction.ArmCount; a++)
                    {
                        NetArm arm = lanes.Arms[a];
                        ApproachRule rule = junction.Control == RoadControl.AllWayStop ? ApproachRule.Stop : arm.Rule;
                        if (rule == ApproachRule.Major)
                        {
                            continue;
                        }

                        AddIncoming(lanes, j, arm.Segment, trafficLane, rule == ApproachRule.Stop ? stop : yield);
                    }

                    if (stop.Count > 0 || yield.Count > 0)
                    {
                        network.SetPriority(j, stop, yield);
                    }

                    break;
                }

                case RoadControl.TollBarrier:
                case RoadControl.TollGantry:
                {
                    var roads = new RoadClass[junction.ArmCount];
                    for (int a = 0; a < roads.Length; a++) roads[a] = lanes.Arms[junction.ArmStart + a].Class;
                    network.SetToll(j, junction.TollCents, junction.Control == RoadControl.TollBarrier ? Ticks(junction.TollStopMs) : 0, roads);
                    break;
                }

                case RoadControl.Roundabout:
                {
                    // Either the lanes joining the ring give way or the ring's do, as the rules say. A junction
                    // the player set to roundabout with no ring has no major arm: the priority rule decides.
                    var giveWay = new List<int>();
                    bool ring = false;
                    for (int a = junction.ArmStart; a < junction.ArmStart + junction.ArmCount; a++)
                    {
                        NetArm arm = lanes.Arms[a];
                        bool onRing = arm.Rule == ApproachRule.Major;
                        ring |= onRing;
                        if (onRing != roundaboutEntriesGiveWay)
                        {
                            AddIncoming(lanes, j, arm.Segment, trafficLane, giveWay);
                        }
                    }

                    if (ring)
                    {
                        network.SetRoundabout(j, giveWay, ringGivesWay: !roundaboutEntriesGiveWay);
                    }

                    break;
                }

                case RoadControl.Signal when junction.StageCount > 0:
                {
                    var plan = new SignalPlan
                    {
                        AmberTicks = Ticks(LaneNetworkBuilder.AmberMs),
                        AllRedTicks = Ticks(LaneNetworkBuilder.AllRedMs),
                        OffsetTicks = Ticks(junction.SignalOffsetMs),
                        Mode = junction.SignalMode, // issue #162
                    };

                    for (int s = 0; s < junction.StageCount; s++)
                    {
                        Lanes.SignalStage stage = lanes.Stages[junction.StageStart + s];
                        var trafficStage = new TrafficSignalStage
                        {
                            GreenTicks = Ticks(stage.GreenMs), MinGreenTicks = Ticks(stage.MinGreenMs), MaxGreenTicks = Ticks(stage.MaxGreenMs),
                            OnCall = stage.OnCall, // #1259
                        };
                        for (int t = junction.TurnStart; t < junction.TurnStart + junction.TurnCount; t++)
                        {
                            NetTurn turn = lanes.Turns[t];
                            if (turn.Movement < 0 || trafficTurn[t] < 0)
                            {
                                continue;
                            }

                            int bit = turn.Movement - junction.MovementStart;
                            if (bit >= 64)
                            {
                                continue;
                            }

                            if ((stage.ProtectedMask & (1ul << bit)) != 0)
                            {
                                trafficStage.Protected.Add(trafficTurn[t]);
                                if (pocketTwin[t] >= 0) trafficStage.Protected.Add(pocketTwin[t]);
                            }
                            else if ((stage.YieldMask & (1ul << bit)) != 0)
                            {
                                trafficStage.Permitted.Add(trafficTurn[t]);
                                if (pocketTwin[t] >= 0) trafficStage.Permitted.Add(pocketTwin[t]);
                            }
                        }

                        plan.Stages.Add(trafficStage);
                    }

                    network.SetSignals(j, plan);

                    // The player's turn-on-red signs, approach by approach (#563).
                    for (int a = junction.ArmStart; a < junction.ArmStart + junction.ArmCount; a++)
                    {
                        NetArm arm = lanes.Arms[a];
                        if (arm.TurnOnRed == TurnOnRedSign.None)
                        {
                            continue;
                        }

                        var incoming = new List<int>();
                        AddIncoming(lanes, j, arm.Segment, trafficLane, incoming);
                        foreach (int lane in incoming)
                        {
                            network.SetLaneTurnOnRedSign(lane, arm.TurnOnRed);
                        }
                    }

                    break;
                }
            }
        }

        static void AddIncoming(LaneNetwork lanes, int j, int segment, int[] trafficLane, List<int> into)
        {
            int start = lanes.SegmentLaneStart[segment];
            int end = lanes.SegmentLaneStart[segment + 1];
            for (int l = start; l < end; l++)
            {
                if (lanes.Lanes[l].ToJunction == j && lanes.Lanes[l].Type.IsForMovingVehicles() && trafficLane[l] >= 0)
                {
                    into.Add(trafficLane[l]);
                }
            }
        }

        static int Ticks(int milliseconds) => (int)((long)milliseconds * SimConstants.TicksPerSecond / 1000);

        /// <summary>Whether a lane is on a landmark's deck (<see cref="LaneNetwork.ModelDecks"/>), which the game does not draw.</summary>
        static bool IsModelDeck(LaneNetwork lanes, in NetLane lane) =>
            lanes.ModelDecks != null && lane.Segment >= 0 && lane.Segment < lanes.ModelDecks.Length && lanes.ModelDecks[lane.Segment];

        static bool KindOf(LaneType type, out LaneKind kind)
        {
            switch (type)
            {
                case LaneType.Driving: kind = LaneKind.Driving; return true;
                case LaneType.Bus: kind = LaneKind.Bus; return true;
                case LaneType.Biking: kind = LaneKind.Bike; return true;
                case LaneType.Parking: kind = LaneKind.Parking; return true;
                case LaneType.Sidewalk: kind = LaneKind.Sidewalk; return true;
                case LaneType.Shoulder: kind = LaneKind.Shoulder; return true;
                case LaneType.LightRail: kind = LaneKind.Tram; return true;
                case LaneType.Rail: kind = LaneKind.Rail; return true;
                default: kind = default; return false;
            }
        }

        static TurnKind KindOf(TurnType type) => type switch
        {
            TurnType.Left => TurnKind.Left,
            TurnType.Right => TurnKind.Right,
            TurnType.UTurn => TurnKind.UTurn,
            _ => TurnKind.Straight,
        };

        /// <summary>
        /// A turn pocket's path in traffic: along the lane it widens out of, drifting
        /// across over the taper, then along the pocket to the junction.
        /// </summary>
        static Polyline PocketPath(LaneNetwork lanes, in NetLane pocket)
        {
            NetLane parent = lanes.Lanes[pocket.PocketParent];
            float total = parent.Length;
            float pocketStart = math.max(0f, total - pocket.Length);
            float taperStart = math.max(0f, pocketStart - pocket.PocketTaper);
            float across = math.dot((pocket.Curve.A - parent.Curve.Position(math.saturate(pocketStart / total))).xz,
                parent.Curve.Right(math.saturate(pocketStart / total)).xz);
            int steps = math.clamp((int)math.ceil(total / Spacing), 2, 128);
            var points = new List<float3>(steps + 2);
            bool inPocket = false;
            for (int i = 0; i <= steps; i++)
            {
                float d = total * i / steps;
                if (d >= pocketStart)
                {
                    if (!inPocket && d > pocketStart)
                    {
                        points.Add(pocket.Curve.A);
                    }

                    inPocket = true;
                    points.Add(pocket.Curve.Position(math.saturate((d - pocketStart) / math.max(0.1f, total - pocketStart))));
                    continue;
                }

                float t = d / total;
                float ramp = pocketStart > taperStart ? math.smoothstep(taperStart, pocketStart, d) : 1f;
                points.Add(parent.Curve.Position(t) + parent.Curve.Right(t) * (across * ramp));
            }

            return new Polyline(points.ToArray());
        }

        /// <summary>The line of a lane on its deck of a two-deck tunnel (#1679), piece after piece.</summary>
        static Polyline DeckPath(Bezier3[] path)
        {
            var points = new List<float3> { path[0].A };
            foreach (Bezier3 piece in path)
            {
                int steps = math.clamp((int)math.ceil(piece.Length() / Spacing), 1, 128);
                for (int i = 1; i <= steps; i++) points.Add(piece.Position(i / (float)steps));
            }

            return new Polyline(points.ToArray());
        }

        static Polyline ToPolyline(in Bezier3 curve, float length)
        {
            int steps = math.clamp((int)math.ceil(length / Spacing), 1, 128);
            var points = new float3[steps + 1];
            for (int i = 0; i <= steps; i++)
            {
                points[i] = curve.Position(i / (float)steps);
            }

            return new Polyline(points);
        }

        /// <summary>
        /// The traffic network's vehicle classes in a lane mask (taxis route as cars, so only cars count for them;
        /// motorcycles drive as cars, so the car bit is cars and motorcycles, issue #926).
        /// </summary>
        public static VehicleClasses ClassesOf(VehicleMask mask)
        {
            var classes = VehicleClasses.None;
            if ((mask & VehicleMask.Car) != 0) classes |= VehicleClasses.Car | VehicleClasses.Motorcycle;
            if ((mask & VehicleMask.Lorry) != 0) classes |= VehicleClasses.Lorry;
            if ((mask & VehicleMask.Bus) != 0) classes |= VehicleClasses.Bus;
            if ((mask & VehicleMask.Bike) != 0) classes |= VehicleClasses.Bike;
            return classes;
        }

        /// <summary>
        /// Of cars and motorcycles, the classes a lane signed for <paramref name="own"/> users is closed to
        /// (issue #926): both share the lane graph's car bit (<see cref="LaneRules.MaskOf"/>), so a lane kept
        /// for motorcycles closes to cars, one kept for cars to motorcycles. None for a lane of its kind's users.
        /// </summary>
        public static VehicleClasses OwnClosedTo(LaneVehicles own)
        {
            if (own == LaneVehicles.None || (own & (LaneVehicles.Car | LaneVehicles.Motorcycle)) == 0)
            {
                return VehicleClasses.None;
            }

            var closed = VehicleClasses.None;
            if ((own & LaneVehicles.Car) == 0) closed |= VehicleClasses.Car;
            if ((own & LaneVehicles.Motorcycle) == 0) closed |= VehicleClasses.Motorcycle;
            return closed;
        }
    }
}
