using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using NUnit.Framework;
using OpenSquare.Core.Underground;

namespace OpenSquare.Tests
{
    /// <summary>Stations below ground as rooms the tunnels run into (#1679).</summary>
    public class StationRoomsTests
    {
        static TunnelBore Bore(float x, float from = 0f, float to = 500f, float radius = 3f) => new TunnelBore
        {
            Path = new[] { new Vector3(x, 0f, from), new Vector3(x, 0f, to) }, Use = TunnelUse.Metro, Outline = BoreOutline.Round(radius, 2f), FloorLevel = -0.3f,
            Start = TunnelMouth.Opens(TunnelPortalKind.Headwall), End = TunnelMouth.Opens(TunnelPortalKind.Headwall),
        };

        static StationHall Hall(float from, float to, float left, float right, float x = 0f, float y = 0f) =>
            new StationHall { Path = new[] { new Vector3(x, y, from), new Vector3(x, y, to) }, Left = left, Right = right };

        [Test]
        public void ABoreLeavesItsLiningOutInTheHallAndTheHallHoldsItWhole()
        {
            TunnelBore bore = Bore(0f);
            List<TunnelBore> rooms = StationRooms.Cut(new[] { bore }, new[] { Hall(200f, 320f, -2f, 7f) });

            Assert.That(rooms.Count, Is.EqualTo(1));
            Assert.That(rooms[0].Room, Is.True);
            Assert.That(bore.Gaps.Length, Is.EqualTo(1));
            Assert.That(bore.Gaps[0].From, Is.EqualTo(200f).Within(0.1f));
            Assert.That(bore.Gaps[0].To, Is.EqualTo(320f).Within(0.1f));
            // Walls at -3.3 (the bore's own side and a margin) and at 7.
            Assert.That(rooms[0].Outline.HalfWidth * 2f, Is.EqualTo(10.3f).Within(0.01f));
            Assert.That(rooms[0].Path[0].X, Is.EqualTo(1.85f).Within(0.01f), "right of a line running north is east");
            Assert.That(rooms[0].Outline.Roof, Is.GreaterThanOrEqualTo(bore.Outline.Roof));
        }

        [Test]
        public void TheOpeningsLieInTheEndWallsAlone()
        {
            TunnelBore bore = Bore(0f);
            TunnelBore room = StationRooms.Cut(new[] { bore }, new[] { Hall(200f, 320f, -2f, 7f) })[0];
            List<HolePiece> holes = HolePiece.Into(room, new[] { bore, room });
            Assert.That(holes.Count, Is.EqualTo(2));
            Assert.That(holes.Any(h => h.Cuts(new Vector3(0f, 1f, 200f))) && holes.Any(h => h.Cuts(new Vector3(0f, 1f, 320f))), Is.True);
            float side = room.Path[0].X - room.Outline.HalfWidth;
            for (float z = 200f; z <= 320f; z += 1f) Assert.That(holes.Any(h => h.Cuts(new Vector3(side, 1f, z))), Is.False, "the side wall is whole");
        }

        [Test]
        public void TwoPlatformsFacingEachOtherShareOneHall()
        {
            TunnelBore a = Bore(-2f), b = Bore(2f);
            List<TunnelBore> rooms = StationRooms.Cut(new[] { a, b }, new[] { Hall(200f, 320f, -3f, 8f), Hall(190f, 300f, -8f, 3f) });
            Assert.That(rooms.Count, Is.EqualTo(1));
            Assert.That(rooms[0].Outline.HalfWidth, Is.EqualTo(8f).Within(0.01f));
            Assert.That(rooms[0].Length, Is.EqualTo(130f).Within(0.1f));
            Assert.That(a.Gaps.Length, Is.EqualTo(1));
            Assert.That(b.Gaps.Length, Is.EqualTo(1));
        }

        [Test]
        public void HallsOnALineTheOtherWayRoundJoinToo()
        {
            var back = new StationHall { Path = new[] { new Vector3(4f, 0f, 320f), new Vector3(4f, 0f, 200f) }, Left = -3f, Right = 8f };
            StationHall one = StationRooms.Merged(new[] { Hall(200f, 320f, -8f, 3f), back }).Single();
            Assert.That(one.Right - one.Left, Is.EqualTo(15f).Within(0.01f), "from 8 m left of the first line to 3 m beyond the second, or the other way round");
        }

