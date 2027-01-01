using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Air;
using OpenSquare.Core.Transit;

namespace OpenSquare.Tests
{
    /// <summary>Heliport parts placed one by one, how they are drawn, and the pads the town closes in on (issue #1444; docs/AVIATION.md "Heliports and vertiports").</summary>
    public class HeliportToolTests
    {
        const long Day = 86_400_000L;

        [TearDown]
        public void ResetRules() => AerodromeRules.Set(null, null);

        static AirportPart Part(AirportPartKind kind, float x = 0f, float z = 0f, float heading = 0f, int value = 0, int count = 0, float d = 0f, float height = 0f)
        {
            var p = new AirportPart { Kind = kind, HeadingDeg = heading, Value = value, Count = count, SizeX = d, SizeZ = height };
            p.Points.Add((x, z));
            return p;
        }

        static AirportPart Pad(float x = 0f, float z = 0f, float heading = 0f, float d = 13f, float height = 0f, int flags = 0) =>
            Part(AirportPartKind.HeliPad, x, z, heading, flags, 0, d, height);

        static int Roof(bool vertiport = false) => HeliportDesign.Flags(vertiport, true, true, HeliHost.Building);

        // ---------------------------------------------------------------- adding and removing

        [Test]
        public void APadComesWithItsApproachPaths()
        {
            var plan = new AirportPlan();
            List<AirportPart> added = HeliportParts.Add(plan, Pad(10f, 20f, 30f), 3, 1_000);
            Assert.AreEqual(4, added.Count);
            Assert.AreEqual(AirportPartKind.HeliPad, added[0].Kind);
            Assert.AreEqual(new[] { 30f, 120f, 210f }, HeliportDesign.Paths(plan, added[0]).Select(p => p.HeadingDeg));
            Assert.AreEqual(AirportPartCatalog.PriceCents(added[0]), added[0].CostCents);
            Assert.AreEqual(1_060, added[0].OpensDay, "60 days for a pad on the ground");
            Assert.IsNull(HeliportParts.Refusal(null, plan));
            Assert.IsTrue(HeliportParts.Warnings(null, plan).Any(f => f.English.Contains("fire cover")), "a pad on the ground is only warned of its fire cover");
        }

        [Test]
        public void APadOnARoofBringsItsFireCover()
        {
            var plan = new AirportPlan();
            List<AirportPart> added = HeliportParts.Add(plan, Pad(0f, 0f, 0f, 13f, 30f, Roof()), 2);
            AirportPart fire = plan.First(AirportPartKind.HeliFireCover);
            Assert.IsNotNull(fire);
            Assert.AreEqual(1, fire.Value, "category H1 for 13 m");
            Assert.AreEqual(4, added.Count);
            Assert.Less(fire.At.x, -13f, "beside the deck, to the left of the first approach");
            Assert.AreEqual(0f, fire.At.z, 0.01f);
            Assert.IsNull(HeliportParts.Refusal(null, plan));
            Assert.AreEqual(long.MinValue, plan.LastOpensDay);

            HeliportParts.Add(plan, Pad(60f, 0f, 0f, 13f, 30f, Roof()), 2);
            Assert.AreEqual(1, plan.Count(AirportPartKind.HeliFireCover), "one cover serves both");
            HeliportParts.Add(plan, Pad(120f, 0f, 0f, 16f, 30f, Roof()), 2);
            Assert.AreEqual(2, plan.Count(AirportPartKind.HeliFireCover), "a longer helicopter needs a better one");
        }

        [Test]
        public void AChangeIsRefusedForWhatItBringsOnly()
        {
            var plan = new AirportPlan();
            HeliportParts.Add(plan, Pad(), 2);
            AirportPlan near = plan.Clone();
            HeliportParts.Add(near, Pad(20f), 2);
            StringAssert.Contains("overlap", HeliportParts.Refusal(plan, near));
            // The same two pads already standing do not stop a stand.
            AirportPlan more = near.Clone();
            HeliportParts.Add(more, Part(AirportPartKind.HeliStand, 0f, 60f, d: 13f), 0);
            Assert.IsNull(HeliportParts.Refusal(near, more));
            // A building put up on the approach since then neither.
            var tower = new[] { (0f, 80f, 60f, 5f) };
            Assert.IsNotNull(HeliportParts.Refusal(null, plan, tower));
            Assert.IsNull(HeliportParts.Refusal(near, more, tower));
            StringAssert.Contains("needs a pad", HeliportParts.Refusal(null, new AirportPlan()));
        }

