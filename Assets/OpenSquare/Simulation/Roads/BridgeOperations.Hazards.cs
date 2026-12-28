using System;
using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Disasters;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Notifications;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Shipping;
using OpenSquare.Core.Sky;
using OpenSquare.Core.Terrain;
using OpenSquare.Simulation.Disasters;
using OpenSquare.Simulation.Shipping;
using OpenSquare.Simulation.Utilities;
using Unity.Entities;
using Unity.Mathematics;
using Vector2 = System.Numerics.Vector2;

namespace OpenSquare.Simulation.Roads
{
    /// <summary>
    /// The dangers special to bridges (#1765): wind over high decks each hour, and each day rivers in flood at their piers,
    /// and ships. Rolls come from the world's seed, the time and the bridge, so every machine and every replay has the same.
    /// </summary>
    public static partial class BridgeOperations
    {
        const uint FloodStream = 0x5C0Bu, ShipStream = 0x5C0Cu, StuckStream = 0x5C0Du, MendStream = 0x5C0Eu;

        /// <summary>Tonnes of cargo from which a boat can bring a bridge down; smaller ones, and pleasure boats, do not.</summary>
        const float ShipTonnes = 1_000f;

        /// <summary>Metres from a river within which a pier in water stands in it.</summary>
        const float RiverReachM = 60f;

        // ------------------------------------------------------------------ wind

        /// <summary>
        /// One game hour of wind: a bridge whose deck gets more than it may is closed, or closed to lorries, for the hour, and
        /// again the next while it blows. How many bridges are shut by it.
        /// </summary>
        public static int WindHour(EntityManager em, long nowMs, BridgeUpkeep rules)
        {
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<WeatherNow>());
            return !q.TryGetSingleton(out WeatherNow now) || now.State.Visibility <= 0f ? 0 : WindHour(em, now.State, nowMs, rules);
        }

        /// <summary>As <see cref="WindHour(EntityManager, long, BridgeUpkeep)"/>, in this weather. Public for tests.</summary>
        public static int WindHour(EntityManager em, in WeatherState weather, long nowMs, BridgeUpkeep rules)
        {
            const float Highest = 400f; // no deck is higher: a calm hour looks at no bridge
            if (WeatherEffects.WindAtHeight(weather, Highest) < math.min(rules.WindLorriesMs, rules.WindClosedMs)) return 0;
            long day = nowMs / GameCalendar.MsPerDay, until = (nowMs / GameCalendar.MsPerHour + 1) * GameCalendar.MsPerHour;
            int closed = 0, lorries = 0;
            bool changed = false;
            Bridge first = null;
            foreach (Bridge b in Bridges(em))
            {
                BridgeShut shut = rules.WindAt(WeatherEffects.WindAtHeight(weather, math.max(10f, Measure(em, b).Height)));
                BridgeCell state = StateOf(b, day);
                if (shut == BridgeShut.None || state.Shut == BridgeShut.Machinery) continue;
                if (state.Shut != shut)
                {
                    changed = true;
                    first ??= b;
                    if (shut == BridgeShut.Wind) closed++;
                    else if (state.Shut == BridgeShut.None) lorries++;
                }

                ShutUntil(b, shut, until, day);
            }

            if (!changed) return 0;
            RoadNetworkEditor.Touch(em, em.GetComponentData<RoadSegment>(first.First).Start);
            if (closed > 0)
            {
                NotificationFeed.Post(nowMs, NotificationArea.Transport, Importance.Warning, Translations.T("Bridge closed for the wind"),
                    // TRANSLATORS: A notice. {0} is a number of bridges
                    Translations.T("The wind over the deck is too strong for traffic. Bridges closed: {0}. They open again when it drops.", closed), first.At);
            }
            else if (lorries > 0)
            {
                NotificationFeed.Post(nowMs, NotificationArea.Transport, Importance.Info, Translations.T("Lorries off a bridge for the wind"),
                    // TRANSLATORS: A notice. {0} is a number of bridges
                    Translations.T("Strong wind keeps lorries off high decks and slows the rest. Bridges: {0}.", lorries), first.At);
            }

            return closed + lorries;
        }

        // ------------------------------------------------------------------ floods

