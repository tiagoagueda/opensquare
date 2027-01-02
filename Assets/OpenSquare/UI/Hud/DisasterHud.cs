using System;
using System.Collections.Generic;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Disasters;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Presentation.Tools;
using OpenSquare.Simulation.Disasters;
using Unity.Entities;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// The choices about disasters and ruins during play (issues #765, #690):
    /// a toolbar button in the City group and its panel, with whether ruins are
    /// cleared on their own, whether disasters happen and how often, and each
    /// kind's choice. The new-game screen uses the same rows for the kinds
    /// (<see cref="KindRows"/>). In a game every change is a command.
    /// </summary>
    public static class CityOptionsHud
    {
        static PanelFrame s_Frame;
        static VisualElement s_Panel, s_Ruins, s_Disasters, s_Frequency;
        static Slider s_Slider;
        static Label s_SliderLabel;
        static Action s_ShowKinds;
        static float s_SeenFrequency = float.NaN;

        /// <summary>
        /// A row per kind of disaster the player chooses about: its name and how
        /// often it happens. <paramref name="lines"/> reads the choices
        /// (<see cref="DisasterChoices"/>), <paramref name="choose"/> takes a
        /// kind's new percent; <paramref name="show"/> reads the choices into
        /// the rows again where they changed.
        /// </summary>
        public static VisualElement KindRows(Func<string[]> lines, Action<string, int> choose, out Action show)
        {
            var list = Ui.Box("os-col");
            var rows = new List<Action>();
            foreach (DisasterKind kind in DisasterRegistry.Default.All)
            {
                if (!DisasterChoices.Offered(kind)) continue;
                string id = kind.Id;
                // A dam fails by its own state: it is let happen or not, never made more or less likely.
                var steps = new List<int>(id == DisasterIds.DamBreak ? new[] { DisasterChoices.Never, DisasterChoices.Usual } : DisasterChoices.Steps);
                var names = new List<string>(steps.Count);
                foreach (int step in steps) names.Add(Translations.T(DisasterChoices.StepNames[DisasterChoices.StepOf(step)]));

                int Index()
                {
                    int percent = DisasterChoices.PercentOf(lines(), id), best = 0;
                    for (int i = 1; i < steps.Count; i++)
                    {
                        if (Math.Abs(steps[i] - percent) < Math.Abs(steps[best] - percent)) best = i;
                    }

                    return best;
                }

                int seen = Index();
                var dropdown = Ui.PlainChoices(new DropdownField(names, seen) { name = "disaster-" + id });
                dropdown.RegisterValueChangedCallback(_ =>
                {
                    if (dropdown.index < 0) return;
                    if (SetDisastersCommand.KeptOn && steps[dropdown.index] < DisasterChoices.Usual)
                    {
                        dropdown.SetValueWithoutNotify(names[seen]); // refused in this game (#654)
                        return;
                    }

                    choose(id, steps[dropdown.index]);
                });
                list.Add(Ui.Field(kind.Name, dropdown));
                rows.Add(() =>
                {
                    int now = Index();
                    if (now == seen) return;
                    seen = now;
                    dropdown.SetValueWithoutNotify(names[now]);
                });
            }

            show = () =>
            {
                foreach (Action row in rows) row();
            };
            return list;
        }

        public static void Register()
        {
            HudRegistry.Register(new HudTool
            {
                Id = "city.options", Group = "City", Order = 85, Name = "Disasters and ruins", Icon = IconKind.Settings,
                IsActive = () => s_Frame.IsOpen,
                Toggle = () =>
                {
                    if (s_Frame.IsOpen) s_Frame.Close();
                    else s_Frame.Open();
                },
            });

            if (s_Panel == null) BuildPanel();
            s_Frame.Close(); // closed in a new city
            HudRegistry.Register(new HudPanel { Id = "city-options", Root = s_Panel });
        }

        static bool MayClear => GovernanceSession.LocalMay(Permissions.BuildingsDemolish);
        static bool MayChoose => GovernanceSession.LocalMay(Permissions.GamePace);

        static void BuildPanel()
        {
            // The shared frame in the manage slot (issue #456); its id is the tool's, so Esc closes it.
            s_Frame = new PanelFrame("city.options", HudSlot.Manage, IconKind.Settings, "Disasters and ruins");
            s_Frame.SetHelp();
            s_Frame.Root.AddToClassList("os-city-options");
            s_Panel = s_Frame.Root;
            VisualElement body = s_Frame.Body;

            body.Add(Ui.Text("CLEAR RUINS AUTOMATICALLY", "os-h3"));
            // TRANSLATORS: A text in the city options hud. Short text: keep the translation short too
            s_Ruins = Ui.Segmented(new List<(bool, string)> { (false, "Off"), (true, "On") },
                () => GameSetup.Current.ClearRuins, v => CommandQueue.Enqueue(new SetClearRuinsCommand(v)));
            body.Add(s_Ruins);
            body.Add(Ui.Text("Abandoned, burnt-out and destroyed buildings are pulled down on their own. Buildings being repaired and protected heritage are left standing.", "os-note"));

            // TRANSLATORS: A label in the city options hud (element os-h3). Short text: keep the translation short too
            body.Add(Ui.Text("DISASTERS", "os-h3"));
            // TRANSLATORS: A text in the city options hud. Short text: keep the translation short too
            s_Disasters = Ui.Segmented(new List<(DisasterSetting, string)> { (DisasterSetting.Off, "Off"), (DisasterSetting.On, "On") },
                () => GameSetup.Current.Disasters,
                v => CommandQueue.Enqueue(new SetDisastersCommand(v == DisasterSetting.On, Frequency())));
            body.Add(s_Disasters);
            s_Slider = new Slider(SetDisastersCommand.MinFrequency, SetDisastersCommand.MaxFrequency) { value = Frequency(), fill = true };
            s_Slider.AddToClassList("os-grow");
            s_SliderLabel = Ui.Raw(string.Empty, "os-dim");
            s_SliderLabel.AddToClassList("os-slider-value");
            s_Slider.RegisterValueChangedCallback(e =>
            {
                float value = (float)Math.Round(e.newValue, 1);
                ShowFrequency(value);
                if (!Mathf.Approximately(value, Frequency()))
                {
                    CommandQueue.Enqueue(new SetDisastersCommand(GameSetup.Current.Disasters == DisasterSetting.On, value));
                }
            });
            // TRANSLATORS: A text in the city options hud (element os-row). Short text: keep the translation short too
            s_Frequency = Ui.Field("How often", Ui.Box("os-row").With(s_Slider, s_SliderLabel));
            body.Add(s_Frequency);
            ShowFrequency(Frequency());
            // TRANSLATORS: A label in the city options hud (element os-h3). Short text: keep the translation short too
            body.Add(Ui.Text("WHICH KINDS", "os-h3"));
            body.Add(KindRows(() => GameSetup.Current.DisasterKinds, (id, percent) => CommandQueue.Enqueue(new SetDisasterKindCommand(id, percent)), out s_ShowKinds));
            body.Add(Ui.Text("A kind set to never does not happen, not even after another disaster. Those already coming run their course.", "os-note"));
            s_Panel.schedule.Execute(Refresh).Every(250);
        }

        static float Frequency() => Mathf.Clamp(GameSetup.Current.DisasterFrequency, SetDisastersCommand.MinFrequency, SetDisastersCommand.MaxFrequency);

        static void ShowFrequency(float value) => s_SliderLabel.text = "×" + DisplayUnits.Number(value, "0.0");

        static void Refresh()
        {
            if (!s_Frame.IsOpen) return;
            (s_Ruins.userData as Action)?.Invoke();
            (s_Disasters.userData as Action)?.Invoke();
            // Read again only when the game's value changed, so a drag is not pulled back before its command applies.
            float frequency = Frequency();
            if (frequency != s_SeenFrequency)
            {
                s_SeenFrequency = frequency;
                s_Slider.SetValueWithoutNotify(frequency);
                ShowFrequency(frequency);
            }

            s_ShowKinds?.Invoke();
            s_Ruins.SetEnabled(MayClear);
            bool may = MayChoose;
            bool kept = SetDisastersCommand.KeptOn; // the challenge modifier "Frequent disasters" (#654)
            s_Disasters.SetEnabled(may && !kept);
            s_Frequency.SetEnabled(may);
            if (s_Slider.lowValue != SetDisastersCommand.LeastNow) s_Slider.lowValue = SetDisastersCommand.LeastNow;
            // TRANSLATORS: A tooltip on a greyed switch. {0} is the name of a challenge rule chosen for the game, "Frequent disasters"
            s_Disasters.tooltip = kept ? Translations.T("Set for this game: {0}", Core.Goals.GoalModifiers.NameOf(Core.Goals.GoalModifiers.FrequentDisasters)) : string.Empty;
        }

        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            s_Frame = null;
            s_Panel = s_Ruins = s_Disasters = s_Frequency = null;
            s_Slider = null;
            s_SliderLabel = null;
            s_ShowKinds = null;
            s_SeenFrequency = float.NaN;
        }
    }

    /// <summary>
    /// The countdown of each warning on the map (issue #766): over the area a
    /// warned disaster threatens, its name and the time left before it gets
    /// there (<see cref="WarningCountdowns"/>). The area's outline is drawn on
    /// the ground by <c>Presentation.Disasters.DisasterMarksPresenter</c>.
    /// </summary>
    public static class WarningLabelsHud
    {
        static VisualElement s_Layer;
        static readonly List<(Label label, Vector3 at)> s_Labels = new List<(Label, Vector3)>();
        static readonly List<WarningCountdown> s_Marks = new List<WarningCountdown>();

        public static void Register()
        {
            if (s_Layer == null)
            {
                s_Layer = Ui.Box("os-district-labels");
                s_Layer.pickingMode = PickingMode.Ignore;
                s_Layer.style.position = Position.Absolute;
                s_Layer.style.left = s_Layer.style.top = s_Layer.style.right = s_Layer.style.bottom = 0;
                // Under the toolbar and the panels.
                s_Layer.RegisterCallback<AttachToPanelEvent>(_ => s_Layer.schedule.Execute(() => s_Layer.SendToBack()));
                s_Layer.schedule.Execute(Refresh).Every(250);
                s_Layer.schedule.Execute(Place).Every(0);
            }

            HudRegistry.Register(new HudPanel { Id = "warning-countdowns", Root = s_Layer });
        }

        static void Refresh()
        {
            s_Marks.Clear();
            World world = World.DefaultGameObjectInjectionWorld;
            if (MapSession.HasMap && world != null && world.IsCreated)
            {
                SimClock clock = DisasterDamage.Clock(world.EntityManager);
                WarningCountdowns.Collect(WarningSession.Centre.Active, clock.CalendarMs, (long)(clock.MovementSeconds * 1000d), s_Marks);
            }

            int used = 0;
            foreach (WarningCountdown mark in s_Marks)
            {
                if (!mark.Labelled) continue;
                if (used == s_Labels.Count)
                {
                    Label label = Ui.Raw(string.Empty, "os-district-label");
                    label.pickingMode = PickingMode.Ignore;
                    label.style.position = Position.Absolute;
                    label.style.borderBottomColor = UiColours.Tone(UiTone.Warn);
                    s_Layer.Add(label);
                    s_Labels.Add((label, default));
                }

                Label shown = s_Labels[used].label;
                shown.text = WarningCountdowns.Text(mark);
                s_Labels[used] = (shown, new Vector3(mark.X, MapSession.GroundHeight(mark.X, mark.Z) + 30f, mark.Z));
                used++;
            }

            while (s_Labels.Count > used)
            {
                s_Labels[s_Labels.Count - 1].label.RemoveFromHierarchy();
                s_Labels.RemoveAt(s_Labels.Count - 1);
            }
        }

        static void Place()
        {
            Camera camera = Camera.main;
            if (camera == null || s_Layer.panel == null) return;
            foreach ((Label label, Vector3 at) in s_Labels)
            {
                Vector3 viewport = camera.WorldToViewportPoint(at);
                bool visible = viewport.z > 0f && viewport.x > -0.05f && viewport.x < 1.05f && viewport.y > -0.05f && viewport.y < 1.05f;
                label.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
                if (!visible) continue;
                Vector2 local = s_Layer.WorldToLocal(RuntimePanelUtils.CameraTransformWorldToPanel(s_Layer.panel, at, camera));
                float width = label.resolvedStyle.width, height = label.resolvedStyle.height;
                label.style.left = local.x - (float.IsNaN(width) ? 0f : width * 0.5f);
                label.style.top = local.y - (float.IsNaN(height) ? 0f : height * 0.5f);
            }
        }

        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            s_Layer = null;
            s_Labels.Clear();
            s_Marks.Clear();
        }
    }

    /// <summary>
    /// God mode's disaster trigger (issues #343, #489): a tool, there only with
    /// the <c>GodModeDisasters</c> cheat, and its tab in the Emergency manager
    /// (<see cref="EmergencyPanel"/>): every disaster kind (realistic or not),
    /// a severity, set off where the player clicks (<see cref="DisasterTool"/>)
    /// or where the kind would happen, and the disasters going on, each with a
    /// button to end it. Picking a kind takes the trigger in hand, which puts
    /// an unpinned manager away as any tool does; right click or Esc puts it
    /// down.
    /// </summary>
    public static class DisasterHud
    {
        static DisasterTool s_Tool;
        static VisualElement s_Kinds, s_Active, s_Preview;
        static string s_PreviewFor;
        static Label s_SeverityLabel, s_Message;
        static Slider s_Severity;
        static string s_BuiltArmed;
        static int s_BuiltActive = -1;

        /// <summary>Whether the game has god mode's disasters (the cheat), so the Emergency manager shows their tab.</summary>
        public static bool Allowed => GameSetup.Current?.Has(Cheats.GodModeDisasters) ?? false;

        public static void Register(DisasterTool tool)
        {
            if (tool == null || !Allowed) return;
            s_Tool = tool;
            HudRegistry.Register(new HudTool
            {
                Id = "god.disasters", Group = "City", Order = 90, Name = "Disasters (god mode)", Icon = IconKind.Critical,
                // In hand while a kind is armed; otherwise the tile opens the Emergency manager on its tab.
                IsActive = () => s_Tool != null && s_Tool.Armed,
                Toggle = () =>
                {
                    if (s_Tool != null && s_Tool.Armed) s_Tool.Arm(null);
                    else EmergencyPanel.OpenDisasters();
                },
                Hint = () => s_Tool != null && s_Tool.Armed
                    // TRANSLATORS: A text in the disaster hud, beside the critical icon. {0} is the kind name
                    ? Translations.T("Click the map to set off {0} there. Right click to stop.", KindName(s_Tool.KindId))
                    : Translations.T("Pick a disaster in the panel, then click the map."),
            });
        }

        static string KindName(string id)
        {
            DisasterKind k = DisasterRegistry.Default.Get(id);
            return k == null ? id : Translations.T(k.Name);
        }

        /// <summary>The tab's page, built when the Emergency manager opens it; it refreshes itself while shown.</summary>
        public static void Build(VisualElement into)
        {
            if (s_Tool == null) s_Tool = UnityEngine.Object.FindAnyObjectByType<DisasterTool>();
            var panel = Ui.Box("os-col", "os-disasters");
            into.Add(panel);
            if (s_Tool == null)
            {
                panel.Add(Ui.Text("No game is running.", "os-dim"));
                return;
            }

            s_BuiltArmed = null;
            s_BuiltActive = -1;
            s_Kinds = Ui.Box("os-col");
            panel.Add(s_Kinds);

            s_Severity = new Slider(0f, 1f) { value = s_Tool.Severity, fill = true };
            s_Severity.AddToClassList("os-grow");
            s_SeverityLabel = Ui.Raw(string.Empty, "os-dim");
            s_SeverityLabel.AddToClassList("os-slider-value");
            s_Severity.RegisterValueChangedCallback(e =>
            {
                if (s_Tool != null) s_Tool.Severity = (float)System.Math.Round(e.newValue, 2);
                ShowSeverity();
            });
            // TRANSLATORS: A text in the disaster hud (element os-row). Short text: keep the translation short too
            panel.Add(Ui.Field("Severity", Ui.Box("os-row").With(s_Severity, s_SeverityLabel)));
            // What a meteor of this severity will be: pictures, the numbers on mouse-over (#840).
            s_Preview = Ui.Box("os-row", "os-disaster-preview");
            s_PreviewFor = null;
            panel.Add(s_Preview);
            ShowSeverity();

            panel.Add(Ui.Button("Where it would happen", () => s_Tool?.TriggerWhereItWould()));
            s_Message = Ui.Raw(string.Empty, "os-note");
            s_Message.SetShown(false);
            panel.Add(s_Message);

            // TRANSLATORS: A label in the disaster hud (element os-h3). Short text: keep the translation short too
            panel.Add(Ui.Text("GOING ON", "os-h3"));
            s_Active = Ui.Box("os-col");
            panel.Add(s_Active);
            Refresh();
            // Runs while the page is shown: another tab or a closed manager takes it off the panel.
            panel.schedule.Execute(Refresh).Every(250);
        }

        static void ShowSeverity()
        {
            s_SeverityLabel.text = DisplayUnits.Number(s_Tool != null ? s_Tool.Severity : 0.5, "0.00");
            ShowPreview();
        }

        /// <summary>
        /// The meteor tool's preview (#840): the body, the crater and the danger radius as pictures, each with its size on
        /// mouse-over, and a warning picture when the crater is wider than the map. Shown only while a meteor is armed.
        /// </summary>
        static void ShowPreview()
        {
            if (s_Preview == null || s_Tool == null) return;
            bool meteor = s_Tool.KindId == DisasterIds.Meteor;
            s_Preview.SetShown(meteor);
            string key = meteor ? s_Tool.Severity.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) : string.Empty;
            if (key == s_PreviewFor) return;
            s_PreviewFor = key;
            s_Preview.Clear();
            if (!meteor) return;
            MeteorPreview p = MeteorPreview.Of(s_Tool.Severity);
            // TRANSLATORS: A text in the disaster hud, beside the moon icon. {0} is a length
            s_Preview.Add(PreviewPicture(IconKind.Moon, Translations.T("The body is about {0} across.", DisplayUnits.Length(p.BodyM))));
            s_Preview.Add(PreviewPicture(IconKind.Critical, p.CraterM > 0
                // TRANSLATORS: A text in the disaster hud, beside the critical icon. {0} is a length
                ? Translations.T("It leaves a crater {0} across. Nothing in it survives.", DisplayUnits.Length(p.CraterM))
                : Translations.T("It bursts in the air and leaves no crater.")));
            s_Preview.Add(PreviewPicture(IconKind.Warning,
                // TRANSLATORS: A text in the disaster hud, beside the warning icon. {0} is a length
                Translations.T("Buildings within {0} are badly damaged or set on fire.", DisplayUnits.Length(p.DangerRadiusM))));
            TerrainMap map = MapSession.Current;
            if (map != null && p.FillsMap(map.Definition.Width, map.Definition.Length))
            {
                s_Preview.Add(PreviewPicture(IconKind.Close, Translations.T("The crater is wider than this map: it ends the city.")));
            }
        }

        static VisualElement PreviewPicture(IconKind kind, string tooltip)
        {
            var icon = new Icon(kind) { tooltip = tooltip };
            icon.AddToClassList("os-disaster-preview-icon");
            return icon;
        }

        static void Refresh()
        {
            if (s_Tool == null || s_Kinds == null) return;

            string armed = s_Tool.KindId ?? string.Empty;
            ShowPreview();
            if (armed != s_BuiltArmed)
            {
                s_BuiltArmed = armed;
                s_Kinds.Clear();
                foreach (DisasterKind k in DisasterRegistry.Default.All)
                {
                    string id = k.Id;
                    var b = Ui.Plain(new Button(() => s_Tool.Arm(s_Tool.KindId == id ? null : id))
                    {
                        // TRANSLATORS: A button label in the disaster hud. {0} is the t
                        text = k.GodModeOnly ? Translations.T("{0} (god mode only)", Translations.T(k.Name)) : Translations.T(k.Name),
                    });
                    b.AddToClassList("os-button");
                    b.SetSelected(id == armed);
                    s_Kinds.Add(b);
                }
            }

            TriggerDisasterCommand last = s_Tool.Last;
            bool refused = last != null && last.Done && last.Reason != null;
            s_Message.SetShown(refused);
            if (refused) s_Message.text = Translations.T(last.Reason);

            DisasterScheduler s = DisasterSession.Scheduler;
            int active = s == null ? 0 : s.Active.Count * 31 + (s.Active.Count > 0 ? s.Active[s.Active.Count - 1].Id + (int)s.Active[s.Active.Count - 1].Phase : 0);
            if (active == s_BuiltActive) return;
            s_BuiltActive = active;
            s_Active.Clear();
            if (s == null || s.Active.Count == 0)
            {
                s_Active.Add(Ui.Text("No disaster is going on.", "os-dim"));
                return;
            }

            foreach (Disaster d in s.Active)
            {
                int id = d.Id;
                var row = Ui.Box("os-row");
                // TRANSLATORS: A text in the disaster hud. Short text: keep the translation short too
                string phase = d.Phase == DisasterPhase.Warning ? Translations.T("coming")
                    // TRANSLATORS: A text in the disaster hud. Short text: keep the translation short too
                    : d.Phase == DisasterPhase.Impact ? Translations.T("striking")
                    : Translations.T("in its aftermath");
                // TRANSLATORS: A text in the disaster hud (element os-grow). {0} is a name; {1} is a number; {2} is the phase
                row.Add(Ui.Raw(Translations.T("{0}, severity {1}: {2}", d.Name, DisplayUnits.Number(d.Severity, "0.00"), phase), "os-grow"));
                row.Add(Ui.IconButton(IconKind.Close, "End it now", () => CommandQueue.Enqueue(new EndDisasterCommand(id)), "os-quiet"));
                s_Active.Add(row);
            }
        }

        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            s_Tool = null;
            s_Kinds = s_Active = s_Preview = null;
            s_PreviewFor = null;
            s_SeverityLabel = s_Message = null;
            s_Severity = null;
            s_BuiltArmed = null;
            s_BuiltActive = -1;
        }
    }
}
