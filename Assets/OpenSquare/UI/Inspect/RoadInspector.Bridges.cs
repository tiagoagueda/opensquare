using System;
using System.Collections.Generic;
using System.Globalization;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Utilities;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// What a bridge's card shows (#1765), for the whole bridge a stretch of road or track is part of: its design and
    /// measures, condition, inspections, worn parts, limits, and the works that can be ordered. Prices and days are on mouse-over.
    /// </summary>
    public sealed partial class RoadInspector
    {
        BridgeWorksWay m_BridgeWay = BridgeWorksWay.Full;

        /// <summary>The bridge whose other designs are shown, and their prices: planned once, as each is a whole design.</summary>
        ulong m_DesignsFor;
        (ulong bridge, uint roads, uint version, long day) m_DesignsAt;
        readonly Dictionary<(BridgeType, BridgeForm, BridgePierForm), BridgeQuote> m_Designs = new Dictionary<(BridgeType, BridgeForm, BridgePierForm), BridgeQuote>();

        /// <summary>The family whose designs are shown, and the piers they are planned with.</summary>
        BridgeGroup m_DesignGroup;
        BridgePierForm m_DesignPiers;

        /// <summary>The bridge deck a ray meets first, before the ground: decks stand above it, so a click on the ground behind would miss them.</summary>
        internal static bool PickDeck(EntityManager em, Ray ray, float groundDistance, out Entity segment, out float distance)
        {
            segment = Entity.Null;
            distance = float.MaxValue;
            if (ray.direction.y > -1e-3f) return false;
            float furthest = float.IsInfinity(groundDistance) || groundDistance <= 0f ? float.MaxValue : groundDistance + 1f;
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<RoadSegment>(), ComponentType.ReadOnly<RoadBridgeSpan>());
            using NativeArray<Entity> bridged = query.ToEntityArray(Allocator.Temp);
            foreach (Entity e in bridged)
            {
                Bezier3 curve = em.GetComponentData<RoadSegment>(e).Curve;
                float4 box = curve.BoundsXZ();
                float half = SegmentCrossSection.HalfWidth(em, e), at = curve.Position(0.5f).y, t = 0f, away = 0f;
                // The deck may slope: meet its height where the ray last met it, a few times over.
                float along = 0f;
                for (int i = 0; i < 4; i++)
                {
                    along = (at - ray.origin.y) / ray.direction.y;
                    Vector3 p = ray.GetPoint(along);
                    var point = new float3(p.x, p.y, p.z);
                    t = curve.ClosestT(point);
                    float3 there = curve.Position(t);
                    away = math.distance(there.xz, point.xz);
                    at = there.y;
                    if (point.x < box.x - 200f || point.z < box.y - 200f || point.x > box.z + 200f || point.z > box.w + 200f) break;
                }

                if (away > half + 1f || along <= 0f || along > furthest || along >= distance) continue;
                bool on = false;
                foreach (RoadBridgeSpan s in em.GetBuffer<RoadBridgeSpan>(e, isReadOnly: true)) on |= t >= s.T0 && t <= s.T1;
                if (on) (segment, distance) = (e, along);
            }

            return segment != Entity.Null;
        }

        /// <summary>How far the height of a stop or station may be from a deck's for it to stand on that deck, metres.</summary>
        const float OnDeckM = 3f;

        /// <summary>
        /// Where a ray meets what a stop or a junction may stand on: a bridge's deck (<paramref name="deck"/>), else the
        /// ground (#1765). False when it meets neither.
        /// </summary>
        internal static bool PickSurface(EntityManager em, Ray ray, float groundDistance, out float3 point, out float distance, out Entity deck)
        {
            bool onDeck = PickDeck(em, ray, groundDistance, out deck, out distance);
            if (!onDeck) distance = groundDistance;
            bool any = onDeck || (!float.IsInfinity(groundDistance) && groundDistance > 0f);
            point = any ? (float3)ray.GetPoint(distance) : default;
            return any;
        }

        /// <summary>Whether something at <paramref name="at"/> is on the surface a ray met at <paramref name="point"/>: on a deck, not what lies under it.</summary>
        internal static bool OnSurface(float3 at, float3 point, Entity deck) => deck == Entity.Null || math.abs(at.y - point.y) <= OnDeckM;

        /// <summary>A bridge in one line, for the card by the pointer: its condition and any limit on it. Null for a road on none.</summary>
        internal static string BridgeLine(EntityManager em, Entity segment, out bool worn)
        {
            worn = false;
            if (!BridgeOperations.IsBridged(em, segment) || !BridgeUpkeepSession.TryGet(segment, out BridgeCell state)) return null;
            BridgeLimit limit = state.Limit;
            worn = limit != BridgeLimit.None || state.RepairFound || state.Shut != BridgeShut.None;
            // TRANSLATORS: A line on the card shown over a bridge. {0} is a word for its condition, such as "good" or "poor"
            string line = Translations.T("Bridge in {0} condition", RatingName(BridgeUpkeep.Rating(BridgeUpkeep.Condition(state))));
            return limit == BridgeLimit.None ? line : line + ". " + LimitName(limit, BridgeUpkeep.Current);
        }

        /// <summary>The bridge a segment is part of, on its card.</summary>
        void FillBridge(EntityManager em, Entity segment, InspectView view)
        {
            BridgeOperations.Bridge bridge = BridgeOperations.BridgeOf(em, segment);
            if (bridge == null) return;
            InspectTarget shown = m_Shown;
            long nowMs = NowMs(em), day = BridgeOperations.Today(em);
            BridgeUpkeep rules = BridgeUpkeep.Current;
            BridgeCell state = BridgeOperations.StateOf(bridge, day);
            float3 at = OnBridge(em, segment);
            BridgeOperations.Measures measures = BridgeOperations.Measure(em, bridge);

            // TRANSLATORS: A heading on a bridge's card. {0} is a type of bridge, such as "Girder" or "Cable-stayed"; {1} is a length
            view.Section(IconKind.RoadElevated, Translations.T("{0} bridge, {1} long", BuildProblemText.BridgeFormName(bridge.Type, bridge.Form), DisplayUnits.Length(bridge.Length)));
            view.Add(BridgeLooks(em, bridge));
            // TRANSLATORS: A row on a bridge's card, beside the ruler icon. {0} is the length of its longest span; {1} is how high its deck stands; {2} is the free height under it
            view.Row(IconKind.Ruler, Translations.T("Main span {0}, deck up to {1} high, {2} clear below", DisplayUnits.Length(bridge.MainSpan), DisplayUnits.Height(measures.Height), DisplayUnits.Height(measures.Clearance)));
            if (bridge.Building)
            {
                view.Note(Translations.T("The bridge is still being built."));
                return;
            }

            FillBridgeWorks(em, bridge, state, nowMs, at, view, shown);
            FillBridgeCondition(bridge, state, day, rules, view);
            long upkeep = 0;
            foreach (BridgeOperations.Piece p in bridge.Pieces)
            {
                if (BridgeUpkeepSession.TryGet(p.Segment, out BridgeCell own) && own.Rests) continue;
                upkeep += p.UpkeepPerYearCents(rules, BridgeUpkeep.PartYears(state, BridgeParts.Deck, day));
            }

            // TRANSLATORS: A row on a bridge's card, beside the money icon. {0} is an amount of money
            view.Row(IconKind.Money, Translations.T("Upkeep of the bridge {0} a year", Cents(Difficulty.Upkeep(upkeep))));
            if (state.Rests) view.Note(Translations.T("Of an older save: no upkeep or ageing until you order works on it."));
            // TRANSLATORS: A note on a bridge's card. {0} is a number of years
            else if (state.AsBefore) view.Note(Translations.T("Of an older save: inspected every {0} years and never limited, until you order works on it.", BridgeUpkeep.InspectionYearsBefore));
            FillBridgeLimit(em, bridge, state, at, view, shown, rules);
            if (state.Works != BridgeWorksKind.Demolition)
            {
                FillBridgeOrders(em, bridge, state, day, at, view, shown, rules, measures);
                FillBridgeLines(em, bridge, segment, nowMs, at, view, shown);
                FillBridgeDesigns(em, bridge, day, at, view, shown);
            }

            if (m_Sent is OrderBridgeWorksCommand && m_SentFor.Same(shown) && SentCommands.Result(m_Sent) is OrderBridgeWorksCommand sent && sent.Refusal != null)
            {
                view.Note(Translations.T(sent.Refusal));
            }
        }

        /// <summary>The pictures of a bridge's design and of the piers it stands on, named on mouse-over.</summary>
        static VisualElement BridgeLooks(EntityManager em, BridgeOperations.Bridge bridge)
        {
            BridgeFormSpec form = BridgeRules.Current.FormOf(bridge.Type, bridge.Form);
            VisualElement row = ButtonRow();
            row.Add(new Icon(form.Glyph) { tooltip = BuildProblemText.BridgeFormName(bridge.Type, bridge.Form), pickingMode = PickingMode.Position });
            if (OwnPiers(em, bridge)) return row;
            BridgePierForm piers = BridgePiers.Resolve(bridge.Pier, form, SegmentCrossSection.HalfWidth(em, bridge.First));
            row.Add(new Icon(PierGlyph(piers)) { tooltip = BuildProblemText.BridgePierName(piers), pickingMode = PickingMode.Position });
            return row;
        }

        static string PierGlyph(BridgePierForm piers) => piers == BridgePierForm.Auto ? "sparkles" : "os-pier-" + BridgePiers.Word(piers);

        /// <summary>A guideway and a tube stand on piers of their own.</summary>
        static bool OwnPiers(EntityManager em, BridgeOperations.Bridge bridge) =>
            (BridgeTraffic.Of(SegmentCrossSection.Read(em, bridge.First)) & (BridgeLoads.Maglev | BridgeLoads.Tube)) != 0;

        /// <summary>A point on the spans of a segment, to send orders by.</summary>
        static float3 OnBridge(EntityManager em, Entity segment)
        {
            RoadBridgeSpan span = em.GetBuffer<RoadBridgeSpan>(segment, isReadOnly: true)[0];
            return em.GetComponentData<RoadSegment>(segment).Curve.Position((span.T0 + span.T1) * 0.5f);
        }

        /// <summary>What an order that waits is called.</summary>
        static string OrderName(BridgeOrderKind kind) => kind switch
        {
            BridgeOrderKind.Guards => Translations.T("Guards to keep ships off its piers"),
            BridgeOrderKind.Inspect => Translations.T(ProblemFacts.RoadWorks(RoadWorksKind.BridgeInspection)),
            BridgeOrderKind.Renew => Translations.T(ProblemFacts.RoadWorks(RoadWorksKind.BridgeRenewal)),
            BridgeOrderKind.Replace => Translations.T(ProblemFacts.RoadWorks(RoadWorksKind.BridgeReplacement)),
            _ => Translations.T(ProblemFacts.RoadWorks(RoadWorksKind.BridgeRepair)),
        };

        void FillBridgeWorks(EntityManager em, BridgeOperations.Bridge bridge, in BridgeCell state, long nowMs, float3 at, InspectView view, InspectTarget shown)
        {
            int daysLeft = 0;
            bool phased = false, night = false;
            RoadWorksKind kind = RoadWorksKind.BridgeRepair;
            foreach (BridgeOperations.Piece p in bridge.Pieces)
            {
                if (!em.HasComponent<RoadWorks>(p.Segment)) continue;
                RoadWorks works = em.GetComponentData<RoadWorks>(p.Segment);
                if (works.DaysLeft(nowMs) < daysLeft) continue;
                (daysLeft, phased, night, kind) = (works.DaysLeft(nowMs), works.Phased, works.Night && nowMs >= works.DayUntilMs, works.Kind);
            }

            if (daysLeft > 0)
            {
                string how = night ? Translations.T("Night works: closed at night") : phased ? Translations.T("Half the road is closed at a time") : Translations.T("Closed to traffic");
                // TRANSLATORS: A row on a bridge's card, beside the construction icon. {0} is the works under way, such as "Bridge repairs"; {1} is a number of days
                view.Row(IconKind.Construction, Translations.T("{0}: {1} days left", Translations.T(ProblemFacts.RoadWorks(kind)), daysLeft), how, FactTone.Warning);
            }

            int waits = BridgeOperations.WaitingAt(em, bridge);
            if (waits >= 0)
            {
                WaitingBridgeOrder order = BridgeUpkeepSession.Waiting[waits];
                // TRANSLATORS: A row on a bridge's card, beside the calendar icon. {0} is works that were ordered, such as "Bridge repairs"
                VisualElement row = view.Row(IconKind.Calendar, Translations.T("{0}: from tomorrow", OrderName(order.Order.Kind)));
                Button cancel = Ui.IconButton(IconKind.Close, "Cancel the works", () => SendTunnel(shown, new OrderBridgeWorksCommand(at, new BridgeOrder { Kind = BridgeOrderKind.Cancel })));
                // TRANSLATORS: A tooltip on a bridge's card, on the button that cancels works that have not begun. {0} is an amount of money
                cancel.tooltip = Translations.T("Cancel the works: {0} comes back", Cents(order.Paid.City));
                row.Add(cancel);
            }

            if (state.Shut == BridgeShut.None) return;
            view.Row(state.Shut == BridgeShut.Machinery ? IconKind.Settings : IconKind.Wind, state.Shut switch
            {
                BridgeShut.Machinery => Translations.T("Closed: its movable span is stuck."),
                BridgeShut.Wind => Translations.T("Closed by strong wind."),
                _ => Translations.T("No lorries: strong wind."),
            }, null, FactTone.Bad);
        }

        static void FillBridgeCondition(BridgeOperations.Bridge bridge, in BridgeCell state, long day, BridgeUpkeep rules, InspectView view)
        {
            float condition = BridgeUpkeep.Condition(state);
            int rating = BridgeUpkeep.Rating(condition);
            // TRANSLATORS: A row on a bridge's card, beside the health icon. {0} is a percentage; {1} is a word such as "good" or "poor"; {2} is a number of years
            view.Row(IconKind.Health, Translations.T("Condition {0} ({1}), {2} years old", DisplayUnits.Permille((int)math.round(condition * 1000f)), RatingName(rating),
                ((day - state.BuiltDay) / 365).ToString(CultureInfo.InvariantCulture)), null,
                rating <= rules.SeriousRating ? FactTone.Bad : condition < rules.RepairBelow ? FactTone.Warning : FactTone.Normal);
            long next = state.InspectedDay + rules.InspectionYearsOf(state) * 365L - day;
            // TRANSLATORS: A row on a bridge's card, beside the calendar icon. {0} and {1} are numbers of days
            view.Row(IconKind.Calendar, next > 0 ? Translations.T("Inspected {0} days ago, again in {1} days", day - state.InspectedDay, next)
                // TRANSLATORS: A row on a bridge's card, beside the calendar icon. {0} is a number of days
                : Translations.T("Inspected {0} days ago, due again now", day - state.InspectedDay));
            if (state.RepairFound && state.Works != BridgeWorksKind.Repair)
            {
                view.Row(IconKind.Warning, Translations.T("Repairs wait for a crew and money."), null, FactTone.Warning);
            }

            // TRANSLATORS: A row on a bridge's card: a flood washed ground away at a pier. {0} is a depth
            if (state.Scour > 0f) view.Row(IconKind.Water, Translations.T("A flood dug {0} deep at a pier.", DisplayUnits.Height(state.Scour)), null, FactTone.Warning);
            if (state.BuiltWidth > 0f)
            {
                // TRANSLATORS: A row on a bridge's card. {0} is a width
                view.Row(IconKind.Measure, Translations.T("Built {0} wide: widening up to that costs no new deck.", DisplayUnits.Length(state.BuiltWidth)));
            }
        }

        internal static string RatingName(int rating) => rating switch
        {
            // TRANSLATORS: A bridge's condition, in words. Short text: keep the translation short too
            >= 7 => Translations.T("good"),
            // TRANSLATORS: A bridge's condition, in words, between good and poor. Short text: keep the translation short too
            >= 5 => Translations.T("fair"),
            // TRANSLATORS: A bridge's condition, in words. Short text: keep the translation short too
            4 => Translations.T("poor"),
            // TRANSLATORS: A bridge's condition, in words, worse than poor. Short text: keep the translation short too
            3 => Translations.T("serious"),
            // TRANSLATORS: A bridge's condition, in words, worse than serious. Short text: keep the translation short too
            2 => Translations.T("critical"),
            // TRANSLATORS: A bridge's condition, in words, the worst. Short text: keep the translation short too
            _ => Translations.T("failing"),
        };

        internal static string LimitName(BridgeLimit limit, BridgeUpkeep rules) => limit switch
        {
            // TRANSLATORS: A tooltip on a bridge's card. {0} is a speed
            BridgeLimit.NoLorries => Translations.T("No lorries, at most {0}", DisplayUnits.Speed(rules.LimitedKmh)),
            // TRANSLATORS: A tooltip on a bridge's card. {0} is a speed
            BridgeLimit.Half => Translations.T("Half of its lanes, no lorries, at most {0}", DisplayUnits.Speed(rules.LimitedKmh)),
            // TRANSLATORS: A tooltip on a bridge's card. Short text: keep the translation short too
            BridgeLimit.Closed => Translations.T("Closed to all traffic"),
            // TRANSLATORS: A tooltip on a bridge's card. Short text: keep the translation short too
            _ => Translations.T("No limit"),
        };

        /// <summary>The limit its condition asks for, and the player's own.</summary>
        void FillBridgeLimit(EntityManager em, BridgeOperations.Bridge bridge, in BridgeCell state, float3 at, InspectView view, InspectTarget shown, BridgeUpkeep rules)
        {
            if (state.Found != BridgeLimit.None)
            {
                // TRANSLATORS: A warning on a bridge's card. {0} is a limit, such as "Closed to all traffic"
                view.Row(IconKind.Warning, Translations.T("For its condition: {0}", LimitName(state.Found, rules)), null, FactTone.Bad);
            }

            VisualElement row = ButtonRow();
            foreach ((BridgeLimit limit, IconKind icon) in new[]
            {
                (BridgeLimit.None, IconKind.CheckCircle), (BridgeLimit.NoLorries, IconKind.Freight), (BridgeLimit.Half, IconKind.Split), (BridgeLimit.Closed, IconKind.Ban),
            })
            {
                Button b = OrderButton(em, bridge, new BridgeOrder { Kind = BridgeOrderKind.Limit, Limit = limit }, new Icon(icon), at, shown, null);
                b.tooltip = LimitName(limit, rules);
                b.SetSelected(state.Posted == limit);
                row.Add(b);
            }

            view.Add(row);
        }

        /// <summary>A button that sends an order for a bridge; it says what it is, its price and days, or why it cannot be.</summary>
        Button OrderButton(EntityManager em, BridgeOperations.Bridge bridge, BridgeOrder order, Icon icon, float3 at, InspectTarget shown, string name, BridgeQuote quote = null)
        {
            Button b = Ui.Plain(new Button(() => SendTunnel(shown, new OrderBridgeWorksCommand(at, order))));
            b.AddToClassList("os-icon-button");
            b.Add(icon);
            if (name == null) return b;
            quote ??= BridgeOperations.Quote(em, bridge, order);
            b.SetEnabled(quote.Refusal == null);
            if (quote.Refusal != null) b.tooltip = name + ". " + Translations.T(quote.Refusal);
            else
            {
                b.tooltip = Translations.T("{0}: {1}, {2} days.", name, Cents(quote.Cost.City), quote.Days);
                // TRANSLATORS: A tooltip on a bridge's card, after what the city pays. {0} is an amount of money
                if (quote.Cost.State > 0) b.tooltip += " " + Translations.T("The state pays {0}.", Cents(quote.Cost.State));
            }

            return b;
        }

        /// <summary>What can be ordered: how the works close it, then inspecting, repairing, renewing, closing and guards.</summary>
        void FillBridgeOrders(EntityManager em, BridgeOperations.Bridge bridge, in BridgeCell state, long day, float3 at, InspectView view, InspectTarget shown, BridgeUpkeep rules, in BridgeOperations.Measures measures)
        {
            if (m_BridgeWay == BridgeWorksWay.Half && !BridgeOperations.CanStayHalfOpen(bridge)) m_BridgeWay = BridgeWorksWay.Full;
            if (m_BridgeWay == BridgeWorksWay.Nights && !BridgeOperations.CanWorkAtNight(em)) m_BridgeWay = BridgeWorksWay.Full;
            BridgeWorksWay way = m_BridgeWay;

            VisualElement ways = ButtonRow();
            foreach ((BridgeWorksWay each, IconKind icon) in new[] { (BridgeWorksWay.Full, IconKind.Ban), (BridgeWorksWay.Half, IconKind.Split), (BridgeWorksWay.Nights, IconKind.Moon) })
            {
                BridgeWorksWay choice = each;
                Button b = Ui.Plain(new Button(() => m_BridgeWay = choice));
                b.AddToClassList("os-icon-button");
                b.Add(new Icon(icon));
                bool can = each == BridgeWorksWay.Full || (each == BridgeWorksWay.Half ? BridgeOperations.CanStayHalfOpen(bridge) : BridgeOperations.CanWorkAtNight(em));
                b.SetEnabled(can);
                b.SetSelected(way == each);
                b.tooltip = each switch
                {
                    BridgeWorksWay.Half => can ? Translations.T("Works close half of it at a time: longer and dearer") : Translations.T("A bridge with one lane or track cannot stay half open."),
                    BridgeWorksWay.Nights => can ? Translations.T("Works close it at night only: several times as long") : Translations.T("There are no night works at this calendar speed or under these rules."),
                    _ => Translations.T("Works close it until they are done"),
                };
                ways.Add(b);
            }

            view.Add(ways);

            VisualElement orders = ButtonRow();
            // TRANSLATORS: A tooltip on a bridge's card: works to order. Short text: keep the translation short too
            orders.Add(OrderButton(em, bridge, new BridgeOrder { Kind = BridgeOrderKind.Inspect, Way = way }, new Icon(IconKind.Eye), at, shown, Translations.T("Inspect now")));
            // TRANSLATORS: A tooltip on a bridge's card: works to order. Short text: keep the translation short too
            orders.Add(OrderButton(em, bridge, new BridgeOrder { Kind = BridgeOrderKind.Repair, Way = way }, new Icon(IconKind.Construction), at, shown, Translations.T("Repair now")));
            if (measures.WetPiers > 0)
            {
                orders.Add(OrderButton(em, bridge, new BridgeOrder { Kind = BridgeOrderKind.Guards }, new Icon(IconKind.Ferry), at, shown, measures.UnguardedPiers == 0
                    ? Translations.T("Guards keep ships off its piers") : Translations.T("Guards to keep ships off its piers")));
            }

            view.Add(orders);

            foreach (BridgeParts part in new[] { BridgeParts.Deck, BridgeParts.Joints, BridgeParts.Machinery })
            {
                if (part == BridgeParts.Machinery && bridge.MovableSpans == 0) continue;
                FillBridgePart(em, bridge, state, part, day, way, at, view, shown, rules);
            }

            VisualElement close = ButtonRow();
            if (state.Works == BridgeWorksKind.Closure)
            {
                // TRANSLATORS: A button on a bridge's card: ends the closure for works. Short text: keep the translation short too
                close.Add(Ui.Button("Open it again", () => SendTunnel(shown, new OrderBridgeWorksCommand(at, new BridgeOrder { Kind = BridgeOrderKind.Open }))));
            }
            else
            {
                // TRANSLATORS: A tooltip in the road inspector. {0} is the works days
                var days = new Button { text = Translations.T("{0} days", m_WorksDays), tooltip = Translations.T("How long the works take: click for the next") };
                days.clicked += () =>
                {
                    m_WorksDays = WorksDays[(Array.IndexOf(WorksDays, m_WorksDays) + 1) % WorksDays.Length];
                    // TRANSLATORS: A label in the road inspector. {0} is the works days
                    days.text = Translations.T("{0} days", m_WorksDays);
                };
                close.Add(days);
                Button shut = Ui.Button("Close for works", () => SendTunnel(shown, new OrderBridgeWorksCommand(at, new BridgeOrder { Kind = BridgeOrderKind.Close, Days = m_WorksDays, Way = way })));
                shut.SetEnabled(!bridge.UnderWorks);
                close.Add(shut);
            }

            view.Add(close);
        }

        void FillBridgePart(EntityManager em, BridgeOperations.Bridge bridge, in BridgeCell state, BridgeParts part, long day, BridgeWorksWay way, float3 at, InspectView view, InspectTarget shown, BridgeUpkeep rules)
        {
            double age = BridgeUpkeep.PartYears(state, part, day), life = rules.LifeOf(part);
            string years = age.ToString("0", CultureInfo.InvariantCulture), lasts = life.ToString("0", CultureInfo.InvariantCulture);
            VisualElement row = view.Row(IconKind.Settings, part switch
            {
                // TRANSLATORS: A row on a bridge's card. {0} is the age of its deck slab and bearings in years; {1} is how many years they last
                BridgeParts.Deck => Translations.T("Deck {0} years old, lasts {1}", years, lasts),
                // TRANSLATORS: A row on a bridge's card: the joints that let the deck expand. {0} is their age in years; {1} is how many years they last
                BridgeParts.Joints => Translations.T("Joints {0} years old, last {1}", years, lasts),
                // TRANSLATORS: A row on a movable bridge's card. {0} is the age of its machinery in years; {1} is how many years it lasts
                _ => Translations.T("Machinery {0} years old, lasts {1}", years, lasts),
            }, null, age >= life ? FactTone.Bad : age >= life - 2 ? FactTone.Warning : FactTone.Normal);
            if (state.RenewalDay != 0 && (state.Planned & part) != 0)
            {
                // TRANSLATORS: On a tunnel's card. {0} is a number of days
                row.Add(Ui.Raw(Translations.T("Renewed in {0} days", Math.Max(0, state.RenewalDay - day))));
                row.Add(Ui.IconButton(IconKind.Close, "Cancel the renewal", () => SendTunnel(shown, new OrderBridgeWorksCommand(at, new BridgeOrder { Kind = BridgeOrderKind.Renew, Parts = part, Days = -1 }))));
                return;
            }

            // TRANSLATORS: A button on a tunnel's card. Short text: keep the translation short too
            row.Add(OrderButton(em, bridge, new BridgeOrder { Kind = BridgeOrderKind.Renew, Parts = part, Way = way }, new Icon(IconKind.Construction), at, shown, Translations.T("Renew now")));
            int due = (int)Math.Min(OrderBridgeWorksCommand.MaxDays, Math.Ceiling((life - age) * BridgeUpkeep.DaysPerYear));
            if (due <= 0) return;
            if (state.RenewalDay != 0) due = (int)Math.Max(1, Math.Min(due, state.RenewalDay - day)); // with what is planned already
            // TRANSLATORS: A tooltip on a bridge's card: a worn part is renewed on its day. {0} is a number of days
            Button later = OrderButton(em, bridge, new BridgeOrder { Kind = BridgeOrderKind.Renew, Parts = part, Days = due, Way = way }, new Icon(IconKind.Calendar), at, shown, Translations.T("Renew in {0} days", due));
            // TRANSLATORS: A tooltip on a bridge's card, after the price and days of a renewal planned for later
            if (state.Planned != BridgeParts.None) later.tooltip += " " + Translations.T("That is with the parts planned already.");
            row.Add(later);
        }

        /// <summary>
        /// Other designs in its place, each at the full price of a new bridge and of taking this one down: the rows of the
        /// bridge menu, the families, the designs of the one in hand and the piers. Planned when asked for, a family at a time.
        /// </summary>
        void FillBridgeDesigns(EntityManager em, BridgeOperations.Bridge bridge, long day, float3 at, InspectView view, InspectTarget shown)
        {
            VisualElement row = ButtonRow();
            if (m_DesignsFor != bridge.Key)
            {
                // TRANSLATORS: A button on a bridge's card: shows other designs, such as an arch, to build in its place. Short text: keep the translation short too
                row.Add(Ui.Button("Replace the bridge…", () => (m_DesignsFor, m_DesignGroup, m_DesignPiers) = (bridge.Key, BridgeRules.Current.FormOf(bridge.Type, bridge.Form).Group, bridge.Pier)));
                view.Add(row);
                return;
            }

            (ulong, uint, uint, long) now = (bridge.Key, RoadNetworkEditor.GetVersion(em), BridgeUpkeepSession.Version, day);
            if (m_DesignsAt != now)
            {
                m_Designs.Clear();
                m_DesignsAt = now;
            }

            BridgeRules rules = BridgeRules.Current;
            CrossSection section = SegmentCrossSection.Read(em, bridge.First);
            BridgeLoads loads = BridgeTraffic.Of(section);
            bool track = section.Network != TrackNetwork.Road;
            int year = GameSession.TerraformContext == TerraformContext.Game ? UtilityEditor.GameYear(em) ?? 0 : 0;
            foreach (BridgeGroup family in (BridgeGroup[])Enum.GetValues(typeof(BridgeGroup)))
            {
                BridgeGroup g = family;
                if (Hud.BridgeMenu.Count(g) == 0) continue;
                string why = null;
                bool any = false;
                foreach (BridgeFormSpec form in rules.Forms)
                {
                    if (form.Group != g || !form.Offered || any) continue;
                    // What no gap changes: its traffic, width and year. The rest is known once a design is planned.
                    if (BridgeChoice.Refusal(form, 0f, loads, year, !form.BentOnly, section.HalfWidth * 2f) is BridgeIssue issue) why ??= BuildProblemText.BridgeSentence(issue, track, null);
                    else any = true;
                }

                row.Add(PickButton(Hud.BridgeMenu.First(g).Glyph, any ? BuildProblemText.BridgeGroupName(g) : BuildProblemText.BridgeGroupName(g) + ". " + why, m_DesignGroup == g, any, () => m_DesignGroup = g));
            }

            row.Add(Ui.IconButton(IconKind.Close, "Keep this bridge", () => m_DesignsFor = 0));
            view.Add(row);

            bool ownPiers = OwnPiers(em, bridge);
            BridgePierForm piers = ownPiers ? BridgePierForm.Auto : m_DesignPiers;
            VisualElement designs = ButtonRow();
            foreach (BridgeFormSpec form in rules.Forms)
            {
                if (form.Group != m_DesignGroup || !form.Offered) continue;
                var order = new BridgeOrder { Kind = BridgeOrderKind.Replace, Style = form.Family.Style(), Form = form.Form, Piers = piers };
                if (!m_Designs.TryGetValue((form.Family, form.Form, piers), out BridgeQuote quote)) m_Designs[(form.Family, form.Form, piers)] = quote = BridgeOperations.Quote(em, bridge, order);
                Button b = OrderButton(em, bridge, order, new Icon(form.Glyph), at, shown, BuildProblemText.BridgeFormName(form.Family, form.Form), quote);
                // TRANSLATORS: A tooltip on a bridge's card, after the design, price and days of a new bridge in its place. {0} is a length
                if (quote.Refusal == null) b.tooltip += " " + Translations.T("Main span {0}. The old bridge is taken down first and the road is closed meanwhile.", DisplayUnits.Length(quote.Replacement.MainSpan));
                designs.Add(b);
            }

            view.Add(designs);
            if (ownPiers) return;
            VisualElement forms = ButtonRow();
            foreach (BridgePierForm each in (BridgePierForm[])Enum.GetValues(typeof(BridgePierForm)))
            {
                BridgePierForm p = each;
                forms.Add(PickButton(PierGlyph(p), BuildProblemText.BridgePierName(p), piers == p, true, () => m_DesignPiers = p));
            }

            view.Add(forms);
        }

        /// <summary>A picture to pick on the card; it orders nothing yet.</summary>
        static Button PickButton(string glyph, string tooltip, bool selected, bool can, Action pick)
        {
            Button b = Ui.Plain(new Button(pick));
            b.AddToClassList("os-icon-button");
            b.Add(new Icon(glyph));
            b.tooltip = tooltip;
            b.SetEnabled(can);
            b.SetSelected(selected);
            return b;
        }
    }
}
