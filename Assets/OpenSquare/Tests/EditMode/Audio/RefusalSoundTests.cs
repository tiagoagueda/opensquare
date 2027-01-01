using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using NUnit.Framework;
using OpenSquare.Core.Modding;
using OpenSquare.Core.Notifications;
using OpenSquare.Presentation.Audio;

namespace OpenSquare.Tests
{
    public class RefusalSoundTests
    {
        sealed class Build
        {
            public string Reason { get; private set; }
            public Build(string reason = null) => Reason = reason;
        }

        /// <summary>A command that says itself whether it did something, like the row of props.</summary>
        sealed class Row : ICommandOutcome
        {
            public int Placed { get; private set; }
            public string Reason { get; private set; }
            public bool DidSomething => Placed > 0;
            public Row(int placed, string reason = null) => (Placed, Reason) = (placed, reason);
        }

        [Test]
        public void ACommandDoneInPartSoundsDone()
        {
            const string reason = "Not on a road.";
            Assert.That(RefusalSoundRules.CommandSounds(new Row(3)), Is.True, "all of it");
            Assert.That(RefusalSoundRules.CommandSounds(new Row(2, reason)), Is.True, "part of it");
            Assert.That(RefusalSoundRules.CommandSounds(new Row(0, reason)), Is.False, "none of it");
            Assert.That(RefusalSoundRules.CommandSounds(new Row(0)), Is.False, "nothing to do, and no reason");
            Assert.That(CommandRefusalText.Of(new Row(2, reason)), Is.EqualTo(reason), "the text still shows");
        }

        [Test]
        public void WhetherACommandDidSomethingIsNeverAField()
        {
            // The wire and the saves write fields only: the answer must add none.
            string[] fields = typeof(Row).GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).Select(f => f.Name).ToArray();
            Assert.That(fields, Has.None.Contains(nameof(ICommandOutcome.DidSomething)));
            string commands = Path.Combine(Root(), "Assets", "OpenSquare", "Commands");
            string[] stored = Directory.GetFiles(commands, "*.cs").Where(f => Regex.IsMatch(File.ReadAllText(f), @"bool DidSomething\s*(\{|;|=[^>])"))
                .Select(Path.GetFileName).ToArray();
            Assert.That(stored, Is.Empty, "DidSomething must be worked out (=>), not stored");
        }

        [Test]
        public void TheNoticeOfAnOfficeRefusalIsNamedAlikeWhereItIsPostedAndSilenced()
        {
            string code = Path.Combine(Root(), "Assets", "OpenSquare");
            const string name = "\"Not your office's to do\"";
            Assert.That(Regex.Matches(File.ReadAllText(Path.Combine(code, "Commands", "ApplyCommandsSystem.cs")), Regex.Escape("new LocalText(" + name + ")")).Count, Is.EqualTo(2));
            Assert.That(File.ReadAllText(Path.Combine(code, "UI", "Common", "UiSounds.cs")), Does.Contain("n.MessageId == " + name));
        }

        [Test]
        public void AKeyIsANewPressUnlessTheButtonIsHeld()
        {
            Assert.That(RefusalSoundRules.NewPress(clicked: true, held: true, key: false), Is.True);
            Assert.That(RefusalSoundRules.NewPress(clicked: false, held: false, key: true), Is.True, "Ctrl+Z again");
            Assert.That(RefusalSoundRules.NewPress(clicked: false, held: true, key: true), Is.False, "moving the camera under a held brush");
            Assert.That(RefusalSoundRules.NewPress(clicked: false, held: false, key: false), Is.False);
        }

        [Test]
        public void AProposalSoundsNeitherRefusedNorDone()
        {
            const string sent = "Proposed: the building is sold once it is approved.";
            Assert.That(CommandRefusalText.IsProposal(sent), Is.True);
            Assert.That(RefusalSoundRules.CommandSounds(new Build(sent)), Is.False, "nothing is built yet");
            Assert.That(CommandRefusalText.IsProposal("Already proposed: the building is sold once it is approved."), Is.False, "a second request is refused");
            Assert.That(CommandRefusalText.IsProposal(null), Is.False);
            string commands = Path.Combine(Root(), "Assets", "OpenSquare", "Commands");
            Assert.That(File.ReadAllText(Path.Combine(commands, "LandSaleCommands.cs")), Does.Contain("\"" + sent + "\""), "the commands still word it so");
            Assert.That(File.ReadAllText(Path.Combine(commands, "SentCommands.cs")), Does.Contain("CommandRefusalText.IsProposal(reason)"));
        }

