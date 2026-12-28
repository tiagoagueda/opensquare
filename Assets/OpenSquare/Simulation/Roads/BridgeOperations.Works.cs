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
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Traffic;
using OpenSquare.Core.Underground;
using Unity.Collections;
using Unity.Entities;

namespace OpenSquare.Simulation.Roads
{
    /// <summary>Works on bridges, and what a bridge in poor condition may still carry (#1765).</summary>
    public static partial class BridgeOperations
    {
        /// <summary>Days until a renewal the city could not pay for is tried again.</summary>
        public const int RetryDays = 30;

        /// <summary>A price shared by the city and the state, each for the decks it owns.</summary>
        public struct Cents
        {
            public long City, State;

            public readonly long Total => City + State;

            public void Add(long cents, bool city)
            {
                if (city) City += cents;
                else State += cents;
            }
        }

        // ------------------------------------------------------------------ prices

        /// <summary>Whether a piece costs nothing until works are ordered on it (<see cref="BridgeCell.Rests"/>).</summary>
        static bool Rests(Piece p) => BridgeUpkeepSession.TryGet(p.Segment, out BridgeCell c) && c.Rests;

        /// <summary>What repairs cost: of the whole bridge, or, by the department and not by order, without the pieces that rest.</summary>
        public static Cents RepairCents(Bridge b, BridgeUpkeep rules, bool ordered = true)
        {
            var cost = new Cents();
            foreach (Piece p in b.Pieces)
            {
                if (!ordered && Rests(p)) continue;
                foreach ((BridgeType type, BridgeForm form, double area) in p.Decks) cost.Add(rules.RepairCostCents(type, area, BridgeRules.Current, form), p.Municipal);
            }

            return cost;
        }

        /// <summary>As <see cref="RepairCents"/>, for an inspection.</summary>
        public static Cents InspectionCents(Bridge b, BridgeUpkeep rules, bool ordered = true)
        {
            var cost = new Cents();
            foreach (Piece p in b.Pieces) if (ordered || !Rests(p)) cost.Add(rules.InspectionCostCents(p.DeckArea), p.Municipal);
            return cost;
        }

        /// <summary>What renewing parts of a bridge costs: each owner its decks, and joints and machinery by its share of the deck.</summary>
        public static Cents RenewalCents(Bridge b, BridgeParts parts, BridgeUpkeep rules)
        {
            double city = 0.0;
            foreach (Piece p in b.Pieces) city += p.Municipal ? p.DeckArea : 0.0;
            long all = rules.RenewalCents(parts, b.DeckArea, b.JointWidth, b.MovableSpans);
            long its = b.DeckArea <= 0.0 || city >= b.DeckArea ? all : (long)Math.Round(all * (city / b.DeckArea));
            return new Cents { City = its, State = all - its };
        }

        /// <summary>What works of this price and time come to for each owner done the <paramref name="way"/> asked for (<see cref="BridgeUpkeep.Done"/>).</summary>
        public static (Cents cost, int days) InWay(BridgeWorksWay way, in Cents cost, int days)
        {
            double nights = TunnelRules.Current.Lines.NightWorksFactor;
            (long city, int takes) = BridgeUpkeep.Done(way, cost.City, days, nights);
            return (new Cents { City = city, State = BridgeUpkeep.Done(way, cost.State, days, nights).cents }, takes);
        }

        /// <summary>Books works on bridges: the city's on <see cref="BridgeUpkeepSystem.RepairsLine"/>, the state's to its own total.</summary>
        public static void Pay(in Cents cost, MunicipalBudget budget)
        {
            GameSession.StateRoadSpent += cost.State / 100.0;
            if (cost.City <= 0 || budget == null) return;
            budget.Pay(BridgeUpkeepSystem.RepairsLine, cost.City);
            BridgeUpkeepSession.PaidCents += cost.City;
        }

