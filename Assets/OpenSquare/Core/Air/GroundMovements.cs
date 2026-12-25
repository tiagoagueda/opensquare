using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Air
{
    /// <summary>Where one ground vehicle is drawn: its model (&lt;package&gt;/&lt;asset&gt;), its place on the map and its heading, degrees clockwise from north.</summary>
    public readonly struct GsePose
    {
        public readonly string Model;
        public readonly float X, Z, YawDeg;

        /// <summary>Its handler's colour, 0xRRGGBB, for its livery (issue #1432).</summary>
        public readonly uint Colour;

        public GsePose(string model, float x, float z, float yawDeg, uint colour = AirportPlan.CompanyColour)
        {
            Colour = colour;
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
    /// there for its task (<see cref="GroundTraffic"/> drives them, queueing on the roads, issue #1455). Chocks and cones lie at the nose the whole turn, a tail
    /// stand under a turboprop's tail while its holds are worked. Worked out from
    /// the turn's task graph (<see cref="Turnaround.Plan"/>) and the minutes since
    /// the plane stopped: pure arithmetic, nothing saved.
    /// </summary>
    public static class GroundMovements
    {
        /// <summary>How far a vehicle stands off the fuselage's side, metres (issue #1457).</summary>
        const float SkinGapM = 0.2f;

        /// <summary>A plane's nose wheel behind its nose, of its length: 5.4 m of an A320's 37.6, 9.5 m of a twin-aisle's 64.</summary>
        const float NoseGearAt = 0.14f;

        /// <summary>The tow bar behind the conventional tug, metres: its model is the tug's length and this one long, and its origin is the middle of both.</summary>
        const float TowBarM = 5.84f;

        /// <summary>The gap between a tractor and its first trailer, and between trailers, metres.</summary>
        public const float TrailerGapM = 0.8f;

        /// <summary>One vehicle's part in a turn: what, for which task, when it is at its place (minutes after on-block), where (map metres) and how it gets there.</summary>
        public sealed class Visit
        {
            public GseType Type;
            public string Model;

            /// <summary>Its handler's colour, 0xRRGGBB (issue #1432).</summary>
            public uint Colour;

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

        /// <summary>The turn of <paramref name="d"/> at a stand of an airport of parts now, as its flights work it out (<see cref="Airport.ToAirfield"/>), with no other turn sharing the vehicles. A freighter's by its goods (<paramref name="goods"/>), when given (issue #1421).</summary>
        public static Turnaround.Plan TurnOf(Airport airport, AirportPart stand, AircraftDesign d, AerodromeRules rules = null, FlightCargo goods = null)
        {
            AirportLayout layout = airport?.Layout;
            if (layout?.Plan == null || stand == null || d == null) return new Turnaround.Plan();
            Turnaround.Setting s = AirportReview.SettingOf(layout.Plan, airport.Today);
            s.Stand = AirportTerminals.BoardsAs(layout.Plan, stand, airport.Today);   // by bus when its bridges reach no gate (#1416)
            s.NoseIn = GroundVehicles.NoseIn(stand);
            s.Bridges = stand.Bridges;
            s.Fuel = AirportReview.FuelOf(layout.Plan, stand, airport.Today);
            s.Pools = layout.Ground?.PoolsFor(stand.Id);
            if (goods != null && d.Freighter && AirportCargo.WorksFreighters(layout.Plan)) s.Freight = new Turnaround.FreightWork { InT = goods.InT, OutT = goods.OutT, ShedTPerHour = AirportCargo.AirsideTonnesPerHour(layout.Plan, airport.Today, rules) };
            return Turnaround.Work(d, s, rules);
        }

        /// <summary>
        /// The visits of a turn at <paramref name="stand"/> (the aircraft
        /// <paramref name="d"/>, its task graph <paramref name="turn"/>), its agents
        /// routed from the stand's yard over the apron roads of the layout's ground service
        /// (no yard: drawn in place). Electric where the yard's share says, by
        /// a fixed draw on the stand and the vehicle's place, so a turn looks the same
        /// every time.
        ///
        /// Places are measured from the stop point, where the nose stops
        /// (<see cref="StopOf"/>; <see cref="Stand.ParkedAt"/> puts the plane's
        /// middle half its length behind it), and a vehicle's from its model's middle, its
        /// front at +Z: those that work at a door stand their half length off the
        /// fuselage's side with the working end to it. That is the front of the stairs,
        /// the loaders and the catering trucks, the rear of the service trucks and of the
        /// tug with a tow bar (issue #1457).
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
            float skin = (float)Math.Max(1.2, d.FuselageWidthM) * 0.5f, noseGear = length * NoseGearAt;
            bool wide = d.Letter >= CodeLetter.D;
            bool contact = GroundVehicles.NoseIn(stand);
            // How its passengers go: a contact stand whose bridges reach no gate boards by bus (#1416), the apron buses from its yard (AT5).
            StandKind boards = layout?.Plan != null ? AirportTerminals.BoardsAs(layout.Plan, stand, long.MinValue, r) : stand.Stand;
            bool bridged = contact && boards != StandKind.Remote;
            GroundYard yard = ground?.YardOf(stand.Id);
            int electricPct = yard?.Setting.ElectricPct ?? 0;
            uint colour = AirportHandling.LiveryOf(layout?.Plan, ground?.HandlerOf(stand.Id)?.Id ?? 0);
            int slot = 0;

            // From the plane's centre line to the middle of a vehicle that stands across at its side.
            float Beside(GseType type) => skin + SkinGapM + (type == null ? 0f : (d.Freighter ? GroundVehicles.ForFreighter(type) : type).LengthM * 0.5f);

            void Add(GseType type, TurnTask task, double from, double to, float right, float back, float yawFromHeading, GseType trailer = null, int trailers = 0)
            {
                if (type == null || to <= from) return;
                if (d.Freighter) type = GroundVehicles.ForFreighter(type);
                if (trailer != null && d.Freighter) trailer = GroundVehicles.ForFreighter(trailer);
                bool electric = type.HasElectric && Draw(stand.Id, slot++) < electricPct;
                var v = new Visit
                {
                    Type = type, Model = type.Model(electric), Colour = colour, Task = task, Arrive = from, Leave = to,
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

            // Along the plane, of its length from the nose: its front and rear doors, its holds, clear of the wing and of each other.
            float frontDoor = length * 0.12f, rearDoor = length * (wide ? 0.80f : 0.86f);
            // A narrow freighter's front loader is a little further forward, for the main deck's loaders are wider and the fuel truck stands between them.
            float frontHold = length * (wide ? 0.20f : d.Freighter ? 0.25f : 0.26f), rearHold = length * (wide ? 0.66f : 0.69f);

            // The passengers' side (left): stairs or buses at a stand without bridges. Only the crew leaves a freighter (issue #1421): one stair at the front, the whole turn.
            bool crewOnly = d.Freighter && (!bridged || stand.Bridges == 0);
            if (crewOnly) Add(GroundVehicles.Stairs, TurnTask.Deplane, 0, Math.Max(board.End, load.End), -Beside(GroundVehicles.Stairs), frontDoor, 90f);
            else if (!bridged)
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

                Add(GroundVehicles.Stairs, TurnTask.Deplane, 0, board.End, -Beside(GroundVehicles.Stairs), frontDoor, 90f);
                if (doors > 1) Add(GroundVehicles.Stairs, TurnTask.Deplane, 0, board.End, -Beside(GroundVehicles.Stairs), rearDoor, 90f);
            }

            // The service side (right): catering, the holds' loaders and baggage trains, fuel.
            GseType caterer = GroundVehicles.Of(GroundPool.Catering, d.Letter);
            Add(caterer, TurnTask.Cater, cater.Start, cater.End, Beside(caterer), frontDoor, -90f);
            if (wide || d.Doors > 1) Add(caterer, TurnTask.Cater, cater.Start, cater.End, Beside(caterer), rearDoor, -90f);
            if (wide) Add(caterer, TurnTask.Cater, cater.Start, cater.End, Beside(caterer), length * 0.275f, -90f);
            bool containers = d.Freighter || d.Seats > Turnaround.SmallSeats;
            int holds = containers ? Math.Max(1, Math.Min(2, d.Holds)) : 0;
            GseType carts = wide ? GroundVehicles.UldDolly : GroundVehicles.BaggageCart;

            // A train stands along the plane past the outer ends of its loader and the catering trucks, its trailers side by side with it.
            float Lane(GseType loader) => Math.Max(12f, 2f * Math.Max(Beside(loader), Beside(caterer)) - skin - SkinGapM + 1.5f);
            float HalfTrain(int trailers) => trailers * ((d.Freighter ? GroundVehicles.ForFreighter(carts) : carts).LengthM + TrailerGapM) * 0.5f;
            for (int k = 0; k < holds; k++)
            {
                float back = k == 0 ? frontHold : rearHold;
                Add(GroundVehicles.HoldLoader, TurnTask.Unload, unload.Start, load.End, Beside(GroundVehicles.HoldLoader), back, -90f);
                // A narrow-body's two trains are longer together than it is: the second in a lane of its own.
                Add(GroundVehicles.BaggageTractor, TurnTask.Unload, unload.Start, load.End, Lane(GroundVehicles.HoldLoader) + (wide ? 0f : k * 2.5f),
                    back + HalfTrain(GroundVehicles.TrailersPerTrain), 180f, carts, GroundVehicles.TrailersPerTrain);
            }

            float bulk = length * (!containers ? 0.24f : wide ? 0.73f : 0.78f);
            Add(GroundVehicles.BeltLoader, TurnTask.Load, unload.Start, load.End, Beside(GroundVehicles.BeltLoader), bulk, -90f);
            if (!containers) Add(GroundVehicles.BaggageTractor, TurnTask.Load, unload.Start, load.End, Lane(GroundVehicles.BeltLoader), bulk + HalfTrain(2), 180f, carts, 2);
            if (fuel.End > fuel.Start)
            {
                // Along the plane under the wing, between the loaders.
                GseType fueller = AirportFuelOf(ground, stand) == FuelSupply.Hydrant ? GroundVehicles.HydrantDispenser : GroundVehicles.FuelTruck;
                float right = wide ? Math.Max(span * 0.3f, Lane(GroundVehicles.HoldLoader) + 2.8f) : span * 0.3f;
                Add(fueller, TurnTask.Fuel, fuel.Start, fuel.End, right, length * (holds < 2 ? 0.55f : wide ? 0.42f : d.Freighter ? 0.47f : 0.475f), 0f);
            }

            // Cabin service, drawn only (left side, clear of the stairs): the trucks backed up to the plane. A small plane
            // has no room behind its rear stairs: the toilet truck stands before them, the water truck behind the front ones.
            float van = containers ? 0.6f : 0.56f, lav = wide ? 0.88f : containers ? 0.94f : 0.755f, water = wide ? 0.73f : containers ? 0.77f : 0.3f;
            Add(GroundVehicles.CleaningVan, TurnTask.Clean, clean.Start, clean.End, -(skin + 6f), length * van, 0f);
            Add(GroundVehicles.LavTruck, TurnTask.Clean, clean.Start, clean.End, -Beside(GroundVehicles.LavTruck), length * lav, -90f);
            Add(GroundVehicles.WaterTruck, TurnTask.Clean, clean.Start, clean.End, -Beside(GroundVehicles.WaterTruck), length * water, -90f);

            // Power and air for the whole turn: a fixed unit under a bridge, a mobile one elsewhere (not for a turboprop on its hotel mode).
            if (bridged && !crewOnly) Add(GroundVehicles.Pca, TurnTask.Deplane, 0, close.Start, -(skin + 1.5f), length * 0.18f, 0f);
            else if (containers) Add(GroundVehicles.Gpu, TurnTask.Deplane, 0, close.Start, -3f, -1.5f, -90f);

            // The tug for the pushback from a nose-in stand: the nose wheel in the cradle at its front, or at the end of the tow bar behind it.
            if (contact)
            {
                GseType tug = GroundVehicles.Of(GroundPool.Tug, d.Letter);
                bool bar = tug == GroundVehicles.TugTowbar;
                Add(tug, TurnTask.Close, close.Start, end, 0f, noseGear - TugAhead(tug), bar ? 0f : 180f);
            }

            // Chocks and cones at the nose wheel the whole turn; a turboprop's tail stand while its holds are worked.
            Add(GroundVehicles.ChocksCones, TurnTask.Deplane, 0, close.End, 0f, noseGear, 0f);
            if (!containers) Add(GroundVehicles.TailStand, TurnTask.Unload, unload.Start, load.End, 0f, length * 0.95f, 0f);

            // De-icing at the stand on a frost day without a pad: a truck before each wing, whose sweep brings it further back on a larger plane.
            if (turn.DeIcingMinutes > 0)
            {
                float before = length * (wide ? 0.55f : containers ? 0.41f : 0.23f);
                Add(GroundVehicles.DeIcer, TurnTask.Close, end, turn.Minutes, span * 0.4f, before, 0f);
                Add(GroundVehicles.DeIcer, TurnTask.Close, end, turn.Minutes, -span * 0.4f, before, 0f);
            }

            return visits;
        }

        static FuelSupply AirportFuelOf(GroundService ground, AirportPart stand) =>
            ground?.Plan == null ? FuelSupply.Outside : AirportReview.FuelOf(ground.Plan, stand, long.MinValue);

        /// <summary>
        /// Where the tug is while it pushes its plane back (issue #1455): at the nose
        /// wheel, as it stood at the stand, turned the way the wheel goes. The plane goes tail first
        /// along <paramref name="path"/> and is <paramref name="metres"/> along it.
        /// </summary>
        public static GsePose PushTug(Visit tug, AircraftDesign d, FlightPath path, double metres)
        {
            float length = (float)Math.Max(8, d.LengthM);
            (double x, double z, double nx, double nz) Wheel(double at)
            {
                FlightPose p = path.Sample(Math.Max(0, Math.Min(path.Length, at)));
                double nx = -Math.Sin(p.Yaw), nz = -Math.Cos(p.Yaw), ahead = length * (0.5 - NoseGearAt);
                return (p.X + nx * ahead, p.Z + nz * ahead, nx, nz);
            }

            (double x, double z, double nx, double nz) wheel = Wheel(metres), before = Wheel(metres - 3), after = Wheel(metres + 3);
            // Away from the plane: against the way the nose wheel moves, or along the plane while it stands.
            double ax = before.x - after.x, az = before.z - after.z, l = Math.Sqrt(ax * ax + az * az);
            if (l < 0.01) (ax, az, l) = (wheel.nx, wheel.nz, 1);
            ax /= l;
            az /= l;
            double off = TugAhead(tug.Type);
            float yaw = (float)(Math.Atan2(ax, az) * 180 / Math.PI);
            return new GsePose(tug.Model, (float)(wheel.x + ax * off), (float)(wheel.z + az * off),
                AirportRunway.NormaliseDegrees(tug.Type == GroundVehicles.TugTowbar ? yaw : yaw + 180f), tug.Colour);
        }

        /// <summary>How far a tug's middle is before the nose wheel: the wheel in the cradle at its front, or at the end of the tow bar behind it.</summary>
        static float TugAhead(GseType tug) => tug == GroundVehicles.TugTowbar ? (tug.LengthM + TowBarM) * 0.5f : tug.LengthM * 0.5f - 1f;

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

        /// <summary>The parked fleet of a yard as the view draws it, in its handler's <paramref name="colour"/>: those not out on turns stand in rows across its footprint (at most <paramref name="max"/>).</summary>
        public static void Parked(GroundYard yard, int out_, int max, List<GsePose> into, uint colour = AirportPlan.CompanyColour)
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
                    into.Add(new GsePose(type.Model(electric), cx + rx * right + fx * fwd, cz + rz * right + fz * fwd, yard.Part.HeadingDeg, colour));
                }
            }
        }
    }
}
