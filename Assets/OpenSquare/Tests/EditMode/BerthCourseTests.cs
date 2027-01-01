using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using NUnit.Framework;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Shipping;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;

namespace OpenSquare.Tests
{
    /// <summary>
    /// A ship lies along the quay on the water side and gets there over water (#2127): the container feeder at quays facing
    /// several ways, one and two berths, a short quay, a river, a basin too narrow to turn in; and a tanker at a jetty.
    /// </summary>
    public class BerthCourseTests
    {
        const float L = 140f, B = 23f, Section = 50f;

        static Vector2 Facing(float yaw) => new Vector2((float)Math.Sin(yaw * Math.PI / 180), (float)Math.Cos(yaw * Math.PI / 180));

        static Vector2 Right(float yaw) => new Vector2(Facing(yaw).Y, -Facing(yaw).X);

        /// <summary>Quay sections side by side, their front edge through <paramref name="at"/>.</summary>
        static List<PortBerth> Quay(Vector2 at, float yaw, int sections) => Enumerable.Range(0, sections).Select(i =>
        {
            Vector2 p = at + Right(yaw) * ((i - (sections - 1) * 0.5f) * Section);
            return new PortBerth(i + 1, 0, p.X, p.Y, yaw, Section, 12f, 11f, PortMooringSide.Alongside);
        }).ToList();

        static ShipPlace Place(List<PortBerth> quay, int slot = 0, int count = 1, Func<Vector2, bool> water = null)
        {
            Assert.That(ShipPlace.TryAt(quay, slot, count, L, B, water, out ShipPlace place), Is.True);
            return place;
        }

        static Vector2[] Corners(Vector2 at, Vector2 heading, float length = L, float beam = B)
        {
            var side = new Vector2(heading.Y, -heading.X);
            return new[] { (1, 1), (1, -1), (-1, -1), (-1, 1), (0, 1), (0, -1), (1, 0), (-1, 0) }
                .Select(c => at + heading * (length * 0.5f * c.Item1) + side * (beam * 0.5f * c.Item2)).ToArray();
        }

        /// <summary>It sails its whole course with no jump, no sudden turn and no corner of its hull off the water.</summary>
        static void SailsOnWater(BerthCourse course, float metres, Func<Vector2, bool> water, float length = L, float beam = B)
        {
            course.At(0f, out Vector2 before, out Vector2 was);
            for (float x = 0f; x <= metres; x += 1f)
            {
                course.At(x, out Vector2 at, out Vector2 heading);
                Assert.That(heading.Length(), Is.EqualTo(1f).Within(1e-3f));
                Assert.That(Vector2.Distance(at, before), Is.LessThan(4f), $"{x} m from the berth");
                Assert.That(Vector2.Dot(heading, was), Is.GreaterThan(Math.Cos(8 * Math.PI / 180)), $"turns {x} m from the berth");
                foreach (Vector2 p in Corners(at, heading, length, beam)) Assert.That(water(p), Is.True, $"the hull is ashore at {p}, {x} m from the berth");
                before = at;
                was = heading;
            }
        }

        static readonly float[] Yaws = { 0f, 37f, 90f, 200f, 315f };

