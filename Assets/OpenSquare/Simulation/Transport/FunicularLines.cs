using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Underground;
using OpenSquare.Core.Zoning;
using OpenSquare.Simulation.Underground;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using BridgePath = OpenSquare.Simulation.Roads.BridgePath;

namespace OpenSquare.Simulation.Transport
{
    /// <summary>
    /// A funicular (<see cref="Funiculars"/>): its two stations, the track
    /// between them as surveyed when it was built, and the day's riders and
    /// money. Where the cars are is worked out from the movement clock and
    /// <see cref="OpenedTick"/>, so it needs no saving. Part of the save format
    /// (<see cref="FunicularSaveSection"/>).
    /// </summary>
    public struct Funicular : IComponentData
    {
        /// <summary>Type id from <see cref="Funiculars.Types"/>.</summary>
        public FixedString64Bytes Type;

        /// <summary>Its number, from 1, never shared while it stands: its line in the journey planner (<see cref="PeopleMovers.LineId"/>).</summary>
        public int Number;

        /// <summary>The bottom and top stations, on the ground.</summary>
        public float3 Bottom;
        public float3 Top;

        /// <summary>Track along the slope, metres; height climbed, metres; the steepest stretch, percent.</summary>
        public float LengthM;
        public float RiseM;
        public float SteepestPct;

        /// <summary>The movement tick it opened: car A then stood at the bottom.</summary>
        public ulong OpenedTick;

        /// <summary>What it cost to build, cents (0 when the scenario editor placed it).</summary>
        public long CostCents;

        /// <summary>The day so far and yesterday: riders (trips whose journey rode it), fares of journeys starting on it and running costs (cents).</summary>
        public int RidersToday;
        public int RidersYesterday;
        public long FaresToday;
        public long FaresYesterday;
        public long CostToday;
        public long CostYesterday;

        /// <summary>Its colour in the lines panel, 0xRRGGBB; 0 for its number's.</summary>
        public int Colour;

        public readonly int ColourRgb => LineColours.Of(Colour, Number);

        public readonly FunicularType TypeInfo => Funiculars.Type(Type.ToString());
    }

    /// <summary>
    /// A point of a funicular's track in plan as laid (issue #1144), bottom
    /// station first, round its bends' arcs. A straight line has none: its
    /// track runs from <see cref="Funicular.Bottom"/> to <see cref="Funicular.Top"/>.
    /// </summary>
    [InternalBufferCapacity(0)]
    public struct FunicularTrackPoint : IBufferElementData
    {
        public float2 Point;
    }

    /// <summary>
    /// Where the grade of a funicular in the ground changes (#1679), bottom first, both stations included: metres along the
    /// ground plane, and the rails' height. A line laid on the ground has none.
    /// </summary>
    [InternalBufferCapacity(0)]
    public struct FunicularGradePoint : IBufferElementData
    {
        public float S;
        public float Y;
    }

    /// <summary>
    /// Every change to funiculars, and what the simulation and the view ask
    /// of them. Called by the commands, so edits replay the same. A line runs
    /// straight across the map between its stations, or round the bends the
    /// player picked (<see cref="FunicularTrack"/>, issue #1144); it may not cross water,
    /// buildings, another funicular or protected land at its stations, and its
    /// profile must suit its type (<see cref="Funiculars.Check"/>).
    /// </summary>
    public static class FunicularLines
    {
        /// <summary>Changes whenever a funicular is built, taken up or loaded (the journey planner's network follows it).</summary>
        public static uint Version { get; internal set; }

        /// <summary>Half the width kept clear along the track, metres.</summary>
        public const float ClearHalfWidthM = 3f;

        /// <summary>Metres dug out under the rails in a cutting: the track bed (an estimate).</summary>
        internal const float CuttingUnderM = 0.3f;

        /// <summary>Every funicular, in persistent-id order (entity order for those without one).</summary>
        public static List<(Entity entity, Funicular line)> All(EntityManager em)
        {
            var result = new List<(Entity, Funicular)>();
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<Funicular>());
            using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
            using NativeArray<Funicular> lines = query.ToComponentDataArray<Funicular>(Allocator.Temp);
            for (int i = 0; i < entities.Length; i++)
            {
                result.Add((entities[i], lines[i]));
            }

            result.Sort((a, b) =>
            {
                int c = PersistentIds.Of(em, a.Item1).CompareTo(PersistentIds.Of(em, b.Item1));
                return c != 0 ? c : a.Item1.Index.CompareTo(b.Item1.Index);
            });
            return result;
        }

        static float GroundAt(float3 p) => MapSession.HasMap ? MapSession.GroundHeight(p.x, p.z) : p.y;

        /// <summary>The funicular of this number, or <see cref="Entity.Null"/>.</summary>
        public static Entity FindLine(EntityManager em, int number)
        {
            foreach ((Entity e, Funicular f) in All(em))
            {
                if (f.Number == number) return e;
            }

            return Entity.Null;
        }

        /// <summary>Sets a funicular's colour (0xRRGGBB; 0 for its number's). Returns whether there was one.</summary>
        public static bool SetColour(EntityManager em, int number, int colour)
        {
            Entity e = FindLine(em, number);
            if (e == Entity.Null) return false;
            Funicular f = em.GetComponentData<Funicular>(e);
            f.Colour = colour & 0xFFFFFF;
            em.SetComponentData(e, f);
            Version++;
            return true;
        }

        /// <summary>Tells the panel and the journey planner a funicular changed (renamed).</summary>
        public static void Touch() => Version++;

        /// <summary>
        /// Surveys a line between two points: the lower end becomes the bottom
        /// station. Without a map the ground is the straight line between the
        /// points' heights (tests).
        /// </summary>
        public static FunicularProfile Survey(FunicularType type, float3 a, float3 b, out float3 bottom, out float3 top) =>
            Survey(type, a, b, null, out bottom, out top, out FunicularTrack _);

