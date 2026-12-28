using System;
using NUnit.Framework;
using OpenSquare.Core.Notifications;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Terrain.Import;
using OpenSquare.Core.Underground;
using OpenSquare.Core.Utilities;
using OpenSquare.Simulation.Utilities;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>Where waterworks and hydropower may stand (issue #1813): fresh water is not the sea, and a power station on a reservoir needs its dam.</summary>
    public class WaterSitesTests
    {
        const float SeaX = -900f, RiverX = 0f, LakeX = 700f, DryX = 350f;

        /// <summary>The sea along the west edge, a river along x = 0 at 12 m, a lake round x = 700 at 15 m; land at 20 m.</summary>
        sealed class Waters : IHeightSource, IWaterSource
        {
            static (float ground, float water) At(float2 p)
            {
                if (p.x < SeaX + 60f) return (-5f, 0f);
                if (math.abs(p.x - RiverX) < 30f) return (10f, 12f);
                return math.distance(p, new float2(LakeX, 0f)) < 80f ? (10f, 15f) : (20f, float.NaN);
            }

            static void Each(in MapDefinition map, TileKey key, Action<int, float2> set)
            {
                int step = 1 << key.Level;
                for (int j = 0; j < HeightTile.Size; j++)
                for (int i = 0; i < HeightTile.Size; i++)
                {
                    int gi = math.min(((key.X << HeightTile.Shift) + i) * step, map.SamplesX - 1);
                    int gj = math.min(((key.Z << HeightTile.Shift) + j) * step, map.SamplesZ - 1);
                    set((j << HeightTile.Shift) + i, map.Min + new float2(gi, gj) * map.CellSize);
                }
            }

            public void FillTile(in MapDefinition map, TileKey key, float[] heights) => Each(map, key, (k, p) => heights[k] = At(p).ground);

            public void FillTile(TerrainMap map, TileKey key, float[] surface) => Each(map.Definition, key, (k, p) => surface[k] = At(p).water);

            public void Dispose()
            {
            }
        }

        World m_World;
        UtilitySystem m_System;
        EntityManager Em => m_World.EntityManager;

        [SetUp]
        public void SetUp()
        {
            m_World = new World("Water Sites Test World");
            Entity clock = Em.CreateEntity(typeof(SimClock));
            Em.SetComponentData(clock, SimClock.Create(7, GameCalendar.ToMilliseconds(2027, 3, 14, 12)));
            m_System = m_World.CreateSystemManaged<UtilitySystem>();
            UtilityRules.Current = null;
            UtilityStatus.Clear();
            HydroSession.Reset();
            SiteStopSession.Reset();
            var source = new Waters();
            var map = new TerrainMap(MapDefinition.Create(2048f, 2048f, 8f), source, source)
            {
                WaterLines = new[] { new WaterLine { Kind = "river", Width = 30f, Points = new[] { new float2(RiverX, -1024f), new float2(RiverX, 1024f) } } },
            };
            MapSession.Open(map, "Waters");
            RiverFlowSession.Reset();
        }

        [TearDown]
        public void TearDown()
        {
            m_World.Dispose();
            DamSession.Reset();
            HydroSession.Reset();
            SiteStopSession.Reset();
            FloodDamageSession.Reset();
            RiverFlowSession.Reset();
            MapSession.Close();
            UtilityStatus.Clear();
            NotificationFeed.Clear();
        }

        string Refusal(string type, float x, float z = 0f) =>
            UtilityEditor.CheckFacility(Em, UtilityCatalog.Facility(type), new float3(x, 0f, z), editor: true);

        [Test]
        public void FreshWaterIsNotTheSea()
        {
            Assert.That(Refusal("water.river_works", RiverX + 90f), Is.Null, "by the river");
            Assert.That(Refusal("water.river_works", LakeX + 150f), Is.Null, "by the lake");
            Assert.That(Refusal("water.river_works", SeaX + 150f), Is.EqualTo("Must stand by a river or lake."), "on the beach");
            Assert.That(Refusal("water.desalination", SeaX + 100f), Is.Null, "salt water is what it is for");
            Assert.That(Refusal("water.desalination", RiverX + 90f), Is.EqualTo("Must stand by the sea."));
        }

        [Test]
        public void AReservoirIsFreshWater()
        {
            Assert.That(Refusal("water.river_works", DryX), Is.EqualTo("Must stand by a river or lake."));
            TerrainMap map = MapSession.Current;
            float2 g = (new float2(DryX, 0f) - map.Definition.Min) / map.Definition.CellSize;
            int i = (int)math.round(g.x), j = (int)math.round(g.y);
            map.PlayWater.Add(WaterBodyKind.Reservoir, i, j, i - 3, j - 3, i + 3, j + 3, 22f, 22f);
            Assume.That(map.IsWater(new float2(DryX, 0f)), Is.True);
            Assert.That(Refusal("water.river_works", DryX), Is.Null);
        }

        [Test]
        public void AStationWithoutADamIsRefused()
        {
            foreach (string id in new[] { HydroPower.LargeTypeId, PowerStorage.PumpedTypeId })
            {
                Assert.That(Refusal(id, RiverX + 60f), Is.EqualTo("Needs a dam's reservoir: build a dam first."), id);
            }

            Assert.That(Refusal(HydroPower.SmallTypeId, RiverX + 60f), Is.Null, "a small plant runs on the river");
            Assert.That(Refusal(HydroPower.SmallTypeId, LakeX + 110f), Is.EqualTo("Must stand by a river."), "a lake does not fall");

            Dam dam = DamSession.Current.Add(Plan(), 0);   // being built: the station may be built with it
            Assert.That(dam.Built, Is.False);
            Assert.That(Refusal(HydroPower.LargeTypeId, RiverX + 60f, -40f), Is.Null);
            Assert.That(Refusal(HydroPower.LargeTypeId, RiverX + 60f, 950f), Does.StartWith("Too far from a dam"));
        }

        [Test]
        public void AStationThatLostItsDamStopsAndSaysSoOnce()
        {
            // As in an older save: a station placed when no dam was asked for.
            DamSession.Current.Add(Plan(), 0);
            var place = new PlaceUtilityFacilityCommand(HydroPower.LargeTypeId, new float3(RiverX + 60f, 0f, -40f), 0f, editor: true);
            place.Apply(Em, 0);
            Assert.That(place.Placed, Is.Not.EqualTo(Entity.Null), place.Reason);
            DamSession.Reset();

            NotificationFeed.Clear();
            m_System.SolveNow();
            FacilityStatus status = UtilityStatus.Facilities[place.Placed];
            Assert.That(status.WithoutDam, Is.True);
            Assert.That(status.Available, Is.Zero, "at once, not down its ramp");
            Assert.That(status.Output, Is.Zero);
            Assert.That(Told("Hydroelectric power station"), Is.EqualTo(1));

            m_System.SolveNow();
            Assert.That(Told("Hydroelectric power station"), Is.EqualTo(1), "once");
        }

        Entity Placed(string type, float x, float z)
        {
            var place = new PlaceUtilityFacilityCommand(type, new float3(x, 0f, z), 0f, editor: true);
            place.Apply(Em, 0);
            Assert.That(place.Placed, Is.Not.EqualTo(Entity.Null), type + ": " + place.Reason);
            return place.Placed;
        }

        [TestCase("water.river_works", 3f)]
        [TestCase(HydroPower.SmallTypeId, 30f)]
        public void SitesOnOneStretchShareItsWater(string type, float width)
        {
            MapSession.Current.WaterLines = new[] { new WaterLine { Kind = "river", Width = width, Points = new[] { new float2(RiverX, -1024f), new float2(RiverX, 1024f) } } };
            RiverFlowSession.Reset();
            Entity first = Placed(type, RiverX + 90f, -600f);
            m_System.SolveNow();
            Assert.That(m_System.TryRiverShare(first, out int alone), Is.True);
            Assert.That(alone, Is.InRange(20, 990), "the river cannot fill it");
            Assert.That(UtilityStatus.Facilities[first].RiverSharers, Is.EqualTo(1));

            Entity second = Placed(type, RiverX + 90f, 0f), third = Placed(type, RiverX + 90f, 600f);
            m_System.SolveNow();
            m_System.TryRiverShare(first, out int a);
            m_System.TryRiverShare(second, out int b);
            m_System.TryRiverShare(third, out int c);
            Assert.That(a, Is.EqualTo(alone / 3).Within(1), "a third each");
            Assert.That(b, Is.EqualTo(a));
            Assert.That(c, Is.EqualTo(a));
            Assert.That(UtilityStatus.Facilities[first].RiverSharers, Is.EqualTo(3));

            RiverReach r = RiverFlowSession.Current.Reach(0);
            double taken = (a + b + c) / 1000d * RiverIntakes.NeedMlPerS(UtilityCatalog.Facility(type), UtilityStatus.Facilities[first].RiverHeadM) / 1e6;
            double most = type == HydroPower.SmallTypeId ? r.FlowM3s * RiverIntakes.HydroTakeShare : (r.InflowM3s + r.TakenM3s) * RiverIntakes.WaterTakeShare;
            Assert.That(taken, Is.LessThanOrEqualTo(most * 1.001), "all together, not each");
            Assert.That(UtilityStatus.Facilities[first].RiverHeadM > 0f, Is.EqualTo(type == HydroPower.SmallTypeId));
        }

        [Test]
        public void StationsAtOneDamShareItsWater()
        {
            DamSession.Current.Add(Plan(), 0);
            Entity a = Placed(HydroPower.LargeTypeId, RiverX + 80f, -120f);
            m_System.SolveNow();
            float3 at = Em.GetComponentData<UtilityFacility>(a).Position;
            Assert.That(HydroSession.ShareAt(at.x, at.z), Is.EqualTo(1d));

            Entity b = Placed(HydroPower.LargeTypeId, RiverX - 120f, -120f);
            m_System.SolveNow();
            float3 bt = Em.GetComponentData<UtilityFacility>(b).Position;
            Assert.That(HydroSession.ShareAt(at.x, at.z) + HydroSession.ShareAt(bt.x, bt.z), Is.EqualTo(1d).Within(1e-9));
            Assert.That(HydroSession.ShareAt(at.x, at.z), Is.InRange(0.2, 0.8));
        }

        [Test]
        public void ASmallPlantWithoutARiverStopsAndSaysSoOnce()
        {
            // As in an older save: moved to the lake, where one could once be placed.
            Entity plant = Placed(HydroPower.SmallTypeId, RiverX + 60f, 0f);
            m_System.SolveNow();
            Assert.That(UtilityStatus.Facilities[plant].Available, Is.GreaterThan(0));
            Assert.That(UtilityStatus.Facilities[plant].WithoutRiver, Is.False);

            UtilityFacility f = Em.GetComponentData<UtilityFacility>(plant);
            f.Position = new float3(LakeX + 110f, 20f, 0f);
            Em.SetComponentData(plant, f);
            NotificationFeed.Clear();
            m_System.SolveNow();
            m_System.SolveNow();
            Assert.That(UtilityStatus.Facilities[plant].Available, Is.Zero);
            Assert.That(UtilityStatus.Facilities[plant].WithoutRiver, Is.True);
            Assert.That(Told("Stopped:"), Is.EqualTo(1), "once");
        }

        [Test]
        public void RiverWorksOnSeaWaterStopAndSaySoOnce()
        {
            // As in an older save: moved to the beach, where they can no longer be placed.
            var place = new PlaceUtilityFacilityCommand("water.river_works", new float3(RiverX + 90f, 0f, 0f), 0f, editor: true);
            place.Apply(Em, 0);
            Assert.That(place.Placed, Is.Not.EqualTo(Entity.Null), place.Reason);
            m_System.SolveNow();
            Assert.That(UtilityStatus.Facilities[place.Placed].OnSeaWater, Is.False);
            Assert.That(Told("River intake and treatment works"), Is.Zero);

            UtilityFacility works = Em.GetComponentData<UtilityFacility>(place.Placed);
            works.Position = new float3(SeaX + 150f, 20f, 0f);
            Em.SetComponentData(place.Placed, works);
            m_System.SolveNow();
            m_System.SolveNow();
            FacilityStatus status = UtilityStatus.Facilities[place.Placed];
            Assert.That(status.OnSeaWater, Is.True);
            Assert.That(status.Available, Is.Zero);
            Assert.That(Told("River intake and treatment works"), Is.EqualTo(1), "once");

            // Away for a while under flood water: nothing new when it is back.
            FloodDamageSession.Facilities[place.Placed] = new FloodDamageRecord { RepairUntilMs = long.MaxValue, DamagePermille = 100, ChargedDepthMm = 1500 };
            m_System.SolveNow();
            Assert.That(UtilityStatus.Facilities.ContainsKey(place.Placed), Is.False);
            FloodDamageSession.Facilities.Clear();
            m_System.SolveNow();
            Assert.That(UtilityStatus.Facilities[place.Placed].OnSeaWater, Is.True);
            Assert.That(Told("River intake and treatment works"), Is.EqualTo(1), "still once");
        }

        [Test]
        public void WhoWasToldIsSaved()
        {
            Assert.That(SiteStopSession.Update(new[] { "5,5", "1,2" }), Is.EquivalentTo(new[] { "1,2", "5,5" }));
            var buffer = new System.IO.MemoryStream();
            using (var w = new System.IO.BinaryWriter(buffer, System.Text.Encoding.UTF8, true)) SiteStopSession.Write(w);
            SiteStopSession.Reset();
            buffer.Position = 0;
            using (var r = new System.IO.BinaryReader(buffer)) SiteStopSession.Read(r);
            Assert.That(SiteStopSession.Update(new[] { "5,5", "7,7" }), Is.EquivalentTo(new[] { "7,7" }));
            Assert.That(SiteStopSession.Update(new[] { "1,2" }), Is.EquivalentTo(new[] { "1,2" }), "one that worked again is told again");
            Assert.That(SiteStopSession.Update(new string[0], new[] { "1,2", "9,9" }), Is.Empty);
            Assert.That(SiteStopSession.Update(new[] { "1,2", "9,9" }), Is.EquivalentTo(new[] { "9,9" }), "one that was away is not");
        }

        static int Told(string name)
        {
            int n = 0;
            foreach (Notification notice in NotificationFeed.Filter(Importance.Warning))
            {
                if (notice.Title.Contains(name)) n++;
            }

            return n;
        }

        // A wall across a V-shaped valley (as DamTests'), standing across x = 0.
        static DamPlan Plan() =>
            DamPlanner.Plan(new DamRequest { Xs = new[] { -300f, 300f }, Zs = new[] { 0f, 0f }, CrestLevel = 22f, Type = DamType.Embankment, Year = int.MaxValue },
                101, 101, -500f, -300f, 10f, (i, j) => Math.Abs(i - 50) * 0.5f + j * 0.2f, new StandInGround());
    }
}
