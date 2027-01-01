using OpenSquare.Commands;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Services;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Zoning;
using OpenSquare.Presentation.Tools;
using OpenSquare.Simulation.Services;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// Inspects a public service building (issue #278, docs/design/SERVICES.md):
    /// its service and category, open or closed with a button to change it,
    /// its staff, how many it can serve and how many it took at the month's
    /// assignment, its upkeep and reach, what it does for the homes it
    /// serves, and a button to pull it down. Acts through commands.
    /// </summary>
    public sealed class ServiceBuildingInspector : IInspector
    {
        public static readonly ServiceBuildingInspector Instance = new ServiceBuildingInspector();

        public bool TryPick(EntityManager em, Ray ray, float groundDistance, out InspectTarget target, out float distance)
        {
            target = default;
            distance = float.MaxValue;
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<ServiceBuilding>());
            using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
            using NativeArray<ServiceBuilding> buildings = query.ToComponentDataArray<ServiceBuilding>(Allocator.Temp);
            Vector3 o = ray.origin, d = ray.direction;
            Vector3 groundPoint = ray.GetPoint(groundDistance);
            bool found = false;
            for (int i = 0; i < buildings.Length; i++)
            {
                ServiceBuilding b = buildings[i];
                float3 size = ServiceTool.SizeOf(AssetCatalog.Current?.Find(b.AssetKey));
                Rect2 f = ServiceTool.Footprint(size, b.Position, b.Yaw);
                float y0 = ServiceTool.BaseHeight(size, b.Position, b.Yaw);
                float t = InspectMaths.RayBox(o.x, o.y, o.z, d.x, d.y, d.z, f.Centre.x, f.Centre.y, f.Forward.x, f.Forward.y,
                    f.HalfSize.x, f.HalfSize.y, y0, y0 + size.y);
                if (t == InspectMaths.Miss && f.Contains(new float2(groundPoint.x, groundPoint.z))) t = groundDistance;
                if (!InspectMaths.InFrontOfGround(t, groundDistance) || t >= distance) continue;
                distance = t;
                target = new InspectTarget(entities[i], b.Id);
                found = true;
            }

            return found;
        }

        public bool Exists(EntityManager em, in InspectTarget target) =>
            em.Exists(target.Entity) && em.HasComponent<ServiceBuilding>(target.Entity);

        public void Fill(EntityManager em, in InspectTarget target, InspectView view)
        {
            ServiceBuilding b = em.GetComponentData<ServiceBuilding>(target.Entity);
            ServiceRegistry registry = ServiceRegistry.Current;
            ServiceType type = registry.Find(b.TypeKey);
            CatalogAsset asset = AssetCatalog.Current?.Find(b.AssetKey);
            string name = type != null ? Translations.T(type.Name) : asset != null ? Translations.T(asset.Definition.Name) : Translations.T("Public service building");
            ServiceCategory category = type != null ? registry.FindCategory(type.CategoryId) : null;
            view.Title(IconKind.Hospital, name, category != null ? Translations.T(category.Name) : null);
            int id = b.Id;

            // Open or closed, and the button to change it.
            Fact status = ServiceFacts.Status(b.Open, b.StaffingBp);
            VisualElement statusRow = view.Row(b.Open ? IconKind.CheckCircle : IconKind.Ban, status);
            bool open = b.Open;
            statusRow.Add(open
                // TRANSLATORS: A button label in the service building inspector. Short text: keep the translation short too
                ? Ui.Button("Close", () => CommandQueue.Enqueue(new SetServiceBuildingOpenCommand(id, false)))
                // TRANSLATORS: A button label in the service building inspector. Short text: keep the translation short too
                : Ui.Button("Open", () => CommandQueue.Enqueue(new SetServiceBuildingOpenCommand(id, true))));

            if (type == null)
            {
                view.Note(Translations.T("Its service is not declared by the loaded packages: it serves nobody until its package is back."));
            }
            else
            {
                ServiceType grown = ServiceGrowth.Of(type, b.Wings);
                int room = ServicePlacement.EffectiveCapacity(grown, b.StaffingBp);
                if (type.Warning == null || type.Capacity > 0)   // warning facilities (#357) serve no homes
                    view.Row(IconKind.Residents, Translations.T(ServiceFacts.ClientsLine(type.Demand),
                            type.Demand == ServiceDemand.Waste ? DisplayUnits.Mass(b.Load, "#,0") : DisplayUnits.Number(b.Load),
                            type.Demand == ServiceDemand.Waste ? DisplayUnits.Mass(room, "#,0") : DisplayUnits.Number(room)),
                        // TRANSLATORS: A row in a panel in the service building inspector, beside the residents icon. {0} is a number
                        Translations.T("Clients taken at the start of the month; the room is its capacity, {0}, times its staff at work.", DisplayUnits.Number(grown.Capacity)),
                        ServiceFacts.ClientsTone(b.Load, room, b.Open));
                if (type.Demand == ServiceDemand.Students && b.Open)
                {
                    // Higher education (#293): the room the city's students leave goes to students from outside.
                    int applicants = HigherEducation.OutsideApplicants(HigherEducation.NeighboursPopulation(Core.People.CityMarkets.Neighbours));
                    int outside = HigherEducation.OutsideStudentsAt(ServiceBuildings.Coverage(em), applicants, id);
                    // TRANSLATORS: A row in a panel in the service building inspector, beside the residents icon. {0} is a number
                    view.Row(IconKind.Residents, Translations.T("{0} students from neighbouring towns and beyond", DisplayUnits.Number(outside)),
                        Translations.T("The room the city's own students leave is taken by students from outside, who come in each day."));
                }

                if (type.Demand == ServiceDemand.Cases || type.Demand == ServiceDemand.Inmates)
                {
                    // Courts and prisons (#286): city-wide, the justice system's state.
                    JusticeLedger justice = JusticeStore.Of(em);
                    // TRANSLATORS: A row in a panel in the service building inspector, beside the clock icon. {0} is a number; {1} is a number
                    view.Row(IconKind.Clock, Translations.T("{0} cases waiting, {1} months of hearings", DisplayUnits.Number(justice.Backlog), DisplayUnits.Number(justice.BacklogMonthsTenths / 10.0, "0.0")),
                        // TRANSLATORS: The note under the row of cases waiting, in the panel of a courthouse or a prison
                        Translations.T("Cases wait to be heard by the city's courts. Arrests are heard at once: elsewhere, when the courts here have no room."));
                    // TRANSLATORS: A row in a panel in the service building inspector, beside the residents icon. {0} is the occupancy percent
                    view.Row(IconKind.Residents, Translations.T("Prisons {0}% full", justice.OccupancyPercent),
                        Translations.T("Prison sentences fill the prisons' places; when they are full, sentences are suspended."));
                    // TRANSLATORS: A row in a panel in the service building inspector, beside the check icon. {0} is the deterrence
                    view.Row(IconKind.Check, Translations.T("Deterrence: {0} of 100", justice.Deterrence),
                        Translations.T("A long backlog, overcrowded prisons and suspended sentences make crime pay; deterrence keeps it down."));
                }

                if (ServiceGrowth.CanGrow(type)) FillGrowth(em, b, type, ServiceGrowth.IsFull(b.Load, room), view);

                if (type.Beds > 0)
                {
                    FillHealth(em, id, view);
                }

                if (type.Waste != null)
                {
                    // Waste facilities (#284): a landfill's fill; the others' intake, by what they do.
                    WasteFacilities waste = WasteFacilitySystem.Of(em.World);
                    if (waste != null && type.Waste.Kind == WasteFacilityKind.Landfill)
                    {
                        long held = waste.Filled(id) / 1_000_000;
                        int percent = type.Capacity > 0 ? (int)System.Math.Min(100, held * 100 / type.Capacity) : 100;
                        // TRANSLATORS: A row in a panel in the service building inspector, beside the check icon. {0} is the percent
                        view.Row(IconKind.Check, Translations.T("{0}% full", percent),
                            Translations.T("A landfill fills up for good with the waste no recycling, composting or incineration takes; a full one takes no more."));
                    }
                    else if (waste != null)
                    {
                        // TRANSLATORS: A row in a panel in the service building inspector, beside the check icon. {0} is a mass
                        view.Row(IconKind.Check, Translations.T("{0} taken today", DisplayUnits.Mass(waste.Today(id) / 1_000_000.0)),
                            Translations.T("It takes its share of every refuse truck's load up to its tonnes a day, times its staff at work."));
                    }
                }

                if (type.CategoryId == PostalRules.Category)
                {
                    // The post (#296): a sorting centre's share of the mail; an office's rounds and reliability.
                    PostalLedger post = PostalStore.Of(em);
                    if (type.Demand == ServiceDemand.Mail)
                    {
                        // TRANSLATORS: A row in a panel in the service building inspector, beside the check icon. {0} is the sorted share bp
                        view.Row(IconKind.Check, Translations.T("{0}% of the city's mail sorted in the city", post.SortedShareBp / 100),
                            Translations.T("Mail the city's sorting centres have no room for is sorted out of town, and often arrives a day late."));
                    }
                    else
                    {
                        int rounds = 0;
                        foreach (PostRound r in post.Rounds)
                        {
                            if (r.Office == id) rounds++;
                        }

                        // TRANSLATORS: A row in a panel in the service building inspector, beside the clock icon. {0} is the rounds; {1} is a number; {2} is a number
                        view.Row(IconKind.Clock, Translations.T("{0} delivery rounds a day; {1} of {2} items delivered this month", rounds,
                                DisplayUnits.Number(post.DeliveredThisMonth(id)), DisplayUnits.Number(post.DueThisMonth(id))),
                            Translations.T("A van takes out the people of several rounds, parks while they walk them, and comes back. Rounds are planned at the start of each month."));
                        // TRANSLATORS: A row in a panel in the service building inspector, beside the check icon. {0} is the reliability bp
                        view.Row(IconKind.Check, Translations.T("Delivered on the day last month: {0}%", post.ReliabilityBp(id) / 100),
                            Translations.T("Mail delivered on the day, of all that was due; mail sorted out of town is often late. It decides how much the post adds to the homes' quality of life."));
                    }
                }

                int shelterPlaces = Core.People.EvacuationLedger.ShelterPlaces(type);
                if (shelterPlaces > 0)
                {
                    // Emergency shelters (#358): a shelter's own places, or a school's or sports hall's opened as one.
                    Core.People.EvacuationLedger evacuation = Simulation.People.EvacuationSystem.Of(em.World);
                    int sheltered = evacuation?.PeopleIn(id) ?? 0;
                    // TRANSLATORS: A row in a panel in the service building inspector, beside the residents icon. {0} is a number; {1} is a number
                    view.Row(IconKind.Residents, Translations.T("Shelter: {0} of {1} places taken by evacuees", DisplayUnits.Number(sheltered), DisplayUnits.Number(shelterPlaces)),
                        Translations.T("When an area is evacuated, its households go to the nearest open shelter with room outside the danger; those it has no room for go to family or out of town."));
                }

                if (type.Warning != null)
                {
                    // TRANSLATORS: A text in the service building inspector, beside the bell icon. Short text: keep the translation short too
                    // Warning systems (#357): what it detects and the lead it gives, its sirens, a centre's alerts.
                    view.Section(IconKind.Bell, Translations.T("Warnings"));
                    bool working = b.Open && b.StaffingBp >= WarningNetwork.WorkingStaffingBp;
                    if (!working)
                        view.Row(IconKind.Warning, Translations.T("Out of order: closed or staffed below half, it warns of nothing"),
                            Translations.T("A warning facility needs at least half its staff at work to watch its sensors and keep its sirens ready."));
                    foreach (string line in Core.Disasters.WarningReadout.FacilityLines(type.Warning))
                    {
                        view.Row(IconKind.Megaphone, line, Translations.T("Without the city's own sensors only the national services' notice comes, if any; a working sensor of the kind in range warns earlier, up to as soon as the disaster can be foreseen."));
                    }
                }

                // TRANSLATORS: A row in a panel in the service building inspector, beside the jobs icon. {0} is a number; {1} is a number
                view.Row(IconKind.Jobs, Translations.T("{0} of {1} staff at work", DisplayUnits.Number(b.Staffed), DisplayUnits.Number(grown.Staff)),
                    Translations.T("The services budget pays its staff; a cut budget leaves posts empty, and the building serves fewer."));
                // What the budget books for it: the town's share of its wages and other costs (#1868).
                Core.Economy.EconomyWorld economy = Core.Economy.EconomySession.Current;
                long monthly = ServiceUpkeep.CityMonthlyCents(registry, new ServicePoint { Id = b.Id, TypeKey = b.TypeKey, Open = b.Open, Wings = b.Wings },
                    ServiceLevelStore.Of(em), economy == null ? (System.Func<int, long>)null : economy.PublicStaff.MonthlyWagesCents);
                // TRANSLATORS: A row in a panel in the service building inspector, beside the expense icon. {0} is an amount of money
                view.Row(IconKind.Expense, Translations.T("{0} a month to run", DisplayUnits.Money(monthly / 100.0)),
                    Translations.T("Booked to the services department each month while it is open."));
                // TRANSLATORS: A row in a panel in the service building inspector, beside the ruler icon. {0} is a length
                view.Row(IconKind.Ruler, Translations.T("Serves homes within {0}", DisplayUnits.Length(type.RangeMetres)),
                    // TRANSLATORS: A row in a panel in the service building inspector, beside the ruler icon. {0} is a length
                    Translations.T("Full strength up to {0}, fading to half at the edge.", DisplayUnits.Length(ServicePlacement.FullStrengthRadius(type))));

                if (type.Effects.Count > 0)
                {
                    view.Section(IconKind.Home, Translations.T("For the homes it serves"));
                    foreach (ServiceEffect e in type.Effects)
                    {
                        // TRANSLATORS: A row in a panel in the service building inspector, beside the check icon. {0} is the t; {1} is the points
                        view.Row(IconKind.Check, Translations.T("{0}: {1} points", Translations.T(ServiceFacts.EffectName(e.Key)), e.Points));
                    }
                }

                if (type.Events.Count > 0) FillEvents(em, b, type, view);
            }

            // What it is to visitors (issue #752): its type's attraction, else its asset's as a landmark.
            AttractionSpec sight = type?.Attraction ?? AssetAttraction.Of(asset?.Definition);
            if (sight != null) FillVisitors(em, id, sight, view);

            NeedsChecklist.Fill(new Unity.Mathematics.float3(b.Position.x, 0f, b.Position.y), 40f, view);
            VisualElement remove = view.Row(IconKind.Bulldoze, Translations.T("Pull it down"));
            // TRANSLATORS: A button label in the service building inspector. Short text: keep the translation short too
            remove.Add(Ui.Button("Pull down", () => CommandQueue.Enqueue(new RemoveServiceBuildingCommand(id))));
        }

        /// <summary>Extensions (issue #740): how many it has, the button to add one with its price, and why not where it cannot.</summary>
        static void FillGrowth(EntityManager em, in ServiceBuilding b, ServiceType type, bool full, InspectView view)
        {
            int id = b.Id;
            string refusal = ServiceGrowth.Refusal(type, b.Wings) ?? ServiceExtensionSite.Refusal(em, b);
            long price = ServiceOwnership.CityCost(type.CategoryId, ServiceGrowth.CostCents(type));
            Core.Economy.MunicipalBudget budget = Core.GameSession.IsScenarioEditor ? null : Core.Economy.EconomySession.Current?.Budget;
            if (refusal == null && budget != null && price > 0 && !budget.CanAfford(price)) refusal = Translations.Mark("The city cannot afford it.");
            // TRANSLATORS: Row of a service building's card. {0} is the number of extensions built on it, {1} the most it takes.
            string title = Translations.T("{0} of {1} extensions", b.Wings, ServiceGrowth.MaxWings);
            string explain = full && refusal == null
                ? Translations.T("It is full: extending it adds half its room again, for less than a new building costs.")
                : Translations.T("An extension adds half of the building's own room, staff and running cost, for less than a new building costs.");
            VisualElement row = view.Row(IconKind.Plus, title, refusal != null ? Translations.T(refusal) : explain, full ? FactTone.Warning : FactTone.Normal);
            // TRANSLATORS: Button on a service building's card: builds an extension onto the building (a school, a clinic). A verb.
            Button expand = Ui.Button("Extend", () => CommandQueue.Enqueue(new ExpandServiceBuildingCommand(id)));
            expand.name = "inspect.extend"; // for scripted runs
            // TRANSLATORS: Tooltip of the Extend button of a service building. {0} is the price of the extension, with its currency.
            expand.tooltip = refusal != null ? Translations.T(refusal) : Translations.T("Extend it: {0}", DisplayUnits.Money(price / 100.0));
            expand.SetEnabled(refusal == null);
            row.Add(expand);
            // TRANSLATORS: Button on a service building's card: takes its last extension away and gives half its price back. A verb.
            Button shrink = Ui.Button("Take one away", () => CommandQueue.Enqueue(new RemoveServiceWingCommand(id)));
            shrink.name = "inspect.take-one-away"; // for scripted runs
            string noWing = ServiceGrowth.RemovalRefusal(type, b.Wings);
            // TRANSLATORS: Tooltip of the button that takes an extension off a service building. {0} is the money given back, with its currency.
            shrink.tooltip = noWing != null ? Translations.T(noWing) : Translations.T("Take the last extension away: {0} back", DisplayUnits.Money(ServiceOwnership.CityCost(type.CategoryId, ServiceGrowth.RefundCents(type)) / 100.0));
            shrink.SetEnabled(noWing == null);
            row.Add(shrink);
        }

        /// <summary>A hospital's beds, the calls waiting and the month's numbers of the health service (issue #742).</summary>
        static void FillHealth(EntityManager em, int id, InspectView view)
        {
            HealthCare care = HealthSystem.CareOf(em.World);
            if (care == null) return;
            // TRANSLATORS: Heading of the section of a hospital's card about the city's health service: beds, calls, ambulances.
            view.Section(IconKind.Hospital, Translations.T("Health service"));
            HealthFacts.BedFigures beds = HealthFacts.BedsOf(care, id);
            view.Row(IconKind.Hospital, Translations.T(HealthFacts.BedsLine(beds), DisplayUnits.Number(beds.Occupied), DisplayUnits.Number(beds.Beds)),
                Translations.T("Beds are its type's times its staff at work. Everyone else in its catchment takes some, and so do the emergencies it admits and any outbreak; when none are free, patients wait on trolleys in the corridor."),
                HealthFacts.BedsTone(beds));
            if (beds.Corridor > 0)
                // TRANSLATORS: Row of a hospital's card. {0} is a number of patients waiting on trolleys in a corridor for want of a bed.
                view.Row(IconKind.Warning, Translations.T("{0} patients in the corridor", DisplayUnits.Number(beds.Corridor)),
                    Translations.T("No bed was free when they were admitted; they are cared for worse until one is."), FactTone.Bad);
            HealthFacts.CallFigures calls = HealthFacts.CallsOf(care);
            // TRANSLATORS: Row of a hospital's card. {0} is the number of emergency calls waiting for an ambulance, {1} the number of ambulances out on a call.
            view.Row(IconKind.Clock, Translations.T("{0} calls waiting, {1} ambulances out", DisplayUnits.Number(calls.Waiting), DisplayUnits.Number(calls.OnCall)),
                Translations.T("Calls are for the whole city: every hospital's ambulances answer them, the nearest free one first."));
            HealthStats month = HealthFacts.Figures(care);
            int onTime = HealthFacts.OnTimePercent(month);
            if (month != null && month.Emergencies > 0)
                // TRANSLATORS: Row of a hospital's card. {0} is the number of emergencies in the month, {1} the number of people who died of them.
                view.Row(IconKind.Check, Translations.T("{0} emergencies a month, {1} deaths", DisplayUnits.Number(month.Emergencies), DisplayUnits.Number(month.Deaths)),
                    Translations.T("This month's, or last month's while this one has none yet."));
            if (onTime >= 0)
                // TRANSLATORS: Row of a hospital's card. {0} is a percentage of emergencies the ambulances reached in time, {1} the average minutes they took.
                view.Row(IconKind.Check, Translations.T("{0}% reached in time, {1} min on average", onTime, DisplayUnits.Number(month.MeanResponseSeconds / 60.0, "0.0")),
                    Translations.T("Of the emergencies the city's own ambulances answered."));
        }

        /// <summary>An attraction's hours and ticket, and the visitors it has had (issue #752).</summary>
        static void FillVisitors(EntityManager em, int id, AttractionSpec sight, InspectView view)
        {
            // TRANSLATORS: A text in the service building inspector, beside the ticket icon. Short text: keep the translation short too
            view.Section(IconKind.Ticket, Translations.T("Visitors"));
            // TRANSLATORS: A row in a panel in the service building inspector, beside the clock icon. {0} is the to string
            view.Row(IconKind.Clock, Translations.T("Open {0}", sight.Hours.ToString()));
            // TRANSLATORS: A row in a panel in the service building inspector, beside the ticket icon. {0} is an amount of money
            if (sight.TicketCents > 0) view.Row(IconKind.Ticket, Translations.T("Ticket {0}", DisplayUnits.Money(sight.TicketCents / 100.0)));
            Core.People.AttractionTotals totals = Simulation.People.TourismSystem.Log(em).Of(id);
            // TRANSLATORS: A row in a panel in the service building inspector, beside the residents icon. {0} is a number; {1} is an amount of money
            view.Row(IconKind.Residents, Translations.T("{0} visitors so far, {1} in tickets", DisplayUnits.Number(totals.Visitors), DisplayUnits.Money(totals.TicketCents / 100.0)));
        }

        /// <summary>A sports venue's events (issue #295): the next of each kind, the last one held and the totals.</summary>
        static void FillEvents(EntityManager em, in ServiceBuilding b, ServiceType type, InspectView view)
        {
            // TRANSLATORS: A text in the service building inspector, beside the trophy icon. Short text: keep the translation short too
            view.Section(IconKind.Trophy, Translations.T("Events"));
            int today = 0;
            using (EntityQuery q = em.CreateEntityQuery(typeof(Core.SimClock)))
            {
                if (q.TryGetSingleton(out Core.SimClock clock)) today = (int)clock.DayNumber;
            }

            foreach (SportsEventSpec spec in type.Events)
            {
                int next = b.Open ? SportsEvents.NextDay(spec, b.Id, b.BuiltDay, today) : -1;
                long at = (long)next * Core.Calendar.GameCalendar.MsPerDay + spec.StartMinute * (long)Core.Calendar.GameCalendar.MsPerMinute;
                view.Row(IconKind.Calendar, next < 0
                        // TRANSLATORS: A row in a panel in the service building inspector, beside the calendar icon. {0} is the t
                        ? Translations.T("{0}: none coming", Translations.T(spec.Name))
                        // TRANSLATORS: A row in a panel in the service building inspector, beside the calendar icon. {0} is the t; {1} is the day; {2} is a time
                        : Translations.T("{0}: next on {1} at {2}", Translations.T(spec.Name), GameDates.Day(at), GameDates.Time(at)),
                    // TRANSLATORS: A row in a panel in the service building inspector, beside the calendar icon. {0} is a number; {1} is an amount of money; {2} is an amount of money
                    Translations.T("Up to {0} spectators; tickets {1}, each event costs the city {2}.",
                        DisplayUnits.Number(spec.Seats), DisplayUnits.Money(spec.TicketCents / 100.0), DisplayUnits.Money(spec.CostCents / 100.0)));
            }

            SportsEventLog log = SportsEventSystem.Log(em);
            if (log.TryLast(b.Id, out SportsEventRecord last))
            {
                // TRANSLATORS: A row in a panel in the service building inspector, beside the residents icon. {0} is the t; {1} is the day; {2} is a number; {3} is a number
                view.Row(IconKind.Residents, Translations.T("Last: {0} on {1}, {2} came ({3} from outside)", Translations.T(last.Name),
                        GameDates.Day((long)last.Day * Core.Calendar.GameCalendar.MsPerDay), DisplayUnits.Number(last.Attendance), DisplayUnits.Number(last.Visitors)),
                    Translations.T("People of the city travel to it before the start and home after the end, by car, bike, on foot or by public transport."));
            }

            SportsVenueTotals totals = log.Of(b.Id);
            if (totals.Events > 0)
            {
                // TRANSLATORS: A row in a panel in the service building inspector, beside the money icon. {0} is a number; {1} is a number; {2} is an amount of money; {3} is an amount of money
                view.Row(IconKind.Money, Translations.T("{0} events, {1} spectators; tickets {2}, costs {3}", DisplayUnits.Number(totals.Events),
                    DisplayUnits.Number(totals.Attendance), DisplayUnits.Money(totals.TicketCents / 100.0), DisplayUnits.Money(totals.CostCents / 100.0)));
            }
        }
    }
}