        [Test]
        public void StandsChargersAndFireCoverKeepClear()
        {
            var plan = new AirportPlan();
            HeliportParts.Add(plan, Pad(), 2);
            string Try(AirportPart p)
            {
                AirportPlan trial = plan.Clone();
                HeliportParts.Add(trial, p, 0);
                return HeliportParts.Refusal(plan, trial);
            }

            StringAssert.Contains("stay off", Try(Part(AirportPartKind.HeliFireCover, 5f, 5f, value: 1)));
            StringAssert.Contains("stay off", Try(Part(AirportPartKind.HeliCharger, 5f, 5f, value: 150)));
            Assert.IsNull(Try(Part(AirportPartKind.HeliFireCover, 25f, 0f, value: 1)));
            Assert.IsNull(Try(Part(AirportPartKind.HeliStand, 30f, 0f, d: 13f)));
            HeliportParts.Add(plan, Part(AirportPartKind.HeliStand, 30f, 0f, d: 13f), 0);
            StringAssert.Contains("overlap", Try(Part(AirportPartKind.HeliStand, 40f, 0f, d: 13f)));
            StringAssert.Contains("beside a stand", Try(Part(AirportPartKind.HeliCharger, 32f, 0f, value: 150)));
            Assert.IsNull(Try(Part(AirportPartKind.HeliCharger, 39f, 0f, value: 150)));
        }

        [Test]
        public void APathGoesToThePadItIsDrawnFrom()
        {
            var plan = new AirportPlan();
            Assert.IsEmpty(HeliportParts.Add(plan, Part(AirportPartKind.HeliApproach), 0), "no pad to go to");
            int first = HeliportParts.Add(plan, Pad(), 2)[0].Id, second = HeliportParts.Add(plan, Pad(60f), 2)[0].Id;
            AirportPart path = HeliportParts.Add(plan, Part(AirportPartKind.HeliApproach, 55f, 8f, 90f), 0)[0];
            Assert.AreEqual(second, path.Value);
            Assert.AreEqual((60f, 0f), path.At);
            HeliportParts.Add(plan, Part(AirportPartKind.HeliApproach, 0f, 0f, 45f, first), 0);
            HeliportParts.Add(plan, Part(AirportPartKind.HeliApproach, 0f, 0f, 60f, first), 0);
            AirportPlan five = plan.Clone();
            HeliportParts.Add(five, Part(AirportPartKind.HeliApproach, 0f, 0f, 90f, first), 0);
            StringAssert.Contains("at most", HeliportParts.Refusal(plan, five));
        }

        [Test]
        public void TakingAPadOutTakesItsPaths()
        {
            var plan = new AirportPlan();
            int a = HeliportParts.Add(plan, Pad(), 2)[0].Id, b = HeliportParts.Add(plan, Pad(60f), 2)[0].Id;
            AirportPart stand = HeliportParts.Add(plan, Part(AirportPartKind.HeliStand, 30f, 30f, value: a, d: 13f), 0)[0];
            AirportPart charger = HeliportParts.Add(plan, Part(AirportPartKind.HeliCharger, 30f, 42f, value: 150, count: stand.Id), 0)[0];
            Assert.AreEqual(3, HeliportParts.Remove(plan, a));
            Assert.AreEqual(0, stand.Value, "the stand serves whichever pad is near");
            Assert.AreEqual(2, HeliportDesign.Paths(plan, plan.Find(b)).Count);
            Assert.AreEqual(1, HeliportParts.Remove(plan, stand.Id));
            Assert.AreEqual(0, charger.Count);
            Assert.AreEqual(0, HeliportParts.Remove(plan, 999));

            // The fire cover a roof pad needs cannot be taken from it.
            var roof = new AirportPlan();
            HeliportParts.Add(roof, Pad(0f, 0f, 0f, 13f, 30f, Roof()), 2);
            AirportPlan without = roof.Clone();
            HeliportParts.Remove(without, without.First(AirportPartKind.HeliFireCover).Id);
            StringAssert.Contains("fire cover", HeliportParts.Refusal(roof, without));
        }

        [Test]
        public void AClickFindsTheHeliportAndThePart()
        {
            var book = new HeliportBook();
            var one = new AirportPlan();
            HeliportParts.Add(one, Pad(), 2);
            HeliportParts.Add(one, Part(AirportPartKind.HeliStand, 40f, 0f, d: 13f), 0);
            Heliport h = book.Add(new Heliport { Plan = one });
            Assert.AreSame(h, HeliportParts.Nearest(book, 100f, 0f), "52 m from the stand");
            Assert.IsNull(HeliportParts.Nearest(book, 400f, 0f));
            Assert.AreEqual(AirportPartKind.HeliPad, HeliportParts.PartAt(one, 3f, 3f).Kind);
            Assert.AreEqual(AirportPartKind.HeliStand, HeliportParts.PartAt(one, 41f, 0f).Kind);
            AirportPart path = HeliportParts.PartAt(one, 4f, 40f);
            Assert.AreEqual(AirportPartKind.HeliApproach, path.Kind);
            Assert.AreEqual(0f, path.HeadingDeg);
            Assert.IsNull(HeliportParts.PartAt(one, 0f, 200f));
        }

