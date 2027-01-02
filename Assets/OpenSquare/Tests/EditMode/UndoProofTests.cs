using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Commands.Net;
using OpenSquare.Core;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Terrain.Layers;
using OpenSquare.Core.Territory;
using OpenSquare.Core.Undo;
using OpenSquare.Core.Utilities;
using OpenSquare.Core.Zoning;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Utilities;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// An undo is proved from state every machine has, never from the
    /// sender's tick (issue #1070): what a modified client makes up is
    /// refused, a proof is its sender's alone and is used once, and a peer's
    /// decoded copy of an honest undo still matches.
    /// </summary>
    public class UndoProofTests
    {
        const int Me = 0, Other = 1;

        World m_World;
        EntityManager Em => m_World.EntityManager;

        [SetUp]
        public void SetUp()
        {
            m_World = new World("undo proofs");
            Entity clock = Em.CreateEntity(typeof(SimClock));
            Em.SetComponentData(clock, SimClock.Create(1, Core.Calendar.GameCalendar.DefaultStartMs));
            UtilityRules.Current = null;
            UtilityStatus.Clear();
        }

        [TearDown]
        public void TearDown()
        {
            MapSession.Close();
            ZoneCatalog.Clear();
            m_World.Dispose();
        }

        SimClock Clock
        {
            get
            {
                using EntityQuery q = Em.CreateEntityQuery(typeof(SimClock));
                return q.GetSingleton<SimClock>();
            }
        }

        void SetClock(ulong tick, long calendarMs)
        {
            using EntityQuery q = Em.CreateEntityQuery(typeof(SimClock));
            Entity e = q.GetSingletonEntity();
            SimClock c = Em.GetComponentData<SimClock>(e);
            c.Tick = tick;
            c.CalendarMs = calendarMs;
            Em.SetComponentData(e, c);
        }

        /// <summary>A water main changed to a bigger one by <see cref="Me"/>, as every machine applies and notes it.</summary>
        ChangeUtilityLineTypeCommand ABiggerMain(float z)
        {
            var build = new BuildUtilityLineCommand("water.pipe_150", new float3(0f, 0f, z), new float3(200f, 0f, z), editor: true);
            build.Apply(Em, 0);
            Assert.That(build.Built, Is.Not.EqualTo(Entity.Null), build.Reason);
            var change = new ChangeUtilityLineTypeCommand(new float3(100f, 0f, z), "water.pipe_300", editor: true);
            change.Apply(Em, Clock.Tick);
            Assert.That(change.Changed, Is.True, change.Reason);
            UndoLedger.Note(Em, change, Me);
            return change;
        }

        string TypeAt(float z) => Em.GetComponentData<UtilityLine>(UtilityEditor.FindLine(Em, new float3(100f, 0f, z), 5f)).Type.ToString();

        UndoNetworkEditCommand UndoOf(ISimCommand command) =>
            (UndoNetworkEditCommand)BuildUndo.EntryOf(command, Clock.CalendarMs, Clock.Tick, 0.0).Inverse;

        [Test]
        public void AnEditIsUndoneByItsOwnPlayerOnceAndByNobodyElse()
        {
            ChangeUtilityLineTypeCommand change = ABiggerMain(0f);
            UndoNetworkEditCommand undo = UndoOf(change);

            UndoNetworkEditCommand theirs = UndoOf(change);
            theirs.Issuer = Other;
            theirs.Apply(Em, Clock.Tick + 1);
            Assert.That(theirs.Undone, Is.EqualTo(0));
            Assert.That(theirs.Reason, Is.EqualTo(UndoLedger.NotYours), "another player's edit");
            Assert.That(TypeAt(0f), Is.EqualTo("water.pipe_300"));

            // The peer's copy: decoded from the wire, as every other machine gets it.
            var copy = (UndoNetworkEditCommand)CommandCodec.Decode(CommandCodec.Encode(undo));
            copy.Issuer = Me;
            copy.Apply(Em, Clock.Tick + 1);
            Assert.That(copy.Undone, Is.EqualTo(1), copy.Reason);
            Assert.That(TypeAt(0f), Is.EqualTo("water.pipe_150"));

            UndoNetworkEditCommand again = UndoOf(change);
            again.Apply(Em, Clock.Tick + 2);
            Assert.That(again.Undone, Is.EqualTo(0));
            Assert.That(again.Reason, Is.EqualTo(UndoLedger.NotYours), "the proof is used up");
        }

        [Test]
        public void AnUndoOfAnEditNeverMadeIsRefused()
        {
            // F36: a modified client sends a street's "undo" back to a cheaper section, with a large refund asked for.
            RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(0f, 0f, 500f), new float3(300f, 0f, 500f)), RoadPresets.Get(RoadPresets.LocalStreetParking),
                TerraformContext.ScenarioEditor, out _);
            var at = new float3(150f, 0f, 500f);
            Entity segment = RoadNetworkEditor.FindSegment(Em, at, RoadSpec.SnapRadius, out _);
            CrossSection now = SegmentCrossSection.Read(Em, segment);
            var forged = UndoNetworkEditCommand.ForSections(Clock.Tick,
                new[] { new SectionEdit(at, RoadPresets.Get(RoadPresets.LocalStreet), now, 1_000_000_000L, 0) }, TerraformContext.Game);
            Assert.That(forged.Validate(), Is.Null, "well formed");
            forged.Apply(Em, Clock.Tick);
            Assert.That(forged.Undone, Is.EqualTo(0));
            Assert.That(forged.RefundCents, Is.EqualTo(0));
            Assert.That(forged.Reason, Is.EqualTo(UndoLedger.NotYours));
            Assert.That(SegmentCrossSection.Read(Em, segment).Id, Is.EqualTo(now.Id), "the street as it was");

            // Making a road the state's again asks the state's permission, as the edit would.
            var toMotorway = UndoNetworkEditCommand.ForSections(Clock.Tick,
                new[] { new SectionEdit(at, RoadPresets.Get(RoadPresets.Motorway), now, 0, 0) }, TerraformContext.Game);
            Assert.That(toMotorway.PermissionsIn(Em), Has.No.Member(Core.Politics.Permissions.RoadsBuild));
        }

        [Test]
        public void AServiceBuildingOrZoningUndoWithNoProofIsRefused()
        {
            // F45 and F97: nothing ties these to a build of the sender's but the proof.
            UndoBuildCommand building = UndoBuildCommand.ForServiceBuilding(Clock.CalendarMs, Clock.Tick, 1);
            building.Apply(Em, Clock.Tick);
            Assert.That(building.Undone, Is.EqualTo(0));
            Assert.That(building.RefundCents, Is.EqualTo(0));
            Assert.That(building.Reason, Is.EqualTo(UndoLedger.NotYours));

            UndoBuildCommand zoning = UndoBuildCommand.ForZoning(Clock.CalendarMs, Clock.Tick, new[] { new int2(3, 4) }, new byte[] { 200 }, 0);
            zoning.Apply(Em, Clock.Tick);
            Assert.That(zoning.Undone, Is.EqualTo(0));
            Assert.That(zoning.Reason, Is.EqualTo(UndoLedger.NotYours));

            // With a proof the check passes (and finds nothing to take back here).
            UndoBuildCommand honest = UndoBuildCommand.ForServiceBuilding(Clock.CalendarMs, Clock.Tick, 1);
            UndoLedger.Keep(Em, Me, Clock.Tick, honest);
            honest.Apply(Em, Clock.Tick + 1);
            Assert.That(honest.Reason, Is.Not.EqualTo(UndoLedger.NotYours));
        }

        [Test]
        public void ARoadUndoNamesARecentStampOnly()
        {
            // F45: a stamp is shared state, so the sender could copy an old one; it must be recent on the calendar.
            long built = Clock.CalendarMs;
            SetClock(Clock.Tick, built + UndoBuildCommand.MaxStampAgeMs + 1);
            UndoBuildCommand old = UndoBuildCommand.ForRoads(UndoKind.Road, built, Clock.Tick, new[] { float3.zero });
            old.Apply(Em, Clock.Tick);
            Assert.That(old.Reason, Does.Contain("Too late"));

            UndoBuildCommand future = UndoBuildCommand.ForRoads(UndoKind.Road, Clock.CalendarMs + 1, Clock.Tick, new[] { float3.zero });
            future.Apply(Em, Clock.Tick);
            Assert.That(future.Reason, Does.Contain("Too late"), "a build from the future is a forged one");
        }

        [Test]
        public void AnAreaRestoreBuildsOnlyWhatItsSenderRemoved()
        {
            // F37: stops listed by a modified client are not built for nothing.
            var restore = new RestoreAreaStopsCommand(Clock.Tick, new[] { "bus-stop" }, new[] { new float3(5f, 0f, 6f) }, new[] { 0f }, new[] { 0 }, new[] { 0 });
            restore.Apply(Em, Clock.Tick);
            Assert.That(restore.Undone, Is.EqualTo(0));
            Assert.That(restore.Reason, Is.EqualTo(UndoLedger.NotYours));

            // A removal of the sender's is the proof: the remake its removal noted.
            UndoLedger.Keep(Em, Me, Clock.Tick, new PlaceTransportFacilityCommand("bus-stop", new float3(5f, 0f, 6f), 0f, 0));
            var theirs = new RestoreAreaStopsCommand(Clock.Tick, new[] { "bus-stop" }, new[] { new float3(5f, 0f, 6f) }, new[] { 0f }, new[] { 0 }, new[] { 0 })
                { Issuer = Other };
            theirs.Apply(Em, Clock.Tick);
            Assert.That(theirs.Reason, Is.EqualTo(UndoLedger.NotYours), "another player's removal");
            var elsewhere = new RestoreAreaStopsCommand(Clock.Tick, new[] { "bus-stop" }, new[] { new float3(50f, 0f, 6f) }, new[] { 0f }, new[] { 0 }, new[] { 0 });
            elsewhere.Apply(Em, Clock.Tick);
            Assert.That(elsewhere.Reason, Is.EqualTo(UndoLedger.NotYours), "not where it stood");
            Assert.That(UndoLedger.All(Em).Count, Is.EqualTo(1), "the proof is still there for its own restore");
        }

        [Test]
        public void ProofsGrowOldAndAreBounded()
        {
            var place = new PlaceTransportFacilityCommand("bus-stop", new float3(5f, 0f, 6f), 0f, 0);
            UndoLedger.Keep(Em, Me, 10, place);
            Assert.That(UndoLedger.Take(Em, Me, 10 + UndoBuildCommand.MaxTicks + 1, place), Is.False, "too old");
            Assert.That(UndoLedger.All(Em), Is.Empty, "and dropped");

            UndoLedger.Keep(Em, Me, 20, place);
            Assert.That(UndoLedger.Take(Em, Me, 19, place), Is.False, "not before it was made");
            Assert.That(UndoLedger.Take(Em, Me, 21, place), Is.True);

            for (int i = 0; i < UndoLedger.MaxProofs + 10; i++)
            {
                UndoLedger.Keep(Em, Me, 30, new PlaceTransportFacilityCommand("bus-stop", new float3(i, 0f, 0f), 0f, 0));
            }

            Assert.That(UndoLedger.All(Em).Count, Is.EqualTo(UndoLedger.MaxProofs));
        }

        [Test]
        public void ACanalLockUndoIsProvedFromItsProofNotItsTick()
        {
            // #1094: the lock's undo took the sender's tick for its minute, so a forged fresh tick refunded an old lock.
            ulong placed = Clock.Tick + 10;
            Assert.That(UndoLedger.NeedsProof(RemoveCanalLockCommand.ForUndo(7, 120f, placed)), Is.True);
            Assert.That(UndoLedger.NeedsProof(new RemoveCanalLockCommand(7, 120f)), Is.False, "taking a lock out by hand pays, and needs none");

            RemoveCanalLockCommand forged = RemoveCanalLockCommand.ForUndo(7, 120f, placed);
            forged.Apply(Em, placed + 1);
            Assert.That(forged.Removed, Is.False);
            Assert.That(forged.RefundCents, Is.EqualTo(0));
            Assert.That(forged.Reason, Is.EqualTo(UndoLedger.NotYours), "no lock of the sender's was placed");

            // The proof placing it left (UndoLedger.Note): this canal, this place, this tick, this player.
            UndoLedger.Keep(Em, Me, placed, RemoveCanalLockCommand.ForUndo(7, 120f, placed));

            RemoveCanalLockCommand laterTick = RemoveCanalLockCommand.ForUndo(7, 120f, placed + 500);
            laterTick.Apply(Em, placed + 501);
            Assert.That(laterTick.Reason, Is.EqualTo(UndoLedger.NotYours), "a tick the sender made up");

            RemoveCanalLockCommand elsewhere = RemoveCanalLockCommand.ForUndo(7, 300f, placed);
            elsewhere.Apply(Em, placed + 1);
            Assert.That(elsewhere.Reason, Is.EqualTo(UndoLedger.NotYours), "another lock");

            RemoveCanalLockCommand theirs = RemoveCanalLockCommand.ForUndo(7, 120f, placed);
            theirs.Issuer = Other;
            theirs.Apply(Em, placed + 1);
            Assert.That(theirs.Reason, Is.EqualTo(UndoLedger.NotYours), "another player's lock");
            Assert.That(UndoLedger.All(Em).Count, Is.EqualTo(1), "the proof is still there for its own undo");

            // The peer's copy of the honest undo matches; there is no canal here, so nothing is taken out and the proof stays (#2006).
            var copy = (RemoveCanalLockCommand)CommandCodec.Decode(CommandCodec.Encode(RemoveCanalLockCommand.ForUndo(7, 120f, placed)));
            copy.Issuer = Me;
            copy.Apply(Em, placed + 1);
            Assert.That(copy.Reason, Is.Not.EqualTo(UndoLedger.NotYours));
            Assert.That(copy.Answer, Is.EqualTo(UndoAnswer.Gone));
            Assert.That(UndoLedger.All(Em).Count, Is.EqualTo(1));
        }

        [Test]
        public void AProofIsReadWithoutUsingItUp() // #2006
        {
            var undo = new PlaceTransportFacilityCommand("bus-stop", new float3(5f, 0f, 6f), 0f, 0);
            UndoLedger.Keep(Em, Other, 10, undo, new byte[] { 9 });
            UndoLedger.Keep(Em, Me, 10, undo, new byte[] { 1, 2, 3 });
            for (ulong tick = 11; tick < 13; tick++)
            {
                Assert.That(UndoLedger.Holds(Em, Me, tick, undo, out _, out byte[] kept), Is.True);
                Assert.That(kept, Is.EqualTo(new byte[] { 1, 2, 3 }));
            }

            Assert.That(UndoLedger.Holds(Em, Me, 13, undo, out UndoProof proof), Is.True);
            UndoLedger.Use(Em, proof);
            Assert.That(UndoLedger.Holds(Em, Me, 13, undo, out _), Is.False);
            Assert.That(UndoLedger.Holds(Em, Other, 13, undo, out _, out byte[] theirs), Is.True, "the other player's is untouched");
            Assert.That(theirs, Is.EqualTo(new byte[] { 9 }), "with what was kept with it");
            UndoLedger.Use(Em, proof);
            Assert.That(UndoLedger.All(Em).Count, Is.EqualTo(1), "used up once");
        }

        [Test]
        public void EveryCommandThatNeedsAProofSaysWhatCameOfIt() // #2006
        {
            // The history keeps a step only for what says it was refused, so no undo may be left out.
            var silent = new System.Collections.Generic.List<string>();
            foreach (System.Type t in typeof(BuildUndo).Assembly.GetTypes())
            {
                if (t.IsAbstract || !typeof(ISimCommand).IsAssignableFrom(t) || typeof(IUndoCommand).IsAssignableFrom(t)) continue;
                if (t.Name.StartsWith("Undo") || t.Name.StartsWith("RestoreArea") || t.Name.StartsWith("RestorePlatforms")) silent.Add(t.Name);
            }

            Assert.That(silent, Is.Empty);
            Assert.That(typeof(IUndoCommand).IsAssignableFrom(typeof(RemoveCanalLockCommand)), Is.True);
        }

        [Test]
        public void ARefusedZoningUndoKeepsItsProofAndOnePartlyDoneDoesNot() // #2006
        {
            ZoneCatalog.Set(new[] { Zone(0, "houses", LandUse.Residential) }, null);
            MapDefinition d = MapDefinition.Create(2048f, 2048f, 8f);
            var map = new TerrainMap(d, new FlatHeightSource(5f)) { Territory = TerritorySet.Default(d.Width, d.Length) };
            MapSession.Open(map, "undo proofs");
            const byte houses = 1;
            map.LandUsePlan.Paint(float2.zero, 60f, (byte)LandUse.IndustrialLight);
            int2 a = CellAt(map, float2.zero), b = CellAt(map, new float2(300f, 0f));
            map.LandUsePlan.Paint(new float2(300f, 0f), 60f, (byte)LandUse.IndustrialLight);
            UndoBuildCommand undo = UndoBuildCommand.ForZoning(Clock.CalendarMs, Clock.Tick, new[] { a, b }, new[] { houses, houses }, ZoningMap.NotZoned);
            UndoLedger.Keep(Em, Me, Clock.Tick, undo);
            undo.Apply(Em, Clock.Tick + 1);
            Assert.That(undo.Undone, Is.Zero);
            Assert.That(undo.Answer, Is.EqualTo(UndoAnswer.Refused), undo.Reason);
            Assert.That(UndoLedger.All(Em).Count, Is.EqualTo(1));

            // The plan lets houses in one of the two again: that one comes back, and the rest is not tried a second time.
            map.LandUsePlan.Paint(float2.zero, 60f, (byte)LandUse.Residential);
            undo.Apply(Em, Clock.Tick + 2);
            Assert.That(undo.Undone, Is.EqualTo(1), undo.Reason);
            Assert.That(undo.Answer, Is.EqualTo(UndoAnswer.Applied));
            Assert.That(UndoLedger.All(Em), Is.Empty);
            map.LandUsePlan.Paint(new float2(300f, 0f), 60f, (byte)LandUse.Residential);
            undo.Apply(Em, Clock.Tick + 3);
            Assert.That(undo.Reason, Is.EqualTo(UndoLedger.NotYours));
            Assert.That(map.Zoning.Get(0, b.x, b.y), Is.EqualTo(ZoningMap.NotZoned));
        }

        static ZoneRules Zone(int index, string id, LandUse plan) => new ZoneRules
        {
            Index = index, Id = id, Name = id, Group = "residential", PlanClasses = new[] { plan }, MaxHeight = 10f,
        };

        static int2 CellAt(TerrainMap map, float2 at) => (int2)math.floor((at - map.Definition.Min) / map.Zoning.CellSize);

        [Test]
        public void AZoningUndoChecksEveryCellAsTheZoningToolsDo()
        {
            // #1094: even with a proof, each cell is put back only where the zoning commands would zone it now.
            ZoneCatalog.Set(new[] { Zone(0, "houses", LandUse.Residential) }, null);
            MapDefinition d = MapDefinition.Create(2048f, 2048f, 8f);
            var map = new TerrainMap(d, new FlatHeightSource(5f)) { Territory = TerritorySet.Default(d.Width, d.Length) };
            MapSession.Open(map, "undo proofs");
            map.LandUsePlan.Paint(float2.zero, 60f, (byte)LandUse.Residential);
            map.LandUsePlan.Paint(new float2(1000f, 0f), 60f, (byte)LandUse.Residential);
            map.LandUsePlan.Paint(new float2(-300f, 0f), 60f, (byte)LandUse.IndustrialLight);
            const byte houses = 1;

            int2 inside = CellAt(map, float2.zero);                  // allowed: comes back
            int2 neighbours = CellAt(map, new float2(1000f, 0f));    // outside the city's boundary
            int2 industry = CellAt(map, new float2(-300f, 0f));      // the plan does not allow houses
            int2 unknown = CellAt(map, new float2(8f, 0f));          // a zone the rules do not have
            Assert.That(TerritoryLayer.MayPlan(map, new float2(1000f, 0f), false), Is.False);

            // A forged stroke: "these were houses before I took the zoning off", with a matching proof.
            UndoBuildCommand Forged() => UndoBuildCommand.ForZoning(Clock.CalendarMs, Clock.Tick,
                new[] { inside, neighbours, industry, unknown }, new byte[] { houses, houses, houses, 200 }, ZoningMap.NotZoned);
            UndoLedger.Keep(Em, Me, Clock.Tick, Forged());
            UndoBuildCommand undo = Forged();
            undo.Apply(Em, Clock.Tick + 1);
            Assert.That(undo.Undone, Is.EqualTo(1), undo.Reason);
            Assert.That(map.Zoning.Get(0, inside.x, inside.y), Is.EqualTo(houses));
            Assert.That(map.Zoning.Get(0, neighbours.x, neighbours.y), Is.EqualTo(ZoningMap.NotZoned), "never zoned outside the boundary");
            Assert.That(map.Zoning.Get(0, industry.x, industry.y), Is.EqualTo(ZoningMap.NotZoned), "never against the plan");
            Assert.That(map.Zoning.Get(0, unknown.x, unknown.y), Is.EqualTo(ZoningMap.NotZoned), "never a value the rules do not know");

            // Every cell is a place of the command, not a sample of 64.
            Assert.That(new System.Collections.Generic.List<float2>(undo.PlacesIn(Em)).Count, Is.EqualTo(4));

            // Nothing allowed at all: the reason, as the brush gives it.
            UndoBuildCommand Outside() => UndoBuildCommand.ForZoning(Clock.CalendarMs, Clock.Tick, new[] { neighbours }, new[] { houses }, ZoningMap.NotZoned);
            UndoLedger.Keep(Em, Me, Clock.Tick, Outside());
            UndoBuildCommand refused = Outside();
            refused.Apply(Em, Clock.Tick + 1);
            Assert.That(refused.Undone, Is.EqualTo(0));
            Assert.That(refused.Reason, Is.EqualTo("Outside the city's boundary."));
        }
    }
}