        /// <summary>Gives back what <see cref="Pay"/> took, for works that never began.</summary>
        public static void GiveBack(in Cents cost, MunicipalBudget budget)
        {
            GameSession.StateRoadSpent -= cost.State / 100.0;
            if (cost.City <= 0 || budget == null) return;
            if (!budget.UnlimitedMoney) budget.Receive("refund:roads", cost.City); // with unlimited money it was never taken
            BridgeUpkeepSession.PaidCents -= cost.City;
        }

        // ------------------------------------------------------------------ works

        static RoadWorksKind RoadKindOf(BridgeWorksKind kind) => kind switch
        {
            BridgeWorksKind.Inspection => RoadWorksKind.BridgeInspection,
            BridgeWorksKind.Renewal => RoadWorksKind.BridgeRenewal,
            BridgeWorksKind.Widening => RoadWorksKind.BridgeWidening,
            BridgeWorksKind.Replacement => RoadWorksKind.BridgeReplacement,
            BridgeWorksKind.Demolition => RoadWorksKind.BridgeDemolition,
            BridgeWorksKind.Closure => RoadWorksKind.BridgeClosure,
            BridgeWorksKind.Lines => RoadWorksKind.BridgeLines,
            _ => RoadWorksKind.BridgeRepair,
        };

        /// <summary>Whether half of a bridge can stay open: some deck of it has two lanes or tracks to run on.</summary>
        public static bool CanStayHalfOpen(Bridge b)
        {
            foreach (Piece p in b.Pieces)
            {
                int running = 0;
                foreach (LaneSpec lane in p.Section?.Lanes ?? new List<LaneSpec>())
                {
                    if (lane.Type == LaneType.Driving || lane.Type == LaneType.Bus || lane.Type == LaneType.LightRail || lane.Type == LaneType.Rail) running++;
                }

                if (running >= 2) return true;
            }

            return false;
        }

        /// <summary>Whether works can be done at night only: the rules have night works, and the calendar has nights.</summary>
        public static bool CanWorkAtNight(EntityManager em) => TunnelRules.Current.Lines.NightWorks && RoadWorksSystem.Nights(em);

        /// <summary>
        /// Starts works of <paramref name="days"/> on every segment of a bridge and notes them in its state; when works take
        /// no time (the instant-construction cheat, no calendar) they are done at once. Whether it is now under works: the
        /// caller commits the road network (<see cref="RoadNetworkEditor.Touch"/>). Nothing is paid here.
        /// </summary>
        public static bool StartWorks(EntityManager em, Bridge b, BridgeWorksKind kind, int days, BridgeWorksWay way, long day, BridgeUpkeep rules, BridgeParts parts = BridgeParts.None)
        {
            BoreLineRules nights = TunnelRules.Current.Lines;
            bool any = false;
            Each(b, day, (ref BridgeCell c, Piece p) =>
            {
                bool under = RoadWorksSystem.Start(em, p.Segment, RoadKindOf(kind), days, way == BridgeWorksWay.Half, TerraformContext.Game,
                    way == BridgeWorksWay.Nights ? nights.NightWorksFromMinute : 0, way == BridgeWorksWay.Nights ? nights.NightWorksToMinute : 0);
                c.Works = kind;
                c.Renewing = parts;
                if (kind == BridgeWorksKind.Renewal)
                {
                    c.Planned &= ~parts; // what is planned for other parts still is
                    if (c.Planned == BridgeParts.None) c.RenewalDay = 0;
                }

                if (!under) WorksDone(ref c, day, rules);
                any |= under;
            });
            BridgeUpkeepSession.Version++;
            return any;
        }