        [Test]
        public void ItLiesAlongTheQuayOnTheWaterSide([ValueSource(nameof(Yaws))] float yaw, [Values(-60f, 0f, 45f)] float from, [Values] bool leaving)
        {
            var quay = new Vector2(3_000f, -2_000f);
            bool Water(Vector2 p) => Vector2.Dot(p - quay, Facing(yaw)) > 0f;
            ShipPlace place = Place(Quay(quay, yaw, 4), water: Water);

            // As it was: bow first to the middle of the quay's deck.
            Vector2 deck = quay - Facing(yaw) * 19f, sea = quay + Facing(yaw + from) * 3_000f, way = Vector2.Normalize(deck - sea);
            Assert.That(Corners(deck, way).Count(p => !Water(p)), Is.GreaterThan(3));

            var course = new BerthCourse(leaving ? new[] { deck, sea } : new[] { sea, deck }, leaving, place, L, B, Water);
            Assert.That(course.Ashore, Is.Zero);
            course.At(0f, out Vector2 at, out Vector2 heading);
            Assert.That(Math.Abs(Vector2.Dot(heading, Facing(yaw))), Is.LessThan(1e-3f), "parallel to the quay");
            Assert.That(Vector2.Dot(at - quay, Right(yaw)), Is.Zero.Within(0.01f), "its middle at the middle of the berth");
            Assert.That(Vector2.Dot(at - quay, Facing(yaw)) - B * 0.5f, Is.EqualTo(ShipPlace.GapMetres).Within(0.01f), "clear of the wall");
            SailsOnWater(course, 1_500f, Water);

            // Where it joins its course it is on it, under way the way it goes.
            Assert.That(course.Reach, Is.LessThan(600f));
            course.At(course.Reach, out at, out heading);
            Assert.That(Vector2.Distance(at, Vector2.Lerp(deck, sea, course.Reach / Vector2.Distance(deck, sea))), Is.LessThan(0.5f));
            Assert.That(Vector2.Dot(heading, leaving ? -way : way), Is.GreaterThan(0.999f));
        }

        [Test]
        public void ItLeavesAsItLay([ValueSource(nameof(Yaws))] float yaw, [Values(-60f, 0f, 45f)] float from)
        {
            ShipPlace place = Place(Quay(default, yaw, 4));
            Vector2 deck = -Facing(yaw) * 19f, sea = Facing(yaw + from) * 3_000f;
            new BerthCourse(new[] { sea, deck }, false, place, L, B, null).At(0f, out Vector2 a, out Vector2 ha);
            new BerthCourse(new[] { deck, sea }, true, place, L, B, null).At(0f, out Vector2 b, out Vector2 hb);
            Assert.That(a, Is.EqualTo(b));
            Assert.That(Vector2.Dot(ha, hb), Is.EqualTo(1f).Within(1e-3f));
        }

        /// <summary>#2127: in from one side and out to the other, it lies one way.</summary>
        [Test]
        public void ItLiesOneWayWhateverItsCoursesInAndOut([ValueSource(nameof(Yaws))] float yaw, [Values(-60f, 60f)] float from)
        {
            bool Water(Vector2 p) => Vector2.Dot(p, Facing(yaw)) > 0f;
            ShipPlace place = Place(Quay(default, yaw, 6), 1, 2, Water);
            Vector2 deck = -Facing(yaw) * 19f, link = Facing(yaw + from) * 9_000f, sea = Facing(yaw + from) * 3_000f, other = Facing(yaw - from) * 3_000f;
            var bows = new List<Vector2>();
            foreach ((Vector2[] path, bool leaving) in new[] { (new[] { sea, deck }, false), (new[] { place.At, other }, true), (new[] { deck, sea }, true), (new[] { deck, other }, true) })
            {
                var course = new BerthCourse(path, leaving, place, L, B, Water, deck - link);
                course.At(0f, out Vector2 at, out Vector2 heading);
                Assert.That(Vector2.Distance(at, place.At), Is.LessThan(0.01f));
                Assert.That(heading, Is.EqualTo(course.Bow));
                Assert.That(course.Ashore, Is.Zero);
                SailsOnWater(course, 1_500f, Water);
                bows.Add(heading);
            }

            Assert.That(bows.Distinct().Count(), Is.EqualTo(1));
            // By its own course alone it turned round as it left.
            Assert.That(new BerthCourse(new[] { place.At, other }, true, place, L, B, Water).Bow, Is.Not.EqualTo(new BerthCourse(new[] { sea, deck }, false, place, L, B, Water).Bow));
        }

        static bool Cut(Vector2 a, Vector2 b, Vector2 c, Vector2 d)
        {
            float Turn(Vector2 u, Vector2 v) => u.X * v.Y - u.Y * v.X;
            return Turn(b - a, c - a) * Turn(b - a, d - a) < 0f && Turn(d - c, a - c) * Turn(d - c, b - c) < 0f;
        }

