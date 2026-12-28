using System;
using System.Collections.Generic;
using OpenSquare.Core.Terrain.Layers;

namespace OpenSquare.Core.Air
{
    /// <summary>
    /// One airport's traffic as the noise contours hear it (issue #1422): the
    /// planes it takes, the movements an hour of the day it flies (<see cref="AirportNoise.HourlyMovements"/>)
    /// and how its runway is used.
    /// </summary>
    public sealed class AirportNoiseSource
    {
        public Airfield Field;

        /// <summary>The planes on offer; those the airport takes and its longest runway suits fly there, each as often (as the flights pick them).</summary>
        public IReadOnlyList<AircraftType> Types;

        /// <summary>Take-offs and landings together in each hour of the day (24 numbers).</summary>
        public double[] MovementsPerHour;

        /// <summary>The share of the movements that use the runway from end A (the rest from B): 0.5 unless the wind favours one way (<see cref="RunwayPerformance.FromAShare"/>).</summary>
        public double FromAShare = 0.5;

        /// <summary>The runway, by its place in the airport's; -1 for the longest.</summary>
        public int Runway = -1;

        /// <summary>Each type's take-offs and landings by hour of the day on the runway (issue #1436, <see cref="AirportMovements.Sources"/>); null: <see cref="MovementsPerHour"/> shared evenly by the types.</summary>
        public List<TypeMovements> Movements;

        /// <summary>Its light aircraft (issue #1430), or null.</summary>
        public LightNoiseSource Light;
    }

    /// <summary>
    /// Airport noise contours (issue #1422, decision AX6; docs/AVIATION.md "Noise, curfews
    /// and zoning"): Lden (DNL where the ruleset says so) from the planes' movements by
    /// type and hour of the day, along each runway's tracks. A take-off run, a straight
    /// climb out, a straight final approach and a landing run are cut into pieces, each a
    /// line of sound at its height with the energy of the movements it carries (evenings and
    /// nights weighing more, <see cref="NoiseRules.Weight"/>), and the layer
    /// <see cref="LayerName"/> holds the level they leave on the ground, 50 m cells, to
    /// where it falls under <see cref="FloorDb"/>. It replaces the flight paths in the
    /// 500 m road-style layer (<see cref="Traffic.TrafficNoise"/> reads it beside the roads).
    /// The route a plane flies after the climb-out is not drawn: the contour runs straight
    /// out along the runway, as the contours of noise maps do. Deterministic: sources in order,
    /// pieces in order, one thread.
    /// </summary>
    public static partial class AirportNoise
    {
        /// <summary>The layer's name (dB, Lden or DNL); land value, wellbeing and the overlays read it through <see cref="Traffic.TrafficNoise.LevelAt"/>.</summary>
        public const string LayerName = "airport-noise";

        public const float CellMetres = 50f;

        /// <summary>Levels under this are not kept, dB.</summary>
        public const float FloorDb = 40f;

        /// <summary>Highest level the layer holds, dB.</summary>
        public const float MaxDb = 140f;

        /// <summary>Air absorption and what is in the way, dB per metre (a plane is high, so far less than at the ground).</summary>
        public const double ExcessDbPerMetre = 0.002;

        /// <summary>The climb-out and the final approach are drawn this far from the runway end, metres.</summary>
        public const double MaxTrackM = 20_000, ApproachFromM = 15_000;

        /// <summary>No listener is nearer a track than this (slant distance), metres.</summary>
        public const double MinDistanceM = 10;

        /// <summary>A plane's engines are this high above the runway on the ground, metres.</summary>
        public const double GroundHeightM = 3;

        /// <summary>Pieces are at least this long, metres, and as long as this share of their distance from the runway.</summary>
        public const double MinPieceM = 100, PieceShare = 0.08;

        /// <summary>
        /// The share (0 to 1) of the homes inside the refusal level the city has insulated (the policy
        /// <c>airport_insulation</c>): <see cref="LevelAt"/> takes the relief off the loss inside it. Set by whoever
        /// reads the policies each update; not saved.
        /// </summary>
        public static double InsulatedShare;

        /// <summary>The contour layer (made empty if there is none). Same settings every time.</summary>
        public static NumberLayer Layer(NumberLayerSet layers) =>
            layers.GetOrCreateMetres(LayerName, NumberLayerKind.Derived, CellMetres, baseline: 0f, min: 0f, max: MaxDb, negligible: 0.01f);