        /// <summary>
        /// One day of rivers in flood at bridge piers: the hole the water digs at each is noted, for the next repairs, and an
        /// inspection called for; and a bridge in serious condition may fall in a flood as rare as those that bring such
        /// bridges down (<see cref="BridgeUpkeep.FloodFailure"/>). One roll a bridge a flood. How many fell.
        /// </summary>
        public static int FloodDay(EntityManager em, List<Bridge> bridges, uint seed, long nowMs, BridgeUpkeep rules)
        {
            RiverFlow flow = RiverFloodSession.Active ? RiverFlowSession.Current : null;
            RiverFloods floods = flow != null ? RiverFloodSession.Current : null;
            if (floods == null || !MapSession.HasMap) return 0;
            long day = nowMs / GameCalendar.MsPerDay;
            int fell = 0;
            foreach (Bridge b in bridges)
            {
                foreach (Piece p in b.Pieces)
                {
                    if (p.Carried || p.Building) continue;
                    RoadSegment s = em.GetComponentData<RoadSegment>(p.Segment);
                    double hole = 0.0;
                    RiverFloodReach worst = null;
                    Func<float, bool> wetAt = WetPierAt(em, p, s);
                    for (int k = 1; k < p.Spans.Count; k++)
                    {
                        if (math.abs(p.Spans[k].T0 - p.Spans[k - 1].T1) > 1e-4f) continue;
                        if (!wetAt(p.Spans[k].T0)) continue;
                        float2 pier = s.Curve.Position(p.Spans[k].T0).xz;
                        int index = flow.ReachAt(pier.x, pier.y, RiverReachM);
                        RiverFloodReach reach = index >= 0 ? floods.Of(index) : null;
                        if (reach == null || reach.Stage != RiverFloodStage.Flooding || !(reach.FlowM3s > 0.0)) continue;
                        double depth = reach.BankfullDepthM + reach.RiseM, speed = reach.FlowM3s / math.max(1.0, flow.Reaches[index].Width * depth);
                        double digs = BridgeUpkeep.ScourDepth(RoadEngineering.PierThickness, depth, speed);
                        if (digs > hole) (hole, worst) = (digs, reach);
                    }

                    if (worst == null) continue;
                    if (!BridgeUpkeepSession.TryGet(p.Segment, out BridgeCell c)) c = BridgeCell.New(day);
                    if (hole > c.Scour)
                    {
                        c.Scour = (float)hole;
                        if (!c.AsBefore) c.InspectedDay = math.min(c.InspectedDay, day - rules.InspectionYearsHere * (long)BridgeUpkeep.DaysPerYear);
                        BridgeUpkeepSession.Put(p.Segment, c);
                    }

                    double chance = 0.0;
                    foreach (int years in BridgeUpkeep.FloodYears)
                    {
                        if (worst.FlowM3s >= DamFloodDesign.PeakM3s(worst.MeanM3s, worst.CatchmentM2, years))
                            chance = BridgeUpkeep.FloodFailure(BridgeUpkeep.Rating(BridgeUpkeep.Condition(c)), years, p.Spans.Count);
                    }

                    if (chance <= 0.0 || DisasterRandom.For(seed, FloodStream, worst.FloodSinceMs, p.Id).NextDouble() >= chance) continue;
                    if (Fall(em, p.Segment, DisasterHazard.Water, nowMs, Translations.T("Bridge fallen in the flood"),
                        Translations.T("The river washed the ground from under a worn bridge's pier. It is closed until it is rebuilt."))) fell++;
                }
            }

            return fell;
        }

        // ------------------------------------------------------------------ ships

