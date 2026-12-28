using System;
using System.Collections.Generic;
using OpenSquare.Core.Setup;
using Unity.Mathematics;

namespace OpenSquare.Core.Roads.Lanes
{
    /// <summary>
    /// The junctions of the last lane network built, kept so the next build reuses every junction a
    /// road edit did not touch (issue #1081). Pass the same cache to each
    /// <see cref="LaneNetworkBuilder.Build(NetworkInput, JunctionCache)"/>; it keeps only the junctions
    /// of the last build. A junction is reused only when everything its build reads is the same, bit
    /// for bit (<see cref="LaneNetworkBuilder"/>'s junction key), so a build with a cache gives the same
    /// network as one without: the cache changes the time a build takes, never its result, and a game
    /// loaded with an empty cache builds the same lanes as one that kept it.
    /// </summary>
    public sealed class JunctionCache
    {
        internal Dictionary<ulong, List<LaneNetworkBuilder.CachedJunction>> Previous = new Dictionary<ulong, List<LaneNetworkBuilder.CachedJunction>>();
        internal Dictionary<ulong, List<LaneNetworkBuilder.CachedJunction>> Next = new Dictionary<ulong, List<LaneNetworkBuilder.CachedJunction>>();
        internal object RailRulesStamp, SpeedRulesStamp;

        /// <summary>Junctions the last build reused.</summary>
        public int Reused { get; internal set; }

        /// <summary>Junctions the last build worked out (new, changed, or not kept: a road joining the junction to itself, a player's rule naming another road).</summary>
        public int Built { get; internal set; }

        /// <summary>Junctions kept for the next build.</summary>
        public int Count
        {
            get
            {
                int count = 0;
                foreach (var list in Previous.Values) count += list.Count;
                return count;
            }
        }
    }

    public static partial class LaneNetworkBuilder
    {
        /// <summary>
        /// Everything one junction's build reads, with the junction's own node, segments and lanes
        /// numbered from the junction (arm, then place in the arm), so the key does not change when
        /// roads elsewhere are added or removed. Anything the junction build reads must be here: the
        /// lanes of its arms (every <see cref="NetLane"/> field, <see cref="SameLane"/>), the arms, the
        /// sections' strips, class, limits and ids, the node's place and shape, the player's settings,
        /// and the traffic sides.
        /// </summary>
        internal sealed class JunctionKey
        {
            public ulong Hash;
            public TrafficSide Side, TramSide;
            public float3 Position;
            public float2[] Outline;
            public ArmKey[] Arms;

            public bool HasSettings;
            public JunctionSettings Settings;
            public ArmSettings[] ArmSettings;
            public int[] StageGreens;
            public StageMovementInput[][] StageMovements;
            public LaneRule[] Rules;
            public float2[][] Hatched; // painted islands (#1406)
        }

        internal sealed class ArmKey
        {
            public bool AtStart;
            public float2 Direction;
            public float3 Centre;
            public float Angle, LeftHalf, RightHalf, HalfWidth, SpeedLimit, TrackRadius;
            public VehicleMask Filter;
            public TrafficSides? Sides; // #1729
            public Bezier3 Curve;
            public string SectionId;
            public RoadClass Class;
            public TrackNetwork Network;
            public LaneSpec[] Specs;
            public NetLane[] Lanes;
        }

        /// <summary>One junction as built, its lanes, arms, turns and movements numbered from the junction.</summary>
        internal sealed class CachedJunction
        {
            public JunctionKey Key;
            public int Node;
            public float2[] Outline;
            public NetArm[] Arms;
            public NetTurn[] Turns;
            public int VehicleTurns;
            public int[][] Conflicts;
            public NetMovement[] Movements;
            public SignalStage[] Stages;
            public NetJunction Junction;
            public bool OffsetFromNode;
        }

