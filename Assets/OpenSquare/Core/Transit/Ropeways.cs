using System;
using System.Collections.Generic;
using OpenSquare.Core.Localization;

namespace OpenSquare.Core.Transit
{
    /// <summary>
    /// A kind of aerial cable car (issue #196): a detachable gondola whose
    /// cabins leave the stations every few seconds, unclip from the haul rope
    /// to creep through each station with their doors open, and clip on again.
    /// Figures from urban gondolas (La Paz, Medellín, Koblenz, London, Lisbon
    /// Parque das Nações) and the makers' data sheets.
    /// </summary>
    public sealed class RopewayType
    {
        public string Id;

        /// <summary>English, translated when shown.</summary>
        public string Name;

        /// <summary>The first year it can be built, or 0 for any (the HUD greys the tool before it; see <see cref="Transport.TransportEra"/>).</summary>
        public int FirstYear;

        /// <summary>The group its tool is listed in (issue #610); left out, its kind's.</summary>
        public Transport.TransportGroup Group;

        /// <summary>People a cabin carries.</summary>
        public int CabinSeats;

        /// <summary>Speed on the rope, metres a second.</summary>
        public float LineSpeed;

        /// <summary>Seconds between cabins leaving a station.</summary>
        public int CabinIntervalSeconds;

        /// <summary>Seconds a cabin takes through a station: slowing down, doors open, speeding up.</summary>
        public float StationSeconds;

        /// <summary>A station's footprint, metres: along the line and across it.</summary>
        public float StationLength;
        public float StationWidth;

        /// <summary>Height of the rope above a station's floor, metres.</summary>
        public float StationRopeHeight;

        /// <summary>A tower's usual and greatest height, metres.</summary>
        public float TowerHeight;
        public float MaxTowerHeight;

        /// <summary>Longest span between two supports, metres (horizontal).</summary>
        public float MaxSpanMetres;

        /// <summary>Least clearance under a cabin over the ground, metres.</summary>
        public float MinClearance;

        /// <summary>Steepest span, rise over run.</summary>
        public float MaxGradient;

        /// <summary>Sag of a loaded rope in the middle of a span, as a share of its length.</summary>
        public float SagRatio;

        /// <summary>Metres between the rope going out and the rope coming back.</summary>
        public float RopeGauge;

        /// <summary>Stations of a line stand at least this far apart, metres.</summary>
        public float MinStationSpacing;

        /// <summary>Stations a line may have, both ends included.</summary>
        public int MaxStations;

        /// <summary>Opening hours, minutes after midnight, every day.</summary>
        public int OpenMinute;
        public int CloseMinute;

        /// <summary>Building costs, cents: per metre of line (rope, cabins, drives), per tower, per station.</summary>
        public long CostPerMetreCents;
        public long TowerCents;
        public long StationCents;

        /// <summary>Running costs a year, cents: per metre of line, per station (staff, power, the yearly rope inspection).</summary>
        public long UpkeepPerMetreYearCents;
        public long StationUpkeepYearCents;

        /// <summary>Staff per station.</summary>
        public int JobsPerStation;

        /// <summary>
        /// Models the line is drawn with, full asset ids (<c>package/asset</c>);
        /// null draws simple shapes. Built for this type's figures: a station's
        /// origin is its floor with the rope <see cref="StationRopeHeight"/>
        /// above it, a tower's the foot of its mast with the rope
        /// <see cref="TowerHeight"/> above (the view carries the mast on down
        /// to the ground), a cabin's the grip on the rope with the cabin below,
        /// travelling along +Z; a cabin's material <c>line_livery</c> is drawn
        /// in the line's colour.
        /// </summary>
        public string StationAsset;
        public string TowerAsset;
        public string CabinAsset;

        /// <summary>What sort of lift it is (issue #426): a gondola (the default), a chairlift, a drag lift or a magic carpet.</summary>
        public RopewayKind Kind;

        /// <summary>Whether the cabins or chairs unclip from the rope in the stations (detachable) or stay clipped on (fixed grip, slower to board).</summary>
        public bool Detachable = true;

        /// <summary>Open chairs (a chairlift); false for closed cabins. A chairlift with a bubble is open with a hood.</summary>
        public bool OpenSeats;

        /// <summary>A hood (bubble) that closes over the chairs against wind and snow.</summary>
        public bool Bubble;

        /// <summary>Wind hold: above this gust, metres a second, the lift stops (0: it never does).</summary>
        public float WindHoldMs;

        /// <summary>
        /// Snow lying on the ground it needs to run, mm of water (about ten times
        /// that of fresh snow): drag lifts and magic carpets carry skiers on
        /// their skis. 0: it runs without snow. A lift that needs snow and has
        /// no <see cref="SummerService"/> is shut while there is too little.
        /// </summary>
        public float SnowWaterMm;

        /// <summary>Whether it keeps running without snow, for hikers and mountain bikers (a chairlift in summer).</summary>
        public bool SummerService;

        /// <summary>Whether travellers ride it as part of a journey (it is a line of the journey planner); false for a lift that only skiers ride (a drag lift, a magic carpet).</summary>
        public bool Travellers = true;

        /// <summary>Longest a line may be, metres along the ground from end to end (0: <see cref="RopewayLayout.MaxSectionMetres"/> a section): a magic carpet is a few hundred metres at most.</summary>
        public float MaxLengthMetres;

