using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The mixer file is edited as text, so its links are checked as text: this
    /// runs without Unity (#1933). Whether Unity takes the file is AudioTests' part.
    /// </summary>
    public class MixerFileTests
    {
        const string NoGuid = "00000000000000000000000000000000";

        static string Read()
        {
            foreach (string start in new[] { TestContext.CurrentContext.TestDirectory, Directory.GetCurrentDirectory() })
            {
                for (string d = Path.GetFullPath(start); d != null; d = Path.GetDirectoryName(d))
                {
                    string path = Path.Combine(d, "Assets", "OpenSquare", "Resources", "Audio", "GameMixer.mixer");
                    if (File.Exists(path)) return File.ReadAllText(path).Replace("\r\n", "\n");
                }
            }

            Assert.Fail("GameMixer.mixer not found.");
            return null;
        }

        /// <summary>The objects of the file by their file id.</summary>
        static Dictionary<string, string> Objects(string file) =>
            Regex.Matches(file, @"^--- !u!\d+ &(-?\d+)\n((?:(?!--- ).*(?:\n|$))*)", RegexOptions.Multiline).Cast<Match>()
                .ToDictionary(m => m.Groups[1].Value, m => m.Groups[2].Value); // throws on an id used twice

        static string One(string text, string pattern)
        {
            MatchCollection found = Regex.Matches(text, pattern, RegexOptions.Multiline);
            Assert.That(found.Count, Is.EqualTo(1), pattern);
            return found[0].Groups[1].Value;
        }

        static string[] Ids(string text, string list)
        {
            string block = Regex.Match(text, @"^  " + list + @":\n((?:  - .*\n)*)", RegexOptions.Multiline).Groups[1].Value;
            return Regex.Matches(block, @"fileID: (-?\d+)").Cast<Match>().Select(m => m.Groups[1].Value).ToArray();
        }

        static Dictionary<string, float> Snapshot(string file) =>
            Regex.Matches(file, @"^    ([0-9a-f]{32}): (\S+)$", RegexOptions.Multiline).Cast<Match>()
                .ToDictionary(m => m.Groups[1].Value, m => float.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture));

        /// <summary>Every number that can be set: volumes and pitches of groups, mix levels and parameters of effects.</summary>
        static List<string> Settable(string file) =>
            Regex.Matches(file, @"^\s+(?:m_Volume|m_Pitch|m_MixLevel|m_GUID): ([0-9a-f]{32})$", RegexOptions.Multiline).Cast<Match>()
                .Select(m => m.Groups[1].Value).Where(g => g != NoGuid).ToList();

        [Test]
        public void EveryLinkInTheMixerFileLeadsSomewhere()
        {
            string file = Read();
            Dictionary<string, string> objects = Objects(file);
            foreach (Match link in Regex.Matches(file, @"fileID: (-?\d+)"))
            {
                string id = link.Groups[1].Value;
                Assert.That(id == "0" || objects.ContainsKey(id), $"nothing has the id {id}");
            }

            // Each effect belongs to one group, and each group but Master to one parent.
            List<string> effects = objects.Where(o => o.Value.StartsWith("AudioMixerEffectController:")).Select(o => o.Key).ToList();
            List<string> groups = objects.Where(o => o.Value.StartsWith("AudioMixerGroupController:")).Select(o => o.Key).ToList();
            Assert.That(groups.SelectMany(g => Ids(objects[g], "m_Effects")), Is.EquivalentTo(effects));
            string master = One(file, @"^  m_MasterGroup: \{fileID: (\d+)\}");
            Assert.That(groups.SelectMany(g => Ids(objects[g], "m_Children")).Append(master), Is.EquivalentTo(groups));
        }

        [Test]
        public void EveryNumberOfTheMixerHasItsOwnId()
        {
            string file = Read();
            List<string> settable = Settable(file);
            List<string> all = settable.Concat(Regex.Matches(file, @"^  (?:m_GroupID|m_EffectID|m_SnapshotID): ([0-9a-f]{32})$", RegexOptions.Multiline)
                .Cast<Match>().Select(m => m.Groups[1].Value)).ToList();
            Assert.That(all, Is.Unique);

            Dictionary<string, string> exposed = Regex.Matches(file, @"^  - guid: ([0-9a-f]{32})\n    name: (\w+)$", RegexOptions.Multiline).Cast<Match>()
                .ToDictionary(m => m.Groups[2].Value, m => m.Groups[1].Value);
            Assert.That(exposed.Keys, Is.EquivalentTo(new[]
                { "MasterVolume", "EffectsVolume", "AmbienceVolume", "InterfaceVolume", "MusicVolume", "WorldVolume", "WorldLowpass" }));
            foreach (string guid in exposed.Values.Concat(Snapshot(file).Keys)) Assert.That(settable, Has.Member(guid));
        }

        [Test]
        public void ACompressorIsTheLastThingTheWholeMixGoesThrough()
        {
            string file = Read();
            Dictionary<string, string> objects = Objects(file);
            string master = objects[One(file, @"^  m_MasterGroup: \{fileID: (\d+)\}")];
            string[] effects = Ids(master, "m_Effects").Select(id => One(objects[id], "^  m_EffectName: (.+)$")).ToArray();
            Assert.That(effects, Is.EqualTo(new[] { "Attenuation", "Compressor" }), "after the master volume, so a quiet game is not squeezed");

            string compressor = objects[Ids(master, "m_Effects").Last()];
            Assert.That(One(compressor, "^  m_Bypass: (.)$"), Is.EqualTo("0"));
            Dictionary<string, string> parameters = Regex.Matches(compressor, @"m_ParameterName: (.+)\n    m_GUID: (\w+)").Cast<Match>()
                .ToDictionary(m => m.Groups[1].Value, m => m.Groups[2].Value);
            Dictionary<string, float> snapshot = Snapshot(file);

            // The names and ranges of Unity's manual, page Audio Compressor.
            Assert.That(parameters.Keys, Is.EquivalentTo(new[] { "Threshold", "Attack", "Release", "Make up gain" }));
            Assert.That(snapshot[parameters["Threshold"]], Is.InRange(-12f, -3f));
            Assert.That(snapshot[parameters["Attack"]], Is.InRange(10f, 20f));
            Assert.That(snapshot[parameters["Release"]], Is.InRange(20f, 1000f));
            Assert.That(snapshot[parameters["Make up gain"]], Is.EqualTo(0f));
        }
    }
}
