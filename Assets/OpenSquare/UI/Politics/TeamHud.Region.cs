using System.Text;
using OpenSquare.Commands;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// The region in the team panel (issue #1409): its own government's offices
    /// and holders, its budget, and a row for each member town with the
    /// region's standing there and the grant it pays the town. The regional
    /// president sets each town's grant (<see cref="SetRegionGrantCommand"/>);
    /// everyone else sees it. A player seated above the town sees only the
    /// region's offices, not a town's.
    /// </summary>
    public sealed partial class TeamHud
    {
        /// <summary>A click on a town's grant moves it by this much a month; each grant runs a year.</summary>
        const long GrantStepCents = 500_000;
        const int GrantMonths = 12;

        // An office shown in the government being listed: a town's own offices in a town's, the region's in the region's.
        static bool ShownHere(GovernanceState s, string officeId)
        {
            RegionGovernment region = GovernanceSession.Region;
            if (region == null)
            {
                return true;
            }

            return region.IsRegionOffice(officeId) == ReferenceEquals(s, region.State);
        }

        static void RegionSignature(StringBuilder sb)
        {
            RegionGovernment region = GovernanceSession.Region;
            if (region == null)
            {
                return;
            }

            sb.Append("|region").Append(region.State.History.Count).Append(':').Append(region.ElectionPlayer);
            foreach (string o in region.Offices)
            {
                foreach (OfficeHolder h in region.State.HoldersOf(o))
                {
                    sb.Append(',').Append(h.Player);
                }
            }

            sb.Append('|').Append((region.Budget?.BalanceCents ?? 0) / 100_000);
            foreach (byte n in GovernanceSession.RegionMembers)
            {
                RegionTown t = region.Find(n);
                sb.Append(';').Append(n).Append('=').Append((t?.StandingBp ?? RegionGovernment.EvenBp) / 100).Append('/').Append(t?.GrantMonthlyCents ?? 0);
            }
        }

        void RegionRows(GovernanceState s, int me)
        {
            RegionGovernment region = GovernanceSession.Region;
            if (region == null)
            {
                return;
            }

            bool above = ReferenceEquals(s, region.State);
            GovernmentTier level = region.Definition.Level(region.LevelId);
            if (!above)
            {
                m_Body.Add(Ui.Raw(level?.Name ?? region.LevelId, "os-h3"));
                foreach (TeamOffice t in GovernanceTeam.Offices(region.State, me))
                {
                    if (region.IsRegionOffice(t.Office.Id))
                    {
                        m_Body.Add(Card(region.State, t, me));
                    }
                }
            }

            // Its budget: what it has to co-fund and grant with.
            var budget = Ui.Box("os-row", "os-team-card");
            budget.Add(new Icon(IconKind.Money).Classes("os-lead"));
            budget.Add(Ui.Raw(region.Budget != null ? MunicipalBudget.Money(region.Budget.BalanceCents) : "-", "os-team-who", "os-grow"));
            // TRANSLATORS: A tooltip in the team panel: the region's own budget (issue #1409)
            budget.tooltip = Translations.T("The region's budget: the state's transfer by the towns' residents, less its co-funding and grants.");
            if (region.NextElectionDay > 0)
            {
                Core.Calendar.GameCalendar.CivilFromDays(region.NextElectionDay, out int y, out int m, out int d);
                // TRANSLATORS: A tooltip in the team panel, after the region's budget: the next regional election (issue #1409). {0} is the date
                budget.tooltip += "\n" + Translations.T("Next regional election: {0}", $"{y:0000}-{m:00}-{d:00}");
            }

            m_Body.Add(budget);

            bool president = GovernanceSession.LocalMay(Permissions.RegionFunding) && RegionalOffice.Played(Permissions.RegionFunding);
            foreach (byte n in GovernanceSession.RegionMembers)
            {
                m_Body.Add(TownRow(region, n, president));
            }
        }

        VisualElement TownRow(RegionGovernment region, byte number, bool president)
        {
            RegionTown t = region.Find(number);
            int standing = t?.StandingBp ?? RegionGovernment.EvenBp;
            long grant = t?.GrantMonthlyCents ?? 0;

            var row = Ui.Box("os-row", "os-team-seat");
            row.Add(new Icon(standing >= RegionGovernment.EvenBp ? IconKind.ThumbsUp : IconKind.ThumbsDown).Classes("os-lead-sm"));
            Label name = Ui.Raw(TownName(number), "os-team-who", "os-grow");
            name.enableRichText = false;   // names are what players typed
            row.Add(name);
            row.Add(Ui.Raw(grant > 0 ? MunicipalBudget.Money(grant) : "-", "os-dim"));
            row.tooltip = grant > 0
                // TRANSLATORS: A tooltip on a town's row in the team panel's region (issue #1409). {0} is the region's standing in percent; {1} is the grant a month; {2} is all its grants paid so far
                ? Translations.T("The region's standing here: {0}%. Grant: {1} a month ({2} paid so far).", standing / 100, MunicipalBudget.Money(grant), MunicipalBudget.Money(t.GrantedCents))
                // TRANSLATORS: A tooltip on a town's row in the team panel's region (issue #1409). {0} is the region's standing in percent
                : Translations.T("The region's standing here: {0}%. No grant.", standing / 100);
            if (president)
            {
                byte town = number;
                row.Add(Ui.IconButton(IconKind.Minus, "Lower the region's grant to this town", () =>
                    Act(new SetRegionGrantCommand(town, System.Math.Max(0, grant - GrantStepCents), GrantMonths)), "os-lines-small"));
                row.Add(Ui.IconButton(IconKind.Plus, "Raise the region's grant to this town (for a year)", () =>
                    Act(new SetRegionGrantCommand(town, grant + GrantStepCents, GrantMonths)), "os-lines-small"));
            }

            return row;
        }

        static string TownName(byte number)
        {
            string name = number == GovernanceSession.HomeMunicipality
                ? Core.Setup.GameSetup.Current?.CityName
                : Core.Terrain.MapSession.Current?.Territory?.Find(number)?.Name;
            // TRANSLATORS: A town's name in the team panel's region when it has none (issue #1409). {0} is its number
            return string.IsNullOrEmpty(name) ? Translations.T("Town {0}", number) : name;
        }
    }
}