        [Test]
        public void APeersPartIsHeldToItsKind()
        {
            Assert.IsNull(HeliportParts.Problem(Pad()));
            Assert.IsNull(HeliportParts.Problem(Pad(height: 40f, flags: Roof(true))));
            Assert.IsNotNull(HeliportParts.Problem(Pad(d: 90f)));
            Assert.IsNotNull(HeliportParts.Problem(Pad(d: float.NaN)));
            Assert.IsNotNull(HeliportParts.Problem(Pad(height: 9_000f)));
            Assert.IsNotNull(HeliportParts.Problem(Pad(flags: 8)));
            Assert.IsNotNull(HeliportParts.Problem(Pad(flags: 9 << HeliportDesign.HostShift)));
            Assert.IsNotNull(HeliportParts.Problem(Part(AirportPartKind.HeliFireCover, value: 7)));
            Assert.IsNotNull(HeliportParts.Problem(Part(AirportPartKind.HeliCharger, value: 1_000_000)));
            Assert.IsNotNull(HeliportParts.Problem(Part(AirportPartKind.Terminal)));
            Assert.IsNotNull(HeliportParts.Problem(null));
            // What the kind has no use for, and the airport's own command.
            Assert.IsNotNull(HeliportParts.Problem(Part(AirportPartKind.HeliCharger, value: 150, d: float.NaN)));
            Assert.IsNotNull(HeliportParts.Problem(Part(AirportPartKind.HeliFireCover, value: 1, count: 9)));
            Assert.IsNotNull(HeliportParts.Problem(Part(AirportPartKind.HeliStand, d: 13f, height: 5f)));
            Assert.IsNotNull(AirportPartLimits.Problem(Pad(d: 90f)));
            Assert.IsNull(AirportPartLimits.Problem(Pad()));
        }

        [Test]
        public void APartJoinsOnlyWhatIsThereAndNear()
        {
            var plan = new AirportPlan();
            int pad = HeliportParts.Add(plan, Pad(), 2)[0].Id;
            int stand = HeliportParts.Add(plan, Part(AirportPartKind.HeliStand, 30f, 0f, d: 13f), 0)[0].Id;
            string Join(AirportPart p, bool heliport = true) => HeliportParts.JoinRefusal(plan, p, heliport);
            Assert.IsNull(Join(Part(AirportPartKind.HeliStand, 0f, 60f, value: pad, d: 13f)));
            Assert.IsNull(Join(Part(AirportPartKind.HeliCharger, 39f, 0f, value: 150, count: stand)));
            StringAssert.Contains("no such part", Join(Part(AirportPartKind.HeliStand, 0f, 60f, value: 999, d: 13f)));
            StringAssert.Contains("no such part", Join(Part(AirportPartKind.HeliCharger, 39f, 0f, value: 150, count: pad)), "a pad is not a stand");
            StringAssert.Contains("no such part", Join(Part(AirportPartKind.HeliApproach, value: stand)));
            StringAssert.Contains("too far", Join(Pad(5_000f)));
            Assert.IsNull(Join(Pad(5_000f), false), "an airport is asked of its own ground");
            Assert.IsNull(HeliportParts.JoinRefusal(null, Pad(5_000f), true), "a new heliport goes anywhere");
            while (plan.Parts.Count < HeliportParts.MaxParts) plan.Add(Part(AirportPartKind.HeliFireCover, 25f, 0f, value: 1));
            StringAssert.Contains("as many parts", Join(Part(AirportPartKind.HeliFireCover, 25f, 0f, value: 1)));
        }

        [Test]
        public void ARoofPadsDeckReachesOnlySoFar()
        {
            var plan = new AirportPlan();
            HeliportParts.Add(plan, Pad(0f, 0f, 0f, 13f, 30f, Roof()), 2);
            Assert.IsNull(HeliportParts.DeckRefusal(plan, Part(AirportPartKind.HeliStand, 30f, 0f, d: 13f)));
            StringAssert.Contains("too far", HeliportParts.DeckRefusal(plan, Part(AirportPartKind.HeliStand, 100f, 0f, d: 13f)));
            StringAssert.Contains("too far", HeliportParts.DeckRefusal(plan, Part(AirportPartKind.HeliCharger, 100f, 0f, value: 150)));
            var ground = new AirportPlan();
            HeliportParts.Add(ground, Pad(), 2);
            Assert.IsNull(HeliportParts.DeckRefusal(ground, Part(AirportPartKind.HeliStand, 100f, 0f, d: 13f)), "on the ground it stands on its own");
            foreach (AirportPreset p in AirportPresets.Heliports)
            {
                AirportPlan built = HeliportPresets.Build(p, 0f, 0f, 0f);
                foreach (AirportPart part in built.Parts) Assert.IsNull(HeliportParts.DeckRefusal(built, part), p.Id);
            }
        }

