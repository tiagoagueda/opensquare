using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Simulation.Stations;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// Inspects a stop or station (issue #721): a click on it shows the lines
    /// calling there, each in its colour with its number and the name the
    /// player gave it, and the next departures (issue #676). A station drawn with
    /// the station tool (#1576), or one rebuilt from its parts, opens the same
    /// card by a click on any of its platforms or parts, with its staff,
    /// platforms and parts (<see cref="StationCard"/>). The target is what the
    /// lines call at: the facility, or the drawn station.
    /// </summary>
    public sealed class TransitStopInspector : IInspector
    {
        public static readonly TransitStopInspector Instance = new TransitStopInspector();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install() => InspectPanel.Register(Instance);

        /// <summary>How near a click on the ground must be to a stop to pick it, metres.</summary>
        const float PickRadius = 5f;

        public bool TryPick(EntityManager em, Ray ray, float groundDistance, out InspectTarget target, out float distance)
        {
            target = default;
            distance = float.MaxValue;
            if (!RoadInspector.PickSurface(em, ray, groundDistance, out float3 p, out float surface, out Entity deck)) return false; // #1765: a stop on a bridge
            float best = PickRadius;
            Entity found = Entity.Null;
            foreach ((Entity e, TransportFacility f) in TransportEditor.Facilities(em))
            {
                TransportFacilityType type = TransportCatalog.Type(f.Type.ToString());
                float d = math.distance(f.Position.xz, new float2(p.x, p.z));
                if (type != null && type.IsShuttleTerminal)
                {
                    // A car-shuttle terminal is 800 m long (#1197): anywhere on its site picks it.
                    float2 off = new float2(p.x, p.z) - f.Position.xz;
                    float along = math.dot(off, f.Forward), across = math.dot(off, new float2(f.Forward.y, -f.Forward.x));
                    if (math.abs(across) <= type.Width * 0.5f && math.abs(along) <= type.Depth * 0.5f) d = math.min(d, PickRadius * 0.5f);
                }

                if (type != null && type.IsStop && d < best && RoadInspector.OnSurface(f.Position, p, deck))
                {
                    best = d;
                    found = e;
                }
            }

            // Before the road it stands beside, behind whatever stands in front of the ground.
            if (found != Entity.Null) distance = surface + 0.25f;
            if (StationCard.TryPick(em, ray, groundDistance, out Entity station, out float at) && at < distance)
            {
                found = station;
                distance = at;
            }

            if (found == Entity.Null) return false;
            target = new InspectTarget(found);
            return true;
        }

        public bool Exists(EntityManager em, in InspectTarget target) =>
            target.Entity != Entity.Null && LinePlatforms.IsStop(em, target.Entity);

        public void Fill(EntityManager em, in InspectTarget target, InspectView view)
        {
            Entity stop = target.Entity;
            Entity station = LinePlatforms.StationOfStop(em, stop); // its platforms and parts, for a station that has them
            float3 position = LinePlatforms.PositionOf(em, stop);
            view.GoTo(position);
            view.Lens("transit.lines");
            if (em.HasComponent<TransportFacility>(stop))
            {
                TransportFacility facility = em.GetComponentData<TransportFacility>(stop);
                TransportFacilityType type = TransportCatalog.Type(facility.Type.ToString());
                view.Title(IconKind.BusStop, type != null ? Translations.T(type.Name) : facility.Type.ToString());
                NeedsChecklist.Transport(em, stop, facility, type, view);   // issue #609
                ShuttleTerminalCard.Fill(em, stop, type, view);              // a car-shuttle terminal's queue (#1197)
            }
            else
            {
                view.Title(IconKind.Train, PlatformGuard.NameOf(em.GetComponentData<Station>(stop))); // drawn with the station tool (#1576)
                view.Edit(StationHud.ToolId);
            }

            StationCard.FillState(em, stop, station, view); // staff, cost, riders, turned away (#1511, #1519, #1533)
            StationAccessCard.Fill(em, station, view); // step-free or not (#1391)
            StationCrowdingCard.Fill(em, station, view); // crowded platforms (#1399)
            if (em.HasComponent<TransportFacility>(stop)) StationAccessCard.FillConvert(em, stop, view); // convert to preset (#1396)
            if (TransportEditor.IslandStepFreeNote(em, stop) is string notStepFree) // an island stop whose crossing is gone (#1559)
            {
                // TRANSLATORS: Title of a row on an island or median stop's card: its crossing was taken away, so people who need step-free access cannot reach it. Short text: keep the translation short too
                view.Row(IconKind.Warning, Translations.T("Not step-free"), Translations.T(notStepFree), FactTone.Warning);
            }
            StationFareCard.FillValidators(em, stop, view); // a drawn street stop's ticket validators (#1557)
            WhoCalls(em, stop, view); // a tram island or cape: buses call too, or trams only (#1558)

            StationCard.FillPlatforms(em, station, view); // its platforms and parts (#1576)
            List<Entity> platforms = LinePlatforms.PlatformsAt(em, stop);

            view.Section(IconKind.BusLine, Translations.T("Lines calling here"));
            List<(Entity e, BusLine line)> lines = TransportEditor.Lines(em);
            lines.Sort((a, b) => a.line.Number.CompareTo(b.line.Number));
            int calling = 0;
            Dictionary<Entity, Entity> oldStations = LineFares.StationsByFacility(em); // fare checks here (#1549)
            var callingLines = new List<Entity>();
            foreach ((Entity e, BusLine line) in lines)
            {
                if (!TransportEditor.CallsAt(em, e, line, stop)) continue;
                calling++;
                callingLines.Add(e);
                (float r, float g, float b) = LineColours.Rgb(line.ColourRgb);
                string label = LineLabels.Of(line.Number.ToString(Translations.Culture), TransitLineNames.Get(em, e));
                var chip = Ui.Raw(label, "os-line-badge");
                chip.enableRichText = false; // a player's text, shown as typed
                chip.style.backgroundColor = UiColours.FromFloats(r, g, b);
                chip.style.color = UiColours.OnGround(LineColours.Dark(line.ColourRgb));
                var row = Ui.Box("os-row", "os-inspect-row");
                row.Add(chip);
                VisualElement fare = StationFareCard.Mark(LineFares.AtStop(em, e, stop, oldStations)); // how its fares are checked here (#1549)
                if (fare != null) row.Add(fare);
                VisualElement picker = StationCard.Picker(em, e, stop, platforms); // which platform its trains stand at (#1511)
                if (picker != null) row.Add(picker);
                view.Add(row);
            }

            StationFareCard.Fill(em, stop, callingLines, view); // a part the lines need is missing (#1549)

            if (calling == 0)
            {
                view.Note(Translations.T("No line calls here yet."));
                return;
            }

            Departures(em, stop, lines, view);
            Changes(em, stop, position, lines, view);
        }

        /// <summary>
        /// Whether buses call at a drawn tram island or cape (#1558, C2): one row, a picture and a word, the reason on
        /// mouse-over. Nothing for other stops (a kerbside stop's buses have their own, and a bus stop is a bus stop).
        /// </summary>
        static void WhoCalls(EntityManager em, Entity stop, InspectView view)
        {
            if (!TransportEditor.IsDrawnStreetStop(em, stop)) return;
            StreetStop drawn = em.GetComponentData<StreetStop>(stop);
            if ((drawn.Serves & StreetStopServes.Trams) == 0 || (drawn.Layout != StreetStopLayout.Island && drawn.Layout != StreetStopLayout.Cape)) return;
            if (StreetStopBuses.Both(drawn.Serves))
            {
                // TRANSLATORS: On a tram island's or cape's card (#1558): bus lines may call here too. Short text: keep the translation short too
                view.Row(IconKind.BusShelter, Translations.T("Buses call too"),
                    // TRANSLATORS: Mouse-over of "Buses call too" on a tram stop's card (#1558).
                    Translations.T("Buses stop in the tram track lane at its edge, as trams do"));
            }
            else
            {
                // TRANSLATORS: On a tram island's or cape's card (#1558): only tram lines may call here. Short text: keep the translation short too
                view.Row(IconKind.Tram, Translations.T("Trams only"),
                    // TRANSLATORS: Mouse-over of "Trams only" on a tram stop's card (#1558).
                    Translations.T("It was drawn for trams: bus lines cannot call here"));
            }
        }

        /// <summary>The most ways to change a card lists.</summary>
        const int ChangeRows = 6;

        /// <summary>Waits for the lines here and the walks to the lines at stops near it (issue #722, <see cref="StopTransfers"/>).</summary>
        static void Changes(EntityManager em, Entity stop, float3 position, List<(Entity e, BusLine line)> lines, InspectView view)
        {
            BusService service = TransportSystem.Of(em.World)?.Buses;
            TransitHub hub = TransitHubSystem.Of(em.World)?.Hubs.HubOf(HubMemberKind.Stop, (long)PersistentIds.Of(em, stop));
            var here = new List<StopLine>();
            var nearby = new Dictionary<Entity, NearbyStop>();
            var entities = new Dictionary<int, Entity>();
            var colours = new Dictionary<int, BusLine>();
            foreach ((Entity e, BusLine line) in lines)
            {
                BusService.Line running = service?.LineByNumber(line.Number);
                var l = new StopLine { Line = line.Number, HeadwaySeconds = running == null || running.Suspended ? 0 : running.HeadwayNow };
                entities[line.Number] = e;
                colours[line.Number] = line;
                bool calls = TransportEditor.CallsAt(em, e, line, stop); // either way (#1321)
                foreach (BusLineStop s in em.GetBuffer<BusLineStop>(e, true))
                {
                    if (s.Stop != stop && !nearby.ContainsKey(s.Stop) && LinePlatforms.PositionOf(em, s.Stop, out float3 at))
                    {
                        long key = (long)PersistentIds.Of(em, s.Stop);
                        nearby[s.Stop] = new NearbyStop
                        {
                            X = at.x, Z = at.z, InsideSeconds = StairSeconds(em, service, s.Stop), Lines = new List<StopLine>(),
                            Walk = service != null && service.DrawnStations.TryGetValue(key, out StationWalk walk) ? walk : null, // its ticket gates (#1613)
                            SameHub = hub != null && hub.Contains(HubMemberKind.Stop, key),
                        };
                    }
                }

                if (calls)
                {
                    here.Add(l);
                    continue;
                }

                foreach (BusLineStop s in em.GetBuffer<BusLineStop>(e, true))
                {
                    if (nearby.TryGetValue(s.Stop, out NearbyStop n) && !n.Lines.Exists(x => x.Line == l.Line))
                    {
                        n.Lines.Add(l);
                    }
                }
            }

            // A stop other lines call at only counts for lines that do not call here as well.
            var near = new List<NearbyStop>(nearby.Values);
            List<TransferOption> options = StopTransfers.Options(position.x, position.z, here, near, StairSeconds(em, service, stop));
            if (options.Count == 0)
            {
                return;
            }

            view.Section(IconKind.Wait, Translations.T("Waits and changes"));
            for (int i = 0; i < options.Count && i < ChangeRows; i++)
            {
                TransferOption o = options[i];
                var row = Ui.Box("os-row", "os-inspect-row");
                row.Add(LineBadge(em, entities[o.Line], colours[o.Line]));
                if (o.WalkMetres > 0f)
                {
                    // TRANSLATORS: Row of a transit stop's inspector: how far it is on foot to another stop or line. {0} is a length with its unit.
                    row.Add(Ui.Raw(Translations.T("{0} walk", DisplayUnits.Length(o.WalkMetres)), "os-note"));
                }

                if (o.StairSeconds > 0f)
                {
                    // TRANSLATORS: Row of a transit stop's inspector: time spent on stairs, escalators and gates to and from underground platforms. {0} is a number of minutes.
                    row.Add(Ui.Raw(Translations.T("{0} min on stairs", DisplayUnits.Number(o.StairSeconds / 60.0, "0.#")), "os-note"));
                }

                row.Add(Ui.Box("os-grow"));
                // TRANSLATORS: A text in the transit stop inspector (element os-inspect-value). Short text: keep the translation short too
                row.Add(Ui.Raw(o.TotalSeconds < 0f ? Translations.T("not running")
                    // TRANSLATORS: A text in the transit stop inspector (element os-inspect-value). {0} is a number
                    : Translations.T("{0} min", DisplayUnits.Number(o.TotalSeconds / 60.0, "0.#")), "os-inspect-value"));
                row.tooltip = o.WalkMetres > 0f
                    ? Translations.T("A change to this line: the walk to its nearest stop and half its headway, the wait of a rider arriving at random")
                    : Translations.T("The wait here for this line: half its headway, for a rider arriving at random");
                view.Add(row);
            }
        }

        /// <summary>Seconds from the street down to the platforms of an underground stop by its quickest way in (stairs, escalators, gates); 0 for a stop above ground (issue #722).</summary>
        static float StairSeconds(EntityManager em, BusService service, Entity stop)
        {
            if (service == null || !em.Exists(stop)) return 0f;
            long key = (long)PersistentIds.Of(em, stop);
            // A drawn station's own ways in (#1391), else an underground stop's stair heads.
            List<TransitGraph.StopEntrance> ways = service.DrawnStations.TryGetValue(key, out StationWalk walk) ? walk.StreetEntrances() : null;
            if (ways == null && !service.StopAccess.TryGetValue(key, out ways) || ways.Count == 0) return 0f;

            float best = float.PositiveInfinity;
            foreach (TransitGraph.StopEntrance w in ways)
            {
                best = System.Math.Min(best, w.InsideSeconds);
            }

            return best;
        }

        /// <summary>The most departures a card shows, and the most from one line each way.</summary>
        const int BoardRows = 8, BoardRowsPerPlace = 2;

        /// <summary>The next departures from this stop (issue #676, <see cref="DepartureBoard"/>), and the lines with none and why.</summary>
        static void Departures(EntityManager em, Entity stop, List<(Entity e, BusLine line)> lines, InspectView view)
        {
            // TRANSLATORS: A text in the transit stop inspector, beside the clock icon. Short text: keep the translation short too
            view.Section(IconKind.Clock, Translations.T("Next departures"));
            BusService service = TransportSystem.Of(em.World)?.Buses;
            using EntityQuery clocks = em.CreateEntityQuery(ComponentType.ReadOnly<SimClock>());
            if (service == null || !clocks.TryGetSingleton(out SimClock clock))
            {
                return;
            }

            long key = (long)PersistentIds.Of(em, stop);
            long dayNumber = GameCalendar.DayNumber(clock.CalendarMs);
            ServiceDay day = Timetable.DayOf((int)dayNumber, Core.People.PublicHolidayCalendar.Current.IsHoliday((int)dayNumber));
            int minute = (int)((clock.CalendarMs - dayNumber * GameCalendar.MsPerDay) / GameCalendar.MsPerMinute);
            var departures = new List<BoardDeparture>();
            var quiet = new List<(BusLine line, string why)>();
            var shown = new Dictionary<int, (Entity e, BusLine line, BusService.Line running)>();
            foreach ((Entity e, BusLine line) in lines)
            {
                if (!TransportEditor.CallsAt(em, e, line, stop)) continue;
                BusService.Line running = service.LineByNumber(line.Number);
                if (running == null || running.Suspended)
                {
                    // TRANSLATORS: A text in the transit stop inspector. Short text: keep the translation short too
                    quiet.Add((line, running?.CutReason ?? Translations.T("not running")));
                    continue;
                }

                var places = new List<int>();
                for (int i = 0; i < running.Round.Count; i++)
                {
                    if (running.Round[i].Key == key) places.Add(i);
                }

                List<BoardDeparture> own = DepartureBoard.Estimate(line.Number, running.LegSeconds, running.Termini, running.Plan.LayoverSeconds,
                    running.HeadwayNow, at => SinceLast(running, at, clock.Tick), Vehicles(running, clock.Tick), places, BoardRowsPerPlace,
                    running.OutsideIndex, running.OutsideSeconds);
                if (own.Count == 0)
                {
                    int from = DepartureBoard.ServiceFrom(running.Def?.Timetable, day, minute);
                    quiet.Add((line, from < 0 ? Translations.T("no more service today")
                        // TRANSLATORS: A text in the transit stop inspector. {0} is the from
                        : from > minute ? Translations.T("service from {0}", $"{from / 60:00}:{from % 60:00}")
                        : Translations.T("no vehicle on the way")));
                    continue;
                }

                departures.AddRange(own);
                shown[line.Number] = (e, line, running);
            }

            departures.Sort(DepartureBoard.Compare);
            for (int i = 0; i < departures.Count && i < BoardRows; i++)
            {
                BoardDeparture d = departures[i];
                (Entity e, BusLine line, BusService.Line running) = shown[d.Line];
                var row = Ui.Box("os-row", "os-inspect-row");
                row.Add(LineBadge(em, e, line));
                // A line there and back calls at most stops twice: say which way this one goes.
                if (running.Def != null && running.Def.Shape == LineShape.TwoWay && running.Termini.Count > 1)
                {
                    // TRANSLATORS: "outbound": A text in the transit stop inspector (element os-note). Short text: keep the translation short too | "return": A text in the transit stop inspector (element os-note). Short text: keep the translation short too
                    row.Add(Ui.Raw(d.Place < running.Termini[1] ? Translations.T("outbound") : Translations.T("return"), "os-note"));
                }

                row.Add(Ui.Box("os-grow"));
                int minutes = (int)(d.Seconds / 60f);
                // TRANSLATORS: "now": A text in the transit stop inspector (element os-inspect-value). Short text: keep the translation short too | "{0} min": A text in the transit stop inspector (element os-inspect-value). {0} is the minutes
                row.Add(Ui.Raw(minutes < 1 ? Translations.T("now") : Translations.T("{0} min", minutes), "os-inspect-value"));
                row.tooltip = Translations.T("An estimate from where the vehicles are, in the same minutes as the headways and waits");
                view.Add(row);
            }

            foreach ((BusLine line, string why) in quiet)
            {
                // TRANSLATORS: A text in the transit stop inspector. {0} is the number; {1} is the why
                view.Note(Translations.T("Line {0}: {1}", line.Number, why));
            }
        }

        static VisualElement LineBadge(EntityManager em, Entity e, BusLine line)
        {
            (float r, float g, float b) = LineColours.Rgb(line.ColourRgb);
            var chip = Ui.Raw(LineLabels.Of(line.Number.ToString(Translations.Culture), TransitLineNames.Get(em, e)), "os-line-badge");
            chip.enableRichText = false; // a player's text, shown as typed
            chip.style.backgroundColor = UiColours.FromFloats(r, g, b);
            chip.style.color = UiColours.OnGround(LineColours.Dark(line.ColourRgb));
            return chip;
        }

        static float SinceLast(BusService.Line line, int place, ulong tick) =>
            line.LastDeparture.TryGetValue(place, out ulong last) && tick >= last ? (tick - last) / (float)SimConstants.TicksPerSecond : -1f;

        static List<BoardVehicle> Vehicles(BusService.Line line, ulong tick)
        {
            var vehicles = new List<BoardVehicle>();
            foreach (BusService.Run run in line.Runs)
            {
                var v = new BoardVehicle { At = run.At };
                if (run.At >= 0 && run.At < line.LegSeconds.Count)
                {
                    if (run.Agent >= 0)
                    {
                        v.OnLeg = true;
                        v.LegElapsedSeconds = tick >= run.LegStart ? (tick - run.LegStart) / (float)SimConstants.TicksPerSecond : 0f;
                    }
                    else if (run.ShortLeg)
                    {
                        // Waiting at a passing place on the way to its next stop: about half the leg to go (from the map edge, without the time away, #1707).
                        v.OnLeg = true;
                        v.LegElapsedSeconds = (line.LegSeconds[run.At] - (run.At == line.OutsideIndex ? line.OutsideSeconds : 0)) * 0.5f;
                    }
                    else
                    {
                        v.WaitSeconds = run.ReadyTick > tick ? (run.ReadyTick - tick) / (float)SimConstants.TicksPerSecond : 0f;
                    }
                }

                vehicles.Add(v);
            }

            return vehicles;
        }
    }
}
