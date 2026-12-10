using System.Collections.Generic;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Transit;

namespace OpenSquare.Simulation.Transport
{
    // The state's ledger for the lines it runs at the town's request (issue #893): the trains the national operator
    // buys, what running them costs (per km and hour as the trains run, their repairs, and each month their
    // maintenance and insurance) and the fares it keeps, by line and calendar month, in the politics world's
    // StateLedger. The town's budget sees none of it. Nothing is booked without a politics world.
    public sealed partial class TransportSystem
    {
        readonly List<(int line, long runningCents, long faresCents)> m_StateMoney = new List<(int, long, long)>();

        static StateLedger Ledger => PoliticsSession.Current?.StateLedger;

        static bool National(string operatorId) => operatorId != null && StateLinePlan.IsNational(operatorId);

        /// <summary>The state lines' running costs and fares as the trains earn and spend them (each step, with the town's).</summary>
        void BookStateMoney()
        {
            m_StateMoney.Clear();
            Buses.TakeStateMoney(m_StateMoney);
            StateLedger ledger = Ledger;
            if (ledger == null || m_StateMoney.Count == 0) return;
            int month = (int)GameCalendar.MonthNumber(TodayMs());
            foreach ((int line, long running, long fares) in m_StateMoney)
            {
                ledger.Book(line, month, runningCents: running, faresCents: fares);
            }
        }

        /// <summary>The highest fleet number before the lines are given their vehicles, to find the trains bought since.</summary>
        int NewestFleetNumber()
        {
            int newest = 0;
            foreach (FleetVehicle v in Fleet.Vehicles)
            {
                if (v.Id > newest) newest = v.Id;
            }

            return newest;
        }

        /// <summary>The trains the national operator bought since <paramref name="newestBefore"/>, booked to their lines at their price.</summary>
        void BookStateTrains(int newestBefore)
        {
            StateLedger ledger = Ledger;
            if (ledger == null) return;
            int month = (int)GameCalendar.MonthNumber(TodayMs());
            foreach (FleetVehicle v in Fleet.Vehicles)
            {
                if (v.Id <= newestBefore || !National(v.OperatorId)) continue;
                long price = v.PriceCents > 0 ? v.PriceCents : TransitVehicleCatalog.Type(v.TypeId)?.PurchaseCents ?? 0;
                ledger.Book(v.Line, month, trainsCents: price);
            }
        }

        /// <summary>
        /// Once a calendar day: a state train's repair, and once a month the national operator's trains' maintenance
        /// and insurance (a twelfth of the year's), each booked to the train's line.
        /// </summary>
        void BookStateFleet(long day, long calendarMs, List<FleetEvent> events)
        {
            StateLedger ledger = Ledger;
            if (ledger == null) return;
            int month = (int)GameCalendar.MonthNumber(calendarMs);
            foreach (FleetEvent e in events)
            {
                if (e.Kind == FleetEventKind.BrokeDown && e.Cents > 0 && National(e.OperatorId)) ledger.Book(e.Line, month, runningCents: e.Cents);
            }

            if (ledger.FixedBookedMonth >= month) return;
            foreach (FleetVehicle v in Fleet.Vehicles)
            {
                if (National(v.OperatorId)) ledger.Book(v.Line, month, runningCents: FleetEconomics.YearlyFixedCents(v, day) / 12);
            }

            ledger.FixedBookedMonth = month;
        }
    }
}
