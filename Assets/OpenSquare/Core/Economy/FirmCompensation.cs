namespace OpenSquare.Core.Economy
{
    public sealed partial class EconomyWorld
    {
        /// <summary>
        /// Pays a firm money that is no sale: the compensation for premises it
        /// owned that the municipality pulls down (issue #1792). It is added to
        /// the firm's cash and to no line of its accounts, so it is no profit.
        /// False, with nothing paid, when no open firm has the id.
        /// </summary>
        public bool CompensateFirm(int firmId, long cents)
        {
            Firm firm = firmId < 0 || cents <= 0 ? null : FirmById(firmId);
            if (firm == null || firm.State != FirmState.Active) return false;
            firm.Cash += cents;
            return true;
        }
    }
}
