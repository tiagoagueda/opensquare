using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Terrain;
using OpenSquare.Simulation.Roads;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// A built street's tram gauge, on its segment and in a save (#1307): core.junctions version 14 writes real
    /// millimetres, 0 for the central guide rail; older saves had 0 for standard gauge and 1 for the guide rail.
    /// </summary>
    public class TrackGaugeSaveTests
    {
        static readonly SaveSection[] Sections = { new RoadSaveSection(), new JunctionSaveSection() };

        World m_World;
        EntityManager Em => m_World.EntityManager;

        [SetUp]
        public void SetUp() => m_World = new World("track gauges");

        [TearDown]
        public void TearDown() => m_World.Dispose();

        void Build(CrossSection section) =>
            RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(float3.zero, new float3(300f, 0f, 0f)), section, TerraformContext.ScenarioEditor, out _);

        Entity Segment() => RoadNetworkEditor.FindSegment(Em, new float3(150f, 0f, 0f), RoadSpec.SnapRadius, out _);

        int Gauge() => SegmentCrossSection.Read(Em, Segment()).TrackGaugeMm;

        static CrossSection TramStreet(int gaugeMm) => RoadPresets.Get(RoadPresets.TramStreet).WithTrackGauge(gaugeMm);

        [Test]
        public void AComponentThatStartsAsZerosHasNoGauge()
        {
            Assert.That(default(RoadCrossSectionInfo).TrackGaugeMm, Is.EqualTo(TrackGauges.Unset));
        }

        [TestCase(1435)]
        [TestCase(0)]
        [TestCase(900)]
        [TestCase(950)]
        [TestCase(1450)]
        [TestCase(1458)]
        public void AStreetsGaugeIsSaved(int gauge)
        {
            Build(TramStreet(gauge));
            Assert.That(Em.GetComponentData<RoadCrossSectionInfo>(Segment()).TrackGaugeMm, Is.EqualTo(gauge));
            RoundTrip();
            Assert.That(Gauge(), Is.EqualTo(gauge));
        }

        /// <summary>Tram track of its own in the gauges of #1277, laid from its preset and loaded again.</summary>
        [TestCase(950)]
        [TestCase(1450)]
        [TestCase(1458)]
        public void TramTrackOfItsOwnKeepsItsGaugeAndPreset(int gauge)
        {
            string id = RailPresets.Compose(RailKind.LightRail, 2, Electrification.Overhead, RailRules.Current, gauge).Id;
            Build(RoadPresets.Get(id));
            RoundTrip();
            CrossSection loaded = SegmentCrossSection.Read(Em, Segment());
            Assert.That(loaded.Id, Is.EqualTo(id));
            Assert.That(loaded.TrackGaugeMm, Is.EqualTo(gauge));
            Assert.That(RailPresets.Get(loaded.Id)?.GaugeMm, Is.EqualTo(gauge));
        }

        [Test]
        public void AStreetWithNoTrackHasNoGauge()
        {
            Build(RoadPresets.Get(RoadPresets.LocalStreet));
            RoundTrip();
            Assert.That(Em.GetComponentData<RoadCrossSectionInfo>(Segment()).TrackGaugeMm, Is.EqualTo(TrackGauges.Unset));
        }

        void RoundTrip()
        {
            var warnings = new List<string>();
            WorldSaver.Restore(Em, WorldSaver.Capture(Em, Sections, warnings), Sections, warnings);
            Assert.That(warnings, Is.Empty);
        }

        [TestCase(0, 1435)]
        [TestCase(1, 0)]
        [TestCase(900, 900)]
        public void AnOlderSavesGaugeIsConverted(int written, int gauge)
        {
            Build(TramStreet(1000));
            var warnings = new List<string>();
            var older = new List<SaveChunk>();
            foreach (SaveChunk c in WorldSaver.Capture(Em, Sections, warnings))
            {
                if (c.Id != "core.junctions")
                {
                    older.Add(c);
                    continue;
                }

                // The street is the chunk's last: its gauge, then its kerb (8 bytes), walls (5), lamps, kerb per side, centre line, return rail and link,
                // and (version 15, #1177) its conductor rail's side and contact, which a version 13 save had not.
                var data = new byte[c.Data.Length - 4]; // and (version 16, #935) the motorcycle bays
                System.Array.Copy(c.Data, data, data.Length);
                int at = data.Length - 20;
                Assert.That(data[at] | (data[at + 1] << 8), Is.EqualTo(1000), "the gauge's place");
                data[at] = (byte)written;
                data[at + 1] = (byte)(written >> 8);
                older.Add(new SaveChunk(c.Id, 13, data));
            }

            WorldSaver.Restore(Em, older, Sections, warnings);
            Assert.That(warnings, Is.Empty);
            Assert.That(Gauge(), Is.EqualTo(gauge));
        }
    }
}
