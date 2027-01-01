using OpenSquare.Core.People;
using OpenSquare.Core.Transport;

namespace OpenSquare.Simulation.People
{
    /// <summary>
    /// What a household owns when people move together or apart (issues #1788
    /// and #1866): savings or debt, cars, and a home that is sold. Nothing is
    /// made or lost on the way, so what the households had before they have
    /// after, with the price of a home sold less its mortgage.
    /// </summary>
    public static class HouseholdSavings
    {
        /// <summary>
        /// Everything of <paramref name="from"/> goes to <paramref name="to"/>:
        /// a home it owned is sold (issue #275) and the price less the mortgage,
        /// its savings or debt and its cars move in. A car too many is sold in
        /// the next month's step. Its home is given back by the caller.
        /// </summary>
        public static void Join(IHousingMarket market, ref Household from, ref Household to)
        {
            long cash = from.CashCents + OpenSquare.Simulation.Zoning.HomeSalesOps.Sell(market, ref from, false);
            to.CashCents += cash;
            HouseholdOps.SetCars(ref to, new CarOwnership.Fleet(to.Cars + from.Cars, to.ElectricCars + from.ElectricCars));
            from.CashCents = 0;
            HouseholdOps.SetCars(ref from, default);
        }

        /// <summary>
        /// Half of a couple's savings, or of its debt, for the one who leaves
        /// (issue #1866). Who stays keeps the home with its mortgage, the cars
        /// and the odd cent.
        /// </summary>
        public static long TakeHalf(ref Household household)
        {
            long share = household.CashCents / 2;
            household.CashCents -= share;
            return share;
        }
    }
}
