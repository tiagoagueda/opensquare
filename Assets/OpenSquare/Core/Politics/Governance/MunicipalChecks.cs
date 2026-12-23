using System;
using System.Collections.Generic;
using OpenSquare.Core.Localization;

namespace OpenSquare.Core.Politics
{
    /// <summary>Why a command was refused by <see cref="MunicipalChecks.Check"/>.</summary>
    public enum MunicipalRefusal : byte
    {
        /// <summary>Allowed.</summary>
        None,

        /// <summary>The issuer's offices do not give the permission.</summary>
        Missing,

        /// <summary>Their territorial office gives it, but not where the command acts.</summary>
        OutsideTerritory,

        /// <summary>It acts on another municipality's land, whose own government the issuer is not part of.</summary>
        OtherMunicipality,

        /// <summary>A neighbour's player asked for something city-wide that acts on the governed municipality's town (a service level, a policy), not on their own budget or politics.</summary>
        NotForNeighboursYet,

        /// <summary>It acts on what a company owns while a person plays the company's offices that do it (issue #1410): theirs, not the issuer's.</summary>
        OwnedByOrganisation,

        /// <summary>Their company's office gives it, but only on what the company owns (issue #1410).</summary>
        OutsideOrganisation,

        /// <summary>They are seated above the town (issue #1409): the region acts in its towns only with its own permissions.</summary>
        NotTheRegions,

        /// <summary>They are seated above the town and it acts on a town of another country (issue #1414), which is not their region's.</summary>
        OutsideRegion,
    }

    /// <summary>
    /// A place a command acts at, for the check: the territory layer's value
    /// there (the municipality's number) and the district (or a
    /// <see cref="GovernedPlace"/> value).
    /// </summary>
    public readonly struct MunicipalPlace
    {
        public readonly byte Municipality;
        public readonly int District;

        public MunicipalPlace(byte municipality, int district)
        {
            Municipality = municipality;
            District = district;
        }
    }

    /// <summary>
    /// The permission check once neighbours have governments of their own
    /// (issue #442): a command acts on the municipalities its places lie in
    /// (a placed command), or on its issuer's municipality (any other), and
    /// each permission is checked against the government of the
    /// municipality acted on. A neighbour's player acts only on their own
    /// municipality's land, and a governed municipality's player on a
    /// player-run neighbour's land only through that neighbour's government
    /// (so not at all, unless they hold an office there). Land of a
    /// neighbour nobody governs as a player is checked as the governed
    /// municipality's, as before. A neighbour's player may give city-wide
    /// only what acts on their own budget and politics (a tax, a loan, a
    /// vote: <c>worksInNeighbour</c>); anything else city-wide acts on the
    /// governed municipality's town and is refused. The game's
    /// own permissions (<c>game.*</c>, the host's) are checked in their own
    /// government. Pure: reads <see cref="GovernanceSession"/>.
    /// </summary>
    public static class MunicipalChecks
    {
        /// <summary>
        /// Whether <paramref name="issuer"/> may do a command needing
        /// <paramref name="permissions"/> at <paramref name="places"/> (null or
        /// empty: not placed, city-wide). Returns <see cref="MunicipalRefusal.None"/>
        /// or why not, with the permission refused in <paramref name="refused"/>.
        /// <paramref name="acting"/>: the municipality it is done for when the
        /// command names one (the game's duties in a neighbour's offices), 0 for
        /// the issuer's own. <paramref name="worksInNeighbour"/>: a city-wide
        /// command that acts only on the municipality's own budget or politics
        /// (a tax, a fee, a loan, a vote), which a neighbour's player may do in
        /// theirs (issue #442).
        /// </summary>
        public static MunicipalRefusal Check(int issuer, IReadOnlyList<string> permissions, IReadOnlyList<MunicipalPlace> places, out string refused,
            byte acting = 0, bool worksInNeighbour = false) =>
            Check(issuer, permissions, places, null, out refused, out _, acting, worksInNeighbour);