        /// <summary>
        /// Surveys a line from <paramref name="a"/> through <paramref name="bends"/>
        /// (in order from a; null or empty for a straight line) to
        /// <paramref name="b"/> (issue #1144): the lower end becomes the bottom
        /// station, and the ground is surveyed along the track round its bends.
        /// <paramref name="track"/> is the track, bottom first; when it cannot
        /// be laid (<see cref="FunicularTrack.Problem"/>) the profile is empty.
        /// </summary>
        public static FunicularProfile Survey(FunicularType type, float3 a, float3 b, IReadOnlyList<float3> bends, out float3 bottom, out float3 top, out FunicularTrack track) =>
            Survey(type, a, b, bends, default, out bottom, out top, out track);

        /// <summary>The survey of a line that may go into the ground (#1679): <paramref name="dig"/> is given from <paramref name="a"/>; a street line never does.</summary>
        public static FunicularProfile Survey(FunicularType type, float3 a, float3 b, IReadOnlyList<float3> bends, FunicularDig dig, out float3 bottom, out float3 top, out FunicularTrack track)
        {
            a.y = GroundAt(a);
            b.y = GroundAt(b);
            bool tunnel = dig.Tunnel && type != null && !type.Street;
            // The lower end of the rails, so a station deep in the hill can be the bottom one.
            bool forward = tunnel ? a.y - dig.BottomDepth <= b.y - dig.TopDepth : a.y <= b.y;
            if (!forward) dig = dig.Turned();
            bottom = forward ? a : b;
            top = forward ? b : a;
            var points = new List<(float x, float z)> { (bottom.x, bottom.z) };
            int count = bends?.Count ?? 0;
            for (int i = 0; i < count; i++)
            {
                float3 p = bends[forward ? i : count - 1 - i];
                points.Add((p.x, p.z));
            }

            points.Add((top.x, top.z));
            track = FunicularTrack.Plan(type, points);
            if (!track.Ok)
            {
                return default;
            }

            float horizontal = track.HorizontalM;
            int steps = math.max(1, (int)math.ceil(horizontal / Funiculars.SampleStepM));
            var ground = new float[steps + 1];
            for (int i = 0; i <= steps; i++)
            {
                float t = i / (float)steps;
                track.At(horizontal * t, out float x, out float z);
                ground[i] = MapSession.HasMap ? MapSession.GroundHeight(x, z) : math.lerp(bottom.y, top.y, t);
            }

            ground[0] = bottom.y;
            ground[steps] = top.y;
            if (tunnel)
            {
                FunicularTrack t = track;
                float3 low = bottom, high = top;
                FunicularTunnels.SetGrades(track, dig, s =>
                {
                    if (s <= 0f) return low.y;
                    if (s >= horizontal) return high.y;
                    t.At(s, out float x, out float z);
                    return MapSession.HasMap ? MapSession.GroundHeight(x, z) : math.lerp(low.y, high.y, s / horizontal);
                });
                bottom.y = track.GradeY[0];
                top.y = track.GradeY[track.GradeY.Count - 1];
                return Funiculars.Profile(track, ground, FunicularTunnels.TunnelFrom(type));
            }

            return Funiculars.Profile(type, ground, horizontal);
        }

        /// <summary>Half the width of the cuttings into a funicular's tunnels, metres: its cars and room to walk past them.</summary>
        static float CuttingHalfWidth(FunicularType type) => Funiculars.CarWidth(type) * 0.5f + 1.5f;

        /// <summary>A built funicular's running surface, points a few metres apart, bottom first, and half the width of its cuttings (#1763).</summary>
        internal static List<System.Numerics.Vector3> Surface(EntityManager em, Entity e, out float half)
        {
            Funicular f = em.GetComponentData<Funicular>(e);
            half = CuttingHalfWidth(f.TypeInfo);
            return Track(em, e, f).Route(5f);
        }

        /// <summary>A built funicular's track in plan: round its bends, or straight from station to station.</summary>
        public static FunicularTrack Track(EntityManager em, Entity e, in Funicular f)
        {
            var points = new List<(float x, float z)>();
            if (e != Entity.Null && em.HasBuffer<FunicularTrackPoint>(e))
            {
                foreach (FunicularTrackPoint p in em.GetBuffer<FunicularTrackPoint>(e, true)) points.Add((p.Point.x, p.Point.y));
            }

            if (points.Count < 2)
            {
                points.Clear();
                points.Add((f.Bottom.x, f.Bottom.z));
                points.Add((f.Top.x, f.Top.z));
            }

            FunicularTrack track = FunicularTrack.Of(points);
            if (e != Entity.Null && em.HasBuffer<FunicularGradePoint>(e))
            {
                var grades = new List<(float s, float y)>();
                foreach (FunicularGradePoint g in em.GetBuffer<FunicularGradePoint>(e, true)) grades.Add((g.S, g.Y));
                track.SetGrades(grades);
            }

            return track;
        }

        /// <summary>The parts of a track in the open, each as a track of its own: what stands or crosses on the ground is in their way only.</summary>
        static List<FunicularTrack> OpenParts(FunicularTrack track, List<(float from, float to)> tunnels)
        {
            var parts = new List<FunicularTrack>();
            if (tunnels.Count == 0)
            {
                parts.Add(track);
                return parts;
            }

            float at = 0f;
            for (int i = 0; i <= tunnels.Count; i++)
            {
                (float from, float to) = i < tunnels.Count ? tunnels[i] : (track.HorizontalM, track.HorizontalM);
                if (from - at > 0.5f)
                {
                    var points = new List<(float x, float z)>();
                    track.At(at, out float x0, out float z0);
                    points.Add((x0, z0));
                    for (int k = 0; k < track.Count; k++)
                    {
                        if (track.S[k] > at && track.S[k] < from) points.Add((track.X[k], track.Z[k]));
                    }

                    track.At(from, out float x1, out float z1);
                    points.Add((x1, z1));
                    parts.Add(FunicularTrack.Of(points));
                }

                at = math.max(at, to);
            }

            return parts;
        }

