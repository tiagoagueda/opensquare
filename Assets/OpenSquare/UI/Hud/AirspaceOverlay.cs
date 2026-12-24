using System.Collections.Generic;
using System.Text;
using OpenSquare.Core.Air;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Presentation.Rendering;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;

namespace OpenSquare.UI
{
    /// <summary>The words for the airspace and the runways' pairs, shared by the map mode, the tools, the airport's card and the console.</summary>
    public static class AirspaceText
    {
        public static string KindName(RestrictedAreaKind k) => k switch
        {
            // TRANSLATORS: A kind of airspace no aircraft may enter. Short text: keep the translation short too
            RestrictedAreaKind.Prohibited => Translations.T("prohibited"),
            // TRANSLATORS: A kind of airspace aircraft may enter only with leave. Short text: keep the translation short too
            RestrictedAreaKind.Restricted => Translations.T("restricted"),
            // TRANSLATORS: A kind of airspace with danger to aircraft (firing ranges). Short text: keep the translation short too
            _ => Translations.T("danger"),
        };

        /// <summary>A restricted area's name, else its number.</summary>
        public static string NameOf(RestrictedArea a) => string.IsNullOrEmpty(a.Name) ? DisplayUnits.Number(a.Number, "0") : a.Name;

        /// <summary>What a shape of the overlay is.</summary>
        public static string NameOf(AirspaceShape s) => s.Kind switch
        {
            // TRANSLATORS: The airspace round an airport from the ground up, where its tower is in charge. Short text: keep the translation short too
            AirspaceShapeKind.ControlZone => Translations.T("control zone"),
            // TRANSLATORS: The airspace where planes climb out of and come down to an airport. Short text: keep the translation short too
            AirspaceShapeKind.TerminalArea => Translations.T("terminal area"),
            _ => KindName(s.Restriction),
        };

        /// <summary>How two runways work together, in a word or two.</summary>
        public static string LinkName(RunwayLink link) => link switch
        {
            // TRANSLATORS: How two runways of an airport work together: each on its own. Short text: keep the translation short too
            RunwayLink.Independent => Translations.T("independent"),
            // TRANSLATORS: How two runways of an airport work together: one for landings, the other for take-offs. Short text: keep the translation short too
            RunwayLink.Segregated => Translations.T("segregated"),
            // TRANSLATORS: How two runways of an airport work together: landings are staggered across the two. Short text: keep the translation short too
            RunwayLink.Dependent => Translations.T("dependent"),
            // TRANSLATORS: How two runways of an airport work together: take-offs on their own, landings as on one runway. Short text: keep the translation short too
            RunwayLink.Departures => Translations.T("independent take-offs only"),
            // TRANSLATORS: How two runways of an airport work together: so close that they are one runway in cloud. Short text: keep the translation short too
            RunwayLink.Close => Translations.T("close"),
            // TRANSLATORS: How two runways of an airport work together: too close to be built so. Short text: keep the translation short too
            RunwayLink.TooClose => Translations.T("too close"),
            // TRANSLATORS: How two runways of an airport work together: they cross. Short text: keep the translation short too
            RunwayLink.Crossing => Translations.T("crossing"),
            // TRANSLATORS: How two runways of an airport work together: they come near each other without crossing. Short text: keep the translation short too
            _ => Translations.T("converging"),
        };

        /// <summary>A pair of runways in one line: "09L/27R and 09R/27L: independent, 1,100 m".</summary>
        public static string Pair(in RunwayPairMark p) =>
            // TRANSLATORS: Two runways of an airport and how they work together. {0} and {1} are the runways ("09L/27R"); {2} is how (independent, dependent, crossing); {3} is how far apart they are
            Translations.T("{0} and {1}: {2}, {3}", p.A, p.B, LinkName(p.Pair.Link), DisplayUnits.Length(p.Pair.SeparationM));
    }

    /// <summary>
    /// The airspace map mode (issue #1447; docs/AVIATION.md "Airspace"): the
    /// control zones, terminal areas and restricted areas' edges on the ground,
    /// and between the runways of each airport a line in the colour of how the two
    /// work together. What holds the air under the cursor, from which height to
    /// which, is in the legend's note. It only reads; <see cref="AirspaceView"/> draws.
    /// </summary>
    public static class AirspaceOverlay
    {
        public const string Id = "airspace";