        /// <summary>What works leave behind when they end. Whether an inspection found the bridge in need of repairs that it was not known to need.</summary>
        public static bool WorksDone(ref BridgeCell c, long day, BridgeUpkeep rules)
        {
            BridgeWorksKind done = c.Works;
            c.Works = BridgeWorksKind.None;
            switch (done)
            {
                case BridgeWorksKind.Repair:
                    BridgeUpkeep.Repaired(ref c, day);
                    return false;
                case BridgeWorksKind.Inspection:
                    bool before = c.RepairFound;
                    rules.Inspect(ref c, day);
                    return c.RepairFound && !before;
                case BridgeWorksKind.Renewal:
                    BridgeUpkeep.Renewed(ref c, c.Renewing, day);
                    c.Renewing = BridgeParts.None;
                    return false;
                case BridgeWorksKind.Replacement:
                    // A new bridge: only what was put up around it stays.
                    c = new BridgeCell { BuiltDay = day, InspectedDay = day, DeckDay = day, JointsDay = day, MachineryDay = day, Posted = c.Posted, GuardsDay = c.GuardsDay, LinesPending = c.LinesPending };
                    return false;
                default:
                    return false;
            }
        }

        /// <summary>Forgets the state of segments that are gone or on no bridge any more.</summary>
        public static void Forget(EntityManager em)
        {
            List<Entity> gone = null;
            foreach (Entity e in BridgeUpkeepSession.Cells.Keys)
            {
                if (!em.Exists(e) || !IsBridged(em, e)) (gone ??= new List<Entity>()).Add(e);
            }

            foreach (Entity e in gone ?? new List<Entity>()) BridgeUpkeepSession.Remove(e);
        }

        // ------------------------------------------------------------------ renewal

        /// <summary>Plans the renewal of parts of a bridge for a day, done the way asked for, or with none or day 0 cancels it. Paid when the works start.</summary>
        public static void PlanRenewal(Bridge b, BridgeParts parts, long renewalDay, long day, BridgeWorksWay way = BridgeWorksWay.Half) => Each(b, day, (ref BridgeCell c, Piece p) =>
        {
            c.Planned = renewalDay == 0 ? BridgeParts.None : parts;
            c.RenewalDay = parts == BridgeParts.None ? 0 : renewalDay;
            c.PlannedWay = way;
        });

        /// <summary>
        /// Starts what is planned for a bridge when its day has come and its owner can pay, done the way the player chose (the
        /// whole of it closed where that cannot be by now) and at the game's construction speed, for the price an order now
        /// would have; and renews the state's worn bridges at the state's expense, half closed at a time where they can stay
        /// half open. Whether works started.
        /// </summary>
        public static bool StartPlanned(EntityManager em, Bridge b, in BridgeCell state, long nowMs, long day, MunicipalBudget budget, BridgeUpkeep rules, out bool cannotPay)
        {
            cannotPay = false;
            bool due = state.RenewalDay != 0 && day >= state.RenewalDay;
            BridgeParts parts = due ? state.Planned : BridgeParts.None;
            if (!b.Municipal && !state.Old) parts |= rules.Worn(state, day, b.MovableSpans > 0);
            if (parts == BridgeParts.None) return false;

            BridgeWorksWay way = due ? state.PlannedWay : BridgeWorksWay.Half;
            if (way == BridgeWorksWay.Half ? !CanStayHalfOpen(b) : way == BridgeWorksWay.Nights && !CanWorkAtNight(em)) way = BridgeWorksWay.Full;
            (Cents cost, int days) = InWay(way, RenewalCents(b, parts, rules), rules.RenewalDays(parts, b.DeckArea, b.MovableSpans));
            if (due) days = ConstructionSpeeds.NowDays(days); // as the player's other orders
            if (cost.City > 0 && budget != null && !budget.CanAfford(cost.City))
            {
                cannotPay = true;
                PlanRenewal(b, parts, day + RetryDays, day, due ? state.PlannedWay : way);
                NotificationFeed.Post(nowMs, NotificationArea.Transport, Importance.Warning, Translations.T("Bridge renewal put off"),
                    // TRANSLATORS: A notice about renewing worn parts of a bridge. {0} is an amount of money; {1} is a number of days
                    Translations.T("The city cannot pay the {0} now. It is tried again in {1} days.", DisplayUnits.Money(cost.City / 100.0), RetryDays), b.At);
                return false;
            }

            Pay(cost, budget);
            if (due) Each(b, day, (ref BridgeCell c, Piece p) => c.Ordered());
            return StartWorks(em, b, BridgeWorksKind.Renewal, days, way, day, rules, parts);
        }