        /// <summary>
        /// As <see cref="Build(NetworkInput)"/>, reusing from <paramref name="cache"/> each junction
        /// whose inputs have not changed since the last build with it (issue #1081). The result is the
        /// same as without a cache.
        /// </summary>
        public static LaneNetwork Build(NetworkInput input, JunctionCache cache)
        {
            if (cache != null)
            {
                // The rules a junction reads through statics: when one is replaced, nothing is reused.
                if (!ReferenceEquals(cache.RailRulesStamp, Rail.RailRules.Current) || !ReferenceEquals(cache.SpeedRulesStamp, RoadSpeedRules.Current))
                {
                    cache.Previous.Clear();
                    cache.RailRulesStamp = Rail.RailRules.Current;
                    cache.SpeedRulesStamp = RoadSpeedRules.Current;
                }

                cache.Next = new Dictionary<ulong, List<CachedJunction>>();
                cache.Reused = 0;
                cache.Built = 0;
            }

            LaneNetwork network = BuildWith(input, cache);
            if (cache != null)
            {
                cache.Previous = cache.Next;
                cache.Next = new Dictionary<ulong, List<CachedJunction>>();
            }

            return network;
        }

        /// <summary>The key of junction <paramref name="n"/>, or null when it is not kept (a road meeting it at both ends, a rule naming another road).</summary>
        static JunctionKey KeyOf(NetworkInput input, int n, List<ArmInfo> armList, List<NetLane> lanes, JunctionInput settings)
        {
            var key = new JunctionKey
            {
                Side = input.Side,
                TramSide = input.TramSide,
                Position = input.Nodes[n].Position,
                Outline = input.Nodes[n].Outline?.ToArray(),
                Hatched = input.Nodes[n].Hatched?.ToArray(),
                Arms = new ArmKey[armList.Count],
            };

            ulong hash = 1469598103934665603UL;
            hash = Mix(hash, math.asuint(key.Position.x));
            hash = Mix(hash, math.asuint(key.Position.y));
            hash = Mix(hash, math.asuint(key.Position.z));
            for (int a = 0; a < armList.Count; a++)
            {
                ArmInfo arm = armList[a];
                for (int b = 0; b < a; b++)
                {
                    if (armList[b].Segment == arm.Segment)
                    {
                        return null; // a road from the junction back to itself
                    }
                }

                NetworkInput.Segment seg = input.Segments[arm.Segment];
                var armKey = new ArmKey
                {
                    AtStart = arm.AtStart,
                    Direction = arm.Direction,
                    Centre = arm.Centre,
                    Angle = arm.Angle,
                    LeftHalf = arm.LeftHalf,
                    RightHalf = arm.RightHalf,
                    HalfWidth = arm.Section.HalfWidth,
                    SpeedLimit = arm.Section.SpeedLimit,
                    TrackRadius = TrackJunctionRoom.RadiusOf(seg.Section),
                    Filter = arm.Filter,
                    Sides = seg.Sides,
                    Curve = seg.Curve,
                    SectionId = arm.Section.Id,
                    Class = arm.Section.Class,
                    Network = arm.Section.Network,
                    Specs = arm.Section.Lanes.ToArray(),
                    Lanes = new NetLane[arm.LanesAway.Count],
                };

                for (int k = 0; k < arm.LanesAway.Count; k++)
                {
                    NetLane lane = lanes[arm.LanesAway[k]];
                    // Numbered from the junction: its own node, another node; the pocket's parent by its place in the road.
                    lane.Segment = 0;
                    lane.FromJunction = lane.FromJunction == n ? -1 : lane.FromJunction == lane.ToJunction ? -3 : -2;
                    lane.ToJunction = lane.ToJunction == n ? -1 : lane.ToJunction == lanes[arm.LanesAway[k]].FromJunction ? -3 : -2;
                    lane.PocketParent = lane.PocketParent >= 0 ? lanes[lane.PocketParent].Index : -1;
                    lane.TurnStart = 0;
                    lane.TurnCount = 0;
                    armKey.Lanes[k] = lane;
                    hash = Mix(hash, lane.Key);
                }

                hash = Mix(hash, math.asuint(arm.Angle));
                hash = Mix(hash, arm.AtStart ? 1u : 2u);
                key.Arms[a] = armKey;
            }

            if (settings != null)
            {
                key.HasSettings = true;
                key.Settings = settings.Settings;
                key.ArmSettings = new ArmSettings[armList.Count];
                for (int a = 0; a < armList.Count; a++)
                {
                    key.ArmSettings[a] = settings.Arm(armList[a].Segment);
                }

                if (settings.Stages != null)
                {
                    key.StageGreens = new int[settings.Stages.Count];
                    key.StageMovements = new StageMovementInput[settings.Stages.Count][];
                    for (int s = 0; s < settings.Stages.Count; s++)
                    {
                        key.StageGreens[s] = settings.Stages[s].GreenMs;
                        key.StageMovements[s] = settings.Stages[s].Movements.ToArray();
                        for (int m = 0; m < key.StageMovements[s].Length; m++)
                        {
                            ref StageMovementInput movement = ref key.StageMovements[s][m];
                            movement.FromSegment = SlotOf(armList, movement.FromSegment);
                            movement.ToSegment = SlotOf(armList, movement.ToSegment);
                            if (movement.FromSegment < 0 || movement.ToSegment < 0)
                            {
                                return null;
                            }
                        }
                    }
                }

                if (settings.LaneRules != null)
                {
                    key.Rules = settings.LaneRules.ToArray();
                    for (int r = 0; r < key.Rules.Length; r++)
                    {
                        ref LaneRule rule = ref key.Rules[r];
                        if (rule.FromSegment != LaneRule.Any)
                        {
                            rule.FromSegment = SlotOf(armList, rule.FromSegment);
                            if (rule.FromSegment < 0) return null;
                        }

                        if (rule.ToSegment != LaneRule.Any)
                        {
                            rule.ToSegment = SlotOf(armList, rule.ToSegment);
                            if (rule.ToSegment < 0) return null;
                        }
                    }
                }
            }

            key.Hash = hash;
            return key;
        }

