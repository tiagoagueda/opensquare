using System;
using System.Collections.Generic;
using OpenSquare.Commands;
using OpenSquare.Core.Disasters;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Setup;
using OpenSquare.Simulation.Disasters;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// Repairs after disasters on the toolbar (issue #767): what the city still
    /// has to repair, by kind, and the choice of what goes first
    /// (<see cref="SetRepairPriorityCommand"/>).
    /// </summary>
    public static partial class RepairsHud
    {
        public const string ToolId = "city.repairs";

        /// <summary>How often an open panel reads the damage again, milliseconds.</summary>
        const int RefreshMs = 500;

        static PanelFrame s_Frame;

        /// <summary>Puts the panel on the toolbar of the city that has just opened.</summary>
        public static void Register()
        {
            s_Frame?.Close();
            s_Frame?.Root.RemoveFromHierarchy();
            s_Frame?.Dispose();
            // TRANSLATORS: A text in the repairs hud, beside the building icon. Short text: keep the translation short too
            var frame = new PanelFrame(ToolId, HudSlot.Manage, IconKind.Building, "Repairs");
            frame.SetHelp();
            s_Frame = frame;

            // TRANSLATORS: A label in the repairs hud (element os-h3). Short text: keep the translation short too
            frame.Body.Add(Ui.Text("REPAIR FIRST", "os-h3"));
            VisualElement first = Ui.Segmented(
                new List<(RepairPriority, string)>
                {
                    // TRANSLATORS: "Nothing first": A text in the repairs hud. Short text: keep the translation short too | "Roads": A text in the repairs hud. Short text: keep the translation short too | "Utility lines": A text in the repairs hud. Short text: keep the translation short too
                    (RepairPriority.None, "Nothing first"), (RepairPriority.Roads, "Roads"), (RepairPriority.Lines, "Utility lines"),
                    // TRANSLATORS: "Public buildings": A text in the repairs hud. Short text: keep the translation short too | "City housing": A text in the repairs hud. Short text: keep the translation short too
                    (RepairPriority.PublicBuildings, "Public buildings"), (RepairPriority.CityHousing, "City housing"),
                },
                () => DisasterDamage.City.Priority,
                v => CommandQueue.Enqueue(new SetRepairPriorityCommand(v)));
            first.AddToClassList("os-wrap-items");
            frame.Body.Add(first);
            frame.Body.Add(Ui.Text("While there are repairs of the kind chosen, the crews work twice as fast on them and they are paid before the rest; the city's other repairs go at half speed. Owners repair their own buildings in their own time.", "os-note", "os-wrap"));

            // The disaster relief fund (issue #768): its picture and balance, then the share of the taxes put into it.
            var fund = Ui.Box("os-row");
            fund.Add(new Icon(IconKind.Savings).Classes("os-icon-sm", "os-lead-sm"));
            Label balance = Ui.Raw(string.Empty, "os-grow");
            fund.Add(balance);
            // TRANSLATORS: A tooltip on the relief fund's balance
            Ui.LocaliseTooltip(fund, "Disaster relief fund: it pays the city's repairs while it lasts");
            frame.Body.Add(fund);
            VisualElement share = Ui.Segmented(
                new List<(int, string)> { (0, "Off"), (1, "1 %"), (2, "2 %"), (3, "3 %"), (4, "4 %"), (5, "5 %") },
                () => ReliefFundSession.Current.RatePercent,
                v => CommandQueue.Enqueue(new SetReliefFundCommand(v)));
            share.AddToClassList("os-wrap-items");
            // TRANSLATORS: A tooltip on the choice of the relief fund's share
            Ui.LocaliseTooltip(share, "Share of each month's taxes put into the fund, until it holds a tenth of a year's revenue");
            frame.Body.Add(share);

            frame.Body.Add(Ui.Text("STILL TO REPAIR", "os-h3"));
            var list = Ui.Box("os-col");
            frame.Body.Add(list);

            uint seen = 0;
            bool filled = false;
            void Refresh()
            {
                // The command applies a step after the click: the choice is read again.
                (first.userData as Action)?.Invoke();
                first.SetEnabled(GovernanceSession.LocalMay(Permissions.ServicesLevel));
                (share.userData as Action)?.Invoke();
                share.SetEnabled(GovernanceSession.LocalMay(Permissions.FinanceBudget));
                balance.text = MunicipalBudget.Money(ReliefFundSession.Current.BalanceCents);
                CityDamage city = DisasterDamage.City;
                bool locks = LocksChanged();   // the canal locks out of use (RepairsHud.Locks.cs)
                if (filled && city.Revision == seen && !locks) return;
                filled = true;
                seen = city.Revision;
                Fill(list, city);
            }

            frame.Root.schedule.Execute(() =>
            {
                if (frame.IsOpen) Refresh();
            }).Every(RefreshMs);
            HudRegistry.Register(new HudPanel { Id = ToolId, Root = frame.Root });
            HudRegistry.Register(new HudTool
            {
                // TRANSLATORS: A text in the repairs hud, beside the building icon. Short text: keep the translation short too
                Id = ToolId, Group = "City", Order = 96, Name = "Repairs", Icon = IconKind.Building,
                IsActive = () => frame.IsOpen,
                Toggle = () =>
                {
                    if (frame.IsOpen)
                    {
                        frame.Close();
                    }
                    else
                    {
                        filled = false;
                        frame.Open();
                        Refresh();
                    }
                },
            });
        }

        static void Fill(VisualElement list, CityDamage city)
        {
            list.Clear();
            // TRANSLATORS: A row in a panel in the repairs hud. Short text: keep the translation short too
            Row(list, city, RepairPriority.Roads, Translations.T("Roads"));
            // TRANSLATORS: A row in a panel in the repairs hud. Short text: keep the translation short too
            Row(list, city, RepairPriority.Lines, Translations.T("Utility lines"));
            // TRANSLATORS: A row in a panel in the repairs hud. Short text: keep the translation short too
            Row(list, city, RepairPriority.PublicBuildings, Translations.T("Public buildings"));
            // TRANSLATORS: A row in a panel in the repairs hud. Short text: keep the translation short too
            Row(list, city, RepairPriority.CityHousing, Translations.T("City housing"));
            LockRows(list);
            if (list.childCount == 0) list.Add(Ui.Text("The city has nothing to repair.", "os-note"));
        }

        static void Row(VisualElement list, CityDamage city, RepairPriority kind, string name)
        {
            RepairBacklog backlog = city.Outstanding(kind);
            if (backlog.Things == 0) return;
            var row = Ui.Box("os-col", "os-problem");
            // TRANSLATORS: A text in the repairs hud (element os-problem-title). {0} is a name; {1} is a number
            row.Add(Ui.Raw(Translations.T("{0}: {1}", name, DisplayUnits.Count(backlog.Things)), "os-problem-title", "os-wrap"));
            // TRANSLATORS: A text in the repairs hud (element os-note). {0} is a number; {1} is an amount of money; {2} is a number
            row.Add(Ui.Raw(Translations.T("{0} out of use; {1} still to pay; up to {2} working days left.",
                DisplayUnits.Count(backlog.OutOfUse), MunicipalBudget.Money(backlog.CostLeftCents), DisplayUnits.Count(backlog.LongestDaysLeft)), "os-note", "os-wrap"));
            list.Add(row);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => s_Frame = null;
    }
}
