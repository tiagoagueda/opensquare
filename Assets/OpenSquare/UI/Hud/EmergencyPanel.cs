using System.Collections.Generic;
using System.Linq;
using OpenSquare.Commands;
using OpenSquare.Core.Disasters;
using OpenSquare.Core.Localization;
using OpenSquare.Core.People;
using OpenSquare.Core.Services;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Sky;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Utilities;
using OpenSquare.Presentation.Cameras;
using OpenSquare.Simulation.Disasters;
using OpenSquare.Simulation.People;
using OpenSquare.Simulation.Services;
using OpenSquare.Simulation.Traffic;
using OpenSquare.Simulation.Utilities;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// The Emergency manager (issues #457, #489): the warnings out and the lead each kind of disaster would get,
    /// the evacuation orders with the people away, the shelters and who is in them, and the water restrictions and
    /// winter service, which were console-only (<c>warnings</c>, <c>evacuate</c>, <c>rationing</c>, <c>winter</c>);
    /// with the god mode cheat, god mode's disaster trigger (<see cref="DisasterHud"/>). It reads the running city
    /// and acts through the console's own commands. A frame in the Manage slot.
    /// </summary>
    public static class EmergencyPanel
    {
        public const string ToolId = ManagerRail.Emergency;

        enum Tab
        {
            Warnings,
            Evacuation,
            Shelters,
            Water,
            Winter,
            Disasters,
        }

        static readonly (Tab, string)[] s_Tabs =
        {
            // TRANSLATORS: A name or label in the emergency panel. Short text: keep the translation short too
            (Tab.Warnings, Translations.Mark("Warnings")),
            // TRANSLATORS: A name or label in the emergency panel. Short text: keep the translation short too
            (Tab.Evacuation, Translations.Mark("Evacuation")),
            // TRANSLATORS: A name or label in the emergency panel. Short text: keep the translation short too
            (Tab.Shelters, Translations.Mark("Shelters")),
            // TRANSLATORS: A name or label in the emergency panel. Short text: keep the translation short too
            (Tab.Water, Translations.Mark("Water restrictions")),
            // TRANSLATORS: A name or label in the emergency panel. Short text: keep the translation short too
            (Tab.Winter, Translations.Mark("Winter service")),
        };

        /// <summary>The tabs, with god mode's disasters last when the cheat is on.</summary>
        static (Tab, string)[] Tabs() => DisasterHud.Allowed
            ? s_Tabs.Append((Tab.Disasters, Translations.Mark("Disasters (god mode)"))).ToArray()
            : s_Tabs;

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

        /// <summary>Opens the manager on god mode's disasters (the dock's Disasters tile, #489).</summary>
        public static void OpenDisasters()
        {
            if (!DisasterHud.Allowed) return;
            s_Tab = Tab.Disasters;
            if (s_Frame == null) return;
            if (!s_Frame.IsOpen) s_Frame.Open();
            if (s_Frame.Tabs != null) Ui.OpenTab(s_Frame.Tabs, Tab.Disasters);
            Fill();
        }

        /// <summary>Puts the manager on the toolbar's registry for the city that has just opened.</summary>
        public static void Register()
        {
            s_Frame?.Dispose();
            // TRANSLATORS: A text in the emergency panel, beside the warning icon. Short text: keep the translation short too
            var frame = new PanelFrame(ToolId, HudSlot.Manage, IconKind.Warning, "Emergency");
            frame.SetHelp();
            s_Frame = frame;
            frame.SetRoleNote(ToolId);
            if (s_Tab == Tab.Disasters && !DisasterHud.Allowed) s_Tab = Tab.Warnings;
            frame.SetTabs(Tabs(), s_Tab, (tab, page) =>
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
                // TRANSLATORS: A text in the emergency panel, beside the warning icon. Short text: keep the translation short too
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

            // God mode's disasters keep their own controls and refresh them (a slider is not rebuilt under the pointer).
            if (s_Tab == Tab.Disasters)
            {
                if (s_Page.childCount == 0) DisasterHud.Build(s_Page);
                return;
            }

            s_Page.Clear();
            switch (s_Tab)
            {
                case Tab.Warnings: Warnings(s_Page); break;
                case Tab.Evacuation: Evacuation(s_Page); break;
                case Tab.Shelters: Shelters(s_Page); break;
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
            // TRANSLATORS: A text in the emergency panel. Short text: keep the translation short too
            WarningStage.Issued => Translations.T("out"),
            // TRANSLATORS: A text in the emergency panel. Short text: keep the translation short too
            WarningStage.Struck => Translations.T("struck"),
            // TRANSLATORS: A text in the emergency panel. Short text: keep the translation short too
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
            // TRANSLATORS: A row in a panel in the emergency panel, beside the megaphone icon. {0} is the count; {1} is the working; {2} is the has centre
            into.Add(Row(IconKind.Megaphone, Translations.T("{0} warning facilities, {1} working; civil protection centre: {2}.", network.Facilities.Count, working,
                // TRANSLATORS: "yes": A row in a panel in the emergency panel, beside the megaphone icon. Short text: keep the translation short too | "no": A row in a panel in the emergency panel, beside the megaphone icon. Short text: keep the translation short too
                network.HasCentre ? Translations.T("yes") : Translations.T("no"))));

            // TRANSLATORS: A label in the emergency panel (element os-h3). Short text: keep the translation short too
            into.Add(Ui.Text("Warnings out", "os-h3"));
            if (centre.Active.Count == 0) into.Add(Ui.Text("No warning is out.", "os-dim"));
            foreach (DisasterWarning w in centre.Active)
            {
                // TRANSLATORS: A row in a panel in the emergency panel, beside the warning icon. {0} is the kind name; {1} is the stage name; {2} is a length of time; {3} is the count
                into.Add(Row(IconKind.Warning, Translations.T("{0}: {1}, lead {2}, {3} sirens", WarningReadout.KindName(w.Kind), StageName(w),
                    WarningReadout.Duration(w.LeadSeconds), w.Sirens.Count)));
            }

            into.Add(Ui.Text("The lead each kind of disaster would get", "os-h3"));
            foreach (string kind in HazardKinds.All)
            {
                if (!WarningRules.Applies(kind)) continue;
                WarningLead lead = network.LeadFor(kind, 0f, 0f);
                string text = lead.Any
                    // TRANSLATORS: "warned {0} ahead by the city's": A text in the emergency panel. {0} is a length of time | "the national notice, {0} ahead": A text in the emergency panel. {0} is a length of time
                    ? (lead.Sensed ? Translations.T("warned {0} ahead by the city's sensors", WarningReadout.Duration(lead.Seconds)) : Translations.T("the national notice, {0} ahead", WarningReadout.Duration(lead.Seconds)))
                    // TRANSLATORS: A text in the emergency panel. Short text: keep the translation short too
                    : Translations.T("no warning");
                // TRANSLATORS: A row in a panel in the emergency panel, beside the info icon. {0} is the kind name; {1} is the text
                into.Add(Row(IconKind.Info, Translations.T("{0}: {1}", WarningReadout.KindName(kind), text)));
            }

            // TRANSLATORS: A row in a panel in the emergency panel, beside the check icon. {0} is the issued count; {1} is the unwarned count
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
            // TRANSLATORS: A row in a panel in the emergency panel, beside the residents icon. {0} is a number; {1} is a number; {2} is a number; {3} is a number
            into.Add(Row(IconKind.Residents, Translations.T("{0} people away from home: {1} in shelters, {2} with family or out of town; {3} stayed.",
                DisplayUnits.Count(away), DisplayUnits.Count(sheltered), DisplayUnits.Count(elsewhere), DisplayUnits.Count(stayed))));
            foreach (EvacuationZone z in ledger.Zones)
            {
                // TRANSLATORS: A text in the emergency panel. Short text: keep the translation short too
                string why = string.IsNullOrEmpty(z.Reason) ? Translations.T("Evacuation") : Translations.T(z.Reason);
                // TRANSLATORS: A row in a panel in the emergency panel, beside the critical icon. {0} is the why; {1} is a number; {2} is a number
                var row = Row(z.InForce ? IconKind.Critical : IconKind.Check, Translations.T("{0}: {1} households, {2} people", why, DisplayUnits.Count(z.Households), DisplayUnits.Count(z.People)),
                    // TRANSLATORS: A row in a panel in the emergency panel, beside the critical icon. {0} is a number; {1} is a number; {2} is a number
                    Translations.T("{0} to shelters, {1} elsewhere, {2} stayed.", DisplayUnits.Count(z.Sheltered), DisplayUnits.Count(z.Elsewhere), DisplayUnits.Count(z.Stayed)));
                if (z.InForce)
                {
                    int id = z.Id;
                    // TRANSLATORS: A button label in the emergency panel (element os-quiet). Short text: keep the translation short too
                    Button lift = Ui.Button("Lift", () => CommandQueue.Enqueue(new LiftEvacuationCommand(id)), "os-quiet");
                    lift.name = "emergency.lift." + id;
                    row.Add(lift);
                }

                into.Add(row);
            }
        }

        // ---------- Shelters ----------

        /// <summary>
        /// Every building that takes in evacuees (#489): emergency shelters, and schools or sports halls opened as
        /// one, with the people in each and its places, and Go to. Closed ones take no one.
        /// </summary>
        static void Shelters(VisualElement into)
        {
            World world = World.DefaultGameObjectInjectionWorld;
            EvacuationLedger ledger = EvacuationSystem.Of(world);
            if (ledger == null)
            {
                into.Add(Ui.Text("No game is running.", "os-dim"));
                return;
            }

            int count = 0, places = 0, inside = 0;
            var rows = new List<VisualElement>();
            foreach (ServiceBuilding b in ServiceBuildings.All(world.EntityManager))
            {
                ServiceType type = ServiceRegistry.Current.Find(b.TypeKey);
                int room = EvacuationLedger.ShelterPlaces(type);
                if (room <= 0) continue;
                int people = b.Open ? ledger.PeopleIn(b.Id) : 0;
                count++;
                if (b.Open)
                {
                    places += room;
                    inside += people;
                }

                bool shelter = type.Demand == ServiceDemand.Evacuees;
                string text = b.Open
                    // TRANSLATORS: A text in the emergency panel. {0} is the t; {1} is a number; {2} is a number
                    ? Translations.T("{0}: {1} of {2} places taken", Translations.T(type.Name), DisplayUnits.Count(people), DisplayUnits.Count(room))
                    // TRANSLATORS: A text in the emergency panel. {0} is the t
                    : Translations.T("{0}: closed", Translations.T(type.Name));
                VisualElement row = Row(shelter ? IconKind.Home : IconKind.Building, text,
                    shelter ? null : Translations.T("Opens as a shelter when an evacuation needs it"));
                if (!b.Open) row.AddToClassList("os-dim");
                float2 at = b.Position;
                // TRANSLATORS: A button label in the emergency panel, beside the focus icon. Short text: keep the translation short too
                row.Add(Ui.IconButton(IconKind.Focus, "Go to", () =>
                    UnityEngine.Object.FindAnyObjectByType<RtsCameraController>()?.JumpTo(new float3(at.x, MapSession.GroundHeight(at.x, at.y), at.y)), "os-quiet"));
                rows.Add(row);
            }

            if (count == 0)
            {
                into.Add(Row(IconKind.Home, Translations.T("No shelters: evacuees go to family or out of town. Build an emergency shelter, or a school or sports hall that opens as one.")));
                return;
            }

            // TRANSLATORS: A row in a panel in the emergency panel, beside the residents icon. {0} is a number; {1} is a number
            into.Add(Row(IconKind.Residents, Translations.T("{0} in shelters; {1} places in all.", DisplayUnits.Count(inside), DisplayUnits.Count(places))));
            foreach (VisualElement row in rows) into.Add(row);
        }

        // ---------- Water restrictions ----------

        static void Water(VisualElement into)
        {
            // TRANSLATORS: A row in a panel in the emergency panel, beside the water icon. {0} is the t; {1} is a percentage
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
            bool deciding = PoliticalGate.ServiceLevelPending(Core.Politics.PlayerRequests.WinterService); // where the rules want a vote (issue #1796)
            // TRANSLATORS: A row in a panel in the emergency panel, beside the snow icon. {0} is the trucks; {1} is the ploughed; {2} is the gritted
            into.Add(Row(IconKind.Snow, Translations.T("Winter service: {0} trucks; last hour {1} ploughed, {2} gritted", RoadSnow.Trucks(level), work.Ploughed, work.Gritted)));
            var choices = Ui.Box("os-row", "os-wrap-items");
            foreach (WinterServiceLevel l in new[] { WinterServiceLevel.Off, WinterServiceLevel.Basic, WinterServiceLevel.Standard, WinterServiceLevel.Full })
            {
                WinterServiceLevel chosen = l;
                Button b = Ui.Button(WinterName(l), () => CommandQueue.Enqueue(new SetWinterServiceCommand(chosen)));
                // TRANSLATORS: A tooltip in the emergency panel. {0} is the trucks; {1} is an amount of money
                b.tooltip = Translations.T("{0} trucks, {1} a month", RoadSnow.Trucks(l), DisplayUnits.Money(RoadSnow.FleetMonthlyCents(l) / 100.0));
                b.EnableInClassList("os-on", l == level);
                if (deciding)
                {
                    b.SetEnabled(false);
                    b.tooltip = Translations.T("The council is already deciding this service's level.");
                }

                choices.Add(b);
            }

            into.Add(choices);
        }

        static string WinterName(WinterServiceLevel level) => level switch
        {
            WinterServiceLevel.Off => Translations.T("Off"),
            // TRANSLATORS: A text in the emergency panel. Short text: keep the translation short too
            WinterServiceLevel.Basic => Translations.T("Basic"),
            // TRANSLATORS: A text in the emergency panel. Short text: keep the translation short too
            WinterServiceLevel.Standard => Translations.T("Standard"),
            _ => Translations.T("Full"),
        };
    }
}
