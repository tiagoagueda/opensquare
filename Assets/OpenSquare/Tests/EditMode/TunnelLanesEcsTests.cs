using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Underground;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Underground;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The lanes of a road in a tunnel that stands (#1758): lanes its bores hold, lanes that need wider bores (tunnel
    /// works, priced and with the tunnel closed), narrower lanes that leave the bores as dug, what cannot be, the
    /// lines it carries, and the save. A separate path keeps to walking and cycling (#1759). And a tunnel from a
    /// city saved before a bore was dug for every strip it carries stays as it was dug (#1744).
    /// </summary>
    public class TunnelLanesEcsTests
    {
        const float Length = 600f;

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
            m_Setup = GameSetup.Current;
            GameSetup.Current = new GameSetup();
            m_World = new World("Tunnel Lanes Test World");
            TunnelOperationsSession.Reset();
        }

        [TearDown]
        public void TearDown()
        {
            EconomySession.Reset();
            MapSession.Close();
            TunnelOperationsSession.Reset();
            m_World.Dispose();
            GameSetup.Current = m_Setup;
        }

        /// <summary>A finished tunnel of a road dug from the surface, on a flat map with a clock; with <paramref name="road"/>, a street on the ground instead.</summary>
        Entity Tunnel(string preset = RoadPresets.LocalStreet, bool road = false)
        {
            MapSession.Open(new TerrainMap(MapDefinition.Create(4096f, 4096f, 8f), new Flat()), "Flat");
            Entity clock = Em.CreateEntity(typeof(SimClock));
            Em.SetComponentData(clock, SimClock.Create(7, Start));
            RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(-Length * 0.5f, 40, 0), new float3(Length * 0.5f, 40, 0)), RoadPresets.Get(preset),
                RoadVerticalMode.FollowTerrain, TerraformContext.ScenarioEditor, out _, out _);
            using EntityQuery q = Em.CreateEntityQuery(typeof(RoadSegment));
            using NativeArray<Entity> all = q.ToEntityArray(Allocator.Temp);
            Assert.That(all.Length, Is.EqualTo(1));
            if (road) return all[0];
            RoadSegment s = Em.GetComponentData<RoadSegment>(all[0]);
            s.Vertical = RoadVerticalMode.ConstantSlopeTunnel;
            Em.SetComponentData(all[0], s);
            Em.AddComponentData(all[0], new RoadTunnel { Method = DigMethod.CutAndCover, Layout = TunnelLayout.SingleBore, Stretch = true, Sidewalks = TunnelSidewalks.AsRoad });
            return all[0];
        }

        RoadTunnel How(Entity e) => Em.GetComponentData<RoadTunnel>(e);
        CrossSection Section(Entity e) => SegmentCrossSection.Read(Em, e);
        float3 Middle(Entity e) => Em.GetComponentData<RoadSegment>(e).Curve.Position(0.5f);
        float Width(Entity e) => UndergroundTunnels.SectionOf(Section(e), How(e), Length).InnerWidth;

        /// <summary>A section with its strips changed as the lane editor changes them: tidied, so a line under a strip that went lies inside the road still.</summary>
        static CrossSection With(CrossSection section, System.Action<List<LaneSpec>> edit)
        {
            CrossSection copy = section.Clone();
            edit(copy.Lanes);
            copy = copy.Tidy();
            Assert.That(copy.Validate(), Is.Empty);
            return copy;
        }

        /// <summary>The street with its two traffic lanes 3 m wide, not 3.5 m.</summary>
        static CrossSection Narrower(CrossSection street, float width = 3f) => With(street, lanes =>
        {
            for (int i = 0; i < lanes.Count; i++)
            {
                LaneSpec lane = lanes[i];
                if (lane.Type != LaneType.Driving) continue;
                lane.Width = width;
                lanes[i] = lane;
            }
        });

        /// <summary>The street with a third traffic lane.</summary>
        static CrossSection Wider(CrossSection street) => With(street, lanes => lanes.Insert(2, new LaneSpec(LaneType.Driving, LaneDirection.Forward, 3.5f)));

        void NewWorld()
        {
            MapSession.Close();
            m_World.Dispose();
            m_World = new World("Tunnel Lanes Test World");
            TunnelOperationsSession.Reset();
        }

        // ---- lanes the bores hold ---------------------------------------------

        [Test]
        public void NarrowerLanesAreAnOrdinaryRebuildAndTheBoresStayAsDug()
        {
            Entity e = Tunnel();
            CrossSection street = Section(e), narrow = Narrower(street);
            float dug = Width(e);

            TunnelLanePlan plan = TunnelOperationsSystem.PlanLanes(Em, e, street, narrow, TerraformContext.Game);
            Assert.That(plan.InTunnel, Is.True);
            Assert.That(plan.Problem, Is.Null);
            Assert.That(plan.Kind, Is.EqualTo(TunnelLaneChangeKind.Fits));
            Assert.That(plan.Works, Is.False);
            Assert.That(plan.Cents, Is.EqualTo(0), "nothing for the tunnel, and nothing back");
            Assert.That(plan.Keeps, Is.True);

            Assert.That(RoadNetworkEditor.SetCrossSection(Em, e, narrow, TerraformContext.Game, out _, out _), Is.True);
            Assert.That(How(e).Dug.Kept, Is.True, "the bores are remembered as dug");
            Assert.That(Width(e), Is.EqualTo(dug).Within(1e-3f), "as wide as before");
            RoadTunnel bare = How(e);
            bare.Dug = default;
            Assert.That(UndergroundTunnels.SectionOf(narrow, bare, Length).InnerWidth, Is.LessThan(dug - 0.5f), "a new tunnel for these lanes would be narrower");
            Assert.That(Em.HasComponent<RoadWorks>(e), Is.True, "rebuilt as any road is");
            Assert.That(Em.GetComponentData<RoadWorks>(e).Kind, Is.EqualTo(RoadWorksKind.Rebuild));

            // Back to the lanes it was dug for: they fit, and nothing is kept any more.
            plan = TunnelOperationsSystem.PlanLanes(Em, e, narrow, street, TerraformContext.Game);
            Assert.That(plan.Works, Is.False);
            Assert.That(plan.Cents, Is.EqualTo(0));
            Assert.That(RoadNetworkEditor.SetCrossSection(Em, e, street, TerraformContext.Game, out _, out _), Is.True);
            Assert.That(How(e).Dug.Kept, Is.False);
            Assert.That(Width(e), Is.EqualTo(dug).Within(1e-3f));
        }

        [Test]
        public void PaintSurfacesAndLinesAreNothingOfTheTunnels()
        {
            Entity e = Tunnel();
            CrossSection street = Section(e);
            CrossSection repaved = With(street, lanes =>
            {
                LaneSpec lane = lanes[1];
                lane.Surface = Surface.Concrete;
                lanes[1] = lane;
            });
            Assert.That(TunnelOperationsSystem.PlanLanes(Em, e, street, repaved, TerraformContext.Game).InTunnel, Is.False);
            Assert.That(TunnelOperationsSystem.PlanLanes(Em, e, street, BoreLines.With(street, BoreLine.Water, true), TerraformContext.Game).InTunnel, Is.False);
            Assert.That(TunnelOperationsSystem.PlanLanes(Em, e, street, street, TerraformContext.Game).InTunnel, Is.False);
        }

        [Test]
        public void ARoadOnTheGroundHasNoTunnelPlan()
        {
            Entity e = Tunnel(road: true);
            CrossSection street = Section(e);
            TunnelLanePlan plan = TunnelOperationsSystem.PlanLanes(Em, e, street, Wider(street), TerraformContext.Game);
            Assert.That(plan.InTunnel, Is.False);
            Assert.That(plan.Cents, Is.EqualTo(0));
            Assert.That(plan.Problem, Is.Null);
        }

        // ---- lanes that need wider bores ----------------------------------------

        [Test]
        public void LanesThatNeedWiderBoresAreTunnelWorksPricedAndTheTunnelIsClosed()
        {
            Entity e = Tunnel();
            CrossSection street = Section(e), wide = Wider(street);
            float dug = Width(e);
            uint upkeep = TunnelOperationsSession.UpkeepVersion;

            TunnelLanePlan plan = TunnelOperationsSystem.PlanLanes(Em, e, street, wide, TerraformContext.Game);
            Assert.That(plan.Problem, Is.Null);
            Assert.That(plan.Works, Is.True);
            Assert.That(plan.WidenCents, Is.GreaterThan(0), "the ground beside the bore, at the method's price");
            Assert.That(plan.Cents, Is.EqualTo(plan.WidenCents + plan.EquipmentCents + plan.PortalsCents + plan.RelocateCents));
            Assert.That(plan.Days, Is.GreaterThan(0));
            Assert.That(plan.Keeps, Is.False);
            Assert.That(RoadBills.TunnelPlan(Em, e, wide, TerraformContext.Game, false).Cents, Is.EqualTo(plan.Cents), "what the lane editor and the card show");
            long road = RoadCosts.Upgrade(street, wide, Em.GetComponentData<RoadSegment>(e).Length).Total;
            Assert.That(RoadBills.RebuildCents(Em, e, wide, TerraformContext.Game, false), Is.GreaterThanOrEqualTo(road + plan.Cents), "the whole bill has the works in it, and no traffic management");

            var rebuild = new SetCrossSectionCommand(Middle(e), wide, TerraformContext.Game);
            rebuild.Apply(Em, 1);
            Assert.That(rebuild.Reason, Is.Null);
            Assert.That(rebuild.Applied, Is.True);
            Assert.That(rebuild.TunnelWorksCents, Is.EqualTo(plan.Cents));
            Assert.That(rebuild.TunnelWorksDays, Is.EqualTo(plan.Days));
            Assert.That(rebuild.CostCents, Is.EqualTo(road + plan.Cents), "the road's rebuild and the tunnel's works, no cones");

            Assert.That(Width(e), Is.GreaterThan(dug + 3f), "room for the third lane");
            Assert.That(How(e).Dug.Kept, Is.False, "the bores are the ones the lanes need");
            Assert.That(Em.HasComponent<RoadWorks>(e), Is.True);
            RoadWorks works = Em.GetComponentData<RoadWorks>(e);
            Assert.That(works.Kind, Is.EqualTo(RoadWorksKind.TunnelWidening));
            Assert.That(works.DaysLeft(Start), Is.EqualTo(plan.Days), "closed for the works' days, not a rebuild's");
            Assert.That(TunnelOperationsSession.UpkeepVersion, Is.GreaterThan(upkeep), "its upkeep is worked out again at once");
        }

        [Test]
        public void TheCityPaysTheTunnelWorksWithTheRebuild()
        {
            Entity e = Tunnel();
            CrossSection wide = Wider(Section(e));
            long bill = RoadBills.RebuildCents(Em, e, wide, TerraformContext.Game, false);
            long works = RoadBills.TunnelPlan(Em, e, wide, TerraformContext.Game, false).Cents;
            Assert.That(works, Is.GreaterThan(0));

            EconomySession.Prepare(new GoodsCatalog(), new FixedFiscalRules());
            MunicipalBudget budget = EconomySession.Start(42, GameCalendar.DefaultStartMs, false).Budget;
            long over = budget.BalanceCents - (bill - 1);
            if (over > 0) budget.Pay("construction:roads", over);
            else if (over < 0) budget.Receive("grants:test", -over);

            var refused = new SetCrossSectionCommand(Middle(e), wide, TerraformContext.Game);
            refused.Apply(Em, 1);
            Assert.That(refused.Applied, Is.False, "a cent short of the price shown");
            Assert.That(Em.HasComponent<RoadWorks>(e), Is.False);

            budget.Receive("grants:test", 1);
            long before = budget.BalanceCents;
            var rebuilt = new SetCrossSectionCommand(Middle(e), wide, TerraformContext.Game);
            rebuilt.Apply(Em, 2);
            Assert.That(rebuilt.Reason, Is.Null);
            Assert.That(rebuilt.Applied, Is.True);
            Assert.That(before - budget.BalanceCents, Is.GreaterThanOrEqualTo(works), "the works are paid");
        }

        [Test]
        public void WorksOrderedWhileOthersRunFollowThem()
        {
            Entity e = Tunnel();
            CrossSection street = Section(e), wide = Wider(street);
            TunnelOperationsSystem.Tunnel tunnel = TunnelOperationsSystem.TunnelOf(Em, e);
            Assert.That(TunnelOperationsSystem.CloseForWorks(Em, tunnel, 10, false), Is.True, "maintenance under way");
            TunnelLanePlan plan = TunnelOperationsSystem.PlanLanes(Em, e, street, wide, TerraformContext.Game);
            Assert.That(plan.Problem, Is.Null, "not refused: queued, as the lines are");
            Assert.That(RoadNetworkEditor.SetCrossSection(Em, e, wide, TerraformContext.Game, out _, out _), Is.True);
            Assert.That(Em.GetComponentData<RoadWorks>(e).DaysLeft(Start), Is.EqualTo(10 + plan.Days), "the widening after the maintenance");
        }

        [Test]
        public void InTheScenarioEditorNothingCostsAndNothingCloses()
        {
            Entity e = Tunnel();
            CrossSection street = Section(e), wide = Wider(street);
            float dug = Width(e);
            TunnelLanePlan plan = TunnelOperationsSystem.PlanLanes(Em, e, street, wide, TerraformContext.ScenarioEditor);
            Assert.That(plan.Works, Is.True);
            Assert.That(plan.Cents, Is.EqualTo(0));
            Assert.That(plan.Days, Is.EqualTo(0));
            Assert.That(RoadNetworkEditor.SetCrossSection(Em, e, wide, TerraformContext.ScenarioEditor, out _, out _), Is.True);
            Assert.That(Width(e), Is.GreaterThan(dug + 3f));
            Assert.That(Em.HasComponent<RoadWorks>(e), Is.False);
        }

        [Test]
        public void TheWorksFollowTheGamesConstructionSpeed()
        {
            Entity e = Tunnel();
            CrossSection street = Section(e), wide = Wider(street);
            int realistic = TunnelOperationsSystem.PlanLanes(Em, e, street, wide, TerraformContext.Game).Days;
            GameSetup.Current = new GameSetup { ConstructionSpeed = ConstructionSpeed.Fast };
            int fast = TunnelOperationsSystem.PlanLanes(Em, e, street, wide, TerraformContext.Game).Days;
            Assert.That(fast, Is.EqualTo(ConstructionSpeeds.Days(realistic, ConstructionSpeed.Fast)));
            Assert.That(fast, Is.LessThan(realistic));
        }

        // ---- works that follow others, and a tunnel of several pieces ------------

        /// <summary>A finished bored tunnel of two pieces end to end, each 300 m, on a flat map with a clock; at <paramref name="z"/> when the map is open already.</summary>
        (Entity a, Entity b) Bored(float z = 0f)
        {
            if (!MapSession.HasMap)
            {
                MapSession.Open(new TerrainMap(MapDefinition.Create(4096f, 4096f, 8f), new Flat()), "Flat");
                Entity clock = Em.CreateEntity(typeof(SimClock));
                Em.SetComponentData(clock, SimClock.Create(7, Start));
            }

            // Two streets end to end, then both made the tunnel: as the one-piece tunnel of these tests is.
            var pieces = new Entity[2];
            for (int i = 0; i < 2; i++)
            {
                float from = (i - 1) * Length * 0.5f, to = i * Length * 0.5f;
                RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(from, 40, z), new float3(to, 40, z)), RoadPresets.Get(RoadPresets.LocalStreet),
                    RoadVerticalMode.FollowTerrain, TerraformContext.ScenarioEditor, out _, out _);
            }

            for (int i = 0; i < 2; i++)
            {
                float from = (i - 1) * Length * 0.5f, to = i * Length * 0.5f;
                pieces[i] = RoadNetworkEditor.FindSegment(Em, new float3((from + to) * 0.5f, 40, z), 5f, out _);
                Assert.That(pieces[i], Is.Not.EqualTo(Entity.Null));
                RoadSegment s = Em.GetComponentData<RoadSegment>(pieces[i]);
                s.Vertical = RoadVerticalMode.ConstantSlopeTunnel;
                Em.SetComponentData(pieces[i], s);
                Em.AddComponentData(pieces[i], new RoadTunnel { Method = DigMethod.TunnelBoring, Layout = TunnelLayout.SingleBore, Stretch = true, Sidewalks = TunnelSidewalks.AsRoad });
            }

            Assert.That(pieces[0], Is.Not.EqualTo(pieces[1]));
            TunnelOperationsSystem.Tunnel whole = TunnelOperationsSystem.TunnelOf(Em, pieces[0]);
            Assert.That(whole.Segments.Count, Is.EqualTo(2), "one tunnel of two pieces");
            Assert.That(whole.Length, Is.EqualTo(Length).Within(0.5f));
            return (pieces[0], pieces[1]);
        }

        [Test]
        public void WideningOverNightWorksClosesTheTunnelAllDayForItsOwnDaysOnly()
        {
            Entity e = Tunnel();
            CrossSection street = Section(e), wide = Wider(street);
            long day = GameCalendar.MsPerDay;
            // Sixty nights of line works (#1745): the tunnel is open by day.
            Assert.That(TunnelOperationsSystem.CloseForWorks(Em, TunnelOperationsSystem.TunnelOf(Em, e), 60, false, RoadWorksKind.TunnelMaintenance, 22 * 60, 5 * 60), Is.True);
            Assert.That(Em.GetComponentData<RoadWorks>(e).Night, Is.True);

            TunnelLanePlan plan = TunnelOperationsSystem.PlanLanes(Em, e, street, wide, TerraformContext.Game);
            Assert.That(plan.Problem, Is.Null);
            Assert.That(plan.Days, Is.GreaterThan(0));
            Assert.That(RoadNetworkEditor.SetCrossSection(Em, e, wide, TerraformContext.Game, out _, out _), Is.True);
            RoadWorks works = Em.GetComponentData<RoadWorks>(e);
            Assert.That(works.Night, Is.True, "the night works go on after");
            Assert.That(works.DayUntilMs, Is.EqualTo(Start + plan.Days * day), "closed all day for the days shown, not for the sixty nights as well");
            Assert.That(works.EndMs, Is.EqualTo(Start + (60 + plan.Days) * day), "the nights end that much later");
            Assert.That(works.Kind, Is.EqualTo(RoadWorksKind.TunnelWidening));
        }

        [Test]
        public void AWideningIsSeenThroughTheWorksItJoinedAndSavesTheNextPieceItsSetUp()
        {
            (Entity a, Entity b) = Bored();
            CrossSection street = Section(a), wide = Wider(street);
            long setUp = TunnelSidewalkRules.WidenSetupCents(DigMethod.TunnelBoring);
            Assert.That(setUp, Is.GreaterThan(0));
            TunnelLanePlan first = TunnelOperationsSystem.PlanLanes(Em, b, street, wide, TerraformContext.Game);
            Assert.That(first.Problem, Is.Null);
            Assert.That(first.Widens, Is.True);
            Assert.That(first.Tunnel, Is.EqualTo(TunnelOperationsSystem.TunnelOf(Em, a).Key));

            // Maintenance is under way when the first piece is widened: the works are a widening from then on.
            Assert.That(TunnelOperationsSystem.CloseForWorks(Em, TunnelOperationsSystem.TunnelOf(Em, a), 10, false), Is.True);
            Assert.That(Em.GetComponentData<RoadWorks>(b).Kind, Is.EqualTo(RoadWorksKind.TunnelMaintenance));
            Assert.That(RoadNetworkEditor.SetCrossSection(Em, a, wide, TerraformContext.Game, out _, out _), Is.True);
            Assert.That(Em.GetComponentData<RoadWorks>(a).Kind, Is.EqualTo(RoadWorksKind.TunnelWidening));
            Assert.That(Em.GetComponentData<RoadWorks>(b).Kind, Is.EqualTo(RoadWorksKind.TunnelWidening), "the whole tunnel is closed for it");

            // So the next piece pays no set-up: the method stands in the tunnel.
            long with = TunnelOperationsSystem.PlanLanes(Em, b, street, wide, TerraformContext.Game, setUp: true).WidenCents;
            TunnelLanePlan second = TunnelOperationsSystem.PlanLanes(Em, b, street, wide, TerraformContext.Game);
            Assert.That(second.Problem, Is.Null);
            Assert.That(with - second.WidenCents, Is.EqualTo(setUp), "set up once");
            Assert.That(second.WidenCents, Is.GreaterThan(0));
        }

        [Test]
        public void WorksThatOnlyFitATunnelOutAreNotTakenForAWidening()
        {
            (Entity a, Entity b) = Bored();
            CrossSection street = Section(a), wide = Wider(street);
            long setUp = TunnelSidewalkRules.WidenSetupCents(DigMethod.TunnelBoring);

            // Works on piece a for equipment only, as lanes that need no wider bore but more of the rules' equipment are.
            var fitOut = new TunnelLanePlan { InTunnel = true, Kind = TunnelLaneChangeKind.Works, Days = 30 };
            Assert.That(fitOut.Works, Is.True);
            Assert.That(fitOut.Widens, Is.False);
            Assert.That(TunnelOperationsSystem.ApplyLanes(Em, a, fitOut, TerraformContext.Game), Is.True);
            Assert.That(Em.GetComponentData<RoadWorks>(a).Kind, Is.EqualTo(RoadWorksKind.TunnelRenewal), "new equipment, no dig");
            Assert.That(Em.GetComponentData<RoadWorks>(b).Kind, Is.EqualTo(RoadWorksKind.TunnelRenewal));
            Assert.That(Em.GetComponentData<RoadWorks>(a).DaysLeft(Start), Is.EqualTo(30));

            // No dig method was set up for them: the first widening pays for it.
            long with = TunnelOperationsSystem.PlanLanes(Em, b, street, wide, TerraformContext.Game, setUp: true).WidenCents;
            long without = TunnelOperationsSystem.PlanLanes(Em, b, street, wide, TerraformContext.Game, setUp: false).WidenCents;
            Assert.That(with - without, Is.EqualTo(setUp));
            Assert.That(TunnelOperationsSystem.PlanLanes(Em, b, street, wide, TerraformContext.Game).WidenCents, Is.EqualTo(with));
        }

        [Test]
        public void AStreetOfSeveralPiecesIsPricedWithOneSetUpInEachTunnelAsItsCommandsCharge()
        {
            (Entity a, Entity b) = Bored();
            (Entity c, Entity d) = Bored(400f);
            CrossSection wide = Wider(Section(a));
            long setUp = TunnelSidewalkRules.WidenSetupCents(DigMethod.TunnelBoring);
            Assert.That(TunnelOperationsSystem.TunnelOf(Em, c).Key, Is.Not.EqualTo(TunnelOperationsSystem.TunnelOf(Em, a).Key), "two tunnels apart");

            // Each piece priced on its own asks for the set-up; the pieces of one street ask once in each tunnel.
            var order = new[] { a, b, c, d };
            long each = 0, street = 0, works = 0;
            var tunnels = new RoadBills.TunnelRebuild();
            foreach (Entity e in order)
            {
                each += RoadBills.RebuildCents(Em, e, wide, TerraformContext.Game, false);
                street += RoadBills.PieceCents(Em, e, wide, TerraformContext.Game, false, false, tunnels);
            }

            Assert.That(tunnels.Problem, Is.Null);
            Assert.That(tunnels.Works, Is.True);
            Assert.That(each - street, Is.EqualTo(2 * setUp), "four pieces, two tunnels: two set-ups, not four");
            Assert.That(tunnels.WorksMetres, Is.EqualTo(2 * Length).Within(1f), "every piece is tunnel works: no lane is kept open at a price");
            Assert.That(tunnels.Days, Is.GreaterThan(0));

            // The commands, sent in that order, charge what was shown.
            int tick = 1;
            foreach (Entity e in order)
            {
                var rebuild = new SetCrossSectionCommand(Middle(e), wide, TerraformContext.Game);
                rebuild.Apply(Em, (ulong)tick++);
                Assert.That(rebuild.Applied, Is.True, rebuild.Reason);
                works += rebuild.TunnelWorksCents;
            }

            Assert.That(works, Is.EqualTo(tunnels.Cents), "the tunnel works shown are the ones paid");

            // Where works take no time nothing is under way when the next command comes: every piece pays, and is shown so.
            NewWorld();
            GameSetup.Current = new GameSetup { Cheats = Cheats.InstantConstruction };
            (a, b) = Bored();
            each = RoadBills.RebuildCents(Em, a, wide, TerraformContext.Game, false) + RoadBills.RebuildCents(Em, b, wide, TerraformContext.Game, false);
            tunnels = new RoadBills.TunnelRebuild();
            street = RoadBills.PieceCents(Em, a, wide, TerraformContext.Game, false, false, tunnels) + RoadBills.PieceCents(Em, b, wide, TerraformContext.Game, false, false, tunnels);
            Assert.That(street, Is.EqualTo(each));
        }

        // ---- what cannot be -----------------------------------------------------

        [Test]
        public void SomeTunnelsCannotBeMadeWider()
        {
            Entity e = Tunnel();
            CrossSection street = Section(e), wide = Wider(street), narrow = Narrower(street);

            RoadTunnel how = How(e);
            how.Method = DigMethod.ImmersedTube;
            Em.SetComponentData(e, how);
            Assert.That(TunnelOperationsSystem.PlanLanes(Em, e, street, wide, TerraformContext.Game).Problem, Is.Not.Null, "a tube in water");
            Assert.That(RoadNetworkEditor.SetCrossSection(Em, e, wide, TerraformContext.Game, out _, out _), Is.False, "refused for every caller");
            Assert.That(LaneDraft.Same(Section(e), street), Is.True, "nothing changed");
            Assert.That(TunnelOperationsSystem.PlanLanes(Em, e, street, narrow, TerraformContext.Game).Problem, Is.Null, "but narrower lanes fit it");

            how.Method = DigMethod.CutAndCover;
            how.Stretch = false;
            Em.SetComponentData(e, how);
            Assert.That(TunnelOperationsSystem.PlanLanes(Em, e, street, wide, TerraformContext.Game).Problem, Does.Contain("old tunnel"));

            how.Stretch = true;
            how.WorksStartMs = Start;
            how.WorksDays = 30;
            Em.SetComponentData(e, how);
            Assert.That(TunnelOperationsSystem.PlanLanes(Em, e, street, wide, TerraformContext.Game).Problem, Does.Contain("still being built"));

            how.WorksDays = 0;
            how.Form = TunnelForm.SharedBox;
            Em.SetComponentData(e, how);
            Assert.That(TunnelOperationsSystem.PlanLanes(Em, e, street, wide, TerraformContext.Game).Problem, Is.EqualTo(TunnelLaneChanges.SharedBox));
        }

        [Test]
        public void AnUnderpassOfAPathTakesNoVehicles()
        {
            Entity e = Tunnel(RoadPresets.SharedPath);
            CrossSection path = Section(e);
            Assert.That(UndergroundTunnels.UseOf(path), Is.EqualTo(TunnelUse.FootCycle));

            // The lane editor's way: a strip for cars on the path (#1759).
            var lane = new SetCrossSectionCommand(Middle(e), path.InsertLane(0, LaneType.Driving), TerraformContext.Game);
            lane.Apply(Em, 1);
            Assert.That(lane.Applied, Is.False);
            Assert.That(lane.Reason, Does.Contain("walking and cycling"));

            // The road tool's upgrade to a street: the underpass is too shallow for vehicles.
            var upgrade = new SetCrossSectionCommand(Middle(e), RoadPresets.Get(RoadPresets.LocalStreet), TerraformContext.Game);
            upgrade.Apply(Em, 2);
            Assert.That(upgrade.Applied, Is.False);
            Assert.That(upgrade.Reason, Does.Contain("underpass"));
            Assert.That(LaneDraft.Same(Section(e), path), Is.True);

            // A wider walk is works on the underpass.
            TunnelLanePlan wider = TunnelOperationsSystem.PlanLanes(Em, e, path, path.InsertLane(0, LaneType.Sidewalk), TerraformContext.Game);
            Assert.That(wider.Problem, Is.Null);
            Assert.That(wider.Works, Is.True);
        }

        [Test]
        public void APathOnTheGroundBecomesAStreetByTheRoadToolsUpgradeOnly()
        {
            Entity e = Tunnel(RoadPresets.Footpath, road: true);
            CrossSection path = Section(e);
            foreach (LaneType type in new[] { LaneType.Driving, LaneType.Bus, LaneType.Parking, LaneType.LightRail, LaneType.SharedLeftTurn, LaneType.Median, LaneType.Shoulder })
            {
                CrossSection asked = path.InsertLane(0, type);
                var lane = new SetCrossSectionCommand(Middle(e), asked, TerraformContext.Game);
                lane.Apply(Em, 1);
                Assert.That(lane.Applied, Is.False, type.ToString());
                Assert.That(lane.Reason, Does.Contain("walking and cycling"), type.ToString());
                Assert.That(RoadNetworkEditor.SetCrossSection(Em, e, asked, TerraformContext.Game, out _, out _), Is.False, "nor any other caller: " + type);
            }

            var wider = new SetCrossSectionCommand(Middle(e), path.InsertLane(0, LaneType.Biking), TerraformContext.Game);
            wider.Apply(Em, 2);
            Assert.That(wider.Applied, Is.True, wider.Reason);

            var upgrade = new SetCrossSectionCommand(Middle(e), RoadPresets.Get(RoadPresets.LocalStreet), TerraformContext.Game);
            upgrade.Apply(Em, 3);
            Assert.That(upgrade.Applied, Is.True, upgrade.Reason);
            Assert.That(Section(e).Class, Is.EqualTo(RoadClass.Local), "the street's class, with its price, upkeep and priority");
            Assert.That(Section(e).Has(LaneType.Driving), Is.True);
        }

        [Test]
        public void ARoadsTunnelMadeAStreetForPeopleTakesItsLanesBackAndAnUndoSaysWhatATunnelRefuses()
        {
            Entity e = Tunnel();
            // Without lines under it: this is about its lanes.
            CrossSection street = Section(e).Clone();
            street.Modules.Clear();
            Assert.That(RoadNetworkEditor.SetCrossSection(Em, e, street, TerraformContext.ScenarioEditor, out _, out _), Is.True);
            float dug = Width(e);
            CrossSection people = RoadPresets.Get(RoadPresets.PedestrianStreet).Clone();
            people.Modules.Clear();

            // Made a street for people: the road's bores stay as dug.
            Assert.That(RoadNetworkEditor.SetCrossSection(Em, e, people, TerraformContext.ScenarioEditor, out _, out _), Is.True);
            Assert.That(UndergroundTunnels.UseOf(Section(e)), Is.EqualTo(TunnelUse.FootCycle));
            Assert.That(How(e).Dug.Kept, Is.True);
            Assert.That(Width(e), Is.EqualTo(dug).Within(1e-3f));

            // Its undo puts the road back: the bores hold its lanes, so this is no underpass dug for people.
            TunnelLanePlan back = TunnelOperationsSystem.PlanLanes(Em, e, people, street, TerraformContext.Game);
            Assert.That(back.Problem, Is.Null);
            Assert.That(back.WidenCents, Is.EqualTo(0), "nothing is dug for it");
            float3 at = Middle(e);
            var undo = UndoNetworkEditCommand.ForSections(0, new[] { new SectionEdit(at, street, Section(e), 0, 0) }, TerraformContext.ScenarioEditor);
            UndoLedger.Keep(Em, undo.Issuer, 0, undo);
            undo.Apply(Em, 1);
            Assert.That(undo.Undone, Is.EqualTo(1), undo.Reason);
            Assert.That(UndergroundTunnels.UseOf(Section(e)), Is.EqualTo(TunnelUse.Road));
            Assert.That(How(e).Dug.Kept, Is.False, "the bores are the ones its lanes need again");
            Assert.That(Width(e), Is.EqualTo(dug).Within(1e-3f));

            // And so does the lane editor or the road tool, in the game.
            Assert.That(RoadNetworkEditor.SetCrossSection(Em, e, people, TerraformContext.ScenarioEditor, out _, out _), Is.True);
            var again = new SetCrossSectionCommand(at, street, TerraformContext.Game);
            again.Apply(Em, 2);
            Assert.That(again.Applied, Is.True, again.Reason);
            Assert.That(UndergroundTunnels.UseOf(Section(e)), Is.EqualTo(TunnelUse.Road));

            // A path's own underpass still takes no vehicles, and an undo that would ask for them says why.
            NewWorld();
            Entity path = Tunnel(RoadPresets.SharedPath);
            at = Middle(path);
            undo = UndoNetworkEditCommand.ForSections(0, new[] { new SectionEdit(at, street, Section(path), 0, 0) }, TerraformContext.ScenarioEditor);
            UndoLedger.Keep(Em, undo.Issuer, 0, undo);
            undo.Apply(Em, 1);
            Assert.That(undo.Undone, Is.EqualTo(0));
            Assert.That(undo.Reason, Does.Contain("underpass"), "not skipped in silence");
            Assert.That(UndergroundTunnels.UseOf(Section(path)), Is.EqualTo(TunnelUse.FootCycle));
        }

        [Test]
        public void ACrossoversCavernIsSizedRoundTheBoresThatStand()
        {
            Entity e = Tunnel();
            CrossSection street = Section(e), narrow = Narrower(street);
            Assert.That(RoadNetworkEditor.SetCrossSection(Em, e, narrow, TerraformContext.ScenarioEditor, out _, out _), Is.True);
            TunnelDugBore kept = How(e).Dug;
            Assert.That(kept.Kept, Is.True);
            TunnelSection at = UndergroundTunnels.BoresAt(Em, e);
            Assert.That(at.InnerWidth, Is.EqualTo(kept.InnerWidth).Within(1e-3f), "the bores that stand, not the narrower ones its lanes would get today");
            Assert.That(at.OuterHeight, Is.EqualTo(kept.OuterHeight).Within(1e-3f));
        }

        // ---- the lines it carries -----------------------------------------------

        [Test]
        public void AGasMainUnderASidewalkKeepsTheSidewalk()
        {
            Entity e = Tunnel();
            TunnelOperationsSystem.Tunnel tunnel = TunnelOperationsSystem.TunnelOf(Em, e);
            Assert.That(TunnelOperationsSystem.SetLine(Em, tunnel, BoreLine.Gas, true, 0, TerraformContext.ScenarioEditor), Is.True);
            CrossSection street = Section(e);
            Assert.That(TunnelOperationsSystem.LinesUnderSidewalk(Em, TunnelOperationsSystem.TunnelOf(Em, e)), Is.EqualTo(BoreLineSet.Gas));

            // The lane editor moves the main inside the narrower road (it lay under a sidewalk): the tunnel says what is wrong, not the cross-section.
            CrossSection bare = With(street, lanes => lanes.RemoveAll(l => l.Type == LaneType.Sidewalk));
            Assert.That(BoreLines.Of(bare).Has(BoreLine.Gas), Is.True);
            TunnelLanePlan plan = TunnelOperationsSystem.PlanLanes(Em, e, street, bare, TerraformContext.Game);
            Assert.That(plan.Problem, Does.Contain("gas main"));
            var rebuild = new SetCrossSectionCommand(Middle(e), bare, TerraformContext.Game);
            rebuild.Apply(Em, 1);
            Assert.That(rebuild.Applied, Is.False);
            Assert.That(rebuild.Reason, Does.Contain("gas main"));
            Assert.That(Section(e).Has(LaneType.Sidewalk), Is.True);

            // Lanes that leave the sidewalks alone are as on any tunnel.
            Assert.That(TunnelOperationsSystem.PlanLanes(Em, e, street, Narrower(street), TerraformContext.Game).Problem, Is.Null);
        }

        [Test]
        public void LinesAreLaidFromTheTunnelsCardNotWithARebuildOrTheUtilityTool()
        {
            Entity e = Tunnel();
            CrossSection street = Section(e);
            BoreLineSet carried = BoreLines.Of(street);
            BoreLine line = carried.Has(BoreLine.Fibre) ? BoreLine.Heating : BoreLine.Fibre;
            Assert.That(carried.Has(line), Is.False);
            CrossSection lined = BoreLines.With(street, line, true);

            // The lines alone: told where to go.
            var lay = new SetCrossSectionCommand(Middle(e), lined, TerraformContext.Game);
            lay.Apply(Em, 1);
            Assert.That(lay.Applied, Is.False);
            Assert.That(lay.Reason, Is.EqualTo(TunnelLaneChanges.LinesOnCard));

            // With other lanes: the lanes change, the lines stay.
            var both = new SetCrossSectionCommand(Middle(e), Narrower(lined), TerraformContext.Game);
            both.Apply(Em, 2);
            Assert.That(both.Applied, Is.True, both.Reason);
            Assert.That(BoreLines.Of(Section(e)), Is.EqualTo(carried), "no line was laid at a road's price");
            Assert.That(Section(e).Lanes[1].Width, Is.EqualTo(3f));

            (UtilityKind kind, ushort rating) = BoreLines.Module(line);
            Assert.That(TunnelOperationsSystem.LineToolRefusal(Em, e, new UndergroundModule(kind, rating, 0f, 0f)), Is.EqualTo(TunnelLaneChanges.LinesOnCard));
            Assert.That(TunnelOperationsSystem.LineToolRefusal(Em, Entity.Null, new UndergroundModule(kind, rating, 0f, 0f)), Is.Null);

            // The tunnel's card still lays it.
            TunnelOperationsSystem.Tunnel tunnel = TunnelOperationsSystem.TunnelOf(Em, e);
            Assert.That(TunnelOperationsSystem.SetLine(Em, tunnel, line, true, 0, TerraformContext.ScenarioEditor), Is.True);
            Assert.That(BoreLines.Of(Section(e)).Has(line), Is.True);

            NewWorld();
            Entity road = Tunnel(road: true);
            Assert.That(TunnelOperationsSystem.LineToolRefusal(Em, road, new UndergroundModule(kind, rating, 0f, 0f)), Is.Null, "a road on the ground takes its lines as before");
        }

        // ---- the save -----------------------------------------------------------

        [Test]
        public void TheBoresKeptAsDugAreSavedAndACityWithoutTunnelsLeavesTheSectionOut()
        {
            var sections = new Core.Saving.SaveSection[] { new RoadSaveSection(), new TunnelSaveSection(), new TunnelBoresSaveSection() };
            // No tunnel: nothing written, so the section is left out and the city saves as it did before.
            Tunnel(road: true);
            Assert.That(Core.Saving.WorldSaver.Capture(Em, sections, new List<string>()).Exists(c => c.Id == "core.tunnel-bores"), Is.False);

            NewWorld();
            Entity e = Tunnel();
            CrossSection street = Section(e);
            Assert.That(RoadNetworkEditor.SetCrossSection(Em, e, Narrower(street), TerraformContext.ScenarioEditor, out _, out _), Is.True);
            TunnelDugBore dug = How(e).Dug;
            Assert.That(dug.Kept, Is.True);
            Assert.That(dug.Rule, Is.EqualTo(TunnelDugRule.Today));
            float width = Width(e);
            using (var other = new World("Tunnel Lanes Load World"))
            {
                List<Core.Saving.SaveChunk> saved = Core.Saving.WorldSaver.Capture(Em, sections, new List<string>());
                Assert.That(saved.Exists(c => c.Id == "core.tunnel-bores"), Is.True);
                Core.Saving.WorldSaver.Restore(other.EntityManager, saved, sections, new List<string>());
                using EntityQuery loaded = other.EntityManager.CreateEntityQuery(typeof(RoadTunnel), typeof(RoadSegment));
                using NativeArray<Entity> after = loaded.ToEntityArray(Allocator.Temp);
                Assert.That(after.Length, Is.EqualTo(1));
                RoadTunnel how = other.EntityManager.GetComponentData<RoadTunnel>(after[0]);
                Assert.That(how.Dug.Pinned, Is.False);
                Assert.That(how.Dug.Bores, Is.EqualTo(dug.Bores));
                Assert.That(how.Dug.InnerWidth, Is.EqualTo(dug.InnerWidth));
                Assert.That(how.Dug.OuterHeight, Is.EqualTo(dug.OuterHeight));
                Assert.That(how.Dug.BoreSpacing, Is.EqualTo(dug.BoreSpacing));
                Assert.That(UndergroundTunnels.SectionOf(SegmentCrossSection.Read(other.EntityManager, after[0]), how, Length).InnerWidth, Is.EqualTo(width).Within(1e-3f));
            }
        }

        // ---- tunnels from before every strip counted (#1744) ---------------------

        /// <summary>The one tunnel of a world that was loaded.</summary>
        static RoadTunnel Loaded(World world, out CrossSection section)
        {
            using EntityQuery loaded = world.EntityManager.CreateEntityQuery(typeof(RoadTunnel), typeof(RoadSegment));
            using NativeArray<Entity> after = loaded.ToEntityArray(Allocator.Temp);
            Assert.That(after.Length, Is.EqualTo(1));
            section = SegmentCrossSection.Read(world.EntityManager, after[0]);
            return world.EntityManager.GetComponentData<RoadTunnel>(after[0]);
        }

        [Test]
        public void ATunnelFromASaveMadeBeforeEveryStripCountedStaysAsItWasDug()
        {
            Entity e = Tunnel(RoadPresets.LocalStreetParking);
            RoadTunnel built = How(e);
            CrossSection parking = Section(e);
            float today = Width(e);
            // What the rule of then gave it: its lanes and its sidewalks, without the parking between them.
            float then = UndergroundTunnels.SectionOf(parking, built.Method, built.Layout, Length, DigClass.Soil, built.Form, sidewalks: true, rule: TunnelDugRule.BeforeStrips).InnerWidth;
            Assert.That(today - then, Is.EqualTo(2 * 2.2f).Within(0.051f));

            var sections = new Core.Saving.SaveSection[] { new RoadSaveSection(), new TunnelSaveSection(), new TunnelBoresSaveSection() };
            var before = new Core.Saving.SaveSection[] { new RoadSaveSection(), new TunnelSaveSection() };

            // A save from before the section: the tunnel is marked, and has the bore it was dug with.
            using (var other = new World("Tunnel Lanes Old Save World"))
            {
                Core.Saving.WorldSaver.Restore(other.EntityManager, Core.Saving.WorldSaver.Capture(Em, before, new List<string>()), sections, new List<string>());
                RoadTunnel how = Loaded(other, out CrossSection section);
                Assert.That(how.Dug.Pinned, Is.True);
                Assert.That(how.Dug.Rule, Is.EqualTo(TunnelDugRule.BeforeStrips));
                Assert.That(how.Dug.Kept, Is.False, "no sizes: worked out from its lanes by the rule of then");
                Assert.That(UndergroundTunnels.SectionOf(section, how, Length).InnerWidth, Is.EqualTo(then).Within(1e-3f), "not the wider bore of today's rule");

                // Saved again and loaded again, it is still so: the mark is in the save.
                List<Core.Saving.SaveChunk> again = Core.Saving.WorldSaver.Capture(other.EntityManager, sections, new List<string>());
                Assert.That(again.Exists(c => c.Id == "core.tunnel-bores"), Is.True);
                using var third = new World("Tunnel Lanes Second Load World");
                Core.Saving.WorldSaver.Restore(third.EntityManager, again, sections, new List<string>());
                RoadTunnel twice = Loaded(third, out section);
                Assert.That(twice.Dug.Pinned, Is.True);
                Assert.That(UndergroundTunnels.SectionOf(section, twice, Length).InnerWidth, Is.EqualTo(then).Within(1e-3f));
            }

            // A tunnel built by today's rule and saved with it is not marked: the section is in its save, without an entry.
            using (var other = new World("Tunnel Lanes New Save World"))
            {
                List<Core.Saving.SaveChunk> saved = Core.Saving.WorldSaver.Capture(Em, sections, new List<string>());
                Assert.That(saved.Exists(c => c.Id == "core.tunnel-bores"), Is.True, "written by every city with a tunnel");
                Core.Saving.WorldSaver.Restore(other.EntityManager, saved, sections, new List<string>());
                RoadTunnel how = Loaded(other, out CrossSection section);
                Assert.That(how.Dug.Pinned, Is.False);
                Assert.That(how.Dug.Kept, Is.False);
                Assert.That(UndergroundTunnels.SectionOf(section, how, Length).InnerWidth, Is.EqualTo(today).Within(1e-3f), "the bore dug for every strip");
            }
        }

        [Test]
        public void ATunnelDugBeforeIsNotBilledAndLaterWorksStartAtItsBore()
        {
            Entity e = Tunnel(RoadPresets.LocalStreetParking);
            CrossSection parking = Section(e);
            float today = Width(e);
            long upkeepToday = Upkeep(e, TunnelOperationsSystem.TunnelOf(Em, e));
            Assert.That(UndergroundTunnels.PinAsDugBefore(Em), Is.EqualTo(1));
            float then = Width(e);
            Assert.That(today - then, Is.EqualTo(2 * 2.2f).Within(0.051f), "the bore of the rule of then");
            Assert.That(Upkeep(e, TunnelOperationsSystem.TunnelOf(Em, e)), Is.LessThan(upkeepToday), "kept up as the narrower bore it is");

            // Paint and surfaces are nothing of the tunnel's, as ever.
            Assert.That(TunnelOperationsSystem.PlanLanes(Em, e, parking, parking, TerraformContext.Game).InTunnel, Is.False);

            // Narrower lanes: an ordinary rebuild, though today's rule would give them more than the bore that is dug.
            CrossSection narrow = Narrower(parking, 3f);
            TunnelLanePlan plan = TunnelOperationsSystem.PlanLanes(Em, e, parking, narrow, TerraformContext.Game);
            Assert.That(plan.Problem, Is.Null);
            Assert.That(plan.Works, Is.False);
            Assert.That(plan.Cents, Is.EqualTo(0), "nothing is billed");
            Assert.That(RoadNetworkEditor.SetCrossSection(Em, e, narrow, TerraformContext.Game, out _, out _), Is.True);
            Assert.That(Width(e), Is.EqualTo(then).Within(1e-3f), "as it was dug");
            Assert.That(How(e).Dug.Pinned, Is.True);
            Assert.That(Em.GetComponentData<RoadWorks>(e).Kind, Is.EqualTo(RoadWorksKind.Rebuild));

            // A cycle lane each way beside the parking needs more than it holds: tunnel works, from the bore as dug.
            CrossSection cycle = With(narrow, lanes =>
            {
                lanes.Insert(1, new LaneSpec(LaneType.Biking, LaneDirection.Backward, 1.5f));
                lanes.Insert(lanes.Count - 1, new LaneSpec(LaneType.Biking, LaneDirection.Forward, 1.5f));
            });
            plan = TunnelOperationsSystem.PlanLanes(Em, e, narrow, cycle, TerraformContext.ScenarioEditor);
            Assert.That(plan.Problem, Is.Null);
            Assert.That(plan.Works, Is.True);
            RoadTunnel fresh = How(e);
            fresh.Dug = default;
            float needed = UndergroundTunnels.SectionOf(cycle, fresh, Length).InnerWidth;
            Assert.That(needed, Is.GreaterThan(then + 4f));
            Assert.That(RoadNetworkEditor.SetCrossSection(Em, e, cycle, TerraformContext.ScenarioEditor, out _, out _), Is.True);
            Assert.That(How(e).Dug.Pinned, Is.False, "after the works it is as any other tunnel");
            Assert.That(Width(e), Is.EqualTo(needed).Within(1e-3f), "wide enough for every strip it carries");
        }

        /// <summary>A segment's upkeep a year once the tunnel's figures are worked out again, cents.</summary>
        long Upkeep(Entity e, TunnelOperationsSystem.Tunnel tunnel)
        {
            Assert.That(tunnel, Is.Not.Null);
            TunnelOperationsSystem.FollowLanes(Em, tunnel, TunnelRules.Current);
            return How(e).UpkeepPerYearCents;
        }

        // ---- the bore as drawn (#1744) ------------------------------------------

        [Test]
        public void TheBoreIsDugForEveryStripItCarries()
        {
            Entity e = Tunnel();
            RoadTunnel how = How(e), none = how;
            none.Sidewalks = TunnelSidewalks.None;
            CrossSection street = RoadPresets.Get(RoadPresets.LocalStreet), parking = RoadPresets.Get(RoadPresets.LocalStreetParking);

            // With its sidewalks: the parking between them and the lanes is inside.
            float plain = UndergroundTunnels.SectionOf(street, how, Length).InnerWidth, parked = UndergroundTunnels.SectionOf(parking, how, Length).InnerWidth;
            Assert.That(parked - plain, Is.EqualTo(2 * 2.2f - 2 * 0.25f).Within(0.05f), "two parking strips more, two lanes a little narrower");

            // Without them: the parking ends at the mouth with the sidewalk, outside the last lane.
            Assert.That(UndergroundTunnels.SectionOf(parking, none, Length).InnerWidth, Is.LessThan(parked - 4f));

            // A cycle lane between the lanes and the kerb is carried whatever the sidewalks.
            CrossSection cycle = With(street, lanes =>
            {
                lanes.Insert(1, new LaneSpec(LaneType.Biking, LaneDirection.Backward, 1.5f));
                lanes.Insert(4, new LaneSpec(LaneType.Biking, LaneDirection.Forward, 1.5f));
            });
            Assert.That(UndergroundTunnels.SectionOf(cycle, none, Length).InnerWidth - UndergroundTunnels.SectionOf(street, none, Length).InnerWidth, Is.EqualTo(3f).Within(0.05f));
            Assert.That(UndergroundTunnels.LanesOnly(cycle, how.Method, how.Layout, Length, DigClass.Soil).InnerWidth,
                Is.EqualTo(UndergroundTunnels.SectionOf(street, none, Length).InnerWidth).Within(1e-3f), "the lanes alone: what the upkeep's share is measured from");
        }
    }
}
