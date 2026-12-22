using NUnit.Framework;
using OpenSquare.Core.Air;
using OpenSquare.Core.Zoning;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Zoning under airport noise (issue #1422), the part that needs the zone rules (Unity-bound, so not in the plain .NET build):
    /// where the contours refuse homes, a zone grows its other uses.
    /// </summary>
    public class AirportNoiseZoningTests
    {
        [Test]
        public void AMixedZoneUnderSeventyDecibelsGrowsAShopButNoHome()
        {
            var mixed = new ZoneRules
            {
                Uses = new[]
                {
                    new UseShare(BuildingUse.Housing, 300, 1000),
                    new UseShare(BuildingUse.Shops, 0, 700),
                },
            };
            Assert.That(AirportNoiseZoning.Verdict(70, NoiseRules.Default), Is.EqualTo(NoiseVerdict.Refused));
            ZoneRules noisy = mixed.WithoutHousing();
            Assert.That(noisy, Is.Not.Null);
            Assert.That(noisy.Share(BuildingUse.Housing), Is.Null, "no home");
            Assert.That(noisy.Share(BuildingUse.Shops), Is.Not.Null, "a shop still grows");
            Assert.That(noisy.MainUse, Is.EqualTo(BuildingUse.Shops));
            Assert.That(mixed.Share(BuildingUse.Housing), Is.Not.Null, "the zone itself is untouched");

            var homes = new ZoneRules { Uses = new[] { new UseShare(BuildingUse.Housing, 1000, 1000) } };
            Assert.That(homes.WithoutHousing(), Is.Null, "a zone of homes alone grows nothing");
            var shops = new ZoneRules { Uses = new[] { new UseShare(BuildingUse.Shops, 1000, 1000) } };
            Assert.That(shops.WithoutHousing(), Is.SameAs(shops));
        }
    }
}
