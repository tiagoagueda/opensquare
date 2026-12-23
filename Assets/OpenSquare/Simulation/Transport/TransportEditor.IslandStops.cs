using System.Collections.Generic;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Roads;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Transport
{
    /// <summary>
    /// The way onto a drawn island or median stop (#1402, <see cref="IslandAccess"/>): how riders cross to it, the node of
    /// the crossing (a signalled junction's, or the new crossing's the road was split at), at which end of the island it is,
    /// and its ramps' length. On the stop's facility beside its <see cref="StreetStop"/>; saved by
    /// <see cref="StreetStopIslandBlock"/>.
    /// </summary>
    public struct StreetStopIsland : IComponentData
    {
        public IslandCrossingKind Crossing;

        /// <summary>The island's end the crossing is at: −1 its start, +1 its end (along its road).</summary>
        public sbyte End;

        /// <summary>The crossing's node: the junction's, or the new one (Null when it is gone).</summary>
        public Entity Node;

        /// <summary>Each ramp's length, m (0: none fitted).</summary>
        public float RampMetres;

        public readonly bool NewCrossing => Crossing == IslandCrossingKind.Signals || Crossing == IslandCrossingKind.Zebra;
    }

    public static partial class TransportEditor
    {
        /// <summary>
        /// The plan of a street stop on <paramref name="segment"/> with the way onto it (#1402): <see cref="StreetStopPlan.Check"/>,
        /// and for an island or median <see cref="IslandAccesses.Plan"/> with what the road's ends offer
        /// (<see cref="IslandEndsOf"/>); a new crossing where a drawn platform keeps the road whole is refused.
        /// </summary>
        public static StreetStopPlan PlanWithIsland(EntityManager em, Entity segment, StreetStopRequest request)
        {
            StreetStopSite site = StreetStopSiteOf(em, segment, request.From, request.To);
            StreetStopPlan plan = IslandAccesses.Plan(site, request, IslandEndsOf(em, segment));
            if (plan.Island != null && plan.Island.NewCrossing && plan.Allowed && site != null && site.Length > 0f)
            {
                RoadSegment s = em.GetComponentData<RoadSegment>(segment);
                float t = new ArcLength(s.Curve).TAt(plan.Island.CrossingAt);
                if (Stations.PlatformGuard.SplitRefusal(em, segment, t) != null) plan.Refuse(IslandAccesses.NoRoomForCrossing);
            }

            return plan;
        }

        /// <summary>
        /// What <paramref name="segment"/>'s ends offer an island stop's crossing: whether the junction at each end has
        /// signals in force (the player's or the game's) and a crossing over this road (C3), and the stretches of the drawn
        /// stops on it, which a new crossing does not split.
        /// </summary>
        public static IslandStreetEnds IslandEndsOf(EntityManager em, Entity segment)
        {
            var ends = new IslandStreetEnds { MinPiece = RoadSpec.MinSegmentLength };
            if (segment == Entity.Null || !em.Exists(segment) || !em.HasComponent<RoadSegment>(segment)) return ends;
            RoadSegment s = em.GetComponentData<RoadSegment>(segment);
            ends.StartSignalled = SignalledCrossingAt(em, s.Start, segment);
            ends.EndSignalled = SignalledCrossingAt(em, s.End, segment);
            foreach (Entity e in StreetStopsOn(em, segment))
            {
                StreetStop stop = em.GetComponentData<StreetStop>(e);
                ends.Keep.Add((stop.From, stop.To));
            }

            return ends;
        }

        /// <summary>Whether people cross <paramref name="segment"/> under signals at <paramref name="node"/>: signals in force there and no "no crossing" on that road.</summary>
        public static bool SignalledCrossingAt(EntityManager em, Entity node, Entity segment)
        {
            if (node == Entity.Null || !em.Exists(node) || !em.HasComponent<RoadNode>(node)) return false;
            if (ControlAt(em, node) != IntersectionControl.Signal) return false;
            return JunctionEditor.GetArm(em, node, segment).Crossing != CrossingRule.None;
        }

        /// <summary>The control in force at a node: the lane network's (the game's choice or the player's), else what the player set.</summary>
        static IntersectionControl ControlAt(EntityManager em, Entity node)
        {
            LaneNetworkSingleton lanes = LaneNetworkSystem.Get(em);
            if (lanes?.Nodes != null && lanes.Network != null)
            {
                int j = System.Array.IndexOf(lanes.Nodes, node);
                if (j >= 0 && j < lanes.Network.Junctions.Length) return lanes.Network.Junctions[j].Control;
            }

            JunctionSettings settings = JunctionEditor.Get(em, node);
            return settings.Override ? settings.Control : IntersectionControl.None;
        }

        /// <summary>
        /// Builds the way onto a drawn island or median stop just built from <paramref name="plan"/> on
        /// <paramref name="segment"/> (#1402): a new crossing on a node the road is split at
        /// (<see cref="RoadNetworkEditor.NodeAt"/>, the stop's stretch carried onto its piece) — a zebra marked on the
        /// island's side, or signals with their stages (traffic and trams, then people, actuated so people get green
        /// right after the vehicle leaves, never waiting longer than the region's maximum, cleared at its walking speed;
        /// the other side's crossing taken away, so there is one) —, or the junction's crossing; then the stop's
        /// step-free boarding at its height when its ramps fit. A crossing that cannot be built (the road could not be
        /// split there) leaves the stop not step-free and its price off what was paid. Returns what the city pays.
        /// </summary>
        public static long BuildIslandAccess(EntityManager em, Entity stop, StreetStopPlan plan, Entity segment, long paidCents)
        {
            IslandAccess island = plan?.Island;
            if (island == null || stop == Entity.Null || !em.HasComponent<StreetStop>(stop)) return paidCents;
            RoadSegment road = em.GetComponentData<RoadSegment>(segment);
            var made = new StreetStopIsland
            {
                Crossing = island.Crossing,
                End = (sbyte)(island.End >= 0 ? 1 : -1),
                RampMetres = island.Ramps ? island.RampMetres : 0f,
            };
            bool built = island.Crossing != IslandCrossingKind.None;
            if (island.Crossing == IslandCrossingKind.Junction)
            {
                made.Node = island.End < 0 ? road.Start : road.End;
            }
            else if (island.NewCrossing)
            {
                float3 at = road.Curve.Position(new ArcLength(road.Curve).TAt(island.CrossingAt));
                Entity node = RoadNetworkEditor.NodeAt(em, at, 1f);
                built = node != Entity.Null && node != road.Start && node != road.End && !em.Exists(segment) &&
                        em.GetBuffer<NodeSegment>(node, true).Length == 2 && SetUpCrossing(em, stop, node, island);
                made.Node = built ? node : Entity.Null;
                if (!built) made.Crossing = IslandCrossingKind.None;
            }

            if (em.HasComponent<StreetStopIsland>(stop)) em.SetComponentData(stop, made);
            else em.AddComponentData(stop, made);

            StreetStop s = em.GetComponentData<StreetStop>(stop);
            long unbuilt = 0;
            if (built && island.StepFree)
            {
                s.Flags |= StreetStopFlags.StepFreeBoarding;
                s.HeightMm = (ushort)math.clamp(island.HeightMm, 0, ushort.MaxValue);
            }
            else if (!built)
            {
                foreach ((string key, long cents) in plan.Costs)
                {
                    if (key == StreetStopKeys.SignalledCrossing || key == StreetStopKeys.Zebra || key == StreetStopKeys.DroppedKerb) unbuilt += cents;
                }
            }

            unbuilt = math.min(unbuilt, math.max(0L, paidCents));
            if (unbuilt > 0)
            {
                s.PaidCents -= unbuilt;
                TransportFacility f = em.GetComponentData<TransportFacility>(stop);
                f.CostCents = math.max(0L, f.CostCents - unbuilt);
                em.SetComponentData(stop, f);
            }

            em.SetComponentData(stop, s);
            Bump(em);
            return paidCents - unbuilt;
        }

        /// <summary>The new crossing's node set up (#1402): its one crossing on the island's side, marked or under signals with the island's stages.</summary>
        static bool SetUpCrossing(EntityManager em, Entity stop, Entity node, IslandAccess island)
        {
            Entity near = em.GetComponentData<StreetStop>(stop).Segment, other = Entity.Null;
            foreach (NodeSegment n in em.GetBuffer<NodeSegment>(node, true))
            {
                if (n.Segment != near) other = n.Segment;
            }

            if (near == Entity.Null || other == Entity.Null || !JunctionArmsMeet(em, node, near)) return false;
            bool zebra = island.Crossing == IslandCrossingKind.Zebra;
            JunctionEditor.SetArm(em, node, near, new ArmSettings { Crossing = zebra ? CrossingRule.Marked : CrossingRule.Auto });
            JunctionEditor.SetArm(em, node, other, new ArmSettings { Crossing = CrossingRule.None });
            if (zebra) return true;

            JunctionSettings settings = JunctionSettings.Of(IntersectionControl.Signal);
            settings.Mode = OpenSquare.Core.Traffic.SignalMode.Actuated;
            JunctionEditor.Set(em, node, settings);
            var stages = new List<JunctionSignalStage>
            {
                new JunctionSignalStage { GreenMs = island.VehicleGreenMs },
                new JunctionSignalStage { GreenMs = island.PedestrianGreenMs },
            };
            var movements = new List<JunctionStageMovement>
            {
                new JunctionStageMovement { Stage = 0, From = near, To = other, Traffic = StageTraffic.All },
                new JunctionStageMovement { Stage = 0, From = other, To = near, Traffic = StageTraffic.All },
                new JunctionStageMovement { Stage = 1, From = near, To = near, Crossing = true },
            };
            return JunctionEditor.SetStages(em, node, stages, movements);
        }

        static bool JunctionArmsMeet(EntityManager em, Entity node, Entity segment)
        {
            foreach (NodeSegment n in em.GetBuffer<NodeSegment>(node, true))
            {
                if (n.Segment == segment) return true;
            }

            return false;
        }

        /// <summary>
        /// Undoes the way onto a drawn stop (#1402, its drawing undone): a new crossing's node goes back to the game's
        /// (an in-line node without markings or signals has no crossing; the split stays), and the stop forgets it.
        /// </summary>
        public static void UndoIslandAccess(EntityManager em, Entity stop)
        {
            if (stop == Entity.Null || !em.Exists(stop) || !em.HasComponent<StreetStopIsland>(stop)) return;
            StreetStopIsland island = em.GetComponentData<StreetStopIsland>(stop);
            if (island.NewCrossing && island.Node != Entity.Null && em.Exists(island.Node) && em.HasComponent<RoadNode>(island.Node))
            {
                JunctionEditor.Reset(em, island.Node);
            }

            em.RemoveComponent<StreetStopIsland>(stop);
        }
    }
}
