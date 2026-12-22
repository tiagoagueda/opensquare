using NUnit.Framework;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;

namespace OpenSquare.Tests
{
    /// <summary>Track given another gauge (#1314) is a change to rebuild and to pay for, in streets and on railways. Plain .NET.</summary>
    public class GaugeRebuildTests
    {
        static CrossSection Street(int gauge) => RoadPresets.Get(RoadPresets.TramStreet).WithTrackGauge(gauge);

        static CrossSection Railway(int gauge, int second = 0) =>
            RailSections.FromRail(RailPresets.Compose(RailKind.Heavy, 2, Electrification.None, RailRules.Current, gauge, second));

        [Test]
        public void AnotherTramGaugeIsAChangeAndIsPaidFor()
        {
            CrossSection standard = Street(1435), metre = Street(1000);
            Assert.That(LaneDraft.Same(standard, metre), Is.False);
            Assert.That(LaneDraft.Same(metre, Street(1000)), Is.True);

            RoadCostEstimate price = RoadCosts.Upgrade(standard, metre, 100.0);
            Assert.That(price[RoadCostItem.TramTrack], Is.EqualTo(RoadCosts.Build(metre, 100.0)[RoadCostItem.TramTrack]), "the rails are laid anew");
            Assert.That(price[RoadCostItem.Paving], Is.GreaterThan(0), "and the street is opened for them");
            Assert.That(price[RoadCostItem.Wires], Is.Zero, "the wires stay");
            Assert.That(RoadCosts.Upgrade(metre, Street(1000), 100.0).Total, Is.Zero);
        }

        [Test]
        public void AnotherRailwayGaugeIsAChangeAndIsPaidFor()
        {
            CrossSection standard = Railway(1435), iberian = Railway(1668), dual = Railway(1668, 1435), other = Railway(1668, 1000);
            Assert.That(LaneDraft.Same(standard, iberian), Is.False);
            Assert.That(LaneDraft.Same(iberian, Railway(1668)), Is.True);

            long track = RoadCosts.Build(iberian, 100.0)[RoadCostItem.Railway];
            Assert.That(track, Is.GreaterThan(0));
            Assert.That(RoadCosts.Upgrade(standard, iberian, 100.0)[RoadCostItem.Railway], Is.EqualTo(track));
            Assert.That(RoadCosts.Upgrade(iberian, Railway(1668), 100.0).Total, Is.Zero);

            Assume.That(RailSections.RailOf(dual)?.SecondGaugeMm, Is.EqualTo(1435));
            Assert.That(LaneDraft.Same(iberian, dual), Is.False, "a third rail added keeps the main gauge but is a change");
            Assert.That(RoadCosts.Upgrade(iberian, dual, 100.0)[RoadCostItem.Railway], Is.GreaterThan(0));
            Assert.That(other.TrackGaugeMm, Is.EqualTo(dual.TrackGaugeMm));
        }

        [Test]
        public void ARoadWithoutTrackHasNoGaugeToChange()
        {
            CrossSection street = RoadPresets.Get(RoadPresets.LocalStreet), chosen = street.Clone();
            chosen.TrackGaugeMm = 1000;   // the tool keeps the gauge last chosen
            Assert.That(LaneDraft.Same(street, chosen), Is.True);
            Assert.That(RoadCosts.Upgrade(street, chosen, 100.0).Total, Is.Zero);
            Assert.That(RailSections.ChangesGauge(street, Street(1000)), Is.False, "new track is laid, not relaid");
        }

        [Test]
        public void ADraftDoesNotPutTheOldGaugeBack()
        {
            var draft = new LaneDraft(Street(1435), 100);
            draft.Follow(Street(1000), 100);
            Assert.That(draft.Draft.TrackGaugeMm, Is.EqualTo(1000), "an unchanged draft follows the road");
            Assert.That(draft.Changed, Is.False);

            Assert.That(draft.Edit(s => s.InsertLane(1, LaneType.Biking)), Is.True);
            draft.Follow(Street(1450), 100);
            Assert.That(draft.Draft.TrackGaugeMm, Is.EqualTo(1450), "a draft changed elsewhere takes the new gauge too");
            Assert.That(draft.Changed, Is.True);

            Assert.That(draft.Edit(s => s.WithTrackGauge(900)), Is.True);
            Assert.That(draft.PriceCents, Is.GreaterThan(0));
            draft.Follow(Street(1000), 100);
            Assert.That(draft.Draft.TrackGaugeMm, Is.EqualTo(900), "a gauge the player chose in the draft stays");
        }
    }
}