        [Test]
        public void ARefusedCommandPlaysNoSuccessSound()
        {
            Assert.That(RefusalSoundRules.CommandSounds(new Build("There is no road there.")), Is.False);
            Assert.That(RefusalSoundRules.CommandSounds(new Build()), Is.True);
        }

        [Test]
        public void ABrushHeldOverRefusedGroundSoundsAtMostTwice()
        {
            var rules = new RefusalSoundRules();
            int sounds = 0;
            for (int frame = 0; frame <= 300; frame++)
            {
                if (rules.Sounds("You may not paint here.", 100.0 + frame / 60.0)) sounds++;
            }

            Assert.That(sounds, Is.EqualTo(2));
        }

        [Test]
        public void OneRefusalSoundsOnceAndDifferentOnesNotAtOnce()
        {
            var rules = new RefusalSoundRules();
            Assert.That(rules.Sounds("Not your office's to do", 10.0), Is.True);
            Assert.That(rules.Sounds("Not your office's to do", 10.0), Is.False, "told twice, heard once");
            Assert.That(rules.Sounds("There is no road there.", 10.2), Is.False, "too soon after the last");
            Assert.That(rules.Sounds("There is no road there.", 10.7), Is.True);
            Assert.That(rules.Sounds("Not your office's to do", 11.4), Is.False, "the same text, even after another");
            Assert.That(rules.Sounds("Not your office's to do", 13.1), Is.True);
            Assert.That(rules.Sounds(null, 20.0), Is.False);
        }

        [Test]
        public void ASecondClickOnARefusedPlaceIsHeardAgain()
        {
            var rules = new RefusalSoundRules();
            const string text = "There is no road there.";
            Assert.That(rules.Sounds(text, 10.0, 600), Is.True);
            Assert.That(rules.Sounds(text, 11.0, 600), Is.False, "the button is still held");
            Assert.That(rules.Sounds(text, 11.2, 672), Is.True, "another click");
            Assert.That(rules.Sounds(text, 11.5, 690), Is.False, "clicked again too soon");
            Assert.That(rules.Sounds(text, 12.0, 690), Is.True, "and that click is still unanswered");
            Assert.That(rules.Sounds(text, 13.0, 690), Is.False);
            Assert.That(rules.Sounds(text, 15.1, 690), Is.True, "held for three seconds");
        }

        [Test]
        public void EveryInterfaceSoundHasACaller()
        {
            string root = Root();
            var toml = TomlLite.Parse(File.ReadAllText(Path.Combine(root, "Assets", "StreamingAssets", "Packages", "core.audio", "audio.toml")));
            string tests = Path.DirectorySeparatorChar + "Tests" + Path.DirectorySeparatorChar;
            string code = string.Join("\n", Directory.GetFiles(Path.Combine(root, "Assets", "OpenSquare"), "*.cs", SearchOption.AllDirectories)
                .Where(f => !f.Contains(tests))
                .Select(f => Regex.Replace(File.ReadAllText(f), @"^\s*//.*$|/\*[\s\S]*?\*/", "", RegexOptions.Multiline)));
            var unheard = new List<string>();
            foreach (string id in ((Dictionary<string, object>)toml["sounds"]).Keys.Where(k => k.StartsWith("ui.")))
            {
                // The notification sounds are named after the notice's importance.
                string called = id.StartsWith("ui.notify.") ? "\"ui.notify.\" +" : $"\"{id}\"";
                if (!code.Contains(called)) unheard.Add(id);
            }

            Assert.That(unheard, Is.Empty, "nothing plays these: " + string.Join(", ", unheard));
        }

        static string Root()
        {
            foreach (string start in new[] { TestContext.CurrentContext.TestDirectory, Directory.GetCurrentDirectory() })
            {
                for (string d = Path.GetFullPath(start); d != null; d = Path.GetDirectoryName(d))
                {
                    if (Directory.Exists(Path.Combine(d, "Assets", "StreamingAssets", "Packages")) && Directory.Exists(Path.Combine(d, "Assets", "OpenSquare")))
                    {
                        return d;
                    }
                }
            }

            Assert.Fail("the repository's root was not found");
            return null;
        }
    }
}
