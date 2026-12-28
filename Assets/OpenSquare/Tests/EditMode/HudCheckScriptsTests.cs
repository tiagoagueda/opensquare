using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The checks in a running game (Tools/hudrun/checks, M13 wave 2 lane R; #597, #824, #829): each script uses only steps
    /// HudScript knows, ends with <c>quit</c>, and presses only names the pause menu and its question give. A script nobody can
    /// run in the editor is read here, so a typo is found by the tests rather than by the CI's screenshot step.
    /// </summary>
    public class HudCheckScriptsTests
    {
        static readonly HashSet<string> Steps = new HashSet<string>
        {
            "wait", "waitcity", "wait-days", "wait-roads", "wait-people", "press", "tool", "option", "camera", "click", "rclick", "drag",
            "key", "key-until", "set", "expect-works", "expect-count", "expect-tool", "expect-permits", "expect-firms", "expect-evacuations",
            "expect-served", "expect-shown", "expect-hidden", "expect-modal", "expect-stop", "expect-bus-calls", "expect-bus-riders", "expect-bus-journey", "expect-deck-walk", "expect-deck-walk",
            "expect-evacuate", "expect-notices-placed", "disaster", "heights", "dump", "expect-zone", "economy", "plots", "lines", "asks", "console", "dump-vehicles", "fill",
            "dump-lanes", "notify", "shot", "quit", "note", "expect-state-line",
        };

        static string HudRun()
        {
            foreach (string start in new[] { TestContext.CurrentContext.TestDirectory, Directory.GetCurrentDirectory() })
            {
                for (string d = Path.GetFullPath(start); d != null; d = Path.GetDirectoryName(d))
                {
                    string candidate = Path.Combine(d, "Tools", "hudrun", "checks");
                    if (Directory.Exists(candidate)) return Path.Combine(d, "Tools", "hudrun");
                }
            }

            Assert.Fail("Tools/hudrun/checks not found.");
            return null;
        }

        static IEnumerable<(string file, string[] words)> Lines()
        {
            foreach (string file in Directory.GetFiles(Path.Combine(HudRun(), "checks"), "*.hud"))
            {
                foreach (string raw in File.ReadAllLines(file))
                {
                    string line = raw.Trim();
                    if (line.Length == 0 || line.StartsWith("#")) continue;
                    yield return (Path.GetFileName(file), line.Split(new[] { ' ' }, System.StringSplitOptions.RemoveEmptyEntries));
                }
            }
        }

        [Test]
        public void TheChecksCoverTheQuitButtonsAndTheBusStopsAndTheNotices()
        {
            var names = Directory.GetFiles(Path.Combine(HudRun(), "checks"), "*.hud").Select(Path.GetFileNameWithoutExtension).ToList();
            Assert.That(names, Has.Member("quit-tutorial"));
            Assert.That(names, Has.Member("quit-city"));
            Assert.That(names, Has.Member("quit-scenario"));
            Assert.That(names, Has.Member("quit-editor"));
            Assert.That(names, Has.Member("bus-stop-rules"));
            Assert.That(names, Has.Member("bus-stop-service"));
            Assert.That(names, Has.Member("notices-near-warning"));
            Assert.That(names, Has.Member("disaster-notices"));
        }

        [Test]
        public void AWaitingStepMayTakeItsOwnLimitAndAMarginAndNoStepIsWithoutOne()
        {
            Assert.That(OpenSquare.UI.HudScript.StepLimitSeconds(new[] { "wait", "120" }), Is.EqualTo(150f));
            Assert.That(OpenSquare.UI.HudScript.StepLimitSeconds(new[] { "wait-days", "30" }), Is.EqualTo(330f), "the default 300 s plus the margin");
            Assert.That(OpenSquare.UI.HudScript.StepLimitSeconds(new[] { "wait-days", "30", "900" }), Is.EqualTo(930f));
            Assert.That(OpenSquare.UI.HudScript.StepLimitSeconds(new[] { "wait-import", "5400" }), Is.EqualTo(5430f));
            Assert.That(OpenSquare.UI.HudScript.StepLimitSeconds(new[] { "waitcity" }), Is.EqualTo(630f));
            Assert.That(OpenSquare.UI.HudScript.StepLimitSeconds(new[] { "expect-notices-placed", "tsunami" }), Is.EqualTo(150f));
            Assert.That(OpenSquare.UI.HudScript.StepLimitSeconds(new[] { "click", "10", "20" }), Is.EqualTo(300f));
            Assert.That(OpenSquare.UI.HudScript.StepLimitSeconds(new[] { "wait", "NaN" }), Is.EqualTo(300f), "a bad number still has a limit");
            Assert.That(OpenSquare.UI.HudScript.StepLimitSeconds(new string[0]), Is.EqualTo(300f));
        }

        [Test]
        public void ARideTakesAVehicleGoingItsWayAndWaitsItsOwnTimeForOne()
        {
            var at = new Unity.Mathematics.float2(-700f, -1500f);
            var east = new Unity.Mathematics.float2(1f, 0f);
            var mouth = new Unity.Mathematics.float2(-520f, -1500f);
            Assert.IsTrue(OpenSquare.UI.HudScript.RideGoes(at, east, mouth), "driving at the tunnel");
            Assert.IsFalse(OpenSquare.UI.HudScript.RideGoes(at, -east, mouth), "driving away from it");
            Assert.IsTrue(OpenSquare.UI.HudScript.RideGoes(at, new Unity.Mathematics.float2(3f, 2f), mouth), "round a bend towards it, within 45 degrees");
            Assert.IsFalse(OpenSquare.UI.HudScript.RideGoes(at, new Unity.Mathematics.float2(0f, 1f), mouth), "across it");
            Assert.IsFalse(OpenSquare.UI.HudScript.RideGoes(mouth + new Unity.Mathematics.float2(-2f, 0f), east, mouth), "there already");
            Assert.IsFalse(OpenSquare.UI.HudScript.RideGoes(at, default, mouth), "something that faces no way (parked out of sight)");

            Assert.That(OpenSquare.UI.HudScript.StepLimitSeconds(new[] { "ride", "-520", "-1500" }), Is.EqualTo(120f), "90 s for one to come by, and the margin");
            Assert.That(OpenSquare.UI.HudScript.StepLimitSeconds(new[] { "ride", "-520", "-1500", "200" }), Is.EqualTo(230f));
        }

        [Test]
        public void EveryStepOfEveryCheckIsOneHudScriptKnows()
        {
            foreach ((string file, string[] words) in Lines())
            {
                Assert.That(Steps, Has.Member(words[0]), $"{file}: '{words[0]}' is not a step of HudScript");
            }
        }

        [Test]
        public void EveryCheckEndsWithQuitSoThePlayerStops()
        {
            foreach (IGrouping<string, (string file, string[] words)> check in Lines().GroupBy(l => l.file))
            {
                Assert.That(check.Last().words[0], Is.EqualTo("quit"), $"{check.Key} must end with quit");
            }
        }

        [Test]
        public void TheQuitChecksPressOnlyNamesThePauseMenuGives()
        {
            string root = Path.GetFullPath(Path.Combine(HudRun(), "..", ".."));
            string source = File.ReadAllText(Path.Combine(root, "Assets", "OpenSquare", "UI", "Hud", "Hud.PauseMenu.cs"));
            foreach ((string file, string[] words) in Lines().Where(l => l.file.StartsWith("quit-")))
            {
                if (words[0] != "press" && words[0] != "expect-shown" && words[0] != "expect-hidden" && words[0] != "key-until") continue;
                string name = words[0] == "key-until" ? words[2] : words[1];
                if (name.StartsWith("mode-") || name.StartsWith("newgame.")) continue;
                Assert.That(source, Does.Contain("\"" + name + "\""), $"{file}: the pause menu names nothing '{name}'");
            }
        }

        [Test]
        public void ARunnerPageHeaderNamesAPageThePlayerKnows()
        {
            string[] pages = { "new", "editor", "load", "mods", "content", "settings", "credits", "achievements", "tutorials", "multiplayer" };
            foreach (string file in Directory.GetFiles(Path.Combine(HudRun(), "checks"), "*.hud"))
            {
                foreach (string line in File.ReadLines(file).Take(12).Where(l => l.StartsWith("# hudrun-page:")))
                {
                    string page = line.Substring("# hudrun-page:".Length).Trim().Split(' ')[0];
                    Assert.That(pages, Has.Member(page), Path.GetFileName(file));
                }
            }
        }

        // The alpha bar's script (issue #975, with the time limits of #995): Tools/hudrun/alpha-bar.txt is judged by alpha-bar.ps1,
        // which reads two steps' lines in the report, so the script must keep them, and it must play from the HUD alone.
        static List<string[]> AlphaBar() =>
            File.ReadAllLines(Path.Combine(HudRun(), "alpha-bar.txt")).Select(l => l.Trim())
                .Where(l => l.Length > 0 && !l.StartsWith("#"))
                .Select(l => l.Split(new[] { ' ' }, System.StringSplitOptions.RemoveEmptyEntries)).ToList();

        [Test]
        public void TheAlphaBarScriptUsesKnownStepsEndsWithQuitAndGivesTheScriptItsTwoReportLines()
        {
            List<string[]> steps = AlphaBar();
            foreach (string[] w in steps) Assert.That(Steps, Has.Member(w[0]), $"alpha-bar.txt: '{w[0]}' is not a step of HudScript");
            Assert.That(steps.Last()[0], Is.EqualTo("quit"));
            Assert.That(steps.Select(w => w[0]), Has.Member("waitcity"), "the city must be open before the HUD is used");
            Assert.That(steps.Select(w => w[0]), Has.Member("wait-people"), "alpha-bar.ps1 reads the residents from this step");
            Assert.That(steps.Select(w => w[0]), Has.Member("plots"), "alpha-bar.ps1 reads the buildings from this step");
        }

        [Test]
        public void TheAlphaBarScriptUsesTheHudOnlyAndWaitsFifteenMinutesAtNormalSpeed()
        {
            List<string[]> steps = AlphaBar();
            // No cheat or shortcut a new player has not: not the fill cheats, not a notice or a disaster made to order.
            foreach (string name in new[] { "fill", "fillarea", "notify", "disaster", "set" })
                Assert.That(steps.Select(w => w[0]), Has.No.Member(name), "a new player has no '" + name + "' step");
            Assert.That(steps.Select(w => string.Join(" ", w)), Has.Member("press status.speed.1"), "normal speed (1x)");
            Assert.That(steps.Select(w => string.Join(" ", w)), Has.No.Member("press status.speed.2"));
            Assert.That(steps.Select(w => string.Join(" ", w)), Has.No.Member("press status.speed.3"));
            float seconds = steps.Where(w => w[0] == "wait").Sum(w => float.Parse(w[1], System.Globalization.CultureInfo.InvariantCulture));
            Assert.That(seconds, Is.GreaterThanOrEqualTo(900f), "fifteen minutes of play");
        }

        [Test]
        public void EveryStepOfTheAlphaBarScriptHasATimeLimitSoTheRunCannotHang()
        {
            foreach (string[] w in AlphaBar())
            {
                float limit = OpenSquare.UI.HudScript.StepLimitSeconds(w);
                Assert.That(limit, Is.GreaterThan(0f).And.LessThanOrEqualTo(700f), string.Join(" ", w));
            }
        }
    }
}
