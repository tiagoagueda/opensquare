// Wrong-line running through crossovers between tracks that run opposite ways (#1116). OpenSquare's own (MIT); not from A/B Street.

using System.Collections.Generic;
using Unity.Mathematics;

namespace OpenSquare.Core.Roads.Lanes
{
    public static partial class LaneNetworkBuilder
    {
        /// <summary>
        /// How far along the line wrong-line running reaches from its crossover, metres (#1116):
        /// far enough for a terminus's platforms or a turnback station beyond it, not the whole line.
        /// </summary>
        public const float WrongLineReachMetres = 2000f;

        /// <summary>Most a track may stray across the line from the one it runs on into, metres, to be the same track straight on.</summary>
        const float InLineMetres = 1f;

        /// <summary>
        /// The railway tracks trains may run against their way (#1116, decided 15 Dec 2026: signalled
        /// wrong-line running), by segment and lane index. A lane rule at a node that joins two tracks
        /// running opposite ways (a crossover between them) takes a train onto the second against its
        /// way, or off the first having run it against its way; that track may then be run the other
        /// way from the node along the line, through each node where the line simply runs on (two
        /// arms, as many tracks each side, the track in the same place across the line and run the same
        /// way), up to <see cref="WrongLineReachMetres"/> of it outside tunnels, until the line branches, ends, or the track
        /// beyond runs the train's way. Only exact rules count (the import's crossovers, the player's
        /// lane connections), never one for any lane. In segment and lane order, the same on every machine.
        /// </summary>
        public static HashSet<(int segment, int lane)> WrongLineTracks(NetworkInput input)
        {
            var wrong = new HashSet<(int segment, int lane)>();
            List<int>[] at = null;
            for (int n = 0; n < input.Nodes.Count; n++)
            {
                List<LaneRule> rules = input.Nodes[n].Junction?.LaneRules;
                if (rules == null) continue;
                foreach (LaneRule rule in rules)
                {
                    if (rule.Kind != LaneRuleKind.Connect || !rule.Exact || rule.FromSegment == rule.ToSegment) continue;
                    if (!OneWayTrack(input, rule.FromSegment, rule.FromLane, n, out bool fromAtStart) ||
                        !OneWayTrack(input, rule.ToSegment, rule.ToLane, n, out bool toAtStart))
                    {
                        continue;
                    }

                    // Arriving on the first track: run its way, it ends at the node; leaving on the second: it starts there.
                    bool fromAgainst = !RunsTowards(input, rule.FromSegment, rule.FromLane, fromAtStart);
                    bool toAgainst = RunsTowards(input, rule.ToSegment, rule.ToLane, toAtStart);
                    if (fromAgainst == toAgainst) continue; // both its way (a crossover between tracks run the same way), or neither
                    at ??= SegmentsAt(input);
                    if (fromAgainst) Reach(input, at, rule.FromSegment, rule.FromLane, n, wrong);
                    else Reach(input, at, rule.ToSegment, rule.ToLane, n, wrong);
                }
            }

            return wrong;
        }

        /// <summary>Whether a segment's lane is railway track run one way, the segment meeting node <paramref name="node"/> at one end only (<paramref name="atStart"/>: its start).</summary>
        static bool OneWayTrack(NetworkInput input, int segment, int lane, int node, out bool atStart)
        {
            atStart = false;
            if (segment < 0 || segment >= input.Segments.Count) return false;
            NetworkInput.Segment s = input.Segments[segment];
            if (s.Section == null || lane < 0 || lane >= s.Section.Lanes.Count || s.Start == s.End) return false;
            LaneSpec spec = s.Section.Lanes[lane];
            if (spec.Type != LaneType.Rail || spec.Direction == LaneDirection.Both) return false;
            if (s.Start != node && s.End != node) return false;
            atStart = s.Start == node;
            return true;
        }

        /// <summary>Whether a one-way track's trains run towards the segment's end at the node (<paramref name="atStart"/>: its start).</summary>
        static bool RunsTowards(NetworkInput input, int segment, int lane, bool atStart) =>
            (input.Segments[segment].Section.Lanes[lane].Direction == LaneDirection.Forward) != atStart;

        /// <summary>Each node's segments, in segment order.</summary>
        static List<int>[] SegmentsAt(NetworkInput input)
        {
            var at = new List<int>[input.Nodes.Count];
            for (int n = 0; n < at.Length; n++) at[n] = new List<int>();
            for (int s = 0; s < input.Segments.Count; s++)
            {
                NetworkInput.Segment seg = input.Segments[s];
                if (seg.Start >= 0 && seg.Start < at.Length) at[seg.Start].Add(s);
                if (seg.End != seg.Start && seg.End >= 0 && seg.End < at.Length) at[seg.End].Add(s);
            }

            return at;
        }