        static bool s_On;
        static MapLegend s_Legend;
        static AirspaceView s_View;
        static readonly List<AirspaceShape> s_Shapes = new List<AirspaceShape>();
        static readonly List<RunwayPairMark> s_Pairs = new List<RunwayPairMark>();
        static (AirportSystem system, uint airports, uint seaplanes, int areas, int builds) s_For;
        static ColourPalette s_EntriesFor;
        static string s_EntriesLanguage;

        /// <summary>Changes whenever what is shown does, so the view builds its mesh again.</summary>
        internal static int Revision { get; private set; }

        internal static bool Shown => s_On && MapSession.HasMap;
        internal static IReadOnlyList<AirspaceShape> Shapes => s_Shapes;
        internal static IReadOnlyList<RunwayPairMark> Pairs => s_Pairs;

        /// <summary>Lists the map mode with the overlays and hosts its legend over the city.</summary>
        public static void Register()
        {
            HudRegistry.Register(new HudOverlay
            {
                // TRANSLATORS: The name of a map mode: the air round the airports and the areas planes keep out of. Short text: keep the translation short too
                Id = Id, Name = "Airspace", Icon = IconKind.Departures,
                IsShown = () => Shown,
                Show = Show,
            });

            s_Legend?.Root.RemoveFromHierarchy();
            // TRANSLATORS: A map lens title: the air round the airports and the areas planes keep out of. Short text: keep the translation short too
            s_Legend = new MapLegend(IconKind.Departures, "Airspace", () => Show(false), lens: Id);
            s_EntriesLanguage = null;
            s_Legend.Root.schedule.Execute(Refresh).Every(250);
            s_Legend.Root.SetShown(false);
            HudRegistry.Register(new HudPanel { Id = "airspace.legend", Root = s_Legend.Root });
        }

        static void Show(bool shown)
        {
            s_On = shown && MapSession.HasMap;
            if (s_On && s_View == null) s_View = new GameObject("Airspace view").AddComponent<AirspaceView>();
            Refresh();
        }

        static void Refresh()
        {
            bool shown = Shown;
            s_Legend.Root.SetShown(shown);
            if (!shown) return;
            Gather();
            if (s_EntriesFor != ColourPalettes.Current || s_EntriesLanguage != Translations.Culture.Name)
            {
                s_EntriesFor = ColourPalettes.Current;
                s_EntriesLanguage = Translations.Culture.Name;
                s_Legend.SetEntries(Entries());
            }

            s_Legend.SetNote(Note());
            s_Legend.Refresh();
        }

        /// <summary>The shapes and pairs, again when an airport, a seaplane base, a restricted area or a flight path changed.</summary>
        static void Gather()
        {
            World world = World.DefaultGameObjectInjectionWorld;
            AirportSystem system = world != null && world.IsCreated ? AirportSystem.Of(world) : null;
            if (system == null)
            {
                if (s_Shapes.Count + s_Pairs.Count == 0) return;
                s_Shapes.Clear();
                s_Pairs.Clear();
                s_For = default;
                Revision++;
                return;
            }

            AirspaceBook book = AirTrafficSession.AirspaceIn(world);
            // The builds, not the paths' count: a runway turned or a route moved leaves as many.
            (AirportSystem, uint, uint, int, int) now = (system, system.Book.Revision, SeaplaneSystem.Of(world)?.Book.Revision ?? 0, system.Restricted.Revision, book?.Builds ?? -1);
            if (now == s_For) return;
            s_For = now;
            s_Shapes.Clear();
            s_Pairs.Clear();
            s_Shapes.AddRange(AtcAirspace.Overlay(system.AirspaceSites(), book, system.Restricted));
            foreach (Core.Air.Airport a in system.Book.All) s_Pairs.AddRange(RunwayMarks.Pairs(a.WholeLayout));
            Revision++;
        }

