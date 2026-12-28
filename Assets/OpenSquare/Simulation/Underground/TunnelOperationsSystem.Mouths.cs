using OpenSquare.Core;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Transport;
using OpenSquare.Core.Underground;
using OpenSquare.Core.Notifications;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Terrain;
using OpenSquare.Simulation.Economy;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Transport;
using Unity.Collections;
using Unity.Entities;

namespace OpenSquare.Simulation.Underground
{
    /// <summary>The way the line comes to a finished tunnel's mouths (#1763, docs/TUNNELS.md "Changing entrances and fittings"): what changing it costs, and the works.</summary>
    public partial class TunnelOperationsSystem
    {
        /// <summary>How the line comes to an entrance as built: straight, or in a cutting, as every mouth was before there was a choice.</summary>
        public static MouthApproach ApproachOf(EntityManager em, in Entrance e)
        {
            TunnelRunning running = TunnelRunning.Of(em, e.Segment);
            return (e.AtEnd ? running.ApproachEnd : running.ApproachStart) == MouthApproach.Straight ? MouthApproach.Straight : MouthApproach.Cutting;
        }

        /// <summary>When works that change it are done, by the calendar; 0 for none under way.</summary>
        public static long ApproachUntil(EntityManager em, in Entrance e)
        {
            TunnelRunning running = TunnelRunning.Of(em, e.Segment);
            return e.AtEnd ? running.ApproachEndUntilMs : running.ApproachStartUntilMs;
        }

        /// <summary>
        /// Starts works that change it as <see cref="RoadNetworkEditor.PlanMouthChange"/> found; the caller paid <paramref name="paidCents"/>, which
        /// its owner gets back if it cannot be made after all. Traffic runs on, over the old way, until they are done. Done at once where works take no time.
        /// </summary>
        public static void ChangeApproach(EntityManager em, TunnelMouthChange change, TunnelRules rules, long paidCents = 0)
        {
            RoadWorksSystem.Schedule(em, TerraformContext.Game, change.Days, out long start, out int worksDays);
            if (worksDays <= 0)
            {
                RoadNetworkEditor.ChangeMouth(em, change, rules);
                return;
            }

            SetApproachUntil(em, change.Segment, change.AtEnd, start + worksDays * GameCalendar.MsPerDay, paidCents);
        }

        static void SetApproachUntil(EntityManager em, Entity segment, bool atEnd, long until, long paidCents)
        {
            TunnelRunning running = TunnelRunning.Of(em, segment);
            if (atEnd) (running.ApproachEndUntilMs, running.ApproachEndPaidCents) = (until, paidCents);
            else (running.ApproachStartUntilMs, running.ApproachStartPaidCents) = (until, paidCents);
            TunnelRunning.Put(em, segment, running);
        }

        /// <summary>
        /// Ends the works on mouths that are done, before the tunnels are counted: they cut segments. Planned again on the ground as it is
        /// now; where other works are in the way they wait a day, and where it cannot be any more they are given up, the owner gets back what was paid, and the player is told.
        /// </summary>
        static void FinishMouths(EntityManager em, long nowMs, TunnelRules rules)
        {
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<TunnelRunning>(), ComponentType.ReadOnly<RoadTunnel>(), ComponentType.ReadOnly<RoadSegment>());
            if (query.IsEmpty) return;
            while (NextDone(em, query, nowMs, out Entity segment, out bool atEnd))
            {
                TunnelRunning running = em.GetComponentData<TunnelRunning>(segment);
                bool straight = (atEnd ? running.ApproachEnd : running.ApproachStart) == MouthApproach.Straight;
                TunnelMouthChange change = RoadNetworkEditor.PlanMouthChange(em, segment, atEnd, straight ? MouthApproach.Cutting : MouthApproach.Straight, rules, working: true);
                long paid = atEnd ? running.ApproachEndPaidCents : running.ApproachStartPaidCents;
                if (change.Busy)
                {
                    SetApproachUntil(em, segment, atEnd, nowMs + GameCalendar.MsPerDay, paid);
                    continue;
                }

                SetApproachUntil(em, segment, atEnd, 0, 0);
                Unity.Mathematics.float3 at = em.GetComponentData<RoadSegment>(segment).Curve.Position(atEnd ? 1f : 0f);
                if (change.Problem != null)
                {
                    PayBack(em, segment, paid);
                    PostGivenUp(nowMs, change.Problem, paid, at);
                    continue;
                }

                RoadNetworkEditor.ChangeMouth(em, change, rules);
                NotificationFeed.Post(nowMs, NotificationArea.Transport, Importance.Info, Translations.T("Tunnel entrance finished"), null, at);
            }
        }

        /// <summary>Gives the owner of a piece of tunnel, its company (#1414) or whoever its road is, back what was paid for works that were not done, on the lines it was paid from.</summary>
        internal static void PayBack(EntityManager em, Entity segment, long cents)
        {
            if (cents <= 0) return;
            if (InfrastructureOwners.CompanyOf(em, segment) is { } company)
            {
                CompanyAccounts.Current.Refund(company.Id, CompanyBooks.Month(em), CompanyMoney.Works, cents);
                return;
            }

            if (RoadCosts.OwnerOf(SegmentCrossSection.Read(em, segment)) != TransportOwner.Municipal)
            {
                GameSession.StateRoadSpent -= cents / 100.0;
                return;
            }

            GameSession.RoadSpent -= cents / 100.0;
            EconomySession.Current?.Budget?.Receive("refund:roads", cents);
        }

        /// <summary>Tells the player that the way to an entrance stays as it was, why, and what was paid back.</summary>
        internal static void PostGivenUp(long nowMs, string problem, long paidCents, Unity.Mathematics.float3 at)
        {
            string text = Translations.T(problem);
            // TRANSLATORS: Added to a notice that works on a tunnel's entrance were not done, after the reason. {0} is an amount of money
            if (paidCents > 0) text += " " + Translations.T("The {0} paid for the works came back.", DisplayUnits.Money(paidCents / 100.0));
            // TRANSLATORS: Title of a notice: the way a road or railway comes to a tunnel's entrance could not be changed as planned
            NotificationFeed.Post(nowMs, NotificationArea.Transport, Importance.Warning, Translations.T("Tunnel entrance stays as it was"), text, at);
        }

        /// <summary>The next mouth whose works are done, in the order of the roads' own numbers.</summary>
        static bool NextDone(EntityManager em, EntityQuery query, long nowMs, out Entity segment, out bool atEnd)
        {
            segment = Entity.Null;
            atEnd = false;
            using NativeArray<Entity> all = query.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all)
            {
                TunnelRunning running = em.GetComponentData<TunnelRunning>(e);
                bool start = running.ApproachStartUntilMs != 0 && nowMs >= running.ApproachStartUntilMs;
                if (!start && !(running.ApproachEndUntilMs != 0 && nowMs >= running.ApproachEndUntilMs)) continue;
                if (segment != Entity.Null && RoadNetworkEditor.CompareOrder(em, e, segment) >= 0) continue;
                segment = e;
                atEnd = !start;
            }

            return segment != Entity.Null;
        }
    }
}
