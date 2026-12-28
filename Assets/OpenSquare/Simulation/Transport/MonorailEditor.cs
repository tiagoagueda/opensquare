using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Rules;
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
    /// Builds and changes monorail lines (issue #199): the player picks the
    /// stations and the bends, <see cref="MonorailLayout"/> rounds the bends
    /// and puts the piers under the beam, and the line is kept as built.
    /// Every change bumps <see cref="MonorailNetwork.Version"/>.
    /// </summary>
    public static class MonorailEditor
    {
        /// <summary>The feature a scenario locks monorails with.</summary>
        public const string Feature = Features.TransportPrefix + "monorail";

        /// <summary>A pier's footprint, metres a side.</summary>
        public const float PierFootprint = 3f;

        /// <summary>Metres kept clear of buildings beyond the beams on either side.</summary>
        public const float BeamClearance = 1.5f;

        public static Entity GetOrCreateNetwork(EntityManager em)
        {
            using var query = em.CreateEntityQuery(typeof(MonorailNetwork));
            if (query.TryGetSingletonEntity<MonorailNetwork>(out Entity e))
            {
                return e;
            }

            e = em.CreateEntity(typeof(MonorailNetwork));
            em.SetComponentData(e, new MonorailNetwork { NextNumber = 1 });
            em.SetName(e, "MonorailNetwork");
            return e;
        }

        public static MonorailNetwork GetNetwork(EntityManager em) => em.GetComponentData<MonorailNetwork>(GetOrCreateNetwork(em));

        /// <summary>The version of the monorails; 0 before any exist.</summary>
        public static uint Version(EntityManager em)
        {
            using var query = em.CreateEntityQuery(typeof(MonorailNetwork));
            return query.TryGetSingleton(out MonorailNetwork n) ? n.Version : 0u;
        }

        /// <summary>Marks the lines as changed, for the views (a line's new name).</summary>
        public static void Touch(EntityManager em) => Bump(em);

        static void Bump(EntityManager em)
        {
            Entity e = GetOrCreateNetwork(em);
            MonorailNetwork n = em.GetComponentData<MonorailNetwork>(e);
            n.Version++;
            em.SetComponentData(e, n);
        }

        /// <summary>Every monorail line, by number.</summary>
        public static List<(Entity entity, MonorailLine line)> Lines(EntityManager em)
        {
            var list = new List<(Entity, MonorailLine)>();
            using (var query = em.CreateEntityQuery(typeof(MonorailLine)))
            using (NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity e in entities)
                {
                    list.Add((e, em.GetComponentData<MonorailLine>(e)));
                }
            }

            list.Sort((a, b) => a.Item2.Number.CompareTo(b.Item2.Number));
            return list;
        }

        /// <summary>A line's beam: stations, piers and points of curves, in order.</summary>
        public static List<MonorailSupport> Supports(EntityManager em, Entity line)
        {
            var list = new List<MonorailSupport>();
            if (!em.HasBuffer<MonorailBeamPoint>(line))
            {
                return list;
            }

            foreach (MonorailBeamPoint s in em.GetBuffer<MonorailBeamPoint>(line, true))
            {
                list.Add(new MonorailSupport(s.Position.x, s.Position.y, s.Position.z, s.Station, s.Pier));
            }

            return list;
        }

        /// <summary>A line as built: its beam, and what of it is the line it starts on (issue #1145).</summary>
        public static MonorailLayout Built(EntityManager em, Entity e)
        {
            MonorailLine line = em.GetComponentData<MonorailLine>(e);
            MonorailLayout layout = MonorailLayout.Of(Supports(em, e), line.Shared, line.Join, line.EndShared, line.EndJoin);
            layout.Host = line.Shared > 0 ? line.Host : 0;
            layout.EndHost = layout.EndShared > 0 ? line.EndHost : 0;
            return layout;
        }

        /// <summary>
        /// The lines a line shares beams with (issue #1145): the line it
        /// starts on, the lines that start on it, and theirs in turn; not
        /// itself. Their trains all pass the same junctions.
        /// </summary>
        public static List<(Entity entity, MonorailLine line)> Family(EntityManager em, int number)
        {
            List<(Entity entity, MonorailLine line)> all = Lines(em);
            var inFamily = new HashSet<int> { number };
            bool grew = true;
            while (grew)
            {
                grew = false;
                foreach ((Entity _, MonorailLine l) in all)
                {
                    // The line it starts on, and the line it ends on.
                    for (int end = 0; end < 2; end++)
                    {
                        int other = end == 0 ? (l.Shared > 0 ? l.Host : 0) : (l.EndShared > 0 ? l.EndHost : 0);
                        if (other == 0) continue;
                        bool a = inFamily.Contains(l.Number), b = inFamily.Contains(other);
                        if (a == b) continue;
                        inFamily.Add(a ? other : l.Number);
                        grew = true;
                    }
                }
            }

            var family = new List<(Entity, MonorailLine)>();
            foreach ((Entity e, MonorailLine l) in all)
            {
                if (l.Number != number && inFamily.Contains(l.Number)) family.Add((e, l));
            }

            return family;
        }

        /// <summary>Trains an hour the lines sharing beams with line <paramref name="number"/> (and it, <paramref name="withItself"/>) put through their junctions.</summary>
        public static double FamilyTrainsPerHour(EntityManager em, int number, bool withItself = false)
        {
            double tph = 0;
            List<(Entity entity, MonorailLine line)> lines = Family(em, number);
            if (withItself && FindLine(em, number) is Entity self && self != Entity.Null)
            {
                lines.Add((self, em.GetComponentData<MonorailLine>(self)));
            }

            foreach ((Entity e, MonorailLine l) in lines)
            {
                MonorailType t = MonorailCatalog.Type(l.TypeId);
                if (t == null) continue;
                double cycle = Built(em, e).CycleSeconds(t);
                tph += MonorailJunctions.TrainsPerHour(cycle, Monorails.ClampTrains(t, cycle, l.Trains));
            }

            return tph;
        }

        /// <summary>
        /// The branch switches standing on line <paramref name="number"/>'s
        /// beam: their middles, the way each branch heads and the side it
        /// leaves to, so a branch to the other side can make one three-way.
        /// </summary>
        public static List<MonorailSwitchAt> SwitchesOn(EntityManager em, int number)
        {
            var list = new List<MonorailSwitchAt>();
            foreach ((Entity e, MonorailLine l) in Lines(em))
            {
                bool starts = l.Host == number && l.Shared > 0 && (l.Join & MonorailJunctions.JoinSwitch) != 0;
                bool ends = l.EndHost == number && l.EndShared > 0 && (l.EndJoin & MonorailJunctions.JoinSwitch) != 0;
                if (!starts && !ends) continue;
                MonorailType type = MonorailCatalog.Type(l.TypeId);
                foreach (MonorailSwitch w in Built(em, e).Switches(type))
                {
                    if ((w.Kind == MonorailSwitchKind.Branch || w.Kind == MonorailSwitchKind.ThreeWay) && (w.AtEnd ? ends : starts)) list.Add(MonorailSwitchAt.Of(w));
                }
            }

            MonorailDepotEditor.AddSwitchesOn(em, number, list);   // #1145: depots' switches

            // A branch made three-way by a later one is three-way too.
            for (int i = 0; i < list.Count; i++)
            {
                for (int j = 0; j < list.Count; j++)
                {
                    float dx = list[i].X - list[j].X, dz = list[i].Z - list[j].Z;
                    if (i == j || !list[j].ThreeWay || dx * dx + dz * dz > 1f) continue;
                    MonorailSwitchAt w = list[i];
                    w.ThreeWay = true;
                    list[i] = w;
                }
            }

            return list;
        }

        /// <summary>
        /// Where a new line through these points starts on an existing one
        /// (issue #1145): its first point, or else its last (the points are
        /// then taken in reverse), within <see cref="MonorailJunctions.SnapMetres"/>
        /// of a line's own beam. Null when neither end is on a line.
        /// </summary>
        public static MonorailJoin FindJoin(EntityManager em, MonorailType type, List<MonorailWaypoint> points, out int host, out bool reversed)
        {
            host = 0;
            reversed = false;
            if (type == null || points == null || points.Count < 2)
            {
                return null;
            }

            for (int end = 0; end < 2; end++)
            {
                MonorailJoin join = JoinAtEnd(em, type, points, end == 1, out host);
                if (join != null)
                {
                    reversed = end == 1;
                    return join;
                }
            }

            return null;
        }

        /// <summary>
        /// Where the line through these points starts on an existing one at
        /// its first point (<paramref name="last"/> false) or ends on one at
        /// its last, within <see cref="MonorailJunctions.SnapMetres"/> of
        /// that line's own beam (issue #1145); null when that end is on none.
        /// </summary>
        public static MonorailJoin JoinAtEnd(EntityManager em, MonorailType type, List<MonorailWaypoint> points, bool last, out int host)
        {
            host = 0;
            if (type == null || points == null || points.Count < 2)
            {
                return null;
            }

            MonorailWaypoint p = last ? points[points.Count - 1] : points[0];
            MonorailWaypoint next = last ? points[points.Count - 2] : points[1];
            MonorailLine bestLine = default;
            List<MonorailSupport> bestSupports = null;
            float bestDistance = MonorailJunctions.SnapMetres;
            foreach ((Entity e, MonorailLine l) in Lines(em))
            {
                List<MonorailSupport> s = OwnBeam(em, e, l);
                if (MonorailJunctions.Nearest(s, l.Shared, p.X, p.Z, out float _, out float d) && d < bestDistance)
                {
                    bestDistance = d;
                    bestLine = l;
                    bestSupports = s;
                }
            }

            if (bestSupports == null)
            {
                return null;
            }

            host = bestLine.Number;
            if (bestLine.TypeId != type.Id)
            {
                return new MonorailJoin { Problem = Translations.Mark("A monorail can only start on another of its own kind.") };
            }

            if (BelowGround(em, FindLine(em, host), bestLine, p))
            {
                return new MonorailJoin { Problem = NoSwitchBelow };
            }

            return MonorailJunctions.JoinAt(type, bestSupports, bestLine.Shared, p.X, p.Z, next.X, next.Z, SwitchesOn(em, host));
        }

        // TRANSLATORS: Why a monorail line or depot cannot leave a line where that line runs in a tunnel or a cutting.
        internal static readonly string NoSwitchBelow = Translations.Mark("The beam runs in the ground here: choose a place where it stands on piers.");

        /// <summary>Whether a line with tunnels (#1679) runs in one, or too low for another beam to leave it, near a point.</summary>
        internal static bool BelowGround(EntityManager em, Entity e, in MonorailLine line, MonorailWaypoint p)
        {
            MonorailType type = MonorailCatalog.Type(line.TypeId);
            if (type == null || !LineTunnels.Has(em, e)) return false;
            foreach (System.Numerics.Vector3 v in MonorailTunnels.Route(Supports(em, e), 5f))
            {
                float dx = v.X - p.X, dz = v.Z - p.Z;
                if (dx * dx + dz * dz < type.SwitchLengthM * type.SwitchLengthM && v.Y - Ground(v.X, v.Z) < MonorailTunnels.PiersFrom(type)) return true;
            }

            return false;
        }

        /// <summary>A line's beam without what it shares with the line it ends on (issue #1145): up to where it joins that line.</summary>
        internal static List<MonorailSupport> OwnBeam(EntityManager em, Entity e, MonorailLine line)
        {
            List<MonorailSupport> s = Supports(em, e);
            if (line.EndShared > 0 && line.EndShared < s.Count - 1) s.RemoveRange(s.Count - line.EndShared, line.EndShared);
            return s;
        }

        /// <summary>
        /// A line in motion with its trains in service (none when its type is unknown, or
        /// when no depot has room for them, issue #1145: <see cref="MonorailDepotEditor.InService"/>).
        /// </summary>
        public static MonorailRun Run(EntityManager em, Entity e)
        {
            MonorailLine line = em.GetComponentData<MonorailLine>(e);
            MonorailType type = MonorailCatalog.Type(line.TypeId);
            int trains = MonorailDepotEditor.InService(em, line.Number);
            return trains <= 0 ? new MonorailRun(type, null, 0) : new MonorailRun(type, Supports(em, e), trains, Built(em, e).BranchSwitches);
        }

        /// <summary>The ground under the beam: the terrain, or the water over it (0 without a map).</summary>
        public static float Ground(float x, float z)
        {
            if (!MapSession.HasMap)
            {
                return 0f;
            }

            float ground = MapSession.GroundHeight(x, z);
            float water = MapSession.Current.WaterSurfaceAt(new float2(x, z));
            return float.IsNaN(water) ? ground : math.max(ground, water);
        }

        /// <summary>The player's points as waypoints: <paramref name="stations"/>[i] says whether point i is a station (missing: a station).</summary>
        public static List<MonorailWaypoint> Waypoints(IReadOnlyList<float3> points, IReadOnlyList<bool> stations)
        {
            var list = new List<MonorailWaypoint>(points.Count);
            for (int i = 0; i < points.Count; i++)
            {
                bool station = stations == null || i >= stations.Count || stations[i];
                list.Add(new MonorailWaypoint(points[i].x, points[i].z, station));
            }

            return list;
        }

        /// <summary>Lays out a line through the points on the ground as it is now.</summary>
        public static MonorailLayout Plan(MonorailType type, IReadOnlyList<float3> points, IReadOnlyList<bool> stations) =>
            MonorailLayout.Plan(type, Waypoints(points, stations), Ground);

        /// <summary>
        /// As <see cref="Plan(MonorailType, IReadOnlyList{float3}, IReadOnlyList{bool})"/>,
        /// running at a landmark's monorail deck's height where one carries the
        /// line (<see cref="MonorailDecks"/>, #592), and starting on another
        /// line where its first or last point is on one (<see cref="FindJoin"/>,
        /// issue #1145; <see cref="MonorailLayout.Host"/> says which).
        /// </summary>
        public static MonorailLayout Plan(EntityManager em, MonorailType type, IReadOnlyList<float3> points, IReadOnlyList<bool> stations) =>
            Plan(em, type, points, stations, null);

        /// <summary>
        /// The same for a line that may go into the ground (#1679): <paramref name="depths"/> as in
        /// <see cref="MonorailLayout.Plan(MonorailType, IReadOnlyList{MonorailWaypoint}, System.Func{float, float, float}, IReadOnlyList{float})"/>,
        /// null or empty for none; the layout then has its tunnels, by <paramref name="wish"/> (#1763), and their price.
        /// </summary>
        /// <param name="bridges">The design of the bridges it needs (#1765); the game's own pick when left out.</param>
        /// <param name="editor">The scenario editor builds of any year.</param>
        public static MonorailLayout Plan(EntityManager em, MonorailType type, IReadOnlyList<float3> points, IReadOnlyList<bool> stations, IReadOnlyList<float> depths,
            IReadOnlyList<float> stationDepths = null, LineTunnelWish wish = default, BridgeAsk bridges = default, bool editor = false)
        {
            List<List<(double X, double Y, double Z)>> decks = MonorailDecks.All(em);
            System.Func<float, float, float> ground = decks.Count == 0 || type == null ? (System.Func<float, float, float>)Ground : (x, z) => MonorailDecks.Ground(decks, type, x, z);
            List<MonorailWaypoint> waypoints = Waypoints(points, stations);

            // On other lines at both ends: it links them (issue #1145).
            bool dives = (depths != null && depths.Count > 0) || (stationDepths != null && stationDepths.Count > 0);
            MonorailJoin start = JoinAtEnd(em, type, waypoints, false, out int startHost);
            int endHost = 0;
            MonorailJoin finish = start != null ? JoinAtEnd(em, type, waypoints, true, out endHost) : null;
            if (dives && (start != null || JoinAtEnd(em, type, waypoints, true, out int _) != null))
            {
                // TRANSLATORS: Why a monorail with tunnels cannot start or end on another monorail's beam.
                return new MonorailLayout { Problem = Translations.Mark("A monorail with a tunnel needs stations of its own at both ends.") };
            }

            if (bridges.Chosen && (start != null || JoinAtEnd(em, type, waypoints, true, out int _) != null)) return new MonorailLayout { Problem = MonorailBridges.OwnEnds };

            if (start != null && finish != null)
            {
                MonorailLayout linked = MonorailLayout.Plan(type, start, finish, waypoints, ground);
                linked.Host = startHost;
                linked.EndHost = finish.Ok ? endHost : 0;
                return linked;
            }

            MonorailJoin join = FindJoin(em, type, waypoints, out int host, out bool reversed);
            if (join == null)
            {
                IReadOnlyList<float> deep = dives ? depths : null, below = dives ? stationDepths : null;
                float ramp = wish.RampShare;
                MonorailLayout own = MonorailLayout.Plan(type, waypoints, ground, deep, below, ramp);
                own = LineBridges.Span(em, type, own, gaps => MonorailLayout.Plan(type, waypoints, ground, deep, below, gaps, ramp), bridges, editor);
                if (dives) PlanTunnels(em, type, own, wish);
                return own;
            }

            if (reversed)
            {
                waypoints.Reverse();
            }

            MonorailLayout layout = MonorailLayout.Plan(type, join, waypoints, ground);
            layout.Host = host;
            return layout;
        }

        /// <summary>A built line's running surface, points a few metres apart, and half the width of its cuttings (#1763).</summary>
        internal static List<System.Numerics.Vector3> Surface(EntityManager em, Entity e, out float half)
        {
            MonorailType type = MonorailCatalog.Type(em.GetComponentData<MonorailLine>(e).TypeId);
            half = type != null ? CuttingHalfWidth(type) : 3f;
            return MonorailTunnels.Route(Supports(em, e), 5f);
        }

        static void PlanTunnels(EntityManager em, MonorailType type, MonorailLayout layout, LineTunnelWish wish)
        {
            if (!layout.Ok || !MapSession.HasMap) return;
            List<System.Numerics.Vector3> route = MonorailTunnels.Route(layout.Supports, 5f);
            List<System.Numerics.Vector3> tunnels = MonorailTunnels.TunnelRoute(type, layout.Supports, 5f, Ground, out float before, out List<LineTunnelPlanner.Wide> halls);
            LineTunnelPlan plan = LineTunnels.Plan(em, tunnels, TunnelUse.Monorail, type.TopSpeedMs * 3.6f, MonorailTunnels.TunnelFrom(type), MonorailTunnels.Bore(type, wish.Layout), halls, wish,
                open: MonorailTunnels.InTheOpen(type, layout.Supports, before, Ground));
            MonorailTunnels.Shift(plan, before);
            layout.AccessCents = MonorailTunnels.AccessCents(layout.Supports, Ground);
            layout.Tunnels = plan;
            layout.CuttingCents = LineCuttings.Dig(route, plan, MonorailTunnels.CuttingUnder(type), CuttingHalfWidth(type), false, apply: false, wish.Walls);
        }

        static float CuttingHalfWidth(MonorailType type) => type.BeamGaugeM * 0.5f + 2.5f;

        /// <summary>A station's footprint: its long side along the beam.</summary>
        public static Rect2 StationFootprint(MonorailType type, IReadOnlyList<MonorailSupport> supports, int i)
        {
            MonorailSupport before = supports[math.max(0, i - 1)], after = supports[math.min(supports.Count - 1, i + 1)];
            float2 d = new float2(after.X - before.X, after.Z - before.Z);
            float2 forward = math.lengthsq(d) > 1e-6f ? math.normalize(d) : new float2(0f, 1f);
            return new Rect2(new float2(supports[i].X, supports[i].Z), forward, new float2(type.StationWidth, type.StationLength) * 0.5f);
        }

        /// <summary>What a station has on the ground: itself, or below ground (#1679) only the building its stairs and lift come up in.</summary>
        static Rect2 GroundFootprint(MonorailType type, IReadOnlyList<MonorailSupport> supports, int i)
        {
            Rect2 r = StationFootprint(type, supports, i);
            return IsBelow(supports[i]) ? new Rect2(r.Centre, r.Forward, EntranceSize * 0.5f) : r;
        }

        /// <summary>The entrance building of a station below ground, metres across and along the beam.</summary>
        public static readonly float2 EntranceSize = new float2(5.8f, 6.9f);

        /// <summary>Whether a station lies below ground (#1679).</summary>
        public static bool IsBelow(MonorailSupport s) => MapSession.HasMap && MonorailTunnels.IsBelow(s.Y, Ground(s.X, s.Z));

        static Rect2 SpanFootprint(MonorailType type, MonorailSupport a, MonorailSupport b)
        {
            float2 pa = new float2(a.X, a.Z), pb = new float2(b.X, b.Z);
            float2 d = pb - pa;
            float length = math.length(d);
            return new Rect2((pa + pb) * 0.5f, length > 1e-4f ? d / length : new float2(0f, 1f),
                new float2(type.BeamGaugeM * 0.5f + 1f + BeamClearance, length * 0.5f));
        }

        // Whether two segments come within the clearance of each other, or cross.
        internal static bool SegmentsMeet(float2 a, float2 b, float2 c, float2 d, float clearance)
        {
            if (FunicularLines.DistanceToSegment(a, c, d) < clearance || FunicularLines.DistanceToSegment(b, c, d) < clearance ||
                FunicularLines.DistanceToSegment(c, a, b) < clearance || FunicularLines.DistanceToSegment(d, a, b) < clearance)
            {
                return true;
            }

            static float Cross(float2 u, float2 v) => u.x * v.y - u.y * v.x;
            float d1 = Cross(b - a, c - a), d2 = Cross(b - a, d - a), d3 = Cross(d - c, a - c), d4 = Cross(d - c, b - c);
            return ((d1 > 0f && d2 < 0f) || (d1 < 0f && d2 > 0f)) && ((d3 > 0f && d4 < 0f) || (d3 < 0f && d4 > 0f));
        }

        /// <summary>
        /// Why a line cannot be built through these points (English, marked
        /// for translation), or null; <paramref name="layout"/> is how it would
        /// be laid out. The beam may run over roads and its piers stand in them
        /// (as in a median); not over buildings, another monorail, protected
        /// land at a station, or off the map.
        /// </summary>
        public static string Check(EntityManager em, MonorailType type, IReadOnlyList<float3> points, IReadOnlyList<bool> stations, bool editor, out MonorailLayout layout) =>
            Check(em, type, points, stations, null, editor, out layout);

        /// <summary>The same for a line that may go into the ground (#1679): where it is in a tunnel only what lies below is in its way.</summary>
        public static string Check(EntityManager em, MonorailType type, IReadOnlyList<float3> points, IReadOnlyList<bool> stations, IReadOnlyList<float> depths, bool editor, out MonorailLayout layout,
            IReadOnlyList<float> stationDepths = null, LineTunnelWish wish = default, BridgeAsk bridges = default)
        {
            layout = null;
            if (type == null)
            {
                return Translations.Mark("Unknown monorail type.");
            }

            if (FeatureGate.Refusal(em, Feature, editor) is string locked)
            {
                return locked;
            }

            if ((depths != null && depths.Count > 0) || (stationDepths != null && stationDepths.Count > 0))
            {
                if (wish.Problem(TunnelUse.Monorail) is string choice) return choice;
                if (LineTunnels.LinesRefusal(em, wish.Lines, editor) is string refused) return refused;
            }

            layout = Plan(em, type, points, stations, depths, stationDepths, wish, bridges, editor);
            if (!layout.Ok)
            {
                return layout.Problem;
            }

            List<MonorailSupport> s = layout.Supports;
            if (layout.Tunnels != null)
            {
                if (layout.Tunnels.Problem != null) return layout.Tunnels.Problem;
                if (LineCuttings.Refusal(em, MonorailTunnels.Route(s, 3f), layout.Tunnels, MonorailTunnels.PiersFrom(type), CuttingHalfWidth(type)) is string low) return low;
            }

            bool[] below = SpansInTunnel(s, layout.Tunnels);
            if (MapSession.HasMap)
            {
                TerrainMap map = MapSession.Current;
                foreach (MonorailSupport p in s)
                {
                    if (!map.Definition.Contains(new float2(p.X, p.Z)))
                    {
                        return Translations.Mark("Outside the map.");
                    }
                }

                for (int i = layout.Shared > 0 ? 1 : 0; i < s.Count - (layout.EndShared > 0 ? 1 : 0); i++)
                {
                    MonorailSupport p = s[i];
                    if (!p.Station)
                    {
                        continue;
                    }

                    string refusal = Core.Terrain.Layers.ProtectedAreas.BuildingRefusal(map, new float2(p.X, p.Z), Core.Terrain.Layers.ProtectedBuilding.Transport, editor);
                    if (refusal != null)
                    {
                        return refusal;
                    }

                    if (map.IsWater(new float2(p.X, p.Z)))
                    {
                        return Translations.Mark("A station cannot stand in water.");
                    }
                }
            }

            // Other monorails' beams and stations: not what it shares with the lines it starts or ends on, nor where it leaves or joins their beams.
            int own = layout.Shared + 1;
            foreach ((Entity e, MonorailLine other) in Lines(em))
            {
                MonorailType otherType = MonorailCatalog.Type(other.TypeId);
                if (otherType == null)
                {
                    continue;
                }

                List<MonorailSupport> o = Supports(em, e);
                bool[] theirsBelow = SpansInTunnel(em, e, o);
                float clearance = (type.BeamGaugeM + otherType.BeamGaugeM) * 0.5f + 2f;
                int from = own;
                if (layout.Shared > 0 && other.Number == layout.Host)
                {
                    while (from < s.Count && MonorailJunctions.Nearest(o, other.Shared, s[from].X, s[from].Z, out float _, out float off) && off < clearance) from++;
                    from++;
                }

                int to = s.Count - 1 - layout.EndShared;
                if (layout.EndShared > 0 && other.Number == layout.EndHost)
                {
                    while (to > from && MonorailJunctions.Nearest(o, other.Shared, s[to].X, s[to].Z, out float _, out float off) && off < clearance) to--;
                    to--;
                }

                for (int i = from; i <= to; i++)
                {
                    if (below[i]) continue;   // the tunnels are checked against each other below ground
                    for (int j = other.Shared + 1; j < o.Count; j++)
                    {
                        if (theirsBelow[j]) continue;
                        if (SegmentsMeet(new float2(s[i - 1].X, s[i - 1].Z), new float2(s[i].X, s[i].Z), new float2(o[j - 1].X, o[j - 1].Z), new float2(o[j].X, o[j].Z), clearance))
                        {
                            return Translations.Mark("Another monorail is in the way.");
                        }
                    }
                }
            }

            // Roads and bridges (#1765): over or under them with room to spare; its piers may stand in a street. What it shares with another line stands already.
            List<MonorailSupport> beams = layout.Shared > 0 || layout.EndShared > 0 ? s.GetRange(layout.Shared, layout.OwnLast + 1 - layout.Shared) : s;
            if ((Roads.OtherLines.RoadRefusal(em, Roads.OtherLines.Of(type, beams, layout.Tunnels, layout.Bridges)) ?? Roads.OtherLines.RoadRefusal(em, Roads.OtherLines.StationsOf(type, s, layout.Shared > 0 ? layout.Shared + 1 : 0, layout.EndShared > 0 ? layout.OwnLast - 1 : layout.OwnLast))) is string road) return road;

            if (LineBridges.LineRefusal(em, Roads.OtherLines.Of(type, beams, layout.Tunnels, layout.Bridges)) is string line) return line;
            if (layout.Bridges != null)
            {
                BridgePath deck = LineBridges.Lower(LineBridges.PathOf(s), MonorailBridges.BeamDepth);
                if (LineBridges.PierRefusal(em, deck, layout.Bridges) is string pier) return pier;
                if (LineBridges.HeightRefusal(deck, layout.Bridges) is string limit) return limit;
            }

            // Buildings under the beam, the stations or the piers (only those near the line are looked at).
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<Building>());
            using NativeArray<Building> all = query.ToComponentDataArray<Building>(Allocator.Temp);
            var near = new List<Rect2>();
            float reach = math.max(type.StationLength, type.StationWidth) + (type.Suspended ? 2f * type.LoopRadiusM : 0f);
            foreach (Building b in all)
            {
                float radius = math.length(b.Plot.HalfSize) + reach;
                for (int i = 1; i < s.Count; i++)
                {
                    if (FunicularLines.DistanceToSegment(b.Plot.Centre, new float2(s[i - 1].X, s[i - 1].Z), new float2(s[i].X, s[i].Z)) <= radius)
                    {
                        near.Add(b.Plot);
                        break;
                    }
                }
            }

            bool Hits(in Rect2 footprint)
            {
                foreach (Rect2 r in near)
                {
                    if (Rect2.Overlap(footprint, r))
                    {
                        return true;
                    }
                }

                return false;
            }

            for (int i = layout.Shared; i <= layout.OwnLast; i++)
            {
                if (s[i].Station && Hits(GroundFootprint(type, s, i)))
                {
                    return Translations.Mark("Buildings are in the way of a station.");
                }

                if (s[i].Pier && !s[i].Station && Hits(new Rect2(new float2(s[i].X, s[i].Z), new float2(0f, 1f), new float2(PierFootprint, PierFootprint) * 0.5f)))
                {
                    return Translations.Mark("A pier would stand on a building.");
                }

                if (i > layout.Shared && !below[i] && Hits(SpanFootprint(type, s[i - 1], s[i])))
                {
                    return Translations.Mark("Buildings are in the way of the beam.");
                }
            }

            // A suspended line's turning loops stand beyond its end stations (#1145).
            foreach (MonorailSwitch w in layout.Switches(type))
            {
                if (w.Kind == MonorailSwitchKind.Loop
                    && Hits(new Rect2(new float2(w.X, w.Z), new float2(math.sin(w.Yaw), math.cos(w.Yaw)), new float2(type.LoopRadiusM + 1f, type.LoopRadiusM + 1f))))
                {
                    return Translations.Mark("Buildings are in the way of the turning loop.");
                }
            }

            foreach (int host in new[] { layout.Shared > 0 ? layout.Host : 0, layout.EndShared > 0 ? layout.EndHost : 0 })
            {
                // Its trains share the junctions with the other lines': there must be room for one more round its cycle.
                double cycle = layout.CycleSeconds(type);
                if (host != 0 && MonorailJunctions.JunctionTrainsPerHour(type) - FamilyTrainsPerHour(em, host, true) < MonorailJunctions.TrainsPerHour(cycle, 1) - 1e-6)
                {
                    return Translations.Mark("The shared beams have no room for another line's trains: run fewer trains on the other line first.");
                }
            }

            return HeightRefusal(em, type, layout.Shared > 0 || layout.EndShared > 0 ? s.GetRange(layout.Shared, layout.OwnLast + 1 - layout.Shared) : s);
        }

        /// <summary>For each support, whether the span from the one before lies wholly in a tunnel.</summary>
        static bool[] SpansInTunnel(List<MonorailSupport> s, LineTunnelPlan plan)
        {
            var below = new bool[s.Count];
            float at = 0f;
            for (int i = 1; i < s.Count && plan != null; i++)
            {
                float next = at + math.distance(new float2(s[i - 1].X, s[i - 1].Z), new float2(s[i].X, s[i].Z));
                below[i] = plan.Buried(at) && plan.Buried((at + next) * 0.5f) && plan.Buried(next);
                at = next;
            }

            return below;
        }

        static bool[] SpansInTunnel(EntityManager em, Entity e, List<MonorailSupport> s)
        {
            var below = new bool[s.Count];
            if (!LineTunnels.Has(em, e)) return below;
            List<(float from, float to)> buried = LineTunnels.BuriedParts(em, e);
            float at = 0f;
            for (int i = 1; i < s.Count; i++)
            {
                float next = at + math.distance(new float2(s[i - 1].X, s[i - 1].Z), new float2(s[i].X, s[i].Z));
                below[i] = LineTunnels.Within(buried, at) && LineTunnels.Within(buried, (at + next) * 0.5f) && LineTunnels.Within(buried, next);
                at = next;
            }

            return below;
        }

        /// <summary>Its tunnels are dug: the trains start.</summary>
        internal static void TunnelOpened(EntityManager em, Entity e)
        {
            if (em.HasComponent<MonorailLine>(e)) Bump(em);
        }

        /// <summary>
        /// The top of a train over the running surface, metres: a straddling
        /// car's roof over the beam's top, or for a suspended line the beam
        /// its cars hang from over the rail inside it.
        /// </summary>
        public const float StraddleTrainTop = 4f, SuspendedBeamTop = 1.5f;

        /// <summary>
        /// A station model's platforms over its origin and where they meet the
        /// cars' floors (as <c>MonorailView</c> stands the model), metres, and
        /// how tall a station is with no model.
        /// </summary>
        const float StationModelFloor = 7.5f, StraddleCarFloor = 0.75f, SuspendedCarFloor = 4.5f, StandInStationHeight = 14f;

        /// <summary>World Y of a station's platforms, where the cars' floors are.</summary>
        public static float StationPlatform(MonorailType type, in MonorailSupport s) => s.Y + (type.Suspended ? -SuspendedCarFloor : StraddleCarFloor);

        /// <summary>World Y of the top of a station, its model as the view stands it.</summary>
        public static float StationTop(MonorailType type, in MonorailSupport s) =>
            StationPlatform(type, s) - StationModelFloor + OpenSquare.Simulation.Roads.OverheadStructures.ModelHeight(type.StationAsset, StandInStationHeight);

        /// <summary>
        /// Why a line laid out so may not be built under the height limits
        /// (issue #573), with the wording the service tool gives a building, or
        /// null: each station as a building on its footprint, to its model's
        /// top as the view stands it, and the beam with its trains along the
        /// whole line (every pier is under the beam it carries, so its top is checked with it).
        /// </summary>
        public static string HeightRefusal(EntityManager em, MonorailType type, IReadOnlyList<MonorailSupport> s)
        {
            if (!MapSession.HasMap || MapSession.Current.HeightLimits.IsEmpty || type == null || s == null) return null;
            var beam = new List<(float x, float z, float top)>(s.Count);
            for (int i = 0; i < s.Count; i++)
            {
                beam.Add((s[i].X, s[i].Z, s[i].Y + (type.Suspended ? SuspendedBeamTop : StraddleTrainTop)));
                if (!s[i].Station || IsBelow(s[i]))
                {
                    continue;
                }

                float top = StationTop(type, s[i]);
                float ground = MapSession.GroundHeight(s[i].X, s[i].Z);
                if (OpenSquare.Simulation.Roads.OverheadStructures.HeightLimitRefusal(MapSession.Current, StationFootprint(type, s, i), ground, math.max(0f, top - ground)) is string station)
                {
                    return station;
                }
            }

            return OpenSquare.Simulation.Roads.OverheadStructures.LineHeightRefusal(beam, type.BeamGaugeM * 0.5f + 1.5f);
        }

        /// <summary>
        /// Builds a monorail line through points (in order; <paramref name="stations"/>
        /// says which are stations, the rest are bends) with a number of trains
        /// (0 for the default for its length); returns it, or Entity.Null with the
        /// reason. <paramref name="costCents"/> is what it cost (0 in the scenario editor).
        /// </summary>
        public static Entity AddLine(EntityManager em, string typeId, IReadOnlyList<float3> points, IReadOnlyList<bool> stations, int trains, bool editor, out string reason, out long costCents) =>
            AddLine(em, typeId, points, stations, null, trains, editor, out reason, out costCents);

        /// <summary>Builds a line that may go into the ground (#1679); its trains run once its tunnels are dug.</summary>
        public static Entity AddLine(EntityManager em, string typeId, IReadOnlyList<float3> points, IReadOnlyList<bool> stations, IReadOnlyList<float> depths, int trains, bool editor,
            out string reason, out long costCents, IReadOnlyList<float> stationDepths = null, LineTunnelWish wish = default, BridgeAsk bridges = default)
        {
            costCents = 0;
            MonorailType type = MonorailCatalog.Type(typeId);
            reason = Check(em, type, points, stations, depths, editor, out MonorailLayout layout, stationDepths, wish, bridges);
            if (reason != null)
            {
                return Entity.Null;
            }

            Entity networkEntity = GetOrCreateNetwork(em);
            MonorailNetwork network = em.GetComponentData<MonorailNetwork>(networkEntity);
            int number = math.max(1, network.NextNumber);
            network.NextNumber = number + 1;
            em.SetComponentData(networkEntity, network);

            int count = TrainsFor(em, type, layout, trains);
            costCents = editor ? 0 : layout.BuildCents(type, count);
            Entity e = em.CreateEntity(typeof(MonorailLine));
            PersistentIds.Assign(em, e);
            em.SetComponentData(e, new MonorailLine
            {
                Number = number, Type = new FixedString32Bytes(type.Id), Trains = count, CostCents = costCents,
                Host = layout.Shared > 0 ? layout.Host : 0, Shared = layout.Shared, Join = layout.JoinFlags,
                EndHost = layout.EndShared > 0 ? layout.EndHost : 0, EndShared = layout.EndShared, EndJoin = layout.EndJoinFlags,
            });
            DynamicBuffer<MonorailBeamPoint> beam = em.AddBuffer<MonorailBeamPoint>(e);
            foreach (MonorailSupport s in layout.Supports)
            {
                beam.Add(new MonorailBeamPoint { Position = new float3(s.X, s.Y, s.Z), Station = s.Station, Pier = s.Pier });
            }

            LineBridges.Build(em, e, layout.Bridges, editor);
            if (layout.Tunnels != null)
            {
                LineTunnels.Build(em, e, layout.Tunnels, editor);
                LineCuttings.Dig(em, e, MonorailTunnels.Route(layout.Supports, 5f), layout.Tunnels, MonorailTunnels.CuttingUnder(type), CuttingHalfWidth(type), editor);
            }

            Stations.MonorailStations.Make(em, e, legacy: false);   // #1400: its stations, with their platforms, and its calls
            MoverFares.SetDefault(em, e, TransitMode.Monorail); // #1554
            Bump(em);
            return e;
        }

        /// <summary>The trains a line of these sections runs when asked for <paramref name="trains"/> (0 or less: the default).</summary>
        public static int TrainsFor(MonorailType type, IReadOnlyList<float> sectionMetres, int trains) =>
            Monorails.ClampTrains(type, Monorails.CycleSeconds(type, sectionMetres), trains);

        /// <summary>As <see cref="TrainsFor(MonorailType, IReadOnlyList{float}, int)"/>, within what the junctions it shares with other lines leave it (issue #1145).</summary>
        public static int TrainsFor(EntityManager em, MonorailType type, MonorailLayout layout, int trains, int number = 0)
        {
            int count = Monorails.ClampTrains(type, layout.CycleSeconds(type), trains);
            int family = number != 0 ? number : layout.Shared > 0 ? layout.Host : layout.EndShared > 0 ? layout.EndHost : 0;
            if (family == 0)
            {
                return count;
            }

            // A new line shares with its host and the host's family; a built one with its family, if any.
            if (number != 0 && Family(em, number).Count == 0)
            {
                return count;
            }

            double others = FamilyTrainsPerHour(em, family, number == 0);
            return math.min(count, MonorailJunctions.MaxTrains(type, layout.CycleSeconds(type), others));
        }

        public static Entity FindLine(EntityManager em, int number)
        {
            foreach ((Entity e, MonorailLine line) in Lines(em))
            {
                if (line.Number == number)
                {
                    return e;
                }
            }

            return Entity.Null;
        }

        /// <summary>The line with a point of its beam within <paramref name="radius"/> of a point (the nearest), or 0.</summary>
        public static int LineNear(EntityManager em, float3 p, float radius)
        {
            int best = 0;
            float bestDistance = radius;
            foreach ((Entity e, MonorailLine line) in Lines(em))
            {
                // What a line shares with the ones it starts and ends on is theirs.
                List<MonorailSupport> s = OwnBeam(em, e, line);
                for (int i = line.Shared + 1; i < s.Count; i++)
                {
                    float d = FunicularLines.DistanceToSegment(p.xz, new float2(s[i - 1].X, s[i - 1].Z), new float2(s[i].X, s[i].Z));
                    if (d < bestDistance)
                    {
                        bestDistance = d;
                        best = line.Number;
                    }
                }
            }

            return best;
        }

        /// <summary>Takes a line down. Returns whether there was one.</summary>
        public static bool RemoveLine(EntityManager em, int number) => RemoveLine(em, number, out string _);

        /// <summary>Why line <paramref name="number"/> may not be taken down (another starts on its beams, issue #1145), or null.</summary>
        public static string RemoveRefusal(EntityManager em, int number)
        {
            foreach ((Entity _, MonorailLine l) in Lines(em))
            {
                if ((l.Shared > 0 && l.Host == number) || (l.EndShared > 0 && l.EndHost == number))
                {
                    return Translations.Mark("Another monorail runs on this one's beams: take that line down first.");
                }
            }

            return MonorailDepotEditor.RemoveRefusal(em, number);   // #1145
        }

        /// <summary>Takes a line down: false, with the reason when there is one, when it is not there or may not be.</summary>
        public static bool RemoveLine(EntityManager em, int number, out string reason)
        {
            reason = null;
            Entity e = FindLine(em, number);
            if (e == Entity.Null)
            {
                return false;
            }

            reason = RemoveRefusal(em, number);
            if (reason != null)
            {
                return false;
            }

            Stations.MonorailStations.LineRemoved(em, e);   // #1400: its stations and their platforms go with it
            bool tunnelled = LineTunnels.Has(em, e), bridged = LineBridges.Has(em, e);
            LineTunnels.Removing(em, e);
            em.DestroyEntity(e);
            if (tunnelled) LineTunnels.Touch();
            if (bridged) LineBridges.Touch();
            Bump(em);
            return true;
        }

        /// <summary>Sets a line's colour (0xRRGGBB; 0 for its number's).</summary>
        public static bool SetColour(EntityManager em, int number, int colour)
        {
            Entity e = FindLine(em, number);
            if (e == Entity.Null)
            {
                return false;
            }

            MonorailLine line = em.GetComponentData<MonorailLine>(e);
            line.Colour = colour & 0xFFFFFF;
            em.SetComponentData(e, line);
            Bump(em);
            return true;
        }

        /// <summary>
        /// Sets how many trains a line runs (kept between one and what the
        /// signalling allows). Returns the trains it now has, or 0 when there
        /// is no such line; <paramref name="bought"/> is how many new ones that
        /// took (trains taken off are kept nowhere: nothing comes back).
        /// </summary>
        public static int SetTrains(EntityManager em, int number, int trains, out int bought)
        {
            bought = 0;
            Entity e = FindLine(em, number);
            if (e == Entity.Null)
            {
                return 0;
            }

            MonorailLine line = em.GetComponentData<MonorailLine>(e);
            MonorailType type = MonorailCatalog.Type(line.TypeId);
            int count = math.max(1, TrainsFor(em, type, Built(em, e), math.max(1, trains), number));
            bought = math.max(0, count - line.Trains);
            line.Trains = count;
            em.SetComponentData(e, line);
            Bump(em);
            return count;
        }

        /// <summary>What the city pays a month to keep every monorail (the beam and the stations, and the depots, #1145), cents.</summary>
        public static long MonthlyUpkeepCents(EntityManager em)
        {
            long total = 0;
            foreach ((Entity e, MonorailLine line) in Lines(em))
            {
                MonorailType type = MonorailCatalog.Type(line.TypeId);
                if (type == null)
                {
                    continue;
                }

                if (LineTunnels.Has(em, e) && !LineTunnels.UnderConstruction(em, e))
                {
                    double cycle = Built(em, e).CycleSeconds(type);
                    double perDay = cycle > 0.0 ? 2.0 * line.Trains * (type.CloseMinute - type.OpenMinute) * 60.0 / cycle : 0.0;
                    total += LineTunnels.YearCents(em, e, perDay) / 12;
                }

                total += LineBridges.YearCents(em, e) / 12; // #1765
                total += (Built(em, e).UpkeepYearCents(type) + Monorails.TrainsYearCents(type, line.Trains)
                    + MoverFares.YearlyCents(em, e, TransitMode.Monorail, line.Trains, type.CarsPerTrain)) / 12; // validators on board (#1554)
            }

            return total + MonorailDepotEditor.UpkeepYearCents(em) / 12;
        }
    }
}