        /// <summary>One notice for all the city's bridges a part of which reached the end of its life since the day before, and again every few years.</summary>
        public static void TellWorn(List<Bridge> bridges, long nowMs, long before, long day, BridgeUpkeep rules)
        {
            if (before >= day) return;
            int due = 0;
            long cents = 0;
            Bridge first = null;
            foreach (Bridge b in bridges)
            {
                if (!b.Municipal) continue;
                BridgeCell state = StateOf(b, day);
                if (state.RenewalDay != 0 || state.AsBefore || state.Works != BridgeWorksKind.None) continue;
                BridgeParts told = BridgeParts.None;
                foreach (BridgeParts part in new[] { BridgeParts.Deck, BridgeParts.Joints, BridgeParts.Machinery })
                {
                    if ((part != BridgeParts.Machinery || b.MovableSpans > 0) && rules.Tells(state, part, before, day)) told |= part;
                }

                if (told == BridgeParts.None) continue;
                due++;
                first ??= b;
                cents += RenewalCents(b, rules.Worn(state, day, b.MovableSpans > 0), rules).City;
            }

            if (due == 0) return;
            NotificationFeed.Post(nowMs, NotificationArea.Transport, Importance.Warning, Translations.T("Bridge parts worn out"),
                // TRANSLATORS: A notice. The parts are a bridge's deck, its expansion joints and the machinery of a movable span. {0} is a number of bridges; {1} is an amount of money
                Translations.T("Bridges with a worn deck, joints or machinery: {0}. Renewing them costs {1}. Until then they wear faster, and movable spans get stuck more often.",
                    due, DisplayUnits.Money(cents / 100.0)), first.At);
        }

        // ------------------------------------------------------------------ limits

        /// <summary>Puts what a bridge's condition asks for on it, and says so when it changes. Whether the lanes change.</summary>
        public static bool FollowCondition(EntityManager em, Bridge b, in BridgeCell state, long nowMs, long day, BridgeUpkeep rules)
        {
            BridgeLimit now = state.AsBefore ? BridgeLimit.None : rules.LimitAt(BridgeUpkeep.Condition(state)), was = state.Found;
            if (now == was) return false;
            BridgeLimit before = state.Limit;
            Each(b, day, (ref BridgeCell c, Piece p) => c.Found = now);
            BridgeUpkeepSession.Version++;
            BridgeLimit after = StateOf(b, day).Limit;
            if (now > was)
            {
                string text = now switch
                {
                    BridgeLimit.Closed => Translations.T("A bridge is in such poor condition that it is closed. Repair or replace it to open it again."),
                    BridgeLimit.Half => Translations.T("A bridge is in critical condition: no lorries, half of its lanes and a low speed until it is repaired."),
                    // TRANSLATORS: A notice about a worn bridge. {0} is a speed
                    _ => Translations.T("A bridge is in serious condition: no lorries and at most {0} until it is repaired.", DisplayUnits.Speed(rules.LimitedKmh)),
                };
                NotificationFeed.Post(nowMs, NotificationArea.Transport, now == BridgeLimit.Closed ? Importance.Critical : Importance.Warning,
                    // TRANSLATORS: The titles of notices: a bridge too worn to carry traffic was closed, or lets only some of it cross
                    now == BridgeLimit.Closed ? Translations.T("Bridge closed") : Translations.T("Bridge with limits"), text, b.At);
            }

            return after != before;
        }