        static bool Cross(IReadOnlyList<Vector2> a, IReadOnlyList<Vector2> b) =>
            Enumerable.Range(1, a.Count - 1).Any(i => Enumerable.Range(1, b.Count - 1).Any(j => Cut(a[i - 1], a[i], b[j - 1], b[j])));

        static List<Vector2> Way(BerthCourse course) => Enumerable.Range(0, (int)(course.Reach / 4f)).Select(i =>
        {
            course.At(i * 4f, out Vector2 at, out _);
            return at;
        }).ToList();

        /// <summary>The berths are drawn in the order the fleet has them, from wherever on the sea the ships come.</summary>
        [Test]
        public void TheBerthsAreInTheFleetsOrder([ValueSource(nameof(Yaws))] float yaw, [Values(-80f, -45f, 0f, 20f, 80f)] float from, [Values(2, 4)] int count)
        {
            Vector2 sea = Facing(yaw + from) * 3_000f;
            var fleet = new SeaFreightBoats(new BoatTraffic(), _ => sea);
            var service = new SeaService { Line = 1, Link = new MapPoint((int)sea.X, (int)sea.Y), Port = CargoPort.At(new MapPoint(0, 0), count) };
            List<PortBerth> quay = Quay(default, yaw, count * 3);
            for (int slot = 1; slot < count; slot++)
            {
                float simulated = Vector2.Dot(fleet.BerthAt(service, slot) - fleet.BerthAt(service, slot - 1), Right(yaw));
                float drawn = Vector2.Dot(Place(quay, slot, count).At - Place(quay, slot - 1, count).At, Right(yaw));
                Assert.That(Math.Abs(simulated), Is.GreaterThan(1f));
                Assert.That(Math.Sign(drawn), Is.EqualTo(Math.Sign(simulated)));
            }
        }

        /// <summary>One ship leaves and one comes in to another berth: they do not cross, unless the fleet's own courses do (to a berth beyond the one being left).</summary>
        [TestCase(2, 1, 0, -45f)]
        [TestCase(2, 1, 0, 0f)]
        [TestCase(2, 1, 0, 45f)]
        [TestCase(2, 0, 1, -45f)]
        [TestCase(2, 0, 1, -20f)]
        [TestCase(2, 0, 1, 0f)]
        [TestCase(2, 0, 1, 20f)]
        [TestCase(3, 2, 0, -45f)]
        [TestCase(3, 2, 1, 0f)]
        [TestCase(3, 1, 0, 45f)]
        public void OneLeavingAndOneComingDoNotCross(int count, int leaves, int comes, float from)
        {
            bool Water(Vector2 p) => p.Y > 0f;
            Vector2 sea = Facing(from) * 3_000f, deck = new Vector2(0f, -19f), inward = Vector2.Normalize(deck - sea);
            Vector2 Berth(int slot) => deck + new Vector2(inward.Y, -inward.X) * (SeaFreightBoats.BerthGapMetres * slot);
            List<PortBerth> quay = Quay(default, 0f, count * 3);
            Vector2[] path = comes == 0 ? new[] { sea, deck } : new[] { sea, deck, Berth(comes) };
            var goes = new BerthCourse(new[] { Berth(leaves), sea }, true, Place(quay, leaves, count, Water), L, B, Water, inward);
            var arrives = new BerthCourse(path, false, Place(quay, comes, count, Water), L, B, Water, inward);
            Assert.That((goes.Ashore, arrives.Ashore), Is.EqualTo((0, 0)));
            Assert.That(Cross(Way(goes), Way(arrives)), Is.False);
        }

