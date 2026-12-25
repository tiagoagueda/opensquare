using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core.Blueprints;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Stations;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Drawn stations copied into a blueprint (#1523): whole ones only, put down again on another track as they stood, at
    /// the same price; what a blueprint cannot hold is left out with its reason.
    /// </summary>
    public class StationCopyTests
    {
        World m_World;
        EntityManager Em => m_World.EntityManager;

        [SetUp]
        public void SetUp()
        {
            m_World = new World("station copies");
            Entity clock = Em.CreateEntity(typeof(Core.SimClock));
            Em.SetComponentData(clock, Core.SimClock.Create(1, Core.Calendar.GameCalendar.DefaultStartMs));
            Track(new float3(0f, 0f, 0f), new float3(600f, 0f, 0f));
            Track(new float3(1000f, 0f, -300f), new float3(1000f, 0f, 300f));
        }

        [TearDown]
        public void TearDown() => m_World.Dispose();

        void Track(float3 from, float3 to)
        {
            CrossSection section = RoadPresets.Get(RailPresets.Compose(RailKind.Heavy, 2, Electrification.Overhead, RailRules.Current).Id).Clone();
            section.SpeedLimit = 120f / 3.6f;
            Assert.That(RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(from, to), section, TerraformContext.ScenarioEditor, out _), Is.GreaterThan(0), "the track was laid");
        }

        static Blueprint Shipped(string name)
        {
            foreach (string start in new[] { TestContext.CurrentContext.TestDirectory, Directory.GetCurrentDirectory() })
            {
                for (string d = Path.GetFullPath(start); d != null; d = Path.GetDirectoryName(d))
                {
                    string file = Path.Combine(d, "Assets", "StreamingAssets", "Packages", StationPresetIds.Package, "presets", name + Blueprint.Extension);
                    if (File.Exists(file)) return Blueprint.Parse(File.ReadAllText(file), new List<string>());
                }
            }

            Assert.Fail("core.stations is in the checkout");
            return null;
        }

        PlacePresetCommand Place(Blueprint blueprint, in PresetPose pose)
        {
            var place = new PlacePresetCommand(string.Empty, null, null, StationPresets.Platforms(blueprint, pose), StationPresets.Parts(blueprint, pose),
                blueprint.StationNames.ToArray(), exempt: false, editor: false);
            Assert.That(place.Validate(), Is.Null);
            place.Apply(Em, 1);
            Assert.That(place.Reason, Is.Null);
            return place;
        }

        PlacePresetCommand Place(string name, float x)
        {
            Blueprint b = Shipped(name);
            return Place(b, StationPresets.PoseAt(Em, b, new float2(x, 3f), 90f, false));
        }

        static bool OnFirstTrack(float2 p) => p.x < 700f;

        [Test]
        public void AStationIsPutDownOnAnotherTrackAsItStood()
        {
            PlacePresetCommand first = Place("main", 300f);
            Entity station = first.Built.Stations[0];
            List<Entity> platforms = StationQueries.PlatformsOf(Em, station), parts = StationQueries.PartsOf(Em, station);
            var leftOut = new List<string>();
            Blueprint copy = StationCopier.Take(Em, OnFirstTrack, leftOut, out PresetPose from);
            Assert.That(copy, Is.Not.Null);
            Assert.That(leftOut, Is.Empty);
            Assert.That(copy.Platforms.Count, Is.EqualTo(platforms.Count));
            Assert.That(copy.Parts.Count, Is.EqualTo(parts.Count));

            // Through its file, as one saved and picked again.
            var problems = new List<string>();
            copy.Name = "Copy";
            Blueprint read = Blueprint.Parse(copy.ToJson(), problems);
            Assert.That(problems, Is.Empty);
            PresetPose to = StationPresets.PoseAt(Em, read, new float2(1003f, 0f), 0f, false);
            PlacePresetCommand second = Place(read, to);
            Assert.That(second.CostCents, Is.EqualTo(first.CostCents).Within(0.1).Percent, "the same station at the same price");
            Assert.That(second.Built.Stations.Count, Is.EqualTo(1));
            List<Entity> platforms2 = StationQueries.PlatformsOf(Em, second.Built.Stations[0]), parts2 = StationQueries.PartsOf(Em, second.Built.Stations[0]);
            Assert.That(platforms2.Count, Is.EqualTo(platforms.Count));
            Assert.That(parts2.Count, Is.EqualTo(parts.Count));
            for (int i = 0; i < platforms.Count; i++)
            {
                Simulation.Stations.Platform a = Em.GetComponentData<Simulation.Stations.Platform>(platforms[i]), b = Em.GetComponentData<Simulation.Stations.Platform>(platforms2[i]);
                Assert.That(b.Length, Is.EqualTo(a.Length).Within(0.2f));
                Assert.That((b.Side, b.Width, b.EndWidth, b.HeightMm), Is.EqualTo((a.Side, a.Width, a.EndWidth, a.HeightMm)));
            }

            for (int i = 0; i < parts.Count; i++)
            {
                StationPart a = Em.GetComponentData<StationPart>(parts[i]), b = Em.GetComponentData<StationPart>(parts2[i]);
                Assert.That(b.Kind, Is.EqualTo(a.Kind));
                Assert.That(b.Unit.ToString(), Is.EqualTo(a.Unit.ToString()));
                float2 stood = from.Local(a.Position.xz), stands = to.Local(b.Position.xz);
                Assert.That(math.distance(stood, stands), Is.LessThan(0.5f), a.Kind + " stands where it stood in its station");
                Assert.That(b.Position.y, Is.EqualTo(a.Position.y).Within(0.3f), a.Kind.ToString());
                Assert.That(math.abs(PresetPose.Difference(from.LocalYaw(math.degrees(a.Yaw)), to.LocalYaw(math.degrees(b.Yaw)))), Is.LessThan(0.5f), a.Kind.ToString());
                Assert.That(StationEditor.LinksOf(Em, parts2[i]).Count, Is.EqualTo(StationEditor.LinksOf(Em, parts[i]).Count), a.Kind + " links as much");
            }
        }

        [Test]
        public void TwoStationsKeepTheirOwnParts()
        {
            Entity a = Place("ordinary", 100f).Built.Stations[0], b = Place("ordinary", 450f).Built.Stations[0];
            Assert.That(a, Is.Not.EqualTo(b));
            Blueprint copy = StationCopier.Take(Em, OnFirstTrack, null, out _);
            Assert.That(copy.StationNames.Count, Is.EqualTo(2));
            PlacePresetCommand again = Place(copy, new PresetPose(1000f, -200f, 0f, false));
            Assert.That(again.Built.Stations.Count, Is.EqualTo(2));
            foreach (Entity s in again.Built.Stations)
            {
                Assert.That(StationQueries.PlatformsOf(Em, s).Count, Is.EqualTo(1));
                Assert.That(StationQueries.PartsOf(Em, s).Count, Is.EqualTo(StationQueries.PartsOf(Em, a).Count));
            }
        }

        [Test]
        public void AStationHalfInsideIsLeftOutAndSaid()
        {
            Place("ordinary", 300f);
            var leftOut = new List<string>();
            Assert.That(StationCopier.Take(Em, p => p.x < 300f, leftOut, out _), Is.Null);
            Assert.That(leftOut, Is.EqualTo(new[] { StationCopier.PartlyInside }));
            leftOut.Clear();
            Assert.That(StationCopier.Take(Em, p => p.x > 900f, leftOut, out _), Is.Null);
            Assert.That(leftOut, Is.Empty, "one not touched is not spoken of");
        }

        [Test]
        public void ALandmarksStationIsLeftOutAndSaid()
        {
            Entity platform = Place("ordinary", 300f).Built.Stations[0];
            platform = StationQueries.PlatformsOf(Em, platform)[0];
            Simulation.Stations.Platform p = Em.GetComponentData<Simulation.Stations.Platform>(platform);
            p.Flags |= PlatformFlags.Exempt;
            Em.SetComponentData(platform, p);
            var leftOut = new List<string>();
            Assert.That(StationCopier.Take(Em, OnFirstTrack, leftOut, out _), Is.Null);
            Assert.That(leftOut, Is.EqualTo(new[] { StationCopier.OfLandmark }));
        }
    }
}