        /// <summary>The height of a line's rails by metres along the ground plane: its own grades, the street's, or one even grade.</summary>
        static System.Func<float, float> Heights(FunicularType type, float bottom, float top, FunicularTrack track)
        {
            if (track.Graded) return track.HeightAt;
            float length = track.HorizontalM;
            if (type == null || !type.Street || !MapSession.HasMap) return s => math.lerp(bottom, top, length > 0f ? math.saturate(s / length) : 0f);
            return s =>
            {
                track.At(s, out float x, out float z);
                return MapSession.GroundHeight(x, z);
            };
        }

        /// <summary>The height of a built line's rails, by metres along the ground plane.</summary>
        public static System.Func<float, float> Heights(in Funicular f, FunicularTrack track) => Heights(f.TypeInfo, f.Bottom.y, f.Top.y, track);

        /// <summary>Plans its bridges, puts their length and price in the profile, and takes the banks and cuttings they stand in for out of it.</summary>
        static void PlanBridges(EntityManager em, FunicularType type, in FunicularDig dig, bool editor, FunicularTrack track, LineTunnelPlan tunnels, float bottom, float top,
            ref FunicularProfile profile, out LineBridgePlan bridges)
        {
            System.Func<float, float> rails = Heights(type, bottom, top, track);
            bridges = LineBridges.Plan(em, type, track, rails, tunnels, dig.Bridges, editor);
            if (bridges == null || bridges.Pieces.Count == 0) return;
            profile.BridgeM = bridges.Length;
            profile.BridgeCents = bridges.CostCents;
            int steps = math.max(1, (int)math.ceil(track.HorizontalM / Funiculars.SampleStepM));
            var ground = new float[steps + 1];
            for (int i = 0; i <= steps; i++)
            {
                track.At(track.HorizontalM * i / steps, out float x, out float z);
                ground[i] = MapSession.GroundHeight(x, z);
            }

            LineBridgePlan plan = bridges;
            // As Funiculars.Profile counts them: a cutting deep enough for a tunnel is in one.
            Funiculars.OnlyEarthworks(ref profile, ground, rails, s => plan.Holds(s) || (tunnels != null && tunnels.Holds(s)));
        }

        /// <summary>Where a built line is in a tunnel or on a bridge, in order along it.</summary>
        static List<(float from, float to)> OffGround(EntityManager em, Entity e)
        {
            List<(float from, float to)> off = LineTunnels.BuriedParts(em, e);
            foreach (LineBridgeSpan s in LineBridges.Of(em, e)) off.Add((s.From, s.To));
            off.Sort((x, y) => x.from.CompareTo(y.from));
            return off;
        }

