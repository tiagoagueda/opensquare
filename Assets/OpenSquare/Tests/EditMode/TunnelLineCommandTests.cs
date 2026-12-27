using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Underground;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Underground;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>Utility lines chosen one by one for a tunnel, and laid in or taken out of one that stands (#1745), on a real (in-memory) map.</summary>
    public class TunnelLineCommandTests
    {
        /// <summary>Flat ground with a hill 40 m high in the middle.</summary>
        sealed class Hill : IHeightSource
        {
            public void FillTile(in MapDefinition map, TileKey key, float[] heights)
            {
                int step = 1 << key.Level;
                for (int j = 0; j < HeightTile.Size; j++)
                for (int i = 0; i < HeightTile.Size; i++)
                {
                    int gi = math.min(((key.X << HeightTile.Shift) + i) * step, map.SamplesX - 1);
                    int gj = math.min(((key.Z << HeightTile.Shift) + j) * step, map.SamplesZ - 1);
                    float2 p = map.Min + new float2(gi, gj) * map.CellSize;
                    heights[(j << HeightTile.Shift) + i] = 20f + 40f * math.exp(-math.lengthsq(p) / (120f * 120f));
                }
            }

            public void Dispose()
            {
            }
        }

        World m_World;
        EntityManager Em => m_World.EntityManager;

        static readonly Bezier3 ThroughTheHill = Bezier3.Line(new float3(-400, 0, 0), new float3(400, 0, 0));

        [SetUp]
        public void SetUp()
        {
            m_World = new World("Tunnel Lines Test World");
            MapSession.Open(new TerrainMap(MapDefinition.Create(2048f, 2048f, 8f), new Hill()), "Hill");
        }

        [TearDown]
        public void TearDown()
        {
            MapSession.Close();
            GroundModel.Current = null;
            RoadEngineering.Reset();
            m_World.Dispose();
        }

        /// <summary>Builds the default street through the hill, finished at once, and returns the middle of its tunnel.</summary>
        float3 BuildTunnel(CrossSection section, out TunnelOperationsSystem.Tunnel tunnel)
        {
            RoadNetworkEditor.BuildRoad(Em, ThroughTheHill, section, RoadVerticalMode.ConstantSlopeTunnel, TerraformContext.ScenarioEditor, out _, out _);
            using EntityQuery q = Em.CreateEntityQuery(typeof(RoadSegment), typeof(RoadTunnel));
            using NativeArray<Entity> segments = q.ToEntityArray(Allocator.Temp);
            Assert.That(segments.Length, Is.GreaterThan(0), "a tunnel was built");
            float3 at = Em.GetComponentData<RoadSegment>(segments[0]).Curve.Position(0.5f);
            tunnel = TunnelOperationsSystem.FindTunnel(Em, at, 12f);
            Assert.That(tunnel, Is.Not.Null);
            return at;
        }

        bool Everywhere(TunnelOperationsSystem.Tunnel tunnel, BoreLine line)
        {
            foreach (Entity e in (tunnel.Whole ?? tunnel).Segments)
            {
                if (!BoreLines.Of(SegmentCrossSection.Read(Em, e)).Has(line)) return false;
            }

            return true;
        }

        [Test]
        public void ALineIsLaidThroughAStandingTunnelAndTakenOutAgain()
        {
            float3 at = BuildTunnel(RoadPresets.Get(RoadPresets.Default), out TunnelOperationsSystem.Tunnel tunnel);
            Assert.That(TunnelOperationsSystem.LinesOf(Em, tunnel), Is.EqualTo(BoreLineSet.None), "a bare street carries nothing");

            Assert.That(TunnelOperationsSystem.PriceLine(Em, tunnel, BoreLine.Fibre, true, TunnelRules.Current, out long cents), Is.Null);
            Assert.That(cents, Is.GreaterThan(0));
            var lay = new SetTunnelLineCommand(at, BoreLine.Fibre, true);
            lay.Apply(Em, 1);
            Assert.That(lay.Applied, Is.True, lay.Refusal);
            Assert.That(lay.CostCents, Is.EqualTo(cents), "the price the card showed");
            Assert.That(Everywhere(tunnel, BoreLine.Fibre), Is.True, "from end to end");
            Assert.That(TunnelOperationsSystem.LinesOf(Em, tunnel), Is.EqualTo(BoreLineSet.Fibre));

            var again = new SetTunnelLineCommand(at, BoreLine.Fibre, true);
            again.Apply(Em, 2);
            Assert.That(again.Applied, Is.False);
            Assert.That(again.Refusal, Is.Not.Null);

            // A second voltage lies beside the first: neither replaces the other.
            new SetTunnelLineCommand(at, BoreLine.LowVoltage, true).Apply(Em, 3);
            new SetTunnelLineCommand(at, BoreLine.MediumVoltage, true).Apply(Em, 4);
            Assert.That(Everywhere(tunnel, BoreLine.LowVoltage) && Everywhere(tunnel, BoreLine.MediumVoltage), Is.True);

            Assert.That(TunnelOperationsSystem.PriceLine(Em, tunnel, BoreLine.Fibre, false, TunnelRules.Current, out long removal), Is.Null);
            Assert.That(removal, Is.GreaterThan(0).And.LessThan(cents), "taking it out costs less than laying it");
            var take = new SetTunnelLineCommand(at, BoreLine.Fibre, false);
            take.Apply(Em, 5);
            Assert.That(take.Applied, Is.True, take.Refusal);
            Assert.That(TunnelOperationsSystem.LinesOf(Em, tunnel).Has(BoreLine.Fibre), Is.False);
            Assert.That(TunnelOperationsSystem.LinesOf(Em, tunnel).Has(BoreLine.MediumVoltage), Is.True, "the others stay");
        }

        [Test]
        public void AStandingTunnelRefusesWhatItsBoresCannotCarry()
        {
            float3 at = BuildTunnel(RoadPresets.Get(RoadPresets.Default), out TunnelOperationsSystem.Tunnel tunnel);
            BoreLineSite site = TunnelOperationsSystem.LineSite(Em, tunnel);
            foreach (BoreLine line in new[] { BoreLine.Gas, BoreLine.Transmission })
            {
                string rule = BoreLines.RefusalToAdd(BoreLineSet.None, line, site, TunnelRules.Current.Lines);
                var command = new SetTunnelLineCommand(at, line, true);
                command.Apply(Em, 1);
                // The command says what the rules say of these bores (a plain bore has no place apart from the traffic).
                if (rule != null)
                {
                    Assert.That(command.Applied, Is.False, line.ToString());
                    Assert.That(command.Refusal, Is.Not.Null, line.ToString());
                    Assert.That(TunnelOperationsSystem.LinesOf(Em, tunnel).Has(line), Is.False, line.ToString());
                }
            }

            var nowhere = new SetTunnelLineCommand(new float3(900f, 0f, 900f), BoreLine.Water, true);
            nowhere.Apply(Em, 2);
            Assert.That(nowhere.Applied, Is.False);
            Assert.That(nowhere.Refusal, Is.Not.Null);
        }

        [Test]
        public void ATunnelIsPlannedWithTheLinesItsBoresCanCarryOnly()
        {
            CrossSection street = RoadPresets.Get(RoadPresets.Default);
            CrossSection light = BoreLines.Apply(street, BoreLineSet.Water | BoreLineSet.Fibre | BoreLineSet.MediumVoltage);
            RoadPlan fine = RoadNetworkEditor.Plan(Em, ThroughTheHill, light, RoadVerticalMode.ConstantSlopeTunnel, TerraformContext.Game);
            Assert.That(fine.Valid, Is.True, fine.Tunnel.Problem);
            Assert.That(TunnelOperationsSystem.LinesRefusal(fine, light), Is.Null);

            // What the plan says of a gas main is what the rules say of its bores: refused beside the traffic.
            CrossSection gas = BoreLines.Apply(street, BoreLineSet.Gas);
            RoadPlan plan = RoadNetworkEditor.Plan(Em, ThroughTheHill, gas, RoadVerticalMode.ConstantSlopeTunnel, TerraformContext.Game);
            string rule = TunnelOperationsSystem.LinesRefusal(plan, gas);
            if (rule != null)
            {
                Assert.That(plan.Valid, Is.False);
                Assert.That(plan.Issue, Is.EqualTo(RoadPlan.Problem.Tunnel));
                Assert.That(plan.Tunnel.Problem, Is.EqualTo(rule));
                var build = new BuildRoadCommand(ThroughTheHill, TerraformContext.ScenarioEditor, gas, RoadVerticalMode.ConstantSlopeTunnel);
                build.Apply(Em, 1);
                Assert.That(build.SegmentsCreated, Is.EqualTo(0), "the command refuses what the tool says it cannot build");
                Assert.That(build.Reason, Is.Not.Null);
            }

            // Out of a tunnel the same street is built: the rules are the bore's.
            Assert.That(RoadNetworkEditor.Plan(Em, Bezier3.Line(new float3(-900, 0, 700), new float3(-600, 0, 700)), gas, RoadVerticalMode.FollowTerrain, TerraformContext.Game).Valid, Is.True);
        }
    }
}