        // ---------------------------------------------------------------- traffic by hour

        /// <summary>
        /// The movements an hour of the day an airport flies: its busy hour's number times the hour's share of
        /// <paramref name="profile"/> (<see cref="DailyTraffic.Profile"/>; null: the same round the clock), less what
        /// the curfew and the cap take; <paramref name="curfew"/> null for none.
        /// </summary>
        public static double[] HourlyMovements(Airfield field, AirportCurfew curfew, double[] profile = null)
        {
            double usual = field.MovementsPerHourOrDefault;
            var hours = new double[24];
            for (int h = 0; h < 24; h++)
            {
                double share = profile != null ? profile[h] : 1;
                hours[h] = curfew == null ? usual * share : curfew.AllowedPerHour(h, usual * share);
            }

            return hours;
        }

        /// <summary>
        /// The energy-weighted movements a second of an airport: each hour's movements counted at the
        /// weight of its time of day (<see cref="NoiseRules.Weight"/>), averaged over the 24 hours.
        /// Lden is 10 log10 of this times a movement's sound energy over the track.
        /// </summary>
        public static double WeightedPerSecond(double[] movementsPerHour, NoiseRules rules)
        {
            double sum = 0;
            for (int h = 0; h < 24; h++) sum += rules.Weight(h) * (movementsPerHour != null && h < movementsPerHour.Length ? movementsPerHour[h] : 0);
            return sum / 24 / 3600;
        }

        // ---------------------------------------------------------------- the pieces

        /// <summary>A stretch of a track as a line of sound at a height: its ends on the map, the height, and the linear sound power a metre (10^(L/10)).</summary>
        struct Piece
        {
            public double X0, Z0, Ux, Uz, Length, Height, Power, Reach;
        }

        /// <summary>The planes of a source that fly from its longest runway, in order.</summary>
        static List<AircraftType> Flying(AirportNoiseSource source, in Runway runway)
        {
            var list = new List<AircraftType>();
            if (source.Types == null) return list;
            foreach (AircraftType t in source.Types)
            {
                if (t.Suits(runway) && source.Field.Takes(t)) list.Add(t);
            }

            return list;
        }

        static void Pieces(AirportNoiseSource source, NoiseRules rules, List<Piece> into)
        {
            Airfield f = source.Field;
            int r = source.Runway >= 0 && source.Runway < f.Runways.Count ? source.Runway : f.LongestRunway;
            if (r < 0) return;
            Runway runway = f.Runways[r];
            if (source.Movements != null)
            {
                foreach (TypeMovements m in source.Movements)
                {
                    double takeOffs = WeightedPerSecond(m.TakeOffs, rules), landings = WeightedPerSecond(m.Landings, rules);
                    for (int way = 0; way < 2; way++)
                    {
                        double share = way == 0 ? source.FromAShare : 1 - source.FromAShare;
                        if (takeOffs * share > 0) TakeOff(into, runway, way == 0, m.Type, takeOffs * share);
                        if (landings * share > 0) Landing(into, runway, way == 0, m.Type, landings * share);
                    }
                }

                return;
            }

            List<AircraftType> types = Flying(source, runway);
            double weighted = WeightedPerSecond(source.MovementsPerHour, rules);
            if (types.Count == 0 || !(weighted > 0)) return;
            // Half the movements are take-offs, half landings, each type as often as another.
            double each = weighted * 0.5 / types.Count;
            for (int way = 0; way < 2; way++)
            {
                bool fromA = way == 0;
                double share = fromA ? source.FromAShare : 1 - source.FromAShare;
                if (!(share > 0)) continue;
                foreach (AircraftType type in types)
                {
                    TakeOff(into, runway, fromA, type, each * share);
                    Landing(into, runway, fromA, type, each * share);
                }
            }
        }

        static void TakeOff(List<Piece> into, in Runway runway, bool fromA, AircraftType type, double perSecond)
        {
            runway.Direction(fromA, out double ux, out double uz);
            FlightPoint start = FlightPlans.RollStart(runway, fromA);
            double lw = type.SoundPowerDb;
            double run = type.TakeOffRun, accel = Math.Max(0.5, type.Acceleration);
            Cut(into, start.X, start.Z, ux, uz, 0, run, 0, s => GroundHeightM, s => Math.Max(FlightPlans.TaxiSpeed, Math.Sqrt(2 * accel * s)), perSecond, lw);
            double climbSpeed = type.ClimbSpeed;
            Cut(into, start.X, start.Z, ux, uz, run, MaxTrackM, run,
                s => Math.Min(FlightPlans.RouteHeightM, (s - run) * FlightPlans.ClimbGradient) + GroundHeightM, s => climbSpeed, perSecond, lw);
        }

