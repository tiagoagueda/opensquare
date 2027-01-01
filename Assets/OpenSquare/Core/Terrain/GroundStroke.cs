using System;
using OpenSquare.Core.Draw;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;

namespace OpenSquare.Core.Terrain
{
    /// <summary>
    /// What one stroke of the terraform brush has moved and cost so far (issue
    /// #1810): the button held down works many steps a second, so the price of
    /// one step alone says little. Counts what was really applied.
    /// </summary>
    public sealed class GroundStroke
    {
        /// <summary>Earth dug out and brought in, m³, and what it cost, in the units of <c>TerraformResult.Cost</c>.</summary>
        public double Cut { get; private set; }
        public double Fill { get; private set; }
        public double Cost { get; private set; }

        /// <summary>Whether anything moved since <see cref="Begin"/>.</summary>
        public bool Any => Cut > 0.0 || Fill > 0.0;

        /// <summary>The button goes down: a new stroke.</summary>
        public void Begin() => Cut = Fill = Cost = 0.0;

        /// <summary>One step was applied.</summary>
        public void Add(double cut, double fill, double cost)
        {
            Cut += cut;
            Fill += fill;
            Cost += cost;
        }

        /// <summary>What a second of the button held costs, at a step's price and this many steps a second.</summary>
        public static double PerSecond(double stepCost, double stepsPerSecond) => stepCost * stepsPerSecond;

        /// <summary>
        /// The card by the cursor for works that move ground, prices in currency units: before the button goes down what a
        /// click costs, with the relaying in it (<paramref name="relay"/>), and what a second of holding costs (0 for works
        /// of one click); while it is held (<paramref name="under"/> is the stroke), what the stroke has come to.
        /// </summary>
        public static CostQuote Quote(double click, double relay, double perSecond, GroundStroke under = null)
        {
            var quote = new CostQuote();
            string second = perSecond > 0.0
                // TRANSLATORS: On the card by the cursor, under the price of one click of the tool that shapes the ground. {0} is an amount of money. Short text: keep the translation short too
                ? Translations.T("{0} a second while held", DisplayUnits.Money(perSecond)) : null;
            if (under != null && under.Any)
            {
                // TRANSLATORS: On the card by the cursor: what shaping the ground has cost since the mouse button went down. {0} is an amount of money. Short text: keep the translation short too
                quote.Note = Translations.T("This stroke: {0}", DisplayUnits.Money(under.Cost));
                quote.AfterPrice = second;
                return quote;
            }

            quote.CostCents = (long)Math.Round(click * 100.0);
            if (quote.CostCents <= 0) return quote;
            // TRANSLATORS: After the price of works that move the ground. {0} is an amount of money
            string moved = relay > 0.0 ? Translations.T("{0} of it relays roads, tracks and poles.", DisplayUnits.Money(relay)) : null;
            quote.AfterPrice = moved != null && second != null ? moved + "\n" + second : moved ?? second;
            return quote;
        }

        /// <summary>
        /// The height a flattening brush works to: where the stroke started
        /// while the button is held, else where it would start, the ground
        /// under the pointer.
        /// </summary>
        public static float FlattenTo(bool held, float startedAt, float hover) => held ? startedAt : hover;
    }
}