        static IEnumerable<MapLegend.Entry> Entries()
        {
            MapLegend.Entry Of(int bucket, string name) => new MapLegend.Entry { Colour = ViewColours.Of(AirspaceView.Tones[bucket]), Name = name };
            // TRANSLATORS: A row of the airspace map mode's key: the air round an airport from the ground up. Short text: keep the translation short too
            yield return Of(AirspaceView.ZoneBucket, Translations.T("Control zone"));
            // TRANSLATORS: A row of the airspace map mode's key: where planes climb out of and come down to an airport. Short text: keep the translation short too
            yield return Of(AirspaceView.TerminalBucket, Translations.T("Terminal area"));
            // TRANSLATORS: A row of the airspace map mode's key: no aircraft may enter. Short text: keep the translation short too
            yield return Of(AirspaceView.ProhibitedBucket, Translations.T("Prohibited area"));
            // TRANSLATORS: A row of the airspace map mode's key: aircraft enter only with leave. Short text: keep the translation short too
            yield return Of(AirspaceView.RestrictedBucket, Translations.T("Restricted area"));
            // TRANSLATORS: A row of the airspace map mode's key: aircraft may enter at their risk. Short text: keep the translation short too
            yield return Of(AirspaceView.DangerBucket, Translations.T("Danger area"));
            // TRANSLATORS: A row of the airspace map mode's key: the line between two runways that work each on its own. Short text: keep the translation short too
            yield return Of(AirspaceView.FreeBucket, Translations.T("Runways on their own"));
            // TRANSLATORS: A row of the airspace map mode's key: the line between two runways whose planes wait for each other. Short text: keep the translation short too
            yield return Of(AirspaceView.HeldBucket, Translations.T("Runways that wait for each other"));
            // TRANSLATORS: A row of the airspace map mode's key: the line between two runways too close to be built so. Short text: keep the translation short too
            yield return Of(AirspaceView.RefusedBucket, Translations.T("Runways too close"));
        }

        /// <summary>What holds the air under the cursor, and the pair of runways whose line it is on.</summary>
        static string Note()
        {
            // TRANSLATORS: The airspace map mode's note when the city has neither an airport nor a restricted area.
            if (s_Shapes.Count == 0) return Translations.T("No airspace yet: an airport brings its own, and restricted areas are drawn from the airport tools.");
            if (!Cursor(out float2 at)) return string.Empty;
            var text = new StringBuilder();
            float reach = AirspaceView.PairHalfWidth * 4f;
            foreach (RunwayPairMark p in s_Pairs)
            {
                if (Distance(p.Line, at) > reach) continue;
                text.Append(AirspaceText.Pair(p)).Append('\n');
            }

            foreach (AirspaceShape s in AirspaceLines.At(s_Shapes, at.x, at.y))
            {
                // TRANSLATORS: The airspace map mode's note: what holds the air under the cursor. {0} is what (control zone, prohibited); {1} its floor above the ground; {2} its ceiling
                text.Append(Translations.T("{0}: {1} to {2}", AirspaceText.NameOf(s), DisplayUnits.Height(s.FloorM), DisplayUnits.Height(s.TopM))).Append('\n');
            }

            // TRANSLATORS: The airspace map mode's note when no zone holds the air under the cursor.
            return text.Length == 0 ? Translations.T("Open air under the cursor.") : text.ToString().TrimEnd('\n');
        }

        static float Distance(in PlacingLine l, float2 p)
        {
            var a = new float2(l.X0, l.Z0);
            float2 d = new float2(l.X1, l.Z1) - a;
            float t = math.lengthsq(d) > 1e-3f ? math.saturate(math.dot(p - a, d) / math.lengthsq(d)) : 0f;
            return math.distance(p, a + d * t);
        }

        /// <summary>The ground under the cursor, or false when it points at none.</summary>
        static bool Cursor(out float2 at)
        {
            at = default;
            Camera camera = Camera.main;
            Mouse mouse = Mouse.current;
            if (camera == null || mouse == null || !MapSession.HasMap) return false;
            Ray ray = camera.ScreenPointToRay(mouse.position.ReadValue());
            if (!MapSession.Current.Raycast(ray.origin, ray.direction, camera.farClipPlane, out float3 hit)) return false;
            at = hit.xz;
            return true;
        }

        // Enter Play Mode runs without a domain reload, so static state must be reset by hand.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            s_On = false;
            s_Legend = null;
            s_View = null;
            s_Shapes.Clear();
            s_Pairs.Clear();
            s_For = default;
            s_EntriesLanguage = null;
            Revision = 0;
        }
    }
}
