using System;
using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Air;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Sky;
using OpenSquare.Core.Terrain;
using OpenSquare.Simulation.Traffic;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Transport
{
    /// <summary>
    /// The planes of the game in progress (issue #220): the
    /// <see cref="AirTraffic"/> the <see cref="AirTrafficSystem"/> flies, the
    /// airports it reads them from and the plane types on offer. The airports
    /// (#219) report themselves by setting <see cref="Source"/>; until they
    /// do, nothing flies. Saved by <see cref="AirTrafficSaveSection"/>.
    /// Views read <see cref="Traffic"/> and <see cref="Airfields"/> only.
    /// </summary>
    public static class AirTrafficSession
    {
        static readonly List<Airfield> s_Airfields = new List<Airfield>();
        static TerrainMap s_Map;

        /// <summary>The planes.</summary>
        public static AirTraffic Traffic { get; } = new AirTraffic();

        /// <summary>
        /// Where the airports come from instead of the city's airports (the
        /// <see cref="AirportSystem"/>'s book, #219): a mod's, a test's. Null
        /// (the default): the city's airports.
        /// </summary>
        public static IAirfieldSource Source { get; set; }

        /// <summary>The source the planes fly from in <paramref name="world"/>: <see cref="Source"/>, or the city's airports.</summary>
        public static IAirfieldSource SourceIn(World world) => Source ?? AirportSystem.Of(world)?.Book;

        /// <summary>The airports as last read from <see cref="Source"/>, by id.</summary>
        public static IReadOnlyList<Airfield> Airfields => s_Airfields;

        /// <summary>The plane types on offer today, by key.</summary>
        public static List<AircraftType> Types { get; private set; } = new List<AircraftType>();

        /// <summary>Changes whenever <see cref="Airfields"/> is read again.</summary>
        public static int Version { get; private set; }

        static int s_SourceVersion = int.MinValue;
        static IAirfieldSource s_ReadFrom;
        static AssetCatalog s_TypesCatalog;
        static long s_TypesDay = long.MinValue;

        /// <summary>The airport with that id among <see cref="Airfields"/>, or null.</summary>
        public static Airfield Find(long id)
        {
            foreach (Airfield f in s_Airfields)
            {
                if (f.Id == id) return f;
            }

            return null;
        }

        /// <summary>Reads the airports again from <paramref name="source"/> when it or its version changed; true when it did.</summary>
        public static bool Refresh(IAirfieldSource source)
        {
            int version = source?.Version ?? int.MinValue;
            if (ReferenceEquals(source, s_ReadFrom) && version == s_SourceVersion) return false;
            s_ReadFrom = source;
            s_SourceVersion = version;
            s_Airfields.Clear();
            source?.GetAirfields(s_Airfields);
            s_Airfields.Sort((a, b) => a.Id.CompareTo(b.Id));
            if (source is AirportBook book) LimitAircraft(book);
            Version++;
            return true;
        }

        /// <summary>
        /// The city's airports take the airliners their type and runway are
        /// built for (<see cref="Airports.LargestAircraft"/> and those smaller,
        /// #219), so the planes that land are the ones its capacity counts.
        /// </summary>
        static void LimitAircraft(AirportBook book)
        {
            foreach (Airfield f in s_Airfields)
            {
                Airport airport = book.Find((int)f.Id);
                // An airport of parts says itself what it takes (Airfield.Admits, issue #1415).
                if (airport?.Type == null || airport.Plan != null || f.Aircraft.Count > 0) continue;
                AircraftCategory largest = Airports.LargestAircraft(airport.Type, (int)System.Math.Round(airport.Runway.LengthM), airport.Runway.Elevation);
                if (largest == null)
                {
                    f.Aircraft.Add(string.Empty); // no plane's id: none lands there
                    continue;
                }

                foreach (AircraftCategory c in Airports.Aircraft)
                {
                    if (c.Class <= largest.Class) f.Aircraft.Add(c.AssetId);
                }
            }
        }

        /// <summary>The plane types offered on a calendar day (looked again at once a day and when the catalog changes).</summary>
        public static List<AircraftType> TypesOn(long calendarMs)
        {
            long day = GameCalendar.DayNumber(calendarMs);
            if (!ReferenceEquals(AssetCatalog.Current, s_TypesCatalog) || day != s_TypesDay)
            {
                s_TypesCatalog = AssetCatalog.Current;
                s_TypesDay = day;
                List<AircraftType> types = AircraftType.FromCatalog(AssetCatalog.Current, calendarMs);
                // Keep the same list while nothing changed, so the traffic need not look them up again.
                if (!SameKeys(types, Types)) Types = types;
            }

            return Types;
        }

        static bool SameKeys(List<AircraftType> a, List<AircraftType> b)
        {
            if (a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; i++)
            {
                if (a[i].Key != b[i].Key) return false;
            }

            return true;
        }

        static readonly List<Airfield> s_AirspaceFields = new List<Airfield>();

        /// <summary>
        /// The airspace between the airports of <paramref name="world"/> as
        /// they are now (issue #955): their approach and climb paths at their
        /// height levels, for the balloons, airships and helicopters to keep
        /// clear of. Read straight from the airports (built again only when
        /// they change; the planes' own book, which is the same for the same
        /// airports), not from the planes' last step, so a game just loaded
        /// or joined reads the same. Null without a map.
        /// </summary>
        public static AirspaceBook AirspaceIn(World world)
        {
            if (!MapSession.HasMap) return null;
            s_AirspaceFields.Clear();
            SourceIn(world)?.GetAirfields(s_AirspaceFields);
            MapDefinition map = MapSession.Current.Definition;
            Traffic.UpdateAirspace(s_AirspaceFields, new FlightBounds(map.Min.x, map.Min.y, map.Max.x, map.Max.y));
            return Traffic.Airspace;
        }

        /// <summary>Starts afresh when another map opened (a new game); a loaded game's section has set the state already.</summary>
        public static void FollowMap()
        {
            TerrainMap map = MapSession.HasMap ? MapSession.Current : null;
            if (map != s_Map) Reset();
        }

        /// <summary>No planes (a new game, a save without the section, tests).</summary>
        public static void Reset()
        {
            Traffic.Clear();
            AirportNoiseSession.Gate.Clear();
            Loaded();
        }

        /// <summary>Marks the loaded state as belonging to the map now open (called by the save section); the noise contours follow its movement logs.</summary>
        public static void Loaded()
        {
            s_Map = MapSession.HasMap ? MapSession.Current : null;
            AirportNoiseSession.MarkDirty();
        }

        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Source = null;
            s_ReadFrom = null;
            s_SourceVersion = int.MinValue;
            s_Airfields.Clear();
            Types = new List<AircraftType>();
            s_TypesCatalog = null;
            s_TypesDay = long.MinValue;
            Version = 0;
            s_AirspaceFields.Clear();
            Traffic.Clear();
            s_Map = null;
        }
    }

    /// <summary>
    /// Flies the planes (issue #220, docs/TRANSIT.md "Flights"): every tick,
    /// <see cref="SimConstants.TickSeconds"/> of the movement clock, so planes
    /// move at their true speed beside the traffic. Reads the airports from
    /// <see cref="AirTrafficSession.Source"/>, the planes on offer from the
    /// catalog (by date), the map's edge for the air routes and the hour's
    /// mean wind for the runways' direction (all saved or derived from saved
    /// state, so a loaded game flies the same). Runs before the noise, which
    /// hears the flight paths (<see cref="AirTraffic.NoiseLines"/>); a changed
    /// airport rebuilds the noise layers.
    /// </summary>
    [UpdateInGroup(typeof(SimulationTickGroup))]
    [UpdateBefore(typeof(NoiseSystem))]
    public sealed partial class AirTrafficSystem : SystemBase
    {
        AirportBook m_ChargedBook;
        Action<Aircraft> m_Landed;

        protected override void OnCreate()
        {
            RequireForUpdate<SimClock>();
        }

        protected override void OnUpdate()
        {
            AirTrafficSession.FollowMap();
            if (!MapSession.HasMap)
            {
                return;
            }

            // Airports still being built have no flights (#570): the book knows today before the flights read it.
            SimClock clock = SystemAPI.GetSingleton<SimClock>();
            AirportBook book = AirportSystem.Of(World)?.Book;
            book?.Advance(clock.DayNumber);

            IAirfieldSource source = AirTrafficSession.SourceIn(World);
            if (AirTrafficSession.Refresh(source))
            {
                // The flight paths are heard where the runways are now.
                NoiseSession.Stale = true;
                AirportNoiseSession.MarkDirty();
            }

            AirTraffic traffic = AirTrafficSession.Traffic;
            // No source yet (the airports not set up): keep what was loaded rather than drop every plane.
            if (source == null || (AirTrafficSession.Airfields.Count == 0 && traffic.IsEmpty))
            {
                return;
            }

            traffic.Seed = clock.WorldSeed;

            // The city's curfew and movement cap (#1422): the planes keep to them, and the contours follow them.
            if (AirportNoiseSession.Refresh(clock.CalendarMs)) NoiseSession.Stale = true;
            // The sort hubs' express firms come and go by the airport, the day and the curfew (#1421); the flights read a change in the next step.
            book?.StepIntegrators(AirportNoiseSession.Curfew);
            // A drawn plane carries the goods of the real flights it stands for: the economy's day is the calendar's.
            traffic.StandsFor = Core.Transit.TransitSampling.Factor(clock.CalendarMsPerTick, 1);
            traffic.Gate = AirportNoiseSession.Gate;
            // The day's quieter hours bring fewer planes, and each movement is logged by its hour (#1436).
            traffic.ArrivalShare = AirportNoiseSession.ArrivalShare;
            traffic.HourOfDay = AirportNoiseSession.HourOfDay;

            // Landing fees and passenger charges, booked as each plane lands at one of the city's airports (#570), for the real flights it stands for (#1782).
            if (!ReferenceEquals(book, m_ChargedBook))
            {
                m_ChargedBook = book;
                m_Landed = book == null ? null : (Action<Aircraft>)(a => AirportCharges.Book(book, EconomySession.Current?.Budget, a, AirportCharges.RealFlightsMilli(book, a)));
            }

            traffic.Landed = ReferenceEquals(source, book) ? m_Landed : null;
            // Air traffic control (#1418): the city's airports hold, divert and keep planes on the ground in the map's weather and at night.
            AtcGate gate = ReferenceEquals(source, book) ? AirportSystem.Of(World)?.Gate : null;
            if (gate != null)
            {
                gate.Weather = WeatherReport.HasWeather ? AtcWeather.From(WeatherReport.Current) : AtcWeather.Fine;
                gate.IsNight = SkySession.SkyAt(clock.CalendarMs).IsNight;
                traffic.DivertAfterS = AerodromeRules.Current.Atc.DivertAfterMin * 60.0;
            }

            traffic.RunwayGate = gate;
            MapDefinition map = MapSession.Current.Definition;
            float2 min = map.Min, max = map.Max;
            var bounds = new FlightBounds(min.x, min.y, max.x, max.y);
            // The hour's mean wind, saved with the weather (not its gusts, which views add).
            WindSample wind = WeatherReport.HasWeather ? new WindSample(WeatherReport.Current.WindSpeed, WeatherReport.Current.WindFrom) : WindField.Calm;
            int logs = traffic.LogsPublished;
            traffic.Step(SimConstants.TickSeconds, AirTrafficSession.Airfields, AirTrafficSession.TypesOn(clock.CalendarMs), bounds,
                wind.UpwindX, wind.UpwindZ, wind.Speed);
            if (traffic.LogsPublished != logs)
            {
                // The contours follow the movements logged.
                AirportNoiseSession.MarkDirty();
                NoiseSession.Stale = true;
            }
        }
    }
}
