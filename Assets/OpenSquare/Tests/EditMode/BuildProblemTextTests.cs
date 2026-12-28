using System;
using NUnit.Framework;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain.Layers;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The one wording of a refused road or track (#1181): every problem gives a
    /// translated sentence with the way's own noun, never an internal name.
    /// </summary>
    public class BuildProblemTextTests
    {
        [TearDown] public void ResetLanguage() => Translations.Use(Translations.English, null);

        /// <summary>A problem with numbers that mean something for every sentence.</summary>
        static BuildProblemFacts Facts(BuildProblem problem, WayNoun noun) => new BuildProblemFacts
        {
            Problem = problem,
            Noun = noun,
            Grade = 0.12f,
            MaxGrade = 0.04f,
            LeastLength = 900f,
            ClearanceShort = 1.5f,
            Radius = 80f,
            LeastRadius = 190f,
            HeightLimitShort = 6f,
            HeightLimitSource = HeightLimitSource.Airport,
            ApartDrawn = RailKind.Metro,
            ApartOther = RailKind.Heavy,
            BendTurn = 90f,
            BendNeed = 190f,
            BendHave = 45f,
            SwitchNeed = 60f,
            SwitchHave = 20f,
            Bridge = new BridgeIssue { Kind = BridgeIssueKind.LowClearance, Short = 2f, Over = ObstacleKind.Water },
            TunnelProblem = "The ground is too wet to dig.",
            TunnelDeeper = 8f,
        };

        static BuildProblem[] Problems() => (BuildProblem[])Enum.GetValues(typeof(BuildProblem));

        static WayNoun[] Nouns() => (WayNoun[])Enum.GetValues(typeof(WayNoun));

        [Test]
        public void EveryProblemGivesASentenceWithoutItsInternalName()
        {
            foreach (WayNoun noun in Nouns())
            {
                foreach (BuildProblem problem in Problems())
                {
                    string text = BuildProblemText.Sentence(Facts(problem, noun));
                    string where = problem + " for " + noun;
                    Assert.That(text, Is.Not.Null.And.Not.Empty, where);
                    if (problem != BuildProblem.None)
                    {
                        Assert.That(text, Does.Not.Contain(problem.ToString()), where);
                    }

                    Assert.That(text, Does.Not.Contain("{").And.Not.Contain("}"), where + ": every placeholder filled");
                    Assert.That(text.TrimEnd(), Does.EndWith("."), where + ": a sentence");
                }
            }
        }

        [Test]
        public void ATracksSentenceNeverSaysRoad()
        {
            foreach (WayNoun noun in new[] { WayNoun.Railway, WayNoun.TramTrack, WayNoun.Metro })
            {
                Assert.That(BuildProblemText.IsTrack(noun), Is.True);
                foreach (BuildProblem problem in Problems())
                {
                    string text = BuildProblemText.Sentence(Facts(problem, noun));
                    Assert.That(text.ToLowerInvariant(), Does.Not.Contain("road"), problem + " for " + noun);
                }
            }

            Assert.That(BuildProblemText.CannotBuild(WayNoun.Railway), Is.EqualTo("The railway cannot be built there."));
            Assert.That(BuildProblemText.Sentence(Facts(BuildProblem.TooTightCurve, WayNoun.Railway)), Does.Contain("railway"));
            Assert.That(BuildProblemText.Sentence(Facts(BuildProblem.TooTightCurve, WayNoun.Metro)), Does.Contain("metro"));
            Assert.That(BuildProblemText.Sentence(Facts(BuildProblem.TooTightCurve, WayNoun.TramTrack)), Does.Contain("tram track"));
        }

        [Test]
        public void EverySentenceIsTranslated()
        {
            // The made-up language brackets everything that went through the translations.
            Translations.Use(Translations.Pseudo, null);
            foreach (WayNoun noun in Nouns())
            {
                Assert.That(BuildProblemText.CannotBuild(noun), Does.StartWith("["), noun.ToString());
                foreach (BuildProblem problem in Problems())
                {
                    Assert.That(BuildProblemText.Sentence(Facts(problem, noun)), Does.StartWith("["), problem + " for " + noun);
                }
            }
        }

        [Test]
        public void TheRoadsWordingKeepsItsText()
        {
            // Unchanged English keeps its translators' work (#1181).
            Assert.That(BuildProblemText.CannotBuild(WayNoun.Road), Is.EqualTo("The road cannot be built there."));
            Assert.That(BuildProblemText.CannotBuild(WayNoun.Street), Is.EqualTo("The street cannot be built there."));
            Assert.That(BuildProblemText.Sentence(Facts(BuildProblem.TooShort, WayNoun.Road)), Is.EqualTo("Too short."));
            Assert.That(BuildProblemText.Sentence(Facts(BuildProblem.TooSteep, WayNoun.Road)), Does.StartWith("Too steep: ").And.Contain("the limit for this road is"));
            Assert.That(BuildProblemText.Sentence(Facts(BuildProblem.TooSteep, WayNoun.Railway)), Does.Contain("the limit for this track is"));
            Assert.That(BuildProblemText.Sentence(Facts(BuildProblem.TrackBend, WayNoun.Railway)), Does.StartWith("No room for this bend: a 90"));
            Assert.That(BuildProblemText.Sentence(Facts(BuildProblem.None, WayNoun.Metro)), Is.EqualTo("The metro cannot be built there."));
        }

        [Test]
        public void TheBridgeKeyIsNamedOnlyWhereThereIsOne()
        {
            var issue = new BridgeIssue { Kind = BridgeIssueKind.StyleCannotSpan, Short = 40f, Type = BridgeType.Arch };
            Assert.That(BuildProblemText.BridgeSentence(issue, false, "B"), Does.Contain("arch").And.Contain("(B to change)"));
            Assert.That(BuildProblemText.BridgeSentence(issue, false, null), Does.Contain("arch").And.Not.Contain("to change"));
            var low = new BridgeIssue { Kind = BridgeIssueKind.LowClearance, Short = 2f, Over = ObstacleKind.Rail };
            Assert.That(BuildProblemText.BridgeSentence(low, true, null), Does.Contain("raise the track"));
            Assert.That(BuildProblemText.BridgeSentence(low, false, null), Does.Contain("raise the road"));
        }

        [Test]
        public void TheGamesOwnPickSaysWhy()
        {
            var texts = new System.Collections.Generic.HashSet<string>();
            foreach (BridgeWhy why in new[] { BridgeWhy.Cheapest, BridgeWhy.OnlyOne, BridgeWhy.Usual, BridgeWhy.Headroom, BridgeWhy.Ships })
            {
                string text = BuildProblemText.BridgePickText(BridgeType.Girder, BridgeForm.ThroughTruss, why);
                Assert.That(text, Does.Contain(BuildProblemText.BridgeFormName(BridgeType.Girder, BridgeForm.ThroughTruss)));
                Assert.That(texts.Add(text), Is.True, "each reason its own words");
            }
        }

        [Test]
        public void TheNounComesFromTheSection()
        {
            Assert.That(BuildProblemText.NounOf(true, false, RoadClass.Rural, RailKind.Heavy), Is.EqualTo(WayNoun.Railway));
            Assert.That(BuildProblemText.NounOf(true, false, RoadClass.Rural, RailKind.Metro), Is.EqualTo(WayNoun.Metro));
            Assert.That(BuildProblemText.NounOf(true, false, RoadClass.Rural, null), Is.EqualTo(WayNoun.Railway), "a gauge changer");
            Assert.That(BuildProblemText.NounOf(false, true, RoadClass.Local, null), Is.EqualTo(WayNoun.TramTrack));
            Assert.That(BuildProblemText.NounOf(false, false, RoadClass.Local, null), Is.EqualTo(WayNoun.Street));
            Assert.That(BuildProblemText.NounOf(false, false, RoadClass.Arterial, null), Is.EqualTo(WayNoun.Street));
            Assert.That(BuildProblemText.NounOf(false, false, RoadClass.Footway, null), Is.EqualTo(WayNoun.Path));
            Assert.That(BuildProblemText.NounOf(false, false, RoadClass.Motorway, null), Is.EqualTo(WayNoun.Road));
            Assert.That(BuildProblemText.NounOf(false, false, RoadClass.Rural, null), Is.EqualTo(WayNoun.Road));
        }
    }
}
