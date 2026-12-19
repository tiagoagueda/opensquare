using NUnit.Framework;
using OpenSquare.Core.Keys;
using OpenSquare.Core.Terrain;

namespace OpenSquare.Tests
{
    /// <summary>The depth the view without the water reads under the cursor (issue #1267), and its key.</summary>
    public class WaterBedTests
    {
        [Test]
        public void TheSeaBedIsMeasuredFromTheTideNow()
        {
            // Sea stored at mean sea level 0, the tide 1.2 m up now, the bed 8 m down.
            Assert.That(WaterBed.Kind(-8f, 0f, tidal: true, tideNow: 1.2f), Is.EqualTo(WaterBedKind.Sea));
            Assert.That(WaterBed.Depth(-8f, 0f, true, 1.2f), Is.EqualTo(9.2f).Within(1e-4f));
            Assert.That(WaterBed.Depth(-8f, 0f, true, -1.5f), Is.EqualTo(6.5f).Within(1e-4f), "at low water");
        }

        [Test]
        public void SeaGroundTheTideHasLeftIsDry()
        {
            Assert.That(WaterBed.Kind(0.5f, 0f, true, -1f), Is.EqualTo(WaterBedKind.Dry));
            Assert.That(WaterBed.Depth(0.5f, 0f, true, -1f), Is.EqualTo(0f));
            Assert.That(WaterBed.Kind(0.5f, 0f, true, 1.5f), Is.EqualTo(WaterBedKind.Sea), "covered at high water");
        }

        [Test]
        public void ARiverOrLakeIsMeasuredFromItsOwnSurface()
        {
            Assert.That(WaterBed.Kind(96f, 100f, tidal: false, tideNow: 2f), Is.EqualTo(WaterBedKind.Inland));
            Assert.That(WaterBed.Depth(96f, 100f, false, 2f), Is.EqualTo(4f));
        }

        [Test]
        public void DryGroundHasNoDepth()
        {
            Assert.That(WaterBed.Kind(10f, float.NaN, false, 0f), Is.EqualTo(WaterBedKind.Dry));
            Assert.That(WaterBed.Depth(10f, float.NaN, false, 0f), Is.EqualTo(0f));
            Assert.That(WaterBed.Kind(10f, 10.01f, false, 0f), Is.EqualTo(WaterBedKind.Dry), "a film of water is not a bed");
        }

        [Test]
        public void TheKeyIsShiftIAndClashesWithNothing()
        {
            KeyAction action = KeyMap.Find(KeyIds.HideWater);
            Assert.That(action, Is.Not.Null);
            Assert.That(action.Context, Is.EqualTo(KeyContexts.Global));
            Assert.That(action.Default, Is.EqualTo(new KeyChord("I", shift: true)));
            Assert.That(action.Default, Is.Not.EqualTo(KeyMap.Find(KeyIds.SliceShallower).Default), "I alone moves the slice");
            foreach ((KeyAction a, KeyAction b) in KeyMap.Clashes())
            {
                Assert.That(a.Id != KeyIds.HideWater && b.Id != KeyIds.HideWater, $"{a.Id} and {b.Id} share a key");
            }
        }
    }
}
