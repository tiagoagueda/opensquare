using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Notifications;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Sky;
using OpenSquare.Core.Terrain;
using OpenSquare.Simulation.Underground;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Roads
{
    /// <summary>
    /// Road works over time (#152). A new road is laid at once but stays closed
    /// until it is built (<see cref="RoadWorksRules.BuildDays"/>: by its length,
    /// kind, earthworks, ground and viaducts); works on a built road (a rebuild,
    /// repairs) close it, or half of it at a time when phased. Every closure the
    /// lane network applies goes through <see cref="Closures"/>: these works and
    /// tunnels being dug (<see cref="TunnelConstructionSystem"/>). Closed strips
    /// keep their place but as roadworks (<see cref="LaneType.Construction"/>),
    /// which nobody uses. Night works (#1745) close their segment only in
    /// their hours of the night (<see cref="RoadWorks.Open"/>). This system moves phased works on to their second
    /// half, opens and closes night works by the hour, and ends works when their time comes, rebuilding the lanes.
    /// Deterministic: segments in entity order, checked by the calendar.
    /// </summary>
    /// <remarks>
    /// Other works (repairs of worn roads, #154; bridge inspections and repairs, #153, <see cref="BridgeUpkeepSystem"/>) start with
    /// <see cref="Start"/> and are closed and saved the same way.
    /// </remarks>
    [UpdateInGroup(typeof(SimulationTickGroup))]
    [UpdateAfter(typeof(SimTickBeginGroup))]
    [UpdateBefore(typeof(LaneNetworkSystem))]
    public partial class RoadWorksSystem : SystemBase
    {
        protected override void OnCreate()
        {
            RequireForUpdate<SimClock>();
            RequireForUpdate(GetEntityQuery(ComponentType.ReadOnly<RoadSegment>(), ComponentType.ReadWrite<RoadWorks>()));
        }

        protected override void OnUpdate()
        {
            SimClock clock = SystemAPI.GetSingleton<SimClock>();
            if (!clock.StartedNewDay && clock.Tick % SimConstants.TicksPerSecond != 0)
            {
                return;
            }

            CompleteDependency();
            if (GameSetup.Current.Has(Cheats.InstantConstruction))
            {
                // The cheat turned on mid-game: everything under way is done.
                FinishAll(EntityManager);
                return;
            }

            Run(EntityManager, clock.CalendarMs, !StreetClock.IsDecoupled(clock.Pace));
        }

        /// <summary>
        /// Whether the city has nights for night works to close a road in: not at the calendar paces whose day
        /// lasts a few minutes only (<see cref="StreetClock.IsDecoupled"/>), where night works close nothing, as
        /// foot tunnels stay open there (<see cref="PathTunnelHoursSystem"/>). True without a calendar.
        /// </summary>
        public static bool Nights(EntityManager em)
        {
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<SimClock>());
            return q.CalculateEntityCount() != 1 || !StreetClock.IsDecoupled(q.GetSingleton<SimClock>().Pace);
        }

        /// <summary>
        /// When works asked for now start and how long they take: from now, for
        /// <paramref name="days"/>; none (done at once) in the scenario editor,
        /// with the instant-construction cheat, or without a calendar.
        /// </summary>
        public static void Schedule(EntityManager em, TerraformContext context, int days, out long startMs, out int worksDays)
        {
            startMs = 0;
            worksDays = 0;
            if (days <= 0 || context == TerraformContext.ScenarioEditor || GameSetup.Current.Has(Cheats.InstantConstruction))
            {
                return;
            }

            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<SimClock>());
            if (q.CalculateEntityCount() != 1)
            {
                return;
            }

            startMs = q.GetSingleton<SimClock>().CalendarMs;
            worksDays = days;
        }

        /// <summary>
        /// Starts works of <paramref name="days"/> on a segment, if the context
        /// takes time (<see cref="Schedule"/>). Works already under way there
        /// carry on, ending at the later of the two; they stay phased only if
        /// both are. Returns whether the segment is now under works. The caller
        /// commits the road network (<see cref="RoadNetworkEditor.Touch"/>) so
        /// the lanes close.
        /// <para>
        /// With two different minutes of the day (<paramref name="nightFrom"/>, <paramref name="nightTo"/>) they are
        /// night works (#1745): the segment is closed from the one up to the other, over midnight when that is
        /// earlier, and open the rest of the day. Where night works and works that close it all day meet on a
        /// segment, it is closed all day for as long as those take and at night only after
        /// (<see cref="RoadWorks.DayUntilMs"/>); of two night works the hours of the first hold.
        /// </para>
        /// <para>
        /// Works that close it all day and follow the works under way (<see cref="StartAfter"/>) say how many of
        /// their <paramref name="days"/>, counted from now, close the segment all day
        /// (<paramref name="allDayDays"/>): the rest are the nights of night works under way, which go on after and
        /// end that much later. Where no night works are under way the works take those days only. Works that
        /// widen a tunnel give works of another kind under way their kind (<see cref="RoadWorksRules.Joined"/>).
        /// </para>
        /// </summary>
        public static bool Start(EntityManager em, Entity segment, RoadWorksKind kind, int days, bool phased, TerraformContext context, int nightFrom = 0, int nightTo = 0,
            int allDayDays = -1)
        {
            if (!em.Exists(segment) || !em.HasComponent<RoadSegment>(segment))
            {
                return false;
            }

            // Building and rebuilding go at the game's construction speed (#633); repairs and inspections keep their time.
            if (kind == RoadWorksKind.Construction || kind == RoadWorksKind.Rebuild || kind == RoadWorksKind.BridgeWidening) // the rest a player orders on bridges is scaled as it is ordered (#1765)
            {
                days = ConstructionSpeeds.Days(days, GameSetup.Current.ConstructionSpeed);
                if (allDayDays > 0) allDayDays = ConstructionSpeeds.Days(allDayDays, GameSetup.Current.ConstructionSpeed);
            }

            Schedule(em, context, days, out long startMs, out int worksDays);
            bool has = em.HasComponent<RoadWorks>(segment);
            RoadWorks under = has ? em.GetComponentData<RoadWorks>(segment) : default;
            // How long works that close it all day do so: all their days, or the part of them that is not the nights of others.
            int allDay = nightFrom == nightTo && allDayDays >= 0 ? math.min(allDayDays, worksDays) : worksDays;
            if (nightFrom == nightTo && !(has && under.Night)) worksDays = allDay;
            if (worksDays <= 0)
            {
                return has;
            }

            var works = new RoadWorks { Kind = kind, StartMs = startMs, Days = worksDays, Phased = phased, NightFrom = (short)nightFrom, NightTo = (short)nightTo };
            bool nights = Nights(em);
            if (has)
            {
                // Works that close it all day, over night works, do so for their own days; the rest are the nights of those (#1758).
                long allDayUntilMs = startMs + allDay * GameCalendar.MsPerDay;
                RoadWorks both = Joined(under, works, allDayUntilMs, startMs, nights);
                if (kind == RoadWorksKind.BridgeWidening) (both.Widened, both.WidenedMs, both.Before) = (true, startMs, under.Plain);
                else if (under.Widened) both.Before = under.Before.Days <= 0 ? works.Plain : Joined(RoadWorks.Of(under.Before, startMs, nights), works, allDayUntilMs, startMs, nights).Plain;
                em.SetComponentData(segment, both);
                return true;
            }

            if (kind == RoadWorksKind.BridgeWidening) (works.Widened, works.WidenedMs) = (true, startMs);
            works.Open = works.OpenAt(startMs, nights);
            em.AddComponentData(segment, works);
            return true;
        }

        /// <summary>
        /// Works under way with others that start now: to the later end of the two. <paramref name="allDayUntilMs"/>: up to
        /// when the others close the road all day, if they are no night works.
        /// </summary>
        static RoadWorks Joined(RoadWorks under, in RoadWorks works, long allDayUntilMs, long nowMs, bool nights)
        {
            long end = math.max(under.EndMs, works.EndMs);
            if (!works.Night)
            {
                // Works that close it all day, over night works: all day for their time, then the night works go on.
                if (under.Night) under.DayUntilMs = math.max(under.DayUntilMs, allDayUntilMs);
            }
            else if (!under.Night)
            {
                // Night works over works that close it all day: all day until those end, at night only after.
                under.DayUntilMs = under.EndMs;
                under.NightFrom = works.NightFrom;
                under.NightTo = works.NightTo;
            }

            under.Kind = RoadWorksRules.Joined(under.Kind, works.Kind);
            under.Days = (int)((end - under.StartMs + GameCalendar.MsPerDay - 1) / GameCalendar.MsPerDay);
            under.Phased &= works.Phased;
            under.Phase = under.PhaseAt(nowMs);
            under.Open = under.OpenAt(nowMs, nights);
            return under;
        }

        /// <summary>
        /// Puts a segment's works back to what they were without the widening of its bridge at <paramref name="widenedMs"/>,
        /// which is undone (#1765); <paramref name="works"/> are its works before anything of the undo changed them. Whether
        /// it was that widening's; the caller commits the road network.
        /// </summary>
        public static bool UndoWidening(EntityManager em, Entity segment, in RoadWorks works, long widenedMs)
        {
            if (!works.WithoutWidening(widenedMs, out RoadWorks.PlainWorks left)) return false;
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<SimClock>());
            long now = q.CalculateEntityCount() == 1 ? q.GetSingleton<SimClock>().CalendarMs : widenedMs;
            RoadWorks back = RoadWorks.Of(left, now, Nights(em));
            if (left.Days <= 0 || back.EndMs <= now) em.RemoveComponent<RoadWorks>(segment);
            else if (em.HasComponent<RoadWorks>(segment)) em.SetComponentData(segment, back);
            else em.AddComponentData(segment, back);
            return true;
        }

        /// <summary>
        /// Starts works that close every one of <paramref name="segments"/> (a tunnel's) all day for
        /// <paramref name="days"/>, after the works under way on them (#1758): those go on first and these follow,
        /// so the segments open that many days later than they would have. Night works under way (#1745) keep their
        /// nights: the segments are closed all day for these works' own days, after the days of whatever closes them
        /// all day already, and at night only for the rest, which ends that many days later. Returns whether any
        /// segment is now under works. The caller commits the road network.
        /// </summary>
        public static bool StartAfter(EntityManager em, IReadOnlyList<Entity> segments, RoadWorksKind kind, int days, bool phased, TerraformContext context)
        {
            Schedule(em, context, days, out long nowMs, out int worksDays);
            int left = 0, allDay = 0;
            foreach (Entity e in segments)
            {
                if (worksDays <= 0 || !em.HasComponent<RoadWorks>(e)) continue;
                RoadWorks under = em.GetComponentData<RoadWorks>(e);
                left = math.max(left, under.DaysLeft(nowMs));
                allDay = math.max(allDay, RoadWorksRules.AllDayDaysLeft(under.Night, under.EndMs, under.DayUntilMs, nowMs));
            }

            bool any = false;
            foreach (Entity e in segments)
            {
                any |= Start(em, e, kind, left + days, phased, context, allDayDays: allDay + days);
            }

            return any;
        }

        /// <summary>
        /// One check: moves phased works on to their second half, closes night
        /// works for the night and opens them in the morning (never closing them
        /// without <paramref name="nights"/>, <see cref="Nights"/>), and ends the
        /// works that are done, rebuilding the lane network when anything
        /// changed. Returns how many segments' works ended.
        /// </summary>
        public static int Run(EntityManager em, long nowMs, bool nights = true)
        {
            List<Entity> sorted = Sorted(em);
            int built = 0, ended = 0;
            var down = new List<Entity>();
            bool changed = false;
            float3? at = null;
            Entity node = Entity.Null;
            foreach (Entity e in sorted)
            {
                RoadWorks w = em.GetComponentData<RoadWorks>(e);
                if (nowMs >= w.EndMs)
                {
                    if (w.Kind == RoadWorksKind.BridgeDemolition) // #1765: its road goes with it, below
                    {
                        down.Add(e);
                        continue;
                    }

                    RoadSegment s = em.GetComponentData<RoadSegment>(e);
                    at ??= s.Curve.Position(0.5f);
                    node = s.Start;
                    em.RemoveComponent<RoadWorks>(e);
                    if (w.Kind == RoadWorksKind.Construction) built++;
                    else ended++;
                    changed = true;
                    continue;
                }

                byte phase = w.PhaseAt(nowMs);
                bool open = w.OpenAt(nowMs, nights);
                if (phase != w.Phase || open != w.Open)
                {
                    w.Phase = phase;
                    w.Open = open;
                    em.SetComponentData(e, w);
                    node = em.GetComponentData<RoadSegment>(e).Start;
                    changed = true;
                }
            }

            if (changed)
            {
                // Bumps the road network's version: the lanes are rebuilt with the works' new closures.
                RoadNetworkEditor.Touch(em, node);
            }

            BridgeOperations.TakeDown(em, down, nowMs);
            if (built > 0)
            {
                // TRANSLATORS: A text in the road works system. Short text: keep the translation short too
                NotificationFeed.Post(nowMs, NotificationArea.Transport, Importance.Info, Translations.T("Road open"),
                    Translations.T("The road works are done and traffic can use the new road."), at);
            }
            else if (ended > 0)
            {
                // TRANSLATORS: A text in the road works system. Short text: keep the translation short too
                NotificationFeed.Post(nowMs, NotificationArea.Transport, Importance.Info, Translations.T("Roadworks finished"),
                    Translations.T("The road is open again."), at);
            }

            return built + ended + down.Count;
        }

        /// <summary>Ends every works at once (the instant-construction cheat, tests). Returns how many there were.</summary>
        public static int FinishAll(EntityManager em)
        {
            List<Entity> sorted = Sorted(em);
            if (sorted.Count == 0)
            {
                return 0;
            }

            Entity node = Entity.Null;
            var down = new List<Entity>();
            foreach (Entity e in sorted)
            {
                if (em.GetComponentData<RoadWorks>(e).Kind == RoadWorksKind.BridgeDemolition)
                {
                    down.Add(e);
                    continue;
                }

                em.RemoveComponent<RoadWorks>(e);
                node = em.GetComponentData<RoadSegment>(e).Start;
            }

            if (node != Entity.Null) RoadNetworkEditor.Touch(em, node);
            BridgeOperations.TakeDown(em, down, 0);
            return sorted.Count;
        }

        /// <summary>
        /// Every segment closed to traffic now, and how: null when the whole
        /// segment is closed (a road or tunnel being built, works that close it
        /// all, the roads over a cut and cover trench), else which strips of its
        /// cross-section are (phased works). Segments not in it are open; so are
        /// those of night works outside their hours (<see cref="RoadWorks.Open"/>).
        /// </summary>
        public static Dictionary<Entity, bool[]> Closures(EntityManager em)
        {
            var closures = new Dictionary<Entity, bool[]>();
            foreach (Entity e in TunnelConstructionSystem.Closed(em))
            {
                closures[e] = null;
            }

            // Tunnels a fire has closed for hours (issue #235).
            foreach (Entity e in TunnelOperationsSystem.ClosedByFire(em))
            {
                closures[e] = null;
            }

            // Foot and cycle tunnels shut for the night (#1679).
            foreach (Entity e in PathTunnelHoursSystem.Shut(em))
            {
                closures[e] = null;
            }

            // Roads closed just ahead of a dam's flood (issue #584).
            foreach (Entity e in OpenSquare.Simulation.Utilities.DamSafetySession.ClosedRoads(em))
            {
                closures[e] = null;
            }

            foreach (Entity e in Sorted(em))
            {
                RoadWorks w = em.GetComponentData<RoadWorks>(e);
                if (w.Open || (closures.TryGetValue(e, out bool[] already) && already == null))
                {
                    continue;
                }

                closures[e] = w.Phased ? ClosedStrips(SegmentCrossSection.Read(em, e), w) : null;
            }

            BridgeOperations.AddClosures(em, closures); // bridges closed by a limit, wind or a stuck span (#1765)

            // Streets shut to vehicles for a city event (issue #761); on foot they stay open.
            foreach (Entity e in OpenSquare.Simulation.Services.CityEventSystem.ClosedRoads(em))
            {
                bool shutAlready = closures.TryGetValue(e, out bool[] works);
                if (shutAlready && works == null)
                {
                    continue;
                }

                bool[] strips = OpenSquare.Simulation.Services.CityEventStreets.ClosedStrips(SegmentCrossSection.Read(em, e));
                for (int i = 0; shutAlready && i < strips.Length && i < works.Length; i++)
                {
                    strips[i] |= works[i];
                }

                closures[e] = strips;
            }

            return closures;
        }

        /// <summary>The strips of a cross-section phased works close in a phase.</summary>
        public static bool[] ClosedStrips(CrossSection section, in RoadWorks works)
        {
            if (works.Kind != RoadWorksKind.BridgeLines) return ClosedStrips(section, works.Phase);
            var types = new LaneType[section?.Lanes.Count ?? 0];
            for (int i = 0; i < types.Length; i++) types[i] = section.Lanes[i].Type;
            return RoadWorksRules.OneClosedLane(types, works.Phase);   // #1765
        }

        /// <summary>The half of a cross-section, of the two that phased works close, that holds the strips closed already (<see cref="RoadWorksRules.HalfWith"/>).</summary>
        public static bool[] HalfWith(CrossSection section, bool[] closed) => RoadWorksRules.HalfWith(ClosedStrips(section, 0), ClosedStrips(section, 1), closed);

        /// <summary>The half of a cross-section closed in a phase of works that leave the other half open.</summary>
        public static bool[] ClosedStrips(CrossSection section, int phase)
        {
            int n = section.Lanes.Count;
            var types = new LaneType[n];
            var directions = new LaneDirection[n];
            for (int i = 0; i < n; i++)
            {
                types[i] = section.Lanes[i].Type;
                directions[i] = section.Lanes[i].Direction;
            }

            return RoadWorksRules.ClosedStrips(types, directions, phase);
        }

        /// <summary>
        /// How many metres of a cross-section's width rebuilding it into another
        /// reworks: all of the new one when the strips change in number, else the
        /// strips whose kind, width or surface changes, and track given another gauge (#1314). Speed limits, turn
        /// markings and the lines under the road take no works.
        /// </summary>
        public static float ReworkedWidth(CrossSection from, CrossSection to)
        {
            if (from == null || to == null)
            {
                return 0f;
            }

            if (from.Lanes.Count != to.Lanes.Count)
            {
                return to.TotalWidth;
            }

            float width = 0f;
            bool relaid = RailSections.ChangesGauge(from, to);
            for (int i = 0; i < to.Lanes.Count; i++)
            {
                LaneSpec a = from.Lanes[i], b = to.Lanes[i];
                if (a.Type != b.Type || (relaid && b.Type.IsTrack()) || math.abs(a.Width - b.Width) > 0.01f || a.Surface != b.Surface)
                {
                    width += math.max(a.Width, b.Width);
                }
            }

            return width;
        }

        /// <summary>The segments under works, in persistent-id order (the same on every machine, #1017).</summary>
        static List<Entity> Sorted(EntityManager em)
        {
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<RoadSegment>(), ComponentType.ReadOnly<RoadWorks>());
            using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
            var sorted = new List<Entity>(entities.Length);
            foreach (Entity e in entities) sorted.Add(e);
            sorted.Sort((a, b) => RoadNetworkEditor.CompareOrder(em, a, b));
            return sorted;
        }
    }
}
