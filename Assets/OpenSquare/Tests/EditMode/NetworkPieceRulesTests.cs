using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Undo;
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
        public void APowerLineMayTakeAnotherVoltageOverheadOrBuriedAsBefore()
        {
            LineType lv = Type("lv", UtilityKind.Power, 4, overhead: true), mv = Type("mv", UtilityKind.Power, 150, overhead: true);
            LineType mv2 = Type("mv2", UtilityKind.Power, 150, overhead: true), hv = Type("hv", UtilityKind.Power, 600, overhead: true);
            LineType mvCable = Type("mvc", UtilityKind.Power, 150), water = Type("w", UtilityKind.Water, 150);
            Assert.That(LineTypeChanges.MayChangeVoltage(mv, hv), Is.True);
            Assert.That(LineTypeChanges.MayChangeVoltage(mv, mv2), Is.False, "the same voltage is a change of type");
            Assert.That(LineTypeChanges.MayChangeVoltage(lv, mvCable), Is.False, "overhead stays overhead");
            Assert.That(LineTypeChanges.MayChangeVoltage(water, hv), Is.False);
            Assert.That(LineTypeChanges.MayBecome(mv, mv2) && LineTypeChanges.MayBecome(mv, hv), Is.True);

            // One type for each other voltage, lowest first, the first of the catalogue's at it.
            List<LineType> options = LineTypeChanges.VoltageOptions(mv, new List<LineType> { hv, mvCable, mv2, lv, Type("hv2", UtilityKind.Power, 600, overhead: true) });
            Assert.That(options, Is.EqualTo(new[] { lv, hv }));
        }

        // A little network: pieces 1..5 in a row through joints 10..15, with piece 6 branching at joint 13 and piece 3 of another kind.
        static readonly Dictionary<int, (int, int)> s_Ends = new Dictionary<int, (int, int)>
        {
            [1] = (10, 11), [2] = (11, 12), [3] = (13, 12), [4] = (13, 14), [5] = (14, 15), [6] = (13, 16),
        };

        static List<int> RunFrom(int start, System.Func<int, bool> alike)
        {
            var at = new Dictionary<int, List<int>>();
            foreach (KeyValuePair<int, (int, int)> piece in s_Ends)
            {
                foreach (int end in new[] { piece.Value.Item1, piece.Value.Item2 })
                {
                    if (!at.TryGetValue(end, out List<int> list)) at[end] = list = new List<int>();
                    list.Add(piece.Key);
                }
            }

            return NetworkRuns.Run<int, int>(start, p => s_Ends[p], end => at.TryGetValue(end, out List<int> list) ? list : null, alike);
        }

        [Test]
        public void ARunGoesOnThroughPlainJointsUpToABranchOrAnotherKind()
        {
            Assert.That(RunFrom(2, p => true), Is.EqualTo(new[] { 1, 2, 3 }), "in order, and it stops where three pieces meet");
            Assert.That(RunFrom(1, p => p != 3), Is.EqualTo(new[] { 1, 2 }), "another kind ends it");
            Assert.That(RunFrom(5, p => true), Is.EqualTo(new[] { 4, 5 }), "from one end to the other");
            Assert.That(RunFrom(6, p => true), Is.EqualTo(new[] { 6 }));
        }

        [Test]
        public void AStretchIsThePartOfARunBetweenTwoOfItsPieces()
        {
            var run = new List<string> { "a", "b", "c", "d" };
            Assert.That(NetworkRuns.Between(run, 1, 3), Is.EqualTo(new[] { "b", "c", "d" }));
            Assert.That(NetworkRuns.Between(run, 2, 0), Is.EqualTo(new[] { "a", "b", "c" }), "dragged either way");
            Assert.That(NetworkRuns.Between(run, 2, 2), Is.EqualTo(new[] { "c" }));
            Assert.That(NetworkRuns.Between(run, -1, 2), Is.Empty);
        }

        [Test]
        public void ANetworkEditIsNamedOnTheUndoButton()
        {
            Assert.That(UndoText.What(UndoKind.LineChange, 3), Is.EqualTo("the change to 3 lines"));
            Assert.That(UndoText.What(UndoKind.SectionChange, 1), Is.EqualTo("the change to 1 stretch"));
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

        [Test]
        public void StreetsAreDarkOnlyWhereTheirLampsAreOff()
        {
            var map = new StreetLightMap();
            map.AddStretch(0f, 10f, 200f, 10f, 200f, lit: true);
            Assert.That(map.AnyUnlit, Is.False);
            Assert.That(map.Darkness(100f, 10f), Is.EqualTo(0f), "every street lit");

            map.AddStretch(0f, 500f, 200f, 500f, 200f, lit: false);
            Assert.That(map.AnyUnlit, Is.True);
            Assert.That(map.Darkness(100f, 500f), Is.EqualTo(1f), "a dark street");
            Assert.That(map.Darkness(100f, 520f), Is.EqualTo(1f), "beside it, within a cell");
            Assert.That(map.Darkness(100f, 10f), Is.EqualTo(0f), "the lit street is still lit");
            Assert.That(map.Darkness(1000f, 1000f), Is.EqualTo(0f), "no street, nothing dark");

            map.AddStretch(0f, 505f, 200f, 505f, 200f, lit: true);
            Assert.That(map.Darkness(100f, 500f), Is.EqualTo(0.5f).Within(0.01f), "half the street around lit");
        }

        [Test]
        public void TheOrderRoadsAreAddedInChangesNothing()
        {
            var a = new StreetLightMap();
            a.AddStretch(0f, 0f, 90f, 30f, 94.87f, lit: false);
            a.AddStretch(10f, 0f, 10f, 90f, 90f, lit: true);
            var b = new StreetLightMap();
            b.AddStretch(10f, 0f, 10f, 90f, 90f, lit: true);
            b.AddStretch(0f, 0f, 90f, 30f, 94.87f, lit: false);
            for (float x = -40f; x < 140f; x += 13f)
            {
                Assert.That(b.Darkness(x, 20f), Is.EqualTo(a.Darkness(x, 20f)));
            }
        }

        [Test]
        public void ADarkWalkFeelsLongerOnlyAtNight()
        {
            Assert.That(StreetLightMap.NightWalkFactor(1f, 1f, 0f), Is.EqualTo(1f), "by day the lamps are off anyway");
            Assert.That(StreetLightMap.NightWalkFactor(0f, 0f, 1f), Is.EqualTo(1f), "lit streets at night");
            Assert.That(StreetLightMap.NightWalkFactor(1f, 1f, 1f), Is.EqualTo(1f + StreetLightMap.DarkWalkShare));
            Assert.That(StreetLightMap.NightWalkFactor(1f, 0f, 1f), Is.EqualTo(1f + StreetLightMap.DarkWalkShare / 2f).Within(1e-5f), "one dark end");
            Assert.That(StreetLightMap.DarkWalkShare, Is.InRange(0.1f, 0.5f), "a modest effect");
        }

        [Test]
        public void LitStreetsCostTheirLampsEveryYear()
        {
            RoadCostRules rules = RoadCostRules.Default();
            Assert.That(rules.Lamps(160.0), Is.EqualTo(10.0).Within(1e-9), "a lamp every 16 m");
            Assert.That(rules.LampWattsAlong(160.0), Is.EqualTo(600));
            long year = rules.LightingPerYearCents(1000.0);
            Assert.That(year, Is.InRange(1_000_00L, 10_000_00L), "a few euros a metre a year");

            var lit = new RoadCostQuantities { Class = Core.Roads.Lanes.RoadClass.Local, Length = 1000.0, LitLength = 1000.0 };
            var dark = new RoadCostQuantities { Class = Core.Roads.Lanes.RoadClass.Local, Length = 1000.0 };
            Assert.That(rules.UpkeepPerYear(lit)[RoadCostItem.Lighting], Is.EqualTo(year));
            Assert.That(rules.UpkeepPerYear(dark)[RoadCostItem.Lighting], Is.EqualTo(0));
            Assert.That(rules.Build(lit).Total, Is.EqualTo(rules.Build(dark).Total), "the lamps come with the road");
        }
    }
}
