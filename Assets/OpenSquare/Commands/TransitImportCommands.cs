using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Notifications;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Transport;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using NVector2 = System.Numerics.Vector2;

namespace OpenSquare.Commands
{
    /// <summary>
    /// Opens real lines on the map (issue #186): lines read from the map's GTFS
    /// feeds or OpenStreetMap routes (<see cref="RealLines.LoadFolder"/>) are
    /// fitted to the streets and tracks already built (<see cref="RealLines.Plan"/>):
    /// each stop goes beside the nearest road (a tram stop beside tram track,
    /// a station beside railway track), reusing a stop or station already
    /// there; each line runs from the nearest depot of its kind with room for
    /// it, or from a new one placed near its first or last stop; then it gets
    /// its shape, the first vehicle of its mode, its colour and its headways.
    /// A depot its vehicles do not get to the line from is passed over for the
    /// next (two tram networks on one map, #1272), and a line cut somewhere (track
    /// that leaves the map and comes back, a street not joined) runs on its longest
    /// part (<see cref="RealLineFit"/>). A line that cannot run (stops or a depot
    /// that will not go anywhere, no path between its stops) is left out, with its
    /// reason counted.
    ///
    /// Like the streets it runs on, it is the existing city: placed as the
    /// scenario editor places, at no cost and without a vote. The lines and
    /// stops are ordinary ones, saved as any others; a line keeps the game's
    /// number, not its real one.
    /// </summary>
    public sealed class ImportTransitLinesCommand : ISimCommand, IValidatedCommand
    {
        /// <summary>Most lines one command opens, and most stops a line has (issue #1070): far past any real city's.</summary>
        public const int MaxLines = 10_000, MaxStopsPerLine = 2_000;

        /// <summary>
        /// The limits its constructor keeps to, checked again for a peer's copy,
        /// which none made (issues #500, #1070): the lines there, none missing,
        /// and no more lines or stops than a real city has.
        /// </summary>
        public string Validate()
        {
            string problem = CommandLimits.Count("Lines", Lines, MaxLines, nullable: false);
            if (problem != null) return problem;
            foreach (RealLine line in Lines)
            {
                if (line == null) return "Lines holds a missing line";
                problem = CommandLimits.Count("Stops", line.Stops, MaxStopsPerLine, nullable: false)
                          ?? CommandLimits.Range("PeakMinutes", line.PeakMinutes, 0, 24 * 60)
                          ?? CommandLimits.Range("OffPeakMinutes", line.OffPeakMinutes, 0, 24 * 60);
                if (problem != null) return problem;
                foreach (RealStop stop in line.Stops)
                {
                    if (stop == null) return "Stops holds a missing stop";
                }

                problem = CommandLimits.Count("Back", line.Back, MaxStopsPerLine, nullable: false);
                if (problem != null) return problem;
                foreach (RealStop stop in line.Back)
                {
                    if (stop == null) return "Back holds a missing stop";
                }
            }

            return null;
        }

        public readonly IReadOnlyList<RealLine> Lines;

        /// <summary>Lines opened and refused (those with no track or street near their stops too, #1327); stops and depots placed; what planning left out.</summary>
        public int Opened { get; private set; }
        public int Refused { get; private set; }

        /// <summary>Of those opened, the lines that run only a part of their stops on the map: something cuts them (#1272).</summary>
        public int Shortened { get; private set; }
        public int StopsPlaced { get; private set; }
        public int DepotsPlaced { get; private set; }
        public RealLinePlan Plan { get; private set; }

        /// <summary>Why lines were refused, each reason once, untranslated (marked).</summary>
        public readonly List<string> Reasons = new List<string>();

        /// <summary>Every line that runs on the map and could not be opened, with why (#1327): for the notices. Not lines really outside the map.</summary>
        [Net.NotSent] public List<LeftOutLine> LeftOut { get; private set; } = new List<LeftOutLine>();

        /// <summary>Posts what it did as a notification (asked for from the console; the city import posts its own).</summary>
        public bool Notify;

