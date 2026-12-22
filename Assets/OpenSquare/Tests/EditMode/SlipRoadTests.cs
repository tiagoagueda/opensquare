using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Modding;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Roads.Osm;
using OpenSquare.Core;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Terrain;
using OpenSquare.Scripting;
using OpenSquare.Simulation.Roads;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Slip roads keep being slip roads (issue #1244): the import marks an OSM <c>*_link</c> way's cross-section as
    /// a link, copies of it keep the mark, it is written onto the segment and saved (core.junctions version 13), an
    /// older save loads with no links, and the shipped rulesets give links their own grade and design speed.
    /// </summary>
    public class SlipRoadTests
    {
        World m_World;

        EntityManager Em => (m_World ??= new World("slip roads")).EntityManager;

        [TearDown]
        public void TearDown()
        {
            m_World?.Dispose();
            m_World = null;
        }

        static readonly SaveSection[] Sections = { new RoadSaveSection(), new JunctionSaveSection() };

        static OsmStreetProfile Way(params string[] tags)
        {
            var dictionary = new Dictionary<string, string>();
            for (int i = 0; i < tags.Length; i += 2) dictionary[tags[i]] = tags[i + 1];
            return OsmStreetTags.Read(dictionary);
        }

        CrossSection At(float z) => SegmentCrossSection.Read(Em, RoadNetworkEditor.FindSegment(Em, new float3(150f, 0f, z), RoadSpec.SnapRadius, out _));

        void Build(CrossSection section, float z) =>
            RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(0f, 0f, z), new float3(300f, 0f, z)), section, TerraformContext.ScenarioEditor, out _);

        [Test]
        public void TheImportMarksALinksCrossSectionAndCopiesKeepIt()
        {
            var sections = new OsmStreetSections();
            CrossSection ramp = sections.For(Way("highway", "motorway_link", "oneway", "yes", "lanes", "1"));
            CrossSection road = sections.For(Way("highway", "motorway", "oneway", "yes", "lanes", "1"));
            Assert.That(ramp.Link, Is.True);
            Assert.That(road.Link, Is.False);
            Assert.That(ramp, Is.Not.SameAs(road), "never shared with its road");
            Assert.That(ramp.Class, Is.EqualTo(RoadClass.Motorway));
            Assert.That(ramp.Clone().Link, Is.True);
            Assert.That(ramp.Mirrored().Link, Is.True);
            Assert.That(ramp.Reversed().Link, Is.True);
            Assert.That(RoadPresets.Get(RoadPresets.Motorway).Link, Is.False, "a road the player draws is no link");
        }

        [Test]
        public void ALinkIsSaved()
        {
            CrossSection ramp = new OsmStreetSections().For(Way("highway", "trunk_link", "oneway", "yes", "lanes", "1"));
            Build(ramp, -300f);
            Build(RoadPresets.Get(RoadPresets.Motorway), -700f);
            Assert.That(At(-300f).Link, Is.True, "written onto the segment");
            Assert.That(At(-700f).Link, Is.False);

            var warnings = new List<string>();
            List<SaveChunk> chunks = WorldSaver.Capture(Em, Sections, warnings);
            Assert.That(chunks.Find(c => c.Id == "core.junctions").Version, Is.EqualTo(15));
            WorldSaver.Restore(Em, chunks, Sections, warnings);
            Assert.That(warnings, Is.Empty);
            Assert.That(At(-300f).Link, Is.True, "loaded");
            Assert.That(At(-700f).Link, Is.False);
        }

        [Test]
        public void AnOlderSaveHasNoLinks()
        {
            // One road only, so the save's last bytes are its link flag and (version 15, #1177) its conductor rail's side and contact.
            Build(new OsmStreetSections().For(Way("highway", "trunk_link", "oneway", "yes", "lanes", "1")), -1100f);
            var warnings = new List<string>();
            List<SaveChunk> chunks = WorldSaver.Capture(Em, Sections, warnings);

            // The same save written before version 13: the link's last byte, its flag, was not there.
            var older = new List<SaveChunk>();
            foreach (SaveChunk c in chunks)
            {
                if (c.Id != "core.junctions")
                {
                    older.Add(c);
                    continue;
                }

                var data = new byte[c.Data.Length - 3]; // and (version 15, #1177) the conductor rail's side and contact
                System.Array.Copy(c.Data, data, data.Length);
                older.Add(new SaveChunk(c.Id, 12, data));
            }

            WorldSaver.Restore(Em, older, Sections, warnings);
            Assert.That(warnings, Is.Empty);
            Assert.That(At(-1100f).Link, Is.False, "an older save has no links");
            Assert.That(At(-1100f).Class, Is.EqualTo(RoadClass.Trunk), "and keeps the road's class");
        }

        static Ruleset LoadShipped(string packageId)
        {
            using ModPackage package = ModPackage.Open(Path.Combine(Application.streamingAssetsPath, "Packages", packageId));
            SimClock clock = SimClock.Create(42, GameCalendar.ToMilliseconds(2026, 1, 1, 6));
            return Ruleset.Load(package, package.Manifest.Rulesets[0], clock);
        }

        [Test]
        public void TheShippedRulesetsGiveLinksTheirOwnGradeAndSpeed()
        {
            using Ruleset pt = LoadShipped("core.rules-portugal");
            RoadClassRule a = pt.RoadClass("autoestrada");
            Assert.That((a.LinkMaxGradeBp, a.LinkDesignSpeedKmh), Is.EqualTo((800, 60)));
            Assert.That(a.LinkMinCurveRadiusCm, Is.EqualTo(13_000), "from the radius table at 60 km/h");
            Assert.That(Rules.LinkGradesOf(pt)(RoadClass.Motorway), Is.EqualTo(0.08f));
            Assert.That(Rules.LinkGradesOf(pt)(RoadClass.Trunk), Is.EqualTo(0.08f));
            Assert.That(Rules.LinkGradesOf(pt)(RoadClass.Local), Is.Null, "no link grade named: the class's own");
            Assert.That(Rules.LinkCurvesOf(pt)(RoadClass.Motorway), Is.EqualTo((60f, 130f)));
            Assert.That(pt.RoadClass("ic").LinkMaxGradeBp, Is.EqualTo(0), "left out");

            foreach (string id in new[] { "core.rules", "core.rules-france" })
            {
                using Ruleset r = LoadShipped(id);
                float? motorway = Rules.LinkGradesOf(r)(RoadClass.Motorway), trunk = Rules.LinkGradesOf(r)(RoadClass.Trunk);
                Assert.That(motorway, Is.Not.Null, id);
                Assert.That(trunk, Is.Not.Null, id);
                Assert.That(Rules.LinkCurvesOf(r)(RoadClass.Motorway), Is.Not.Null, id);
            }
        }

        [Test]
        public void TheShippedRulesetsGiveImportedTollsADefaultPerClass()
        {
            // #1369: until there is a toll policy, an imported toll charges its road class's default.
            using Ruleset pt = LoadShipped("core.rules-portugal");
            Assert.That((pt.RoadClass("autoestrada").TollCents, pt.RoadClass("autoestrada").TollStopMs), Is.EqualTo((200L, 12_000)));
            Assert.That(Rules.TollsOf(pt)(RoadClass.Motorway), Is.EqualTo((200, 12_000)));
            Assert.That(Rules.TollsOf(pt)(RoadClass.Trunk), Is.EqualTo((100, 12_000)));
            Assert.That(Rules.TollsOf(pt)(RoadClass.Local), Is.Null, "no toll named");
            using Ruleset fr = LoadShipped("core.rules-france");
            Assert.That(Rules.TollsOf(fr)(RoadClass.Motorway), Is.EqualTo((300, 12_000)));
            Assert.That(Rules.TollsOf(fr)(RoadClass.Trunk), Is.Null, "routes départementales charge none");
            using Ruleset def = LoadShipped("core.rules");
            Assert.That(Rules.TollsOf(def)(RoadClass.Motorway), Is.EqualTo((200, 12_000)));
        }
    }
}