        /// <summary>A ski lift's day pass, cents: the ticket of the resort as a tourist attraction (#426); half in summer.</summary>
        public long LiftPassCents;

        /// <summary>
        /// Most a tower with deflection sheaves may turn the line, degrees
        /// (issue #1144): a few on a gondola or chairlift; 0 where the towers
        /// only carry it straight on (a tricable's track ropes, a drag lift).
        /// </summary>
        public float MaxTowerTurnDegrees = 4f;

        /// <summary>
        /// Most an angle station without passengers may turn the line, degrees
        /// (issue #1144): the rope runs round a bullwheel and the cabins are
        /// carried round on rails. 0: the type has none.
        /// </summary>
        public float MaxAngleStationTurnDegrees = 90f;

        /// <summary>Building an angle station without passengers, cents; 0: three quarters of a station's.</summary>
        public long AngleStationCents;

        /// <summary>Running one a year, cents (the bullwheel's drive and its staff, no ticket hall); 0: half a station's.</summary>
        public long AngleStationUpkeepYearCents;

        /// <summary>Seconds a cabin takes round an angle station on its rails, doors shut; 0: half the time through a station.</summary>
        public float AngleStationSeconds;

        /// <summary><see cref="AngleStationCents"/>, or its default.</summary>
        public long AngleStationBuildCents => AngleStationCents > 0 ? AngleStationCents : StationCents * 3 / 4;

        /// <summary><see cref="AngleStationUpkeepYearCents"/>, or its default.</summary>
        public long AngleStationYearCents => AngleStationUpkeepYearCents > 0 ? AngleStationUpkeepYearCents : StationUpkeepYearCents / 2;

        /// <summary><see cref="AngleStationSeconds"/>, or its default.</summary>
        public float AngleSeconds => AngleStationSeconds > 0f ? AngleStationSeconds : StationSeconds * 0.5f;

        /// <summary>People an hour each way.</summary>
        public int CapacityPerHour => CabinIntervalSeconds <= 0 ? 0 : CabinSeats * 3600 / CabinIntervalSeconds;

        /// <summary>A ski lift (a chairlift, drag lift or magic carpet; issue #426).</summary>
        public bool IsSkiLift => Kind != RopewayKind.Gondola;

        /// <summary>Seconds between cabins at a minute of the day; 0 when closed.</summary>
        public int HeadwayAt(int minuteOfDay) =>
            minuteOfDay >= OpenMinute && minuteOfDay < CloseMinute ? CabinIntervalSeconds : 0;

        /// <summary>Whether it runs at a minute of the day in this weather (<see cref="RopewayOperation.StatusOf"/>).</summary>
        public int HeadwayAt(int minuteOfDay, in Sky.WeatherState weather) =>
            RopewayOperation.StatusOf(this, minuteOfDay, weather) == RopewayStatus.Open ? CabinIntervalSeconds : 0;
    }

    /// <summary>What sort of aerial or surface lift a cable car type is (issue #426). Package data.</summary>
    public enum RopewayKind : byte
    {
        /// <summary>Closed cabins (urban and ski gondolas, the tricable).</summary>
        Gondola,
        /// <summary>Open chairs for 2 to 8, fixed grip or detachable, optionally with a bubble.</summary>
        Chairlift,
        /// <summary>A T-bar or button lift: skiers pulled up on their skis.</summary>
        DragLift,
        /// <summary>A conveyor belt on the snow for beginners.</summary>
        MagicCarpet,
    }

    /// <summary>Why a lift is or is not running.</summary>
    public enum RopewayStatus : byte
    {
        Open,
        /// <summary>Outside its opening hours.</summary>
        Closed,
        /// <summary>Stopped for the wind (a wind hold).</summary>
        WindHold,
        /// <summary>Not enough snow on the ground for a lift that needs it.</summary>
        NoSnow,
    }

    /// <summary>
    /// When a lift runs (issue #426): its opening hours, then the weather:
    /// it stops in gusts above its wind hold, and one that carries skiers on
    /// the snow (a drag lift, a magic carpet, or a chairlift without summer
    /// service) is shut without enough snow lying. Deterministic: it follows
    /// the saved weather and the clock.
    /// </summary>
    public static class RopewayOperation
    {
        /// <summary>
        /// <paramref name="snowmaking"/>: a run with snowmaking near the lift
        /// (#426), whose made snow lasts while it is no warmer than
        /// <see cref="MadeSnowMaxTemperature"/>, so the lift runs without natural snow.
        /// </summary>
        public static RopewayStatus StatusOf(RopewayType type, int minuteOfDay, in Sky.WeatherState weather, bool snowmaking = false)
        {
            if (type == null || type.HeadwayAt(minuteOfDay) == 0)
            {
                return RopewayStatus.Closed;
            }

            if (type.WindHoldMs > 0f && Math.Max(weather.WindSpeed, weather.WindGust) > type.WindHoldMs)
            {
                return RopewayStatus.WindHold;
            }

            if (type.SnowWaterMm > 0f && !type.SummerService && !HasSnow(type, weather, snowmaking))
            {
                return RopewayStatus.NoSnow;
            }

            return RopewayStatus.Open;
        }

