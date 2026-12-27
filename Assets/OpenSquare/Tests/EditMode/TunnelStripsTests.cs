using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Underground;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The bore of a road's tunnel is dug and priced for every strip it carries (#1744): the lanes and all between
    /// them, and with the sidewalks all between those and the lanes.
    /// </summary>
    public class TunnelStripsTests
    {
        static readonly TunnelRules Rules = new TunnelRules();

        static CrossSection Section(params (LaneType type, float width, LaneDirection way)[] strips)
        {
            CrossSection s = RoadPresets.Get(RoadPresets.LocalStreet).Clone();
            s.Lanes.Clear();
            foreach ((LaneType type, float width, LaneDirection way) in strips) s.Lanes.Add(new LaneSpec { Type = type, Width = width, Direction = way });
            return s;
        }

        static readonly LaneDirection F = LaneDirection.Forward, B = LaneDirection.Backward, N = LaneDirection.Both;

        [Test]
        public void TheLanesAloneAreAsWideAsTheLanes()
        {
            TunnelCarried c = TunnelStrips.Of(Section((LaneType.Driving, 3.5f, B), (LaneType.Driving, 3.5f, F)), false);
            Assert.That(c.Width, Is.EqualTo(7f).Within(1e-4f));
            Assert.That(c.EachWay, Is.EqualTo(3.5f).Within(1e-4f));
            Assert.That(c.Left, Is.EqualTo(0f));
            Assert.That(c.Right, Is.EqualTo(0f));
        }

        [Test]
        public void WhatLiesBetweenTheLanesIsCarried()
        {
            CrossSection avenue = Section((LaneType.Driving, 3.5f, B), (LaneType.Driving, 3.5f, B), (LaneType.Median, 4f, N), (LaneType.Driving, 3.5f, F), (LaneType.Driving, 3.5f, F));
            TunnelCarried c = TunnelStrips.Of(avenue, false);
            Assert.That(c.Width, Is.EqualTo(18f).Within(1e-4f), "the median is inside one bore");
            Assert.That(c.EachWay, Is.EqualTo(7f).Within(1e-4f), "and ground between twin bores");
        }

        [Test]
        public void CycleLanesAndParkingBetweenThemCount()
        {
            CrossSection street = Section((LaneType.Biking, 1.5f, B), (LaneType.Parking, 2f, B), (LaneType.Driving, 3f, B), (LaneType.Driving, 3f, F), (LaneType.Parking, 2f, F), (LaneType.Biking, 1.5f, F));
            TunnelCarried c = TunnelStrips.Of(street, false);
            Assert.That(c.Width, Is.EqualTo(13f).Within(1e-4f), "from cycle lane to cycle lane");
            Assert.That(c.EachWay, Is.EqualTo(6.5f).Within(1e-4f));
        }

        [Test]
        public void StripsOutsideTheLastLaneAreNotCarriedWithoutSidewalks()
        {
            CrossSection street = Section((LaneType.Sidewalk, 2.5f, N), (LaneType.Planting, 1.5f, N), (LaneType.Parking, 2f, B), (LaneType.Driving, 3f, B), (LaneType.Driving, 3f, F), (LaneType.Sidewalk, 2f, N));
            TunnelCarried none = TunnelStrips.Of(street, false);
            Assert.That(none.Width, Is.EqualTo(6f).Within(1e-4f), "the parking and the trees end at the mouth with the sidewalk");
            Assert.That(none.Left, Is.EqualTo(0f));

            TunnelCarried kept = TunnelStrips.Of(street, true);
            Assert.That(kept.Width, Is.EqualTo(6f).Within(1e-4f));
            Assert.That(kept.Left, Is.EqualTo(6f).Within(1e-4f), "the sidewalk with the trees and the parking between it and the lanes");
            Assert.That(kept.Right, Is.EqualTo(2f).Within(1e-4f));
        }

        [Test]
        public void ASharedTurnLaneKeepsTheDirectionsInOneBore()
        {
            CrossSection road = Section((LaneType.Driving, 3.5f, B), (LaneType.SharedLeftTurn, 3f, N), (LaneType.Driving, 3.5f, F));
            TunnelCarried c = TunnelStrips.Of(road, false);
            Assert.That(c.Width, Is.EqualTo(10f).Within(1e-4f));
            Assert.That(c.EachWay, Is.EqualTo(5f).Within(1e-4f), "half of it all");
        }

        [Test]
        public void NothingMovingCarriesNothing()
        {
            Assert.That(TunnelStrips.Of(Section((LaneType.Sidewalk, 3f, N)), true).Width, Is.EqualTo(0f));
            Assert.That(TunnelStrips.Of(null, true).Width, Is.EqualTo(0f));
        }

        [Test]
        public void TheBoreIsAsWideAsAllItCarries()
        {
            var lanes = new RoadTunnelNeeds { Lanes = 2, LaneWidth = 3f, Clearance = 4.7f };
            TunnelSection bare = TunnelProfiles.Road(lanes, TunnelShape.Box, TunnelLayout.SingleBore, 400f, DigClass.Soil, Rules);
            RoadTunnelNeeds carried = lanes;
            carried.Carried = 13f;
            TunnelSection wide = TunnelProfiles.Road(carried, TunnelShape.Box, TunnelLayout.SingleBore, 400f, DigClass.Soil, Rules);
            Assert.That(wide.InnerWidth - bare.InnerWidth, Is.EqualTo(7f).Within(1e-3f), "13 m carried in place of 6 m of lanes");
            Assert.That(TunnelSidewalkRules.DugArea(wide), Is.GreaterThan(TunnelSidewalkRules.DugArea(bare)), "so it costs more to dig");
            Assert.That(TunnelSidewalkRules.UpkeepExtraCents(bare, wide, 500f, 40_000), Is.GreaterThan(0), "and to keep");

            carried.Carried = 4f;
            Assert.That(TunnelProfiles.Road(carried, TunnelShape.Box, TunnelLayout.SingleBore, 400f, DigClass.Soil, Rules).InnerWidth, Is.EqualTo(bare.InnerWidth), "never less than the lanes");
        }

        [Test]
        public void TwinBoresCarryADirectionEach()
        {
            var lanes = new RoadTunnelNeeds { Lanes = 4, LaneWidth = 3.5f, Clearance = 4.7f, Divided = true };
            TunnelSection bare = TunnelProfiles.Road(lanes, TunnelShape.Circular, TunnelLayout.TwinBore, 400f, DigClass.Soil, Rules);
            RoadTunnelNeeds carried = lanes;
            carried.Carried = 22f;
            carried.CarriedEachWay = 9f;
            TunnelSection wide = TunnelProfiles.Road(carried, TunnelShape.Circular, TunnelLayout.TwinBore, 400f, DigClass.Soil, Rules);
            Assert.That(wide.Bores, Is.EqualTo(2));
            Assert.That(wide.InnerWidth, Is.GreaterThan(bare.InnerWidth), "a cycle lane beside each carriageway");
            carried.CarriedEachWay = 0f;
            Assert.That(TunnelProfiles.Road(carried, TunnelShape.Circular, TunnelLayout.TwinBore, 400f, DigClass.Soil, Rules).InnerWidth, Is.EqualTo(bare.InnerWidth), "the median between them is ground");
        }

        [Test]
        public void APathsUnderpassIsAsWideAsItsStrips()
        {
            CrossSection path = Section((LaneType.Sidewalk, 2f, N), (LaneType.Planting, 1f, N), (LaneType.Biking, 1.5f, B), (LaneType.Biking, 1.5f, F), (LaneType.Buffer, 0.5f, N));
            TunnelStrips.Path(path, out float walk, out float cycle);
            Assert.That(cycle, Is.EqualTo(3f).Within(1e-4f));
            Assert.That(walk, Is.EqualTo(3f).Within(1e-4f), "the trees between the footpath and the cycle track are inside; the buffer outside them is not");
        }
    }
}
