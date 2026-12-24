using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Stations;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// What carries a drawn platform (#1398) on built track: a platform drawn on the ground keeps its carrier, the save
    /// block <c>platforms.structure</c> brings it back, and a platform without one (drawn before #1398) stays without.
    /// The offers themselves are judged and priced in <see cref="PlatformOfferTests"/> (plain .NET).
    /// </summary>
    public class PlatformStructureTests
    {
        static readonly SaveSection[] Sections =
        {
            new RoadSaveSection(), new JunctionSaveSection(), new StationSaveSection(), new PlatformSaveSection(), new StationPartSaveSection(),
        };

        World m_World;
        EntityManager Em => m_World.EntityManager;

        [SetUp]
        public void SetUp() => m_World = new World("platform structures");

        [TearDown]
        public void TearDown() => m_World.Dispose();

        /// <summary>Double main-line track at 80 km/h along +x at <paramref name="z"/>, on flat ground; the segment.</summary>
        Entity Track(float z)
        {
            string id = RailPresets.Compose(RailKind.Heavy, 2, Electrification.Overhead, RailRules.Current).Id;
            CrossSection section = RoadPresets.Get(id).Clone();
            section.SpeedLimit = 80f / 3.6f;
            int built = RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(0f, 0f, z), new float3(600f, 0f, z)), section, TerraformContext.ScenarioEditor, out _);
            Assert.That(built, Is.GreaterThan(0), "the track was laid");
            return RoadNetworkEditor.FindSegment(Em, new float3(375f, 0f, z), RoadSpec.SnapRadius, out _);
        }

        Entity Draw(float z)
        {
            Track(z);
            var command = new DrawPlatformCommand(new float3(375f, 0f, z), 300f, 450f, -1, 4f);
            Assert.That(command.Validate(), Is.Null);
            command.Apply(Em, 0);
            Assert.That(command.Platform, Is.Not.EqualTo(Entity.Null), command.Reason);
            return command.Platform;
        }

        [Test]
        public void APlatformOnTheGroundKeepsItsCarrierAndTheSaveBringsItBack()
        {
            Entity carried = Draw(0f);
            Assert.That(PlatformSites.CarrierOf(Em, carried), Is.EqualTo(PlatformCarrier.Ground));
            Assert.That(StationBoxes.BoxOf(Em, carried), Is.EqualTo(Entity.Null), "no box on the ground");
            Em.SetComponentData(carried, new PlatformStructure { Carrier = PlatformCarrier.Viaduct, CostCents = 300_000_000, AreaM2 = 600f });
            Entity before = Draw(400f);
            Em.RemoveComponent<PlatformStructure>(before);   // as drawn before #1398

            var warnings = new List<string>();
            WorldSaver.Restore(Em, WorldSaver.Capture(Em, Sections, warnings), Sections, warnings);
            Assert.That(warnings, Is.Empty);

            int withCarrier = 0, without = 0;
            foreach (Entity e in StationQueries.Platforms(Em))
            {
                if (Em.HasComponent<PlatformStructure>(e))
                {
                    withCarrier++;
                    PlatformStructure s = Em.GetComponentData<PlatformStructure>(e);
                    Assert.That(s.Carrier, Is.EqualTo(PlatformCarrier.Viaduct));
                    Assert.That(s.CostCents, Is.EqualTo(300_000_000L));
                    Assert.That(s.AreaM2, Is.EqualTo(600f));
                }
                else
                {
                    without++;
                }
            }

            Assert.That(withCarrier, Is.EqualTo(1));
            Assert.That(without, Is.EqualTo(1), "a platform drawn before #1398 loads as it was");
        }
    }
}
