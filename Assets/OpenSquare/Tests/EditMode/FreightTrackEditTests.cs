using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Notifications;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Zoning;
using OpenSquare.Simulation.Freight;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// What the track editor does to freight loading places (#1363): a split and a join carry them over, their track is not
    /// removed or made something else under them, and nothing joins or crosses there on the level.
    /// </summary>
    public class FreightTrackEditTests
    {
        const float TrackLength = 600f;

        World m_World;
        EntityManager Em => m_World.EntityManager;

        [SetUp]
        public void SetUp()
        {
            m_World = new World("freight track edits");
            FreightFixtures.ResetRules();
        }

        [TearDown]
        public void TearDown() => m_World.Dispose();

        static CrossSection Rail(Electrification power = Electrification.None, RailKind kind = RailKind.Heavy)
        {
            CrossSection section = RoadPresets.Get(RailPresets.Compose(kind, 1, power, RailRules.Current).Id).Clone();
            if (kind == RailKind.Heavy) section.SpeedLimit = 40f / 3.6f;
            return section;
        }

        Entity Track(float z = 0f, float from = 0f, float to = TrackLength)
        {
            Assert.That(RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(from, 0f, z), new float3(to, 0f, z)), Rail(), TerraformContext.ScenarioEditor, out _), Is.GreaterThan(0));
            return Segment((from + to) * 0.5f, z);
        }

        Entity Segment(float x, float z = 0f) => RoadNetworkEditor.FindSegment(Em, new float3(x, 0f, z), RoadSpec.SnapRadius, out _);

        /// <summary>A container pad on the +z side.</summary>
        Entity Pad(Entity segment, float from = 300f, float to = 450f)
        {
            var request = new LoadingPlaceRequest { Kind = LoadingPlaceKind.ContainerPad, Host = LoadingHost.Track, From = from, To = to, Side = -1, Width = 20f };
            LoadingPlacePlan plan = FreightQueries.Check(Em, segment, request);
            Assert.That(plan.Allowed, Is.True, plan.Reason);
            return FreightEditor.AddPlace(Em, segment, plan, 1_000_01, 1_100_01);
        }

        LoadingPlace P(Entity e) => Em.GetComponentData<LoadingPlace>(e);

        [Test]
        public void ASplitAwayFromThePlaceMovesItToItsPiece()
        {
            Entity segment = Track();
            Entity place = Pad(segment);
            Assert.That(RoadNetworkEditor.NodeAt(Em, new float3(60f, 0f, 0f), 1f), Is.Not.EqualTo(Entity.Null));
            Assert.That(Em.Exists(segment), Is.False, "the track was split");
            LoadingPlace p = P(place);
            Assert.That(p.Segment, Is.EqualTo(Segment(375f)));
            Assert.That(p.From, Is.EqualTo(240f).Within(0.5f));
            Assert.That(p.To, Is.EqualTo(390f).Within(0.5f));
            Assert.That(FreightQueries.RoleOf(Em, Segment(30f)), Is.EqualTo(FreightTrackRole.Loading), "both pieces keep the role");
            Assert.That(FreightQueries.RoleOf(Em, Segment(375f)), Is.EqualTo(FreightTrackRole.Loading));
        }

        [Test]
        public void APlaceCutInTwoKeepsItsLengthWorthAndPositions()
        {
            Entity segment = Track();
            Entity place = Pad(segment, 200f, 500f);
            int positions = FreightPlaceRules.Current.Of(LoadingPlaceKind.ContainerPad).Positions(300f);
            Entity left = Track(300f, 0f, 375f), right = Track(300f, 400f, 625f);
            FreightTaken taken = FreightEditor.TakeFrom(Em, segment);
            FreightEditor.CarryOverSplit(Em, taken, 375f, TrackLength, left, 375f, right, 225f);

            List<Entity> pieces = FreightQueries.All<LoadingPlace>(Em);
            Assert.That(pieces.Count, Is.EqualTo(2));
            Assert.That(pieces, Has.Member(place), "the first keeps its id");
            LoadingPlace a = P(pieces[0]), b = P(pieces[1]);
            Assert.That(a.Segment, Is.EqualTo(left));
            Assert.That(b.Segment, Is.EqualTo(right));
            Assert.That(a.To - a.From + b.To - b.From, Is.EqualTo(300f).Within(0.02f));
            Assert.That(b.From, Is.EqualTo(0f).Within(0.01f));
            Assert.That(a.ValueCents + b.ValueCents, Is.EqualTo(1_000_01));
            Assert.That(a.PaidCents + b.PaidCents, Is.EqualTo(1_100_01));
            Assert.That(a.Positions + b.Positions, Is.EqualTo(positions));
            Assert.That(a.Terminal, Is.EqualTo(b.Terminal));
            Assert.That(FreightQueries.All<FreightTerminal>(Em).Count, Is.EqualTo(1));
        }

        [Test]
        public void WhoFollowsTheTerminalsHearsOnlyOfTheirOwnTracks()
        {
            uint roads = uint.MaxValue, transport = uint.MaxValue;
            int terminals = -1;
            ulong tracks = 0;
            int Follow()
            {
                FreightTerminalSystem.Follow(Em, ref roads, ref transport, ref terminals, ref tracks);
                return FreightQueries.Version;
            }

            Pad(Track());
            int seen = Follow();
            Assert.That(Follow(), Is.EqualTo(seen), "nothing changed");
            Track(2_000f);
            Assert.That(Follow(), Is.EqualTo(seen), "a track elsewhere is not its own");
            Assert.That(RoadNetworkEditor.NodeAt(Em, new float3(60f, 0f, 0f), 1f), Is.Not.EqualTo(Entity.Null));
            int cut = Follow();
            Assert.That(cut, Is.GreaterThan(seen), "its track is in two pieces");
            Assert.That(Follow(), Is.EqualTo(cut));
        }

        [Test]
        public void TrainsStopOnTheTrackOfTheFirstPlace()
        {
            Pad(Track());
            Pad(Track(30f), 100f, 250f);
            Assert.That(FreightQueries.TryModel(Em, FreightQueries.All<FreightTerminal>(Em)[0], out TerminalModel model), Is.True);
            Assert.That(model.HasStop, Is.True);
            Assert.That(model.StopX, Is.EqualTo(375f).Within(0.1f));
            Assert.That(model.StopZ, Is.EqualTo(0f).Within(0.1f), "on the rails, not in the middle of the pad");
        }

        [Test]
        public void NoTrackRunsOnFromTheEndALorryRampStandsAt()
        {
            Entity segment = Track();
            RoadSegment data = Em.GetComponentData<RoadSegment>(segment);
            Assert.That(FreightGuard.NodeRefusal(Em, data.End), Is.Null, "a free end");
            var request = new LoadingPlaceRequest { Kind = LoadingPlaceKind.RollingRoadRamp, Host = LoadingHost.Track, From = TrackLength - 30f, To = TrackLength, Side = -1,
                Width = FreightPlaceRules.Current.Of(LoadingPlaceKind.RollingRoadRamp).Width.Preferred };
            LoadingPlacePlan plan = FreightQueries.Check(Em, segment, request);
            Assert.That(plan.Allowed, Is.True, plan.Reason);
            FreightEditor.AddPlace(Em, segment, plan, 1_000_00, 1_000_00);
            Assert.That(FreightGuard.NodeRefusal(Em, data.End), Is.EqualTo(FreightGuard.TrackEndsAtRamp));
            Assert.That(FreightGuard.NodeRefusal(Em, data.Start), Is.Null, "the line joins at the other end");
        }

        [Test]
        public void ARampDoesNotComeBackWhereTheTrackGoesOnNow()
        {
            Entity segment = Track();
            var request = new LoadingPlaceRequest { Kind = LoadingPlaceKind.RollingRoadRamp, Host = LoadingHost.Track, From = TrackLength - 30f, To = TrackLength, Side = -1,
                Width = FreightPlaceRules.Current.Of(LoadingPlaceKind.RollingRoadRamp).Width.Preferred };
            LoadingPlacePlan plan = FreightQueries.Check(Em, segment, request);
            Assert.That(plan.Allowed, Is.True, plan.Reason);
            Entity ramp = FreightEditor.AddPlace(Em, segment, plan, 1_000_00, 1_000_00);
            FreightTerminalState taken = FreightRecords.Taken(Em, ramp, out TransportFacility yard);
            FreightEditor.Remove(Em, ramp);
            Assert.That(FreightRecords.PutBack(Em, taken, yard, out string reason), Is.True, reason);
            FreightEditor.Remove(Em, FreightQueries.All<LoadingPlace>(Em)[0]);

            Track(0f, TrackLength, 900f);
            Assert.That(Em.Exists(segment), Is.True, "the ramp's track is as it was, but for its end");
            Assert.That(FreightRecords.PutBack(Em, taken, yard, out reason), Is.False);
            Assert.That(reason, Is.EqualTo(LoadingPlaceChecks.NeedsEnd));
            Assert.That(FreightQueries.Any(Em), Is.False);
        }

        [Test]
        public void EachServiceNeedsItsOwnTrackToTheLine([Values] bool rampJoined)
        {
            var flat = new TerrainMap(MapDefinition.Create(1024f, 1024f, 8f), new FlatHeightSource(0f));
            MapSession.Open(flat, "Two loading tracks");
            try
            {
                // One runs in from the edge of the map at x = -500, the other lies beside it and joins nothing.
                Entity goods = Track(0f, rampJoined ? -300f : -500f, 200f), lorries = Track(30f, rampJoined ? -500f : -300f, 200f);
                float length = rampJoined ? 500f : 700f, rampLength = rampJoined ? 700f : 500f;
                Pad(goods, length - 160f, length - 10f);
                var request = new LoadingPlaceRequest { Kind = LoadingPlaceKind.RollingRoadRamp, Host = LoadingHost.Track, From = rampLength - 30f, To = rampLength, Side = -1,
                    Width = FreightPlaceRules.Current.Of(LoadingPlaceKind.RollingRoadRamp).Width.Preferred };
                LoadingPlacePlan plan = FreightQueries.Check(Em, lorries, request);
                Assert.That(plan.Allowed, Is.True, plan.Reason);
                FreightEditor.AddPlace(Em, lorries, plan, 1_000_00, 1_000_00);
                List<Entity> terminals = FreightQueries.All<FreightTerminal>(Em);
                Assert.That(terminals.Count, Is.EqualTo(1));
                Assert.That(FreightQueries.TryModel(Em, terminals[0], out TerminalModel model), Is.True);
                Assert.That((model.Connected, model.RampConnected, model.HasRampStop), Is.EqualTo((!rampJoined, rampJoined, rampJoined)));
                Assert.That(model.StopZ, Is.EqualTo(0f).Within(0.1f), "goods trains never stop at the ramp");
            }
            finally
            {
                MapSession.Close();
            }
        }

        [Test]
        public void APlaceOnTheOnlyWayThroughHoldsTheOthersUp([Values] bool wayRound)
        {
            MapSession.Open(new TerrainMap(MapDefinition.Create(1024f, 1024f, 8f), new FlatHeightSource(0f)), "A through track");
            try
            {
                // From one edge of the map to the other, and beside it a dead end or a track of its own to both edges.
                Entity through = Track(0f, -500f, 500f), other = Track(40f, wayRound ? -500f : -200f, wayRound ? 500f : 400f);
                Assert.That(Warned(through), Is.True, "nothing joins the two");
                Assert.That(Warned(other), Is.EqualTo(wayRound));
                Pad(through, 400f, 550f);
                Assert.That(FreightQueries.TryModel(Em, FreightQueries.All<FreightTerminal>(Em)[0], out TerminalModel model), Is.True);
                Assert.That(model.BlocksLine, Is.True, "its card says so too");
            }
            finally
            {
                MapSession.Close();
            }

            bool Warned(Entity segment)
            {
                var request = new LoadingPlaceRequest { Kind = LoadingPlaceKind.ContainerPad, Host = LoadingHost.Track, From = 400f, To = 550f, Side = -1, Width = 20f };
                LoadingPlacePlan plan = FreightQueries.Check(Em, segment, request);
                Assert.That(plan.Allowed, Is.True, plan.Reason);
                return plan.Stretches.Exists(s => s.judgement.Verdict == LimitVerdict.Warn && s.judgement.Reason == LoadingPlaceChecks.OnRunningLine);
            }
        }

        [Test]
        public void ATerminalCanBeReadWithRolesATrackDoesNotHaveYet()
        {
            Entity loading = Track(), next = Track(0f, TrackLength, 2f * TrackLength);
            Pad(loading);
            var models = new List<TerminalModel>();
            FreightQueries.Models(Em, models);
            Assert.That(models[0].Tracks.Count, Is.EqualTo(1));
            FreightQueries.Models(Em, models, new Dictionary<Entity, FreightTrackRole> { { next, FreightTrackRole.Arrival } });
            Assert.That(models[0].Tracks.ConvertAll(t => t.Role), Is.EquivalentTo(new[] { FreightTrackRole.Loading, FreightTrackRole.Arrival }));
            Assert.That(FreightQueries.RoleOf(Em, next), Is.EqualTo(FreightTrackRole.None), "nothing is changed by it");
            Assert.That(TransportSystem.BarsWith(Em, new[] { next }, FreightTrackRole.Arrival), Is.Empty, "no train runs that could say");
        }

        [Test]
        public void TrainsHaveTheTrackUpToTheFootOfARamp()
        {
            Entity segment = Track();
            var request = new LoadingPlaceRequest { Kind = LoadingPlaceKind.RollingRoadRamp, Host = LoadingHost.Track, From = TrackLength - 30f, To = TrackLength, Side = -1,
                Width = FreightPlaceRules.Current.Of(LoadingPlaceKind.RollingRoadRamp).Width.Preferred };
            LoadingPlacePlan plan = FreightQueries.Check(Em, segment, request);
            Assert.That(plan.Allowed, Is.True, plan.Reason);
            FreightEditor.AddPlace(Em, segment, plan, 1_000_00, 1_000_00);
            Assert.That(FreightQueries.TryModel(Em, FreightQueries.All<FreightTerminal>(Em)[0], out TerminalModel model), Is.True);
            TerminalTrack track = model.Tracks.Find(t => t.HasRamp);
            Assert.That(track.RampMetres, Is.EqualTo(30f).Within(0.1f));
            Assert.That((double)track.FootX, Is.EqualTo(TrackLength - 30f).Within(0.1));
            var ends = new List<float2>();
            FreightQueries.RampEnds(Em, ends);
            Assert.That(ends.Count, Is.EqualTo(1));
            Assert.That(ends[0].x, Is.EqualTo(TrackLength).Within(0.1f), "where no buffer stop is");
        }

        [Test]
        public void JoinedTracksCarryThePlacesOfBoth()
        {
            Entity first = Track(0f, 0f, 200f), second = Track(300f, 0f, 400f), joined = Track(600f);
            Entity a = Pad(first, 50f, 150f), b = Pad(second, 100f, 250f);
            FreightTaken takenFirst = FreightEditor.TakeFrom(Em, first), takenSecond = FreightEditor.TakeFrom(Em, second);
            FreightEditor.CarryOverJoin(Em, takenFirst, takenSecond, 200f, joined);
            Assert.That(P(a).Segment, Is.EqualTo(joined));
            Assert.That(P(a).From, Is.EqualTo(50f).Within(0.01f));
            Assert.That(P(b).Segment, Is.EqualTo(joined));
            Assert.That(P(b).From, Is.EqualTo(300f).Within(0.01f));
            Assert.That(P(b).To, Is.EqualTo(450f).Within(0.01f));
            Assert.That(FreightQueries.RoleOf(Em, joined), Is.EqualTo(FreightTrackRole.Loading));
        }

        [Test]
        public void NothingBranchesOffAtAPlace()
        {
            Entity segment = Track();
            Entity place = Pad(segment);
            Assert.That(RoadNetworkEditor.NodeAt(Em, new float3(375f, 0f, 0f), 1f), Is.EqualTo(Entity.Null));
            Assert.That(FreightGuard.SplitRefusal(Em, segment, 375f / TrackLength), Is.EqualTo(FreightGuard.JunctionAtPlace));
            Assert.That(FreightGuard.SplitRefusal(Em, segment, 100f / TrackLength), Is.Null);
            var branch = new Bezier3(new float3(375f, 0f, 0f), new float3(455f, 0f, 0f), new float3(535f, 0f, -10f), new float3(615f, 0f, -40f));
            RoadPlan plan = RoadNetworkEditor.Plan(Em, branch, Rail(), RoadVerticalMode.FollowTerrain, TerraformContext.ScenarioEditor);
            Assert.That(plan.Issue, Is.EqualTo(RoadPlan.Problem.Platform));
            Assert.That(plan.PlatformReason, Is.EqualTo(FreightGuard.JunctionAtPlace));
            Assert.That(P(place).Segment, Is.EqualTo(segment));
        }

        [Test]
        public void ANewArmAtTheNodeWhereAPlaceEndsIsRefused()
        {
            Entity segment = Track();
            Track(0f, TrackLength, 900f);
            Entity place = Pad(segment, 480f, 600f);
            Entity node = RoadNetworkEditor.FindNode(Em, new float3(TrackLength, 0f, 0f), 1f);
            Assert.That(node, Is.Not.EqualTo(Entity.Null));
            Assert.That(FreightGuard.NodeRefusal(Em, node), Is.EqualTo(FreightGuard.JunctionAtPlace));
            FreightEditor.Remove(Em, place);
            Assert.That(FreightGuard.NodeRefusal(Em, node), Is.Null);
        }

        [Test]
        public void ItsTrackStaysUntilThePlaceGoes()
        {
            Entity segment = Track();
            Entity place = Pad(segment);
            Assert.That(FreightGuard.RemovalRefusal(Em, segment), Is.EqualTo(FreightGuard.PlaceOnTrack));
            Assert.That(RoadNetworkEditor.Bulldoze(Em, new float3(375f, 0f, 0f), 2f), Is.False);
            FreightEditor.Remove(Em, place);
            Assert.That(RoadNetworkEditor.Bulldoze(Em, new float3(375f, 0f, 0f), 2f), Is.True);
        }

        [Test]
        public void TrackTakenByForceTakesThePlaceAndSaysSo()
        {
            Entity segment = Track();
            Entity place = Pad(segment);
            FreightEditor.Rename(Em, P(place).Terminal, "Entroncamento");
            NotificationFeed.Clear();
            Assert.That(RoadNetworkEditor.Bulldoze(Em, segment), Is.True, "a reservoir's water does not ask");
            Assert.That(Em.Exists(place), Is.False);
            Assert.That(FreightQueries.Any(Em), Is.False);
            var titles = new List<string>();
            foreach (Notification n in NotificationFeed.Items)
            {
                if (n.Source == "freight-places") titles.Add(n.Title);
            }

            Assert.That(titles.Count, Is.EqualTo(1));
            Assert.That(titles[0], Does.Contain("Entroncamento"));
            NotificationFeed.Clear();
        }

        [Test]
        public void TheTrackMayBeWiredButNotMadeAStreetOrAMetro()
        {
            Entity segment = Track();
            Entity place = Pad(segment);
            Assert.That(FreightGuard.SectionRefusal(Em, segment, Rail(Electrification.Overhead)), Is.Null);
            Assert.That(FreightGuard.SectionRefusal(Em, segment, RoadPresets.Get(RoadPresets.LocalStreet)), Is.EqualTo(FreightGuard.PlaceOnTrack));
            Assert.That(RoadNetworkEditor.SetCrossSection(Em, segment, RoadPresets.Get(RoadPresets.LocalStreet), TerraformContext.ScenarioEditor, out _), Is.False);

            LoadingPlace p = P(place);
            p.Flags |= PlaceFlags.Exempt;
            Em.SetComponentData(place, p);
            Assert.That(FreightGuard.SectionRefusal(Em, segment, Rail(Electrification.Overhead)), Is.EqualTo(FreightGuard.OtherTrack), "squeezed in: only the track it has");
            Assert.That(FreightGuard.SectionRefusal(Em, segment, SegmentCrossSection.Read(Em, segment)), Is.Null);
        }

        [Test]
        public void ARoadPassesOverOrUnderAPlaceButNotThroughIt()
        {
            Entity place = Pad(Track());
            float z = FreightQueries.Middle(Em, place).z;
            Assert.That(z, Is.GreaterThan(5f), "it stands on the +z side");
            float control = (z * 8f - 120f) / 6f;   // the curve's nearest point to the track is at z
            var street = new Bezier3(new float3(330f, 0f, 60f), new float3(360f, 0f, control), new float3(390f, 0f, control), new float3(420f, 0f, 60f));
            Assert.That(FreightGuard.CrossingRefusal(Em, street, 0f, 0f, false, RoadPresets.Get(RoadPresets.LocalStreet)), Is.EqualTo(FreightGuard.CrossesPlace));
            Assert.That(FreightGuard.CrossingRefusal(Em, street, 1f, 1f, true, RoadPresets.Get(RoadPresets.LocalStreet)), Is.EqualTo(FreightGuard.CrossesPlace), "too low a bridge");
            Assert.That(FreightGuard.CrossingRefusal(Em, street, HazardZones.PassClearance + 1f, HazardZones.PassClearance + 1f, true, RoadPresets.Get(RoadPresets.LocalStreet)), Is.Null, "over it");
            Assert.That(FreightGuard.CrossingRefusal(Em, street, -HazardZones.PassClearance - 1f, -HazardZones.PassClearance - 1f, true, RoadPresets.Get(RoadPresets.LocalStreet)), Is.Null, "under it");
            RoadPlan plan = RoadNetworkEditor.Plan(Em, street, RoadPresets.Get(RoadPresets.LocalStreet), RoadVerticalMode.FollowTerrain, TerraformContext.ScenarioEditor);
            Assert.That(plan.PlatformReason, Is.EqualTo(FreightGuard.CrossesPlace));
        }

        [Test]
        public void APlatformDoesNotStandWhereGoodsAreLoaded()
        {
            Entity segment = Track();
            Pad(segment);
            Assert.That(FreightGuard.PlatformRefusal(Em, segment, -1, 400f, 550f), Is.EqualTo(FreightGuard.PlaceThere));
            Assert.That(FreightGuard.PlatformRefusal(Em, segment, 1, 400f, 550f), Is.Null, "the other side is free");
            Assert.That(FreightGuard.PlatformRefusal(Em, segment, -1, 460f, 550f), Is.Null, "so is the rest");
        }

        [Test]
        public void APlaceWithOnePositionStaysOneOnTheLongerSide()
        {
            Entity segment = Track();
            Entity place = Pad(segment, 200f, 500f);
            LoadingPlace p = P(place);
            p.Positions = 1;
            Em.SetComponentData(place, p);
            Entity left = Track(300f, 0f, 375f), right = Track(300f, 400f, 625f);
            FreightEditor.CarryOverSplit(Em, FreightEditor.TakeFrom(Em, segment), 375f, TrackLength, left, 375f, right, 225f);

            Assert.That(FreightQueries.All<LoadingPlace>(Em), Is.EqualTo(new[] { place }), "no second crane for nothing");
            p = P(place);
            Assert.That(p.Segment, Is.EqualTo(left), "175 m there, 125 m on the other side");
            Assert.That(p.Positions, Is.EqualTo(1));
            Assert.That(p.To - p.From, Is.EqualTo(175f).Within(0.02f));
            Assert.That((p.ValueCents, p.PaidCents), Is.EqualTo((1_000_01L, 1_100_01L)), "undo gives all of it back");
        }

        Entity Stockpile(float2 centre, float2 size) =>
            FreightEditor.AddStorage(Em, new FreightStorage { Kind = FreightStorageKind.Stockpile, Terminal = FreightEditor.NewTerminal(Em, 0), Centre = centre, Size = size });

        static Bezier3 Along(float z) => Bezier3.Line(new float3(-100f, 0f, z), new float3(100f, 0f, z));

        [Test]
        public void ARoadKeepsItsWidthFromAStore()
        {
            Stockpile(float2.zero, new float2(20f, 20f));
            CrossSection street = RoadPresets.Get(RoadPresets.LocalStreet);
            float edge = 10f + street.HalfWidth;
            Assert.That(FreightGuard.CrossingRefusal(Em, Along(0f), 0f, 0f, false, street), Is.EqualTo(FreightGuard.CrossesPlace));
            Assert.That(FreightGuard.CrossingRefusal(Em, Along(edge - 1f), 0f, 0f, false, street), Is.EqualTo(FreightGuard.CrossesPlace), "its middle is clear of it, its kerb is not");
            Assert.That(FreightGuard.CrossingRefusal(Em, Along(edge + 0.1f), 0f, 0f, false, street), Is.Null);
        }

        [Test]
        public void ARoadEndsAtAGateButDoesNotRunThroughIt()
        {
            FreightEditor.AddPart(Em, new TerminalPart { Kind = TerminalPartKind.Gate, Terminal = FreightEditor.NewTerminal(Em, 0), Centre = float2.zero, Yaw = 0f, Lanes = 2 });
            CrossSection street = RoadPresets.Get(RoadPresets.LocalStreet);
            string Refusal(float from, float to) => FreightGuard.CrossingRefusal(Em, Bezier3.Line(new float3(0f, 0f, from), new float3(0f, 0f, to)), 0f, 0f, false, street);
            Assert.That(Refusal(100f, -100f), Is.EqualTo(FreightGuard.CrossesPlace), "through it");
            Assert.That(Refusal(5f, -100f), Is.EqualTo(FreightGuard.CrossesPlace), "from its front out at its back");
            Assert.That(Refusal(100f, 4f), Is.Null, "up to it");
            Assert.That(Refusal(100f, 0f), Is.Null, "into it");
            Assert.That(FreightGuard.CrossingRefusal(Em, Along(1f), 0f, 0f, false, street), Is.EqualTo(FreightGuard.CrossesPlace), "across it");
        }

        [Test]
        public void TrackRunsOnFromTheEndOfAPlace()
        {
            Entity segment = Track();
            Pad(segment, 480f, 600f);
            Bezier3 on = Bezier3.Line(new float3(600f, 0f, 0f), new float3(900f, 0f, 0f));
            Assert.That(FreightGuard.CrossingRefusal(Em, on, 0f, 0f, false, Rail()), Is.Null);
        }

        [Test]
        public void NothingIsBuiltOnAPart()
        {
            Assert.That(OverheadStructures.BuildingRefusal(Em, new Rect2(float2.zero, new float2(0f, 1f), new float2(5f, 5f)), 0f, 5f), Is.Null);
            Entity pad = Pad(Track(300f));
            Stockpile(float2.zero, new float2(20f, 20f));
            FreightEditor.AddPart(Em, new TerminalPart { Kind = TerminalPartKind.Gate, Terminal = FreightEditor.NewTerminal(Em, 0), Centre = new float2(0f, 100f), Lanes = 2 });
            foreach (float2 at in new[] { float2.zero, new float2(14f, 0f), new float2(0f, 100f), FreightQueries.Middle(Em, pad).xz })
            {
                var house = new Rect2(at, new float2(0f, 1f), new float2(5f, 5f));
                Assert.That(OverheadStructures.BuildingRefusal(Em, house, 0f, 5f), Is.EqualTo(FreightZones.PartThere), at.ToString());
            }

            Assert.That(OverheadStructures.BuildingRefusal(Em, new Rect2(new float2(16f, 0f), new float2(0f, 1f), new float2(5f, 5f)), 0f, 5f), Is.Null, "beside it");
        }
    }
}
