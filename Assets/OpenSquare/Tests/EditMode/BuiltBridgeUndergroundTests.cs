using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core;
using OpenSquare.Core.Geology;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Underground;
using OpenSquare.Core.Utilities;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Underground;
using Unity.Entities;
using Unity.Mathematics;
using NVector2 = System.Numerics.Vector2;

namespace OpenSquare.Tests
{
    /// <summary>
    /// A tunnel may not be driven through the foundations of a bridge built with the road and rail tools, and may pass
    /// between two of its piers or below one (issue #1686, <see cref="BuiltBridgeFoundations"/>). Flat ground at 30 m; a
    /// viaduct 20 m over it along z, so tall that it stands on piles; tunnels along x. The soil is not known, so the
    /// ground is even; what it changes is in <see cref="BridgeSoilUndergroundTests"/> (#1716).
    /// </summary>
    public class BuiltBridgeUndergroundTests
    {
        const string Refusal = "Runs into the foundations of a bridge.";

        World m_World;
        EntityManager Em => m_World.EntityManager;
        GameSetup m_OldSetup;

        [SetUp]
        public void SetUp()
        {
            m_World = new World("Built Bridge Underground Test World");
            m_OldSetup = GameSetup.Current;
            GameSetup.Current = new GameSetup();
            GameSession.IsScenarioEditor = false;
            MapSession.Open(new TerrainMap(MapDefinition.Create(2048f, 2048f, 8f), new FlatHeightSource(30f)), "Flat");
            MapGeology.Current = null;
        }

        [TearDown]
        public void TearDown()
        {
            GameSession.IsScenarioEditor = false;
            GameSetup.Current = m_OldSetup;
            MapSession.Close();
            GroundModel.Current = null;
            RoadEngineering.Reset();
            BridgeRules.Current = null;
            m_World.Dispose();
        }

