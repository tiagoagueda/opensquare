using System.Collections.Generic;
using System.Linq;
using OpenSquare.Core;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.People;
using OpenSquare.Core.Services;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Presentation.Cameras;
using OpenSquare.Simulation.Assets;
using OpenSquare.Simulation.People;
using OpenSquare.Simulation.Services;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// The tourism panel (issue #752), from the City group of the toolbar:
    /// visitors today and so far (cruise ships among them), the hotels, the
    /// attractions with what each has drawn, and the seasons. It only reads:
    /// the figures are the tourism log's and the economy's, the rows
    /// <see cref="TourismReport"/>'s.
    /// </summary>
    public static class TourismPanel
    {
        public const string ToolId = "city.tourism";

        /// <summary>How often an open panel reads again, milliseconds.</summary>
        const int RefreshMs = 3000;

        const int AttractionsListed = 15, HotelsListed = 8;

        static PanelFrame s_Frame;

        /// <summary>Puts the panel on the toolbar of the city that has just opened.</summary>
        public static void Register()
        {
            s_Frame?.Dispose();
            // TRANSLATORS: A text in the tourism panel, beside the ticket icon. Short text: keep the translation short too
            var frame = new PanelFrame(ToolId, HudSlot.Manage, IconKind.Ticket, "Tourism");
            frame.SetHelp();
            s_Frame = frame;
            frame.Root.schedule.Execute(() =>
            {
                if (frame.IsOpen) Fill(frame);
            }).Every(RefreshMs);
            HudRegistry.Register(new HudPanel { Id = ToolId, Root = frame.Root });
            HudRegistry.Register(new HudTool
            {
                // TRANSLATORS: A text in the tourism panel, beside the ticket icon. Short text: keep the translation short too
                Id = ToolId, Group = "City", Order = 95, Name = "Tourism", Icon = IconKind.Ticket,
                IsActive = () => frame.IsOpen,
                Toggle = () =>
                {
                    if (frame.IsOpen)
                    {
                        frame.Close();
                    }
                    else
                    {
                        frame.Open();
                        Fill(frame);
                    }
                },
            });
        }

        static void Fill(PanelFrame frame)
        {
            VisualElement body = frame.Body;
            body.Clear();
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated) return;
            EntityManager em = world.EntityManager;
            SimClock clock;
            using (EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<SimClock>()))
            {
                if (!q.TryGetSingleton(out clock)) return;
            }

            EconomyWorld economy = EconomySession.Current;
            TourismLog log = TourismSystem.Log(em);
            List<Attraction> attractions = TourismSystem.Attractions(em);

            Visitors(body, log);
            Cruises(body, log);
            Hotels(body, economy, (int)clock.DayNumber);
            Attractions(body, em, attractions, log);
            Seasons(body, log, clock, attractions);
        }

        // ---------- Pieces ----------

        static void Section(VisualElement body, IconKind icon, string title)
        {
            var row = Ui.Box("os-row", "os-inspect-section");
            row.Add(new Icon(icon).Classes("os-lead-sm"));
            row.Add(Ui.Raw(title, "os-stat-label"));
            body.Add(row);
        }

        static void Line(VisualElement body, string text) => body.Add(Ui.Raw(text, "os-wrap"));

        static void Note(VisualElement body, string text) => body.Add(Ui.Raw(text, "os-note"));

        /// <summary>A line with a button that takes the camera there.</summary>
        static void Place(VisualElement body, string text, MapPoint at)
        {
            var row = Ui.Box("os-row");
            row.Add(Ui.Raw(text, "os-grow", "os-wrap"));
            float height = MapSession.HasMap ? MapSession.Current.HeightAt(new float2(at.X, at.Z)) : 0f;
            var point = new float3(at.X, height, at.Z);
            // TRANSLATORS: A button label in the tourism panel (element os-frame-action). Short text: keep the translation short too
            row.Add(Ui.Button("Go to", () => UnityEngine.Object.FindAnyObjectByType<RtsCameraController>()?.JumpTo(point), "os-frame-action"));
            body.Add(row);
        }

        static string Money(long cents) => DisplayUnits.Money(cents / 100.0);

        static string Count(long n) => DisplayUnits.Number(n);

        static string Time(int minute) => $"{minute / 60 % 24:00}:{minute % 60:00}";

        // ---------- Sections ----------

        static void Visitors(VisualElement body, TourismLog log)
        {
            // TRANSLATORS: A text in the tourism panel, beside the residents icon. Short text: keep the translation short too
            Section(body, IconKind.Residents, Translations.T("Visitors"));
            if (log.LastDay == int.MinValue)
            {
                Note(body, Translations.T("No tourists' day has been planned yet."));
                return;
            }

            // TRANSLATORS: A text in the tourism panel. {0} is a number; {1} is a number
            Line(body, Translations.T("Hotel parties in town today: {0}, out and about: {1}", Count(log.TodayParties), Count(log.TodayOut)));
            // TRANSLATORS: A text in the tourism panel. {0} is a number
            Line(body, Translations.T("Visits to attractions today: {0}", Count(log.TodayVisits)));
            // TRANSLATORS: A text in the tourism panel. {0} is a number; {1} is a number
            Line(body, Translations.T("Meals out today: {0}, guests at events: {1}", Count(log.TodayMeals), Count(log.TodayEventGuests)));
            // TRANSLATORS: A text in the tourism panel. {0} is an amount of money
            Line(body, Translations.T("Tickets sold today: {0}", Money(log.TodayTicketCents)));
            // TRANSLATORS: A text in the tourism panel. {0} is a number; {1} is a number; {2} is an amount of money
            Note(body, Translations.T("So far: {0} party-days, {1} visits, {2} in tickets (the city is paid only for its own attractions).",
                Count(log.PartyDays), Count(log.AttractionVisits), Money(log.TicketCents)));
        }

        static void Cruises(VisualElement body, TourismLog log)
        {
            CruiseLog cruise = log.Cruise;
            if (cruise.Calls == 0 && cruise.TodayTurnedAway == 0 && cruise.TurnedAway == 0) return;
            // TRANSLATORS: A text in the tourism panel, beside the transport icon. Short text: keep the translation short too
            Section(body, IconKind.Transport, Translations.T("Cruise ships"));
            if (cruise.Today.Count == 0) Note(body, Translations.T("No ship called today."));
            foreach (CruiseCall call in cruise.Today)
            {
                // TRANSLATORS: A text in the tourism panel. {0} is the ship name; {1} is a number; {2} is a number; {3} is a time; {4} is a time
                Place(body, Translations.T("{0}: {1} passengers, {2} ashore, {3} to {4}", ShipName(call.Ship), Count(call.Passengers), Count(call.Ashore),
                    Time(call.ArriveMinute), Time(call.AllAboardMinute)), call.Position);
            }

            if (log.TodayCruiseParties > 0)
                // TRANSLATORS: A text in the tourism panel. {0} is a number
                Line(body, Translations.T("Their visits to attractions today: {0}", Count(log.TodayCruiseVisits)));
            if (cruise.TodayTurnedAway > 0)
                // TRANSLATORS: A text in the tourism panel. {0} is the count
                Line(body, Translations.N(cruise.TodayTurnedAway, "{0} ship found no berth today.", "{0} ships found no berth today."));
            // TRANSLATORS: A text in the tourism panel. {0} is a number; {1} is a number; {2} is an amount of money; {3} is a number
            Note(body, Translations.T("So far: {0} calls, {1} passengers, {2} in passenger fees, {3} turned away.",
                Count(cruise.Calls), Count(cruise.Passengers), Money(cruise.FeeCents), Count(cruise.TurnedAway)));
        }

        static string ShipName(CruiseShipClass c) => c switch
        {
            // TRANSLATORS: A text in the tourism panel. Short text: keep the translation short too
            CruiseShipClass.Expedition => Translations.T("Expedition ship"),
            // TRANSLATORS: A text in the tourism panel. Short text: keep the translation short too
            CruiseShipClass.Small => Translations.T("Small ship"),
            // TRANSLATORS: A text in the tourism panel. Short text: keep the translation short too
            CruiseShipClass.Midsize => Translations.T("Mid-sized ship"),
            // TRANSLATORS: A text in the tourism panel. Short text: keep the translation short too
            CruiseShipClass.Large => Translations.T("Large ship"),
            _ => Translations.T("Very large ship"),
        };

        static void Hotels(VisualElement body, EconomyWorld economy, int day)
        {
            // TRANSLATORS: A text in the tourism panel, beside the building icon. Short text: keep the translation short too
            Section(body, IconKind.Building, Translations.T("Hotels"));
            List<HotelRow> hotels = TourismReport.Hotels(economy, day);
            if (hotels.Count == 0 && (economy == null || economy.LastHotelNight.Hotels == 0)) // the hotels on airport land are no firms (#1728)
            {
                Note(body, Translations.T("No hotel is open. Hotels open in commercial premises when guests find no room."));
            }

            if (economy == null) return;
            HotelNight night = economy.LastHotelNight;
            if (night.Day != 0)
            {
                // TRANSLATORS: A text in the tourism panel. {0} is a number; {1} is a number; {2} is a percentage; {3} is a number
                Line(body, Translations.T("Last night: {0} of {1} rooms taken ({2}), {3} guests", Count(night.OccupiedRooms), Count(night.Rooms),
                    DisplayUnits.Permille(night.OccupancyPermille), Count(night.Guests)));
                // TRANSLATORS: A text in the tourism panel. {0} is an amount of money; {1} is an amount of money
                Line(body, Translations.T("Rooms paid: {0}, tourist tax: {1}", Money(night.RoomRevenueCents), Money(night.TouristTaxCents)));
                // TRANSLATORS: A text in the tourism panel. {0} is a number; {1} is a number
                Line(body, Translations.T("Parties booked for the next day: {0}, turned away for want of a room: {1}", Count(night.Booked), Count(night.TurnedAway)));
            }

            foreach (HotelRow h in hotels.Take(HotelsListed))
            {
                Firm firm = economy.FirmById(h.FirmId);
                // TRANSLATORS: A text in the tourism panel. Short text: keep the translation short too
                string name = firm != null ? Translations.T(firm.Industry.Name) : Translations.T("Hotels");
                // TRANSLATORS: A text in the tourism panel. {0} is a name; {1} is a number; {2} is a number; {3} is a number
                Place(body, Translations.T("{0}: {1} of {2} rooms, {3} guests", name, Count(h.Taken), Count(h.Rooms), Count(h.Guests)), h.Position);
            }

            if (hotels.Count > HotelsListed)
                // TRANSLATORS: A text in the tourism panel. {0} is the count
                Note(body, Translations.N(hotels.Count - HotelsListed, "And {0} smaller hotel.", "And {0} smaller hotels."));
        }

        static void Attractions(VisualElement body, EntityManager em, List<Attraction> attractions, TourismLog log)
        {
            // TRANSLATORS: A text in the tourism panel, beside the ticket icon. Short text: keep the translation short too
            Section(body, IconKind.Ticket, Translations.T("Attractions"));
            if (attractions.Count == 0)
            {
                Note(body, Translations.T("Nothing draws visitors yet: landmarks, museums, beaches and other sights do."));
                return;
            }

            // TRANSLATORS: A text in the tourism panel. {0} is a percentage
            Note(body, Translations.T("Together they bring {0} more holiday guests.", DisplayUnits.Permille(log.AttractionPermille)));
            var services = new Dictionary<int, string>();
            ServiceRegistry registry = ServiceRegistry.Current;
            AssetCatalog catalog = AssetCatalog.Current;
            foreach (ServiceBuilding b in ServiceBuildings.All(em))
            {
                string english = registry?.Find(b.TypeKey)?.Name ?? catalog?.Find(b.AssetKey)?.Definition.Name;
                if (english != null) services[b.Id] = Translations.T(english);
            }

            var landmarks = new Dictionary<int, string>();
            foreach (PlacedAsset p in PlacedAssets.All(em))
            {
                string english = catalog?.Find(p.AssetKey)?.Definition.Name;
                if (english != null) landmarks[p.Id] = Translations.T(english);
            }

            // A landmark placed as one blueprint goes by the name of the whole (#1623).
            foreach (PlacedBlueprints.Record whole in PlacedBlueprints.All(em))
            {
                foreach ((string _, int id) in whole.Units) landmarks[id] = Translations.T(whole.Name);
            }

            List<AttractionRow> rows = TourismReport.Attractions(attractions, log);
            foreach (AttractionRow row in rows.Take(AttractionsListed))
            {
                Attraction a = row.Attraction;
                string name = a.Source switch
                {
                    // TRANSLATORS: A text in the tourism panel. Short text: keep the translation short too
                    AttractionSource.Service => services.TryGetValue(a.Id, out string s) ? s : Translations.T("Attraction"),
                    // TRANSLATORS: A text in the tourism panel. Short text: keep the translation short too
                    AttractionSource.Landmark => landmarks.TryGetValue(a.Id, out string l) ? l : Translations.T("Attraction"),
                    AttractionSource.AirTour => Translations.T("Balloon or airship rides"),
                    AttractionSource.SkiLift => Translations.T("Ski lift and its runs"),
                    // TRANSLATORS: A text in the tourism panel. Short text: keep the translation short too
                    _ => Translations.T("Mountain railway"),
                };
                // TRANSLATORS: A text in the tourism panel. {0} is a name; {1} is a number; {2} is an amount of money
                Place(body, Translations.T("{0}: {1} visitors, {2} in tickets", name, Count(row.Totals.Visitors), Money(row.Totals.TicketCents)), a.Position);
            }

            if (rows.Count > AttractionsListed)
                // TRANSLATORS: A text in the tourism panel. {0} is the count
                Note(body, Translations.N(rows.Count - AttractionsListed, "And {0} more attraction.", "And {0} more attractions."));
        }

        static void Seasons(VisualElement body, TourismLog log, in SimClock clock, List<Attraction> attractions)
        {
            // TRANSLATORS: A text in the tourism panel, beside the calendar icon. Short text: keep the translation short too
            Section(body, IconKind.Calendar, Translations.T("Seasons"));
            if (log.SeasonDay != int.MinValue)
            {
                // TRANSLATORS: A text in the tourism panel. {0} is a percentage; {1} is a percentage
                Line(body, Translations.T("Arriving tomorrow, against an average day: holiday {0}, business {1}",
                    DisplayUnits.Permille(log.SeasonPermille), DisplayUnits.Permille(log.BusinessSeasonPermille)));
            }

            CalendarDate today = GameCalendar.ToDate(clock.CalendarMs);
            SchoolCalendar school = SchoolCalendar.Current;
            SeasonMonth[] year = TourismReport.Year(today.Year, Core.Sky.SkySession.Climate, TourismSeason.Southern(Core.Sky.SkySession.Latitude),
                school.IsSchoolHoliday, TourismSeason.BeachPermille(attractions));
            for (int m = 0; m < year.Length; m++)
            {
                // TRANSLATORS: A text in the tourism panel (element os-wrap). {0} is the month name; {1} is a percentage; {2} is a percentage
                Label line = Ui.Raw(Translations.T("{0}: holiday {1}, business {2}", GameDates.MonthName(m + 1),
                    DisplayUnits.Permille(year[m].LeisurePermille), DisplayUnits.Permille(year[m].BusinessPermille)), "os-wrap");
                if (m + 1 == today.Month) line.AddToClassList("os-stat-value");
                body.Add(line);
            }
        }

#if UNITY_5_3_OR_NEWER
        // Enter Play Mode runs without a domain reload, so static state must be reset by hand.
        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => s_Frame = null;
#endif
    }
}
