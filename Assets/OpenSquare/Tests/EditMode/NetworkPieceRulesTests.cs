using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Utilities;
using OpenSquare.UI;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The rules behind editing a network piece from its card (issue #435):
    /// which types a drawn line may become where it lies, and the network's
    /// lens while a piece is selected. Unity-free.
    /// </summary>
    public class NetworkPieceRulesTests
    {
        static LineType Type(string id, UtilityKind kind, ushort rating, bool overhead = false, UtilityLayer layer = UtilityLayer.WaterDistribution) =>
            new LineType { Id = id, Name = id, Kind = kind, Rating = rating, Overhead = overhead, Layer = layer };

        [Test]
        public void AMainMayBecomeAnotherSizeButNotAnotherUtility()
        {
            LineType small = Type("w100", UtilityKind.Water, 100), big = Type("w300", UtilityKind.Water, 300);
            LineType gas = Type("g110", UtilityKind.Gas, 110);
            Assert.That(LineTypeChanges.May(small, big), Is.True);
            Assert.That(LineTypeChanges.May(big, small), Is.True, "a smaller one too");
            Assert.That(LineTypeChanges.May(small, small), Is.False, "not itself");
            Assert.That(LineTypeChanges.May(small, gas), Is.False);
            Assert.That(LineTypeChanges.Options(small, new List<LineType> { small, big, gas, big }), Is.EqualTo(new[] { big }));
        }

        [Test]
        public void PowerKeepsItsVoltageAndOverheadStaysOverhead()
        {
            LineType mv = Type("mv", UtilityKind.Power, 150, overhead: true), mvHeavy = Type("mv2", UtilityKind.Power, 150, overhead: true);
            LineType hv = Type("hv", UtilityKind.Power, 600, overhead: true), mvCable = Type("mvc", UtilityKind.Power, 150);
            Assert.That(LineTypeChanges.May(mv, mvHeavy), Is.True);
            Assert.That(LineTypeChanges.May(mv, hv), Is.False, "another voltage needs transformers");
            Assert.That(LineTypeChanges.May(mv, mvCable), Is.False, "buried is another job");
        }

        [Test]
        public void GasKeepsItsPressure()
        {
            LineType main = Type("main", UtilityKind.Gas, 110, layer: UtilityLayer.GasDistribution);
            LineType bigger = Type("main2", UtilityKind.Gas, 200, layer: UtilityLayer.GasDistribution);
            LineType pipeline = Type("pipe", UtilityKind.Gas, 500, layer: UtilityLayer.GasTransmission);
            Assert.That(LineTypeChanges.May(main, bigger), Is.True);
            Assert.That(LineTypeChanges.May(main, pipeline), Is.False);
        }

        [Test]
        public void TheSelectedPiecesLensIsAskedForAndTakenBack()
        {
            LensRules.Select("water");
            Assert.That(LensRules.Selected?.Lens, Is.EqualTo("water"));
            LensRule first = LensRules.Selected;
            LensRules.Select("water");
            Assert.That(LensRules.Selected, Is.SameAs(first), "the same lens asked again changes nothing");
            LensRules.Select("power");
            Assert.That(LensRules.Selected.Lens, Is.EqualTo("power"));
            LensRules.Select(null);
            Assert.That(LensRules.Selected, Is.Null);
        }
    }
}