        void Viaduct(float x = 0f) =>
            Assert.That(RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(x, 0, -200), new float3(x, 0, 200)), null,
                RoadVerticalMode.ConstantSlopeElevated, TerraformContext.ScenarioEditor, out _, out _, shape: new RoadShape(BridgeStyle.Auto, 20f, 20f)), Is.EqualTo(1));

        /// <summary>The viaduct's foundations, in order along it.</summary>
        List<UndergroundVolume> Foundations() => UndergroundIndex.Collect(Em).FindAll(v => BridgeUnderground.IsBuilt(v.Owner));

        static float MiddleZ(UndergroundVolume v) => (v.A.Z + v.B.Z) * 0.5f;

        /// <summary>A tunnel under the viaduct at <paramref name="z"/>, its road <paramref name="deep"/> metres down.</summary>
        RoadPlan Tunnel(float z, float deep = 14f) => RoadNetworkEditor.Plan(Em, Bezier3.Line(new float3(-300, 0, z), new float3(300, 0, z)), null,
            RoadVerticalMode.ConstantSlopeTunnel, TerraformContext.Game, shape: new RoadShape(BridgeStyle.Auto, -deep, -deep));

        [Test]
        public void EveryPierOfAViaductIsListedOnce()
        {
            Assert.That(Foundations(), Is.Empty);
            Viaduct();
            List<UndergroundVolume> f = Foundations();
            Assert.That(f.Count, Is.GreaterThanOrEqualTo(8), "piers at most 50 m apart over 400 m");
            for (int i = 0; i < f.Count; i++)
            {
                Assert.That(f[i].Owner, Is.EqualTo(f[0].Owner), "all the same bridge's");
                Assert.That(f[i].Top, Is.EqualTo(30f).Within(0.1f));
                Assert.That(f[i].Bottom, Is.LessThan(30f - 20f), "20 m tall: on piles, its ends in the air too");
                if (i > 0) Assert.That(MiddleZ(f[i]) - MiddleZ(f[i - 1]), Is.InRange(8f, 51f));
            }

            // Another one: the list follows the roads.
            Viaduct(100f);
            Assert.That(Foundations().Count, Is.EqualTo(f.Count * 2));
        }

        [Test]
        public void ATunnelThroughAPiersFoundationIsRefusedOneBetweenTwoOrBelowPasses()
        {
            Viaduct();
            List<UndergroundVolume> f = Foundations();
            int middle = f.Count / 2;
            float at = MiddleZ(f[middle]), between = (at + MiddleZ(f[middle + 1])) * 0.5f;

            RoadPlan through = Tunnel(at);
            Assert.That(through.Valid, Is.False);
            Assert.That(through.Issue, Is.EqualTo(RoadPlan.Problem.Tunnel), "its foundation, not the pier above ground");
            Assert.That(through.Tunnel.Problem, Is.EqualTo(Refusal));

            RoadPlan clear = Tunnel(between);
            Assert.That(clear.Valid, Is.True, clear.Issue + " " + clear.Tunnel.Problem);
            RoadPlan below = Tunnel(at, 36f);
            Assert.That(below.Valid, Is.True, below.Issue + " " + below.Tunnel.Problem);

            // The same on the spatial index, which looks only at what is near (#566).
            RoadPlan indexed = RoadNetworkEditor.WithSpatialIndex(Em, () => Tunnel(at));
            Assert.That(indexed.Tunnel.Problem, Is.EqualTo(Refusal));
            RoadPlan indexedBetween = RoadNetworkEditor.WithSpatialIndex(Em, () => Tunnel(between));
            Assert.That(indexedBetween.Valid, Is.True, indexedBetween.Issue + " " + indexedBetween.Tunnel.Problem);
        }

        [Test]
        public void GodModeTheScenarioEditorAndARealMapsImportMayPierceIt()
        {
            Viaduct();
            List<UndergroundVolume> f = Foundations();
            float at = MiddleZ(f[f.Count / 2]);
            Assert.That(Tunnel(at).Valid, Is.False);

            GameSetup.Current = new GameSetup { Cheats = Cheats.GodModeGovernment };
            RoadPlan god = Tunnel(at);
            Assert.That(god.Valid, Is.True, god.Issue + " " + god.Tunnel.Problem);
            using (PlacedUnderground.Shown()) Assert.That(Foundations().Count, Is.EqualTo(f.Count), "the underground view shows them all the same");

            GameSetup.Current = new GameSetup();
            GameSession.IsScenarioEditor = true;
            RoadPlan editor = Tunnel(at);
            Assert.That(editor.Valid, Is.True, editor.Issue + " " + editor.Tunnel.Problem);

            GameSession.IsScenarioEditor = false;
            using (PlacedUnderground.AsMapped())
            {
                RoadPlan mapped = Tunnel(at);
                Assert.That(mapped.Valid, Is.True, mapped.Issue + " " + mapped.Tunnel.Problem);
            }
        }

        [Test]
        public void ABridgeIsNotRefusedOverATunnelThatIsThere()
        {
            Viaduct();
            List<UndergroundVolume> f = Foundations();
            float at = MiddleZ(f[f.Count / 2]);
            Bezier3 tunnel = Bezier3.Line(new float3(500, 0, at), new float3(900, 0, at));
            Assert.That(RoadNetworkEditor.BuildRoad(Em, tunnel, null, RoadVerticalMode.ConstantSlopeTunnel, TerraformContext.ScenarioEditor, out _, out _,
                shape: new RoadShape(BridgeStyle.Auto, -14f, -14f)), Is.GreaterThan(0));

            // The same viaduct over it: a pier of it stands on the tunnel, and the rule asks it nothing.
            RoadPlan over = RoadNetworkEditor.Plan(Em, Bezier3.Line(new float3(700, 0, -200), new float3(700, 0, 200)), null,
                RoadVerticalMode.ConstantSlopeElevated, TerraformContext.Game, shape: new RoadShape(BridgeStyle.Auto, 20f, 20f));
            Assert.That(over.Valid, Is.True, over.Issue.ToString());
        }

        [Test]
        public void WhatEndsAtTheBridgeIsNotRefusedByItsLastFoundation()
        {
            Viaduct();
            List<UndergroundVolume> f = Foundations();
            var end = new float3(0f, 50f, 200f);
            Entity node = RoadNetworkEditor.FindNode(Em, end, 1f);
            Assert.That(node, Is.Not.EqualTo(Entity.Null));

            // A road that joins its end digs its portal there.
            List<UndergroundVolume> left = UndergroundIndex.Collect(Em);
            BuiltBridgeFoundations.LeaveOut(Em, left, node, end, Entity.Null, default, railway: false);
            List<UndergroundVolume> kept = left.FindAll(v => BridgeUnderground.IsBuilt(v.Owner));
            Assert.That(kept.Count, Is.EqualTo(f.Count - 1), "all but the last");
            Assert.That(kept.Exists(v => MiddleZ(v) > 190f), Is.False);

            // A street's line may end there too; one across a pier may not run through it.
            foreach (LineType type in UtilityCatalog.Lines)
            {
                if (type.Overhead) continue;
                Assert.That(UndergroundIndex.CheckBuriedLine(Em, type, new float3(0, 30, 200), new float3(80, 30, 200)), Is.Null, type.Id);
                float at = MiddleZ(f[f.Count / 2]);
                Assert.That(UndergroundIndex.CheckBuriedLine(Em, type, new float3(-80, 30, at), new float3(80, 30, at)), Is.EqualTo(Refusal), type.Id);
            }
        }

        [Test]
        public void ARailwayThroughAStationUnderAPierIsTheStationsOwn()
        {
            Viaduct();
            List<UndergroundVolume> f = Foundations();
            float at = MiddleZ(f[f.Count / 2]);
            List<UndergroundVolume> below = UndergroundIndex.Collect(Em);
            below.Add(UndergroundStations.Volume(5, 0f, at, new NVector2(1f, 0f), 200f, 14f, 15f, 30f));
            var road = new List<UndergroundVolume>(below);
            BuiltBridgeFoundations.LeaveOut(Em, below, Entity.Null, default, Entity.Null, default, railway: true);
            Assert.That(below.FindAll(v => BridgeUnderground.IsBuilt(v.Owner)).Count, Is.EqualTo(f.Count - 1));
            Assert.That(below.Exists(v => v.Kind == UndergroundKind.Station), Is.True);
            BuiltBridgeFoundations.LeaveOut(Em, road, Entity.Null, default, Entity.Null, default, railway: false);
            Assert.That(road.FindAll(v => BridgeUnderground.IsBuilt(v.Owner)).Count, Is.EqualTo(f.Count));
        }

        [Test]
        public void ARailwayBesideARoadStandsOnTheSameWiderFoundations()
        {
            Viaduct();
            List<UndergroundVolume> alone = Foundations();
            Entity road;
            using (EntityQuery q = Em.CreateEntityQuery(typeof(RoadSegment))) road = q.GetSingletonEntity();
            CrossSection rail = RoadPresets.Get(RailPresets.DefaultId(RailKind.Commuter, 2, Electrification.Overhead, RailRules.Current));
            RoadNetworkEditor.ShareOutcome outcome = RoadNetworkEditor.AddToStructure(Em, road, rail, StructureLevel.Beside, false, TerraformContext.ScenarioEditor);
            Assume.That(outcome.Problem, Is.EqualTo(ShareProblem.None));

            List<UndergroundVolume> shared = Foundations();
            Assert.That(shared.Count, Is.EqualTo(alone.Count), "the railway's deck has none of its own");
            float deck = Em.GetComponentData<RoadSegment>(outcome.Deck).Curve.Position(0.5f).x;
            float across = (shared[2].A.X + shared[2].B.X) * 0.5f;
            Assert.That(shared[2].HalfWidth, Is.GreaterThan(alone[2].HalfWidth));
            Assert.That(across * deck, Is.GreaterThan(0f), "moved towards the railway, to the middle of both");
        }
    }
}
