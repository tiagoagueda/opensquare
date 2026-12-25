using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Zoning;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The rules behind drawing a freight yard (#1363) that need no city: how many tracks a role has, whose they are and
    /// which reach a line; how a place is cut with its track; stores, gates and the price of joining the line.
    /// </summary>
    public class FreightDrawingTests
    {
        [TearDown]
        public void TearDown() => FreightFixtures.ResetRules();

        static YardArc Arc(long id, long start, long end, FreightTrackRole role = FreightTrackRole.Bowl, bool freight = true) =>
            new YardArc { Segment = id, Start = start, End = end, Role = role, Freight = freight };

        // ---- tracks -------------------------------------------------------------------------

        [Test]
        public void CuttingATrackNeverMakesTwoOfIt()
        {
            Assert.That(new YardTracks(new[] { Arc(1, 1, 2) }).Tracks(FreightTrackRole.Bowl), Is.EqualTo(1));
            Assert.That(new YardTracks(new[] { Arc(2, 1, 3), Arc(3, 3, 2) }).Tracks(FreightTrackRole.Bowl), Is.EqualTo(1));
            Assert.That(new YardTracks(new[] { Arc(2, 1, 3), Arc(3, 4, 3), Arc(4, 4, 2) }).Tracks(FreightTrackRole.Bowl), Is.EqualTo(1), "whatever way its pieces run");
            Assert.That(new YardTracks(new[] { Arc(1, 1, 2), Arc(2, 2, 1) }).Tracks(FreightTrackRole.Bowl), Is.EqualTo(1), "a loop");
        }

        [Test]
        public void TracksBesideOrBranchingOffOneAnotherCountEach()
        {
            Assert.That(new YardTracks(new[] { Arc(1, 1, 2), Arc(2, 3, 4), Arc(3, 5, 6) }).Tracks(FreightTrackRole.Bowl), Is.EqualTo(3));
            YardArc[] fan = { Arc(1, 1, 2), Arc(2, 2, 3), Arc(3, 2, 4) };
            Assert.That(new YardTracks(fan).Tracks(FreightTrackRole.Bowl), Is.EqualTo(2), "one runs on, one branches off");
            Assert.That(new YardTracks(new[] { Arc(1, 1, 2), Arc(4, 2, 5), Arc(5, 5, 3), Arc(3, 2, 4) }).Tracks(FreightTrackRole.Bowl), Is.EqualTo(2));
            fan[0].Role = FreightTrackRole.Hump;
            Assert.That(new YardTracks(fan).Tracks(FreightTrackRole.Hump), Is.EqualTo(1));
        }

        [Test]
        public void OnlyNewSortingTracksAreCharged()
        {
            FreightPartCosts costs = FreightPartCosts.Current;
            var none = new YardTracks(new[] { Arc(1, 1, 2, FreightTrackRole.None), Arc(2, 2, 3, FreightTrackRole.None), Arc(3, 4, 5, FreightTrackRole.None) });
            var one = new YardTracks(new[] { Arc(1, 1, 2), Arc(2, 2, 3), Arc(3, 4, 5, FreightTrackRole.None) });
            var two = new YardTracks(new[] { Arc(1, 1, 2), Arc(2, 2, 3), Arc(3, 4, 5) });
            long each = FreightPartCosts.Marked(costs.RoleCents(FreightTrackRole.Bowl), false);
            Assert.That(each, Is.GreaterThan(0));
            Assert.That(FreightPartChecks.RoleChangeCents(none, one, costs), Is.EqualTo(each), "two pieces, one track");
            Assert.That(FreightPartChecks.RoleChangeCents(one, two, costs), Is.EqualTo(each));
            Assert.That(FreightPartChecks.RoleChangeCents(two, none, costs), Is.Zero, "nothing back");
            Assert.That(FreightPartChecks.RoleChangeCents(none, new YardTracks(new[] { Arc(1, 1, 2, FreightTrackRole.Loading) }), costs), Is.Zero);
        }

        [Test]
        public void EachTerminalHasTheTracksJoinedToItsPlacesNearestFirst()
        {
            const FreightTrackRole L = FreightTrackRole.Loading, H = FreightTrackRole.Holding;
            // 1 - 2 - 3 - 4 - 5 in a row; 6 is ordinary track past them; 7 a yard of nobody's.
            YardArc[] arcs = { Arc(1, 1, 2, L), Arc(2, 2, 3, H), Arc(3, 3, 4, H), Arc(4, 4, 5, H), Arc(5, 5, 6, L), Arc(6, 6, 7, FreightTrackRole.None), Arc(7, 7, 8, H) };
            Dictionary<int, List<long>> of = new YardTracks(arcs.Reverse()).TracksOf(new[] { (5L, 2), (1L, 9) });
            Assert.That(of[2], Is.EqualTo(new long[] { 3, 4, 5 }), "the middle one goes to the lower number");
            Assert.That(of[9], Is.EqualTo(new long[] { 1, 2 }));

            of = new YardTracks(arcs).TracksOf(new[] { (1L, 1), (1L, 2) });
            Assert.That(of[1], Is.EqualTo(new long[] { 1, 2, 3, 4, 5 }));
            Assert.That(of[2], Is.EqualTo(new long[] { 1 }), "a track with places of two terminals is both's");
        }

        [Test]
        public void AFirmsSidingTakesNoTracksOfAPublicYard()
        {
            const FreightTrackRole L = FreightTrackRole.Loading, A = FreightTrackRole.Arrival, S = FreightTrackRole.Siding;
            var siding = new HashSet<int> { 1 };
            YardArc[] arcs = { Arc(1, 1, 2, L), Arc(2, 2, 3, A), Arc(3, 3, 4) };
            Dictionary<int, List<long>> of = new YardTracks(arcs).TracksOf(new[] { (1L, 1), (1L, 2) }, siding);
            Assert.That(of[1], Is.EqualTo(new long[] { 1 }), "though its number is the lower");
            Assert.That(of[2], Is.EqualTo(new long[] { 1, 2, 3 }));

            // The pad, then the firm's track, then the yard beyond it.
            arcs = new[] { Arc(1, 1, 2, L), Arc(2, 2, 3, L), Arc(3, 3, 4, A), Arc(4, 4, 5) };
            of = new YardTracks(arcs).TracksOf(new[] { (1L, 2), (2L, 1) }, siding);
            Assert.That(of[1], Is.EqualTo(new long[] { 2 }));
            Assert.That(of[2], Is.EqualTo(new long[] { 1, 3, 4 }), "the way there is the firm's, the yard is not");

            arcs = new[] { Arc(1, 1, 2, L), Arc(2, 2, 3, S), Arc(3, 3, 4), Arc(4, 1, 5, L) };
            of = new YardTracks(arcs).TracksOf(new[] { (1L, 1) }, siding);
            Assert.That(of[1], Is.EqualTo(new long[] { 1, 2, 4 }), "with no public terminal there, still no sorting tracks");
        }

        [Test]
        public void ATrackIsConnectedWhenFreightTrainsReachItFromTheEdge()
        {
            YardArc[] arcs = { Arc(1, 1, 2, FreightTrackRole.None), Arc(2, 2, 3, FreightTrackRole.Loading), Arc(3, 2, 4, FreightTrackRole.None, freight: false), Arc(4, 4, 5, FreightTrackRole.Loading) };
            HashSet<long> reached = new YardTracks(arcs).Reached(new long[] { 1 });
            Assert.That(reached.OrderBy(i => i), Is.EqualTo(new long[] { 1, 2 }), "no freight train runs over a metro line");
            Assert.That(new YardTracks(arcs).Reached(new long[] { 99 }), Is.Empty);
        }

        [Test]
        public void ANewYardLiesInOnePlaneAboveTheGround()
        {
            Assert.That(YardTracks.Level(new[] { (10f, 12f, 200f), (11f, 9f, 250f) }, 0f), Is.EqualTo((12f, 12f)), "level: at the highest ground");
            (float start, float end) = YardTracks.Level(new[] { (10f, 12f, 200f), (11f, 9f, 250f) }, 0.004f);
            Assert.That(start, Is.EqualTo(11.2f).Within(1e-4f));
            Assert.That(end, Is.EqualTo(12f));
        }

        [Test]
        public void AYardThatRunsOnPaysNoMachinesTwice()
        {
            FreightPartCosts costs = FreightPartCosts.Current;
            YardPlan Bowl()
            {
                var request = new YardRequest
                {
                    First = Bezier3.Line(new float3(0f, 0f, 0f), new float3(500f, 0f, 0f)), Kind = RailKind.Heavy, Spacing = 5f, Side = 1, Roles = new[] { FreightTrackRole.Bowl },
                };
                return YardPlanner.Plan(request, null, null);
            }

            var there = new YardTracks(new[] { Arc(1, 1, 2) });
            YardPlan apart = Bowl(), on = Bowl();
            long whole = apart.CostCents, upkeep = apart.UpkeepCentsPerYear;
            Assert.That(costs.RoleCents(FreightTrackRole.Bowl), Is.GreaterThan(0));
            FreightPartChecks.PriceRoles(apart, there, new[] { Arc(-1, -1, -2) }, null);
            Assert.That(apart.CostCents, Is.EqualTo(whole).Within(1), "a track of its own, as the planner has it");
            Assert.That(apart.UpkeepCentsPerYear, Is.EqualTo(upkeep));
            FreightPartChecks.PriceRoles(on, there, new[] { Arc(-1, 2, -2) }, null);
            Assert.That(whole - on.CostCents, Is.EqualTo(FreightPartCosts.Marked(costs.RoleCents(FreightTrackRole.Bowl), false)).Within(1), "one track with the one it runs on from");
            Assert.That(on.UpkeepCentsPerYear, Is.EqualTo(upkeep - costs.RoleUpkeepCents(FreightTrackRole.Bowl)));
        }

        // ---- places --------------------------------------------------------------------------

        [Test]
        public void ACutPlaceKeepsItsLengthItsPriceAndItsPositions()
        {
            List<PlaceSpan> spans = FreightSpans.Split(20f, 120f, 50f, 200f, 50f, 150f);
            Assert.That(spans, Has.Count.EqualTo(2));
            Assert.That((spans[0].OnLeft, spans[0].From, spans[0].To), Is.EqualTo((true, 20f, 50f)));
            Assert.That((spans[1].OnLeft, spans[1].From, spans[1].To), Is.EqualTo((false, 0f, 70f)));
            Assert.That(spans.Sum(s => s.To - s.From), Is.EqualTo(100f).Within(0.02f));
            (long left, long right) = FreightSpans.Share(1_001, spans[0].Share);
            Assert.That((left, right), Is.EqualTo((300L, 701L)));
            Assert.That(FreightSpans.SharePositions(4, 0.01), Is.EqualTo((1, 3)));
            Assert.That(FreightSpans.SharePositions(0, 0.5), Is.EqualTo((0, 0)), "from its length");
            Assert.That(FreightSpans.SharePositions(1, 0.7), Is.EqualTo((1, 0)), "one crane stays one");
            Assert.That(FreightSpans.SharePositions(1, 0.5), Is.EqualTo((1, 0)));
            Assert.That(FreightSpans.SharePositions(1, 0.3), Is.EqualTo((0, 1)));
        }

        [TestCase(50f, false)]
        [TestCase(20f, false)]
        [TestCase(120f, true)]
        [TestCase(150f, true)]
        [TestCase(119.8f, true)]
        public void APlaceBesideTheCutStaysWhole(float at, bool onLeft)
        {
            List<PlaceSpan> spans = FreightSpans.Split(at == 50f ? 60f : 20f, 120f, at, 200f, at, 200f - at);
            Assert.That(spans, Has.Count.EqualTo(1));
            Assert.That(spans[0].OnLeft, Is.EqualTo(onLeft));
            Assert.That(spans[0].Share, Is.EqualTo(1.0));
        }

        [Test]
        public void PlacesShareATrackOnlyOnOppositeSides()
        {
            Assert.That(FreightSpans.Clash(1, 0f, 50f, -1, 0f, 50f), Is.False);
            Assert.That(FreightSpans.Clash(1, 0f, 50f, 1, 40f, 90f), Is.True);
            Assert.That(FreightSpans.Clash(1, 0f, 50f, 1, 50f, 90f), Is.False, "end to end");
            Assert.That(FreightSpans.Clash(0, 0f, 50f, -1, 40f, 90f), Is.True, "a trailer transfer takes both sides");
            Assert.That(FreightSpans.Join(FreightTrackRole.Loading, FreightTrackRole.Loading), Is.EqualTo(FreightTrackRole.Loading));
            Assert.That(FreightSpans.Join(FreightTrackRole.Loading, FreightTrackRole.Holding), Is.EqualTo(FreightTrackRole.None));
        }

        // ---- stores, gates, the connection --------------------------------------------------------

        static StorageRequest Store(FreightStorageKind kind, float width = 30f, float depth = 20f, int step = 0, PlaceFlags flags = PlaceFlags.None, TankProduct product = TankProduct.None) =>
            new StorageRequest { Kind = kind, Step = step, Flags = flags, Product = product, Ground = new Rect2(float2.zero, new float2(0f, 1f), new float2(width, depth) / 2f) };

        static FreightPartPlan Check(in StorageRequest r, float grade = 0f) => FreightPartChecks.Storage(r, grade, null, null, null);

        [Test]
        public void ADrawnStoreCostsItsArea()
        {
            FreightPartPlan plan = Check(Store(FreightStorageKind.Shed, flags: PlaceFlags.Reefer));
            Assert.That(plan.Allowed && !plan.Warns, Is.True, plan.Reason);
            Assert.That(plan.ValueCents, Is.EqualTo(FreightPartCosts.Current.StorageCents(FreightStorageKind.Shed, 600f, 0, TankProduct.None)));
            Assert.That(plan.CostCents, Is.EqualTo(FreightPartCosts.Marked(plan.ValueCents, false)));
            Assert.That(plan.UpkeepCentsPerYear, Is.GreaterThan(0));
            Assert.That(Check(Store(FreightStorageKind.Shed), 0.03f).Warns, Is.True);
            Assert.That(Check(Store(FreightStorageKind.Shed), 0.2f).Allowed, Is.False);
            Assert.That(Check(Store(FreightStorageKind.Shed, depth: 2f)).Allowed, Is.False);
        }

        [Test]
        public void ASiloComesInItsSizes()
        {
            FreightPartPlan small = Check(Store(FreightStorageKind.Silo, step: 1_000)), big = Check(Store(FreightStorageKind.Silo, width: 1f, depth: 1f, step: 5_000));
            Assert.That(small.Allowed && big.Allowed, Is.True, small.Reason + big.Reason);
            Assert.That(small.Ground.HalfSize.x * 2f, Is.EqualTo(9f), "its own size, not the drawn one");
            Assert.That(big.Ground.HalfSize.x, Is.GreaterThan(small.Ground.HalfSize.x));
            Assert.That(big.ValueCents, Is.EqualTo(5 * small.ValueCents));
            Assert.That(Check(Store(FreightStorageKind.Silo, step: 1_234)).Allowed, Is.False);
            Assert.That(FreightPartChecks.StepSide(FreightStorageKind.Tank, 1_000), Is.EqualTo(14f), "as the ready-made yard has it");
        }

        [Test]
        public void OnlyWhatThisVersionHasIsBuilt()
        {
            Assert.That(Check(Store(FreightStorageKind.Tank, step: 1_000, product: TankProduct.Oil)).Allowed, Is.True);
            Assert.That(Check(Store(FreightStorageKind.Shed, flags: PlaceFlags.DangerousGoods)).Allowed, Is.True);
            Assert.That(Check(Store(FreightStorageKind.CarPark, flags: PlaceFlags.Reefer)).Allowed, Is.False);
            Assert.That(Check(Store(FreightStorageKind.Shed, product: TankProduct.Oil)).Allowed, Is.False);
            Assert.That(Check(Store(FreightStorageKind.Shed, width: float.NaN)).Allowed, Is.False);
            Assert.That(Check(Store(FreightStorageKind.Tank, step: 1_000)).Allowed, Is.False, "a tank is for something");
            FreightPlaceRules none = FreightPlaceRules.Default();
            none.Of(FreightStorageKind.Tank).Enabled = false;
            FreightPlaceRules.Set(none);
            Assert.That(Check(Store(FreightStorageKind.Tank, step: 1_000, product: TankProduct.Oil)).Allowed, Is.False, "a ruleset may do without");
        }

        [Test]
        public void AGateFacesARoadAndCostsItsLanes()
        {
            FreightPartPlan Gate(int lanes, bool road = true) => FreightPartChecks.Gate(float2.zero, new float2(0f, 1f), lanes, road, 0f, null, null);
            Assert.That(Gate(2).Allowed, Is.True);
            Assert.That(Gate(2).ValueCents, Is.EqualTo(2 * Gate(1).ValueCents));
            Assert.That(Gate(2, road: false).Allowed, Is.False);
            Assert.That(Gate(0).Allowed, Is.False);
            Assert.That(Gate(33).Allowed, Is.False);
        }

        [Test]
        public void ADearerConnectionCostsTheDifference()
        {
            long frame = FreightPartChecks.ConnectionCents(YardConnection.GroundFrame), signals = FreightPartChecks.ConnectionCents(YardConnection.Signalled);
            Assert.That(frame, Is.GreaterThan(0));
            Assert.That(signals, Is.GreaterThan(frame));
            Assert.That(FreightPartChecks.ConnectionChangeCents(YardConnection.GroundFrame, YardConnection.Signalled), Is.EqualTo(signals - frame));
            Assert.That(FreightPartChecks.ConnectionChangeCents(YardConnection.Signalled, YardConnection.GroundFrame), Is.Zero);
            Assert.That(FreightPartChecks.DefaultConnection(1), Is.EqualTo(YardConnection.GroundFrame));
            Assert.That(FreightPartChecks.DefaultConnection(2), Is.EqualTo(YardConnection.Signalled));
        }

        [Test]
        public void ARoleIsJudgedByItsOwnLimits()
        {
            Bezier3 slope = Bezier3.Line(float3.zero, new float3(400f, 16f, 0f));
            Assert.That(FreightPartChecks.Role(slope, FreightTrackRole.Loading, RailKind.Heavy, null).IsRefused, Is.True, "4 % is no loading track");
            Assert.That(FreightPartChecks.Role(slope, FreightTrackRole.Hump, RailKind.Heavy, null).IsRefused, Is.False, "but a hump's fall");
            Assert.That(FreightPartChecks.Role(slope, FreightTrackRole.None, RailKind.Heavy, null).IsOk, Is.True);
        }
    }
}
