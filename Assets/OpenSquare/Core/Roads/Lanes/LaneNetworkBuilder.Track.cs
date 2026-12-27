// Railway and tram turns through nodes: curves, switches and their speeds (#1147, #1154, #1142). OpenSquare's own (MIT); not from A/B Street.

using System.Collections.Generic;
using OpenSquare.Core.Rail;
using Unity.Mathematics;

namespace OpenSquare.Core.Roads.Lanes
{
    public static partial class LaneNetworkBuilder
    {
        /// <summary>
        /// A track turn's curve from one lane's end to the next's start: where
        /// the lanes' lines meet ahead of both, a curve of one radius between
        /// tangent points equally far from where they meet, run straight from
        /// the farther lane end first (a switch, then its curve); otherwise (an
        /// S between offset tracks, or straight on) a smooth cubic.
        /// <paramref name="radius"/> is the curve's radius (infinite straight on),
        /// <paramref name="turnDegrees"/> how far it turns.
        /// </summary>
        static Bezier3 TrackTurn(in Bezier3 from, in Bezier3 to, out float radius, out float turnDegrees)
        {
            float3 p0 = from.D, p3 = to.A;
            float3 d0 = from.Direction(1f), d3 = to.Direction(0f);
            turnDegrees = math.degrees(math.acos(math.clamp(math.dot(d0.xz, d3.xz), -1f, 1f)));
            float gap = math.distance(p0.xz, p3.xz);

            if (turnDegrees >= RailBends.StraightDegrees && turnDegrees < 179f &&
                LineIntersection(p0.xz, d0.xz, p3.xz, d3.xz, out float2 meet))
            {
                float s = math.dot(meet - p0.xz, d0.xz), u = math.dot(p3.xz - meet, d3.xz);
                if (s > 1e-3f && u > 1e-3f)
                {
                    float tangent = math.min(s, u);
                    radius = RailBends.RadiusFor(tangent, turnDegrees);
                    // A cubic close to a circular arc: handles (4/3) tan(θ/4) R long.
                    float handle = 4f / 3f * math.tan(math.radians(turnDegrees) * 0.25f) * radius;
                    return new Bezier3(p0, p0 + d0 * (s - tangent + handle), p3 - d3 * (u - tangent + handle), p3);
                }
            }

            float length = math.max(gap * (turnDegrees < RailBends.StraightDegrees ? 1f / 3f : 0.5f), 0.1f);
            var curve = new Bezier3(p0, p0 + d0 * length, p3 - d3 * length, p3);
            radius = RailSections.MinRadius(curve, 16);
            return curve;
        }

        /// <summary>
        /// Whether a tram track and a railway track meet as one line (#1111): tram
        /// track runs on into light-rail track of its gauge (a tram leaving the
        /// street for its own formation), and trams run along it. Where the tram
        /// track ends at the node (<paramref name="tramTrackEndsHere"/>), it runs on
        /// into commuter and main-line track of its gauge too, for tram-trains
        /// (#1263, <see cref="Transit.TramTrains.TramTrackJoins"/>). Other railways
        /// keep apart from tram track.
        /// </summary>
        public static bool TramJoinsLightRail(in NetLane a, in NetLane b, bool tramTrackEndsHere = false)
        {
            if ((a.Type == LaneType.LightRail) == (b.Type == LaneType.LightRail))
            {
                return false;
            }

            NetLane rail = a.Type == LaneType.LightRail ? b : a, tram = a.Type == LaneType.LightRail ? a : b;
            return rail.Type == LaneType.Rail && rail.RailKind > 0 && !rail.GaugeChanger &&
                   Transit.TramTrains.TramTrackJoins((RailKind)(rail.RailKind - 1), tramTrackEndsHere) &&
                   Transit.Traction.TrackGauge(rail.GaugeMm) == Transit.Traction.TrackGauge(tram.GaugeMm);
        }

