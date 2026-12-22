using System;
using System.Collections.Generic;
using System.Linq;

namespace OpenSquare.Core.Politics
{
    /// <summary>
    /// Organisations' offices (issue #1410, docs/GOVERNANCE.md
    /// "Organisations"): a company's CEO or head of operations acts only on
    /// what the company owns, as a district manager acts only in their
    /// district. A command that touches something owned names its owners
    /// (<c>IOwnedCommand</c>) and is checked with <see cref="AllowsOn(int, string, int, IReadOnlyList{string}, out OrganisationDefinition)"/>.
    /// While a person plays one of the company's offices, what the company
    /// owns is its own: the town's offices no longer act on it with the
    /// permissions the company's offices have. While nobody does (a vacancy,
    /// or a player who dropped out), the company runs as before roles: the
    /// town's offices act on its lines and facilities as on their own. A
    /// company's head may be appointed by a town office (a municipal
    /// company's, by the mayor): a vacant one the town runs is the town's, so
    /// the mayor running it gains nothing on the company's things.
    /// </summary>
    public sealed partial class GovernanceState
    {
        // (player, organisation) -> what the player may do on the organisation's things; (PlayedKey, organisation) -> what people play of it.
        readonly Dictionary<(int, string), SortedSet<string>> m_OrganisationCache = new Dictionary<(int, string), SortedSet<string>>();
        const int PlayedKey = int.MinValue;

        /// <summary>
        /// What <paramref name="player"/> may do on what organisation
        /// <paramref name="organisationId"/> owns through its offices: the
        /// grants (and delegations) of the ones they hold, and of the vacant
        /// ones they run as appointer. A new set the caller may change.
        /// </summary>
        public SortedSet<string> PermissionsOn(int player, string organisationId) =>
            new SortedSet<string>(CachedOrganisation(player, organisationId), StringComparer.Ordinal);

        /// <summary>
        /// The permissions a person plays in organisation
        /// <paramref name="organisationId"/>: those of its offices someone
        /// holds and is in the game (not dropped out), or runs as appointer.
        /// Empty: nobody plays it, and the town runs what it owns as before.
        /// </summary>
        public SortedSet<string> PlayedPermissionsOf(string organisationId) =>
            new SortedSet<string>(CachedOrganisation(PlayedKey, organisationId), StringComparer.Ordinal);

        /// <summary>True when a person holds or runs one of organisation <paramref name="organisationId"/>'s offices.</summary>
        public bool IsPlayed(string organisationId) => CachedOrganisation(PlayedKey, organisationId).Count > 0;

        /// <summary>As <see cref="AllowsOn(int, string, int, IReadOnlyList{string}, out OrganisationDefinition)"/> for one owner key.</summary>
        public bool AllowsOn(int actor, string permission, int place, string owner) =>
            AllowsOn(actor, permission, place, owner == null ? null : new[] { owner }, out _);

        /// <summary>
        /// True when <paramref name="actor"/> may do what <paramref name="permission"/>
        /// covers at <paramref name="place"/> on things of <paramref name="owners"/>
        /// (owner keys, <see cref="Owners"/>; null or empty: nobody's, the
        /// same as <see cref="AllowsAt"/>). For each owner an organisation
        /// owns: allowed when the actor's offices in that organisation give the
        /// permission; else refused while a person plays the organisation's
        /// offices that give it (<paramref name="theirs"/> names it); else, as
        /// before roles, when <see cref="AllowsAt"/> allows it.
        /// </summary>
        public bool AllowsOn(int actor, string permission, int place, IReadOnlyList<string> owners, out OrganisationDefinition theirs)
        {
            theirs = null;
            if (string.IsNullOrEmpty(permission) || actor == GovernanceActors.Rules)
            {
                return true;
            }

            bool town = AllowsAt(actor, permission, place);
            if (owners == null || owners.Count == 0 || Definition.Organisations.Count == 0)
            {
                return town;
            }

            foreach (string owner in owners)
            {
                OrganisationDefinition org = Definition.OwnerOf(owner);
                if (org == null)
                {
                    if (!town) return false;
                    continue;
                }

                if (!m_Dropped.Contains(actor) && CachedOrganisation(actor, org.Id).Contains(permission))
                {
                    continue;
                }

                if (CachedOrganisation(PlayedKey, org.Id).Contains(permission))
                {
                    theirs = org;
                    return false;
                }

                if (!town) return false;
            }

            return true;
        }

        /// <summary>True when <paramref name="player"/> has <paramref name="permission"/> through an organisation's office (on what it owns, so not everywhere).</summary>
        public bool HasThroughOrganisation(int player, string permission) =>
            !string.IsNullOrEmpty(permission) && !m_Dropped.Contains(player) &&
            Definition.Organisations.Any(org => CachedOrganisation(player, org.Id).Contains(permission));

        /// <summary>The organisations <paramref name="player"/> holds or runs an office of, in script order.</summary>
        public IEnumerable<OrganisationDefinition> OrganisationsOf(int player) =>
            Definition.Organisations.Where(org => Definition.OfficesOf(org.Id).Any(o => ActsAs(player, o.Id)));

        SortedSet<string> CachedOrganisation(int player, string organisationId)
        {
            KeepCacheValid();
            if (!m_OrganisationCache.TryGetValue((player, organisationId), out SortedSet<string> set))
            {
                set = new SortedSet<string>(StringComparer.Ordinal);
                foreach (OfficeDefinition o in Definition.OfficesOf(organisationId))
                {
                    if (player == PlayedKey)
                    {
                        foreach (OfficeHolder h in HoldersOf(o.Id))
                        {
                            if (GovernanceActors.IsHuman(h.Player) && !m_Dropped.Contains(h.Player))
                            {
                                set.UnionWith(Permissions.Expand(o.Grants.Concat(h.Delegated), Definition.KnownPermissions));
                            }
                        }

                        if (ActingPlayers(o.Id).Count > 0 && RunWithinOrganisation(o))
                        {
                            set.UnionWith(Permissions.Expand(o.Grants, Definition.KnownPermissions));
                        }
                    }
                    else
                    {
                        set.UnionWith(OrganisationGrants(player, o));
                    }
                }

                m_OrganisationCache[(player, organisationId)] = set;
            }

            return set;
        }

        // What `player` has of organisation office `o`: its grants and their delegation where they hold it, its grants where they run it vacant.
        List<string> OrganisationGrants(int player, OfficeDefinition o)
        {
            var result = new List<string>();
            foreach (OfficeHolder h in HoldersOf(o.Id))
            {
                if (h.Player == player)
                {
                    result.AddRange(Permissions.Expand(o.Grants.Concat(h.Delegated), Definition.KnownPermissions));
                }
            }

            if (result.Count == 0 && ActingPlayers(o.Id).Contains(player) && RunWithinOrganisation(o))
            {
                result.AddRange(Permissions.Expand(o.Grants, Definition.KnownPermissions));
            }

            return result;
        }

        // Whoever runs vacant office `o` as appointer is of its organisation (a CEO running their vacant head of operations),
        // not of the town (a mayor whose municipal company has no CEO yet: the town runs the company as before).
        bool RunWithinOrganisation(OfficeDefinition o)
        {
            OfficeDefinition at = o;
            for (int guard = 0; at != null && guard <= Definition.Offices.Count; guard++)
            {
                if (!IsVacant(at.Id))
                {
                    return at.Organisation == o.Organisation;
                }

                if (at.Filling != OfficeFilling.Appointment)
                {
                    return false;
                }

                at = Definition.Office(at.AppointedBy);
            }

            return false;
        }
    }
}
