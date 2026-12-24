using OpenSquare.Core.Air;
using OpenSquare.Core.Localization;
using OpenSquare.Presentation;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.UI
{
    /// <summary>The names and icons of who employs an airport's staff (issue #1452, decision AC4), for the console and every panel that lists them.</summary>
    public static class AirportEmployers
    {
        public static string Name(AirportEmployer employer) => employer switch
        {
            // TRANSLATORS: Who employs some of an airport's staff: the company or city department that runs the airport. Short text: keep the translation short too
            AirportEmployer.Operator => Translations.T("airport operator"),
            // TRANSLATORS: Who employs some of an airport's staff: the firm that loads bags, checks passengers in and serves the parked planes. Short text: keep the translation short too
            AirportEmployer.Handler => Translations.T("ground handler"),
            // TRANSLATORS: Who employs some of an airport's staff: the air navigation service. Short text: keep the translation short too
            AirportEmployer.Atc => Translations.T("air traffic control"),
            // TRANSLATORS: Who employs some of an airport's staff: shops, cafés and restaurants in the terminal. Short text: keep the translation short too
            AirportEmployer.Shops => Translations.T("shops and food"),
            // TRANSLATORS: Who employs some of an airport's staff: the firms that handle air cargo. Short text: keep the translation short too
            AirportEmployer.Cargo => Translations.T("air cargo"),
            // TRANSLATORS: Who employs some of an airport's staff: the firm that supplies the planes' fuel. Short text: keep the translation short too
            AirportEmployer.Fuel => Translations.T("fuel supplier"),
            // TRANSLATORS: Who employs some of an airport's staff: other firms on the airport's land (the flight kitchen, aircraft maintenance, the hotel, business aviation). Short text: keep the translation short too
            AirportEmployer.Tenant => Translations.T("firms on airport land"),
            // TRANSLATORS: Who employs some of an airport's staff: the state's passport and customs officers. Short text: keep the translation short too
            AirportEmployer.Border => Translations.T("border and customs"),
            _ => employer.ToString(),
        };

        public static IconKind Icon(AirportEmployer employer) => employer switch
        {
            AirportEmployer.Operator => IconKind.Departures,
            AirportEmployer.Handler => IconKind.Tractor,
            AirportEmployer.Atc => IconKind.RadioTower,
            AirportEmployer.Shops => IconKind.Shop,
            AirportEmployer.Cargo => IconKind.Freight,
            AirportEmployer.Fuel => IconKind.Tank,
            AirportEmployer.Tenant => IconKind.Briefcase,
            AirportEmployer.Border => IconKind.Globe,
            _ => IconKind.Jobs,
        };
    }

    /// <summary>The submenu's read-out of an airport's staff: one icon an employer with its posts at the airport in the middle of the view, its name on mouse-over.</summary>
    public static partial class PathToolsHud
    {
        static int[] s_Staff;
        static float s_StaffAt = float.NegativeInfinity;

        static void StaffOptions(string group)
        {
            StaffOption(group, AirportEmployer.Operator, "Jobs at the airport in view: airport operator");
            StaffOption(group, AirportEmployer.Handler, "Jobs at the airport in view: ground handler");
            StaffOption(group, AirportEmployer.Atc, "Jobs at the airport in view: air traffic control");
            StaffOption(group, AirportEmployer.Shops, "Jobs at the airport in view: shops and food");
            StaffOption(group, AirportEmployer.Cargo, "Jobs at the airport in view: air cargo");
            StaffOption(group, AirportEmployer.Fuel, "Jobs at the airport in view: fuel supplier");
            StaffOption(group, AirportEmployer.Tenant, "Jobs at the airport in view: firms on airport land (flight kitchen, maintenance, hotel)");
            StaffOption(group, AirportEmployer.Border, "Jobs at the airport in view: border and customs");
        }

        /// <summary>After the tools' own settings (the heliports' come last, from 450): the options card folds the rows after its third away.</summary>
        static void StaffOption(string group, AirportEmployer employer, [Localised] string name) =>
            WorksOption(group, "airport-staff", 460 + (int)employer, "transport.airport.staff." + employer.ToString().ToLowerInvariant(), name,
                AirportEmployers.Icon(employer), () => PostsInView(employer), null);

        /// <summary>An employer's posts at the airport in the middle of the view (looked up twice a second); a dash with none there.</summary>
        static string PostsInView(AirportEmployer employer)
        {
            if (Time.unscaledTime - s_StaffAt > 0.5f || Time.unscaledTime < s_StaffAt)
            {
                s_StaffAt = Time.unscaledTime;
                s_Staff = null;
                World world = World.DefaultGameObjectInjectionWorld;
                Camera camera = Camera.main;
                if (world != null && world.IsCreated && camera != null && Core.Terrain.MapSession.HasMap &&
                    Core.Terrain.MapSession.Current.Raycast(camera.transform.position, camera.transform.forward, camera.farClipPlane, out float3 hit))
                {
                    Airport a = AirportEditor.Book(world.EntityManager).FindAt(hit.x, hit.z);
                    if (a?.Plan != null) s_Staff = AirportStaff.Posts(a);
                }
            }

            return s_Staff == null ? "–" : s_Staff[(int)employer].ToString(System.Globalization.CultureInfo.CurrentCulture);
        }
    }
}
