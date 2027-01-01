namespace OpenSquare.Core.Economy
{
    // Land firms buy for their work (issue #1811, docs/GEOLOGY.md "Open pits").
    public sealed partial class EconomyWorld
    {
        /// <summary>
        /// A firm pays for land it buys from an owner outside the simulation,
        /// counted with its premises. False, with nothing paid, when it has not
        /// got the money.
        /// </summary>
        public bool BuyLand(Firm firm, long cents)
        {
            if (firm == null || cents < 0 || firm.Cash < cents) return false;
            firm.Cash -= cents;
            firm.ThisMonth.Rent += cents;
            return true;
        }
    }
}