        static PortFacility Facility(int id, float x, float z, float yaw, float width, float depth, PortKind kind = PortKind.Quay)
        {
            var f = new PortFacility { Id = id, Spec = new PortSpec { Kind = kind }, X = x, Z = z, Yaw = yaw, WidthMetres = width, DepthMetres = depth };
            (float bx, float bz) = f.ToMap(0, depth * 0.5);
            if (kind != PortKind.Crane) f.Berths.Add(new PortBerth(id, 0, bx, bz, yaw, width, 12f, 11f, PortMooringSide.Alongside));
            return f;
        }

        [Test]
        public void AnotherQuaysDeckOverTheWaterIsInTheWay()
        {
            // A quay facing north and, 95 m west of its middle where a ship from the sea turns in, a pier of another line, 300 m out.
            var ports = new PortFacilities();
            ports.SetFacilities(new[] { Facility(1, 0f, -19f, 0f, 150f, 38f), Facility(2, -95f, 150f, 90f, 300f, 20f), Facility(3, 0f, -10f, 0f, 20f, 20f, PortKind.Crane) });
            PortLine quay = ports.LineOf(1);
            Assert.That(ports.LineOf(2), Is.Not.SameAs(quay));
            bool Sea(Vector2 p) => p.Y > 0f;
            Func<Vector2, bool> water = PortWaters.For(ports, quay, Sea);
            Assert.That(water(new Vector2(-95f, 150f)), Is.False, "the pier");
            Assert.That(water(new Vector2(0f, 150f)), Is.True);
            Assert.That(water(new Vector2(0f, -19f)), Is.False, "land");

            Assert.That(ShipPlace.TryAt(quay.Berths, 0, 1, L, B, water, out ShipPlace place), Is.True);
            Vector2[] path = { new Vector2(0f, 2_500f), new Vector2(0f, -19f) };
            var course = new BerthCourse(path, false, place, L, B, water);
            Assert.That(course.Ashore, Is.Zero);
            SailsOnWater(course, course.Reach, water);
            var blind = new BerthCourse(path, false, place, L, B, Sea);
            int over = 0;
            for (float x = 0f; x < blind.Reach; x += 5f)
            {
                blind.At(x, out Vector2 at, out Vector2 heading);
                over += Corners(at, heading).Count(p => !water(p));
            }

            Assert.That(over, Is.GreaterThan(0), "without looking at the pier it goes over it");
        }

        [Test]
        public void OnlyOtherBerthsAreAChange()
        {
            var seen = new List<float>();
            var ports = new PortFacilities();
            PortFacility[] Two(float x) => new[] { Facility(1, 0f, 0f, 0f, 50f, 38f), Facility(2, x, 0f, 0f, 50f, 38f) };
            ports.SetFacilities(Two(50f));
            Assert.That(PortWaters.Changed(ports, seen), Is.True);
            uint before = ports.FacilitiesRevision;
            ports.SetFacilities(Two(50f).Append(Facility(3, 0f, 0f, 0f, 20f, 20f, PortKind.Crane)));
            Assert.That(ports.FacilitiesRevision, Is.Not.EqualTo(before));
            Assert.That(PortWaters.Changed(ports, seen), Is.False, "a crane, and the same berths");
            ports.SetFacilities(Two(51f));
            Assert.That(PortWaters.Changed(ports, seen), Is.True);
            ports.SetFacilities(Two(51f).Take(1));
            Assert.That(PortWaters.Changed(ports, seen), Is.True);
            Assert.That(PortWaters.Changed(ports, seen), Is.False);
        }

