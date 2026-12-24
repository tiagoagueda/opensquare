using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core.Blueprints;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Undo;
using OpenSquare.Simulation.Freight;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Stations;
using OpenSquare.Simulation.Transport;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Station presets put down (#1381): fitted onto the track under the cursor, their platforms checked by the region's
    /// rules (X1), made through the station editor with their parts and units, priced as the parts sum (X3), refused whole
    /// off track, undone as one; only a landmark a package ships is exempt; an old station converts to its preset free.
    /// </summary>
    public class StationPresetPlacingTests
    {
        const float TrackLength = 600f;

        World m_World;
        EntityManager Em => m_World.EntityManager;
        BlueprintCatalog m_Catalog;

        [SetUp]
        public void SetUp()
        {
            m_World = new World("presets");
            Entity clock = Em.CreateEntity(typeof(Core.SimClock));
            Em.SetComponentData(clock, Core.SimClock.Create(1, Core.Calendar.GameCalendar.DefaultStartMs));
            m_Catalog = BlueprintCatalog.Current;
            var catalog = new BlueprintCatalog();
            foreach (string name in new[] { "ordinary", "main", "high-speed", "underground", "tube" })
            {
                catalog.Put(BlueprintCatalog.Entry(StationPresetIds.Package, "presets/" + name + ".json", Shipped(name), null));
            }

            BlueprintCatalog.Current = catalog;
        }

        [TearDown]
        public void TearDown()
        {
            BlueprintCatalog.Current = m_Catalog;
            m_World.Dispose();
        }

        static Blueprint Shipped(string name)
        {
            string folder = null;
            foreach (string start in new[] { TestContext.CurrentContext.TestDirectory, Directory.GetCurrentDirectory() })
            {
                for (string d = Path.GetFullPath(start); d != null && folder == null; d = Path.GetDirectoryName(d))
                {
                    string candidate = Path.Combine(d, "Assets", "StreamingAssets", "Packages", StationPresetIds.Package, "presets");
                    if (Directory.Exists(candidate)) folder = candidate;
                }
            }

            Assert.That(folder, Is.Not.Null, "core.stations is in the checkout");
            var problems = new List<string>();
            Blueprint b = Blueprint.Parse(File.ReadAllText(Path.Combine(folder, name + Blueprint.Extension)), problems);
            Assert.That(problems, Is.Empty);
            return b;
        }

        ulong Tick
        {
            get
            {
                using EntityQuery q = Em.CreateEntityQuery(typeof(Core.SimClock));
                return q.GetSingleton<Core.SimClock>().Tick;
            }
        }

        long Now
        {
            get
            {
                using EntityQuery q = Em.CreateEntityQuery(typeof(Core.SimClock));
                return q.GetSingleton<Core.SimClock>().CalendarMs;
            }
        }

        /// <summary>Double main-line track at 120 km/h, drawn towards +x along z = 0.</summary>
        void Track()
        {
            string id = RailPresets.Compose(RailKind.Heavy, 2, Electrification.Overhead, RailRules.Current).Id;
            CrossSection section = RoadPresets.Get(id).Clone();
            section.SpeedLimit = 120f / 3.6f;
            int built = RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(0f, 0f, 0f), new float3(TrackLength, 0f, 0f)), section,
                TerraformContext.ScenarioEditor, out _);
            Assert.That(built, Is.GreaterThan(0), "the track was laid");
        }

        PlacePresetCommand Command(string key, float2 cursor, float turned = 90f, bool mirrored = false, bool exempt = false)
        {
            BlueprintEntry entry = BlueprintCatalog.Current.Find(key);
            Assert.That(entry, Is.Not.Null, key);
            PresetPose pose = StationPresets.PoseAt(Em, entry.Blueprint, cursor, turned, mirrored);
            return new PlacePresetCommand(key, null, null, StationPresets.Platforms(entry.Blueprint, pose), StationPresets.Parts(entry.Blueprint, pose),
                entry.Blueprint.StationNames.ToArray(), exempt, editor: false);
        }

        List<Entity> All<T>() where T : struct, IComponentData
        {
            using EntityQuery q = Em.CreateEntityQuery(ComponentType.ReadOnly<T>());
            using NativeArray<Entity> all = q.ToEntityArray(Allocator.Temp);
            return new List<Entity>(all.ToArray());
        }

        [Test]
        public void TheSmallStationFitsOntoTheTrackWithItsPartsAndBuilding()
        {
            Track();
            PlacePresetCommand place = Command(StationPresetIds.Ordinary, new float2(300f, 6f));
            Assert.That(place.Validate(), Is.Null);
            place.Apply(Em, Tick);
            Assert.That(place.Reason, Is.Null);
            List<Entity> platforms = All<Platform>();
            Assert.That(platforms.Count, Is.EqualTo(1));
            Platform p = Em.GetComponentData<Platform>(platforms[0]);
            Assert.That(p.Length, Is.EqualTo(160f).Within(1f), "the old station's 160 m");
            Assert.That(p.From, Is.EqualTo(220f).Within(1f), "centred on the cursor's point of the track");
            Assert.That(p.Exempt, Is.False, "a rebuilt preset keeps to the region's rules (X1)");
            Assert.That(p.Width, Is.GreaterThanOrEqualTo(PlatformRules.Current.WidthLimit(p.Kind, false, 120f).Hard));
            Assert.That(p.CostCents, Is.GreaterThan(0));

            List<Entity> parts = All<StationPart>();
            Assert.That(parts.Count, Is.EqualTo(Shipped("ordinary").Parts.Count));
            int units = 0;
            long partsCents = 0;
            foreach (Entity e in parts)
            {
                StationPart part = Em.GetComponentData<StationPart>(e);
                Assert.That(part.Station, Is.EqualTo(p.Station), "one station");
                partsCents += part.CostCents;
                if (!StationPartKinds.IsUnit(part.Kind)) continue;
                units++;
                Assert.That(part.Unit.ToString(), Is.EqualTo("core.europe-transit/rail-station"));
                Assert.That(part.Position.z, Is.LessThan(-5f), "the building stands beside the platform, away from the track (right of east is south)");
            }

            Assert.That(units, Is.EqualTo(1));
            Assert.That(place.CostCents, Is.EqualTo(p.CostCents + partsCents), "priced as the sum of its parts (X3)");
            Assert.That(place.Built.Platforms.Count, Is.EqualTo(1));
        }

        [Test]
        public void TheMainStationHasAPlatformEachSideJoinedIntoOneStation()
        {
            Track();
            PlacePresetCommand place = Command(StationPresetIds.Main, new float2(300f, 0f));
            place.Apply(Em, Tick);
            Assert.That(place.Reason, Is.Null);
            List<Entity> platforms = All<Platform>();
            Assert.That(platforms.Count, Is.EqualTo(2));
            Platform a = Em.GetComponentData<Platform>(platforms[0]), b = Em.GetComponentData<Platform>(platforms[1]);
            Assert.That(a.Side, Is.EqualTo(-b.Side), "one each side of the line");
            Assert.That(a.Station, Is.EqualTo(b.Station));
            Assert.That(All<Station>().Count, Is.EqualTo(1));
        }

        [Test]
        public void MirroredTheBuildingStandsOnTheOtherSide()
        {
            Track();
            PlacePresetCommand place = Command(StationPresetIds.Ordinary, new float2(300f, 0f), mirrored: true);
            place.Apply(Em, Tick);
            Assert.That(place.Reason, Is.Null);
            foreach (Entity e in All<StationPart>())
            {
                StationPart part = Em.GetComponentData<StationPart>(e);
                if (StationPartKinds.IsUnit(part.Kind)) Assert.That(part.Position.z, Is.GreaterThan(5f));
            }
        }

        [Test]
        public void OffTrackThePresetIsRefusedWholeAndNothingIsPaid()
        {
            Track();
            PlacePresetCommand place = Command(StationPresetIds.Ordinary, new float2(300f, 200f), turned: 0f);
            place.Apply(Em, Tick);
            Assert.That(place.Reason, Is.EqualTo(StationPresets.NoTrackToFit));
            Assert.That(StationQueries.Any(Em), Is.False);
            Assert.That(All<StationPart>(), Is.Empty);
            Assert.That(place.CostCents, Is.EqualTo(0));
        }

        /// <summary>A container pad beside a track, put there as it is.</summary>
        Entity Pad(Entity track, float from, float to, sbyte side)
        {
            FreightFixtures.ResetRules();
            return FreightEditor.PutPlace(Em, new LoadingPlace
            {
                Kind = LoadingPlaceKind.ContainerPad, Host = LoadingHost.Track, Segment = track, From = from, To = to, Side = side, Width = 20f, Terminal = FreightEditor.NewTerminal(Em, 0),
            });
        }

        [Test]
        public void ALoadingPlaceWhereThePlatformGoesIsTheReasonGiven()
        {
            Track();
            Pad(RoadNetworkEditor.FindSegment(Em, new float3(300f, 0f, 0f), 1f, out _), 200f, 400f, 1);   // right of the track, where the small station has its platform
            PlacePresetCommand place = Command(StationPresetIds.Ordinary, new float2(300f, 6f));
            place.Apply(Em, Tick);
            Assert.That(place.Reason, Is.EqualTo(FreightGuard.PlaceThere));
            Assert.That(All<Platform>(), Is.Empty);
        }

        [Test]
        public void APresetLongerThanItsTrackIsRefused()
        {
            Track();
            PlacePresetCommand place = Command(StationPresetIds.HighSpeed, new float2(30f, 0f));
            place.Apply(Em, Tick);
            Assert.That(place.Reason, Is.EqualTo(PlatformPlan.OffTrack), "a 400 m platform centred 30 m from the track's end runs off it");
            Assert.That(StationQueries.Any(Em), Is.False);
        }

        [Test]
        public void OneUndoTakesTheWholeStationBack()
        {
            Track();
            PlacePresetCommand place = Command(StationPresetIds.Main, new float2(300f, 0f));
            ulong tick = Tick;
            place.Issuer = GovernanceActors.LocalPlayer;
            place.Apply(Em, tick);
            Assert.That(place.Reason, Is.Null);
            UndoLedger.Note(Em, place, GovernanceActors.LocalPlayer);

            UndoEntry<ISimCommand> entry = StationPresetUndo.EntryFor(place, Now, tick, 0.0);
            Assert.That(entry, Is.Not.Null);
            Assert.That(entry.Kind, Is.EqualTo(UndoKind.StationPreset));
            Assert.That(entry.CostCents, Is.EqualTo(place.CostCents));
            var undo = (UndoPresetCommand)entry.Inverse;
            Assert.That(undo.Validate(), Is.Null);
            undo.Issuer = GovernanceActors.LocalPlayer;
            undo.Apply(Em, tick + 1);
            Assert.That(undo.Reason, Is.Null);
            Assert.That(StationQueries.Any(Em), Is.False, "platforms, parts and the station are gone");
            Assert.That(All<StationPart>(), Is.Empty);

            var again = (UndoPresetCommand)StationPresetUndo.EntryFor(place, Now, tick, 0.0).Inverse;
            again.Issuer = GovernanceActors.LocalPlayer;
            again.Apply(Em, tick + 2);
            Assert.That(again.Reason, Is.EqualTo(UndoLedger.NotYours), "its proof was used up");
        }

        [Test]
        public void OnlyALandmarkAPackageShipsIsExempt()
        {
            Blueprint landmark = Shipped("ordinary");
            landmark.Landmark = new LandmarkInfo();
            landmark.Landmark.Exempt.Add(LandmarkInfo.PlatformLimits);
            var catalog = new BlueprintCatalog();
            catalog.Put(BlueprintCatalog.Entry("core.landmarks-portugal", "presets/rossio.json", landmark, null));
            catalog.Put(BlueprintCatalog.Entry(Core.Modding.PlayerContent.IdFor("Ana"), "blueprints/rossio.json", landmark, null));
            catalog.Put(BlueprintCatalog.Entry("core.landmarks-portugal", "presets/plain.json", Shipped("ordinary"), null));
            Assert.That(StationPresets.MayBeExempt("core.landmarks-portugal/presets/rossio", catalog), Is.True);
            Assert.That(StationPresets.MayBeExempt(Core.Modding.PlayerContent.IdFor("Ana") + "/blueprints/rossio", catalog), Is.False, "never the player's own");
            Assert.That(StationPresets.MayBeExempt("core.landmarks-portugal/presets/plain", catalog), Is.False, "not a landmark");
            Assert.That(StationPresets.MayBeExempt(string.Empty, catalog), Is.False, "read from text");

            // Asked for, but the key is no landmark: the platforms keep to the rules.
            Track();
            PlacePresetCommand place = Command(StationPresetIds.Ordinary, new float2(300f, 0f), exempt: true);
            place.Apply(Em, Tick);
            Assert.That(place.Reason, Is.Null);
            Assert.That(Em.GetComponentData<Platform>(All<Platform>()[0]).Exempt, Is.False);
        }

        [Test]
        public void AnOldStationConvertsToItsPresetFreeAtThePartsSum()
        {
            Track();
            Entity facility = Em.CreateEntity();
            Em.AddComponentData(facility, new TransportFacility
            {
                Type = new FixedString64Bytes("rail.station"),
                Position = new float3(300f, 0f, -14f),
                Yaw = 0f, // its front faces north, to the track
            });

            Entity station = StationPresets.Convert(Em, facility, out string reason, out long value);
            Assert.That(reason, Is.Null);
            Assert.That(station, Is.Not.EqualTo(Entity.Null));
            Assert.That(Em.GetComponentData<Station>(station).Facility, Is.EqualTo(facility), "what names the old station finds the new one");
            Assert.That(value, Is.GreaterThan(0));
            long sum = 0;
            foreach (Entity e in StationQueries.PlatformsOf(Em, station)) sum += Em.GetComponentData<Platform>(e).CostCents;
            foreach (Entity e in StationQueries.PartsOf(Em, station))
            {
                StationPart part = Em.GetComponentData<StationPart>(e);
                sum += part.CostCents;
                if (StationPartKinds.IsUnit(part.Kind)) Assert.That(part.Position.z, Is.LessThan(0f), "the building on the old building's side");
            }

            Assert.That(sum, Is.EqualTo(value), "its value is the parts sum (X3)");
            Assert.That(StationPartPlacer.IsOpen(Em, station), Is.True, "lines may call at the converted station (#1362, B3)");
            Assert.That(Em.Exists(facility), Is.True, "the old facility is the caller's to take away");

            Entity depot = Em.CreateEntity();
            Em.AddComponentData(depot, new TransportFacility { Type = new FixedString64Bytes("rail.depot"), Position = new float3(100f, 0f, -20f) });
            Assert.That(StationPresets.Convert(Em, depot, out reason, out _), Is.EqualTo(Entity.Null));
            Assert.That(reason, Is.EqualTo(StationPresets.NoPresetFor));
        }
    }
}