        [Test]
        public void AStandKeepsOffEveryPadNotOnlyItsOwn()
        {
            var plan = new AirportPlan();
            HeliportParts.Add(plan, Pad(), 2);
            int far = HeliportParts.Add(plan, Pad(60f), 2)[0].Id;
            AirportPlan trial = plan.Clone();
            HeliportParts.Add(trial, Part(AirportPartKind.HeliStand, 3f, 0f, value: far, d: 13f), 0);
            StringAssert.Contains("stand is on a pad", HeliportParts.Refusal(plan, trial));
        }

        [Test]
        public void EveryPresetStillHasNoRefusals()
        {
            foreach (AirportPreset p in AirportPresets.Heliports)
            {
                Assert.IsNull(HeliportParts.Refusal(null, HeliportPresets.Build(p, 0f, 0f, 33f)), p.Id);
            }
        }

        // ---------------------------------------------------------------- how it is drawn

        [Test]
        public void AGroundPadIsScaledToItsHelicopter()
        {
            var plan = new AirportPlan();
            HeliportParts.Add(plan, Pad(5f, 6f, 45f, 26f), 2);
            List<HeliportPiece> pieces = HeliportPieces.Of(plan, (x, z) => 12f);
            Assert.AreEqual(1, pieces.Count, "flat ground needs no deck");
            Assert.AreEqual(HeliportPieces.Pad, pieces[0].AssetId);
            Assert.AreEqual(2f, pieces[0].ScaleX, 1e-4f, "a 26 m helicopter's pad is twice the model's");
            Assert.AreEqual(1f, pieces[0].ScaleY);
            Assert.AreEqual((5f, 12f, 6f, 45f), (pieces[0].X, pieces[0].Y, pieces[0].Z, pieces[0].YawDeg));
        }

        [Test]
        public void ARoofPadStandsOnADeckWithItsColumnsAndCore()
        {
            AirportPlan plan = HeliportPresets.Build(AirportPresets.Find("vertiport-roof"), 0f, 0f, 0f);
            // An 18 m pad over a 12 m car park 60 m across, on ground at 100 m.
            float Top(float x, float z) => Math.Abs(x) < 30f && Math.Abs(z) < 30f ? 112f : 100f;
            List<HeliportPiece> pieces = HeliportPieces.Of(plan, (x, z) => 100f, Top);
            AirportPart pad = plan.First(AirportPartKind.HeliPad);
            float level = 100f + HeliportDesign.HeightOf(pad);
            int stands = plan.Count(AirportPartKind.HeliStand);
            Assert.AreEqual(1, pieces.Count(p => p.AssetId == HeliportPieces.Vertipad));
            Assert.AreEqual(stands, pieces.Count(p => p.AssetId == HeliportPieces.Stand && p.Y == level));
            Assert.AreEqual(plan.Count(AirportPartKind.HeliCharger), pieces.Count(p => p.AssetId == HeliportPieces.Charger && p.Y == level));
            Assert.AreEqual(2, pieces.Count(p => p.AssetId == HeliportPieces.FirePost), "a roof's fire cover is its monitors");
            Assert.IsFalse(pieces.Any(p => p.AssetId == HeliportPieces.FireStation));

            HeliportPiece deck = pieces.Single(p => p.AssetId == HeliportPieces.Deck);
            Assert.AreEqual(level, deck.Y + HeliportPieces.DeckM, 0.02f);
            double halfX = deck.ScaleX * HeliportPieces.ModelSiteM / 2, halfZ = deck.ScaleZ * HeliportPieces.ModelSiteM / 2;
            foreach (AirportPart s in plan.Of(AirportPartKind.HeliStand))
            {
                Assert.LessOrEqual(Math.Abs(s.At.x - deck.X) + 7.2, halfX + 0.01, "the deck carries the stands");
                Assert.LessOrEqual(Math.Abs(s.At.z - deck.Z) + 7.2, halfZ + 0.01);
            }

            List<HeliportPiece> columns = pieces.Where(p => p.AssetId == HeliportPieces.Column).ToList();
            Assert.GreaterOrEqual(columns.Count, 9);
            foreach (HeliportPiece c in columns)
            {
                Assert.AreEqual(Top(c.X, c.Z), c.Y, 1e-3f, "a column stands on the roof, or beside it on the ground");
                Assert.AreEqual(deck.Y, c.Y + c.ScaleY * HeliportPieces.ColumnM, 1e-2f, "and reaches the deck");
            }

            HeliportPiece core = pieces.Single(p => p.AssetId == HeliportPieces.Core);
            Assert.AreEqual(level, core.Y + core.ScaleY * HeliportPieces.CoreM, 1e-2f, "the core ends at the deck");
        }