        static void Landing(List<Piece> into, in Runway runway, bool fromA, AircraftType type, double perSecond)
        {
            runway.Direction(fromA, out double ux, out double uz);
            FlightPoint threshold = runway.Start(fromA);
            double lw = type.SoundPowerDb - AirTraffic.ApproachQuieterDb;
            double slope = Math.Tan(FlightPlans.GlideSlopeDegrees * Math.PI / 180), aim = FlightPlans.AimPointM, v0 = type.ApproachSpeed, brake = Math.Max(0.5, type.Braking);
            Cut(into, threshold.X, threshold.Z, ux, uz, -ApproachFromM, aim, 0, t => (aim - t) * slope + GroundHeightM, t => v0, perSecond, lw);
            double roll = type.LandingRun;
            Cut(into, threshold.X, threshold.Z, ux, uz, aim, aim + roll, aim,
                t => GroundHeightM, t => Math.Max(FlightPlans.TaxiSpeed, Math.Sqrt(Math.Max(0, v0 * v0 - 2 * brake * (t - aim)))), perSecond, lw);
        }

        /// <summary>
        /// Cuts the straight track from <paramref name="from"/> to <paramref name="to"/> metres along (ux, uz) from
        /// (x, z) into pieces (short near <paramref name="around"/>, the runway end, longer farther off), each
        /// with the power a metre of <paramref name="perSecond"/> movements a second of sound power
        /// <paramref name="lw"/> dB flown at the speed there.
        /// </summary>
        static void Cut(List<Piece> into, double x, double z, double ux, double uz, double from, double to, double around,
            Func<double, double> heightAt, Func<double, double> speedAt, double perSecond, double lw)
        {
            if (!(to > from)) return;
            double energy = perSecond * Math.Pow(10, lw / 10);
            double s = from;
            while (s < to - 1e-6)
            {
                double mid0 = Math.Abs(s - around);
                double step = Math.Max(MinPieceM, PieceShare * mid0);
                double end = Math.Min(to, s + step);
                if (end - s < 1e-6) break;
                double mid = (s + end) * 0.5;
                var p = new Piece
                {
                    X0 = x + ux * s, Z0 = z + uz * s, Ux = ux, Uz = uz, Length = end - s,
                    Height = Math.Max(0, heightAt(mid)), Power = energy / Math.Max(1, speedAt(mid)),
                };
                p.Reach = ReachOf(p);
                if (p.Reach > 0) into.Add(p);
                s = end;
            }
        }

        /// <summary>How far a piece is heard above the floor, metres horizontally (a loose upper bound; 0: nowhere).</summary>
        static double ReachOf(in Piece p)
        {
            double limit = Math.Pow(10, (FloorDb - 5) / 10.0); // a piece fainter than this alone, by a margin, cannot lift a cell over the floor
            if (Bound(p, MinDistanceM) < limit) return 0;
            double low = MinDistanceM, high = 80_000;
            if (Bound(p, high) >= limit) return high;
            for (int i = 0; i < 40; i++)
            {
                double mid = (low + high) * 0.5;
                if (Bound(p, mid) >= limit) low = mid;
                else high = mid;
            }

            return high;
        }

        static double Bound(in Piece p, double n)
        {
            double slant = Math.Max(MinDistanceM, Math.Sqrt(n * n + p.Height * p.Height));
            return p.Power * Math.Min(1 / (2 * slant), p.Length / (Math.PI * slant * slant)) * Math.Pow(10, -ExcessDbPerMetre * slant / 10);
        }

