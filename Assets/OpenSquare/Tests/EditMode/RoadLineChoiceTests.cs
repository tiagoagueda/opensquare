using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Roads.Markings;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Simulation.Roads;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The lane editor's whole-road choices on a built road: the centre line a player chose (#1139) and the
    /// fourth rail of third-rail track (#1150), written onto the segment, saved (core.junctions version 11),
    /// and loaded from older saves with the rules' line and no fourth rail.
    /// </summary>
    public class RoadLineChoiceTests
    {
        World m_World;

        /// <summary>A world made when a test first builds something; the tests of edits alone need none.</summary>
        EntityManager Em => (m_World ??= new World("road line choices")).EntityManager;

        [TearDown]
        public void TearDown()
        {
            m_World?.Dispose();
            m_World = null;
        }

        Entity Build(CrossSection section, float z)
        {
            RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(0f, 0f, z), new float3(300f, 0f, z)), section, TerraformContext.ScenarioEditor, out _);
            return RoadNetworkEditor.FindSegment(Em, new float3(150f, 0f, z), RoadSpec.SnapRadius, out _);
        }

        CrossSection At(float z) => SegmentCrossSection.Read(Em, RoadNetworkEditor.FindSegment(Em, new float3(150f, 0f, z), RoadSpec.SnapRadius, out _));

        static readonly SaveSection[] Sections = { new RoadSaveSection(), new JunctionSaveSection() };

        [Test]
        public void AStreetOffersACentreLineAndARailwayDoesNot()
        {
            CrossSection street = RoadPresets.Get(RoadPresets.LocalStreet);
            Assert.That(CentreLineEdits.HasCentreLine(street), Is.True);
            Assert.That(CentreLineEdits.OffersReturnRail(street), Is.False);
            CrossSection rail = RoadPresets.Get(RailPresets.DefaultId(RailKind.Metro, 2, Electrification.ThirdRail, RailRules.Current), GameSetup.Current.TrafficSides);
            Assert.That(CentreLineEdits.HasCentreLine(rail), Is.False);
            Assert.That(CentreLineEdits.OffersReturnRail(rail), Is.True);
            Assert.That(rail.HasReturnRail, Is.False, "off by default");
            Assert.That(rail.WithReturnRail(true).HasReturnRail, Is.True);
            Assert.That(street.WithReturnRail(true).ReturnRail, Is.False, "a street has no third rail to go with it");
        }

        [Test]
        public void TheChoiceIsAChangeTheDraftSeesAndTurnsRoundWithTheRoad()
        {
            CrossSection street = RoadPresets.Get(RoadPresets.LocalStreet);
            CrossSection chosen = street.WithCentreLine(CentreLineChoice.OvertakeForward);
            Assert.That(LaneDraft.Same(street, chosen), Is.False, "a new centre line is a change to rebuild");
            Assert.That(LaneDraft.Same(chosen, chosen.Clone()), Is.True, "a copy keeps it");
            Assert.That(chosen.Reversed().CentreLine, Is.EqualTo(CentreLineChoice.OvertakeBackward), "seen from the other end, the other traffic overtakes");
            Assert.That(chosen.Mirrored().CentreLine, Is.EqualTo(CentreLineChoice.OvertakeForward), "the directions stay when the sides change");
        }

        [Test]
        public void TheCentreLineAndTheReturnRailAreSaved()
        {
            Entity street = Build(RoadPresets.Get(RoadPresets.LocalStreet), -300f);
            Assert.That(RoadNetworkEditor.SetCrossSection(Em, street, At(-300f).WithCentreLine(CentreLineChoice.DoubleSolid), TerraformContext.ScenarioEditor, out _), Is.True);
            CrossSection metro = RoadPresets.Get(RailPresets.DefaultId(RailKind.Metro, 2, Electrification.ThirdRail, RailRules.Current), GameSetup.Current.TrafficSides);
            Build(metro.WithReturnRail(true), -700f);
            Assert.That(At(-300f).CentreLine, Is.EqualTo(CentreLineChoice.DoubleSolid), "written onto the segment");
            Assert.That(At(-700f).HasReturnRail, Is.True, "written onto the segment");

            var warnings = new List<string>();
            List<SaveChunk> chunks = WorldSaver.Capture(Em, Sections, warnings);
            Assert.That(chunks.Find(c => c.Id == "core.junctions").Version, Is.EqualTo(16));
            WorldSaver.Restore(Em, chunks, Sections, warnings);
            Assert.That(warnings, Is.Empty);
            Assert.That(At(-300f).CentreLine, Is.EqualTo(CentreLineChoice.DoubleSolid));
            Assert.That(At(-700f).HasReturnRail, Is.True);
        }

        [Test]
        public void AnOlderSaveHasTheRulesLine()
        {
            Entity street = Build(RoadPresets.Get(RoadPresets.LocalStreet), -1100f);
            Assert.That(RoadNetworkEditor.SetCrossSection(Em, street, At(-1100f).WithCentreLine(CentreLineChoice.Solid), TerraformContext.ScenarioEditor, out _), Is.True);
            var warnings = new List<string>();
            List<SaveChunk> chunks = WorldSaver.Capture(Em, Sections, warnings);

            // The same save written before version 11: the street's last three bytes, its centre line, return rail and (version 13) link flag, were not there.
            var older = new List<SaveChunk>();
            foreach (SaveChunk c in chunks)
            {
                if (c.Id != "core.junctions")
                {
                    older.Add(c);
                    continue;
                }

                var data = new byte[c.Data.Length - 7]; // and (version 15, #1177) the conductor rail's side and contact, and (version 16, #935) the motorcycle bays
                System.Array.Copy(c.Data, data, data.Length);
                older.Add(new SaveChunk(c.Id, 10, data));
            }

            WorldSaver.Restore(Em, older, Sections, warnings);
            Assert.That(warnings, Is.Empty);
            Assert.That(At(-1100f).CentreLine, Is.EqualTo(CentreLineChoice.Auto), "an older save follows the region's rules");
            Assert.That(At(-1100f).ReturnRail, Is.False);
        }
    }
}
