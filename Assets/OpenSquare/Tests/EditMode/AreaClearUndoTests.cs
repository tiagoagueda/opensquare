using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Undo;
using OpenSquare.Simulation.Assets;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>The undo of an area bulldoze (issue #828): the props and trees it took, for the minute.</summary>
    public class AreaClearUndoTests
    {
        static AreaBulldoze.Item Prop(string id, float x, float z, float yaw) =>
            new AreaBulldoze.Item(DemolitionFilter.Props, new RemovePlacedAssetsCommand(new float2(x, z), 0.1f),
                new Bezier3(new float3(x, 0f, z), new float3(x, 0f, z), new float3(x, 0f, z), new float3(x, 0f, z)), 1.5f,
                assetId: id, assetPosition: new float2(x, z), assetYaw: yaw);

        static AreaBulldoze.Item Road() =>
            new AreaBulldoze.Item(DemolitionFilter.Roads, new BulldozeRoadCommand(new float3(0f, 0f, 0f), 0.1f), Bezier3.Line(float3.zero, new float3(10f, 0f, 0f)), 4f);

        [Test]
        public void OnlyPropsAndTreesAreKeptForUndoAndCostNothing()
        {
            var chosen = new List<AreaBulldoze.Item> { Road(), Prop("a.pack/bench", 1f, 2f, 90f), Prop("a.pack/oak", 3f, 4f, 0f) };
            UndoEntry<ISimCommand> entry = AreaClearUndo.EntryFor(chosen, 100, 5.0);
            Assert.That(entry, Is.Not.Null);
            Assert.That(entry.Kind, Is.EqualTo(UndoKind.AreaClear));
            Assert.That(entry.Count, Is.EqualTo(2), "the road is not put back");
            Assert.That(entry.CostCents, Is.EqualTo(0));
            var restore = (RestoreAreaPropsCommand)entry.Inverse;
            Assert.That(restore.AssetIds, Is.EqualTo(new[] { "a.pack/bench", "a.pack/oak" }));
            Assert.That(restore.Positions[1], Is.EqualTo(new float2(3f, 4f)));
            Assert.That(restore.Yaws[0], Is.EqualTo(90f));
            Assert.That(restore.Validate(), Is.Null);
        }

        [Test]
        public void ClearingOnlyRoadsLeavesNothingToUndo()
        {
            Assert.That(AreaClearUndo.EntryFor(new List<AreaBulldoze.Item> { Road() }, 100, 5.0), Is.Null);
            Assert.That(AreaClearUndo.EntryFor(new List<AreaBulldoze.Item>(), 100, 5.0), Is.Null);
        }

        [Test]
        public void ARestoreOfMismatchedListsOrTooManyIsRefused()
        {
            Assert.That(new RestoreAreaPropsCommand(1, new[] { "a/b" }, new float2[0], new float[0]).Validate(), Is.Not.Null);
            int over = AreaSelection.MaxItems + 1;
            Assert.That(new RestoreAreaPropsCommand(1, new string[over], new float2[over], new float[over]).Validate(), Is.Not.Null);
        }

        [Test]
        public void ARestoreNeedsToPlacePropsWhereTheyStood()
        {
            using var world = new World("restore props");
            var restore = new RestoreAreaPropsCommand(1, new[] { "a/b" }, new[] { new float2(5f, 6f) }, new[] { 0f });
            Assert.That(restore.PermissionsIn(world.EntityManager).ToArray(), Is.EqualTo(new[] { Permissions.PropsPlace }));
            Assert.That(restore.PlacesIn(world.EntityManager).ToArray(), Is.EqualTo(new[] { new float2(5f, 6f) }));
        }

        [Test]
        public void ARestoreMoreThanAMinuteLateIsRefusedOnTheTick()
        {
            using var world = new World("late restore");
            var restore = new RestoreAreaPropsCommand(10, new[] { "a/b" }, new[] { new float2(5f, 6f) }, new[] { 0f });
            restore.Apply(world.EntityManager, 10 + UndoBuildCommand.MaxTicks + 1);
            Assert.That(restore.Undone, Is.EqualTo(0));
            Assert.That(restore.Reason, Is.EqualTo("Too late to undo: it was built too long ago."));
        }
    }
}