        /// <summary>
        /// How a line's wind hold changed since the last minute: 1 when it has
        /// just stopped for the wind (a notice), -1 when it runs again, 0 when
        /// nothing changed.
        /// </summary>
        public static int WindHoldChange(bool wasHeld, bool heldNow) => heldNow == wasHeld ? 0 : heldNow ? 1 : -1;

        /// <summary>Made snow on a run lasts while it is no warmer than this, °C.</summary>
        public const float MadeSnowMaxTemperature = 5f;

        /// <summary>Whether there is snow for a ski lift: enough lying, or made on a run near it while it is cold.</summary>
        public static bool HasSnow(RopewayType type, in Sky.WeatherState weather, bool snowmaking) =>
            weather.SnowWater >= System.Math.Max(1f, type?.SnowWaterMm ?? 0f) || (snowmaking && weather.Temperature <= MadeSnowMaxTemperature);

        /// <summary>Its status in words, untranslated.</summary>
        public static string Describe(RopewayStatus status) => status switch
        {
            // TRANSLATORS: A name or label in the ropeway operation. Short text: keep the translation short too
            RopewayStatus.Open => Translations.Mark("running"),
            RopewayStatus.WindHold => Translations.Mark("stopped for the wind"),
            RopewayStatus.NoSnow => Translations.Mark("shut: not enough snow"),
            // TRANSLATORS: A name or label in the ropeway operation. Short text: keep the translation short too
            _ => Translations.Mark("closed"),
        };
    }

    /// <summary>The cable cars of the base game. Package data (issue #79): see <see cref="Types"/>.</summary>
    public static class RopewayCatalog
    {
        public const string Gondola = "cable.gondola";
        public const string Tricable = "cable.tricable";

        /// <summary>Ski lifts (issue #426), package data like the gondolas.</summary>
        public const string Chairlift = "ski.chairlift";
        public const string DetachableChairlift = "ski.chairlift.detachable";
        public const string TBar = "ski.tbar";
        public const string MagicCarpet = "ski.carpet";

        /// <summary>The types in play, in catalogue order: package data (issue #79, <see cref="OpenSquare.Core.Transport.TransportContent"/>), the base game's in <c>core.transport/transport/cable-cars.toml</c>.</summary>
        public static IReadOnlyList<RopewayType> Types => OpenSquare.Core.Transport.TransportContent.Current.CableCars.All;

        public static RopewayType Type(string id)
        {
            foreach (RopewayType t in Types)
            {
                if (t.Id == id)
                {
                    return t;
                }
            }

            return null;
        }
    }

    /// <summary>
    /// A point the rope rests on: a station, a tower, or (issue #1144) an
    /// angle station without passengers. <see cref="Y"/> is the rope's height there.
    /// </summary>
    public struct RopewaySupport
    {
        public float X;
        public float Y;
        public float Z;

        /// <summary>A station passengers board at.</summary>
        public bool Station;

        /// <summary>An angle station without passengers: a building where the line turns round a bullwheel (issue #1144).</summary>
        public bool Angle;

        /// <summary>A tower whose deflection sheaves turn the line a few degrees (issue #1144).</summary>
        public bool Turning;

        public RopewaySupport(float x, float y, float z, bool station)
            : this(x, y, z, station, false, false)
        {
        }

        public RopewaySupport(float x, float y, float z, bool station, bool angle, bool turning)
        {
            X = x;
            Y = y;
            Z = z;
            Station = station;
            Angle = angle && !station;
            Turning = turning && !station && !angle;
        }

        /// <summary>A station of either kind: a building the rope runs through at its platform's height.</summary>
        public bool Building => Station || Angle;

        /// <summary>A tower, turning or not.</summary>
        public bool Tower => !Station && !Angle;
    }

    /// <summary>A point the player picks for a cable car (issue #1144): a station, or a bend the line turns at (a turning tower or an angle station, as the turn needs).</summary>
    public struct RopewayWaypoint
    {
        public float X;
        public float Z;
        public bool Station;

        public RopewayWaypoint(float x, float z, bool station)
        {
            X = x;
            Z = z;
            Station = station;
        }
    }

    /// <summary>
    /// Where a cable car line's towers go, from its stations and the ground:
    /// the rope runs straight from support to support (sagging a little), and a
    /// tower stands wherever it would otherwise come closer to the ground than
    /// the clearance, or span further than the rope may. Towers go as far on
    /// as they can, as short as they can. Deterministic: the same stations on
    /// the same ground give the same towers.
    /// </summary>
    public sealed class RopewayLayout
    {
        /// <summary>Metres between ground samples and between places tried for a tower.</summary>
        public const float Step = 10f;

        /// <summary>Metres a tower may be raised by at a time.</summary>
        public const float TowerStep = 5f;

        /// <summary>Longest a line may be between two stations, metres.</summary>
        public const float MaxSectionMetres = 8000f;

        /// <summary>Metres beyond the usual height a tower may have before a taller one is looked for further on.</summary>
        public const float OrdinaryTowerExtra = 15f;

        /// <summary>Metres from a station over which the rope comes down from the full clearance to the platform.</summary>
        public const float ApproachMetres = 120f;