        /// <summary>Sound energy (10^(L/10)) a piece leaves at (x, z): a straight line at its height seen over the angle it spans, less the air's loss over the slant distance.</summary>
        static double Energy(in Piece p, double x, double z)
        {
            double ax = p.X0 - x, az = p.Z0 - z;
            double t0 = ax * p.Ux + az * p.Uz, t1 = t0 + p.Length;
            double perpendicular = Math.Abs(ax * p.Uz - az * p.Ux);
            double s = Math.Min(Math.Max(-t0, 0.0), p.Length);
            double cx = p.X0 + p.Ux * s - x, cz = p.Z0 + p.Uz * s - z;
            double nearest = Math.Sqrt(cx * cx + cz * cz);
            if (nearest > p.Reach) return 0;
            double rho = Math.Max(MinDistanceM, Math.Sqrt(perpendicular * perpendicular + p.Height * p.Height));
            double angle = Math.Atan(t1 / rho) - Math.Atan(t0 / rho);
            if (!(angle > 0)) return 0;
            double slant = Math.Sqrt(nearest * nearest + p.Height * p.Height);
            return p.Power * angle / (2 * Math.PI * rho) * Math.Pow(10, -ExcessDbPerMetre * slant / 10);
        }

        // ---------------------------------------------------------------- the layer

        /// <summary>
        /// Rebuilds the layer from the sources (in order): each cell's level is the energy of every piece
        /// that reaches it, as 10 log10, kept from <see cref="FloorDb"/>. The layer is cleared first.
        /// </summary>
        public static void Build(IReadOnlyList<AirportNoiseSource> sources, NumberLayer layer, NoiseRules rules)
        {
            if (layer == null) throw new ArgumentNullException(nameof(layer));
            rules = rules ?? NoiseRules.Default;
            var pieces = new List<Piece>();
            if (sources != null)
            {
                foreach (AirportNoiseSource source in sources)
                {
                    if (source?.Field == null) continue;
                    Pieces(source, rules, pieces);
                    LightPieces(source, rules, pieces);
                }
            }

            layer.Clear();
            if (pieces.Count == 0)
            {
                layer.Flush();
                return;
            }

            // The cells any piece can reach, clipped to the layer.
            double minX = double.MaxValue, minZ = double.MaxValue, maxX = double.MinValue, maxZ = double.MinValue;
            foreach (Piece p in pieces)
            {
                double x1 = p.X0 + p.Ux * p.Length, z1 = p.Z0 + p.Uz * p.Length;
                minX = Math.Min(minX, Math.Min(p.X0, x1) - p.Reach);
                maxX = Math.Max(maxX, Math.Max(p.X0, x1) + p.Reach);
                minZ = Math.Min(minZ, Math.Min(p.Z0, z1) - p.Reach);
                maxZ = Math.Max(maxZ, Math.Max(p.Z0, z1) + p.Reach);
            }

            int wi0 = Math.Max(0, (int)Math.Ceiling((minX - layer.OriginX) / layer.CellSize)), wj0 = Math.Max(0, (int)Math.Ceiling((minZ - layer.OriginZ) / layer.CellSize));
            int wi1 = Math.Min(layer.CellsX - 1, (int)Math.Floor((maxX - layer.OriginX) / layer.CellSize)), wj1 = Math.Min(layer.CellsZ - 1, (int)Math.Floor((maxZ - layer.OriginZ) / layer.CellSize));
            if (wi1 < wi0 || wj1 < wj0)
            {
                layer.Flush();
                return;
            }

            int width = wi1 - wi0 + 1;
            var energy = new double[width * (wj1 - wj0 + 1)];
            foreach (Piece p in pieces)
            {
                double x1 = p.X0 + p.Ux * p.Length, z1 = p.Z0 + p.Uz * p.Length;
                int i0 = Math.Max(wi0, (int)Math.Ceiling((Math.Min(p.X0, x1) - p.Reach - layer.OriginX) / layer.CellSize));
                int i1 = Math.Min(wi1, (int)Math.Floor((Math.Max(p.X0, x1) + p.Reach - layer.OriginX) / layer.CellSize));
                int j0 = Math.Max(wj0, (int)Math.Ceiling((Math.Min(p.Z0, z1) - p.Reach - layer.OriginZ) / layer.CellSize));
                int j1 = Math.Min(wj1, (int)Math.Floor((Math.Max(p.Z0, z1) + p.Reach - layer.OriginZ) / layer.CellSize));
                for (int j = j0; j <= j1; j++)
                {
                    double z = layer.CellZ(j);
                    int row = (j - wj0) * width - wi0;
                    for (int i = i0; i <= i1; i++) energy[row + i] += Energy(p, layer.CellX(i), z);
                }
            }

            for (int j = wj0; j <= wj1; j++)
            {
                int row = (j - wj0) * width - wi0;
                for (int i = wi0; i <= wi1; i++)
                {
                    double e = energy[row + i];
                    if (!(e > 0)) continue;
                    float db = (float)(10 * Math.Log10(e));
                    if (db >= FloorDb) layer.Set(i, j, Math.Min(MaxDb, db));
                }
            }

            layer.Flush();
        }

