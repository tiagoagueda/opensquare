using System.Collections.Generic;
using OpenSquare.Core.Economy;

namespace OpenSquare.Simulation.Freight
{
    /// <summary>The jobs of the freight terminals (#1363, <see cref="Core.Freight.TerminalBudget"/>), as the stations' are in their staff book. None yet.</summary>
    public static class FreightTerminalStaff
    {
        /// <summary>Changes whenever the posts do, so the economy sets them again.</summary>
        public static uint Revision => 0;

        /// <summary>Adds every terminal's posts, where it stands.</summary>
        public static void AddPosts(List<PublicPost> into)
        {
        }
    }
}