        /// <summary>
        /// Least clearance under the rope at a distance from a station's middle:
        /// the full <see cref="RopewayType.MinClearance"/> from
        /// <see cref="ApproachMetres"/> on, less on the way in (as over a
        /// station's fenced forecourt).
        /// </summary>
        public static float RequiredClearance(RopewayType type, float fromStation)
        {
            float low = type.StationRopeHeight * 0.5f;
            return fromStation >= ApproachMetres ? type.MinClearance : low + (type.MinClearance - low) * Math.Max(0f, fromStation) / ApproachMetres;
        }

        /// <summary>Stations and towers in order along the line.</summary>
        public readonly List<RopewaySupport> Supports = new List<RopewaySupport>();

        /// <summary>Metres of rope (one way) from each station to the next.</summary>
        public readonly List<float> SectionMetres = new List<float>();

        /// <summary>Angle stations without passengers in each section (from station i to i + 1; issue #1144).</summary>
        public readonly List<int> SectionAngleStations = new List<int>();

        /// <summary>Why it cannot be built (English, marked for translation), or null.</summary>
        public string Problem;

        /// <summary>The section (from station i to i + 1) the problem is in, or -1.</summary>
        public int ProblemSection = -1;

        public bool Ok => Problem == null;

        public int Stations
        {
            get
            {
                int n = 0;
                foreach (RopewaySupport s in Supports) if (s.Station) n++;
                return n;
            }
        }

        /// <summary>Angle stations without passengers (issue #1144).</summary>
        public int AngleStations
        {
            get
            {
                int n = 0;
                foreach (RopewaySupport s in Supports) if (s.Angle) n++;
                return n;
            }
        }

        /// <summary>Towers whose sheaves turn the line (issue #1144).</summary>
        public int TurningTowers
        {
            get
            {
                int n = 0;
                foreach (RopewaySupport s in Supports) if (s.Turning) n++;
                return n;
            }
        }

        public int Towers => Supports.Count - Stations - AngleStations;

        /// <summary>Metres of line, one way.</summary>
        public float RopeMetres
        {
            get
            {
                float m = 0f;
                foreach (float s in SectionMetres) m += s;
                return m;
            }
        }

        /// <summary>What it costs to build, cents.</summary>
        public long BuildCents(RopewayType type) =>
            (long)Math.Round(RopeMetres) * type.CostPerMetreCents + Towers * type.TowerCents + Stations * type.StationCents + AngleStations * type.AngleStationBuildCents;

        /// <summary>What it costs to run a year, cents.</summary>
        public long UpkeepYearCents(RopewayType type) =>
            (long)Math.Round(RopeMetres) * type.UpkeepPerMetreYearCents + Stations * type.StationUpkeepYearCents + AngleStations * type.AngleStationYearCents;

        /// <summary>The layout of a line as built, from its supports (stations and towers in order).</summary>
        public static RopewayLayout Of(IReadOnlyList<RopewaySupport> supports)
        {
            var layout = new RopewayLayout();
            float metres = 0f;
            int angles = 0;
            for (int i = 0; i < supports.Count; i++)
            {
                layout.Supports.Add(supports[i]);
                if (i == 0)
                {
                    continue;
                }

                float dx = supports[i].X - supports[i - 1].X, dy = supports[i].Y - supports[i - 1].Y, dz = supports[i].Z - supports[i - 1].Z;
                metres += (float)Math.Sqrt(dx * dx + dy * dy + dz * dz);
                if (supports[i].Angle)
                {
                    angles++;
                }

                if (supports[i].Station)
                {
                    layout.SectionMetres.Add(metres);
                    layout.SectionAngleStations.Add(angles);
                    metres = 0f;
                    angles = 0;
                }
            }

            return layout;
        }

        /// <summary>
        /// Lays a line out through stations (x, z) over the ground
        /// (<paramref name="ground"/>: height at x, z; pass the water surface
        /// where it is higher). Always returns a layout; check <see cref="Problem"/>.
        /// </summary>
        public static RopewayLayout Plan(RopewayType type, IReadOnlyList<(float x, float z)> stations, Func<float, float, float> ground)
        {
            var points = new List<RopewayWaypoint>();
            if (stations != null)
            {
                foreach ((float x, float z) in stations) points.Add(new RopewayWaypoint(x, z, true));
            }

            return Plan(type, points, ground);
        }