        [Test]
        public void APadOnASlopeIsLevelOnADeck()
        {
            var plan = new AirportPlan();
            HeliportParts.Add(plan, Pad(), 2);
            float Slope(float x, float z) => 50f + x * 0.1f;
            List<HeliportPiece> pieces = HeliportPieces.Of(plan, Slope);
            HeliportPiece pad = pieces.Single(p => p.AssetId == HeliportPieces.Pad);
            Assert.AreEqual(51.3f, pad.Y, 1e-3f, "at the highest corner");
            Assert.AreEqual(pad.Y, HeliportPieces.LevelOf(plan.First(AirportPartKind.HeliPad), Slope));
            Assert.IsTrue(pieces.Any(p => p.AssetId == HeliportPieces.Deck));
            Assert.IsTrue(pieces.Where(p => p.AssetId == HeliportPieces.Column).All(p => p.X < 9f), "columns only where the ground falls away");
        }

        [Test]
        public void TwoRoofPadsSideBySideShareADeck()
        {
            var plan = new AirportPlan();
            HeliportParts.Add(plan, Pad(0f, 0f, 0f, 13f, 30f, Roof()), 2);
            HeliportParts.Add(plan, Pad(40f, 0f, 90f, 13f, 30f, Roof()), 2);
            HeliportParts.Add(plan, Pad(200f, 0f, 0f, 13f, 30f, Roof()), 2);
            List<HeliportPiece> pieces = HeliportPieces.Of(plan, (x, z) => 0f);
            Assert.AreEqual(2, pieces.Count(p => p.AssetId == HeliportPieces.Deck));
            HeliportPiece shared = pieces.First(p => p.AssetId == HeliportPieces.Deck);
            Assert.AreEqual(20f, shared.X, 1e-2f);
            Assert.AreEqual(66f / 26f, shared.ScaleX, 1e-3f);
            // A site still being built is left to the view.
            Assert.IsEmpty(HeliportPieces.Of(plan, (x, z) => 0f, null, p => false));
        }

        [Test]
        public void TheOutlinesFollowTheAreasAndThePaths()
        {
            var plan = new AirportPlan();
            HeliportParts.Add(plan, Pad(100f, 0f, 90f), 2);
            var lines = HeliportOutline.Of(plan);
            Assert.AreEqual(20 + 4 + 4 + 2 * 3, lines.Count, "the touchdown circle, two squares and two paths");
            float east = lines.Max(l => Math.Max(l.a.x, l.b.x));
            Assert.AreEqual(100f + 13f + HeliportOutline.PathM, east, 0.01f, "the first path goes the way the pad points");
            int plain = lines.Count;
            AirportPart v = plan.First(AirportPartKind.HeliPad);
            v.Value = HeliportDesign.Flags(true, false, false, HeliHost.Ground);
            Assert.AreEqual(plain + 8, HeliportOutline.Of(plan).Count, "a vertiport's vertical box along each path");
            HeliportParts.Add(plan, Part(AirportPartKind.HeliStand, 140f, 0f, d: 13f), 0);
            Assert.AreEqual(plain + 28, HeliportOutline.Of(plan).Count);
        }

        [Test]
        public void ATurnedPadsSafetyAreaTurnsWithIt()
        {
            var plan = new AirportPlan();
            AirportPart pad = HeliportParts.Add(plan, Pad(heading: 45f), 2)[0];
            // 17 m to the north: past the square's 13 m side, inside its corner when the pad is turned 45 degrees.
            var post = new[] { (0f, 17f, 2f, 0.5f) };
            Assert.AreEqual(1, HeliportDesign.Obstructions(pad, new float[0], post).Count);
            pad.HeadingDeg = 0f;
            Assert.AreEqual(0, HeliportDesign.Obstructions(pad, new float[0], post).Count);
        }