        /// <summary>
        /// Whether railway lane <paramref name="a"/> runs on into <paramref name="b"/> (#1151): track of one
        /// gauge or of its family, any track through a plain gauge changer, and through a changer between two
        /// gauges only track of those two (Spain's Talgo changers, Poland's SUW 2000).
        /// </summary>
        static bool RailJoins(in NetLane a, in NetLane b)
        {
            if (a.GaugeChanger && b.GaugeChanger) return true;
            if (a.GaugeChanger) return Rail.GaugeChangers.Joins(a.GaugeMm, a.ChangerSecondMm, b.GaugeMm);
            if (b.GaugeChanger) return Rail.GaugeChangers.Joins(b.GaugeMm, b.ChangerSecondMm, a.GaugeMm);
            return Transit.Traction.GaugeFits(a.GaugeMm, b.GaugeMm);
        }

        /// <summary>The least curve radius of a railway lane's line, metres; 0 when its kind is unknown (tram track in a street).</summary>
        static float LeastRadius(in NetLane lane) =>
            lane.Type == LaneType.Rail && lane.RailKind > 0 ? RailRules.Current.MinCurveRadius((RailKind)(lane.RailKind - 1), 0f, lane.GaugeMm) : 0f;

        /// <summary>The kind of railway a track lane is, light rail for tram track.</summary>
        static RailKind TrackKind(in NetLane lane) =>
            lane.Type == LaneType.Rail && lane.RailKind > 0 ? (RailKind)(lane.RailKind - 1) : RailKind.LightRail;

        /// <summary>
        /// Whether a track turn is laid (#1154, #1142). A railway bend between
        /// the only two railway arms of a node is the only way through: it is
        /// always laid, eased as far as the junction's room allows
        /// (<see cref="TrackJunctionRoom"/>) and taken at its curve's speed. A
        /// branch leaves through a switch: straight from it up to
        /// <see cref="RailBends.SwitchDegrees"/> (with a little slack), or
        /// sharper when the junction has room for a curve of the line's least
        /// radius beyond it. A tram turns street corners, at most
        /// <see cref="RailBends.TramMaxTurnDegrees"/>. Light-rail track meeting
        /// streets (<paramref name="street"/>) turns their corners as trams do, on
        /// curves down to its gauge's tightest street curve (#1258,
        /// <see cref="TramCurves.MinRadius"/>), not the open line's.
        /// </summary>
        static bool LaysTrackTurn(in NetLane from, in NetLane to, int railArms, float turnDegrees, float radius, bool street = false)
        {
            if (from.Type == LaneType.LightRail || to.Type == LaneType.LightRail)
            {
                return turnDegrees <= RailBends.TramMaxTurnDegrees + RailBends.AngleTolerance;
            }

            if (railArms <= 2 || RailBends.WithinSwitch(turnDegrees))
            {
                return true;
            }

            if (street && TrackKind(from) == RailKind.LightRail && TrackKind(to) == RailKind.LightRail)
            {
                // A tram corner (#1258): no hairpin, and a curve no tighter than the gauge's street track.
                return turnDegrees <= RailBends.TramMaxTurnDegrees + RailBends.AngleTolerance &&
                       RailBends.WideEnough(radius, math.max(TramCurves.MinRadius(from.GaugeMm), TramCurves.MinRadius(to.GaugeMm)));
            }

            float least = math.max(LeastRadius(from), LeastRadius(to));
            return least > 0f && RailBends.WideEnough(radius, least);
        }

        /// <summary>
        /// The speed of a track turn, m/s (#1147): the slower lane's, and on a
        /// railway no faster than its curve allows (straight on: line speed, not
        /// the junction's). A tram in a street takes it at the speed of its curve's
        /// radius, laid level, by the rule its street's bends follow too (#1308,
        /// <see cref="TramTrackCurves"/>): on and off tram track, and where
        /// light-rail track of its own turns a street corner
        /// (<paramref name="street"/>). A switch's diverging road is slowed further
        /// by <see cref="MarkSwitches"/>.
        /// </summary>
        static float TrackTurnSpeed(in NetLane from, in NetLane to, in Bezier3 curve, float radius, bool street)
        {
            float speed = math.min(from.SpeedLimit, to.SpeedLimit);
            bool tram = from.Type == LaneType.LightRail || to.Type == LaneType.LightRail ||
                        street && TrackKind(from) == RailKind.LightRail && TrackKind(to) == RailKind.LightRail;
            if (!tram)
            {
                return float.IsInfinity(radius) ? speed : math.min(speed, RailRules.Current.CurveSpeed(TrackKind(from), radius));
            }

            return TramCurves.CurveSpeed(TramTrackCurves.Radius(curve), from.GaugeMm, speed);
        }