        /// <summary>
        /// Lays a line out through points (issue #1144): stations, and bends
        /// between them, in order; the first and last must be stations. At a
        /// bend the line turns on a tower with deflection sheaves when the turn
        /// is within <see cref="RopewayType.MaxTowerTurnDegrees"/>, otherwise at
        /// an angle station without passengers, up to
        /// <see cref="RopewayType.MaxAngleStationTurnDegrees"/>. Between the
        /// points the rope runs straight, on towers where the ground needs them.
        /// Always returns a layout; check <see cref="Problem"/>.
        /// </summary>
        public static RopewayLayout Plan(RopewayType type, IReadOnlyList<RopewayWaypoint> points, Func<float, float, float> ground)
        {
            var layout = new RopewayLayout();
            if (type == null)
            {
                layout.Problem = Translations.Mark("Unknown cable car type.");
                return layout;
            }

            int stations = 0;
            if (points != null)
            {
                foreach (RopewayWaypoint p in points) if (p.Station) stations++;
            }

            if (points == null || stations < 2)
            {
                layout.Problem = Translations.Mark("A cable car needs at least two stations.");
                return layout;
            }

            if (!points[0].Station || !points[points.Count - 1].Station)
            {
                // TRANSLATORS: why a cable car cannot be built: its first or last point is a bend, not a station; shown by the cursor in the cable car tool, and by the console.
                layout.Problem = Translations.Mark("A cable car line starts and ends at a station.");
                return layout;
            }

            if (stations > type.MaxStations)
            {
                layout.Problem = Translations.Mark("Too many stations for this cable car.");
                return layout;
            }

            int n = points.Count;
            var section = new int[n];
            for (int i = 1; i < n; i++)
            {
                section[i] = section[i - 1] + (points[i - 1].Station && i - 1 > 0 ? 1 : 0);
            }

            // What stands at each bend: a turning tower or an angle station, as its turn needs.
            var angle = new bool[n];
            float towerTurn = (float)(Math.Max(0f, type.MaxTowerTurnDegrees) * Math.PI / 180.0);
            float angleTurn = (float)(Math.Max(0f, type.MaxAngleStationTurnDegrees) * Math.PI / 180.0);
            for (int i = 1; i + 1 < n; i++)
            {
                float turn = Turn((points[i - 1].X, points[i - 1].Z), (points[i].X, points[i].Z), (points[i + 1].X, points[i + 1].Z));
                if (points[i].Station)
                {
                    if (turn > 0.5f * Math.PI)
                    {
                        // A station turns the rope round a wheel; a hairpin back the way it came is not on.
                        layout.Fail(Translations.Mark("The line turns back on itself at a station."), section[i + 1]);
                        return layout;
                    }

                    continue;
                }

                if (turn <= towerTurn + 1e-4f)
                {
                    continue;
                }

                if (angleTurn <= 0f)
                {
                    layout.Fail(towerTurn > 0f
                        // TRANSLATORS: why a cable car cannot be built: a bend turns more than its towers can, and this kind of lift has no angle stations (a station where the line turns, without passengers); shown by the cursor in the cable car tool, and by the console.
                        ? Translations.Mark("Too sharp a turn for this lift's towers, and it has no angle stations.")
                        // TRANSLATORS: why a ski lift cannot be built: it was given a bend; shown by the cursor in the cable car tool, and by the console.
                        : Translations.Mark("This lift runs straight from station to station: it cannot turn."), section[i]);
                    return layout;
                }

                if (turn > angleTurn + 1e-4f)
                {
                    // TRANSLATORS: why a cable car cannot be built: a bend turns more than an angle station (a station where the line turns, without passengers) can; shown by the cursor in the cable car tool, and by the console.
                    layout.Fail(Translations.Mark("The line turns too sharply for an angle station."), section[i]);
                    return layout;
                }

                angle[i] = true;
            }

            // The legs between the points, and the sections between stations.
            float total = 0f, sectionLength = 0f;
            float apron = type.StationLength * 0.5f;
            for (int i = 0; i + 1 < n; i++)
            {
                float dx = points[i + 1].X - points[i].X, dz = points[i + 1].Z - points[i].Z;
                float length = (float)Math.Sqrt(dx * dx + dz * dz);
                bool startBuilding = points[i].Station || angle[i], endBuilding = points[i + 1].Station || angle[i + 1];
                float least = (startBuilding ? apron : 0f) + (endBuilding ? apron : 0f) + Step;
                if (length < 1f || (!(points[i].Station && points[i + 1].Station) && length < least))
                {
                    // TRANSLATORS: why a cable car cannot be built: a bend clicked too near a station or another bend; shown by the cursor in the cable car tool, and by the console.
                    layout.Fail(Translations.Mark("A bend is too close to a station or another bend."), section[i + 1]);
                    return layout;
                }

                if (length > MaxSectionMetres)
                {
                    layout.Fail(Translations.Mark("Two stations are too far apart."), section[i + 1]);
                    return layout;
                }

                total += length;
                sectionLength += length;
                if (points[i + 1].Station)
                {
                    if (sectionLength < type.MinStationSpacing)
                    {
                        layout.Fail(Translations.Mark("Two stations are too close together."), section[i + 1]);
                        return layout;
                    }

                    if (sectionLength > MaxSectionMetres)
                    {
                        layout.Fail(Translations.Mark("Two stations are too far apart."), section[i + 1]);
                        return layout;
                    }

                    sectionLength = 0f;
                }
            }

            if (type.MaxLengthMetres > 0f && total > type.MaxLengthMetres)
            {
                layout.Fail(Translations.Mark("The line is too long for this lift."), 0);
                return layout;
            }

            float startY = ground(points[0].X, points[0].Z) + type.StationRopeHeight;
            layout.Supports.Add(new RopewaySupport(points[0].X, startY, points[0].Z, true));
            float metres = 0f;
            int angles = 0;
            for (int i = 0; i + 1 < n; i++)
            {
                RopewayWaypoint a = points[i], b = points[i + 1];
                bool startBuilding = a.Station || angle[i];
                bool endBuilding = b.Station || angle[i + 1];
                float endGround = ground(b.X, b.Z);
                string problem = null;
                bool laid = false;
                if (endBuilding)
                {
                    problem = layout.PlanLeg(type, (a.X, a.Z), (b.X, b.Z), startY, startBuilding, endGround + type.StationRopeHeight, true, ground, ref metres);
                    laid = problem == null;
                    startY = endGround + type.StationRopeHeight;
                }
                else
                {
                    // A tower at the bend: the lowest of the heights a tower may have from which the rope reaches it.
                    int keep = layout.Supports.Count;
                    float before = metres;
                    for (float h = type.TowerHeight; h <= type.MaxTowerHeight + 0.01f && !laid; h += TowerStep)
                    {
                        metres = before;
                        problem = layout.PlanLeg(type, (a.X, a.Z), (b.X, b.Z), startY, startBuilding, endGround + h, false, ground, ref metres);
                        laid = problem == null;
                        if (laid)
                        {
                            startY = endGround + h;
                        }
                        else
                        {
                            layout.Supports.RemoveRange(keep, layout.Supports.Count - keep);
                        }
                    }
                }

                if (!laid)
                {
                    layout.Fail(problem ?? Translations.Mark("The ground is too steep or rough for the rope here."), section[i + 1]);
                    return layout;
                }

                // The leg's end: a station, an angle station or a tower turning the line.
                bool turning = !endBuilding && Turn((a.X, a.Z), (b.X, b.Z), i + 2 < n ? (points[i + 2].X, points[i + 2].Z) : (b.X, b.Z)) > 1e-3f;
                layout.Supports.Add(new RopewaySupport(b.X, startY, b.Z, b.Station, angle[i + 1], turning));
                if (angle[i + 1])
                {
                    angles++;
                }

                if (b.Station)
                {
                    layout.SectionMetres.Add(metres);
                    layout.SectionAngleStations.Add(angles);
                    metres = 0f;
                    angles = 0;
                }
            }

            return layout;
        }

