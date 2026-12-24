using System;
using System.Collections.Generic;
using OpenSquare.Commands;
using OpenSquare.Core.Air;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;
using OpenSquare.Presentation.Tools;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.UI
{
    /// <summary>
    /// The navigation aids' tools (issue #1448; docs/AVIATION.md "Air traffic
    /// control"): each aid by its picture with its zones drawn while it is placed.
    /// What serves a runway end (an ILS, lights, PAPI, RVR sensors, an RNAV
    /// procedure) goes to the end nearest the cursor, where its rules put it; the
    /// rest where the click is. Restricted areas are drawn by their middle and
    /// edge, and taken away with a click. The logic is <see cref="AtcPlacing"/>'s.
    /// </summary>
    public static partial class PathToolsHud
    {
        static int s_RestrictedKind = (int)RestrictedAreaKind.Restricted, s_RestrictedTop = 2;

        /// <summary>The ceilings a restricted area may be drawn with, metres above the ground.</summary>
        static readonly float[] s_RestrictedTops = { 500f, 1_000f, 3_000f, 6_000f, 12_000f };

        /// <summary>Adds the navigation aids' and restricted areas' tools and rows to <paramref name="group"/>.</summary>
        static void AirportNavaidTools(string group, Action<PathToolSpec, string, int, string, IconKind, string> add)
        {
            string feature = OpenSquare.Core.Rules.Features.Airport;
            foreach (AtcAid aid in AtcPlacing.Aids)
            {
                (string name, IconKind icon) = AidName(aid.Kind);
                add(NavaidTool(aid), group, 48, name, icon, feature);
            }

            // TRANSLATORS: The name of an airport tool, shown on mouse-over: draws an area of the sky planes keep out of. Short text: keep the translation short too
            add(RestrictedAreaTool(), group, 49, Translations.Mark("Airspace: draw a restricted area"), IconKind.DrawArea, feature);
            // TRANSLATORS: The name of an airport tool, shown on mouse-over: takes away an area of the sky planes keep out of. Short text: keep the translation short too
            add(RemoveRestrictedAreaTool(), group, 49, Translations.Mark("Airspace: take a restricted area away"), IconKind.Remove, feature);

            // TRANSLATORS: The mouse-over of a row in the airport tool's submenu; a click on it takes the next value. CAT I, II and III are the ILS categories.
            GradeOption(group, 430, "lights", "The approach lights placed: simple, or for CAT I, or for CAT II and III: click for the next", IconKind.Sun, LightsName);
            // TRANSLATORS: The mouse-over of a row in the airport tool's submenu; a click on it takes the next value.
            GradeOption(group, 431, "rvr", "How many visibility sensors stand along the runway: click for the next", IconKind.Fog, g => DisplayUnits.Number(g));
            // TRANSLATORS: The mouse-over of a row in the airport tool's submenu; a click on it takes the next value.
            WorksOption(group, "airport", 432, "transport.airport.option.restricted-kind", "What the restricted area drawn forbids: all flight, flight without leave, or nothing (a danger area): click for the next",
                IconKind.Warning, () => AirspaceText.KindName((RestrictedAreaKind)s_RestrictedKind), () => s_RestrictedKind = (s_RestrictedKind + 1) % 3);
            // TRANSLATORS: The mouse-over of a row in the airport tool's submenu; a click on it takes the next value.
            WorksOption(group, "airport", 433, "transport.airport.option.restricted-top", "How high the restricted area drawn reaches: click for the next",
                IconKind.Raise, () => DisplayUnits.Height(s_RestrictedTops[s_RestrictedTop]), () => s_RestrictedTop = (s_RestrictedTop + 1) % s_RestrictedTops.Length);
        }

        static string LightsName(int grade) => grade switch
        {
            // TRANSLATORS: Approach lights of a runway end in the airport tool's submenu: the full row for CAT II and III landings in fog. Short text: keep the translation short too
            AtcParts.CatIILights => Translations.T("CAT II/III"),
            // TRANSLATORS: A runway end's approach: ILS category I. Short text: keep the translation short too
            AtcParts.CatILights => Translations.T("CAT I"),
            // TRANSLATORS: Approach lights of a runway end in the airport tool's submenu: the short, simple row. Short text: keep the translation short too
            _ => Translations.T("simple"),
        };

        /// <summary>An aid's name on mouse-over and its pictogram until its picture is there.</summary>
        static (string name, IconKind icon) AidName(AirportPartKind kind) => kind switch
        {
            // TRANSLATORS: The name of an airport tool, shown on mouse-over: an instrument landing system for one runway end. Short text: keep the translation short too
            AirportPartKind.Ils => (Translations.Mark("Airport: place an ILS"), IconKind.Arrivals),
            // TRANSLATORS: The name of an airport tool, shown on mouse-over: the lights that lead planes to a runway end. Short text: keep the translation short too
            AirportPartKind.ApproachLights => (Translations.Mark("Airport: place approach lights"), IconKind.Sun),
            // TRANSLATORS: The name of an airport tool, shown on mouse-over: the red and white lights that show the glide angle. Short text: keep the translation short too
            AirportPartKind.Papi => (Translations.Mark("Airport: place a PAPI"), IconKind.Eye),
            // TRANSLATORS: The name of an airport tool, shown on mouse-over: sensors that measure how far one sees along the runway. Short text: keep the translation short too
            AirportPartKind.RvrSensors => (Translations.Mark("Airport: place visibility sensors"), IconKind.Fog),
            // TRANSLATORS: The name of an airport tool, shown on mouse-over: buys a satellite approach (RNAV) for one runway end. Short text: keep the translation short too
            AirportPartKind.RnavProcedure => (Translations.Mark("Airport: buy an RNAV procedure"), IconKind.SatelliteDish),
            // TRANSLATORS: The name of an airport tool, shown on mouse-over: a ground station (GBAS) for satellite landings at every runway end. Short text: keep the translation short too
            AirportPartKind.Gbas => (Translations.Mark("Airport: place a GBAS station"), IconKind.SatelliteDish),
            // TRANSLATORS: The name of an airport tool, shown on mouse-over: a VOR radio beacon. Short text: keep the translation short too
            AirportPartKind.Vor => (Translations.Mark("Airport: place a VOR beacon"), IconKind.Focus),
            // TRANSLATORS: The name of an airport tool, shown on mouse-over: the radar that watches the planes in the air. Short text: keep the translation short too
            AirportPartKind.SurveillanceRadar => (Translations.Mark("Airport: place a radar"), IconKind.SatelliteDish),
            // TRANSLATORS: The name of an airport tool, shown on mouse-over: masts that hear the planes' own position (ADS-B and multilateration). Short text: keep the translation short too
            AirportPartKind.AdsbMlat => (Translations.Mark("Airport: place an ADS-B mast"), IconKind.RadioTower),
            // TRANSLATORS: The name of an airport tool, shown on mouse-over: the radar that watches planes and vehicles on the ground in fog. Short text: keep the translation short too
            AirportPartKind.GroundRadar => (Translations.Mark("Airport: place a ground radar"), IconKind.SatelliteDish),
            // TRANSLATORS: The name of an airport tool, shown on mouse-over: a weather station. Short text: keep the translation short too
            AirportPartKind.MetStation => (Translations.Mark("Airport: place a weather station"), IconKind.Weather),
            // TRANSLATORS: The name of an airport tool, shown on mouse-over: the hut of a flight information service (AFIS), for a field with few flights. Short text: keep the translation short too
            AirportPartKind.AfisUnit => (Translations.Mark("Airport: place an AFIS hut"), IconKind.Info),
            // TRANSLATORS: The name of an airport tool, shown on mouse-over: a mast of cameras watched by controllers elsewhere. Short text: keep the translation short too
            _ => (Translations.Mark("Airport: place a remote tower mast"), IconKind.Camera),
        };

        static PathToolSpec NavaidTool(AtcAid aid)
        {
            AirportPart Make(Core.Air.Airport a, IReadOnlyList<float3> points) => AtcPlacing.Place(a.WholeLayout, aid, GradeOf(aid.Id), Flat(points));
            string instructions = aid.Kind == AirportPartKind.RnavProcedure
                // TRANSLATORS: How to use an airport tool, shown while it is picked.
                ? Translations.Mark("Click near a runway end to buy its satellite approach; the approach it opens is drawn.")
                : aid.AtRunwayEnd
                    // TRANSLATORS: How to use an airport tool, shown while it is picked.
                    ? Translations.Mark("Click near a runway end: it stands where that end needs it, on the cursor's side. The areas to keep clear are drawn.")
                    // TRANSLATORS: How to use an airport tool, shown while it is picked.
                    : Translations.Mark("Click where it goes, then the way it faces. The area to keep clear round it is drawn.");
            PathToolSpec spec = LaidOutTool("transport.airport." + aid.Id, instructions, 1, aid.AtRunwayEnd ? 1 : 2, AtcPlacing.ReachM, Make,
                (a, p) => AtcPlacing.Zones(a.WholeLayout, p),
                // TRANSLATORS: Refusal of the navigation aid tool: the runway end under the cursor has this aid already, as good or better.
                (a, p) => AtcPlacing.HasAlready(a.Plan, p) ? Translations.Mark("This runway end has one already.") : null);
            spec.OverlayHalfWidth = AtcPlacing.LineHalfWidth(aid.Kind);
            if (aid.Grades.Length > 1) spec.ResizeRing = step => StepGrade(aid.Id, step);
            return spec;
        }

        // ---------------------------------------------------------------- restricted areas

        static float Radius(IReadOnlyList<float3> points) => points.Count < 2 ? 0f : math.distance(points[0].xz, points[1].xz);

        /// <summary>A restricted area by its middle and its edge, its kind and ceiling from the submenu; those drawn already are shown with it.</summary>
        static PathToolSpec RestrictedAreaTool() => new PathToolSpec
        {
            Id = "transport.airport.restricted",
            MinPoints = 2,
            MaxPoints = 2,
            HalfWidth = 3f,
            OverlayHalfWidth = 12f,
            // TRANSLATORS: How to use an airport tool, shown while it is picked. The area is a part of the sky.
            Instructions = Translations.Mark("Click the middle of the area, then its edge. The submenu sets what it forbids and how high it reaches."),
            Check = (em, points, _) =>
            {
                float radius = Radius(points);
                // TRANSLATORS: Refusal of the restricted area tool.
                if (AirportSystem.Of(em.World)?.Restricted.Count >= RestrictedAreaSet.MaxAreas) return (Translations.Mark("There are as many restricted areas as a city may draw."), null);
                // TRANSLATORS: Refusal of the restricted area tool.
                if (!(radius >= RestrictedAreaSet.MinRadiusM && radius <= RestrictedAreaSet.MaxRadiusM)) return (Translations.Mark("A restricted area that small or that large may not be drawn."), null);
                // TRANSLATORS: On the card by the cursor while a restricted area of the sky is drawn. {0} is its kind (prohibited, restricted, danger); {1} its radius; {2} its ceiling
                return (null, Translations.T("{0}: {1} round, up to {2}", AirspaceText.KindName((RestrictedAreaKind)s_RestrictedKind), DisplayUnits.Length(radius),
                    DisplayUnits.Height(s_RestrictedTops[s_RestrictedTop])));
            },
            Overlay = (em, points) =>
            {
                List<PlacingLine> lines = AreasDrawn(em);
                if (points.Count > 1) AtcPlacing.Circle(lines, points[0].x, points[0].z, Radius(points));
                return Segments(lines);
            },
            Make = (points, _) => new AddRestrictedAreaCommand((RestrictedAreaKind)s_RestrictedKind, points[0].x, points[0].z, Radius(points), 0f, s_RestrictedTops[s_RestrictedTop], string.Empty),
            // TRANSLATORS: Shown after a restricted area of the sky is drawn. Short text: keep the translation short too
            Result = c => c is AddRestrictedAreaCommand add && (add.Added != 0 || add.Reason != null) ? add.Reason != null ? Translations.T(add.Reason) : Translations.T("Drawn.") : null,
        };

        static PathToolSpec RemoveRestrictedAreaTool()
        {
            // TRANSLATORS: How to use an airport tool, shown while it is picked.
            PathToolSpec spec = PickSpec("transport.airport.restricted-remove", Translations.Mark("Click a restricted area to take it away."),
                (em, p) => AirportSystem.Of(em.World)?.Restricted.At(p.x, p.z) is RestrictedArea a
                    // TRANSLATORS: On the card by the cursor: what a click would do. {0} is the area's kind (prohibited, restricted, danger); {1} its name or number
                    ? (Translations.T("Take the {0} area {1} away.", AirspaceText.KindName(a.Kind), AirspaceText.NameOf(a)), new RemoveRestrictedAreaCommand(a.Number))
                    : (null, null),
                // TRANSLATORS: A text in the path tools hud. Short text: keep the translation short too
                c => c is RemoveRestrictedAreaCommand r && r.Removed ? Translations.T("Removed.") : null);
            spec.OverlayHalfWidth = 12f;
            spec.Overlay = (em, _) => Segments(AreasDrawn(em));
            return spec;
        }

        /// <summary>The edges of the restricted areas there are.</summary>
        static List<PlacingLine> AreasDrawn(EntityManager em)
        {
            var lines = new List<PlacingLine>();
            RestrictedAreaSet areas = AirportSystem.Of(em.World)?.Restricted;
            if (areas == null) return lines;
            foreach (RestrictedArea a in areas.All) AtcPlacing.Circle(lines, a.X, a.Z, a.RadiusM);
            return lines;
        }

        static List<(float2 a, float2 b)> Segments(List<PlacingLine> lines)
        {
            var segments = new List<(float2 a, float2 b)>(lines.Count);
            foreach (PlacingLine l in lines) segments.Add((new float2(l.X0, l.Z0), new float2(l.X1, l.Z1)));
            return segments;
        }
    }
}
