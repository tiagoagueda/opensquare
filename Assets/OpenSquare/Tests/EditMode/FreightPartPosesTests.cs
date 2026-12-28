using System;
using System.Collections.Generic;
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
    /// <summary>Where the models of a freight terminal stand on the map (#1363, <see cref="FreightPartPoses"/>) and how full they look. Plain .NET.</summary>
    public class FreightPartPosesTests
    {
        [SetUp]
        public void SetUp()
        {
            FreightFixtures.ResetRules();
            RailRules.Current = null;
            PlatformRules.Current = null;
            FreightPlaceRules.Set(FreightFixtures.AllKinds());
        }

        [TearDown]
        public void TearDown() => FreightFixtures.ResetRules();

        static CrossSection Section() => RailSections.FromRail(RailPresets.Compose(RailKind.Heavy, 1, Electrification.None, RailRules.Current, 1435));

        // Along +X: its right is -Z.
        static PlatformTrack Straight() => PlatformTrack.Of(Bezier3.Line(new float3(0f, 5f, 0f), new float3(400f, 5f, 0f)), Section());

        static PartPiece Piece(float across, float along, float up = 0f, bool turn = false) =>
            new PartPiece { Id = "x", Across = across, Up = up, Along = along, Turn = turn, ScaleX = 1f, ScaleY = 2f, ScaleZ = 3f };

        static float2 Forward(in PlacedPiece p) => new float2(math.sin(math.radians(p.Yaw)), math.cos(math.radians(p.Yaw)));

        static float2 RightOf(float2 forward) => new float2(forward.y, -forward.x);

        static void Near(float2 a, float2 b, string what, float within = 0.02f) => Assert.That(math.distance(a, b), Is.LessThan(within), $"{what}: {a} not {b}");

        [TestCase(1)]
        [TestCase(-1)]
        public void APlacesFrontLooksAtItsTrack(int side)
        {
            var placed = new List<PlacedPiece>();
            FreightPartPoses.Beside(Straight(), 100f, 200f, side, 20f, new[] { Piece(0f, 0f, 1.1f), Piece(8f, 0f), Piece(0f, 30f) }, placed);
            Rect2 ground = LoadingPlaceChecks.StretchOf(Straight(), 0.25f, 0.5f, side, 20f);
            Near(placed[0].Position.xz, ground.Centre, "the middle");
            Assert.That(placed[0].Position.y, Is.EqualTo(6.1f).Within(1e-3), "on the track's height, and up");
            Assert.That(math.abs(placed[1].Position.z), Is.LessThan(math.abs(placed[0].Position.z)), "+X is nearer the track");
            Near(placed[1].Position.xz - placed[0].Position.xz, RightOf(Forward(placed[0])) * 8f, "the model's own +X is where its pieces go");
            Near(placed[2].Position.xz - placed[0].Position.xz, Forward(placed[0]) * 30f, "and its +Z");
            Assert.That((placed[0].Scale.x, placed[0].Scale.y, placed[0].Scale.z), Is.EqualTo((1f, 2f, 3f)));
        }

        [Test]
        public void APlaceOnBothSidesStandsOnItsTrack()
        {
            var placed = new List<PlacedPiece>();
            FreightPartPoses.Beside(Straight(), 100f, 200f, 0, 14f, new[] { Piece(0f, 0f), Piece(5f, 10f) }, placed);
            Near(placed[0].Position.xz, new float2(150f, 0f), "the middle");
            Near(placed[1].Position.xz, new float2(160f, -5f), "to the right of the track");
        }

        [Test]
        public void PiecesFollowABend()
        {
            var bent = PlatformTrack.Of(new Bezier3(new float3(0f, 0f, 0f), new float3(130f, 0f, 0f), new float3(250f, 0f, 60f), new float3(330f, 0f, 160f)), Section());
            var pieces = Enumerable.Range(0, 9).Select(i => Piece(9f, -80f + 20f * i)).ToList();
            foreach (int side in new[] { -1, 1 })
            {
                var placed = new List<PlacedPiece>();
                FreightPartPoses.Beside(bent, 60f, 240f, side, 20f, pieces, placed);
                float want = PlatformGeometry.EdgeOffset(bent.Section, side) + 1f;
                foreach (PlacedPiece p in placed)
                {
                    float nearest = Enumerable.Range(0, 2001).Min(i => math.distance(bent.Curve.Position(i / 2000f).xz, p.Position.xz));
                    Assert.That(nearest, Is.EqualTo(want).Within(0.1), "1 m in from the edge all along");
                }

                Assert.That(placed.Select(p => p.Yaw).Distinct().Count(), Is.GreaterThan(5), "each turned with the track");
            }
        }

        [Test]
        public void EveryPlaceStaysOnTheGroundItTakes()
        {
            PlatformTrack track = Straight();
            foreach (LoadingPlaceKind kind in LoadingPlaceKinds.Drawn.Where(k => LoadingPlaceKinds.Host(k) == LoadingHost.Track))
            {
                PlaceRule rule = FreightPlaceRules.Current.Of(kind);
                float length = Math.Max(60f, rule.MinLength), width = rule.Width.Preferred;
                foreach (int side in LoadingPlaceKinds.BothSides(kind) ? new[] { 0 } : new[] { -1, 1 })
                {
                    var pieces = new List<PartPiece>();
                    FreightPartModels.Pieces(kind, length, width, rule.Positions(length), PlaceFlags.None, 1f, pieces);
                    var placed = new List<PlacedPiece>();
                    FreightPartPoses.Beside(track, 100f, 100f + length, side, width, pieces, placed);
                    Rect2 ground = LoadingPlaceChecks.StretchOf(track, 0.25f, (100f + length) / 400f, side, width);
                    foreach (PlacedPiece p in placed) Assert.That(ground.Contains(p.Position.xz, FreightPartModels.MaxReach), $"{kind} on {side}: {p.Id} at {p.Position}");
                }
            }
        }

        [Test]
        public void OnTheGroundTheFrontIsTheRoads()
        {
            var ground = new Rect2(new float2(50f, 60f), math.normalize(new float2(1f, 1f)), new float2(20f, 30f));
            var placed = new List<PlacedPiece>();
            FreightPartPoses.OnGround(ground, false, p => p.x, new[] { Piece(0f, 0f, 1f), Piece(30f, 0f), Piece(0f, 20f, 0f, true) }, placed);
            Near(placed[0].Position.xz, ground.Centre, "the middle");
            Assert.That(placed[0].Position.y, Is.EqualTo(51f).Within(1e-3));
            Near(placed[1].Position.xz, ground.Centre + ground.Forward * 30f, "+X is the front");
            Near(RightOf(Forward(placed[0])), ground.Forward, "and the model looks that way", 1e-3f);
            Near(math.abs(placed[2].Position.xz - ground.Centre), math.abs(ground.Right * 20f), "along the front");
            Near(Forward(placed[2]), -Forward(placed[0]), "turned half round", 1e-3f);
            Assert.That(placed[1].Position.y, Is.Not.EqualTo(placed[0].Position.y - 1f), "each stands on its own ground");

            placed.Clear();
            FreightPartPoses.OnGround(ground, true, p => p.x, new[] { Piece(0f, 0f), Piece(30f, 0f) }, placed);
            Assert.That(placed[1].Position.y, Is.EqualTo(placed[0].Position.y), "a building is level");
        }

        [TestCase(1, 1)]
        [TestCase(2, 1)]
        [TestCase(5, 3)]
        public void AGateIsAsWideAsItsLanes(int lanes, int models)
        {
            Rect2 ground = FreightPartChecks.GateGround(new float2(10f, 10f), new float2(0f, 1f), lanes);
            var placed = new List<PlacedPiece>();
            FreightPartPoses.Gate(ground, lanes, _ => 3f, placed);
            Assert.That(placed.Count, Is.EqualTo(models));
            Assert.That(placed.Sum(p => p.Scale.x * FreightPartModels.Gate.Width), Is.EqualTo(lanes * FreightPartChecks.LaneWidth).Within(1e-3));
            Assert.That(placed.All(p => ground.Contains(p.Position.xz) && Math.Abs(p.Yaw) < 1e-3f && p.Position.y == 3f));
        }

        [Test]
        public void ARampRisesToTheEndOfItsTrack()
        {
            PlatformTrack track = Straight();
            Assert.That(FreightPartPoses.RampLooksAway(track, 0f, 30f, 1), Is.False, "no dead end: as it is");
            foreach (bool atStart in new[] { true, false })
            {
                track.StartDeadEnd = atStart;
                track.EndDeadEnd = !atStart;
                float from = atStart ? 0f : 370f;
                foreach (int side in new[] { -1, 1 })
                {
                    var pieces = new List<PartPiece> { Piece(0f, 0f), Piece(0f, 10f) };
                    if (FreightPartPoses.RampLooksAway(track, from, from + 30f, side)) FreightPartPoses.TurnRound(pieces);
                    var placed = new List<PlacedPiece>();
                    FreightPartPoses.Beside(track, from, from + 30f, side, 6f, pieces, placed);
                    Assert.That(Forward(placed[0]).x, Is.EqualTo(atStart ? -1f : 1f).Within(1e-3), $"start {atStart}, side {side}");
                    Assert.That(math.sign(placed[1].Position.x - placed[0].Position.x), Is.EqualTo(atStart ? -1f : 1f));
                }
            }

            track.StartDeadEnd = track.EndDeadEnd = true;
            Assert.That(FreightPartPoses.RampLooksAway(track, 0f, 30f, -1), Is.True, "the nearer end counts");
            Assert.That(FreightPartPoses.RampLooksAway(track, 370f, 400f, -1), Is.False);
        }

        [Test]
        public void ALorryRampLiesOnTheEndOfItsTrackWithItsHeadAtTheTrain()
        {
            PlatformTrack track = Straight();
            var alone = new List<PlacedPiece>();
            FreightPartPoses.Beside(track, 0f, 30f, 0, 10f, new[] { new PartPiece { ScaleX = 1f, ScaleY = 1f, ScaleZ = 1f } }, alone);
            foreach (bool atStart in new[] { true, false })
            {
                track.StartDeadEnd = atStart;
                track.EndDeadEnd = !atStart;
                float from = atStart ? 0f : 370f;
                var pieces = new List<PartPiece>();
                FreightPartModels.Pieces(LoadingPlaceKind.RollingRoadRamp, 30f, 10f, 1, PlaceFlags.None, 0f, pieces);
                Assert.That(pieces.Count, Is.EqualTo(1));
                FreightPartPoses.InLine(track, from, from + 30f, pieces);
                var placed = new List<PlacedPiece>();
                FreightPartPoses.Beside(track, from, from + 30f, 0, 10f, pieces, placed);
                Assert.That(placed[0].Position.z, Is.EqualTo(alone[0].Position.z).Within(1e-3), "on the track, not beside it");
                Assert.That(placed[0].Position.x, Is.EqualTo(from + 15f).Within(0.1f));
                Assert.That(Forward(placed[0]).x, Is.EqualTo(atStart ? 1f : -1f).Within(1e-3), $"start {atStart}: it rises towards the wagons");
            }
        }

        [Test]
        public void OnlyAWideGantryHasMasts()
        {
            var into = new List<PartPiece>();
            FreightPartPoses.Masts(LoadingPlaceKind.ContainerGantry, 480f, 30f, into);
            Assert.That(into.Count, Is.EqualTo(4));
            Assert.That(into.All(p => p.Across < -13f && Math.Abs(p.Along) < 240f));
            into.Clear();
            FreightPartPoses.Masts(LoadingPlaceKind.ContainerGantry, 480f, 12f, into);
            FreightPartPoses.Masts(LoadingPlaceKind.ContainerPad, 480f, 30f, into);
            Assert.That(into, Is.Empty);
        }

        [Test]
        public void APartLooksAsFullAsItsTerminalIs()
        {
            var uses = new List<TerminalUse>
            {
                new TerminalUse { Stock = StockClass.Box, Kg = 500_000, CapKg = 1_000_000 }, new TerminalUse { Stock = StockClass.Bulk, Kg = 1, CapKg = 1_000_000 },
                new TerminalUse { Stock = StockClass.Vehicles, Kg = 90_000, CapKg = 60_000 }, new TerminalUse { Stock = StockClass.Timber, OnTheWayKg = 5_000, CapKg = 60_000 },
            };
            Assert.That(FreightPartPoses.StoreFill(FreightStorageKind.ContainerStack, TankProduct.None, false, uses), Is.EqualTo(FreightPartPoses.FillSteps / 2));
            Assert.That(FreightPartPoses.StoreFill(FreightStorageKind.Stockpile, TankProduct.None, false, uses), Is.EqualTo(1), "a little shows");
            Assert.That(FreightPartPoses.StoreFill(FreightStorageKind.CarPark, TankProduct.None, false, uses), Is.EqualTo(FreightPartPoses.FillSteps), "over the cap is full");
            Assert.That(FreightPartPoses.StoreFill(FreightStorageKind.LogDeck, TankProduct.None, false, uses), Is.EqualTo(0), "what is on its way is not there");
            Assert.That(FreightPartPoses.PlaceFill(FreightPlaceRules.Current.Of(LoadingPlaceKind.ContainerPad), TankProduct.None, uses), Is.EqualTo(FreightPartPoses.FillSteps / 2));
            Assert.That(FreightPartPoses.PlaceFill(null, TankProduct.None, uses), Is.EqualTo(0));
        }

        [Test]
        public void WhatStandsOnAPlatformStandsOnItsDeck()
        {
            var placed = new List<PlacedPiece> { new PlacedPiece { Id = "a", Position = new float3(1f, 2f, 3f) }, new PlacedPiece { Id = "b", Position = new float3(4f, 5f, 6f) } };
            FreightPartPoses.Raise(placed, 1, 0.55f);
            Assert.That(placed[0].Position.y, Is.EqualTo(2f), "what was placed before stays");
            Assert.That(placed[1].Position.y, Is.EqualTo(5.55f).Within(1e-4f));
            Assert.That(placed[1].Position.x, Is.EqualTo(4f));
        }

        [Test]
        public void OneCountServesEveryTerminal()
        {
            var work = new TerminalModel { Key = 7 };
            work.Stores.Add(new TerminalStore { Kind = FreightStorageKind.Stockpile, CapKg = 50_000 });
            var stock = new TerminalStock();
            stock.AddStock(7, StockClass.Bulk, "coal", 20_000);
            stock.AddOnTheWay(7, StockClass.Bulk, "coal", 5_000);
            stock.AddStock(8, StockClass.Box, "toys", 9_000);
            var uses = new List<TerminalUse>();
            TerminalRooms.Uses(work, stock, uses);
            TerminalUse bulk = uses.Single();
            Assert.That((bulk.Stock, bulk.Kg, bulk.OnTheWayKg, bulk.CapKg), Is.EqualTo((StockClass.Bulk, 20_000L, 5_000L, 50_000L)));
        }
    }
}