        /// <summary>How far a stop may be from a road (a station from railway track) to be placed, metres.</summary>
        public const float RoadReach = 60f, TrackReach = 150f;

        public ImportTransitLinesCommand(IReadOnlyList<RealLine> lines) => Lines = lines ?? new List<RealLine>();

        /// <summary>The real lines of a map's folder, projected onto it; empty when the map is not of a real place or has none.</summary>
        public static List<RealLine> LoadForMap(string folder, in MapDefinition map) =>
            string.IsNullOrEmpty(folder) || !map.IsGeographic ? new List<RealLine>() : RealLines.LoadFolder(folder, map.CentreLatitude, map.CentreLongitude);

        /// <summary>Queues the open map's real lines (the <c>transit import</c> console command). Returns the command, or null when the map has none.</summary>
        public static ImportTransitLinesCommand EnqueueFromMap()
        {
            if (!MapSession.HasMap) return null;
            List<RealLine> lines = LoadForMap(MapSession.Folder, MapSession.Current.Definition);
            if (lines.Count == 0) return null;
            var command = new ImportTransitLinesCommand(lines) { Notify = true };
            CommandQueue.EnqueueFromRules(command);
            return command;
        }

        public void Apply(EntityManager entityManager, ulong tick)
        {
            if (!MapSession.HasMap) return;
            // A mapped line's tunnel lies where it is mapped, under a landmark placed before it or not (#1684).
            using System.IDisposable mapped = Simulation.Underground.PlacedUnderground.AsMapped();
            float2 min = MapSession.Current.Definition.Min, max = MapSession.Current.Definition.Max;
            EntityManager em = entityManager;
            Plan = RealLines.PlanPlaces(Lines, new NVector2(min.x + 1f, min.y + 1f), new NVector2(max.x - 1f, max.y - 1f), (place, mode) => Snap(em, place, mode));
            LeftOut = new List<LeftOutLine>();
            foreach (LeftOutLine left in Plan.LeftOut) LeaveOut(left.Line, left.Reason);
            foreach (PlannedLine planned in Plan.Lines)
            {
                string reason = Open(em, planned);
                if (reason == null)
                {
                    Opened++;
                    continue;
                }

                LeaveOut(planned.Line, reason);
            }

            RemoveUnusedStops(em);

            if (Notify)
            {
                // TRANSLATORS: A text in the import transit lines command. {0} is the opened; {1} is the refused
                string body = Translations.T("{0} public transport lines opened, {1} could not run.", Opened, Refused);
                if (LeftOut.Count > 0) body += " " + RealLines.Describe(LeftOut);
                NotificationFeed.Post(RulesCommandUtil.CalendarMs(entityManager), NotificationArea.Planning, Importance.Notable,
                    Translations.T("Real public transport lines"), body, source: "import");
            }
        }

        /// <summary>The stops and stations this command placed, in order.</summary>
        [Net.NotSent] readonly List<Entity> m_Placed = new List<Entity>();

        /// <summary>
        /// Takes away the stops and stations this command placed that no line calls at (#1318): those of a line that was
        /// refused, and those outside the part a shortened one runs. Done once its lines are in, as a later
        /// line may call at an earlier one's. Stops that were there before stay, used or not.
        /// </summary>
        void RemoveUnusedStops(EntityManager em)
        {
            if (m_Placed.Count == 0) return;
            var used = new HashSet<Entity>();
            foreach ((Entity line, BusLine _) in TransportEditor.Lines(em))
            {
                foreach (BusLineStop stop in em.GetBuffer<BusLineStop>(line, isReadOnly: true)) used.Add(stop.Stop);
                if (!em.HasBuffer<BusLineReturnStop>(line)) continue;
                foreach (BusLineReturnStop stop in em.GetBuffer<BusLineReturnStop>(line, isReadOnly: true)) used.Add(stop.Stop); // #1321
            }

            foreach (Entity stop in m_Placed)
            {
                if (used.Contains(stop) || !em.Exists(stop)) continue;
                if (TransportEditor.Remove(em, stop) != null) StopsPlaced--;
            }

            m_Placed.Clear();
        }