        /// <summary>Marks a track run against its way from node <paramref name="from"/>, and the same track on along the line (<see cref="WrongLineTracks"/>).</summary>
        static void Reach(NetworkInput input, List<int>[] at, int segment, int lane, int from, HashSet<(int, int)> wrong)
        {
            float run = 0f;
            for (int guard = 0; guard < input.Segments.Count; guard++)
            {
                if (!wrong.Add((segment, lane))) return; // reached already, from here or another crossover
                NetworkInput.Segment s = input.Segments[segment];
                if (!s.Tunnel) run += s.Curve.Length(); // in a tunnel as far as the next crossover, so one bore can carry both ways (#1679)
                int node = s.Start == from ? s.End : s.Start;
                if (run >= WrongLineReachMetres || node < 0 || node >= at.Length || at[node].Count != 2) return;
                int next = at[node][0] == segment ? at[node][1] : at[node][0];
                NetworkInput.Segment n = input.Segments[next];
                if (next == segment || n.Start == n.End || n.Section == null) return;
                int k = TrackInLine(s.Built ?? s.Section, lane, s.End == node, n.Built ?? n.Section, n.Start == node); // as built: works close some tracks (#1679)
                if (k < 0 || n.Section.Lanes[k].Direction == LaneDirection.Both || n.Section.Lanes[k].Type != LaneType.Rail) return;
                // Run against its way beyond too: the train is still on the wrong line (else it is back on the right one).
                bool againstHere = !RunsTowards(input, segment, lane, s.Start == node);
                bool againstThere = RunsTowards(input, next, k, n.Start == node);
                if (againstHere != againstThere) return;
                segment = next;
                lane = k;
                from = node;
            }
        }

        /// <summary>
        /// The track of section <paramref name="to"/> that track <paramref name="lane"/> of <paramref name="from"/>
        /// runs on into through a node where only the two meet, by its place across the line (as
        /// <see cref="MatchTracksInLine"/> joins them); -1 where the two have not as many tracks.
        /// <paramref name="fromEndsHere"/>: the first segment's end is at the node; <paramref name="toStartsHere"/>: the second's start.
        /// </summary>
        static int TrackInLine(CrossSection from, int lane, bool fromEndsHere, CrossSection to, bool toStartsHere)
        {
            List<(float lateral, int lane)> a = Tracks(from, fromEndsHere), b = Tracks(to, toStartsHere);
            if (a.Count != b.Count) return -1;
            int place = a.FindIndex(t => t.lane == lane);
            return place < 0 ? -1 : b[place].lane;
        }

        /// <summary>A section's railway tracks in order across the line, metres right of the way through the node.</summary>
        static List<(float lateral, int lane)> Tracks(CrossSection section, bool forward)
        {
            var tracks = new List<(float lateral, int lane)>();
            for (int i = 0; i < section.Lanes.Count; i++)
            {
                if (section.Lanes[i].Type == LaneType.Rail) tracks.Add((section.LaneOffset(i) * (forward ? 1f : -1f), i));
            }

            tracks.Sort((x, y) => x.lateral != y.lateral ? x.lateral.CompareTo(y.lateral) : x.lane.CompareTo(y.lane));
            return tracks;
        }

        /// <summary>Whether a train arrives at the node on this lane against its way (wrong-line running, #1116).</summary>
        static bool ArrivesAgainst(in NetLane lane, int node) => lane.WrongLine && lane.Direction != LaneDirection.Both && lane.FromJunction == node && lane.ToJunction != node;

        /// <summary>Whether a train leaves the node on this lane against its way (wrong-line running, #1116).</summary>
        static bool LeavesAgainst(in NetLane lane, int node) => lane.WrongLine && lane.Direction != LaneDirection.Both && lane.ToJunction == node && lane.FromJunction != node;

        /// <summary>
        /// Wrong-line running (#1116) only straight on along its own track: of a node's track turns,
        /// those on or off a track run against its way that step across to another track are left for
        /// a lane rule to lay (the crossover itself), so the end of a wrong-line stretch gets no
        /// crossover of its own and no switch.
        /// </summary>
        static List<(NetTurn turn, int srcArm, int dstArm)> WithoutWrongLineBranches(List<(NetTurn turn, int srcArm, int dstArm)> all,
            List<NetLane> lanes, List<ArmInfo> armList, int node)
        {
            List<(NetTurn turn, int srcArm, int dstArm)> laid = null;
            for (int i = 0; i < all.Count; i++)
            {
                NetTurn t = all[i].turn;
                NetLane from = lanes[t.From], to = lanes[t.To];
                bool branch = (ArrivesAgainst(from, node) || LeavesAgainst(to, node)) &&
                              math.abs(TrackLateral(from, armList[all[i].srcArm], node, true) - TrackLateral(to, armList[all[i].dstArm], node, false)) > InLineMetres;
                if (branch && laid == null) laid = all.GetRange(0, i);
                else if (!branch) laid?.Add(all[i]);
            }

            return laid ?? all;
        }
    }
}