        /// <summary>Across its arm at the node, metres to the right of its travel, of a track lane's end there (to match tracks in order).</summary>
        static float TrackLateral(in NetLane lane, ArmInfo arm, int node, bool arriving)
        {
            float3 end;
            if (arriving)
            {
                Arrives(lane, node, out Bezier3 curve);
                end = curve.D;
            }
            else
            {
                Leaves(lane, node, out Bezier3 curve);
                end = curve.A;
            }

            float2 travel = arriving ? -arm.Direction : arm.Direction;
            return math.dot(end.xz - arm.Centre.xz, new float2(travel.y, -travel.x));
        }

        /// <summary>
        /// Each railway track runs on into its own track beyond the node (#1147):
        /// where as many tracks arrive from one arm as leave by another, they are
        /// joined in order across the line, so a four-track line has no crossover
        /// at every node. Where the counts differ (four tracks into two, a branch),
        /// every join is kept: those are switches. The player's lane connections
        /// can still lay a crossover (they choose from every possible turn).
        /// </summary>
        static List<(NetTurn turn, int srcArm, int dstArm)> MatchTracksInLine(List<(NetTurn turn, int srcArm, int dstArm)> input,
            List<NetLane> lanes, List<ArmInfo> armList, int node)
        {
            var groups = new SortedDictionary<long, List<int>>();
            for (int i = 0; i < input.Count; i++)
            {
                NetTurn t = input[i].turn;
                if (lanes[t.From].Type != LaneType.Rail || lanes[t.To].Type != LaneType.Rail)
                {
                    continue;
                }

                long key = ((long)input[i].srcArm << 32) | (uint)input[i].dstArm;
                if (!groups.TryGetValue(key, out List<int> group))
                {
                    groups[key] = group = new List<int>();
                }

                group.Add(i);
            }

            var drop = new HashSet<int>();
            foreach (List<int> group in groups.Values)
            {
                var src = new List<int>();
                var dst = new List<int>();
                foreach (int i in group)
                {
                    if (!src.Contains(input[i].turn.From)) src.Add(input[i].turn.From);
                    if (!dst.Contains(input[i].turn.To)) dst.Add(input[i].turn.To);
                }

                if (src.Count < 2 || src.Count != dst.Count)
                {
                    continue;
                }

                ArmInfo srcArm = armList[input[group[0]].srcArm], dstArm = armList[input[group[0]].dstArm];
                src.Sort((a, b) => TrackLateral(lanes[a], srcArm, node, true).CompareTo(TrackLateral(lanes[b], srcArm, node, true)));
                dst.Sort((a, b) => TrackLateral(lanes[a], dstArm, node, false).CompareTo(TrackLateral(lanes[b], dstArm, node, false)));
                foreach (int i in group)
                {
                    if (src.IndexOf(input[i].turn.From) != dst.IndexOf(input[i].turn.To))
                    {
                        drop.Add(i);
                    }
                }
            }

            if (drop.Count == 0)
            {
                return input;
            }

            var result = new List<(NetTurn, int, int)>(input.Count - drop.Count);
            for (int i = 0; i < input.Count; i++)
            {
                if (!drop.Contains(i)) result.Add(input[i]);
            }

            return result;
        }

