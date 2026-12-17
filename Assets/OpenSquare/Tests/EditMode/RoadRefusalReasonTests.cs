using System;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Simulation.Roads;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// A refused build's reason is the road tool's sentence for its problem, with
    /// the way's own noun (#1181): a railway's never says "road", and no reason
    /// shows an internal name.
    /// </summary>
    public class RoadRefusalReasonTests
    {
        static World NewWorld(string name)
        {
            var world = new World(name);
            Entity clock = world.EntityManager.CreateEntity(typeof(SimClock));
            world.EntityManager.SetComponentData(clock, SimClock.Create(1, Core.Calendar.GameCalendar.DefaultStartMs));
            return world;
        }

        static CrossSection Railway() => RailSections.FromRail(RailPresets.Get(RailPresets.Default));

        [Test]
        public void TheWordingsProblemsAreThePlansProblems()
        {
            string[] plan = Enum.GetNames(typeof(RoadPlan.Problem));
            string[] text = Enum.GetNames(typeof(BuildProblem));
            Assert.That(text, Is.EqualTo(plan), "BuildProblem mirrors RoadPlan.Problem, name for name and in order");
            foreach (RoadPlan.Problem p in Enum.GetValues(typeof(RoadPlan.Problem)))
            {
                Assert.That(((BuildProblem)(int)p).ToString(), Is.EqualTo(p.ToString()));
            }
        }

        [Test]
        public void TheNounComesFromTheCrossSection()
        {
            Assert.That(RoadPlanText.NounOf(Railway()), Is.EqualTo(WayNoun.Railway));
            Assert.That(RoadPlanText.NounOf(RoadPresets.Get(RoadPresets.TramTrack)), Is.EqualTo(WayNoun.TramTrack));
            Assert.That(RoadPlanText.NounOf(RoadPresets.Get(RoadPresets.LocalStreet)), Is.EqualTo(WayNoun.Street));
            Assert.That(RoadPlanText.NounOf(RoadPresets.Get(RoadPresets.TramStreet)), Is.EqualTo(WayNoun.Street), "trams in a street");
            Assert.That(RoadPlanText.NounOf(RoadPresets.Get(RoadPresets.Motorway)), Is.EqualTo(WayNoun.Road));
            Assert.That(RoadPlanText.NounOf(RoadPresets.Get(RoadPresets.Footpath)), Is.EqualTo(WayNoun.Path));

            string metroId = RailPresets.Ids.FirstOrDefault(id => RailPresets.Get(id)?.Kind == RailKind.Metro);
            Assert.That(metroId, Is.Not.Null, "a metro preset");
            Assert.That(RoadPlanText.NounOf(RailSections.FromRail(RailPresets.Get(metroId))), Is.EqualTo(WayNoun.Metro));
        }

        [Test]
        public void ARefusedRailwaySaysWhyInTheToolsWords()
        {
            using World world = NewWorld("refused railway");
            EntityManager em = world.EntityManager;
            CrossSection railway = Railway();

            // A railway turning through a right angle in 60 m: far tighter than any main line may curve.
            Bezier3 curve = Bezier3.FromQuadratic(new float3(0f, 0f, 0f), new float3(60f, 0f, 0f), new float3(60f, 0f, 60f));
            RoadPlan plan = RoadNetworkEditor.Plan(em, curve, railway, RoadVerticalMode.FollowTerrain, TerraformContext.ScenarioEditor);
            Assert.That(plan.Issue, Is.EqualTo(RoadPlan.Problem.TooTightCurve));

            var build = new BuildRoadCommand(curve, TerraformContext.ScenarioEditor, railway);
            build.Apply(em, 0);
            Assert.That(build.SegmentsCreated, Is.EqualTo(0));
            Assert.That(build.Problem, Is.EqualTo(RoadPlan.Problem.TooTightCurve));
            Assert.That(build.Reason, Is.EqualTo(RoadPlanText.Why(plan, railway)), "the sentence the road tool shows");
            Assert.That(build.Reason, Does.StartWith("Too tight a curve for this railway"));
            Assert.That(build.Reason.ToLowerInvariant(), Does.Not.Contain("road"));
            Assert.That(build.Reason, Does.Not.Contain(nameof(RoadPlan.Problem.TooTightCurve)));
        }

        [Test]
        public void ARefusedStreetSaysWhyToo()
        {
            using World world = NewWorld("refused street");
            EntityManager em = world.EntityManager;

            // Half a metre of street: too short to build.
            var build = new BuildRoadCommand(Bezier3.Line(new float3(0f, 0f, 0f), new float3(0.5f, 0f, 0f)), TerraformContext.ScenarioEditor,
                RoadPresets.Get(RoadPresets.LocalStreet));
            build.Apply(em, 0);
            Assert.That(build.SegmentsCreated, Is.EqualTo(0));
            Assert.That(build.Problem, Is.EqualTo(RoadPlan.Problem.TooShort));
            Assert.That(build.Reason, Is.EqualTo("Too short."));
        }
    }
}
