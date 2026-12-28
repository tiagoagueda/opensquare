using System;
using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Underground;
using OpenSquare.Scripting;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Underground;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The mouths of tunnels on a real (in-memory) map (#1763): every kind of line goes level into a steep hillside without a cutting and down a
    /// ramp in open ground with one, the player turns it either way, and a built mouth is changed as works, saved and left alone in older saves.
    /// </summary>
    public class TunnelMouthsEcsTests
    {
        /// <summary>Level ground at 20 m west of x = 0, and east of it ground given by the metres past there.</summary>
        sealed class Hill : IHeightSource
        {
            readonly Func<float, float> m_Rise;
            public Hill(Func<float, float> rise) => m_Rise = rise;

            public void FillTile(in MapDefinition map, TileKey key, float[] heights)
            {
                int step = 1 << key.Level;
                for (int j = 0; j < HeightTile.Size; j++)
                for (int i = 0; i < HeightTile.Size; i++)
                {
                    int gi = math.min(((key.X << HeightTile.Shift) + i) * step, map.SamplesX - 1);
                    heights[(j << HeightTile.Shift) + i] = 20f + m_Rise(map.Min.x + gi * map.CellSize);
                }
            }

            public void Dispose()
            {
            }
        }

        const float West = -150f, East = 300f;
        static readonly long Start = GameCalendar.ToMilliseconds(2027, 3, 10, 0);

        World m_World;
        GameSetup m_Setup;
        EntityManager Em => m_World.EntityManager;
        static TerrainMap Map => MapSession.Current;

        [SetUp]
        public void SetUp()
        {
            m_Setup = GameSetup.Current;
            GameSetup.Current = new GameSetup();
            m_World = new World("Tunnel Mouths Test World");
            TunnelOperationsSession.Reset();
        }

        [TearDown]
        public void TearDown()
        {
            MapSession.Close();
            GameSetup.Current = m_Setup;
            GroundModel.Current = null;
            m_World.Dispose();
        }

        static void Open(Func<float, float> rise, float size = 1024f) => MapSession.Open(new TerrainMap(MapDefinition.Create(size, size, 2f), new Hill(rise)), "Mouths");

        /// <summary>One in one, 60 m high.</summary>
        static void OpenHillside() => Open(x => math.clamp(x, 0f, 60f));

        static string Rail(RailKind kind, Electrification wires) => RailPresets.DefaultId(kind, 2, wires, RailRules.Current);

        static readonly string[] Lines = { "street", "motorway", "double-track railway", "tram track", "footpath", "cycle track", "maglev", "vacuum tube" };

        /// <summary>The road or track each of them is, looked up when a test runs.</summary>
        static string Preset(string line) => line switch
        {
            "street" => RoadPresets.LocalStreet,
            "motorway" => RoadPresets.Motorway,
            "double-track railway" => Rail(RailKind.Heavy, Electrification.Overhead),
            "tram track" => RoadPresets.TramTrack,
            "footpath" => RoadPresets.Footpath,
            "cycle track" => RoadPresets.CycleTrack,
            "maglev" => Rail(RailKind.Maglev, Electrification.None),
            _ => Rail(RailKind.VacuumTube, Electrification.None),
        };

        /// <summary>A line on the level from the foot of the hill into it, ending under it.</summary>
        static RoadShape Level(MouthApproach asked) => new RoadShape(default, 0f, -(Map.HeightAt(new float2(East, 0f)) - 20f)) { Tunnel = new TunnelWish { ApproachStart = asked } };

        static readonly Bezier3 IntoTheHill = Bezier3.Line(new float3(West, 0, 0), new float3(East, 0, 0));

        /// <summary>Metres of cutting from the hill's foot to the mouth: where the planned tunnel begins.</summary>
        float Mouth(CrossSection section, MouthApproach asked, out RoadPlan plan)
        {
            plan = RoadNetworkEditor.Plan(Em, IntoTheHill, section, RoadVerticalMode.ConstantSlopeTunnel, TerraformContext.ScenarioEditor, shape: Level(asked));
            Assert.That(plan.Issue, Is.EqualTo(RoadPlan.Problem.None), plan.Tunnel.Problem);
            Assert.That(plan.TunnelStretches.Count, Is.EqualTo(1));
            return math.lerp(West, East, plan.TunnelStretches[0].From);
        }

        [TestCaseSource(nameof(Lines))]
        public void ALevelLineEntersASteepHillsideWithoutACutting(string line)
        {
            OpenHillside();
            CrossSection section = RoadPresets.Get(Preset(line));
            float from = UndergroundTunnels.TunnelFrom(section, TunnelForm.Auto, UndergroundTunnels.OverheadOf(section, default));
            float auto = Mouth(section, MouthApproach.Auto, out RoadPlan plan), cutting = Mouth(section, MouthApproach.Cutting, out RoadPlan cut);
            Assert.That(plan.TunnelStretches[0].Run.ApproachStart, Is.EqualTo(MouthApproach.Straight));
            Assert.That(auto, Is.EqualTo(1f).Within(1.2f), "at the hill's foot, a metre under the ground");
            Assert.That(cut.TunnelStretches[0].Run.ApproachStart, Is.EqualTo(MouthApproach.Cutting));
            Assert.That(cutting, Is.EqualTo(from).Within(1f), "as long as the mouth is deep, on a slope of one in one");
            Assert.That(plan.Earthworks.Volume, Is.LessThan(cut.Earthworks.Volume));
        }

        [TestCaseSource(nameof(Lines))]
        public void ALineDownIntoOpenGroundHasACutting(string line)
        {
            Open(_ => 0f, 2048f);
            CrossSection section = RoadPresets.Get(Preset(line));
            const float Half = 900f, Down = 22f;
            float from = UndergroundTunnels.TunnelFrom(section, TunnelForm.Auto, UndergroundTunnels.OverheadOf(section, default));
            Bezier3 ramp = Bezier3.Line(new float3(-Half, 0, 0), new float3(Half, 0, 0));
            RoadPlan Plan(MouthApproach asked) => RoadNetworkEditor.Plan(Em, ramp, section, RoadVerticalMode.ConstantSlopeTunnel, TerraformContext.ScenarioEditor,
                shape: new RoadShape(default, 0f, -Down) { Tunnel = new TunnelWish { ApproachStart = asked } });
            RoadPlan plan = Plan(MouthApproach.Auto);
            Assert.That(plan.Issue, Is.EqualTo(RoadPlan.Problem.None), plan.Tunnel.Problem);
            Assert.That(plan.TunnelStretches[0].Run.ApproachStart, Is.EqualTo(MouthApproach.Cutting));
            Assert.That(plan.TunnelStretches[0].From * 2f * Half * Down / (2f * Half), Is.EqualTo(from).Within(0.2f), "the mouth is where the bore has its cover");

            RoadPlan straight = Plan(MouthApproach.Straight);
            Assert.That(straight.Issue, Is.EqualTo(RoadPlan.Problem.Tunnel));
            Assert.That(straight.Tunnel.Problem, Is.EqualTo(TunnelMouthPlacing.TooFlat));
        }

        [Test]
        public void ALowCliffIsEnteredAtItsFace([Values(12f, 30f)] float height)
        {
            Open(x => x > 0f ? height : 0f);
            float mouth = Mouth(RoadPresets.Get(Rail(RailKind.Heavy, Electrification.Overhead)), MouthApproach.Auto, out RoadPlan plan);
            Assert.That(plan.TunnelStretches[0].Run.ApproachStart, Is.EqualTo(MouthApproach.Straight));
            Assert.That(mouth, Is.EqualTo(1f).Within(1.5f));
        }

        // ---- a built mouth ------------------------------------------------------

        void Clock()
        {
            Entity clock = Em.CreateEntity(typeof(SimClock));
            Em.SetComponentData(clock, SimClock.Create(7, Start));
        }

        void Build(string preset, MouthApproach asked)
        {
            int built = RoadNetworkEditor.BuildRoad(Em, IntoTheHill, RoadPresets.Get(preset), RoadVerticalMode.ConstantSlopeTunnel, TerraformContext.ScenarioEditor, out _, out _, shape: Level(asked));
            Assert.That(built, Is.GreaterThan(1), RoadNetworkEditor.LastRefusal.ToString());
        }

        /// <summary>The segment whose start is the tunnel's mouth.</summary>
        Entity AtMouth(out float x)
        {
            using EntityQuery q = Em.CreateEntityQuery(typeof(RoadTunnel), typeof(RoadSegment));
            using NativeArray<Entity> all = q.ToEntityArray(Allocator.Temp);
            Entity best = Entity.Null;
            x = float.PositiveInfinity;
            foreach (Entity e in all)
            {
                float at = Em.GetComponentData<RoadSegment>(e).Curve.A.x;
                if (at < x) (best, x) = (e, at);
            }

            Assert.That(best, Is.Not.EqualTo(Entity.Null));
            return best;
        }

        long Upkeep()
        {
            long sum = 0;
            using EntityQuery q = Em.CreateEntityQuery(typeof(RoadTunnel));
            using NativeArray<RoadTunnel> all = q.ToComponentDataArray<RoadTunnel>(Allocator.Temp);
            foreach (RoadTunnel t in all) sum += t.UpkeepPerYearCents;
            return sum;
        }

        [Test]
        public void TheHillsideIsLeftStandingOverAStraightMouth()
        {
            OpenHillside();
            Build(Rail(RailKind.Heavy, Electrification.Overhead), MouthApproach.Auto);
            Entity e = AtMouth(out float x);
            Assert.That(x, Is.EqualTo(1f).Within(1.2f));
            Assert.That(TunnelRunning.Of(Em, e).ApproachStart, Is.EqualTo(MouthApproach.Straight));
            Assert.That(Map.HeightAt(new float2(5f, 0f)), Is.EqualTo(25f).Within(0.6f), "nothing is cut");
            Assert.That(UndergroundTunnels.PortalAtEnd(Em, e, false), Is.True);
        }

        [TestCaseSource(nameof(Lines))]
        public void ABuiltMouthIsTurnedBothWays(string line)
        {
            OpenHillside();
            Build(Preset(line), MouthApproach.Cutting);
            var rules = new TunnelRules();
            Entity e = AtMouth(out float cutting);
            Assert.That(TunnelRunning.Of(Em, e).HasMouths, Is.False, "nothing is kept of a mouth in a cutting");
            Assert.That(Map.HeightAt(new float2(2.5f, 0f)), Is.EqualTo(20f).Within(0.6f), "cut open");
            long upkeep = Upkeep();

            Assert.That(RoadNetworkEditor.PlanMouthChange(Em, e, false, MouthApproach.Cutting, rules).Problem, Is.Not.Null, "like that already");
            TunnelMouthChange auto = RoadNetworkEditor.PlanMouthChange(Em, e, false, MouthApproach.Auto, rules);
            Assert.That(auto.Problem, Is.Null);
            Assert.That(auto.To, Is.EqualTo(MouthApproach.Straight), "what the game picks there");
            TunnelMouthChange change = RoadNetworkEditor.PlanMouthChange(Em, e, false, MouthApproach.Straight, rules);
            Assert.That(change.Problem, Is.Null);
            Assert.That(change.Cents, Is.GreaterThan(0));
            Assert.That(change.Days, Is.GreaterThan(0));
            RoadNetworkEditor.ChangeMouth(Em, change, rules);

            Entity outer = AtMouth(out float straight);
            Assert.That(cutting - straight, Is.EqualTo(change.Metres).Within(0.1f));
            if (change.Metres > 0f)
            {
                Assert.That(straight, Is.LessThan(3.5f));
                Assert.That(Map.HeightAt(new float2(cutting * 0.6f + 1f, 0f)), Is.GreaterThan(20f + cutting * 0.6f - 0.8f), "the earth is put back");
                Assert.That(Upkeep(), Is.GreaterThan(upkeep));
            }

            Assert.That(TunnelRunning.Of(Em, outer).ApproachStart, Is.EqualTo(MouthApproach.Straight));
            Assert.That(Em.GetComponentData<RoadTunnel>(outer).PortalStart, Is.Not.EqualTo(TunnelPortalKind.Auto));

            TunnelMouthChange back = RoadNetworkEditor.PlanMouthChange(Em, outer, false, MouthApproach.Cutting, rules);
            Assert.That(back.Problem, Is.Null);
            RoadNetworkEditor.ChangeMouth(Em, back, rules);
            e = AtMouth(out float again);
            Assert.That(again, Is.EqualTo(cutting).Within(1.5f));
            Assert.That(TunnelRunning.Of(Em, e).HasMouths, Is.False);
            Assert.That(Map.HeightAt(new float2(2.5f, 0f)), Is.EqualTo(20f).Within(0.8f), "cut open again");
        }

        [Test]
        public void TheWorksTakeTheirDaysAtTheGamesPace()
        {
            OpenHillside();
            Clock();
            Build(Rail(RailKind.Heavy, Electrification.Overhead), MouthApproach.Cutting);
            var rules = new TunnelRules();
            Entity e = AtMouth(out float cutting);
            GameSetup.Current.ConstructionSpeed = ConstructionSpeed.Realistic;
            int realistic = RoadNetworkEditor.PlanMouthChange(Em, e, false, MouthApproach.Straight, rules).Days;
            GameSetup.Current = new GameSetup();
            TunnelMouthChange change = RoadNetworkEditor.PlanMouthChange(Em, e, false, MouthApproach.Straight, rules);
            Assert.That(change.Days, Is.LessThanOrEqualTo(realistic));
            TunnelOperationsSystem.ChangeApproach(Em, change, rules);
            Assert.That(AtMouth(out float during), Is.EqualTo(e));
            Assert.That(during, Is.EqualTo(cutting), "traffic runs on over the old way");
            Assert.That(RoadNetworkEditor.PlanMouthChange(Em, e, false, MouthApproach.Straight, rules).Problem, Is.Not.Null, "it is being changed");

            TunnelOperationsSystem.Step(Em, Start + (change.Days - 1) * GameCalendar.MsPerDay, 1u, rules, null);
            AtMouth(out during);
            Assert.That(during, Is.EqualTo(cutting));
            TunnelOperationsSystem.Step(Em, Start + change.Days * GameCalendar.MsPerDay, 1u, rules, null);
            Entity outer = AtMouth(out float after);
            Assert.That(after, Is.LessThan(cutting - 3f));
            Assert.That(TunnelRunning.Of(Em, outer).ApproachStartUntilMs, Is.Zero);
        }

        [Test]
        public void WorksThatCannotBeDoneAnyMoreArePaidBack()
        {
            OpenHillside();
            Clock();
            Build(RoadPresets.LocalStreet, MouthApproach.Cutting);
            Entity e = AtMouth(out float cutting);
            double spent = GameSession.RoadSpent;
            var command = new SetTunnelMouthCommand(Em.GetComponentData<RoadSegment>(e).Curve.A, MouthApproach.Straight);
            command.Apply(Em, 0);
            Assert.That(command.Refusal, Is.Null);
            Assert.That(GameSession.RoadSpent, Is.GreaterThan(spent), "paid at once");
            TunnelRunning running = TunnelRunning.Of(Em, e);
            Assert.That(running.ApproachStartPaidCents / 100.0, Is.EqualTo(GameSession.RoadSpent - spent).Within(0.01));

            // The rules ask for a steeper hillside by the time the works end.
            var steeper = new TunnelRules();
            steeper.Mouths.Set("straight_from", 5.0);
            steeper.Mouths.Set("straight_least", 5.0);
            TunnelOperationsSystem.Step(Em, running.ApproachStartUntilMs, 1u, steeper, null);
            Assert.That(AtMouth(out float after), Is.EqualTo(e));
            Assert.That(after, Is.EqualTo(cutting), "as it was");
            Assert.That(TunnelRunning.Of(Em, e).HasMouths, Is.False);
            Assert.That(GameSession.RoadSpent, Is.EqualTo(spent).Within(0.01), "and paid back");
        }

        [Test]
        public void MouthsAreSavedAndOlderSavesKeepTheirs()
        {
            OpenHillside();
            var sections = new Core.Saving.SaveSection[] { new RoadSaveSection(), new TunnelSaveSection(), new TunnelRunningSaveSection(), new TunnelBoresSaveSection(), new TunnelMouthsSaveSection() };
            Build(RoadPresets.LocalStreet, MouthApproach.Cutting);
            AtMouth(out float cutting);
            List<Core.Saving.SaveChunk> old = Core.Saving.WorldSaver.Capture(Em, sections, new List<string>());
            Assert.That(old.Exists(c => c.Id == "core.tunnel-mouths"), Is.False, "a city without a straight mouth saves as before");
            Load(old, cutting, MouthApproach.Auto);

            var rules = new TunnelRules();
            RoadNetworkEditor.ChangeMouth(Em, RoadNetworkEditor.PlanMouthChange(Em, AtMouth(out _), false, MouthApproach.Straight, rules), rules);
            AtMouth(out float straight);
            List<Core.Saving.SaveChunk> saved = Core.Saving.WorldSaver.Capture(Em, sections, new List<string>());
            Assert.That(saved.Exists(c => c.Id == "core.tunnel-mouths"), Is.True);
            Load(saved, straight, MouthApproach.Straight);

            void Load(List<Core.Saving.SaveChunk> chunks, float at, MouthApproach approach)
            {
                World mine = m_World;
                using var other = new World("Tunnel Mouths Load World");
                Core.Saving.WorldSaver.Restore(other.EntityManager, chunks, sections, new List<string>());
                m_World = other;
                try
                {
                    Entity e = AtMouth(out float x);
                    Assert.That(x, Is.EqualTo(at).Within(0.01f), "where it was built");
                    Assert.That(TunnelRunning.Of(Em, e).ApproachStart, Is.EqualTo(approach));
                }
                finally
                {
                    m_World = mine;
                }
            }
        }

        [Test]
        public void ARulesetMovesTheNumbers()
        {
            SimClock clock = SimClock.Create(7, Start);
            using Ruleset mine = Ruleset.FromSource("a.mod", "return { id = 'x', tunnels = { mouths = { straight_from = 0.7, built_out = 25 } } }", "r.lua", clock);
            Assert.That(mine.Tunnels.Mouths.StraightFrom, Is.EqualTo(0.7f));
            Assert.That(mine.Tunnels.Mouths.BuiltOut(DigMethod.TunnelBoring), Is.EqualTo(25f));
            Assert.That(mine.Tunnels.Mouths.Cover, Is.EqualTo(new TunnelMouthRules().Cover), "left out: the game's own");
            Assert.Throws<ScriptException>(() => Ruleset.FromSource("a.mod", "return { id = 'x', tunnels = { mouths = { strait_from = 1 } } }", "r.lua", clock));
        }

        [Test]
        public void TheCommandRefusesWhatTheGroundCannotGive()
        {
            Open(x => math.clamp(x * 0.15f, 0f, 60f));
            Build(RoadPresets.LocalStreet, MouthApproach.Auto);
            Entity e = AtMouth(out _);
            Assert.That(TunnelRunning.Of(Em, e).HasMouths, Is.False, "a gentle rise gets its cutting");
            var command = new SetTunnelMouthCommand(Em.GetComponentData<RoadSegment>(e).Curve.A, MouthApproach.Straight);
            command.Apply(Em, 0);
            Assert.That(command.Applied, Is.False);
            Assert.That(command.Refusal, Is.EqualTo(TunnelMouthPlacing.TooFlat));
        }
    }
}
