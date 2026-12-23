using System;
using OpenSquare.Core;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Notifications;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Transport;
using OpenSquare.Simulation.Utilities;
using Unity.Entities;

namespace OpenSquare.Commands
{
    /// <summary>
    /// The contract of a line a played concessionaire runs (issue #1412,
    /// docs/TRANSIT.md "A concession's contract"): the timetable and the
    /// vehicles the town handed it over with. Its player may move the
    /// headways and take vehicles off within the operator's margin
    /// (<see cref="TransitOperator.ServiceMarginBp"/>), never past it; the
    /// hours, the route and the fares are the town's. While nobody plays the
    /// company the town runs the line as before, and what it sets is the
    /// contract the next player finds.
    /// </summary>
    public static class LineContracts
    {
        /// <summary>
        /// The company whose player runs line <paramref name="number"/> under a contract, or null: another kind of operator,
        /// nobody playing it, the scenario editor, or a line of the region's while the region is played (then the region runs it).
        /// </summary>
        public static OrganisationDefinition PlayedBy(EntityManager em, int number)
        {
            GovernanceState state = GovernanceSession.Current;
            if (state == null || GameSession.IsScenarioEditor) return null;
            Entity e = TransportEditor.FindLine(em, number);
            if (e == Entity.Null) return null;
            TransitOperator op = TransitRules.Current.Operator(em.GetComponentData<BusLine>(e).OperatorId);
            if (op == null || op.Kind != OperatorKind.Concession) return null;
            OrganisationDefinition org = CompanyRoutes.OfOperator(state.Definition, op.Id);
            if (org == null || org.Kind == OrganisationKind.PublicCompany || !state.PlayedPermissionsOf(org.Id).Contains(Permissions.TransportLines)) return null;
            return RegionalNetworks.Played && RegionalNetworks.LineIsRegional(em, number) ? null : org;
        }

        /// <summary>The contract line <paramref name="number"/> runs under now: what was agreed, else the line as it stands; null when there is no such line.</summary>
        public static LineTerms TermsOf(EntityManager em, int number)
        {
            Entity e = TransportEditor.FindLine(em, number);
            if (e == Entity.Null) return null;
            BusLine line = em.GetComponentData<BusLine>(e);
            return CompanyTerms.Current.Line(number, line.OperatorId)
                   ?? new LineTerms { OperatorId = line.OperatorId, Timetable = TransportEditor.TimetableOf(em, e, line), Buses = line.Buses };
        }

        /// <summary>The timetable of a line given peak and off-peak minutes (null leaves one as it is), as <see cref="TransportEditor.SetLineService"/> sets them.</summary>
        public static Timetable With(BusLine line, int? peakMinutes, int? offPeakMinutes)
        {
            line.PeakMinutes = (ushort)Math.Max(0, Math.Min(240, peakMinutes ?? line.PeakMinutes));
            line.OffPeakMinutes = (ushort)Math.Max(0, Math.Min(240, offPeakMinutes ?? line.OffPeakMinutes));
            return line.MakeTimetable();
        }

        /// <summary>Why the contract of line <paramref name="number"/> does not let its played company run <paramref name="asked"/>, or null; for the interface to say before sending too.</summary>
        public static string TimetableRefusal(EntityManager em, int number, Timetable asked)
        {
            if (PlayedBy(em, number) == null) return null;
            LineTerms terms = TermsOf(em, number);
            return terms.Allows(asked, TransitRules.Current.Operator(terms.OperatorId).ServiceMarginBp)
                ? null
                : Translations.Mark("The town's contract does not allow that timetable: keep its hours, and headways near its own.");
        }

