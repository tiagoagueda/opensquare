using System;
using OpenSquare.Commands;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Utilities;
using OpenSquare.Presentation.Utilities;
using OpenSquare.Simulation.Utilities;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// Inspects a utility facility with no card of its own (wind farms' parts
    /// and drawn solar plants have theirs): what it gives or passes now, what
    /// it needs to work, ticked (issue #609), whether a district hangs on it
    /// alone (issue #738), and a button to pull it down.
    /// </summary>
    public sealed partial class UtilityFacilityInspector : IInspector
    {
        public static readonly UtilityFacilityInspector Instance = new UtilityFacilityInspector();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install() => InspectPanel.Register(Instance);

        /// <summary>Tallest the box picked is, metres: pylons and chimneys do not take clicks meant for what stands behind.</summary>
        const float PickHeight = 12f;

        static bool Handles(FacilityType type) =>
            type != null && type.Role != FacilityRole.Consumer && !type.SolarSite && !WindFarms.IsTurbine(type) && !WindFarms.IsSubstation(type);

        public bool TryPick(EntityManager em, Ray ray, float groundDistance, out InspectTarget target, out float distance)
        {
            target = default;
            distance = float.MaxValue;
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<UtilityFacility>());
            using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
            using NativeArray<UtilityFacility> facilities = query.ToComponentDataArray<UtilityFacility>(Allocator.Temp);
            Vector3 o = ray.origin, d = ray.direction;
            float ground = !float.IsInfinity(groundDistance) && groundDistance > 0f ? groundDistance : float.MaxValue;
            bool found = false;
            for (int i = 0; i < facilities.Length; i++)
            {
                UtilityFacility f = facilities[i];
                FacilityType type = UtilityCatalog.Facility(f.Type.ToString());
                if (!Handles(type)) continue;
                float half = math.max(2f, type.Size * 0.5f);
                float t = InspectMaths.RayBox(o.x, o.y, o.z, d.x, d.y, d.z, f.Position.x, f.Position.z, math.sin(f.Yaw), math.cos(f.Yaw),
                    half, half, f.Position.y, f.Position.y + math.min(PickHeight, UtilityView.FacilityHeight(type)));
                if (!InspectMaths.InFrontOfGround(t, ground) || t >= distance) continue;
                distance = t;
                target = new InspectTarget(entities[i]);
                found = true;
            }

            return found;
        }

        public bool Exists(EntityManager em, in InspectTarget target) =>
            em.Exists(target.Entity) && em.HasComponent<UtilityFacility>(target.Entity);

        public void Fill(EntityManager em, in InspectTarget target, InspectView view)
        {
            UtilityFacility facility = em.GetComponentData<UtilityFacility>(target.Entity);
            FacilityType type = UtilityCatalog.Facility(facility.Type.ToString());
            if (type == null) return;
            view.Title(IconKind.Utilities, type.ShownName);
            view.GoTo(facility.Position);

            UtilityStatus.Facilities.TryGetValue(target.Entity, out FacilityStatus status);
            if (PowerLinkCompanies.Builds(type))
            {
                DirectCurrentRows(em, target.Entity, type, view);
            }
            else if (type.Role != FacilityRole.Reservoir && type.Kind == UtilityKind.Power)
            {
                // TRANSLATORS: A row in a panel in the utility facility inspector, beside the power line icon. {0} is a number
                view.Row(IconKind.PowerLine, Translations.T("Now: {0}", DisplayUnits.Number(Math.Abs(status.Output) / 1_000_000.0, "0.0") + " MW"));
            }
            else if (type.Kind == UtilityKind.Water || UtilityCatalog.IsGravity(type.Kind))
            {
                // TRANSLATORS: A row in a panel in the utility facility inspector, beside the water icon. {0} is the small flow
                view.Row(IconKind.Water, Translations.T("Now: {0}", DisplayUnits.SmallFlow(Math.Abs(status.Output) / 1000.0, "0.0")));
            }

            if (status.Tripped)
            {
                view.Row(IconKind.Warning, Translations.T("Tripped: more passed through it than it can carry."), null, FactTone.Warning);
            }

            FloodRow(target.Entity, view);
            RiverRows(type, status, view);
            if (status.PumpsInCircle)
            {
                view.Row(IconKind.Warning, Translations.T("Pumps in a circle: its drains end at an outfall into the same pond, so it takes nothing out. Lead them to another outfall."), null, FactTone.Warning);
            }

            SinglePointRows(target.Entity, view);
            NeedsChecklist.Facility(em, target.Entity, facility, type, view);
            ConcessionRows(em, target.Entity, view);
            WindFarmInspector.PullDownRow(em, facility.Position, view);
        }

        /// <summary>A facility a flood stopped (issue #1815): the water still in it, or the days until it runs again.</summary>
        static void FloodRow(Entity facility, InspectView view)
        {
            if (!FloodDamageSession.Facilities.TryGetValue(facility, out Core.Utilities.FloodDamageRecord flood)) return;
            int days = (int)Math.Max(1, (flood.RepairUntilMs - UtilityStatus.SolvedAtMs + Core.Calendar.GameCalendar.MsPerDay - 1) / Core.Calendar.GameCalendar.MsPerDay);
            view.Row(IconKind.Warning, flood.Wet
                    ? Translations.T("Stopped: deep flood water stands in it.")
                    // TRANSLATORS: A row in a power station's or waterworks' panel. {0} is a number of days
                    : Translations.N(days, "Stopped by a flood: drying out, {0} day left.", "Stopped by a flood: drying out, {0} days left."),
                null, FactTone.Warning);
        }

        /// <summary>A power station stopped for want of a dam or a river, river works stopped on sea water, and what a river intake or small hydro plant shares its river with (issue #1813).</summary>
        static void RiverRows(FacilityType type, in FacilityStatus status, InspectView view)
        {
            if (status.WithoutDam)
            {
                view.Row(IconKind.Warning, Translations.T("Stopped: no dam stands near it, so it has no water to make electricity from."), null, FactTone.Warning);
            }

            if (status.WithoutRiver)
            {
                view.Row(IconKind.Warning, Translations.T("Stopped: no river runs by it, so no water falls to its turbines."), null, FactTone.Warning);
            }

            if (status.OnSeaWater)
            {
                view.Row(IconKind.Warning, Translations.T("Stopped: it stands on sea water, which it cannot make fit to drink."), null, FactTone.Warning);
            }

            if (status.RiverHeadM > 0f)
            {
                // TRANSLATORS: A row in a power station's panel. {0} is a height, such as "3.5 m": how far the water falls to its turbines
                view.Row(IconKind.Water, Translations.T("The river falls {0} to it", DisplayUnits.Height(status.RiverHeadM)));
            }

            if (status.RiverSharers > 1)
            {
                int others = status.RiverSharers - 1;
                view.Row(IconKind.Water, type.Kind == UtilityKind.Power
                        // TRANSLATORS: A row in a power station's panel. {0} is how many other small hydro plants use the same stretch of river
                        ? Translations.N(others, "Shares its river with {0} other plant", "Shares its river with {0} other plants")
                        // TRANSLATORS: A row in a water intake's panel. {0} is how many other water intakes draw on the same stretch of river
                        : Translations.N(others, "Shares its river with {0} other intake", "Shares its river with {0} other intakes"),
                    Translations.T("Together they may use only part of what the river carries here."));
            }
        }

        /// <summary>
        /// A facility under a project concession (M13 wave 3): who built and runs it, the years left and what a
        /// buy-back costs now. Pulling it down pays that first (<see cref="WindFarmInspector.PullDownRow"/>).
        /// </summary>
        static void ConcessionRows(EntityManager em, Entity facility, InspectView view)
        {
            if (!em.HasComponent<PersistentId>(facility) ||
                !ConcessionContracts.TryGetProject(em, em.GetComponentData<PersistentId>(facility).Value, out ConcessionContract c))
            {
                return;
            }

            long now = ConcessionContracts.Now(em) ?? 0;
            long left = UtilityConcessions.MonthsLeft(c, now);
            // TRANSLATORS: A text in the utility facility inspector. Short text: keep the translation short too
            string who = c.Bidder > 0 ? OpenSquare.UI.Economy.ConcessionsView.BidderShown(c.Bidder, c.Layer) : Translations.T("a concessionaire");
            // TRANSLATORS: "{0} year": A text in the utility facility inspector. {0} is the count | "{0} month": A text in the utility facility inspector. {0} is the count
            string years = left >= 12 ? Translations.N(left / 12, "{0} year", "{0} years") : Translations.N(left, "{0} month", "{0} months");
            // TRANSLATORS: A row in a panel in the utility facility inspector, beside the briefcase icon. {0} is the who; {1} is the years
            view.Row(IconKind.Briefcase, Translations.T("Run by {0}; {1} left", who, years),
                // TRANSLATORS: A row in a panel in the utility facility inspector, beside the briefcase icon. {0} is an amount of money
                Translations.T("The city pays {0} a month; the facility is the city's when the term ends.", DisplayUnits.Money(c.FeeCents / 100.0)));
            long price = UtilityConcessions.Compensation(c, now);
            Core.Economy.MunicipalBudget budget = Core.GameSession.IsScenarioEditor ? null : Core.Economy.EconomySession.Current?.Budget;
            bool canPay = budget == null || price <= 0 || budget.CanAfford(price);
            bool pending = SentWait.BuyBack.Pending;
            string reason = !canPay
                // TRANSLATORS: A text in the utility facility inspector. {0} is an amount of money
                ? Translations.T("Buying it back costs {0}: the city cannot afford it.", DisplayUnits.Money(price / 100.0))
                : !Core.Politics.GovernanceSession.LocalMay(Core.Politics.Permissions.UtilitiesOperator)
                    ? Translations.T("Your office does not let you buy a concession back.")
                    : pending ? Translations.T("Sent. Waiting for the session to confirm.") : null;
            // TRANSLATORS: A row in a panel in the utility facility inspector, beside the money icon. {0} is an amount of money
            VisualElement row = view.Row(IconKind.Money, price > 0 ? Translations.T("Buy it back: {0}", DisplayUnits.Money(price / 100.0)) : Translations.T("Buy it back: nothing"),
                reason ?? Translations.T("What the fees have not yet paid back, and the concessionaire's compensation."), !canPay ? FactTone.Warning : FactTone.Normal);
            UtilityLayer layer = c.Layer;
            ulong id = c.Facility;
            // TRANSLATORS: A button label in the utility facility inspector. Short text: keep the translation short too
            Button buy = Ui.Button("Buy back", () => SentWait.BuyBack.Send(new BuyBackConcessionCommand(layer, id)));
            buy.name = "inspect.buy-back"; // for scripted runs
            buy.tooltip = reason;
            buy.SetEnabled(reason == null);
            // Buying it back is a vote where the rules want one (#1792): how it would go.
            Tooltips.SetExtra(buy, () => VoteForecasts.Words(w => Core.Politics.ConcessionRequests.BuyBack(w.PlayerPartyId, Core.Politics.ConcessionRequests.Name(layer), price, null, id)));
            if (reason == null) buy.tooltip = Translations.T("What the fees have not yet paid back, and the concessionaire's compensation.");
            row.Add(buy);
        }

        /// <summary>Says how much hangs on this element alone (issue #738).</summary>
        internal static void SinglePointRows(Entity element, InspectView view)
        {
            foreach (DistrictSinglePoint p in UtilityStatus.SinglePoints)
            {
                if (p.Element != element) continue;
                view.Row(IconKind.Warning, p.Utility switch
                    {
                        // TRANSLATORS: A row in a panel in the utility facility inspector, beside the warning icon. {0} is the units
                        UtilityKind.Power => Translations.T("{0} homes and jobs lose electricity if this fails: there is no other way to them.", p.Point.Units),
                        // TRANSLATORS: A row in a panel in the utility facility inspector, beside the warning icon. {0} is the units
                        UtilityKind.Gas => Translations.T("{0} homes and jobs lose gas if this fails: there is no other way to them.", p.Point.Units),
                        // TRANSLATORS: A row in a panel in the utility facility inspector, beside the warning icon. {0} is the units
                        UtilityKind.Heating => Translations.T("{0} homes and jobs lose district heat if this fails: there is no other way to them.", p.Point.Units),
                        // TRANSLATORS: A row in a panel in the utility facility inspector, beside the warning icon. {0} is the units
                        UtilityKind.Fibre or UtilityKind.Copper or UtilityKind.Coax => Translations.T("{0} homes and jobs lose their telecom line if this fails: there is no other way to them.", p.Point.Units),
                        // TRANSLATORS: A row in a panel in the utility facility inspector, beside the warning icon. {0} is the units
                        _ => Translations.T("{0} homes and jobs lose water if this fails: there is no other way to them.", p.Point.Units),
                    },
                    null, FactTone.Warning);
            }
        }
    }
}