        /// <summary>
        /// As above, for a command that touches things of <paramref name="owners"/>
        /// (owner keys, <c>IOwnedCommand</c>, issue #1410): each permission is
        /// checked with <see cref="GovernanceState.AllowsOn(int, string, int, IReadOnlyList{string}, out OrganisationDefinition)"/>,
        /// so a company's offices act on what it owns, as a district's on its district.
        /// <paramref name="owner"/>: the company whose own it is, for <see cref="MunicipalRefusal.OwnedByOrganisation"/>.
        /// </summary>
        public static MunicipalRefusal Check(int issuer, IReadOnlyList<string> permissions, IReadOnlyList<MunicipalPlace> places, IReadOnlyList<string> owners,
            out string refused, out OrganisationDefinition owner, byte acting = 0, bool worksInNeighbour = false)
        {
            refused = null;
            owner = null;
            if (issuer == GovernanceActors.Rules || permissions == null || permissions.Count == 0)
            {
                return MunicipalRefusal.None;
            }

            byte own = acting != 0 ? acting : GovernanceSession.MunicipalityOf(issuer);
            if (own == GovernanceSession.AboveTown)
            {
                return AsRegion(issuer, permissions, places, out refused);
            }

            if (places == null || places.Count == 0)
            {
                foreach (string p in permissions)
                {
                    if (string.IsNullOrEmpty(p))
                    {
                        continue;
                    }

                    if (own != GovernanceSession.HomeMunicipality && !worksInNeighbour && !p.StartsWith("game.", StringComparison.Ordinal))
                    {
                        refused = p;
                        return MunicipalRefusal.NotForNeighboursYet;
                    }

                    MunicipalRefusal why = In(GovernanceSession.For(own) ?? GovernanceSession.Current, issuer, p, GovernedPlace.CityWide, owners, ref owner);
                    if (why != MunicipalRefusal.None)
                    {
                        refused = p;
                        return why;
                    }
                }

                return MunicipalRefusal.None;
            }

            foreach (MunicipalPlace place in places)
            {
                byte target = GovernanceSession.IsNeighbour(place.Municipality) && GovernanceSession.For(place.Municipality) != null
                    ? place.Municipality
                    : GovernanceSession.HomeMunicipality;
                GovernanceState government = GovernanceSession.For(target);
                foreach (string p in permissions)
                {
                    if (string.IsNullOrEmpty(p))
                    {
                        continue;
                    }

                    if (target != own)
                    {
                        // Someone else's land: their government's to allow (a neighbour's player is never the governed municipality's).
                        if (own != GovernanceSession.HomeMunicipality || (government != null && !government.AllowsOn(issuer, p, place.District, owners, out _)))
                        {
                            refused = p;
                            return MunicipalRefusal.OtherMunicipality;
                        }

                        continue;
                    }

                    MunicipalRefusal why = In(government, issuer, p, place.District, owners, ref owner);
                    if (why != MunicipalRefusal.None)
                    {
                        refused = p;
                        return why;
                    }
                }
            }

            return MunicipalRefusal.None;
        }

        /// <summary>
        /// A player seated above the town (issue #1409): in every member town, on its land
        /// or city-wide, only the region's own permissions, as the region's government gives them.
        /// Nothing on the land of a town of another country (issue #1414), governed by players or not.
        /// </summary>
        static MunicipalRefusal AsRegion(int issuer, IReadOnlyList<string> permissions, IReadOnlyList<MunicipalPlace> places, out string refused)
        {
            refused = null;
            RegionGovernment region = GovernanceSession.Region;
            foreach (string p in permissions)
            {
                if (string.IsNullOrEmpty(p))
                {
                    continue;
                }

                if (!RegionGovernment.IsRegionPermission(p) && !p.StartsWith("game.", StringComparison.Ordinal))
                {
                    refused = p;
                    return MunicipalRefusal.NotTheRegions;
                }

                if (region == null || !region.Allows(issuer, p))
                {
                    refused = p;
                    return MunicipalRefusal.Missing;
                }

                if (places == null)
                {
                    continue;
                }

                foreach (MunicipalPlace place in places)
                {
                    if (GovernanceSession.IsNeighbour(place.Municipality) && !GovernanceSession.SharesRegion(place.Municipality))
                    {
                        refused = p;
                        return MunicipalRefusal.OutsideRegion;
                    }
                }
            }

            return MunicipalRefusal.None;
        }

        static MunicipalRefusal In(GovernanceState government, int issuer, string permission, int place, IReadOnlyList<string> owners, ref OrganisationDefinition owner)
        {
            if (government == null || government.AllowsOn(issuer, permission, place, owners, out OrganisationDefinition theirs))
            {
                return MunicipalRefusal.None;
            }

            if (theirs != null)
            {
                owner = theirs;
                return MunicipalRefusal.OwnedByOrganisation;
            }

            if (!government.AllowsAt(issuer, permission, place) && government.HasThroughOrganisation(issuer, permission))
            {
                return MunicipalRefusal.OutsideOrganisation;
            }

            return government.Allows(issuer, permission) ? MunicipalRefusal.OutsideTerritory : MunicipalRefusal.Missing;
        }

        /// <summary>The refusal, translated, for the timeline.</summary>
        public static string Explain(MunicipalRefusal why, string permission, OrganisationDefinition owner = null)
        {
            switch (why)
            {
                case MunicipalRefusal.OwnedByOrganisation:
                    return GovernanceText.OwnedBy(owner, permission);
                case MunicipalRefusal.OutsideOrganisation:
                    return GovernanceText.OutsideOrganisation(permission);
                case MunicipalRefusal.OutsideTerritory:
                    return GovernanceText.OutsideTerritory(permission);
                case MunicipalRefusal.OtherMunicipality:
                    return Translations.T("That is another municipality's land, and its own government's to decide.");
                case MunicipalRefusal.NotTheRegions:
                    // TRANSLATORS: Why a regional president's command was refused (issue #1409): the region acts in the towns only with its own powers
                    return Translations.T("The region acts in its towns only with its own powers: co-funding, regional networks and its say on proposals.");
                case MunicipalRefusal.OutsideRegion:
                    // TRANSLATORS: Why a regional president's command was refused (issue #1414): the place is in a town of another country
                    return Translations.T("That land is in another country's town, outside your region.");
                case MunicipalRefusal.NotForNeighboursYet:
                    return Translations.T("This acts on the main municipality's whole town; in yours, act on your own land, your budget and your assembly.");
                default:
                    return GovernanceText.Missing(permission);
            }
        }
    }
}
