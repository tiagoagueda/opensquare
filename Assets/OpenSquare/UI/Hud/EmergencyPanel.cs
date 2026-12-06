using System.Linq;
using OpenSquare.Commands;
using OpenSquare.Core.Disasters;
using OpenSquare.Core.Localization;
using OpenSquare.Core.People;
using OpenSquare.Core.Services;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Sky;
using OpenSquare.Core.Utilities;
using OpenSquare.Simulation.Disasters;
using OpenSquare.Simulation.People;
using OpenSquare.Simulation.Traffic;
using OpenSquare.Simulation.Utilities;
using Unity.Entities;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// The Emergency manager (issues #457, #489): the warnings out and the lead each kind of disaster would get,
    /// the evacuation orders with the people away and in shelters, and the water restrictions and winter service,
    /// which were console-only (<c>warnings</c>, <c>evacuate</c>, <c>rationing</c>, <c>winter</c>). It reads the
    /// running city and acts through the console's own commands. A frame in the Manage slot.
    /// </summary>
    public static class EmergencyPanel
    {
        public const string ToolId = ManagerRail.Emergency;

        enum Tab
        {
            Warnings,
            Evacuation,
            Water,
            Winter,
        }

        static readonly (Tab, string)[] s_Tabs =
        {
            (Tab.Warnings, Translations.Mark("Warnings")),
            (Tab.Evacuation, Translations.Mark("Evacuation")),
            (Tab.Water, Translations.Mark("Water restrictions")),
            (Tab.Winter, Translations.Mark("Winter service")),
        };

        const int RefreshMs = 1500;

        static PanelFrame s_Frame;
        static VisualElement s_Page;
        static Tab s_Tab = Tab.Warnings;

        /// <summary>Opens the manager on a tab (the weather forecast's warnings link here).</summary>
        public static void OpenWarnings()
        {
            s_Tab = Tab.Warnings;
            if (s_Frame == null) return;
            if (!s_Frame.IsOpen) s_Frame.Open();
            if (s_Frame.Tabs != null) Ui.OpenTab(s_Frame.Tabs, Tab.Warnings);
            Fill();
        }

        /// <summary>Puts the manager on the toolbar's registry for the city that has just opened.</summary>
        public static void Register()
        {
            s_Frame?.Dispose();
            var frame = new PanelFrame(ToolId, HudSlot.Manage, IconKind.Warning, "Emergency");
            s_Frame = frame;
            frame.SetRoleNote(ToolId);
            frame.SetTabs(s_Tabs, s_Tab, (tab, page) =>
            {
                s_Tab = tab;
                s_Page = page;
                Fill();
            });
            frame.Root.schedule.Execute(() =>
            {
                if (frame.IsOpen) Fill();
            }).Every(RefreshMs);
            HudRegistry.Register(new HudPanel { Id = ToolId, Root = frame.Root });
            HudRegistry.Register(new HudTool
            {
                Id = ToolId, Group = "City", Order = 96, Name = "Emergency", Icon = IconKind.Warning,
                IsActive = () => frame.IsOpen,
                Toggle = () =>
                {
                    if (frame.IsOpen) frame.Close();
                    else
                    {
                        frame.Open();
                        Fill();
                    }
                },
            });
        }

        static void Fill()
        {
            if (s_Frame == null || s_Page == null || !s_Frame.IsOpen) return;
            s_Page.Clear();
            switch (s_Tab)
            {
                case Tab.Warnings: Warnings(s_Page); break;
                case Tab.Evacuation: Evacuation(s_Page); break;
                case Tab.Water: Water(s_Page); break;
                default: Winter(s_Page); break;
            }
        }

        static VisualElement Row(IconKind icon, string text, string tooltip = null)
        {
            var row = Ui.Box("os-row", "os-econ-line");
            row.Add(new Icon(icon).Classes("os-lead-sm"));
            row.Add(Ui.Raw(text, "os-grow", "os-wrap"));
            if (tooltip != null) row.tooltip = tooltip;
            return row;
        }

        // ---------- Warnings ----------

        static string StageName(DisasterWarning w) => w.Stage switch
        {
            WarningStage.Pending => w.Planned ? Translations.T("goes out in time") : Translations.T("no warning coming"),
            WarningStage.Issued => Translations.T("out"),
            WarningStage.Struck => Translations.T("struck"),
            _ => Translations.T("over"),
        };

        static void Warnings(VisualElement into)
        {
            WarningCentre centre = WarningSession.Centre;
            WarningNetwork network = WarningSession.Network;
            if (centre == null || network == null)
            {
                into.Add(Ui.Text("No game is running.", "os-dim"));
                return;
            }

            int working = network.Facilities.Count(f => f.Working);
            into.Add(Row(IconKind.Megaphone, Translations.T("{0} warning facilities, {1} working; civil protection centre: {2}.", network.Facilities.Count, working,
                network.HasCentre ? Translations.T("yes") : Translations.T("no"))));

            into.Add(Ui.Text("Warnings out", "os-h3"));
            if (centre.Active.Count == 0) into.Add(Ui.Text("No warning is out.", "os-dim"));
            foreach (DisasterWarning w in centre.Active)
            {
                into.Add(Row(IconKind.Warning, Translations.T("{0}: {1}, lead {2}, {3} sirens", WarningReadout.KindName(w.Kind), StageName(w),
                    WarningReadout.Duration(w.LeadSeconds), w.Sirens.Count)));
            }

            into.Add(Ui.Text("The lead each kind of disaster would get", "os-h3"));
            foreach (string kind in HazardKinds.All)
            {
                if (!WarningRules.Applies(kind)) continue;
                WarningLead lead = network.LeadFor(kind, 0f, 0f);
                string text = lead.Any
                    ? (lead.Sensed ? Translations.T("warned {0} ahead by the city's sensors", WarningReadout.Duration(lead.Seconds)) : Translations.T("the national notice, {0} ahead", WarningReadout.Duration(lead.Seconds)))
                    : Translations.T("no warning");
                into.Add(Row(IconKind.Info, Translations.T("{0}: {1}", WarningReadout.KindName(kind), text)));
            }

            into.Add(Row(IconKind.Check, Translations.T("Warnings issued: {0}; disasters that struck unwarned: {1}.", centre.IssuedCount, centre.UnwarnedCount)));
        }

        // ---------- Evacuation ----------

        static void Evacuation(VisualElement into)
        {
            HudTool draw = HudRegistry.Tools.FirstOrDefault(t => t.Id == EvacuationHud.ToolId);
            if (draw != null)
            {
                Button order = Ui.Button("Order an evacuation: draw the area on the map", () => draw.Toggle(), "os-quiet");
                order.name = "emergency.evacuate";
                into.Add(order);
            }

            EvacuationLedger ledger = EvacuationSystem.Of(World.DefaultGameObjectInjectionWorld);
            if (ledger == null)
            {
                into.Add(Ui.Text("No game is running.", "os-dim"));
                return;
            }

            (int away, int sheltered, int elsewhere, int stayed) = ledger.Count();
            into.Add(Row(IconKind.Residents, Translations.T("{0} people away from home: {1} in shelters, {2} with family or out of town; {3} stayed.",
                DisplayUnits.Count(away), DisplayUnits.Count(sheltered), DisplayUnits.Count(elsewhere), DisplayUnits.Count(stayed))));
            foreach (EvacuationZone z in ledger.Zones)
            {
                string why = string.IsNullOrEmpty(z.Reason) ? Translations.T("Evacuation") : Translations.T(z.Reason);
                var row = Row(z.InForce ? IconKind.Critical : IconKind.Check, Translations.T("{0}: {1} households, {2} people", why, DisplayUnits.Count(z.Households), DisplayUnits.Count(z.People)),
                    Translations.T("{0} to shelters, {1} elsewhere, {2} stayed.", DisplayUnits.Count(z.Sheltered), DisplayUnits.Count(z.Elsewhere), DisplayUnits.Count(z.Stayed)));
                if (z.InForce)
                {
                    int id = z.Id;
                    Button lift = Ui.Button("Lift", () => CommandQueue.Enqueue(new LiftEvacuationCommand(id)), "os-quiet");
                    lift.name = "emergency.lift." + id;
                    row.Add(lift);
                }

                into.Add(row);
            }
        }

        // ---------- Water restrictions ----------

        static void Water(VisualElement into)
        {
            into.Add(Row(IconKind.Water, Translations.T("Restrictions: {0}; buildings use {1} of their usual water.",
                Translations.T(ReservoirIntakes.StageName(ReservoirWaterSession.Stage)), DisplayUnits.Permille(ReservoirWaterSession.DemandPermille))));
            var choices = Ui.Box("os-row", "os-wrap-items");
            foreach (RationingPolicy policy in new[] { RationingPolicy.Automatic, RationingPolicy.Off, RationingPolicy.Restrictions, RationingPolicy.Severe })
            {
                RationingPolicy p = policy;
                Button b = Ui.Button(ReservoirIntakes.PolicyName(p), () => CommandQueue.Enqueue(new SetWaterRationingCommand(p)));
                b.EnableInClassList("os-on", ReservoirWaterSession.Policy == p);
                choices.Add(b);
            }

            into.Add(choices);
        }

        // ---------- Winter service ----------

        static void Winter(VisualElement into)
        {
            WinterServiceLevel level = RoadSnowSession.Level;
            WinterWork work = RoadSnowSession.LastWork;
            into.Add(Row(IconKind.Snow, Translations.T("Winter service: {0} trucks; last hour {1} ploughed, {2} gritted", RoadSnow.Trucks(level), work.Ploughed, work.Gritted)));
            var choices = Ui.Box("os-row", "os-wrap-items");
            foreach (WinterServiceLevel l in new[] { WinterServiceLevel.Off, WinterServiceLevel.Basic, WinterServiceLevel.Standard, WinterServiceLevel.Full })
            {
                WinterServiceLevel chosen = l;
                Button b = Ui.Button(WinterName(l), () => CommandQueue.Enqueue(new SetWinterServiceCommand(chosen)));
                b.tooltip = Translations.T("{0} trucks, {1} a month", RoadSnow.Trucks(l), DisplayUnits.Money(RoadSnow.FleetMonthlyCents(l) / 100.0));
                b.EnableInClassList("os-on", l == level);
                choices.Add(b);
            }

            into.Add(choices);
        }

        static string WinterName(WinterServiceLevel level) => level switch
        {
            WinterServiceLevel.Off => Translations.T("Off"),
            WinterServiceLevel.Basic => Translations.T("Basic"),
            WinterServiceLevel.Standard => Translations.T("Standard"),
            _ => Translations.T("Full"),
        };
    }
}
