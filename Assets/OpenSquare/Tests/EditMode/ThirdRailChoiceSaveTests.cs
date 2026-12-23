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
    /// The conductor rail's side and contact per stretch (issue #1177) are written onto the segment, saved by core.junctions
    /// (version 15) and loaded back; an older save loads every stretch as its kind's rules say.
    /// </summary>
    public class ThirdRailChoiceSaveTests
    {
        World m_World;

        EntityManager Em => (m_World ??= new World("third rail choices")).EntityManager;

        [TearDown]
        public void TearDown()
        {
            m_World?.Dispose();
            m_World = null;
        }

        static readonly SaveSection[] Sections = { new RoadSaveSection(), new JunctionSaveSection() };

        static CrossSection Metro()
        {
            RailCrossSection rail = RailPresets.Compose(RailKind.Metro, 2, Electrification.ThirdRail, RailRules.Current ?? RailRules.Default());
            return RoadPresets.Get(rail.Id) ?? RailSections.FromRail(RailPresets.Get(rail.Id) ?? rail);
        }

        CrossSection At(float z) => SegmentCrossSection.Read(Em, RoadNetworkEditor.FindSegment(Em, new float3(150f, 0f, z), RoadSpec.SnapRadius, out _));

        void Build(CrossSection section, float z) =>
            RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(0f, 0f, z), new float3(300f, 0f, z)), section, TerraformContext.ScenarioEditor, out _);

        [Test]
        public void TheChoicesAreSavedAndLoaded()
        {
            CrossSection chosen = Metro().WithThirdRailSide(ThirdRailPlacement.AwayFromPlatform).WithThirdRailContact(ThirdRailContact.Bottom);
            Assume.That(chosen.ThirdRailSideChoice, Is.Not.EqualTo(0), "the metro preset has a third rail");
            Build(chosen, -300f);
            Assert.That(ThirdRailChoices.Side(At(-300f)), Is.EqualTo(ThirdRailPlacement.AwayFromPlatform), "written onto the segment");

            var warnings = new List<string>();
            List<SaveChunk> chunks = WorldSaver.Capture(Em, Sections, warnings);
            Assert.That(chunks.Find(c => c.Id == "core.junctions").Version, Is.EqualTo(16));
            WorldSaver.Restore(Em, chunks, Sections, warnings);
            Assert.That(warnings, Is.Empty);
            Assert.That(ThirdRailChoices.Side(At(-300f)), Is.EqualTo(ThirdRailPlacement.AwayFromPlatform), "loaded");
            Assert.That(ThirdRailChoices.Contact(At(-300f)), Is.EqualTo(ThirdRailContact.Bottom));
        }

        [Test]
        public void AnOlderSaveFollowsTheKindsRules()
        {
            Build(Metro().WithThirdRailSide(ThirdRailPlacement.Left).WithThirdRailContact(ThirdRailContact.Side), -700f);
            var warnings = new List<string>();
            var older = new List<SaveChunk>();
            foreach (SaveChunk c in WorldSaver.Capture(Em, Sections, warnings))
            {
                if (c.Id != "core.junctions")
                {
                    older.Add(c);
                    continue;
                }

                // The same save written before version 15: the stretch's last two bytes, its side and contact, were not there.
                var data = new byte[c.Data.Length - 4]; // and (version 16, #935) the motorcycle bays
                System.Array.Copy(c.Data, data, data.Length);
                older.Add(new SaveChunk(c.Id, 14, data));
            }

            WorldSaver.Restore(Em, older, Sections, warnings);
            Assert.That(warnings, Is.Empty);
            Assert.That(At(-700f).ThirdRailSideChoice, Is.EqualTo(0), "the kind's side");
            Assert.That(At(-700f).ThirdRailContactChoice, Is.EqualTo(0), "the kind's contact");
        }
    }
}
