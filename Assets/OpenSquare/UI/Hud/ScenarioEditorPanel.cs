using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Rules;
using OpenSquare.Core.Setup;
using OpenSquare.Presentation.Cameras;
using OpenSquare.Scripting;
using OpenSquare.Simulation;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// The scenario editor's panels for what used to be written by hand in
    /// the scenario's Lua file: the start (name, ruleset, date, money, what
    /// happens after a win), the objectives and the unlocks. It edits
    /// <see cref="ScenarioDraft.Current"/>, saved with the city, and writes
    /// it out as the scenario's Lua (<see cref="ScenarioLuaWriter"/>),
    /// checked by loading it the way the game will. Conditions are typed in
    /// the achievements' language ("population &gt;= 1000 and jobs &gt;= 200").
    /// On the toolbar (City) in the scenario editor; see docs/RULESETS.md
    /// ("The scenario editor").
    /// </summary>
    public sealed class ScenarioEditorPanel : MonoBehaviour
    {
        public const string ToolId = "scenario.editor";
        const string PanelId = "scenario.editor";

        enum Page
        {
            Start,
            Objectives,
            Unlocks,
        }

        PanelFrame m_Frame;
        VisualElement m_Root;
        ScrollView m_Body;
        VisualElement m_Tabs;
        ScrollView m_ProblemBox;
        Label m_Problems;
        Label m_Result;
        Page m_Page = Page.Start;
        ScenarioDraft m_Shown;

        // Text the player typed that is not a date or an amount, by field: shown with the draft's problems.
        readonly Dictionary<TextField, string> m_InputProblems = new Dictionary<TextField, string>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            InstallInActiveScene();
        }

        static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => InstallInActiveScene();

        static void InstallInActiveScene()
        {
            if (FindAnyObjectByType<RtsCameraController>() == null || FindAnyObjectByType<ScenarioEditorPanel>() != null)
            {
                return;
            }

            new GameObject("Scenario editor UI").AddComponent<ScenarioEditorPanel>();
        }

        void Start()
        {
            // TRANSLATORS: A text in the scenario editor panel, beside the trophy icon. Short text: keep the translation short too
            // The shared frame in the manage slot (issue #456); the pages scroll on their own, under the tabs.
            m_Frame = new PanelFrame(PanelId, HudSlot.Manage, IconKind.Trophy, "Scenario", scroll: false);
            m_Frame.Root.AddToClassList("os-scenario-editor");
            m_Root = m_Frame.Root;
            VisualElement content = m_Frame.Body;

            m_Tabs = Ui.Segmented(new List<(Page, string)>
            {
                // TRANSLATORS: A text in the scenario editor panel. Short text: keep the translation short too
                (Page.Start, "Start"),
                // TRANSLATORS: A text in the scenario editor panel. Short text: keep the translation short too
                (Page.Objectives, "Objectives"),
                // TRANSLATORS: A text in the scenario editor panel. Short text: keep the translation short too
                (Page.Unlocks, "Unlocks"),
            }, () => m_Page, p =>
            {
                m_Page = p;
                Rebuild();
            });
            content.Add(m_Tabs);

            m_Body = new ScrollView(ScrollViewMode.Vertical);
            m_Body.AddToClassList("os-grow");
            content.Add(m_Body);

            m_ProblemBox = new ScrollView(ScrollViewMode.Vertical);
            m_ProblemBox.AddToClassList("os-scenario-problems");
            m_Problems = Ui.Raw(string.Empty, "os-error");
            m_ProblemBox.Add(m_Problems);
            content.Add(m_ProblemBox);

            var actions = Ui.Box("os-row", "os-scenario-actions");
            // TRANSLATORS: A button label in the scenario editor panel. Short text: keep the translation short too
            actions.Add(Ui.Button("Check", Check));
            // TRANSLATORS: A button label in the scenario editor panel. Short text: keep the translation short too
            actions.Add(Ui.Button("Copy Lua", CopyLua));
            actions.Add(Ui.Button("Save Lua file", SaveLua));
            content.Add(actions);
            m_Result = Ui.Raw(string.Empty, "os-note");
            content.Add(m_Result);

            HudRegistry.Register(new HudPanel { Id = PanelId, Root = m_Root });
        }

        void OnDestroy() => m_Frame?.Dispose();

        /// <summary>The editor's tool shows in the scenario editor, and stays once a draft exists (F9 switches the editor's prices off).</summary>
        static bool Available => GameSession.IsScenarioEditor || ScenarioDraft.Current != null;

        void RegisterTool()
        {
            HudRegistry.Register(new HudTool
            {
                Id = ToolId, Group = "City", Order = 99, Name = "Scenario: start, objectives and unlocks", Icon = IconKind.Trophy,
                IsActive = () => m_Frame.IsOpen,
                Toggle = () => SetOpen(!m_Frame.IsOpen),
            });
        }

        void Update()
        {
            if (m_Root == null)
            {
                return;
            }

            // The HUD clears the registry when a city closes; register again if it was cleared while this city runs.
            if (!HudRegistry.Panels.Any(p => p.Id == PanelId))
            {
                HudRegistry.Register(new HudPanel { Id = PanelId, Root = m_Root });
            }

            bool registered = HudRegistry.Tools.Any(t => t.Id == ToolId);
            if (Available && !registered)
            {
                RegisterTool();
            }
            else if (!Available && registered)
            {
                HudRegistry.Unregister(ToolId);
                SetOpen(false);
            }

            // A save opened, or a new game started: show the draft now in force.
            if (m_Frame.IsOpen && m_Shown != ScenarioDraft.Current)
            {
                EnsureDraft();
                Rebuild();
            }
        }

        void SetOpen(bool open)
        {
            if (!open)
            {
                m_Frame.Close();
                return;
            }

            m_Frame.Open();
            EnsureDraft();
            Rebuild();
        }

        /// <summary>
        /// Starts a draft when there is none: from the scenario the editor
        /// was opened with, or from the game's setup (ruleset, date, money).
        /// </summary>
        static void EnsureDraft()
        {
            if (ScenarioDraft.Current != null)
            {
                return;
            }

            GameSetup setup = GameSetup.Current ?? new GameSetup();
            var errors = new List<string>();
            ScenarioDraft draft = string.IsNullOrEmpty(setup.ScenarioId) ? null : ScenarioCatalog.Draft(setup.ScenarioId, errors);
            foreach (string e in errors)
            {
                Debug.LogWarning("OpenSquare: scenario editor: " + e);
            }

            ScenarioDraft.Current = draft ?? new ScenarioDraft
            {
                Id = "my-scenario",
                // TRANSLATORS: A text in the scenario editor panel. Short text: keep the translation short too
                Name = Translations.T("My scenario"),
                RulesetId = Rules.Current?.FullId ?? (string.IsNullOrEmpty(setup.RulesetId) ? Rules.DefaultRulesetId : setup.RulesetId),
                StartDate = ScenarioDay.FromMilliseconds(setup.StartCalendarMs),
                StartMoneyCents = setup.StartMoneyCents >= 0 ? setup.StartMoneyCents : (long?)null,
            };
        }

        // ---------- Pages ----------

        void Rebuild()
        {
            m_Shown = ScenarioDraft.Current;
            m_InputProblems.Clear();
            (m_Tabs.userData as Action)?.Invoke();
            Vector2 offset = m_Body.scrollOffset;
            m_Body.Clear();
            ScenarioDraft d = m_Shown;
            if (d == null)
            {
                return;
            }

            switch (m_Page)
            {
                case Page.Start:
                    BuildStart(d);
                    break;
                case Page.Objectives:
                    BuildObjectives(d);
                    break;
                default:
                    BuildUnlocks(d);
                    break;
            }

            m_Body.schedule.Execute(() => m_Body.scrollOffset = offset);
            ShowProblems();
        }

        void BuildStart(ScenarioDraft d)
        {
            // TRANSLATORS: A text in the scenario editor panel. Short text: keep the translation short too
            m_Body.Add(Ui.Field("Id", Input(d.Id, v => d.Id = v.Trim())));
            // TRANSLATORS: A text in the scenario editor panel. Short text: keep the translation short too
            m_Body.Add(Ui.Field("Name", Input(d.Name, v => d.Name = v)));
            // TRANSLATORS: A text in the scenario editor panel. Short text: keep the translation short too
            m_Body.Add(Ui.Field("Description", Input(d.Description, v => d.Description = v, multiline: true)));
            // TRANSLATORS: A text in the scenario editor panel. Short text: keep the translation short too
            m_Body.Add(Ui.Field("Ruleset", Input(d.RulesetId, v => d.RulesetId = v.Trim())));
            m_Body.Add(Ui.Text("The scenario imposes its ruleset: the player cannot change it.", "os-note"));
            // TRANSLATORS: A text in the scenario editor panel. Short text: keep the translation short too
            m_Body.Add(Ui.Field("Start date", DateInput(d.StartDate, v => d.StartDate = v)));
            // TRANSLATORS: A text in the scenario editor panel. Short text: keep the translation short too
            m_Body.Add(Ui.Field("Start money", MoneyInput(d.StartMoneyCents, v => d.StartMoneyCents = v)));
            m_Body.Add(Ui.Text("Dates are year-month-day (2026-01-01); money is in euros. Leave either empty to keep the new-game setting.", "os-note"));
            // TRANSLATORS: A text in the scenario editor panel. Short text: keep the translation short too
            // The city's name (#626); empty keeps the new-game screen's or the map's.
            m_Body.Add(Ui.Field("City name", Input(d.CityName, v => d.CityName = Core.Naming.CityNameCatalog.Clean(v))));
            // TRANSLATORS: A text in the scenario editor panel. Short text: keep the translation short too
            m_Body.Add(Ui.Field("Pace", Ui.Segmented(new List<(CalendarPace?, string)>
            {
                // TRANSLATORS: A text in the scenario editor panel. Short text: keep the translation short too
                (null, "Player's choice"),
                (CalendarPace.DayPerHour, "1 day per hour"),
                (CalendarPace.WeekPerHour, "1 week per hour"),
                (CalendarPace.MonthPerHour, "1 month per hour"),
                (CalendarPace.QuarterPerHour, "1 quarter per hour"),
            }, () => d.Pace, v => d.Pace = v)));
            // TRANSLATORS: A text in the scenario editor panel. Short text: keep the translation short too
            m_Body.Add(Ui.Field("Construction speed", Ui.Segmented(new List<(ConstructionSpeed?, string)>
            {
                // TRANSLATORS: A text in the scenario editor panel. Short text: keep the translation short too
                (null, "Player's choice"),
                // TRANSLATORS: A text in the scenario editor panel. Short text: keep the translation short too
                (ConstructionSpeed.Realistic, "Realistic"),
                // TRANSLATORS: A text in the scenario editor panel. Short text: keep the translation short too
                (ConstructionSpeed.Brisk, "Brisk"),
                // TRANSLATORS: A text in the scenario editor panel. Short text: keep the translation short too
                (ConstructionSpeed.Fast, "Fast"),
            }, () => d.ConstructionSpeed, v => d.ConstructionSpeed = v)));
            m_Body.Add(Ui.Field("After a win", Ui.Segmented(new List<(ScenarioContinuation, string)>
            {
                // TRANSLATORS: A text in the scenario editor panel. Short text: keep the translation short too
                (ScenarioContinuation.ScenarioRules, "Same rules"),
                // TRANSLATORS: A text in the scenario editor panel. Short text: keep the translation short too
                (ScenarioContinuation.Sandbox, "Sandbox"),
            }, () => d.ContinueWith, v =>
            {
                d.ContinueWith = v;
                ShowProblems();
            })));
            if (d.HadHooks)
            {
                m_Body.Add(Ui.Text("This scenario has calendar hooks in Lua, which the editor cannot show. The written file says where to put them back.", "os-note"));
            }

            if (!string.IsNullOrEmpty(d.Extra))
            {
                // TRANSLATORS: A note in the scenario editor: the scenario's file has parts (its own companies, the towns' rules, the player's office, ferry strikes) that can only be changed in the file (issue #1414)
                m_Body.Add(Ui.Text("This scenario has companies, towns or events of its own, which the editor cannot show. They are kept as they are.", "os-note"));
            }
        }

        void BuildObjectives(ScenarioDraft d)
        {
            m_Body.Add(Ui.Text("The scenario is won when every objective that is not optional is met, and lost when one of them misses its deadline.", "os-note"));
            foreach (ScenarioDraftObjective o in d.Objectives)
            {
                ScenarioDraftObjective objective = o;
                var card = Ui.Box("os-card", "os-col");
                var top = Ui.Box("os-row");
                top.Add(Ui.Raw(string.IsNullOrEmpty(o.Id) ? "?" : o.Id, "os-team-name", "os-grow"));
                top.Add(Ui.IconButton(IconKind.Remove, "Remove this objective", () =>
                {
                    d.Objectives.Remove(objective);
                    Rebuild();
                }));
                card.Add(top);
                // TRANSLATORS: A text in the scenario editor panel. Short text: keep the translation short too
                card.Add(Ui.Field("Id", Input(o.Id, v => o.Id = v.Trim())));
                // TRANSLATORS: A text in the scenario editor panel. Short text: keep the translation short too
                card.Add(Ui.Field("Text", Input(o.Text, v => o.Text = v)));
                AddCondition(card, o.Condition);
                // TRANSLATORS: A text in the scenario editor panel. Short text: keep the translation short too
                card.Add(Ui.Field("Deadline", DateInput(o.By, v => o.By = v)));
                var optional = Ui.Checkbox("Optional: does not decide a win or a loss", value: o.Optional);
                optional.RegisterValueChangedCallback(e =>
                {
                    o.Optional = e.newValue;
                    ShowProblems();
                });
                card.Add(optional);
                m_Body.Add(card);
            }

            m_Body.Add(Ui.Button("Add an objective", () =>
            {
                d.Objectives.Add(new ScenarioDraftObjective { Id = FreeId(d.Objectives.Select(x => x.Id), "objective") });
                Rebuild();
            }));
        }

        void BuildUnlocks(ScenarioDraft d)
        {
            m_Body.Add(Ui.Text("Every feature listed here starts locked and unlocks when its condition holds; features not listed are there from the start.", "os-note"));
            // TRANSLATORS: A text in the scenario editor panel (element os-note). {0} is a fixed text
            m_Body.Add(Ui.Raw(Translations.T("Features: {0}", "service.<id>, transport.bus|tram|metro|rail|parking, utility.<network>, zone.<class>, policy.<id>, tool.terraform"), "os-note"));
            foreach (ScenarioDraftUnlock u in d.Unlocks)
            {
                ScenarioDraftUnlock unlock = u;
                var card = Ui.Box("os-card", "os-col");
                var top = Ui.Box("os-row");
                top.Add(Ui.Raw(string.IsNullOrEmpty(u.Feature) ? "?" : u.Feature, "os-team-name", "os-grow"));
                top.Add(Ui.IconButton(IconKind.Remove, "Remove this unlock", () =>
                {
                    d.Unlocks.Remove(unlock);
                    Rebuild();
                }));
                card.Add(top);
                // TRANSLATORS: A text in the scenario editor panel. Short text: keep the translation short too
                card.Add(Ui.Field("Feature", Input(u.Feature, v => u.Feature = v.Trim())));
                AddCondition(card, u.Condition);
                // TRANSLATORS: A text in the scenario editor panel. Short text: keep the translation short too
                card.Add(Ui.Field("Message", Input(u.Message, v => u.Message = v)));
                m_Body.Add(card);
            }

            m_Body.Add(Ui.Button("Add an unlock", () =>
            {
                d.Unlocks.Add(new ScenarioDraftUnlock { Feature = Features.Fire });
                Rebuild();
            }));
        }

        /// <summary>The three parts of a condition: statistics, features unlocked first, a day it cannot hold before.</summary>
        void AddCondition(VisualElement card, ScenarioDraftCondition c)
        {
            TextField stats = Input(c.Stats, v => c.Stats = v.Trim());
            // TRANSLATORS: A tooltip in the scenario editor panel. {0} is a list of names, joined with commas
            stats.tooltip = Translations.T("Statistics: {0}", string.Join(", ", RuleStats.Names));
            // TRANSLATORS: A text in the scenario editor panel. Short text: keep the translation short too
            card.Add(Ui.Field("Condition", stats));
            // TRANSLATORS: A text in the scenario editor panel. Short text: keep the translation short too
            card.Add(Ui.Field("Unlocked first", Input(string.Join(", ", c.After), v =>
            {
                c.After.Clear();
                c.After.AddRange(v.Split(',').Select(s => s.Trim()).Where(s => s.Length > 0));
            })));
            // TRANSLATORS: A text in the scenario editor panel. Short text: keep the translation short too
            card.Add(Ui.Field("Not before", DateInput(c.From, v => c.From = v)));
            if (c.HadLuaFunction)
            {
                card.Add(Ui.Text("This condition also has a Lua function, which the editor cannot show.", "os-note"));
            }
        }

        // ---------- Inputs ----------

        TextField Input(string value, Action<string> changed, bool multiline = false)
        {
            var field = new TextField { value = value ?? string.Empty, multiline = multiline };
            field.RegisterValueChangedCallback(e =>
            {
                changed(e.newValue ?? string.Empty);
                ShowProblems();
            });
            return field;
        }

        TextField DateInput(ScenarioDay? value, Action<ScenarioDay?> changed)
        {
            TextField field = null;
            field = Input(value?.ToString() ?? string.Empty, text =>
            {
                ScenarioDay? day = ScenarioDay.Parse(text);
                if (day == null && !string.IsNullOrWhiteSpace(text))
                {
                    // TRANSLATORS: A text in the scenario editor panel. {0} is the trim
                    m_InputProblems[field] = Translations.T("'{0}' is not a day: write it as year-month-day, such as 2026-01-01.", text.Trim());
                    return;
                }

                m_InputProblems.Remove(field);
                changed(day);
            });
            field.tooltip = Translations.T("Year-month-day, such as 2026-01-01; empty for none");
            return field;
        }

        TextField MoneyInput(long? cents, Action<long?> changed)
        {
            TextField field = null;
            field = Input(cents is long c ? ScenarioLuaWriter.Money(c) : string.Empty, text =>
            {
                string clean = text.Replace(" ", string.Empty).Replace("_", string.Empty).Replace(" ", string.Empty);
                if (clean.Length == 0)
                {
                    m_InputProblems.Remove(field);
                    changed(null);
                    return;
                }

                if (!decimal.TryParse(clean, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out decimal euros)
                    || Math.Abs(euros) > ScenarioDraft.MaxMoneyCents / 100m)
                {
                    // TRANSLATORS: A text in the scenario editor panel. {0} is the trim
                    m_InputProblems[field] = Translations.T("'{0}' is not an amount of euros, such as 2000000 or 1500.50.", text.Trim());
                    return;
                }

                m_InputProblems.Remove(field);
                changed((long)Math.Round(euros * 100m, MidpointRounding.ToEven));
            });
            return field;
        }

        static string FreeId(IEnumerable<string> taken, string stem)
        {
            var used = new HashSet<string>(taken, StringComparer.Ordinal);
            for (int i = 1; ; i++)
            {
                string id = i == 1 ? stem : stem + "-" + i.ToString(CultureInfo.InvariantCulture);
                if (!used.Contains(id))
                {
                    return id;
                }
            }
        }

        // ---------- Checking and writing out ----------

        List<string> CurrentProblems()
        {
            var problems = new List<string>(m_InputProblems.Values);
            if (ScenarioDraft.Current != null)
            {
                problems.AddRange(ScenarioDraft.Current.Problems(RuleStats.IsKnown));
            }

            return problems;
        }

        void ShowProblems()
        {
            m_Result.text = string.Empty;
            List<string> problems = CurrentProblems();
            m_Problems.text = string.Join("\n", problems);
            m_ProblemBox.SetShown(problems.Count > 0);
        }

        /// <summary>The draft as Lua when it has no problems and loads as the game loads scenarios; otherwise null, with why on the panel.</summary>
        string CheckedLua()
        {
            ScenarioDraft d = ScenarioDraft.Current;
            List<string> problems = CurrentProblems();
            if (d == null || problems.Count > 0)
            {
                ShowProblems();
                m_Result.text = Translations.T("Fix the problems above first.");
                return null;
            }

            string lua = ScenarioLuaWriter.Write(d);
            try
            {
                SimClock clock = SimClock.Create(SimClockSystem.DefaultWorldSeed, GameCalendar.DefaultStartMs);
                using Scenario loaded = Scenario.FromSource("editor", lua, d.Id + ".lua", clock);
            }
            catch (Exception e)
            {
                // TRANSLATORS: A label in the scenario editor panel. {0} is the message
                m_Result.text = Translations.T("The written scenario does not load: {0}", e.Message);
                return null;
            }

            return lua;
        }

        void Check()
        {
            if (CheckedLua() != null)
            {
                m_Result.text = Translations.T("The scenario loads as the game will read it.");
            }
        }

        void CopyLua()
        {
            string lua = CheckedLua();
            if (lua != null)
            {
                GUIUtility.systemCopyBuffer = lua;
                m_Result.text = Translations.T("The scenario's Lua is on the clipboard.");
            }
        }

        /// <summary>The folder the editor writes scenario files to; a package lists them under <c>scenarios</c>.</summary>
        public static string Folder => Path.Combine(Application.persistentDataPath, "Scenarios");

        void SaveLua()
        {
            string lua = CheckedLua();
            if (lua == null)
            {
                return;
            }

            string path = Path.Combine(Folder, ScenarioDraft.Current.Id + ".lua");
            try
            {
                Directory.CreateDirectory(Folder);
                File.WriteAllText(path, lua, new System.Text.UTF8Encoding(false));
                // TRANSLATORS: A label in the scenario editor panel. {0} is the path
                m_Result.text = Translations.T("Written to {0}", path);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                // TRANSLATORS: A label in the scenario editor panel. {0} is the path; {1} is the message
                m_Result.text = Translations.T("Could not write {0}: {1}", path, e.Message);
            }
        }
    }
}
