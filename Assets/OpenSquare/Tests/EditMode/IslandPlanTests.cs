using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Transit;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Island platforms and spreading tracks (#1397, plan I1, A11): the far face seen across from the near one, the gap
    /// between the edges, each face judged with the island's widths, the tracks moved apart with reverse curves no
    /// tighter than the line's radius, the cost, and the refusals (no room before a junction or the end, curves too
    /// tight, other track in the way, tracks not side by side). Plain .NET.
    /// </summary>
    public class IslandPlanTests
    {
        static readonly PlatformRules Rules = PlatformRules.Default();

        static CrossSection Single(RailKind kind = RailKind.Heavy, float speedKmh = 100f)
        {
            CrossSection section = RailSections.FromRail(RailPresets.Compose(kind, 1, Electrification.None, RailRules.Current, 1435));
            section.SpeedLimit = speedKmh / 3.6f;
            return section;
        }

        /// <summary>A straight single track along +x at <paramref name="z"/> (its right is −z), <paramref name="length"/> long.</summary>
        static PlatformTrack Track(float z, float length = 600f, bool reversed = false, float skew = 0f)
        {
            var a = new float3(0f, 0f, z);
            var d = new float3(length, 0f, z + skew);
            return PlatformTrack.Of(reversed ? Bezier3.Line(d, a) : Bezier3.Line(a, d), Single());
        }

        static float Edge => PlatformGeometry.EdgeOffset(Single(), 1);

        [Test]
        public void AReverseCurveIsAsLongAsItsRadiusAndShiftNeed()
        {
            Assert.That(TrackSpread.CurveLengthFor(1.5f, 400f), Is.EqualTo(math.sqrt(6f * 400f * 1.5f)).Within(1e-3f));
            Assert.That(TrackSpread.CurveLengthFor(-1.5f, 400f), Is.EqualTo(TrackSpread.CurveLengthFor(1.5f, 400f)), "either way");

            TrackSpread spread = TrackSpread.Plan(Track(0f), 250f, 350f, 2f, 400f);
            Assert.That(spread.Fits, Is.True, spread.Refusal);
            Assert.That(spread.Pieces, Has.Count.EqualTo(3));
            Assert.That(spread.CurveLength, Is.EqualTo(TrackSpread.CurveLengthFor(2f, 400f)).Within(1e-3f), "straight track: no lengthening");
            Assert.That(RailSections.MinRadius(spread.Pieces[0], 64), Is.GreaterThanOrEqualTo(400f * 0.97f));
            Assert.That(RailSections.MinRadius(spread.Pieces[2], 64), Is.GreaterThanOrEqualTo(400f * 0.97f));

            // Out from the old line, along the island 2 m to the right (−z here), back onto it.
            Assert.That(spread.Pieces[0].A.z, Is.EqualTo(0f).Within(1e-3f));
            Assert.That(spread.Pieces[0].A.x, Is.EqualTo(250f - spread.CurveLength).Within(0.05f));
            Assert.That(spread.Pieces[1].A.z, Is.EqualTo(-2f).Within(1e-3f));
            Assert.That(spread.Pieces[1].D.z, Is.EqualTo(-2f).Within(1e-3f));
            Assert.That(spread.Pieces[2].D.z, Is.EqualTo(0f).Within(1e-3f));
            Assert.That(spread.Pieces[2].D.x, Is.EqualTo(350f + spread.CurveLength).Within(0.05f));
            Assert.That(spread.NewLength, Is.GreaterThan(100f + 2f * spread.CurveLength - 0.5f));
            Assert.That(spread.Cents, Is.EqualTo(StationPricing.SpreadTrackCents(spread.NewLength, RailKind.Heavy, 1)));
            Assert.That(spread.Cents, Is.GreaterThan(0));
        }

        [Test]
        public void OnCurvedTrackTheCurvesAreLengthenedUntilWideEnough()
        {
            // A gentle bend of 1 500 m: the S-bends add to it, so they come out longer than on straight track.
            const float R = 1500f, K = 0.5522847f;
            var c = new float3(R, 0f, 0f);
            var quarter = new Bezier3(c + new float3(-R, 0f, 0f), c + new float3(-R, 0f, R * K), c + new float3(-R * K, 0f, R), c + new float3(0f, 0f, R));
            var track = PlatformTrack.Of(quarter, Single());
            TrackSpread spread = TrackSpread.Plan(track, 900f, 1100f, -3f, 600f);
            Assert.That(spread.Fits, Is.True, spread.Refusal);
            Assert.That(RailSections.MinRadius(spread.Pieces[0], 64), Is.GreaterThanOrEqualTo(600f * 0.97f));
            Assert.That(RailSections.MinRadius(spread.Pieces[2], 64), Is.GreaterThanOrEqualTo(600f * 0.97f));
            Assert.That(spread.CurveLength, Is.GreaterThanOrEqualTo(TrackSpread.CurveLengthFor(3f, 600f) - 1e-3f));
            float3 mid = spread.Pieces[1].Position(0.5f);
            Assert.That(math.distance(mid.xz, c.xz), Is.EqualTo(R + 3f).Within(0.1f), "moved 3 m to the left: out of the bend");
        }

        [Test]
        public void TheCurvesTakeTheLinesOwnRadius()
        {
            float r100 = TrackSpread.RadiusFor(Single(speedKmh: 100f)), r160 = TrackSpread.RadiusFor(Single(speedKmh: 160f));
            Assert.That(r100, Is.EqualTo(RailRules.Current.MinCurveRadius(RailKind.Heavy, 100f / 3.6f, 1435)).Within(0.01f));
            Assert.That(r160, Is.GreaterThan(r100), "a faster line needs longer curves");
        }

        [Test]
        public void TracksTooCloseAreMovedApartByHalfEach()
        {
            // Two single tracks 4 m apart: the gap between the edges is 4 − 2 × 1.7 m.
            PlatformTrack near = Track(0f), far = Track(-4f);
            IslandPlan plan = IslandPlan.Check(near, 250f, 350f, 1, far, 6.5f, default, Rules);
            Assert.That(plan.GapMin, Is.EqualTo(4f - 2f * Edge).Within(0.01f));
            Assert.That(plan.Allowed, Is.True, plan.Reason);
            Assert.That(plan.Spreads, Is.True);
            Assert.That(plan.Width, Is.EqualTo(6.5f).Within(1e-3f));
            Assert.That(plan.FaceWidth, Is.EqualTo(3.25f).Within(1e-3f));

            // Each track moves away from the island by half the shortfall.
            float half = (6.5f - plan.GapMin) * 0.5f;
            Assert.That(plan.NearSpread.Shift, Is.EqualTo(-half).Within(1e-3f), "the near track (island on its right) moves left");
            Assert.That(plan.FarSpread.Shift, Is.EqualTo(half).Within(1e-3f), "the far track (island on its left) moves right");
            Assert.That(plan.NearSpread.Pieces[1].A.z, Is.EqualTo(half).Within(0.01f));
            Assert.That(plan.FarSpread.Pieces[1].A.z, Is.EqualTo(-4f - half).Within(0.01f));
            Assert.That(plan.SpreadCents, Is.EqualTo(plan.NearSpread.Cents + plan.FarSpread.Cents));

            // The far face stands on the far track's left, along the same stretch.
            Assert.That(plan.FarSide, Is.EqualTo(-1));
            Assert.That(plan.FarFrom, Is.EqualTo(250f).Within(0.1f));
            Assert.That(plan.FarTo, Is.EqualTo(350f).Within(0.1f));
            Assert.That(plan.Near.Width, Is.EqualTo(3.25f).Within(1e-3f));
            Assert.That(plan.Far.Side, Is.EqualTo(-1));
        }

        [Test]
        public void TheFarFaceFollowsTheFarTracksOwnDirection()
        {
            IslandPlan plan = IslandPlan.Check(Track(0f), 250f, 350f, 1, Track(-4f, reversed: true), 6.5f, default, Rules);
            Assert.That(plan.Allowed, Is.True, plan.Reason);
            Assert.That(plan.FarSide, Is.EqualTo(1), "run the other way, the island is on its right");
            Assert.That(plan.FarFrom, Is.EqualTo(250f).Within(0.1f));
            Assert.That(plan.FarTo, Is.EqualTo(350f).Within(0.1f));
            Assert.That(plan.FarSpread.Pieces[1].A.z, Is.LessThan(-4f), "still moved away from the island");
        }

        [Test]
        public void TracksFarEnoughApartStayWhereTheyAre()
        {
            IslandPlan plan = IslandPlan.Check(Track(0f), 250f, 350f, 1, Track(-10f), 6f, default, Rules);
            Assert.That(plan.Allowed, Is.True, plan.Reason);
            Assert.That(plan.Spreads, Is.False);
            Assert.That(plan.Width, Is.EqualTo(10f - 2f * Edge).Within(0.01f), "the island fills the gap");
            Assert.That(plan.SpreadCents, Is.Zero);
        }

        [Test]
        public void EachFaceIsJudgedWithTheIslandsWidths()
        {
            // Too narrow an island: the island's limit, not the side platform's, refuses it.
            Limit island = Rules.WidthLimit(PlatformKind.Heavy, island: true, 100f);
            IslandPlan narrow = IslandPlan.Check(Track(0f), 250f, 350f, 1, Track(-4f), island.Hard - 0.4f, default, Rules);
            Assert.That(narrow.Allowed, Is.False);
            Assert.That(narrow.Near.Refusal?.Check, Is.EqualTo(PlatformCheck.Width));
            Assert.That(narrow.Refusal, Is.EqualTo(PlatformPlan.TooNarrow));

            // A face alone: twice its width is judged against the island's limits.
            var options = new PlatformOptions { Island = true };
            PlatformPlan face = PlatformPlan.Check(Track(0f), 250f, 350f, 1, island.Hard * 0.5f + 0.05f, options, Rules);
            Assert.That(face.Judgements.Any(j => j.Check == PlatformCheck.Width && j.Judgement.IsRefused), Is.False);
            PlatformPlan side = PlatformPlan.Check(Track(0f), 250f, 350f, 1, island.Hard * 0.5f + 0.05f, default, Rules);
            Assert.That(side.Judgements.Any(j => j.Check == PlatformCheck.Width), Is.True, "the same width alone is judged as a side platform");

            Assert.That(PlatformPlan.WidthAtSpeed(PlatformKind.Heavy, island.Hard * 0.5f + 0.05f, 100f, false, island: true, Rules).IsRefused, Is.False);
            Assert.That(PlatformPlan.WidthAtSpeed(PlatformKind.Heavy, island.Hard * 0.5f - 0.2f, 100f, false, island: true, Rules).IsRefused, Is.True);
        }

        [Test]
        public void NoRoomBeforeTheEndOrAJunctionIsRefused()
        {
            IslandPlan nearEnd = IslandPlan.Check(Track(0f), 20f, 120f, 1, Track(-4f), 6.5f, default, Rules);
            Assert.That(nearEnd.Allowed, Is.False);
            Assert.That(nearEnd.Refusal, Is.EqualTo(TrackSpread.NoRoom));
            Assert.That(nearEnd.NearSpread, Is.Not.Null, "the curves are still shown");

            PlatformTrack junction = Track(0f);
            junction.StartJunction = true;
            junction.StartClear = 150f;
            PlatformTrack farJunction = Track(-4f);
            farJunction.StartJunction = true;
            farJunction.StartClear = 150f;
            IslandPlan atJunction = IslandPlan.Check(junction, 200f, 300f, 1, farJunction, 6.5f, default, Rules);
            Assert.That(atJunction.Refusal, Is.EqualTo(TrackSpread.NoRoom));
            IslandPlan clear = IslandPlan.Check(junction, 300f, 400f, 1, farJunction, 6.5f, default, Rules);
            Assert.That(clear.Allowed, Is.True, clear.Reason);
        }

        [Test]
        public void WhereOneTrackCannotMoveTheOtherMovesAllTheWay()
        {
            // A third track 6 m beyond the near one: moving the near track towards it by half the shortfall leaves less than the track spacing.
            var third = new SpreadObstacle
            {
                Kind = SpreadObstacleKind.Track, Points = new List<float2> { new float2(0f, 6f), new float2(600f, 6f) },
                Clear = RailRules.Current.Kind(RailKind.Heavy).TrackSpacing,
            };
            void Site(TrackSpread spread, bool isNear)
            {
                if (isNear) spread.CheckObstacles(new[] { third });
            }

            IslandPlan plan = IslandPlan.Check(Track(0f), 250f, 350f, 1, Track(-4f), 8f, default, Rules, Site);
            Assert.That(plan.Allowed, Is.True, plan.Reason);
            Assert.That(plan.NearSpread, Is.Null, "the near track stays");
            Assert.That(plan.FarSpread.Shift, Is.EqualTo(8f - plan.GapMin).Within(1e-3f), "the far track moves the whole way (to its right)");

            // Both blocked: refused with the reason.
            void Both(TrackSpread spread, bool isNear) => spread.CheckObstacles(new[] { third, new SpreadObstacle
            {
                Kind = SpreadObstacleKind.Structure, Area = true, Clear = 2f,
                Points = new List<float2> { new float2(280f, -9f), new float2(320f, -9f), new float2(320f, -20f), new float2(280f, -20f) },
            } });
            IslandPlan blocked = IslandPlan.Check(Track(0f), 250f, 350f, 1, Track(-4f), 8f, default, Rules, Both);
            Assert.That(blocked.Allowed, Is.False);
            Assert.That(blocked.Refusal, Is.EqualTo(TrackSpread.TrackInTheWay));
        }

        [Test]
        public void TheSiteMayRefuseAMove()
        {
            IslandPlan plan = IslandPlan.Check(Track(0f), 250f, 350f, 1, Track(-4f), 6.5f, default, Rules, (s, _) => s.Refuse(TrackSpread.OnStructure));
            Assert.That(plan.Allowed, Is.False);
            Assert.That(plan.Refusal, Is.EqualTo(TrackSpread.OnStructure));
        }

        [Test]
        public void TracksNotSideBySideAreRefused()
        {
            IslandPlan skewed = IslandPlan.Check(Track(0f), 200f, 400f, 1, Track(-4f, skew: -12f), 6.5f, default, Rules);
            Assert.That(skewed.Refusal, Is.EqualTo(IslandPlan.NotParallel));

            PlatformTrack same = Track(0f);
            Assert.That(IslandPlan.Check(same, 200f, 300f, 1, same, 6.5f, default, Rules).Refusal, Is.EqualTo(IslandPlan.NoSecondTrack));
            Assert.That(IslandPlan.Check(same, 200f, 300f, 1, null, 6.5f, default, Rules).Refusal, Is.EqualTo(IslandPlan.NoSecondTrack), "no track across");
        }

        [Test]
        public void ALineCallsAtTheFaceOnTheTrackItKeepsTo()
        {
            // The island on the segment's right: its track is left of the island, which a train keeping left uses going forward.
            Assert.That(LineCalls.OnRunningSide(1, forward: true, keepRight: true), Is.False);
            Assert.That(LineCalls.OnRunningSide(1, forward: true, keepRight: false), Is.True);
            Assert.That(LineCalls.OnRunningSide(1, forward: false, keepRight: true), Is.True);
            Assert.That(LineCalls.OnRunningSide(-1, forward: true, keepRight: true), Is.True);

            // Of the two faces the one on the running side is picked, though the other is freer.
            var needs = new CallNeeds { Kind = PlatformKind.Heavy, TrainMetres = 80f };
            var faces = new List<CallPlatform>
            {
                new CallPlatform { Id = 1, Kind = PlatformKind.Heavy, Length = 120f, OnRoute = true, OtherLines = 0, AsLineKind = Judgement.Ok },
                new CallPlatform { Id = 2, Kind = PlatformKind.Heavy, Length = 120f, OnRoute = true, OtherLines = 2, AsLineKind = Judgement.Ok, RunningSide = true },
            };
            Assert.That(LineCalls.Choose(faces, needs, 0, 0, out _, Rules), Is.EqualTo(1));
            faces[1] = new CallPlatform { Id = 2, Kind = PlatformKind.Heavy, Length = 120f, OnRoute = true, OtherLines = 2, AsLineKind = Judgement.Ok };
            Assert.That(LineCalls.Choose(faces, needs, 0, 0, out _, Rules), Is.EqualTo(0), "no island: the freer as before");
        }

        [Test]
        public void TracksOfTwoKindsAreRefusedForNow()
        {
            PlatformTrack near = Track(0f);
            PlatformTrack far = PlatformTrack.Of(Bezier3.Line(new float3(0f, 0f, -12f), new float3(600f, 0f, -12f)), Single(RailKind.Metro));
            IslandPlan plan = IslandPlan.Check(near, 200f, 320f, -1, far, 8f, rules: Rules);
            Assert.That(plan.Allowed, Is.False);
            Assert.That(plan.Reason, Is.EqualTo(IslandPlan.MixedKinds));
        }

        [Test]
        public void APartOnAnIslandKeepsClearOfBothEdges()
        {
            var side = new PartPlatform { Kind = PlatformKind.Heavy, From = 10f, To = 170f, Width = 6f, HeightMm = 760, SpeedKmh = 100f };
            PartPlatform island = side;
            island.Island = true;
            var stairs = new PartSpot { Kind = StationPartKind.Stairs, From = 50f, To = 70f, FromEdge = 4.0f, Width = 1.9f };
            Assert.That(StationPartChecks.CheckOnPlatform(side, stairs, rules: Rules).Allowed, Is.True, "a side platform's back is a wall");
            Assert.That(StationPartChecks.CheckOnPlatform(island, stairs, rules: Rules).Allowed, Is.False, "an island's far edge has trains too");
            stairs.FromEdge = 2.05f;
            Assert.That(StationPartChecks.CheckOnPlatform(island, stairs, rules: Rules).Allowed, Is.True, "down the middle");
        }

        static PlatformTrack Double(float speedKmh = 100f)
        {
            CrossSection section = RailSections.FromRail(RailPresets.Compose(RailKind.Heavy, 2, Electrification.None, RailRules.Current, 1435));
            section.SpeedLimit = speedKmh / 3.6f;
            return PlatformTrack.Of(Bezier3.Line(new float3(0f, 0f, 0f), new float3(600f, 0f, 0f)), section);
        }

        [Test]
        public void ADoubleTrackIsSplitIntoTwoSingleTracksOfTheSameKind()
        {
            PlatformTrack track = Double();
            float2? offsets = TrackSplit.TrackOffsets(track.Section);
            Assert.That(offsets.HasValue, Is.True);
            Assert.That(offsets.Value.x, Is.LessThan(0f));
            Assert.That(offsets.Value.y, Is.GreaterThan(0f));
            Assert.That(TrackSplit.TrackOffsets(Single()), Is.Null, "one track: nothing to split");

            CrossSection single = TrackSplit.SectionWith(track.Section, 1);
            Assert.That(TrackSpread.TracksOf(single), Is.EqualTo(1));
            Assert.That(RailSections.RailOf(single).Kind, Is.EqualTo(RailKind.Heavy));
            Assert.That(RailSections.RailOf(single).GaugeMm, Is.EqualTo(1435));
            Assert.That(single.SpeedLimit, Is.EqualTo(track.Section.SpeedLimit).Within(1e-4f));
            Assert.That(TrackSpread.TracksOf(TrackSplit.SectionWith(single, 2)), Is.EqualTo(2), "and back to double");
        }

        [Test]
        public void EachTrackOfASplitDoubleTrackKeepsItsDirection()
        {
            CrossSection twin = Double().Section;
            List<TrackDirection> ways = TrackSplit.TrackDirections(twin);
            Assert.That(ways, Is.EqualTo(new[] { TrackDirection.Backward, TrackDirection.Forward }), "left track first, one way each");

            CrossSection left = TrackSplit.SectionWith(twin, 1, new[] { ways[0] });
            CrossSection right = TrackSplit.SectionWith(twin, 1, new[] { ways[1] });
            Assert.That(TrackSplit.TrackDirections(left), Is.EqualTo(new[] { TrackDirection.Backward }));
            Assert.That(TrackSplit.TrackDirections(right), Is.EqualTo(new[] { TrackDirection.Forward }));
            Assert.That(TrackSplit.TrackDirections(TrackSplit.SectionWith(twin, 1)), Is.EqualTo(new[] { TrackDirection.Both }),
                "without directions a single track is two-way, as the preset");
            Assert.That(TrackSplit.TrackDirections(TrackSplit.SectionWith(left, 2, new[] { TrackDirection.Backward, TrackDirection.Forward })),
                Is.EqualTo(ways), "and back to the double track as it was");

            CrossSection twoWay = TrackSplit.SectionWith(twin, 2, new[] { TrackDirection.Both, TrackDirection.Both });
            Assert.That(TrackSplit.TrackDirections(twoWay), Is.EqualTo(new[] { TrackDirection.Both, TrackDirection.Both }));
            List<TrackDirection> both = TrackSplit.TrackDirections(twoWay);
            Assert.That(TrackSplit.TrackDirections(TrackSplit.SectionWith(twoWay, 1, new[] { both[1] })), Is.EqualTo(new[] { TrackDirection.Both }),
                "a two-way double track's tracks stay two-way");

            Assert.That(TrackSplit.Reversed(TrackDirection.Forward), Is.EqualTo(TrackDirection.Backward));
            Assert.That(TrackSplit.Reversed(TrackDirection.Both), Is.EqualTo(TrackDirection.Both));
            Assert.That(TrackSplit.TrackDirections(TrackSplit.SectionWith(twin, 1, new[] { TrackDirection.Forward, TrackDirection.Forward })),
                Is.EqualTo(new[] { TrackDirection.Both }), "a list of another length leaves the preset's");
        }

        [Test]
        public void TracksSplitForAnIslandKeepWhatThePlayerSetOnThem()
        {
            // #1545: a 60 km/h restriction, walls on both sides and a water main under the double track.
            CrossSection twin = TrackRestrictions.Signed(Double().Section, 60f);
            twin.NoiseWalls = NoiseWallSides.Left | NoiseWallSides.Right;
            twin.NoiseWallHeight = 4f;
            twin.Modules.Add(new UndergroundModule { Kind = UtilityKind.Water, Rating = 200, Offset = 1f, Depth = 2f });

            CrossSection right = TrackSplit.Half(twin, right: true), left = TrackSplit.Half(twin, right: false);
            Assert.That(TrackRestrictions.Of(right), Is.EqualTo(60));
            Assert.That(TrackRestrictions.Of(left), Is.EqualTo(60));
            Assert.That(right.SpeedLimit, Is.EqualTo(twin.SpeedLimit).Within(1e-4f), "the line speed under it as built");
            Assert.That(TrackSplit.TrackDirections(right), Is.EqualTo(new[] { TrackDirection.Forward }));
            Assert.That(right.NoiseWalls, Is.EqualTo(NoiseWallSides.Right), "each its own outer wall");
            Assert.That(left.NoiseWalls, Is.EqualTo(NoiseWallSides.Left));
            Assert.That(left.NoiseWallHeight, Is.EqualTo(4f));
            Assert.That(right.Modules.Count, Is.EqualTo(1), "the main runs on, once");
            Assert.That(left.Modules, Is.Empty);
            Assert.That(right.Validate(), Is.Empty);

            CrossSection back = TrackSplit.Twin(TrackRestrictions.Signed(left, 50f), right);
            Assert.That(TrackSpread.TracksOf(back), Is.EqualTo(2));
            Assert.That(TrackSplit.TrackDirections(back), Is.EqualTo(TrackSplit.TrackDirections(twin)));
            Assert.That(TrackRestrictions.Of(back), Is.EqualTo(50), "the lower of the two");
            Assert.That(back.NoiseWalls, Is.EqualTo(twin.NoiseWalls));
            Assert.That(back.Modules.Count, Is.EqualTo(1));
            Assert.That(back.Validate(), Is.Empty);
            Assert.That(TrackSplit.Half(Single(), right: true), Is.Null, "one track: no half of it");
        }

        [Test]
        public void AnIslandOnADoubleTrackPartsItsTracksAtTheSamePoints()
        {
            PlatformTrack track = Double();
            IslandPlan plan = IslandPlan.CheckSplit(track, 250f, 370f, 8f, rules: Rules);
            Assert.That(plan.Allowed, Is.True, plan.Reason);
            Assert.That(plan.Split, Is.True);
            Assert.That(plan.NearSpread.Shift, Is.GreaterThan(0f), "the near face's track is the right-hand one");
            Assert.That(plan.FarSpread.Shift, Is.LessThan(0f));
            Assert.That(plan.NearSpread.MoveFrom, Is.EqualTo(plan.FarSpread.MoveFrom).Within(1e-3f), "they part at one point");
            Assert.That(plan.NearSpread.MoveTo, Is.EqualTo(plan.FarSpread.MoveTo).Within(1e-3f), "and meet at one");
            Assert.That(plan.Near.Side, Is.EqualTo(-1));
            Assert.That(plan.Far.Side, Is.EqualTo(1));
            Assert.That(plan.Width, Is.EqualTo(8f).Within(1e-4f));

            CrossSection single = plan.NearSpread.Pieces.Count > 0 ? TrackSplit.SectionWith(track.Section, 1) : null;
            float edges = PlatformGeometry.EdgeOffset(single, -1) + PlatformGeometry.EdgeOffset(single, 1);
            Assert.That(plan.NearSpread.Shift - plan.FarSpread.Shift - edges, Is.EqualTo(8f).Within(0.05f), "edge to edge as wide as asked");
            Assert.That(plan.NearSpread.Pieces[0].A.z, Is.EqualTo(0f).Within(1e-3f), "each leaves the double track's centre line");
            Assert.That(plan.SpreadCents, Is.GreaterThan(0));
        }

        [Test]
        public void ASplitNeedsRoomAndTwoTracks()
        {
            Assert.That(IslandPlan.CheckSplit(Double(), 5f, 120f, 8f, rules: Rules).Refusal, Is.EqualTo(TrackSpread.NoRoom));
            Assert.That(IslandPlan.CheckSplit(Track(0f), 250f, 370f, 8f, rules: Rules).Refusal, Is.EqualTo(TrackSplit.NotDouble));
            bool blocked = false;
            IslandPlan refused = IslandPlan.CheckSplit(Double(), 250f, 370f, 8f, rules: Rules, site: (sp, right) =>
            {
                blocked = true;
                sp.Refuse(TrackSpread.OnStructure);
            });
            Assert.That(blocked, Is.True);
            Assert.That(refused.Refusal, Is.EqualTo(TrackSpread.OnStructure));
        }

        [Test]
        public void AnIslandStartsAtTheKindsPreferredIslandWidth()
        {
            Limit island = Rules.WidthLimit(PlatformKind.Metro, island: true);
            Assert.That(IslandPlan.StartWidth(PlatformKind.Metro, 0f, false, Rules), Is.EqualTo(PlatformDrawing.SnapWidth(island.Preferred)).Within(1e-3f));
            Assert.That(IslandPlan.StartWidth(PlatformKind.Metro, 0f, false, Rules), Is.GreaterThan(PlatformDrawing.StartWidth(PlatformKind.Metro, 0f, false, Rules)));
        }
    }
}
