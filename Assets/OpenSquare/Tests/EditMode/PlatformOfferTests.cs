using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Transit;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The viaduct, tunnel and cutting offers of #1398 (plan I2, A12): which carrier a platform gets from where it is
    /// drawn, what the carrier costs (the widened deck per m², the box or the mined cavern per m³ with the station's
    /// systems, the ground cut from a slope per m³), when it is refused and why, and that on the ground, on a viaduct and
    /// in a box the price is what phase 2 charged. Plain .NET.
    /// </summary>
    public class PlatformOfferTests
    {
        static readonly PriceFactors Eu = new PriceFactors();

        static PlatformPlan Plan(float length = 200f, float width = 4f, RailKind kind = RailKind.Metro)
        {
            CrossSection section = RailSections.FromRail(RailPresets.Compose(kind, 2, Electrification.None, RailRules.Current, 1435));
            section.SpeedLimit = 60f / 3.6f;
            return PlatformPlan.Check(PlatformTrack.Of(Bezier3.Line(float3.zero, new float3(400f, 0f, 0f)), section), 100f, 100f + length, 1, width, default, PlatformRules.Default());
        }

        static PlatformSite Underground(float shallowest, float deepest) =>
            new PlatformSite { Level = StationLevel.Underground, ShallowestRailDepth = shallowest, DeepestRailDepth = deepest };

        [Test]
        public void TheCarrierFollowsTheLevelTheDepthAndTheCut()
        {
            PlatformRules rules = PlatformRules.Default();
            Assert.That(PlatformOffers.CarrierOf(default, rules), Is.EqualTo(PlatformCarrier.Ground));
            Assert.That(PlatformOffers.CarrierOf(new PlatformSite { Level = StationLevel.Elevated }, rules), Is.EqualTo(PlatformCarrier.Viaduct));
            Assert.That(PlatformOffers.CarrierOf(Underground(15f, 20f), rules), Is.EqualTo(PlatformCarrier.Box));
            Assert.That(PlatformOffers.CarrierOf(Underground(15f, 30f), rules), Is.EqualTo(PlatformCarrier.Box), "30 m is still a box");
            Assert.That(PlatformOffers.CarrierOf(Underground(28f, 31f), rules), Is.EqualTo(PlatformCarrier.Cavern), "deeper anywhere along it: mined");
            Assert.That(PlatformOffers.CarrierOf(new PlatformSite { CutDepth = 3f, CutVolume = 500f }, rules), Is.EqualTo(PlatformCarrier.Cutting));
            Assert.That(PlatformOffers.CarrierOf(new PlatformSite { CutDepth = 0.2f, CutVolume = 5f }, rules), Is.EqualTo(PlatformCarrier.Ground), "a hump of ground is no cutting");
            Assert.That(PlatformOffers.CarrierOf(new PlatformSite { CutDepth = 2f, CutVolume = 0f }, rules), Is.EqualTo(PlatformCarrier.Ground), "nothing to dig");
        }

        [Test]
        public void TheThresholdComesFromTheRuleset()
        {
            PlatformRules rules = PlatformRules.Default();
            rules.Structures.CavernBelow = 50f;
            Assert.That(PlatformOffers.CarrierOf(Underground(28f, 40f), rules), Is.EqualTo(PlatformCarrier.Box));
            Assert.That(PlatformRules.SectionField("structures", "cavern_below"), Is.Not.Null);
            Assert.That(PlatformRules.SectionField("structures", "max_cut"), Is.Not.Null);
            Assert.That(rules.Clone().Structures.CavernBelow, Is.EqualTo(50f), "cloned with the rules");
            Assert.That(PlatformRules.Default().Structures.CavernBelow, Is.EqualTo(30f), "the clone is its own");
        }

        [Test]
        public void OnTheGroundOnAViaductAndInABoxThePriceIsPhaseTwos()
        {
            PlatformPlan plan = Plan();
            PlatformRules rules = PlatformRules.Default();
            foreach ((PlatformSite site, StationLevel level) in new[]
                     {
                         (default(PlatformSite), StationLevel.Surface),
                         (new PlatformSite { Level = StationLevel.Elevated }, StationLevel.Elevated),
                         (Underground(15f, 18f), StationLevel.Underground),
                     })
            {
                PlatformOffer offer = PlatformOffers.For(plan, site, Eu, null, rules);
                Assert.That(offer.Allowed, Is.True, level.ToString());
                Assert.That(PlatformOffers.PriceCents(plan, offer, Eu), Is.EqualTo(PlatformDrawing.PriceCents(plan, level, Eu, null, rules)), level.ToString());
                Assert.That(PlatformOffers.LevelOf(offer.Carrier), Is.EqualTo(level));
            }
        }

        [Test]
        public void AWidenedDeckIsPricedPerSquareMetre()
        {
            PlatformOffer offer = PlatformOffers.For(Plan(200f, 4f), new PlatformSite { Level = StationLevel.Elevated }, Eu);
            Assert.That(offer.Carrier, Is.EqualTo(PlatformCarrier.Viaduct));
            Assert.That(offer.AreaM2, Is.EqualTo(800f).Within(0.5f));
            Assert.That(offer.StructureCents, Is.EqualTo(800L * 3_750 * 100).Within(100_000L), "€3 750 a m² (#1346, 36375)");
            Assert.That(offer.StructureUpkeepCentsPerYear, Is.EqualTo(offer.StructureCents * 80 / 10_000).Within(1L), "0.8 % a year");
            Assert.That(offer.What, Is.EqualTo(PlatformOffers.WidensDeck));
        }

        [Test]
        public void ABridgeThatDoesNotWidenOrASharedDeckIsRefused()
        {
            PlatformPlan plan = Plan();
            PlatformOffer arch = PlatformOffers.For(plan, new PlatformSite { Level = StationLevel.Elevated, FixedDeck = true }, Eu);
            Assert.That(arch.Refusal, Is.EqualTo(PlatformOffers.FixedDeck));
            Assert.That(PlatformOffers.For(plan, new PlatformSite { Level = StationLevel.Elevated, SharedDeck = true }, Eu).Refusal, Is.EqualTo(PlatformOffers.SharedDeck));

            PlatformOffers.Judge(plan, arch);
            Assert.That(plan.Allowed, Is.False);
            Assert.That(plan.Refusal?.Check, Is.EqualTo(PlatformCheck.Structure));
            Assert.That(plan.Reason, Is.EqualTo(PlatformOffers.FixedDeck));
            Assert.That(plan.Judgements.Single(j => j.Check == PlatformCheck.Structure).From, Is.EqualTo(plan.From));
        }

        [Test]
        public void DangerousGoodsWarnOrRefuseThePlan()
        {
            PlatformPlan plan = Plan();
            int before = plan.Judgements.Count;
            PlatformOffer offer = PlatformOffers.For(plan, default, Eu);
            PlatformOffers.Judge(plan, offer);
            Assert.That(plan.Judgements.Count, Is.EqualTo(before), "nothing dangerous near");

            offer.Danger = new Judgement(LimitVerdict.Warn, FreightPlaceRules.NearDanger, 10f, 15f);
            PlatformOffers.Judge(plan, offer);
            Assert.That(plan.Allowed, Is.True);
            Assert.That(plan.Judgements.Single(j => j.Check == PlatformCheck.Danger).Judgement.Reason, Is.EqualTo(FreightPlaceRules.NearDanger));

            offer.Danger = new Judgement(LimitVerdict.Refuse, FreightPlaceRules.TooNearDanger, 5f, 7.6f);
            PlatformOffers.Judge(plan, offer);
            Assert.That(plan.Refusal?.Check, Is.EqualTo(PlatformCheck.Danger));
            Assert.That(plan.Reason, Is.EqualTo(FreightPlaceRules.TooNearDanger));
        }

        [Test]
        public void ADeckWidenedIntoAnotherDeckOfTheStructureIsRefused()
        {
            // A platform right of a track along +x: towards -z, from its edge to 4 m beyond it.
            PlatformPlan plan = Plan();
            float back = plan.BackPoints[0].z;
            Assert.That(back, Is.LessThan(plan.EdgePoints[0].z));
            static Bezier3 Deck(float z, float y = 0f) => Bezier3.Line(new float3(0f, y, z), new float3(400f, y, z));

            Assert.That(PlatformOffers.MeetsDeck(plan, Deck(back - 3f), 4f), Is.True, "the deck beside reaches a metre under the platform");
            Assert.That(PlatformOffers.MeetsDeck(plan, Deck(back - 4f), 4f), Is.False, "side by side");
            Assert.That(PlatformOffers.MeetsDeck(plan, Deck(-back + 3f), 4f), Is.False, "on the track's other side");
            Assert.That(PlatformOffers.MeetsDeck(plan, Deck(back, -7f), 4f), Is.False, "a deck slung under it");
            Assert.That(PlatformOffers.MeetsDeck(plan, Bezier3.Line(new float3(0f, 0f, back), new float3(90f, 0f, back)), 4f), Is.False, "a deck that ends before the platform");

            PlatformOffer offer = PlatformOffers.For(plan, new PlatformSite { Level = StationLevel.Elevated, MeetsDeck = true }, Eu);
            Assert.That(offer.Refusal, Is.EqualTo(PlatformOffers.MeetsSharedDeck));
        }

        [Test]
        public void ADeepPlatformGetsAMinedCavernAtTheCavernPrice()
        {
            PlatformPlan plan = Plan(120f, 4f);
            PlatformOffer box = PlatformOffers.For(plan, Underground(20f, 25f), Eu);
            PlatformOffer cavern = PlatformOffers.For(plan, Underground(35f, 40f), Eu);
            Assert.That(box.Carrier, Is.EqualTo(PlatformCarrier.Box));
            Assert.That(cavern.Carrier, Is.EqualTo(PlatformCarrier.Cavern));
            Assert.That(cavern.VolumeM3, Is.EqualTo(box.VolumeM3), "the same envelope");
            StationBox size = StationBox.For(PlatformKind.Metro, 120f, 4f);
            Assert.That(cavern.VolumeM3, Is.EqualTo(size.VolumeM3).Within(0.01f));
            long systems = StationPricing.StationSystemsCents(120f, Eu);
            Assert.That(box.StructureCents - systems, Is.EqualTo((long)System.Math.Round(size.VolumeM3 * 60_000.0)).Within(100L), "€600 a m³");
            Assert.That(cavern.StructureCents - systems, Is.EqualTo((long)System.Math.Round(size.VolumeM3 * 90_000.0)).Within(100L), "€900 a m³");
            Assert.That(cavern.Allowed, Is.True);
            Assert.That(cavern.What, Is.EqualTo(PlatformOffers.BringsCavern));
            Assert.That(PlatformOffers.For(plan, Underground(70f, 90f), Eu).Allowed, Is.True, "a cavern has no depth limit");
        }

        [Test]
        public void ATunnelTooShallowForTheRoofIsRefused()
        {
            PlatformPlan plan = Plan(120f, 4f);
            PlatformOffer offer = PlatformOffers.For(plan, Underground(5f, 12f), Eu);
            Assert.That(offer.Carrier, Is.EqualTo(PlatformCarrier.Box));
            Assert.That(offer.Refusal, Is.EqualTo(StationBox.TooShallow));
        }

        [Test]
        public void ABoxDeeperThanTheOldLimitIsRefusedWhereARegionDigsBoxesThatDeep()
        {
            PlatformRules rules = PlatformRules.Default();
            rules.Structures.CavernBelow = 100f;
            PlatformOffer offer = PlatformOffers.For(Plan(), Underground(55f, 70f), Eu, null, rules);
            Assert.That(offer.Carrier, Is.EqualTo(PlatformCarrier.Box));
            Assert.That(offer.Refusal, Is.EqualTo(StationBox.TooDeep));
        }

        [Test]
        public void ACuttingIsPricedAsEarthworksAndRefusedTooDeep()
        {
            PlatformPlan plan = Plan();
            PlatformOffer cut = PlatformOffers.For(plan, new PlatformSite { CutDepth = 4f, CutVolume = 2_000f }, Eu);
            Assert.That(cut.Carrier, Is.EqualTo(PlatformCarrier.Cutting));
            Assert.That(cut.VolumeM3, Is.EqualTo(2_000f));
            Assert.That(cut.StructureCents, Is.EqualTo(2_000L * 400 * 100), "€400 a m³, the game's earthworks price");
            Assert.That(cut.Allowed, Is.True);
            Assert.That(PlatformOffers.PriceCents(plan, cut, Eu), Is.EqualTo(PlatformDrawing.PriceCents(plan, StationLevel.Surface, Eu) + cut.StructureCents));

            PlatformOffer deep = PlatformOffers.For(plan, new PlatformSite { CutDepth = 25f, CutVolume = 30_000f }, Eu);
            Assert.That(deep.Refusal, Is.EqualTo(PlatformOffers.CuttingTooDeep), "past 20 m");
        }

        [Test]
        public void AResizedPlatformKeepsWhatItsCuttingCostBefore()
        {
            PlatformPlan plan = Plan();
            PlatformOffer nothingLeft = PlatformOffers.WithCutAlready(PlatformOffers.For(plan, default, Eu), 50_000_000, 1_250f);
            Assert.That(nothingLeft.Carrier, Is.EqualTo(PlatformCarrier.Cutting), "already cut back: still a cutting");
            Assert.That(nothingLeft.StructureCents, Is.EqualTo(50_000_000));
            PlatformOffer more = PlatformOffers.WithCutAlready(PlatformOffers.For(plan, new PlatformSite { CutDepth = 3f, CutVolume = 100f }, Eu), 50_000_000, 1_250f);
            Assert.That(more.StructureCents, Is.EqualTo(50_000_000 + 100L * 40_000));
            Assert.That(more.VolumeM3, Is.EqualTo(1_350f));
            PlatformOffer viaduct = PlatformOffers.For(plan, new PlatformSite { Level = StationLevel.Elevated }, Eu);
            long before = viaduct.StructureCents;
            Assert.That(PlatformOffers.WithCutAlready(viaduct, 50_000_000, 1_250f).StructureCents, Is.EqualTo(before), "only a cutting carries its cut over");
        }

        [Test]
        public void AnIslandsCardNamesWhatCarriesItsFacesOnce()
        {
            // #1709: as a side platform's card does; the two faces may be carried differently.
            var ground = new PlatformOffer();
            var cutting = new PlatformOffer { Carrier = PlatformCarrier.Cutting };
            var deck = new PlatformOffer { Carrier = PlatformCarrier.Viaduct };
            Assert.That(PlatformOffers.WhatOf(ground, ground), Is.Empty);
            Assert.That(PlatformOffers.WhatOf(cutting, cutting), Is.EqualTo(new[] { PlatformOffers.CutsSlope }));
            Assert.That(PlatformOffers.WhatOf(ground, deck), Is.EqualTo(new[] { PlatformOffers.WidensDeck }));
            Assert.That(PlatformOffers.WhatOf(cutting, deck), Is.EqualTo(new[] { PlatformOffers.CutsSlope, PlatformOffers.WidensDeck }));
            Assert.That(PlatformOffers.WhatOf(deck, null), Is.EqualTo(new[] { PlatformOffers.WidensDeck }), "a side platform");
        }

        [Test]
        public void UpkeepIsThePlatformsShareAndTheCarriers()
        {
            PlatformPlan plan = Plan();
            PlatformOffer ground = PlatformOffers.For(plan, default, Eu);
            long own = PlatformOffers.PriceCents(plan, ground, Eu);
            Assert.That(PlatformOffers.UpkeepCentsPerYear(plan, ground, Eu), Is.EqualTo(own / 100), "1 % a year on the ground");
            PlatformOffer cavern = PlatformOffers.For(plan, Underground(40f, 40f), Eu);
            Assert.That(PlatformOffers.UpkeepCentsPerYear(plan, cavern, Eu), Is.EqualTo(own / 100 + cavern.StructureUpkeepCentsPerYear));
        }

        [Test]
        public void CarriersAreKnownAndPriced()
        {
            foreach (PlatformCarrier c in (PlatformCarrier[])System.Enum.GetValues(typeof(PlatformCarrier))) Assert.That(PlatformOffers.IsKnown(c), Is.True);
            Assert.That(PlatformOffers.IsKnown((PlatformCarrier)99), Is.False);
            Assert.That(StationPartCosts.Default().Has(StationPartKeys.Cutting), Is.True);
            Assert.That(PlatformOffers.For(null, default).StructureCents, Is.Zero);
            Assert.That(StationPartKinds.IsEnvelope(StationPartKind.Cavern) && StationPartKinds.IsEnvelope(StationPartKind.StationBox), Is.True);
            Assert.That(StationPartKinds.IsEnvelope(StationPartKind.Stairs), Is.False);
        }
    }
}
