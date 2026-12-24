using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core.Notifications;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Stations;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Drawn platforms, their stations and parts (#1388): stations made and merged (A2), the track edits a platform
    /// refuses or follows (A7, A8, X2: splits, junctions, re-sections, bulldozing) and the three save sections.
    /// </summary>
    public class StationPlatformTests
    {
        static readonly SaveSection[] Sections =
        {
            new RoadSaveSection(), new JunctionSaveSection(), new StationSaveSection(), new PlatformSaveSection(), new StationPartSaveSection(),
        };

        const float TrackLength = 600f;
        const float From = 300f, To = 450f;

        /// <summary>Left of a track drawn towards +x: +z.</summary>
        const sbyte Left = -1;

        World m_World;
        EntityManager Em => m_World.EntityManager;

        [SetUp]
        public void SetUp() => m_World = new World("platforms");

        [TearDown]
        public void TearDown() => m_World.Dispose();

        /// <summary>Double main-line track at 80 km/h.</summary>
        static CrossSection MainLine(float speedKmh = 80f)
        {
            string id = RailPresets.Compose(RailKind.Heavy, 2, Electrification.Overhead, RailRules.Current).Id;
            CrossSection section = RoadPresets.Get(id).Clone();
            section.SpeedLimit = speedKmh / 3.6f;
            return section;
        }

        Entity Track(float z = 0f)
        {
            int built = RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(0f, 0f, z), new float3(TrackLength, 0f, z)), MainLine(),
                TerraformContext.ScenarioEditor, out _);
            Assert.That(built, Is.GreaterThan(0), "the track was laid");
            return Segment(new float3(375f, 0f, z));
        }

        Entity Segment(float3 at) => RoadNetworkEditor.FindSegment(Em, at, RoadSpec.SnapRadius, out _);

        /// <summary>The narrowest width (quarter metres) the track takes a platform at.</summary>
        float NarrowestWidth(Entity segment)
        {
            for (float w = 2f; w <= 15f; w += 0.25f)
            {
                if (StationQueries.Check(Em, segment, From, To, Left, w).Allowed) return w;
            }

            Assert.Fail("no width from 2 to 15 m is allowed: " + StationQueries.Check(Em, segment, From, To, Left, 15f).Reason);
            return 0f;
        }

        Entity Draw(Entity segment, float width = 0f, float z = 0f, sbyte side = Left, float from = From, float to = To)
        {
            if (width <= 0f) width = NarrowestWidth(segment) + 1f;
            var command = new DrawPlatformCommand(new float3(375f, 0f, z), from, to, side, width);
            Assert.That(command.Validate(), Is.Null);
            command.Apply(Em, 0);
            Assert.That(command.Platform, Is.Not.EqualTo(Entity.Null), command.Reason);
            return command.Platform;
        }

        Platform P(Entity platform) => Em.GetComponentData<Platform>(platform);

        // ---- stations ---------------------------------------------------------------------------------------------

        [Test]
        public void ADrawnPlatformMakesAStationOfItsOwn()
        {
            Entity segment = Track();
            Entity platform = Draw(segment);
            Platform p = P(platform);
            Assert.That(p.Segment, Is.EqualTo(segment));
            Assert.That(p.From, Is.EqualTo(From).Within(0.01f));
            Assert.That(p.To, Is.EqualTo(To).Within(0.01f));
            Assert.That(p.Kind, Is.EqualTo(PlatformKind.Heavy));
            Assert.That(Em.HasComponent<Station>(p.Station));
            Station s = Em.GetComponentData<Station>(p.Station);
            Assert.That(s.Number, Is.EqualTo(1));
            Assert.That(s.Kinds.Has(PlatformKind.Heavy));
            Assert.That(StationQueries.PlatformsOf(Em, p.Station), Has.Member(platform));
            Assert.That(StationQueries.PlatformsOn(Em, segment), Has.Member(platform));
        }

        [Test]
        public void APlatformWithNoTrackBesideItIsRefused()
        {
            Track();
            var command = new DrawPlatformCommand(new float3(375f, 0f, 300f), From, To, Left, 6f);
            command.Apply(Em, 0);
            Assert.That(command.Platform, Is.EqualTo(Entity.Null));
            Assert.That(command.Reason, Is.EqualTo(PlatformPlan.NoTrack));
            Assert.That(StationQueries.Any(Em), Is.False);
        }

        [Test]
        public void PlatformsDrawnCloseTogetherShareAStationAndFarApartDoNot()
        {
            Entity segment = Track();
            Entity far = Track(400f);
            Entity a = Draw(segment);
            Entity b = Draw(segment, side: 1);
            Entity c = Draw(far, z: 400f);
            Assert.That(P(a).Station, Is.EqualTo(P(b).Station), "the island across the tracks is within 50 m");
            Assert.That(P(c).Station, Is.Not.EqualTo(P(a).Station), "400 m away is another station");
            Assert.That(StationQueries.Stations(Em).Count, Is.EqualTo(2));
        }

        [Test]
        public void AJoiningPartMergesTheStationsItLinks()
        {
            Entity a = Draw(Track());
            Entity b = Draw(Track(400f), z: 400f);
            Entity kept = P(a).Station, gone = P(b).Station;
            Entity bridge = StationEditor.AddPart(Em, new StationPart { Kind = StationPartKind.Footbridge, Position = new float3(375f, 6f, 200f) },
                new List<Entity> { a, b });
            Assert.That(P(a).Station, Is.EqualTo(P(b).Station));
            Assert.That(P(a).Station, Is.EqualTo(kept), "the lower number stays");
            Assert.That(Em.Exists(gone), Is.False);
            Assert.That(Em.GetComponentData<StationPart>(bridge).Station, Is.EqualTo(kept));
            Assert.That(StationQueries.PartsOf(Em, kept), Has.Member(bridge));
        }

        [Test]
        public void RemovingTheLastPlatformRemovesItsStationAndParts()
        {
            Entity platform = Draw(Track());
            Entity station = P(platform).Station;
            Entity canopy = StationEditor.AddPart(Em, new StationPart { Kind = StationPartKind.Canopy, Platform = platform, From = From, To = To });
            var remove = new RemovePlatformCommand(new float3(375f, 0f, 8f), 8f);
            Assert.That(remove.Validate(), Is.Null);
            remove.Apply(Em, 0);
            Assert.That(remove.Removed, remove.Reason);
            Assert.That(Em.Exists(platform), Is.False);
            Assert.That(Em.Exists(canopy), Is.False);
            Assert.That(Em.Exists(station), Is.False);
        }

        // ---- track edits ------------------------------------------------------------------------------------------

        [Test]
        public void ASplitAwayFromThePlatformCarriesItOver()
        {
            Entity segment = Track();
            Entity platform = Draw(segment);
            Entity canopy = StationEditor.AddPart(Em, new StationPart { Kind = StationPartKind.Canopy, Platform = platform, From = 320f, To = 420f });
            Assert.That(RoadNetworkEditor.NodeAt(Em, new float3(60f, 0f, 0f), 1f), Is.Not.EqualTo(Entity.Null));
            Assert.That(Em.Exists(segment), Is.False, "the segment was split");
            Platform p = P(platform);
            Assert.That(p.Segment, Is.EqualTo(Segment(new float3(375f, 0f, 0f))));
            Assert.That(p.From, Is.EqualTo(From - 60f).Within(0.5f));
            Assert.That(p.To, Is.EqualTo(To - 60f).Within(0.5f));
            Assert.That(p.Side, Is.EqualTo(Left));
            StationPart c = Em.GetComponentData<StationPart>(canopy);
            Assert.That(c.From, Is.EqualTo(260f).Within(0.5f), "a part along the platform moves with it");
        }

        [Test]
        public void ASplitOnThePlatformIsRefused()
        {
            Entity segment = Track();
            Entity platform = Draw(segment);
            Assert.That(RoadNetworkEditor.NodeAt(Em, new float3(375f, 0f, 0f), 1f), Is.EqualTo(Entity.Null));
            Assert.That(PlatformGuard.SplitRefusal(Em, segment, 375f / TrackLength), Is.EqualTo(PlatformGuard.JunctionAtPlatform));
            Assert.That(Em.Exists(segment));
            Assert.That(P(platform).Segment, Is.EqualTo(segment));
        }

        [Test]
        public void ABranchEndingAtThePlatformIsRefused()
        {
            Entity segment = Track();
            Draw(segment);
            var branch = new Bezier3(new float3(375f, 0f, 0f), new float3(455f, 0f, 0f), new float3(535f, 0f, -10f), new float3(615f, 0f, -40f));
            RoadPlan plan = RoadNetworkEditor.Plan(Em, branch, MainLine(), RoadVerticalMode.FollowTerrain, TerraformContext.ScenarioEditor);
            Assert.That(plan.Issue, Is.EqualTo(RoadPlan.Problem.Platform));
            Assert.That(plan.PlatformReason, Is.EqualTo(PlatformGuard.JunctionAtPlatform));
            Assert.That(RoadNetworkEditor.BuildRoad(Em, branch, MainLine(), TerraformContext.ScenarioEditor, out _), Is.EqualTo(0));
            Assert.That(Em.Exists(segment));
        }

        [Test]
        public void BulldozingTrackBesideAPlatformIsRefusedUntilThePlatformGoes()
        {
            Entity segment = Track();
            Draw(segment);
            Assert.That(PlatformGuard.RemovalRefusal(Em, segment), Is.EqualTo(PlatformGuard.PlatformOnTrack));
            Assert.That(RoadNetworkEditor.Bulldoze(Em, new float3(375f, 0f, 0f), 2f), Is.False);
            Assert.That(Em.Exists(segment));

            new RemovePlatformCommand(new float3(375f, 0f, 8f), 8f).Apply(Em, 0);
            Assert.That(RoadNetworkEditor.Bulldoze(Em, new float3(375f, 0f, 0f), 2f), Is.True);
        }

        [Test]
        public void TrackRemovedAnotherWayTakesItsPlatformsWithIt()
        {
            Entity segment = Track();
            Entity platform = Draw(segment);
            Entity station = P(platform).Station;
            Assert.That(RoadNetworkEditor.Bulldoze(Em, segment), Is.True, "a reservoir's water does not ask");
            Assert.That(Em.Exists(platform), Is.False);
            Assert.That(Em.Exists(station), Is.False);
        }

        [Test]
        public void RaisingTheSpeedPastThePlatformsWidthIsRefused()
        {
            // The default rules keep one danger zone at every speed; France's widens it with speed (core.rules-france).
            PlatformRules rules = PlatformRules.Default();
            rules.DangerZone = new[] { (120f, 0.6f), (160f, 1.1f), (250f, 1.4f) };
            PlatformRules.Current = rules;
            try
            {
                Entity segment = Track();
                Draw(segment, NarrowestWidth(segment));
                CrossSection same = SegmentCrossSection.Read(Em, segment);
                Assert.That(PlatformGuard.SectionRefusal(Em, segment, same), Is.Null, "the same track");
                CrossSection faster = MainLine(300f);
                Platform drawn = P(StationQueries.PlatformsOn(Em, segment)[0]);
                Assert.That(PlatformGuard.SectionRefusal(Em, segment, faster), Is.Not.Null,
                    $"width {drawn.Width} m, kind {drawn.Kind}, the track's {same.SpeedLimit * 3.6f:0} km/h, the faster kind {PlatformTrack.KindOf(faster)}, " +
                    $"at 300 km/h {PlatformPlan.WidthAtSpeed(drawn.Kind, drawn.Width, 300f).Verdict}, same track {PlatformGuard.SameTrack(same, faster)}, " +
                    $"speed refusal {PlatformGuard.SpeedRefusal(Em, segment, 300f) ?? "none"}");
                Assert.That(RoadNetworkEditor.SetCrossSection(Em, segment, faster, TerraformContext.ScenarioEditor, out _), Is.False);
                Assert.That(SegmentCrossSection.Read(Em, segment).SpeedLimit, Is.EqualTo(80f / 3.6f).Within(0.01f));
                Assert.That(PlatformGuard.SpeedRefusal(Em, segment, 300f), Is.Not.Null, "a line running at 300 km/h is refused too");
                Assert.That(PlatformGuard.SpeedRefusal(Em, segment, 80f), Is.Null);
            }
            finally
            {
                PlatformRules.Current = null;
            }
        }

        [Test]
        public void TakingTheTrackFromUnderAPlatformIsRefused()
        {
            Entity segment = Track();
            Draw(segment);
            CrossSection street = RoadPresets.Get(RoadPresets.LocalStreet);
            Assert.That(PlatformGuard.SectionRefusal(Em, segment, street), Is.Not.Null);
            Assert.That(RoadNetworkEditor.SetCrossSection(Em, segment, street, TerraformContext.ScenarioEditor, out _), Is.False);
        }

        [Test]
        public void TheTrackUnderAnExemptPlatformCannotChangeAtAll()
        {
            Entity segment = Track();
            float width = NarrowestWidth(segment) + 1f;
            Entity platform = StationEditor.CreatePlatform(Em, segment, From, To, Left, width, PlatformKind.Heavy, new PlatformOptions { Exempt = true });
            Assert.That(P(platform).Exempt);
            Assert.That(PlatformGuard.SectionRefusal(Em, segment, MainLine(60f)), Is.EqualTo(PlatformGuard.ExemptTrack), "even slower");
            Assert.That(RoadNetworkEditor.SetCrossSection(Em, segment, MainLine(60f), TerraformContext.ScenarioEditor, out _), Is.False);
        }

        // ---- crossings and forced removals (#1388 follow-up) -------------------------------------------------

        /// <summary>A street that swings in from the north across the platform's middle and out again, never reaching the track.</summary>
        Bezier3 ThroughThePlatform(Entity platform)
        {
            List<float2> outline = StationQueries.Outline(Em, platform);
            float z = 0f;
            foreach (float2 p in outline) z += p.y;
            z /= outline.Count;   // about the middle of its width
            Assert.That(z, Is.GreaterThan(2f), "the platform stands on the +z side");
            float control = (z * 8f - 120f) / 6f;   // the curve's nearest point to the track is at z
            return new Bezier3(new float3(330f, 0f, 60f), new float3(360f, 0f, control), new float3(390f, 0f, control), new float3(420f, 0f, 60f));
        }

        [Test]
        public void AStreetLaidAcrossThePlatformOnTheLevelIsRefused()
        {
            Entity segment = Track();
            Entity platform = Draw(segment);
            Bezier3 street = ThroughThePlatform(platform);
            Assert.That(PlatformGeometry.FirstCrossing(street, StationQueries.Outline(Em, platform)), Is.GreaterThan(0f));
            CrossSection local = RoadPresets.Get(RoadPresets.LocalStreet);
            RoadPlan plan = RoadNetworkEditor.Plan(Em, street, local, RoadVerticalMode.FollowTerrain, TerraformContext.ScenarioEditor);
            Assert.That(plan.Issue, Is.EqualTo(RoadPlan.Problem.Platform));
            Assert.That(plan.PlatformReason, Is.EqualTo(PlatformGuard.CrossesPlatform));
            Assert.That(RoadNetworkEditor.BuildRoad(Em, street, local, TerraformContext.ScenarioEditor, out _), Is.EqualTo(0));
            Assert.That(Em.Exists(platform));
        }

        [Test]
        public void ABridgeOrTunnelClearingThePlatformPasses()
        {
            Entity platform = Draw(Track());
            Bezier3 street = ThroughThePlatform(platform);
            Assert.That(PlatformGuard.CrossingRefusal(Em, street, 0f, 0f, false), Is.EqualTo(PlatformGuard.CrossesPlatform), "on the level");
            Assert.That(PlatformGuard.CrossingRefusal(Em, street, 1f, 1f, true), Is.EqualTo(PlatformGuard.CrossesPlatform), "a deck too low is a crossing");
            Assert.That(PlatformGuard.CrossingRefusal(Em, street, 8f, 8f, true), Is.Null, "over it");
            Assert.That(PlatformGuard.CrossingRefusal(Em, street, -12f, -12f, true), Is.Null, "under it");
            var away = new Bezier3(new float3(330f, 0f, 60f), new float3(360f, 0f, 60f), new float3(390f, 0f, 60f), new float3(420f, 0f, 60f));
            Assert.That(PlatformGuard.CrossingRefusal(Em, away, 0f, 0f, false), Is.Null, "a street that keeps away");
        }

        [Test]
        public void ARoundaboutTakingTheTrackOfAPlatformIsNotBuilt()
        {
            Entity segment = Track();
            Entity platform = Draw(segment);
            RoundaboutPlan plan = RoadNetworkEditor.PlanRoundabout(Em, new float3(TrackLength, 0f, 0f), RoundaboutSize.Compact);
            Assert.That(plan.Valid, Is.False);
            Assert.That(RoadNetworkEditor.BuildRoundabout(Em, new float3(TrackLength, 0f, 0f), RoundaboutSize.Compact, TerraformContext.ScenarioEditor, out _, out _), Is.False);
            Assert.That(Em.Exists(segment));
            Assert.That(P(platform).Segment, Is.EqualTo(segment));
        }

        [Test]
        public void UndoingTheTrackUnderAPlatformIsRefused()
        {
            Entity segment = Track();
            Draw(segment);
            Assert.That(PlatformGuard.RemovalRefusal(Em, segment), Is.EqualTo(PlatformGuard.PlatformOnTrack), "what undo and the import's stub clean-up ask first");
        }

        [Test]
        public void WaterTakingTheTrackPostsANoticeNamingTheStation()
        {
            Entity segment = Track();
            Entity platform = Draw(segment);
            StationEditor.Rename(Em, P(platform).Station, "Barreiro");
            NotificationFeed.Clear();
            Assert.That(RoadNetworkEditor.Bulldoze(Em, segment), Is.True);
            Assert.That(Em.Exists(platform), Is.False);
            var titles = new List<string>();
            foreach (Notification n in NotificationFeed.Items)
            {
                if (n.Source == "platforms") titles.Add(n.Title);
            }

            Assert.That(titles.Count, Is.EqualTo(1));
            Assert.That(titles[0], Does.Contain("Barreiro"));
            NotificationFeed.Clear();
        }

        // ---- saves ------------------------------------------------------------------------------------------------

        List<string> RoundTrip()
        {
            var warnings = new List<string>();
            WorldSaver.Restore(Em, WorldSaver.Capture(Em, Sections, warnings), Sections, warnings);
            return warnings;
        }

        [Test]
        public void PlatformsStationsAndPartsAreSaved()
        {
            Entity a = Draw(Track());
            Entity b = Draw(Track(400f), z: 400f);
            StationEditor.Rename(Em, P(a).Station, "Santa Apolónia");
            StationEditor.AddPart(Em, new StationPart
            {
                Kind = StationPartKind.Footbridge, Position = new float3(375f, 6f, 200f), Yaw = 1.5f, Level = 1, Length = 400f, Width = 3f, Rise = 6f,
                CostCents = 12345,
            }, new List<Entity> { a, b });
            StationEditor.AddPart(Em, new StationPart { Kind = StationPartKind.UnitClockTower, Position = new float3(375f, 0f, -30f), Unit = "test.clock" });
            Platform before = P(a);

            Assert.That(RoundTrip(), Is.Empty);

            List<Entity> platforms = StationQueries.Platforms(Em);
            Assert.That(platforms.Count, Is.EqualTo(2));
            List<Entity> stations = StationQueries.Stations(Em);
            Assert.That(stations.Count, Is.EqualTo(2), "the clock tower's station of its own, and the joined one");
            Entity station = stations[0];
            Station s = Em.GetComponentData<Station>(station);
            Assert.That(s.Name.ToString(), Is.EqualTo("Santa Apolónia"));
            Assert.That(s.Number, Is.EqualTo(1));
            Assert.That(s.Kinds.Has(PlatformKind.Heavy));

            Entity first = Entity.Null;
            foreach (Entity e in platforms)
            {
                if (P(e).Segment == Segment(new float3(375f, 0f, 0f))) first = e;
            }

            Assert.That(first, Is.Not.EqualTo(Entity.Null), "the platform is on its track again");
            Platform after = P(first);
            Assert.That(after.From, Is.EqualTo(before.From));
            Assert.That(after.To, Is.EqualTo(before.To));
            Assert.That(after.Side, Is.EqualTo(before.Side));
            Assert.That(after.Width, Is.EqualTo(before.Width));
            Assert.That(after.Kind, Is.EqualTo(before.Kind));
            Assert.That(after.Station, Is.EqualTo(station));

            List<Entity> parts = StationQueries.PartsOf(Em, station);
            Assert.That(parts.Count, Is.EqualTo(1));
            StationPart bridge = Em.GetComponentData<StationPart>(parts[0]);
            Assert.That(bridge.Kind, Is.EqualTo(StationPartKind.Footbridge));
            Assert.That(bridge.Yaw, Is.EqualTo(1.5f));
            Assert.That(bridge.Level, Is.EqualTo(1));
            Assert.That(bridge.CostCents, Is.EqualTo(12345));
            Assert.That(StationEditor.LinksOf(Em, parts[0]), Has.Member(first));
            Assert.That(StationEditor.LinksOf(Em, parts[0]).Count, Is.EqualTo(2));

            StationPart clock = Em.GetComponentData<StationPart>(StationQueries.PartsOf(Em, stations[1])[0]);
            Assert.That(clock.Unit.ToString(), Is.EqualTo("test.clock"));
            Assert.That(PlatformGuard.RemovalRefusal(Em, Segment(new float3(375f, 0f, 0f))), Is.Not.Null, "the loaded platform still guards its track");
        }

        sealed class TestBlock : StationSaveBlock
        {
            public static readonly Dictionary<Entity, int> Values = new Dictionary<Entity, int>();
            public static readonly List<int> ReadBack = new List<int>();
            readonly string m_Key;
            readonly int m_Version;

            public TestBlock(string key = "test.block", int version = 1)
            {
                m_Key = key;
                m_Version = version;
            }

            public override StationRecord Record => StationRecord.Station;
            public override string Key => m_Key;
            public override int Version => m_Version;
            public override bool Has(EntityManager em, Entity entity) => Values.ContainsKey(entity);
            public override void Write(SaveWriter w, Entity entity) => w.Out.Write(Values[entity]);
            public override void Read(SaveReader r, Entity entity, int version) => ReadBack.Add(r.In.ReadInt32());
        }

        [Test]
        public void AStationsBlockIsSavedAndOneThisGameDoesNotKnowIsSkipped()
        {
            Entity platform = Draw(Track());
            TestBlock.Values.Clear();
            TestBlock.ReadBack.Clear();
            TestBlock.Values[P(platform).Station] = 4242;

            using (StationSaveBlocks.Register(new TestBlock()))
            {
                Assert.That(RoundTrip(), Is.Empty);
                Assert.That(TestBlock.ReadBack, Is.EqualTo(new[] { 4242 }));
            }

            // Written by a game that knows the block (or a newer one of it), read by one that does not.
            TestBlock.Values.Clear();
            TestBlock.Values[StationQueries.Stations(Em)[0]] = 7;
            TestBlock.ReadBack.Clear();
            var warnings = new List<string>();
            List<SaveChunk> chunks;
            using (StationSaveBlocks.Register(new TestBlock()))
            using (StationSaveBlocks.Register(new TestBlock("test.newer", 3)))
            {
                TestBlock.Values[StationQueries.Stations(Em)[0]] = 7;
                chunks = WorldSaver.Capture(Em, Sections, warnings);
            }

            using (StationSaveBlocks.Register(new TestBlock("test.newer", 2)))
            {
                WorldSaver.Restore(Em, chunks, Sections, warnings);
            }

            Assert.That(warnings.Count, Is.EqualTo(2), string.Join("\n", warnings));
            Assert.That(TestBlock.ReadBack, Is.Empty);
            Assert.That(StationQueries.Platforms(Em).Count, Is.EqualTo(1), "the rest loads");
            Assert.That(StationQueries.Stations(Em).Count, Is.EqualTo(1));
        }

        [Test]
        public void ASaveWithoutTheSectionsHasNoStations()
        {
            Draw(Track());
            var warnings = new List<string>();
            var roadsOnly = new SaveSection[] { new RoadSaveSection(), new JunctionSaveSection() };
            List<SaveChunk> chunks = WorldSaver.Capture(Em, roadsOnly, warnings);
            m_World.Dispose();
            m_World = new World("platforms, loaded");
            WorldSaver.Restore(Em, chunks, Sections, warnings);
            Assert.That(StationQueries.Any(Em), Is.False);
            Assert.That(StationQueries.Stations(Em), Is.Empty);
        }
    }
}
