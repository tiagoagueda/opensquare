using OpenSquare.Core.Calendar;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    // The state's ledger for the lines it runs at the town's request (issue #893), on the state tab under the
    // national transport programme: this year's trains, running and fares, then each line's this month. Pictures
    // and figures; what they are on mouse-over.
    public sealed partial class PoliticsHud
    {
        void StateLedgerRows(VisualElement into, PoliticsWorld w)
        {
            StateLedger ledger = w.StateLedger;
            if (ledger == null || ledger.IsEmpty) return;
            long ms = w.Day * GameCalendar.MsPerDay;
            int year = GameCalendar.YearOf(ms);
            int month = (int)GameCalendar.MonthNumber(ms);

            StateLedger.Entry y = ledger.Year(year);
            var total = Ui.Box("os-row");
            total.Add(LedgerStat(IconKind.Train, y.TrainsCents, Translations.T("Trains the national operator bought for the state's lines this year")));
            total.Add(LedgerStat(IconKind.Expense, y.RunningCents, Translations.T("Running the state's lines this year: energy, crews, maintenance, repairs and insurance")));
            total.Add(LedgerStat(IconKind.Ticket, y.FaresCents, Translations.T("Fares the national operator kept this year (the town's budget sees none of it)")));
            total.Add(LedgerStat(y.NetCents >= 0 ? IconKind.Income : IconKind.Expense, y.NetCents,
                Translations.T("What the state's lines made the state this year, fares less trains and running")));
            into.Add(total);

            foreach (StateLedger.Entry e in ledger.Lines(month))
            {
                var row = Ui.Box("os-row");
                var badge = Ui.Raw(e.Line > 0 ? e.Line.ToString(Translations.Culture) : "–", "os-stat-value", "os-lead");
                badge.tooltip = e.Line > 0
                    // TRANSLATORS: A tooltip in the politics hud. {0} is the line
                    ? Translations.T("Line {0}, run by the state: this month", e.Line)
                    : Translations.T("The state's trains on no line: this month");
                row.Add(badge);
                if (e.TrainsCents > 0) row.Add(LedgerStat(IconKind.Train, e.TrainsCents, Translations.T("Trains bought this month")));
                row.Add(LedgerStat(IconKind.Expense, e.RunningCents, Translations.T("Running the line this month")));
                row.Add(LedgerStat(IconKind.Ticket, e.FaresCents, Translations.T("Fares this month")));
                into.Add(row);
            }
        }

        static VisualElement LedgerStat(IconKind icon, long cents, string tooltip)
        {
            var box = Ui.Box("os-stat");
            box.Add(new Icon(icon));
            box.Add(Ui.Raw(Euros(cents), "os-stat-value"));
            box.tooltip = tooltip;
            return box;
        }
    }
}