        [Test]
        public void AnAirportsPadKeepsOffItsField()
        {
            var field = new AirportPlan();
            var runway = new AirportPart { Kind = AirportPartKind.Runway, WidthM = 45f };
            runway.Points.Add((-1_000f, 0f));
            runway.Points.Add((1_000f, 0f));
            field.Add(runway);
            field.Add(Part(AirportPartKind.Terminal, 0f, 300f));
            StringAssert.Contains("runway", HeliportParts.AirfieldRefusal(field, null, Pad(0f, 30f)));
            Assert.IsNull(HeliportParts.AirfieldRefusal(field, null, Pad(0f, 60f)));
            Assert.IsNotNull(HeliportParts.AirfieldRefusal(field, null, Pad(0f, 300f)));
            Assert.IsNull(HeliportParts.AirfieldRefusal(field, null, Pad(0f, 300f, 0f, 13f, 20f, Roof())), "on the terminal's roof");
        }

        [Test]
        public void AnAirportsPartsKeepOffItsPads()
        {
            var plan = new AirportPlan();
            HeliportParts.Add(plan, Pad(0f, 0f), 2);
            plan.Add(Part(AirportPartKind.HeliStand, 60f, 0f));
            AirportPart Line(AirportPartKind kind, float z)
            {
                var p = new AirportPart { Kind = kind, Letter = CodeLetter.C };
                p.Points.Add((-500f, z));
                p.Points.Add((500f, z));
                return p;
            }

            foreach (AirportPartKind kind in new[] { AirportPartKind.Runway, AirportPartKind.Taxiway, AirportPartKind.ServiceRoad, AirportPartKind.Pier, AirportPartKind.Connector })
            {
                Assert.IsNotNull(HeliportParts.OverRefusal(plan, Line(kind, 0f)), kind + " over the pad");
                Assert.IsNull(HeliportParts.OverRefusal(plan, Line(kind, 200f)), kind + " beside it");
            }

            AirportPart tunnel = Line(AirportPartKind.Connector, 0f);
            tunnel.Flags = AirportPart.Tunnel;
            Assert.IsNull(HeliportParts.OverRefusal(plan, tunnel), "a walkway under it");
            foreach (AirportPartKind kind in new[] { AirportPartKind.Terminal, AirportPartKind.Hangar, AirportPartKind.Stand, AirportPartKind.FuelFarm })
            {
                Assert.IsNotNull(HeliportParts.OverRefusal(plan, Part(kind, 0f, 0f)), kind + " on the pad");
                Assert.IsNotNull(HeliportParts.OverRefusal(plan, Part(kind, 60f, 0f)), kind + " on the stand");
                Assert.IsNull(HeliportParts.OverRefusal(plan, Part(kind, 0f, 400f)), kind + " beside them");
            }

            Assert.IsNull(HeliportParts.OverRefusal(plan, Pad(0f, 0f)), "two pads are the heliport's own checks'");
            var over = new AirportPlan();
            HeliportParts.Add(over, Pad(0f, 0f, 0f, 13f, 20f, Roof()), 2);
            Assert.IsNull(HeliportParts.OverRefusal(over, Part(AirportPartKind.Terminal, 0f, 0f)), "a terminal under a pad on a roof");
            Assert.IsNotNull(HeliportParts.OverRefusal(over, Line(AirportPartKind.Runway, 0f)));
        }

        [Test]
        public void ASeaplaneBasesShoreIsBesideAnAirportsPartsNotOnThem()
        {
            var field = new AirportPlan();
            var runway = new AirportPart { Kind = AirportPartKind.Runway, WidthM = 45f };
            runway.Points.Add((-1_000f, 0f));
            runway.Points.Add((1_000f, 0f));
            field.Add(runway);
            field.Add(Part(AirportPartKind.Hangar, 0f, 300f));
            var apron = new AirportPart { Kind = AirportPartKind.Apron };
            apron.Points.AddRange(new[] { (300f, 200f), (700f, 200f), (700f, 500f), (300f, 500f) });
            field.Add(apron);
            field.Add(Pad(-500f, 300f));
            foreach ((float x, float z) in new[] { (0f, 0f), (0f, 300f), (500f, 350f), (500f, 195f) }) Assert.IsTrue(SeaplaneParts.OnField(field, Part(AirportPartKind.Hangar, x, z)), $"{x}, {z}");
            Assert.IsFalse(SeaplaneParts.OnField(field, Part(AirportPartKind.Hangar, 0f, 900f)));
            Assert.IsFalse(SeaplaneParts.OnField(field, Part(AirportPartKind.Hangar, -500f, 300f)), "a pad is asked by its own ground");
            Assert.IsFalse(SeaplaneParts.OnField(field, Part(AirportPartKind.FloatingBerth, 0f, 0f)), "what floats takes no ground");
            Assert.IsFalse(SeaplaneParts.OnField(null, Part(AirportPartKind.Hangar)));
        }

        // ---------------------------------------------------------------- congested pads