        static float Turn((float x, float z) a, (float x, float z) b, (float x, float z) c)
        {
            if ((Math.Abs(c.x - b.x) < 1e-6f && Math.Abs(c.z - b.z) < 1e-6f) || (Math.Abs(b.x - a.x) < 1e-6f && Math.Abs(b.z - a.z) < 1e-6f))
            {
                return 0f;
            }

            double h1 = Math.Atan2(b.x - a.x, b.z - a.z), h2 = Math.Atan2(c.x - b.x, c.z - b.z);
            double d = Math.Abs(h2 - h1) % (2 * Math.PI);
            return (float)(d > Math.PI ? 2 * Math.PI - d : d);
        }

        void Fail(string problem, int section)
        {
            Problem = problem;
            ProblemSection = section;
        }

        // A support in the leg's own frame: s metres along it, rope height y.
        struct Point
        {
            public float S;
            public float Y;
        }

        /// <summary>
        /// The towers of one straight leg from a (its rope at <paramref name="startY"/>, already laid) to b (its
        /// rope at <paramref name="endY"/>, not added), with the rope's metres added to <paramref name="metres"/>.
        /// A station of either kind at an end brings the rope down to its platform; a tower does not. Null when
        /// it is laid, else why not.
        /// </summary>
        string PlanLeg(RopewayType type, (float x, float z) a, (float x, float z) b, float startY, bool startBuilding, float endY, bool endBuilding,
            Func<float, float, float> ground, ref float metres)
        {
            float dx = b.x - a.x, dz = b.z - a.z;
            float length = (float)Math.Sqrt(dx * dx + dz * dz);
            float ux = dx / length, uz = dz / length;
            float GroundAt(float s) => ground(a.x + ux * s, a.z + uz * s);

            var start = new Point { S = 0f, Y = startY };
            var end = new Point { S = length, Y = endY };

            // Inside a station the rope is at the platform; on the way in it comes down to it.
            float apron = type.StationLength * 0.5f;
            float FromStation(float s) => Math.Min(startBuilding ? s : float.MaxValue, endBuilding ? length - s : float.MaxValue);
            bool Clear(Point p, Point q)
            {
                float span = q.S - p.S;
                if (span > type.MaxSpanMetres + 0.01f || Math.Abs(q.Y - p.Y) > span * type.MaxGradient)
                {
                    return false;
                }

                float sag = type.SagRatio * span;
                int samples = Math.Max(2, (int)Math.Ceiling(span / Step));
                for (int k = 1; k < samples; k++)
                {
                    float t = k / (float)samples;
                    float s = p.S + span * t;
                    float fromStation = FromStation(s);
                    if (fromStation < apron)
                    {
                        continue;
                    }

                    float rope = p.Y + (q.Y - p.Y) * t - 4f * sag * t * (1f - t);
                    if (rope - GroundAt(s) < RequiredClearance(type, fromStation))
                    {
                        return false;
                    }
                }

                return true;
            }

            Point at = start;
            for (int guard = 0; guard < 4096; guard++)
            {
                if (Clear(at, end))
                {
                    metres += Distance(at, end);
                    return null;
                }

                // A tower the rope can go on from to the leg's end comes first: a tower that is
                // only the furthest on can leave the last stretch too short and too steep to reach
                // the station from (a flat 400 m section, where the first tower stood 40 m from the end).
                // Failing that, the furthest place on for a tower of ordinary height, as short as it can
                // be there; only where none will do, the furthest for a taller one.
                bool found = false;
                Point next = default;
                float far = Math.Min(at.S + type.MaxSpanMetres, length - (endBuilding ? apron : 0f) - Step);
                for (int finishing = 1; finishing >= 0 && !found; finishing--)
                {
                    for (int pass = 0; pass < 2 && !found; pass++)
                    {
                        float tallest = pass == 0 ? Math.Min(type.MaxTowerHeight, type.TowerHeight + OrdinaryTowerExtra) : type.MaxTowerHeight;
                        for (float s = (float)Math.Floor(far / Step) * Step; s >= at.S + Step && !found; s -= Step)
                        {
                            float g = GroundAt(s);
                            for (float h = type.TowerHeight; h <= tallest + 0.01f; h += TowerStep)
                            {
                                var p = new Point { S = s, Y = g + h };
                                if (Clear(at, p) && (finishing == 0 || Clear(p, end)))
                                {
                                    next = p;
                                    found = true;
                                    break;
                                }
                            }
                        }
                    }
                }

                if (!found)
                {
                    return NoRopeProblem(type, length, GroundAt);
                }

                metres += Distance(at, next);
                Supports.Add(new RopewaySupport(a.x + ux * next.S, next.Y, a.z + uz * next.S, false));
                at = next;
            }

            return NoRopeProblem(type, length, GroundAt);
        }