        /// <summary>The arm a segment meets the junction by, or -2 when it does not (a slot is never -1, <see cref="LaneRule.Any"/>).</summary>
        static int SlotOf(List<ArmInfo> armList, int segment)
        {
            for (int a = 0; a < armList.Count; a++)
            {
                if (armList[a].Segment == segment)
                {
                    return a;
                }
            }

            return -2;
        }

        static ulong Mix(ulong hash, ulong value) => (hash ^ value) * 1099511628211UL;

        static CachedJunction Find(JunctionCache cache, JunctionKey key)
        {
            if (!cache.Previous.TryGetValue(key.Hash, out List<CachedJunction> list))
            {
                return null;
            }

            foreach (CachedJunction entry in list)
            {
                if (SameKey(entry.Key, key))
                {
                    return entry;
                }
            }

            return null;
        }

        static void Keep(JunctionCache cache, CachedJunction entry)
        {
            if (!cache.Next.TryGetValue(entry.Key.Hash, out List<CachedJunction> list))
            {
                cache.Next[entry.Key.Hash] = list = new List<CachedJunction>(1);
            }

            list.Add(entry);
        }

        /// <summary>Junction <paramref name="n"/> as built just now (its arms, turns, movements and stages at the ends of the lists), numbered from the junction.</summary>
        static CachedJunction Capture(JunctionKey key, int n, List<ArmInfo> armList, NetJunction junction, int vehicleTurns, List<float2> outlines,
            List<NetArm> arms, List<NetTurn> turns, List<List<int>> conflictLists, List<NetMovement> movements, List<SignalStage> stages,
            bool offsetFromNode)
        {
            var slots = new Dictionary<int, int>();
            for (int a = 0; a < armList.Count; a++)
            {
                for (int k = 0; k < armList[a].LanesAway.Count; k++)
                {
                    slots[armList[a].LanesAway[k]] = (a << 16) | k;
                }
            }

            var entry = new CachedJunction
            {
                Key = key,
                Node = n,
                Outline = outlines.GetRange(junction.OutlineStart, junction.OutlineCount).ToArray(),
                Arms = arms.GetRange(junction.ArmStart, junction.ArmCount).ToArray(),
                Turns = new NetTurn[junction.TurnCount],
                VehicleTurns = vehicleTurns,
                Conflicts = new int[junction.TurnCount][],
                Movements = movements.GetRange(junction.MovementStart, junction.MovementCount).ToArray(),
                Stages = stages.GetRange(junction.StageStart, junction.StageCount).ToArray(),
                Junction = junction,
                OffsetFromNode = offsetFromNode,
            };

            for (int a = 0; a < entry.Arms.Length; a++)
            {
                entry.Arms[a].Segment = a;
            }

            for (int t = 0; t < entry.Turns.Length; t++)
            {
                NetTurn turn = turns[junction.TurnStart + t];
                if (!slots.TryGetValue(turn.From, out int from) || !slots.TryGetValue(turn.To, out int to))
                {
                    return null;
                }

                turn.From = from;
                turn.To = to;
                turn.Movement = turn.Movement >= 0 ? turn.Movement - junction.MovementStart : -1;
                entry.Turns[t] = turn;
                List<int> conflicts = conflictLists[junction.TurnStart + t];
                entry.Conflicts[t] = new int[conflicts.Count];
                for (int c = 0; c < conflicts.Count; c++)
                {
                    entry.Conflicts[t][c] = conflicts[c] - junction.TurnStart;
                }
            }

            return entry;
        }

