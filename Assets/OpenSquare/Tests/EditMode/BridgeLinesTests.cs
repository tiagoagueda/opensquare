using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Underground;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The utility lines a bridge carries under its deck (#1765): what each design and each kind of way may carry and why
    /// not, that what the menu offers is what a bridge accepts, where they hang, and what their works close.
    /// </summary>
    public class BridgeLinesTests
    {
        static readonly BridgeRules Rules = BridgeRules.Default();

        static CrossSection Street => RoadPresets.Get(RoadPresets.Default);

        static BridgeSpan Span(float from, float to, BridgeType type, BridgeForm form = BridgeForm.Standard, bool above = false) => new BridgeSpan(from, to, type, above, form);

        static BoreLineSet One(BoreLine line) => BoreLineSet.None.With(line);

        static BoreLineSet Every()
        {
            BoreLineSet all = BoreLineSet.None;
            foreach (BoreLine line in BoreLines.All) all = all.With(line);
            return all;
        }

        /// <summary>
        /// A structure of one design, the middle span as long as asked and as many beside it as make it long enough for every
        /// line; a span that opens lies among plain ones.
        /// </summary>
        static List<BridgeSpan> Bridge(BridgeFormSpec form, float main)
        {
            BridgeType side = form.Family.IsMovable() ? BridgeType.Viaduct : form.Family;
            BridgeForm sideForm = form.Family.IsMovable() ? BridgeForm.Standard : form.Form;
            float beside = Math.Min(main, 20f);
            int each = Math.Max(1, (int)Math.Ceiling((Rules.TransmissionLength - main) / (2f * beside)));
            var spans = new List<BridgeSpan>();
            for (int k = 0; k < each; k++) spans.Add(Span(k * beside, (k + 1) * beside, side, sideForm));
            float at = each * beside;
            spans.Add(Span(at, at + main, form.Family, form.Form));
            for (int k = 0; k < each; k++) spans.Add(Span(at + main + k * beside, at + main + (k + 1) * beside, side, sideForm));
            return spans;
        }

        static IEnumerable<string> Ways() => RoadPresets.Ids.Concat(RailPresets.Ids).Distinct();

        [Test]
        public void EveryWayAsEveryBridgeAcceptsTheLinesItsMenuOffersAndNoOthers()
        {
            int offered = 0, refused = 0, bridges = 0;
            var carriedBy = new Dictionary<BoreLine, int>();
            foreach (string id in Ways())
            {
                CrossSection way = RoadPresets.Get(id);
                Assert.That(way, Is.Not.Null, id);
                BridgeLoads loads = BridgeTraffic.Of(way);
                foreach (BridgeFormSpec form in Rules.Forms)
                {
                    if (!form.Drawn || !form.MayCarry(loads) || (form.MostWidth > 0f && way.HalfWidth * 2f > form.MostWidth)) continue;
                    bridges++;
                    // As long as the design goes, so that only what holds for every bridge of it counts.
                    BridgeLineSite large = BridgeLineSite.Of(Bridge(form, form.MaxSpan), way, Rules);
                    foreach (BoreLine line in BoreLines.All)
                    {
                        string what = $"{id} on {form.Key} with {line}";
                        BridgeLineProblem menu = BridgeLines.ProblemInHand(line, way, form, Rules), built = BridgeLines.Problem(One(line), large, Rules);
                        Assert.That(built, Is.EqualTo(menu), what);
                        Assert.That(BridgeLines.ProblemToAdd(BoreLineSet.None, line, large, Rules), Is.EqualTo(menu), what + ", added later");
                        if (menu != BridgeLineProblem.None)
                        {
                            Assert.That(BridgeLines.Why(menu, Rules), Is.Not.Null.And.Not.Empty, what);
                            refused++;
                            continue;
                        }

                        Assert.That(BoreLines.With(way, line, true).Validate(), Is.Empty, what + " has its place in the cross-section");
                        Assert.That(BoreLines.Of(BoreLines.With(way, line, true)).Has(line), Is.True, what);
                        offered++;
                        carriedBy[line] = carriedBy.TryGetValue(line, out int n) ? n + 1 : 1;
                    }
                }
            }

            Assert.That(bridges, Is.GreaterThan(500));
            Assert.That(offered, Is.GreaterThan(refused), "most lines suit most bridges");
            foreach (BoreLine line in BoreLines.All) Assert.That(carriedBy.ContainsKey(line), Is.True, line + " runs over some bridge");
            TestContext.WriteLine($"{Ways().Count()} ways, {bridges} bridges, {offered} lines offered, {refused} refused");
        }

        /// <summary>
        /// A valley that suits a design, as deep as its arch or its girders ask, for what is <paramref name="grade"/> steep:
        /// from bank to bank, or, <paramref name="aloft"/>, with both ends in the air. One that opens has a channel in its middle.
        /// </summary>
        static List<BridgeStation> Valley(BridgeFormSpec form, float grade, bool aloft, List<BridgeObstacle> channel)
        {
            float main = form.MainSpan, deep = Math.Max(12f, 1.5f * form.DepthOverPier(form.MaxSpan) + 5f);
            if (form.Family == BridgeType.Arch) deep = Math.Max(deep, BridgeArchShape.Under(form, form.MaxSpan, false, 1f) + 2f);
            float length = form.Fill switch
            {
                BridgeFill.EverySpan => 3.2f * main + 20f,
                BridgeFill.SeveralMains => 4.5f * main,
                BridgeFill.Channel => 3f * main + 60f,
                _ => Math.Max(3f * main, 1.4f * form.MaxSpan),
            };
            if (form.MostLength > 0f) length = Math.Min(length, 0.9f * form.MostLength);
            float wide = 0.25f * main, bow = 8f, radius = (wide + 4f) * (wide + 4f) / (8f * bow);
            var line = new List<BridgeStation>();
            for (int k = 0; k <= 60; k++)
            {
                float x = length * k / 60f, deck = 200f + grade * x, from = x - 0.5f * length;
                bool bank = !aloft && (k < 6 || k > 54);
                line.Add(new BridgeStation(x, deck, deck - (bank ? 0.5f : deep), float.NaN, x, form.BentOnly ? from * from / (2f * radius) : 0f));
            }

            channel.Clear();
            float a = 0.5f * (length - wide), b = 0.5f * (length + wide);
            if (form.Fill == BridgeFill.Channel) channel.Add(new BridgeObstacle(ObstacleKind.Channel, a, b, 200f + grade * a - deep, noPiers: true));
            return line;
        }

        /// <summary>
        /// Every road, path, railway, tram, busway, maglev and tube on every design: the menu offers it and the planner builds it,
        /// on every form of piers, with its ends on the banks and in the air, level and steep, or both refuse it for the same
        /// reason, which has words.
        /// </summary>
        [Test]
        public void EveryWayOnEveryDesignIsBuiltOrRefusedWithAReason()
        {
            const int Year = 2020;
            var wrong = new List<string>();
            var seen = new HashSet<(BridgeLoads, float)>();
            var channel = new List<BridgeObstacle>();
            int built = 0, refused = 0;
            foreach (string id in Ways())
            {
                CrossSection way = RoadPresets.Get(id);
                BridgeLoads loads = BridgeTraffic.Of(way);
                float width = way.HalfWidth * 2f;
                if (!seen.Add((loads, width))) continue; // planned as one before it
                int offered = 0;
                foreach (BridgeFormSpec form in Rules.Forms)
                {
                    string what = $"{id} on {form.Key}";
                    BridgeIssue? menu = BridgeChoice.Refusal(form, 0f, loads, Year, !form.BentOnly, width);
                    if (menu is BridgeIssue why)
                    {
                        refused++;
                        BridgeDesign no = BridgeDesigner.Design(Valley(form, 0f, false, channel), channel, width, new BridgeWish(form.Family.Style(), form.Form, loads: loads, year: Year), Rules);
                        if (string.IsNullOrEmpty(BuildProblemText.BridgeSentence(why, way.Network != TrackNetwork.Road, null))) wrong.Add(what + ": refused without a word");
                        if (no.Issues.All(i => i.Kind != why.Kind)) wrong.Add($"{what}: not offered ({why.Kind}) and yet {(no.Valid ? "built" : "refused for " + no.Issues[0].Kind)}");
                        continue;
                    }

                    if (!form.Offered)
                    {
                        wrong.Add(what + ": it could be built, but is in no menu");
                        continue;
                    }

                    offered++;
                    foreach (BridgePierForm pier in (BridgePierForm[])Enum.GetValues(typeof(BridgePierForm)))
                    {
                        foreach (bool aloft in new[] { false, true })
                        {
                            foreach (float grade in new[] { 0.01f, 0.08f })
                            {
                                string how = $"{what}, {pier} piers, {(aloft ? "ends in the air" : "bank to bank")}, {grade:P0}";
                                List<BridgeStation> line = Valley(form, grade, aloft, channel);
                                BridgeDesign design = BridgeDesigner.Design(line, channel, width, new BridgeWish(form.Family.Style(), form.Form, pier, loads, Year), Rules,
                                    ends: aloft ? new BridgeEnds(BridgeEnd.New, BridgeEnd.New) : BridgeEnds.BothStanding);
                                built++;
                                if (!design.Valid) wrong.Add(how + ": " + string.Join(", ", design.Issues.Select(i => $"{i.Kind} by {i.Short:0.0}")));
                                List<BridgeSpan> spans = design.Structures.SelectMany(s => s.Spans).ToList();
                                if (!spans.Exists(s => s.Type == form.Family && s.Form == form.Form)) wrong.Add(how + ": no span of it");
                                if (spans.Exists(s => s.Pier != pier)) wrong.Add(how + ": other piers");
                                if (design.Structures.Count == 0) continue;
                                BridgeLineSite site = BridgeLineSite.Of(design.Structures[0].Spans, way, Rules);
                                foreach (BoreLine utility in BoreLines.All)
                                {
                                    BridgeLineProblem no = BridgeLines.Problem(One(utility), site, Rules);
                                    if (no == BridgeLineProblem.None && BridgeLines.ProblemInHand(utility, way, form, Rules) != BridgeLineProblem.None) wrong.Add($"{how}: {utility} not offered and yet carried");
                                    if (no != BridgeLineProblem.None && string.IsNullOrEmpty(BridgeLines.Why(no, Rules))) wrong.Add($"{how}: {utility} refused without a word");
                                }
                            }
                        }
                    }
                }

                if (offered == 0) wrong.Add(id + ": no design at all");
            }

            TestContext.WriteLine($"{seen.Count} kinds of way, {built} bridges built, {refused} designs refused; offered: {string.Join(", ", Rules.Forms.Where(f => f.Offered).Select(f => f.Key))}");
            Assert.That(wrong, Is.Empty, $"{wrong.Count} wrong\n" + string.Join("\n", wrong.Take(40)));
        }

        [Test]
        public void ADesignIsRefusedTheYearBeforeItIsFirstBuilt()
        {
            foreach (BridgeFormSpec form in Rules.Forms.Where(f => f.Offered && f.FirstYear > 0))
            {
                BridgeLoads loads = form.MayCarry(BridgeLoads.Foot) ? BridgeLoads.Foot : BridgeLoads.Rail;
                Assert.That(BridgeChoice.Refusal(form, 0f, loads, form.FirstYear, !form.BentOnly, 4f), Is.Null, form.Key);
                BridgeIssue? early = BridgeChoice.Refusal(form, 0f, loads, form.FirstYear - 1, !form.BentOnly, 4f);
                Assert.That(early?.Kind, Is.EqualTo(BridgeIssueKind.TooEarly), form.Key);
                Assert.That(BuildProblemText.BridgeSentence(early.Value, false, null), Is.Not.Null.And.Not.Empty, form.Key);
            }
        }

        [Test]
        public void GasNeedsAnOpenDeck()
        {
            foreach ((BridgeType type, BridgeForm form, bool open) in new[]
            {
                (BridgeType.Viaduct, BridgeForm.Standard, true), (BridgeType.Arch, BridgeForm.Standard, true), (BridgeType.Girder, BridgeForm.DeckTruss, true), (BridgeType.Girder, BridgeForm.ThroughTruss, true),
                (BridgeType.Girder, BridgeForm.Standard, false), (BridgeType.CableStayed, BridgeForm.Standard, false), (BridgeType.Suspension, BridgeForm.Standard, false),
            })
            {
                BridgeLineSite site = BridgeLineSite.Of(new[] { Span(0f, 60f, type, form) }, Street, Rules);
                Assert.That(BridgeLines.Problem(One(BoreLine.Gas), site, Rules), Is.EqualTo(open ? BridgeLineProblem.None : BridgeLineProblem.Gas), type + " " + form);
                Assert.That(BridgeLines.Problem(One(BoreLine.Water), site, Rules), Is.EqualTo(BridgeLineProblem.None), type + " " + form);
            }

            // One closed span among open ones is enough; one that opens is not: there the main lies under the channel.
            Assert.That(BridgeLines.Problem(One(BoreLine.Gas), BridgeLineSite.Of(new[] { Span(0f, 30f, BridgeType.Viaduct), Span(30f, 110f, BridgeType.Girder) }, Street, Rules), Rules), Is.EqualTo(BridgeLineProblem.Gas));
            BridgeLineSite lift = BridgeLineSite.Of(new[] { Span(0f, 30f, BridgeType.Viaduct), Span(30f, 90f, BridgeType.VerticalLift), Span(90f, 120f, BridgeType.Viaduct) }, Street, Rules);
            Assert.That(lift.Opens, Is.True);
            Assert.That(BridgeLines.Problem(One(BoreLine.Gas), lift, Rules), Is.EqualTo(BridgeLineProblem.None));

            // A country's rules may allow it.
            BridgeRules allowed = BridgeRules.Default();
            allowed.GasUnderClosedDecks = true;
            Assert.That(BridgeLines.Problem(One(BoreLine.Gas), BridgeLineSite.Of(new[] { Span(0f, 80f, BridgeType.Girder) }, Street, allowed), allowed), Is.EqualTo(BridgeLineProblem.None));
        }

        [Test]
        public void ATransmissionCableNeedsALargeBridge()
        {
            BridgeLineProblem Over(params BridgeSpan[] spans) => BridgeLines.Problem(One(BoreLine.Transmission), BridgeLineSite.Of(spans, Street, Rules), Rules);
            Assert.That(Over(Span(0f, 30f, BridgeType.Viaduct), Span(30f, 60f, BridgeType.Viaduct)), Is.EqualTo(BridgeLineProblem.Transmission));
            Assert.That(Over(Span(0f, 40f, BridgeType.Viaduct)), Is.EqualTo(BridgeLineProblem.None), "a span of 40 m");
            Assert.That(Over(Span(0f, 30f, BridgeType.Viaduct), Span(30f, 60f, BridgeType.Viaduct), Span(60f, 100f, BridgeType.Viaduct)), Is.EqualTo(BridgeLineProblem.None), "100 m in all");
            Assert.That(BridgeLines.Problem(One(BoreLine.HighVoltage), BridgeLineSite.Of(new[] { Span(0f, 20f, BridgeType.Viaduct) }, Street, Rules), Rules), Is.EqualTo(BridgeLineProblem.None), "60 kV needs no large bridge");
            Assert.That(BridgeLines.Why(BridgeLineProblem.Transmission, Rules), Does.Contain("100").And.Contain("40"));
        }

        [Test]
        public void ANarrowBridgeCarriesWhatFitsSideBySide()
        {
            CrossSection path = Ways().Select(RoadPresets.Get).Where(s => s.Class == RoadClass.Footway).OrderBy(s => s.HalfWidth).First();
            BridgeLineSite site = BridgeLineSite.Of(new[] { Span(0f, 120f, BridgeType.Viaduct) }, path, Rules);
            BoreLineSet carried = BoreLineSet.None;
            int fits = 0;
            foreach (BoreLine line in BoreLines.All)
            {
                if (BridgeLines.ProblemToAdd(carried, line, site, Rules) != BridgeLineProblem.None) continue;
                carried = carried.With(line);
                fits++;
            }

            Assert.That(fits, Is.GreaterThan(0), "a foot bridge carries a line");
            Assert.That(BridgeLines.WidthOf(carried), Is.LessThanOrEqualTo(site.Width + 1e-3f));
            BridgeLineProblem all = BridgeLines.Problem(Every(), site, Rules);
            Assert.That(all, Is.EqualTo(BridgeLines.WidthOf(Every()) > site.Width ? BridgeLineProblem.Room : BridgeLineProblem.None));
        }

        [Test]
        public void ABridgeThatStandsKeepsWhatItCarries()
        {
            BridgeLineSite open = BridgeLineSite.Of(new[] { Span(0f, 30f, BridgeType.Viaduct) }, Street, Rules), box = BridgeLineSite.Of(new[] { Span(0f, 30f, BridgeType.Girder) }, Street, Rules);
            BoreLineSet gas = One(BoreLine.Gas);
            Assert.That(BridgeLines.ProblemToAdd(gas, BoreLine.Water, box, Rules), Is.EqualTo(BridgeLineProblem.None), "a main in a box since an older save is not judged when another line is added");
            Assert.That(BridgeLines.ProblemToKeep(gas, box, box, Rules), Is.EqualTo(BridgeLineProblem.None));
            Assert.That(BridgeLines.ProblemToKeep(gas, open, box, Rules), Is.EqualTo(BridgeLineProblem.Gas), "a box in the place of open beams");
            Assert.That(BridgeLines.ProblemToKeep(gas, box, open, Rules), Is.EqualTo(BridgeLineProblem.None));
        }

        [Test]
        public void WorksOnALineCloseTheOutermostLaneAndThenTheOneOnTheOtherSide()
        {
            LaneType[] types = { LaneType.Sidewalk, LaneType.Driving, LaneType.Driving, LaneType.Driving, LaneType.Sidewalk };
            Assert.That(RoadWorksRules.OneClosedLane(types, 0), Is.EqualTo(new[] { false, false, false, true, false }));
            Assert.That(RoadWorksRules.OneClosedLane(types, 1), Is.EqualTo(new[] { false, true, false, false, false }));
            Assert.That(RoadWorksRules.OneClosedLane(new[] { LaneType.Sidewalk, LaneType.Driving }, 0), Is.Null, "its only lane: all of it closes");
            Assert.That(RoadWorksRules.OneClosedLane(new[] { LaneType.Rail, LaneType.Rail }, 0), Is.EqualTo(new[] { false, true }), "one track of two");
        }

        [Test]
        public void LinesBeingLaidStayWithABridgeOfSeveralPieces()
        {
            BridgeCell a = BridgeCell.New(5), b = BridgeCell.New(5);
            a.LinesPending = One(BoreLine.Water);
            b.LinesPending = One(BoreLine.Fibre);
            Assert.That(BridgeCell.Worse(a, b).LinesPending, Is.EqualTo(One(BoreLine.Water).With(BoreLine.Fibre)));
            Assert.That(a, Is.Not.EqualTo(BridgeCell.New(5)), "another state than a bridge without");
        }

        // ------------------------------------------------------------------ where they hang

        static IEnumerable<BridgeLineDeck> Decks()
        {
            foreach (float half in new[] { 1.5f, 3f, 4.5f, 6f, 9f, 14f })
            foreach (float depth in new[] { 0.6f, 1f, 1.5f, 2.2f, 5f })
            {
                yield return new BridgeLineDeck { Bed = BridgeLineBed.Beams, Half = half, Slab = 0.5f, Depth = depth, Left = true, Right = true };
                yield return new BridgeLineDeck { Bed = BridgeLineBed.Beams, Half = half, Slab = 0.5f, Depth = depth };
                foreach (float share in new[] { 0.7f, 0.75f, 0.8f }) yield return new BridgeLineDeck { Bed = BridgeLineBed.Box, Half = half, Slab = 0.5f, Depth = depth, Share = share, Left = true };
                if (depth > 2.7f) yield return new BridgeLineDeck { Bed = BridgeLineBed.DeckTruss, Half = half, Slab = 1.1f, Depth = depth, Share = 0.6f, Chord = 0.2f, Left = true, Right = true };
                yield return new BridgeLineDeck { Bed = BridgeLineBed.Guideway, Half = half, Slab = 0f, Depth = Math.Max(1.5f, depth), Beams = new[] { -2.5f, 2.5f }, BeamHalf = 0.75f };
            }
        }

        [Test]
        public void LinesHangOverTheDecksUndersideAndNeverInOneAnother()
        {
            var one = new List<BoreLineSet> { Every() };
            foreach (BoreLine line in BoreLines.All) one.Add(One(line));
            foreach (BridgeLineDeck deck in Decks())
            foreach (bool shortSpan in new[] { false, true })
            foreach (BoreLineSet lines in one)
            {
                string what = $"{deck.Bed}, {deck.Half} m half, {deck.Depth} m deep, {lines}";
                List<BridgeLinePlace> places = BridgeLineLayout.Places(lines, deck, 0.3f, 2.6f, 0.85f, shortSpan);
                for (int i = 0; i < places.Count; i++)
                {
                    BridgeLinePlace p = places[i];
                    float r = p.Size * 0.5f;
                    Assert.That(p.Y - r, Is.GreaterThanOrEqualTo(-deck.Depth), what + ": in the clear height below");
                    bool beside = Math.Abs(p.X) - r >= deck.Half;
                    if (deck.Bed != BridgeLineBed.Guideway)
                    {
                        Assert.That(beside || Math.Abs(p.X) + r <= deck.Half, Is.True, what + ": through the deck's edge");
                        Assert.That(p.Y + r, Is.LessThanOrEqualTo(beside ? 0f : -deck.Slab), what + ": in the slab");
                        Assert.That(Math.Abs(p.X) + r, Is.LessThanOrEqualTo(deck.Half + BridgeLineLayout.EdgeReach), what);
                        if (beside) Assert.That(p.X > 0f ? deck.Right : deck.Left, Is.True, what + ": where something else stands");
                    }

                    if (deck.Bed == BridgeLineBed.Box && !beside) Assert.That(Math.Abs(p.X) - r, Is.GreaterThanOrEqualTo(deck.Share * deck.Half), what + ": in the box");
                    if (deck.Bed == BridgeLineBed.Guideway)
                    {
                        foreach (float beam in deck.Beams) Assert.That(Math.Abs(p.X - beam) - r, Is.GreaterThanOrEqualTo(deck.BeamHalf), what + ": in a beam");
                    }

                    if (deck.Bed == BridgeLineBed.Beams && !beside && !shortSpan) Assert.That(InABeam(deck.Half, p.X, r), Is.False, what + ": in a beam");
                    for (int j = i + 1; j < places.Count; j++)
                    {
                        float apart = (p.Size + places[j].Size) * 0.5f;
                        Assert.That(Math.Abs(p.X - places[j].X) >= apart || Math.Abs(p.Y - places[j].Y) >= apart, Is.True, what + ": " + p.Line + " in " + places[j].Line);
                    }
                }
            }
        }

        static bool InABeam(float half, float x, float r)
        {
            float reach = 0.85f * half - 0.3f;
            int beams = BridgeLineLayout.BeamCount(0.85f * half, 0.3f, 2.6f);
            for (int n = 0; n < beams; n++)
            {
                float beam = -reach + 2f * reach * n / (beams - 1);
                if (Math.Abs(x - beam) < 0.3f + r - 1e-3f) return true;
            }

            return false;
        }

        [Test]
        public void EveryLineOfAStreetsBridgeIsDrawn()
        {
            float half = Street.HalfWidth;
            foreach (BridgeLineDeck deck in new[]
            {
                new BridgeLineDeck { Bed = BridgeLineBed.Beams, Half = half, Slab = 0.5f, Depth = 1.5f },
                new BridgeLineDeck { Bed = BridgeLineBed.Box, Half = half, Slab = 0.5f, Depth = 2f, Share = 0.7f, Left = true, Right = true },
            })
            {
                HashSet<BoreLine> drawn = BridgeLineLayout.Places(Every(), deck, 0.3f, 2.6f, 0.85f, false).Select(p => p.Line).ToHashSet();
                Assert.That(drawn, Is.EquivalentTo(BoreLines.All), deck.Bed.ToString());
            }

            Assert.That(BridgeLineLayout.Places(Every(), new BridgeLineDeck { Half = half, Slab = 0.5f, Depth = 2f }, 0.3f, 2.6f, 0.85f, false), Is.Empty, "a span that opens");
        }
    }
}