        /// <summary>
        /// Why no rope fits a section: the ground when it varies, otherwise (level ground
        /// is not rough) the stations' spacing for this cable car's rope (issue #1159).
        /// </summary>
        static string NoRopeProblem(RopewayType type, float length, Func<float, float> groundAt)
        {
            float low = float.MaxValue, high = float.MinValue;
            for (float s = 0f; s <= length; s += Step)
            {
                float g = groundAt(s);
                low = Math.Min(low, g);
                high = Math.Max(high, g);
            }

            return high - low < type.MinClearance
                ? Translations.Mark("The rope cannot be strung between these stations: try them further apart or closer together.")
                : Translations.Mark("The ground is too steep or rough for the rope here.");
        }

        static float Distance(Point p, Point q)
        {
            float s = q.S - p.S, y = q.Y - p.Y;
            return (float)Math.Sqrt(s * s + y * y);
        }
    }

    /// <summary>
    /// A cable car line in motion: the cabins go round and round, out on one
    /// rope and back on the other, so where each is follows from the clock
    /// alone (nothing to save). Also the line as passengers see it, for the
    /// journey planner.
    /// </summary>
    public sealed class RopewayRun
    {
        struct Piece
        {
            public RopewaySupport From;
            public RopewaySupport To;
            public float Seconds;
            public float Sag;
        }

        readonly List<Piece> m_Pieces = new List<Piece>();
        readonly RopewayType m_Type;

        /// <summary>Seconds for a cabin to go all the way round.</summary>
        public float CycleSeconds { get; }

        /// <summary>Cabins on the rope.</summary>
        public int Cabins { get; }

        public RopewayRun(RopewayType type, IReadOnlyList<RopewaySupport> supports)
        {
            m_Type = type;
            if (type == null || supports == null || supports.Count < 2)
            {
                return;
            }

            var outward = new List<RopewaySupport>(supports);
            var back = new List<RopewaySupport>(supports);
            back.Reverse();
            AddDirection(outward);
            AddDirection(back);
            float total = 0f;
            foreach (Piece p in m_Pieces) total += p.Seconds;
            CycleSeconds = total;
            Cabins = type.CabinIntervalSeconds > 0 ? Math.Max(2, (int)(total / type.CabinIntervalSeconds)) : 0;
        }

