using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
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
    /// The overhead line of a railway tunnel in a city (#1757): the bores dug for its design, the speed inside,
    /// fitting another design at a price, a tunnel from before the choice, the save and the ruleset.
    /// </summary>
    public class TunnelOverheadEcsTests
    {
        const float Length = 1400f;

        sealed class Flat : IHeightSource
        {
            public void FillTile(in MapDefinition map, TileKey key, float[] heights)
            {
                for (int i = 0; i < heights.Length; i++) heights[i] = 40f;
            }

            public void Dispose()
            {
            }
        }

        World m_World;
        GameSetup m_Setup;
        EntityManager Em => m_World.EntityManager;
        static readonly long Start = GameCalendar.ToMilliseconds(2027, 3, 10, 0);

        [SetUp]
        public void SetUp()
        {
            m_World = new World("Tunnel Overhead Test World");
            m_Setup = GameSetup.Current;
            GameSetup.Current = new GameSetup();
            TunnelOperationsSession.Reset();
        }

        [TearDown]
        public void TearDown()
        {
            MapSession.Close();
            TunnelOperationsSession.Reset();
            GameSetup.Current = m_Setup;
            m_World.Dispose();
        }

        /// <summary>The next tunnel starts in an empty world.</summary>
        void Again()
        {
            MapSession.Close();
            m_World.Dispose();
            m_World = new World("Tunnel Overhead Test World");
        }

        /// <summary>A finished twin-track tunnel of a railway with overhead wires, on a flat map with a clock.</summary>
        Entity Tunnel(RailKind kind, TunnelOverhead fitted, TunnelOverhead dugFor, Electrification wires = Electrification.Overhead, float z = 0f)
        {
            OpenFlat();
            var before = new HashSet<Entity>(Segments());
            CrossSection rail = RoadPresets.Get(RailPresets.DefaultId(kind, 2, wires, RailRules.Current));
            RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(-Length * 0.5f, 40, z), new float3(Length * 0.5f, 40, z)), rail,
                RoadVerticalMode.FollowTerrain, TerraformContext.ScenarioEditor, out _, out _);
            List<Entity> made = Segments();
            made.RemoveAll(before.Contains);
            Assert.That(made.Count, Is.EqualTo(1));
            RoadSegment s = Em.GetComponentData<RoadSegment>(made[0]);
            s.Vertical = RoadVerticalMode.ConstantSlopeTunnel;
            Em.SetComponentData(made[0], s);
            Em.AddComponentData(made[0], new RoadTunnel
            {
                Method = DigMethod.CutAndCover, Layout = TunnelLayout.SingleBore, Stretch = true, Overhead = fitted, OverheadBore = dugFor,
            });
            return made[0];
        }

        /// <summary>A flat map 40 m up with a clock, opened once for a world.</summary>
        void OpenFlat()
        {
            if (MapSession.HasMap) return;
            MapSession.Open(new TerrainMap(MapDefinition.Create(4096f, 4096f, 8f), new Flat()), "Flat");
            Entity clock = Em.CreateEntity(typeof(SimClock));
            Em.SetComponentData(clock, SimClock.Create(7, Start));
        }

        List<Entity> Segments()
        {
            using EntityQuery q = Em.CreateEntityQuery(typeof(RoadSegment));
            using NativeArray<Entity> all = q.ToEntityArray(Allocator.Temp);
            return new List<Entity>(all.ToArray());
        }

        RoadTunnel How(Entity e) => Em.GetComponentData<RoadTunnel>(e);

        [Test]
        public void TheBoresAreAsTallAsTheDesignTheyWereDugFor()
        {
            Entity e = Tunnel(RailKind.Heavy, TunnelOverhead.Catenary, TunnelOverhead.Catenary);
            CrossSection rail = SegmentCrossSection.Read(Em, e);
            RoadTunnel how = How(e), bar = how, before = how;
            bar.Overhead = bar.OverheadBore = TunnelOverhead.ConductorRail;
            before.Overhead = before.OverheadBore = TunnelOverhead.Unchosen;
            TunnelSection tall = UndergroundTunnels.SectionOf(rail, how, Length), low = UndergroundTunnels.SectionOf(rail, bar, Length);
            Assert.That(tall.InnerHeight, Is.GreaterThan(low.InnerHeight + 0.4f), "0.7 m more above the rails at 25 kV");
            Assert.That(UndergroundTunnels.SectionOf(rail, before, Length), Is.EqualTo(low), "a conductor rail fits the bore tunnels were dug with");

            // Fitting a lower design later leaves the bores as they were dug.
            how.Overhead = TunnelOverhead.ConductorRail;
            Assert.That(UndergroundTunnels.SectionOf(rail, how, Length), Is.EqualTo(tall));
        }

        [Test]
        public void AFastLineRunsAtItsDesignsLimitInsideAndOnlyThere()
        {
            Entity e = Tunnel(RailKind.HighSpeed, TunnelOverhead.ConductorRail, TunnelOverhead.ConductorRail);
            CrossSection rail = SegmentCrossSection.Read(Em, e);
            Assert.That(rail.SpeedLimit * 3.6f, Is.GreaterThan(251f), "a high-speed line");
            Assert.That(UndergroundTunnels.OverheadLimitKmh(Em, e, rail), Is.EqualTo(250f));
            CrossSection inside = UndergroundTunnels.WithOverheadLimit(Em, e, rail);
            Assert.That(inside.SpeedLimit * 3.6f, Is.EqualTo(250f).Within(0.01f));
            for (int i = 0; i < inside.Lanes.Count; i++) Assert.That(inside.LaneSpeedLimit(i) * 3.6f, Is.LessThanOrEqualTo(250.01f), "lane " + i);
            Assert.That(SegmentCrossSection.Read(Em, e).SpeedLimit, Is.EqualTo(rail.SpeedLimit), "the line keeps its own limit");

            // Tunnel catenary does not hold them back; nor does a tunnel from before the choice.
            RoadTunnel how = How(e);
            how.Overhead = TunnelOverhead.Catenary;
            Em.SetComponentData(e, how);
            Assert.That(UndergroundTunnels.OverheadLimitKmh(Em, e, rail), Is.Zero);
            Assert.That(UndergroundTunnels.WithOverheadLimit(Em, e, rail), Is.SameAs(rail));
            how.Overhead = TunnelOverhead.Unchosen;
            Em.SetComponentData(e, how);
            Assert.That(UndergroundTunnels.OverheadLimitKmh(Em, e, rail), Is.Zero, "an older save's trains keep their speed");

            // Out of the tunnel nothing is limited.
            how.Overhead = TunnelOverhead.ConductorRail;
            Em.SetComponentData(e, how);
            Em.RemoveComponent<RoadTunnel>(e);
            Assert.That(UndergroundTunnels.WithOverheadLimit(Em, e, rail), Is.SameAs(rail));
        }

        [Test]
        public void ASlowerLineIsNotHeldBack()
        {
            Entity e = Tunnel(RailKind.Heavy, TunnelOverhead.ConductorRail, TunnelOverhead.ConductorRail);
            CrossSection rail = SegmentCrossSection.Read(Em, e);
            Assert.That(rail.SpeedLimit * 3.6f, Is.LessThanOrEqualTo(250f));
            Assert.That(UndergroundTunnels.OverheadLimitKmh(Em, e, rail), Is.Zero);
            Assert.That(UndergroundTunnels.WithOverheadLimit(Em, e, rail), Is.SameAs(rail));
        }

        [Test]
        public void AnotherDesignIsFittedAtAPriceAndTheTunnelClosedForTheWorks()
        {
            Entity e = Tunnel(RailKind.Heavy, TunnelOverhead.Catenary, TunnelOverhead.Catenary);
            var rules = new TunnelRules();
            TunnelOperationsSystem.Tunnel tunnel = TunnelOperationsSystem.TunnelOf(Em, e);
            Assert.That(TunnelOperationsSystem.HasOverhead(Em, tunnel), Is.True);
            Assert.That(TunnelOperationsSystem.OverheadOf(Em, tunnel, out TunnelOverhead fitted, out TunnelOverhead drawn, out TunnelOverhead bore, out OverheadLine line), Is.True);
            Assert.That((fitted, drawn, bore), Is.EqualTo((TunnelOverhead.Catenary, TunnelOverhead.Catenary, TunnelOverhead.Catenary)));
            Assert.That(line.Wired && !line.Street, Is.True);

            Assert.That(TunnelOperationsSystem.PriceOverhead(Em, tunnel, TunnelOverhead.Catenary, rules, out long none, out int noDays), Does.Contain("already"));
            Assert.That((none, noDays), Is.EqualTo((0L, 0)));
            Assert.That(TunnelOperationsSystem.PriceOverhead(Em, tunnel, TunnelOverhead.ConductorRail, rules, out long cents, out int days), Is.Null);
            float metres = Em.GetComponentData<RoadSegment>(e).Length;
            Assert.That(cents, Is.EqualTo(TunnelOverheads.RefitCents(TunnelOverhead.ConductorRail, metres * 2.0, rules)), "two tracks");
            Assert.That(days, Is.EqualTo(TunnelOverheads.RefitDays(metres, rules)), "at realistic construction speed");
            Assert.That(days, Is.EqualTo(10));

            // The days follow the game's construction speed, and the cheat builds at once.
            GameSetup.Current.ConstructionSpeed = ConstructionSpeed.Brisk;
            Assert.That(TunnelOperationsSystem.PriceOverhead(Em, tunnel, TunnelOverhead.ConductorRail, rules, out long brisk, out int briskDays), Is.Null);
            Assert.That(brisk, Is.EqualTo(cents), "the price does not follow it");
            Assert.That(briskDays, Is.EqualTo(ConstructionSpeeds.Days(days, ConstructionSpeed.Brisk)));
            Assert.That(briskDays, Is.LessThan(days));
            GameSetup.Current.ConstructionSpeed = ConstructionSpeed.Realistic;

            TunnelOperationsSystem.SetOverhead(Em, tunnel, TunnelOverhead.ConductorRail, days);
            Assert.That(How(e).Overhead, Is.EqualTo(TunnelOverhead.ConductorRail));
            Assert.That(How(e).OverheadBore, Is.EqualTo(TunnelOverhead.Catenary), "the bores stay as they were dug");
            Assert.That(Em.HasComponent<RoadWorks>(e), Is.True, "closed for the works");
            tunnel = TunnelOperationsSystem.TunnelOf(Em, e);
            Assert.That(TunnelOperationsSystem.PriceOverhead(Em, tunnel, TunnelOverhead.Catenary, rules, out _, out _), Does.Contain("Works are under way"));

            // Once the works are over the catenary can come back: the bore is tall enough for it.
            Em.RemoveComponent<RoadWorks>(e);
            tunnel = TunnelOperationsSystem.TunnelOf(Em, e);
            Assert.That(TunnelOperationsSystem.PriceOverhead(Em, tunnel, TunnelOverhead.Catenary, rules, out long back, out _), Is.Null);
            Assert.That(back, Is.EqualTo(TunnelOverheads.RefitCents(TunnelOverhead.Catenary, metres * 2.0, rules)));
            Assert.That(TunnelOperationsSystem.PriceOverhead(Em, tunnel, TunnelOverhead.SingleWire, rules, out _, out _) == null,
                Is.EqualTo(TunnelOverheads.Allowed(TunnelOverhead.SingleWire, line, rules)), "a single wire only where the line may have one");
        }

        [Test]
        public void ADesignThatNeedsATallerBoreIsRefused()
        {
            Entity e = Tunnel(RailKind.Heavy, TunnelOverhead.ConductorRail, TunnelOverhead.ConductorRail);
            TunnelOperationsSystem.Tunnel tunnel = TunnelOperationsSystem.TunnelOf(Em, e);
            Assert.That(TunnelOperationsSystem.PriceOverhead(Em, tunnel, TunnelOverhead.Catenary, new TunnelRules(), out long cents, out int days), Is.EqualTo(TunnelOverheads.TooLow));
            Assert.That((cents, days), Is.EqualTo((0L, 0)));

            var fit = new Commands.SetTunnelOverheadCommand(Em.GetComponentData<RoadSegment>(e).Curve.Position(0.5f), TunnelOverhead.Catenary);
            fit.Apply(Em, 1);
            Assert.That(fit.Applied, Is.False);
            Assert.That(fit.Refusal, Is.EqualTo(TunnelOverheads.TooLow));
            Assert.That(How(e).Overhead, Is.EqualTo(TunnelOverhead.ConductorRail));
            Assert.That(Em.HasComponent<RoadWorks>(e), Is.False, "nothing was started");
        }

        [Test]
        public void ATunnelFromBeforeTheChoiceKeepsItsSpeedAndItsDrawnDesignCostsNothingToKeep()
        {
            Entity e = Tunnel(RailKind.HighSpeed, TunnelOverhead.Unchosen, TunnelOverhead.Unchosen);
            var rules = new TunnelRules();
            CrossSection rail = SegmentCrossSection.Read(Em, e);
            TunnelOperationsSystem.Tunnel tunnel = TunnelOperationsSystem.TunnelOf(Em, e);
            Assert.That(TunnelOperationsSystem.OverheadOf(Em, tunnel, out TunnelOverhead fitted, out TunnelOverhead drawn, out TunnelOverhead bore, out _), Is.True);
            Assert.That((fitted, drawn, bore), Is.EqualTo((TunnelOverhead.Unchosen, TunnelOverhead.ConductorRail, TunnelOverhead.Unchosen)), "drawn with what fits its bore");
            Assert.That(UndergroundTunnels.OverheadLimitKmh(Em, e, rail), Is.Zero);

            Assert.That(TunnelOperationsSystem.PriceOverhead(Em, tunnel, TunnelOverhead.Catenary, rules, out _, out _), Is.EqualTo(TunnelOverheads.TooLow));
            Assert.That(TunnelOperationsSystem.PriceOverhead(Em, tunnel, TunnelOverhead.ConductorRail, rules, out long cents, out int days), Is.Null);
            Assert.That((cents, days), Is.EqualTo((0L, 0)), "it is there already: no bill, no works");
            TunnelOperationsSystem.SetOverhead(Em, tunnel, TunnelOverhead.ConductorRail, days);
            Assert.That(How(e).Overhead, Is.EqualTo(TunnelOverhead.ConductorRail));
            Assert.That(How(e).OverheadBore, Is.EqualTo(TunnelOverhead.Unchosen));
            Assert.That(Em.HasComponent<RoadWorks>(e), Is.False);
            Assert.That(UndergroundTunnels.OverheadLimitKmh(Em, e, rail), Is.EqualTo(250f), "from then on its limit applies");
        }

        [Test]
        public void AnOldTunnelInOnePieceWithItsApproachesAndALineWithoutWiresHaveNoChange()
        {
            Entity e = Tunnel(RailKind.Heavy, TunnelOverhead.ConductorRail, TunnelOverhead.Catenary);
            RoadTunnel how = How(e);
            how.Stretch = false;
            Em.SetComponentData(e, how);
            Assert.That(TunnelOperationsSystem.PriceOverhead(Em, TunnelOperationsSystem.TunnelOf(Em, e), TunnelOverhead.Catenary, new TunnelRules(), out _, out _),
                Does.Contain("one piece with its approaches"));

            Again();
            Entity diesel = Tunnel(RailKind.Heavy, TunnelOverhead.Unchosen, TunnelOverhead.Unchosen, Electrification.None);
            TunnelOperationsSystem.Tunnel tunnel = TunnelOperationsSystem.TunnelOf(Em, diesel);
            Assert.That(TunnelOperationsSystem.HasOverhead(Em, tunnel), Is.False);
            Assert.That(TunnelOperationsSystem.OverheadOf(Em, tunnel, out _, out _, out _, out _), Is.False);
            Assert.That(TunnelOperationsSystem.PriceOverhead(Em, tunnel, TunnelOverhead.ConductorRail, new TunnelRules(), out long cents, out int days), Does.Contain("no overhead wires"));
            Assert.That((cents, days), Is.EqualTo((0L, 0)));
        }

        [Test]
        public void ALowBranchJoinedBelowGroundDoesNotKeepAFastLineFromItsCatenary()
        {
            // A fast line dug for catenary and a slower branch dug for a conductor rail, in one tunnel (joined below ground).
            Entity fast = Tunnel(RailKind.HighSpeed, TunnelOverhead.Catenary, TunnelOverhead.Catenary);
            Entity branch = Tunnel(RailKind.Heavy, TunnelOverhead.ConductorRail, TunnelOverhead.ConductorRail, z: 300f);
            var rules = new TunnelRules();
            var both = new TunnelOperationsSystem.Tunnel();
            both.Segments.Add(fast);
            both.Segments.Add(branch);
            double track = Em.GetComponentData<RoadSegment>(fast).Length * 2.0;

            // Down to a conductor rail: only the fast line is fitted and paid for.
            Assert.That(TunnelOperationsSystem.PriceOverhead(Em, both, TunnelOverhead.ConductorRail, rules, out long down, out _), Is.Null);
            Assert.That(down, Is.EqualTo(TunnelOverheads.RefitCents(TunnelOverhead.ConductorRail, track, rules)));
            TunnelOperationsSystem.SetOverhead(Em, both, TunnelOverhead.ConductorRail, 0);
            Assert.That((How(fast).Overhead, How(branch).Overhead), Is.EqualTo((TunnelOverhead.ConductorRail, TunnelOverhead.ConductorRail)));

            // And back: the branch's bore is too low for catenary, the fast line's is not.
            Assert.That(TunnelOperationsSystem.PriceOverhead(Em, both, TunnelOverhead.Catenary, rules, out long back, out int days), Is.Null, "the branch does not hold it back");
            Assert.That(back, Is.EqualTo(TunnelOverheads.RefitCents(TunnelOverhead.Catenary, track, rules)), "the fast line's track only");
            Assert.That(days, Is.EqualTo(TunnelOverheads.RefitDays(Em.GetComponentData<RoadSegment>(fast).Length, rules)), "and its length only");
            TunnelOperationsSystem.SetOverhead(Em, both, TunnelOverhead.Catenary, 0);
            Assert.That((How(fast).Overhead, How(branch).Overhead), Is.EqualTo((TunnelOverhead.Catenary, TunnelOverhead.ConductorRail)), "the branch keeps what its bore has room for");
            Assert.That((How(fast).OverheadBore, How(branch).OverheadBore), Is.EqualTo((TunnelOverhead.Catenary, TunnelOverhead.ConductorRail)));
            Assert.That(TunnelOperationsSystem.PriceOverhead(Em, both, TunnelOverhead.Catenary, rules, out _, out _), Is.EqualTo(TunnelOverheads.Already));

            // The branch alone is still told why.
            Assert.That(TunnelOperationsSystem.PriceOverhead(Em, TunnelOperationsSystem.TunnelOf(Em, branch), TunnelOverhead.Catenary, rules, out _, out _), Is.EqualTo(TunnelOverheads.TooLow));
        }

        [Test]
        public void ARailwayDugForCatenaryPassesUnderAStreetOnlyWhereItsOwnPlanHasItInATunnel()
        {
            OpenFlat();
            // A street on the ground, and a main line drawn across under it at one depth from end to end.
            RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(0, 40, -200), new float3(0, 40, 200)), RoadPresets.Get(RoadPresets.LocalStreet),
                RoadVerticalMode.FollowTerrain, TerraformContext.ScenarioEditor, out _, out _);
            CrossSection rail = RoadPresets.Get(RailPresets.DefaultId(RailKind.Heavy, 2, Electrification.Overhead, RailRules.Current));
            float plain = UndergroundTunnels.TunnelFrom(rail), tall = UndergroundTunnels.TunnelFrom(rail, overhead: TunnelOverhead.Catenary);
            Assert.That(tall, Is.GreaterThan(plain + 0.3f), "a taller bore starts deeper");
            float between = (plain + tall) * 0.5f;
            Assert.That(between, Is.GreaterThan(UndergroundTunnels.PassesUnder(rail)), "deep enough to pass under the street, were it in a tunnel");
            Bezier3 line = Bezier3.Line(new float3(-300, 40, 0), new float3(300, 40, 0));
            RoadPlan Planned(float depth, TunnelOverhead design) => RoadNetworkEditor.Plan(Em, line, rail, RoadVerticalMode.ConstantSlopeTunnel, TerraformContext.ScenarioEditor,
                shape: new RoadShape { StartElevation = -depth, EndElevation = -depth, Tunnel = new TunnelWish { Overhead = design } });

            // Too shallow for the bore catenary needs: the plan has an open cutting there, which does not pass under a street.
            RoadPlan cutting = Planned(between, TunnelOverhead.Catenary);
            Assert.That(cutting.GradeSeparations, Is.Zero);
            Assert.That(cutting.Valid, Is.False, "refused, as a cutting through a street is");

            // The same depth is a tunnel with a conductor rail's bore, and catenary's a little deeper.
            Assert.That(Planned(between, TunnelOverhead.ConductorRail).GradeSeparations, Is.EqualTo(1));
            Assert.That(Planned(tall + 0.5f, TunnelOverhead.Catenary).GradeSeparations, Is.EqualTo(1));
        }

        [Test]
        public void TheDesignAndTheBoreItWasDugForAreSavedWithTheTunnel()
        {
            foreach ((TunnelOverhead fitted, TunnelOverhead dugFor) in new[]
            {
                (TunnelOverhead.ConductorRail, TunnelOverhead.Catenary), (TunnelOverhead.Catenary, TunnelOverhead.Catenary),
                (TunnelOverhead.SingleWire, TunnelOverhead.ConductorRail), (TunnelOverhead.Unchosen, TunnelOverhead.Unchosen),
            })
            {
                Tunnel(RailKind.Heavy, fitted, dugFor);
                var sections = new Core.Saving.SaveSection[] { new RoadSaveSection(), new TunnelSaveSection() };
                Assert.That(new TunnelSaveSection().Version, Is.GreaterThanOrEqualTo(9), "the design is saved from version 9 on");
                using (var other = new World("Tunnel Overhead Load World"))
                {
                    Core.Saving.WorldSaver.Restore(other.EntityManager, Core.Saving.WorldSaver.Capture(Em, sections, new List<string>()), sections, new List<string>());
                    using EntityQuery loaded = other.EntityManager.CreateEntityQuery(typeof(RoadTunnel));
                    using NativeArray<RoadTunnel> after = loaded.ToComponentDataArray<RoadTunnel>(Allocator.Temp);
                    Assert.That(after.Length, Is.EqualTo(1), fitted.ToString());
                    Assert.That((after[0].Overhead, after[0].OverheadBore), Is.EqualTo((fitted, dugFor)));
                }

                Again();
            }
        }

        [Test]
        public void ARulesetSetsTheOverheadLinesFigures()
        {
            SimClock clock = SimClock.Create(7, Start);
            using Ruleset mod = Ruleset.FromSource("a.mod",
                "return { id = 'x', tunnels = { overhead_reduction = 0.3, overhead = { rail_speed_limit = 200, catenary_spacing = 30, rail_room_4 = 0.55 } } }", "r.lua", clock);
            TunnelRules rules = mod.Tunnels;
            Assert.That(rules.OverheadReductionInTunnel, Is.EqualTo(0.3f).Within(1e-4f));
            Assert.That(rules.Overhead.RailSpeedLimitKmh, Is.EqualTo(200f));
            Assert.That(rules.Overhead.CatenarySpacing, Is.EqualTo(30f));
            Assert.That(rules.Overhead.RailRoom(25_000), Is.EqualTo(0.55f).Within(1e-4f));
            Assert.That(rules.Overhead.WireSpacing, Is.EqualTo(new TunnelOverheadRules().WireSpacing), "left out: the game's own");
            Assert.Throws<ScriptException>(() => Ruleset.FromSource("a.mod", "return { id = 'x', tunnels = { overhead = { rail_sped_limit = 200 } } }", "r.lua", clock));
        }
    }
}
