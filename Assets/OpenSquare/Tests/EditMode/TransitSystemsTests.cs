using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Transit systems as data (issue #434): systems.toml gives what the
    /// TransitMode switches gave, a package can add or retune a system, and a
    /// broken one is reported.
    /// </summary>
    public class TransitSystemsTests
    {
        static readonly TransitMode[] s_BuiltInModes = (TransitMode[])Enum.GetValues(typeof(TransitMode));

        static readonly TransportFacilityKind[] s_Kinds = (TransportFacilityKind[])Enum.GetValues(typeof(TransportFacilityKind));

        [TearDown]
        public void BackToTheBuiltInSystems() => TransitSystems.Use(null);

        [Test]
        public void TheBaseFileGivesTheBuiltInSystems()
        {
            var errors = new List<string>();
            TransportContent c = TransportContent.LoadBase(errors);
            Assert.That(errors, Is.Empty, string.Join("\n", errors));

            List<TransitSystem> code = TransitSystems.BuiltIn();
            Assert.That(c.Systems.All.Select(s => s.Id), Is.EqualTo(code.Select(s => s.Id)), "the same systems, in the same order");
            foreach (TransitSystem fromCode in code)
            {
                TransitSystem fromFile = c.Systems.Find(fromCode.Id);
                foreach (FieldInfo f in typeof(TransitSystem).GetFields(BindingFlags.Public | BindingFlags.Instance))
                {
                    Assert.That(f.GetValue(fromFile), Is.EqualTo(f.GetValue(fromCode)), $"{fromCode.Id}.{TransportContent.SnakeCase(f.Name)}");
                }
            }

            Assert.That(c.SystemSet.All.Select(s => s.Mode), Is.EqualTo(code.Select(s => s.Mode)), "each keeps its TransitMode number");
        }

        [Test]
        public void EveryTransitModeHasItsSystem()
        {
            foreach (TransitMode mode in s_BuiltInModes)
            {
                TransitSystem s = TransitSystems.Current.Of(mode);
                Assert.That(s, Is.Not.Null, mode.ToString());
                Assert.That(s.Mode, Is.EqualTo(mode));
                Assert.That((int)mode, Is.LessThan(TransitSystems.FirstPackageCode));
            }

            Assert.That(TransitSystems.Current.All.Count, Is.EqualTo(s_BuiltInModes.Length));
        }

        /// <summary>Each system's HUD group and sub-group are the dock's Transport category and the tab that lists its mode (#419).</summary>
        [Test]
        public void EverySystemNamesItsTransportTabInTheDock()
        {
            Core.Dock.DockCatalog dock = Core.Dock.DockDefaults.Build();
            foreach (TransitSystem s in TransitSystems.BuiltIn())
            {
                Assert.That(s.HudGroup, Is.EqualTo(Core.Dock.DockDefaults.Transport), s.Id);
                Assert.That(Core.Dock.DockDefaults.TransportTabs, Does.Contain(s.HudSubgroup), s.Id);
                Core.Dock.DockPlace? place = dock.PlaceOfMode(TransportContent.KebabCase(s.Mode.ToString()));
                Assert.That(place, Is.Not.Null, s.Id);
                Assert.That(place.Value.Tab, Is.EqualTo(s.HudSubgroup), s.Id);
            }
        }

        /// <summary>The systems answer as the switches on TransitMode did before #434 (kept below as they were).</summary>
        [Test]
        public void TheSystemsGiveWhatTheSwitchesGave()
        {
            foreach (TransitMode m in s_BuiltInModes)
            {
                string at = m.ToString();
                Assert.That(TransitModes.GuidewayOf(m), Is.EqualTo(Old.GuidewayOf(m)), at);
                Assert.That(TransitModes.WalkReachMetres(m), Is.EqualTo(Old.WalkReachMetres(m)), at);
                Assert.That(TransitModes.MinLayoverSeconds(m), Is.EqualTo(Old.MinLayoverSeconds(m)), at);
                Assert.That(TransitModes.LayoverShareBp(m), Is.EqualTo(Old.GuidewayOf(m) == Guideway.Road ? 1_200 : 800), at);
                Assert.That(TransitModes.RulesetPart(m), Is.EqualTo(Old.RulesetPart(m)), at);
                Assert.That(TrainRoutes.KindOf(m), Is.EqualTo(Old.KindOf(m)), at);
                Assert.That(MovingBlock.Uses(m), Is.EqualTo(m == TransitMode.Metro), at);
                Assert.That(TransitSystems.Of(m).BikeRackSpaces, Is.EqualTo(Old.BikeRackSpaces(m)), at);
                Assert.That(OutsideLinks.CanLeaveMap(m), Is.EqualTo(m == TransitMode.Coach || m == TransitMode.CommuterRail || m == TransitMode.HeavyRail || m == TransitMode.HighSpeedRail), at);
                Assert.That(LineKinds.Name(m), Is.EqualTo(Old.Name(m)), at);
                Assert.That(TimetableOf(LineKinds.DefaultTimetable(m)), Is.EqualTo(Old.Timetable(m)), at);
                foreach (TransportFacilityKind k in s_Kinds)
                {
                    Assert.That(LineKinds.RunsFrom(m, k), Is.EqualTo(Old.RunsFrom(m, k)), $"{at} from {k}");
                }
            }

            foreach (TransportFacilityKind k in s_Kinds)
            {
                Assert.That(LineKinds.DefaultFor(k), Is.EqualTo(Old.DefaultFor(k)), k.ToString());
                Assert.That(LineKinds.AutomaticFor(k), Is.EqualTo(k == TransportFacilityKind.RailDepot ? Old.AutoRail : new[] { Old.DefaultFor(k) }), k.ToString());
            }

            Assert.That(LineKinds.All, Is.EqualTo(Old.All));
            foreach (string word in Old.Words.Keys)
            {
                Assert.That(LineKinds.TryParse(word, out TransitMode mode), Is.True, word);
                Assert.That(mode, Is.EqualTo(Old.Words[word]), word);
            }

            Assert.That(LineKinds.TryParse("High-Speed", out TransitMode hs) && hs == TransitMode.HighSpeedRail, Is.True, "any case, '-' for '_'");
            foreach (string notALineKind in new[] { "ferry", "cable_car", "funicular", "freight", "monorail", "hovercraft", "", null })
            {
                Assert.That(LineKinds.TryParse(notALineKind, out _), Is.False, notALineKind ?? "null");
            }
        }

        [Test]
        public void APackageAddsASystem()
        {
            var errors = new List<string>();
            var c = new TransportContent();
            c.AddFile("someone.trains: transport/systems.toml", @"
catalog = ""systems""

[regional_express]
name = ""Regional express line""
guideway = ""rail""
track_kind = ""heavy""
depots = [""rail-depot""]
yard = true
line_tool = true
automatic_rank = 9
aliases = [""rx""]
walk_reach_metres = 1500.0
timetable = ""intercity""
hud_group = ""transport""
hud_subgroup = ""rail""
icon = ""train-front""
line_letter = ""RX""
ruleset_network = ""rail""
ruleset_part = ""heavy""
", errors);
            c.AddFile("someone.trains: transport/depots.toml", @"
catalog = ""facilities""

[""someone.rx.depot""]
name = ""Regional express depot""
kind = ""rail-depot""
asset_id = ""someone.trains/depot""
cost_key = ""rail_depot""
width = 40.0
depth = 120.0
platform_metres = 100.0
yards = [""regional_express""]
", errors);
            Assert.That(errors, Is.Empty, string.Join("\n", errors));

            TransitSystems.Use(c.Systems.All);
            TransitSystem rx = TransitSystems.Find("regional_express");
            Assert.That((int)rx.Mode, Is.EqualTo(TransitSystems.FirstPackageCode), "the first number after the built-in ones");
            Assert.That(LineKinds.All.Last(), Is.EqualTo(rx.Mode), "offered after the base game's kinds");
            Assert.That(LineKinds.TryParse("rx", out TransitMode m) && m == rx.Mode, Is.True);
            Assert.That(TrainRoutes.KindOf(rx.Mode), Is.EqualTo(RailKind.Heavy));
            Assert.That(TransitModes.WalkReachMetres(rx.Mode), Is.EqualTo(1500f));
            Assert.That(LineKinds.Name(rx.Mode), Is.EqualTo("Regional express line"));
            Assert.That(LineKinds.RunsFrom(rx.Mode, c.Facilities.Find("someone.rx.depot")), Is.True, "its depot's yard names it");
            Assert.That(LineKinds.AutomaticFor(TransportFacilityKind.RailDepot).Last(), Is.EqualTo(rx.Mode));
            Assert.That(LineKinds.DefaultTimetable(rx.Mode).Kind, Is.EqualTo(TimetableKind.ClockFace));
            Assert.That(TransitSystems.Of(TransitMode.Metro).Id, Is.EqualTo("metro"), "the base game's keep theirs");
        }

        [Test]
        public void APackageRetunesABuiltInSystem()
        {
            var errors = new List<string>();
            var c = new TransportContent();
            c.AddFile("x.toml", "catalog = \"systems\"\n[metro]\nname = \"Metro line\"\nguideway = \"rail\"\ntrack_kind = \"metro\"\ndepots = [\"rail-depot\"]\n" +
                "yard = true\nline_tool = true\nautomatic_rank = 2\nwalk_reach_metres = 1000.0\nruleset_network = \"rail\"\nruleset_part = \"metro\"\n", errors);
            Assert.That(errors, Is.Empty, string.Join("\n", errors));

            try
            {
                TransportContent.Current = c;
                Assert.That(TransitModes.WalkReachMetres(TransitMode.Metro), Is.EqualTo(1000f));
                Assert.That(MovingBlock.Uses(TransitMode.Metro), Is.False, "the whole system is replaced: keys left out keep their defaults");
                Assert.That(LineKinds.All, Is.EqualTo(Old.All), "where it stands");
            }
            finally
            {
                TransportContent.Current = null;
            }

            Assert.That(TransitModes.WalkReachMetres(TransitMode.Metro), Is.EqualTo(900f), "null brings back the base game's");
        }

        [Test]
        public void ABrokenSystemIsReported()
        {
            var c = new TransportContent();
            var errors = new List<string>();
            c.AddFile("bad.toml", @"
catalog = ""systems""

[hover]
name = ""Hovercraft line""
guideway = ""air-cushion""

[road_train]
name = ""Road train""
guideway = ""road""
track_kind = ""heavy""

[odd]
name = ""Odd line""
guideway = ""road""
depots = [""bus-stop""]
default_at = [""rail-depot""]
timetable = ""sometimes""

[""Bad Id""]
name = ""Bad""
guideway = ""road""

[no_name]
guideway = ""road""
", errors);
            Assert.That(c.Systems.Count, Is.EqualTo(0), string.Join("\n", errors));
            Assert.That(errors.Count, Is.EqualTo(5), string.Join("\n", errors));
            Assert.That(errors[0], Does.Contain("guideway"));
            Assert.That(errors[1], Does.Contain("only a rail system has 'track_kind'"));
            Assert.That(errors[2], Does.Contain("'depots'").And.Contain("'default_at'").And.Contain("'timetable'"));

            var clash = new List<string>();
            c.AddFile("clash.toml", "catalog = \"systems\"\n[tube]\nname = \"Tube line\"\nguideway = \"rail\"\nline_tool = true\naliases = [\"subway\"]\n", clash);
            TransitSystems.Compose(c.Systems.All, clash);
            Assert.That(clash, Has.Some.Contains("\"subway\" already names metro"));
        }

        [Test]
        public void ANumberNoSystemHasGetsTheMainLineRules()
        {
            var unknown = (TransitMode)200;
            Assert.That(TransitModes.GuidewayOf(unknown), Is.EqualTo(Guideway.Rail));
            Assert.That(TransitModes.WalkReachMetres(unknown), Is.EqualTo(1200f));
            Assert.That(TrainRoutes.KindOf(unknown), Is.Null);
            Assert.That(LineKinds.RunsFrom(unknown, TransportFacilityKind.RailDepot), Is.False);
        }

        static string TimetableOf(Timetable t)
        {
            if (t == null) return "urban";
            string text = Describe(t);
            if (text == Describe(Timetable.Frequent())) return "frequent";
            if (text == Describe(Timetable.Suburban())) return "suburban";
            if (text == Describe(LineKinds.Intercity())) return "intercity";
            if (text == Describe(LineKinds.HighSpeed())) return "high-speed";
            return "?";
        }

        static string Describe(Timetable t) => t.Kind + ":" + string.Join(";", new[] { ServiceDay.Weekday, ServiceDay.Saturday, ServiceDay.Sunday }
            .Select(d => string.Join(",", t.Periods(d).Select(p => $"{p.StartMinute}-{p.EndMinute}/{p.HeadwaySeconds}"))));

        /// <summary>The switches on TransitMode as they were before issue #434.</summary>
        static class Old
        {
            public static Guideway GuidewayOf(TransitMode mode) => mode switch
            {
                TransitMode.Bus or TransitMode.Trolleybus or TransitMode.Coach => Guideway.Road,
                TransitMode.Ferry => Guideway.Water,
                TransitMode.CableCar => Guideway.Cable,
                TransitMode.Monorail => Guideway.Beam,
                _ => Guideway.Rail,
            };

            public static float WalkReachMetres(TransitMode mode) => mode switch
            {
                TransitMode.Bus or TransitMode.Trolleybus or TransitMode.Tram or TransitMode.Funicular => 500f,
                TransitMode.Coach or TransitMode.Ferry or TransitMode.CableCar => 800f,
                TransitMode.LightRail or TransitMode.Metro or TransitMode.Monorail => 900f,
                _ => 1200f,
            };

            public static int MinLayoverSeconds(TransitMode mode) => mode switch
            {
                TransitMode.Bus or TransitMode.Trolleybus or TransitMode.Tram => 180,
                TransitMode.Metro or TransitMode.LightRail or TransitMode.Monorail => 120,
                TransitMode.Coach or TransitMode.Ferry => 600,
                TransitMode.CableCar => 0,
                _ => 300,
            };

            public static RailKind? KindOf(TransitMode mode) => mode switch
            {
                TransitMode.LightRail => RailKind.LightRail,
                TransitMode.Metro => RailKind.Metro,
                TransitMode.CommuterRail => RailKind.Commuter,
                TransitMode.HeavyRail => RailKind.Heavy,
                TransitMode.HighSpeedRail => RailKind.HighSpeed,
                TransitMode.Freight => RailKind.Heavy,
                TransitMode.RackRailway => RailKind.Rack,
                TransitMode.Maglev => RailKind.Maglev,
                TransitMode.VacuumTube => RailKind.VacuumTube,
                _ => null,
            };

            public static (string network, string part) RulesetPart(TransitMode mode) => mode switch
            {
                TransitMode.Bus or TransitMode.Trolleybus => ("transit", "bus"),
                TransitMode.Coach => ("transit", "coach"),
                TransitMode.Ferry => ("transit", "ferry"),
                TransitMode.CableCar => ("transit", "cable"),
                TransitMode.Tram => ("rail", "tram"),
                TransitMode.Funicular => ("rail", "funicular"),
                TransitMode.LightRail or TransitMode.Monorail => ("rail", "light_rail"),
                TransitMode.Metro => ("rail", "metro"),
                TransitMode.CommuterRail => ("rail", "commuter"),
                TransitMode.HighSpeedRail => ("rail", "high_speed"),
                _ => KindOf(mode) is RailKind kind && kind != RailKind.Heavy ? RailRules.RulesetPart(kind) : ("rail", "heavy"),
            };

            public static int BikeRackSpaces(TransitMode mode) => mode switch
            {
                TransitMode.CommuterRail or TransitMode.HeavyRail or TransitMode.HighSpeedRail => 80,
                TransitMode.Metro => 40,
                TransitMode.Tram or TransitMode.LightRail or TransitMode.Ferry => 20,
                _ => 0,
            };

            public static string Timetable(TransitMode mode) => mode switch
            {
                TransitMode.Metro => "frequent",
                TransitMode.CommuterRail => "suburban",
                TransitMode.HeavyRail or TransitMode.Coach => "intercity",
                TransitMode.HighSpeedRail or TransitMode.Maglev or TransitMode.VacuumTube => "high-speed",
                TransitMode.RackRailway => "suburban",
                _ => "urban",
            };

            public static string Name(TransitMode mode) => mode switch
            {
                TransitMode.Bus => "Bus line",
                TransitMode.Trolleybus => "Trolleybus line",
                TransitMode.Coach => "Coach line",
                TransitMode.Tram => "Tram line",
                TransitMode.LightRail => "Light rail line",
                TransitMode.Metro => "Metro line",
                TransitMode.CommuterRail => "Commuter rail line",
                TransitMode.HeavyRail => "Intercity line",
                TransitMode.HighSpeedRail => "High-speed line",
                TransitMode.Ferry => "Ferry line",
                TransitMode.Funicular => "Funicular",
                TransitMode.Freight => "Freight train service",
                TransitMode.Monorail => "Monorail line",
                TransitMode.RackRailway => "Rack railway line",
                TransitMode.Maglev => "Maglev line",
                TransitMode.VacuumTube => "Vacuum tube line",
                _ => "Cable car line",
            };

            public static TransitMode DefaultFor(TransportFacilityKind depot) => depot switch
            {
                TransportFacilityKind.RailDepot => TransitMode.CommuterRail,
                TransportFacilityKind.TramDepot => TransitMode.Tram,
                TransportFacilityKind.CoachTerminal => TransitMode.Coach,
                _ => TransitMode.Bus,
            };

            public static bool RunsFrom(TransitMode mode, TransportFacilityKind depot) => depot switch
            {
                TransportFacilityKind.TramDepot => mode == TransitMode.Tram,
                TransportFacilityKind.RailDepot => KindOf(mode) != null,
                TransportFacilityKind.BusDepot => GuidewayOf(mode) == Guideway.Road,
                TransportFacilityKind.CoachTerminal => mode == TransitMode.Coach,
                _ => false,
            };

            public static readonly TransitMode[] All =
            {
                TransitMode.Bus, TransitMode.Trolleybus, TransitMode.Coach, TransitMode.Tram,
                TransitMode.LightRail, TransitMode.Metro, TransitMode.CommuterRail, TransitMode.HeavyRail, TransitMode.HighSpeedRail,
                TransitMode.RackRailway, TransitMode.Maglev, TransitMode.VacuumTube,
            };

            public static readonly TransitMode[] AutoRail =
            {
                TransitMode.CommuterRail, TransitMode.Metro, TransitMode.HeavyRail, TransitMode.HighSpeedRail, TransitMode.LightRail,
                TransitMode.RackRailway, TransitMode.Maglev, TransitMode.VacuumTube,
            };

            public static readonly Dictionary<string, TransitMode> Words = new Dictionary<string, TransitMode>
            {
                ["bus"] = TransitMode.Bus, ["trolleybus"] = TransitMode.Trolleybus, ["trolley"] = TransitMode.Trolleybus, ["coach"] = TransitMode.Coach,
                ["tram"] = TransitMode.Tram, ["light_rail"] = TransitMode.LightRail, ["lightrail"] = TransitMode.LightRail, ["lrt"] = TransitMode.LightRail,
                ["metro"] = TransitMode.Metro, ["subway"] = TransitMode.Metro, ["underground"] = TransitMode.Metro,
                ["commuter"] = TransitMode.CommuterRail, ["commuter_rail"] = TransitMode.CommuterRail, ["suburban"] = TransitMode.CommuterRail, ["regional"] = TransitMode.CommuterRail,
                ["intercity"] = TransitMode.HeavyRail, ["heavy"] = TransitMode.HeavyRail, ["main_line"] = TransitMode.HeavyRail, ["mainline"] = TransitMode.HeavyRail, ["ic"] = TransitMode.HeavyRail,
                ["high_speed"] = TransitMode.HighSpeedRail, ["highspeed"] = TransitMode.HighSpeedRail, ["hs"] = TransitMode.HighSpeedRail, ["hsr"] = TransitMode.HighSpeedRail,
                ["rack"] = TransitMode.RackRailway, ["cog"] = TransitMode.RackRailway, ["rack_railway"] = TransitMode.RackRailway, ["cog_railway"] = TransitMode.RackRailway,
                ["maglev"] = TransitMode.Maglev, ["vacuum_tube"] = TransitMode.VacuumTube, ["vacuumtube"] = TransitMode.VacuumTube, ["hyperloop"] = TransitMode.VacuumTube,
            };
        }
    }
}
