using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Underground;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The bores of railways (#1763): every railway the rules make has its trains inside its bores, whatever the shape
    /// and the layout, with its line's loading gauge, all of its tracks, and room for car shuttles where they are asked for.
    /// </summary>
    public class TunnelRailBoreTests
    {
        static readonly TunnelShape[] s_Shapes = { TunnelShape.Circular, TunnelShape.Horseshoe, TunnelShape.FlatArch, TunnelShape.Box };
        static readonly TunnelLayout[] s_Layouts = { TunnelLayout.Auto, TunnelLayout.SingleBore, TunnelLayout.TwinBore };

        /// <summary>Whether a point, metres from the bore's axis and above the rails, is inside one bore.</summary>
        static bool Inside(in TunnelSection s, float x, float y)
        {
            const float Hair = 0.02f;
            float half = s.InnerWidth * 0.5f + Hair;
            if (s.Shape == TunnelShape.Circular) return x * x + (y - s.CentreAbove) * (y - s.CentreAbove) <= half * half;
            float top = s.CentreAbove + s.InnerHeight * 0.5f + Hair, bottom = s.CentreAbove - s.InnerHeight * 0.5f - Hair;
            if (Math.Abs(x) > half || y > top || y < bottom) return false;
            float springing = top - s.ArchRise;
            if (s.ArchRise <= 0f || y <= springing) return true;
            float up = (y - springing) / s.ArchRise, out_ = x / half;
            return up * up + out_ * out_ <= 1f;
        }

        static TunnelSection Bore(RailCrossSection rail, TunnelShape shape, TunnelLayout layout, RailRules rules, float length = 800f, bool wide = false, bool before = false) =>
            TunnelProfiles.Rail(rail, shape, layout, length, DigClass.Soil, rules, TunnelRules.Current, wide: wide, before: before);

        /// <summary>Every railway the rules make, each kind, tracks, power, gauge and rack of it.</summary>
        static List<RailCrossSection> Railways(RailRules rules) => RailPresets.BuiltIn(rules).ToList();

        [Test]
        public void EveryRailwaysTrainsAreInsideItsBoresInEveryShapeAndLayout()
        {
            RailRules rules = RailRules.Default();
            List<RailCrossSection> all = Railways(rules);
            Assert.That(all.Select(r => r.Kind).Distinct().Count(), Is.EqualTo(Enum.GetValues(typeof(RailKind)).Length), "every kind of railway has a preset");
            var wrong = new List<string>();
            foreach (RailCrossSection rail in all)
            {
                foreach (TunnelShape shape in s_Shapes)
                {
                    foreach (TunnelLayout layout in s_Layouts)
                    {
                        TunnelSection s = Bore(rail, shape, layout, rules);
                        string what = $"{rail.Id} {shape} {layout}: ";
                        if (s.Bores * s.PerBore < rail.TrackCount) wrong.Add(what + $"{s.Bores} bores of {s.PerBore} for {rail.TrackCount} tracks");
                        if (layout == TunnelLayout.SingleBore && s.Bores != 1) wrong.Add(what + "one bore was asked for");

                        TunnelProfiles.LargestTrain(rail, false, false, out float width, out float height, rules);
                        List<float> at = rail.TrackOffsets();
                        float outer = s.Bores == 1 ? (at[at.Count - 1] - at[0]) * 0.5f : (s.PerBore - 1) * rules.Kind(rail.Kind).TrackSpacing * 0.5f;
                        LoadingGauge limit = TunnelProfiles.LoadingGaugeOf(rail.Kind, rail.GaugeMm, rail.SecondGaugeMm, rules);
                        float tall = limit != null ? (float)limit.Body : rules.Kind(rail.Kind).Clearance;
                        if (!Inside(s, outer + width * 0.5f, 1f)) wrong.Add(what + $"a train {width:0.00} m wide on the outer track, {outer:0.00} m out, in {s.InnerWidth:0.00} m");
                        if (!Inside(s, outer + width * 0.3f, tall)) wrong.Add(what + $"a train {tall:0.00} m tall in {s.InnerHeight:0.00} m");

                        if (rail.Kind != RailKind.VacuumTube) continue;
                        float r = TubeProfile.Radius + TubeProfile.JointDepth, middle = TubeProfile.CentreHeight + TubeProfile.RunningLevelOverLine;
                        for (int i = 0; i <= 4; i++)
                        {
                            float a = i * (float)Math.PI / 8f;
                            if (!Inside(s, outer + r * (float)Math.Cos(a), middle + r * (float)Math.Sin(a))) wrong.Add(what + $"the tube itself touches the lining at {i * 22.5f:0} degrees");
                        }
                    }
                }
            }

            Assert.That(wrong, Is.Empty, $"{all.Count} railways:\n" + string.Join("\n", wrong.Take(40)));
            TestContext.WriteLine($"{all.Count} railways in {s_Shapes.Length} shapes and {s_Layouts.Length} layouts");
        }

        [Test]
        public void MoreTracksNeedWiderBores([Values] TunnelShape shape)
        {
            RailRules rules = RailRules.Default();
            float last = 0f;
            for (int tracks = 1; tracks <= 4; tracks++)
            {
                RailCrossSection rail = RailPresets.Compose(RailKind.Heavy, tracks, Electrification.Overhead, rules);
                TunnelSection one = Bore(rail, shape, TunnelLayout.SingleBore, rules);
                Assert.That(one.PerBore, Is.EqualTo(tracks));
                Assert.That(one.InnerWidth, Is.GreaterThan(last), $"{tracks} tracks");
                last = one.InnerWidth;
            }

            TunnelSection four = Bore(RailPresets.Compose(RailKind.Heavy, 4, Electrification.Overhead, rules), shape, TunnelLayout.TwinBore, rules);
            TunnelSection two = Bore(RailPresets.Compose(RailKind.Heavy, 2, Electrification.Overhead, rules), shape, TunnelLayout.SingleBore, rules);
            Assert.That((four.Bores, four.PerBore), Is.EqualTo((2, 2)));
            Assert.That(four.InnerWidth, Is.EqualTo(two.InnerWidth).Within(0.051f), "four tracks in twin bores are two double-track bores");
        }

        [Test]
        public void LeftToTheGameThreeAndFourTracksGetTwinBores()
        {
            RailRules rules = RailRules.Default();
            Assert.That(Bore(RailPresets.Compose(RailKind.Commuter, 2, Electrification.Overhead, rules), TunnelShape.Circular, TunnelLayout.Auto, rules).Bores, Is.EqualTo(1), "a short tunnel of two tracks");
            foreach (int tracks in new[] { 3, 4 })
            {
                TunnelSection s = Bore(RailPresets.Compose(RailKind.Commuter, tracks, Electrification.Overhead, rules), TunnelShape.Circular, TunnelLayout.Auto, rules);
                Assert.That((s.Bores, s.PerBore), Is.EqualTo((2, 2)), $"{tracks} tracks");
            }
        }

        [Test]
        public void TheBoreTakesTheLinesLoadingGauge()
        {
            RailRules rules = RailRules.Default();
            foreach ((int gauge, float width, float height) in new[] { (RailRules.RussianGaugeMm, 3.75f, 5.3f), (RailRules.IndianGaugeMm, 3.66f, 4.27f), (RailRules.IberianGaugeMm, 3.2f, 4.7f) })
            {
                TunnelSection s = Bore(RailPresets.Compose(RailKind.Heavy, 1, Electrification.None, rules, gauge), TunnelShape.Circular, TunnelLayout.SingleBore, rules);
                Assert.That(Inside(s, width * 0.5f, height * 0.75f), Is.True, $"{gauge} mm: full width at three quarters of the height, bore {s.InnerWidth:0.00} m");
                Assert.That(Inside(s, width * 0.4f, height), Is.True, $"{gauge} mm: the roof, bore {s.InnerWidth:0.00} m");
            }

            RailRules regions = RailRules.Default();
            regions.SetRegions(new[] { new GaugeRegion { Key = "north_american", Countries = new[] { "US" } } });
            RailRules american = regions.ForCountry("US");
            RailCrossSection stack = RailPresets.Compose(RailKind.Heavy, 1, Electrification.None, american);
            TunnelProfiles.LargestTrain(stack, false, false, out float w, out float h, american);
            Assert.That(TunnelProfiles.Takes(w, h, 3.2, 6.1), Is.True, "containers two high");
            Assert.That(Inside(Bore(stack, TunnelShape.Circular, TunnelLayout.SingleBore, american), 3.4f * 0.4f, 6.1f), Is.True);

            TunnelProfiles.LargestTrain(RailPresets.Compose(RailKind.Heavy, 1, Electrification.None, rules), false, false, out w, out h, rules);
            Assert.That(TunnelProfiles.Takes(w, h, 3.2, 6.1), Is.False, "not in a tunnel for ordinary trains");
        }

        /// <summary>
        /// The height over the rails a box is clear to, worked out from the rules and not from the code: the wire 0.4 m under the open
        /// line's 5.5 m, or 0.27 m over the tallest train at 25 kV, and the 0.5 m a conductor rail takes there; never under 5.6 m, the
        /// open line's 6.0 m less 0.4 m. A box is that and the track bed's 0.7 m high, in steps of 5 cm.
        /// </summary>
        [TestCase(RailRules.StandardGaugeMm, 0, false, 5.6f)]
        [TestCase(RailRules.RussianGaugeMm, 0, false, 5.3f + 0.27f + 0.5f)]    // 6.07 m
        [TestCase(RailRules.StandardGaugeMm, 0, true, 5.6f + 0.27f + 0.5f)]    // 6.37 m
        [TestCase(RailRules.RussianGaugeMm, 0, true, 5.6f + 0.27f + 0.5f)]     // the shuttles are the taller
        [TestCase(RailRules.IberianGaugeMm, 0, false, 5.6f)]                   // trains of 4.7 m go under the usual wire
        [TestCase(RailRules.IndianGaugeMm, 0, false, 5.6f)]
        [TestCase(RailRules.IndianGaugeMm, RailRules.RussianGaugeMm, false, 5.3f + 0.27f + 0.5f)]   // dual gauge: the narrower one's trains are the taller
        public void AWiredBoreIsAsTallAsItsTallestTrainNeeds(int gauge, int second, bool wide, float clear)
        {
            RailRules rules = RailRules.Default();
            TunnelRules t = new TunnelRules();
            TunnelSection Dug(TunnelOverhead design, bool before = false) => TunnelProfiles.Rail(RailKind.Heavy, 1, Electrification.Overhead, gauge, TunnelShape.Box, TunnelLayout.SingleBore,
                800f, DigClass.Soil, rules, t, design, 25_000, wide && !before, before, secondGaugeMm: second);
            TunnelSection s = Dug(TunnelOverhead.ConductorRail);
            Assert.That(s.InnerHeight, Is.EqualTo(clear + t.RailTrackBed).Within(0.0501f), $"{s.InnerHeight:0.000} m");
            Assert.That(s.InnerHeight, Is.GreaterThanOrEqualTo(clear + t.RailTrackBed - 1e-3f));
            Assert.That(Dug(TunnelOverhead.ConductorRail, before: true).InnerHeight, Is.EqualTo(5.6f + t.RailTrackBed).Within(0.0501f), "one from before is as it was dug");
        }

        /// <summary>The round bores of docs/TUNNELS.md, "Bore sizes": the smallest circle round the train, its wire and the walkway, worked out apart from the game's code.</summary>
        [TestCase(2, RailRules.StandardGaugeMm, false, false, 10.2f)]
        [TestCase(2, RailRules.RussianGaugeMm, false, false, 11.05f)]
        [TestCase(1, RailRules.StandardGaugeMm, false, true, 8.4f)]
        [TestCase(1, RailRules.StandardGaugeMm, true, false, 8.4f)]
        public void TheRoundBoresOfTheDocs(int tracks, int gauge, bool wide, bool american, float inside)
        {
            RailRules rules = RailRules.Default();
            if (american)
            {
                rules.SetRegions(new[] { new GaugeRegion { Key = "north_american", Countries = new[] { "US" } } });
                rules = rules.ForCountry("US");
            }

            TunnelSection s = TunnelProfiles.Rail(RailKind.Heavy, tracks, Electrification.Overhead, gauge, TunnelShape.Circular, TunnelLayout.SingleBore,
                800f, DigClass.Soil, rules, new TunnelRules(), TunnelOverhead.ConductorRail, 25_000, wide);
            Assert.That(s.InnerWidth, Is.EqualTo(inside).Within(1e-3f));
        }

        [Test]
        public void AMetroTheTramsAndTheGuidewaysKeepTheirOwnTrainsSize()
        {
            foreach (RailKind kind in new[] { RailKind.Metro, RailKind.LightRail, RailKind.Maglev, RailKind.VacuumTube })
            {
                Assert.That(TunnelProfiles.TakesLoadingGauge(kind), Is.False, kind.ToString());
                Assert.That(TunnelProfiles.TakesWideShuttles(kind), Is.False, kind.ToString());
            }

            RailRules rules = RailRules.Default();
            RailCrossSection metro = RailPresets.Compose(RailKind.Metro, 2, Electrification.ThirdRail, rules);
            Assert.That(Bore(metro, TunnelShape.Circular, TunnelLayout.SingleBore, rules).InnerWidth, Is.EqualTo(Bore(metro, TunnelShape.Circular, TunnelLayout.SingleBore, rules, before: true).InnerWidth));
            Assert.That(TunnelProfiles.WideShuttlesProblem(metro, TunnelShape.Circular, TunnelLayout.TwinBore, 800f, rules), Is.Not.Null);
        }

        [Test]
        public void CarShuttlesNeedWiderBores()
        {
            // The Channel Tunnel's bores are 7.6 m inside, for shuttles 4.1 m wide and 5.6 m tall under wires at 25 kV.
            RailRules rules = RailRules.Default();
            TunnelRules t = TunnelRules.Current;
            RailCrossSection line = RailPresets.Compose(RailKind.Heavy, 2, Electrification.Overhead, rules);
            TunnelSection plain = Bore(line, TunnelShape.Circular, TunnelLayout.TwinBore, rules, 50_000f), wide = Bore(line, TunnelShape.Circular, TunnelLayout.TwinBore, rules, 50_000f, wide: true);
            TestContext.WriteLine($"plain {plain.InnerWidth:0.00} m, for car shuttles {wide.InnerWidth:0.00} m");
            Assert.That(wide.InnerWidth, Is.GreaterThan(plain.InnerWidth));
            Assert.That(wide.InnerWidth, Is.InRange(7.0f, 8.4f));
            Assert.That(Inside(wide, t.WideShuttleWidth * 0.5f, t.WideShuttleHeight * 0.75f), Is.True);
            Assert.That(Inside(wide, t.WideShuttleWidth * 0.4f, t.WideShuttleHeight), Is.True);

            TunnelProfiles.LargestTrain(line, true, false, out float w, out float h, rules);
            Assert.That(TunnelProfiles.Takes(w, h, 4.08, 5.6), Is.True);
            TunnelProfiles.LargestTrain(line, false, false, out w, out h, rules);
            Assert.That(TunnelProfiles.Takes(w, h, 4.08, 5.6), Is.False);
            Assert.That(TunnelProfiles.Takes(w, h, 0, 0), Is.True, "a train of unknown size is not complained of");

            // Side by side in one bore two of them would touch at the usual spacing: the game parts them, and says no to one bore.
            if (rules.Kind(RailKind.Heavy).TrackSpacing < t.WideShuttleWidth + t.LoadingGaugeRoom)
            {
                Assert.That(TunnelProfiles.WideShuttlesProblem(line, TunnelShape.Circular, TunnelLayout.SingleBore, 800f, rules), Is.Not.Null);
                Assert.That(Bore(line, TunnelShape.Circular, TunnelLayout.Auto, rules, wide: true).Bores, Is.EqualTo(2));
            }

            Assert.That(TunnelProfiles.WideShuttlesProblem(line, TunnelShape.Circular, TunnelLayout.TwinBore, 800f, rules), Is.Null);
            Assert.That(TunnelProfiles.WideShuttlesProblem(line, TunnelShape.Circular, TunnelLayout.Auto, 800f, rules), Is.Null);
        }

        [Test]
        public void TheAirOfFastTrainsMakesABoreWiderAndTallerTogether()
        {
            RailRules rules = RailRules.Default();
            foreach (int tracks in new[] { 1, 2 })
            {
                foreach (TunnelShape shape in new[] { TunnelShape.Box, TunnelShape.Horseshoe, TunnelShape.FlatArch })
                {
                    RailCrossSection line = RailPresets.Compose(RailKind.HighSpeed, tracks, Electrification.Overhead, rules);
                    TunnelSection s = Bore(line, shape, TunnelLayout.SingleBore, rules), old = Bore(line, shape, TunnelLayout.SingleBore, rules, before: true);
                    string what = $"{tracks} tracks, {shape}: {s.InnerWidth:0.00} by {s.InnerHeight:0.00} m, before {old.InnerWidth:0.00} by {old.InnerHeight:0.00} m";
                    TestContext.WriteLine(what);
                    Assert.That(s.FreeArea, Is.GreaterThanOrEqualTo(TunnelRules.Current.FreeAreaFor(rules.Kind(RailKind.HighSpeed).DesignSpeed * 3.6f, tracks) - 0.2f), what);
                    Assert.That(s.InnerHeight, Is.LessThanOrEqualTo(Math.Max(old.InnerHeight, s.InnerWidth * TunnelRules.Current.RailHeightToWidth) + 0.11f), what);
                    if (old.InnerHeight > old.InnerWidth + 0.2f)
                    {
                        Assert.That(s.InnerWidth, Is.GreaterThan(old.InnerWidth), what);
                        Assert.That(s.InnerHeight, Is.LessThan(old.InnerHeight), what);
                    }
                }
            }
        }

        [Test]
        public void ATunnelDugBeforeKeepsItsTwoTrackBore()
        {
            RailRules rules = RailRules.Default();
            TunnelSection two = Bore(RailPresets.Compose(RailKind.Heavy, 2, Electrification.Overhead, rules), TunnelShape.Box, TunnelLayout.SingleBore, rules, before: true);
            TunnelSection four = Bore(RailPresets.Compose(RailKind.Heavy, 4, Electrification.Overhead, rules), TunnelShape.Box, TunnelLayout.SingleBore, rules, before: true);
            Assert.That(four.InnerWidth, Is.EqualTo(two.InnerWidth), "as it was dug then, whatever is right now");
            Assert.That(four.PerBore, Is.EqualTo(2));
        }
    }
}
