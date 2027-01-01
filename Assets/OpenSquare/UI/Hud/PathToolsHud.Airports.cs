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
    /// The airport tool's parts (issue #1415; docs/AVIATION.md "Parts"): a
    /// ready-made airport by its runway's two ends, then taxiways drawn as
    /// lines, aprons as outlines and stands by their middle and the way the
    /// nose points, on an airport of parts; converting an old airport to parts.
    /// Pictures first (decision UI: names and prices on mouse-over); the
    /// checks and the money are the commands' (<see cref="AirportEditor"/>).
    /// </summary>
    public static partial class PathToolsHud
    {
        static int s_StandKind = (int)StandKind.Contact;
        static CodeLetter s_StandLetter = CodeLetter.C;

        /// <summary>What a runway drawn is used for (issue #1419): mixed, arrivals or departures.</summary>
        static int s_RunwayUse;

        /// <summary>The approach a runway drawn is declared for at both ends (issue #1448, decision AC10): by sight, instrument or precision.</summary>
        static int s_RunwayApproach = (int)ApproachKind.Precision;

        static readonly CodeLetter[] s_Letters = { CodeLetter.B, CodeLetter.C, CodeLetter.D, CodeLetter.E, CodeLetter.F };

        /// <summary>Adds the preset and part tools to <paramref name="group"/> through <paramref name="add"/> (Register's own adder).</summary>
        static void AirportPartTools(string group, Action<PathToolSpec, string, int, string, IconKind, string> add)
        {
            string feature = OpenSquare.Core.Rules.Features.Airport;
            foreach (AirportPreset p in AirportPresets.All) add(PresetTool(p.Id), group, 44, p.Name, IconKind.Departures, feature);
            // TRANSLATORS: The name of an airport tool, shown on mouse-over: draws another runway on an airport of parts (issue #1419). Short text: keep the translation short too
            add(RunwayTool(), group, 44, Translations.Mark("Airport: draw a runway"), IconKind.Departures, feature);
            // TRANSLATORS: The name of an airport tool, shown on mouse-over: draws a taxiway on an airport of parts. Short text: keep the translation short too
            add(TaxiwayTool(), group, 44, Translations.Mark("Airport: draw a taxiway"), IconKind.CurvedRoad, feature);
            // TRANSLATORS: The name of an airport tool, shown on mouse-over: draws an apron (where planes park) on an airport of parts. Short text: keep the translation short too
            add(ApronTool(), group, 44, Translations.Mark("Airport: draw an apron"), IconKind.DrawArea, feature);
            // TRANSLATORS: The name of an airport tool, shown on mouse-over: places an aircraft stand on an airport of parts. Short text: keep the translation short too
            add(StandTool(), group, 44, Translations.Mark("Airport: place a stand"), IconKind.Arrivals, feature);
            // TRANSLATORS: The name of an airport tool, shown on mouse-over: draws a fuel pipeline from a fuel farm to the supplier. Short text: keep the translation short too
            add(FuelPipelineTool(), group, 44, Translations.Mark("Airport: draw a fuel pipeline"), IconKind.CurvedRoad, feature);
            // TRANSLATORS: The name of an airport tool, shown on mouse-over: places a rack where road tankers unload fuel at a fuel farm. Short text: keep the translation short too
            add(FuelRackTool(), group, 44, Translations.Mark("Airport: place a tanker rack"), IconKind.Departures, feature);
            // TRANSLATORS: The name of an airport tool, shown on mouse-over: turns an old airport into parts the player can change. Short text: keep the translation short too
            add(ConvertAirport(), group, 45, Translations.Mark("Airport: convert to parts"), IconKind.RoadUpgrade, feature);

            WorksOption(group, "airport", 401, "transport.airport.option.stand", "The kind of stand placed: contact (a bridge), MARS, walk-out or remote: click for the next",
                IconKind.Arrivals, () => StandName((StandKind)s_StandKind), () => s_StandKind = (s_StandKind + 1) % 4);
            WorksOption(group, "airport", 402, "transport.airport.option.letter", "The code letter of the stands and taxiways drawn (the widest aircraft they take): click for the next",
                IconKind.Ruler, () => s_StandLetter.ToString(), () => s_StandLetter = s_Letters[(Array.IndexOf(s_Letters, s_StandLetter) + 1) % s_Letters.Length]);
            WorksOption(group, "airport", 403, "transport.airport.option.runway-use", "What a runway drawn is used for: landings and take-offs, landings only or take-offs only: click for the next",
                IconKind.Arrivals, () => RunwayUseName((RunwayUse)s_RunwayUse), () => s_RunwayUse = (s_RunwayUse + 1) % 3);
            // TRANSLATORS: The mouse-over of a row in the airport tool's submenu; a click on it takes the next value. RNAV, VOR and ILS are kinds of approach.
            WorksOption(group, "airport", 404, "transport.airport.option.runway-approach", "The approach a runway drawn is built for: by sight, instrument (RNAV, VOR) or precision (ILS); its strip is wider for the better ones: click for the next",
                IconKind.Eye, () => ApproachName((ApproachKind)s_RunwayApproach), () => s_RunwayApproach = (s_RunwayApproach + 1) % 3);
            AirportGradingOption(group); // issue #1429
            TerminalTools(group, add);

            // Ground handling (issue #1417 follow-up): apron roads and vehicle yards.
            AirportHandlingTools(group, add);

            // The buildings (#1428) and navigation aids (#1448) by picture, the footprint and zones drawn while placing.
            AirportBuildingTools(group, add);
            AirportNavaidTools(group, add);
            AirportCargoTools(group, add);
            AirportPictures();
        }

        static string RunwayUseName(RunwayUse use) => use switch
        {
            // TRANSLATORS: What a runway is used for, in the airport tool's submenu: landings only. Short text: keep the translation short too
            RunwayUse.Arrivals => Translations.T("arrivals"),
            // TRANSLATORS: What a runway is used for, in the airport tool's submenu: take-offs only. Short text: keep the translation short too
            RunwayUse.Departures => Translations.T("departures"),
            // TRANSLATORS: What a runway is used for, in the airport tool's submenu: landings and take-offs. Short text: keep the translation short too
            _ => Translations.T("mixed"),
        };

        static string ApproachName(ApproachKind kind) => kind switch
        {
            // TRANSLATORS: What a runway is built for, in the airport tool's submenu: precision approaches (ILS). Short text: keep the translation short too
            ApproachKind.Precision => Translations.T("precision"),
            // TRANSLATORS: What a runway is built for, in the airport tool's submenu: instrument approaches without a glide path (RNAV, VOR). Short text: keep the translation short too
            ApproachKind.NonPrecision => Translations.T("instrument"),
            // TRANSLATORS: What a runway is built for, in the airport tool's submenu: landings by sight only. Short text: keep the translation short too
            _ => Translations.T("by sight"),
        };

        static string StandName(StandKind kind) => kind switch
        {
            // TRANSLATORS: A kind of aircraft stand in the airport tool's submenu: at the terminal, with a passenger bridge. Short text: keep the translation short too
            StandKind.Contact => Translations.T("contact"),
            // TRANSLATORS: A kind of aircraft stand in the airport tool's submenu: one wide stand for one big or two small planes. Short text: keep the translation short too
            StandKind.Mars => Translations.T("MARS"),
            // TRANSLATORS: A kind of aircraft stand in the airport tool's submenu: passengers walk to the plane. Short text: keep the translation short too
            StandKind.WalkOut => Translations.T("walk-out"),
            // TRANSLATORS: A kind of aircraft stand in the airport tool's submenu: passengers ride a bus to the plane. Short text: keep the translation short too
            _ => Translations.T("remote"),
        };

        static PathToolSpec PresetTool(string presetId) => new PathToolSpec
        {
            Id = "transport.airport.preset." + presetId,
            MaxPoints = 2,
            HalfWidth = 22f,
            Instructions = Translations.Mark("Click the two ends of the runway: its length and heading follow and the ground is levelled under it. The submenu says which side of it the buildings go."),
            Check = (em, points, _) =>
            {
                AirportPreset preset = AirportPresets.Find(presetId);
                if (preset == null) return (Translations.Mark("This kind of airport is not in the loaded content."), null);
                (float2 centre, float heading, float length) = Runway(points);
                string reason = AirportEditor.CheckPreset(em, preset, centre, heading, length, s_AirportSide, Editor, s_LevelGround, out AirportLayout layout, out AirportEditor.Levelling levelling);
                if (reason != null)
                {
                    return (WithLevelOffer(reason, () => (AirportEditor.CheckPreset(em, preset, centre, heading, length, s_AirportSide, Editor, true, out AirportLayout _, out AirportEditor.Levelling l), l)), null);
                }

                // TRANSLATORS: A text in the path tools hud. {0} is a name (of the runway); {1} is a height; {2} is the stands; {3} is an amount of money
                return (null, Translations.T("Runway {0}, {1}, {2} stands, {3}.", layout.Runway.Name, DisplayUnits.Height(layout.Runway.LengthM), layout.Stands.Count,
                    Money(layout.Plan.CostCents + AirportEditor.WoodCents(layout))) + WoodQuote(AirportEditor.WoodCents(layout)) + GradingQuote(levelling, levelling != null ? null : AirportEditor.GradientFindings(layout)) + PresetWarnings(em, layout));
            },
            Make = (points, _) =>
            {
                (float2 centre, float heading, float length) = Runway(points);
                return new PlaceAirportPresetCommand(presetId, centre, heading, length, s_AirportSide, Editor, s_LevelGround);
            },
            Result = c => c is PlaceAirportPresetCommand place && (place.Placed != 0 || place.Reason != null)
                ? place.Reason != null ? Translations.T(place.Reason) : Translations.T("The airport is built.") + Cost(place.CostCents + place.EarthworksCents)
                : null,
        };

        /// <summary>What a ready-made airport's own checks, what stands round its fuel farm and the airspace round it warn of, for the card by the cursor.</summary>
        static string PresetWarnings(EntityManager em, AirportLayout layout)
        {
            var warnings = new List<(AirportFinding, int)>();
            foreach (AirportFinding f in AirportAirspace.Check(em, layout, null))
            {
                if (f.Level == FindingLevel.Warn) warnings.Add((f, 1));
            }

            foreach (AirportFinding f in AirportReview.Check(layout))
            {
                if (f.Level == FindingLevel.Warn) warnings.Add((f, 1));
            }

            foreach (AirportFinding f in AirportEditor.PresetFuelWarnings(em, layout.Plan)) warnings.Add((f, 1));
            return WarningLines(warnings);
        }

        /// <summary>The airport of parts under the first point, or null and why not.</summary>
        static Core.Air.Airport PartsAirportAt(EntityManager em, IReadOnlyList<float3> points, out string reason)
        {
            reason = null;
            Core.Air.Airport a = points.Count > 0 ? AirportEditor.Book(em).FindAt(points[0].x, points[0].z) : null;
            if (a == null)
            {
                reason = Translations.Mark("Start on an airport.");
                return null;
            }

            if (a.IsLegacy)
            {
                reason = Translations.Mark("Convert the airport to parts first.");
                return null;
            }

            return a;
        }

        static PathToolSpec PartTool(string id, [Localised] string instructions, int minPoints, int maxPoints, float halfWidth, Func<IReadOnlyList<float3>, AirportPart> make) => new PathToolSpec
        {
            Id = id,
            MinPoints = minPoints,
            MaxPoints = maxPoints,
            HalfWidth = halfWidth,
            Instructions = instructions,
            Check = (em, points, _) =>
            {
                Core.Air.Airport a = PartsAirportAt(em, points, out string where);
                if (a == null) return (where, null);
                AirportPart part = make(points);
                return CheckAndQuote(em, a, part);
            },
            Make = (points, _) =>
            {
                World world = World.DefaultGameObjectInjectionWorld;
                Core.Air.Airport a = world == null ? null : AirportEditor.Book(world.EntityManager).FindAt(points[0].x, points[0].z);
                return a == null ? null : new AddAirportPartCommand(a.Number, make(points), Editor, s_LevelGround);
            },
            Result = PartResult,
        };

        static AirportPart Shape(AirportPartKind kind, IReadOnlyList<float3> points)
        {
            var p = new AirportPart { Kind = kind, Letter = s_StandLetter };
            foreach (float3 q in points) p.Points.Add((q.x, q.z));
            return p;
        }

        /// <summary>Another runway (issue #1419): its two ends, the code letter and use of the submenu.</summary>
        static PathToolSpec RunwayTool() => PartTool("transport.airport.runway",
            // TRANSLATORS: How to use an airport tool, shown while it is picked.
            Translations.Mark("Click the runway's two ends. The submenu sets its code letter, what it is used for and its approach."),
            2, 2, 23f, points =>
            {
                AirportPart p = Shape(AirportPartKind.Runway, points);
                p.Use = (RunwayUse)s_RunwayUse;
                for (int end = 0; end < 2; end++) p.SetApproach(end, (ApproachKind)s_RunwayApproach);
                return p;
            });

        static PathToolSpec TaxiwayTool() => PartTool("transport.airport.taxiway",
            Translations.Mark("Click along the taxiway's centre line, from the runway or another taxiway; Enter finishes it. The submenu sets its code letter."),
            2, 64, 12f, points => Shape(AirportPartKind.Taxiway, points));

        static PathToolSpec ApronTool() => PartTool("transport.airport.apron",
            Translations.Mark("Click the corners of the apron; Enter closes it."),
            3, 32, 2f, points => Shape(AirportPartKind.Apron, points));

        static PathToolSpec StandTool() => PartTool("transport.airport.stand",
            Translations.Mark("Click the middle of the stand, then the way the plane's nose points. The submenu sets its kind and code letter."),
            2, 2, 4f, points =>
            {
                float2 d = points[1].xz - points[0].xz;
                var kind = (StandKind)s_StandKind;
                var p = new AirportPart
                {
                    Kind = AirportPartKind.Stand, Stand = kind, Letter = s_StandLetter,
                    HeadingDeg = AirportRunway.NormaliseDegrees(math.degrees(math.atan2(d.x, d.y))),
                    Bridges = (byte)(kind == StandKind.Contact ? (s_StandLetter >= CodeLetter.D ? 2 : 1) : kind == StandKind.Mars ? 2 : 0),
                };
                p.Points.Add((points[0].x, points[0].z));
                return p;
            });

        static PathToolSpec FuelPipelineTool() => PartTool("transport.airport.fuelpipeline",
            Translations.Mark("Click from the fuel farm out to the fuel supplier; Enter finishes it."),
            2, 64, 3f, points => Shape(AirportPartKind.FuelPipeline, points));

        static PathToolSpec FuelRackTool() => PartTool("transport.airport.fuelrack",
            Translations.Mark("Click beside a fuel farm: a rack for road tankers, with four tankers."),
            1, 1, 8f, points =>
            {
                var p = new AirportPart { Kind = AirportPartKind.FuelRack, Count = 1, Value = 4 };
                p.Points.Add((points[0].x, points[0].z));
                return p;
            });

        static PathToolSpec ConvertAirport() => PickSpec("transport.airport.convert", Translations.Mark("Click an old airport to turn it into parts, free: its planes stay where they are."),
            (em, p) => AirportEditor.Book(em).FindAt(p.x, p.z) is Core.Air.Airport a && a.IsLegacy
                ? (Translations.T("Convert this airport to parts."), new ConvertAirportCommand(a.Number))
                : (null, null),
            // TRANSLATORS: A text in the path tools hud. Short text: keep the translation short too
            c => c is ConvertAirportCommand r ? r.Reason != null ? Translations.T(r.Reason) : Translations.T("Converted.") : null);
    }
}
