using System;
using System.Collections.Generic;
using OpenSquare.Commands;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// Ferry, cable car, helicopter and funicular lines in the lines panel
    /// (issues #613 and #828): a chip each beside the others, and, picked, the
    /// line's name and colour, its figures, its settings (a ferry's timetable)
    /// and closing it, through their commands.
    /// </summary>
    public sealed partial class LinesPanel
    {
        /// <summary>The ferry, cable car, funicular or helicopter line picked, or null (a bus, rail or monorail line is shown).</summary>
        (NamedLineKind kind, int number)? m_Other;

        (NamedLineKind kind, int number)? m_ShownOther;
        (uint ferries, uint ropeways, uint funiculars, uint helicopters, uint seaplanes, uint bases) m_ShownOthers;

        /// <summary>A line of one of these kinds, as its chip needs it.</summary>
        struct OtherLine
        {
            public NamedLineKind Kind;
            public int Number;
            public int Colour;
        }

        /// <summary>True when these lines changed (or another was picked) since the panel was drawn; notes the new state.</summary>
        bool OthersChanged(EntityManager em)
        {
            SeaplaneSystem seaplanes = SeaplaneSystem.Of(em.World);
            (uint, uint, uint, uint, uint, uint) versions = (FerryEditor.Version(em), RopewayEditor.Version(em), FunicularLines.Version,
                HeliShuttleSystem.Of(em.World)?.Lines.Version ?? 0u, seaplanes?.Lines.Version ?? 0u, seaplanes?.Book.Revision ?? 0u);
            bool linesChanged = !versions.Equals(m_ShownOthers);
            if (!linesChanged && m_Other.Equals(m_ShownOther))
            {
                return false;
            }

            // An edit sent for a ferry's timetable has been answered.
            if (linesChanged) m_Pending = null;
            m_ShownOthers = versions;
            m_ShownOther = m_Other;
            return true;
        }

        static List<OtherLine> OtherLines(EntityManager em)
        {
            var result = new List<OtherLine>();
            foreach ((Entity _, FerryLine l) in FerryEditor.Lines(em))
            {
                result.Add(new OtherLine { Kind = NamedLineKind.Ferry, Number = l.Number, Colour = l.ColourRgb });
            }

            foreach ((Entity _, CableCarLine l) in RopewayEditor.Lines(em))
            {
                result.Add(new OtherLine { Kind = NamedLineKind.CableCar, Number = l.Number, Colour = l.ColourRgb });
            }

            foreach ((Entity _, Funicular l) in FunicularLines.All(em))
            {
                result.Add(new OtherLine { Kind = NamedLineKind.Funicular, Number = l.Number, Colour = l.ColourRgb });
            }

            HeliShuttleSystem helicopters = HeliShuttleSystem.Of(em.World);
            if (helicopters != null)
            {
                foreach (HeliLine l in helicopters.Lines.Lines)
                {
                    result.Add(new OtherLine { Kind = NamedLineKind.Helicopter, Number = l.Number, Colour = l.ColourRgb });
                }
            }

            AddSeaplaneLines(em, result);
            result.Sort((a, b) => a.Kind != b.Kind ? a.Kind.CompareTo(b.Kind) : a.Number.CompareTo(b.Number));
            return result;
        }

        static Icon OtherIcon(NamedLineKind kind) => kind switch
        {
            NamedLineKind.Ferry => new Icon(IconKind.Water),
            NamedLineKind.CableCar => new Icon("cable-car"),
            NamedLineKind.Funicular => new Icon(IconKind.Mountain),
            NamedLineKind.Seaplane => new Icon(IconKind.Departures),
            _ => new Icon("wind"),
        };

        static string OtherTitle(NamedLineKind kind, string label) => kind switch
        {
            // TRANSLATORS: A text in the lines panel. {0} is the label
            NamedLineKind.Ferry => Translations.T("Ferry line {0}", label),
            // TRANSLATORS: A text in the lines panel. {0} is the label
            NamedLineKind.CableCar => Translations.T("Cable car {0}", label),
            // TRANSLATORS: A text in the lines panel. {0} is the label
            NamedLineKind.Funicular => Translations.T("Funicular {0}", label),
            // TRANSLATORS: A seaplane line in the lines panel. {0} is the label
            NamedLineKind.Seaplane => Translations.T("Seaplane line {0}", label),
            // TRANSLATORS: A text in the lines panel. {0} is the label
            _ => Translations.T("Helicopter shuttle {0}", label),
        };

        /// <summary>Adds a chip per ferry, cable car, funicular and helicopter line; returns the lines.</summary>
        List<OtherLine> AddOtherChips(EntityManager em)
        {
            List<OtherLine> lines = OtherLines(em);
            if (m_Other is (NamedLineKind kind, int picked) && !lines.Exists(l => l.Kind == kind && l.Number == picked))
            {
                m_Other = null;
            }

            foreach (OtherLine line in lines)
            {
                (NamedLineKind kind, int number) key = (line.Kind, line.Number);
                var chip = new Button(() =>
                {
                    m_Other = key;
                    m_SelectedMonorail = 0;
                });
                chip.AddToClassList("os-line-chip");
                chip.SetSelected(m_Other.Equals(key));
                chip.style.backgroundColor = ToColor(line.Colour);
                Icon icon = OtherIcon(line.Kind);
                icon.AddToClassList("os-icon-sm");
                icon.AddToClassList("os-lead-sm");
                chip.Add(icon);
                chip.Add(Ui.Raw(line.Number.ToString(Translations.Culture), "os-line-chip-number"));
                chip.tooltip = OtherTitle(line.Kind, LineLabels.Of(line.Number.ToString(Translations.Culture), TransitLineNames.Get(em, line.Kind, line.Number)));
                m_List.Add(chip);
            }

            AddSeaplaneBaseChips(em);
            return lines;
        }

        /// <summary>What a picked line's head row needs, and what closing it sends.</summary>
        sealed class OtherDetail
        {
            public string TypeName;
            public int Colour;
            public int ColourRgb;
            public Action<int> SetColour;
            public Action Remove;
            public float3? At;
        }

        /// <summary>The picked line's head, name, colour, settings and figures. False when it is gone.</summary>
        bool BuildOtherDetail(EntityManager em)
        {
            if (!(m_Other is (NamedLineKind kind, int number)))
            {
                return false;
            }

            OtherDetail d = Describe(em, kind, number);
            if (d == null)
            {
                return false;
            }

            var head = Ui.Box("os-row", "os-lines-section");
            var badge = Ui.Box("os-row", "os-line-badge");
            badge.style.backgroundColor = ToColor(d.ColourRgb);
            Icon icon = OtherIcon(kind);
            icon.AddToClassList("os-lead-sm");
            badge.Add(icon);
            badge.Add(Ui.Raw(number.ToString(Translations.Culture), "os-line-badge-number"));
            badge.tooltip = OtherTitle(kind, number.ToString(Translations.Culture));
            head.Add(badge);

            int nextColour = LineColours.Next(d.Colour, number);
            var swatch = new Button(() => d.SetColour(nextColour));
            swatch.AddToClassList("os-icon-button");
            swatch.style.backgroundColor = ToColor(d.ColourRgb);
            swatch.Add(new Icon("paintbrush"));
            swatch.tooltip = Translations.T("Line colour on the map: click for the next one");
            head.Add(swatch);
            head.Add(Ui.Raw(d.TypeName, "os-grow"));
            if (d.At is float3 at)
            {
                head.Add(Small(IconKind.Follow, "Show this line", () => FlyTo(at)));
            }

            head.Add(Ui.IconButton(IconKind.Remove, "Close this line", () =>
            {
                d.Remove();
                m_Other = null;
            }));
            m_Detail.Add(head);
            BuildNameAndColour(kind, number, TransitLineNames.Get(em, kind, number), d.ColourRgb, d.SetColour);

            BuildMoverFareCheck(em, kind, number); // #1554

            // The figures change while the panel is open: they are drawn again each second.
            m_Stats = Ui.Box("os-col");
            m_Detail.Add(m_Stats);

            if (kind == NamedLineKind.Ferry)
            {
                Entity e = FerryEditor.FindLine(em, number);
                FerryType type = FerryCatalog.Type(em.GetComponentData<FerryLine>(e).TypeId);
                if (type != null)
                {
                    m_Detail.Add(SectionTitle(IconKind.Calendar, "Timetable: how often ferries sail; the fleet follows it (5 minutes or more apart)"));
                    var standard = Ui.Box("os-row", "os-lines-section");
                    standard.Add(Ui.Button("Back to the standard timetable", () => CommandQueue.Enqueue(new SetFerryTimetableCommand(number, null))));
                    m_Detail.Add(standard);
                    BuildTimetable(number, m_Pending != null && m_PendingLine == TimetableKey(number) ? m_Pending : FerryEditor.TimetableOf(em, e, type));
                }
            }

            return true;
        }

        static OtherDetail Describe(EntityManager em, NamedLineKind kind, int number)
        {
            switch (kind)
            {
                case NamedLineKind.Ferry:
                {
                    Entity e = FerryEditor.FindLine(em, number);
                    if (e == Entity.Null) return null;
                    FerryLine line = em.GetComponentData<FerryLine>(e);
                    FerryType type = FerryCatalog.Type(line.TypeId);
                    FerryRoute route = FerryEditor.Route(em, e);
                    return new OtherDetail
                    {
                        TypeName = type != null ? Translations.T(type.Name) : line.TypeId,
                        Colour = line.Colour,
                        ColourRgb = line.ColourRgb,
                        SetColour = c => CommandQueue.Enqueue(new SetFerryColourCommand(number, c)),
                        Remove = () => CommandQueue.Enqueue(new RemoveFerryLineCommand(number)),
                        At = route.Points.Count > 0 ? new float3(route.Points[0].x, 0f, route.Points[0].z) : (float3?)null,
                    };
                }

                case NamedLineKind.CableCar:
                {
                    Entity e = RopewayEditor.FindLine(em, number);
                    if (e == Entity.Null) return null;
                    CableCarLine line = em.GetComponentData<CableCarLine>(e);
                    RopewayType type = RopewayCatalog.Type(line.TypeId);
                    List<RopewaySupport> supports = RopewayEditor.Supports(em, e);
                    return new OtherDetail
                    {
                        TypeName = type != null ? Translations.T(type.Name) : line.Type.ToString(),
                        Colour = line.Colour,
                        ColourRgb = line.ColourRgb,
                        SetColour = c => CommandQueue.Enqueue(new SetCableCarColourCommand(number, c)),
                        Remove = () => CommandQueue.Enqueue(new RemoveCableCarLineCommand(number)),
                        At = supports.Count > 0 ? new float3(supports[0].X, supports[0].Y, supports[0].Z) : (float3?)null,
                    };
                }

                case NamedLineKind.Funicular:
                {
                    Entity e = FunicularLines.FindLine(em, number);
                    if (e == Entity.Null) return null;
                    Funicular line = em.GetComponentData<Funicular>(e);
                    // Taken up by a point of its own track, which no other funicular's comes near.
                    float3 middle = FunicularLines.PointAlong(line, FunicularLines.Track(em, e, line), line.LengthM * 0.5f);
                    return new OtherDetail
                    {
                        TypeName = line.TypeInfo != null ? Translations.T(line.TypeInfo.Name) : line.Type.ToString(),
                        Colour = line.Colour,
                        ColourRgb = line.ColourRgb,
                        SetColour = c => CommandQueue.Enqueue(new SetFunicularColourCommand(number, c)),
                        Remove = () => CommandQueue.Enqueue(new RemoveFunicularCommand(middle, 1f)),
                        At = line.Bottom,
                    };
                }

                case NamedLineKind.Helicopter:
                {
                    HeliShuttleSystem system = HeliShuttleSystem.Of(em.World);
                    HeliLine line = system?.Lines.Line(number);
                    if (line == null) return null;
                    HelicopterServiceType type = TransportContent.Current.Helicopters.Find(line.TypeId);
                    return new OtherDetail
                    {
                        TypeName = type != null ? Translations.T(type.Name) : line.TypeId,
                        Colour = line.Colour,
                        ColourRgb = line.ColourRgb,
                        SetColour = c => CommandQueue.Enqueue(new SetHeliLineColourCommand(number, c)),
                        Remove = () => CommandQueue.Enqueue(new RemoveHeliLineCommand(number)),
                        At = system.Pads(em, out _).TryGetValue(line.FromPad, out HeliPad pad) ? new float3(pad.X, 0f, pad.Z) : (float3?)null,
                    };
                }

                case NamedLineKind.Seaplane: return DescribeSeaplane(em, number);

                default:
                    return null;
            }
        }

        void RefreshOtherStats(EntityManager em)
        {
            if (m_Stats == null || !(m_Other is (NamedLineKind kind, int number)))
            {
                return;
            }

            m_Stats.Clear();
            foreach (string figure in OtherFigures(em, kind, number))
            {
                m_Stats.Add(Ui.Raw(figure, "os-note"));
            }
        }

        static List<string> OtherFigures(EntityManager em, NamedLineKind kind, int number)
        {
            var figures = new List<string>();
            switch (kind)
            {
                case NamedLineKind.Ferry:
                {
                    Entity e = FerryEditor.FindLine(em, number);
                    if (e == Entity.Null) break;
                    FerryLine line = em.GetComponentData<FerryLine>(e);
                    FerryRoute route = FerryEditor.Route(em, e);
                    (int vessels, int headway) = FerrySystem.Of(em.World)?.Service(number) ?? (0, 0);
                    // TRANSLATORS: A text in the lines panel. {0} is the piers; {1} is a length; {2} is the vessels
                    figures.Add(Translations.T("{0} piers, {1} over the water, {2} vessels.", route.Piers, DisplayUnits.Length(route.Metres), vessels));
                    // TRANSLATORS: A text in the lines panel. {0} is a value
                    figures.Add(headway > 0 ? Translations.T("Sailing every {0} min now.", (headway + 59) / 60) : Translations.T("Not sailing now."));
                    // Its vessels give way to other boats and may run late (#955).
                    int late = OpenSquare.Simulation.Shipping.FleetBoats.Ferries.LateSeconds(number);
                    if (late >= 60)
                    {
                        // TRANSLATORS: a ferry line's delay in the lines panel; {0} is whole minutes.
                        figures.Add(Translations.T("Running {0} min late: its vessels gave way to other boats.", late / 60));
                    }
                    // TRANSLATORS: A text in the lines panel. {0} is a number; {1} is a number; {2} is an amount of money
                    figures.Add(Translations.T("Riders: {0} this month, {1} last month. Fares {2} this month.",
                        DisplayUnits.Count(line.RidersThisMonth), DisplayUnits.Count(line.RidersLastMonth), MunicipalBudget.Money(line.FaresThisMonthCents)));
                    if (FerryCatalog.Type(line.TypeId)?.CarriesCars == true)
                    {
                        // TRANSLATORS: A text in the lines panel. {0} is the cars this month; {1} is the cars last month; {2} is an amount of money
                        figures.Add(Translations.T("{0} cars this month ({1} last month), {2}.", line.CarsThisMonth, line.CarsLastMonth,
                            MunicipalBudget.Money(line.CarFaresThisMonthCents)));
                    }

                    break;
                }

                case NamedLineKind.CableCar:
                {
                    Entity e = RopewayEditor.FindLine(em, number);
                    if (e == Entity.Null) break;
                    CableCarLine line = em.GetComponentData<CableCarLine>(e);
                    RopewayType type = RopewayCatalog.Type(line.TypeId);
                    RopewayLayout built = RopewayLayout.Of(RopewayEditor.Supports(em, e));
                    // TRANSLATORS: A text in the lines panel. {0} is the stations; {1} is a length; {2} is the towers; {3} is the type
                    figures.Add(Translations.T("{0} stations, {1} of rope, {2} towers, {3} people an hour each way.",
                        built.Stations, DisplayUnits.Length(built.RopeMetres), built.Towers, type?.CapacityPerHour ?? 0));
                    // TRANSLATORS: A text in the lines panel. {0} is a number; {1} is a number; {2} is an amount of money
                    figures.Add(Translations.T("Riders: {0} this month, {1} last month. Fares {2} this month.",
                        DisplayUnits.Count(line.RidersThisMonth), DisplayUnits.Count(line.RidersLastMonth), MunicipalBudget.Money(line.FaresThisMonthCents)));
                    if (type != null && type.IsSkiLift)
                    {
                        // TRANSLATORS: A text in the lines panel. {0} is the t
                        // Whether the lift runs now: the wind, and the snow for one on it (#426).
                        figures.Add(Translations.T("The lift is {0}.", Translations.T(RopewayOperation.Describe(RopewaySystem.StatusNow(em, type, e)))));
                    }

                    break;
                }

                case NamedLineKind.Funicular:
                {
                    Entity e = FunicularLines.FindLine(em, number);
                    if (e == Entity.Null) break;
                    Funicular f = em.GetComponentData<Funicular>(e);
                    // TRANSLATORS: A text in the lines panel. {0} is a length; {1} is a height; {2} is the null
                    figures.Add(Translations.T("{0} of track climbing {1}, {2} riders an hour.", DisplayUnits.Length(f.LengthM), DisplayUnits.Height(f.RiseM),
                        f.TypeInfo != null ? Funiculars.CapacityPerHour(f.TypeInfo, f.LengthM) : 0));
                    // TRANSLATORS: A text in the lines panel. {0} is a number; {1} is an amount of money; {2} is an amount of money; {3} is a number
                    figures.Add(Translations.T("Yesterday: {0} riders, fares {1}, costs {2}. Today so far {3} riders.",
                        DisplayUnits.Count(f.RidersYesterday), MunicipalBudget.Money(f.FaresYesterday), MunicipalBudget.Money(f.CostYesterday),
                        DisplayUnits.Count(f.RidersToday)));
                    break;
                }

                case NamedLineKind.Seaplane:
                    SeaplaneFigures(em, number, figures);
                    break;

                case NamedLineKind.Helicopter:
                {
                    HeliShuttleSystem helicopters = HeliShuttleSystem.Of(em.World);
                    HeliLine line = helicopters?.Lines.Line(number);
                    if (line == null) break;
                    HeliShuttleDay day = line.Stats.LastDay;
                    if (!line.Flying) figures.Add(Translations.T("Not flying: a pad is gone, its craft is not yet on the market, or its way is refused."));
                    // The town has closed in on a pad (#1728): it flies on.
                    Dictionary<long, HeliPad> pads = helicopters.Pads(em, out _);
                    if (HeliLineSet.OutgrownWarning(line, id => pads.TryGetValue(id, out HeliPad p) ? p : (HeliPad?)null, id => TransportContent.Current.Helicopters.Find(id)) is string warning)
                        figures.Add(Translations.T(warning));
                    // TRANSLATORS: A text in the lines panel. {0} is the departures; {1} is a number; {2} is a number; {3} is an amount of money; {4} is an amount of money
                    figures.Add(Translations.T("Last day: {0} flights, {1} passengers ({2} to or from planes), fares {3}, costs {4}.",
                        day.Departures, DisplayUnits.Count(day.Passengers), DisplayUnits.Count(day.AirportPassengers),
                        MunicipalBudget.Money(day.FareCents), MunicipalBudget.Money(day.CostCents)));
                    // TRANSLATORS: A text in the lines panel. {0} is a number; {1} is a number
                    figures.Add(Translations.T("Since it opened: {0} flights, {1} passengers.", DisplayUnits.Count(line.Stats.Flights), DisplayUnits.Count(line.Stats.Passengers)));
                    break;
                }
            }

            return figures;
        }

        /// <summary>Whether the timetable on show is a ferry's.</summary>
        bool FerryTimetableShown => m_Other is (NamedLineKind kind, int _) && kind == NamedLineKind.Ferry;

        /// <summary>The key an edit waiting to apply is kept under: a ferry's number and a bus line's may be the same.</summary>
        int TimetableKey(int number) => FerryTimetableShown ? -number : number;

        /// <summary>
        /// Whether the timetable on show may be sent: what its line accepts, the
        /// same check the command makes on every machine (issues #1055, #1076).
        /// A ferry's refusal is told by the pointer, and so is one of the
        /// contract a concessionaire's player runs the line under (issue #1412).
        /// </summary>
        bool TimetableFits(int number, Timetable t)
        {
            if (!FerryTimetableShown)
            {
                if (TransportEditor.TimetableProblem(t) != null) return false;
                string contract = TryWorld(out EntityManager em, out _) && !UnderContract(em, number) ? LineContracts.TimetableRefusal(em, number, t) : null;
                if (contract != null) SentCommands.Tell(contract);
                return contract == null;
            }

            string problem = FerryEditor.TimetableProblem(t);
            if (problem != null) SentCommands.Tell(problem);
            return problem == null;
        }

        /// <summary>Sends the timetable on show to its line; as its contract, when another player's company runs it for the town (issue #1412).</summary>
        void SendTimetable(int number, Timetable t)
        {
            if (FerryTimetableShown) CommandQueue.Enqueue(new SetFerryTimetableCommand(number, t));
            else if (TryWorld(out EntityManager em, out _) && UnderContract(em, number)) CommandQueue.Enqueue(new SetLineContractCommand(number, t));
            else CommandQueue.Enqueue(new SetBusLineTimetableCommand(number, t));
        }
    }
}
