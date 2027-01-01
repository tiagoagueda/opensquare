using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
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
    /// <summary>Sidewalks in a road tunnel of a city (#1744): its bores, who walks through, changing it at a price, and the save.</summary>
    public class TunnelSidewalksEcsTests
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
        EntityManager Em => m_World.EntityManager;
        static readonly long Start = GameCalendar.ToMilliseconds(2027, 3, 10, 0);

        [SetUp]
        public void SetUp()
        {
            m_World = new World("Tunnel Sidewalks Test World");
            TunnelOperationsSession.Reset();
        }

        [TearDown]
        public void TearDown()
        {
            MapSession.Close();
            TunnelOperationsSession.Reset();
            m_World.Dispose();
        }

        /// <summary>A finished tunnel of a local street dug from the surface, on a flat map with a clock.</summary>
        Entity Tunnel(TunnelSidewalks sidewalks, string preset = RoadPresets.LocalStreet)
        {
            MapSession.Open(new TerrainMap(MapDefinition.Create(4096f, 4096f, 8f), new Flat()), "Flat");
            Entity clock = Em.CreateEntity(typeof(SimClock));
            Em.SetComponentData(clock, SimClock.Create(7, Start));
            RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(-Length * 0.5f, 40, 0), new float3(Length * 0.5f, 40, 0)), RoadPresets.Get(preset),
                RoadVerticalMode.FollowTerrain, TerraformContext.ScenarioEditor, out _, out _);
            using EntityQuery q = Em.CreateEntityQuery(typeof(RoadSegment));
            using NativeArray<Entity> all = q.ToEntityArray(Allocator.Temp);
            Assert.That(all.Length, Is.EqualTo(1));
            RoadSegment s = Em.GetComponentData<RoadSegment>(all[0]);
            s.Vertical = RoadVerticalMode.ConstantSlopeTunnel;
            Em.SetComponentData(all[0], s);
            Em.AddComponentData(all[0], new RoadTunnel { Method = DigMethod.CutAndCover, Layout = TunnelLayout.SingleBore, Stretch = true, Sidewalks = sidewalks });
            return all[0];
        }

        RoadTunnel How(Entity e) => Em.GetComponentData<RoadTunnel>(e);

        [Test]
        public void ATunnelWithItsRoadsSidewalksHasWiderBoresAndOneWithoutOrFromBeforeHasThemAsDug()
        {
            Entity e = Tunnel(TunnelSidewalks.AsRoad);
            CrossSection street = SegmentCrossSection.Read(Em, e);
            Assert.That(UndergroundTunnels.HasSidewalks(street), Is.True);
            RoadTunnel how = How(e), none = how, before = how;
            none.Sidewalks = TunnelSidewalks.None;
            before.Sidewalks = TunnelSidewalks.Unchosen;
            TunnelSection wide = UndergroundTunnels.SectionOf(street, how, Length), narrow = UndergroundTunnels.SectionOf(street, none, Length);
            Assert.That(wide.InnerWidth, Is.GreaterThan(narrow.InnerWidth + 2f), "2.5 m sidewalks in place of 1 m walkways");
            Assert.That(UndergroundTunnels.SectionOf(street, before, Length).InnerWidth, Is.EqualTo(narrow.InnerWidth), "a saved tunnel keeps the bore it was dug with");
            Assert.That(UndergroundTunnels.SectionOf(RoadPresets.Get(RoadPresets.RuralRoad), how, Length).InnerWidth,
                Is.EqualTo(UndergroundTunnels.SectionOf(RoadPresets.Get(RoadPresets.RuralRoad), none, Length).InnerWidth), "a road without sidewalks has nothing to keep");
        }

        [Test]
        public void OnlyATunnelWithoutSidewalksIsClosedToPeopleOnFoot()
        {
            Entity e = Tunnel(TunnelSidewalks.None);
            CrossSection street = SegmentCrossSection.Read(Em, e);
            Assert.That(UndergroundTunnels.SidewalksClosed(Em, e, street), Is.True);
            RoadTunnel how = How(e);
            how.Sidewalks = TunnelSidewalks.AsRoad;
            Em.SetComponentData(e, how);
            Assert.That(UndergroundTunnels.SidewalksClosed(Em, e, street), Is.False);
            how.Sidewalks = TunnelSidewalks.Unchosen;
            Em.SetComponentData(e, how);
            Assert.That(UndergroundTunnels.SidewalksClosed(Em, e, street), Is.False, "people kept walking through a tunnel from before the choice");
            Em.RemoveComponent<RoadTunnel>(e);
            Assert.That(UndergroundTunnels.SidewalksClosed(Em, e, street), Is.False, "not a tunnel");
        }

        [Test]
        public void TakingTheSidewalksOutAndPuttingThemBackIsPricedAndDone()
        {
            Entity e = Tunnel(TunnelSidewalks.AsRoad);
            var rules = new TunnelRules();
            TunnelOperationsSystem.Tunnel tunnel = TunnelOperationsSystem.TunnelOf(Em, e);
            Assert.That(TunnelOperationsSystem.HasSidewalks(Em, tunnel), Is.True);
            Assert.That(TunnelOperationsSystem.SidewalksKept(Em, tunnel), Is.True);
            Assert.That(TunnelOperationsSystem.PriceSidewalks(Em, tunnel, true, rules, out _, out _), Is.Not.Null, "it has them already");
            Assert.That(TunnelOperationsSystem.PriceSidewalks(Em, tunnel, false, rules, out long closing, out int closingDays), Is.Null);
            Assert.That(closing, Is.GreaterThan(0));
            Assert.That(closingDays, Is.GreaterThan(0));

            TunnelOperationsSystem.SetSidewalks(Em, tunnel, false, 0);
            Assert.That(How(e).Sidewalks, Is.EqualTo(TunnelSidewalks.None));
            tunnel = TunnelOperationsSystem.TunnelOf(Em, e);
            Assert.That(TunnelOperationsSystem.SidewalksKept(Em, tunnel), Is.False);
            Assert.That(TunnelOperationsSystem.PriceSidewalks(Em, tunnel, false, rules, out _, out _), Is.Not.Null, "it has none already");
            Assert.That(TunnelOperationsSystem.PriceSidewalks(Em, tunnel, true, rules, out long opening, out int openingDays), Is.Null);
            Assert.That(opening, Is.GreaterThan(closing), "the bores are widened as well");
            Assert.That(openingDays, Is.GreaterThan(0));

            TunnelOperationsSystem.SetSidewalks(Em, tunnel, true, 0);
            Assert.That(How(e).Sidewalks, Is.EqualTo(TunnelSidewalks.AsRoad));
        }

        [Test]
        public void TheDaysOfSidewalkWorksFollowTheConstructionSpeed()
        {
            GameSetup before = GameSetup.Current;
            try
            {
                GameSetup.Current = new GameSetup();
                Entity e = Tunnel(TunnelSidewalks.AsRoad);
                var rules = new TunnelRules();
                TunnelOperationsSystem.Tunnel tunnel = TunnelOperationsSystem.TunnelOf(Em, e);
                Assert.That(TunnelOperationsSystem.PriceSidewalks(Em, tunnel, false, rules, out long cents, out int days), Is.Null);
                Assert.That(days, Is.GreaterThan(0), "at realistic construction speed");

                // The instant-construction cheat: no days, nothing closes.
                GameSetup.Current.Cheats = Cheats.InstantConstruction;
                Assert.That(TunnelOperationsSystem.PriceSidewalks(Em, tunnel, false, rules, out long cheated, out int none), Is.Null);
                Assert.That((cheated, none), Is.EqualTo((cents, 0)));
                GameSetup.Current.Cheats = Cheats.None;

                // Faster building: fewer days, the same price, and the tunnel is closed for the days shown.
                GameSetup.Current.ConstructionSpeed = ConstructionSpeed.Brisk;
                Assert.That(TunnelOperationsSystem.PriceSidewalks(Em, tunnel, false, rules, out long briskCents, out int brisk), Is.Null);
                Assert.That(briskCents, Is.EqualTo(cents), "the price does not follow it");
                Assert.That(brisk, Is.EqualTo(ConstructionSpeeds.Days(days, ConstructionSpeed.Brisk)));
                Assert.That(brisk, Is.LessThanOrEqualTo(days));
                TunnelOperationsSystem.SetSidewalks(Em, tunnel, false, brisk);
                Assert.That(Em.HasComponent<RoadWorks>(e), Is.True);
                Assert.That(Em.GetComponentData<RoadWorks>(e).Days, Is.EqualTo(brisk));
            }
            finally
            {
                GameSetup.Current = before;
            }
        }

        [Test]
        public void AGasMainLiesUnderTheSidewalksAndTheyStayUntilItIsTakenOut()
        {
            Entity e = Tunnel(TunnelSidewalks.AsRoad);
            var rules = new TunnelRules();
            TunnelOperationsSystem.Tunnel tunnel = TunnelOperationsSystem.TunnelOf(Em, e);
            BoreLineSite site = TunnelOperationsSystem.LineSite(Em, tunnel);
            Assert.That(site.SidewalkLeft, Is.EqualTo(2.5f).Within(0.01f), "a local street's sidewalks");
            Assert.That(site.SidewalkRight, Is.EqualTo(2.5f).Within(0.01f));
            Assert.That(BoreLines.Room(site, rules.Lines).Apart, Is.False, "one bore: no gallery, no service bore");

            // Dearer than in a service bore, on top of what laying it later costs.
            Assert.That(TunnelOperationsSystem.PriceLine(Em, tunnel, BoreLine.Gas, true, rules, out long gas, out _), Is.Null);
            long lay = BoreLines.LayCents(SegmentCrossSection.Read(Em, e), BoreLine.Gas, Em.GetComponentData<RoadSegment>(e).Length);
            Assert.That(gas, Is.EqualTo((long)System.Math.Round(lay * 1.5 * 1.5)));
            Assert.That(TunnelOperationsSystem.LineUnderSidewalk(Em, tunnel, BoreLine.Gas), Is.True, "where it would lie");
            Assert.That(TunnelOperationsSystem.LinesUnderSidewalk(Em, tunnel), Is.EqualTo(BoreLineSet.None), "nothing lies there yet");

            Assert.That(TunnelOperationsSystem.SetLine(Em, tunnel, BoreLine.Gas, true, 0, TerraformContext.ScenarioEditor), Is.True);
            tunnel = TunnelOperationsSystem.TunnelOf(Em, e);
            Assert.That(TunnelOperationsSystem.LinesUnderSidewalk(Em, tunnel), Is.EqualTo(BoreLineSet.Gas));
            Assert.That(BoreLines.MajorFireFactor(TunnelOperationsSystem.LinesOf(Em, tunnel), TunnelOperationsSystem.LineSite(Em, tunnel), rules.Lines), Is.GreaterThan(1.0));

            // The price preview says why, and the command refuses.
            Assert.That(TunnelOperationsSystem.PriceSidewalks(Em, tunnel, false, rules, out long cents, out int days), Does.Contain("gas main").And.Contain("first"));
            var take = new Commands.SetTunnelSidewalksCommand(Em.GetComponentData<RoadSegment>(e).Curve.Position(0.5f), false);
            take.Apply(Em, 1);
            Assert.That(take.Applied, Is.False);
            Assert.That(take.Refusal, Does.Contain("gas main"));
            Assert.That(How(e).Sidewalks, Is.EqualTo(TunnelSidewalks.AsRoad));
            Assert.That(Em.HasComponent<RoadWorks>(e), Is.False, "nothing was started");

            // The grid's cable lies under the other sidewalk; then two lines hold the sidewalks.
            Assert.That(TunnelOperationsSystem.PriceLine(Em, tunnel, BoreLine.Transmission, true, rules, out long grid, out _), Is.Null);
            Assert.That(grid, Is.EqualTo((long)System.Math.Round(BoreLines.LayCents(SegmentCrossSection.Read(Em, e), BoreLine.Transmission, Em.GetComponentData<RoadSegment>(e).Length) * 1.5)),
                "no dearer under a sidewalk");
            Assert.That(TunnelOperationsSystem.SetLine(Em, tunnel, BoreLine.Transmission, true, 0, TerraformContext.ScenarioEditor), Is.True);
            tunnel = TunnelOperationsSystem.TunnelOf(Em, e);
            Assert.That(TunnelOperationsSystem.LinesUnderSidewalk(Em, tunnel), Is.EqualTo(BoreLineSet.Gas | BoreLineSet.Transmission));
            Assert.That(TunnelOperationsSystem.PriceSidewalks(Em, tunnel, false, rules, out _, out _), Does.Contain("lines"));

            // Taken out, the sidewalks can go.
            Assert.That(TunnelOperationsSystem.SetLine(Em, tunnel, BoreLine.Gas, false, 0, TerraformContext.ScenarioEditor), Is.True);
            Assert.That(TunnelOperationsSystem.SetLine(Em, tunnel, BoreLine.Transmission, false, 0, TerraformContext.ScenarioEditor), Is.True);
            tunnel = TunnelOperationsSystem.TunnelOf(Em, e);
            Assert.That(TunnelOperationsSystem.PriceSidewalks(Em, tunnel, false, rules, out cents, out days), Is.Null);
            Assert.That(cents, Is.GreaterThan(0));
        }

        [Test]
        public void ATunnelWithoutRaisedSidewalksRefusesGasAndTheGridsCable()
        {
            foreach (TunnelSidewalks built in new[] { TunnelSidewalks.None, TunnelSidewalks.Unchosen })
            {
                Entity e = Tunnel(built);
                TunnelOperationsSystem.Tunnel tunnel = TunnelOperationsSystem.TunnelOf(Em, e);
                BoreLineSite site = TunnelOperationsSystem.LineSite(Em, tunnel);
                Assert.That(site.SidewalkLeft + site.SidewalkRight, Is.EqualTo(0f), built + ": its bore has no room for them");
                foreach (BoreLine line in new[] { BoreLine.Gas, BoreLine.Transmission })
                {
                    Assert.That(TunnelOperationsSystem.PriceLine(Em, tunnel, line, true, new TunnelRules(), out _, out _), Does.Contain("road tunnel with sidewalks"), built + " " + line);
                }

                Assert.That(TunnelOperationsSystem.PriceLine(Em, tunnel, BoreLine.Water, true, new TunnelRules(), out _, out _), Is.Null, built + ": water lies in the bore");
                MapSession.Close();
                m_World.Dispose();
                m_World = new World("Tunnel Sidewalks Test World");
            }

            // Nor a road that has no sidewalks, however its tunnel was built.
            Entity rural = Tunnel(TunnelSidewalks.AsRoad, RoadPresets.RuralRoad);
            Assert.That(TunnelOperationsSystem.PriceLine(Em, TunnelOperationsSystem.TunnelOf(Em, rural), BoreLine.Gas, true, new TunnelRules(), out _, out _), Does.Contain("road tunnel with sidewalks"));
        }

        [Test]
        public void SidewalksPutBackIntoBoresKeptAsDugAreARebuildOfTheStripsOnly()
        {
            Entity e = Tunnel(TunnelSidewalks.None);
            CrossSection street = SegmentCrossSection.Read(Em, e);
            RoadTunnel how = How(e);
            how.Method = DigMethod.TunnelBoring;
            Em.SetComponentData(e, how);
            // The bores the tunnel would have with its sidewalks: what stays where they are taken out and the bores kept.
            TunnelDugBore WithSidewalks(RoadTunnel built)
            {
                built.Dug = default;
                built.Sidewalks = TunnelSidewalks.AsRoad;
                return TunnelDugBore.Of(UndergroundTunnels.NeededBores(street, built, Length));
            }

            var rules = new TunnelRules();
            long strips = RoadCosts.Upgrade(TunnelSidewalkRules.Closed(street), street, Em.GetComponentData<RoadSegment>(e).Length).Total;
            long setUp = TunnelSidewalkRules.WidenSetupCents(DigMethod.TunnelBoring);
            Assert.That(setUp, Is.GreaterThan(0));

            // Bores that must grow for them: the ground beside the bore, the machine set up, and its days.
            Assert.That(TunnelOperationsSystem.PriceSidewalks(Em, TunnelOperationsSystem.TunnelOf(Em, e), true, rules, out long widening, out int wideningDays), Is.Null);
            Assert.That(widening, Is.GreaterThan(strips + setUp));

            // Bores dug for the sidewalks and kept when they were taken out (#1758): they hold them as they stand.
            how.Dug = WithSidewalks(how);
            Em.SetComponentData(e, how);
            Assert.That(how.Dug.Kept, Is.True);
            TunnelOperationsSystem.Tunnel tunnel = TunnelOperationsSystem.TunnelOf(Em, e);
            Assert.That(TunnelOperationsSystem.PriceSidewalks(Em, tunnel, true, rules, out long cents, out int days), Is.Null);
            Assert.That(cents, Is.EqualTo(strips), "the strips alone: nothing is dug and no machine is set up");
            Assert.That(days, Is.GreaterThan(0));
            Assert.That(days, Is.LessThan(wideningDays), "a rebuild's days, not a widening's");

            // A tube in the water cannot grow, but gets its sidewalks back where its bores hold them.
            how.Method = DigMethod.ImmersedTube;
            how.Dug = WithSidewalks(how);
            Em.SetComponentData(e, how);
            Assert.That(TunnelOperationsSystem.PriceSidewalks(Em, TunnelOperationsSystem.TunnelOf(Em, e), true, rules, out long tube, out _), Is.Null);
            Assert.That(tube, Is.EqualTo(strips));
            how.Dug = default;
            Em.SetComponentData(e, how);
            Assert.That(TunnelOperationsSystem.PriceSidewalks(Em, TunnelOperationsSystem.TunnelOf(Em, e), true, rules, out _, out _), Does.Contain("tube in the water"));
            how.Method = DigMethod.TunnelBoring;
            how.Dug = WithSidewalks(how);
            Em.SetComponentData(e, how);

            // The works are no widening: no dig method stands in the tunnel for lanes widened meanwhile.
            tunnel = TunnelOperationsSystem.TunnelOf(Em, e);
            TunnelOperationsSystem.SetSidewalks(Em, tunnel, true, days);
            Assert.That(How(e).Sidewalks, Is.EqualTo(TunnelSidewalks.AsRoad));
            Assert.That(Em.GetComponentData<RoadWorks>(e).Kind, Is.EqualTo(RoadWorksKind.TunnelMaintenance));
        }

        [Test]
        public void WorksThatWidenTheBoresForSidewalksAreAWidening()
        {
            Entity e = Tunnel(TunnelSidewalks.None);
            TunnelOperationsSystem.Tunnel tunnel = TunnelOperationsSystem.TunnelOf(Em, e);
            Assert.That(TunnelOperationsSystem.PriceSidewalks(Em, tunnel, true, new TunnelRules(), out _, out int days), Is.Null);
            Assert.That(days, Is.GreaterThan(0));
            TunnelOperationsSystem.SetSidewalks(Em, tunnel, true, days);
            Assert.That(Em.GetComponentData<RoadWorks>(e).Kind, Is.EqualTo(RoadWorksKind.TunnelWidening), "the bores are dug wider");

            // Taking them out digs nothing.
            MapSession.Close();
            m_World.Dispose();
            m_World = new World("Tunnel Sidewalks Test World");
            e = Tunnel(TunnelSidewalks.AsRoad);
            tunnel = TunnelOperationsSystem.TunnelOf(Em, e);
            Assert.That(TunnelOperationsSystem.PriceSidewalks(Em, tunnel, false, new TunnelRules(), out _, out days), Is.Null);
            TunnelOperationsSystem.SetSidewalks(Em, tunnel, false, days);
            Assert.That(Em.GetComponentData<RoadWorks>(e).Kind, Is.EqualTo(RoadWorksKind.TunnelMaintenance));
        }

        [Test]
        public void WideningForSidewalksIsCheckedBelowGroundAsWideningForLanesIs()
        {
            Entity e = Tunnel(TunnelSidewalks.None);
            var rules = new TunnelRules();
            CrossSection street = SegmentCrossSection.Read(Em, e);
            RoadTunnel how = How(e), with = how;
            with.Sidewalks = TunnelSidewalks.AsRoad;
            TunnelSection narrow = UndergroundTunnels.SectionOf(street, how, Length), wide = UndergroundTunnels.SectionOf(street, with, Length);
            Assert.That(wide.TotalWidth, Is.GreaterThan(narrow.TotalWidth + 2f));
            float3 middle = Em.GetComponentData<RoadSegment>(e).Curve.Position(0.5f);
            Assert.That(TunnelOperationsSystem.PriceSidewalks(Em, TunnelOperationsSystem.TunnelOf(Em, e), true, rules, out long clear, out int clearDays), Is.Null);
            Assert.That(clear, Is.GreaterThan(0));

            // An underground car park on each side, its wall where the wider bore would be and clear of the one that stands.
            float wall = (narrow.TotalWidth + wide.TotalWidth) * 0.25f, level = 40f + wide.CentreAbove;
            var park = new UndergroundOwner(UndergroundKind.CarPark, 987654321);
            const string parks = "95 test car parks";
            UndergroundIndex.Register(parks, (em, into) =>
            {
                foreach (float side in new[] { -1f, 1f })
                {
                    float z = side * (wall + 5f);
                    into.Add(new UndergroundVolume(park, new System.Numerics.Vector3(-100f, level, z), new System.Numerics.Vector3(100f, level, z), 5f, 2f));
                }
            }, UndergroundKind.CarPark);
            try
            {
                Assert.That(TunnelOperationsSystem.PriceSidewalks(Em, TunnelOperationsSystem.TunnelOf(Em, e), true, rules, out long cents, out int days), Does.StartWith("Runs into"));
                Assert.That((cents, days), Is.EqualTo((0L, 0)), "nothing is shown for what cannot be");
                var put = new Commands.SetTunnelSidewalksCommand(middle, true);
                put.Apply(Em, 1);
                Assert.That(put.Applied, Is.False);
                Assert.That(put.Refusal, Does.StartWith("Runs into"));
                Assert.That(How(e).Sidewalks, Is.EqualTo(TunnelSidewalks.None));
                Assert.That(Em.HasComponent<RoadWorks>(e), Is.False, "nothing was started");
            }
            finally
            {
                UndergroundIndex.Unregister(parks);
            }

            // A water main of another street where the wider bore would be: moved, at its price.
            var main = new UndergroundOwner(UndergroundKind.UtilityLine, 987654321);
            const string mains = "95 test main";
            UndergroundIndex.Register(mains, (em, into) =>
                into.Add(new UndergroundVolume(main, new System.Numerics.Vector3(-50f, level, wall), new System.Numerics.Vector3(50f, level, wall), 0.2f, 0.2f)), UndergroundKind.UtilityLine);
            try
            {
                Assert.That(TunnelOperationsSystem.PriceSidewalks(Em, TunnelOperationsSystem.TunnelOf(Em, e), true, rules, out long moved, out int movedDays), Is.Null);
                Assert.That(moved - clear, Is.EqualTo((long)System.Math.Round(100f + 2f * ClashCheck.RelocateTransition) * ClashCheck.RelocatePerMetreCents), "100 m of main and the swing round at each end");
                Assert.That(movedDays, Is.EqualTo(clearDays));
            }
            finally
            {
                UndergroundIndex.Unregister(mains);
            }

            // A box shared with the line beside it cannot grow, nor one that meets other tunnels below ground: as for lanes.
            how.Form = TunnelForm.SharedBox;
            Em.SetComponentData(e, how);
            Assert.That(TunnelOperationsSystem.PriceSidewalks(Em, TunnelOperationsSystem.TunnelOf(Em, e), true, rules, out _, out _), Is.EqualTo(TunnelLaneChanges.SharedBox));
        }

        [Test]
        public void ATunnelFromBeforeTheChoiceIsWalkedThroughWithoutABill()
        {
            Entity e = Tunnel(TunnelSidewalks.Unchosen);
            var rules = new TunnelRules();
            TunnelOperationsSystem.Tunnel tunnel = TunnelOperationsSystem.TunnelOf(Em, e);
            Assert.That(TunnelOperationsSystem.SidewalksKept(Em, tunnel), Is.True);
            Assert.That(TunnelOperationsSystem.PriceSidewalks(Em, tunnel, true, rules, out long cents, out _), Is.Not.Null, "nothing to pay for what it has");
            Assert.That(cents, Is.EqualTo(0));
            Assert.That(TunnelOperationsSystem.PriceSidewalks(Em, tunnel, false, rules, out cents, out _), Is.Null, "they can be taken out");
            Assert.That(cents, Is.GreaterThan(0));
        }

        [Test]
        public void ARoadWithoutSidewalksHasNoChoice()
        {
            Entity e = Tunnel(TunnelSidewalks.AsRoad, RoadPresets.RuralRoad);
            TunnelOperationsSystem.Tunnel tunnel = TunnelOperationsSystem.TunnelOf(Em, e);
            Assert.That(TunnelOperationsSystem.HasSidewalks(Em, tunnel), Is.False);
            Assert.That(TunnelOperationsSystem.PriceSidewalks(Em, tunnel, false, new TunnelRules(), out long cents, out int days), Is.Not.Null);
            Assert.That(cents, Is.EqualTo(0));
            Assert.That(days, Is.EqualTo(0));
            Assert.That(UndergroundTunnels.SidewalksClosed(Em, e, SegmentCrossSection.Read(Em, e)), Is.False);
        }

        [Test]
        public void TheChoiceIsSavedWithTheTunnel()
        {
            foreach (TunnelSidewalks choice in new[] { TunnelSidewalks.None, TunnelSidewalks.AsRoad, TunnelSidewalks.Unchosen })
            {
                Entity e = Tunnel(TunnelSidewalks.AsRoad);
                RoadTunnel how = How(e);
                how.Sidewalks = choice;
                Em.SetComponentData(e, how);
                var sections = new Core.Saving.SaveSection[] { new RoadSaveSection(), new TunnelSaveSection() };
                using (var other = new World("Tunnel Sidewalks Load World"))
                {
                    Core.Saving.WorldSaver.Restore(other.EntityManager, Core.Saving.WorldSaver.Capture(Em, sections, new List<string>()), sections, new List<string>());
                    using EntityQuery loaded = other.EntityManager.CreateEntityQuery(typeof(RoadTunnel));
                    using NativeArray<RoadTunnel> after = loaded.ToComponentDataArray<RoadTunnel>(Allocator.Temp);
                    Assert.That(after.Length, Is.EqualTo(1), choice.ToString());
                    Assert.That(after[0].Sidewalks, Is.EqualTo(choice), choice.ToString());
                }

                // The next round starts in an empty world.
                MapSession.Close();
                m_World.Dispose();
                m_World = new World("Tunnel Sidewalks Test World");
            }
        }
    }
}