        /// <summary>Puts a kept junction back as junction <paramref name="n"/>, numbered as this build numbers its node, segments and lanes.</summary>
        static NetJunction Replay(CachedJunction entry, int n, List<ArmInfo> armList, List<float2> outlines, List<NetArm> arms, List<NetTurn> turns,
            List<float2[]> turnLines, List<float4> turnBoxes, List<List<int>> conflictLists, List<NetMovement> movements, List<SignalStage> stages)
        {
            NetJunction junction = entry.Junction;
            junction.Node = n;
            junction.ArmStart = arms.Count;
            junction.TurnStart = turns.Count;
            junction.MovementStart = movements.Count;
            junction.OutlineStart = outlines.Count;
            junction.StageStart = stages.Count;
            if (entry.OffsetFromNode)
            {
                junction.SignalOffsetMs = OffsetOfNode(n);
            }

            outlines.AddRange(entry.Outline);
            for (int a = 0; a < entry.Arms.Length; a++)
            {
                NetArm arm = entry.Arms[a];
                arm.Segment = armList[a].Segment;
                arms.Add(arm);
            }

            for (int t = 0; t < entry.Turns.Length; t++)
            {
                NetTurn turn = entry.Turns[t];
                turn.Junction = n;
                turn.From = armList[turn.From >> 16].LanesAway[turn.From & 0xFFFF];
                turn.To = armList[turn.To >> 16].LanesAway[turn.To & 0xFFFF];
                turn.Movement = turn.Movement >= 0 ? turn.Movement + junction.MovementStart : -1;
                if (t >= entry.VehicleTurns)
                {
                    turn.Key ^= (ulong)entry.Node ^ (ulong)n; // a walking turn's key has its node in it (WalkingTurn)
                }

                turns.Add(turn);
                turnLines.Add(null);
                turnBoxes.Add(default);
                var conflicts = new List<int>(entry.Conflicts[t].Length);
                foreach (int c in entry.Conflicts[t])
                {
                    conflicts.Add(c + junction.TurnStart);
                }

                conflictLists.Add(conflicts);
            }

            for (int m = 0; m < entry.Movements.Length; m++)
            {
                NetMovement movement = entry.Movements[m];
                movement.Junction = n;
                movements.Add(movement);
            }

            stages.AddRange(entry.Stages);
            return junction;
        }

