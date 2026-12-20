using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Transit;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Gauges kept in real millimetres (#1307): 1435 is standard gauge, 0 the central guide rail, and no gauge
    /// given is its own value, also in a struct that starts as zeros. Unity-free; the segment and its save are
    /// in <c>TrackGaugeSaveTests</c>.
    /// </summary>
    public class TrackGaugesTests
    {
        [Test]
        public void NoGaugeGivenIsNeitherStandardGaugeNorAGuideRail()
        {
            Assert.That(CentralRail.GaugeMm, Is.EqualTo(0));
            Assert.That(TrackGauges.IsSet(TrackGauges.Unset), Is.False);
            Assert.That(CentralRail.Is(TrackGauges.Unset), Is.False);
            Assert.That(TrackGauges.OrStandard(TrackGauges.Unset), Is.EqualTo(1435));
            Assert.That(TrackGauges.OrStandard(0), Is.EqualTo(0), "a guide rail stays one");
            Assert.That(Traction.TrackGauge(0), Is.EqualTo(0));
        }

        [Test]
        public void AStructThatStartsAsZerosHasNoGauge()
        {
            Assert.That(default(NetLane).GaugeMm, Is.EqualTo(TrackGauges.Unset));
            Assert.That(default(DeckChoice).GaugeMm, Is.EqualTo(TrackGauges.Unset));
            Assert.That(default(DeckChoice).IsEmpty, Is.True);
            foreach (int gauge in new[] { TrackGauges.Unset, 0, 1, 900, 1435, 1668 })
            {
                Assert.That(TrackGauges.Unpack(TrackGauges.Pack(gauge)), Is.EqualTo(gauge));
                Assert.That(new NetLane { GaugeMm = gauge }.GaugeMm, Is.EqualTo(gauge));
            }
        }

        static CrossSection Street(params LaneType[] lanes) =>
            new CrossSection("test.street", "Street", RoadClass.Local, 10f, lanes.Select(t => new LaneSpec(t, LaneDirection.Forward, 3.2f)));

        [Test]
        public void ASectionsTrackIsStandardGaugeUntilGivenAnotherAndARoadWithoutTrackHasNone()
        {
            Assert.That(new CrossSection().TrackGaugeMm, Is.EqualTo(TrackGauges.Unset));
            CrossSection plain = Street(LaneType.Driving);
            Assert.That(plain.TrackGaugeMm, Is.EqualTo(TrackGauges.Unset));
            Assert.That(plain.WithTrackGauge(900).TrackGaugeMm, Is.EqualTo(TrackGauges.Unset), "no track to have a gauge");

            CrossSection tram = Street(LaneType.Driving, LaneType.LightRail);
            Assert.That(tram.TrackGaugeMm, Is.EqualTo(1435));
            Assert.That(tram.Clone().TrackGaugeMm, Is.EqualTo(1435));
            Assert.That(tram.WithTrackGauge(900).Clone().TrackGaugeMm, Is.EqualTo(900));
            CrossSection guided = tram.WithTrackGauge(0);
            Assert.That(CentralRail.Is(guided.TrackGaugeMm) && CentralRail.Is(guided.Clone().TrackGaugeMm), Is.True);
            Assert.That(tram.ToString(), Is.Not.EqualTo(guided.ToString()));

            CrossSection emptied = tram.WithTrackGauge(900);
            emptied.Lanes.RemoveAt(1);
            Assert.That(emptied.TrackGaugeMm, Is.EqualTo(TrackGauges.Unset), "its track taken out");
            emptied.Lanes.Add(new LaneSpec(LaneType.LightRail, LaneDirection.Forward, 3.2f));
            Assert.That(emptied.TrackGaugeMm, Is.EqualTo(900), "and put back");
        }

        [Test]
        public void AnOldSavesNumbersAreConverted()
        {
            const int standard = 1435, none = TrackGauges.Unset;
            foreach (int version in new[] { 2, 13 })
            {
                Assert.That(TrackGauges.FromSaved(0, version, standard), Is.EqualTo(1435), "0 was standard gauge");
                Assert.That(TrackGauges.FromSaved(1, version, standard), Is.EqualTo(CentralRail.GaugeMm), "1 was the guide rail");
                Assert.That(TrackGauges.FromSaved(900, version, standard), Is.EqualTo(900));
                Assert.That(TrackGauges.FromSaved(0, version, none), Is.EqualTo(none), "a road with no track");
                Assert.That(TrackGauges.FromSaved(900, version, none), Is.EqualTo(none));
            }
        }

        [Test]
        public void ASaveKeepsEachGaugeAndLeavesOutWhatTheLanesSay()
        {
            foreach (int gauge in new[] { 0, 900, 1435, 1668 })
            {
                Assert.That(TrackGauges.FromSaved(TrackGauges.ToSaved(gauge), TrackGauges.SavedMillimetresVersion, 1435), Is.EqualTo(gauge));
            }

            Assert.That(TrackGauges.FromSaved(TrackGauges.ToSaved(TrackGauges.Unset), TrackGauges.SavedMillimetresVersion, TrackGauges.Unset), Is.EqualTo(TrackGauges.Unset));
            Assert.That(TrackGauges.NeedsSaving(0) && TrackGauges.NeedsSaving(900), Is.True);
            Assert.That(TrackGauges.NeedsSaving(1435) || TrackGauges.NeedsSaving(TrackGauges.Unset), Is.False);
        }

        static RoadPresetData Preset(string gaugeLine, List<string> errors)
        {
            var roads = new List<RoadPresetData>();
            RoadPresetFile.Parse("test", "[\"test.tram\"]\nclass = \"local\"\nspeed = 50\n" + gaugeLine + "\nlanes = [\"light-rail forward 3.2\"]\n", roads, new List<RailCrossSection>(), errors);
            return roads.SingleOrDefault();
        }

        [TestCase("", TrackGauges.Unset)]
        [TestCase("gauge = 1435", 1435)]
        [TestCase("gauge = 900", 900)]
        [TestCase("gauge = 0", 0)]
        [TestCase("gauge = 1", 0)]
        public void APresetFilesGauge(string line, int gauge)
        {
            var errors = new List<string>();
            RoadPresetData road = Preset(line, errors);
            Assert.That(errors, Is.Empty);
            Assert.That(road.TrackGaugeMm, Is.EqualTo(gauge));

            // Written and read back, it lays the same track.
            string text = RoadPresetFile.Write(new[] { road });
            var again = new List<RoadPresetData>();
            RoadPresetFile.Parse("again", text, again, new List<RailCrossSection>(), errors);
            Assert.That(errors, Is.Empty);
            Assert.That(TrackGauges.OrStandard(again.Single().TrackGaugeMm), Is.EqualTo(TrackGauges.OrStandard(gauge)));
            Assert.That(text.Contains("gauge ="), Is.EqualTo(TrackGauges.OrStandard(gauge) != 1435), "standard gauge is left out");
        }

        [Test]
        public void APresetFilesGaugeBelowZeroIsRefused()
        {
            var errors = new List<string>();
            Assert.That(Preset("gauge = -1", errors), Is.Null);
            Assert.That(errors.Single(), Does.Contain("gauge"));
        }

        static AssetDefinition Tram(string lines) => AssetDefinition.Parse(
            "id = \"x\"\nname = \"X\"\ntype = \"vehicle\"\nmodel = \"m.glb\"\n[vehicle]\nmode = \"rail\"\nmax_speed_kmh = 70\npassengers = 100\n" + lines);

        [Test]
        public void AVehicleFilesGauge()
        {
            Assert.That(Tram("").Spec.GaugeMm, Is.EqualTo(1435), "no key: standard gauge");
            Assert.That(Tram("gauge_mm = 1000\n").Spec.GaugeMm, Is.EqualTo(1000));
            AssetDefinition guided = Tram("running_gear = \"central_rail\"\n");
            Assert.That(guided.Spec.GaugeMm, Is.EqualTo(0));
            Assert.That(guided.ToToml(), Does.Contain("gauge_mm = 0"));
            Assert.That(AssetDefinition.Parse(guided.ToToml()).Spec.GaugeMm, Is.EqualTo(0));

            // The running gear decides: an old file's 0 on steel wheels is standard gauge, as it was.
            AssetDefinition old = Tram("gauge_mm = 0\n");
            TransitVehicleType type = TransitVehicleCatalog.FromSpec("x", "X", TransitMode.Tram, "x", old.Spec);
            Assert.That(type.GaugeMm, Is.EqualTo(1435));
            Assert.That(Traction.TramTrackFits(type, 1435), Is.True);
            Assert.That(Traction.TramTrackFits(type, 0), Is.False);
        }
    }
}
