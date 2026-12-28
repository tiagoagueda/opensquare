using System;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Notifications;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Underground;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Roads
{
    /// <summary>What the player can ask of a standing bridge (#1765). Sent in commands: append only.</summary>
    public enum BridgeOrderKind : byte
    {
        /// <summary>Close it, or half of it, for <see cref="BridgeOrder.Days"/> of works of the player's.</summary>
        Close,

        /// <summary>End such a closure.</summary>
        Open,
        Inspect,
        Repair,

        /// <summary>Renew <see cref="BridgeOrder.Parts"/> now, in so many days, or (days below 0) no longer.</summary>
        Renew,

        /// <summary>Put <see cref="BridgeOrder.Limit"/> on it, or take it off.</summary>
        Limit,

        /// <summary>Guards against ships at its piers in water.</summary>
        Guards,

        /// <summary>A new bridge of <see cref="BridgeOrder.Style"/> in its place.</summary>
        Replace,

        /// <summary>Take back the order that is paid for and has not begun.</summary>
        Cancel,
    }

    /// <summary>An order for works on a bridge, or a limit on it (#1765).</summary>
    public struct BridgeOrder
    {
        public BridgeOrderKind Kind;
        public BridgeWorksWay Way;

        /// <summary>Close: for how long. Renew: in how many days, 0 now, below 0 to cancel.</summary>
        public int Days;
        public BridgeParts Parts;
        public BridgeLimit Limit;

        /// <summary>Replace: the new bridge's type, the design within it, and the form of its piers.</summary>
        public BridgeStyle Style;
        public BridgeForm Form;
        public BridgePierForm Piers;
    }

    /// <summary>An order the player paid for whose works begin the next day; until then it can be taken back (#1765).</summary>
    public struct WaitingBridgeOrder
    {
        /// <summary>A segment of the bridge, and where it was ordered in case that segment is split since.</summary>
        public Entity Segment;
        public float3 At;
        public BridgeOrder Order;

        /// <summary>What was paid, given back in full when it is cancelled or cannot begin.</summary>
        public BridgeOperations.Cents Paid;

        /// <summary>The calendar day it was given.</summary>
        public long Day;
    }

    /// <summary>What an order comes to, before it is given: why it cannot be, or its price and days.</summary>
    public sealed class BridgeQuote
    {
        /// <summary>In English for the UI to translate, or translated already; null when it can be done.</summary>
        public string Refusal;
        public BridgeOperations.Cents Cost;

        /// <summary>Days at the game's construction speed.</summary>
        public int Days;

        /// <summary>For a replacement, the bridge planned.</summary>
        public RoadNetworkEditor.BridgeReplacement Replacement;
    }

    /// <summary>The player's orders for a bridge: priced first, then carried out (#1765).</summary>
    public static partial class BridgeOperations
    {
        /// <summary>What an order for a bridge comes to now. Changes nothing.</summary>
        public static BridgeQuote Quote(EntityManager em, Bridge b, in BridgeOrder order)
        {
            var quote = new BridgeQuote();
            BridgeUpkeep rules = BridgeUpkeep.Current;
            long day = Today(em);
            BridgeCell state = StateOf(b, day);
            int waits = WaitingAt(em, b);
            if (order.Kind == BridgeOrderKind.Cancel)
            {
                if (waits < 0) quote.Refusal = Translations.Mark("No order for this bridge waits to begin.");
                return quote;
            }

            if (state.Works == BridgeWorksKind.Demolition || b.Pieces.Exists(p => ComingDown(em, p.Segment)))
            {
                quote.Refusal = Translations.Mark("This bridge is being taken down already.");
                return quote;
            }

            if (order.Kind == BridgeOrderKind.Limit || (order.Kind == BridgeOrderKind.Renew && order.Days < 0)) return quote;
            if (order.Kind == BridgeOrderKind.Open)
            {
                if (state.Works != BridgeWorksKind.Closure) quote.Refusal = Translations.Mark("This bridge is not closed for works of yours.");
                return quote;
            }

            if (waits >= 0 && (order.Kind != BridgeOrderKind.Renew || order.Days == 0))
            {
                quote.Refusal = Translations.Mark("An order for this bridge begins tomorrow. Cancel it first.");
                return quote;
            }

            if (b.Building || ((b.UnderWorks || state.Works != BridgeWorksKind.None) && (order.Kind != BridgeOrderKind.Renew || order.Days == 0)))
            {
                quote.Refusal = b.Building ? Translations.Mark("This bridge is still being built.") : Translations.Mark("There are works on this bridge already.");
                return quote;
            }

            bool closes = order.Kind != BridgeOrderKind.Guards && order.Kind != BridgeOrderKind.Replace;
            if (closes && order.Way == BridgeWorksWay.Half && !CanStayHalfOpen(b))
            {
                quote.Refusal = Translations.Mark("A bridge with one lane or track cannot stay half open.");
                return quote;
            }

            if (closes && order.Way == BridgeWorksWay.Nights && !CanWorkAtNight(em))
            {
                quote.Refusal = Translations.Mark("There are no night works at this calendar speed or under these rules.");
                return quote;
            }

            switch (order.Kind)
            {
                case BridgeOrderKind.Close:
                    quote.Days = Math.Max(1, order.Days);
                    return quote;
                case BridgeOrderKind.Inspect:
                    quote.Cost = InspectionCents(b, rules);
                    quote.Days = rules.InspectionDays(b.DeckArea);
                    break;
                case BridgeOrderKind.Repair:
                    if (state.Decay < 0.005f && !state.RepairFound && state.Scour <= 0f)
                    {
                        quote.Refusal = Translations.Mark("This bridge is as good as new: there is nothing to repair.");
                        return quote;
                    }

                    quote.Cost = RepairCents(b, rules);
                    quote.Days = rules.RepairDays(b.DeckArea, b.LongSpanDeckArea);
                    break;
                case BridgeOrderKind.Renew:
                    BridgeParts parts = PartsOf(b, order.Parts);
                    if (parts == BridgeParts.None)
                    {
                        quote.Refusal = Translations.Mark("This bridge has no such part.");
                        return quote;
                    }

                    if (order.Days > 0) parts |= state.Planned; // one plan: what it will come to with the parts planned already
                    quote.Cost = RenewalCents(b, parts, rules);
                    quote.Days = rules.RenewalDays(parts, b.DeckArea, b.MovableSpans);
                    break;
                case BridgeOrderKind.Guards:
                    Measures water = Measure(em, b);
                    int piers = water.UnguardedPiers; // those built since the others were guarded, or all of them
                    if (piers == 0)
                    {
                        quote.Refusal = water.WetPiers == 0 ? Translations.Mark("This bridge has no piers in the water.") : Translations.Mark("Its piers are guarded already.");
                        return quote;
                    }

                    quote.Cost.Add(rules.GuardCents(piers), b.Municipal);
                    quote.Days = ConstructionSpeeds.NowDays(rules.GuardWorksDays(piers));
                    return quote;
                case BridgeOrderKind.Replace:
                    quote.Replacement = RoadNetworkEditor.PlanReplacement(em, b, order.Style, order.Form, order.Piers);
                    quote.Refusal = quote.Replacement.Refusal;
                    quote.Cost = new Cents { City = quote.Replacement.Removal.City + quote.Replacement.Building.City, State = quote.Replacement.Removal.State + quote.Replacement.Building.State };
                    quote.Days = ConstructionSpeeds.NowDays(quote.Replacement.RemovalDays + quote.Replacement.BuildDays);
                    return quote;
            }

            (quote.Cost, quote.Days) = InWay(order.Way, quote.Cost, quote.Days);
            quote.Days = ConstructionSpeeds.NowDays(quote.Days);
            return quote;
        }

        /// <summary>The parts of <paramref name="parts"/> a bridge has: the machinery only with a movable span.</summary>
        public static BridgeParts PartsOf(Bridge b, BridgeParts parts) => b.MovableSpans > 0 ? parts & BridgeParts.All : parts & (BridgeParts.Deck | BridgeParts.Joints);

        /// <summary>
        /// Takes an order, paid now. Its works begin the next day (<see cref="StartWaiting"/>), so that it can be cancelled until
        /// then; a renewal for later is paid when it starts. The refusal, or null when it is taken.
        /// The road network is committed.
        /// </summary>
        public static string Place(EntityManager em, Bridge b, in BridgeOrder order, MunicipalBudget budget, out BridgeQuote quote)
        {
            quote = Quote(em, b, order);
            if (quote.Refusal != null) return quote.Refusal;
            BridgeUpkeep rules = BridgeUpkeep.Current;
            long day = Today(em);
            if (order.Kind == BridgeOrderKind.Cancel)
            {
                int at = WaitingAt(em, b);
                quote.Cost = new Cents { City = -BridgeUpkeepSession.Waiting[at].Paid.City, State = -BridgeUpkeepSession.Waiting[at].Paid.State };
                GiveBack(BridgeUpkeepSession.Waiting[at].Paid, budget);
                BridgeUpkeepSession.Waiting.RemoveAt(at);
                BridgeUpkeepSession.Version++;
                return null;
            }

            if (order.Kind == BridgeOrderKind.Renew && order.Days != 0)
            {
                BridgeParts parts = PartsOf(b, order.Parts);
                // One plan for the bridge: what is added is done with the rest, on the earlier day and in the way asked for last.
                BridgeCell state = StateOf(b, day);
                bool cancels = order.Days < 0;
                BridgeParts planned = cancels ? state.Planned & ~parts : state.Planned | parts;
                long on = cancels ? state.RenewalDay : state.RenewalDay == 0 ? day + order.Days : Math.Min(state.RenewalDay, day + order.Days);
                PlanRenewal(b, planned, planned == BridgeParts.None ? 0 : on, day, cancels ? state.PlannedWay : order.Way);
                BridgeUpkeepSession.Version++;
                return null;
            }

            if (quote.Cost.City > 0 && budget != null && !budget.CanAfford(quote.Cost.City)) return Translations.Mark("The city cannot afford these works.");
            RoadWorksSystem.Schedule(em, Core.Terrain.TerraformContext.Game, quote.Days, out _, out int takes);
            if (order.Kind == BridgeOrderKind.Close && takes <= 0) return Translations.Mark("Works take no time here: the bridge stays open.");
            Pay(quote.Cost, budget);
            if (takes > 0 && Waits(order.Kind))
            {
                BridgeUpkeepSession.Waiting.Add(new WaitingBridgeOrder { Segment = b.First, At = MiddleOfSpans(em, b.Pieces[0]), Order = order, Paid = quote.Cost, Day = day });
                BridgeUpkeepSession.Version++;
                return null;
            }

            Begin(em, b, order, quote, takes, day, rules);
            return null;
        }

        /// <summary>Whether an order begins the day after it is given: those that cost money. A closure begins at once, and <see cref="BridgeOrderKind.Open"/> ends it.</summary>
        static bool Waits(BridgeOrderKind kind) => kind == BridgeOrderKind.Inspect || kind == BridgeOrderKind.Repair || kind == BridgeOrderKind.Renew
            || kind == BridgeOrderKind.Guards || kind == BridgeOrderKind.Replace;

        static float3 MiddleOfSpans(EntityManager em, Piece p) =>
            em.GetComponentData<RoadSegment>(p.Segment).Curve.Position((p.Spans[0].T0 + p.Spans[0].T1) * 0.5f);

        /// <summary>The place in <see cref="BridgeUpkeepSession.Waiting"/> of the order that waits for a bridge, or -1.</summary>
        public static int WaitingAt(EntityManager em, Bridge b)
        {
            for (int i = 0; i < BridgeUpkeepSession.Waiting.Count; i++)
            {
                WaitingBridgeOrder w = BridgeUpkeepSession.Waiting[i];
                if (b.Has(w.Segment) || (!Stands(em, w.Segment) && Find(em, w.At, 1f) is { } there && there.Key == b.Key)) return i;
            }

            return -1;
        }

        static bool Stands(EntityManager em, Entity segment) => segment != Entity.Null && em.Exists(segment) && IsBridged(em, segment);

        /// <summary>
        /// Begins the orders given before today. One that can no longer be done, or whose bridge has grown dearer since, is
        /// given back in full with a notice; of one that has become cheaper, what is no longer needed comes back. The road network is committed.
        /// </summary>
        public static void StartWaiting(EntityManager em, long nowMs, MunicipalBudget budget)
        {
            long day = nowMs / Core.Calendar.GameCalendar.MsPerDay;
            for (int i = 0; i < BridgeUpkeepSession.Waiting.Count;)
            {
                WaitingBridgeOrder w = BridgeUpkeepSession.Waiting[i];
                if (w.Day == day)
                {
                    i++;
                    continue;
                }

                BridgeUpkeepSession.Waiting.RemoveAt(i);
                BridgeUpkeepSession.Version++;
                Bridge b = Stands(em, w.Segment) ? BridgeOf(em, w.Segment) : Find(em, w.At, 1f);
                BridgeQuote quote = b != null ? Quote(em, b, w.Order) : null;
                if (quote == null || quote.Refusal != null || quote.Cost.Total > w.Paid.Total + w.Paid.Total / 100)
                {
                    GiveBack(w.Paid, budget);
                    NotificationFeed.Post(nowMs, NotificationArea.Transport, Importance.Info, Translations.T("Bridge works cancelled"),
                        // TRANSLATORS: A notice about works ordered on a bridge that cannot begin. {0} is an amount of money
                        Translations.T("The bridge changed since the works were ordered. The {0} paid came back.", DisplayUnits.Money(w.Paid.Total / 100.0)), w.At);
                    continue;
                }

                var over = new Cents { City = Math.Max(0, w.Paid.City - quote.Cost.City), State = Math.Max(0, w.Paid.State - quote.Cost.State) };
                if (over.Total > 0) GiveBack(over, budget);
                RoadWorksSystem.Schedule(em, Core.Terrain.TerraformContext.Game, quote.Days, out _, out int takes);
                Begin(em, b, w.Order, quote, takes, day, BridgeUpkeep.Current);
            }
        }

        /// <summary>Carries out an order that is paid for, and commits the road network.</summary>
        static void Begin(EntityManager em, Bridge b, in BridgeOrder order, BridgeQuote quote, int takes, long day, BridgeUpkeep rules)
        {
            // The first works the player orders on a bridge of an older save bring it under the country's rules.
            if (order.Kind == BridgeOrderKind.Inspect || order.Kind == BridgeOrderKind.Repair || order.Kind == BridgeOrderKind.Renew || order.Kind == BridgeOrderKind.Replace)
            {
                Each(b, day, (ref BridgeCell c, Piece p) => c.Ordered());
            }

            Entity first = b.First;
            switch (order.Kind)
            {
                case BridgeOrderKind.Close:
                    StartWorks(em, b, BridgeWorksKind.Closure, quote.Days, order.Way, day, rules);
                    break;
                case BridgeOrderKind.Open:
                    foreach (Piece p in b.Pieces)
                    {
                        if (em.HasComponent<RoadWorks>(p.Segment) && em.GetComponentData<RoadWorks>(p.Segment).Kind == RoadWorksKind.BridgeClosure) em.RemoveComponent<RoadWorks>(p.Segment);
                    }

                    Each(b, day, (ref BridgeCell c, Piece p) => c.Works = BridgeWorksKind.None);
                    BridgeUpkeepSession.Version++;
                    break;
                case BridgeOrderKind.Inspect:
                    StartWorks(em, b, BridgeWorksKind.Inspection, quote.Days, order.Way, day, rules);
                    break;
                case BridgeOrderKind.Repair:
                    StartWorks(em, b, BridgeWorksKind.Repair, quote.Days, order.Way, day, rules);
                    break;
                case BridgeOrderKind.Renew:
                    StartWorks(em, b, BridgeWorksKind.Renewal, quote.Days, order.Way, day, rules, PartsOf(b, order.Parts));
                    break;
                case BridgeOrderKind.Limit:
                    Post(b, order.Limit, day);
                    break;
                case BridgeOrderKind.Guards:
                    int ready = takes;
                    Each(b, day, (ref BridgeCell c, Piece p) => c.GuardsDay = c.GuardsDay != 0 ? c.GuardsDay : Math.Max(1, day + ready));
                    BridgeUpkeepSession.Version++;
                    break;
                case BridgeOrderKind.Replace:
                    RoadNetworkEditor.Replace(em, quote.Replacement);
                    StartWorks(em, b, BridgeWorksKind.Replacement, quote.Days, BridgeWorksWay.Full, day, rules);
                    break;
            }

            RoadNetworkEditor.Touch(em, em.GetComponentData<RoadSegment>(first).Start);
        }
    }
}
