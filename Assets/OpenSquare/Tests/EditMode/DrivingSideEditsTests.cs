using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Setup;

namespace OpenSquare.Tests
{
    /// <summary>Who may change the sides of the road and track, the sides per kind of network, and where the brush's arrows lie (issue #1729; no Unity).</summary>
    public class DrivingSideEditsTests
    {
        [Test]
        public void OnlyTheScenarioEditorAndGodModeChangeSides()
        {
            var normal = new GameSetup();
            var otherCheats = new GameSetup { Cheats = Cheats.GodModeDisasters | Cheats.FillBuildings };
            var god = new GameSetup { Cheats = Cheats.GodModeGovernment };
            Assert.That(DrivingSideEdits.Allowed(false, normal), Is.False);
            Assert.That(DrivingSideEdits.Allowed(false, null), Is.False);
            Assert.That(DrivingSideEdits.Allowed(false, otherCheats), Is.False, "another cheat does not do");
            Assert.That(DrivingSideEdits.Allowed(false, god), Is.True);
            Assert.That(DrivingSideEdits.Allowed(true, normal), Is.True);
            Assert.That(DrivingSideEdits.Allowed(true, null), Is.True);
        }

        [Test]
        public void EachKindOfNetworkHasItsOwnSide()
        {
            foreach (SideNetwork network in DrivingSideEdits.Networks)
            {
                DrivingSides sides = DrivingSideEdits.With(default, network, DrivingSide.Left);
                foreach (SideNetwork other in DrivingSideEdits.Networks)
                {
                    Assert.That(DrivingSideEdits.Of(sides, other), Is.EqualTo(other == network ? DrivingSide.Left : DrivingSide.Default), $"{network}, {other}");
                }

                Assert.That(DrivingSideEdits.With(sides, network, DrivingSide.Default).IsDefault, Is.True);
            }
        }

        [Test]
        public void ValuesNoneOfTheFourAreRefused()
        {
            foreach (DrivingSide side in DrivingSideEdits.Choices) Assert.That(DrivingSideEdits.IsValid(DrivingSides.All(side)), Is.True);
            Assert.That(DrivingSideEdits.IsValid((DrivingSide)4), Is.False);
            foreach (SideNetwork network in DrivingSideEdits.Networks)
            {
                Assert.That(DrivingSideEdits.IsValid(DrivingSideEdits.With(default, network, (DrivingSide)200)), Is.False, network.ToString());
            }
        }

        [Test]
        public void AnAreasButtonGoesThroughAllFour()
        {
            var seen = new HashSet<DrivingSide>();
            DrivingSide side = DrivingSide.Default;
            for (int i = 0; i < 4; i++)
            {
                seen.Add(side);
                side = DrivingSideEdits.Next(side);
            }

            Assert.That(seen.Count, Is.EqualTo(4));
            Assert.That(side, Is.EqualTo(DrivingSide.Default));
        }

        [Test]
        public void TheConsolesWordsReadBack()
        {
            foreach (DrivingSide side in DrivingSideEdits.Choices)
            {
                Assert.That(DrivingSideEdits.TryParse(DrivingSideEdits.Word(side).ToUpperInvariant(), out DrivingSide read), Is.True);
                Assert.That(read, Is.EqualTo(side));
            }

            foreach (SideNetwork network in DrivingSideEdits.Networks)
            {
                Assert.That(DrivingSideEdits.TryParse(DrivingSideEdits.Word(network), out SideNetwork read), Is.True);
                Assert.That(read, Is.EqualTo(network));
            }

            Assert.That(DrivingSideEdits.TryParse("middle", out DrivingSide _), Is.False);
            Assert.That(DrivingSideEdits.TryParse(null, out SideNetwork _), Is.False);
        }

        [Test]
        public void ArrowsLieInTheHalfTheirTrafficKeepsTo()
        {
            const float half = 6f, length = 5f;
            Assert.That(DrivingSideArrows.Across(TrafficSide.Right, true, half, length), Is.EqualTo(3f));
            Assert.That(DrivingSideArrows.Across(TrafficSide.Right, false, half, length), Is.EqualTo(-3f));
            Assert.That(DrivingSideArrows.Across(TrafficSide.Left, true, half, length), Is.EqualTo(-3f));
            Assert.That(DrivingSideArrows.Across(TrafficSide.Left, false, half, length), Is.EqualTo(3f));
        }

        [Test]
        public void ArrowsKeepApartOnANarrowRoadSeenFromFar()
        {
            foreach (float distance in new[] { 10f, 300f, 3000f, 60000f, float.NaN })
            {
                float length = DrivingSideArrows.Length(distance);
                Assert.That(length, Is.InRange(DrivingSideArrows.MinLength, DrivingSideArrows.MaxLength));
                float right = DrivingSideArrows.Across(TrafficSide.Right, true, 1.5f, length);
                float left = DrivingSideArrows.Across(TrafficSide.Right, false, 1.5f, length);
                Assert.That(right - left, Is.GreaterThan(DrivingSideArrows.Width(length)));
            }
        }

        [Test]
        public void LongStretchesGetMoreArrowsAndShortOnesNone()
        {
            Assert.That(DrivingSideArrows.Along(4f, 5f), Is.EqualTo(0));
            Assert.That(DrivingSideArrows.Along(5f, 5f), Is.EqualTo(1));
            Assert.That(DrivingSideArrows.Along(49f, 5f), Is.EqualTo(1));
            Assert.That(DrivingSideArrows.Along(100f, 5f), Is.EqualTo(4));
            Assert.That(DrivingSideArrows.Along(float.NaN, 5f), Is.EqualTo(0));
        }
    }
}