        void LeaveOut(RealLine line, string reason)
        {
            Refused++;
            LeftOut.Add(new LeftOutLine(line, reason));
            if (!Reasons.Contains(reason)) Reasons.Add(reason);
            // Each line's own reason in the log (issue #1112: the audit saw only how many could not run).
            UnityEngine.Debug.Log($"OpenSquare: real {line.Mode} line {RealLines.NameOf(line)} could not run: {reason}"); // i18n-ignore: log line
        }

        static bool Rail(TransitMode mode) => TrainRoutes.KindOf(mode) != null;

        static float3 At(NVector2 p) => new float3(p.X, 0f, p.Y);

        /// <summary>
        /// Where a stop of a mode can go for a real stop: a few metres from
        /// the nearest road (with tram track, for trams) or railway, on the
        /// stop's side of it, so the stop tool puts it beside it; null when there
        /// is none near. The side is its platform's, or its own, or (a stop
        /// position on the centre line, which has none) the kerb its line runs
        /// beside in the map's traffic (#1288, <see cref="RealStopSides"/>).
        /// A bus's stop on a street with tram track goes on the pavement, never
        /// where the stop tool would put a tram's island (#1271); so does a tram's
        /// stop on the centre line, unless its tracks have a platform's width
        /// between them.
        /// </summary>
        static NVector2? Snap(EntityManager em, in RealStopPlace stop, TransitMode mode)
        {
            bool rail = Rail(mode), tram = TransitSystems.Of(mode).StreetTrack;
            float3 point = At(stop.Position);
            float t;
            Entity segment = rail
                ? RoadNetworkEditor.FindSegment(em, point, TrackReach, out t, TrackNetwork.Rail)
                : RoadNetworkEditor.FindSegment(em, point, RoadReach, out t);
            // A tram's stop goes to tram track, also where a street without any runs nearer to it (#1327: track beside a road).
            if (tram && (segment == Entity.Null || !TransportEditor.HasTramTrack(em, segment))) segment = NearestTramTrack(em, point, RoadReach, out t);
            if (segment == Entity.Null) return null;
            if (!rail && TransportEditor.IsRailway(em, segment)) return null;
            if (tram && !TransportEditor.HasTramTrack(em, segment)) return null;
            Bezier3 curve = em.GetComponentData<RoadSegment>(segment).Curve;
            float2 on = curve.Position(t).xz;
            float2 along = math.normalizesafe(curve.Direction(t).xz, new float2(1f, 0f));
            var centre = new NVector2(on.x, on.y);
            var way = new NVector2(along.x, along.y);
            int side = RealStopSides.Side(centre, way, stop, GameSetup.Current.TrafficSides.Road == TrafficSide.Right, rail ? 0 : OneWay(em, segment, tram));
            bool known = RealStopSides.KnowsHowFar(centre, way, stop, out float metres);
            float pavement = SegmentCrossSection.HalfWidth(em, segment) + TransportEditor.StopSetback;
            float reach;
            if (rail) reach = math.clamp(metres, 1f, 20f);
            else if (tram) reach = known ? math.clamp(metres, 1f, pavement) : TransportEditor.PlatformBetweenTracks(em, segment) ? 1f : pavement;
            else reach = TransportEditor.HasTramTrack(em, segment) ? pavement : math.clamp(metres, 1f, 8f);
            float2 xz = on + new float2(along.y, -along.x) * (side * reach);
            return new NVector2(xz.x, xz.y);
        }

