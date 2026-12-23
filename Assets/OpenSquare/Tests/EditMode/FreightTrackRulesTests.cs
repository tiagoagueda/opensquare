using System;
using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Transit;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The limits of freight track (#1363): per rail kind and use, shared with the platform and rail rules, changed by
    /// regions, and the same in the shipped ruleset as in the code.
    /// </summary>
    public class FreightTrackRulesTests
    {
        [SetUp, TearDown]
        public void Reset()
        {
            FreightFixtures.ResetRules();
            PlatformRules.Current = null;
            RailRules.Current = null;
        }

        static (float, float) Pair(Limit l) => (l.Preferred, l.Hard);

        [Test]
        public void MainLinesHaveTheDecidedLimits()
        {
            FreightTrackRules r = FreightTrackRules.Default();
            Assert.That(r.TrainLength, Is.EqualTo(740f));
            Assert.That(r.BufferClearance, Is.EqualTo(FreightYard.ClearanceMetres), "as the old yards' sidings lose");
            Assert.That(r.RespotSeconds, Is.EqualTo(600));
            Assert.That(Pair(r.Radius(FreightTrackRole.Loading, RailKind.Heavy)), Is.EqualTo((190f, 100f)));
            Assert.That(Pair(r.Radius(FreightTrackRole.Loop, RailKind.Heavy)), Is.EqualTo((233f, 200f)));
            Assert.That(Pair(r.Radius(FreightTrackRole.Hump, RailKind.Heavy)), Is.EqualTo((190f, 100f)));
            Assert.That(Pair(r.Grade(FreightTrackRole.Loop, RailKind.Heavy)), Is.EqualTo((0f, 0.005f)));
            Assert.That(Pair(r.Grade(FreightTrackRole.Bowl, RailKind.Heavy)), Is.EqualTo((0.001f, 0.004f)));
            Assert.That(Pair(r.Grade(FreightTrackRole.Hump, RailKind.Heavy)), Is.EqualTo((0.04f, 0.055f)));
            Assert.That(Pair(r.Spacing), Is.EqualTo((4.5f, 4f)));
            Assert.That(Pair(r.LadderSpacing), Is.EqualTo((6.1f, 4.5f)));
            Assert.That(r.Grade(FreightTrackRole.None, RailKind.Heavy).IsNone, Is.True, "ordinary track is not judged");
        }

        [Test]
        public void StandingTrainsShareThePlatformRulesGradeOnEveryKind()
        {
            FreightTrackRules r = FreightTrackRules.Default();
            foreach (RailKind kind in Enum.GetValues(typeof(RailKind)))
            {
                Limit platforms = PlatformRules.Current.Kind(PlatformKinds.OfRail(kind)).ParkingGradeLimit(drawing: false);
                foreach (FreightTrackRole role in FreightTrackRoles.All)
                {
                    if (!FreightTrackRoles.Parks(role)) continue;
                    Limit grade = r.Grade(role, kind);
                    Assert.That(grade.IsNone, Is.EqualTo(platforms.IsNone), $"{kind} {role}");
                    if (!platforms.IsNone) Assert.That(grade.Hard, Is.EqualTo(platforms.Hard), $"{kind} {role}");
                }

                float curve = r.Radius(FreightTrackRole.Holding, kind).Hard;
                if (kind == RailKind.Heavy || kind == RailKind.Commuter) Assert.That(curve, Is.EqualTo(100f), kind.ToString());
                else Assert.That(curve, Is.EqualTo(RailRules.Current.ServiceMinRadius(kind)), kind + ": its own yard curve");
            }
        }

        [Test]
        public void YardsSortByTracksUpToAMost()
        {
            FreightTrackRules r = FreightTrackRules.Default();
            Assert.That(r.WagonsSorted(2, 0, false), Is.EqualTo(100));
            Assert.That(r.WagonsSorted(40, 0, false), Is.EqualTo(1_500));
            Assert.That(r.WagonsSorted(9, 20, true), Is.EqualTo(1_500), "below a hump only its sorting tracks count");
            Assert.That(r.WagonsSorted(9, 64, true), Is.EqualTo(3_000));
        }

        [Test]
        public void RegionsChangeSingleFields()
        {
            FreightTrackRules r = FreightTrackRules.Default(), us = r.ForCountry("CA"), ru = r.ForCountry("RU");
            Assert.That(us.Region, Is.EqualTo("us"));
            Assert.That(us.TrainLength, Is.EqualTo(2_400f));
            Assert.That(us.Radius(FreightTrackRole.Loading, RailKind.Commuter).Hard, Is.EqualTo(146f), "commuter track follows main lines");
            Assert.That(us.Grade(FreightTrackRole.Loop, RailKind.Heavy).Hard, Is.EqualTo(0.002f));
            Assert.That(us.Spacing.Hard, Is.EqualTo(4f), "not changed there");
            Assert.That(ru.Grade(FreightTrackRole.Arrival, RailKind.Heavy).Preferred, Is.EqualTo(0.0015f));
            Assert.That(r.ForCountry("PT"), Is.SameAs(r));
            Assert.That(r.TrainLength, Is.EqualTo(740f), "the rules themselves stay");
            foreach ((string country, float metres) in new[] { ("CN", 850f), ("IN", 650f), ("AU", 1_800f), ("JP", 520f) })
                Assert.That(r.ForCountry(country).TrainLength, Is.EqualTo(metres), country);
        }

        [Test]
        public void TheShippedTableIsTheCodesDefaults()
        {
            IDictionary<string, object> table = FreightFixtures.DefaultRules("freight_track");
            FreightTrackRules code = FreightTrackRules.Default(), shipped = FreightRulesReader.ReadTrack(table);
            foreach (string country in new[] { "", "US", "RU", "CN", "IN", "AU", "JP" })
            {
                FreightTrackRules a = code.ForCountry(country), b = shipped.ForCountry(country);
                Assert.That(b.Region, Is.EqualTo(a.Region));
                foreach (RailKind kind in Enum.GetValues(typeof(RailKind)))
                {
                    Assert.That(b.InheritsOf(kind), Is.EqualTo(a.InheritsOf(kind)), $"{kind}");
                    for (int f = 0; f < FreightTrackRules.Fields.Length; f++)
                    {
                        foreach (bool limit in new[] { false, true })
                            Assert.That(b.OwnValue(kind, f, limit), Is.EqualTo(a.OwnValue(kind, f, limit)), $"{country} {kind} {FreightTrackRules.Fields[f].Key} {limit}");
                    }
                }
            }

            // Everything is written out, but the grade the platform rules give.
            var heavy = (IDictionary<string, object>)table["heavy"];
            foreach (FreightTrackRules.TableField f in FreightTrackRules.Fields)
            {
                if (f.Key != "parking_max_grade") Assert.That(heavy.ContainsKey(f.Key), Is.True, f.Key);
                if (f.HasLimit) Assert.That(heavy.ContainsKey("preferred_" + f.Key), Is.True, "preferred_" + f.Key);
            }

            Assert.That(((IDictionary<string, object>)table["regions"]).Count, Is.EqualTo(code.Regions.Count));
        }

        [TestCase("{ heavy = { min_radious = 5 } }", "min_radious")]
        [TestCase("{ heavy = { preferred_train_length = 500 } }", "preferred_train_length")]
        [TestCase("{ canal = { min_radius = 50 } }", "canal")]
        [TestCase("{ heavy = { min_radius = 'x' } }", "min_radius")]
        [TestCase("{ heavy = { min_radius = 1 } }", "min_radius")]
        [TestCase("{ heavy = { inherits = 'commuter' } }", "inherits itself")]
        [TestCase("{ regions = { a = { heavy = { min_radius = 50 } } } }", "countries")]
        [TestCase("{ regions = { a = { countries = { 'PT' } }, b = { countries = { 'PT' } } } }", "two")]
        [TestCase("{ regions = { a = { countries = { 'PT' }, inherits = 'z' } } }", "not a region")]
        public void WrongTablesAreRefusedWithTheReason(string table, string says) =>
            Assert.That(Assert.Throws<FormatException>(() => FreightRulesReader.ReadTrack(FreightFixtures.LuaText(table))).Message, Does.Contain(says));

        [Test]
        public void ATableChangesOnlyWhatItSays()
        {
            FreightTrackRules r = FreightRulesReader.ReadTrack(FreightFixtures.LuaText("{ heavy = { train_length = 600, parking_max_grade = 0.001 } }"));
            Assert.That(r.TrainLength, Is.EqualTo(600f));
            Assert.That(Pair(r.Grade(FreightTrackRole.Loading, RailKind.Heavy)), Is.EqualTo((0f, 0.001f)));
            Assert.That(r.Spacing.Hard, Is.EqualTo(4f));
            Assert.That(r.ForCountry("US").TrainLength, Is.EqualTo(2_400f), "the game's own regions stay");
        }
    }
}
