using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Air
{
    /// <summary>Where one ground vehicle is drawn: its model (&lt;package&gt;/&lt;asset&gt;), its place on the map and its heading, degrees clockwise from north.</summary>
    public readonly struct GsePose
    {
        public readonly string Model;
        public readonly float X, Z, YawDeg;

        public GsePose(string model, float x, float z, float yawDeg)
        {
            Model = model;
            X = x;
            Z = z;
            YawDeg = yawDeg;
        }

        public override string ToString() => $"{Model} ({X:0.#}, {Z:0.#}) {YawDeg:0}°";
    }

    /// <summary>
    /// The ground vehicles of one turn as the view draws them (issue #1417
    /// follow-up, decision AG1; docs/AVIATION.md "Ground handling"): each task's
    /// vehicles at their places round the aircraft (the right side is the service
    /// side: catering, loaders, fuel; the left the passengers': stairs, buses,
    /// cabin service), from the task's start to its end. An agent drives from its
    /// yard's gate over the apron roads at the rules' road speed, the last stretch
    /// to its place at the stand speed, and back after; a drawn-only one stands
    /// there for its task. Chocks and cones lie at the nose the whole turn, a tail
    /// stand under a turboprop's tail while its holds are worked. Worked out from
    /// the turn's task graph (<see cref="Turnaround.Plan"/>) and the minutes since
    /// the plane stopped: pure arithmetic, nothing saved.
    /// </summary>
    public static class GroundMovements
    {
        /// <summary>One vehicle's part in a turn: what, for which task, when it is at its place (minutes after on-block), where (map metres) and how it gets there.</summary>
        public sealed class Visit
        {
            public GseType Type;
            public string Model;
            public TurnTask Task;
            public double Arrive, Leave;

            /// <summary>Its place at the stand and its heading there.</summary>
            public float X, Z, YawDeg;

            /// <summary>The way from its yard's gate to its place (empty: it is only drawn there, or has no road).</summary>
            public readonly List<(float x, float z)> Route = new List<(float x, float z)>();

            /// <summary>The route's length, metres, and minutes to drive it.</summary>
            public float RouteM;

            public double DriveMin;

            /// <summary>A trailer behind it (a baggage train's carts or dollies), and how many.</summary>
            public GseType Trailer;

            public int Trailers;

            public override string ToString() => $"{Type} {Task} {Arrive:0.#}–{Leave:0.#}";
        }

        /// <summary>Where the plane's nose stops on a stand (the stop bar) and the way it points: as the layout places it (worked out the same way without one).</summary>
        public static (float x, float z, float headingDeg) StopOf(AirportLayout layout, AirportPart stand, AerodromeRules rules = null)
        {
            if (layout != null)
            {
                foreach (AirportStand s in layout.Stands)
                {
                    if (s.PartId == stand.Id && stand.Id != 0) return (s.StopX, s.StopZ, s.NoseDeg);
                }
            }

            AerodromeRules r = rules ?? AerodromeRules.Current;
            (float _, float depth) = AirportPartCatalog.StandSize(stand, r);
            bool legacy = stand.Has(AirportPart.LegacySize);
            float stop = depth * 0.5f - 8f - (legacy ? 0f : r.StagingStripM);
            double h = stand.HeadingDeg * Math.PI / 180;
            (float x, float z) = stand.At;
            return (x + (float)Math.Sin(h) * stop, z + (float)Math.Cos(h) * stop, stand.HeadingDeg);
        }

        /// <summary>The turn of <paramref name="d"/> at a stand of an airport of parts now, as its flights work it out (<see cref="Airport.ToAirfield"/>), with no other turn sharing the vehicles.</summary>
        public static Turnaround.Plan TurnOf(Airport airport, AirportPart stand, AircraftDesign d, AerodromeRules rules = null)
        {
            AirportLayout layout = airport?.Layout;
            if (layout?.Plan == null || stand == null || d == null) return new Turnaround.Plan();
            Turnaround.Setting s = AirportReview.SettingOf(layout.Plan, airport.Today);
            s.Stand = AirportTerminals.BoardsAs(layout.Plan, stand, airport.Today);   // by bus when its bridges reach no gate (#1416)
            s.Bridges = stand.Bridges;
            s.Fuel = AirportReview.FuelOf(layout.Plan, stand, airport.Today);
            s.Pools = layout.Ground?.PoolsFor(stand.Id);
            return Turnaround.Work(d, s, rules);
        }

        /// <summary>
        /// The visits of a turn at <paramref name="stand"/> (the aircraft
        /// <paramref name="d"/>, its task graph <paramref name="turn"/>), its agents
        /// routed from the stand's yard over the apron roads of the layout's ground service
        /// (no yard: drawn in place). Electric where the yard's share says, by
        /// a fixed draw on the stand and the vehicle's place, so a turn looks the same
        /// every time.
        /// </summary>
        public static List<Visit> Visits(AirportLayout layout, AirportPart stand, AircraftDesign d, Turnaround.Plan turn, AerodromeRules rules = null)
        {
            GroundService ground = layout?.Ground;
            var visits = new List<Visit>();
            if (stand == null || d == null || turn == null || turn.Steps.Count == 0) return visits;
            AerodromeRules r = rules ?? AerodromeRules.Current;
            (float sx, float sz, float heading) = StopOf(layout, stand, r);
            double h = heading * Math.PI / 180;
            float fx = (float)Math.Sin(h), fz = (float)Math.Cos(h), rx = fz, rz = -fx;
            float length = (float)Math.Max(8, d.LengthM), span = (float)Math.Max(8, d.SpanM);
            bool wide = d.Letter >= CodeLetter.D;
            bool contact = stand.Stand == StandKind.Contact || stand.Stand == StandKind.Mars;
            // How its passengers go: a contact stand whose bridges reach no gate boards by bus (#1416), the apron buses from its yard (AT5).
            StandKind boards = layout?.Plan != null ? AirportTerminals.BoardsAs(layout.Plan, stand, long.MinValue, r) : stand.Stand;
            bool bridged = contact && boards != StandKind.Remote;
            GroundYard yard = ground?.YardOf(stand.Id);
            int electricPct = yard?.Setting.ElectricPct ?? 0;
            int slot = 0;

            void Add(GseType type, TurnTask task, double from, double to, float right, float back, float yawFromHeading, GseType trailer = null, int trailers = 0)
            {
                if (type == null || to <= from) return;
                if (d.Freighter) type = GroundVehicles.ForFreighter(type);
                if (trailer != null && d.Freighter) trailer = GroundVehicles.ForFreighter(trailer);
                bool electric = type.HasElectric && Draw(stand.Id, slot++) < electricPct;
                var v = new Visit
                {
                    Type = type, Model = type.Model(electric), Task = task, Arrive = from, Leave = to,
                    X = sx + rx * right - fx * back, Z = sz + rz * right - fz * back,
                    YawDeg = AirportRunway.NormaliseDegrees(heading + yawFromHeading),
                    Trailer = trailer, Trailers = trailers,
                };
                if (type.Tier == GseTier.Agent && yard != null && yard.Reached && ground.Reached(stand.Id))
                {
                    v.Route.AddRange(ground.Roads.Route(yard.Gate, ground.AccessOf(stand.Id)));
                    v.Route.Add((v.X, v.Z));
                    float m = 0f;
                    for (int i = 1; i < v.Route.Count; i++) m += Dist(v.Route[i - 1], v.Route[i]);
                    v.RouteM = m;
                    double roadMs = Math.Max(1, r.HandlingRoadSpeedKmh) / 3.6, standMs = Math.Max(1, r.HandlingStandSpeedKmh) / 3.6;
                    float last = v.Route.Count >= 2 ? Dist(v.Route[v.Route.Count - 2], v.Route[v.Route.Count - 1]) : 0f;
                    v.DriveMin = ((m - last) / roadMs + last / standMs) / 60.0;
                }

                visits.Add(v);
            }

            TurnStep deplane = turn.Step(TurnTask.Deplane), board = turn.Step(TurnTask.Board), cater = turn.Step(TurnTask.Cater), clean = turn.Step(TurnTask.Clean);
            TurnStep unload = turn.Step(TurnTask.Unload), load = turn.Step(TurnTask.Load), fuel = turn.Step(TurnTask.Fuel), close = turn.Step(TurnTask.Close);
            double end = Math.Max(turn.Minutes - turn.DeIcingMinutes, close.End);

            // The passengers' side (left): stairs or buses at a stand without bridges.
            if (!bridged)
            {
                int doors = Math.Min(2, Math.Max(1, d.Doors));
                if (boards == StandKind.Remote)
                {
                    int buses = Math.Max(1, (int)Math.Ceiling(d.Seats * Turnaround.LoadFactorPct / 100.0 / 110));
                    for (int b = 0; b < Math.Min(buses, 3); b++)
                    {
                        Add(GroundVehicles.ApronBus, TurnTask.Deplane, 0, deplane.End, -16f, length * 0.25f + b * 16f, 0f);
                        Add(GroundVehicles.ApronBus, TurnTask.Board, board.Start, board.End, -16f, length * 0.25f + b * 16f, 0f);
                    }
                }

                Add(GroundVehicles.Stairs, TurnTask.Deplane, 0, board.End, -3f, length * 0.12f, -90f);
                if (doors > 1) Add(GroundVehicles.Stairs, TurnTask.Deplane, 0, board.End, -3f, length * 0.85f, -90f);
            }

            // The service side (right): catering, the holds' loaders and baggage trains, fuel.
            Add(GroundVehicles.Of(GroundPool.Catering, d.Letter), TurnTask.Cater, cater.Start, cater.End, 3.5f, length * 0.12f, 90f);
            if (wide || d.Doors > 1) Add(GroundVehicles.Of(GroundPool.Catering, d.Letter), TurnTask.Cater, cater.Start, cater.End, 3.5f, length * 0.85f, 90f);
            if (wide) Add(GroundVehicles.Of(GroundPool.Catering, d.Letter), TurnTask.Cater, cater.Start, cater.End, 3.5f, length * 0.45f, 90f);
            bool containers = d.Freighter || d.Seats > Turnaround.SmallSeats;
            GseType carts = wide ? GroundVehicles.UldDolly : GroundVehicles.BaggageCart;
            if (containers)
            {
                int holds = Math.Max(1, Math.Min(2, d.Holds));
                for (int k = 0; k < holds; k++)
                {
                    float back = length * (holds == 1 ? 0.5f : k == 0 ? 0.3f : 0.65f);
                    Add(GroundVehicles.HoldLoader, TurnTask.Unload, unload.Start, load.End, 3.5f, back, 90f);
                    Add(GroundVehicles.BaggageTractor, TurnTask.Unload, unload.Start, load.End, 14f, back - 4f, 180f, carts, GroundVehicles.TrailersPerTrain);
                }
            }

            Add(GroundVehicles.BeltLoader, TurnTask.Load, unload.Start, load.End, 3f, length * (containers ? 0.78f : 0.2f), 90f);
            if (!containers) Add(GroundVehicles.BaggageTractor, TurnTask.Load, unload.Start, load.End, 12f, length * 0.2f, 180f, carts, 2);
            if (fuel.End > fuel.Start)
            {
                GseType fueller = AirportFuelOf(ground, stand) == FuelSupply.Hydrant ? GroundVehicles.HydrantDispenser : GroundVehicles.FuelTruck;
                Add(fueller, TurnTask.Fuel, fuel.Start, fuel.End, span * 0.3f, length * 0.48f, 0f);
            }

            // Cabin service, drawn only (left side, clear of the stairs).
            Add(GroundVehicles.CleaningVan, TurnTask.Clean, clean.Start, clean.End, -8f, length * 0.4f, 0f);
            Add(GroundVehicles.LavTruck, TurnTask.Clean, clean.Start, clean.End, -4f, length * 0.92f, -90f);
            Add(GroundVehicles.WaterTruck, TurnTask.Clean, clean.Start, clean.End, -6f, length * 0.05f, -90f);

            // Power and air for the whole turn: a fixed unit under a bridge, a mobile one elsewhere (not for a turboprop on its hotel mode).
            if (bridged) Add(GroundVehicles.Pca, TurnTask.Deplane, 0, close.Start, -2f, length * 0.18f, 0f);
            else if (containers) Add(GroundVehicles.Gpu, TurnTask.Deplane, 0, close.Start, -3f, -1f, -90f);

            // The tug for the pushback from a nose-in stand.
            if (contact) Add(GroundVehicles.Of(GroundPool.Tug, d.Letter), TurnTask.Close, close.Start, end, 0f, -5f, 180f);

            // Chocks and cones the whole turn; a turboprop's tail stand while its holds are worked.
            Add(GroundVehicles.ChocksCones, TurnTask.Deplane, 0, close.End, 0f, 1.5f, 0f);
            if (!containers) Add(GroundVehicles.TailStand, TurnTask.Unload, unload.Start, load.End, 0f, length * 0.95f, 0f);

            // De-icing at the stand on a frost day without a pad: a truck at each wing.
            if (turn.DeIcingMinutes > 0)
            {
                Add(GroundVehicles.DeIcer, TurnTask.Close, end, turn.Minutes, span * 0.4f, length * 0.55f, 0f);
                Add(GroundVehicles.DeIcer, TurnTask.Close, end, turn.Minutes, -span * 0.4f, length * 0.55f, 0f);
            }

            return visits;
        }

        static FuelSupply AirportFuelOf(GroundService ground, AirportPart stand) =>
            ground?.Plan == null ? FuelSupply.Outside : AirportReview.FuelOf(ground.Plan, stand, long.MinValue);

        /// <summary>
        /// Where the vehicles of <paramref name="visits"/> are <paramref name="minute"/>
        /// minutes after the plane stopped, into <paramref name="into"/>: on the way
        /// out (along its route), at its place, on the way back; nothing before it
        /// leaves its yard or after it is back. A baggage train's trailers follow it.
        /// </summary>
        public static void Poses(IReadOnlyList<Visit> visits, double minute, List<GsePose> into)
        {
            if (visits == null || into == null) return;
            foreach (Visit v in visits)
            {
                if (v.Model.Length == 0) continue;
                if (minute >= v.Arrive && minute <= v.Leave)
                {
                    into.Add(new GsePose(v.Model, v.X, v.Z, v.YawDeg));
                    AddTrailers(v, v.X, v.Z, v.YawDeg, into);
                    continue;
                }

                if (v.Route.Count < 2 || v.DriveMin <= 0) continue;
                double t;
                bool outbound = minute < v.Arrive;
                if (outbound) t = 1 - (v.Arrive - minute) / v.DriveMin;
                else t = (minute - v.Leave) / v.DriveMin;
                if (t < 0 || t > 1) continue;
                // Outbound from the gate (0) to the place (1); back the same way.
                double along = (outbound ? t : 1 - t) * v.RouteM;
                (float x, float z, float yaw) = Along(v.Route, along);
                if (!outbound) yaw = AirportRunway.NormaliseDegrees(yaw + 180f);
                into.Add(new GsePose(v.Model, x, z, yaw));
                AddTrailers(v, x, z, yaw, into);
            }
        }

        static void AddTrailers(Visit v, float x, float z, float yaw, List<GsePose> into)
        {
            if (v.Trailer == null || v.Trailers <= 0) return;
            string model = v.Trailer.Model(false);
            double h = yaw * Math.PI / 180;
            float bx = -(float)Math.Sin(h), bz = -(float)Math.Cos(h);
            float gap = v.Type.LengthM * 0.5f + v.Trailer.LengthM * 0.5f + 0.8f;
            for (int i = 0; i < v.Trailers; i++)
            {
                float off = gap + i * (v.Trailer.LengthM + 0.8f);
                into.Add(new GsePose(model, x + bx * off, z + bz * off, yaw));
            }
        }

        /// <summary>The point <paramref name="metres"/> along a polyline and the heading there.</summary>
        static (float x, float z, float yaw) Along(List<(float x, float z)> line, double metres)
        {
            double left = Math.Max(0, metres);
            for (int i = 1; i < line.Count; i++)
            {
                float seg = Dist(line[i - 1], line[i]);
                float yaw = (float)(Math.Atan2(line[i].x - line[i - 1].x, line[i].z - line[i - 1].z) * 180 / Math.PI);
                if (left <= seg || i == line.Count - 1)
                {
                    float t = seg > 1e-4f ? (float)Math.Min(1, left / seg) : 1f;
                    return (line[i - 1].x + (line[i].x - line[i - 1].x) * t, line[i - 1].z + (line[i].z - line[i - 1].z) * t, AirportRunway.NormaliseDegrees(yaw));
                }

                left -= seg;
            }

            return line.Count > 0 ? (line[0].x, line[0].z, 0f) : (0f, 0f, 0f);
        }

        static float Dist((float x, float z) a, (float x, float z) b) => (float)Math.Sqrt((a.x - b.x) * (double)(a.x - b.x) + (a.z - b.z) * (double)(a.z - b.z));

        /// <summary>A fixed draw 0–99 from a stand and a place (the same every run, no shared random state).</summary>
        static int Draw(int standId, int slot)
        {
            unchecked
            {
                uint hash = (uint)standId * 2654435761u ^ (uint)(slot + 1) * 40503u;
                hash ^= hash >> 13;
                hash *= 0x5bd1e995;
                hash ^= hash >> 15;
                return (int)(hash % 100);
            }
        }

        /// <summary>The parked fleet of a yard as the view draws it: those not out on turns stand in rows across its footprint (at most <paramref name="max"/>).</summary>
        public static void Parked(GroundYard yard, int out_, int max, List<GsePose> into)
        {
            if (yard?.Part == null || into == null) return;
            (float w, float d) = AirportPartCatalog.Size(yard.Part);
            double h = yard.Part.HeadingDeg * Math.PI / 180;
            float fx = (float)Math.Sin(h), fz = (float)Math.Cos(h), rx = fz, rz = -fx;
            (float cx, float cz) = yard.Part.At;
            int shown = 0, skip = Math.Max(0, out_);
            const float pitch = 4.5f, row = 14f;
            int perRow = Math.Max(1, (int)(w / pitch) - 1), rows = Math.Max(1, (int)(d / row));
            for (int p = 0; p < GroundVehicles.PoolCount && shown < max; p++)
            {
                GseType type = GroundVehicles.Of((GroundPool)p, yard.Letter);
                if (type == null) continue;
                for (int i = 0; i < yard.Fleet[p] && shown < max; i++)
                {
                    if (skip > 0)
                    {
                        skip--;
                        continue;
                    }

                    int slot = shown++;
                    int col = slot % perRow, line = slot / perRow;
                    if (line >= rows) return;
                    float right = (col - (perRow - 1) * 0.5f) * pitch, fwd = d * 0.5f - row * (line + 0.5f);
                    bool electric = i < yard.Electric[p];
                    into.Add(new GsePose(type.Model(electric), cx + rx * right + fx * fwd, cz + rz * right + fz * fwd, yard.Part.HeadingDeg));
                }
            }
        }
    }
}