        /// <summary>Puts the player's limit on a bridge, or with none takes it off. Whether it changed; the caller commits the road network.</summary>
        public static bool Post(Bridge b, BridgeLimit limit, long day)
        {
            if (StateOf(b, day).Posted == limit) return false;
            Each(b, day, (ref BridgeCell c, Piece p) => c.Posted = limit);
            BridgeUpkeepSession.Version++;
            return true;
        }

        /// <summary>The limit in force on a segment's bridge; none for a segment on none.</summary>
        public static BridgeLimit LimitOn(Entity segment) => !BridgeUpkeepSession.TryGet(segment, out BridgeCell c) ? BridgeLimit.None
            : c.Shut == BridgeShut.WindLorries && c.Limit == BridgeLimit.None ? BridgeLimit.NoLorries : c.Limit;

        /// <summary>The stricter of a road's lorry ban and its bridge's.</summary>
        public static LorryBan BanOn(Entity segment, LorryBan ban)
        {
            BridgeLimit limit = LimitOn(segment);
            return limit == BridgeLimit.None ? ban : LorryBans.Stricter(ban, BridgeUpkeep.BanOf(limit));
        }

        /// <summary>A section as it is driven while its bridge has a limit: no faster than <see cref="BridgeUpkeep.LimitedKmh"/>.</summary>
        public static CrossSection WithLimit(Entity segment, CrossSection section)
        {
            if (LimitOn(segment) == BridgeLimit.None) return section;
            float limit = BridgeUpkeep.Current.LimitedKmh / 3.6f;
            return section.SpeedLimit > limit ? section.WithSpeedLimit(limit) : section;
        }

        /// <summary>Adds the bridges closed, or half closed, by a limit or for some hours to the road network's closures.</summary>
        public static void AddClosures(EntityManager em, Dictionary<Entity, bool[]> closures)
        {
            foreach (KeyValuePair<Entity, BridgeCell> kv in BridgeUpkeepSession.Cells) // each by itself: the order does not matter
            {
                Entity e = kv.Key;
                BridgeCell c = kv.Value;
                bool shut = c.Limit == BridgeLimit.Closed || c.Shut == BridgeShut.Wind || c.Shut == BridgeShut.Machinery;
                if ((!shut && c.Limit != BridgeLimit.Half) || !em.Exists(e) || !em.HasComponent<RoadSegment>(e)) continue;
                if (shut)
                {
                    closures[e] = null;
                    continue;
                }

                if (!closures.TryGetValue(e, out bool[] works))
                {
                    closures[e] = RoadWorksSystem.ClosedStrips(SegmentCrossSection.Read(em, e), 0);
                }
                else if (works != null && em.HasComponent<RoadWorks>(e) && em.GetComponentData<RoadWorks>(e).Kind == RoadWorksKind.BridgeLines)
                {
                    // Works on its lines close one lane only: the half it lies in stays closed. All others close it, or half of it, already.
                    closures[e] = RoadWorksSystem.HalfWith(SegmentCrossSection.Read(em, e), works);
                }
            }
        }

        // ------------------------------------------------------------------ hours

        /// <summary>Shuts a bridge until a time. The caller commits the road network.</summary>
        public static void ShutUntil(Bridge b, BridgeShut why, long untilMs, long day)
        {
            Each(b, day, (ref BridgeCell c, Piece p) =>
            {
                c.Shut = why;
                c.ShutUntilMs = Math.Max(c.ShutUntilMs, untilMs);
            });
            BridgeUpkeepSession.Version++;
        }