        /// <summary>A signalled junction's offset in its cycle when the player set none: from its node.</summary>
        static int OffsetOfNode(int n) => (int)(math.hash(new int2(n, 0x5161)) % 30_000u);

        // ---------------------------------------------------------------- comparing keys, bit for bit

        static bool Same(float a, float b) => math.asuint(a) == math.asuint(b);

        static bool Same(float2 a, float2 b) => Same(a.x, b.x) && Same(a.y, b.y);

        static bool Same(float3 a, float3 b) => Same(a.x, b.x) && Same(a.y, b.y) && Same(a.z, b.z);

        static bool Same(in Bezier3 a, in Bezier3 b) => Same(a.A, b.A) && Same(a.B, b.B) && Same(a.C, b.C) && Same(a.D, b.D);

        static bool SameSpec(in LaneSpec a, in LaneSpec b) =>
            a.Type == b.Type && a.Direction == b.Direction && Same(a.Width, b.Width) && a.Surface == b.Surface && a.Turns == b.Turns &&
            a.Change == b.Change && Same(a.SpeedLimit, b.SpeedLimit) && a.Vehicles == b.Vehicles && a.TramForm == b.TramForm && a.Mapped == b.Mapped;

        /// <summary>The number of <see cref="NetLane"/> fields <see cref="SameLane"/> compares: a test checks it against the struct, so a new field is not forgotten.</summary>
        public const int KeyedLaneFields = 44;

        /// <summary>The number of <see cref="LaneSpec"/> fields <see cref="SameSpec"/> compares.</summary>
        public const int KeyedSpecFields = 10;

        static bool SamePath(Bezier3[] a, Bezier3[] b)
        {
            if (ReferenceEquals(a, b)) return true;
            if (a == null || b == null || a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++)
            {
                if (!Same(a[i], b[i])) return false;
            }

            return true;
        }

        static bool SameLane(in NetLane a, in NetLane b) =>
            a.Segment == b.Segment && a.Index == b.Index && a.Key == b.Key && a.Type == b.Type && a.Direction == b.Direction &&
            a.Surface == b.Surface && a.Allowed == b.Allowed && a.AccessOnly == b.AccessOnly && Same(a.MaxHeight, b.MaxHeight) && a.Vehicles == b.Vehicles &&
            a.Turns == b.Turns && a.Change == b.Change && a.Kerb.Equals(b.Kerb) && a.Overhead == b.Overhead && a.GaugeMm == b.GaugeMm &&
            a.RailKind == b.RailKind && a.GaugeChanger == b.GaugeChanger && a.ChangerSecondMm == b.ChangerSecondMm && a.Power.Equals(b.Power) && a.RubberTyred == b.RubberTyred && a.Glazed == b.Glazed && a.Trough == b.Trough && a.WrongLine == b.WrongLine && a.Gauntlet == b.Gauntlet && a.MappedTrack == b.MappedTrack && Same(a.Curve, b.Curve) && SamePath(a.Path, b.Path) &&
            Same(a.Length, b.Length) && Same(a.Width, b.Width) && Same(a.SpeedLimit, b.SpeedLimit) && Same(a.HeavySpeedLimit, b.HeavySpeedLimit) &&
            Same(a.CurveSpeed, b.CurveSpeed) && a.Tunnel == b.Tunnel && a.OnSurface == b.OnSurface && Same(a.StairPace, b.StairPace) && a.Class == b.Class && a.DangerousGoods == b.DangerousGoods &&
            a.Pocket == b.Pocket && a.PocketParent == b.PocketParent && Same(a.PocketTaper, b.PocketTaper) &&
            a.FromJunction == b.FromJunction && a.ToJunction == b.ToJunction && a.TurnStart == b.TurnStart && a.TurnCount == b.TurnCount;

