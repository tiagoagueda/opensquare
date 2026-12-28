using System;
using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Notifications;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transport;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Roads
{
    /// <summary>
    /// The state of every bridged segment of the game in progress
    /// (<see cref="BridgeCell"/>: when it was built, its decay, its last
    /// inspection, works under way), stepped by <see cref="BridgeUpkeepSystem"/>.
    /// Saved by <see cref="BridgeUpkeepSaveSection"/>; bridges of a save from
    /// before count as new from when it was loaded.
    /// </summary>
    public static class BridgeUpkeepSession
    {
        static readonly Dictionary<Entity, BridgeCell> s_Cells = new Dictionary<Entity, BridgeCell>();
        static TerrainMap s_Map;

        /// <summary>Every built bridged segment's state.</summary>
        public static IReadOnlyDictionary<Entity, BridgeCell> Cells => s_Cells;

        /// <summary>The player's orders paid for and not begun, in the order they were given (<see cref="BridgeOperations.StartWaiting"/>).</summary>
        public static readonly List<WaitingBridgeOrder> Waiting = new List<WaitingBridgeOrder>();

        /// <summary>Calendar day last stepped (long.MinValue before the first).</summary>
        public static long LastDay { get; set; } = long.MinValue;

        /// <summary>What inspections and repairs have cost the city since the game started, cents.</summary>
        public static long PaidCents { get; set; }

        /// <summary>The city's bridges' yearly upkeep as last worked out, cents (for the console).</summary>
        public static long MunicipalUpkeepPerYearCents { get; set; }

        /// <summary>Bridges whose inspection or repairs wait for money (last day checked).</summary>
        public static int WaitingForMoney { get; set; }

        /// <summary>Deck area of every bridge, square metres (last day checked).</summary>
        public static double DeckArea { get; set; }

        /// <summary>A save from before spans were kept, or before #1765, was opened: its bridges are looked at once (<see cref="BridgeOperations.KeepSpansOfOldSaves"/>).</summary>
        public static bool CheckOldSpans { get; set; }

        /// <summary>The game hour the wind was last looked at (long.MinValue before the first); looking twice in one changes nothing.</summary>
        public static long WindHour { get; set; } = long.MinValue;

        /// <summary>Counts up whenever a limit, a closure, an order or the guards of a bridge change (tests, the card, the drawing).</summary>
        public static uint Version { get; set; }

        public static bool TryGet(Entity segment, out BridgeCell cell) => s_Cells.TryGetValue(segment, out cell);

        public static void Put(Entity segment, in BridgeCell cell) => s_Cells[segment] = cell;

        public static void Remove(Entity segment) => s_Cells.Remove(segment);

        public static void Set(Dictionary<Entity, BridgeCell> cells)
        {
            s_Cells.Clear();
            foreach (KeyValuePair<Entity, BridgeCell> kv in cells)
            {
                s_Cells[kv.Key] = kv.Value;
            }

            Version++;
        }

        /// <summary>Starts afresh when another map opened (a new game); a loaded game's section has set the bridges already.</summary>
        public static void FollowMap()
        {
            TerrainMap map = MapSession.HasMap ? MapSession.Current : null;
            if (map != s_Map)
            {
                Reset();
            }
        }

        public static void Reset()
        {
            s_Cells.Clear();
            Waiting.Clear();
            Version++;
            LastDay = long.MinValue;
            WindHour = long.MinValue;
            PaidCents = 0;
            MunicipalUpkeepPerYearCents = 0;
            WaitingForMoney = 0;
            DeckArea = 0.0;
            CheckOldSpans = false;
            s_Map = MapSession.HasMap ? MapSession.Current : null;
        }

        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Reset();
    }

    /// <summary>
    /// Keeps the bridges and viaducts up (#153, #1765, <see cref="BridgeUpkeep"/>),
    /// once a calendar day and a bridge as a whole (<see cref="BridgeOperations.Bridge"/>): ages each of its segments
    /// (faster with the roads department's maintenance put off, or under worn joints and decks), sets the city's
    /// bridges' upkeep as the monthly cost <c>roads.bridges</c> (by deck area, type and age),
    /// keeps off what a worn bridge may no longer carry, starts the renewals the player planned,
    /// principal inspections when due and structural repairs when an
    /// inspection called for them, as phased road works
    /// (<see cref="RoadWorksSystem.Start"/>) paid up front on
    /// <c>repairs:bridges</c>. The city's bridges wait while it cannot pay
    /// (repairs also while the department has a backlog); the state's are
    /// kept at the state's expense. A bridge being built is not counted
    /// until it opens. Deterministic: bridges and segments in persistent-id order.
    /// </summary>
    [UpdateInGroup(typeof(SimulationTickGroup))]
    [UpdateAfter(typeof(LaneNetworkSystem))]
    public partial class BridgeUpkeepSystem : SystemBase
    {
        /// <summary>The monthly cost (paid by the roads department).</summary>
        public const string UpkeepId = "roads.bridges";

        /// <summary>The budget line inspections, repairs and renewals are paid on.</summary>
        public const string RepairsLine = "repairs:bridges";

        /// <summary>Most days aged at once (a jump of the calendar beyond is not aged).</summary>
        public const int MaxDaysAtOnce = 31;

        protected override void OnCreate()
        {
            RequireForUpdate<SimClock>();
        }

        protected override void OnUpdate()
        {
            BridgeUpkeepSession.FollowMap();
            SimClock clock = SystemAPI.GetSingleton<SimClock>();
            long nowMs = clock.CalendarMs;
            long hour = nowMs / GameCalendar.MsPerHour;
            if (hour != BridgeUpkeepSession.WindHour)
            {
                BridgeUpkeepSession.WindHour = hour;
                CompleteDependency();
                BridgeOperations.WindHour(EntityManager, nowMs, BridgeUpkeep.Current); // before the last hour's closures end
            }

            if (clock.Tick % SimConstants.TicksPerSecond == 0)
            {
                CompleteDependency();
                BridgeOperations.Reopen(EntityManager, nowMs);
                BridgeOperations.FinishLines(EntityManager);
            }

            long day = nowMs / GameCalendar.MsPerDay;
            long last = BridgeUpkeepSession.LastDay;
            if (last != long.MinValue && day == last)
            {
                return;
            }

            int days = last == long.MinValue || day < last ? 0 : (int)Math.Min(MaxDaysAtOnce, day - last);
            BridgeUpkeepSession.LastDay = day;
            CompleteDependency();
            Step(EntityManager, nowMs, days, EconomySession.Current?.Budget, BridgeUpkeep.Current);
            if (days <= 0) return;
            List<BridgeOperations.Bridge> bridges = BridgeOperations.Bridges(EntityManager);
            BridgeOperations.FloodDay(EntityManager, bridges, clock.WorldSeed, nowMs, BridgeUpkeep.Current);
            BridgeOperations.ShipDay(EntityManager, bridges, clock.WorldSeed, nowMs, BridgeUpkeep.Current);
        }

        /// <summary>
        /// One day's step after <paramref name="days"/> days (0 the first day:
        /// nothing ages). Public for tests.
        /// </summary>
        public static void Step(EntityManager em, long nowMs, int days, MunicipalBudget budget, BridgeUpkeep rules)
        {
            long day = nowMs / GameCalendar.MsPerDay;
            BridgeOperations.KeepSpansOfOldSaves(em);
            BridgeOperations.StartWaiting(em, nowMs, budget);
            List<BridgeOperations.Bridge> bridges = BridgeOperations.Bridges(em);
            BridgeOperations.Forget(em);
            float backlog = BacklogFactor(budget);
            int d = Departments.IndexOf(Departments.Roads);
            bool behind = budget != null && d >= 0 && d < budget.Spending.Count && budget.Spending[d].BacklogCents > 0;

            long municipalYearly = 0;
            double deck = 0.0;
            int repairing = 0, waiting = 0;
            var repairs = new List<(int bridge, float decay)>();
            var inspections = new List<int>();
            Entity touched = Entity.Null;
            for (int i = 0; i < bridges.Count; i++)
            {
                BridgeOperations.Bridge b = bridges[i];
                bool found = false;
                double life = b.LifeYears(rules); // its design's (#1765)
                BridgeOperations.Each(b, day, (ref BridgeCell c, BridgeOperations.Piece p) =>
                {
                    if (c.Works != BridgeWorksKind.None && !p.UnderWorks) found |= BridgeOperations.WorksDone(ref c, day, rules);
                    deck += p.DeckArea;
                    if (c.Rests)
                    {
                        c.Pass(days);
                        return;
                    }

                    rules.Age(ref c, days, backlog * (c.AsBefore ? 1f : rules.WornAgeing(rules.Worn(c, day, false))), life);
                    if (p.Municipal)
                    {
                        // Counted from its deck: one renewed costs as little to keep as a new one.
                        double age = (day - c.DeckDay) / BridgeUpkeep.DaysPerYear;
                        municipalYearly += p.UpkeepPerYearCents(rules, age);
                    }
                });

                BridgeCell state = BridgeOperations.StateOf(b, day);
                if (found)
                {
                    NotificationFeed.Post(nowMs, NotificationArea.Transport, Importance.Info, Translations.T("Bridge needs repairs"),
                        // TRANSLATORS: A notice. {0} is a number from 0 to 9 that rates a bridge's condition, 9 as new; {1} is an amount of money
                        Translations.T("An inspection found a bridge in need of structural repairs. Its condition is {0} of 9, and repairs cost {1}.",
                            BridgeUpkeep.Rating(BridgeUpkeep.Condition(state)), DisplayUnits.Money(BridgeOperations.RepairCents(b, rules).Total / 100.0)), b.At);
                }

                if (BridgeOperations.FollowCondition(em, b, state, nowMs, day, rules)) touched = b.First;
                if (state.Works == BridgeWorksKind.Repair) repairing++;
                if (b.UnderWorks || state.Works != BridgeWorksKind.None) continue;
                if (BridgeOperations.StartPlanned(em, b, state, nowMs, day, budget, rules, out bool cannotPay)) touched = b.First;
                else if (state.RepairFound) repairs.Add((i, state.Decay));
                else if (rules.InspectionDue(state, day)) inspections.Add(i);
                if (cannotPay) waiting++;
            }

            BridgeOperations.TellWorn(bridges, nowMs, day - days, day, rules);

            // Repairs first (worst first), as the crews allow.
            repairs.Sort((x, y) => x.decay != y.decay ? y.decay.CompareTo(x.decay) : x.bridge.CompareTo(y.bridge));
            int slots = BridgeUpkeep.MaxConcurrentRepairs(bridges.Count) - repairing;
            foreach ((int i, float _) in repairs)
            {
                BridgeOperations.Cents cost = BridgeOperations.RepairCents(bridges[i], rules, ordered: false);
                if (cost.City > 0 && budget != null && (behind || !budget.CanAfford(cost.City)))
                {
                    waiting++;
                    continue;
                }

                if (slots-- <= 0) break;
                BridgeOperations.Pay(cost, budget);
                if (BridgeOperations.StartWorks(em, bridges[i], BridgeWorksKind.Repair, rules.RepairDays(bridges[i].DeckArea, bridges[i].LongSpanDeckArea), BridgeWorksWay.Half, day, rules)) touched = bridges[i].First;
            }

            foreach (int i in inspections)
            {
                BridgeOperations.Cents cost = BridgeOperations.InspectionCents(bridges[i], rules, ordered: false);
                if (cost.City > 0 && budget != null && !budget.CanAfford(cost.City))
                {
                    waiting++;
                    continue;
                }

                BridgeOperations.Pay(cost, budget);
                if (BridgeOperations.StartWorks(em, bridges[i], BridgeWorksKind.Inspection, rules.InspectionDays(bridges[i].DeckArea), BridgeWorksWay.Half, day, rules)) touched = bridges[i].First;
            }

            BridgeUpkeepSession.MunicipalUpkeepPerYearCents = municipalYearly;
            BridgeUpkeepSession.WaitingForMoney = waiting;
            BridgeUpkeepSession.DeckArea = deck;
            budget?.SetRecurring(UpkeepId, Translations.Mark("Bridges and viaducts"), municipalYearly / 12);
            if (touched != Entity.Null && em.Exists(touched))
            {
                // Bumps the road network's version: the lanes are rebuilt with the works' closures and the new limits.
                RoadNetworkEditor.Touch(em, em.GetComponentData<RoadSegment>(touched).Start);
            }
        }

        /// <summary>How much faster bridges decay with the roads department's maintenance put off (as roads wear, <see cref="RoadWear.BacklogFactor"/>).</summary>
        static float BacklogFactor(MunicipalBudget budget)
        {
            int d = Departments.IndexOf(Departments.Roads);
            if (budget == null || d < 0 || d >= budget.Spending.Count)
            {
                return 1f;
            }

            DepartmentSpending s = budget.Spending[d];
            return RoadWear.BacklogFactor(s.BacklogCents, Math.Max(s.NeedCents, budget.MonthlyNeedCents(Departments.Roads)));
        }
    }
}