        [Test]
        public void TwoShipsAtOneQuayKeepApart([ValueSource(nameof(Yaws))] float yaw, [Values] bool leaving)
        {
            // Six sections, 300 m: two berths of 150 m, with room to moor.
            List<PortBerth> quay = Quay(default, yaw, 6);
            bool Water(Vector2 p) => Vector2.Dot(p, Facing(yaw)) > 0f;
            ShipPlace first = Place(quay, 0, 2, Water), second = Place(quay, 1, 2, Water);
            Assert.That(Vector2.Distance(first.At, second.At), Is.EqualTo(150f).Within(0.1f));
            Assert.That(Vector2.Dot(first.At + second.At, Right(yaw)), Is.Zero.Within(0.1f), "evenly on the quay");

            // Each comes and goes with the other alongside.
            Vector2 deck = -Facing(yaw) * 19f, sea = Facing(yaw + 20f) * 3_000f;
            foreach ((ShipPlace mine, ShipPlace other) in new[] { (first, second), (second, first) })
            {
                bool Free(Vector2 p)
                {
                    Vector2 d = p - other.At;
                    return Water(p) && !(Math.Abs(Vector2.Dot(d, Right(yaw))) < L * 0.5f && Math.Abs(Vector2.Dot(d, Facing(yaw))) < B * 0.5f);
                }

                var course = new BerthCourse(leaving ? new[] { deck, sea } : new[] { sea, deck }, leaving, mine, L, B, Water);
                Assert.That(course.Ashore, Is.Zero);
                SailsOnWater(course, 1_500f, Free);
            }
        }

        [Test]
        public void AtAQuayShorterThanTheShipItLiesFurtherOut()
        {
            // One section on a round shore that comes forward to both sides of it.
            bool Water(Vector2 p) => p.Y > Math.Max(0f, (Math.Abs(p.X) - 30f) * 0.15f);
            ShipPlace place = Place(Quay(default, 0f, 1), water: Water);
            Assert.That(place.At.X, Is.Zero.Within(0.01f));
            Assert.That(place.At.Y - B * 0.5f, Is.InRange(6f, 1.5f + ShipPlace.MostMetresOut));
            var course = new BerthCourse(new[] { new Vector2(500f, 3_000f), new Vector2(0f, -19f) }, false, place, L, B, Water);
            Assert.That(course.Ashore, Is.Zero);
            SailsOnWater(course, 1_500f, Water);
        }

        [Test]
        public void OnARiverItGoesWithTheBank([Values] bool upstream, [Values] bool leaving)
        {
            // 90 m wide: less than the ship is long. The quay is on the south bank; the course turns to it from the middle.
            bool Water(Vector2 p) => p.Y > 0f && p.Y < 90f;
            float s = upstream ? 1f : -1f;
            ShipPlace place = Place(Quay(default, 0f, 4), water: Water);
            var inward = new List<Vector2> { new Vector2(-2_000f * s, 45f), new Vector2(0f, 45f), new Vector2(0f, -19f) };
            if (leaving) inward.Reverse();
            var course = new BerthCourse(inward, leaving, place, L, B, Water);
            course.At(0f, out _, out Vector2 bow);
            Assert.That(bow.X * s, Is.EqualTo(1f).Within(1e-3f), "it lies as it came");
            if (leaving) return; // it has to turn or go astern: see the basin
            Assert.That(course.Ashore, Is.Zero);
            SailsOnWater(course, 1_500f, Water);
        }

        [Test]
        public void OutOfABasinTooNarrowToTurnInItGoesSternFirst()
        {
            // A dock 100 m wide and 600 m long, open to the sea in the north; the quay is on its west side.
            bool Water(Vector2 p) => p.Y > 600f || (p.Y > 0f && p.X > 0f && p.X < 100f);
            var quay = new Vector2(0f, 200f);
            ShipPlace place = Place(Quay(quay, 90f, 4), water: Water);
            var inward = new[] { new Vector2(50f, 3_000f), new Vector2(50f, 200f), new Vector2(-19f, 200f) };
            var comes = new BerthCourse(inward, false, place, L, B, Water);
            Assert.That(comes.Ashore, Is.Zero);
            SailsOnWater(comes, 2_500f, Water);
            comes.At(0f, out _, out Vector2 bow);
            Assert.That(bow.Y, Is.EqualTo(-1f).Within(1e-3f), "bow in");

            var goes = new BerthCourse(inward.Reverse().ToArray(), true, place, L, B, Water);
            Assert.That(goes.Ashore, Is.Zero);
            SailsOnWater(goes, 2_500f, Water);
            goes.At(400f, out _, out Vector2 heading);
            Assert.That(heading.Y, Is.LessThan(-0.99f), "stern first through the dock");
            goes.At(1_500f, out _, out heading);
            Assert.That(heading.Y, Is.GreaterThan(0.99f), "turned round at sea");
        }

