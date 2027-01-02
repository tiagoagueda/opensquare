using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using NUnit.Framework;
using OpenSquare.Core.Underground;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Whether what a landmark or building keeps below ground may be dug where it is placed (issue #1688,
    /// <see cref="SitingCheck"/>): what refuses it and where they meet, and the price of the lines it moves.
    /// </summary>
    public class SitingCheckTests
    {
        static UndergroundVolume Room(float x, float z, float size = 20f, float top = 0f, float bottom = -10f, int detail = AssetUnderground.LandmarkDetail) =>
            UndergroundVolume.Box(new UndergroundOwner(UndergroundKind.Foundation, -1, detail), x, z, Vector2.UnitY, size, size, top, bottom);

        /// <summary>A bore 6 m wide and high along x, in pieces of 10 m, as the index gives a tunnel.</summary>
        static List<UndergroundVolume> Along(UndergroundKind kind, long id, float z, float y, float from = -100f, float to = 100f, float radius = 3f)
        {
            var list = new List<UndergroundVolume>();
            for (float x = from; x < to; x += 10f) list.Add(new UndergroundVolume(new UndergroundOwner(kind, id), new Vector3(x, y, z), new Vector3(x + 10f, y, z), radius, radius));
            return list;
        }

        [Test]
        public void EverythingButLinesAndFoundationsRefusesIt()
        {
            foreach (UndergroundKind kind in new[] { UndergroundKind.Tunnel, UndergroundKind.Station, UndergroundKind.CarPark, UndergroundKind.Gallery })
            {
                Assert.That(SitingCheck.Judge(new[] { Room(0, 0) }, Along(kind, 5, 0, -8f)).Blocked, Is.True, kind.ToString());
                Assert.That(SitingCheck.Judge(new[] { Room(0, 0) }, Along(kind, 5, 0, -14f)).Blocked, Is.False, kind + ": it passes under");
                Assert.That(SitingCheck.Judge(new[] { Room(0, 0) }, Along(kind, 5, 14, -8f)).Blocked, Is.False, kind + ": it passes beside");
            }

            Assert.That(SitingCheck.Judge(new[] { Room(0, 0) }, Along(UndergroundKind.Foundation, 5, 0, -8f)).Blocked, Is.False, "basements are kept apart above ground");
            Assert.That(SitingCheck.Action((UndergroundKind)29), Is.EqualTo(ClashAction.Block), "a kind added later is in the way");
            Assert.That(SitingCheck.Relevant & ClashCheck.Mask(UndergroundKind.Foundation), Is.Zero);
            Assert.That(SitingCheck.Relevant & ClashCheck.Mask(UndergroundKind.Tunnel), Is.Not.Zero);
        }

        [Test]
        public void ItSaysWhatIsInTheWayAndWhere()
        {
            // Two units 200 m apart; the tunnel runs under the second, another under both of its sides.
            var rooms = new[] { Room(0, 0), Room(0, 200) };
            List<UndergroundVolume> there = Along(UndergroundKind.Tunnel, 5, 205, -8f);
            there.AddRange(Along(UndergroundKind.Station, 9, 191, -6f));
            SitingVerdict v = SitingCheck.Judge(rooms, there);
            Assert.That(v.Blocking.Count, Is.EqualTo(2), "one entry for each thing, not for each piece of it");
            Assert.That(v.Blocking[0].Owner.Id, Is.EqualTo(5));
            Assert.That(v.Blocking[0].Room, Is.EqualTo(1));
            Assert.That(v.Blocking[0].Volumes.Count, Is.EqualTo(2), "the two pieces inside the room");
            Assert.That(v.Blocking[0].HalfWidth, Is.EqualTo(3f), "a ring as wide as what is in the way");
            Assert.That(v.Blocking[0].At.Z, Is.EqualTo(205f).Within(0.01f));
            Assert.That(v.Blocking[0].At.X, Is.InRange(-10f, 10f));
            Assert.That(v.Blocking[0].At.Y, Is.EqualTo(-8f).Within(0.01f));
            Assert.That(v.Blocking[1].At.Z, Is.EqualTo(191f).Within(0.01f));
        }

        [Test]
        public void ATunnelSaysWhatItRunsIntoAndWhereItMeetsIt() // #2006
        {
            // A tunnel along x through one basement in two boxes, a station beside it, and a pipe.
            List<UndergroundVolume> tunnel = Along(UndergroundKind.Tunnel, -1, 0, -8f);
            UndergroundVolume Cellar(long id, float x, float z, float size) =>
                UndergroundVolume.Box(new UndergroundOwner(UndergroundKind.Foundation, id), x, z, Vector2.UnitY, size, size, 0f, -10f);
            var there = new List<UndergroundVolume> { Cellar(4, 40, 0, 20), Cellar(4, 60, 5, 20), Cellar(6, 0, 40, 20) };
            there.AddRange(Along(UndergroundKind.Station, 4, 5, -8f, -90f, -80f));
            there.AddRange(Along(UndergroundKind.UtilityLine, 9, 0, -8f, -50f, -40f, 0.5f));
            List<InTheWay> found = SitingCheck.Along(tunnel, there);
            Assert.That(found.Select(w => (w.Owner.Kind, w.Owner.Id)), Is.EqualTo(new[] { (UndergroundKind.Foundation, 4L), (UndergroundKind.Station, 4L) }),
                "each thing once, by kind and id; the cellar beside it and the pipe, which is moved, are not");
            Assert.That(found[0].Volumes.Count, Is.EqualTo(2), "both boxes, for the underground view");
            Assert.That(found[0].At.X, Is.InRange(30f, 70f));
            Assert.That(found[0].At.Z, Is.EqualTo(0f).Within(0.01f), "on the tunnel's axis, not in the middle of the building");
            Assert.That(found[0].At.Y, Is.EqualTo(-8f).Within(0.01f));
            Assert.That(found[0].HalfWidth, Is.EqualTo(3f), "as wide as the tunnel, however large the cellar is");
            Assert.That(tunnel[found[0].Room].A.X, Is.InRange(30f, 70f), "the piece that meets it");
            Assert.That(found[1].At.X, Is.InRange(-90f, -80f));
            Assert.That(SitingCheck.Along(tunnel, new[] { there[2] }), Is.Empty);

            // The ground a cavern wants round it counts, and the place is at the edge of what is too close.
            List<InTheWay> close = SitingCheck.Along(tunnel, new[] { there[2] }, 30f);
            Assert.That(close.Single().At.Z, Is.EqualTo(30f).Within(0.01f));
            Assert.That(close.Single().At.X, Is.InRange(-10f, 10f));
        }

        [Test]
        public void WhereOnlyItsSideReachesInThePlaceIsAtTheRoomsEdge()
        {
            UndergroundVolume beside = Along(UndergroundKind.Tunnel, 5, 12, -8f, 0f, 10f)[0];
            Vector3 at = SitingCheck.Meeting(Room(0, 0), beside);
            Assert.That(at.Z, Is.EqualTo(10f).Within(0.01f));
            Assert.That(at.X, Is.InRange(0f, 10f));
        }

        [Test]
        public void LinesAreMovedAtTheCarParksPrice()
        {
            UndergroundVolume room = Room(0, 0);
            List<UndergroundVolume> pipe = Along(UndergroundKind.UtilityLine, 7, 0, -2f, -53f, 57f, 0.5f);
            SitingVerdict v = SitingCheck.Judge(new[] { room }, pipe);
            ClashVerdict carPark = ClashCheck.Judge(new[] { room }, pipe, UndergroundKind.CarPark);
            Assert.That(v.Blocked, Is.False);
            Assert.That(v.RelocateCents, Is.GreaterThan(0));
            Assert.That(v.RelocateCents, Is.EqualTo(carPark.RelocateCents));
            Assert.That(v.Relocated, Is.EqualTo(carPark.Relocated));

            // Through two foundations that touch, the same pipe is moved once.
            SitingVerdict twice = SitingCheck.Judge(new[] { room, room }, pipe);
            Assert.That(twice.RelocateCents, Is.EqualTo(v.RelocateCents));
        }

        [Test]
        public void AnUpgradeAnswersOnlyForItsNewRooms()
        {
            var held = new[] { Room(0, 0) };
            var deeper = new[] { Room(0, 0, bottom: -30f) };
            List<UndergroundVolume> old = Along(UndergroundKind.Tunnel, 5, 0, -8f);
            old.AddRange(Along(UndergroundKind.UtilityLine, 7, 0, -2f, radius: 0.5f));
            SitingVerdict v = SitingCheck.Judge(deeper, old, held, heldPasses: true);
            Assert.That(v.Blocked, Is.False, "an older save has it so: it stays");
            Assert.That(v.RelocateCents, Is.Zero, "and nobody pays twice");

            List<UndergroundVolume> below = Along(UndergroundKind.Tunnel, 6, 0, -25f);
            Assert.That(SitingCheck.Judge(deeper, below, held, heldPasses: true).Blocked, Is.True, "a room it digs new");

            // Moved, it is dug again: only the lines were moved already.
            SitingVerdict moved = SitingCheck.Judge(deeper, old, held);
            Assert.That(moved.Blocked, Is.True);
            Assert.That(moved.RelocateCents, Is.Zero);
        }

        [Test]
        public void AnUpgradesNewRoomElsewhereOnTheSameStationIsRefused()
        {
            // One station box 200 m long is one volume; the old foundation reaches 2 m into its near end.
            UndergroundVolume box = UndergroundVolume.Box(new UndergroundOwner(UndergroundKind.Station, 9), 0f, 0f, Vector2.UnitX, 200f, 20f, -4f, -12f);
            var station = new List<UndergroundVolume> { box };
            var held = new[] { Room(-80, 18) };
            bool Refused(params UndergroundVolume[] rooms) => SitingCheck.Judge(rooms, station, held, heldPasses: true).Blocked;

            Assert.That(Refused(Room(-80, 18)), Is.False, "as it stood");
            Assert.That(Refused(Room(-80, 18, bottom: -30f)), Is.False, "deeper in the same place");
            Assert.That(Refused(Room(-80, 17.5f)), Is.False, "the newer model is measured half a metre off");
            Assert.That(Refused(Room(80, 18)), Is.True, "a new one at its far end");
            Assert.That(Refused(Room(-80, 10)), Is.True, "8 m further into it");
            Assert.That(Refused(Room(-80, 18), Room(80, 18)), Is.True, "the old one does not let the new one through");
            Assert.That(SitingCheck.Judge(new[] { Room(-80, 18), Room(80, 18) }, station, held, heldPasses: true).Blocking.Single().Room, Is.EqualTo(1), "the new one is named");

            // Two old foundations side by side are one place; either way round.
            var two = new[] { Room(-90, 0), Room(-70, 0) };
            Assert.That(SitingCheck.Judge(new[] { Room(-80, 0) }, station, two, heldPasses: true).Blocked, Is.False);
            var turned = new List<UndergroundVolume> { new UndergroundVolume(box.Owner, box.B, box.A, box.HalfWidth, box.HalfHeight) };
            Assert.That(SitingCheck.Judge(new[] { Room(-80, 0) }, turned, two, heldPasses: true).Blocked, Is.False);
            Assert.That(SitingCheck.Judge(new[] { Room(-50, 0) }, turned, two, heldPasses: true).Blocked, Is.True);
        }

        [Test]
        public void WhatMayPassARoomIsNotInItsWayButInTheNextOnes()
        {
            var rooms = new[] { Room(-50, 0), Room(50, 0) };
            List<UndergroundVolume> there = Along(UndergroundKind.Tunnel, 5, 0, -8f);
            SitingVerdict v = SitingCheck.Judge(rooms, there, passes: (t, room) => room.A.X < 0f);
            Assert.That(v.Blocking.Count, Is.EqualTo(1));
            Assert.That(v.Blocking[0].Room, Is.EqualTo(1));
        }

        [Test]
        public void NothingToDigOrNothingThereIsNoClash()
        {
            Assert.That(SitingCheck.Judge(new List<UndergroundVolume>(), Along(UndergroundKind.Tunnel, 5, 0, -8f)).Blocked, Is.False);
            Assert.That(SitingCheck.Judge(new[] { Room(0, 0) }, new List<UndergroundVolume>()).Blocked, Is.False);
            Assert.That(SitingCheck.Judge(null, null).Blocked, Is.False);
        }
    }
}