        /// <summary>The nearest segment with tram track, its own or in a street, within <paramref name="radius"/> metres; of two as near, the one that starts further west, then south.</summary>
        static Entity NearestTramTrack(EntityManager em, float3 p, float radius, out float t)
        {
            t = 0f;
            Entity best = Entity.Null;
            float bestDistance = radius;
            float2 bestStart = default;
            using EntityQuery query = em.CreateEntityQuery(typeof(RoadSegment));
            using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
            foreach (Entity e in entities)
            {
                Bezier3 curve = em.GetComponentData<RoadSegment>(e).Curve;
                float4 bounds = curve.BoundsXZ();
                if (p.x < bounds.x - radius || p.x > bounds.z + radius || p.z < bounds.y - radius || p.z > bounds.w + radius) continue;
                float at = curve.ClosestT(p);
                float d = math.distance(curve.Position(at).xz, p.xz);
                float2 start = curve.A.xz;
                bool nearer = best == Entity.Null ? d <= radius
                    : d < bestDistance || (d == bestDistance && (start.x < bestStart.x || (start.x == bestStart.x && start.y < bestStart.y)));
                if (!nearer || !TransportEditor.HasTramTrack(em, e)) continue;
                best = e;
                bestDistance = d;
                bestStart = start;
                t = at;
            }

            return best;
        }

        /// <summary>The way along a street its trams (or its buses) may run: +1 or -1 when only one, 0 for both.</summary>
        static int OneWay(EntityManager em, Entity segment, bool tram)
        {
            bool forward = false, backward = false;
            foreach (LaneSpec lane in SegmentCrossSection.Read(em, segment).Lanes)
            {
                if (tram ? lane.Type != LaneType.LightRail : lane.Type != LaneType.Driving && lane.Type != LaneType.Bus) continue;
                forward |= lane.Direction != LaneDirection.Backward;
                backward |= lane.Direction != LaneDirection.Forward;
            }

            return forward == backward ? 0 : forward ? 1 : -1;
        }

        /// <summary>The kind of depot an imported road or street-track line gets: the first of its system's <c>depots</c> (#434), else a bus depot.</summary>
        static TransportFacilityKind DepotKindOf(TransitMode mode)
        {
            string[] depots = TransitSystems.Of(mode).Depots;
            return depots != null && depots.Length > 0 && TransitSystem.TryDepotKind(depots[0], out TransportFacilityKind kind) ? kind : TransportFacilityKind.BusDepot;
        }

        string Open(EntityManager em, PlannedLine planned)
        {
            TransitMode mode = planned.Line.Mode;
            bool rail = Rail(mode);
            var stops = new List<float3>();
            foreach (NVector2 p in planned.Stops)
            {
                Entity stop = StopAt(em, p, mode, planned.Back);
                if (stop == Entity.Null) continue;
                float3 at = em.GetComponentData<TransportFacility>(stop).Position;
                if (stops.Count == 0 || math.distance(stops[stops.Count - 1], at) > 0.5f) stops.Add(at);
            }

            if (stops.Count < 2) return Translations.Mark("Its stops could not be placed.");

            // Its stops for the way back stand before its depot is built, which would else take the room of one (#1321);
            // those it does not call at in the end are taken away again (RemoveUnusedStops).
            if (planned.Back.Count >= 2 && !rail && !TransitSystems.Of(mode).CoachStops)
            {
                foreach (NVector2 p in planned.Back) StopAt(em, p, mode, planned.Stops);
            }

            // The whole line, else the longest part of it nothing cuts (#1272), from the first depot that gets to it.
            TransportFacilityKind depotKind = rail ? TransportFacilityKind.RailDepot : DepotKindOf(mode);
            Entity line = Entity.Null;
            string why = null;
            if (!RealLineFit.Open(stops.Count, (at, n) =>
                {
                    line = OpenPart(em, depotKind, stops.GetRange(at, n), planned.Vehicles, mode, out string reason, out LineCut cut);
                    why ??= reason; // the whole line's reason is the one worth giving
                    return cut;
                }, out int first, out int count))
            {
                return why ?? Translations.Mark("The line could not open.");
            }

            if (count < stops.Count)
            {
                Shortened++;
                UnityEngine.Debug.Log($"OpenSquare: real {mode} line {planned.Line.Label ?? planned.Line.Name ?? planned.Line.Id} runs from stop {first + 1} to {first + count} of its {stops.Count} on the map: {why}"); // i18n-ignore: log line
            }

            int number = em.GetComponentData<BusLine>(line).Number;
            RealLine real = planned.Line;

            // Each setting on its own: one the line cannot take (a vehicle not made yet, a two-way line with a
            // stop it cannot turn at) leaves the others.
            // A part of a round trip is no round: it keeps the shape it opened with.
            if (real.Shape != (LineShape)em.GetComponentData<BusLine>(line).Shape && (count == stops.Count || real.Shape != LineShape.Loop))
            {
                TransportEditor.SetLineService(em, number, real.Shape, null, null, null, null, null);
            }

            TransitVehicleType current = TransitVehicleCatalog.Type(em.GetComponentData<BusLine>(line).VehicleType.ToString());
            if (current == null || current.Mode != mode)
            {
                TransitVehicleType wanted = TransitVehicleCatalog.DefaultFor(mode);
                if (wanted != null) TransportEditor.SetLineService(em, number, null, wanted.Id, null, null, null, null);
            }

            int peak = real.PeakMinutes > 0 ? real.PeakMinutes : real.OffPeakMinutes;
            int offPeak = real.OffPeakMinutes > 0 ? real.OffPeakMinutes : real.PeakMinutes;
            int? colour = real.Colour > 0 ? real.Colour : (int?)null;
            if (peak > 0 || colour != null)
            {
                TransportEditor.SetLineService(em, number, null, null, null, peak > 0 ? peak : (int?)null, offPeak > 0 ? offPeak : (int?)null, colour);
            }

            GiveWayBack(em, number, planned, stops, first, count); // last: the settings above may drop it
            return null;
        }