        [Test]
        public void WhereNoWayIsClearItStillGetsThere()
        {
            // The quay closes the end of a dock narrower than the ship is long.
            bool Water(Vector2 p) => p.Y > 0f && Math.Abs(p.X) < 50f;
            ShipPlace place = Place(Quay(default, 0f, 2), water: Water);
            Assert.That(place.At.Y, Is.EqualTo(B * 0.5f + ShipPlace.GapMetres).Within(0.01f));
            foreach (Vector2[] path in new[] { new[] { new Vector2(0f, 2_000f), new Vector2(0f, -19f) }, new[] { new Vector2(0f, 90f), new Vector2(0f, -19f) }, new[] { Vector2.Zero }, new[] { Vector2.Zero, Vector2.Zero }, new Vector2[0] })
            {
                var course = new BerthCourse(path, false, place, L, B, Water);
                course.At(0f, out Vector2 at, out Vector2 heading);
                Assert.That(at, Is.EqualTo(place.At));
                Assert.That(Math.Abs(heading.X), Is.EqualTo(1f).Within(1e-3f));
                SailsOnWater(course, path.Length > 1 ? 100f : 0f, _ => true);
            }
        }

        [Test]
        public void ATankerLiesAlongTheHeadOfItsJetty([Values] bool leaving, [Values(110f, 250f)] float length)
        {
            // The jetty's front edge is 80 m off the shore; its berth is longer than it is wide.
            float beam = length * 0.17f;
            bool Water(Vector2 p) => p.Y > -80f && !(Math.Abs(p.X) < 20f && p.Y < 0f);
            var berth = new[] { new PortBerth(1, 0, 0f, 0f, 0f, 250f, 14f, 12f, PortMooringSide.Alongside) };
            Assert.That(ShipPlace.TryAt(berth, 0, 1, length, beam, Water, out ShipPlace place), Is.True);
            var path = new[] { new Vector2(0f, 6_000f), place.At };
            if (leaving) Array.Reverse(path);
            var course = new BerthCourse(path, leaving, place, length, beam, Water);
            Assert.That(course.Ashore, Is.Zero);
            SailsOnWater(course, 2_000f, Water, length, beam);
        }

        [Test]
        public void ACruiseShipsPlaceIsFoundFromWhereItIsToLie()
        {
            List<PortBerth> quay = Quay(new Vector2(100f, 50f), 90f, 6);
            (float x, float z, float heading) = quay[2].Ship(180f, 25f);
            Assert.That(ShipPlace.TryNear(quay, new Vector2((float)Math.Round(x), (float)Math.Round(z)), 25f, out ShipPlace place), Is.True);
            Assert.That(Vector2.Dot(place.Along, Facing(heading)), Is.EqualTo(1f).Within(1e-3f));
            Assert.That(place.At.X - 100f - 12.5f, Is.EqualTo(ShipPlace.GapMetres).Within(0.01f));
            Assert.That(ShipPlace.TryNear(quay, new Vector2(400f, 50f), 25f, out _), Is.False);
        }

        [Test]
        public void BerthsThatAreTooShallowOrForRampsAreNone()
        {
            var berths = new List<PortBerth> { new PortBerth(1, 0, 0f, 0f, 0f, 50f, 1f, 0f, PortMooringSide.Alongside), new PortBerth(2, 0, 0f, 0f, 0f, 130f, 9f, 8f, PortMooringSide.SternTo) };
            Assert.That(ShipPlace.TryAt(berths, 0, 1, L, B, null, out _), Is.False);
            Assert.That(ShipPlace.TryAt(null, 0, 1, L, B, null, out _), Is.False);
        }
    }
}
