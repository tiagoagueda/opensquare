using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;
using NUnit.Framework;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Modding;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Roads.Osm;
using OpenSquare.Core.Transit;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Guided trams on a single central rail (#1261, Translohr type, as Paris T5 and T6): the vehicle's
    /// running gear, tram track with a central rail kept as a gauge of its own, the rule that guided trams
    /// keep to it and trams on steel wheels keep off it, its switch, its drawing figures and the import of
    /// OSM's <c>guide_rail=centre</c>. Free of Unity.
    /// </summary>
    public class GuidedTramTests
    {
        const string Tram = "id = \"ste\"\ntype = \"vehicle\"\nmodel = \"m.glb\"\nwidth_m = 2.2\ndepth_m = 25.0\nheight_m = 3.6\n" +
                            "[vehicle]\nmode = \"rail\"\nmax_speed_kmh = 70\npassengers = 170\nrole = \"tram\"\n";

        [TearDown]
        public void TearDown()
        {
            RailRules.Current = null;
            RailPresets.ResetToBuiltIn();
        }

        static TransitVehicleType Vehicle(string runningGear, TransitMode mode = TransitMode.Tram, string gauge = null)
        {
            string toml = Tram + (runningGear == null ? string.Empty : "running_gear = \"" + runningGear + "\"\n") +
                          (gauge == null ? string.Empty : "gauge_mm = " + gauge + "\n");
            return TransitVehicleCatalog.FromAsset("test.ste", "STE", mode, "test/ste", AssetDefinition.Parse(toml));
        }

        // ---------------------------------------------------------------- the vehicle

        [Test]
        public void RunningGearCentralRailIsReadWrittenAndOfferedAmongTheOthers()
        {
            AssetDefinition guided = AssetDefinition.Parse(Tram + "running_gear = \"central_rail\"\n");
            Assert.That(guided.Spec.RunningGear, Is.EqualTo(RunningGear.CentralRail));
            Assert.That(guided.ToToml(), Does.Contain("running_gear = \"central_rail\""));
            Assert.That(AssetDefinition.Parse(guided.ToToml()).Spec.RunningGear, Is.EqualTo(RunningGear.CentralRail), "round trip");
            ModException e = Assert.Throws<ModException>(() => AssetDefinition.Parse(Tram + "running_gear = \"translohr\"\n"));
            Assert.That(e.Message, Does.Contain("central_rail"), "the error lists it");
            Assert.That((int)RunningGear.CentralRail, Is.EqualTo(2), "appended: steel and rubber_tyred keep their numbers");
        }

        [Test]
        public void AGuidedTramHasTheCentralRailForItsGaugeWhateverItsFileSays()
        {
            TransitVehicleType guided = Vehicle("central_rail");
            Assert.That(guided.CentralRail, Is.True);
            Assert.That(guided.RubberTyred, Is.False, "not the metro's rolling tracks and guide bars");
            Assert.That(guided.GaugeMm, Is.EqualTo(CentralRail.GaugeMm));
            Assert.That(Vehicle("central_rail", gauge: "1435").GaugeMm, Is.EqualTo(CentralRail.GaugeMm), "a gauge in its file is no gauge on a central rail");
            Assert.That(Vehicle(null).GaugeMm, Is.EqualTo(Traction.StandardGaugeMm));
            Assert.That(Vehicle(null).CentralRail, Is.False);
            TransitVehicleType coupled = TransitVehicleCatalog.Coupled(guided, 2, "test.ste2", "STE x2");
            Assert.That(coupled.CentralRail && CentralRail.Is(coupled.GaugeMm), Is.True, "coupled units keep it");
            Assert.That(TransitVehicleCatalog.AtGauge(guided, 1000), Is.Null, "never regauged");
        }

        // ---------------------------------------------------------------- the rule

        [Test]
        public void AGuidedTramRunsOnlyOnCentralRailTrackAndNoTramOnRailsRunsThere()
        {
            RailRules.Current = RailRules.Default();
            TransitVehicleType guided = Vehicle("central_rail"), steel = Vehicle(null), metre = Vehicle(null, gauge: "1000");
            Assert.That(Traction.TramTrackFits(guided, CentralRail.GaugeMm), Is.True);
            Assert.That(Traction.TramTrackFits(guided, TrackGauges.Unset), Is.False, "standard-gauge street track");
            Assert.That(Traction.TramTrackFits(guided, 1435), Is.False);
            Assert.That(Traction.TramTrackFits(guided, 1000), Is.False);
            Assert.That(Traction.TramTrackFits(steel, CentralRail.GaugeMm), Is.False, "steel wheels have no rails to run on");
            Assert.That(Traction.TramTrackFits(metre, CentralRail.GaugeMm), Is.False);
            Assert.That(Traction.TramTrackFits(steel, TrackGauges.Unset), Is.True, "trams on rails as before");
            Assert.That(Traction.TramTrackFits(metre, 1000), Is.True);
            Assert.That(Traction.TramTrackFits(metre, TrackGauges.Unset), Is.False);
            Assert.That(Traction.TramTrackFits(Vehicle("rubber_tyred"), CentralRail.GaugeMm), Is.False, "a rubber-tyred metro's tyres are not guided by one rail");
            Assert.That(Traction.TramTrackFits(null, CentralRail.GaugeMm), Is.False);
        }

        [Test]
        public void AGuidedTramRunsOnlyOnLightRailWithACentralRail()
        {
            TransitVehicleType guided = Vehicle("central_rail", TransitMode.LightRail);
            byte light = (byte)(RailKind.LightRail + 1);
            Assert.That(TrainRoutes.CanRun(guided, guided.GaugeMm, light, CentralRail.GaugeMm, true, false, false), Is.True, "its own track off the street (#1283)");
            Assert.That(TrainRoutes.CanRun(guided, guided.GaugeMm, light, 1435, true, false, false), Is.False);
            Assert.That(TrainRoutes.CanRun(guided, guided.GaugeMm, light, TrackGauges.Unset, true, false, false), Is.False);
            TransitVehicleType steel = Vehicle(null, TransitMode.LightRail);
            Assert.That(TrainRoutes.CanRun(steel, 1435, light, 1435, true, false, false), Is.True, "light rail on rails as before");
            Assert.That(TrainRoutes.CanRun(steel, 1435, light, CentralRail.GaugeMm, true, false, false), Is.False, "no rails for steel wheels");
        }

        [Test]
        public void CentralRailTrackJoinsOnlyCentralRailTrack()
        {
            RailRules.Current = RailRules.Default();
            Assert.That(Traction.GaugeFits(CentralRail.GaugeMm, CentralRail.GaugeMm), Is.True);
            Assert.That(Traction.GaugeFits(CentralRail.GaugeMm, TrackGauges.Unset), Is.False);
            Assert.That(Traction.GaugeFits(1435, CentralRail.GaugeMm), Is.False);
            Assert.That(RailRules.Default().GaugesOf(RailKind.LightRail), Has.No.Member(CentralRail.GaugeMm), "no gauge of the rules: it has none");
        }

        // ---------------------------------------------------------------- figures and drawing

        [Test]
        public void TheTypesFiguresAreTheSourcedOnes()
        {
            Assert.That(CentralRail.BodyWidthMetres, Is.EqualTo(2.2f));
            Assert.That(CentralRail.TightestCurveMetres, Is.EqualTo(10.5f));
            Assert.That(CentralRail.SteepestGradePercent, Is.EqualTo(13f));
            Assert.That(CentralRail.DoubleTrackMetres, Is.LessThan(CentralRail.SteelDoubleTrackMetres));
            Assert.That(CentralRail.TyrePathOffset + CentralRail.TyrePathWidth * 0.5f, Is.LessThan(CentralRail.BodyWidthMetres * 0.5f), "the tyres run under the body");
            Assert.That(CentralRail.TyrePathOffset - CentralRail.TyrePathWidth * 0.5f, Is.GreaterThan(CentralRail.RailHalfWidth + 0.3f), "clear of the rail and its guide wheels");
            Assert.That(CentralRail.BandHalfWidth, Is.GreaterThan(CentralRail.TyrePathOffset + CentralRail.TyrePathWidth * 0.5f));
            Assert.That(CentralRail.IsMetres(CentralRail.GaugeMm / 1000f), Is.True);
            Assert.That(CentralRail.IsMetres(0.9f) || CentralRail.IsMetres(1.435f), Is.False);
        }

        [Test]
        public void TyrePathsAreConcreteExceptOnARoadway()
        {
            Assert.That(CentralRail.TyrePathSurface(Surface.Asphalt), Is.Null, "the tyres run on the roadway");
            Assert.That(CentralRail.TyrePathSurface(Surface.Concrete), Is.Null);
            foreach (Surface s in new[] { Surface.Grass, Surface.Setts, Surface.Pavers, Surface.Ballast, Surface.Calcada })
            {
                Assert.That(CentralRail.TyrePathSurface(s), Is.EqualTo(Surface.Concrete), s.ToString());
            }
        }

        [Test]
        public void TheBladeReachesWhereTheRoadsAreApart()
        {
            float r = 25f;
            float blade = CentralRail.BladeLength(r);
            Assert.That(blade * blade / (2f * r), Is.EqualTo(CentralRail.BladeSpread).Within(1e-3f), "d² / 2R = the spread at the blade's heel");
            Assert.That(CentralRail.BladeLength(1f), Is.EqualTo(CentralRail.MinBladeMetres));
            Assert.That(CentralRail.BladeLength(10_000f), Is.EqualTo(CentralRail.MaxBladeMetres));
            Assert.That(CentralRail.BladeLength(0f), Is.EqualTo(CentralRail.MaxBladeMetres));

            Assert.That(CentralRail.FixedRail(20f, 4f, true, false, set: true), Is.EqualTo((0f, 1f)), "the road the blade is set for is whole");
            Assert.That(CentralRail.FixedRail(20f, 4f, true, false, false), Is.EqualTo((0.2f, 1f)), "facing: no rail over the blade at the start");
            Assert.That(CentralRail.FixedRail(20f, 4f, false, true, false), Is.EqualTo((0f, 0.8f)), "trailing: none at the end");
            Assert.That(CentralRail.FixedRail(20f, 4f, false, false, false), Is.EqualTo((0f, 1f)));
            Assert.That(CentralRail.FixedRail(3f, 4f, true, false, false), Is.EqualTo((0f, 0f)), "a turn shorter than the blade has no fixed rail");
        }

        static (List<Vector3> straight, List<Vector3> diverging) Roads(float radius, float length)
        {
            var straight = new List<Vector3>();
            var diverging = new List<Vector3>();
            for (float d = 0f; d <= length + 1e-3f; d += 0.5f)
            {
                straight.Add(new Vector3(0f, 0f, d));
                diverging.Add(new Vector3(d * d / (2f * radius), 0f, d));
            }

            return (straight, diverging);
        }

        [Test]
        public void ACentralRailSwitchMovesItsOneRailAndHasNoFrog()
        {
            byte size = 1; // R25, a tram switch
            float radius = RailSwitches.Of(size).Value.Radius;
            (List<Vector3> straight, List<Vector3> diverging) = Roads(radius, 20f);
            List<SwitchPart> parts = SwitchParts.Of(size, CentralRail.GaugeMm, straight, diverging);
            Assert.That(parts.Any(p => p.Kind == SwitchPartKind.Frog || p.Kind == SwitchPartKind.CheckRail), Is.False, "nothing crosses");
            Assert.That(parts.Count(p => p.Kind == SwitchPartKind.PointMachine), Is.EqualTo(1));
            List<SwitchPart> blade = parts.Where(p => p.Kind == SwitchPartKind.Blade).ToList();
            Assert.That(blade, Is.Not.Empty);
            Assert.That(blade.All(p => System.Math.Abs(p.Centre.X) < 1e-3f), Is.True, "one blade, on the middle of the straight road");
            Assert.That(blade.Max(p => p.Centre.Z), Is.LessThan(CentralRail.BladeLength(radius)), "as long as the blade");

            List<SwitchPart> thrown = SwitchParts.CentralRailParts(size, straight, diverging, thrown: true).Where(p => p.Kind == SwitchPartKind.Blade).ToList();
            Assert.That(thrown.Last().Centre.X, Is.GreaterThan(0.1f), "thrown, it bends along the diverging road");
            SwitchPart machine = parts.Single(p => p.Kind == SwitchPartKind.PointMachine);
            Assert.That(machine.Centre.X, Is.LessThan(-CentralRail.BandHalfWidth), "beside the track, away from the diverging road");
            Assert.That(SwitchParts.Of(size, CentralRail.GaugeMm, straight, straight), Is.Empty, "roads that do not part");
        }

        // ---------------------------------------------------------------- OpenStreetMap

        [Test]
        public void GuideRailCentreMarksAGuidedTramWay()
        {
            Assert.That(CentralRail.IsGuidedWay(new Dictionary<string, string> { ["railway"] = "tram", ["guide_rail"] = "centre", ["rollway"] = "roadway" }), Is.True, "Padua, Venice-Mestre");
            Assert.That(CentralRail.IsGuidedWay(new Dictionary<string, string> { ["railway"] = "tram", ["guide_rail"] = "center" }), Is.True);
            Assert.That(CentralRail.IsGuidedWay(new Dictionary<string, string> { ["railway"] = "tram", ["rubber_tires"] = "yes" }), Is.True);
            Assert.That(CentralRail.IsGuidedWay(new Dictionary<string, string> { ["railway"] = "tram", ["voltage"] = "750" }), Is.False, "Paris T5 and T6 as tagged in Dec 2026: the rules' list knows them (GuidedLineTests)");
            Assert.That(CentralRail.IsGuidedWay(new Dictionary<string, string> { ["railway"] = "monorail", ["guide_rail"] = "centre" }), Is.False, "trams only");
            Assert.That(CentralRail.IsGuidedWay(new Dictionary<string, string> { ["railway"] = "tram", ["guide_rail"] = "no" }), Is.False);
            Assert.That(CentralRail.IsGuidedWay(null), Is.False);
        }

        const string Corridor = @"<osm version=""0.6"">
  <node id=""1"" lat=""-0.002"" lon=""0.0""/>
  <node id=""2"" lat=""0.002"" lon=""0.0""/>
  <node id=""3"" lat=""-0.002"" lon=""0.00002""/>
  <node id=""4"" lat=""0.002"" lon=""0.00002""/>
  <way id=""1""><nd ref=""1""/><nd ref=""2""/><tag k=""highway"" v=""tertiary""/><tag k=""name"" v=""Avenue""/></way>
  <way id=""2""><nd ref=""3""/><nd ref=""4""/><tag k=""railway"" v=""tram""/><tag k=""electrified"" v=""contact_line""/>
    <tag k=""voltage"" v=""750""/>{0}</way>
</osm>";

        static OsmStreetProfile Avenue(string extraTags, bool railways)
        {
            string osm = Corridor.Replace("{0}", extraTags);
            OsmStreetNetwork n = OsmStreetNetwork.Read(new MemoryStream(Encoding.UTF8.GetBytes(osm)), 0, 0, new Vector2(-5000, -5000), new Vector2(5000, 5000), false,
                new OsmStreetOptions { RailRules = RailRules.Default(), Railways = railways });
            OsmStreetPiece piece = n.Pieces.FirstOrDefault(p => p.Profile?.Name == "Avenue");
            Assert.That(piece, Is.Not.Null);
            return piece.Profile;
        }

        [Test]
        public void AGuidedTramWayAlongAStreetGivesItCentralRailTrack([Values(true, false)] bool railways)
        {
            RailRules.Current = RailRules.Default();
            OsmStreetProfile guided = Avenue(@"<tag k=""guide_rail"" v=""centre""/><tag k=""rollway"" v=""roadway""/>", railways);
            Assert.That(guided.Tram, Is.True, "folded into the street");
            Assert.That(guided.TramCentralRail, Is.True);
            Assert.That(guided.ToString(), Does.Contain("central-rail"), "streets with and without it do not share a section");

            OsmStreetProfile rails = Avenue(string.Empty, railways);
            Assert.That(rails.Tram, Is.True);
            Assert.That(rails.TramCentralRail, Is.False, "a tram way that says nothing runs on rails");
        }

        [Test]
        public void AStreetTaggedAsAGuidedTramWayHasCentralRailTrack()
        {
            var tags = new Dictionary<string, string> { ["highway"] = "tertiary", ["railway"] = "tram", ["guide_rail"] = "centre" };
            OsmStreetProfile street = OsmStreetTags.Read(tags, false);
            Assert.That(street, Is.Not.Null);
            Assert.That(street.Tram && street.TramCentralRail, Is.True);
            tags.Remove("guide_rail");
            Assert.That(OsmStreetTags.Read(tags, false).TramCentralRail, Is.False);
        }
    }
}
