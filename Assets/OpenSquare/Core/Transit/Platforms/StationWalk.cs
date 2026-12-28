using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Transit
{
    /// <summary>What a node of a station's walk graph is (#1391, plan P5).</summary>
    public enum WalkNodeKind : byte
    {
        /// <summary>A way in from the street: people on the pavements reach it.</summary>
        Entrance,
        /// <summary>A platform: lines board and set down here.</summary>
        Platform,
        /// <summary>A space inside the station: a footbridge, an underpass, a concourse, a hall.</summary>
        Part,
    }

    /// <summary>A node of a <see cref="StationWalk"/>: where it is, and the platform it stands for (−1 for the others).</summary>
    public readonly struct WalkNode
    {
        public readonly WalkNodeKind Kind;
        public readonly float X, Z;
        public readonly int Platform;

        public WalkNode(WalkNodeKind kind, float x, float z, int platform = -1)
        {
            Kind = kind;
            X = x;
            Z = z;
            Platform = platform;
        }
    }

    /// <summary>A way between two nodes of a <see cref="StationWalk"/>, one direction: its time, its length on the ground, and whether a wheelchair can take it.</summary>
    public readonly struct WalkEdge
    {
        public readonly int From, To;
        public readonly float Seconds, Metres;
        public readonly bool StepFree;

        /// <summary>The part kind it goes by (<see cref="StationPartKind.None"/> for a walk across a space).</summary>
        public readonly StationPartKind By;

        /// <summary>Seconds more it takes with luggage or a pram (#1520): stairs climbed slower, escalators stood on; 0 on the level, by lift and by ramp.</summary>
        public readonly float LuggageSeconds;

        public WalkEdge(int from, int to, float seconds, float metres, bool stepFree, StationPartKind by, float luggageSeconds = 0f)
        {
            LuggageSeconds = Math.Max(0f, luggageSeconds);
            From = from;
            To = to;
            Seconds = seconds;
            Metres = metres;
            StepFree = stepFree;
            By = by;
        }
    }

    /// <summary>A platform as the walk graph and the step-free boarding rule see it (#1391): where its middle is, its height and kind, and what changes boarding there.</summary>
    public struct WalkPlatform
    {
        public float X, Z;
        public PlatformKind Kind;

        /// <summary>Height above the rails, mm (0: the kind's default height).</summary>
        public int HeightMm;

        /// <summary>An old station's platform, worked out at load (X18): it keeps today's step-free answer.</summary>
        public bool Legacy;

        /// <summary>The tightest radius along it, m (+∞ straight): a tighter curve than <see cref="StepFreeRules.LevelMinRadius"/> leaves a gap.</summary>
        public float MinRadius;

        /// <summary>It has a mini-high section (a part): one door boards level whatever the platform's height.</summary>
        public bool MiniHigh;
    }

    /// <summary>
    /// A station part as the walk graph sees it (#1391): its kind, where it stands, its size and rise, and what it joins:
    /// platforms (indices into the platform list) and other parts (indices into the part list). A part that stands on a
    /// platform counts that platform among its links.
    /// </summary>
    public struct WalkPart
    {
        public StationPartKind Kind;
        public float X, Z;

        /// <summary>0 street level, below negative, above positive.</summary>
        public int Level;

        /// <summary>Footprint along its yaw, m (a ramp's or crossing's length; 0: worked out from the rise).</summary>
        public float Length;

        /// <summary>What it climbs, m (stairs, escalators, lifts, ramps; 0: <see cref="WalkTimes.DefaultRise"/>).</summary>
        public float Rise;

        public int[] Platforms;
        public int[] Parts;
    }

    /// <summary>
    /// How long people take on each kind of way inside a station (#1391; Fruin, KONE and London Underground's station
    /// planning figures, rounded): walking 1.3 m/s on the level, 0.3 m/s up or down stairs, escalators at 0.75 m/s with
    /// people walking on them, a lift's half cycle plus its ride, ramps at 1 m/s, and a short wait for the lights at a
    /// foot crossing. Constants until they are tuned in play.
    /// </summary>
    public static class WalkTimes
    {
        public const float WalkSpeed = 1.3f;
        public const float ClimbSpeed = 0.3f;
        public const float EscalatorSpeed = 0.75f;

        /// <summary>An escalator's own speed, for people who stand on it with luggage or a pram (#1520), m/s.</summary>
        public const float EscalatorStandSpeed = 0.5f;
        public const float RampSpeed = 1.0f;

        /// <summary>A lift: the mean wait for the car (half its cycle), the doors, and the ride at <see cref="LiftSpeed"/>.</summary>
        public const float LiftWaitSeconds = 30f;
        public const float LiftDoorSeconds = 10f;
        public const float LiftSpeed = 1.0f;

        /// <summary>The mean wait at a foot crossing's lights while a train passes or is due.</summary>
        public const float CrossingWaitSeconds = 10f;

        /// <summary>The rise a stair, escalator, lift or ramp is taken to have when its part does not say, m: about a footbridge's.</summary>
        public const float DefaultRise = 6f;

        public static float Stairs(float rise, StairRules stairs) => rise / ClimbSpeed + 2f * stairs.EndClear / WalkSpeed;

        public static float Escalator(float rise, StairRules stairs) => stairs.EscalatorLength(rise) / EscalatorSpeed;

        /// <summary>Seconds more a climb by <paramref name="kind"/> takes with luggage or a pram (#1520): on stairs the climb at <see cref="StepFreeRules.LuggageStairs"/> times its length, on an escalator standing.</summary>
        public static float LuggageExtra(StationPartKind kind, float rise, PlatformRules rules)
        {
            switch (kind)
            {
                case StationPartKind.Stairs:
                case StationPartKind.StreetEntranceStairs:
                    return Math.Max(0f, rules.StepFree.LuggageStairs - 1f) * rise / ClimbSpeed;
                case StationPartKind.Escalator:
                    float length = rules.Stairs.EscalatorLength(rise);
                    return length / EscalatorStandSpeed - length / EscalatorSpeed;
                default:
                    return 0f;
            }
        }

        public static float Lift(float rise) => LiftWaitSeconds + LiftDoorSeconds + rise / LiftSpeed;

        public static float Ramp(float length) => length / RampSpeed;

        public static float Level(float metres) => metres / WalkSpeed;
    }

    /// <summary>
    /// A station's walk graph (#1391, plan section 2 "Walking"): its ways in from the street, the spaces inside it
    /// (footbridges, underpasses, concourses, halls) and its platforms, joined by the parts people walk, climb or ride:
    /// each way timed by its kind (<see cref="WalkTimes"/>) and marked step-free or not. Stairs and escalators are not
    /// step-free; lifts, ramps no steeper than the ruleset's access ramp, level walks and foot crossings are. The journey
    /// planner reaches the platforms through the entrances (<c>RouteGraphBuilder</c>), and changes between platforms run
    /// through the graph. Built by <see cref="Build"/>; pure data, nothing saved (it is built again from the parts).
    /// </summary>
    public sealed class StationWalk
    {
        readonly List<WalkNode> m_Nodes = new List<WalkNode>();
        readonly List<WalkEdge> m_Edges = new List<WalkEdge>();
        readonly List<WalkPlatform> m_Platforms = new List<WalkPlatform>();
        readonly List<int> m_PlatformNode = new List<int>();
        readonly List<int> m_Entrances = new List<int>();
        List<int>[] m_Out;
        float[][] m_FromStreet;

        /// <summary>Whether the station is staffed now (#1377; X9: staff put out a ramp for assisted boarding).</summary>
        public bool Staffed;

        /// <summary>
        /// Seconds people take at the ticket gates on their way in (#1520, <see cref="FareCheckRules.GateSeconds"/>); 0 without
        /// gates or while they stand open. On the way out the gates open as people walk up.
        /// </summary>
        public float GateSeconds;

        /// <summary>
        /// Seconds at the ticket gates of a stop people walk to, off the street or to change lines (#1520): those of a drawn
        /// station with its gates shut (<see cref="GateSeconds"/>); 0 at any other stop (<paramref name="to"/> null), and from
        /// a stop of the same hub, whose changes pass no gate. The one rule for the riders' routes (<c>RouteGraphBuilder</c>)
        /// and the times a stop's card shows (<see cref="StopTransfers"/>, #1613).
        /// </summary>
        public static float GateSecondsInto(StationWalk to, bool withinHub) => to == null || withinHub ? 0f : to.GateSeconds;

        public IReadOnlyList<WalkNode> Nodes => m_Nodes;
        public IReadOnlyList<WalkEdge> Edges => m_Edges;
        public IReadOnlyList<WalkPlatform> Platforms => m_Platforms;

        /// <summary>The nodes that are ways in from the street.</summary>
        public IReadOnlyList<int> Entrances => m_Entrances;

        public int PlatformCount => m_Platforms.Count;

        public int PlatformNode(int platform) => m_PlatformNode[platform];

        public int AddPlatform(in WalkPlatform p)
        {
            m_Platforms.Add(p);
            int n = AddNode(new WalkNode(WalkNodeKind.Platform, p.X, p.Z, m_Platforms.Count - 1));
            m_PlatformNode.Add(n);
            return m_Platforms.Count - 1;
        }

        public int AddNode(in WalkNode node)
        {
            m_Nodes.Add(node);
            if (node.Kind == WalkNodeKind.Entrance) m_Entrances.Add(m_Nodes.Count - 1);
            m_Out = null;
            m_FromStreet = null;
            return m_Nodes.Count - 1;
        }

        /// <summary>Adds a way both directions (stairs are climbed and descended in about the same time).</summary>
        public void AddWay(int a, int b, float seconds, float metres, bool stepFree, StationPartKind by = StationPartKind.None, float luggageSeconds = 0f)
        {
            if (a == b || a < 0 || b < 0) return;
            seconds = Math.Max(0f, seconds);
            metres = Math.Max(0f, metres);
            m_Edges.Add(new WalkEdge(a, b, seconds, metres, stepFree, by, luggageSeconds));
            m_Edges.Add(new WalkEdge(b, a, seconds, metres, stepFree, by, luggageSeconds));
            m_Out = null;
            m_FromStreet = null;
        }

        /// <summary>Seconds from <paramref name="from"/> to every node (+∞ where it cannot be reached); <paramref name="stepFree"/>: by step-free ways only.</summary>
        public float[] SecondsFrom(int from, bool stepFree) => Search(new[] { from }, stepFree);

        /// <summary>Seconds from the nearest way in (by time) to the platform, its ticket gates included; +∞ when no way reaches it.</summary>
        public float FromStreet(int platform, bool stepFree)
        {
            if (m_FromStreet == null) m_FromStreet = new float[2][];
            int i = stepFree ? 1 : 0;
            m_FromStreet[i] ??= Search(m_Entrances, stepFree);
            return GateSeconds + m_FromStreet[i][m_PlatformNode[platform]];
        }

        /// <summary>Seconds between two platforms through the station (a change of line); +∞ when no way joins them inside.</summary>
        public float Between(int a, int b, bool stepFree) => a == b ? 0f : SecondsFrom(m_PlatformNode[a], stepFree)[m_PlatformNode[b]];

        /// <summary>Whether a way from the street reaches the platform at all (A3: every platform has drawn access).</summary>
        public bool Reachable(int platform) => !float.IsPositiveInfinity(FromStreet(platform, false));

        /// <summary>Whether a step-free way from the street reaches the platform.</summary>
        public bool StepFreeRoute(int platform) => !float.IsPositiveInfinity(FromStreet(platform, true));

        /// <summary>
        /// The ways in as the older consumers see a station (catchments, the stop card, transfers between stations): each
        /// entrance with the seconds to the platform nearest it by time, either way (so without the gates, which only the way
        /// in waits at). Entrances that reach no platform are left out.
        /// </summary>
        public List<TransitGraph.StopEntrance> StreetEntrances()
        {
            var result = new List<TransitGraph.StopEntrance>();
            foreach (int e in m_Entrances)
            {
                float[] seconds = SecondsFrom(e, false);
                float best = float.PositiveInfinity;
                foreach (int p in m_PlatformNode) best = Math.Min(best, seconds[p]);
                if (!float.IsPositiveInfinity(best)) result.Add(new TransitGraph.StopEntrance(m_Nodes[e].X, m_Nodes[e].Z, best));
            }

            return result;
        }

        /// <summary>A hash of the graph (for the route graph's rebuild check).</summary>
        public ulong Fingerprint()
        {
            ulong h = 14695981039346656037UL;
            void mix(ulong v)
            {
                h ^= v;
                h *= 1099511628211UL;
            }

            mix(Staffed ? 1UL : 0UL);
            mix((ulong)(uint)BitConverter.SingleToInt32Bits(GateSeconds));
            foreach (WalkNode n in m_Nodes)
            {
                mix((ulong)n.Kind);
                mix((ulong)(uint)BitConverter.SingleToInt32Bits(n.X));
                mix((ulong)(uint)BitConverter.SingleToInt32Bits(n.Z));
            }

            foreach (WalkEdge e in m_Edges)
            {
                mix((ulong)e.From);
                mix((ulong)e.To);
                mix((ulong)(uint)BitConverter.SingleToInt32Bits(e.Seconds));
                mix((ulong)(uint)BitConverter.SingleToInt32Bits(e.LuggageSeconds));
                mix(e.StepFree ? 1UL : 0UL);
            }

            foreach (WalkPlatform p in m_Platforms)
            {
                mix((ulong)p.Kind);
                mix((ulong)p.HeightMm);
                mix((p.Legacy ? 1UL : 0UL) | (p.MiniHigh ? 2UL : 0UL));
                mix((ulong)(uint)BitConverter.SingleToInt32Bits(p.MinRadius));
            }

            return h;
        }

        float[] Search(IReadOnlyList<int> sources, bool stepFree)
        {
            if (m_Out == null)
            {
                m_Out = new List<int>[m_Nodes.Count];
                for (int i = 0; i < m_Out.Length; i++) m_Out[i] = new List<int>();
                for (int e = 0; e < m_Edges.Count; e++) m_Out[m_Edges[e].From].Add(e);
            }

            var best = new float[m_Nodes.Count];
            for (int i = 0; i < best.Length; i++) best[i] = float.PositiveInfinity;
            var heap = new SortedSet<(float, int)>();
            foreach (int s in sources)
            {
                if (s < 0 || s >= best.Length || best[s] <= 0f) continue;
                best[s] = 0f;
                heap.Add((0f, s));
            }

            while (heap.Count > 0)
            {
                (float cost, int node) = heap.Min;
                heap.Remove(heap.Min);
                if (cost > best[node]) continue;
                foreach (int e in m_Out[node])
                {
                    WalkEdge edge = m_Edges[e];
                    if (stepFree && !edge.StepFree) continue;
                    float c = cost + edge.Seconds;
                    if (c < best[edge.To])
                    {
                        if (!float.IsPositiveInfinity(best[edge.To])) heap.Remove((best[edge.To], edge.To));
                        best[edge.To] = c;
                        heap.Add((c, edge.To));
                    }
                }
            }

            return best;
        }

        // ---- building from parts --------------------------------------------------------------------------------------

        /// <summary>Parts that are a way in from the street wherever they stand.</summary>
        public static bool IsStreetEntrance(StationPartKind kind) =>
            kind == StationPartKind.StreetEntrance || kind == StationPartKind.StreetEntranceStairs || kind == StationPartKind.UnitEntrance || kind == StationPartKind.EndRamp;

        /// <summary>Spaces people walk across (a node of their own), and so a way in when at street level (a hall, a concourse at the street, a preset's station building: its facade, #1605).</summary>
        public static bool IsSpace(StationPartKind kind) =>
            kind == StationPartKind.Footbridge || kind == StationPartKind.Underpass || kind == StationPartKind.Concourse ||
            kind == StationPartKind.ConcourseOverTracks || kind == StationPartKind.Building || kind == StationPartKind.UnitConcourseHall ||
            kind == StationPartKind.UnitFacade || kind == StationPartKind.UnitTrainShed;

        /// <summary>Parts that climb from what they join to the next: stairs, escalators, lifts and ramps.</summary>
        public static bool IsClimb(StationPartKind kind) =>
            kind == StationPartKind.Stairs || kind == StationPartKind.Escalator || kind == StationPartKind.Lift || kind == StationPartKind.Ramp ||
            kind == StationPartKind.StreetEntranceStairs || kind == StationPartKind.EndRamp;

        /// <summary>
        /// Where people come onto a platform (#1534): the place of every part that brings them to it: its stairs, lifts,
        /// ramps, crossings and entrances, and a space (a footbridge, a concourse) it opens onto by itself. A space whose
        /// own stairs or lifts lead down to the platform counts at those, not at its middle.
        /// </summary>
        public static List<(float x, float z)> AccessPoints(IReadOnlyList<WalkPart> parts, int platform)
        {
            var points = new List<(float x, float z)>();
            bool reaches(in WalkPart p) => p.Platforms != null && Array.IndexOf(p.Platforms, platform) >= 0;
            for (int i = 0; i < parts.Count; i++)
            {
                WalkPart part = parts[i];
                if (!reaches(part)) continue;
                if (IsSpace(part.Kind))
                {
                    bool byClimb = false;
                    foreach (WalkPart climb in parts) byClimb |= IsClimb(climb.Kind) && reaches(climb) && climb.Parts != null && Array.IndexOf(climb.Parts, i) >= 0;
                    if (byClimb) continue;
                }
                else if (!IsClimb(part.Kind) && !IsStreetEntrance(part.Kind) && part.Kind != StationPartKind.FootCrossing)
                {
                    continue;
                }

                points.Add((part.X, part.Z));
            }

            return points;
        }

        /// <summary>Whether a climb of <paramref name="kind"/> is step-free (#1391): lifts always (D7: lifts stay open); ramps no steeper than the access ramp limit; stairs and escalators never.</summary>
        public static bool ClimbIsStepFree(StationPartKind kind, float rise, float length, PlatformRules rules)
        {
            switch (kind)
            {
                case StationPartKind.Lift:
                    return true;
                case StationPartKind.Ramp:
                case StationPartKind.EndRamp:
                    return rise <= 0f || (length > 0f && rise / length <= rules.Ramp.MaxGrade + 1e-4f);
                default:
                    return false;
            }
        }

        /// <summary>Seconds to climb <paramref name="rise"/> m by a part of <paramref name="kind"/> whose run is <paramref name="length"/> m.</summary>
        public static float ClimbSeconds(StationPartKind kind, float rise, float length, PlatformRules rules)
        {
            switch (kind)
            {
                case StationPartKind.Escalator: return WalkTimes.Escalator(rise, rules.Stairs);
                case StationPartKind.Lift: return WalkTimes.Lift(rise);
                case StationPartKind.Ramp:
                case StationPartKind.EndRamp: return WalkTimes.Ramp(length);
                default: return WalkTimes.Stairs(rise, rules.Stairs);
            }
        }

        /// <summary>
        /// The walk graph of a station from its platforms and parts (#1391):
        /// <list type="bullet">
        /// <item>each platform is a node at its middle;</item>
        /// <item>street entrances (and end ramps) are ways in at their place, joined to what they link by their own way
        /// (level for an entrance, stairs for a stair head, a ramp for an end ramp);</item>
        /// <item>spaces (footbridges, underpasses, concourses, buildings, halls) are nodes joined on the level to what they
        /// link; one at street level (level 0) that is not over the tracks is also a way in; a footbridge, underpass or
        /// concourse over the tracks reaches a platform it links itself by its own stairs, never step-free;</item>
        /// <item>a climb (stairs, escalator, lift, ramp) joins the first two things it links; with one link only, it leads
        /// from that one to the street at its own place (a stair down from a road bridge);</item>
        /// <item>a foot crossing joins every pair of things it links, at the walk across plus the wait for its lights.</item>
        /// </list>
        /// Parts that join nothing a person walks (benches, canopies, machines, screen doors…) add nothing; a mini-high
        /// section marks its platform (<see cref="WalkPlatform.MiniHigh"/>, set by the caller). An old station's
        /// platform (legacy) that no part reaches is reached at its middle, step-free, as today (X18).
        /// </summary>
        public static StationWalk Build(IReadOnlyList<WalkPlatform> platforms, IReadOnlyList<WalkPart> parts, PlatformRules rules = null, bool staffed = false)
        {
            rules ??= PlatformRules.Current;
            var walk = new StationWalk { Staffed = staffed };
            foreach (WalkPlatform p in platforms) walk.AddPlatform(p);
            parts ??= Array.Empty<WalkPart>();

            // A node for every part a person stands in or enters by; climbs and crossings are ways, not places.
            var partNode = new int[parts.Count];
            for (int i = 0; i < parts.Count; i++)
            {
                WalkPart part = parts[i];
                partNode[i] = -1;
                if (part.Kind == StationPartKind.StreetEntranceStairs || part.Kind == StationPartKind.EndRamp)
                {
                    // Their way in is at the top; the way down is the part itself (below).
                    partNode[i] = walk.AddNode(new WalkNode(WalkNodeKind.Entrance, part.X, part.Z));
                }
                else if (IsStreetEntrance(part.Kind))
                {
                    partNode[i] = walk.AddNode(new WalkNode(WalkNodeKind.Entrance, part.X, part.Z));
                }
                else if (IsSpace(part.Kind))
                {
                    bool street = part.Level == 0 && part.Kind != StationPartKind.Footbridge && part.Kind != StationPartKind.Underpass && part.Kind != StationPartKind.ConcourseOverTracks;
                    partNode[i] = walk.AddNode(new WalkNode(street ? WalkNodeKind.Entrance : WalkNodeKind.Part, part.X, part.Z));
                }
            }

            int nodeOf(int platformIndex) => platformIndex >= 0 && platformIndex < walk.PlatformCount ? walk.PlatformNode(platformIndex) : -1;
            int partNodeOf(int partIndex) => partIndex >= 0 && partIndex < parts.Count ? partNode[partIndex] : -1;

            // What each part links, as nodes, in order: its platforms, then its parts (those with a node).
            List<int> linked(in WalkPart part)
            {
                var list = new List<int>();
                if (part.Platforms != null)
                {
                    foreach (int p in part.Platforms)
                    {
                        int n = nodeOf(p);
                        if (n >= 0 && !list.Contains(n)) list.Add(n);
                    }
                }

                if (part.Parts != null)
                {
                    foreach (int q in part.Parts)
                    {
                        int n = partNodeOf(q);
                        if (n >= 0 && !list.Contains(n)) list.Add(n);
                    }
                }

                return list;
            }

            float distance(int a, int b)
            {
                float dx = walk.m_Nodes[a].X - walk.m_Nodes[b].X, dz = walk.m_Nodes[a].Z - walk.m_Nodes[b].Z;
                return (float)Math.Sqrt(dx * dx + dz * dz);
            }

            for (int i = 0; i < parts.Count; i++)
            {
                WalkPart part = parts[i];
                List<int> links = linked(part);
                float rise = part.Rise > 0f ? part.Rise : WalkTimes.DefaultRise;
                if (part.Kind == StationPartKind.EndRamp && part.Rise <= 0f)
                {
                    // Down from the platform's top to the ground.
                    rise = 0f;
                    foreach (int p in part.Platforms ?? Array.Empty<int>())
                    {
                        if (p >= 0 && p < platforms.Count) rise = Math.Max(rise, HeightOf(platforms[p], rules) / 1000f);
                    }
                }

                if (IsClimb(part.Kind))
                {
                    float length = part.Length > 0f ? part.Length
                        : part.Kind == StationPartKind.EndRamp ? rise / Math.Max(0.001f, rules.Ramp.EndMaxGrade)
                        : part.Kind == StationPartKind.Ramp ? rules.Ramp.Length(rise) : 0f;
                    float seconds = ClimbSeconds(part.Kind, rise, length, rules);
                    bool stepFree = ClimbIsStepFree(part.Kind, rise, length, rules);
                    float luggage = WalkTimes.LuggageExtra(part.Kind, rise, rules);
                    int top = partNode[i];
                    if (top >= 0)
                    {
                        // A stair head or end ramp: from its way in down to everything it links.
                        foreach (int n in links) walk.AddWay(top, n, seconds + WalkTimes.Level(distance(top, n)), distance(top, n), stepFree, part.Kind, luggage);
                        continue;
                    }

                    int a = links.Count > 0 ? links[0] : -1;
                    int b = links.Count > 1 ? links[1] : -1;
                    if (a >= 0 && b < 0)
                    {
                        // One link only: it climbs from there to the street at its own place.
                        b = walk.AddNode(new WalkNode(WalkNodeKind.Entrance, part.X, part.Z));
                    }

                    if (a >= 0) walk.AddWay(a, b, seconds + WalkTimes.Level(distance(a, b)), distance(a, b), stepFree, part.Kind, luggage);
                    continue;
                }

                if (part.Kind == StationPartKind.FootCrossing)
                {
                    for (int x = 0; x < links.Count; x++)
                    {
                        for (int y = x + 1; y < links.Count; y++)
                        {
                            float across = part.Length > 0f ? Math.Max(part.Length, distance(links[x], links[y])) : distance(links[x], links[y]);
                            walk.AddWay(links[x], links[y], WalkTimes.Level(across) + WalkTimes.CrossingWaitSeconds, across, true, part.Kind);
                        }
                    }

                    continue;
                }

                int own = partNode[i];
                if (own < 0) continue;
                // A space over or under the tracks reaches a platform it links itself (the station tool's footbridge) by its
                // own stairs, its rise high: not step-free, so only a lift or ramp makes such a platform step-free.
                bool offLevel = part.Kind == StationPartKind.Footbridge || part.Kind == StationPartKind.Underpass || part.Kind == StationPartKind.ConcourseOverTracks;
                var platformNodes = new HashSet<int>();
                foreach (int p in part.Platforms ?? Array.Empty<int>())
                {
                    int n = nodeOf(p);
                    if (n >= 0) platformNodes.Add(n);
                }

                foreach (int n in links)
                {
                    float d = distance(own, n);
                    if (offLevel && platformNodes.Contains(n))
                        walk.AddWay(own, n, WalkTimes.Stairs(rise, rules.Stairs) + WalkTimes.Level(d), d, false, StationPartKind.Stairs, WalkTimes.LuggageExtra(StationPartKind.Stairs, rise, rules));
                    else
                        walk.AddWay(own, n, WalkTimes.Level(d), d, true, StationPartKind.None);
                }
            }

            // An old station's platform that no part reaches is reached as today, at its middle and step-free (X18).
            var reached = new HashSet<int>();
            foreach (WalkEdge e in walk.m_Edges) reached.Add(e.To);
            for (int p = 0; p < walk.PlatformCount; p++)
            {
                if (!walk.m_Platforms[p].Legacy || reached.Contains(walk.PlatformNode(p))) continue;
                int way = walk.AddNode(new WalkNode(WalkNodeKind.Entrance, walk.m_Platforms[p].X, walk.m_Platforms[p].Z));
                walk.AddWay(way, walk.PlatformNode(p), 0f, 0f, true);
            }

            return walk;
        }

        /// <summary>A platform's height, mm: its own, else its kind's default (<see cref="PlatformKindRules.DefaultHeight"/>).</summary>
        public static int HeightOf(in WalkPlatform p, PlatformRules rules)
        {
            if (p.HeightMm > 0) return p.HeightMm;
            return (rules ?? PlatformRules.Current).Kind(p.Kind).DefaultHeight();
        }
    }
}
