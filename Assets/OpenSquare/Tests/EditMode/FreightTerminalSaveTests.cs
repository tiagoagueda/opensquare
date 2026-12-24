using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Terrain;
using OpenSquare.Simulation.Freight;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Transport;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>Freight terminals in a save (#1363): what is written is what is read, byte for byte the second time; a save without the section has none.</summary>
    public class FreightTerminalSaveTests
    {
        const string Section = "transport.freight-terminals";
        static readonly float3 YardAt = new float3(400f, 0f, 300f);
        static readonly SaveSection[] Sections = { new RoadSaveSection(), new JunctionSaveSection(), new TransportSaveSection(), new FreightTerminalSaveSection() };

        World m_World;
        bool m_Editor;

        EntityManager Em => m_World.EntityManager;

        [SetUp]
        public void SetUp()
        {
            m_World = new World("freight terminal save");
            Entity clock = Em.CreateEntity(typeof(Core.SimClock));
            Em.SetComponentData(clock, Core.SimClock.Create(1, GameCalendar.DefaultStartMs));
            m_Editor = Core.GameSession.IsScenarioEditor;
            Core.GameSession.IsScenarioEditor = false;
            FreightFixtures.ResetRules();
        }

        [TearDown]
        public void TearDown()
        {
            Core.GameSession.IsScenarioEditor = m_Editor;
            EconomySession.Reset();
            m_World.Dispose();
        }

        void Do<T>(T command) where T : ISimCommand
        {
            Assert.That((command as IValidatedCommand)?.Validate(), Is.Null);
            command.Apply(Em, 1);
        }

        Entity Only<T>() where T : unmanaged, IComponentData
        {
            List<Entity> all = FreightQueries.All<T>(Em);
            Assert.That(all.Count, Is.EqualTo(1), typeof(T).Name);
            return all[0];
        }

        Entity Track(float z)
        {
            CrossSection section = RoadPresets.Get(RailPresets.Compose(RailKind.Heavy, 1, Electrification.None, RailRules.Current).Id).Clone();
            section.SpeedLimit = 40f / 3.6f;
            Assert.That(RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(0f, 0f, z), new float3(600f, 0f, z)), section, TerraformContext.ScenarioEditor, out _), Is.GreaterThan(0));
            return RoadNetworkEditor.FindSegment(Em, new float3(375f, 0f, z), RoadSpec.SnapRadius, out _);
        }

        void RoundTrip()
        {
            var warnings = new List<string>();
            List<SaveChunk> first = WorldSaver.Capture(Em, Sections, warnings);
            WorldSaver.Restore(Em, first, Sections, warnings);
            Assert.That(warnings, Is.Empty);
            List<SaveChunk> second = WorldSaver.Capture(Em, Sections, warnings);
            Assert.That(second.Find(c => c.Id == Section).Data, Is.EqualTo(first.Find(c => c.Id == Section).Data), "saved again, the same bytes");
        }

        [Test]
        public void ADrawnTerminalIsSavedWhole()
        {
            Track(0f);
            Assert.That(FreightEditor.SetRole(Em, Track(300f), FreightTrackRole.Arrival, out _), Is.True);
            Do(new DrawLoadingPlaceCommand(new float3(375f, 0f, 0f), 300f, 450f, -1, 20f, LoadingPlaceKind.ContainerPad, PlaceFlags.None, TankProduct.None));
            Do(new PlaceFreightStorageCommand(new float2(375f, 50f), new float2(60f, 30f), 0f, FreightStorageKind.ContainerStack, 0, TankProduct.None, PlaceFlags.None));
            Entity terminal = Only<FreightTerminal>();
            FreightEditor.AddPart(Em, new TerminalPart { Kind = TerminalPartKind.Gate, Terminal = terminal, Centre = new float2(375f, 90f), Yaw = 15f, Lanes = 3, ValueCents = 7, PaidCents = 5 });
            FreightEditor.Rename(Em, terminal, "Docks");
            FreightEditor.SetHours(Em, terminal, new OpeningHours(300, 1_200, 0b11111));
            FreightEditor.SetConnection(Em, terminal, YardConnection.Signalled);
            FreightEditor.SetTrain(Em, terminal, "a.pack/loco", "a.pack/wagon");
            FreightTerminal t = Em.GetComponentData<FreightTerminal>(terminal);
            t.Operator = new FixedString32Bytes("cargo-co");
            Em.SetComponentData(terminal, t);
            LoadingPlace place = Em.GetComponentData<LoadingPlace>(Only<LoadingPlace>());
            FreightStorage store = Em.GetComponentData<FreightStorage>(Only<FreightStorage>());
            t = Em.GetComponentData<FreightTerminal>(terminal);

            RoundTrip();

            Entity loaded = Only<FreightTerminal>();
            Assert.That(Em.GetComponentData<FreightTerminal>(loaded), Is.EqualTo(t));
            FreightTerminalTrain train = Em.GetComponentData<FreightTerminalTrain>(loaded);
            Assert.That(train.Train.ToString(), Is.EqualTo("a.pack/loco|a.pack/wagon"));
            Assert.That(train.Automatic, Is.Zero);

            LoadingPlace p = Em.GetComponentData<LoadingPlace>(Only<LoadingPlace>());
            Assert.That(p.Terminal, Is.EqualTo(loaded));
            Assert.That(p.Segment, Is.EqualTo(RoadNetworkEditor.FindSegment(Em, new float3(375f, 0f, 0f), RoadSpec.SnapRadius, out _)));
            Assert.That((p.Kind, p.From, p.To, p.Side, p.Width, p.ValueCents, p.PaidCents), Is.EqualTo((place.Kind, place.From, place.To, place.Side, place.Width, place.ValueCents, place.PaidCents)));
            FreightStorage s = Em.GetComponentData<FreightStorage>(Only<FreightStorage>());
            Assert.That(s.Terminal, Is.EqualTo(loaded));
            Assert.That((s.Kind, s.ValueCents, s.PaidCents), Is.EqualTo((store.Kind, store.ValueCents, store.PaidCents)));
            Assert.That(math.all(s.Centre == store.Centre) && math.all(s.Size == store.Size), Is.True);
            TerminalPart g = Em.GetComponentData<TerminalPart>(Only<TerminalPart>());
            Assert.That((g.Lanes, g.Yaw, g.ValueCents, g.PaidCents), Is.EqualTo(((byte)3, 15f, 7L, 5L)));

            Assert.That(FreightQueries.RoleOf(Em, p.Segment), Is.EqualTo(FreightTrackRole.Loading));
            Assert.That(FreightQueries.RoleOf(Em, RoadNetworkEditor.FindSegment(Em, new float3(375f, 0f, 300f), RoadSpec.SnapRadius, out _)), Is.EqualTo(FreightTrackRole.Arrival));
            Assert.That(FreightNumbers.PeekNext(Em), Is.EqualTo(2), "a number is never given again");
        }

        [Test]
        public void AConvertedYardStaysConverted()
        {
            TransportEditor.GetOrCreateNetworks(Em);
            Entity yard = Em.CreateEntity(typeof(TransportFacility));
            Em.SetComponentData(yard, new TransportFacility { Type = new FixedString64Bytes("rail.goods.shed"), Position = YardAt });
            ulong id = PersistentIds.Assign(Em, yard);
            var convert = new ConvertYardCommand(YardAt);
            Do(convert);
            Assert.That(convert.Reason, Is.Null);
            int places = FreightQueries.All<LoadingPlace>(Em).Count, stores = FreightQueries.All<FreightStorage>(Em).Count;
            Assert.That(places, Is.GreaterThan(0));

            RoundTrip();

            FreightTerminal t = Em.GetComponentData<FreightTerminal>(Only<FreightTerminal>());
            Assert.That(PersistentIds.Of(Em, t.Facility), Is.EqualTo(id));
            Assert.That(t.LegacyAccess, Is.EqualTo(1));
            Assert.That(YardConversion.CanConvert(Em, t.Facility), Is.False);
            Assert.That((FreightQueries.All<LoadingPlace>(Em).Count, FreightQueries.All<FreightStorage>(Em).Count), Is.EqualTo((places, stores)));
            foreach (Entity e in FreightQueries.All<LoadingPlace>(Em))
            {
                Assert.That(Em.GetComponentData<LoadingPlace>(e).Flags & (PlaceFlags.Exempt | PlaceFlags.Legacy), Is.EqualTo(PlaceFlags.Exempt | PlaceFlags.Legacy));
            }
        }

        [Test]
        public void ASaveWithoutTheSectionHasNoTerminals()
        {
            Track(0f);
            Do(new DrawLoadingPlaceCommand(new float3(375f, 0f, 0f), 300f, 450f, -1, 20f, LoadingPlaceKind.ContainerPad, PlaceFlags.None, TankProduct.None));
            var warnings = new List<string>();
            List<SaveChunk> older = WorldSaver.Capture(Em, Sections, warnings);
            Assert.That(older.RemoveAll(c => c.Id == Section), Is.EqualTo(1));
            WorldSaver.Restore(Em, older, Sections, warnings);
            Assert.That(FreightQueries.Any(Em), Is.False);
            Assert.That(FreightQueries.All<LoadingPlace>(Em), Is.Empty);
            Assert.That(FreightQueries.All<FreightTrack>(Em), Is.Empty);
            Assert.That(FreightNumbers.PeekNext(Em), Is.EqualTo(1));
        }
    }
}
