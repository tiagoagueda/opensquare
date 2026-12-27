using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core;
using OpenSquare.Core.Geology;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Underground;
using OpenSquare.Core.Utilities;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Transport;
using OpenSquare.Simulation.Underground;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Built bridges' foundations go as deep as the soil under them asks, and monorails' piers and a swing bridge's pivot
    /// pier have theirs too (issue #1716, <see cref="BuiltBridgeFoundations"/>, <see cref="MonorailFoundations"/>). Flat
    /// ground at 30 m of one kind; the bridge or line along z, tunnels along x.
    /// </summary>
    public class BridgeSoilUndergroundTests
    {
        const string BridgeRefusal = "Runs into the foundations of a bridge.", MonorailRefusal = "Runs into the foundations of a monorail.";

        World m_World;
        EntityManager Em => m_World.EntityManager;
        GameSetup m_OldSetup;

        [SetUp]
        public void SetUp()
        {
            m_World = new World("Bridge Soil Underground Test World");
            m_OldSetup = GameSetup.Current;
            GameSetup.Current = new GameSetup();
            GameSession.IsScenarioEditor = false;
            MapSession.Open(new TerrainMap(MapDefinition.Create(2048f, 2048f, 8f), new FlatHeightSource(30f)), "Flat");
            Soil(GeologyUnit.ClayVale);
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

        static void Soil(GeologyUnit unit) =>
            MapGeology.Current = new GeologyModel(1, 0f, (x, z) => unit, (x, z) => 30f) { StrataScaleAt = (x, z) => 1f };

        void Bridge(BridgeStyle style = BridgeStyle.Auto) =>
            Assert.That(RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(0, 0, -200), new float3(0, 0, 200)), null,
                RoadVerticalMode.ConstantSlopeElevated, TerraformContext.ScenarioEditor, out _, out _, shape: new RoadShape(style, 20f, 20f)), Is.EqualTo(1));

        void Line(string type)
        {
            Entity line = MonorailEditor.AddLine(Em, type, new[] { new float3(0, 0, -300), new float3(0, 0, 300) }, new[] { true, true }, 0, editor: true, out string reason, out _);
            Assert.That(reason, Is.Null);
            Assert.That(line, Is.Not.EqualTo(Entity.Null));
        }

        List<UndergroundVolume> Foundations() => UndergroundIndex.Collect(Em).FindAll(v => BridgeUnderground.IsBuilt(v.Owner));

        static float MiddleX(UndergroundVolume v) => (v.A.X + v.B.X) * 0.5f;
        static float MiddleZ(UndergroundVolume v) => (v.A.Z + v.B.Z) * 0.5f;

        /// <summary>The foundation nearest <paramref name="z"/>.</summary>
        static UndergroundVolume Nearest(List<UndergroundVolume> f, float z)
        {
            UndergroundVolume best = f[0];
            foreach (UndergroundVolume v in f) if (math.abs(MiddleZ(v) - z) < math.abs(MiddleZ(best) - z)) best = v;
            return best;
        }

        RoadPlan Tunnel(float z, float deep = 14f) => RoadNetworkEditor.Plan(Em, Bezier3.Line(new float3(-300, 0, z), new float3(300, 0, z)), null,
            RoadVerticalMode.ConstantSlopeTunnel, TerraformContext.Game, shape: new RoadShape(BridgeStyle.Auto, -deep, -deep));

        static void Passes(RoadPlan plan) => Assert.That(plan.Valid, Is.True, plan.Issue + " " + plan.Tunnel.Problem);

        [Test]
        public void ATunnelPassesUnderAViaductOnRockWhereOneInClayStopsIt()
        {
            Bridge();
            float at = MiddleZ(Nearest(Foundations(), 0f));
            Assert.That(Tunnel(at).Tunnel.Problem, Is.EqualTo(BridgeRefusal), "piles in clay");

            // The list follows the geology.
            Soil(GeologyUnit.Granite);
            Assert.That(Nearest(Foundations(), at).Bottom, Is.GreaterThan(20f), "footings on rock");
            Passes(Tunnel(at));
        }

        [Test]
        public void ATunnelIsRefusedInAMonorailsPierAndPassesBetweenTwo()
        {
            Assert.That(Foundations(), Is.Empty);
            Line(MonorailCatalog.Straddle);
            List<UndergroundVolume> f = Foundations();
            Assert.That(f.TrueForAll(v => BridgeUnderground.IsMonorail(v.Owner) && v.Owner.Id == f[0].Owner.Id), Is.True);
            Assert.That(f.Count, Is.GreaterThanOrEqualTo(20), "piers at most 30 m apart over 600 m");
            float at = MiddleZ(Nearest(f, 0f)), next = float.MaxValue;
            foreach (UndergroundVolume v in f) if (MiddleZ(v) > at + 1f) next = math.min(next, MiddleZ(v));

            RoadPlan through = Tunnel(at);
            Assert.That(through.Valid, Is.False);
            Assert.That(through.Tunnel.Problem, Is.EqualTo(MonorailRefusal));
            Passes(Tunnel((at + next) * 0.5f));

            GameSetup.Current = new GameSetup { Cheats = Cheats.GodModeGovernment };
            Passes(Tunnel(at));
            GameSetup.Current = new GameSetup();
            GameSession.IsScenarioEditor = true;
            Passes(Tunnel(at));
            GameSession.IsScenarioEditor = false;
            using (PlacedUnderground.AsMapped()) Passes(Tunnel(at));
        }

        [Test]
        public void ASuspendedMonorailsPortalHasAFoundationUnderEachLeg()
        {
            Line(MonorailCatalog.Suspended);
            List<UndergroundVolume> f = Foundations();
            float at = MiddleZ(Nearest(f, 0f));
            List<UndergroundVolume> legs = f.FindAll(v => math.abs(MiddleZ(v) - at) < 0.1f);
            Assert.That(legs.Count, Is.EqualTo(2));
            Assert.That(MiddleX(legs[0]) + MiddleX(legs[1]), Is.EqualTo(0f).Within(0.01f), "either side of the beams");
            Assert.That(math.abs(MiddleX(legs[0])), Is.GreaterThan(1.5f));
            Assert.That(Tunnel(at).Tunnel.Problem, Is.EqualTo(MonorailRefusal));
        }

        [Test]
        public void ATunnelIsRefusedInASwingBridgesPivotPierAndPassesBesideIt()
        {
            Bridge(BridgeStyle.Swing);
            float middle = float.NaN;
            using (EntityQuery q = Em.CreateEntityQuery(typeof(RoadSegment)))
            {
                Entity road = q.GetSingletonEntity();
                foreach (RoadBridgeSpan span in Em.GetBuffer<RoadBridgeSpan>(road))
                {
                    if (span.Type == BridgeType.Swing) middle = Em.GetComponentData<RoadSegment>(road).Curve.Position((span.T0 + span.T1) * 0.5f).z;
                }
            }

            Assert.That(middle, Is.Not.NaN, "one span swings");
            List<UndergroundVolume> f = Foundations();
            float at = MiddleZ(Nearest(f, middle));
            Assert.That(at, Is.EqualTo(middle).Within(0.5f), "a foundation under the middle of the swing span");
            Assert.That(Tunnel(at).Tunnel.Problem, Is.EqualTo(BridgeRefusal));

            float next = float.MaxValue;
            foreach (UndergroundVolume v in f) if (MiddleZ(v) > at + 1f) next = math.min(next, MiddleZ(v));
            Passes(Tunnel((at + next) * 0.5f));
        }

        [Test]
        public void ATunnelThatIsThereStaysAndAMonorailIsBuiltOverIt()
        {
            Assert.That(RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(-300, 0, 0), new float3(300, 0, 0)), null, RoadVerticalMode.ConstantSlopeTunnel,
                TerraformContext.ScenarioEditor, out _, out _, shape: new RoadShape(BridgeStyle.Auto, -14f, -14f)), Is.GreaterThan(0));
            int Roads()
            {
                using EntityQuery q = Em.CreateEntityQuery(typeof(RoadSegment));
                return q.CalculateEntityCount();
            }

            int before = Roads();
            Line(MonorailCatalog.Straddle);
            Assert.That(Foundations(), Is.Not.Empty);
            Assert.That(Roads(), Is.EqualTo(before));
        }
    }
}