        /// <summary>
        /// The speed a junction's switch is laid for, m/s: the faster line's. A railway's is
        /// its arms' line speed, not a speed restriction signed on its tracks (#1002), which
        /// changes no switch; a tram's (or with no arms given) its lanes' limits.
        /// </summary>
        static float LineSpeed(in NetLane from, in NetLane to, int srcArm, int dstArm, List<ArmInfo> arms, bool tram)
        {
            float lanes = math.max(from.SpeedLimit, to.SpeedLimit);
            if (tram || arms == null || srcArm < 0 || dstArm < 0 || srcArm >= arms.Count || dstArm >= arms.Count) return lanes;
            return math.max(lanes, math.max(arms[srcArm].Section.SpeedLimit, arms[dstArm].Section.SpeedLimit));
        }

        /// <summary>
        /// Marks the switches among a node's track turns (#1147): where a track
        /// lane has two or more turns out (a facing switch) or in (a trailing
        /// one), each of them passes the switch (<see cref="NetTurn.SwitchSize"/>),
        /// the straightest (by <see cref="Bend"/>, so a crossover's S counts as
        /// diverging at both its switches) runs on along the straight road and every other takes
        /// the diverging road (<see cref="NetTurn.Diverging"/>), slowed to the
        /// switch's diverging speed. The switch is the line's size for its speed
        /// (<see cref="RailSwitches.ForLine"/>) or the one the player chose for the
        /// junction (<paramref name="chosenSize"/>, not for trams), or the largest
        /// whose curve fits the turn's when the junction has less room. Single tram
        /// track that opens into double track is a switch too (<see cref="MarkLoopEnds"/>, #1279).
        /// </summary>
        static List<(NetTurn turn, int srcArm, int dstArm)> MarkSwitches(List<(NetTurn turn, int srcArm, int dstArm)> chosen, List<NetLane> lanes, byte chosenSize = 0,
            List<ArmInfo> arms = null)
        {
            var outOf = new Dictionary<int, int>();
            var into = new Dictionary<int, int>();
            var straightestOut = new Dictionary<int, float>();
            var straightestIn = new Dictionary<int, float>();
            var leaving = new float[chosen.Count];
            var joining = new float[chosen.Count];
            for (int i = 0; i < chosen.Count; i++)
            {
                NetTurn t = chosen[i].turn;
                if (!lanes[t.From].Type.IsTrack() || !lanes[t.To].Type.IsTrack() || t.Type == TurnType.UTurn)
                {
                    continue;
                }

                leaving[i] = Bend(t.Curve, 0f);
                joining[i] = Bend(t.Curve, 1f);
                outOf[t.From] = outOf.TryGetValue(t.From, out int o) ? o + 1 : 1;
                into[t.To] = into.TryGetValue(t.To, out int n) ? n + 1 : 1;
                straightestOut[t.From] = straightestOut.TryGetValue(t.From, out float so) ? math.min(so, leaving[i]) : leaving[i];
                straightestIn[t.To] = straightestIn.TryGetValue(t.To, out float si) ? math.min(si, joining[i]) : joining[i];
            }

            if (outOf.Count == 0)
            {
                return chosen;
            }

            var result = new List<(NetTurn, int, int)>(chosen.Count);
            for (int i = 0; i < chosen.Count; i++)
            {
                (NetTurn turn, int srcArm, int dstArm) entry = chosen[i];
                NetTurn t = entry.turn;
                bool facing = outOf.TryGetValue(t.From, out int o) && o >= 2;
                bool trailing = into.TryGetValue(t.To, out int n) && n >= 2;
                if (!facing && !trailing)
                {
                    result.Add(entry);
                    continue;
                }

                NetLane from = lanes[t.From], to = lanes[t.To];
                bool tram = from.Type == LaneType.LightRail || to.Type == LaneType.LightRail;
                RailKind kind = TrackKind(from);
                float radius = RailSections.MinRadius(t.Curve, 16);
                byte size = !tram && chosenSize > 0 && chosenSize <= RailSwitches.Sizes.Length && !RailSwitches.Sizes[chosenSize - 1].Tram
                    ? chosenSize
                    : RailSwitches.ForLine(kind, LineSpeed(from, to, entry.srcArm, entry.dstArm, arms, tram), tram);
                while (!tram && size >= 2 && !RailSwitches.Sizes[size - 2].Tram && !RailBends.WideEnough(radius, RailSwitches.Sizes[size - 1].Radius))
                {
                    size--; // the largest switch whose curve fits the junction's
                }

                t.SwitchSize = size;
                t.Diverging = (facing && leaving[i] > straightestOut[t.From] + RailBends.AngleTolerance) ||
                              (trailing && joining[i] > straightestIn[t.To] + RailBends.AngleTolerance);
                if (t.Diverging)
                {
                    float diverging = RailSwitches.DivergingSpeed(size, kind);
                    float current = t.SpeedLimit > 0f ? t.SpeedLimit : Core.Traffic.TrafficNetworkBuilder.DefaultTurnSpeed;
                    t.SpeedLimit = math.min(current, diverging);
                }

                entry.turn = t;
                result.Add(entry);
            }

            MarkLoopEnds(result, lanes, outOf, into, leaving, joining, chosenSize, arms);
            return result;
        }

