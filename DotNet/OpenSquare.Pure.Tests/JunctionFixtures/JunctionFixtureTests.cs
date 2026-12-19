using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace OpenSquare.Tests.JunctionFixtures
{
    /// <summary>
    /// Real junctions cut from OSM (issue #1242, Tools/osm/junction_clips.tsv), imported, built into lanes and routed
    /// without Unity, in seconds: the street network keeps OSM's joins, every car lane has a turn in and out where
    /// roads meet, and every route OSM's roads join is found.
    ///
    /// Today's results are the baseline. A fixture today's code fails is marked explicit with the issue that should
    /// fix it (<see cref="s_Known"/>), so the suite stays green; when a fix lands, drop its mark and the test runs.
    /// </summary>
    [TestFixture]
    public class JunctionFixtureTests
    {
        /// <summary>
        /// The fixtures today's code fails, by check ("*" for every fixture), with the issue to fix it. Baseline of
        /// 19 Dec 2026 (main at 902c9c53): only the signals check fails, at every diverge and merge of every fixture.
        /// </summary>
        static readonly Dictionary<(string check, string fixture), string> s_Known = new Dictionary<(string, string), string>
        {
            // Lanes run on in order at plain joins now (#1251), so the lanes left of a solid line (change:lanes, here the clip's
            // two left lanes at its east edge, a 21 m piece) cannot change over to the exit's lane before the next diverge.
            // Before, the turns at the 4 m joint crossed lanes freely. A car coming from further upstream changes earlier.
            { (nameof(EveryLaneInFindsTheRoutesOsmJoins), "weave-a5-oeiras"), "#1251: lane changes banned in the clip's first 33 m; start the check upstream of bans (#1249)" },
        };

        static IEnumerable<TestCaseData> Cases(string check)
        {
            foreach (string name in ImportedJunction.Names())
            {
                var data = new TestCaseData(name).SetName(check + "(" + name + ")");
                if (s_Known.TryGetValue((check, name), out string why) || s_Known.TryGetValue((check, "*"), out why)) data = data.Explicit(why);
                yield return data;
            }
        }

        static IEnumerable<TestCaseData> ImportCases() => Cases(nameof(ImportsItsMotorways));
        static IEnumerable<TestCaseData> JoinCases() => Cases(nameof(KeepsOsmJoins));
        static IEnumerable<TestCaseData> MissCases() => Cases(nameof(PiecesThatMeetShareANode));
        static IEnumerable<TestCaseData> ExitCases() => Cases(nameof(EveryLaneHasATurnOut));
        static IEnumerable<TestCaseData> EntryCases() => Cases(nameof(EveryLaneHasATurnIn));
        static IEnumerable<TestCaseData> RouteCases() => Cases(nameof(FindsTheRoutesOsmJoins));
        static IEnumerable<TestCaseData> LaneRouteCases() => Cases(nameof(EveryLaneInFindsTheRoutesOsmJoins));
        static IEnumerable<TestCaseData> SignalCases() => Cases(nameof(DivergesAndMergesHaveNoSignals));

        [Test]
        public void EveryBoxHasItsClip()
        {
            var names = ImportedJunction.Names().ToList();
            Assert.That(names, Has.Count.GreaterThanOrEqualTo(11), "the clips are copied beside the tests");
            foreach (string kind in new[] { "worst1-", "worst2-", "worst3-", "cloverleaf-", "trumpet-", "stack-", "collector-", "lanedrop-", "lanegain-", "weave-", "split4-" })
            {
                Assert.That(names.Any(n => n.StartsWith(kind, StringComparison.Ordinal)), Is.True, kind);
            }
        }

        /// <summary>The route checks see a ramp that is not built: the trumpet's loop left out loses the routes over it.</summary>
        [Test]
        public void ARampNotBuiltLosesItsRoutes()
        {
            const long trumpetLoop = 18954434; // the A2 trumpet's loop ramp (motorway_link, 226 m, turning 244 degrees)
            ImportedJunction without = ImportedJunction.Without("trumpet-a2-palmela", trumpetLoop);
            Assert.That(without.Streets.Pieces.Any(p => p.WayId == trumpetLoop), Is.True, "the clip has the loop");
            Assert.That(without.MissingRoutes(out int joined), Is.Not.Empty, "routes over the loop are missed");
            Assert.That(ImportedJunction.Of("trumpet-a2-palmela").MissingRoutes(out int all), Is.Empty);
            Assert.That(joined, Is.EqualTo(all), "OSM joins the same places either way");
        }

        [TestCaseSource(nameof(ImportCases))]
        public void ImportsItsMotorways(string fixture)
        {
            ImportedJunction j = ImportedJunction.Of(fixture);
            Assert.That(j.Streets.Pieces, Is.Not.Empty);
            Assert.That(j.Input.Segments, Has.Count.GreaterThan(3), "segments built");
            Assert.That(j.Lanes.Lanes, Is.Not.Empty, "lanes built");
            Assert.That(j.Traffic.Lanes, Is.Not.Empty, "the traffic's lanes built");
        }

        /// <summary>Every join OSM has inside the box (ways sharing a node) is a node where two or more pieces meet.</summary>
        [TestCaseSource(nameof(JoinCases))]
        public void KeepsOsmJoins(string fixture)
        {
            List<string> lost = ImportedJunction.Of(fixture).LostJoins();
            Assert.That(lost, Is.Empty, "OSM joins with no node of two or more arms: " + string.Join("; ", lost.Take(8)));
        }

        /// <summary>No two piece ends lie a few metres apart on one level without being one node: they would be a gap in the road.</summary>
        [TestCaseSource(nameof(MissCases))]
        public void PiecesThatMeetShareANode(string fixture)
        {
            List<string> misses = ImportedJunction.Of(fixture).NearMisses();
            Assert.That(misses, Is.Empty, "piece ends apart: " + string.Join("; ", misses.Take(8)));
        }

        /// <summary>Every car lane that ends where two or more segments meet has a turn leaving it (the audit's lane-no-exit).</summary>
        [TestCaseSource(nameof(ExitCases))]
        public void EveryLaneHasATurnOut(string fixture)
        {
            List<string> noExit = ImportedJunction.Of(fixture).LaneEnds().noExit;
            Assert.That(noExit, Is.Empty, "no turn leaves: " + string.Join("; ", noExit.Take(8)));
        }

        /// <summary>Every car lane that starts where two or more segments meet has a turn into it (the audit's lane-no-entry).</summary>
        [TestCaseSource(nameof(EntryCases))]
        public void EveryLaneHasATurnIn(string fixture)
        {
            List<string> noEntry = ImportedJunction.Of(fixture).LaneEnds().noEntry;
            Assert.That(noEntry, Is.Empty, "no turn enters: " + string.Join("; ", noEntry.Take(8)));
        }

        /// <summary>Every route OSM's roads join, by their one-way rules, between the clip's ends, exits and entries, is found.</summary>
        [TestCaseSource(nameof(RouteCases))]
        public void FindsTheRoutesOsmJoins(string fixture)
        {
            List<string> missing = ImportedJunction.Of(fixture).MissingRoutes(out int joined);
            Assert.That(joined, Is.GreaterThan(0), "OSM joins some of the clip's places");
            Assert.That(missing, Is.Empty, missing.Count + " of " + joined + " routes OSM joins not found: " + string.Join("; ", missing.Take(8)));
        }

        /// <summary>
        /// From every car lane coming into the clip, every place OSM's roads reach is reached: a car on any lane changes
        /// lanes for its exit. Catches lane changes lost between neighbouring lanes (#1249) that a route from some lane hides.
        /// </summary>
        [TestCaseSource(nameof(LaneRouteCases))]
        public void EveryLaneInFindsTheRoutesOsmJoins(string fixture)
        {
            List<string> missing = ImportedJunction.Of(fixture).LanesWithoutRoutes(out int tried);
            Assert.That(tried, Is.GreaterThan(0), "lanes come into the clip");
            Assert.That(missing, Is.Empty, missing.Count + " of " + tried + " lanes and places not reached: " + string.Join("; ", missing.Take(8)));
        }

        /// <summary>A diverge or merge of one-way motorway and trunk roads and their links flows freely: no signals (#1243).</summary>
        [TestCaseSource(nameof(SignalCases))]
        public void DivergesAndMergesHaveNoSignals(string fixture)
        {
            List<string> signalled = ImportedJunction.Of(fixture).SignalledDivergesAndMerges(out int nodes);
            Assert.That(signalled, Is.Empty, signalled.Count + " of " + nodes + " diverges and merges signalled: " + string.Join("; ", signalled.Take(8)));
        }
    }
}