        /// <summary>
        /// Gives an opened line its own stops for the way back (#1321), those beside the part of it that runs, placed where there
        /// are none yet. A line that cannot take them finds the stops across the street by itself, as a player's does.
        /// </summary>
        void GiveWayBack(EntityManager em, int number, PlannedLine planned, List<float3> stops, int first, int count)
        {
            Entity e = TransportEditor.FindLine(em, number);
            if (planned.Back.Count < 2 || e == Entity.Null) return;
            BusLine line = em.GetComponentData<BusLine>(e);
            if (line.Shape != (byte)LineShape.TwoWay || line.LeavesMap || Rail(line.Mode) || TransitSystems.Of(line.Mode).CoachStops) return;
            var called = new List<NVector2>(stops.Count);
            foreach (float3 s in stops) called.Add(new NVector2(s.x, s.z));
            var back = new List<float3>();
            foreach (NVector2 p in RealLines.BackOfPart(planned.Back, called, first, count))
            {
                Entity stop = StopAt(em, p, line.Mode, planned.Stops);
                if (stop != Entity.Null) back.Add(em.GetComponentData<TransportFacility>(stop).Position);
            }

            string why = back.Count < 2 ? "fewer than two of its stops could be placed" : TransportEditor.SetLineReturnStops(em, number, back, 1f);
            if (why != null) UnityEngine.Debug.Log($"OpenSquare: real {line.Mode} line {RealLines.NameOf(planned.Line)} finds its own stops for the way back: {why}"); // i18n-ignore: log line
        }

