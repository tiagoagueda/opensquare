using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Undo;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>The undo of stops, walls and canals an area bulldoze took, and the woodland permit's commands (M13 wave 2).</summary>
    public class AreaClearUndoWorksTests
    {
        static AreaBulldoze.Item Stop(float x, float z) =>
            new AreaBulldoze.Item(DemolitionFilter.Transport, new RemoveTransportFacilityCommand(new float3(x, 0f, z)),
                Bezier3.Line(new float3(x, 0f, z), new float3(x, 0f, z)), 4f,
                remake: new PlaceTransportFacilityCommand("bus-stop", new float3(x, 0f, z), 1.5f, 0));

        static AreaBulldoze.Item Wall(float x) =>
            new AreaBulldoze.Item(DemolitionFilter.Waterworks, new RemoveWallCommand(1), Bezier3.Line(new float3(x, 0f, 0f), new float3(x + 10f, 0f, 0f)), 1.5f,
                remake: new BuildWallCommand(WallKind.FloodWall, new[] { new float2(x, 0f), new float2(x + 10f, 0f) }, 4f, float.NaN, null, true, float.NaN, false));

        static AreaBulldoze.Item Canal(float x) =>
            new AreaBulldoze.Item(DemolitionFilter.Waterworks, new RemoveCanalCommand(2), Bezier3.Line(new float3(x, 0f, 0f), new float3(x + 20f, 0f, 0f)), 3f,
                remake: new DigCanalCommand(new[] { new float2(x, 0f), new float2(x + 20f, 0f) }, new[] { 6f, 6f }, new[] { 2f, 2f }, CanalBank.Earth, CanalUse.Drainage, false));

        [Test]
        public void EachKindOfWorkGetsAnUndoOfItsOwnAndRoadsGetNone()
        {
            var chosen = new List<AreaBulldoze.Item>
            {
                Stop(1f, 2f), Stop(3f, 4f), Wall(10f), Canal(30f),
                new AreaBulldoze.Item(DemolitionFilter.Roads, new BulldozeRoadCommand(float3.zero, 0.1f), Bezier3.Line(float3.zero, new float3(5f, 0f, 0f)), 4f),
            };
            List<UndoEntry<ISimCommand>> entries = AreaClearUndo.EntriesFor(chosen, 100, 5.0);
            Assert.That(entries.Select(e => e.Kind).ToArray(), Is.EqualTo(new[] { UndoKind.AreaClearStops, UndoKind.AreaClearWalls, UndoKind.AreaClearCanals }));
            Assert.That(entries.Select(e => e.Count).ToArray(), Is.EqualTo(new[] { 2, 1, 1 }));

            var stops = (RestoreAreaStopsCommand)entries[0].Inverse;
            Assert.That(stops.Types, Is.EqualTo(new[] { "bus-stop", "bus-stop" }));
            Assert.That(stops.Positions[1], Is.EqualTo(new float3(3f, 0f, 4f)));
            Assert.That(stops.Validate(), Is.Null);

            var walls = (RestoreAreaWallsCommand)entries[1].Inverse;
            Assert.That(walls.PointCounts, Is.EqualTo(new[] { 2 }));
            Assert.That(walls.Types, Is.EqualTo(new[] { -1 }), "no retaining type for a flood wall");
            Assert.That(float.IsNaN(walls.Foots[0]), Is.True, "a NaN foot is kept as it is");
            Assert.That(walls.Validate(), Is.Null);

            var canals = (RestoreAreaCanalsCommand)entries[2].Inverse;
            Assert.That(canals.Points.Length, Is.EqualTo(2));
            Assert.That(canals.Widths, Is.EqualTo(new[] { 6f, 6f }));
            Assert.That(canals.Validate(), Is.Null);
        }

        [Test]
        public void PropsAndTreesStillComeFirst()
        {
            var prop = new AreaBulldoze.Item(DemolitionFilter.Props, new RemovePlacedAssetsCommand(new float2(1f, 2f), 0.1f), Bezier3.Line(float3.zero, float3.zero), 1.5f,
                assetId: "a.pack/bench", assetPosition: new float2(1f, 2f), assetYaw: 0f);
            List<UndoEntry<ISimCommand>> entries = AreaClearUndo.EntriesFor(new List<AreaBulldoze.Item> { Stop(1f, 2f), prop }, 100, 5.0);
            Assert.That(entries.Select(e => e.Kind).ToArray(), Is.EqualTo(new[] { UndoKind.AreaClear, UndoKind.AreaClearStops }), "the stops are undone first");
            Assert.That(AreaClearUndo.EntriesFor(new List<AreaBulldoze.Item>(), 100, 5.0), Is.Empty);
        }

        [Test]
        public void ARestoreWithListsThatDoNotAddUpIsRefused()
        {
            Assert.That(new RestoreAreaStopsCommand(1, new[] { "a" }, new float3[0], new float[0], new int[0], new int[0]).Validate(), Is.Not.Null);
            Assert.That(new RestoreAreaStopsCommand(1, new[] { "a" }, new[] { float3.zero }, new[] { 0f }, new[] { 0 }, new[] { 999 }).Validate(), Is.Not.Null, "an unknown mitigation");
            Assert.That(new RestoreAreaWallsCommand(1, new[] { 2 }, new[] { -1 }, new[] { 3 }, new[] { 4f }, new[] { float.NaN }, new[] { float.NaN }, new[] { 1 },
                new[] { float2.zero, new float2(1f, 0f) }).Validate(), Is.Not.Null, "three points counted, two given");
            Assert.That(new RestoreAreaWallsCommand(1, new[] { 99 }, new[] { -1 }, new[] { 2 }, new[] { 4f }, new[] { float.NaN }, new[] { float.NaN }, new[] { 1 },
                new[] { float2.zero, new float2(1f, 0f) }).Validate(), Is.Not.Null, "an unknown wall kind");
            Assert.That(new RestoreAreaCanalsCommand(1, new[] { 0 }, new[] { 0 }, new[] { 2 }, new[] { float2.zero, new float2(1f, 0f) }, new[] { 5f }, new[] { 2f, 2f }).Validate(),
                Is.Not.Null, "a width missing");
        }

        [Test]
        public void ARestoreAskedForTheRightOfficesAndPlaces()
        {
            using var world = new World("restore works");
            var walls = (RestoreAreaWallsCommand)AreaClearUndo.EntriesFor(new List<AreaBulldoze.Item> { Wall(10f) }, 1, 5.0)[0].Inverse;
            Assert.That(walls.PermissionsIn(world.EntityManager).ToArray(), Is.Not.Empty);
            Assert.That(walls.PlacesIn(world.EntityManager).Count(), Is.GreaterThanOrEqualTo(2), "its ends, and its edges");
            var stops = new RestoreAreaStopsCommand(1, new[] { "bus-stop" }, new[] { new float3(5f, 0f, 6f) }, new[] { 0f }, new[] { 0 }, new[] { 0 });
            Assert.That(stops.PermissionsIn(world.EntityManager).ToArray(), Is.EqualTo(new[] { Permissions.TransportFacilities }));
            Assert.That(stops.PlacesIn(world.EntityManager).ToArray(), Is.EqualTo(new[] { new float2(5f, 6f) }));
        }

        [Test]
        public void ARestoreMoreThanAMinuteLateIsRefusedOnTheTick()
        {
            using var world = new World("late restore works");
            var stops = new RestoreAreaStopsCommand(10, new[] { "bus-stop" }, new[] { float3.zero }, new[] { 0f }, new[] { 0 }, new[] { 0 });
            stops.Apply(world.EntityManager, 10 + UndoBuildCommand.MaxTicks + 1);
            Assert.That(stops.Undone, Is.EqualTo(0));
            Assert.That(stops.Reason, Is.EqualTo("Too late to undo: it was built too long ago."));
        }

        [Test]
        public void TheWoodlandPermitIsTheStatesAndAskedForLikeAStateRoad()
        {
            var clear = new ClearWoodlandCommand(0f, 0f, 100f, 100f, 0f);
            Assert.That(CommandPermissions.For(clear), Is.EqualTo(Permissions.StateOversight));
            Assert.That(clear.Validate(), Is.Null);
            Assert.That(new ClearWoodlandCommand(0f, 0f, 999_999f, 100f, 0f).Validate(), Is.Not.Null, "off any map");
            Assert.That(CommandPermissions.For(new LobbyForWoodlandCommand(0f, 0f, 100f, 100f, 0f)), Is.EqualTo(Permissions.PoliticsLobby));
            Assert.That(CommandPermissions.For(new StateClearWoodlandCommand(0f, 0f, 100f, 100f, 0f)), Is.EqualTo(Permissions.StateOversight));
            Assert.That(new LobbyForWoodlandCommand(0f, 0f, 100f, 100f, 0f, 20000).Validate(), Is.Not.Null, "a share over 100 %");
        }

        [Test]
        public void TheStateClearingKeepsItsAreaInASavedProposal()
        {
            var payload = new StateClearWoodlandCommand(10f, 20f, 300f, 400f, 30f);
            Assert.That(payload.PayloadId, Is.EqualTo("state.woodland"));
            using var ms = new System.IO.MemoryStream();
            using (var w = new System.IO.BinaryWriter(ms)) payload.WritePayload(w);
            Assert.That(ms.ToArray().Length, Is.EqualTo(5 * sizeof(float)));
        }

        [Test]
        public void APermitToFellWoodForARoadIsAskedOfTheStateAndNamesItsStands()
        {
            var stands = new[] { new float2(32f, 32f), new float2(96f, 32f), new float2(160f, 32f) };
            var ask = new LobbyForFellingCommand(stands);
            Assert.That(CommandPermissions.For(ask), Is.EqualTo(Permissions.PoliticsLobby));
            Assert.That(ask.Validate(), Is.Null);
            Assert.That(new LobbyForFellingCommand(new float2[0]).Validate(), Is.Not.Null, "no stands");
            Assert.That(new LobbyForFellingCommand(new[] { new float2(999999f, 0f) }).Validate(), Is.Not.Null, "off the map");
            Assert.That(new LobbyForFellingCommand(new float2[FellingPermit.MaxStands + 1]).Validate(), Is.Not.Null, "too many");

            var allow = new StateAllowFellingCommand(stands);
            Assert.That(CommandPermissions.For(allow), Is.EqualTo(Permissions.StateOversight));
            Assert.That(allow.PayloadId, Is.EqualTo("state.felling"));
            using var ms = new System.IO.MemoryStream();
            using (var w = new System.IO.BinaryWriter(ms)) allow.WritePayload(w);
            Assert.That(ms.ToArray().Length, Is.EqualTo(sizeof(int) + 6 * sizeof(float)));
        }
    }
}
