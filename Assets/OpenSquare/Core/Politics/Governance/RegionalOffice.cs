using System;
using System.Linq;

namespace OpenSquare.Core.Politics
{
    /// <summary>
    /// The region above the town (issue #1408): whether a person plays it in this game. Since
    /// issue #1409 the region has a government of its own over every town of the game
    /// (<see cref="GovernanceSession.Region"/>), which says who holds it. While nobody does (or the game runs the office: vacant, or its holder
    /// dropped out), the region acts by its formulas: partner 0 answers co-funding at once, the
    /// intermunicipal networks are not the town's to build, and its opinions and decisions come
    /// at their deadline. Read from the government, so it is the same on every machine.
    /// </summary>
    public static class RegionalOffice
    {
        /// <summary>
        /// Whether a person holds, and is in the game for, an office of <paramref name="g"/>
        /// whose own grants name <paramref name="permission"/> (one of the <c>region.*</c>
        /// permissions). A grant of everything (<c>*</c>) does not count: that is a test's or a
        /// sandbox's mayor, not the region.
        /// </summary>
        public static bool Played(GovernanceState g, string permission)
        {
            if (g == null || string.IsNullOrEmpty(permission))
            {
                return false;
            }

            foreach (OfficeDefinition o in g.Definition.Offices)
            {
                if (o.Grants.Any(grant => grant != "*" && Permissions.Covers(grant, permission)) && !g.RunByAi(o.Id))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>As <see cref="Played(GovernanceState, string)"/>, in the running game's region (issue #1409: its own government; else the main municipality's copy).</summary>
        public static bool Played(string permission) => Played(GovernanceSession.Region?.State ?? GovernanceSession.Current, permission);

        /// <summary>As <see cref="Holders(GovernanceState, string)"/>, in the running game's region.</summary>
        public static int[] Holders(string permission) => Holders(GovernanceSession.Region?.State ?? GovernanceSession.Current, permission);

        /// <summary>
        /// Whether the local player may pick up a tool that needs <paramref name="permission"/>
        /// as the region's president (issue #1408): a town's transport or utility tool, while they
        /// play the region's networks. Each command it gives is still checked: the region's
        /// networks are theirs, the town's are not.
        /// </summary>
        public static bool LocalMayAsRegion(string permission) =>
            permission != null &&
            (permission.StartsWith("transport.", StringComparison.Ordinal) || permission.StartsWith("utilities.", StringComparison.Ordinal)) &&
            GovernanceSession.LocalMay(Permissions.RegionNetworks) && Played(Permissions.RegionNetworks);

        /// <summary>
        /// Whether the local player may pick up what needs <paramref name="permission"/>, by their own offices or as the
        /// region's president: the one test for the dock, the tool search and the lessons (#1998).
        /// </summary>
        public static bool LocalMayUse(string permission) => GovernanceSession.LocalMay(permission) || LocalMayAsRegion(permission);

        /// <summary>The people who hold <paramref name="permission"/> through such an office, ascending (empty: the game runs it).</summary>
        public static int[] Holders(GovernanceState g, string permission)
        {
            if (g == null || string.IsNullOrEmpty(permission))
            {
                return Array.Empty<int>();
            }

            return g.Definition.Offices
                .Where(o => o.Grants.Any(grant => grant != "*" && Permissions.Covers(grant, permission)))
                .SelectMany(o => g.HoldersOf(o.Id))
                .Select(h => h.Player)
                .Where(p => GovernanceActors.IsHuman(p) && !g.DroppedPlayers.Contains(p))
                .Distinct()
                .OrderBy(p => p)
                .ToArray();
        }
    }
}