        // One way along the supports, on the right-hand rope: through each station slowly, along each span at line speed.
        void AddDirection(List<RopewaySupport> s)
        {
            float half = m_Type.RopeGauge * 0.5f, apron = m_Type.StationLength * 0.5f;
            RopewaySupport Offset(RopewaySupport p, float ux, float uz, float along) =>
                new RopewaySupport(p.X + uz * half + ux * along, p.Y, p.Z - ux * half + uz * along, p.Station);

            RopewaySupport? previous = null;
            for (int i = 0; i < s.Count; i++)
            {
                // Direction in and out of this support.
                int a = Math.Max(0, i - 1), b = Math.Min(s.Count - 1, i + 1);
                float dx = s[b].X - s[a].X, dz = s[b].Z - s[a].Z;
                float len = (float)Math.Sqrt(dx * dx + dz * dz);
                float ux = len > 0f ? dx / len : 0f, uz = len > 0f ? dz / len : 1f;
                RopewaySupport entry = s[i].Station ? Offset(s[i], ux, uz, -apron) : Offset(s[i], ux, uz, 0f);
                RopewaySupport exit = s[i].Station ? Offset(s[i], ux, uz, apron) : entry;
                if (s[i].Angle && i > 0 && i + 1 < s.Count)
                {
                    // Round an angle station (#1144): in along the span before it, out along the one after, round the bullwheel on rails.
                    float ix = s[i].X - s[i - 1].X, iz = s[i].Z - s[i - 1].Z, ox = s[i + 1].X - s[i].X, oz = s[i + 1].Z - s[i].Z;
                    float il = (float)Math.Sqrt(ix * ix + iz * iz), ol = (float)Math.Sqrt(ox * ox + oz * oz);
                    if (il > 0f && ol > 0f)
                    {
                        entry = Offset(s[i], ix / il, iz / il, -apron);
                        exit = Offset(s[i], ox / ol, oz / ol, apron);
                    }

                    if (previous.HasValue)
                    {
                        float hx = entry.X - previous.Value.X, hz = entry.Z - previous.Value.Z, hy = entry.Y - previous.Value.Y;
                        float horizontal = (float)Math.Sqrt(hx * hx + hz * hz);
                        m_Pieces.Add(new Piece { From = previous.Value, To = entry, Seconds = Math.Max(0.1f, (float)Math.Sqrt(horizontal * horizontal + hy * hy) / m_Type.LineSpeed), Sag = m_Type.SagRatio * horizontal });
                    }

                    m_Pieces.Add(new Piece { From = entry, To = exit, Seconds = m_Type.AngleSeconds });
                    previous = exit;
                    continue;
                }

                if (previous.HasValue)
                {
                    float hx = entry.X - previous.Value.X, hz = entry.Z - previous.Value.Z, hy = entry.Y - previous.Value.Y;
                    float horizontal = (float)Math.Sqrt(hx * hx + hz * hz);
                    float metres = (float)Math.Sqrt(horizontal * horizontal + hy * hy);
                    m_Pieces.Add(new Piece { From = previous.Value, To = entry, Seconds = Math.Max(0.1f, metres / m_Type.LineSpeed), Sag = m_Type.SagRatio * horizontal });
                }

                if (s[i].Station)
                {
                    if (i == 0)
                    {
                        // The terminus was passed at the end of the other direction.
                        previous = exit;
                        continue;
                    }

                    // At the far end the cabin goes round the bullwheel, across to the other rope where it set off.
                    bool last = i == s.Count - 1;
                    RopewaySupport leave = last ? Offset(s[i], -ux, -uz, apron) : exit;
                    m_Pieces.Add(new Piece { From = entry, To = leave, Seconds = m_Type.StationSeconds });
                    previous = last ? (RopewaySupport?)null : exit;
                }
                else
                {
                    previous = entry;
                }
            }
        }

        /// <summary>
        /// Where cabin <paramref name="cabin"/> is after <paramref name="seconds"/>
        /// of running, and which way it
        /// faces (radians about the vertical, 0 along +Z).
        /// </summary>
        public bool CabinAt(int cabin, double seconds, out float x, out float y, out float z, out float yaw)
        {
            x = y = z = yaw = 0f;
            if (Cabins <= 0 || CycleSeconds <= 0f || m_Pieces.Count == 0)
            {
                return false;
            }

            double spacing = CycleSeconds / Cabins;
            double t = (seconds + cabin * spacing) % CycleSeconds;
            if (t < 0)
            {
                t += CycleSeconds;
            }

            foreach (Piece p in m_Pieces)
            {
                if (t > p.Seconds)
                {
                    t -= p.Seconds;
                    continue;
                }

                float f = (float)(t / p.Seconds);
                x = p.From.X + (p.To.X - p.From.X) * f;
                z = p.From.Z + (p.To.Z - p.From.Z) * f;
                y = p.From.Y + (p.To.Y - p.From.Y) * f - 4f * p.Sag * f * (1f - f);
                yaw = (float)Math.Atan2(p.To.X - p.From.X, p.To.Z - p.From.Z);
                return true;
            }

            return false;
        }

        /// <summary>
        /// The line as passengers see it: out through the stations and back
        /// (a two-way line), each section at line speed plus the time through
        /// the station at its end.
        /// </summary>
        public static TransitGraph.Line GraphLine(int lineId, RopewayType type, IReadOnlyList<long> stationKeys, IReadOnlyList<float> sectionMetres, int headwaySeconds) =>
            GraphLine(lineId, type, stationKeys, sectionMetres, null, headwaySeconds);

        /// <summary>
        /// The line as passengers see it, each section also the time round its
        /// angle stations without passengers (<paramref name="sectionAngleStations"/>,
        /// issue #1144; null for none).
        /// </summary>
        public static TransitGraph.Line GraphLine(int lineId, RopewayType type, IReadOnlyList<long> stationKeys, IReadOnlyList<float> sectionMetres,
            IReadOnlyList<int> sectionAngleStations, int headwaySeconds)
        {
            var def = new TransitLine { Id = lineId, Mode = TransitMode.CableCar, Shape = LineShape.TwoWay, VehicleType = type.Id };
            def.Outbound.AddRange(stationKeys);
            var seconds = new List<float>();
            var metres = new List<float>();
            int n = sectionMetres.Count;
            for (int i = 0; i < n; i++)
            {
                metres.Add(sectionMetres[i]);
            }

            for (int i = n - 1; i >= 0; i--)
            {
                metres.Add(sectionMetres[i]);
            }

            for (int k = 0; k < metres.Count; k++)
            {
                int section = k < n ? k : 2 * n - 1 - k;
                int angles = sectionAngleStations != null && section < sectionAngleStations.Count ? sectionAngleStations[section] : 0;
                seconds.Add(metres[k] / type.LineSpeed + type.StationSeconds + angles * type.AngleSeconds);
            }

            return TransitGraph.Line.Of(def, seconds, metres, headwaySeconds);
        }
    }
}