        /// <summary>Single track trams run both ways, in a street or light rail of its own (#1279); not gauntlet track.</summary>
        internal static bool IsSingleTramTrack(in NetLane lane) =>
            IsSingleTrack(lane) && TrackKind(lane) == RailKind.LightRail;

        /// <summary>Whether single track of a kind opens into double through a switch (#1279, #1324): lines on steel rails, light rail to high speed; not rack lines and guideways.</summary>
        internal static bool HasLoopSwitches(RailKind kind) => kind <= RailKind.HighSpeed;

        /// <summary>Single track run both ways, a tram's or a railway's (<see cref="HasLoopSwitches"/>); not gauntlet track, nor one of a railway's double tracks run on the wrong line.</summary>
        internal static bool IsSingleTrack(in NetLane lane) =>
            IsTwoWayTrack(lane) && lane.Direction == LaneDirection.Both && !lane.Gauntlet && lane.Type.IsTrack() && HasLoopSwitches(TrackKind(lane));

        /// <summary>
        /// Marks the switch where single track (a tram's in a street, or a railway's, #1324) meets double track, the
        /// end of a passing loop (#1279): one turn leaves the single lane and one comes into it, off another track.
        /// A tram has no choice there, but its wheels pass a switch: facing on the way out, trailing on the way
        /// in. Both turns carry the largest tram switch their curves allow (a railway's, the line's size for its speed
        /// or the one chosen for the junction, <paramref name="chosenSize"/>, or the largest that fits), and the more bent of the two, if one
        /// is, takes its diverging road. Gauntlet track has none: its rails only close up.
        /// </summary>
        static void MarkLoopEnds(List<(NetTurn turn, int srcArm, int dstArm)> turns, List<NetLane> lanes, Dictionary<int, int> outOf, Dictionary<int, int> into,
            float[] leaving, float[] joining, byte chosenSize, List<ArmInfo> arms)
        {
            for (int o = 0; o < turns.Count; o++)
            {
                NetTurn outward = turns[o].turn;
                NetLane single = lanes[outward.From];
                if (!IsSingleTrack(single) ||
                    outward.SwitchSize > 0 || !outOf.TryGetValue(outward.From, out int outs) || outs != 1 || !into.TryGetValue(outward.From, out int ins) || ins != 1)
                {
                    continue;
                }

                for (int i = 0; i < turns.Count; i++)
                {
                    NetTurn inward = turns[i].turn;
                    if (inward.To != outward.From || inward.From == outward.To || inward.SwitchSize > 0 || inward.Type == TurnType.UTurn ||
                        !lanes[inward.From].Type.IsTrack() || lanes[inward.From].Gauntlet || lanes[outward.To].Gauntlet)
                    {
                        continue;
                    }

                    float radius = math.min(RailSections.MinRadius(outward.Curve, 16), RailSections.MinRadius(inward.Curve, 16));
                    RailKind kind = IsSingleTramTrack(single) ? RailKind.LightRail : TrackKind(single);
                    bool tram = kind == RailKind.LightRail;
                    RailSwitches.SwitchRange(tram, out byte size, out byte largest);
                    if (!tram)
                    {
                        largest = chosenSize > 0 && chosenSize <= largest && !RailSwitches.Sizes[chosenSize - 1].Tram
                            ? chosenSize
                            : RailSwitches.ForLine(kind, LineSpeed(single, lanes[outward.To], turns[o].srcArm, turns[o].dstArm, arms, tram: false));
                    }

                    for (int k = size; k < largest; k++)
                    {
                        if (RailBends.WideEnough(radius, RailSwitches.Sizes[k].Radius)) size = (byte)(k + 1);
                    }

                    outward.SwitchSize = inward.SwitchSize = size;
                    outward.Diverging = leaving[o] > joining[i] + RailBends.AngleTolerance;
                    inward.Diverging = joining[i] > leaving[o] + RailBends.AngleTolerance;
                    float most = RailSwitches.DivergingSpeed(size, kind);
                    if (outward.Diverging) outward.SpeedLimit = math.min(outward.SpeedLimit > 0f ? outward.SpeedLimit : Core.Traffic.TrafficNetworkBuilder.DefaultTurnSpeed, most);
                    if (inward.Diverging) inward.SpeedLimit = math.min(inward.SpeedLimit > 0f ? inward.SpeedLimit : Core.Traffic.TrafficNetworkBuilder.DefaultTurnSpeed, most);
                    turns[o] = (outward, turns[o].srcArm, turns[o].dstArm);
                    turns[i] = (inward, turns[i].srcArm, turns[i].dstArm);
                    break;
                }
            }
        }