        static HelicopterServiceType Single() => new HelicopterServiceType
        {
            Id = "single", DiameterM = 11f, Class1 = false, HeadwayMinutes = 60, Seats = 4, AvailableYear = 1900, CruiseSpeedMs = 55f, RangeKm = 500f,
        };

        [Test]
        public void ThePadsAreAskedOnceADay()
        {
            var book = new HeliportBook();
            var pads = new[] { new HeliPad { Id = 7, X = 0 }, new HeliPad { Id = 9, X = 500 } };
            int asked = 0;
            bool West(HeliPad p)
            {
                asked++;
                return p.X < 100;
            }

            Assert.IsFalse(book.RefreshCongested(long.MinValue, pads, West), "no calendar yet");
            Assert.IsTrue(book.RefreshCongested(10, pads, West));
            Assert.IsFalse(book.RefreshCongested(10, pads, West));
            Assert.AreEqual(2, asked);
            Assert.IsTrue(book.IsCongested(7));
            Assert.IsFalse(book.IsCongested(9));
            Assert.IsTrue(book.RefreshCongested(11, pads, p => p.X > 100), "the town moved");
            Assert.IsFalse(book.IsCongested(7));
            Assert.IsTrue(book.IsCongested(9));
        }

        [Test]
        public void ALineFliesOnWithAWarningWhenTheTownClosesInOnItsPad()
        {
            var a = new HeliPad { Id = 1, X = 0, Passengers = true };
            var b = new HeliPad { Id = 2, X = 20_000, Passengers = true };
            HelicopterServiceType type = Single();
            var lines = new HeliLineSet();
            int n = lines.Add("single", a, b, type, out string reason);
            Assert.Greater(n, 0, reason);
            bool congested = false;
            HeliPad? PadOf(long id) => id == 1 ? new HeliPad { Id = 1, X = 0, Passengers = true, Congested = congested } : id == 2 ? b : (HeliPad?)null;
            const long Start = 20_000 * Day;
            lines.Update(Start, PadOf, null, 100_000, 5_000, _ => type);
            lines.Update(Start + Day, PadOf, null, 100_000, 5_000, _ => type);
            Assert.IsTrue(lines.Line(n).Flying);
            Assert.IsNull(HeliLineSet.OutgrownWarning(lines.Line(n), PadOf, _ => type));

            congested = true;
            long flights = lines.Line(n).Stats.Flights;
            lines.Update(Start + 2 * Day, PadOf, null, 100_000, 5_000, _ => type);
            Assert.IsTrue(lines.Line(n).Flying, "an old line flies on (#1728)");
            Assert.Greater(lines.Line(n).Stats.Flights, flights);
            StringAssert.Contains("congested", HeliLineSet.OutgrownWarning(lines.Line(n), PadOf, _ => type));

            // A new line there is refused, as before.
            HeliPad town = PadOf(1).Value, third = new HeliPad { Id = 3, X = 30_000, Passengers = true };
            Assert.AreEqual(0, lines.Add("single", town, third, type, out reason));
            StringAssert.Contains("congested", reason);
            Assert.AreEqual(reason, lines.Refusal("single", town, third, type), "the tool's preview says the same");
            Assert.IsNull(lines.Refusal("single", b, third, type));
            Assert.AreEqual(1, lines.Count, "asking opens nothing");
            Assert.AreEqual(0, lines.Add("other", town, b, type, out _), "nor another craft of one engine between its pads");

            // What else stops a line still does, and then it warns of nothing.
            lines.Update(Start + 3 * Day, id => id == 2 ? null : PadOf(id), null, 100_000, 5_000, _ => type);
            Assert.IsFalse(lines.Line(n).Flying, "a pad is gone");
            Assert.IsNull(HeliLineSet.OutgrownWarning(lines.Line(n), PadOf, _ => type));

            // As an older save has a line this rule had stopped: it flies again the next day.
            var saved = new HeliLineSet();
            saved.Read(new BinaryReader(new MemoryStream(Bytes(lines.Write))));
            Assert.IsFalse(saved.Line(n).Flying);
            saved.Update(Start + 4 * Day, PadOf, null, 100_000, 5_000, _ => type);
            Assert.IsTrue(saved.Line(n).Flying);
            lines = saved;

            var warn = new AerodromeRules();
            warn.Apply("heliport.class1", "warn");
            AerodromeRules.Set(warn, null);
            lines.Update(Start + 5 * Day, PadOf, null, 100_000, 5_000, _ => type);
            Assert.IsTrue(lines.Line(n).Flying, "where the rules only warn it flies on");
            Assert.IsNull(HeliLineSet.OutgrownWarning(lines.Line(n), PadOf, _ => type), "and a new line may too");

            AerodromeRules.Set(null, null);
            type.Class1 = true;
            lines.Update(Start + 6 * Day, PadOf, null, 100_000, 5_000, _ => type);
            Assert.IsTrue(lines.Line(n).Flying, "a twin-engine craft flies on");
            Assert.IsNull(HeliLineSet.OutgrownWarning(lines.Line(n), PadOf, _ => type));
        }

