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
    /// lines it carries, and the save. And a separate path keeps to walking and cycling (#1759).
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

        static CrossSection With(CrossSection section, System.Action<List<LaneSpec>> edit)
        {
            CrossSection copy = section.Clone();
            edit(copy.Lanes);
            Assert.That(copy.Validate(), Is.Empty);
            return copy;
        }

        /// <summary>The street with its two traffic lanes 3 m wide, not 3.5 m.</summary>
        static CrossSection Narrower(CrossSection street) => With(street, lanes =>
        {
            for (int i = 0; i < lanes.Count; i++)
            {
                LaneSpec lane = lanes[i];
                if (lane.Type != LaneType.Driving) continue;
                lane.Width = 3f;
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

        // ---- the lines it carries -----------------------------------------------

        [Test]
        public void AGasMainUnderASidewalkKeepsTheSidewalk()
        {
            Entity e = Tunnel();
            TunnelOperationsSystem.Tunnel tunnel = TunnelOperationsSystem.TunnelOf(Em, e);
            Assert.That(TunnelOperationsSystem.SetLine(Em, tunnel, BoreLine.Gas, true, 0, TerraformContext.ScenarioEditor), Is.True);
            CrossSection street = Section(e);
            Assert.That(TunnelOperationsSystem.LinesUnderSidewalk(Em, TunnelOperationsSystem.TunnelOf(Em, e)), Is.EqualTo(BoreLineSet.Gas));

            CrossSection bare = With(street, lanes => lanes.RemoveAll(l => l.Type == LaneType.Sidewalk));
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
        public void TheBoresKeptAsDugAreSavedAndATunnelWithoutLeavesTheSectionOut()
        {
            Entity e = Tunnel();
            CrossSection street = Section(e);
            var sections = new Core.Saving.SaveSection[] { new RoadSaveSection(), new TunnelSaveSection(), new TunnelBoresSaveSection() };
            // Nothing kept: nothing written, so the section is left out and the city saves as it did before.
            Assert.That(How(e).Dug.Kept, Is.False);
            Assert.That(Core.Saving.WorldSaver.Capture(Em, sections, new List<string>()).Exists(c => c.Id == "core.tunnel-bores"), Is.False);

            Assert.That(RoadNetworkEditor.SetCrossSection(Em, e, Narrower(street), TerraformContext.ScenarioEditor, out _, out _), Is.True);
            TunnelDugBore dug = How(e).Dug;
            Assert.That(dug.Kept, Is.True);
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
                Assert.That(how.Dug.Bores, Is.EqualTo(dug.Bores));
                Assert.That(how.Dug.InnerWidth, Is.EqualTo(dug.InnerWidth));
                Assert.That(how.Dug.OuterHeight, Is.EqualTo(dug.OuterHeight));
                Assert.That(how.Dug.BoreSpacing, Is.EqualTo(dug.BoreSpacing));
                Assert.That(UndergroundTunnels.SectionOf(SegmentCrossSection.Read(other.EntityManager, after[0]), how, Length).InnerWidth, Is.EqualTo(width).Within(1e-3f));
            }

            // A save from before the section: the tunnel has the bores its lanes need.
            var before = new Core.Saving.SaveSection[] { new RoadSaveSection(), new TunnelSaveSection() };
            using (var other = new World("Tunnel Lanes Old Save World"))
            {
                Core.Saving.WorldSaver.Restore(other.EntityManager, Core.Saving.WorldSaver.Capture(Em, before, new List<string>()), sections, new List<string>());
                using EntityQuery loaded = other.EntityManager.CreateEntityQuery(typeof(RoadTunnel));
                using NativeArray<RoadTunnel> after = loaded.ToComponentDataArray<RoadTunnel>(Allocator.Temp);
                Assert.That(after.Length, Is.EqualTo(1));
                Assert.That(after[0].Dug.Kept, Is.False);
            }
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
