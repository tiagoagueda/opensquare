using System;
using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Shipping;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Underground;
using OpenSquare.Core.Utilities;
using OpenSquare.Core.Zoning;
using OpenSquare.Simulation.Shipping;
using OpenSquare.Simulation.Transport;
using OpenSquare.Simulation.Underground;
using OpenSquare.Simulation.Utilities;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// A funicular, both kinds of monorail and a canal dug through a hill in a city (#1763): from open ground, down a cutting,
    /// at one end, and straight out of a cliff at the other; then changed while they stand.
    /// </summary>
    public class LineTunnelEcsTests
    {
        sealed class Shape : IHeightSource
        {
            readonly Func<float, float> m_Height;

            public Shape(Func<float, float> height) => m_Height = height;

            public void FillTile(in MapDefinition map, TileKey key, float[] heights)
            {
                int step = 1 << key.Level;
                for (int j = 0; j < HeightTile.Size; j++)
                for (int i = 0; i < HeightTile.Size; i++)
                {
                    int gi = math.min(((key.X << HeightTile.Shift) + i) * step, map.SamplesX - 1);
                    heights[(j << HeightTile.Shift) + i] = m_Height(map.Min.x + gi * map.CellSize);
                }
            }

            public void Dispose()
            {
            }
        }

        /// <summary>Still water at 40 m wherever the ground is below it.</summary>
        sealed class Pools : IWaterSource
        {
            public void FillTile(TerrainMap map, TileKey key, float[] surface)
            {
                HeightTile ground = map.GetBaseTile(key.Level, key.X, key.Z);
                for (int i = 0; i < surface.Length; i++) surface[i] = ground[i & HeightTile.Mask, i >> HeightTile.Shift] < 39.9f ? 40f : float.NaN;
            }

            public void Dispose()
            {
            }
        }

        World m_World;
        Entity m_Clock;
        EntityManager Em => m_World.EntityManager;
        static readonly long Start = GameCalendar.ToMilliseconds(2027, 3, 10, 0);

        [SetUp]
        public void SetUp()
        {
            m_World = new World("Line Tunnel Test World");
            m_Clock = Em.CreateEntity(typeof(SimClock));
            Em.SetComponentData(m_Clock, SimClock.Create(7, Start));
        }

        [TearDown]
        public void TearDown()
        {
            MapSession.Close();
            m_World.Dispose();
        }

        static void Open(Func<float, float> height, IWaterSource water = null) =>
            MapSession.Open(new TerrainMap(MapDefinition.Create(4096f, 1024f, 4f), new Shape(height), water), "Hill");

        /// <summary>Open ground at 40 m, a slope up to a plateau at 110 m, and a cliff at x = 400.</summary>
        static float Hill(float x) => x < -600f ? 40f : x < -100f ? 40f + (x + 600f) * 0.14f : x < 400f ? 110f : x < 404f ? 110f - (x - 400f) * 17.5f : 40f;

        /// <summary>For a line climbing 28 in 100 from (-100, 40) to (330, 160): a slope a little steeper than it, a hill, and a cliff at x = 292.</summary>
        static float Climb(float x) => x < -100f ? 40f : x < 0f ? 40f + (x + 100f) * 0.36f : x < 292f ? 76f + x * 0.55f : math.min(160f, 40f + (x + 100f) * 120f / 430f);

        static readonly LineTunnelWish Picked = new LineTunnelWish { PortalStart = TunnelPortalKind.Sloped, PortalEnd = TunnelPortalKind.CliffFace };

        /// <summary>One tunnel, with the picked entrances; the way to its first dug down, the ground before its second as it was.</summary>
        LineTunnels.Tunnel OpensBothWays(Entity line, Func<float, float> before)
        {
            List<LineTunnels.Tunnel> all = LineTunnels.TunnelsOf(Em, line);
            Assert.That(all.Count, Is.EqualTo(1));
            LineTunnels.Tunnel t = all[0];
            Assert.That(t.PortalA, Is.EqualTo(TunnelPortalKind.Sloped));
            Assert.That(t.PortalB, Is.EqualTo(TunnelPortalKind.CliffFace));
            float cut = t.A.x - 12f, cliff = t.B.x + 16f;
            Assert.That(MapSession.GroundHeight(cut, t.A.z), Is.LessThan(before(cut) - 1f), "a cutting leads down to it");
            Assert.That(MapSession.GroundHeight(cliff, t.B.z), Is.EqualTo(before(cliff)).Within(1.5f), "it comes straight out of the cliff");
            Assert.That(MapSession.GroundHeight((t.A.x + t.B.x) * 0.5f, t.A.z), Is.EqualTo(before((t.A.x + t.B.x) * 0.5f)).Within(0.1f), "the hill over it stays");
            return t;
        }

        Entity Funicular(LineTunnelWish wish, bool editor = true)
        {
            Open(Climb);
            Entity line = FunicularLines.Place(Em, Funiculars.Type("funicular.hill"), new float3(-100, 0, 0), new float3(330, 0, 0), null, new FunicularDig { Tunnel = true }, wish, 0, editor,
                out string reason, out _);
            Assert.That(reason, Is.Null);
            return line;
        }

        [Test]
        public void AFunicularGoesInByACuttingAndComesOutOfACliff() => OpensBothWays(Funicular(Picked), Climb);

        [Test]
        public void TheEstimateOfAFunicularHasItsCuttingsAndWallsInIt([Values(false, true)] bool walls)
        {
            FunicularType type = Funiculars.Type("funicular.hill");
            var dig = new FunicularDig { Tunnel = true, BottomDepth = 5f, TopDepth = 5f };
            var wish = new LineTunnelWish { Walls = walls };
            var from = new float3(-150, 0, 0);
            var to = new float3(150, 0, 0);
            Open(x => 100f + 0.3f * x);
            long estimate = FunicularLines.CostCents(Em, type, from, to, null, dig, wish);
            Assert.That(FunicularLines.Check(Em, type, from, to, null, dig, wish, true, out FunicularProfile p, out _, out _, out _, out _), Is.Null);
            Assert.That(p.CuttingCents, Is.GreaterThan(0), "priced as in the game, also where the editor builds for nothing");
            Entity line = FunicularLines.Place(Em, type, from, to, null, dig, wish, 0, false, out string reason, out long billed);
            Assert.That((line == Entity.Null, reason), Is.EqualTo((false, (string)null)));
            Assert.That(estimate, Is.EqualTo(billed), "what the city is asked whether it can afford is what it pays");
        }

        [Test]
        public void AFunicularNamedFromItsTopHasItsEntrancesWhereTheyWereAskedFor()
        {
            Open(Climb);
            Entity line = FunicularLines.Place(Em, Funiculars.Type("funicular.hill"), new float3(330, 0, 0), new float3(-100, 0, 0), null, new FunicularDig { Tunnel = true }, Picked.Turned(), 0, true,
                out string reason, out _);
            Assert.That(reason, Is.Null);
            OpensBothWays(line, Climb);
        }

        [Test]
        public void AStreetFunicularSaysWhyItHasNoTunnel()
        {
            Open(Climb);
            foreach (FunicularType type in Funiculars.Types)
            {
                if (!type.Street) continue;
                string reason = FunicularLines.Check(Em, type, new float3(-100, 0, 0), new float3(0, 0, 0), null, new FunicularDig { Tunnel = true }, default, true, out _, out _, out _, out _, out _);
                Assert.That(reason, Does.Contain("street"));
            }
        }

        [Test]
        public void AFunicularTooShallowForATunnelRunsInACutting()
        {
            Open(x => 100f + 0.3f * x);
            Entity line = FunicularLines.Place(Em, Funiculars.Type("funicular.hill"), new float3(-150, 0, 0), new float3(150, 0, 0), null,
                new FunicularDig { Tunnel = true, BottomDepth = 5f, TopDepth = 5f }, default, 0, true, out string reason, out _);
            Assert.That(reason, Is.Null);
            Assert.That(LineTunnels.Has(Em, line), Is.False);
            Assert.That(MapSession.GroundHeight(0f, 0f), Is.LessThan(95.5f), "its rails are not under the ground");
        }

        [Test]
        public void MonorailsGoInByACuttingAndComeOutOfACliff([Values(MonorailCatalog.Straddle, MonorailCatalog.Suspended)] string type)
        {
            Open(Hill);
            Entity line = MonorailEditor.AddLine(Em, type, new[] { new float3(-1100, 0, 0), new float3(900, 0, 0) }, new[] { true, true }, new[] { 0f }, 1, true, out string reason, out _, null, Picked);
            Assert.That(reason, Is.Null);
            OpensBothWays(line, Hill);
        }

        [Test]
        public void AMonorailMayGoIntoTheGroundOnOneStretchOnly()
        {
            Open(x => 40f);
            var points = new[] { new float3(-1500, 0, 0), new float3(0, 0, 0), new float3(450, 0, 0) };
            Assert.That(MonorailEditor.Check(Em, MonorailCatalog.Type(MonorailCatalog.Straddle), points, new[] { true, true, true }, new[] { 18f, float.NaN }, true, out MonorailLayout layout), Is.Null,
                "the two with no room between them for a way down are joined above ground");
            Assert.That(layout.Tunnels.Pieces, Is.Not.Empty);
        }

        [Test]
        public void ACanalGoesInByACuttingAndComesOutOfACliff()
        {
            float Ground(float x) => x < -700f || x > 700f ? 37f : x < -300f ? 41f + (x + 700f) * 0.125f : x < 692f ? 91f : 41f;
            Open(Ground, new Pools());
            Entity line = CanalTunnelLines.Build(Em, new[] { new float2(-740, 0), new float2(740, 0) }, CanalTunnels.FirstClass, false, true, true, out string reason, out _, Picked);
            Assert.That(reason, Is.Null);
            OpensBothWays(line, Ground);
            Assert.That(CanalTunnelLines.Check(Em, new[] { new float2(-740, 60), new float2(740, 60) }, CanalTunnels.FirstClass, false, true, out _, out _, out _,
                new LineTunnelWish { Lines = BoreLineSet.None.With(BoreLine.Water) }), Is.Not.Null, "it carries no lines");
        }

        [Test]
        public void AnEntranceIsRebuiltInDaysAndTheOtherStays()
        {
            Entity line = Funicular(Picked);
            LineTunnels.Tunnel t = LineTunnels.TunnelsOf(Em, line)[0];
            var command = new SetLineTunnelEntranceCommand(t.B, TunnelPortalKind.Arch);
            command.Apply(Em, 0);
            Assert.That(command.Refusal, Is.Null);
            Assert.That(command.CostCents, Is.GreaterThan(0));
            Assert.That(command.Days, Is.GreaterThan(0));
            t = LineTunnels.TunnelsOf(Em, line)[0];
            Assert.That(t.PortalB, Is.EqualTo(TunnelPortalKind.CliffFace), "until it is built");
            Assert.That(LineTunnels.Shut(Em, line), Is.False, "the cars run on");
            var again = new SetLineTunnelEntranceCommand(t.B, TunnelPortalKind.Headwall);
            again.Apply(Em, 0);
            Assert.That(again.Refusal, Is.Not.Null);
            After(command.Days);
            t = LineTunnels.TunnelsOf(Em, line)[0];
            Assert.That(t.PortalB, Is.EqualTo(TunnelPortalKind.Arch));
            Assert.That(t.PortalA, Is.EqualTo(TunnelPortalKind.Sloped));
            var hood = new SetLineTunnelEntranceCommand(t.B, TunnelPortalKind.Hood);
            hood.Apply(Em, 0);
            Assert.That(hood.Refusal, Is.Not.Null);
        }

        /// <summary>A slope of one in one up from x = -200, a plateau, and the cliff.</summary>
        static float Steep(float x) => x < 0f ? 40f + math.clamp(x + 200f, 0f, 70f) : Hill(x);

        Entity ThroughTheSteepHill()
        {
            Open(Steep);
            Entity line = MonorailEditor.AddLine(Em, MonorailCatalog.Straddle, new[] { new float3(-900, 0, 0), new float3(900, 0, 0) }, new[] { true, true }, new[] { 0f }, 1, true, out string reason, out _);
            Assert.That(reason, Is.Null);
            return line;
        }

        [Test]
        public void AMouthIsChangedAsWorksAndBackAgain()
        {
            Entity line = ThroughTheSteepHill();
            LineTunnels.Tunnel t = LineTunnels.TunnelsOf(Em, line)[0];
            Assert.That(LineTunnels.ApproachOf(Em, t, false), Is.EqualTo(MouthApproach.Straight), "the ground's pick");
            Assert.That(LineTunnels.ApproachOf(Em, t, true), Is.EqualTo(MouthApproach.Straight));
            float straight = t.A.x, metres = LineTunnels.PlanMouth(Em, t, false, MouthApproach.Cutting).Metres;
            Assert.That(metres, Is.GreaterThan(3f));
            Assert.That(MapSession.GroundHeight(straight + 5f, 0f), Is.EqualTo(Steep(straight + 5f)).Within(0.5f), "nothing is cut before it");

            var command = new SetLineTunnelMouthCommand(t.A, MouthApproach.Cutting);
            command.Apply(Em, 0);
            Assert.That(command.Refusal, Is.Null);
            Assert.That(command.CostCents, Is.GreaterThan(0));
            Assert.That(command.Days, Is.GreaterThan(0));
            Assert.That(LineTunnels.TunnelsOf(Em, line)[0].A.x, Is.EqualTo(straight), "until it is done");
            var again = new SetLineTunnelMouthCommand(t.A, MouthApproach.Cutting);
            again.Apply(Em, 0);
            Assert.That(again.Refusal, Is.Not.Null);
            After(command.Days);
            t = LineTunnels.TunnelsOf(Em, line)[0];
            Assert.That(LineTunnels.ApproachOf(Em, t, false), Is.EqualTo(MouthApproach.Cutting));
            Assert.That(t.A.x, Is.EqualTo(straight + metres).Within(0.1f));
            Assert.That(MapSession.GroundHeight(straight + metres * 0.7f, 0f), Is.LessThan(Steep(straight + metres * 0.7f) - 1f), "the way down to it is open");

            var back = new SetLineTunnelMouthCommand(t.A, MouthApproach.Auto);
            back.Apply(Em, 0);
            Assert.That(back.Refusal, Is.Null);
            After(back.Days);
            t = LineTunnels.TunnelsOf(Em, line)[0];
            Assert.That(LineTunnels.ApproachOf(Em, t, false), Is.EqualTo(MouthApproach.Straight));
            Assert.That(t.A.x, Is.EqualTo(straight).Within(1.5f));
            Assert.That(MapSession.GroundHeight(straight + metres * 0.7f, 0f), Is.EqualTo(Steep(straight + metres * 0.7f)).Within(1f), "the earth is put back");
        }

        [Test]
        public void WhatStandsOrLiesInTheWayOfAMouthsWorksIsFound()
        {
            Entity line = ThroughTheSteepHill();
            LineTunnels.Tunnel t = LineTunnels.TunnelsOf(Em, line)[0];
            LineMouthChange cutting = LineTunnels.PlanMouth(Em, t, false, MouthApproach.Cutting);
            Assert.That(cutting.Problem, Is.Null);
            float x = t.A.x + cutting.Metres * 0.7f, half = t.Section.TotalWidth * 0.5f;
            Entity house = Em.CreateEntity(typeof(Building));
            var ground = new Rect2(new float2(x, half + 7f), new float2(0f, 1f), new float2(4f, 5f));
            Em.SetComponentData(house, new Building { Plot = ground, Footprint = ground, GroundLevel = MapSession.GroundHeight(x, half + 7f), Floors = 1, GroundFloorHeight = 3f });
            Assert.That(LineTunnels.PlanMouth(Em, t, false, MouthApproach.Cutting).Problem, Is.EqualTo("Buildings are in the way."), "on the slope of the cutting, though not over the beam");
            Em.DestroyEntity(house);

            LineTunnels.ChangeApproach(Em, t, cutting, 0, 0, TerraformContext.Game);
            t = LineTunnels.TunnelsOf(Em, line)[0];
            LineMouthChange back = LineTunnels.PlanMouth(Em, t, false, MouthApproach.Straight);
            Assert.That(back.Problem, Is.Null);
            const string Key = "99 mouth test";
            float y = t.A.y, z = t.Section.TotalWidth * 0.5f - 0.5f;
            foreach (UndergroundKind kind in new[] { UndergroundKind.CarPark, UndergroundKind.UtilityLine })
            {
                // Beside the beam, where only the bores reach; a pipe that lies this deep once the earth is back.
                float at = t.A.x - back.Metres * 0.5f, height = kind == UndergroundKind.CarPark ? y + 1f : y + 1f - (Steep(at) - MapSession.GroundHeight(at, z));
                UndergroundIndex.Register(Key, (em, into) => into.Add(new UndergroundVolume(new UndergroundOwner(kind, 987654321), new System.Numerics.Vector3(at, height, z), new System.Numerics.Vector3(at, height, z + 0.1f), 0.4f, 0.4f)), kind);
                try
                {
                    LineMouthChange change = LineTunnels.PlanMouth(Em, t, false, MouthApproach.Straight);
                    if (kind == UndergroundKind.CarPark) Assert.That(change.Problem, Is.EqualTo("Runs into an underground car park."));
                    else Assert.That((change.Problem, change.Cents > back.Cents), Is.EqualTo(((string)null, true)));
                }
                finally
                {
                    UndergroundIndex.Unregister(Key);
                }
            }
        }

        [Test]
        public void MouthsAndTheirWorksAreSavedAndAreGivenUpWhereTheyCannotBe()
        {
            Entity line = ThroughTheSteepHill();
            LineTunnels.Tunnel t = LineTunnels.TunnelsOf(Em, line)[0];
            LineMouthChange cutting = LineTunnels.PlanMouth(Em, t, false, MouthApproach.Cutting);
            LineTunnels.ChangeApproach(Em, t, cutting, 0, 0, TerraformContext.Game);
            t = LineTunnels.TunnelsOf(Em, line)[0];
            float mouth = t.A.x;
            var command = new SetLineTunnelMouthCommand(t.A, MouthApproach.Straight);
            command.Apply(Em, 0);
            Assert.That(command.Refusal, Is.Null);

            var sections = new SaveSection[] { new MonorailSaveSection(), new LineTunnelSaveSection() };
            using var other = new World("Line Tunnel Mouths World");
            WorldSaver.Restore(other.EntityManager, WorldSaver.Capture(Em, sections, new List<string>()), sections, new List<string>());
            EntityManager em = other.EntityManager;
            Entity loaded = LineTunnels.Lines(em)[0];
            LineTunnels.Tunnel same = LineTunnels.TunnelsOf(em, loaded)[0];
            Assert.That((LineTunnels.ApproachOf(em, same, false), LineTunnels.ApproachOf(em, same, true)), Is.EqualTo((MouthApproach.Cutting, MouthApproach.Straight)));
            LineTunnelEntranceWorks works = em.GetBuffer<LineTunnelEntranceWorks>(loaded, true)[0];
            Assert.That((works.Approach, works.PaidCents), Is.EqualTo((MouthApproach.Straight, command.CostCents)));

            // The rules ask for a steeper hillside by the time the works end.
            TunnelRules before = TunnelRules.Current;
            try
            {
                TunnelRules.Current = new TunnelRules();
                TunnelRules.Current.Mouths.Set("straight_from", 5.0);
                TunnelRules.Current.Mouths.Set("straight_least", 5.0);
                After(command.Days);
            }
            finally
            {
                TunnelRules.Current = before;
            }

            t = LineTunnels.TunnelsOf(Em, line)[0];
            Assert.That(LineTunnels.ApproachOf(Em, t, false), Is.EqualTo(MouthApproach.Cutting));
            Assert.That(t.A.x, Is.EqualTo(mouth));
            Assert.That(LineTunnels.EntranceDaysLeft(Em, t, false), Is.Zero, "given up");
        }

        [Test]
        public void TwoDirectCurrentCablesThroughATunnelTakeAnApproachEach()
        {
            // Two stations at either end, each with a cable of its own to a joint of its own by the mouth (#1756).
            Entity line = Funicular(new LineTunnelWish());
            LineTunnels.Tunnel t = LineTunnels.TunnelsOf(Em, line)[0];
            foreach (BoreLine cable in new[] { BoreLine.DirectCurrent, BoreLine.SecondDirectCurrent })
            {
                LineTunnels.SetLine(Em, t, cable, true, 0, BoreLineWorks.Closed, TerraformContext.ScenarioEditor);
            }

            try
            {
                foreach (float side in new[] { -1f, 1f })
                {
                    foreach ((float3 mouth, float x) in new[] { (t.A, -700f), (t.B, 1100f) })
                    {
                        var place = new PlaceUtilityFacilityCommand("power.converter_vsc", new float3(x, 0, side * 200f), 0f, editor: true);
                        place.Apply(Em, 0);
                        Assert.That(place.Placed, Is.Not.EqualTo(Entity.Null), place.Reason);
                        float3 from = Em.GetComponentData<UtilityPoint>(Em.GetComponentData<UtilityFacility>(place.Placed).PointB).Position;
                        var lay = new BuildUtilityLineCommand("power.dc_320_cable", from, new float3(mouth.x + math.sign(x) * 5f, 0, mouth.z + side * 25f + 5f), editor: true);
                        lay.Apply(Em, 0);
                        Assert.That(lay.Built, Is.Not.EqualTo(Entity.Null), lay.Reason);
                    }
                }

                m_World.CreateSystemManaged<UtilitySystem>().SolveNow();
                Assert.That(UtilityStatus.DirectLinks.Count, Is.EqualTo(2));
                foreach (DirectLinkStatus link in UtilityStatus.DirectLinks)
                {
                    float a = Em.GetComponentData<UtilityFacility>(link.StationA).Position.x, b = Em.GetComponentData<UtilityFacility>(link.StationB).Position.x;
                    Assert.That(math.sign(a), Is.Not.EqualTo(math.sign(b)), "from one side of the hill to the other");
                }
            }
            finally
            {
                UtilityStatus.Clear();
            }
        }

        [Test]
        public void ALineIsLaidWhileTheFunicularStandsAndStaysAfterASave()
        {
            Entity line = Funicular(new LineTunnelWish { Lines = BoreLineSet.None.With(BoreLine.Fibre) });
            LineTunnels.Tunnel t = LineTunnels.TunnelsOf(Em, line)[0];
            Assert.That(LineTunnels.LinesOf(Em, t), Is.EqualTo(BoreLineSet.None.With(BoreLine.Fibre)));
            Assert.That(LineTunnels.PriceLine(Em, t, BoreLine.LowVoltage, true, out long cents, out int days, out BoreLineWorks works), Is.Null);
            Assert.That(cents, Is.GreaterThan(0));
            Assert.That(works, Is.EqualTo(BoreLineWorks.Closed), "one bore");
            LineTunnels.SetLine(Em, t, BoreLine.LowVoltage, true, days, works, TerraformContext.Game);
            Assert.That(LineTunnels.Shut(Em, line), Is.True);
            Assert.That(LineTunnels.LinesOf(Em, t).Has(BoreLine.LowVoltage), Is.False);
            Assert.That(LineTunnels.LineDaysLeft(Em, t, BoreLine.LowVoltage), Is.EqualTo(days));

            // Saved and loaded in the middle of the works.
            var sections = new SaveSection[] { new FunicularSaveSection(), new LineTunnelSaveSection() };
            using var other = new World("Line Tunnel Load World");
            WorldSaver.Restore(other.EntityManager, WorldSaver.Capture(Em, sections, new List<string>()), sections, new List<string>());
            Entity loaded = LineTunnels.Lines(other.EntityManager)[0];
            LineTunnels.Tunnel same = LineTunnels.TunnelsOf(other.EntityManager, loaded)[0];
            Assert.That(LineTunnels.LinesOf(other.EntityManager, same), Is.EqualTo(LineTunnels.LinesOf(Em, t)));
            Assert.That(LineTunnels.LinesBeingLaid(other.EntityManager, same), Is.EqualTo(LineTunnels.LinesBeingLaid(Em, t)));
            Assert.That(LineTunnels.Shut(other.EntityManager, loaded), Is.True);

            After(days);
            Assert.That(LineTunnels.Shut(Em, line), Is.False);
            Assert.That(LineTunnels.LinesOf(Em, t).Has(BoreLine.LowVoltage), Is.True);
            Assert.That(LineTunnels.LinesBeingLaid(Em, t), Is.EqualTo(BoreLineSet.None));
        }

        [Test]
        public void ASaveFromBeforeTheSectionOpensUnchanged()
        {
            Entity line = Funicular(Picked);
            var old = new SaveSection[] { new FunicularSaveSection() };
            using var other = new World("Line Tunnel Old World");
            WorldSaver.Restore(other.EntityManager, WorldSaver.Capture(Em, old, new List<string>()), new SaveSection[] { new FunicularSaveSection(), new LineTunnelSaveSection() }, new List<string>());
            EntityManager em = other.EntityManager;
            Entity loaded = LineTunnels.Lines(em)[0];
            LineTunnels.Tunnel t = LineTunnels.TunnelsOf(em, loaded)[0];
            Assert.That(t.PortalB, Is.EqualTo(TunnelPortalKind.CliffFace));
            Assert.That(LineTunnels.LinesOf(em, t), Is.EqualTo(BoreLineSet.None));
            Assert.That(LineTunnels.Shut(em, loaded), Is.False);
            Assert.That(LineTunnels.Total(em, loaded), Is.EqualTo(LineTunnels.Total(Em, line)));
        }

        void After(int days)
        {
            SimClock clock = Em.GetComponentData<SimClock>(m_Clock);
            clock.CalendarMs += days * GameCalendar.MsPerDay;
            Em.SetComponentData(m_Clock, clock);
            LineTunnels.Work(Em, clock);
        }
    }
}
