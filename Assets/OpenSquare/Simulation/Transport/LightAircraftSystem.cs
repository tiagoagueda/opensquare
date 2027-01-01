using System;
using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Air;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Sky;
using OpenSquare.Core.Terrain;
using OpenSquare.Simulation.Traffic;
using Unity.Entities;

namespace OpenSquare.Simulation.Transport
{
    /// <summary>
    /// The light aircraft of the game in progress (issue #1430): the
    /// <see cref="LightTraffic"/> the <see cref="LightAircraftSystem"/> flies
    /// beside <see cref="AirTrafficSession.Traffic"/>, and the types on offer.
    /// Saved by <see cref="LightAircraftSaveSection"/>. Views read
    /// <see cref="Traffic"/> only.
    /// </summary>
    public static class LightAircraftSession
    {
        static TerrainMap s_Map;
        static AssetCatalog s_Catalog;
        static long s_Day = long.MinValue;

        /// <summary>The light aircraft.</summary>
        public static LightTraffic Traffic { get; } = new LightTraffic();

        /// <summary>The types on offer today, by key.</summary>
        public static List<LightAircraftType> Types { get; private set; } = new List<LightAircraftType>();

        /// <summary>The types offered on a calendar day (looked up again once a day and when the catalog changes); the same list while nothing changed.</summary>
        public static List<LightAircraftType> TypesOn(long calendarMs)
        {
            long day = GameCalendar.DayNumber(calendarMs);
            if (ReferenceEquals(AssetCatalog.Current, s_Catalog) && day == s_Day) return Types;
            bool sameCatalog = ReferenceEquals(AssetCatalog.Current, s_Catalog);
            s_Catalog = AssetCatalog.Current;
            s_Day = day;
            List<LightAircraftType> types = LightAircraftType.FromCatalog(AssetCatalog.Current, calendarMs);
            bool same = sameCatalog && types.Count == Types.Count;
            for (int i = 0; same && i < types.Count; i++) same = types[i].Key == Types[i].Key;
            if (!same)
            {
                Types = types;
                AirportNoiseSession.MarkDirty();
            }

            return Types;
        }

        /// <summary>The light aircraft an airport's noise contours hear, or null for none.</summary>
        public static LightNoiseSource NoiseOf(Airfield f, IReadOnlyList<AircraftType> airliners, AirportCurfew curfew, long calendarMs, Func<Runway, double> fromAShare) =>
            LightNoiseSource.Of(f, TypesOn(calendarMs), airliners, curfew, AerodromeRules.Current, fromAShare);

        /// <summary>The airliners ask it for their runways, from before their first step.</summary>
        public static void Attach()
        {
            Traffic.Air = AirTrafficSession.Traffic;
            AirTrafficSession.Traffic.RunwayOccupancy = Traffic;
        }

        /// <summary>Starts afresh when another map opened; a loaded game's section has set the state already.</summary>
        public static void FollowMap()
        {
            TerrainMap map = MapSession.HasMap ? MapSession.Current : null;
            if (map != s_Map) Reset();
        }

        /// <summary>None (a new game, a save without the section, tests).</summary>
        public static void Reset()
        {
            Traffic.Clear();
            s_Map = MapSession.HasMap ? MapSession.Current : null;
        }