        /// <summary>
        /// One day of ships under bridges: each bridge with piers in the water and a large ship on its way under it has the
        /// day's share of a bridge's yearly chance to be brought down. How many fell.
        /// </summary>
        public static int ShipDay(EntityManager em, List<Bridge> bridges, uint seed, long nowMs, BridgeUpkeep rules)
        {
            HashSet<long> under = null;
            foreach (Boat boat in ShippingSession.Traffic.Boats)
            {
                if (!IsShip(boat.Type)) continue;
                foreach (WaterwayCrossing c in ShippingSession.Network?.Crossings ?? Array.Empty<WaterwayCrossing>())
                {
                    if (Crosses(boat, c)) (under ??= new HashSet<long>()).Add(c.Key);
                }
            }

            if (under == null) return 0;
            long day = nowMs / GameCalendar.MsPerDay;
            int fell = 0;
            foreach (Bridge b in bridges)
            {
                Piece passed = b.Pieces.Find(p => !p.Carried && !p.Building && under.Contains(ShippingSession.CrossingKey(em, p.Segment)));
                if (passed == null || !InWater(em, b, day, out bool guarded)) continue;
                double chance = rules.StrikeChance(guarded);
                if (chance <= 0.0 || DisasterRandom.For(seed, ShipStream, day, b.Key).NextDouble() >= chance) continue;
                if (Fall(em, passed.Segment, DisasterHazard.Impact, nowMs, Translations.T("Ship brings a bridge down"),
                    Translations.T("A ship hit a pier and spans fell. The bridge is closed until it is rebuilt. Guards at the piers keep ships off."))) fell++;
            }

            return fell;
        }

        static bool IsShip(BoatType type) => type != null && (type.Kind == BoatKind.Cruise || type.CargoTonnes >= ShipTonnes);

        static bool Crosses(Boat boat, in WaterwayCrossing c)
        {
            for (int i = 1; i < boat.Path.Count; i++)
            {
                if (Side(boat.Path[i - 1], boat.Path[i], c.A) != Side(boat.Path[i - 1], boat.Path[i], c.B) &&
                    Side(c.A, c.B, boat.Path[i - 1]) != Side(c.A, c.B, boat.Path[i])) return true;
            }

            return false;
        }

        static bool Side(Vector2 a, Vector2 b, Vector2 p) => (b.X - a.X) * (p.Y - a.Y) - (b.Y - a.Y) * (p.X - a.X) > 0f;

        /// <summary>Brings a segment's bridge down through the shared damage model, with a notice. Whether it fell now.</summary>
        static bool Fall(EntityManager em, Entity segment, DisasterHazard cause, long nowMs, string title, string text)
        {
            DamageOutcome o = DisasterDamage.Hit(em, segment, 1000, cause);
            if (!o.NowUnusable) return false;
            NotificationFeed.Post(nowMs, NotificationArea.Transport, Importance.Critical, title, text, em.GetComponentData<RoadSegment>(segment).Curve.Position(0.5f));
            return true;
        }

        // ------------------------------------------------------------------ machinery

        /// <summary>Whether a movable span has just stuck as it was to open: by the age of its machinery, for the number of this opening.</summary>
        public static bool Sticks(EntityManager em, Entity segment, int opening, uint seed, long nowMs, BridgeUpkeep rules)
        {
            long day = nowMs / GameCalendar.MsPerDay;
            if (!BridgeUpkeepSession.TryGet(segment, out BridgeCell c)) return false; // not a day old yet
            ulong id = Core.Saving.PersistentIds.Of(em, segment);
            if (DisasterRandom.For(seed, StuckStream, opening, id).NextDouble() >= rules.StuckShare(BridgeUpkeep.PartYears(c, BridgeParts.Machinery, day))) return false;
            Bridge b = BridgeOf(em, segment);
            if (b == null) return false;
            double hours = rules.StuckHours(DisasterRandom.For(seed, MendStream, opening, id).NextDouble());
            ShutUntil(b, BridgeShut.Machinery, nowMs + (long)math.round(hours * GameCalendar.MsPerHour), day);
            RoadNetworkEditor.Touch(em, em.GetComponentData<RoadSegment>(segment).Start);
            NotificationFeed.Post(nowMs, NotificationArea.Transport, Importance.Warning, Translations.T("Movable bridge stuck"),
                // TRANSLATORS: A notice about a bascule, swing or lift bridge whose machinery failed. {0} is a number of hours
                Translations.T("Its machinery failed. Road and water are closed for about {0} hours. Old machinery fails more often: renew it from the bridge's card.", (int)math.ceil(hours)), b.At);
            return true;
        }

        /// <summary>Whether a segment's movable span is stuck.</summary>
        public static bool IsStuck(Entity segment) => BridgeUpkeepSession.TryGet(segment, out BridgeCell c) && c.Shut == BridgeShut.Machinery;
    }
}
