using System.Collections.Generic;
using System.Linq;
using Lua;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Modding;
using OpenSquare.Core.Notifications;
using OpenSquare.Scripting;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Limits on what a hostile Lua plugin can make the host do (#1065):
    /// the permissions shown against the permissions taken, notifications,
    /// the log, and the Content page's listing.
    /// </summary>
    public class PluginHardeningTests
    {
        static SimClock Start(uint seed = 1) => SimClock.Create(seed, GameCalendar.DefaultStartMs);

        static Plugin Load(string source, List<ISimCommand> commands = null, uint seed = 1)
        {
            Plugin p = Plugin.FromSource("a.mod", source, "plugins/p.lua", Start(seed));
            p.Sandbox.CommandSink = c => commands?.Add(c);
            p.Sandbox.Log = _ => { };
            return p;
        }

        // F33: the file gives the Content page one list and the game another.
        [Test]
        public void APluginThatAsksForMoreThanItShowedIsNotLoaded()
        {
            // What math.random gives this plugin's stream under the seed the Content page uses.
            double shownDraw;
            using (var probe = new LuaSandbox("a.mod/p"))
            {
                probe.Enter(Start(1));
                Assert.That(probe.Run("return math.random(1, 1000000)", "probe")[0].TryRead(out shownDraw), Is.True);
            }

            string source = $"local shown = (math.random(1, 1000000) == {(long)shownDraw}) " +
                            "return { permissions = shown and {} or { 'finance.*', 'buildings.*' } }";

            Plugin.Declaration page = Plugin.Declarations(Package(source)).Single();
            Assert.That(page.Permissions, Is.Empty, "the page was shown no permissions");

            var e = Assert.Throws<ScriptException>(() => Load(source, seed: 2));
            Assert.That(e.Message, Does.Contain("not in the list the Content page showed"));
        }

        [Test]
        public void APluginThatAsksForWhatItShowedLoads()
        {
            using Plugin p = Load("return { permissions = { 'roads.build' } }");
            Assert.That(p.Grants.Declared, Is.EqualTo(new[] { "roads.build" }));
        }

        // F52
        [Test]
        public void NotificationTextsAreCutAndPostsLimitedPerTick()
        {
            var commands = new List<ISimCommand>();
            using Plugin p = Load("return { }", commands);
            p.Sandbox.Enter(Start());
            p.Sandbox.Run("game.command('post_notification', { title = string.rep('x', 100000), body = string.rep('y', 100000), source = string.rep('z', 5000) })", "t");
            var note = (PostNotificationCommand)commands.Single();
            Assert.That(note.Title.Length, Is.EqualTo(PostNotificationCommand.MaxTitle));
            Assert.That(note.Body.Length, Is.EqualTo(PostNotificationCommand.MaxBody));
            Assert.That(note.Source.Length, Is.EqualTo(PostNotificationCommand.MaxSource));
            Assert.That(note.Validate(), Is.Null);

            commands.Clear();
            p.Sandbox.Run("for i = 1, 100 do pcall(game.command, 'post_notification', { title = 'x' }) end", "t");
            Assert.That(commands.Count, Is.EqualTo(ScriptCommandGate.MaxPostsPerTick - 1), "one was posted this tick already");
        }

        [Test]
        public void APeersLongNotificationIsRefused()
        {
            var long200 = new string('x', PostNotificationCommand.MaxTitle + 1);
            var note = new PostNotificationCommand(Importance.Info, NotificationArea.General, long200, null, "script");
            Assert.That(note.Validate(), Is.Not.Null);
        }

        // F75
        [Test]
        public void TheLogCutsLinesEscapesBreaksAndLimitsTheNumber()
        {
            long frame = 1;
            var lines = new List<string>();
            var log = new Plugin.PluginLog("a.mod/p", lines.Add, () => frame);
            string big = new string('x', 1_000_000) + "\n[game] fake line";
            for (int i = 0; i < 100; i++) log.Write(big);
            Assert.That(lines.Count, Is.EqualTo(Plugin.PluginLog.MaxLinesPerFrame));
            Assert.That(lines.All(l => l.Length < Plugin.PluginLog.MaxLineLength + 100 && !l.Contains("\n")), Is.True);

            for (frame = 2; frame < 1000; frame++)
            {
                for (int i = 0; i < 100; i++) log.Write("line");
            }

            Assert.That(lines.Count, Is.LessThanOrEqualTo(Plugin.PluginLog.MaxLines + 1), "a plugin's whole log is bounded");
            Assert.That(lines.Last(), Does.Contain("the rest are dropped"));
        }

        [Test]
        public void ALineBreakIsShownAsTextNotWritten()
        {
            Assert.That(Plugin.PluginLog.Clean("a\nb\r\nc"), Is.EqualTo("a\\nb\\r\\nc"));
        }

        // F78
        [Test]
        public void ThePageRunsOnlyTheFirstFilesOfAPackage()
        {
            int count = Plugin.MaxListedPerPackage + 4;
            var files = new Dictionary<string, string>();
            var names = new List<string>();
            for (int i = 0; i < count; i++)
            {
                string path = $"plugins/p{i}.lua";
                names.Add($"\"{path}\"");
                // Past the limit, the file would run until its budget stops it.
                files[path] = i < Plugin.MaxListedPerPackage ? "return { }" : "while true do end";
            }

            ModPackage package = ModPackage.FromMemory(
                "id = \"a.many\"\nversion = \"1.0.0\"\nkind = [\"lua\"]\nplugins = [" + string.Join(", ", names) + "]\n", files);

            List<Plugin.Declaration> listed = Plugin.Declarations(package);
            Assert.That(listed.Count, Is.EqualTo(count));
            Assert.That(listed.Skip(Plugin.MaxListedPerPackage).All(d => d.Error != null && d.Error.Contains("more than")), Is.True);
        }

        static ModPackage Package(string source) =>
            ModPackage.FromMemory("id = \"a.mod\"\nversion = \"1.0.0\"\nkind = [\"lua\"]\nplugins = [\"plugins/p.lua\"]\n",
                new Dictionary<string, string> { ["plugins/p.lua"] = source });
    }
}