        /// <summary>Marks the loaded state as belonging to the map now open (called by the save section).</summary>
        public static void Loaded() => s_Map = MapSession.HasMap ? MapSession.Current : null;

        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Traffic.Clear();
            Traffic.Landed = null;
            Traffic.Refuelled = null;
            Types = new List<LightAircraftType>();
            s_Catalog = null;
            s_Day = long.MinValue;
            s_Map = null;
        }
    }

    /// <summary>
    /// Flies the light aircraft (issue #1430; docs/AVIATION.md "Light
    /// aircraft") every tick, right after the airliners, on their clock and at
    /// their airports: by day, in the rules' hours and in weather to fly by
    /// sight. Their landing fees and fuel are booked at the city's airports.
    /// </summary>
    [UpdateInGroup(typeof(SimulationTickGroup))]
    [UpdateAfter(typeof(AirTrafficSystem))]
    [UpdateBefore(typeof(NoiseSystem))]
    public sealed partial class LightAircraftSystem : SystemBase
    {
        AirportBook m_ChargedBook;
        Action<LightAircraft, bool> m_Landed;
        Action<LightAircraft, double> m_Refuelled;

        protected override void OnCreate()
        {
            RequireForUpdate<SimClock>();
            LightAircraftSession.Attach();
        }

        protected override void OnUpdate()
        {
            LightAircraftSession.FollowMap();
            if (!MapSession.HasMap) return;
            IAirfieldSource source = AirTrafficSession.SourceIn(World);
            LightTraffic light = LightAircraftSession.Traffic;
            // No airports yet: keep what was loaded rather than drop every aircraft.
            if (source == null || (AirTrafficSession.Airfields.Count == 0 && light.IsEmpty)) return;

            SimClock clock = SystemAPI.GetSingleton<SimClock>();
            AirportBook book = AirportSystem.Of(World)?.Book;
            if (!ReferenceEquals(book, m_ChargedBook))
            {
                m_ChargedBook = book;
                // They fly on the airliners' clock, so each stands for as many real ones as a plane does (#1782).
                m_Landed = book == null ? null : (Action<LightAircraft, bool>)((a, touch) => LightCharges.BookLanding(book, EconomySession.Current?.Budget, a, touch, AirTrafficSession.Traffic.StandsFor));
                m_Refuelled = book == null ? null : (Action<LightAircraft, double>)((a, litres) => LightCharges.BookFuel(book, EconomySession.Current?.Budget, a, litres, AirTrafficSession.Traffic.StandsFor));
            }

            bool own = ReferenceEquals(source, book);
            light.Landed = own ? m_Landed : null;
            light.Refuelled = own ? m_Refuelled : null;

            AerodromeRules rules = AerodromeRules.Current;
            AtcWeather weather = WeatherReport.HasWeather ? AtcWeather.From(WeatherReport.Current) : AtcWeather.Fine;
            bool open = rules.LightWeather(weather) && rules.LightHour((int)(GameCalendar.ToDate(clock.CalendarMs).Hour % 24)) && !SkySession.SkyAt(clock.CalendarMs).IsNight;
            MapDefinition map = MapSession.Current.Definition;
            var bounds = new FlightBounds(map.Min.x, map.Min.y, map.Max.x, map.Max.y);
            light.Step(SimConstants.TickSeconds, AirTrafficSession.Traffic, AirTrafficSession.Airfields, LightAircraftSession.TypesOn(clock.CalendarMs),
                AirTrafficSession.TypesOn(clock.CalendarMs), new LightConditions(open, bounds, clock.WorldSeed), rules);
        }
    }

    /// <summary>
    /// The light aircraft (issue #1430): each one with its type, airfield,
    /// runway, stand, phase, place and speed on the phase's path, the landings
    /// left and the fuel burnt; each airfield's next visitor and flight; the
    /// counters (<see cref="LightTraffic.Write"/>). A save without the section
    /// opens with none; the airfields then get theirs as a new one does.
    /// </summary>
    [SaveSection]
    public sealed class LightAircraftSaveSection : SaveSection
    {
        public override string Id => "air.light-aircraft";
        public override int Version => LightTraffic.FormatVersion;
        public override int Order => 589;

        public override void Write(SaveWriter w) => LightAircraftSession.Traffic.Write(w.Out);

        public override void Read(SaveReader r)
        {
            LightAircraftSession.Traffic.Read(r.In, r.Version);
            LightAircraftSession.Loaded();
        }

        public override void ReadMissing(SaveReader r) => LightAircraftSession.Reset();
    }
}
