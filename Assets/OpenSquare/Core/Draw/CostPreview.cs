using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;

namespace OpenSquare.Core.Draw
{
    /// <summary>What the tool in hand would cost, or give back, for the label by the cursor (issue #463).</summary>
    public struct CostQuote
    {
        /// <summary>The price of what is drawn, in cents; 0 when it is free.</summary>
        public long CostCents;

        /// <summary>What demolishing gives back (positive) or costs (negative), in cents; 0 when nothing.</summary>
        public long RefundCents;

        /// <summary>The upkeep a year, in cents; 0 for none.</summary>
        public long UpkeepPerYearCents;

        /// <summary>The days it takes to build; 0 when it is not said.</summary>
        public int BuildDays;

        /// <summary>Why it cannot be built, already translated; null when it can.</summary>
        public string Refusal;

        /// <summary>
        /// What it would be, already translated, before the price (a tool that works it out as words: "1.2 km of
        /// canal, 2 locks"); one line each. Null for none.
        /// </summary>
        public string Note;

        /// <summary>More about the price, already translated, right after it; one line each. Null for none.</summary>
        public string AfterPrice;
    }

    /// <summary>
    /// The cost preview tools fill (issue #463): each frame a tool that prices what it draws calls
    /// <see cref="Show"/>; the label by the cursor reads it. A quote nobody renews goes away, so a tool put down
    /// leaves nothing behind. Unity-free.
    /// </summary>
    public static class CostPreview
    {
        static CostQuote s_Quote;
        static int s_Frame = int.MinValue;

        public static void Show(in CostQuote quote, int frame)
        {
            s_Quote = quote;
            s_Frame = frame;
        }

        public static void Clear() => s_Frame = int.MinValue;

        /// <summary>The quote of this frame or the one before.</summary>
        public static bool TryGet(int frame, out CostQuote quote)
        {
            quote = s_Quote;
            return s_Frame != int.MinValue && frame - s_Frame <= 1;
        }

        /// <summary>Whether a price can be paid: always with unlimited money, else when the balance covers it.</summary>
        public static bool CanPay(long costCents, long balanceCents, bool unlimitedMoney, bool budgetAllows = true) =>
            costCents <= 0 || unlimitedMoney || (balanceCents >= costCents && budgetAllows);

        /// <summary>
        /// The lines of the label: a refusal alone; else the note, what it costs or gives back, "Can't afford" when it cannot
        /// be paid, more about the price, the upkeep and the days to build. Amounts through <see cref="DisplayUnits.Money"/>.
        /// </summary>
        public static List<string> Lines(in CostQuote quote, bool affordable)
        {
            var lines = new List<string>();
            if (!string.IsNullOrEmpty(quote.Refusal))
            {
                lines.Add(quote.Refusal);
                return lines;
            }

            if (!string.IsNullOrEmpty(quote.Note)) lines.AddRange(quote.Note.Split('\n'));
            if (quote.CostCents > 0) lines.Add(DisplayUnits.Money(quote.CostCents / 100.0));
            // TRANSLATORS: A text in the cost preview. {0} is an amount of money
            if (quote.RefundCents > 0) lines.Add(Translations.T("Refund {0}", DisplayUnits.Money(quote.RefundCents / 100.0)));
            else if (quote.RefundCents < 0) lines.Add(DisplayUnits.Money(-quote.RefundCents / 100.0));
            if (!affordable) lines.Add(Translations.T("Can't afford it"));
            if (!string.IsNullOrEmpty(quote.AfterPrice)) lines.AddRange(quote.AfterPrice.Split('\n'));
            // TRANSLATORS: A text in the cost preview. {0} is an amount of money
            if (quote.UpkeepPerYearCents > 0) lines.Add(Translations.T("Upkeep {0} a year.", DisplayUnits.Money(quote.UpkeepPerYearCents / 100.0)));
            // TRANSLATORS: A text in the cost preview. {0} is the count
            if (quote.BuildDays > 0) lines.Add(Translations.N(quote.BuildDays, "{0} day to build", "{0} days to build", DisplayUnits.Count(quote.BuildDays)));
            return lines;
        }

        /// <summary>Whether the quote has anything to say.</summary>
        public static bool HasSomethingToShow(in CostQuote quote) =>
            !string.IsNullOrEmpty(quote.Refusal) || !string.IsNullOrEmpty(quote.Note) || quote.CostCents > 0 || quote.RefundCents != 0;
    }
}
