using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Underground;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Sidewalks in road tunnels (#1744): the choice, the wider bores, what is drawn, the lanes of a tunnel without
    /// them, and what changing a built tunnel costs.
    /// </summary>
    public class TunnelSidewalksTests
    {
        static readonly TunnelRules Rules = new TunnelRules();
        static readonly DigRates Rates = new DigRates();

        static RoadTunnelNeeds Road(int lanes, float left = 0f, float right = 0f) =>
            new RoadTunnelNeeds { Lanes = lanes, LaneWidth = 3.5f, Clearance = 4.7f, JetFans = true, Divided = lanes >= 4, WalkLeft = left, WalkRight = right };

        static TunnelSection Bores(RoadTunnelNeeds road, TunnelShape shape, TunnelLayout layout = TunnelLayout.SingleBore) =>
            TunnelProfiles.Road(road, shape, layout, 400f, DigClass.Soil, Rules);

        static CrossSection Street() => RoadPresets.Get(RoadPresets.LocalStreet);

        // ---- the choice -------------------------------------------------------

        [Test]
        public void OnlyARoadWithSidewalksHasTheChoice()
        {
            Assert.That(TunnelSidewalkRules.Applies(Street(), TunnelUse.Road), Is.True);
            Assert.That(TunnelSidewalkRules.Applies(RoadPresets.Get(RoadPresets.Avenue), TunnelUse.Road), Is.True);
            Assert.That(TunnelSidewalkRules.Applies(RoadPresets.Get(RoadPresets.RuralRoad), TunnelUse.Road), Is.False, "shoulders are not sidewalks");
            Assert.That(TunnelSidewalkRules.Applies(Street(), TunnelUse.FootCycle), Is.False, "a foot tunnel is its walkways");
            Assert.That(TunnelSidewalkRules.Applies(Street(), TunnelUse.MainLine), Is.False);
            Assert.That(TunnelSidewalkRules.Applies(null, TunnelUse.Road), Is.False);
        }

        [Test]
        public void ANewTunnelIsAsItsRoadUnlessSwitchedOff()
        {
            Assert.That(default(TunnelWish).NoSidewalks, Is.False, "as the road, unless the player says otherwise");
            Assert.That(TunnelSidewalkRules.Built(applies: true, none: false, decks: false), Is.EqualTo(TunnelSidewalks.AsRoad));
            Assert.That(TunnelSidewalkRules.Built(applies: true, none: true, decks: false), Is.EqualTo(TunnelSidewalks.None));
            Assert.That(TunnelSidewalkRules.Built(applies: true, none: false, decks: true), Is.EqualTo(TunnelSidewalks.None), "two decks have no room");
            Assert.That(TunnelSidewalkRules.Built(applies: false, none: true, decks: false), Is.EqualTo(TunnelSidewalks.AsRoad), "nothing to switch off");
        }

        [Test]
        public void ATunnelFromBeforeTheChoiceIsWalkedThroughAndKeepsItsBore()
        {
            Assert.That((TunnelSidewalks)0, Is.EqualTo(TunnelSidewalks.Unchosen), "what a saved tunnel without the field reads as");
            Assert.That(TunnelSidewalkRules.Walked(TunnelSidewalks.Unchosen), Is.True, "people kept walking through");
            Assert.That(TunnelSidewalkRules.Sized(TunnelSidewalks.Unchosen), Is.False, "its bore is as it was dug: no bill");
            Assert.That(TunnelSidewalkRules.Walked(TunnelSidewalks.AsRoad) && TunnelSidewalkRules.Sized(TunnelSidewalks.AsRoad), Is.True);
            Assert.That(TunnelSidewalkRules.Walked(TunnelSidewalks.None) || TunnelSidewalkRules.Sized(TunnelSidewalks.None), Is.False);
        }

        [Test]
        public void TheChoiceComesBackFromASavedRequestAndOldRequestsAreAsTheRoad()
        {
            var wish = new TunnelWish { Form = TunnelForm.ServiceBore, NoSidewalks = true };
            Assert.That(wish.Same(new TunnelWish { Form = TunnelForm.ServiceBore }), Is.False);
            using var bytes = new MemoryStream();
            using (var o = new BinaryWriter(bytes, System.Text.Encoding.UTF8, true)) wish.Write(o);
            byte[] written = bytes.ToArray();
            using (var i = new BinaryReader(new MemoryStream(written)))
            {
                Assert.That(TunnelWish.Read(i).Same(wish), Is.True);
                Assert.That(i.BaseStream.Position, Is.EqualTo(written.Length));
            }

            // A request of layout 1, from before the choice: the same bytes without the last five (the sidewalks, the overhead line of #1757, and the ways to the mouths and the ramps of #1763).
            byte[] old = written.Take(written.Length - 5).ToArray();
            Assert.That(old[0], Is.EqualTo(4));
            old[0] = 1;
            using (var i = new BinaryReader(new MemoryStream(old)))
            {
                TunnelWish read = TunnelWish.Read(i);
                Assert.That(read.NoSidewalks, Is.False);
                Assert.That(read.Form, Is.EqualTo(TunnelForm.ServiceBore));
                Assert.That(i.BaseStream.Position, Is.EqualTo(old.Length));
            }
        }

        // ---- the bores --------------------------------------------------------

        [Test]
        public void ABoreWithTheSidewalksIsWiderByWhatTheyHaveOverTheWalkways()
        {
            TunnelSection without = Bores(Road(2), TunnelShape.Box), with = Bores(Road(2, 2.5f, 2.5f), TunnelShape.Box);
            Assert.That(with.InnerWidth - without.InnerWidth, Is.EqualTo(2f * (2.5f - Rules.WalkwayWidth)).Within(0.05f));
            Assert.That(with.InnerHeight, Is.EqualTo(without.InnerHeight).Within(0.01f));
            Assert.That(Bores(Road(2, 2.5f, 0f), TunnelShape.Box).InnerWidth - without.InnerWidth, Is.EqualTo(2.5f - Rules.WalkwayWidth).Within(0.05f), "a sidewalk on one side only");
            foreach (TunnelShape shape in new[] { TunnelShape.Circular, TunnelShape.Horseshoe, TunnelShape.Box })
            {
                TunnelSection narrow = Bores(Road(2), shape), wide = Bores(Road(2, 3f, 3f), shape);
                Assert.That(wide.InnerWidth, Is.GreaterThan(narrow.InnerWidth + 1f), shape.ToString());
                Assert.That(wide.OuterWidth, Is.GreaterThan(narrow.OuterWidth + 1f), shape.ToString());
                Assert.That(TunnelSidewalkRules.DugArea(wide), Is.GreaterThan(TunnelSidewalkRules.DugArea(narrow)), shape + ": more to dig");
                Assert.That(TunnelSidewalkRules.WidthShare(narrow, wide), Is.InRange(0.1, 1.0), shape.ToString());
            }
        }

        [Test]
        public void WithoutSidewalksTheBoreIsAsItWas()
        {
            foreach (TunnelShape shape in new[] { TunnelShape.Circular, TunnelShape.Horseshoe, TunnelShape.Box })
            {
                foreach (TunnelLayout layout in new[] { TunnelLayout.SingleBore, TunnelLayout.TwinBore })
                {
                    TunnelSection none = Bores(Road(4), shape, layout);
                    // A sidewalk no wider than the walkway the bore has anyway asks for nothing.
                    TunnelSection slim = Bores(Road(4, Rules.WalkwayWidth, Rules.WalkwayWidth * 0.5f), shape, layout);
                    Assert.That(slim.InnerWidth, Is.EqualTo(none.InnerWidth), shape + " " + layout);
                    Assert.That(slim.OuterWidth, Is.EqualTo(none.OuterWidth), shape + " " + layout);
                    Assert.That(slim.BoreSpacing, Is.EqualTo(none.BoreSpacing), shape + " " + layout);
                    Assert.That(TunnelSidewalkRules.WidthShare(none, slim), Is.EqualTo(0.0));
                }
            }
        }

        [Test]
        public void EachOfTwinBoresHasTheSidewalkOfItsSide()
        {
            TunnelSection without = Bores(Road(4), TunnelShape.Box, TunnelLayout.TwinBore);
            TunnelSection with = Bores(Road(4, 3f, 3f), TunnelShape.Box, TunnelLayout.TwinBore);
            Assert.That(with.Bores, Is.EqualTo(2));
            Assert.That(with.InnerWidth - without.InnerWidth, Is.EqualTo(3f - Rules.WalkwayWidth).Within(0.05f), "one sidewalk in each bore, not both");
            // Both bores are alike: the wider sidewalk counts.
            TunnelSection uneven = Bores(Road(4, 4f, 2f), TunnelShape.Box, TunnelLayout.TwinBore);
            Assert.That(uneven.InnerWidth - without.InnerWidth, Is.EqualTo(4f - Rules.WalkwayWidth).Within(0.05f));
        }

        // ---- what is drawn ----------------------------------------------------

        /// <summary>The local street's strips as the drawing has them: the lanes, and the sidewalks where people walk through.</summary>
        static List<RunningWay> Ways(bool walked)
        {
            var ways = new List<RunningWay>
            {
                new RunningWay { Offset = -1.75f, Width = 3.5f, Way = -1 },
                new RunningWay { Offset = 1.75f, Width = 3.5f, Way = 1 },
            };
            if (walked)
            {
                ways.Add(new RunningWay { Offset = -4.75f, Width = 2.5f, Way = -1, Walk = true });
                ways.Add(new RunningWay { Offset = 4.75f, Width = 2.5f, Way = 1, Walk = true });
            }

            return ways;
        }

        [Test]
        public void TheDrawnBoreGoesRoundTheSidewalksPeopleWalkOn()
        {
            foreach (TunnelShape shape in new[] { TunnelShape.Circular, TunnelShape.Horseshoe, TunnelShape.Box })
            {
                // Sized with the sidewalks, and one from before the choice, dug for the lanes alone: both are walked through.
                foreach (TunnelSection s in new[] { Bores(Road(2, 2.5f, 2.5f), shape), Bores(Road(2), shape) })
                {
                    DrawnBore d = TunnelLayouts.Of(s, Ways(walked: true))[0];
                    Assert.That(d.Offset - d.Outline.HalfWidth, Is.LessThanOrEqualTo(-6f), shape + ": the left sidewalk is inside");
                    Assert.That(d.Offset + d.Outline.HalfWidth, Is.GreaterThanOrEqualTo(6f), shape + ": the right sidewalk is inside");
                    Assert.That(d.Outline.TopAt(5.9f - d.Offset), Is.GreaterThanOrEqualTo(2f), shape + ": headroom over the sidewalk's edge");
                    Assert.That(d.WalkwayLeft || d.WalkwayRight, Is.False, shape + ": the sidewalks are the walkways");
                }

                DrawnBore lanes = TunnelLayouts.Of(Bores(Road(2), shape), Ways(walked: false))[0];
                Assert.That(lanes.Outline.HalfWidth, Is.LessThan(6f), shape + ": without them the bore is round the lanes, as before");
                Assert.That(lanes.WalkwayLeft && lanes.WalkwayRight, Is.True, shape + ": with its walkways");
            }
        }

        [Test]
        public void EachDrawnBoreOfAPairHoldsItsOwnSidewalk()
        {
            var ways = new List<RunningWay>();
            for (int i = 0; i < 2; i++)
            {
                float x = 1.5f + (i + 0.5f) * 3.25f;
                ways.Add(new RunningWay { Offset = x, Width = 3.25f, Way = 1 });
                ways.Add(new RunningWay { Offset = -x, Width = 3.25f, Way = -1 });
            }

            ways.Add(new RunningWay { Offset = 9.5f, Width = 3f, Way = 1, Walk = true });
            ways.Add(new RunningWay { Offset = -9.5f, Width = 3f, Way = -1, Walk = true });
            foreach (TunnelShape shape in new[] { TunnelShape.Circular, TunnelShape.Box })
            {
                List<DrawnBore> drawn = TunnelLayouts.Of(Bores(Road(4, 3f, 3f), shape, TunnelLayout.TwinBore), ways);
                Assert.That(drawn.Count, Is.EqualTo(2), shape.ToString());
                DrawnBore left = drawn[0].Offset < drawn[1].Offset ? drawn[0] : drawn[1], right = drawn[0].Offset < drawn[1].Offset ? drawn[1] : drawn[0];
                Assert.That(left.Offset - left.Outline.HalfWidth, Is.LessThanOrEqualTo(-11f), shape + ": the left sidewalk in the left bore");
                Assert.That(right.Offset + right.Outline.HalfWidth, Is.GreaterThanOrEqualTo(11f), shape + ": the right sidewalk in the right bore");
                Assert.That(right.Offset - left.Offset, Is.GreaterThan(left.Outline.HalfWidth + right.Outline.HalfWidth), shape + ": a wall between them");
                Assert.That(left.Offset + left.Outline.HalfWidth, Is.LessThan(0f), shape.ToString());
                Assert.That(right.Offset - right.Outline.HalfWidth, Is.GreaterThan(0f), shape.ToString());
            }
        }

        // ---- without: nobody walks through ------------------------------------

        [Test]
        public void TheLanesOfATunnelWithoutSidewalksHaveNoneAndKeepTheirPlaces()
        {
            CrossSection street = Street(), closed = TunnelSidewalkRules.Closed(street);
            Assert.That(closed, Is.Not.SameAs(street));
            Assert.That(street.Has(LaneType.Sidewalk), Is.True, "the road itself is left as it is");
            Assert.That(closed.Has(LaneType.Sidewalk), Is.False);
            Assert.That(closed.Lanes.Count, Is.EqualTo(street.Lanes.Count));
            Assert.That(closed.TotalWidth, Is.EqualTo(street.TotalWidth));
            for (int i = 0; i < street.Lanes.Count; i++)
            {
                Assert.That(closed.LaneOffset(i), Is.EqualTo(street.LaneOffset(i)), "strip " + i);
                Assert.That(closed.Lanes[i].Width, Is.EqualTo(street.Lanes[i].Width), "strip " + i);
                if (street.Lanes[i].Type != LaneType.Sidewalk) Assert.That(closed.Lanes[i].Type, Is.EqualTo(street.Lanes[i].Type), "strip " + i);
                else Assert.That(closed.Lanes[i].Type.IsWalkable(), Is.False, "strip " + i);
            }

            CrossSection rural = RoadPresets.Get(RoadPresets.RuralRoad);
            Assert.That(TunnelSidewalkRules.Closed(rural), Is.SameAs(rural), "nothing to close");
            TunnelSidewalkRules.Widths(RoadPresets.Get(RoadPresets.Avenue), out float left, out float right);
            Assert.That(left, Is.EqualTo(4f));
            Assert.That(right, Is.EqualTo(4f));
        }

        /// <summary>A street, a tunnel and a street in a line; the tunnel's lanes with or without its sidewalks.</summary>
        static LaneNetwork Line(bool closed)
        {
            var input = new NetworkInput();
            for (int i = 0; i < 4; i++) input.Nodes.Add(new NetworkInput.Node { Position = new float3(i * 200f, 0f, 0f) });
            for (int i = 0; i < 3; i++)
            {
                input.Segments.Add(new NetworkInput.Segment
                {
                    Key = (ulong)(i + 1), Start = i, End = i + 1, Curve = Bezier3.Line(input.Nodes[i].Position, input.Nodes[i + 1].Position),
                    Section = i == 1 && closed ? TunnelSidewalkRules.Closed(Street()) : Street(), Tunnel = i == 1,
                });
            }

            input.ShapeJunctions();
            return LaneNetworkBuilder.Build(input);
        }

        [Test]
        public void NobodyWalksThroughATunnelWithoutSidewalksAndPeopleCrossAtItsMouths()
        {
            LaneNetwork open = Line(closed: false), shut = Line(closed: true);
            Assert.That(open.Lanes.Count(l => l.Segment == 1 && l.Type.IsWalkable()), Is.EqualTo(2), "as the road: both sidewalks go through");
            Assert.That(shut.Lanes.Count(l => l.Segment == 1 && l.Type.IsWalkable()), Is.EqualTo(0));
            Assert.That(shut.Lanes.Count(l => l.Segment == 1 && l.Type == LaneType.Driving), Is.EqualTo(2), "the traffic goes on");
            Assert.That(shut.Lanes.Count(l => l.Segment != 1 && l.Type.IsWalkable()), Is.EqualTo(4), "the streets keep theirs");
            foreach (NetTurn t in shut.Turns)
            {
                if (!t.Type.IsPedestrian()) continue;
                Assert.That(shut.Lanes[t.From].Segment, Is.Not.EqualTo(1), "no way on foot into the tunnel");
                Assert.That(shut.Lanes[t.To].Segment, Is.Not.EqualTo(1), "no way on foot into the tunnel");
            }

            // At each mouth the street's two sidewalks are joined, so the walk ends in a crossing, not a dead end.
            foreach (int street in new[] { 0, 2 })
            {
                Assert.That(shut.Turns.Any(t => t.Type.IsPedestrian() && shut.Lanes[t.From].Segment == street && shut.Lanes[t.To].Segment == street
                    && t.From != t.To), Is.True, "street " + street);
            }
        }

        // ---- changing a built tunnel ------------------------------------------

        [Test]
        public void TakingTheSidewalksOutIsPricedAsRebuildingThoseStrips()
        {
            CrossSection street = Street();
            long cents = RoadCosts.Upgrade(street, TunnelSidewalkRules.Closed(street), 300.0).Total;
            Assert.That(cents, Is.GreaterThan(0));
            Assert.That(cents, Is.LessThan(RoadCosts.Build(street, 300.0).Total), "less than the whole road again");
            Assert.That(RoadCosts.Upgrade(TunnelSidewalkRules.Closed(street), street, 300.0).Total, Is.GreaterThan(0), "and laying them again");
        }

        [Test]
        public void PuttingThemInAlsoWidensTheBoresAtTheMethodsPrice()
        {
            TunnelSection narrow = Bores(Road(2), TunnelShape.Box), wide = Bores(Road(2, 2.5f, 2.5f), TunnelShape.Box);
            double more = TunnelSidewalkRules.DugArea(wide) - TunnelSidewalkRules.DugArea(narrow);
            Assert.That(more, Is.GreaterThan(0.0));
            long box = TunnelSidewalkRules.WidenCents(DigMethod.CutAndCover, DigClass.Soil, narrow, wide, 300f, Rates);
            Assert.That(box, Is.EqualTo((long)Math.Round(more * 300.0 * Rates.CutAndCoverExcavationPerCubicMetreCents[0]
                + (wide.TotalWidth - narrow.TotalWidth) * 300.0 * Rates.CutAndCoverSlabPerSquareMetreCents)).Within(1));
            Assert.That(TunnelSidewalkRules.WidenCents(DigMethod.CutAndCover, DigClass.HardRock, narrow, wide, 300f, Rates), Is.GreaterThan(box), "rock is dearer");
            Assert.That(TunnelSidewalkRules.WidenSetupCents(DigMethod.CutAndCover, Rates), Is.EqualTo(0));

            TunnelSection round = Bores(Road(2), TunnelShape.Circular), roundWide = Bores(Road(2, 2.5f, 2.5f), TunnelShape.Circular);
            double moreRound = TunnelSidewalkRules.DugArea(roundWide) - TunnelSidewalkRules.DugArea(round);
            Assert.That(TunnelSidewalkRules.WidenCents(DigMethod.TunnelBoring, DigClass.SoftRock, round, roundWide, 300f, Rates),
                Is.EqualTo((long)Math.Round(moreRound * 300.0 * Rates.TunnelBoringPerCubicMetreCents[1])).Within(1));
            Assert.That(TunnelSidewalkRules.WidenSetupCents(DigMethod.TunnelBoring, Rates), Is.EqualTo(Rates.TunnelBoringSetupCents), "the machine and its shafts again");
            Assert.That(TunnelSidewalkRules.WidenSetupCents(DigMethod.DrillAndBlast, Rates), Is.EqualTo(Rates.DrillAndBlastSetupCents));

            Assert.That(TunnelSidewalkRules.WidenCents(DigMethod.CutAndCover, DigClass.Soil, wide, wide, 300f, Rates), Is.EqualTo(0), "nothing grows");
            Assert.That(TunnelSidewalkRules.WidenCents(DigMethod.CutAndCover, DigClass.Soil, wide, narrow, 300f, Rates), Is.EqualTo(0));
            Assert.That(TunnelSidewalkRules.WidenCents(DigMethod.ImmersedTube, DigClass.Soil, narrow, wide, 300f, Rates), Is.EqualTo(0), "refused, so never priced");
        }

        [Test]
        public void SomeTunnelsCannotBeMadeWider()
        {
            Assert.That(TunnelSidewalkRules.WidenProblem(DigMethod.CutAndCover, TunnelForm.Plain), Is.Null);
            Assert.That(TunnelSidewalkRules.WidenProblem(DigMethod.TunnelBoring, TunnelForm.ServiceBore), Is.Null);
            Assert.That(TunnelSidewalkRules.WidenProblem(DigMethod.DrillAndBlast, TunnelForm.FlatArch), Is.Null);
            Assert.That(TunnelSidewalkRules.WidenProblem(DigMethod.TunnelBoring, TunnelForm.DoubleDeck), Is.Not.Null);
            Assert.That(TunnelSidewalkRules.WidenProblem(DigMethod.ImmersedTube, TunnelForm.Plain), Is.Not.Null);
            Assert.That(TunnelSidewalkRules.WidenProblem(DigMethod.Floating, TunnelForm.Plain), Is.Not.Null);
        }

        [Test]
        public void WideningTakesTheMethodsSetUpAndItsPace()
        {
            Assert.That(TunnelSidewalkRules.WidenDays(DigMethod.CutAndCover, DigClass.Soil, 300f, false, Rates), Is.EqualTo(100), "3 m a day in soil");
            Assert.That(TunnelSidewalkRules.WidenDays(DigMethod.CutAndCover, DigClass.Soil, 300f, true, Rates), Is.EqualTo(125), "a quarter longer half at a time");
            Assert.That(TunnelSidewalkRules.WidenDays(DigMethod.TunnelBoring, DigClass.Soil, 1200f, false, Rates), Is.EqualTo(Rates.TunnelBoringSetupDays + 100));
            Assert.That(TunnelSidewalkRules.WidenDays(DigMethod.DrillAndBlast, DigClass.Soil, 400f, false, Rates), Is.EqualTo(Rates.DrillAndBlastSetupDays + 100), "soil is dug as soft rock");
            Assert.That(TunnelSidewalkRules.WidenDays(DigMethod.CutAndCover, DigClass.Soil, 0f, false, Rates), Is.EqualTo(0));
        }

        // ---- upkeep -----------------------------------------------------------

        [Test]
        public void WiderBoresCostMoreToKeepByTheShareTheyAreWider()
        {
            TunnelSection narrow = Bores(Road(2), TunnelShape.Box), wide = Bores(Road(2, 2.5f, 2.5f), TunnelShape.Box);
            double share = TunnelSidewalkRules.WidthShare(narrow, wide);
            Assert.That(share, Is.EqualTo(wide.InnerWidth / narrow.InnerWidth - 1.0).Within(1e-6));
            long extra = TunnelSidewalkRules.UpkeepExtraCents(narrow, wide, 500f, 40_000);
            Assert.That(extra, Is.EqualTo((long)Math.Round(500.0 * 40_000 * share)));
            Assert.That(extra, Is.GreaterThan(0));
            Assert.That(TunnelSidewalkRules.UpkeepExtraCents(narrow, narrow, 500f, 40_000), Is.EqualTo(0), "the same bore, the same upkeep");
            Assert.That(TunnelSidewalkRules.UpkeepExtraCents(wide, narrow, 500f, 40_000), Is.EqualTo(0));
        }

        [Test]
        public void ASecondBoreKeptAsDugIsNotPaidForTwiceInTheUpkeep()
        {
            // Four lanes dug as twin bores, narrowed to two: both bores stay as dug (#1758).
            TunnelSection twin = Bores(Road(4), TunnelShape.Circular, TunnelLayout.TwinBore);
            TunnelSection lanes = Bores(Road(2), TunnelShape.Circular);
            Assert.That(twin.Bores, Is.EqualTo(2));
            Assert.That(lanes.Bores, Is.EqualTo(1), "what two lanes alone would have");
            TunnelSection kept = TunnelDugBore.Of(twin).Over(lanes);
            Assert.That(kept.Bores, Is.EqualTo(2));
            Assert.That(kept.InnerWidth, Is.EqualTo(lanes.InnerWidth).Within(0.01f), "each bore as wide as the one bore two lanes need");

            // The tunnel's upkeep counts every bore it has. Each is no wider than the lanes need: nothing on top.
            Assert.That(TunnelSidewalkRules.WidthShare(lanes, kept), Is.EqualTo(0.0));
            Assert.That(TunnelSidewalkRules.UpkeepExtraCents(lanes, kept, 500f, 40_000), Is.EqualTo(0), "the second bore is not counted once more");

            // Wider bores still cost their share more, for each bore there is.
            TunnelSection wide = TunnelDugBore.Of(Bores(Road(4, 2.5f, 2.5f), TunnelShape.Circular, TunnelLayout.TwinBore)).Over(lanes);
            double share = wide.InnerWidth / (double)lanes.InnerWidth - 1.0;
            Assert.That(share, Is.GreaterThan(0.05));
            Assert.That(TunnelSidewalkRules.WidthShare(lanes, wide), Is.EqualTo(share).Within(1e-9));
            Assert.That(TunnelSidewalkRules.UpkeepExtraCents(lanes, wide, 500f, 40_000), Is.EqualTo((long)Math.Round(500.0 * 2 * 40_000 * share)));
        }
    }
}
