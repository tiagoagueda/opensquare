using System.Collections.Generic;
using OpenSquare.Commands;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Core.Underground;
using OpenSquare.Presentation.Transport;
using OpenSquare.Presentation.Underground;
using OpenSquare.Simulation.Stations;
using OpenSquare.Simulation.Transport;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// What a station's card shows besides a stop's (#1576, #1511): its staff and running cost, its riders and those a full
    /// platform turned away, its platforms, its parts, and beside each line the platforms it can call at, one click to pin
    /// one. <see cref="TransitStopInspector"/> fills the card, the same for a station drawn with the station tool, one
    /// rebuilt from its parts and an old one; <see cref="TryPick"/> finds the station under the cursor.
    /// </summary>
    public static class StationCard
    {
        // ---- picking --------------------------------------------------------------------------------------

        /// <summary>Metres round a platform's edge a click still takes.</summary>
        const float EdgeSlack = 1f;

        /// <summary>A platform or part this far under the ground is buried: it is picked only while the underground shows, metres.</summary>
        const float Buried = 1.5f;

        /// <summary>
        /// The station whose platform or part the ray meets first, as the stop its lines name (<paramref name="stop"/>: the
        /// station, or the old facility it stands for), and how far along the ray. What lies behind the ground is not
        /// picked, but for a buried platform while the underground view is on: the city over it is see-through then, so it
        /// comes before what stands on top. A monorail's station has a card of its own (<see cref="LineStationInspector"/>).
        /// </summary>
        public static bool TryPick(EntityManager em, Ray ray, float groundDistance, out Entity stop, out float distance)
        {
            stop = Entity.Null;
            distance = float.MaxValue;
            if (!StationQueries.Any(em)) return false;
            Entity best = Entity.Null;
            float nearest = float.MaxValue;
            var monorail = new HashSet<Entity>(); // stations beside a monorail's beam: their parts are not picked either
            using (EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<Platform>()))
            using (NativeArray<Entity> platforms = q.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity e in platforms)
                {
                    Platform p = em.GetComponentData<Platform>(e);
                    if (p.Station == Entity.Null) continue;
                    if (p.Kind == PlatformKind.Monorail)
                    {
                        monorail.Add(p.Station);
                        continue;
                    }

                    Take(HitPlatform(em, e, p, ray), p.Station, e);
                }
            }

            using (EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<StationPart>()))
            using (NativeArray<Entity> parts = q.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity e in parts)
                {
                    StationPart part = em.GetComponentData<StationPart>(e);
                    // The box round an underground station is the ground about it, not something to click.
                    if (part.Station == Entity.Null || monorail.Contains(part.Station) || part.Kind == StationPartKind.StationBox || part.Kind == StationPartKind.Cavern) continue;
                    Take(HitPart(part, ray), part.Station, e);
                }
            }

            if (best == Entity.Null) return false;
            stop = StopOf(em, best);
            distance = nearest;
            return stop != Entity.Null;

            void Take(float hit, Entity station, Entity what)
            {
                if (hit < 0f) return;
                Vector3 at = ray.GetPoint(hit);
                bool buried = MapSession.HasMap && at.y < MapSession.GroundHeight(at.x, at.z) - Buried;
                if (buried)
                {
                    if (UndergroundView.Mode == UndergroundViewMode.Off) return;
                    hit = math.min(hit * 1e-3f, 1f); // before what stands above it, still the nearest of several first
                }
                else if (!InspectMaths.InFrontOfGround(hit, groundDistance))
                {
                    return;
                }

                if (hit >= nearest) return;
                nearest = hit;
                best = station;
            }
        }

        /// <summary>How far along the ray it meets a platform's top, or <see cref="InspectMaths.Miss"/>.</summary>
        static float HitPlatform(EntityManager em, Entity platform, in Platform p, Ray ray)
        {
            if (!StationQueries.CurveOf(em, p.Segment, p.Side, out Core.Roads.Bezier3 curve, out float edge)) return InspectMaths.Miss;
            // First the segment's box on the map, so a click elsewhere costs nothing.
            float4 box = curve.BoundsXZ();
            float reach = edge + p.Width + EdgeSlack;
            float rise = p.HeightMm / 1000f;
            float low = math.min(math.min(curve.A.y, curve.B.y), math.min(curve.C.y, curve.D.y)) + rise;
            float high = math.max(math.max(curve.A.y, curve.B.y), math.max(curve.C.y, curve.D.y)) + rise;
            float2 middle = (box.xy + box.zw) * 0.5f, half = (box.zw - box.xy) * 0.5f + reach;
            if (InspectMaths.RayBox(ray.origin.x, ray.origin.y, ray.origin.z, ray.direction.x, ray.direction.y, ray.direction.z,
                    middle.x, middle.y, 0f, 1f, half.x, half.y, low - 0.5f, high + 0.5f) < 0f) return InspectMaths.Miss;

            // Its top, as the plane through its edge, level across.
            PlatformExtent extent = StationQueries.Extent(em, platform);
            float3 along = extent.EdgeEnd - extent.EdgeStart;
            if (math.lengthsq(along.xz) < 1e-4f) return InspectMaths.Miss;
            var across = new float3(along.z, 0f, -along.x);
            float3 up = math.normalize(math.cross(across, along));
            float facing = math.dot((float3)ray.direction, up);
            if (math.abs(facing) < 1e-5f) return InspectMaths.Miss;
            float hit = math.dot(extent.EdgeStart - (float3)ray.origin, up) / facing;
            if (hit < 0f) return InspectMaths.Miss;
            float3 at = ray.GetPoint(hit);
            List<float2> outline = StationQueries.Outline(em, platform);
            if (outline.Count < 3) return InspectMaths.Miss;
            if (PlatformGeometry.Inside(outline, at.xz)) return hit;
            for (int i = 0; i < outline.Count; i++)
            {
                if (PlatformGeometry.PointSegment(at.xz, outline[i], outline[(i + 1) % outline.Count]) <= EdgeSlack) return hit;
            }

            return InspectMaths.Miss;
        }

        /// <summary>How far along the ray it meets a part, taken as the box it is drawn in, or <see cref="InspectMaths.Miss"/>.</summary>
        static float HitPart(in StationPart part, Ray ray)
        {
            (float height, float lift) = StationPartsView.HeightOf(part);
            if (StationPartKinds.IsUnit(part.Kind)) height = math.max(height, 5f); // a preset's building
            return InspectMaths.RayBox(ray.origin.x, ray.origin.y, ray.origin.z, ray.direction.x, ray.direction.y, ray.direction.z,
                part.Position.x, part.Position.z, math.sin(part.Yaw), math.cos(part.Yaw), math.max(0.5f, part.Width * 0.5f), math.max(0.5f, part.Length * 0.5f),
                part.Position.y + lift, part.Position.y + lift + height);
        }

        /// <summary>What the lines call a station by: the old facility it stands for, else the station itself.</summary>
        public static Entity StopOf(EntityManager em, Entity station)
        {
            if (station == Entity.Null || !em.Exists(station) || !em.HasComponent<Station>(station)) return Entity.Null;
            Entity facility = em.GetComponentData<Station>(station).Facility;
            return facility != Entity.Null && em.Exists(facility) && em.HasComponent<TransportFacility>(facility) ? facility : station;
        }

        // ---- the station's state --------------------------------------------------------------------------

        /// <summary>Whether it is open, its staff, what it costs a month, its riders and those turned away: a row each, the words on mouse-over.</summary>
        public static void FillState(EntityManager em, Entity stop, Entity station, InspectView view)
        {
            if (station != Entity.Null && LinePlatforms.NotOpen(em, stop) is string shut)
            {
                // TRANSLATORS: A warning on a station's card: no line can call there yet; the reason is on mouse-over. Short text: keep the translation short too
                view.Row(IconKind.Ban, Translations.T("Not open yet"), Translations.T(shut), FactTone.Bad);
            }

            StationStaffEntry staff = StationStaffBook.Of(stop) ?? StationStaffBook.Of(station);
            EconomyWorld economy = EconomySession.Current;
            if (staff != null) FillStaff(staff, economy, view);
            TransitStatsBook book = TransportSystem.Of(em.World)?.Buses?.Book;
            if (book != null) FillRiders(book, (long)PersistentIds.Of(em, stop), view);
        }

        static void FillStaff(StationStaffEntry staff, EconomyWorld economy, InspectView view)
        {
            string jobs = staff.Jobs <= 0 ? null
                // TRANSLATORS: Mouse-over of a station's staff state: {0} is how many of the station's jobs are filled, {1} how many jobs it has.
                : Translations.T("{0} of {1} jobs filled", DisplayUnits.Count(economy?.PublicStaff.Workers(staff.PostId) ?? 0), DisplayUnits.Count(staff.Jobs));
            string With(string why) => jobs == null ? why : why + "\n" + jobs;
            switch (staff.State)
            {
                case StationStaffState.Staffed:
                    // TRANSLATORS: A station's state on its card: somebody is on duty while it is open. Short text: keep the translation short too
                    view.Row(IconKind.Person, Translations.T("Staffed"),
                        With(Translations.T("Somebody is on duty while the station is open: gates are checked and people are helped on board")), FactTone.Good);
                    break;
                case StationStaffState.Unstaffed:
                    // TRANSLATORS: A station's state on its card: nobody is on duty. Short text: keep the translation short too
                    view.Row(IconKind.Person, Translations.T("Unstaffed"),
                        With(Translations.T("Nobody is on duty: ticket gates stand open, and only the train's crew can help people on board. Add a staff point")), FactTone.Warning);
                    break;
                case StationStaffState.Closed:
                    // TRANSLATORS: A station's state on its card: an underground station with nobody on duty is shut. Short text: keep the translation short too
                    view.Row(IconKind.Person, Translations.T("Closed: no staff"),
                        With(Translations.T("An underground station opens only with somebody on duty, or for trains without a driver: add a staff point")), FactTone.Bad);
                    break;
            }

            long cents = staff.MonthlyCents(economy);
            if (cents > 0)
            {
                view.Row(IconKind.Expense, MunicipalBudget.Money(cents), staff.Legacy
                    // TRANSLATORS: Mouse-over of an amount of money on an old station's card
                    ? Translations.T("Staff wages a month")
                    // TRANSLATORS: Mouse-over of an amount of money on a station's card
                    : Translations.T("Cost a month: upkeep, cleaning, energy and staff wages"));
            }
        }

        static void FillRiders(TransitStatsBook book, long key, InspectView view)
        {
            long perDay = book.StopRidersPerDay(key);
            if (perDay > 0)
            {
                view.Row(IconKind.Residents, DisplayUnits.Count(perDay),
                    // TRANSLATORS: Mouse-over of a number of people on a stop's or station's card
                    Translations.T("Riders a day getting on and off here, on average over about a week"));
            }

            long today = book.StopsToday.TryGetValue(key, out StopDayStats now) ? now.TurnedAway * book.TripsPerRider : 0;
            long yesterday = book.StopsYesterday.TryGetValue(key, out StopDayStats before) ? before.TurnedAway * book.TripsPerRider : 0;
            if (today + yesterday > 0)
            {
                view.Row(IconKind.Ban, DisplayUnits.Count(today),
                    // TRANSLATORS: Mouse-over of a number of people on a station's card. {0} is yesterday's number
                    Translations.T("Riders turned away by a full platform today; yesterday {0}. Widen it, add stairs elsewhere along it or run more trains", DisplayUnits.Count(yesterday)),
                    today > 0 ? FactTone.Bad : FactTone.Normal);
            }
        }

        // ---- platforms and parts --------------------------------------------------------------------------

        /// <summary>The station's platforms, a row each: its number, its kind's picture and its length, amber or red when crowded; and its parts, a picture and how many of each.</summary>
        public static void FillPlatforms(EntityManager em, Entity station, InspectView view)
        {
            List<Entity> platforms = StationQueries.PlatformsOf(em, station);
            if (platforms.Count == 0) return;
            // TRANSLATORS: A heading on a station's card, over its platforms. Short text: keep the translation short too
            view.Section(IconKind.Train, Translations.T("Platforms"));
            BusService buses = TransportSystem.Of(em.World)?.Buses;
            bool legacy = false;
            for (int i = 0; i < platforms.Count; i++)
            {
                Platform p = em.GetComponentData<Platform>(platforms[i]);
                legacy |= p.Legacy;
                PlatformLoad? load = buses?.Queues.Load((long)PersistentIds.Of(em, platforms[i]));
                int height = p.HeightMm > 0 ? p.HeightMm : PlatformRules.Current.Kind(p.Kind).DefaultHeight();
                // TRANSLATORS: Mouse-over of a platform on a station's card. {0} is its number; {1} its length, {2} its width and {3} its height above the rails, each with its unit
                string tip = Translations.T("Platform {0}: {1} long, {2} wide, {3} above the rails", i + 1, DisplayUnits.Length(p.Length), DisplayUnits.StripWidth(p.Width),
                    DisplayUnits.Millimetres(height));
                if (load is PlatformLoad l)
                {
                    // TRANSLATORS: Mouse-over of a platform on a station's card, under its size. {0} is how many people wait there now, {1} how many it holds
                    tip += "\n" + Translations.T("{0} waiting, room for {1}", DisplayUnits.Count(l.OnPlatform + l.InConcourse), DisplayUnits.Count(l.Capacity));
                }

                CrowdingBand band = load?.Band ?? CrowdingBand.Comfortable;
                VisualElement row = view.Row(p.Kind == PlatformKind.Tram ? IconKind.Tram : IconKind.Train, DisplayUnits.Length(p.Length), tip,
                    band == CrowdingBand.Full ? FactTone.Bad : band == CrowdingBand.Crowded ? FactTone.Warning : FactTone.Normal);
                row.Insert(0, Ui.Raw((i + 1).ToString(Translations.Culture), "os-stat-value"));
            }

            if (legacy) return; // an old station's parts are its building's
            var counts = new SortedDictionary<StationPartKind, int>();
            foreach (Entity e in StationQueries.PartsOf(em, station))
            {
                StationPartKind kind = em.GetComponentData<StationPart>(e).Kind;
                counts.TryGetValue(kind, out int n);
                counts[kind] = n + 1;
            }

            if (counts.Count == 0) return;
            // TRANSLATORS: A heading on a station's card, over pictures of its stairs, lifts, canopies and so on. Short text: keep the translation short too
            view.Section(IconKind.Building, Translations.T("Parts"));
            var pictures = Ui.Box("os-row", "os-inspect-row", "os-wrap-items");
            foreach (KeyValuePair<StationPartKind, int> part in counts)
            {
                var cell = Ui.Box("os-row", "os-people-tile");
                cell.Add(new Icon(StationPartCatalog.Icon(part.Key)).Classes("os-lead-sm"));
                cell.Add(Ui.Raw(DisplayUnits.Count(part.Value), "os-stat-value"));
                cell.tooltip = StationPartCatalog.Name(part.Key);
                pictures.Add(cell);
            }

            view.Add(pictures);
        }

        // ---- a line's platform ----------------------------------------------------------------------------

        /// <summary>A line's call at a station as the card shows it: which stop of the line, which way, its platform and whether the player pinned it.</summary>
        public readonly struct CallAt
        {
            public readonly int Call;
            public readonly bool Back;
            public readonly Entity Platform;
            public readonly bool Pinned;

            public CallAt(int call, bool back, Entity platform, bool pinned)
            {
                Call = call;
                Back = back;
                Platform = platform;
                Pinned = pinned;
            }
        }

        /// <summary>
        /// The calls a line makes at a stop with drawn platforms, one for each way where the line runs there and back and
        /// does not end there; none for a line that takes no platform (a bus).
        /// </summary>
        public static List<CallAt> CallsAt(EntityManager em, Entity line, Entity stop)
        {
            var result = new List<CallAt>();
            if (line == Entity.Null || !em.Exists(line) || !em.HasBuffer<BusLineStop>(line) || !em.HasBuffer<LineCall>(line)) return result;
            var stops = new List<Entity>();
            foreach (BusLineStop s in em.GetBuffer<BusLineStop>(line, true)) stops.Add(s.Stop);
            var shape = (LineShape)em.GetComponentData<BusLine>(line).Shape;
            List<LineCall> calls = LinePlatforms.Calls(em, line, stops);
            for (int i = 0; i < stops.Count; i++)
            {
                if (stops[i] != stop) continue;
                LineCall c = calls[i];
                result.Add(new CallAt(i, false, c.Platform, c.Pinned));
                // No platform of its own on the way back: it stands where it does on the way out.
                if (shape == LineShape.TwoWay && (em.GetComponentData<BusLine>(line).IsThrough || !LineCalls.IsTerminus(i, stops.Count, shape))) // no end on the map (#1414)
                    result.Add(new CallAt(i, true, c.PlatformBack != Entity.Null ? c.PlatformBack : c.Platform, c.PinnedBack));
            }

            return result;
        }

        /// <summary>
        /// Beside a line on the card (#1511): the station's platforms as numbered buttons, the one its trains stand at lit.
        /// A click pins the line there; a click on the pinned one (it has a bookmark) lets the game choose again. One that
        /// does not take the line is greyed, with the reason. Null where there is nothing to choose.
        /// </summary>
        public static VisualElement Picker(EntityManager em, Entity line, Entity stop, IReadOnlyList<Entity> platforms)
        {
            if (platforms == null || platforms.Count == 0) return null;
            List<CallAt> calls = CallsAt(em, line, stop);
            bool pinned = false;
            foreach (CallAt c in calls) pinned |= c.Pinned;
            if (calls.Count == 0 || (platforms.Count < 2 && !pinned)) return null;
            int number = em.GetComponentData<BusLine>(line).Number;
            string state = TransportEditor.StateLineReason(em, number);
            var box = Ui.Box("os-row", "os-wrap-items");
            foreach (CallAt at in calls)
            {
                CallAt call = at;
                if (calls.Count > 1)
                {
                    var way = new Icon(call.Back ? IconKind.Previous : IconKind.Next).Classes("os-icon-sm");
                    way.pickingMode = PickingMode.Position; // its words are on mouse-over
                    way.tooltip = call.Back ? Translations.T("return") : Translations.T("outbound");
                    box.Add(way);
                }

                for (int i = 0; i < platforms.Count; i++)
                {
                    bool here = call.Platform == platforms[i], pinnedHere = here && call.Pinned;
                    long id = (long)PersistentIds.Of(em, platforms[i]);
                    string why = state ?? (pinnedHere ? null : LinePlatforms.PinRefusal(em, line, call.Call, platforms[i], call.Back));
                    var button = new Button(() => CommandQueue.Enqueue(new PinLinePlatformCommand(number, call.Call, pinnedHere ? 0 : id, call.Back)));
                    button.AddToClassList("os-icon-button");
                    button.AddToClassList("os-lines-small");
                    if (pinnedHere) button.Add(new Icon(IconKind.Bookmark));
                    button.Add(Ui.Raw((i + 1).ToString(Translations.Culture), "os-small"));
                    button.SetSelected(here);
                    button.SetEnabled(why == null);
                    button.tooltip = why != null ? Translations.T(why)
                        // TRANSLATORS: Mouse-over of a platform's number beside a line on a station's card; the player fixed the line to this platform. {0} is the platform's number
                        : pinnedHere ? Translations.T("Pinned to platform {0}: click to let the game choose", i + 1)
                        // TRANSLATORS: Mouse-over of a platform's number beside a line on a station's card; the game chose this platform for the line. {0} is the platform's number
                        : here ? Translations.T("Its trains stand at platform {0}: click to keep them there", i + 1)
                        // TRANSLATORS: Mouse-over of a platform's number beside a line on a station's card. {0} is the platform's number
                        : Translations.T("Send its trains to platform {0}", i + 1);
                    box.Add(button);
                }
            }

            return box;
        }
    }
}
