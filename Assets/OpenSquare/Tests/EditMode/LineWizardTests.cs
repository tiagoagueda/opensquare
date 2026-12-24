using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Transit;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>The line wizard's choice of stops along a way (issue #715).</summary>
    public class LineWizardTests
    {
        const float Spacing = 400f;

        /// <summary>A street from west to east along z = 0, driven on the right (the south side), and its way back.</summary>
        static List<float3> East(float metres) => new List<float3> { new float3(0, 0, -2), new float3(metres, 0, -2) };
        static List<float3> West(float metres) => new List<float3> { new float3(metres, 0, 2), new float3(0, 0, 2) };

        static WizardPlace Stop(long key, float x, float z, bool either = false) => new WizardPlace { Key = key, At = new float3(x, 0, z), EitherSide = either };

        /// <summary>A kerb 8 m right of the way with no room for a stop between the given places.</summary>
        static LineWizard.StandsAt Kerb(params (float from, float to)[] blocked) => (float3 p, float2 d, out float3 at, out float3 cursor) =>
        {
            at = cursor = p + new float3(d.y, 0, -d.x) * 8f;
            return !blocked.Any(b => p.x >= b.from && p.x <= b.to);
        };

        static LineProposal Propose(float metres, IReadOnlyList<WizardPlace> places = null, WizardEdits edits = null, LineWizard.StandsAt stands = null, bool reuse = false, bool back = true) =>
            LineWizard.Propose(East(metres), back ? West(metres) : null, places, Spacing, reuse, false, stands ?? Kerb(), edits);

        static float[] Xs(IEnumerable<WizardStop> stops) => stops.Select(s => math.round(s.At.x)).ToArray();

        [Test]
        public void AnEmptyStreetGetsNewStopsAtItsSpacingOnBothSides()
        {
            LineProposal p = Propose(1600f);
            Assert.That(Xs(p.Out), Is.EqualTo(new[] { 0f, 400f, 800f, 1200f, 1600f }));
            Assert.That(p.Out.All(s => s.IsNew && s.At.z < 0f), Is.True, "on the right of the way out");
            Assert.That(Xs(p.Back), Is.EqualTo(new[] { 1600f, 1200f, 800f, 400f, 0f }), "the way back in the order it is driven");
            Assert.That(p.Back.All(s => s.IsNew && s.At.z > 0f), Is.True, "on the right of the way back");
            Assert.That(p.NewStops, Is.EqualTo(10));
            Assert.That(p.Missing, Is.Empty);
        }

        [Test]
        public void StopsThatStandAreUsedFirst()
        {
            LineProposal p = Propose(1600f, new[] { Stop(1, 30, -8), Stop(2, 850, -8), Stop(3, 830, 8), Stop(4, 1590, -8) });
            Assert.That(p.Out.Where(s => !s.IsNew).Select(s => s.Key), Is.EqualTo(new long[] { 1, 2, 4 }));
            Assert.That(p.Out.Count, Is.EqualTo(5), "one new stop in each gap");
            Assert.That(p.Back.Where(s => !s.IsNew).Select(s => s.Key), Is.EqualTo(new long[] { 3 }), "the one across the street serves the way back");
        }

        [Test]
        public void AStopOnTheOtherKerbIsNotUsedUnlessItServesBothWays()
        {
            Assert.That(Propose(800f, new[] { Stop(1, 400, 8) }).Out.Any(s => s.Key == 1), Is.False);
            Assert.That(Propose(800f, new[] { Stop(1, 400, 8, true) }).Out.Any(s => s.Key == 1), Is.True);
            LineProposal left = LineWizard.Propose(East(800f), West(800f), new[] { Stop(1, 400, 8) }, Spacing, false, true, Kerb());
            Assert.That(left.Out.Any(s => s.Key == 1), Is.True, "where traffic keeps left, it is the near kerb");
        }

        [Test]
        public void StopsTooCloseTogetherAreThinnedAndAStopNearbyFillsAGap()
        {
            LineProposal p = Propose(1600f, new[] { Stop(1, 0, -8), Stop(2, 60, -8), Stop(3, 120, -8), Stop(4, 800, -90) }, stands: Kerb());
            Assert.That(p.Out.Any(s => s.Key == 1), Is.True);
            Assert.That(p.Out.Any(s => s.Key == 2 || s.Key == 3), Is.False);
            Assert.That(p.Out.Any(s => s.Key == 4), Is.True, "90 m off the way, where a stop is due");
            Assert.That(Propose(1600f, new[] { Stop(4, 800, -130) }).Out.Any(s => s.Key == 4), Is.False, "too far off");
        }

        [Test]
        public void ANewStopSlidesToWhereItMayStandAndIsLeftOutWhenItCannot()
        {
            Assert.That(Xs(Propose(800f, stands: Kerb((350, 420)), back: false).Out), Is.EqualTo(new[] { 0f, 430f, 800f }));
            Assert.That(Xs(Propose(800f, stands: Kerb((300, 500)), back: false).Out), Is.EqualTo(new[] { 0f, 800f }));
        }

        [Test]
        public void ARailwayUsesItsStationsAndSaysWhereOneIsMissing()
        {
            LineProposal p = Propose(2400f, new[] { Stop(1, 0, 0, true), Stop(2, 400, 0, true), Stop(3, 2400, 0, true) }, reuse: true);
            Assert.That(p.Out.Select(s => s.Key), Is.EqualTo(new long[] { 1, 2, 3 }));
            Assert.That(p.Back, Is.Empty, "the same stations on the way back");
            Assert.That(p.NewStops, Is.Zero);
            Assert.That(p.Missing, Is.EqualTo(new[] { (400f, 2400f) }));
        }

        [Test]
        public void ThePlayersChangesStay()
        {
            var edits = new WizardEdits();
            edits.Out.Add(new WizardStop { At = new float3(550, 0, -8), Cursor = new float3(550, 0, -8) });
            edits.Dropped.Add(new float2(1200, -8));
            LineProposal p = Propose(1600f, null, edits, back: false);
            Assert.That(p.Out.Any(s => s.Pinned && math.abs(s.At.x - 550f) < 1f), Is.True);
            Assert.That(p.Out.Any(s => math.distance(s.At.xz, new float2(1200, -8)) < LineWizard.DropMetres), Is.False);
        }

        [Test]
        public void AStopLeftOutOnTheWayOutGoesOnTheWayBackTooButNotTheOtherWayRound()
        {
            var outwards = new WizardEdits();
            outwards.Dropped.Add(new float2(800, -8));
            LineProposal p = Propose(1600f, null, outwards);
            Assert.That(Xs(p.Out), Is.EqualTo(new[] { 0f, 400f, 1200f, 1600f }));
            Assert.That(Xs(p.Back), Is.EqualTo(new[] { 1600f, 1200f, 400f, 0f }));

            var back = new WizardEdits();
            back.DroppedBack.Add(new float2(800, 8));
            p = Propose(1600f, null, back);
            Assert.That(Xs(p.Out), Is.EqualTo(new[] { 0f, 400f, 800f, 1200f, 1600f }));
            Assert.That(Xs(p.Back), Is.EqualTo(new[] { 1600f, 1200f, 400f, 0f }));
        }

        [Test]
        public void ALongerWayBackGetsStopsOfItsOwn()
        {
            var back = new List<float3> { new float3(800, 0, 2), new float3(800, 0, 800), new float3(0, 0, 800), new float3(0, 0, 2) };
            LineProposal p = LineWizard.Propose(East(800f), back, null, Spacing, false, false, Kerb());
            Assert.That(p.Back.Any(s => s.At.z > 700f), Is.True, "along the other street too");
            Assert.That(p.Back.Select(s => s.Along), Is.Ordered);
        }

        [Test]
        public void VehiclesThatTurnRoundPastTheLastStopStartBackAcrossTheStreet()
        {
            // The way back starts where the way out ends, goes on 100 m to turn round, and comes by on the other side.
            var back = new List<float3> { new float3(800, 0, -2), new float3(900, 0, -2), new float3(900, 0, 2), new float3(0, 0, 2) };
            LineProposal On(LineWizard.StandsAt stands, WizardEdits edits = null, params WizardPlace[] places) =>
                LineWizard.Propose(East(800f), back, places, Spacing, false, false, stands, edits);

            LineProposal p = On(Kerb());
            Assert.That(p.Out.All(s => s.At.z < 0f), Is.True);
            Assert.That(Xs(p.Back), Is.EqualTo(new[] { 800f, 400f, 0f }));
            Assert.That(p.Back.All(s => s.At.z > 0f), Is.True);
            Assert.That(p.NewStops, Is.EqualTo(6));

            // The stops that stand are used again, each on its own side.
            LineProposal again = On(Kerb(), null, Stop(1, 0, -10), Stop(2, 400, -10), Stop(3, 800, -10), Stop(4, 800, 10), Stop(5, 400, 10), Stop(6, 0, 10));
            Assert.That(again.Out.Select(s => s.Key), Is.EqualTo(new long[] { 1, 2, 3 }));
            Assert.That(again.Back.Select(s => s.Key), Is.EqualTo(new long[] { 4, 5, 6 }));

            // One in the middle of the street serves both ways.
            Assert.That(On(Kerb(), null, Stop(3, 800, -4, true)).Back[0].Key, Is.EqualTo(3));

            // No room across the street: the one stop serves both ways, unless the player took it away.
            LineWizard.StandsAt southOnly = (float3 at, float2 d, out float3 stop, out float3 cursor) => Kerb()(at, d, out stop, out cursor) && (d.x > 0f || at.x < 600f);
            p = On(southOnly);
            Assert.That(LineWizard.Same(p.Back[0], p.Out[2]), Is.True);
            Assert.That(p.NewStops, Is.EqualTo(5));
            var edits = new WizardEdits();
            edits.DroppedBack.Add(new float2(800, 10));
            Assert.That(Xs(On(southOnly, edits).Back), Is.EqualTo(new[] { 400f, 0f }));

            // Where they turn round close by, neither a new stop nor one that stands is taken on the kerb of the way out.
            back = new List<float3> { new float3(800, 0, -2), new float3(830, 0, -2), new float3(830, 0, 2), new float3(0, 0, 2) };
            Assert.That(LineWizard.Same(On(southOnly).Back[0], On(southOnly).Out[2]), Is.True);
            p = On(Kerb(), null, Stop(1, 820, -10), Stop(2, 800, -10));
            Assert.That(p.Out[2].IsNew, Is.False);
            Assert.That(p.Back[0].IsNew && p.Back[0].At.z > 0f, Is.True);
        }

        [Test]
        public void TheSameInputGivesTheSameStops()
        {
            WizardPlace[] places = { Stop(3, 830, 8), Stop(1, 30, -8), Stop(2, 850, -8) };
            LineProposal a = Propose(3000f, places), b = Propose(3000f, places.Reverse().ToArray());
            Assert.That(Xs(b.Out), Is.EqualTo(Xs(a.Out)));
            Assert.That(Xs(b.Back), Is.EqualTo(Xs(a.Back)));
        }

        [Test]
        public void SpacingComesFromTheSystemOrTheWalkToItsStops()
        {
            Assert.That(LineWizard.SpacingOf(TransitSystems.Of(TransitMode.Bus)), Is.EqualTo(400f));
            Assert.That(LineWizard.SpacingOf(TransitSystems.Of(TransitMode.Metro)), Is.EqualTo(900f));
            Assert.That(LineWizard.SpacingOf(new TransitSystem { WalkReachMetres = 1000f }), Is.EqualTo(800f));
        }

        [Test]
        public void TheFiguresKeepToTheDepotAndTheFleet()
        {
            TransitVehicleType bus = TransitVehicleCatalog.DefaultFor(TransitMode.Bus);
            WizardFigures f = WizardFigures.Of(bus, 10_000, 1_500, 20, Timetable.UrbanDefault(), 100, 0, 2, 1_000, 200);
            Assert.That(f.RoundKm, Is.EqualTo(10.0));
            Assert.That(f.Vehicles, Is.EqualTo(f.Estimate.Vehicles));
            Assert.That(f.VehiclesCents, Is.EqualTo(bus.PurchaseCents * (f.Vehicles - 2)), "two stand idle");
            Assert.That(f.TotalCents, Is.EqualTo(f.VehiclesCents + 1_000));
            Assert.That(f.BreakEvenRiders, Is.GreaterThan(0));
            Assert.That(WizardFigures.Of(bus, 10_000, 1_500, 20, null, 3, 0, 9, 0, 0).Vehicles, Is.LessThanOrEqualTo(3), "no more than the depot holds");
            Assert.That(WizardFigures.Of(bus, 10_000, 1_500, 20, null, 3, 0, 9, 0, 0).VehiclesCents, Is.Zero);
            Assert.That(WizardFigures.Of(bus, 10_000, 1_500, 20, null, 50, 7, 0, 0, 0).Vehicles, Is.EqualTo(7), "the player's number");
        }
    }
}