        static bool SameArm(ArmKey a, ArmKey b)
        {
            if (a.AtStart != b.AtStart || !Same(a.Direction, b.Direction) || !Same(a.Centre, b.Centre) || !Same(a.Angle, b.Angle) ||
                !Same(a.LeftHalf, b.LeftHalf) || !Same(a.RightHalf, b.RightHalf) || !Same(a.HalfWidth, b.HalfWidth) ||
                !Same(a.SpeedLimit, b.SpeedLimit) || !Same(a.TrackRadius, b.TrackRadius) || a.Filter != b.Filter || !Nullable.Equals(a.Sides, b.Sides) || !Same(a.Curve, b.Curve) ||
                !string.Equals(a.SectionId, b.SectionId, StringComparison.Ordinal) || a.Class != b.Class || a.Network != b.Network ||
                a.Specs.Length != b.Specs.Length || a.Lanes.Length != b.Lanes.Length)
            {
                return false;
            }

            for (int i = 0; i < a.Specs.Length; i++)
            {
                if (!SameSpec(a.Specs[i], b.Specs[i])) return false;
            }

            for (int i = 0; i < a.Lanes.Length; i++)
            {
                if (!SameLane(a.Lanes[i], b.Lanes[i])) return false;
            }

            return true;
        }

        static bool SameKey(JunctionKey a, JunctionKey b)
        {
            if (a.Hash != b.Hash || a.Side != b.Side || a.TramSide != b.TramSide || !Same(a.Position, b.Position) ||
                a.Arms.Length != b.Arms.Length || (a.Outline == null) != (b.Outline == null) || a.HasSettings != b.HasSettings)
            {
                return false;
            }

            if (a.Outline != null)
            {
                if (a.Outline.Length != b.Outline.Length) return false;
                for (int i = 0; i < a.Outline.Length; i++)
                {
                    if (!Same(a.Outline[i], b.Outline[i])) return false;
                }
            }

            if ((a.Hatched?.Length ?? 0) != (b.Hatched?.Length ?? 0)) return false;
            for (int i = 0; i < (a.Hatched?.Length ?? 0); i++)
            {
                if (a.Hatched[i].Length != b.Hatched[i].Length) return false;
                for (int k = 0; k < a.Hatched[i].Length; k++)
                {
                    if (!Same(a.Hatched[i][k], b.Hatched[i][k])) return false;
                }
            }

            for (int i = 0; i < a.Arms.Length; i++)
            {
                if (!SameArm(a.Arms[i], b.Arms[i])) return false;
            }

            if (!a.HasSettings)
            {
                return true;
            }

            if (!a.Settings.Equals(b.Settings) || (a.StageGreens == null) != (b.StageGreens == null) || (a.Rules == null) != (b.Rules == null))
            {
                return false;
            }

            for (int i = 0; i < a.ArmSettings.Length; i++)
            {
                if (!a.ArmSettings[i].Equals(b.ArmSettings[i])) return false;
            }

            if (a.StageGreens != null)
            {
                if (a.StageGreens.Length != b.StageGreens.Length) return false;
                for (int s = 0; s < a.StageGreens.Length; s++)
                {
                    if (a.StageGreens[s] != b.StageGreens[s] || a.StageMovements[s].Length != b.StageMovements[s].Length) return false;
                    for (int m = 0; m < a.StageMovements[s].Length; m++)
                    {
                        StageMovementInput x = a.StageMovements[s][m], y = b.StageMovements[s][m];
                        if (x.FromSegment != y.FromSegment || x.ToSegment != y.ToSegment || x.Crossing != y.Crossing || x.Yield != y.Yield || x.Traffic != y.Traffic) return false;
                    }
                }
            }

            if (a.Rules != null)
            {
                if (a.Rules.Length != b.Rules.Length) return false;
                for (int r = 0; r < a.Rules.Length; r++)
                {
                    if (!a.Rules[r].Equals(b.Rules[r])) return false;
                }
            }

            return true;
        }
    }
}
