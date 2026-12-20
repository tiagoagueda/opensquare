using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;
using NUnit.Framework;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Roads.Osm;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Transit;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Tram gauges worldwide (#1260, plan #1256): the gauges tram track is offered in, read from OSM, the
    /// gauges whose trams work on each other's track, what each gauge allows (curves, grades), and the
    /// street that takes the gauge of the tram way folded into it. Free of Unity.
    /// </summary>
    public class TramGaugeTests
    {
        static readonly Vector2 Min = new Vector2(-300f, -300f), Max = new Vector2(300f, 300f);

        GameSetup m_Setup;

        [SetUp]
        public void SetUp()
        {
            m_Setup = GameSetup.Current;
            GameSetup.Current = new GameSetup();
            RailRules.Current = null;
            RailPresets.ResetToBuiltIn();
        }

        [TearDown]
        public void TearDown()
        {
            GameSetup.Current = m_Setup;
            RailRules.Current = null;
            RailPresets.ResetToBuiltIn();
        }

        static readonly int[] NewGauges = { 1445, 1495, 1520, 1524, 1588, 950, 1450, 1458, 1581 };

        [Test]
        public void TramTrackIsOfferedInTheNewGaugesAndTheOldOnes()
        {
            List<int> gauges = RailPicker.TramGauges(RailRules.Default());
            Assert.That(gauges, Is.SupersetOf(NewGauges));
            Assert.That(gauges, Is.SupersetOf(new[] { 900, 1000, 1067, 1435, 1668 }), "the gauges it had");
            Assert.That(gauges, Is.Ordered);
            Assert.That(gauges.Distinct().Count(), Is.EqualTo(gauges.Count));
            Assert.That(TramGaugeRules.OfferedGauges, Is.SubsetOf(gauges));
            Assert.That(RailRules.Default().GaugesOf(RailKind.Commuter), Has.No.Member(1495), "no main line is built to a tram gauge");
        }

        [TestCase(1445)]
        [TestCase(1495)]
        [TestCase(1520)]
        [TestCase(1524)]
        [TestCase(1588)]
        [TestCase(950)]
        [TestCase(1450)]
        [TestCase(1458)]
        public void ATramGaugeHasPresetsThatCarryItInTheirIds(int gauge)
        {
            RailRules rules = RailRules.Default();
            RailRules.Current = rules;
            RailPresets.ResetToBuiltIn();
            RailCrossSection section = RailPresets.Compose(RailKind.LightRail, 2, Electrification.Overhead, rules, gauge);
            Assert.That(section.GaugeMm, Is.EqualTo(gauge));
            Assert.That(section.Id, Does.EndWith("-" + rules.GaugeName(gauge)));
            Assert.That(RailPresets.Get(section.Id)?.GaugeMm, Is.EqualTo(gauge), "the id finds the preset again");
        }

        [TestCase(1445)]
        [TestCase(1495)]
        [TestCase(1520)]
        [TestCase(1524)]
        [TestCase(1588)]
        [TestCase(950)]
        [TestCase(1450)]
        [TestCase(1458)]
        public void ATramWayTaggedWithTheGaugeIsLaidAtIt(int gauge)
        {
            RailRules rules = RailRules.Default();
            RailRules.Current = rules;
            RailPresets.ResetToBuiltIn();
            var tags = new Dictionary<string, string>
            {
                ["railway"] = "tram", ["gauge"] = gauge.ToString(CultureInfo.InvariantCulture), ["electrified"] = "contact_line",
            };
            OsmStreetProfile profile = OsmStreetNetwork.RailProfile(tags, new OsmStreetOptions { RailRules = rules });
            Assert.That(profile, Is.Not.Null);
            Assert.That(profile.Highway, Is.EqualTo(OsmStreetNetwork.TramHighway));
            Assert.That(profile.Rail.Kind, Is.EqualTo(RailKind.LightRail));
            Assert.That(profile.Rail.GaugeMm, Is.EqualTo(gauge), "not turned into standard gauge");
            Assert.That(RailPresets.Get(profile.Rail.Id)?.GaugeMm, Is.EqualTo(gauge), "its id is a preset's");
        }

        [Test]
        public void TheRulesForGaugesWhoseTrainsShareTrackApplyToTrams()
        {
            RailRules rules = RailRules.Default();
            Assert.That(rules.GaugesWork(1520, 1524), Is.True, "Russia's and Moscow's");
            Assert.That(rules.GaugesWork(1435, 1445), Is.True, "Milan's small variation");
            Assert.That(rules.GaugesWork(1581, 1588), Is.False, "Philadelphia's and Pittsburgh's: no source for trams running on both (#1276)");
            Assert.That(rules.GaugesWork(1495, 1435), Is.False, "Toronto's is its own");
            Assert.That(rules.GaugesWork(1495, 1445), Is.False);
            Assert.That(rules.GaugesWork(1520, 1435), Is.False);
            Assert.That(rules.GaugesWork(900, 1000), Is.False);
            Assert.That(TramGaugeRules.Interworks(rules, 1524, 1520), Is.True);
            Assert.That(TramGaugeRules.Interworks(rules, 1588, 1495), Is.False);
        }

        /// <summary>Imported, its preset found again, and a tram on it (#1277): Cagliari's, Dresden's and Leipzig's gauges.</summary>
        [TestCase(950, "tram.hill")]
        [TestCase(1450, "tram.lowfloor")]
        [TestCase(1458, "tram.lowfloor")]
        public void ATramBuiltToTheGaugeRunsOnTrackTheMapLaysAtIt(int gauge, string tram)
        {
            RailRules.Current = RailRules.Default();
            RailPresets.ResetToBuiltIn();
            var tags = new Dictionary<string, string> { ["railway"] = "tram", ["gauge"] = gauge.ToString(CultureInfo.InvariantCulture), ["electrified"] = "contact_line" };
            RailCrossSection laid = OsmStreetNetwork.RailProfile(tags, new OsmStreetOptions { RailRules = RailRules.Current }).Rail;
            CrossSection road = RoadPresets.Get(laid.Id);
            Assert.That(road, Is.Not.Null, "the id a save keeps finds the track again");
            Assert.That(road.TrackGaugeMm, Is.EqualTo(gauge));

            TransitVehicleType own = TransitVehicleCatalog.Type(tram);
            Assert.That(Traction.TramTrackFits(own, gauge), Is.False, "the tram of its first gauge does not run there");
            TransitVehicleType built = TransitVehicleCatalog.AtEveryGauge(own).Single(t => t.GaugeMm == gauge);
            Assert.That(TransitVehicleCatalog.Type(built.Id)?.GaugeMm, Is.EqualTo(gauge), "a saved line finds its tram again");
            Assert.That(Traction.TramTrackFits(built, road.TrackGaugeMm), Is.True, "the rule its route is found by, in a street and on track of its own");
            Assert.That(Traction.TramTrackFits(built, own.GaugeMm), Is.False, "another build, not one tram for both");
        }

        /// <summary>The vehicle cards of a tram line on 1450 mm track (#1315).</summary>
        [Test]
        public void ATramLineOnAnotherGaugeIsOfferedTramsBuiltToIt()
        {
            RailRules.Current = RailRules.Default();
            TransitVehicleType own = TransitVehicleCatalog.Type("tram.lowfloor@1450");
            List<TransitVehicleType> choices = TransitVehicleCatalog.ChoicesForLine(own);
            Assert.That(choices.Select(t => t.Id), Has.Member("tram.heritage@1450"));
            Assert.That(choices.Select(t => t.Id), Is.Unique, "the line's own once");
            Assert.That(choices.Count(t => t.Id == own.Id), Is.EqualTo(1));
            Assert.That(choices.Where(t => !Traction.TramTrackFits(t, 1450)).Select(t => t.Id), Is.Empty, "every card is a tram that runs on the line's track");
            Assert.That(choices.Exists(t => t.Id.StartsWith("tram.hill")), Is.False, "a metre-gauge tram is not built to it");

            TransitVehicleType heritage = TransitVehicleCatalog.Type("tram.heritage");
            Assert.That(TransitVehicleCatalog.BuildsForLine(heritage, own)[0].Id, Is.EqualTo("tram.heritage@1450"), "asked for by its plain id, it is built to the line's gauge");
            Assert.That(TransitVehicleCatalog.BuildsForLine(TransitVehicleCatalog.Type("tram.heritage@1458"), own).Select(t => t.Id), Is.EqualTo(new[] { "tram.heritage@1458" }), "a gauge named is kept");

            TransitVehicleType standard = TransitVehicleCatalog.Type("tram.lowfloor");
            Assert.That(TransitVehicleCatalog.ChoicesForLine(standard).Select(t => t.Id), Has.Member("tram.heritage"), "standard gauge: as before");
            Assert.That(TransitVehicleCatalog.ForLine(heritage, TransitVehicleCatalog.Type("tram.lowfloor@1445"))?.Id, Is.EqualTo("tram.heritage"), "Milan's gauge takes standard trams");
        }

        /// <summary>And those of a train line on Iberian gauge.</summary>
        [Test]
        public void ATrainLineOnAnotherGaugeIsOfferedTrainsBuiltToIt()
        {
            RailRules.Current = RailRules.Default();
            TransitVehicleType own = TransitVehicleCatalog.Type("commuter.emu4@1668");
            Assert.That(own, Is.Not.Null);
            List<string> choices = TransitVehicleCatalog.ChoicesForLine(own).Select(t => t.Id).ToList();
            Assert.That(choices, Has.Member("regional.dmu2@1668"));
            Assert.That(choices, Has.Member("commuter.emu4@1668"));
            Assert.That(choices, Has.No.Member("commuter.emu4"));
            Assert.That(choices, Is.Unique);
            Assert.That(TransitVehicleCatalog.BuildsForLine(TransitVehicleCatalog.Type("regional.dmu2"), own)[0].GaugeMm, Is.EqualTo(1668));

            TransitVehicleType bus = TransitVehicleCatalog.Type("bus.city");
            Assert.That(TransitVehicleCatalog.BuildsForLine(bus, bus), Is.EqualTo(new[] { bus }));
        }

        [Test]
        public void StandardTramsAreBuiltToTheGaugesOnlyTramsUse()
        {
            RailRules rules = RailRules.Default();
            foreach (int gauge in new[] { 1450, 1458, 1495, 1588 })
            {
                Assert.That(TramGaugeRules.BuiltTo(rules, 1435, gauge), Is.True, gauge + " mm");
                Assert.That(TramGaugeRules.BuiltTo(rules, 1445, gauge), Is.True, gauge + " mm, a Milan tram");
                Assert.That(TramGaugeRules.BuiltTo(rules, 1000, gauge), Is.False, gauge + " mm, a metre-gauge tram");
                Assert.That(rules.GaugesWork(1435, gauge), Is.False, gauge + " mm is no family of standard gauge");
            }

            Assert.That(rules.GaugesWork(1450, 1458), Is.False, "Dresden's and Leipzig's are each their own");
            Assert.That(rules.GaugesWork(950, 1000), Is.False);
            Assert.That(TramGaugeRules.BuiltTo(rules, 1000, 950), Is.True);
            Assert.That(TramGaugeRules.BuiltTo(rules, 1435, 950), Is.False);
            Assert.That(TramGaugeRules.BuiltTo(rules, 1435, 1668), Is.False, "a main-line gauge");
            Assert.That(TramGaugeRules.BuiltTo(rules, CentralRail.GaugeMm, 1450), Is.False, "guided trams have no gauge to change");

            RailRules.Current = rules;
            TransitVehicleType metro = TransitVehicleCatalog.Type("metro.4car");
            Assert.That(TransitVehicleCatalog.AtGauge(metro, 1450), Is.Null, "trams only");
        }

        /// <summary>950 mm is a railway gauge too (Sardinia, Etna): named, so a line the map has keeps its preset anywhere.</summary>
        [Test]
        public void ARailwayOfItalianNarrowGaugeKeepsIt()
        {
            RailRules rules = RailRules.Default();
            RailRules.Current = rules;
            RailPresets.ResetToBuiltIn();
            Assert.That(rules.GaugesOf(RailKind.Heavy), Has.No.Member(950));
            Assert.That(OsmRail.Gauges(RailKind.Heavy, 950, 0, rules).gauge, Is.EqualTo(950));
            RailCrossSection laid = RailPresets.Compose(RailKind.Heavy, 1, Electrification.None, rules, 950);
            Assert.That(laid.Id, Does.EndWith("-950mm"));
            Assert.That(RailPresets.Get(laid.Id)?.GaugeMm, Is.EqualTo(950));
        }

        [Test]
        public void AGaugeTheMapNamesInAFamilyIsLaidAsTheOfferedOne()
        {
            RailRules rules = RailRules.Default();
            Assert.That(OsmRail.Gauges(RailKind.LightRail, 1581, 0, rules).gauge, Is.EqualTo(1581), "Philadelphia's is offered, so kept (#1276)");
            Assert.That(OsmRail.Gauges(RailKind.LightRail, 1432, 0, rules).gauge, Is.EqualTo(1435), "standard gauge, its family's offered one");
            Assert.That(OsmRail.Gauges(RailKind.LightRail, 1445, 0, rules).gauge, Is.EqualTo(1445), "Milan's is offered, so kept");
            Assert.That(OsmRail.Gauges(RailKind.Metro, 1445, 0, rules).gauge, Is.EqualTo(1435), "a metro of 1445 mm is still standard gauge");
        }

        [Test]
        public void NarrowGaugeTurnsTighterAndClimbsSteeper()
        {
            RailRules rules = RailRules.Default();
            float standardRadius = TramGaugeRules.MinRadius(rules, 1435), metreRadius = TramGaugeRules.MinRadius(rules, 1000), lisbonRadius = TramGaugeRules.MinRadius(rules, 900);
            Assert.That(standardRadius, Is.EqualTo(rules.Kind(RailKind.LightRail).AbsoluteMinRadius));
            Assert.That(metreRadius, Is.EqualTo(14.5f), "Zürich's network, 1000 mm");
            Assert.That(lisbonRadius, Is.LessThan(metreRadius));
            Assert.That(TramGaugeRules.MinRadius(rules, TrackGauges.Unset), Is.EqualTo(standardRadius), "no gauge: the rules'");
            foreach (int wide in new[] { 1432, 1458, 1600, 1668 })
            {
                Assert.That(TramGaugeRules.MinRadius(rules, wide), Is.EqualTo(standardRadius), wide + " mm");
                Assert.That(TramGaugeRules.MaxGrade(rules, wide), Is.EqualTo(rules.Kind(RailKind.LightRail).MaxGrade), wide + " mm");
            }

            Assert.That(TramGaugeRules.MaxGrade(rules, 1435), Is.EqualTo(0.06f));
            Assert.That(TramGaugeRules.MaxGrade(rules, 1000), Is.EqualTo(0.10f).Within(1e-6));
            Assert.That(TramGaugeRules.MaxGrade(rules, 900), Is.EqualTo(0.138f).Within(1e-6), "Lisbon's 28E");
            Assert.That(TramGaugeRules.MaxGrade(rules, 1067), Is.GreaterThan(TramGaugeRules.MaxGrade(rules, 1435)));

            // A ruleset that already allows more or tighter keeps it.
            Assert.That(TramGaugeRules.MinRadius(8f, 900), Is.EqualTo(8f));
            Assert.That(TramGaugeRules.MaxGrade(0.2f, 900), Is.EqualTo(0.2f));
        }

        /// <summary>The figures found for the wider tram gauges (#1276, docs/TRANSIT.md); 0 where none was: the rules' own stays.</summary>
        [TestCase(1445, 17f, 0f)]
        [TestCase(1450, 0f, 0.08f)]
        [TestCase(1495, 11f, 0.08f)]
        [TestCase(1520, 20f, 0.09f)]
        [TestCase(1524, 20f, 0.09f)]
        [TestCase(1581, 10.8f, 0f)]
        [TestCase(1588, 12.2f, 0.10f)]
        public void AWiderTramGaugeTakesTheFiguresFoundForIt(int gauge, float radius, float grade)
        {
            RailRules rules = RailRules.Default();
            RailKindRules tram = rules.Kind(RailKind.LightRail);
            Assert.That(TramGaugeRules.MinRadius(rules, gauge), Is.EqualTo(radius > 0f ? radius : tram.AbsoluteMinRadius));
            Assert.That(rules.MinCurveRadius(RailKind.LightRail, 0f, gauge), Is.EqualTo(TramGaugeRules.MinRadius(rules, gauge)));
            Assert.That(TramGaugeRules.MaxGrade(rules, gauge), Is.EqualTo(grade > 0f ? grade : tram.MaxGrade).Within(1e-6));
            Assert.That(TramGaugeRules.MinRadius(8f, gauge), Is.EqualTo(8f), "a ruleset's tighter curve stays");
            Assert.That(TramGaugeRules.MaxGrade(0.2f, gauge), Is.EqualTo(0.2f).Within(1e-6));
        }

        [Test]
        public void TheRulesUseTheGaugeOfTheTramTrack()
        {
            RailRules rules = RailRules.Default();
            Assert.That(rules.MinCurveRadius(RailKind.LightRail, 0f, 900), Is.EqualTo(TramGaugeRules.NarrowestMinRadius));
            Assert.That(rules.MinCurveRadius(RailKind.LightRail, 0f, 1435), Is.EqualTo(25f));
            Assert.That(rules.MinCurveRadius(RailKind.LightRail, 0f, 1520), Is.EqualTo(20f));
            Assert.That(rules.MinCurveRadius(RailKind.Metro, 0f, 1000), Is.EqualTo(60f), "other kinds keep the narrow-gauge rule");

            RailCrossSection lisbon = RailPresets.Compose(RailKind.LightRail, 1, Electrification.Overhead, rules, 900);
            RailCrossSection standard = RailPresets.Compose(RailKind.LightRail, 1, Electrification.Overhead, rules, 1435);
            Assert.That(rules.MaxGradeOf(lisbon), Is.EqualTo(0.138f).Within(1e-6));
            Assert.That(rules.MaxGradeOf(standard), Is.EqualTo(0.06f));
            Assert.That(rules.MaxGradeOf(RailPresets.Compose(RailKind.Heavy, 1, Electrification.Overhead, rules, 1000)), Is.EqualTo(0.0125f), "main lines as before");
        }

        // ---------------------------------------------------------------- the street takes the tram way's gauge

        /// <summary>
        /// A street of five nodes, 52 m apart, and tram ways along it: each (gauge, how many nodes it has, 0 for the
        /// street's five; more run on past the street's end).
        /// </summary>
        static OsmStreetNetwork StreetWithTrams(params (int gauge, int nodes)[] trams) => TaggedStreetWithTrams(string.Empty, trams);

        /// <summary>As <see cref="StreetWithTrams"/>, the street with more tags of its own (#1275).</summary>
        static OsmStreetNetwork TaggedStreetWithTrams(string streetTags, params (int gauge, int nodes)[] trams)
        {
            const double lat = TramCornerFixtureTests.CornerLatitude, lon0 = TramCornerFixtureTests.CornerLongitude;
            var xml = new StringBuilder("<osm version=\"0.6\">");
            for (int i = 0; i < 12; i++)
            {
                xml.AppendFormat(CultureInfo.InvariantCulture, "<node id=\"{0}\" lat=\"{1}\" lon=\"{2}\"/>", i + 1, lat, lon0 + (i - 2) * 0.0006);
            }

            string Nds(int count) => string.Concat(Enumerable.Range(1, count).Select(i => $"<nd ref=\"{i}\"/>"));
            xml.Append("<way id=\"10\">" + Nds(5) + "<tag k=\"highway\" v=\"tertiary\"/><tag k=\"name\" v=\"Rua Teste\"/>" + streetTags + "</way>");
            int id = 11;
            foreach ((int gauge, int nodes) in trams)
            {
                string tag = gauge > 0 ? $"<tag k=\"gauge\" v=\"{gauge}\"/>" : string.Empty;
                xml.Append($"<way id=\"{id++}\">" + Nds(nodes) + "<tag k=\"railway\" v=\"tram\"/>" + tag + "<tag k=\"electrified\" v=\"contact_line\"/></way>");
            }

            xml.Append("</osm>");
            using var stream = new MemoryStream(Encoding.UTF8.GetBytes(xml.ToString()));
            return OsmStreetNetwork.Read(stream, lat, lon0, Min, Max, false, new OsmStreetOptions { RailRules = RailRules.Default() });
        }

        static List<OsmStreetPiece> Street(OsmStreetNetwork n) => n.Pieces.Where(p => p.Profile?.Name == "Rua Teste").ToList();

        [TestCase(900)]
        [TestCase(1000)]
        [TestCase(1445)]
        [TestCase(1520)]
        [TestCase(1588)]
        [TestCase(950)]
        [TestCase(1450)]
        [TestCase(1458)]
        public void AFoldedStreetTakesItsTramWaysGauge(int gauge)
        {
            OsmStreetNetwork n = StreetWithTrams((gauge, 5));
            List<OsmStreetPiece> street = Street(n);
            Assert.That(street, Is.Not.Empty);
            Assert.That(n.Pieces.Any(p => p.Profile?.Highway == OsmStreetNetwork.TramHighway), Is.False, "the tram way is folded into the street");
            Assert.That(street.All(p => p.Profile.Tram && p.Profile.TramGaugeMm == gauge), Is.True);
        }

        [Test]
        public void ATramWayWithNoGaugeTagIsStandardGauge()
        {
            OsmStreetNetwork n = StreetWithTrams((0, 5));
            Assert.That(Street(n).All(p => p.Profile.Tram && p.Profile.TramGaugeMm == RailRules.StandardGaugeMm), Is.True);
        }

        [Test]
        public void StreetsWithTramsOfDifferentGaugesDifferInTheirProfiles()
        {
            Assert.That(Street(StreetWithTrams((900, 5))).First().Profile.ToString(), Is.Not.EqualTo(Street(StreetWithTrams((1000, 5))).First().Profile.ToString()),
                "equal profile texts mean equal streets, and share one cross-section");
        }

        [Test]
        public void WhereTramWaysOfSeveralGaugesRunAlongAStreetTheCommonestByLengthWins()
        {
            // 900 mm for the street's length, 1000 mm on past its end: the longer is 1000 mm.
            OsmStreetNetwork n = StreetWithTrams((900, 5), (1000, 7));
            Assert.That(Street(n).All(p => p.Profile.TramGaugeMm == 1000), Is.True);
            n = StreetWithTrams((1000, 5), (900, 7));
            Assert.That(Street(n).All(p => p.Profile.TramGaugeMm == 900), Is.True, "whichever way round they are listed");
        }

        const string OwnTram = "<tag k=\"railway\" v=\"tram\"/>", Embedded = "<tag k=\"embedded_rails\" v=\"tram\"/>";

        static string GaugeTag(string gauge) => $"<tag k=\"gauge\" v=\"{gauge}\"/>";

        [TestCase(OwnTram, "900", 900)]
        [TestCase(OwnTram, "1445", 1445)]
        [TestCase(Embedded, "1000", 1000)]
        [TestCase(Embedded, "1435", 1435)]
        [TestCase(OwnTram, "1000;1435", 1000)]
        public void AStreetTaggedWithItsOwnTramTrackTakesItsOwnGaugeTag(string tram, string tag, int gauge)
        {
            List<OsmStreetPiece> street = Street(TaggedStreetWithTrams(tram + GaugeTag(tag)));
            Assert.That(street, Is.Not.Empty);
            Assert.That(street.All(p => p.Profile.Tram && p.Profile.TramGaugeMm == gauge), Is.True);
            Assert.That(OsmStreetSections.Make(street[0].Profile).TrackGaugeMm, Is.EqualTo(gauge), "and so does the street built");
        }

        [TestCase("")]
        [TestCase("narrow")]
        [TestCase("99")]
        public void AStreetTaggedWithItsOwnTramTrackAndNoGaugeItCanReadIsStandardGauge(string tag)
        {
            List<OsmStreetPiece> street = Street(TaggedStreetWithTrams(OwnTram + (tag.Length > 0 ? GaugeTag(tag) : string.Empty)));
            Assert.That(street, Is.Not.Empty);
            Assert.That(street.All(p => p.Profile.Tram && p.Profile.TramGaugeMm == TrackGauges.Unset), Is.True);
            Assert.That(OsmStreetSections.Make(street[0].Profile).TrackGaugeMm, Is.EqualTo(RailRules.StandardGaugeMm));
        }

        [Test]
        public void AGaugeTagOnAStreetWithNoTramTrackSaysNothing()
        {
            List<OsmStreetPiece> street = Street(TaggedStreetWithTrams(GaugeTag("1000")));
            Assert.That(street, Is.Not.Empty);
            Assert.That(street.Any(p => p.Profile.Tram || TrackGauges.IsSet(p.Profile.TramGaugeMm)), Is.False);
        }

        [Test]
        public void AFoldedTramWaysOwnGaugeTagWinsOverTheStreets()
        {
            Assert.That(Street(TaggedStreetWithTrams(OwnTram + GaugeTag("1000"), (900, 5))).All(p => p.Profile.TramGaugeMm == 900), Is.True, "the tram way's tag");
            Assert.That(Street(TaggedStreetWithTrams(Embedded, (900, 5))).All(p => p.Profile.TramGaugeMm == 900), Is.True, "a street with none takes it too");
            Assert.That(Street(TaggedStreetWithTrams(OwnTram + GaugeTag("1000"), (0, 5))).All(p => p.Profile.TramGaugeMm == 1000), Is.True,
                "a tram way that names no gauge does not make the street's 1000 mm standard gauge");
            Assert.That(Street(TaggedStreetWithTrams(OwnTram + GaugeTag("1000"), (0, 7), (900, 5))).All(p => p.Profile.TramGaugeMm == 900), Is.True,
                "only tram ways that name a gauge are weighed");
        }

        [Test]
        public void TheCommonestGaugeByLengthPicksTheLongerAndTheLowerOnATie()
        {
            Assert.That(OsmStreetNetwork.TramGaugeOf(new Dictionary<int, float> { [900] = 10f, [1000] = 30f }), Is.EqualTo(1000));
            Assert.That(OsmStreetNetwork.TramGaugeOf(new Dictionary<int, float> { [1000] = 20f, [900] = 20f }), Is.EqualTo(900));
            Assert.That(OsmStreetNetwork.TramGaugeOf(new Dictionary<int, float> { [TrackGauges.Unset] = 100f, [900] = 1f }), Is.EqualTo(900), "a known gauge beats none");
            Assert.That(OsmStreetNetwork.TramGaugeOf(new Dictionary<int, float> { [TrackGauges.Unset] = 100f }), Is.EqualTo(TrackGauges.Unset));
        }
    }
}
