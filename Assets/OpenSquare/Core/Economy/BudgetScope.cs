using System;

namespace OpenSquare.Core.Economy
{
    /// <summary>
    /// Whose budget <see cref="EconomyWorld.Budget"/> is while a command
    /// applies (issue #442): null for the governed municipality's (always, in
    /// single player and one-municipality games), or a neighbour's own budget
    /// while one of its players' commands applies, so what they build is paid
    /// from it. Set only by <c>GovernanceSession.EnterMunicipality</c>, on the
    /// main thread, around one command.
    /// </summary>
    public static class BudgetScope
    {
        public static MunicipalBudget Override { get; internal set; }

        /// <summary>
        /// Asked once at each month's close (issue #1414): null when every home and firm pays the
        /// main municipality's taxes (as always, without a neighbour under institutions of its
        /// own), or whose budget the property and business taxes at a place are charged under and
        /// paid to, null there for the main municipality's. Set by the government system.
        /// </summary>
        public static Func<Func<MapPoint, MunicipalBudget>> TaxedBy;
    }
}
