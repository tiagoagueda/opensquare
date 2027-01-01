using System;
using System.Linq;

namespace OpenSquare.Core.Politics
{
    /// <summary>
    /// The offices of a running government as its coalition sees them (issue
    /// #1790): the first appointed office of the town, in the hierarchy's
    /// order, with the department's powers of its own (a treasurer), else one
    /// they can be delegated to (a pelouro, a délégation), so every hierarchy
    /// has one without naming it.
    /// </summary>
    public sealed class GovernanceOffices : IPartnerOffices
    {
        readonly Func<GovernanceState> m_State;

        public GovernanceOffices(Func<GovernanceState> state) => m_State = state;

        /// <summary>The power a department is run with.</summary>
        public static string PermissionOf(PartnerDepartment department) =>
            department == PartnerDepartment.Treasury ? Permissions.FinanceTaxes : department == PartnerDepartment.Services ? Permissions.ServicesBuild : null;

        /// <summary>What to delegate to the holder so that they can run the department: nothing where the office has the powers itself.</summary>
        public static string[] DelegationFor(GovernanceDefinition definition, OfficeDefinition office, PartnerDepartment department)
        {
            string wanted = PermissionOf(department);
            if (office == null || wanted == null || Permissions.Expand(office.Grants, definition.KnownPermissions).Contains(wanted)) return Array.Empty<string>();
            string area = wanted.Substring(0, wanted.IndexOf('.') + 1);
            return Permissions.Expand(office.Delegable, definition.KnownPermissions).Where(p => p.StartsWith(area, StringComparison.Ordinal)).ToArray();
        }

        public string OfficeFor(PartnerDepartment department)
        {
            GovernanceState s = m_State();
            string wanted = PermissionOf(department);
            if (s == null || wanted == null) return null;
            GovernanceDefinition d = s.Definition;
            foreach (bool own in new[] { true, false })
            {
                foreach (OfficeDefinition o in d.Offices)
                {
                    if (o.Head || o.Territorial || o.Organisation != null || o.Filling != OfficeFilling.Appointment || o.Level != d.PlayerLevel) continue;
                    if (!Permissions.Expand(own ? o.Grants : o.Delegable, d.KnownPermissions).Contains(wanted)) continue;
                    if (s.Holds(GovernanceActors.Ai, o.Id) || s.HoldersOf(o.Id).Count < o.MaxHolders) return o.Id;
                }
            }

            return null;
        }

        public bool RunByColleague(string office, PartnerDepartment department)
        {
            GovernanceState s = m_State();
            OfficeDefinition o = s?.Definition.Office(office);
            string wanted = PermissionOf(department);
            return o != null && wanted != null && s.HoldersOf(office).Any(h => h.Player == GovernanceActors.Ai
                && Permissions.Expand(o.Grants.Concat(h.Delegated), s.Definition.KnownPermissions).Contains(wanted));
        }

        public void Vacate(string office, PartnerDepartment department)
        {
            if (!RunByColleague(office, department)) return;
            GovernanceState s = m_State();
            string wanted = PermissionOf(department);
            string area = wanted.Substring(0, wanted.IndexOf('.') + 1);
            // One colleague may run two partners' departments from one office (two pelouros): then only this one is taken back.
            string[] rest = s.HoldersOf(office).Where(h => h.Player == GovernanceActors.Ai).SelectMany(h => h.Delegated)
                .Where(g => !g.StartsWith(area, StringComparison.Ordinal)).ToArray();
            if (rest.Length > 0) s.Delegate(GovernanceActors.Rules, office, GovernanceActors.Ai, rest);
            else s.Dismiss(GovernanceActors.Rules, office, GovernanceActors.Ai, approved: true);
        }
    }
}
