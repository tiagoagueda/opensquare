using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;
using NUnit.Framework;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Roads.Osm;
using OpenSquare.Core.Transit;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Guided tram lines OpenStreetMap does not tag, known by the ruleset's list (#1282), and guided track of
    /// its own off the street (#1283). The ways are made up, with the tags the real lines' ways had on
    /// 19 Dec 2026. Free of Unity.
    /// </summary>
    public class GuidedLineTests
    {
        const string T5 = "railway=tram|name=Tram T5|description=Ligne 5 du Tramway d'Île de France|electrified=contact_line|frequency=0|voltage=750|operator=RATP|oneway=yes|surface=concrete:lanes";
        const string T6Yard = "railway=tram|ref=T6|operator=RATP|service=yard|electrified=contact_line|voltage=750";
        const string T8 = "railway=tram|name=Tram T8|gauge=1435|electrified=contact_line|voltage=750|operator=RATP";
        const string Clermont = "railway=tram|operator=T2C|electrified=contact_line|frequency=0|voltage=750";
        const string Ayacucho = "railway=tram|name=Tranvía de Ayacucho|electrified=contact_line|surface=concrete|bicycle=yes|foot=yes";

        [TearDown]
        public void TearDown()
        {
            RailRules.Current = null;
            RailPresets.ResetToBuiltIn();
        }

        static Dictionary<string, string> Tags(string text) => text.Split('|').Select(t => t.Split(new[] { '=' }, 2)).ToDictionary(t => t[0], t => t[1]);

        static string Found(string tags, double lat, double lon) => GuidedLines.Find(GuidedLines.Default(), Tags(tags), lat, lon)?.Key;

        [Test]
        public void TheKnownLinesAreFoundByTheirPlaceAndTags()
        {
            Assert.That(Found(T5, 48.9768, 2.3912), Is.EqualTo("paris_t5"), "by the number in its name");
            Assert.That(Found("railway=tram|name=Tram T5 - Voies d'accès au SMR de Pierrefite|operator=RATP", 48.9593, 2.3638), Is.EqualTo("paris_t5"), "its depot's ways");
            Assert.That(Found(T6Yard, 48.7777, 2.1974), Is.EqualTo("paris_t6"), "by its ref");
            Assert.That(Found(Clermont, 45.8158, 3.116), Is.EqualTo("clermont_ferrand_a"), "a nameless way of the operator that runs no other tram");
            Assert.That(Found(Clermont + "|highway=living_street|name=Rue du Creux de la Chaux", 45.79, 3.11), Is.EqualTo("clermont_ferrand_a"), "a street the line runs in");
            Assert.That(Found(Ayacucho, 6.243, -75.556), Is.EqualTo("medellin_ayacucho"));
        }

        [Test]
        public void ASteelLineNearbyOrTheSameNumberElsewhereIsNot()
        {
            Assert.That(Found(T8, 48.9471, 2.3560), Is.Null, "T8 beside T5 in Saint-Denis");
            Assert.That(Found("railway=tram|operator=RATP|service=yard", 48.9582, 2.3580), Is.Null, "a nameless RATP way may be T8's");
            Assert.That(Found(T5 + "|gauge=1435", 48.9768, 2.3912), Is.Null, "a way with a gauge has rails");
            Assert.That(Found(T5 + "|guide_rail=no", 48.9768, 2.3912), Is.Null, "its own tag says");
            Assert.That(Found(T5, 48.8230, 2.2570), Is.Null, "a T5 outside its place");
            Assert.That(Found("railway=tram|name=Tram 5|ref=5", 48.9768, 2.3912), Is.Null);
            Assert.That(Found("railway=tram|name=Tram T51", 48.9768, 2.3912), Is.Null, "a longer number");
            Assert.That(Found("highway=primary|railway=tram|ref=T5", 48.9768, 2.3912), Is.Null, "a road's number is the road's");
            Assert.That(Found(T5.Replace("railway=tram", "railway=subway"), 48.9768, 2.3912), Is.Null);
            Assert.That(GuidedLines.Find(null, Tags(T5), 48.9768, 2.3912), Is.Null);
        }

        [Test]
        public void TheRulesCarryTheListAndALineCanBeTakenOut()
        {
            RailRules rules = RailRules.Default();
            Assert.That(rules.KnownGuidedLines.Select(l => l.Key), Is.EquivalentTo(new[] { "paris_t5", "paris_t6", "clermont_ferrand_a", "medellin_ayacucho" }));
            Assert.That(rules.Clone().KnownGuidedLines.Count, Is.EqualTo(4), "a country's copy keeps them");
            GuidedLine off = rules.KnownGuidedLines[0].Clone();
            off.Enabled = false;
            Assert.That(GuidedLines.Find(new[] { off }, Tags(T5), 48.9768, 2.3912), Is.Null);
        }

        // ---------------------------------------------------------------- the import

        /// <summary>A street 400 m long north to south and tram ways beside it, each so many degrees of longitude east of it.</summary>
        static OsmStreetNetwork Import(double lat, double lon, bool street, params (double east, string tags)[] trams)
        {
            var osm = new StringBuilder("<osm version=\"0.6\">");
            int id = 1;
            void Way(double east, string tags)
            {
                string N(double d) => d.ToString("R", CultureInfo.InvariantCulture);
                osm.Append($"<node id=\"{id}\" lat=\"{N(lat - 0.0018)}\" lon=\"{N(lon + east)}\"/><node id=\"{id + 1}\" lat=\"{N(lat + 0.0018)}\" lon=\"{N(lon + east)}\"/>");
                osm.Append($"<way id=\"{id}\"><nd ref=\"{id}\"/><nd ref=\"{id + 1}\"/>");
                foreach (KeyValuePair<string, string> t in Tags(tags)) osm.Append($"<tag k=\"{t.Key}\" v=\"{t.Value.Replace("'", "&apos;")}\"/>");
                osm.Append("</way>");
                id += 2;
            }

            if (street) Way(0, "highway=tertiary|name=Avenue");
            foreach ((double east, string tags) in trams) Way(east, tags);
            osm.Append("</osm>");
            RailRules.Current = RailRules.Default();
            return OsmStreetNetwork.Read(new MemoryStream(Encoding.UTF8.GetBytes(osm.ToString())), lat, lon, new Vector2(-5000, -5000), new Vector2(5000, 5000), false,
                new OsmStreetOptions { RailRules = RailRules.Default(), Railways = true });
        }

        [Test]
        public void T5InAStreetGivesItACentralRailAndT8DoesNot()
        {
            OsmStreetNetwork t5 = Import(48.96, 2.36, true, (0.00002, T5));
            OsmStreetProfile avenue = t5.Pieces.Single(p => p.Profile.Name == "Avenue").Profile;
            Assert.That(avenue.Tram && avenue.TramCentralRail, Is.True);
            Assert.That(t5.KnownGuidedWays, Is.EqualTo(1));
            CrossSection section = OsmStreetSections.Make(avenue);
            Assert.That(section.TrackGaugeMm, Is.EqualTo(CentralRail.GaugeMm));
            Assert.That(section.Validate(), Is.Empty);

            OsmStreetNetwork t8 = Import(48.96, 2.36, true, (0.00002, T8));
            avenue = t8.Pieces.Single(p => p.Profile.Name == "Avenue").Profile;
            Assert.That(avenue.Tram, Is.True);
            Assert.That(avenue.TramCentralRail, Is.False);
            Assert.That(t8.KnownGuidedWays, Is.Zero);
        }

        [Test]
        public void AGuidedLineOffTheStreetIsLaidWithACentralRailInItsTwoTracks()
        {
            // Two one-way tracks 3 m apart, as T6's are drawn, and no street near.
            OsmStreetNetwork t6 = Import(48.79, 2.23, false, (0, T5.Replace("T5", "T6")), (0.00004, T5.Replace("T5", "T6")));
            OsmStreetPiece piece = t6.Pieces.Single();
            RailCrossSection rail = piece.Profile.Rail;
            Assert.That(rail, Is.Not.Null);
            Assert.That(rail.HasCentralRail, Is.True);
            Assert.That(rail.TrackCount, Is.EqualTo(2), "folded into one line, its central rail kept");
            Assert.That(rail.Electrification, Is.EqualTo(Electrification.Overhead));
            Assert.That(RailPresets.Get(rail.Id), Is.Not.Null, "a preset the save finds again");
            CrossSection laid = new OsmStreetSections().For(piece.Profile);
            Assert.That(laid.Network, Is.EqualTo(TrackNetwork.Tram), "tram track, where guided trams run and tram stops stand (#1327)");
            Assert.That(laid.TrackGaugeMm, Is.EqualTo(CentralRail.GaugeMm));
            Assert.That(laid.Lanes.Count(l => l.Type == LaneType.LightRail && l.Surface == Surface.Concrete), Is.EqualTo(2), "its surface tag");
            Assert.That(laid.Validate(), Is.Empty);

            // A steel line beside a guided one stays a line of its own.
            OsmStreetNetwork both = Import(48.79, 2.23, false, (0, T5.Replace("T5", "T6")), (0.00004, T8));
            Assert.That(both.Pieces.Count(p => p.Profile.Rail.HasCentralRail), Is.EqualTo(1));
            Assert.That(both.Pieces.Count(p => p.Profile.Rail.GaugeMm == RailRules.StandardGaugeMm), Is.EqualTo(1));
        }

        [Test]
        public void ADualCarriagewayKeepsTheGuideRailTaggedOnEitherSide([Values(0, 1)] int tagged)
        {
            // Two one-way carriageways 12 m apart, the tram in one of them.
            string Side(int i, int south)
            {
                string a = south == 0 ? "1" : "4", b = south == 0 ? "2" : "3";
                return "<way id=\"" + (i + 10) + "\"><nd ref=\"" + a + "\"/><nd ref=\"" + b + "\"/><tag k=\"highway\" v=\"secondary\"/><tag k=\"name\" v=\"Boulevard\"/>" +
                       "<tag k=\"oneway\" v=\"yes\"/><tag k=\"lanes\" v=\"2\"/>" +
                       (i == tagged ? "<tag k=\"railway\" v=\"tram\"/><tag k=\"guide_rail\" v=\"centre\"/>" : string.Empty) + "</way>";
            }

            string osm = "<osm version=\"0.6\"><node id=\"1\" lat=\"-0.002\" lon=\"0.00011\"/><node id=\"2\" lat=\"0.002\" lon=\"0.00011\"/>" +
                         "<node id=\"3\" lat=\"-0.002\" lon=\"0\"/><node id=\"4\" lat=\"0.002\" lon=\"0\"/>" + Side(0, 0) + Side(1, 1) + "</osm>";
            OsmStreetNetwork n = OsmStreetNetwork.Read(new MemoryStream(Encoding.UTF8.GetBytes(osm)), 0, 0, new Vector2(-5000, -5000), new Vector2(5000, 5000), false,
                new OsmStreetOptions { RailRules = RailRules.Default(), Railways = true });
            OsmStreetProfile street = n.Pieces.Single().Profile;
            Assert.That(street.Lanes.Any(l => l.Type == LaneType.Median), Is.True, "one street with a central reserve");
            Assert.That(street.Tram && street.TramCentralRail, Is.True);
        }

        // ---------------------------------------------------------------- track of its own (#1283)

        /// <summary>The network audit warned at every joint of Paris T5: two guide rails meeting are no gauge mismatch (#1307).</summary>
        [Test]
        public void GuideRailsShareAGaugeAndASecondGaugeOfNoneDoesNot()
        {
            RailCrossSection Rail(int gauge, int second = 0) => new RailCrossSection
            {
                Kind = RailKind.LightRail,
                Strips = { new RailStrip(RailStripType.Track, 3.2f, TrackDirection.Forward, TrackRole.Main, gauge, second) }
            };
            RailCrossSection guided = Rail(CentralRail.GaugeMm), standard = Rail(1435), iberian = Rail(1668), dual = Rail(1668, 1435);
            Assert.That(guided.SharesGauge(guided), Is.True);
            Assert.That(guided.SharesGauge(standard) || standard.SharesGauge(guided), Is.False);
            Assert.That(guided.SharesGauge(dual) || dual.SharesGauge(guided), Is.False);
            Assert.That(dual.SharesGauge(standard) && standard.SharesGauge(dual) && iberian.SharesGauge(dual), Is.True);
            Assert.That(standard.SharesGauge(iberian), Is.False);
        }

        [Test]
        public void LightRailHasACentralRailFormAndNoOtherKindHas()
        {
            RailRules.Current = RailRules.Default();
            RailRules rules = RailRules.Current;
            RailCrossSection rail = RailPresets.Compose(RailKind.LightRail, 2, Electrification.Overhead, rules, CentralRail.GaugeMm);
            Assert.That(rail.HasCentralRail, Is.True);
            Assert.That(rail.Validate(rules), Is.Empty);
            Assert.That(rail.Id, Does.EndWith("-central"));
            Assert.That(RailPresets.Ids, Has.Member(rail.Id), "offered");
            Assert.That(rail.Strips.Where(s => s.IsTrack).Sum(s => s.Width), Is.EqualTo(CentralRail.DoubleTrackMetres).Within(1e-4f));
            Assert.That(rail.SpeedLimit, Is.EqualTo(RailPresets.Compose(RailKind.LightRail, 2, Electrification.Overhead, rules).SpeedLimit), "not a narrow gauge's limit");
            CrossSection laid = RailSections.FromRail(rail);
            Assert.That(laid.Validate(), Is.Empty);
            Assert.That(laid.Lanes.Where(l => l.Type == LaneType.Rail).All(l => l.Surface == Surface.Concrete), Is.True, "a slab, not ballast");

            foreach (RailKind kind in new[] { RailKind.Metro, RailKind.Commuter, RailKind.Heavy, RailKind.HighSpeed })
            {
                Assert.That(CentralRail.Is(RailPresets.Compose(kind, 2, Electrification.None, rules, CentralRail.GaugeMm).GaugeMm), Is.False, kind.ToString());
            }

            rail.Kind = RailKind.Heavy;
            Assert.That(rail.Validate(rules), Is.Not.Empty, "a main line with a gauge of 0 is a mistake");
            Assert.That(RailRules.Default().GaugesOf(RailKind.LightRail), Has.No.Member(CentralRail.GaugeMm));
            Assert.That(rules.MinCurveRadius(RailKind.LightRail, 0f, CentralRail.GaugeMm), Is.EqualTo(CentralRail.TightestCurveMetres).Within(1e-3f));
        }

        [Test]
        public void ThePickerAndTheConsoleChooseIt()
        {
            RailRules.Current = RailRules.Default();
            RailRules rules = RailRules.Current;
            RailCrossSection steel = RailPresets.Get(RailPresets.DefaultId(RailKind.LightRail, 2, Electrification.Overhead, rules));
            string central = RailPicker.With(steel, rules, gauge: (CentralRail.GaugeMm, 0));
            Assert.That(central, Is.Not.Null);
            Assert.That(RailPicker.With(RailPresets.Get(central), rules, tracks: 1), Does.Contain("single").And.EndsWith("-central"), "another axis keeps it");
            Assert.That(RailPicker.With(RailPresets.Get(RailPresets.Default), rules, gauge: (CentralRail.GaugeMm, 0)), Is.Null, "commuter rail has none");

            var choice = new RailPresetChoice();
            Assert.That(choice.Apply(new[] { "light", "double", "central" }, rules), Is.Null);
            Assert.That(choice.Section(rules).HasCentralRail, Is.True);
            Assert.That(choice.Apply(new[] { "heavy" }, rules), Is.Null);
            Assert.That(choice.Section(rules).HasCentralRail, Is.False, "a kind without it takes its own gauge");
        }

        // ---------------------------------------------------------------- widths (#1284)

        [Test]
        public void ACentralRailStreetIsAsMuchNarrowerAsItsTracks()
        {
            foreach (string id in new[] { RoadPresets.TramStreet, RoadPresets.TramAvenue, RoadPresets.TramTrackBallast })
            {
                CrossSection steel = RoadPresets.Get(id), guided = steel.WithTrackGauge(CentralRail.GaugeMm);
                float Track(CrossSection s) => s.Lanes.Where(l => l.Type == LaneType.LightRail).Sum(l => l.Width);
                Assert.That(Track(guided), Is.EqualTo(CentralRail.DoubleTrackMetres).Within(1e-3f), id);
                Assert.That(steel.TotalWidth - guided.TotalWidth, Is.EqualTo(Track(steel) - CentralRail.DoubleTrackMetres).Within(1e-3f), id + ": nothing else changes");
                Assert.That(guided.Validate(), Is.Empty, id);
                Assert.That(Track(guided.WithTrackGauge(1000)), Is.EqualTo(Track(steel)).Within(1e-3f), id + ": rails get their room back");
                Assert.That(Track(guided.WithTrackGauge(CentralRail.GaugeMm)), Is.EqualTo(Track(guided)).Within(1e-3f), id + ": chosen twice");
            }

            CrossSection wide = RoadPresets.Get(RoadPresets.TramStreet);
            int track = wide.Lanes.FindIndex(l => l.Type == LaneType.LightRail);
            LaneSpec lane = wide.Lanes[track];
            lane.Width = 4f;
            wide.Lanes[track] = lane;
            Assert.That(wide.WithTrackGauge(CentralRail.GaugeMm).Lanes[track].Width, Is.EqualTo(4f), "a width the player set stays");
        }
    }
}
