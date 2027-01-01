using System;
using System.Collections.Generic;
using System.Linq;
using OpenSquare.Core.Goals;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Modding;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Tutorials;
using OpenSquare.Scripting;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// The new-game screen's goals (docs/design/GOALS.md): the challenge
    /// modifiers as picture buttons (issue #654), the year the score is taken,
    /// and the challenge code of another player to paste and play (issue #658).
    /// </summary>
    public sealed partial class NewGamePage
    {
        // Shows which modifiers are chosen, and which the map chosen allows.
        Action m_ShowModifiers;

        /// <summary>Every visit starts without modifiers and without an end, as with the cheats: they are for one game.</summary>
        void ResetGoals()
        {
            m_Setup.Modifiers = Array.Empty<string>();
            m_Setup.ChallengeYears = 0;
        }

        // ---------- The modifiers (issue #654) ----------

        void BuildModifiers(VisualElement side)
        {
            // TRANSLATORS: A label in the new game page (element os-h3): rules that make the game harder and the score higher. Short text: keep the translation short too
            side.Add(Ui.Text("CHALLENGE RULES", "os-h3"));
            var row = Ui.Box("os-row", "os-wrap-items");
            row.name = "newgame.modifiers";
            side.Add(row);
            string[] enabled = m_Setup.EnabledMods ?? Array.Empty<string>();
            List<GoalModifier> offered = s_Listings.Get("modifiers:" + string.Join("\n", enabled), m_PackagesStamp, () => PluginGoals.Offered(enabled));
            var buttons = new List<(GoalModifier, Button)>();
            foreach (GoalModifier modifier in offered)
            {
                GoalModifier m = modifier;
                Button b = Ui.Plain(new Button(() => ToggleModifier(m.Id)));
                b.Classes("os-icon-button", "os-modifier");
                b.name = "newgame.modifier." + m.Id;
                b.Add(new Icon(m.Picture));
                buttons.Add((m, b));
                row.Add(b);
            }

            Label bonus = Ui.Raw(string.Empty, "os-note");
            bonus.name = "newgame.modifiers-bonus";
            side.Add(bonus);
            m_ShowModifiers = () =>
            {
                int percent = 0;
                foreach ((GoalModifier m, Button b) in buttons)
                {
                    bool possible = m.Id != GoalModifiers.Island || IslandPossible;
                    bool chosen = possible && GoalModifiers.Has(m_Setup.Modifiers, m.Id);
                    if (chosen) percent += m.BonusPercent;
                    b.SetEnabled(possible);
                    b.SetSelected(chosen);
                    string tooltip = ScoreView.Describe(m.Id, m, m.BonusPercent);
                    b.tooltip = possible ? tooltip : tooltip + "\n" + Translations.T("Only on a generated map.");
                }

                // TRANSLATORS: A text in the new game page. {0} is a number of percent
                bonus.text = percent == 0 ? string.Empty : Translations.T("Score +{0} %. Fixed for the game.", percent);
                bonus.SetShown(percent != 0);
            };
            m_ShowModifiers();

            // TRANSLATORS: A label in the new game page (element os-h3): after how many years the city's score is taken. Short text: keep the translation short too
            side.Add(Ui.Text("SCORE TAKEN AFTER", "os-h3"));
            side.Add(ScoreView.YearChoice("newgame.years", () => m_Setup.ChallengeYears, v => m_Setup.ChallengeYears = v));
        }

        /// <summary>The sea is put round a map as it is generated, so not round a real place, a saved map or a scenario's own.</summary>
        bool IslandPossible => m_Source == Source.Generated && !(m_Setup.Mode == GameMode.Scenario && SelectedScenario?.HasMap == true);

        /// <summary>Whether the generated map is made an island (<see cref="GoalModifiers.ApplyIsland"/>).</summary>
        bool IslandChosen => !m_Editor && IslandPossible && GoalModifiers.Has(m_Setup.Modifiers, GoalModifiers.Island);

        /// <summary>Chooses a modifier or lets it go, as a click on its picture does.</summary>
        public void ToggleModifier(string id)
        {
            string[] now = m_Setup.Modifiers ?? Array.Empty<string>();
            m_Setup.Modifiers = GoalModifiers.Has(now, id)
                ? now.Where(m => m != id).ToArray()
                : now.Length >= GoalModifiers.MaxModifiers ? now : now.Append(id).ToArray();
            m_ShowModifiers?.Invoke();
            if (id != GoalModifiers.Island) return;
            m_Error.text = string.Empty; // a pasted map may have switched it off and said so
            m_GroundChanged?.Invoke(); // the preview shows the sea
        }

        // ---------- A challenge code (issue #658) ----------

        void BuildChallengeCode(VisualElement side)
        {
            // TRANSLATORS: A heading that opens a field for a text another player sent, which starts the same city. Short text: keep the translation short too
            var fold = new Foldout { text = Translations.T("Challenge code"), value = false, name = "newgame.code-fold" };
            fold.tooltip = Translations.T("Plays the same map with the same rules as the player who shared it.");
            side.Add(fold);
            var field = new TextField { name = "newgame.code", maxLength = ChallengeCode.MaxLength * 2 };
            field.AddToClassList("os-grow");
            // TRANSLATORS: The greyed text in an empty field for a text that starts with OSQ-. Short text: keep the translation short too
            field.textEdition.placeholder = Translations.T("Paste a challenge code");
            var found = Ui.Box("os-col");
            found.name = "newgame.code-found";
            // TRANSLATORS: A button label in the new game page. Short text: keep the translation short too
            Button paste = Ui.Button("Paste", () => field.value = (GUIUtility.systemCopyBuffer ?? string.Empty).Trim());
            paste.name = "newgame.code-paste";
            fold.Add(Ui.Box("os-row").With(field, paste));
            fold.Add(found);
            field.RegisterValueChangedCallback(e => ShowCode(found, e.newValue));
        }

        /// <summary>What a pasted code starts, how this machine differs from its maker's, and the button that plays it.</summary>
        public void ShowCode(VisualElement found, string text)
        {
            found.Clear();
            if (string.IsNullOrWhiteSpace(text)) return;
            ChallengeCode code = ChallengeCode.Read(text, out string error);
            if (code == null)
            {
                found.Add(Ui.Raw(Translations.T(error), "os-error", "os-wrap"));
                return;
            }

            bool scenario = code.Setup.Mode == GameMode.Scenario;
            ScenarioInfo info = scenario ? m_Scenarios.FirstOrDefault(s => s.FullId == code.Setup.ScenarioId) : null;
            if (scenario) found.Add(Ui.Raw(info == null ? code.Setup.ScenarioId : Translations.TP(info.PackageId, info.Name), "os-list-item-title"));
            if (code.HasMap)
            {
                // TRANSLATORS: What a pasted challenge code starts: a generated map. {0} is its width; {1} is its length; {2} is the number it is made from
                found.Add(Ui.Raw(Translations.T("Generated map, {0} × {1}, seed {2}", DisplayUnits.Kilometres(code.Width), DisplayUnits.Kilometres(code.Length), code.Setup.Seed), "os-note"));
            }

            found.Add(Ui.Raw(code.Years == 0
                ? Translations.T("The score is never taken for good.")
                // TRANSLATORS: What a pasted challenge code starts. {0} is a number of years
                : Translations.N(code.Years, "The score is taken after {0} year.", "The score is taken after {0} years."), "os-note"));

            string[] enabled = m_Settings.LastSetup?.EnabledMods ?? Array.Empty<string>();
            if (code.Setup.Modifiers.Length > 0)
            {
                var row = Ui.Box("os-row", "os-wrap-items");
                row.name = "newgame.code-modifiers";
                foreach (GoalModifier m in GoalModifiers.Of(code.Setup.Modifiers, PluginGoals.Offered(enabled)))
                {
                    Icon icon = new Icon(m.Picture).Classes("os-lead-sm");
                    icon.pickingMode = PickingMode.Position;
                    icon.tooltip = ScoreView.Describe(m.Id, m, m.BonusPercent);
                    row.Add(icon);
                }

                found.Add(row);
            }

            // Warnings, not refusals: the city may differ, but it plays.
            foreach (string line in ChallengeCodes.Differences(code, enabled)) found.Add(Ui.Raw(line, "os-note", "os-wrap"));

            Label problem = Ui.Raw(string.Empty, "os-error", "os-wrap");
            // TRANSLATORS: A button label in the new game page. Short text: keep the translation short too
            Button play = Ui.Button("Play this challenge", () =>
            {
                var errors = new List<string>();
                problem.text = string.Empty;
                // TRANSLATORS: A label in the new game page. {0} is a list of names, joined with commas
                if (!StartChallenge(text, errors)) problem.text = Translations.T("Could not start: {0}", string.Join(" ", errors));
            }, "os-primary");
            play.name = "newgame.code-play";
            string missing = MissingContent(code, m_Scenarios, s_Listings.Get("rulesets", m_PackagesStamp, FindRulesets));
            play.SetEnabled(missing == null);
            play.tooltip = missing;
            if (missing != null) found.Add(Ui.Raw(missing, "os-error", "os-wrap"));
            found.Add(play);
            found.Add(problem);
        }

        /// <summary>Why a code cannot start here, translated: its scenario or ruleset is not installed. Null when it can.</summary>
        static string MissingContent(ChallengeCode code, List<ScenarioInfo> scenarios, List<(string id, string name)> rulesets)
        {
            if (code.Setup.Mode == GameMode.Scenario)
            {
                ScenarioInfo info = scenarios.FirstOrDefault(s => s.FullId == code.Setup.ScenarioId);
                // TRANSLATORS: Why a pasted challenge code cannot be played. {0} is the identifier of a scenario
                if (info == null) return Translations.T("The scenario {0} is not installed.", code.Setup.ScenarioId);
                // TRANSLATORS: Why a pasted challenge code cannot be played. {0} is the identifier of a scenario
                if (!code.HasMap && !info.HasMap) return Translations.T("The scenario {0} no longer brings its map.", code.Setup.ScenarioId);
                return null; // a scenario brings its rules
            }

            string ruleset = code.Setup.RulesetId;
            if (!code.HasMap) return Translations.T("The code names no map.");
            // TRANSLATORS: Why a pasted challenge code cannot be played. {0} is the identifier of a set of rules
            return string.IsNullOrEmpty(ruleset) || rulesets.Any(r => r.id == ruleset) ? null : Translations.T("The rules {0} are not installed.", ruleset);
        }

        /// <summary>
        /// Starts the game of a challenge code, with the community packages
        /// switched on here. The player's remembered new-game choices are not
        /// changed. Returns false with reasons (translated).
        /// </summary>
        public static bool StartChallenge(string text, List<string> errors)
        {
            ChallengeCode code = ChallengeCode.Read(text, out string error);
            if (code == null)
            {
                errors.Add(Translations.T(error));
                return false;
            }

            TerrainMap map = null;
            try
            {
                string stamp = PackagesStamp();
                // Listing the rulesets also finds each one's country, for the city's name.
                List<(string id, string name)> rulesets = s_Listings.Get("rulesets", stamp, FindRulesets);
                string missing = MissingContent(code, s_Listings.Get("scenarios", stamp, () => ScenarioCatalog.List()), rulesets);
                if (missing != null)
                {
                    errors.Add(missing);
                    return false;
                }

                GameSetup setup = GameSetup.QuickStart(UserSettings.Current.LastSetup); // the packages switched on; the code says the rest
                code.CopyTo(setup);
                TutorialSession.Next = null;
                string name = null;
                if (code.HasMap)
                {
                    s_RulesetCountries.TryGetValue(string.IsNullOrEmpty(setup.RulesetId) ? Rules.DefaultRulesetId : setup.RulesetId, out string country);
                    setup.CityName = s_Listings.Get("city names:" + string.Join("\n", setup.EnabledMods), stamp, () => LoadCityNames(setup.EnabledMods))
                        .Generate(country, setup.Seed, 0);
                    ProceduralSettings ground = code.Ground;
                    ground.Seed = setup.Seed;
                    if (GoalModifiers.Has(setup.Modifiers, GoalModifiers.Island)) GoalModifiers.ApplyIsland(ref ground);
                    map = MapCreation.Generate(code.Width, code.Length, code.CellSize, ground, code.Climate, MenuLandforms(setup.EnabledMods), code.Hazards);
                    // TRANSLATORS: A text in the new game page. {0} is the seed
                    name = Translations.T("Generated map {0}", setup.Seed);
                }

                return GameFlow.StartGame(setup, map, name, errors);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                errors.Add(e.Message);
                map?.Dispose();
                return false;
            }
        }
    }
}