        // Whether two tracks come closer than the clearance anywhere.
        static bool TracksCross(FunicularTrack a, FunicularTrack b, float clearance)
        {
            for (int i = 1; i < a.Count; i++)
            {
                for (int j = 1; j < b.Count; j++)
                {
                    if (SegmentsCross(new float2(a.X[i - 1], a.Z[i - 1]), new float2(a.X[i], a.Z[i]), new float2(b.X[j - 1], b.Z[j - 1]), new float2(b.X[j], b.Z[j]), clearance))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        /// <summary>Shortest distance from a point to the segment a-b on the map.</summary>
        public static float DistanceToSegment(float2 p, float2 a, float2 b)
        {
            float2 ab = b - a;
            float len2 = math.lengthsq(ab);
            float t = len2 > 0f ? math.saturate(math.dot(p - a, ab) / len2) : 0f;
            return math.distance(p, a + ab * t);
        }

        internal static bool SegmentsCross(float2 a, float2 b, float2 c, float2 d, float clearance)
        {
            // Close enough at either end, or crossing outright.
            if (DistanceToSegment(a, c, d) < clearance || DistanceToSegment(b, c, d) < clearance ||
                DistanceToSegment(c, a, b) < clearance || DistanceToSegment(d, a, b) < clearance)
            {
                return true;
            }

            static float Cross(float2 u, float2 v) => u.x * v.y - u.y * v.x;
            float d1 = Cross(b - a, c - a), d2 = Cross(b - a, d - a), d3 = Cross(d - c, a - c), d4 = Cross(d - c, b - c);
            return ((d1 > 0f && d2 < 0f) || (d1 < 0f && d2 > 0f)) && ((d3 > 0f && d4 < 0f) || (d3 < 0f && d4 > 0f));
        }

        /// <summary>Why a funicular cannot go between these points (untranslated), or null if it can; the survey and the stations as they would be.</summary>
        public static string Check(EntityManager em, FunicularType type, float3 a, float3 b, bool editor, out FunicularProfile profile, out float3 bottom, out float3 top) =>
            Check(em, type, a, b, null, editor, out profile, out bottom, out top, out FunicularTrack _);

        /// <summary>
        /// Why a funicular cannot go from <paramref name="a"/> through
        /// <paramref name="bends"/> to <paramref name="b"/> (untranslated), or
        /// null if it can (issue #1144); the survey, the stations and the
        /// track (bottom first) as they would be.
        /// </summary>
        public static string Check(EntityManager em, FunicularType type, float3 a, float3 b, IReadOnlyList<float3> bends, bool editor,
            out FunicularProfile profile, out float3 bottom, out float3 top, out FunicularTrack track) =>
            Check(em, type, a, b, bends, default, default, editor, out profile, out bottom, out top, out track, out LineTunnelPlan _);

        /// <summary>The same without the plan of its bridges.</summary>
        public static string Check(EntityManager em, FunicularType type, float3 a, float3 b, IReadOnlyList<float3> bends, FunicularDig dig, LineTunnelWish wish, bool editor,
            out FunicularProfile profile, out float3 bottom, out float3 top, out FunicularTrack track, out LineTunnelPlan tunnels) =>
            Check(em, type, a, b, bends, dig, wish, editor, out profile, out bottom, out top, out track, out tunnels, out LineBridgePlan _);

        // TRANSLATORS: why a street funicular cannot have a bridge of a chosen design; shown by the cursor in the funicular tool
        public static readonly string StreetNeedsNone = Translations.Mark("This funicular runs in the street: it needs no bridge. Let the game choose.");

        /// <summary>
        /// The same for a line that may go into the ground (#1679): its tunnels as planned, and in the profile their price
        /// (with the ways down to stations below ground) and the days they take. Where it is in a tunnel nothing on the
        /// ground is in its way, only what lies below. Where it stands high over the ground, or crosses water, a road or
        /// another line, it runs on a bridge at its own grade (<see cref="LineBridges"/>, #1765), of the design
        /// <paramref name="dig"/> asks for; those too are in the profile's price.
        /// </summary>
        /// <param name="wish">What was picked for its tunnels (#1763); its first entrance is the one nearer <paramref name="a"/>.</param>
        public static string Check(EntityManager em, FunicularType type, float3 a, float3 b, IReadOnlyList<float3> bends, FunicularDig dig, LineTunnelWish wish, bool editor,
            out FunicularProfile profile, out float3 bottom, out float3 top, out FunicularTrack track, out LineTunnelPlan tunnels, out LineBridgePlan bridges)
        {
            tunnels = null;
            bridges = null;
            profile = default;
            bottom = a;
            top = b;
            track = null;
            if (type == null)
            {
                return Translations.Mark("Unknown funicular type.");
            }

            // TRANSLATORS: Why a street funicular (cars on rails in a street, like the lifts of Lisbon) cannot be built with a tunnel
            if (dig.Tunnel && type.Street) return Translations.Mark("A street funicular follows its street and does not go into a tunnel.");
            if (dig.Tunnel && wish.Problem(TunnelUse.Funicular) is string choice) return choice;
            if (dig.Tunnel && LineTunnels.LinesRefusal(em, wish.Lines, editor) is string refused) return refused;
            profile = Survey(type, a, b, bends, dig, out bottom, out top, out track);
            if (!track.Ok)
            {
                return track.Problem;
            }

            if (type.Street && dig.Bridges.Chosen) return StreetNeedsNone;

            var inTunnel = new List<(float from, float to)>();
            if (track.Graded && MapSession.HasMap)
            {
                // Its shape first: a line that is refused for its grade needs no tunnel designed.
                FunicularProfile evened = profile;
                evened.MaxEarthworksM = 0f; // a bridge may take it over a dip (#1765)
                string shape = Funiculars.Check(type, evened);
                if (shape != null) return shape;
                float from = FunicularTunnels.TunnelFrom(type);
                float bottomDepth = GroundAt(bottom) - bottom.y, topDepth = GroundAt(top) - top.y;
                tunnels = LineTunnels.Plan(em, track.Route(5f), TunnelUse.Funicular, type.SpeedMs * 3.6f, from, FunicularTunnels.Bore(type),
                    FunicularTunnels.Wides(type, track, bottomDepth, topDepth, from), track.X[0] == a.x && track.Z[0] == a.z ? wish : wish.Turned(),
                    open: FunicularTunnels.InTheOpen(type, track, bottomDepth, topDepth, from));
                // Where a tunnel stands out of the hillside, what is on the ground is in its way (#1763).
                foreach (LineTunnelPiece p in tunnels.Pieces) inTunnel.Add((p.From + p.OutStart, p.To - p.OutEnd));
                profile.TunnelM = tunnels.Length;
                profile.TunnelDays = tunnels.Days;
                profile.TunnelCents = tunnels.CostCents + FunicularTunnels.AccessCents(bottomDepth, TunnelRules.Current) + FunicularTunnels.AccessCents(topDepth, TunnelRules.Current);
                // The ground really dug for its cuttings, not a share of the track's price (#1763).
                profile.CuttingsPriced = true;
                profile.CuttingCents = LineCuttings.Dig(track.Route(5f), tunnels, CuttingUnderM, CuttingHalfWidth(type), editor: false, apply: false, tunnels.Wish.Walls);   // the price in the game, also where the editor builds for nothing
            }

            if (MapSession.HasMap)
            {
                TerrainMap map = MapSession.Current;
                PlanBridges(em, type, dig, editor, track, tunnels, bottom.y, top.y, ref profile, out bridges);
                int steps = math.max(1, (int)math.ceil(profile.HorizontalM / Funiculars.SampleStepM));
                for (int i = 0; i <= steps; i++)
                {
                    track.At(track.HorizontalM * i / steps, out float px, out float pz);
                    var p = new float2(px, pz);
                    if (!map.Definition.Contains(p))
                    {
                        return Translations.Mark("Outside the map.");
                    }

                    // Its two stations stand on dry land, whatever carries the track between them.
                    float s = track.HorizontalM * i / steps;
                    bool carried = (tunnels != null && tunnels.Holds(s)) || (i > 0 && i < steps && bridges != null && bridges.Holds(s));
                    if (map.IsWater(p) && !carried)
                    {
                        return Translations.Mark("Cannot cross the water.");
                    }
                }

                foreach (float3 station in new[] { bottom, top })
                {
                    string refusal = Core.Terrain.Layers.ProtectedAreas.BuildingRefusal(map, station.xz, Core.Terrain.Layers.ProtectedBuilding.Transport, editor);
                    if (refusal != null)
                    {
                        return refusal;
                    }
                }
            }

            string fit = Funiculars.Check(type, profile);
            if (fit != null)
            {
                return fit;
            }

            // On a bridge it passes over what is there, as the bridge's own clearances say.
            var off = new List<(float from, float to)>(inTunnel);
            if (bridges != null)
            {
                foreach (LineBridgePiece p in bridges.Pieces) off.Add((p.From, p.To));
                off.Sort((x, y) => x.from.CompareTo(y.from));
            }

            List<FunicularTrack> open = OpenParts(track, off);
            foreach (FunicularTrack part in open)
            {
                for (int i = 1; i < part.Count; i++)
                {
                    if (BuildingInTheWay(em, new float2(part.X[i - 1], part.Z[i - 1]), new float2(part.X[i], part.Z[i])))
                    {
                        return Translations.Mark("Buildings are in the way.");
                    }
                }
            }

            foreach ((Entity e, Funicular other) in All(em))
            {
                // Past their bridges it needs only room (LineBridges.LineRefusal).
                foreach (FunicularTrack theirs in OpenParts(Track(em, e, other), OffGround(em, e)))
                {
                    foreach (FunicularTrack part in open)
                    {
                        if (TracksCross(part, theirs, 2f * ClearHalfWidthM))
                        {
                            return Translations.Mark("Another funicular is in the way.");
                        }
                    }
                }
            }

            List<Roads.OtherLinePart> parts = Roads.OtherLines.Of(type, track, bottom, top, tunnels, bridges);
            if ((Roads.OtherLines.RoadRefusal(em, parts) ?? LineBridges.LineRefusal(em, parts)) is string road) return road; // #1765
            if (bridges != null)
            {
                if (bridges.Issue is BridgeIssue low1 && low1.Kind == BridgeIssueKind.LowClearance && low1.Over == ObstacleKind.Building) return Translations.Mark("Buildings are in the way.");
                if (bridges.Problem != null) return bridges.Problem;
                BridgePath deck = LineBridges.PathOf(track, Heights(type, bottom.y, top.y, track));
                if (LineBridges.PierRefusal(em, deck, bridges) is string pier) return pier;
                if (LineBridges.HeightRefusal(deck, bridges) is string limit) return limit;
            }

            if (tunnels?.Problem != null) return tunnels.Problem;
            if (tunnels != null && LineCuttings.Refusal(em, track.Route(3f), tunnels, -1f, ClearHalfWidthM) is string low) return low;
            if (HeightRefusal(type, bottom, top, track) is string tall) return tall;
            foreach (Rect2 station in StationFootprints(type, bottom, top, track, out _))
            {
                if (Freight.FreightZones.BuildingRefusal(em, station) is string goods) return goods; // #1363
            }

            return null;
        }

        /// <summary>A station's size where its type has no model, metres: across, and its height (the length is the car's and a little).</summary>
        const float StandInStationWidth = 8f, StandInStationHeight = 6f;

        /// <summary>
        /// Why the stations of a line from <paramref name="bottom"/> to
        /// <paramref name="top"/> may not stand under the height limits (issue
        /// #573), with the wording the service tool gives a building, or null:
        /// each round its berth (a car's length in from the end, as
        /// <c>FunicularView</c> draws it), to its model's size. The track lies
        /// on the ground, as a road on the ground does, and is not checked.
        /// </summary>
        public static string HeightRefusal(FunicularType type, float3 bottom, float3 top) => HeightRefusal(type, bottom, top, null);

        /// <summary><see cref="HeightRefusal(FunicularType, float3, float3)"/> for a track that may bend (issue #1144): each station along its end of the track.</summary>
        public static string HeightRefusal(FunicularType type, float3 bottom, float3 top, FunicularTrack track)
        {
            if (type == null || !MapSession.HasMap || MapSession.Current.HeightLimits.IsEmpty) return null;
            foreach (Rect2 footprint in StationFootprints(type, bottom, top, track, out float height))
            {
                if (OpenSquare.Simulation.Roads.OverheadStructures.FootprintHeightLimitRefusal(footprint, height) is string refusal)
                {
                    return refusal;
                }
            }

            return null;
        }

        /// <summary>The ground of a line's stations that stand on it, the lower first, and how tall they are; none for one below ground (#1679).</summary>
        internal static List<Rect2> StationFootprints(FunicularType type, float3 bottom, float3 top, FunicularTrack track, out float height)
        {
            float2 d = top.xz - bottom.xz;
            float2 straight = math.lengthsq(d) > 1e-4f ? math.normalize(d) : new float2(0f, 1f);
            float2 upAtBottom = straight, upAtTop = straight;
            if (track != null && track.Count >= 2)
            {
                track.EndDirection(false, out float bx, out float bz);
                track.EndDirection(true, out float tx, out float tz);
                upAtBottom = new float2(bx, bz);
                upAtTop = new float2(tx, tz);
            }

            Core.Assets.AssetDefinition model = Core.Assets.AssetCatalog.Current?.Find(type.StationAsset ?? string.Empty)?.Definition;
            bool sized = model != null && model.WidthMetres > 0 && model.DepthMetres > 0 && model.HeightMetres > 0;
            var half = sized ? new float2((float)model.WidthMetres, (float)model.DepthMetres) * 0.5f : new float2(StandInStationWidth, type.CarLengthM + 4f) * 0.5f;
            height = sized ? (float)model.HeightMetres : StandInStationHeight;
            var stations = new List<Rect2>(2);
            foreach ((float3 end, float2 up, float2 outward) in new[] { (bottom, upAtBottom, -upAtBottom), (top, upAtTop, upAtTop) })
            {
                if (track != null && track.Graded && GroundAt(end) - end.y >= FunicularTunnels.BuriedFrom) continue; // below ground (#1679)
                stations.Add(new Rect2(end.xz - outward * type.CarLengthM, up, half));
            }

            return stations;
        }

        static bool BuildingInTheWay(EntityManager em, float2 a, float2 b)
        {
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<Building>());
            using NativeArray<Building> buildings = query.ToComponentDataArray<Building>(Allocator.Temp);
            float length = math.distance(a, b);
            int steps = math.max(1, (int)math.ceil(length / 2f));
            foreach (Building bd in buildings)
            {
                Rect2 f = bd.Footprint;
                float reach = math.length(f.HalfSize) + ClearHalfWidthM;
                if (DistanceToSegment(f.Centre, a, b) > reach)
                {
                    continue;
                }

                for (int i = 0; i <= steps; i++)
                {
                    if (TransportEditor.DistanceToRect(f, math.lerp(a, b, i / (float)steps)) < ClearHalfWidthM)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        /// <summary>What building a funicular between these points would cost, cents, or 0 when it cannot be built.</summary>
        public static long CostCents(EntityManager em, FunicularType type, float3 a, float3 b) => CostCents(em, type, a, b, null);

        /// <summary>What building a funicular through these bends would cost, cents, or 0 when it cannot be built.</summary>
        public static long CostCents(EntityManager em, FunicularType type, float3 a, float3 b, IReadOnlyList<float3> bends, FunicularDig dig = default, LineTunnelWish wish = default, bool inGame = false) =>
            Check(em, type, a, b, bends, dig, wish, !inGame, out FunicularProfile p, out float3 _, out float3 _, out FunicularTrack _, out LineTunnelPlan _, out LineBridgePlan _) == null ? Funiculars.BuildCostCents(type, p) : 0;

        /// <summary>Builds a funicular; Entity.Null and a reason (untranslated) when it cannot go there.</summary>
        public static Entity Place(EntityManager em, FunicularType type, float3 a, float3 b, ulong tick, bool editor, out string reason, out long costCents) =>
            Place(em, type, a, b, null, tick, editor, out reason, out costCents);

        /// <summary>Builds a funicular through bends (issue #1144; null or empty: straight); Entity.Null and a reason (untranslated) when it cannot go there.</summary>
        public static Entity Place(EntityManager em, FunicularType type, float3 a, float3 b, IReadOnlyList<float3> bends, ulong tick, bool editor, out string reason, out long costCents) =>
            Place(em, type, a, b, bends, default, default, tick, editor, out reason, out costCents);

        /// <summary>Builds a funicular that may go into the ground (#1679); it runs once its tunnels are dug.</summary>
        public static Entity Place(EntityManager em, FunicularType type, float3 a, float3 b, IReadOnlyList<float3> bends, FunicularDig dig, LineTunnelWish wish, ulong tick, bool editor, out string reason, out long costCents)
        {
            costCents = 0;
            reason = Check(em, type, a, b, bends, dig, wish, editor, out FunicularProfile profile, out float3 bottom, out float3 top, out FunicularTrack track, out LineTunnelPlan tunnels, out LineBridgePlan bridges);
            if (reason != null)
            {
                return Entity.Null;
            }

            long cost = Funiculars.BuildCostCents(type, profile);
            costCents = editor ? 0 : cost;
            Entity e = em.CreateEntity();
            PersistentIds.Assign(em, e);
            var line = new Funicular
            {
                Type = new FixedString64Bytes(type.Id),
                Bottom = bottom,
                Top = top,
                LengthM = profile.LengthM,
                RiseM = profile.RiseM,
                SteepestPct = profile.SteepestGradientPct,
                OpenedTick = tick,
                CostCents = costCents,
            };
            foreach ((Entity _, Funicular other) in All(em))
            {
                line.Number = math.max(line.Number, other.Number);
            }

            line.Number++;
            em.AddComponentData(e, line);
            if (track.Count > 2)
            {
                DynamicBuffer<FunicularTrackPoint> points = em.AddBuffer<FunicularTrackPoint>(e);
                for (int i = 0; i < track.Count; i++) points.Add(new FunicularTrackPoint { Point = new float2(track.X[i], track.Z[i]) });
            }

            if (track.Graded)
            {
                DynamicBuffer<FunicularGradePoint> grades = em.AddBuffer<FunicularGradePoint>(e);
                for (int i = 0; i < track.GradeS.Count; i++) grades.Add(new FunicularGradePoint { S = track.GradeS[i], Y = track.GradeY[i] });
            }

            LineTunnels.Build(em, e, tunnels, editor);
            LineBridges.Build(em, e, bridges, editor);
            // The cuttings into its tunnels; the profile has their price (#1679).
            LineCuttings.Dig(em, e, track.Route(5f), tunnels, CuttingUnderM, CuttingHalfWidth(type), editor);
            MoverFares.SetDefault(em, e, TransitMode.Funicular); // #1554
            Version++;
            return e;
        }

        /// <summary>The funicular whose track passes within <paramref name="radius"/> of a point, nearest first (the older on a tie), or Entity.Null.</summary>
        public static Entity Find(EntityManager em, float3 p, float radius)
        {
            Entity best = Entity.Null;
            float bestDistance = radius;
            foreach ((Entity e, Funicular f) in All(em))
            {
                float d = Track(em, e, f).DistanceTo(p.x, p.z);
                if (d <= bestDistance && (best == Entity.Null || d < bestDistance))
                {
                    bestDistance = d;
                    best = e;
                }
            }

            return best;
        }

        /// <summary>Takes up the funicular at a point. Returns the type id removed, or null.</summary>
        public static string Remove(EntityManager em, float3 p, float radius)
        {
            Entity e = Find(em, p, radius);
            if (e == Entity.Null)
            {
                return null;
            }

            string type = em.GetComponentData<Funicular>(e).Type.ToString();
            bool tunnelled = LineTunnels.Has(em, e), bridged = LineBridges.Has(em, e);
            LineTunnels.Removing(em, e);
            em.DestroyEntity(e);
            if (bridged) LineBridges.Touch();
            if (tunnelled) LineTunnels.Touch();
            Version++;
            return type;
        }

        /// <summary>A point on the track <paramref name="along"/> metres from the bottom station, on the ground for a street line, on the grade otherwise.</summary>
        public static float3 PointAlong(in Funicular f, float along) => PointAlong(f, null, along);

        /// <summary>
        /// A point on the track <paramref name="along"/> metres from the bottom
        /// station, round the bends of <paramref name="track"/> (null: straight;
        /// issue #1144): the grade is steady along the track, so the share of
        /// the length gone is the share of the way across the map.
        /// </summary>
        public static float3 PointAlong(in Funicular f, FunicularTrack track, float along)
        {
            if (track != null && track.Graded)
            {
                // Heights of its own (#1679): the track's corners and changes of grade.
                float s = track.HorizontalAt(math.clamp(along, 0f, f.LengthM));
                track.At(s, out float gx, out float gz);
                return new float3(gx, track.HeightAt(s), gz);
            }

            float t = f.LengthM > 0f ? math.saturate(along / f.LengthM) : 0f;
            float3 p = math.lerp(f.Bottom, f.Top, t);
            if (track != null && track.Count > 2)
            {
                track.At(track.HorizontalM * t, out float x, out float z);
                p.x = x;
                p.z = z;
            }

            FunicularType type = f.TypeInfo;
            if (type != null && type.Street && MapSession.HasMap)
            {
                p.y = MapSession.GroundHeight(p.x, p.z);
            }

            return p;
        }

        /// <summary>Its tunnels are dug: the cars start now.</summary>
        internal static void TunnelOpened(EntityManager em, Entity e, ulong tick)
        {
            if (!em.HasComponent<Funicular>(e)) return;
            Funicular f = em.GetComponentData<Funicular>(e);
            f.OpenedTick = tick;
            em.SetComponentData(e, f);
            Version++;
        }

        /// <summary>Where the cars are; standing at the stations while the line's tunnels are being dug or are closed for works.</summary>
        public static FunicularState StateAt(EntityManager em, Entity e, in Funicular f, ulong tick) =>
            LineTunnels.Shut(em, e) ? Funiculars.StateAt(f.TypeInfo, f.LengthM, 0) : StateAt(f, tick);

        /// <summary>Where the cars are at a movement tick.</summary>
        public static FunicularState StateAt(in Funicular f, ulong tick)
        {
            double seconds = tick >= f.OpenedTick ? (tick - f.OpenedTick) / (double)SimConstants.TicksPerSecond : 0;
            return Funiculars.StateAt(f.TypeInfo, f.LengthM, seconds);
        }
    }

    /// <summary>
    /// Funiculars in service: their two stations and the line between them in
    /// the journey planner's network (<see cref="IPeopleMover"/>, so trips
    /// choose them as a leg like any other line, a car leaving each end every
    /// trip from 07:00 to 23:00), the riders and fares of those journeys, and
    /// each service hour's running costs; at midnight the day becomes
    /// yesterday. Everything follows the saved lines and the clock, so it
    /// replays the same.
    /// </summary>
    [UpdateInGroup(typeof(SimulationTickGroup))]
    public sealed partial class FunicularSystem : SystemBase, IPeopleMover
    {
        const long MsPerHour = 3_600_000;

        uint m_Version = uint.MaxValue;
        int m_Count = -1;
        int m_Hour = -1;
        TransitGraph m_Graph = new TransitGraph();
        readonly Dictionary<int, Entity> m_Lines = new Dictionary<int, Entity>();

        public PeopleMoverKind Kind => PeopleMoverKind.Funicular;

        public TransitGraph Graph
        {
            get
            {
                Keep();
                return m_Graph;
            }
        }

        protected override void OnCreate()
        {
            RequireForUpdate<SimClock>();
        }

        protected override void OnUpdate()
        {
            Keep();
            SimClock clock = SystemAPI.GetSingleton<SimClock>();
            long from = GameCalendar.FloorDiv(clock.PreviousCalendarMs, MsPerHour);
            long to = GameCalendar.FloorDiv(clock.CalendarMs, MsPerHour);
            if (to <= from || m_Lines.Count == 0)
            {
                return;
            }

            // A jump of more than two days (a pace change, a loaded game) books only the last two.
            from = math.max(from, to - 48);
            EntityManager em = EntityManager;
            MunicipalBudget budget = EconomySession.Current?.Budget;
            foreach ((Entity e, Funicular line) in FunicularLines.All(em))
            {
                Funicular f = line;
                FunicularType type = f.TypeInfo;
                if (type == null)
                {
                    continue;
                }

                // Not open while its tunnels are dug (#1679); then their upkeep comes with the hour's, by the trips a day.
                bool open = !LineTunnels.Shut(em, e);
                long tunnelled = 0, tunnelsHour = 0;
                if (LineBridges.Has(em, e))
                {
                    // Its bridges are kept up as a road's (#1765), by the hour of service as the rest.
                    tunnelled = LineBridges.Total(em, e).cents;
                    tunnelsHour = LineBridges.YearCents(em, e) / (365L * (Funiculars.LastHour - Funiculars.FirstHour));
                }

                if (open && LineTunnels.Has(em, e))
                {
                    int hours = Funiculars.LastHour - Funiculars.FirstHour;
                    tunnelled += LineTunnels.Total(em, e).cents;
                    double half = Funiculars.HalfCycleSeconds(type, f.LengthM);
                    tunnelsHour += LineTunnels.YearCents(em, e, half > 0 ? 2.0 * hours * 3600.0 / half : 0.0) / (365L * hours);
                }

                // The validators on its two cars, by the hour of service as its upkeep is (#1554).
                long validators = MoverFares.YearlyCents(em, e, TransitMode.Funicular, 2) / (365L * (Funiculars.LastHour - Funiculars.FirstHour));
                for (long h = from + 1; h <= to; h++)
                {
                    int finished = (int)(((h - 1) % 24 + 24) % 24);
                    if (open && Funiculars.InService(finished))
                    {
                        long built = f.CostCents > 0 ? math.max(0L, f.CostCents - tunnelled) : Funiculars.BuildCostCents(type, new FunicularProfile { LengthM = f.LengthM, RiseM = f.RiseM });
                        long cost = Funiculars.HourCostCents(type, f.LengthM, built) + validators + tunnelsHour;
                        f.CostToday += cost;
                        budget?.Pay(BusService.OperatingCostLine, cost);
                    }

                    if (((h % 24) + 24) % 24 == 0)
                    {
                        f.RidersYesterday = f.RidersToday;
                        f.FaresYesterday = f.FaresToday;
                        f.CostYesterday = f.CostToday;
                        f.RidersToday = 0;
                        f.FaresToday = f.CostToday = 0;
                    }
                }

                em.SetComponentData(e, f);
            }
        }

        /// <summary>Forget what was built from the lines (a game was loaded).</summary>
        public void Invalidate()
        {
            m_Version = uint.MaxValue;
            m_Hour = -1;
        }

        // The graph follows the lines; the headways follow the hour of the day.
        void Keep()
        {
            EntityManager em = EntityManager;
            using EntityQuery lines = em.CreateEntityQuery(ComponentType.ReadOnly<Funicular>());
            int count = lines.CalculateEntityCount();
            if (FunicularLines.Version != m_Version || count != m_Count)
            {
                m_Version = FunicularLines.Version;
                m_Count = count;
                m_Hour = -1;
                Rebuild();
            }

            using EntityQuery query = em.CreateEntityQuery(typeof(SimClock));
            if (!query.TryGetSingleton(out SimClock clock))
            {
                return;
            }

            int hour = (int)(clock.MsOfDay / MsPerHour);
            if (hour == m_Hour)
            {
                return;
            }

            m_Hour = hour;
            foreach (TransitGraph.Line gl in m_Graph.Lines)
            {
                int number = PeopleMovers.NumberOf(gl.Id);
                gl.HeadwaySeconds = 0;
                if (m_Lines.TryGetValue(number, out Entity e) && em.Exists(e))
                {
                    Funicular f = em.GetComponentData<Funicular>(e);
                    gl.HeadwaySeconds = LineTunnels.Shut(em, e) ? 0 : Funiculars.HeadwaySeconds(f.TypeInfo, f.LengthM, hour);
                }
            }
        }

        void Rebuild()
        {
            EntityManager em = EntityManager;
            var g = new TransitGraph();
            m_Lines.Clear();
            foreach ((Entity e, Funicular f) in FunicularLines.All(em))
            {
                FunicularType type = f.TypeInfo;
                if (type == null || f.Number <= 0 || f.Number >= PeopleMovers.LineIdsPerKind || m_Lines.ContainsKey(f.Number))
                {
                    continue;
                }

                long bottom = PeopleMovers.StationKey(PeopleMoverKind.Funicular, f.Number, 0);
                long top = PeopleMovers.StationKey(PeopleMoverKind.Funicular, f.Number, 1);
                g.AddStop(bottom, f.Bottom.x, f.Bottom.z);
                g.AddStop(top, f.Top.x, f.Top.z);
                g.AddLine(Funiculars.GraphLine(PeopleMovers.LineId(PeopleMoverKind.Funicular, f.Number), type, f.LengthM, bottom, top, 0));
                m_Lines[f.Number] = e;
            }

            m_Graph = g;
        }

        public bool Runs(int lineId) =>
            PeopleMovers.KindOf(lineId) == PeopleMoverKind.Funicular && m_Lines.ContainsKey(PeopleMovers.NumberOf(lineId));

        /// <summary>The city runs its funiculars itself: the fares are its income.</summary>
        public void ChargeFare(int lineId, long cents)
        {
            if (cents <= 0 || !m_Lines.TryGetValue(PeopleMovers.NumberOf(lineId), out Entity e) || !EntityManager.Exists(e))
            {
                return;
            }

            cents = MoverFares.Collected(EntityManager, e, cents); // some ride without paying (#1554)
            Funicular f = EntityManager.GetComponentData<Funicular>(e);
            f.FaresToday += cents;
            EntityManager.SetComponentData(e, f);
            EconomySession.Current?.Budget?.Receive(BusService.FareIncomeLine, cents);
        }

        public void CountRiders(int lineId, int riders)
        {
            if (riders <= 0 || !m_Lines.TryGetValue(PeopleMovers.NumberOf(lineId), out Entity e) || !EntityManager.Exists(e))
            {
                return;
            }

            Funicular f = EntityManager.GetComponentData<Funicular>(e);
            f.RidersToday += riders;
            EntityManager.SetComponentData(e, f);
        }

        /// <summary>The funiculars of a world, or null when it has none.</summary>
        public static FunicularSystem Of(World world) => world?.GetExistingSystemManaged<FunicularSystem>();
    }
}