        /// <summary>
        /// The stop or station a line of a mode calls at for a planned point: one there already within the share radius, else a new one;
        /// Entity.Null when none can stand there. Never one nearer a stop of the line's <paramref name="otherWay"/> (#1321),
        /// but for a platform between the tracks, which serves both ways.
        /// </summary>
        Entity StopAt(EntityManager em, NVector2 p, TransitMode mode, IReadOnlyList<NVector2> otherWay)
        {
            bool rail = Rail(mode), tram = TransitSystems.Of(mode).StreetTrack;
            TransportFacilityKind stopKind = rail ? TransportFacilityKind.RailStation : TransportFacilityKind.BusStop;
            float share = RealLines.ShareRadius(mode);
            TransitVehicleType firstTrain = rail ? TransitVehicleCatalog.DefaultFor(mode) : null;
            bool apart = otherWay.Count > 0;
            if (apart && tram)
            {
                Entity track = NearestTramTrack(em, At(p), RoadReach, out _);
                apart = track == Entity.Null || !TransportEditor.PlatformBetweenTracks(em, track);
            }

            bool ThisWays(Entity e)
            {
                if (!apart) return true;
                float3 at = em.GetComponentData<TransportFacility>(e).Position;
                return !RealLines.IsOtherWays(p, new NVector2(at.x, at.z), otherWay);
            }

            // A station its trains do not fit is passed over (#209): a longer one goes beside it.
            Entity stop = TransportEditor.FindFacility(em, At(p), share, (e, t) => t.Kind == stopKind && (!rail || RailStations.Fits(t, firstTrain)) && (!tram || (TransportEditor.BesideTramTrack(em, e) && TransportEditor.TramsMayCall(em, e))) && ThisWays(e));
            if (stop != Entity.Null && !rail && !tram && !TransportEditor.BusesCallAt(em, stop))
            {
                // A tram's island or cape is no stop for buses (#1271): the nearest one they call at, else a new one on the pavement.
                stop = TransportEditor.FindFacility(em, At(p), share, (e, t) => t.Kind == stopKind && TransportEditor.BusesCallAt(em, e) && ThisWays(e));
            }

            if (stop != Entity.Null) return stop;
            stop = PlaceStop(em, p, rail, mode);
            if (stop == Entity.Null) return Entity.Null;
            if (!rail && (tram ? !TransportEditor.BesideTramTrack(em, stop) : !TransportEditor.BusesCallAt(em, stop)))
            {
                // The stop tool made it a tram's island (#1271: a crossing street's track was nearer than the pavement):
                // the bus line goes without this stop rather than not at all. So does a tram line whose stop faces another road.
                if (TransportEditor.Remove(em, stop) != null) StopsPlaced--;
                return Entity.Null;
            }

            m_Placed.Add(stop);
            return stop;
        }

        Entity PlaceStop(EntityManager em, NVector2 p, bool rail, TransitMode mode)
        {
            Entity placed;
            if (rail)
            {
                // A stop whose nearest track runs in a tunnel is an underground station with its stair heads, not a surface
                // station put on whatever lies above it (#996: a metro stop stood on the Marques de Pombal roundabout).
                Entity track = RoadNetworkEditor.FindSegment(em, At(p), TrackReach, out _, TrackNetwork.Rail);
                if (track != Entity.Null && em.GetComponentData<RoadSegment>(track).Vertical.Tunnels())
                {
                    TransportFacilityType below = UndergroundStationFor(mode);
                    if (below == null) return Entity.Null;
                    placed = TransportEditor.Place(em, below, At(p), 0f, 0, true, out _, out _);
                    if (placed != Entity.Null)
                    {
                        StopsPlaced++;
                        Simulation.Stations.LegacyStations.Adopt(em, placed, TransitVehicleCatalog.DefaultFor(mode)?.LengthMetres ?? 0f); // an exempt platform of the line's train length (E4, #1396)
                    }

                    return placed;
                }

                TransportFacilityType type = RailStations.ForMode(mode); // long enough for the line's trains (#209)
                if (type == null || !TransportEditor.BesideNearestRoad(em, type, At(p), TrackReach, out float3 position, out float yaw)) return Entity.Null;
                placed = TransportEditor.Place(em, type, position, yaw, 0, true, out _, out _);
                // An exempt platform of the line's train length beside the node (E4, #1396); the real outline of OpenStreetMap's
                // platform (#1320) is not drawn: the platform lies where the old station's sections lie, beside the nearest track.
                if (placed != Entity.Null) Simulation.Stations.LegacyStations.Adopt(em, placed, TransitVehicleCatalog.DefaultFor(mode)?.LengthMetres ?? 0f);
            }
            else
            {
                // Place snaps a stop beside the road itself. A real stop is there whether or not the map draws the way people
                // walk to it (#1272): a bus station's service road, or a country road, has no pavement in OpenStreetMap's data.
                // A tram's goes to its track, also where a road runs right along it and the stop stands on that road's side (#1327).
                placed = TransportEditor.Place(em, TransportCatalog.Type("bus.stop"), At(p), 0f, 0, true, out _, out _, waived: StopRefusal.NoPedestrians, tramTrack: TransitSystems.Of(mode).StreetTrack);
            }

            if (placed != Entity.Null) StopsPlaced++;
            return placed;
        }