        /// <summary>
        /// Makes a change of service (<paramref name="apply"/>, which returns why not, or null) to line <paramref name="number"/>:
        /// refused when a played concessionaire's contract does not allow the timetable or the vehicles asked for (null: that is
        /// not changed). A change while nobody plays the company is the town's, and becomes the contract.
        /// </summary>
        public static string Change(EntityManager em, int number, Func<BusLine, Timetable> timetable, int? buses, Func<string> apply)
        {
            if (PlayedBy(em, number) == null)
            {
                string reason = apply();
                if (reason == null) CompanyTerms.Current.ForgetLine(number);
                return reason;
            }

            BusLine line = em.GetComponentData<BusLine>(TransportEditor.FindLine(em, number));
            LineTerms terms = TermsOf(em, number);
            int margin = TransitRules.Current.Operator(line.OperatorId).ServiceMarginBp;
            string outside = timetable == null ? null : TimetableRefusal(em, number, timetable(line));
            if (outside != null) return outside;
            if (buses.HasValue && buses.Value < line.Buses && buses.Value < LineTerms.FewestBuses(terms.Buses, margin))
            {
                return Translations.Mark("The town's contract asks for more vehicles on this line.");
            }

            string refused = apply();
            // The first change of the company's own: what the line ran until now is what it is held to.
            if (refused == null) CompanyTerms.Current.SetLine(number, terms.OperatorId, terms.Timetable, terms.Buses);
            return refused;
        }

        /// <summary>The town's new terms for a line: the line runs them from now on, and the company is told.</summary>
        internal static string Set(EntityManager em, int number, Timetable timetable, int buses)
        {
            Entity e = TransportEditor.FindLine(em, number);
            if (e == Entity.Null) return Translations.Mark("There is no such line.");
            BusLine line = em.GetComponentData<BusLine>(e);
            if (TransitRules.Current.Operator(line.OperatorId)?.Kind != OperatorKind.Concession)
            {
                return Translations.Mark("Only a line under a concession has a contract.");
            }

            string reason = TransportEditor.StateLineReason(em, number) ?? TransportEditor.TimetableProblem(timetable);
            if (reason != null) return reason;
            LineTerms before = TermsOf(em, number);
            if (buses > 0 && buses != line.Buses && (reason = TransportEditor.SetLineBuses(em, number, buses)) != null) return reason;
            if (timetable != null && (reason = TransportEditor.SetLineTimetable(em, number, timetable)) != null) return reason;
            OrganisationDefinition company = PlayedBy(em, number);
            if (company == null)
            {
                CompanyTerms.Current.ForgetLine(number);
                return null;
            }

            // What the town left alone stays as the contract had it, not as the company runs it.
            CompanyTerms.Current.SetLine(number, line.OperatorId, timetable ?? before.Timetable, buses > 0 ? buses : before.Buses);
            NotificationFeed.Post(ConcessionContracts.Now(em) ?? 0, NotificationArea.Transport, Importance.Notable,
                // TRANSLATORS: A notice to a transport company. {0} is a line's number; {1} is the company's name (a proper name)
                new LocalText("The town changed the contract for line {0}, run by {1}.", number, company.Name), source: "companies");
            return null;
        }
    }

    /// <summary>
    /// The town's contract for a line a concessionaire runs (issue #1412): its
    /// timetable, and the vehicles on it (0: as they are). The line runs it at
    /// once, and the company's player may then move it within the margin
    /// (<see cref="LineContracts"/>). It names no owner, so it is the town's
    /// to give while the company is played.
    /// </summary>
    public sealed class SetLineContractCommand : ISimCommand, IRegionalNetworkCommand, IValidatedCommand
    {
        public const int MaxBuses = 1_000;

        public bool OnRegionalNetwork(EntityManager em) => RegionalNetworks.LineIsRegional(em, Number);

        public readonly int Number;

        /// <summary>The contract's timetable; null keeps the contract's, and the one the line runs.</summary>
        public readonly Timetable Timetable;

        /// <summary>The contract's vehicles; 0 keeps the contract's, and those on the line.</summary>
        public readonly int Buses;

        /// <summary>Why nothing changed (English, marked for translation), or null.</summary>
        public string Reason { get; private set; }

        public SetLineContractCommand(int number, Timetable timetable, int buses = 0)
        {
            Number = number;
            Timetable = timetable?.Clone();
            Buses = buses;
        }

        public string Validate() => CommandLimits.First(Buses >= 0 && Buses <= MaxBuses ? null : "Buses is out of range");

        public void Apply(EntityManager entityManager, ulong tick) => Reason = LineContracts.Set(entityManager, Number, Timetable, Buses);
    }
}
