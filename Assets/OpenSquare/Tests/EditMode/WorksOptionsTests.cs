using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using OpenSquare.Core.Air;
using OpenSquare.Core.Dock;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The settings of the airport, heliport, seaplane, robotaxi, wall and canal tools show only while a tool that
    /// reads them is in hand (issue #1719, <see cref="WorksOptions"/>). The tools and options there are come from
    /// the HUD's own source (<c>PathToolsHud*.cs</c>) and the catalogues, so a new one cannot be forgotten here.
    /// </summary>
    public class WorksOptionsTests
    {
        const string A = "transport.airport.";

        /// <summary>What every airport tool shows, for it only looks at an airport.</summary>
        static readonly string[] s_Looks =
        {
            A + "option.inside", A + "staff.operator", A + "staff.handler", A + "staff.atc", A + "staff.shops", A + "staff.cargo", A + "staff.fuel", A + "staff.tenant", A + "staff.border",
        };

        static string HudFolder()
        {
            foreach (string start in new[] { TestContext.CurrentContext.TestDirectory, Directory.GetCurrentDirectory() })
            {
                for (string d = start; d != null; d = Path.GetDirectoryName(d))
                {
                    string candidate = Path.Combine(d, "Assets", "OpenSquare", "UI", "Hud");
                    if (Directory.Exists(candidate)) return candidate;
                }
            }

            throw new DirectoryNotFoundException("Assets/OpenSquare/UI/Hud");
        }

        static string Source() => string.Join("\n", Directory.GetFiles(HudFolder(), "PathToolsHud*.cs").Append(Path.Combine(HudFolder(), "AirportEmployers.cs")).Select(File.ReadAllText));

        static IEnumerable<string> Found(string source, string pattern) => Regex.Matches(source, pattern).Cast<Match>().Select(m => m.Groups[1].Value);

        /// <summary>The ids of the options the HUD registers through WorksOption.</summary>
        static HashSet<string> Registered()
        {
            string source = Source();
            var ids = new HashSet<string>(Found(source, @"\bWorksOption\(group, ""[^""]+"", [^""]+, ""([^""]+[^"".])"""));
            ids.UnionWith(Found(source, @"\bGradeOption\(group, \d+, ""([^""]+)""").Select(id => A + "option." + id));
            ids.UnionWith(Found(source, @"\bStaffOption\(group, AirportEmployer\.(\w+)").Select(e => A + "staff." + e.ToLowerInvariant()));
            return ids;
        }

        /// <summary>The ids of the tools there are.</summary>
        static HashSet<string> Tools()
        {
            string source = Source();
            var ids = new HashSet<string>(Found(source, @"""((?:transport|waterworks)\.[a-z0-9.-]*[a-z0-9])""").Where(id => !id.Contains(".option.")));
            ids.UnionWith(Found(source, @"\bCargo(?:Placed)?Tool\(""([a-z]+)""").Select(id => A + "cargo-" + id));
            ids.UnionWith(Found(source, @"PickSpec\(CargoPrefix \+ ""([a-z]+)""").Select(id => A + "cargo-" + id));
            ids.UnionWith(AirportPlacing.Buildings.Select(b => A + b.Id));
            ids.UnionWith(AtcPlacing.Aids.Select(a => A + a.Id));
            ids.UnionWith(AirportPresets.All.Select(p => A + "preset." + p.Id));
            ids.UnionWith(AirportPresets.Heliports.Select(p => "transport.heli.port." + p.Id));
            ids.UnionWith(SeaplanePresets.All.Select(p => "transport.sea.preset." + p.Id));
            ids.UnionWith(Airports.Types.Select(t => "transport." + t.Id));
            ids.UnionWith(Funiculars.Types.Select(t => "transport." + t.Id));
            ids.UnionWith(MonorailCatalog.Types.Select(t => "transport." + t.Id));
            ids.UnionWith(StreetLifts.Types.Select(t => "transport." + t.Id));
            ids.UnionWith(Enum.GetNames(typeof(WallKind)).Select(k => "waterworks.wall." + k.ToLowerInvariant()));
            ids.UnionWith(Enum.GetNames(typeof(CanalUse)).Select(k => "waterworks.canal." + k.ToLowerInvariant()));
            return ids;
        }

        static bool IsAirportType(string tool) => Airports.Types.Any(t => "transport." + t.Id == tool);

        static bool IsAirportTool(string tool) => tool.StartsWith(A, StringComparison.Ordinal) || IsAirportType(tool);

        static string[] Shown(string tool) => WorksOptions.All.Where(o => WorksOptions.Reads(o, tool)).ToArray();

        [Test]
        public void EveryOptionTheHudRegistersIsListedAndNoOther() => Assert.That(WorksOptions.All, Is.EquivalentTo(Registered()));

        [Test]
        public void AnOptionNotListedIsRefused() => Assert.Throws<ArgumentException>(() => WorksOptions.ToolsOf(A + "option.nobody-reads"));

        [Test]
        public void AToolOfAnotherKindShowsNoAirportOption()
        {
            string[] others = Tools().Where(t => !IsAirportTool(t)).ToArray();
            Assert.That(others, Does.Contain("transport.monorail.depot"));
            foreach (string id in MonorailCatalog.Types.Select(t => t.Id).Concat(Funiculars.Types.Select(t => t.Id))) Assert.That(others, Does.Contain("transport." + id));
            foreach (string tool in others) Assert.That(Shown(tool).Where(o => o.StartsWith(A, StringComparison.Ordinal)), Is.Empty, tool);
            foreach (string option in WorksOptions.All)
            {
                Assert.That(WorksOptions.Reads(option, null), Is.False, option + " with nothing in hand");
                Assert.That(WorksOptions.Reads(option, "transport.bus.line"), Is.False, option + " with another tool in hand");
            }
        }

        [Test]
        public void EveryToolListedExists()
        {
            HashSet<string> tools = Tools();
            foreach (string option in WorksOptions.All)
            {
                foreach (string t in WorksOptions.ToolsOf(option))
                {
                    if (t == WorksOptions.AirportTypes) Assert.That(Airports.Types, Is.Not.Empty);
                    else if (t.EndsWith("*", StringComparison.Ordinal)) Assert.That(tools.Any(id => id.StartsWith(t.TrimEnd('*'), StringComparison.Ordinal)), Is.True, option + ": " + t);
                    else Assert.That(tools, Does.Contain(t), option);
                }
            }
        }

        /// <summary>What each airport tool reads besides what all of them show; one not named here reads nothing.</summary>
        static readonly Dictionary<string, string[]> s_Reads = new Dictionary<string, string[]>
        {
            ["runway"] = new[] { "letter", "level", "runway-approach", "runway-use" },
            ["taxiway"] = new[] { "letter", "level" },
            ["stand"] = new[] { "letter", "level", "stand" },
            ["hall"] = new[] { "international", "levels" },
            ["satellite"] = new[] { "levels" },
            ["car-park"] = new[] { "levels" },
            ["processors"] = new[] { "processor", "step" },
            ["pier"] = new[] { "letter" },
            ["gate"] = new[] { "letter" },
            ["bus-gate"] = new[] { "letter" },
            ["deicing"] = new[] { "letter" },
            ["connector"] = new[] { "connector" },
            ["support"] = new[] { "support" },
            ["tower"] = new[] { "tower" },
            ["firestation"] = new[] { "firestation" },
            ["fuelfarm"] = new[] { "fuelfarm" },
            ["bowserbay"] = new[] { "bowserbay" },
            ["windsock"] = new[] { "windsock" },
            ["lights"] = new[] { "lights" },
            ["rvr"] = new[] { "rvr" },
            ["restricted"] = new[] { "restricted-kind", "restricted-top" },
            ["gse-yard"] = new[] { "yard-electric" },
            ["service-road"] = new[] { "road-lanes" },
            ["cargo-shed"] = new[] { "level" },
            ["cargo-sort"] = new[] { "level" },
            ["cargo-mail"] = new[] { "level" },
            ["cargo-docks"] = new[] { "level" },
            ["cargo-yard"] = new[] { "level" },
            ["cargo-stand"] = new[] { "letter", "level" },
        };

        [Test]
        public void EachAirportToolShowsWhatItReads()
        {
            HashSet<string> tools = Tools();
            foreach (string named in s_Reads.Keys) Assert.That(tools, Does.Contain(A + named));
            foreach (string tool in tools.Where(IsAirportTool))
            {
                string[] reads = IsAirportType(tool) ? new[] { "side" }
                    : tool.StartsWith(A + "preset.", StringComparison.Ordinal) ? new[] { "level", "side" }
                    : s_Reads.TryGetValue(tool.Substring(A.Length), out string[] own) ? own : Array.Empty<string>();
                Assert.That(Shown(tool), Is.EquivalentTo(reads.Select(o => A + "option." + o).Concat(s_Looks)), tool);
            }
        }

        [TestCase("cargo-shed", AirportPartKind.CargoShed)]
        [TestCase("cargo-sort", AirportPartKind.SortHub)]
        [TestCase("cargo-mail", AirportPartKind.MailCentre)]
        [TestCase("cargo-docks", AirportPartKind.TruckDocks)]
        [TestCase("cargo-yard", AirportPartKind.LorryYard)]
        [TestCase("cargo-highbay", AirportPartKind.HighBay)]
        [TestCase("fuelfarm", AirportPartKind.FuelFarm)]
        [TestCase("hall", AirportPartKind.ProcessorHall)]
        public void LevellingIsOfferedWhereTheGroundsSlopeCanRefuse(string tool, AirportPartKind kind) =>
            Assert.That(WorksOptions.Reads(A + "option.level", A + tool), Is.EqualTo(AirportCargoPlacing.SlopeLimitPct(kind) > 0));

        [TestCase("transport.heli.part.pad", "transport.heli.option.length transport.heli.option.paths transport.heli.option.vertiport transport.heli.option.cap")]
        [TestCase("transport.heli.part.stand", "transport.heli.option.length")]
        [TestCase("transport.heli.part.charger", "transport.heli.option.charger")]
        [TestCase("transport.heli.part.path", "")]
        [TestCase("transport.heli.corridor", "")]
        [TestCase("transport.sea.preset.any", "transport.sea.option.side")]
        [TestCase("transport.sea.lane", "transport.sea.option.craft")]
        [TestCase("transport.sea.berth", "transport.sea.option.span")]
        [TestCase("transport.sea.ramp", "")]
        [TestCase("transport.robotaxi.area.draw", "transport.robotaxi.option.service")]
        [TestCase("transport.robotaxi.area.paint", "transport.robotaxi.option.service")]
        [TestCase("transport.robotaxi.area.erase", "transport.robotaxi.option.service")]
        [TestCase("transport.robotaxi.area.whole", "transport.robotaxi.option.service")]
        [TestCase("waterworks.wall.floodwall", "waterworks.option.height")]
        [TestCase("waterworks.wall.levee", "waterworks.option.height")]
        [TestCase("waterworks.wall.quay", "waterworks.option.quay")]
        [TestCase("waterworks.wall.retaining", "waterworks.option.retain")]
        [TestCase("waterworks.canal.navigation", "waterworks.option.width waterworks.option.depth waterworks.option.banks")]
        [TestCase("waterworks.canal.stormchannel", "waterworks.option.width waterworks.option.depth waterworks.option.banks")]
        [TestCase("waterworks.canal.reshape", "waterworks.option.width waterworks.option.depth")]
        [TestCase("waterworks.gate.add", "")]
        public void TheOtherToolsShowWhatTheyRead(string tool, string options) =>
            Assert.That(Shown(tool), Is.EquivalentTo(options.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)));
    }
}