        [Test]
        public void ThePlayerIsWarnedOnceOfEachLineTheTownClosesInOn()
        {
            var pads = new[] { 0f, 20_000f, 40_000f }.Select((x, i) => new HeliPad { Id = i + 1, X = x, Passengers = true }).ToArray();
            HelicopterServiceType single = Single(), twin = Single();
            twin.Class1 = true;
            HelicopterServiceType TypeOf(string id) => id == "twin" ? twin : single;
            var lines = new HeliLineSet();
            int n = lines.Add("single", pads[0], pads[1], single, out _), other = lines.Add("single", pads[1], pads[2], single, out _);
            Assert.Greater(lines.Add("twin", pads[0], pads[1], twin, out _), 0);
            var book = new HeliportBook();
            int[] Warned(long day, Func<HeliPad, bool> dense)
            {
                Assert.IsTrue(book.RefreshCongested(day, pads, dense));
                HeliPad? PadOf(long id)
                {
                    HeliPad p = pads[id - 1];
                    p.Congested = book.IsCongested(id);
                    return p;
                }

                List<(HeliLine line, HeliPad pad)> found = lines.Outgrown(PadOf, TypeOf, book.IsNewlyCongested);
                foreach ((HeliLine line, HeliPad pad) in found) Assert.IsTrue(line.FromPad == pad.Id || line.ToPad == pad.Id);
                return found.Select(f => f.line.Number).ToArray();
            }

            Assert.IsEmpty(Warned(10, _ => false));
            Assert.AreEqual(new[] { n }, Warned(11, p => p.Id == 1), "not the twin-engine line");
            Assert.IsEmpty(Warned(12, p => p.Id == 1), "once");

            // A loaded game does not say it again: the pads it knew are saved.
            var back = new HeliportBook();
            back.Read(new BinaryReader(new MemoryStream(Bytes(book.Write))));
            Assert.IsFalse(back.IsNewlyCongested(1));
            book = back;
            Assert.IsEmpty(Warned(13, p => p.Id == 1));
            Assert.AreEqual(new[] { other }, Warned(14, p => p.Id <= 2), "the first line has had its warning");
        }

        [Test]
        public void ARooftopOutOfTheTownWarnsOfNothing()
        {
            HelicopterServiceType type = Single();
            var roof = new HeliPad { Id = 1, HeightM = 30f, Passengers = true };
            Assert.IsFalse(HeliportReview.Outgrown(roof, type), "opened before the rule: the roof has not changed");
            Assert.IsNotNull(HeliportReview.Class1Finding(roof, type), "though no new line may");
            roof.Congested = true;
            Assert.IsTrue(HeliportReview.Outgrown(roof, type));
        }

        [Test]
        public void TheCongestedPadsAreSavedAndAnOlderSaveLoads()
        {
            var book = new HeliportBook();
            var plan = new AirportPlan();
            HeliportParts.Add(plan, Pad(), 2);
            book.Add(new Heliport { PresetId = "x", Plan = plan, CostCents = 5 });
            book.RefreshCongested(42, book.Pads(), _ => true);
            byte[] now = Bytes(book.Write);
            var back = new HeliportBook();
            back.Read(new BinaryReader(new MemoryStream(now)), 2);
            Assert.AreEqual(42, back.CongestedDay);
            Assert.AreEqual(book.Pads().Select(p => p.Id), back.Congested);
            Assert.AreEqual(now, Bytes(back.Write));

            // Version 1, as saves before issue #1444 have it: the heliports only.
            byte[] old = Bytes(w =>
            {
                w.Write(2);
                w.Write(1);
                w.Write(1);
                w.Write("x");
                w.Write(5L);
                w.Write(long.MinValue);
                plan.Write(w);
            });
            back.Read(new BinaryReader(new MemoryStream(old)), 1);
            Assert.AreEqual(1, back.Count);
            Assert.AreEqual(2, back.NextNumber);
            Assert.AreEqual(long.MinValue, back.CongestedDay, "asked on the first day it runs");
            Assert.IsEmpty(back.Congested);
            Assert.AreEqual(2, HeliportBook.SaveVersion);
        }

        static byte[] Bytes(Action<BinaryWriter> write)
        {
            var stream = new MemoryStream();
            using (var w = new BinaryWriter(stream, System.Text.Encoding.UTF8, true)) write(w);
            return stream.ToArray();
        }
    }
}
