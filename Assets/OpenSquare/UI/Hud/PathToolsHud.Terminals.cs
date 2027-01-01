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
    /// The terminal tools (issue #1416; docs/AVIATION.md "Terminals"): a
    /// processor hall or satellite drawn by its airside face and its depth
    /// (snapped to bays), processors added by picture with a click in the hall,
    /// piers, connectors and the kerb drawn as lines, gate lounges and bus gates
    /// by their place and facing, car parks, the rail hub and the support
    /// buildings drawn like the hall. Pictures first, names and prices on
    /// mouse-over; the checks and the money are the commands'.
    /// </summary>
    public static partial class PathToolsHud
    {
        static int s_Levels, s_Processor, s_ProcessorStep, s_Connector, s_Support;
        static bool s_International;

        static readonly AirportPartKind[] s_Processors =
        {
            AirportPartKind.CheckIn, AirportPartKind.BagDrop, AirportPartKind.Security, AirportPartKind.Passport, AirportPartKind.Reclaim,
            AirportPartKind.Reclaim, AirportPartKind.Retail,
        };

        static readonly int[] s_Steps = { 1, 5, -1 };
        static readonly int[] s_CarParkLevelChoices = { 1, 3, 5 };

        static readonly AirportPartKind[] s_SupportKinds =
        {
            AirportPartKind.Catering, AirportPartKind.MaintenanceBase, AirportPartKind.Hotel, AirportPartKind.Utilities, AirportPartKind.GaTerminal,
        };

        /// <summary>Adds the terminal tools and their submenu rows to <paramref name="group"/>.</summary>
        static void TerminalTools(string group, Action<PathToolSpec, string, int, string, IconKind, string> add)
        {
            string feature = OpenSquare.Core.Rules.Features.Airport;
            // TRANSLATORS: The name of an airport tool, shown on mouse-over: draws the terminal's processor hall. Short text: keep the translation short too
            add(BuildingTool("transport.airport.hall", AirportPartKind.ProcessorHall), group, 46, Translations.Mark("Airport: draw a terminal hall"), IconKind.Building, feature);
            // TRANSLATORS: The name of an airport tool, shown on mouse-over: adds check-in desks, security lanes and the other processors to a terminal hall. Short text: keep the translation short too
            add(ProcessorsTool(), group, 46, Translations.Mark("Airport: processors"), IconKind.Ticket, feature);
            // TRANSLATORS: The name of an airport tool, shown on mouse-over: draws a pier, a corridor of gates reaching out from the terminal. Short text: keep the translation short too
            add(LineTool("transport.airport.pier", AirportPartKind.Pier), group, 46, Translations.Mark("Airport: draw a pier"), IconKind.Parallel, feature);
            // TRANSLATORS: The name of an airport tool, shown on mouse-over: draws a satellite, a terminal building of gates on the apron. Short text: keep the translation short too
            add(BuildingTool("transport.airport.satellite", AirportPartKind.Satellite), group, 46, Translations.Mark("Airport: draw a satellite"), IconKind.Building, feature);
            // TRANSLATORS: The name of an airport tool, shown on mouse-over: draws a walkway, tunnel or people mover between terminal buildings. Short text: keep the translation short too
            add(LineTool("transport.airport.connector", AirportPartKind.Connector), group, 46, Translations.Mark("Airport: draw a connector"), IconKind.Monorail, feature);
            // TRANSLATORS: The name of an airport tool, shown on mouse-over: places a gate lounge where passengers wait to board. Short text: keep the translation short too
            add(PointTool("transport.airport.gate", AirportPartKind.GateLounge), group, 46, Translations.Mark("Airport: place a gate"), IconKind.Departures, feature);
            // TRANSLATORS: The name of an airport tool, shown on mouse-over: places a bus gate, whose passengers ride a bus to remote stands. Short text: keep the translation short too
            add(PointTool("transport.airport.bus-gate", AirportPartKind.BusGate), group, 46, Translations.Mark("Airport: place a bus gate"), IconKind.BusStop, feature);
            // TRANSLATORS: The name of an airport tool, shown on mouse-over: draws the kerb where cars and taxis drop passengers at the terminal. Short text: keep the translation short too
            add(LineTool("transport.airport.kerb", AirportPartKind.Kerb), group, 46, Translations.Mark("Airport: draw the kerb"), IconKind.Road, feature);
            // TRANSLATORS: The name of an airport tool, shown on mouse-over: draws a car park for the airport's passengers, which earns parking fees. Short text: keep the translation short too
            add(BuildingTool("transport.airport.car-park", AirportPartKind.CarPark), group, 46, Translations.Mark("Airport: draw a car park"), IconKind.ParkingGarage, feature);
            // TRANSLATORS: The name of an airport tool, shown on mouse-over: draws the box under the terminal for a railway or metro station. Short text: keep the translation short too
            add(BuildingTool("transport.airport.rail-hub", AirportPartKind.RailHub), group, 46, Translations.Mark("Airport: draw a rail hub"), IconKind.Train, feature);
            // TRANSLATORS: The name of an airport tool, shown on mouse-over: draws a support building (catering, maintenance, hotel, utilities, general aviation). Short text: keep the translation short too
            add(BuildingTool("transport.airport.support", AirportPartKind.Catering), group, 46, Translations.Mark("Airport: draw a support building"), IconKind.Briefcase, feature);

            WorksOption(group, "airport", 410, "transport.airport.option.levels", "The levels of the hall, satellite or car park drawn: click for the next",
                IconKind.Building, () => (s_Levels + 1) + " / " + s_CarParkLevelChoices[s_Levels], () => s_Levels = (s_Levels + 1) % s_CarParkLevelChoices.Length);
            WorksOption(group, "airport", 411, "transport.airport.option.international", "Whether the hall drawn takes international flights (passport control): click to change",
                IconKind.Globe, () => s_International
                    // TRANSLATORS: In the airport tool's submenu: the terminal hall drawn takes international flights (with passport control). Short text: keep the translation short too
                    ? Translations.T("international")
                    // TRANSLATORS: In the airport tool's submenu: the terminal hall drawn takes domestic flights only (no passport control). Short text: keep the translation short too
                    : Translations.T("domestic"), () => s_International = !s_International);
            WorksOption(group, "airport", 412, "transport.airport.option.processor", "The processor a click in the hall adds: click for the next",
                IconKind.Ticket, () => ProcessorName(s_Processor), () => s_Processor = (s_Processor + 1) % s_Processors.Length);
            WorksOption(group, "airport", 413, "transport.airport.option.step", "How many a click in the hall adds, or takes away: click for the next",
                IconKind.Plus, () => (s_Steps[s_ProcessorStep] > 0 ? "+" : "") + s_Steps[s_ProcessorStep], () => s_ProcessorStep = (s_ProcessorStep + 1) % s_Steps.Length);
            WorksOption(group, "airport", 414, "transport.airport.option.connector", "The connector drawn: a walkway, a people mover, a tunnel or an underground train: click for the next",
                IconKind.Monorail, () => ConnectorName(s_Connector), () => s_Connector = (s_Connector + 1) % 4);
            WorksOption(group, "airport", 415, "transport.airport.option.support", "The support building drawn: click for the next",
                IconKind.Briefcase, () => SupportName(s_SupportKinds[s_Support]), () => s_Support = (s_Support + 1) % s_SupportKinds.Length);
            InsideOption(group);
            StaffOptions(group);
        }

        static string ProcessorName(int index) => index switch
        {
            // TRANSLATORS: A processor of an airport terminal in the airport tool's submenu. Short text: keep the translation short too
            0 => Translations.T("check-in desk"),
            // TRANSLATORS: A processor of an airport terminal in the airport tool's submenu: where passengers drop their bags themselves. Short text: keep the translation short too
            1 => Translations.T("bag drop"),
            // TRANSLATORS: A processor of an airport terminal in the airport tool's submenu: a security screening lane. Short text: keep the translation short too
            2 => Translations.T("security lane"),
            // TRANSLATORS: A processor of an airport terminal in the airport tool's submenu: passport and customs control. Short text: keep the translation short too
            3 => Translations.T("passport desk"),
            // TRANSLATORS: A processor of an airport terminal in the airport tool's submenu: a baggage reclaim belt for narrow-body planes. Short text: keep the translation short too
            4 => Translations.T("reclaim belt"),
            // TRANSLATORS: A processor of an airport terminal in the airport tool's submenu: a long baggage reclaim belt for wide-body planes. Short text: keep the translation short too
            5 => Translations.T("wide reclaim belt"),
            // TRANSLATORS: Shops and food in an airport terminal, in the airport tool's submenu; {0} is the floor area a click adds. Short text: keep the translation short too
            _ => Translations.T("shops, {0}", DisplayUnits.Area(100)),
        };

        static string ConnectorName(int index) => index switch
        {
            // TRANSLATORS: A kind of connector between airport terminal buildings, in the airport tool's submenu. Short text: keep the translation short too
            1 => Translations.T("people mover"),
            // TRANSLATORS: A kind of connector between airport terminal buildings, in the airport tool's submenu: a walkway under the apron. Short text: keep the translation short too
            2 => Translations.T("tunnel"),
            // TRANSLATORS: A kind of connector between airport terminal buildings, in the airport tool's submenu: a people mover in a tunnel under the apron. Short text: keep the translation short too
            3 => Translations.T("underground train"),
            // TRANSLATORS: A kind of connector between airport terminal buildings, in the airport tool's submenu: a covered walkway. Short text: keep the translation short too
            _ => Translations.T("walkway"),
        };

        static string SupportName(AirportPartKind kind) => kind switch
        {
            // TRANSLATORS: An airport support building in the airport tool's submenu: the flight kitchen. Short text: keep the translation short too
            AirportPartKind.Catering => Translations.T("catering"),
            // TRANSLATORS: An airport support building in the airport tool's submenu: an aircraft maintenance base. Short text: keep the translation short too
            AirportPartKind.MaintenanceBase => Translations.T("maintenance base"),
            // TRANSLATORS: An airport support building in the airport tool's submenu. Short text: keep the translation short too
            AirportPartKind.Hotel => Translations.T("hotel"),
            // TRANSLATORS: An airport support building in the airport tool's submenu: the central heating, cooling and power plant. Short text: keep the translation short too
            AirportPartKind.Utilities => Translations.T("utilities"),
            // TRANSLATORS: An airport support building in the airport tool's submenu: a small terminal for business jets and light aircraft. Short text: keep the translation short too
            _ => Translations.T("general aviation"),
        };

        /// <summary>How to draw a terminal building: only a hall, a satellite and a car park have levels to set, and the support tool draws several kinds.</summary>
        static string BuildingInstructions(AirportPartKind kind) => kind switch
        {
            // TRANSLATORS: How to use the tool that draws an airport's rail hub, shown while it is picked.
            AirportPartKind.RailHub => Translations.Mark("Click the two ends of its front, then how deep it is."),
            // TRANSLATORS: How to use the tool that draws an airport's support buildings (flight kitchen, hotel and others), shown while it is picked.
            AirportPartKind.Catering => Translations.Mark("Click the two ends of its front, then how deep it is. The submenu sets which building it is."),
            _ => Translations.Mark("Click the two ends of its front, then how deep it is. The submenu sets its levels."),
        };

        /// <summary>A building drawn by three clicks: the two ends of its front (the airside face), then how deep it is.</summary>
        static PathToolSpec BuildingTool(string id, AirportPartKind kind) => PartTool(id,
            BuildingInstructions(kind),
            3, 3, 4f, points =>
            {
                float2 a = points[0].xz, b = points[1].xz, c = points[2].xz;
                float2 along = b - a;
                float width = math.max(1f, math.length(along));
                float2 dir = along / width;
                float2 n = new float2(-dir.y, dir.x);
                float depth = math.dot(c - a, n);
                if (depth < 0f)
                {
                    n = -n;
                    depth = -depth;
                }

                depth = math.max(10f, depth);
                float2 centre = (a + b) * 0.5f + n * depth * 0.5f;
                float2 front = -n;
                AirportPartKind real = kind == AirportPartKind.Catering ? s_SupportKinds[s_Support] : kind;
                var p = new AirportPart
                {
                    Kind = real, SizeX = width, SizeZ = depth, Letter = s_StandLetter,
                    HeadingDeg = AirportRunway.NormaliseDegrees(math.degrees(math.atan2(front.x, front.y))),
                };
                if (real == AirportPartKind.ProcessorHall || real == AirportPartKind.Satellite)
                {
                    p.Value = s_Levels + 1;
                    p.Set(AirportPart.International, real == AirportPartKind.ProcessorHall && s_International);
                    AirportTerminals.Snap(p);
                }
                else if (real == AirportPartKind.CarPark)
                {
                    p.Value = s_CarParkLevelChoices[s_Levels];
                    p.Count = math.max(10, (int)(width * depth * p.Value / 25f));
                }
                else if (real == AirportPartKind.Hotel)
                {
                    p.Count = math.max(20, (int)(width * depth * 8f / 30f));   // eight floors of 30 m² rooms [E]
                }

                p.Points.Add((centre.x, centre.y));
                return p;
            });

        /// <summary>A part drawn as a line: a pier (its letter from the submenu), a connector (its kind from the submenu) or the kerb.</summary>
        static PathToolSpec LineTool(string id, AirportPartKind kind) => PartTool(id,
            Translations.Mark("Click along its centre line, starting at the terminal; Enter finishes it."),
            2, 16, 6f, points =>
            {
                AirportPart p = Shape(kind, points);
                if (kind == AirportPartKind.Connector)
                {
                    p.Set(AirportPart.PeopleMover, s_Connector == 1 || s_Connector == 3);
                    p.Set(AirportPart.Tunnel, s_Connector >= 2);
                }

                return p;
            });

        /// <summary>A gate lounge or bus gate by its place and the way it faces the apron.</summary>
        static PathToolSpec PointTool(string id, AirportPartKind kind) => PartTool(id,
            Translations.Mark("Click where it stands on the terminal's face, then towards the apron. The submenu sets its code letter."),
            2, 2, 4f, points =>
            {
                float2 d = points[1].xz - points[0].xz;
                var p = new AirportPart { Kind = kind, Letter = s_StandLetter, HeadingDeg = AirportRunway.NormaliseDegrees(math.degrees(math.atan2(d.x, d.y))) };
                p.Points.Add((points[0].x, points[0].z));
                return p;
            });

        /// <summary>A click in a hall or satellite adds (or takes away) the submenu's processor.</summary>
        static PathToolSpec ProcessorsTool() => PickSpec("transport.airport.processors",
            Translations.Mark("Click in a terminal hall to add the processor the submenu shows; the submenu also sets how many."),
            (em, at) =>
            {
                Core.Air.Airport a = AirportEditor.Book(em).FindAt(at.x, at.z);
                if (a?.Plan == null) return (null, null);
                AirportPart hall = null;
                foreach (AirportPart p in a.Plan.Parts)
                {
                    if (AirportTerminals.IsTerminalBuilding(p.Kind) && AirportTerminals.Inside(p, (at.x, at.z)))
                    {
                        hall = p;
                        break;
                    }
                }

                if (hall == null) return (null, null);
                AirportPartKind kind = s_Processors[s_Processor];
                CodeLetter letter = s_Processor == 5 ? CodeLetter.E : CodeLetter.C;
                int unit = kind == AirportPartKind.Retail ? 100 : 1;
                int have = 0;
                foreach (AirportPart p in a.Plan.Parts)
                {
                    if (p.Kind != kind || AirportTerminals.BuildingOf(a.Plan, p) != hall) continue;
                    if (kind == AirportPartKind.Reclaim && AirportTerminals.WideBelt(p) != (letter >= CodeLetter.D)) continue;
                    have += p.Count;
                }

                int count = math.max(0, have + s_Steps[s_ProcessorStep] * unit);
                // TRANSLATORS: A text in the path tools hud: a processor of a terminal hall and how many it will have; {0} is its name, {1} a number
                return (Translations.T("{0}: {1}", ProcessorName(s_Processor), count), new SetAirportProcessorsCommand(a.Number, hall.Id, kind, letter, count));
            },
            c => c is SetAirportProcessorsCommand s ? s.Reason != null ? Translations.T(s.Reason) : Translations.T("Built.") + Cost(s.CostCents) : null);
    }
}
