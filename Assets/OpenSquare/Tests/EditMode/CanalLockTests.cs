using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Disasters;
using OpenSquare.Core.Geology;
using OpenSquare.Core.Shipping;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Underground;
using Vector2 = System.Numerics.Vector2;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Canal locks (issue #842): flights and staircases on steep ground before
    /// the plan refuses, a lock as a node of the boats' network with its own
    /// passage time and capacity, floods and earthquakes putting locks out of
    /// use, and what is saved.
    /// </summary>
    public class CanalLockTests
    {
        const float Cell = 8f;

        /// <summary>A map's layer 1 over a ground given by a function, on a plain grid, with its play-time water.</summary>
        sealed class Grid : IPitGround
        {
            readonly float[] m_Delta;
            readonly Func<int, int, float> m_Original;

            public Grid(int samples, Func<int, int, float> original)
            {
                SamplesX = SamplesZ = samples;
                m_Original = original;
                m_Delta = new float[samples * samples];
                Water = new PlayWater(samples, samples, 0f, 0f, Cell, (i, j) => OriginalY(i, j) + Delta(i, j));
            }

            public int SamplesX { get; }
            public int SamplesZ { get; }
            public float MinX => 0f;
            public float MinZ => 0f;
            public float CellSize => Cell;
            public float OriginalY(int i, int j) => m_Original(Math.Clamp(i, 0, SamplesX - 1), Math.Clamp(j, 0, SamplesZ - 1));
            public float Delta(int i, int j) => m_Delta[Math.Clamp(j, 0, SamplesZ - 1) * SamplesX + Math.Clamp(i, 0, SamplesX - 1)];
            public void SetDelta(int i, int j, float value) => m_Delta[j * SamplesX + i] = value;
            public void Commit(float minX, float minZ, float maxX, float maxZ) => Water.GroundChanged(minX, minZ, maxX, maxZ);
            public PlayWater Water { get; }
        }

        sealed class Soil : IGroundModel
        {
            public DigClass DigClassAt(float x, float z, float depthBelowSurface) => DigClass.Soil;
            public float WaterTableDepth(float x, float z) => 10f;
        }

        static CanalPlan Plan(Grid g, CanalUse use = CanalUse.Navigation) =>
            Waterworks.PlanCanal(g, new Soil(), new[] { 10 * Cell, 150 * Cell }, new[] { 96 * Cell, 96 * Cell }, new[] { 12f }, new[] { 2.5f }, CanalBank.Earth, use);

        // ------------------------------------------------------------------ planning on steep ground

        [Test]
        public void GroundTooSteepForSingleLocksGetsAFlight()
        {
            // Climbing east at 15 %: 150 m pounds would leave cuttings past 25 m.
            var g = new Grid(192, (i, j) => i * Cell * 0.15f);
            CanalPlan plan = Plan(g);
            Assert.That(plan.Reason, Is.Null, "a flight, not a refusal");
            Assert.That(plan.Locks.Count, Is.GreaterThanOrEqualTo(8));
            Assert.That(plan.Pounds.Count, Is.EqualTo(plan.Locks.Count + 1));
            List<CanalPound> inner = plan.Pounds.Skip(1).Take(plan.Pounds.Count - 2).ToList();
            Assert.That(inner.Any(p => p.ToAlong - p.FromAlong < WaterworksDesign.MinPoundM), Is.True, "pounds shorter than usual: a flight");
            Assert.That(inner.All(p => p.ToAlong - p.FromAlong >= WaterworksDesign.FlightPoundM - Cell), Is.True, "but never shorter than a flight's");
            for (int k = 1; k < plan.Pounds.Count; k++) Assert.That(plan.Pounds[k].Level, Is.GreaterThan(plan.Pounds[k - 1].Level));
            Assert.That(plan.Locks.All(l => l.Navigable && l.ChamberRiseM <= WaterworksDesign.MaxLockRiseM + 1e-3f), Is.True);
            Assert.That(Enumerable.Range(0, plan.Locks.Count).Any(k => Waterworks.InFlight(plan.Locks, k)), Is.True);

            // Gentle ground keeps its long pounds and single locks.
            CanalPlan gentle = Plan(new Grid(192, (i, j) => i * Cell * 0.04f));
            Assert.That(gentle.Reason, Is.Null);
            Assert.That(gentle.Locks.All(l => l.Chambers == 1), Is.True);
            Assert.That(gentle.Pounds.Skip(1).Take(gentle.Pounds.Count - 2).All(p => p.ToAlong - p.FromAlong >= WaterworksDesign.MinPoundM - Cell), Is.True);
        }

        [Test]
        public void ASharpRiseGetsAStaircase()
        {
            // Level at 10 m, then a 30 m rise over 32 m, then level again.
            var g = new Grid(192, (i, j) => i < 60 ? 10f : i >= 64 ? 40f : 10f + (i - 60) * 7.5f);
            CanalPlan plan = Plan(g);
            Assert.That(plan.Reason, Is.Null, "a staircase, not a refusal");
            CanalLock stair = plan.Locks.FirstOrDefault(l => l.Staircase);
            Assert.That(stair, Is.Not.Null, "chambers sharing their gates");
            Assert.That(stair.Chambers, Is.InRange(2, WaterworksDesign.MaxStaircaseChambers));
            Assert.That(stair.ChamberRiseM, Is.LessThanOrEqualTo(WaterworksDesign.MaxLockRiseM + 1e-3f));
            Assert.That(plan.Pounds[plan.Pounds.Count - 1].Level, Is.GreaterThan(30f), "the canal reaches the upper level");
            Assert.That(plan.Pounds.Count, Is.EqualTo(plan.Locks.Count + 1), "a staircase is one lock between two pounds");

            // A staircase's further chambers cost less than as many locks.
            long stairCents = WaterworksDesign.LockCents(true, stair.RiseM, stair.Chambers);
            Assert.That(stairCents, Is.GreaterThan(WaterworksDesign.LockCents(true, stair.RiseM)));
            Assert.That(stairCents, Is.LessThan(stair.Chambers * WaterworksDesign.LockCents(true, stair.ChamberRiseM)));

            // Its pieces: two walls, a pair of gates at each end and between chambers, the keeper's cottage.
            WaterCanal unbuilt = Waterworks.Unbuilt(plan);
            List<LockPiece> pieces = Waterworks.LockPieces(unbuilt, stair);
            Assert.That(pieces.Count(p => p.Kind == LockPieceKind.Wall), Is.EqualTo(2));
            Assert.That(pieces.Count(p => p.Kind == LockPieceKind.Gate), Is.EqualTo(2 * (stair.Chambers + 1)));
            Assert.That(pieces.Count(p => p.Kind == LockPieceKind.Cottage), Is.EqualTo(1));
            Assert.That(pieces.Single(p => p.Kind == LockPieceKind.Cottage).BaseY, Is.GreaterThan(stair.Upper), "on the upper bank");
        }

        [Test]
        public void GroundTooSteepEvenForAStaircaseIsRefused()
        {
            // A 100 m cliff: five chambers of 12 m do not climb it.
            var g = new Grid(192, (i, j) => i < 60 ? 10f : 110f);
            CanalPlan plan = Plan(g);
            Assert.That(plan.Reason, Is.EqualTo("The ground climbs too steeply for a canal there."));

            var fall = new Grid(192, (i, j) => i < 60 ? 110f : 10f);
            Assert.That(Plan(fall).Reason, Does.StartWith("The ground falls too steeply for a canal there"));
        }

        [Test]
        public void ADrainageChannelOnSteepGroundStepsDownAtWeirs()
        {
            var g = new Grid(192, (i, j) => 200f - i * Cell * 0.15f);
            CanalPlan plan = Plan(g, CanalUse.Drainage);
            Assert.That(plan.Reason, Is.Null);
            Assert.That(plan.Locks.All(l => !l.Navigable), Is.True);
            WaterCanal c = Waterworks.Unbuilt(plan);
            Assert.That(Waterworks.LockPieces(c, c.Locks[0]).All(p => p.Kind == LockPieceKind.Weir), Is.True);
        }

        // ------------------------------------------------------------------ boats through a lock

        const long LockKey = 77;

        static (WaterwayNetwork net, int a, int b) Canal()
        {
            var net = new WaterwayNetwork();
            int a = net.AddNode(new Vector2(0f, 0f), 3f, 1);
            int l = net.AddNode(new Vector2(500f, 0f), 3f, LockKey);
            int b = net.AddNode(new Vector2(1000f, 0f), 3f, 1);
            net.AddLane(a, l, WaterwayKind.Canal, 20f, 3f, 3f, null, 1);
            net.AddLane(l, b, WaterwayKind.Canal, 20f, 3f, 3f, null, 1);
            return (net, a, b);
        }

        static BoatType Barge()
        {
            BoatTypes.Register(new BoatType { Id = "test-barge", Name = "Barge", LengthM = 30f, BeamM = 5f, DraughtM = 1.5f, AirDraughtM = 4f, SpeedMs = 3f });
            return BoatTypes.Get("test-barge");
        }

        static CanalLockGate Gate() => new CanalLockGate(LockKey)
        {
            Position = new Vector2(500f, 0f), UpperWay = new Vector2(1f, 0f), RiseM = 6f, Seconds = 600f, ChamberLengthM = 60f, MaxBoats = 8,
        };

        static void Run(BoatTraffic traffic, CanalLockGate gate, float seconds)
        {
            for (float t = 0f; t < seconds; t += 1f)
            {
                gate.Step(1f, id => traffic.HeadsFor(id, LockKey));
                traffic.Step(1f);
            }
        }

        [SetUp]
        public void SetUp() => BoatTypes.Reset();

        [Test]
        public void RoutesPassALockAsANodeAndCountItsTime()
        {
            (WaterwayNetwork net, int a, int b) = Canal();
            var traffic = new BoatTraffic(net);
            BoatFit fit = Barge().Fit;
            WaterwayRoute free = net.FindRoute(a, b, fit, traffic);
            Assert.That(free.Gates, Is.Empty, "no lock registered: nothing to wait for");

            CanalLockGate gate = Gate();
            traffic.SetGate(LockKey, gate);
            Assert.That(traffic.LockSeconds(LockKey), Is.EqualTo(600f));
            Assert.That(float.IsNaN(traffic.LockSeconds(1)), Is.True, "a canal's own nodes are no locks");
            WaterwayRoute route = net.FindRoute(a, b, fit, traffic);
            Assert.That(route.Gates.Count, Is.EqualTo(1));
            Assert.That(route.Gates[0].Key, Is.EqualTo(LockKey));
            Assert.That(route.Gates[0].Along, Is.EqualTo(500f).Within(0.01f));

            gate.Damaged = true;
            Assert.That(net.FindRoute(a, b, fit, traffic), Is.Null, "out of use: no route through it");
        }

        [Test]
        public void BoatsQueueAndPassALockByItsTimeAndCapacity()
        {
            (WaterwayNetwork net, int a, int b) = Canal();
            var traffic = new BoatTraffic(net);
            CanalLockGate gate = Gate();
            traffic.SetGate(LockKey, gate);
            BoatType barge = Barge();
            Boat first = traffic.Spawn(barge, a, b, "test");
            Boat second = traffic.Spawn(barge, a, b, "test");
            Boat third = traffic.Spawn(barge, a, b, "test");
            Assert.That(first, Is.Not.Null, traffic.LastRefusal);
            Assert.That(first.Gates.Single().Key, Is.EqualTo(LockKey));

            // They reach the lock (about 455 m at 3 m/s) one behind another (#955): the first is locked
            // up alone while the other two, a safe gap behind, wait in line for the next locking.
            Run(traffic, gate, 300f);
            Assert.That(gate.Waiting, Is.EqualTo(2), "the other two wait in line");
            Assert.That(gate.InChamber, Is.EqualTo(1), "the first came alone");
            Assert.That(gate.Working, Is.True);
            Assert.That(first.State, Is.EqualTo(BoatState.Waiting));
            Assert.That(second.State, Is.EqualTo(BoatState.Waiting), "in line behind the first");
            Assert.That(second.Position.X, Is.LessThan(first.Position.X - 30f), "behind it, not on top of it");
            Assert.That(third.Position.X, Is.LessThan(second.Position.X - 30f));

            // Its state is saved with the boats.
            byte[] saved;
            using (var ms = new MemoryStream())
            {
                using (var w = new BinaryWriter(ms)) gate.Write(w);
                saved = ms.ToArray();
            }

            CanalLockGate loaded;
            using (var r = new BinaryReader(new MemoryStream(saved))) loaded = CanalLockGate.Read(r, LockKey);
            Assert.That((loaded.Waiting, loaded.InChamber, loaded.Working, loaded.ChamberUp, loaded.LeftSeconds), Is.EqualTo((gate.Waiting, gate.InChamber, gate.Working, gate.ChamberUp, gate.LeftSeconds)));

            Run(traffic, gate, 3_000f);
            Assert.That(traffic.Count, Is.EqualTo(0), "every boat went through and arrived");
            Assert.That(first.WaitedSeconds, Is.GreaterThan(500f), "a locking takes its time");
            Assert.That(third.WaitedSeconds, Is.GreaterThan(first.WaitedSeconds + 1_000f), "the third waited for the chamber to come back and lift it");
            Assert.That(gate.LockingsToday, Is.EqualTo(3), "the first's, an empty one back down, the other two's together");
            Assert.That(gate.BoatsToday, Is.EqualTo(3));
            gate.NewDay();
            Assert.That(gate.LockingsYesterday, Is.EqualTo(3));
            Assert.That(gate.LockingsToday, Is.EqualTo(0));
        }

        [Test]
        public void ADamagedLockHoldsTheBoatsUntilRepaired()
        {
            (WaterwayNetwork net, int a, int b) = Canal();
            var traffic = new BoatTraffic(net);
            CanalLockGate gate = Gate();
            traffic.SetGate(LockKey, gate);
            Boat boat = traffic.Spawn(Barge(), a, b, "test");
            gate.Damaged = true;
            Run(traffic, gate, 1_000f);
            Assert.That(boat.State, Is.EqualTo(BoatState.Waiting));
            Assert.That(gate.LockingsToday, Is.EqualTo(0));
            gate.Damaged = false;
            Run(traffic, gate, 1_500f);
            Assert.That(traffic.Count, Is.EqualTo(0));
        }

        [Test]
        public void ACanalOnTheNetworkHasANodeAtEachLock()
        {
            var g = new Grid(192, (i, j) => i * Cell * 0.04f);
            var works = new Waterworks();
            WaterCanal canal = works.BuildCanal(Plan(g), g, 0, false);
            Assert.That(canal.Locks.Count, Is.GreaterThan(0));
            var net = new WaterwayNetwork();
            Assert.That(Waterworks.LinkToShipping(net, canal), Is.GreaterThanOrEqualTo(0));
            for (int k = 0; k < canal.Locks.Count; k++)
            {
                int node = net.FindNode(Waterworks.LockKey(canal.Id, k));
                Assert.That(node, Is.GreaterThanOrEqualTo(0), "lock " + k);
                Assert.That(Vector2.Distance(net.Node(node).Position, new Vector2(canal.Locks[k].X, canal.Locks[k].Z)), Is.LessThan(0.01f));
            }

            // A boat from one end to the other meets every lock in order.
            var traffic = new BoatTraffic(net);
            for (int k = 0; k < canal.Locks.Count; k++) traffic.SetGate(Waterworks.LockKey(canal.Id, k), new CanalLockGate(Waterworks.LockKey(canal.Id, k)));
            int last = canal.Xs.Length - 1;
            WaterwayRoute route = net.FindRoute(new Vector2(canal.Xs[0], canal.Zs[0]), new Vector2(canal.Xs[last], canal.Zs[last]), Barge().Fit, traffic, 10f);
            Assert.That(route, Is.Not.Null);
            Assert.That(route.Gates.Select(x => x.Key), Is.EqualTo(Enumerable.Range(0, canal.Locks.Count).Select(k => Waterworks.LockKey(canal.Id, k))));

            Waterworks.UnlinkFromShipping(net, canal.Id);
            Assert.That(net.FindNode(Waterworks.LockKey(canal.Id, 0)), Is.EqualTo(-1));
            Assert.That(Waterworks.IsLockKey(Waterworks.LockKey(canal.Id, 3)), Is.True);
            Assert.That(Waterworks.IsLockKey(Waterworks.ShippingKey(canal.Id)), Is.False);
            Assert.That(Waterworks.LockIndex(Waterworks.LockKey(canal.Id, 3)), Is.EqualTo(3));
            Assert.That(Waterworks.LockCanal(Waterworks.LockKey(canal.Id, 3)), Is.EqualTo(canal.Id));
        }

        [Test]
        public void APassageTakesLongerForAHigherLiftAndMoreChambers()
        {
            Assert.That(CanalLockDesign.PassageSeconds(12f, 1), Is.GreaterThan(CanalLockDesign.PassageSeconds(4f, 1)));
            Assert.That(CanalLockDesign.PassageSeconds(24f, 2), Is.GreaterThan(CanalLockDesign.PassageSeconds(24f, 1)));
            Assert.That(CanalLockDesign.ChamberLengthM(CanalLockDesign.ChamberWidthM(12f)), Is.InRange(CanalLockDesign.MinChamberLengthM, CanalLockDesign.MaxChamberLengthM));
        }

        // ------------------------------------------------------------------ damage and saving

        [Test]
        public void FloodsAndEarthquakesPutLocksOutOfUseUntilRepairedAndItIsSaved()
        {
            var g = new Grid(192, (i, j) => i * Cell * 0.04f);
            var works = new Waterworks();
            WaterCanal canal = works.BuildCanal(Plan(g), g, 0, false);
            CanalLock first = canal.Locks[0];

            // A gentle quake does nothing; a violent one breaks every lock, the same way each time.
            Assert.That(works.ShakeLocks((x, z) => 0.1, 7, 1), Is.EqualTo(0));
            Assert.That(works.ShakeLocks((x, z) => 1.0, 7, 2), Is.EqualTo(canal.Locks.Count));
            Assert.That(canal.Locks.All(l => l.Damage == CanalLockDamage.Shaking), Is.True);
            List<WaterworksEvent> events = works.TakeEvents();
            Assert.That(events.Count(e => e.Kind == WaterworksEventKind.LockDamaged), Is.EqualTo(canal.Locks.Count));

            long cents = Waterworks.LockRepairCents(first);
            Assert.That(cents, Is.GreaterThan(0));
            Assert.That(works.RepairLock(canal.Id, 0), Is.EqualTo(cents));
            Assert.That(first.Damaged, Is.False);
            Assert.That(works.RepairLock(canal.Id, 0), Is.EqualTo(0), "nothing to repair");

            // Flood water a metre and a half over its walls drowns it.
            float top = first.Upper + CanalLockDesign.WallFreeboardM;
            int fi = g.Water.CellX(first.X), fj = g.Water.CellZ(first.Z) + 4;
            g.Water.Add(WaterBodyKind.Flood, fi, fj, fi - 20, fj - 20, fi + 20, fj + 20, top + 3f, top + 1.5f);
            works.Step(1_000, 60, g.Water);
            Assert.That(first.Damage, Is.EqualTo(CanalLockDamage.Flood));
            Assert.That(works.TakeEvents().Any(e => e.Kind == WaterworksEventKind.LockDamaged && e.Lock == 0 && e.LockDamage == CanalLockDamage.Flood), Is.True);

            // Saved with its chambers and damage.
            byte[] saved;
            using (var ms = new MemoryStream())
            {
                using (var w = new BinaryWriter(ms)) works.Write(w);
                saved = ms.ToArray();
            }

            var loaded = new Waterworks();
            using (var r = new BinaryReader(new MemoryStream(saved))) loaded.Read(r, null);
            WaterCanal back = loaded.Canal(canal.Id);
            Assert.That(back.Locks.Select(l => l.Damage), Is.EqualTo(canal.Locks.Select(l => l.Damage)));
            Assert.That(back.Locks.Select(l => l.Chambers), Is.EqualTo(canal.Locks.Select(l => l.Chambers)));
            Assert.That(loaded.LockAt(first.X + 5f, first.Z, 30f).lockIndex, Is.EqualTo(0));
        }

        [Test]
        public void InTheSharedDamageModelALockOutOfUseCostsWhatTheRepairButtonCharges()
        {
            var g = new Grid(192, (i, j) => i * Cell * 0.04f);
            var works = new Waterworks();
            WaterCanal canal = works.BuildCanal(Plan(g), g, 0, false);
            CanalLock first = canal.Locks[0];

            // Another disaster's blow (through the damage model) puts it out of use, once.
            Assert.That(works.PutLockOutOfUse(canal.Id, 0, CanalLockDamage.Struck), Is.True);
            Assert.That(works.PutLockOutOfUse(canal.Id, 0, CanalLockDamage.Shaking), Is.False, "already out of use");
            Assert.That(first.Damage, Is.EqualTo(CanalLockDamage.Struck));

            // Its own rules hit it out of use, not destroyed, for the Repair button's 35 %.
            Assert.That(DamageRules.StateOf(CanalLockDesign.OutOfUsePermille), Is.EqualTo(DamageState.Unusable));
            long value = CanalLockDesign.DamageValueCents(first.RiseM, first.Chambers);
            long repair = DamageRules.RepairCostCents(value, CanalLockDesign.OutOfUsePermille);
            Assert.That((double)repair, Is.EqualTo(Waterworks.LockRepairCents(first)).Within(1.0));

            var city = new CityDamage();
            DamageOutcome o = city.Damage(new DamageHit
            {
                Target = DamageTarget.Lock, Id = 9, X = first.X, Z = first.Z, Size = 400f, ValueCents = value,
                SeverityPermille = CanalLockDesign.OutOfUsePermille, Cause = DisasterHazard.Water, CityPays = true,
            }, 1);
            Assert.That(o.NowUnusable, Is.True);
            Assert.That(o.Toll.CostCents, Is.EqualTo(repair), "counted in the toll");
            Assert.That(city.Outstanding(RepairPriority.Lines).Things, Is.EqualTo(1), "listed with the networks' repairs");

            // Saved with its kind of damage (a struck lock too).
            byte[] saved;
            using (var ms = new MemoryStream())
            {
                using (var w = new BinaryWriter(ms)) works.Write(w);
                saved = ms.ToArray();
            }

            var loaded = new Waterworks();
            using (var r = new BinaryReader(new MemoryStream(saved))) loaded.Read(r, null);
            Assert.That(loaded.Lock(canal.Id, 0).Damage, Is.EqualTo(CanalLockDamage.Struck));
            Assert.That(loaded.RepairLock(canal.Id, 0), Is.EqualTo(Waterworks.LockRepairCents(first)));
        }

        // ------------------------------------------------------------------ the water the lockings use (M13 wave 6)

        static byte[] Save(Waterworks works)
        {
            using var ms = new MemoryStream();
            using (var w = new BinaryWriter(ms)) works.Write(w);
            return ms.ToArray();
        }

        [Test]
        public void EachLockingDrawsAChamberOfWaterAndTooLittleSupplyShowsAShortage()
        {
            var g = new Grid(192, (i, j) => i * Cell * 0.04f);
            var works = new Waterworks();
            WaterCanal canal = works.BuildCanal(Plan(g), g, 0, false);
            CanalLock first = canal.Locks[0];

            // A chamber's area times the lift, each locking.
            float width = CanalLockDesign.ChamberWidthM(Waterworks.WidthAt(canal, first.Along));
            double per = Waterworks.LockingWaterM3(canal, first);
            Assert.That(per, Is.EqualTo((double)width * CanalLockDesign.ChamberLengthM(width) * first.RiseM).Within(1e-3));
            Assert.That(per, Is.GreaterThan(0d));
            Assert.That(Waterworks.LockDemandM3s(canal), Is.EqualTo(0d), "no locking yet, no lock water");

            works.RecordLockings(canal.Id, 0, 10);
            works.RecordLockings(canal.Id, 99, 3);   // no such lock: nothing
            works.RecordLockings(canal.Id, 1, 0);
            Assert.That(canal.LockWaterTodayM3, Is.EqualTo(10 * per).Within(1e-6));
            Assert.That(Waterworks.LockDemandM3s(canal), Is.EqualTo(10 * per / 86_400d).Within(1e-9));

            // A new day: the day before's still counts, then it is gone.
            works.NewLockDay();
            Assert.That(canal.LockWaterTodayM3, Is.EqualTo(0d));
            Assert.That(canal.LockWaterYesterdayM3, Is.EqualTo(10 * per).Within(1e-6));
            Assert.That(Waterworks.LockDemandM3s(canal), Is.EqualTo(10 * per / 86_400d).Within(1e-9));
            works.NewLockDay();
            Assert.That(Waterworks.LockDemandM3s(canal), Is.EqualTo(0d));

            // Fed from a river: enough, then too little; the canal takes no more than it is given.
            canal.SourceLevel = 1f;
            works.RecordLockings(canal.Id, 0, 40);
            double ask = Waterworks.NavigationDemandM3s(canal);
            Assert.That(ask, Is.EqualTo(Waterworks.LockDemandM3s(canal) + Waterworks.LossM3s(canal)).Within(1e-12));
            works.SetLockSupply(c => double.NaN);
            Assert.That(Waterworks.IsShort(canal), Is.False, "a lake or the sea: no limit");
            Assert.That(Waterworks.IntakeM3s(canal), Is.EqualTo(ask).Within(1e-12));
            works.SetLockSupply(c => ask * 2d);
            Assert.That(Waterworks.IsShort(canal), Is.False);
            works.SetLockSupply(c => ask * 0.5d);
            Assert.That(Waterworks.IsShort(canal), Is.True, "a busy flight on too little water");
            Assert.That(Waterworks.ShortM3s(canal), Is.EqualTo(ask * 0.5d).Within(1e-12));
            Assert.That(Waterworks.IntakeM3s(canal), Is.EqualTo(ask * 0.5d).Within(1e-12), "it takes what it is given");

            // A canal that starts dry has nothing to give its locks.
            canal.SourceLevel = float.NaN;
            works.SetLockSupply(c => 1e9);
            Assert.That(canal.SupplyM3s, Is.EqualTo(0d));
            Assert.That(Waterworks.IsShort(canal), Is.True);

            // A river spares what comes above its minimum flow.
            Assert.That(Waterworks.RiverSpareM3s(10d, 2d, 20d, 100), Is.EqualTo(10d).Within(1e-12));
            Assert.That(Waterworks.RiverSpareM3s(1d, 0d, 20d, 100), Is.EqualTo(0d));

            // Saved: the water drawn and whether the shortage was told; the same bytes again after a load.
            canal.ShortNoticed = true;
            byte[] saved = Save(works);
            var loaded = new Waterworks();
            using (var r = new BinaryReader(new MemoryStream(saved))) loaded.Read(r, null);
            WaterCanal back = loaded.Canal(canal.Id);
            Assert.That(back.LockWaterTodayM3, Is.EqualTo(canal.LockWaterTodayM3));
            Assert.That(back.ShortNoticed, Is.True);
            Assert.That(Save(loaded), Is.EqualTo(saved));

            // A weir lets water down by itself: no lockings.
            WaterCanal drain = works.BuildCanal(Plan(new Grid(192, (i, j) => 200f - i * Cell * 0.15f), CanalUse.Drainage), g, 0, false);
            Assert.That(Waterworks.LockingWaterM3(drain, drain.Locks[0]), Is.EqualTo(0d));
        }

        // ------------------------------------------------------------------ locks placed by hand (M13 wave 6)

        /// <summary>Ground at 10 m, 14 m from sample 80 on and 18 m from 120 on: a canal along it digs a 4 m cutting, then the plan puts a lock where the ground climbs again.</summary>
        static Grid Steps() => new Grid(192, (i, j) => i < 80 ? 10f : i < 120 ? 14f : 18f);

        [Test]
        public void ALockPlacedByHandTakesItsLiftFromTheGroundAndIsSavedAndTakenOut()
        {
            Grid g = Steps();
            var works = new Waterworks();
            WaterCanal canal = works.BuildCanal(Plan(g), g, 0, false);
            Assert.That(canal.Locks.Count, Is.EqualTo(1), "the plan's lock where the ground climbs past the cutting");
            CanalLock planned = canal.Locks[0];
            Assert.That(planned.RiseM, Is.EqualTo(8f).Within(0.01f));
            Assert.That(canal.Pounds[0].Level, Is.EqualTo(9.5f).Within(0.01f));

            // The checks, each with its reason before the click.
            Assert.That(works.PlanHandLock(g, new Soil(), canal.Id, 100 * Cell, 140 * Cell).Reason, Is.EqualTo("Click on the canal."));
            Assert.That(works.PlanHandLock(g, new Soil(), canal.Id, 12 * Cell, 96 * Cell).Reason, Is.EqualTo("Too near the end of the canal for a lock."));
            Assert.That(works.PlanHandLock(g, new Soil(), canal.Id, planned.X + 20f, 96 * Cell).Reason, Does.StartWith("Too near another lock"));
            Assert.That(works.PlanHandLock(g, new Soil(), canal.Id, 140 * Cell, 96 * Cell).Reason, Is.EqualTo("The ground is level here: no lock is needed."));
            Assert.That(works.PlanHandLock(g, new Soil(), 99, 100 * Cell, 96 * Cell).Reason, Is.EqualTo("No such canal."));

            // Where the cutting is: the stretch after it rises to the ground, 4 m; the plan's lock keeps the rest of its lift.
            LockPlacement p = works.PlanHandLock(g, new Soil(), canal.Id, 100 * Cell, 97 * Cell);
            Assert.That(p.Reason, Is.Null);
            Assert.That(p.Index, Is.EqualTo(0));
            Assert.That(p.Lock.RiseM, Is.EqualTo(4f).Within(0.01f));
            Assert.That(p.Lock.ByHand, Is.True);
            Assert.That(p.Lock.Navigable, Is.True);
            Assert.That(p.Lock.Along, Is.EqualTo(90 * Cell).Within(0.5f));
            Assert.That(p.CostCents, Is.GreaterThanOrEqualTo(WaterworksDesign.LockCents(true, 4f)), "priced like a planned lock");
            Assert.That(works.PlanHandLock(g, new Soil(), canal.Id, 100 * Cell, 97 * Cell, free: true).CostCents, Is.EqualTo(0));
            Assert.That(canal.Locks.Count, Is.EqualTo(1), "planning changes nothing");

            p.Lock.PaidCents = p.CostCents;
            long before = canal.CostCents, upkeep = canal.UpkeepCentsPerMonth;
            Assert.That(works.ApplyLockPlacement(p, g), Is.True);
            Assert.That(canal.Locks.Count, Is.EqualTo(2));
            Assert.That(canal.Locks[0].ByHand, Is.True);
            Assert.That(canal.Locks[1].RiseM, Is.EqualTo(4f).Within(0.01f), "the plan's lock now lifts the rest");
            Assert.That(canal.Pounds.Select(q => q.Level), Is.EqualTo(new[] { 9.5f, 13.5f, 17.5f }).Within(0.01f));
            Assert.That(g.Water.Get(canal.Pounds[1].BodyId).Level, Is.EqualTo(13.5f).Within(0.01f), "its pound filled at its new level");
            Assert.That(canal.CostCents, Is.EqualTo(before + p.CostCents));
            Assert.That(Waterworks.HandLockAt(canal, p.Lock.Along), Is.EqualTo(0));

            // Saved: placed by hand, and what was paid; older saves have neither.
            byte[] saved = Save(works);
            var loaded = new Waterworks();
            using (var r = new BinaryReader(new MemoryStream(saved))) loaded.Read(r, null);
            Assert.That(loaded.Canal(canal.Id).Locks[0].ByHand, Is.True);
            Assert.That(loaded.Canal(canal.Id).Locks[0].PaidCents, Is.EqualTo(p.CostCents));
            Assert.That(loaded.Canal(canal.Id).Locks[1].ByHand, Is.False);
            Assert.That(Save(loaded), Is.EqualTo(saved));

            // The plan's own lock cannot be taken out; the hand-placed one can, the canal back as it was.
            Assert.That(works.PlanRemoveHandLock(g, new Soil(), canal.Id, 1).Reason, Is.EqualTo("Only a lock placed by hand can be taken out."));
            LockPlacement out1 = works.PlanRemoveHandLock(g, new Soil(), canal.Id, 0);
            Assert.That(out1.Reason, Is.Null);
            Assert.That(works.ApplyLockPlacement(out1, g), Is.True);
            Assert.That(canal.Locks.Count, Is.EqualTo(1));
            Assert.That(canal.Locks[0].RiseM, Is.EqualTo(8f).Within(0.01f));
            Assert.That(canal.Pounds.Select(q => q.Level), Is.EqualTo(new[] { 9.5f, 17.5f }).Within(0.01f));

            // An undo gives back the relaying of roads too (#1808), but that was never on the canal's cost.
            const long relay = 123_456_00;
            Waterworks.TakeOffCost(canal, p.CostCents + relay, relay);
            Assert.That(canal.CostCents, Is.EqualTo(before));
            Assert.That(canal.UpkeepCentsPerMonth, Is.EqualTo(upkeep));
        }

        [Test]
        public void AHandPlacedLockStaysWhereTheCanalWouldNotStayNavigableWithoutIt()
        {
            Grid g = Steps();
            var works = new Waterworks();
            WaterCanal canal = works.BuildCanal(Plan(g), g, 0, false);
            LockPlacement p = works.PlanHandLock(g, new Soil(), canal.Id, 100 * Cell, 96 * Cell);
            Assert.That(works.ApplyLockPlacement(p, g), Is.True);

            // The ground beside the stretch after it raised far above the old water: without the lock, too deep a cutting.
            for (int j = 0; j < 192; j++)
            {
                for (int i = 92; i < 192; i++)
                {
                    if (Math.Abs(j - 96) >= 3) g.SetDelta(i, j, 30f);
                }
            }

            Assert.That(works.PlanRemoveHandLock(g, new Soil(), canal.Id, 0).Reason, Is.EqualTo("Without this lock the canal would not stay navigable."));
            Assert.That(works.PlanRemoveHandLock(g, new Soil(), canal.Id, 7).Reason, Is.EqualTo("No such lock."));
        }

        [Test]
        public void AWeirIsPlacedByHandOnACanalThatIsNotNavigable()
        {
            Grid g = Steps();
            var works = new Waterworks();
            WaterCanal canal = works.BuildCanal(Plan(g, CanalUse.Drainage), g, 0, false);
            LockPlacement p = works.PlanHandLock(g, new Soil(), canal.Id, 100 * Cell, 96 * Cell);
            Assert.That(p.Reason, Is.Null);
            Assert.That(p.Lock.Navigable, Is.False, "a weir");
            Assert.That(p.CostCents, Is.GreaterThanOrEqualTo(WaterworksDesign.LockCents(false, 4f)));
            Assert.That(p.CostCents, Is.LessThan(WaterworksDesign.LockCents(true, 4f)), "cheaper than a lock");
        }

        /// <summary>The bytes with the first run of <paramref name="cut"/> taken out.</summary>
        static byte[] Without(byte[] bytes, byte[] cut)
        {
            for (int at = 0; at + cut.Length <= bytes.Length; at++)
            {
                bool match = true;
                for (int k = 0; k < cut.Length && match; k++) match = bytes[at + k] == cut[k];
                if (!match) continue;
                var shorter = new byte[bytes.Length - cut.Length];
                Array.Copy(bytes, shorter, at);
                Array.Copy(bytes, at + cut.Length, shorter, at, bytes.Length - at - cut.Length);
                return shorter;
            }

            throw new InvalidOperationException("not found");
        }

        [Test]
        public void SavesFromBeforeLockWaterAndHandPlacedLocksStillLoad()
        {
            Grid g = Steps();
            var works = new Waterworks();
            WaterCanal canal = works.BuildCanal(Plan(g), g, 0, false);
            LockPlacement p = works.PlanHandLock(g, new Soil(), canal.Id, 100 * Cell, 96 * Cell);
            p.Lock.PaidCents = 0x0123456789ABCDEL;
            Assert.That(works.ApplyLockPlacement(p, g), Is.True);
            canal.Locks[1].PaidCents = 0x0FEDCBA987654321L;   // marks the plan's lock's tail too
            canal.LockWaterTodayM3 = 1234.5;
            canal.LockWaterYesterdayM3 = 6789.25;
            canal.ShortNoticed = true;
            canal.LockStoreM3 = 4321.75;
            byte[] now = Save(works);

            // Layout 9 added each canal's water for lockings; layout 8 each lock's "placed by hand" and price; layout 7 each canal's lock water.
            byte[] lockTail = new byte[] { 1 }.Concat(BitConverter.GetBytes(0x0123456789ABCDEL)).ToArray();
            byte[] canalTail = BitConverter.GetBytes(1234.5).Concat(BitConverter.GetBytes(6789.25)).Concat(new byte[] { 1 }).ToArray();
            byte[] plannedTail = new byte[] { 0 }.Concat(BitConverter.GetBytes(0x0FEDCBA987654321L)).ToArray();
            byte[] v8 = Without(now, BitConverter.GetBytes(4321.75));
            v8[0] = 8;
            byte[] v7 = Without(Without(v8, lockTail), plannedTail);
            v7[0] = 7;
            byte[] v6 = Without(v7, canalTail);
            v6[0] = 6;

            var eight = new Waterworks();
            using (var r = new BinaryReader(new MemoryStream(v8))) eight.Read(r, null);
            Assert.That(eight.Canal(canal.Id).Locks.Any(l => l.ByHand), Is.True);
            Assert.That(double.IsNaN(eight.Canal(canal.Id).LockStoreM3), Is.True, "before layout 9 the pounds are full");
            var nine = new Waterworks();
            using (var r = new BinaryReader(new MemoryStream(now))) nine.Read(r, null);
            Assert.That(nine.Canal(canal.Id).LockStoreM3, Is.EqualTo(4321.75));

            var seven = new Waterworks();
            using (var r = new BinaryReader(new MemoryStream(v7))) seven.Read(r, null);
            Assert.That(seven.Canal(canal.Id).Locks.Count, Is.EqualTo(2));
            Assert.That(seven.Canal(canal.Id).Locks.Any(l => l.ByHand), Is.False, "older locks were all the plan's");
            Assert.That(seven.Canal(canal.Id).LockWaterYesterdayM3, Is.EqualTo(6789.25));

            var six = new Waterworks();
            using (var r = new BinaryReader(new MemoryStream(v6))) six.Read(r, null);
            WaterCanal back = six.Canal(canal.Id);
            Assert.That(back.Locks.Select(l => l.RiseM), Is.EqualTo(canal.Locks.Select(l => l.RiseM)));
            Assert.That(back.LockWaterTodayM3, Is.EqualTo(0d));
            Assert.That(back.ShortNoticed, Is.False);
        }

        [Test]
        public void ShortOfWaterALockWaitsUntilThePoundsFillAgain()
        {
            var g = new Grid(192, (i, j) => i * Cell * 0.04f);
            var works = new Waterworks();
            WaterCanal canal = works.BuildCanal(Plan(g), g, 0, false);
            double per = Waterworks.LockingWaterM3(canal, canal.Locks[0]);
            double cap = Waterworks.LockStoreCapacityM3(canal);
            Assert.That(cap, Is.GreaterThanOrEqualTo(2d * per), "every lock can work, if slowly");

            // No known limit (a lake, the sea): the locks never wait.
            canal.SourceLevel = 1f;
            works.SetLockSupply(c => double.NaN);
            for (int k = 0; k < 1000; k++) Assert.That(works.DrawLockWater(canal.Id, 0, 1), Is.True);
            Assert.That(works.LockWaterWaitS(canal.Id, 0, 1), Is.EqualTo(0f));

            // A river that refills one locking an hour beyond the losses: the full pounds give what they hold, then the lock waits.
            double rate = per / 3600d;
            works.SetLockSupply(c => Waterworks.LossM3s(c) + rate);
            works.FillLockStores(0d);
            Assert.That(Waterworks.LockStoreM3(canal), Is.EqualTo(cap).Within(1e-6), "they start full");
            int drawn = 0;
            while (works.DrawLockWater(canal.Id, 0, 1)) drawn++;
            Assert.That(drawn, Is.EqualTo((int)Math.Floor(cap / per)));
            float wait = works.LockWaterWaitS(canal.Id, 0, 1);
            Assert.That(wait, Is.EqualTo((float)((per - Waterworks.LockStoreM3(canal)) / rate)).Within(1f));
            Assert.That(wait, Is.GreaterThan(0f).And.AtMost(3600f));

            // The same time in one step or in many fills the same water: it does not hang on the frame rate.
            byte[] before = Save(works);
            var other = new Waterworks();
            using (var r = new BinaryReader(new MemoryStream(before))) other.Read(r, null);
            other.SetLockSupply(c => Waterworks.LossM3s(c) + rate);
            works.FillLockStores(1800d);
            for (int k = 0; k < 1800; k++) other.FillLockStores(1d);
            Assert.That(other.Canal(canal.Id).LockStoreM3, Is.EqualTo(canal.LockStoreM3).Within(1e-3));
            works.FillLockStores(wait);
            Assert.That(works.DrawLockWater(canal.Id, 0, 1), Is.True, "filled again, the next locking goes");

            // A dry source never fills them: the wait is a day at most, not out of use.
            works.SetLockSupply(c => 0d);
            while (works.DrawLockWater(canal.Id, 0, 1)) { }
            Assert.That(works.LockWaterWaitS(canal.Id, 0, 1), Is.EqualTo(Waterworks.MaxWaterWaitS));

            // The gate: boats queued and the chamber free, but no water: it waits, and routes count the wait.
            (WaterwayNetwork net, int a, int b) = Canal();
            var traffic = new BoatTraffic(net);
            CanalLockGate gate = Gate();
            traffic.SetGate(LockKey, gate);
            Boat boat = traffic.Spawn(Barge(), a, b, "test");
            gate.RequestPassage(LockKey, boat);
            Assert.That(gate.Waiting, Is.EqualTo(1));
            gate.Step(1f, null, n => false);
            Assert.That(gate.WaitingForWater, Is.True);
            Assert.That(gate.Working, Is.False);
            Assert.That(gate.Waiting, Is.EqualTo(1), "the boat keeps its place");
            gate.WaterWaitSeconds = 900f;
            Assert.That(traffic.LockSeconds(LockKey), Is.EqualTo(1500f), "the locking and the wait");
            int asked = 0;
            gate.Step(1f, null, n => { asked = n; return true; });
            Assert.That(gate.WaitingForWater, Is.False);
            Assert.That(gate.Working, Is.True);
            Assert.That(asked, Is.EqualTo(gate.ChamberUp == gate.OnUpperSide(boat.Position) ? 1 : 2), "a turn first draws a second chamber");
        }
    }
}