        /// <summary>Opens the bridges whose hours are over. How many segments opened.</summary>
        public static int Reopen(EntityManager em, long nowMs)
        {
            List<Entity> over = null;
            foreach (KeyValuePair<Entity, BridgeCell> kv in BridgeUpkeepSession.Cells)
            {
                if (kv.Value.Shut != BridgeShut.None && nowMs >= kv.Value.ShutUntilMs && em.Exists(kv.Key)) (over ??= new List<Entity>()).Add(kv.Key);
            }

            if (over == null) return 0;
            over.Sort((a, b) => RoadNetworkEditor.CompareOrder(em, a, b));
            BridgeShut why = BridgeShut.None;
            foreach (Entity e in over)
            {
                BridgeUpkeepSession.TryGet(e, out BridgeCell c);
                why = c.Shut;
                c.Shut = BridgeShut.None;
                c.ShutUntilMs = 0;
                BridgeUpkeepSession.Put(e, c);
            }

            BridgeUpkeepSession.Version++;
            RoadSegment first = em.GetComponentData<RoadSegment>(over[0]);
            RoadNetworkEditor.Touch(em, first.Start);
            NotificationFeed.Post(nowMs, NotificationArea.Transport, Importance.Info, Translations.T("Bridge open again"),
                why != BridgeShut.Machinery ? Translations.T("The wind has dropped and traffic can cross again.")
                    : Translations.T("The movable span is mended and traffic can cross again."), first.Curve.Position(0.5f));
            return over.Count;
        }

        // ------------------------------------------------------------------ old saves

        /// <summary>Every bridge of a save from before #1765 keeps the rules it had (<see cref="BridgeCell.Old"/>); asked once its roads are read.</summary>
        public static void KeepRulesOfOldSaves(EntityManager em)
        {
            long day = Today(em);
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<RoadSegment>(), ComponentType.ReadOnly<RoadBridgeSpan>());
            using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
            foreach (Entity e in entities) // each by itself: the order does not matter
            {
                if (!IsBridged(em, e)) continue;
                if (!BridgeUpkeepSession.TryGet(e, out BridgeCell c)) c = BridgeCell.New(day);
                c.Old = c.Tapped = true;
                BridgeUpkeepSession.Put(e, c);
            }
        }

        /// <summary>
        /// Elevated roads of saves from before spans were kept are designed once, and keep what they get: they stay as they
        /// are when the rules change. They cost no upkeep and do not age, as in that save, until works are ordered on them
        /// (<see cref="BridgeCell.Rests"/>). Says so when there were any.
        /// </summary>
        public static int KeepSpansOfOldSaves(EntityManager em)
        {
            if (!BridgeUpkeepSession.CheckOldSpans || !MapSession.HasMap) return 0;
            BridgeUpkeepSession.CheckOldSpans = false;
            var old = new List<Entity>();
            using (EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<RoadSegment>(), ComponentType.Exclude<RoadBridgeSpan>(), ComponentType.Exclude<LandmarkDeck>()))
            using (NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity e in entities)
                {
                    if (em.GetComponentData<RoadSegment>(e).Vertical.Elevates()) old.Add(e);
                }
            }

            old.Sort((a, b) => RoadNetworkEditor.CompareOrder(em, a, b));
            int kept = 0;
            foreach (Entity e in old)
            {
                List<RoadBridgeSpan> spans = RoadNetworkEditor.BridgeSpans(em, e);
                DynamicBuffer<RoadBridgeSpan> buffer = em.AddBuffer<RoadBridgeSpan>(e);
                foreach (RoadBridgeSpan s in spans) buffer.Add(s);
                if (spans.Count == 0) continue;
                kept++;
                if (BridgeUpkeepSession.TryGet(e, out _)) continue;
                BridgeCell c = BridgeCell.New(Today(em));
                c.Old = c.Frozen = c.Tapped = true;
                BridgeUpkeepSession.Put(e, c);
            }

            if (kept > 0)
            {
                using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<SimClock>());
                NotificationFeed.Post(q.CalculateEntityCount() == 1 ? q.GetSingleton<SimClock>().CalendarMs : 0, NotificationArea.Transport, Importance.Info,
                    Translations.T("Bridges of an older save"),
                    Translations.T("They stay as they are, without upkeep or ageing. An inspection or repair ordered on a bridge's card brings it into the upkeep."));
            }

            return kept;
        }
    }
}