        /// <summary>The underground station (the catalog's, in its order) a line's first train fits and may call at; null when there is none.</summary>
        static TransportFacilityType UndergroundStationFor(TransitMode mode)
        {
            TransitVehicleType first = TransitVehicleCatalog.DefaultFor(mode);
            foreach (TransportFacilityType t in TransportCatalog.Types)
            {
                if (t.Kind == TransportFacilityKind.RailStation && t.IsUndergroundStation && RailStations.Fits(t, first) && RailStations.CallsAt(t, mode)) return t;
            }

            return null;
        }

        /// <summary>Most places a new depot is tried in for one part of a line: checked for room, and built to see whether its vehicles get to the line.</summary>
        const int MostDepotPlaces = 400, MostDepotsBuilt = 4;

        /// <summary>A place this near one whose vehicles did not get to the line is on the same track or street: passed over, metres.</summary>
        const float SameWayMetres = 100f;

        /// <summary>
        /// Opens a line through <paramref name="stops"/> from a depot its vehicles get to them from (#1272): one there already
        /// (<see cref="RealLineFit.DepotOrder"/>), else a new one near its first or last stop, or with no room there beside any of its stops (#1323), with as many of its
        /// <paramref name="vehicles"/> as the depot has room for. Entity.Null with the reason and the leg that is cut.
        /// </summary>
        Entity OpenPart(EntityManager em, TransportFacilityKind depotKind, List<float3> stops, int vehicles, TransitMode mode, out string reason, out LineCut cut)
        {
            var ends = new[] { stops[0], stops[stops.Count - 1] };
            string first = null;
            LineCut firstCut = LineCut.NotItsWay;
            reason = null;

            Entity From(Entity depot, out bool another)
            {
                Entity opened = OpenFrom(em, depot, stops, vehicles, mode, out string refused, out LineCut at);
                another = at.AtDepot;
                // The reason worth giving is a cut on the way, else the first.
                if (opened == Entity.Null && (first == null || (at.BetweenStops && !firstCut.BetweenStops)))
                {
                    first = refused;
                    firstCut = at;
                }

                return opened;
            }

            var depots = new List<Entity>();
            var known = new List<(float metres, int freeBays)>();
            foreach ((Entity e, TransportFacility f) in TransportEditor.Facilities(em))
            {
                if (TransportCatalog.Type(f.Type.ToString())?.Kind != depotKind) continue;
                depots.Add(e);
                known.Add((math.min(math.distance(f.Position.xz, ends[0].xz), math.distance(f.Position.xz, ends[1].xz)), TransportEditor.FreeBays(em, e)));
            }

            cut = LineCut.Whole;
            Entity line;
            foreach (int i in RealLineFit.DepotOrder(known, vehicles))
            {
                // One with too few bays only when no new one can be built: below.
                if (known[i].freeBays < vehicles) break;
                line = From(depots[i], out _);
                if (line != Entity.Null) return line;
                if (firstCut.BetweenStops)
                {
                    reason = first;
                    cut = firstCut;
                    return Entity.Null; // no depot mends that
                }
            }

            // A new depot: the usual one, else a smaller one, beside the nearest track or street with room for it.
            bool room = false;
            int built = 0;
            var cutOff = new List<float3>();
            var tries = new List<(TransportFacilityType type, IReadOnlyList<float3> near)>();
            foreach (TransportFacilityType type in DepotTypes(depotKind)) tries.Add((type, ends));
            // With no room near its ends, beside any other part of it (#1323): a line cut by the map's edge often ends in dense streets.
            int nearEnds = tries.Count;
            if (stops.Count > 2) foreach (TransportFacilityType type in DepotTypes(depotKind)) tries.Add((type, stops));
            for (int k = 0; k < tries.Count && !(k >= nearEnds && room); k++)
            {
                (TransportFacilityType type, IReadOnlyList<float3> near) = tries[k];
                foreach ((float3 position, float yaw) in TransportEditor.DepotPlaces(em, type, near, MostDepotPlaces))
                {
                    if (built >= MostDepotsBuilt) break;
                    if (cutOff.Exists(p => math.distance(p.xz, position.xz) < SameWayMetres)) continue;
                    Entity depot = TransportEditor.Place(em, type, position, yaw, 0, true, out _, out _);
                    if (depot == Entity.Null) continue;
                    room = true;
                    built++;
                    line = From(depot, out bool another);
                    if (line != Entity.Null)
                    {
                        DepotsPlaced++;
                        return line;
                    }

                    TransportEditor.Remove(em, depot);
                    cutOff.Add(position);
                    if (!another)
                    {
                        reason = first;
                        cut = firstCut;
                        return Entity.Null;
                    }
                }
            }

            // No room for one: any depot with a bay left, fewer vehicles than the line wants.
            foreach (int i in RealLineFit.DepotOrder(known, vehicles))
            {
                if (known[i].freeBays >= vehicles) continue;
                line = From(depots[i], out _);
                if (line != Entity.Null) return line;
            }

            // No part of the line finds room where the whole did not: said once, not searched for again.
            reason = first ?? Translations.Mark("There was no room for its depot.");
            cut = room || firstCut.BetweenStops ? firstCut : LineCut.NotItsWay;
            return Entity.Null;
        }