        /// <summary>
        /// How far sideways a lane rule from one railway track to another steps through a node,
        /// metres (#1116): 0 when the second track runs straight on from the first, the spacing
        /// of the tracks for a crossover's diagonal. Each lane is told by its cross-section and
        /// index, and by which end of its segment is at the node (<paramref name="fromEndsHere"/>:
        /// the first segment's End; <paramref name="toStartsHere"/>: the second's Start).
        /// </summary>
        public static float TrackStep(CrossSection from, int fromLane, bool fromEndsHere, CrossSection to, int toLane, bool toStartsHere) =>
            math.abs(TrackStepRight(from, fromLane, fromEndsHere, to, toLane, toStartsHere));

        /// <summary><see cref="TrackStep"/> with its side: metres to the right of the way through the node, negative to the left; the same read from either end.</summary>
        public static float TrackStepRight(CrossSection from, int fromLane, bool fromEndsHere, CrossSection to, int toLane, bool toStartsHere)
        {
            if (from == null || to == null || fromLane < 0 || toLane < 0 || fromLane >= from.Lanes.Count || toLane >= to.Lanes.Count)
            {
                return 0f;
            }

            if (from.Lanes[fromLane].Type != LaneType.Rail || to.Lanes[toLane].Type != LaneType.Rail)
            {
                return 0f;
            }

            // Right of the way through the node: a segment read from its End to its Start has its sides swapped.
            float a = from.LaneOffset(fromLane) * (fromEndsHere ? 1f : -1f);
            float b = to.LaneOffset(toLane) * (toStartsHere ? 1f : -1f);
            return b - a;
        }

        /// <summary>
        /// How far a track turn's heading strays from its heading at one end
        /// (<paramref name="end"/> 0, its start: a facing switch's toe; 1, its end:
        /// a trailing one's), degrees, the most along it. A branch strays by its
        /// whole turn; a crossover's diagonal (#1116), an S from one track to the
        /// one beside it, by its angle, though it ends heading as it began; a
        /// straight run not at all.
        /// </summary>
        static float Bend(in Bezier3 curve, float end)
        {
            float2 from = math.normalizesafe(curve.Direction(end).xz);
            float most = 0f;
            for (int k = 0; k <= 8; k++)
            {
                float2 d = math.normalizesafe(curve.Direction(k / 8f).xz);
                most = math.max(most, math.degrees(math.acos(math.clamp(math.dot(from, d), -1f, 1f))));
            }

            return most;
        }
    }
}
