using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Zoning;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>The yard brush (#1363): parallel tracks with roles, judged and priced before they are laid.</summary>
    public class YardPlannerTests
    {
        [SetUp, TearDown]
        public void Reset()
        {
            FreightFixtures.ResetRules();
            RailRules.Current = null;
            PlatformRules.Current = null;
        }

        static YardRequest Request(int tracks, float spacing = 4.5f, float rise = 0f) => new YardRequest
        {
            First = Bezier3.Line(new float3(0f, 0f, 0f), new float3(400f, rise, 0f)), Kind = RailKind.Heavy, Spacing = spacing, Roles = YardPlanner.DefaultRoles(tracks), Side = 1,
        };

        static YardPlan Plan(in YardRequest r) => YardPlanner.Plan(r, null, null);

        [Test]
        public void DefaultRolesPutArrivalsAndDeparturesAtTheSides()
        {
            Assert.That(YardPlanner.DefaultRoles(3), Is.All.EqualTo(FreightTrackRole.Loading));
            FreightTrackRole[] five = YardPlanner.DefaultRoles(5);
            Assert.That(five[0], Is.EqualTo(FreightTrackRole.Arrival));
            Assert.That(five[4], Is.EqualTo(FreightTrackRole.Departure));
            Assert.That(five.Skip(1).Take(3), Is.All.EqualTo(FreightTrackRole.Loading));
            Assert.That(YardPlanner.DefaultRoles(99).Length, Is.EqualTo(YardPlanner.MaxTracks));
            Assert.That(YardPlanner.DefaultRoles(0).Length, Is.EqualTo(1));
        }

        [Test]
        public void TracksLieBesideTheFirstWithRoomToWalkAtTheSides()
        {
            YardPlan plan = Plan(Request(4));
            Assert.That(plan.Allowed, Is.True, plan.Reason);
            Assert.That(plan.Worst.IsOk, Is.True, plan.Reason);
            Assert.That(plan.Tracks.Count, Is.EqualTo(4));
            float[] across = plan.Tracks.Select(t => math.abs(t.Curve.Position(0.5f).z)).ToArray();
            Assert.That(across[1], Is.EqualTo(6.1f).Within(0.01f), "beside the arrival track");
            Assert.That(across[2], Is.EqualTo(10.6f).Within(0.01f));
            Assert.That(across[3], Is.EqualTo(16.7f).Within(0.01f), "beside the departure track");

            YardRequest left = Request(2);
            left.Side = -1;
            Assert.That(math.sign(Plan(left).Tracks[1].Curve.Position(0.5f).z), Is.EqualTo(-math.sign(Plan(Request(2)).Tracks[1].Curve.Position(0.5f).z)));
        }

        [Test]
        public void SpacingAndGradeAreJudged()
        {
            Assert.That(Plan(Request(2, 4.2f)).Reason, Is.EqualTo(FreightTrackRules.CloserThanPreferred));
            YardPlan close = Plan(Request(4, 3.5f));
            Assert.That(close.Allowed, Is.False);
            Assert.That(close.Reason, Is.EqualTo(FreightTrackRules.TooClose));
            Assert.That(Plan(Request(2, 4.5f, rise: 0.4f)).Reason, Is.EqualTo(FreightTrackRules.SteeperThanPreferred), "one in a thousand");
            Assert.That(Plan(Request(2, 4.5f, rise: 4f)).Reason, Is.EqualTo(FreightTrackRules.TooSteep), "one in a hundred");

            YardRequest hump = Request(1, rise: -20f);
            hump.Roles = new[] { FreightTrackRole.Hump };
            Assert.That(Plan(hump).Allowed, Is.True, "a hump falls 5 %");
            hump.First = Bezier3.Line(new float3(0f, 0f, 0f), new float3(400f, -30f, 0f));
            Assert.That(Plan(hump).Reason, Is.EqualTo(FreightTrackRules.HumpTooSteep));
        }

        [Test]
        public void TightCurvesAreRefusedAndTheInsideOfThemFirst()
        {
            // A quarter circle of 110 m: allowed by itself, too tight for a parallel 12 m inside it.
            const float r = 110f, k = r * 0.5523f;
            YardRequest q = Request(3, 6f);
            q.First = new Bezier3(new float3(0, 0, 0), new float3(0, 0, k), new float3(r - k, 0, r), new float3(r, 0, r));
            YardPlan one = Plan(q), other;
            q.Side = -1;
            other = Plan(q);
            Assert.That(new[] { one.Allowed, other.Allowed }, Is.EquivalentTo(new[] { true, false }));
            YardPlan refused = one.Allowed ? other : one;
            Assert.That(refused.Reason, Is.EqualTo(FreightTrackRules.TooTight));
            Assert.That(refused.Tracks[0].Worst.IsRefused, Is.False);
            Assert.That(refused.Tracks[2].Radius.IsRefused, Is.True);
            Assert.That((one.Allowed ? one : other).Worst.IsWarning, Is.True);
        }

        [Test]
        public void RequestsThatMakeNoYardAreRefused()
        {
            YardRequest r = Request(2);
            r.Roles = null;
            Assert.That(Plan(r).Allowed, Is.False);
            r.Roles = new FreightTrackRole[13];
            Assert.That(Plan(r).Allowed, Is.False);
            r = Request(2, float.NaN);
            Assert.That(Plan(r).Allowed, Is.False);
            r = Request(2);
            r.First = Bezier3.Line(new float3(0, 0, 0), new float3(5, 0, 0));
            YardPlan tiny = Plan(r);
            Assert.That(tiny.Allowed, Is.False);
            Assert.That(tiny.Tracks, Is.Empty);
            Assert.That(tiny.CostCents, Is.Zero);
        }

        [Test]
        public void ThePriceIsTheTracksWithTheMarkup()
        {
            YardPlan plan = Plan(Request(3));
            Assert.That(plan.CostCents, Is.EqualTo(FreightPartCosts.Marked(FreightPartCosts.Current.YardTrackCents(1_200f), false)).Within(100));
            YardRequest live = Request(3);
            live.LiveLine = true;
            Assert.That(Plan(live).CostCents, Is.GreaterThan(plan.CostCents));
        }

        [Test]
        public void AHumpAndItsBowlCostTheirMachinesToo()
        {
            FreightPartCosts costs = FreightPartCosts.Current;
            YardRequest plain = Request(10), hump = Request(10);
            plain.Roles = Enumerable.Repeat(FreightTrackRole.Loading, 10).ToArray();
            hump.Roles = Enumerable.Repeat(FreightTrackRole.Bowl, 10).ToArray();
            hump.Roles[0] = FreightTrackRole.Arrival;
            hump.Roles[1] = FreightTrackRole.Hump;
            YardPlan a = Plan(plain), b = Plan(hump);
            Assert.That(b.Allowed, Is.True, b.Reason);
            long machines = costs.Part(FreightPartKeys.HumpCrest).PriceCents(PartMeasure.One) + 8 * costs.Part(FreightPartKeys.BowlTrack).PriceCents(PartMeasure.One);
            Assert.That(machines, Is.GreaterThan(0));
            Assert.That(b.CostCents - a.CostCents, Is.EqualTo(FreightPartCosts.Marked(machines, false)).Within(100));
            Assert.That(b.UpkeepCentsPerYear - a.UpkeepCentsPerYear, Is.EqualTo(costs.RoleUpkeepCents(FreightTrackRole.Hump) + 8 * costs.RoleUpkeepCents(FreightTrackRole.Bowl)).Within(100));
            Assert.That(a.UpkeepCentsPerYear, Is.GreaterThan(0));
            Assert.That(costs.RoleCents(FreightTrackRole.Arrival), Is.Zero);
        }
    }

    /// <summary>Whether a loading place may stand where it is drawn (#1363).</summary>
    public class LoadingPlaceChecksTests
    {
        FreightPlaceRules m_Rules;

        [SetUp]
        public void SetUp()
        {
            FreightFixtures.ResetRules();
            RailRules.Current = null;
            PlatformRules.Current = null;
            FreightPlaceRules.Set(m_Rules = FreightFixtures.AllKinds());
        }

        [TearDown]
        public void TearDown() => FreightFixtures.ResetRules();

        static CrossSection Section(RailKind kind = RailKind.Heavy, Electrification wires = Electrification.None) =>
            RailSections.FromRail(RailPresets.Compose(kind, 1, wires, RailRules.Current, 1435));

        static PlatformTrack Straight(float rise = 0f, RailKind kind = RailKind.Heavy, Electrification wires = Electrification.None) =>
            PlatformTrack.Of(Bezier3.Line(new float3(0f, 0f, 0f), new float3(400f, rise, 0f)), Section(kind, wires));

        static LoadingPlaceRequest Pad(float from = 100f, float to = 200f, float width = 20f) =>
            new LoadingPlaceRequest { Kind = LoadingPlaceKind.ContainerPad, From = from, To = to, Side = 1, Width = width };

        LoadingPlacePlan OnTrack(in LoadingPlaceRequest r, PlatformTrack track, FreightTrackRole role = FreightTrackRole.Loading, bool firm = false, params HazardSite[] sites) =>
            LoadingPlaceChecks.OnTrack(r, track, role, firm, sites, m_Rules, null, null);

        [Test]
        public void AGoodPlaceIsBuiltAndPriced()
        {
            LoadingPlacePlan plan = OnTrack(Pad(100f, 300f), Straight());
            Assert.That(plan.Allowed && !plan.Warns, Is.True, plan.Reason);
            Assert.That(plan.Positions, Is.EqualTo(2));
            Assert.That(plan.CostCents, Is.EqualTo(FreightPartCosts.Marked(FreightPartCosts.Current.PlaceCents(LoadingPlaceKind.ContainerPad, 200f, 20f, 2), false)));
            Assert.That(plan.UpkeepCentsPerYear, Is.GreaterThan(0));
            Assert.That(plan.Stretches.Count, Is.EqualTo(40));
            Assert.That(plan.Stretches[0].from, Is.EqualTo(100f).Within(1e-3f));
            Assert.That(plan.Stretches[39].to, Is.EqualTo(300f).Within(1e-3f));
        }

        [Test]
        public void SizesAreJudged()
        {
            Assert.That(OnTrack(Pad(width: 16f), Straight()).Reason, Is.EqualTo(FreightPlaceRules.NarrowerThanPreferred));
            Assert.That(OnTrack(Pad(width: 14f), Straight()).Reason, Is.EqualTo(FreightPlaceRules.TooNarrow));
            Assert.That(OnTrack(Pad(width: 61f), Straight()).Reason, Is.EqualTo(FreightPlaceRules.TooWide));
            Assert.That(OnTrack(Pad(100f, 199f), Straight()).Reason, Is.EqualTo(FreightPlaceRules.TooShort));
            Assert.That(OnTrack(Pad(350f, 450f), Straight()).Allowed, Is.False, "past the end");
            Assert.That(OnTrack(Pad(200f, 100f), Straight()).Allowed, Is.False);
            Assert.That(OnTrack(Pad(float.NaN), Straight()).Allowed, Is.False);
        }

        [Test]
        public void TracksOfOtherUsesAndKindsAreRefused()
        {
            Assert.That(OnTrack(Pad(), Straight(), FreightTrackRole.None).Allowed, Is.True, "a track without a role takes one");
            Assert.That(OnTrack(Pad(), Straight(), FreightTrackRole.Arrival).Allowed, Is.False);
            Assert.That(OnTrack(Pad(), Straight(), FreightTrackRole.Siding).Allowed, Is.False, "a firm's own track");
            Assert.That(OnTrack(Pad(), Straight(), FreightTrackRole.Siding, firm: true).Allowed, Is.True);
            Assert.That(OnTrack(Pad(), Straight(kind: RailKind.Commuter)).Allowed, Is.True);
            Assert.That(OnTrack(Pad(), Straight(kind: RailKind.Metro)).Allowed, Is.False);

            LoadingPlaceRequest trailers = Pad();
            trailers.Kind = LoadingPlaceKind.TrailerTransfer;
            Assert.That(OnTrack(trailers, Straight()).Allowed, Is.False, "it takes both sides");
            trailers.Side = 0;
            Assert.That(OnTrack(trailers, Straight()).Allowed, Is.True);
            Assert.That(OnTrack(trailers, Straight(), firm: true).Allowed, Is.False, "lorries bring trailers to terminals only");
        }

        [Test]
        public void SwitchedOffKindsAndWrongFlagsAreRefused()
        {
            m_Rules.Of(LoadingPlaceKind.ContainerPad).Enabled = false;
            Assert.That(OnTrack(Pad(), Straight()).Allowed, Is.False);
            LoadingPlaceRequest pit = Pad();
            pit.Kind = LoadingPlaceKind.BulkPit;
            Assert.That(OnTrack(pit, Straight()).Allowed, Is.True);
            pit.Flags = PlaceFlags.Reefer;
            Assert.That(OnTrack(pit, Straight()).Allowed, Is.False);
            LoadingPlaceRequest rack = Pad(width: 10f);
            rack.Kind = LoadingPlaceKind.TankRack;
            Assert.That(OnTrack(rack, Straight()).Allowed, Is.False, "for what?");
            rack.Product = TankProduct.Oil;
            Assert.That(OnTrack(rack, Straight()).Allowed, Is.True);
            rack.Kind = LoadingPlaceKind.GoodsDockRoad;
            Assert.That(OnTrack(rack, Straight()).Allowed, Is.False, "that is not beside a track");
        }

        [Test]
        public void SlopesAndCurvesAreJudgedWhereTheyAre()
        {
            Assert.That(OnTrack(Pad(), Straight(rise: 0.4f)).Reason, Is.EqualTo(FreightTrackRules.SteeperThanPreferred));
            Assert.That(OnTrack(Pad(), Straight(rise: 4f)).Reason, Is.EqualTo(FreightTrackRules.TooSteep));

            // Bends of about 1 000 m do for a pad, not for trailers.
            var curve = new Bezier3(new float3(0, 0, 0), new float3(133f, 0, 0), new float3(266f, 0, 18f), new float3(396f, 0, 78f));
            PlatformTrack bent = PlatformTrack.Of(curve, Section());
            Assert.That(OnTrack(Pad(), bent).Allowed, Is.True);
            LoadingPlaceRequest trailers = Pad();
            trailers.Kind = LoadingPlaceKind.TrailerTransfer;
            trailers.Side = 0;
            Assert.That(OnTrack(trailers, bent).Reason, Is.EqualTo(FreightPlaceRules.NeedsStraight));
        }

        [Test]
        public void ARampStandsAtTheEndOfItsTrack()
        {
            LoadingPlaceRequest ramp = Pad(370f, 400f, 10f);
            ramp.Kind = LoadingPlaceKind.RollingRoadRamp;
            PlatformTrack track = Straight();
            Assert.That(OnTrack(ramp, track).Allowed, Is.False, "the track goes on there");
            track.EndDeadEnd = true;
            Assert.That(OnTrack(ramp, track).Allowed, Is.True, OnTrack(ramp, track).Reason);
            ramp.From = 300f;
            ramp.To = 340f;
            Assert.That(OnTrack(ramp, track).Allowed, Is.False);
        }

        [Test]
        public void WiresOverACraneWarn()
        {
            Assert.That(OnTrack(Pad(), Straight(wires: Electrification.Overhead)).Warns, Is.True);
            LoadingPlaceRequest dock = Pad();
            dock.Kind = LoadingPlaceKind.GoodsDockRail;
            Assert.That(OnTrack(dock, Straight(wires: Electrification.Overhead)).Warns, Is.False);
        }

        [Test]
        public void EveryWarningIsKeptNotOnlyTheFirst()
        {
            LoadingPlacePlan plan = OnTrack(Pad(), Straight(wires: Electrification.Overhead));
            plan.Warn(LoadingPlaceChecks.OnRunningLine);
            plan.Warn(LoadingPlaceChecks.OnRunningLine);
            Assert.That(plan.Warnings, Is.EqualTo(new[] { LoadingPlaceChecks.UnderWires, LoadingPlaceChecks.OnRunningLine }));
            Assert.That(plan.Reason, Is.EqualTo(LoadingPlaceChecks.UnderWires));
            Assert.That(plan.Refuse(LoadingPlaceChecks.NotHere).Reason, Is.EqualTo(LoadingPlaceChecks.NotHere), "a refusal comes before them all");
            Assert.That(OnTrack(Pad(), Straight()).Warnings, Is.Empty);
        }

        [Test]
        public void OnlyTheStretchNearDangerIsRed()
        {
            // The pad covers z from the track's edge out on its right; the site stands beyond its far end.
            Rect2 far = LoadingPlaceChecks.StretchOf(Straight(), 0.49f, 0.5f, 1, 20f);
            var site = new HazardSite { Kind = HazardSiteKind.Tank, Footprint = new Rect2(far.Centre + new float2(8f, 0f), new float2(0f, 1f), new float2(2f, 2f)), Classes = UnClassSet.Of(UnClass.C3) };
            LoadingPlacePlan plan = OnTrack(Pad(), Straight(), FreightTrackRole.Loading, false, site);
            Assert.That(plan.Reason, Is.EqualTo(FreightPlaceRules.TooNearDanger));
            Assert.That(plan.Stretches[0].judgement.IsOk, Is.True);
            Assert.That(plan.Stretches[plan.Stretches.Count - 1].judgement.IsRefused, Is.True);
        }

        [Test]
        public void APlaceDrawnAgainIsNotInItsOwnWay()
        {
            var rack = new LoadingPlaceRequest
            {
                Id = 9, Kind = LoadingPlaceKind.TankRack, Product = TankProduct.Oil, From = 100f, To = 137f, Side = 1, Width = 10f, Terminal = 1, Classes = UnClassSet.Of(UnClass.C3),
            };
            PlatformTrack track = Straight();
            var site = new HazardSite
            {
                Kind = HazardSiteKind.Rack, Id = 9, Terminal = 1, Product = TankProduct.Oil, Classes = rack.Classes, Footprint = LoadingPlaceChecks.StretchOf(track, 0.25f, 0.34f, 1, 10f),
            };
            LoadingPlacePlan plan = OnTrack(rack, track, FreightTrackRole.Loading, false, site);
            Assert.That(plan.Allowed && !plan.Warns, Is.True, plan.Reason);
            site.Id = 10;
            Assert.That(OnTrack(rack, track, FreightTrackRole.Loading, false, site).Reason, Is.EqualTo(FreightPlaceRules.TooNearDanger), "another rack is");
        }

        [Test]
        public void TheDangerousGoodsFlagIsForWhatCanHoldThem()
        {
            LoadingPlaceRequest pad = Pad();
            pad.Flags = PlaceFlags.DangerousGoods;
            Assert.That(OnTrack(pad, Straight()).Allowed, Is.True, "every flag is on in these tests");
            Assert.That(m_Rules.Clone().EnabledFlags, Is.EqualTo(m_Rules.EnabledFlags));
            m_Rules = FreightPlaceRules.Default();
            Assert.That(OnTrack(pad, Straight()).Allowed, Is.True, "in this version too");
            m_Rules.EnabledFlags &= ~PlaceFlags.DangerousGoods;
            Assert.That(OnTrack(pad, Straight()).Allowed, Is.False, "a ruleset may do without");
            pad.Flags = PlaceFlags.Reefer;
            Assert.That(OnTrack(pad, Straight()).Allowed, Is.True);
            foreach (FreightStorageKind kind in FreightPlaceRules.Stores) Assert.That(m_Rules.FlagsOf(kind) & PlaceFlags.DangerousGoods, Is.EqualTo(PlaceFlags.None), kind.ToString());
        }

        [Test]
        public void WhatTheCityFindsIsSaidOfItsStretch()
        {
            LoadingPlacePlan plan = OnTrack(Pad(), Straight());
            Assert.That(plan.Stretches.Count, Is.GreaterThan(3));
            plan.SayOn(1, new Judgement(LimitVerdict.Warn, FreightPlaceRules.NearDanger, 10f, 15f));
            Assert.That(plan.Allowed && plan.Warns, Is.True);
            plan.SayOn(2, new Judgement(LimitVerdict.Refuse, FreightPlaceRules.TooNearDanger, 5f, 7.6f));
            Assert.That(plan.Allowed, Is.False);
            Assert.That(plan.Reason, Is.EqualTo(FreightPlaceRules.TooNearDanger));
            Assert.That(plan.Stretches[0].judgement.IsOk, Is.True, "the others stay as they were");
            Assert.That(plan.Stretches[1].judgement.Verdict, Is.EqualTo(LimitVerdict.Warn));
            Assert.That(plan.Stretches[2].judgement.IsRefused, Is.True);
        }

        [Test]
        public void DocksFaceARoadOnLevelGround()
        {
            var dock = new LoadingPlaceRequest { Kind = LoadingPlaceKind.GoodsDockRoad, Ground = new Rect2(new float2(0, 0), new float2(0, 1), new float2(8f, 22.5f)) };
            LoadingPlacePlan Ground(bool road, float grade) => LoadingPlaceChecks.OnGround(dock, road, grade, null, m_Rules, null);
            Assert.That(Ground(true, 0.01f).Allowed && !Ground(true, 0.01f).Warns, Is.True);
            Assert.That(Ground(true, 0.01f).Positions, Is.EqualTo(4));
            Assert.That(Ground(false, 0f).Allowed, Is.False);
            Assert.That(Ground(true, 0.03f).Warns, Is.True);
            Assert.That(Ground(true, 0.06f).Allowed, Is.False);
            dock.Ground.HalfSize = new float2(8f, 10f);
            Assert.That(Ground(true, 0f).Reason, Is.EqualTo(FreightPlaceRules.TooNarrow));
        }

        [Test]
        public void ParcelsNeedANewPlatformAtGroundLevel()
        {
            var r = new LoadingPlaceRequest { Kind = LoadingPlaceKind.ParcelPlatform, From = 20f, To = 60f, Side = 1 };
            LoadingPlacePlan Platform(RailKind kind = RailKind.Heavy, bool legacy = false, bool ground = true, bool passengers = false, float width = 8f) =>
                LoadingPlaceChecks.OnPlatform(r, 0f, 200f, width, kind, legacy, ground, passengers, m_Rules, null);
            Assert.That(Platform().Allowed && !Platform().Warns, Is.True, Platform().Reason);
            Assert.That(Platform().Positions, Is.EqualTo(4));
            Assert.That(Platform(passengers: true).Warns, Is.True);
            Assert.That(Platform(RailKind.Metro).Allowed, Is.False);
            Assert.That(Platform(legacy: true).Allowed, Is.False);
            Assert.That(Platform(ground: false).Allowed, Is.False);
            Assert.That(Platform(width: 3f).Allowed, Is.False);
            r.To = 201f;
            Assert.That(Platform().Allowed, Is.False);
            r.To = 30f;
            Assert.That(Platform().Reason, Is.EqualTo(FreightPlaceRules.TooShort));
        }
    }
}