        // ---------------------------------------------------------------- reading it

        /// <summary>
        /// The airport's noise at a point, dB (0 under <see cref="FloorDb"/>, or before the layer is built), with
        /// the insulation programme's relief taken off the loss inside the refusal level (<see cref="InsulatedShare"/>).
        /// </summary>
        public static float LevelAt(NumberLayerSet layers, float x, float z)
        {
            NumberLayer layer = layers?.Get(LayerName);
            if (layer == null || layer.IsEmpty) return 0f;
            return Relieved(layer.Sample(x, z));
        }

        /// <summary>The level the contours round an airport start at, dB: where new homes are warned of it, or the first contour drawn.</summary>
        public static double ContourDb(NoiseRules rules) => rules.ZoneWarnDb > 0 ? rules.ZoneWarnDb : rules.MapFromDb;

        /// <summary>Whether a point lies inside the airports' contours (<see cref="ContourDb"/>), insulated or not (issue #1789).</summary>
        public static bool InContour(NumberLayerSet layers, float x, float z)
        {
            NumberLayer layer = layers?.Get(LayerName);
            return layer != null && !layer.IsEmpty && layer.Sample(x, z) >= ContourDb(AerodromeRules.NoiseNow);
        }

        /// <summary>The middle of the airports' contours and a radius that takes them in, metres; false when no airport is heard anywhere.</summary>
        public static bool TryContour(NumberLayerSet layers, out float x, out float z, out float radius)
        {
            x = z = radius = 0f;
            NumberLayer layer = layers?.Get(LayerName);
            if (layer == null || layer.IsEmpty) return false;
            double from = ContourDb(AerodromeRules.NoiseNow);
            float minX = float.MaxValue, minZ = float.MaxValue, maxX = float.MinValue, maxZ = float.MinValue;
            for (int j = 0; j < layer.CellsZ; j++)
            {
                for (int i = 0; i < layer.CellsX; i++)
                {
                    if (!layer.HasTile(i >> NumberLayer.TileShift, j >> NumberLayer.TileShift))
                    {
                        i |= NumberLayer.TileMask; // on to the next tile
                        continue;
                    }

                    if (layer.Get(i, j) < from) continue;
                    float cx = layer.CellX(i), cz = layer.CellZ(j);
                    minX = Math.Min(minX, cx);
                    maxX = Math.Max(maxX, cx);
                    minZ = Math.Min(minZ, cz);
                    maxZ = Math.Max(maxZ, cz);
                }
            }

            if (minX > maxX) return false;
            x = (minX + maxX) / 2;
            z = (minZ + maxZ) / 2;
            float wide = maxX - minX, deep = maxZ - minZ;
            radius = (float)Math.Sqrt(wide * wide + deep * deep) / 2 + layer.CellSize;
            return true;
        }

        /// <summary>The level a home feels after insulation: from the refusal level up, the loss over <see cref="Traffic.TrafficNoise.QuietDb"/> shrinks by the programme's share of its relief.</summary>
        public static float Relieved(float db)
        {
            NoiseRules rules = AerodromeRules.NoiseNow;
            if (!(InsulatedShare > 0) || db < rules.ZoneRefuseDb) return db;
            double relief = InsulatedShare * rules.InsulationReliefBp / 10_000.0;
            return (float)(Traffic.TrafficNoise.QuietDb + (db - Traffic.TrafficNoise.QuietDb) * (1 - relief));
        }

        /// <summary>The contours drawn, dB, from the rules (55, 60, 65, 70).</summary>
        public static List<double> ContourLevels(NoiseRules rules)
        {
            var levels = new List<double>();
            for (double db = rules.MapFromDb; db <= rules.MapToDb + 1e-9; db += rules.MapStepDb) levels.Add(db);
            return levels;
        }

        /// <summary>The area at or over a level, square metres (cells of the layer at or over it).</summary>
        public static double AreaOver(NumberLayer layer, double db)
        {
            if (layer == null || layer.IsEmpty) return 0;
            int cells = 0;
            for (int j = 0; j < layer.CellsZ; j++)
            {
                for (int i = 0; i < layer.CellsX; i++)
                {
                    if (layer.Get(i, j) >= db) cells++;
                }
            }

            return cells * (double)layer.CellSize * layer.CellSize;
        }
    }
}