        [Test]
        public void StationsOverEachOtherOrApartStayApart()
        {
            Assert.That(StationRooms.Merged(new[] { Hall(200f, 320f, -8f, 8f), Hall(200f, 320f, -8f, 8f, y: -12f) }).Count, Is.EqualTo(2));
            Assert.That(StationRooms.Merged(new[] { Hall(200f, 320f, -8f, 8f), Hall(200f, 320f, -8f, 8f, x: 30f) }).Count, Is.EqualTo(2));
            Assert.That(StationRooms.Merged(new[] { Hall(200f, 320f, -8f, 8f), Hall(400f, 520f, -8f, 8f) }).Count, Is.EqualTo(2));
        }

        [Test]
        public void ABoreBesideOrUnderAHallKeepsItsLining()
        {
            TunnelBore beside = Bore(20f), under = Bore(0f);
            for (int i = 0; i < 2; i++) under.Path[i].Y = -10f;
            Assert.That(StationRooms.Cut(new[] { beside, under }, new[] { Hall(200f, 320f, -8f, 8f) }), Is.Empty);
            Assert.That(beside.Gaps, Is.Null);
            Assert.That(under.Gaps, Is.Null);
        }

        [Test]
        public void TwoStationsOnOneTunnelEachGetAGapOfTheirOwn()
        {
            TunnelBore bore = Bore(0f);
            Assert.That(StationRooms.Cut(new[] { bore }, new[] { Hall(60f, 180f, -8f, 8f), Hall(300f, 420f, -8f, 8f) }).Count, Is.EqualTo(2));
            Assert.That(bore.Gaps.Length, Is.EqualTo(2));
        }

        [Test]
        public void AHallOverAJointOfTwoTracksOpensBoth()
        {
            TunnelBore a = Bore(0f, 0f, 250f), b = Bore(0f, 250f, 500f);
            a.End = b.Start = default;
            Assert.That(StationRooms.Cut(new[] { a, b }, new[] { Hall(200f, 320f, -8f, 8f) }).Count, Is.EqualTo(1));
            Assert.That(a.Gaps[0].To, Is.EqualTo(250f).Within(0.01f));
            Assert.That(b.Gaps[0].From, Is.EqualTo(0f).Within(0.01f));
            Assert.That(b.Gaps[0].To, Is.EqualTo(70f).Within(0.1f));
        }

        [Test]
        public void TheCameraGoesFromTheTunnelIntoTheStationAndOnAgain()
        {
            TunnelBore bore = Bore(0f);
            TunnelBore room = StationRooms.Cut(new[] { bore }, new[] { Hall(200f, 320f, -8f, 8f) })[0];
            TunnelBoreRegistry.Clear();
            var source = new Source { Bores = { bore, room } };
            TunnelBoreRegistry.Register(source);
            TunnelBoreRegistry.Refresh();
            try
            {
                float high(float x, float z) => 30f;
                for (float z = 190f; z <= 330f; z += 5f)
                {
                    Assert.That(TunnelCamera.Reach(new Vector3(0f, 1.6f, z), new Vector3(0f, 2.2f, z - 8f), high, out bool inside), Is.EqualTo(1f).Within(0.01f), $"chasing at {z}");
                    Assert.That(inside, Is.True);
                }

                Assert.That(TunnelBoreRegistry.TryLocate(new Vector3(6f, 1.5f, 260f), 0f, out BoreSpot spot), Is.True, "on the platform");
                Assert.That(spot.Bore, Is.SameAs(room));
            }
            finally
            {
                TunnelBoreRegistry.Clear();
            }
        }

        [Test]
        public void AnOldStationsPlatformsAreDrawnWithItsHall()
        {
            TunnelBore bore = Bore(0f);
            StationHall hall = Hall(200f, 320f, -11f, 11f);
            hall.PlatformLeft = hall.PlatformRight = 6f;
            hall.PlatformHeight = 1f;
            TunnelBore room = StationRooms.Cut(new[] { bore }, new[] { hall })[0];
            Assert.That(room.WalkwayLeft && room.WalkwayRight, Is.True);
            var inside = new List<InsideVertex>();
            TunnelInsides.Build(room, 0f, room.Length, inside);
            Assert.That(inside.Any(v => Math.Abs(v.Position.Y - 1f) < 1e-3f && Math.Abs(v.Position.X - 5f) < 0.01f), Is.True, "the platform's edge, 5 m from the track");
        }

        sealed class Source : ITunnelBores
        {
            public List<TunnelBore> Bores { get; } = new List<TunnelBore>();
            public uint BoresVersion => 1;
            public void AddBores(List<TunnelBore> into) => into.AddRange(Bores);
        }
    }
}