        /// <summary>Opens a line from one depot, of its own kind (metro, intercity...), else of whatever its depot runs.</summary>
        static Entity OpenFrom(EntityManager em, Entity depot, List<float3> stops, int vehicles, TransitMode mode, out string reason, out LineCut cut)
        {
            float3 at = em.GetComponentData<TransportFacility>(depot).Position;
            int buses = math.clamp(vehicles, 1, math.max(1, TransportEditor.FreeBays(em, depot)));
            Entity line = TransportEditor.AddLine(em, at, stops, buses, 0.5f, true, out reason, out cut, mode);
            if (line != Entity.Null) return line;
            line = TransportEditor.AddLine(em, at, stops, buses, 0.5f, true, out string other, out LineCut otherCut);
            if (line == Entity.Null && cut.BetweenStops) return line;
            if (line == Entity.Null && reason != null && !otherCut.BetweenStops) return line;
            reason = other;
            cut = otherCut;
            return line;
        }

        /// <summary>
        /// The depots an imported line of a kind may get, the usual one first, then the smaller ones the catalogue has
        /// (a tram depot for four where a street has no room for twelve). Not underground ones, nor those split into yards.
        /// </summary>
        static List<TransportFacilityType> DepotTypes(TransportFacilityKind kind)
        {
            string id = kind switch
            {
                TransportFacilityKind.RailDepot => "rail.depot",
                TransportFacilityKind.TramDepot => "tram.depot",
                _ => "bus.depot",
            };
            var types = new List<TransportFacilityType>();
            TransportFacilityType usual = TransportCatalog.Type(id);
            foreach (TransportFacilityType type in TransportCatalog.Types)
            {
                if (type.Kind != kind || type == usual || type.BelowGround || type.Yards != null || type.LineBays <= 0) continue;
                if (usual == null || type.LineBays < usual.LineBays) types.Add(type);
            }

            types.Sort((a, b) => a.LineBays != b.LineBays ? b.LineBays.CompareTo(a.LineBays) : string.CompareOrdinal(a.Id, b.Id));
            if (usual != null) types.Insert(0, usual);
            return types;
        }
    }
}
