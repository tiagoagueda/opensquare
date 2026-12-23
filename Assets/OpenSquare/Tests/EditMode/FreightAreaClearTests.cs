using System.Collections.Generic;
using System.Linq;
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
using OpenSquare.Core.Undo;
using OpenSquare.Simulation.Freight;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Transport;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The area bulldozer takes loading places, stores and gates (#1363), and its undo puts them back as they stood: the same
    /// terminal, for nothing, only for who took them, and once. The undo kind is 36.
    /// </summary>
    public class FreightAreaClearTests
    {
        const int Me = 0, Other = 1;
        static readonly float3 YardAt = new float3(2_000f, 0f, 300f);

        World m_World;
        bool m_Editor;

        EntityManager Em => m_World.EntityManager;

        [SetUp]
        public void SetUp()
        {
            m_World = new World("freight area clear");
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

        T Do<T>(T command) where T : ISimCommand
        {
            Assert.That((command as IValidatedCommand)?.Validate(), Is.Null);
            command.Apply(Em, 1);
            return command;
        }

        Entity Only<T>() where T : unmanaged, IComponentData
        {
            List<Entity> all = FreightQueries.All<T>(Em);
            Assert.That(all.Count, Is.EqualTo(1), typeof(T).Name);
            return all[0];
        }

        // A track with a container pad and a stack beside it, one terminal.
        void Terminal()
        {
            CrossSection section = RoadPresets.Get(RailPresets.Compose(RailKind.Heavy, 1, Electrification.None, RailRules.Current).Id).Clone();
            section.SpeedLimit = 40f / 3.6f;
            Assert.That(RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(float3.zero, new float3(600f, 0f, 0f)), section, TerraformContext.ScenarioEditor, out _), Is.GreaterThan(0));
            Assert.That(Do(new DrawLoadingPlaceCommand(new float3(375f, 0f, 0f), 300f, 450f, -1, 20f, LoadingPlaceKind.ContainerPad, PlaceFlags.None, TankProduct.None)).Reason, Is.Null);
            Assert.That(Do(new PlaceFreightStorageCommand(new float2(375f, 50f), new float2(60f, 30f), 0f, FreightStorageKind.ContainerStack, 0, TankProduct.None, PlaceFlags.None)).Reason, Is.Null);
            Entity terminal = Only<FreightTerminal>();
            FreightEditor.Rename(Em, terminal, "Docks");
            FreightTerminal t = Em.GetComponentData<FreightTerminal>(terminal);
            t.Operator = new FixedString32Bytes("cargo-co");
            Em.SetComponentData(terminal, t);
        }

        // Finds, keeps the undo and removes, as the tool does; the removals are noted as every machine does.
        RestoreAreaFreightCommand Clear(AreaSelection area, bool roads, out List<AreaBulldoze.Item> chosen)
        {
            DemolitionFilter filter = roads ? DemolitionFilter.Transport | DemolitionFilter.Roads : DemolitionFilter.Transport;
            chosen = AreaBulldoze.Find(Em, area).Select(filter, out int leftOut);
            Assert.That(leftOut, Is.Zero);
            UndoEntry<ISimCommand> entry = AreaClearUndo.EntriesFor(chosen, 1, 5.0).Find(e => e.Kind == UndoKind.AreaClearFreight);
            foreach (AreaBulldoze.Item item in chosen)
            {
                Do(item.Command);
                UndoLedger.Note(Em, item.Command, Me);
            }

            var restore = (RestoreAreaFreightCommand)entry?.Inverse;
            if (restore != null) restore.Issuer = Me;
            return restore;
        }

        string Records() => string.Join("\n",
            FreightQueries.All<FreightTerminal>(Em).Select(e => { FreightTerminal t = Em.GetComponentData<FreightTerminal>(e); return $"{PersistentIds.Of(Em, e)} {t.Number} {t.Name} {t.GateX} {t.GateZ} {t.Connection} {t.LegacyAccess} {t.Operator} {PersistentIds.Of(Em, t.Facility)}"; })
            .Concat(FreightQueries.All<LoadingPlace>(Em).Select(e => { LoadingPlace p = Em.GetComponentData<LoadingPlace>(e); return $"{PersistentIds.Of(Em, e)} {PersistentIds.Of(Em, p.Terminal)} {PersistentIds.Of(Em, p.Segment)} {p.Kind} {p.Flags} {p.From} {p.To} {p.Side} {p.Width} {p.Centre} {p.Size} {p.Yaw} {p.Positions} {p.ValueCents} {p.PaidCents}"; }))
            .Concat(FreightQueries.All<FreightStorage>(Em).Select(e => { FreightStorage p = Em.GetComponentData<FreightStorage>(e); return $"{PersistentIds.Of(Em, e)} {PersistentIds.Of(Em, p.Terminal)} {p.Kind} {p.Flags} {p.Centre} {p.Size} {p.Yaw} {p.Step} {p.CapTonnes} {p.ValueCents} {p.PaidCents}"; }))
            .Concat(FreightQueries.All<TerminalPart>(Em).Select(e => { TerminalPart p = Em.GetComponentData<TerminalPart>(e); return $"{PersistentIds.Of(Em, e)} {PersistentIds.Of(Em, p.Terminal)} {p.Kind} {p.Centre} {p.Yaw} {p.Lanes} {p.ValueCents} {p.PaidCents}"; })));

        [Test]
        public void ATerminalIsTakenAndComesBackAsItWas()
        {
            Terminal();
            string before = Records();
            RestoreAreaFreightCommand restore = Clear(AreaSelection.Drag(250f, -40f, 500f, 100f), false, out List<AreaBulldoze.Item> chosen);
            Assert.That(chosen.Count, Is.EqualTo(2), "a place and a store");
            Assert.That(FreightQueries.Any(Em), Is.False);
            Do(restore);
            Assert.That(restore.Undone, Is.EqualTo(2), restore.Reason);
            Assert.That(Records(), Is.EqualTo(before));
        }

        [Test]
        public void OnlyWhoTookThemGetsThemBackAndOnce()
        {
            Terminal();
            RestoreAreaFreightCommand restore = Clear(AreaSelection.Drag(250f, -40f, 500f, 100f), false, out _);
            restore.Issuer = Other;
            Do(restore);
            Assert.That(restore.Undone, Is.Zero);
            Assert.That(restore.Reason, Is.EqualTo(UndoLedger.NotYours));

            var forged = new RestoreAreaFreightCommand(1, restore.Record.Select((b, i) => i == restore.Record.Length - 5 ? (byte)(b ^ 1) : b).ToArray(), null, null, null, null, null) { Issuer = Me };
            forged.Apply(Em, 1);
            Assert.That(FreightQueries.All<LoadingPlace>(Em).Count + FreightQueries.All<FreightStorage>(Em).Count, Is.LessThan(2), "not what was taken");

            restore.Issuer = Me;
            restore.Apply(Em, 1);
            string now = Records();
            restore.Apply(Em, 1);
            Assert.That(Records(), Is.EqualTo(now), "not twice");
        }

        [Test]
        public void APartOfATerminalGoesAloneAndComesBackToIt()
        {
            Terminal();
            Entity terminal = Only<FreightTerminal>();
            RestoreAreaFreightCommand restore = Clear(AreaSelection.Drag(330f, 25f, 420f, 90f), true, out List<AreaBulldoze.Item> chosen);
            Assert.That(chosen.Count, Is.EqualTo(1), "the stack only");
            Only<LoadingPlace>();
            Do(restore);
            Assert.That(Em.GetComponentData<FreightStorage>(Only<FreightStorage>()).Terminal, Is.EqualTo(terminal));
        }

        [Test]
        public void ItsTrackGoesAfterItAndThenThePlaceStaysGone()
        {
            Terminal();
            RestoreAreaFreightCommand restore = Clear(AreaSelection.Drag(-20f, -60f, 640f, 120f), true, out _);
            Assert.That(FreightQueries.All<RoadSegment>(Em), Is.Empty, "the place went first, so the track could go");
            Do(restore);
            Assert.That(restore.Undone, Is.EqualTo(1), "the stack");
            Assert.That(restore.Reason, Is.EqualTo(FreightQueries.NoTrack));
            Assert.That(FreightQueries.All<LoadingPlace>(Em), Is.Empty);
        }

        [Test]
        public void SomethingBuiltInItsPlaceSinceStays()
        {
            Terminal();
            RestoreAreaFreightCommand restore = Clear(AreaSelection.Drag(330f, 25f, 420f, 90f), false, out _);
            Assert.That(Do(new PlaceFreightStorageCommand(new float2(375f, 50f), new float2(40f, 20f), 0f, FreightStorageKind.ContainerStack, 0, TankProduct.None, PlaceFlags.None)).Reason, Is.Null);
            Do(restore);
            Assert.That(restore.Undone, Is.Zero);
            Assert.That(restore.Reason, Is.EqualTo(FreightQueries.PlaceThere));
        }

        [Test]
        public void AConvertedYardIsTakenByItsPartsAndIsTheSameYardAgain()
        {
            TransportEditor.GetOrCreateNetworks(Em);
            Entity yard = Em.CreateEntity(typeof(TransportFacility));
            Em.SetComponentData(yard, new TransportFacility { Type = new FixedString64Bytes("rail.goods.shed"), Position = YardAt });
            PersistentIds.Assign(Em, yard);
            Assert.That(Do(new ConvertYardCommand(YardAt)).Reason, Is.Null);
            string before = Records();

            RestoreAreaFreightCommand restore = Clear(AreaSelection.Drag(YardAt.x - 200f, YardAt.z - 200f, YardAt.x + 200f, YardAt.z + 200f), false, out List<AreaBulldoze.Item> chosen);
            Assert.That(chosen.Any(i => i.Command is RemoveTransportFacilityCommand), Is.False, "the yard itself is not in the count");
            Assert.That(FreightQueries.Any(Em), Is.False);
            Assert.That(TransportEditor.Facilities(Em), Is.Empty, "it went with its last part");

            Do(restore);
            Assert.That(restore.Undone, Is.EqualTo(chosen.Count), restore.Reason);
            Assert.That(Records(), Is.EqualTo(before), "with the key the goods that wait know it by");
            Assert.That(TransportEditor.Facilities(Em).Count, Is.EqualTo(1));
        }

        [Test]
        public void ADamagedListIsRefused()
        {
            Assert.That(new RestoreAreaFreightCommand(1, new byte[] { 1, 2, 3 }, null, null, null, null, null).Validate(), Is.Not.Null);
            Assert.That(new RestoreAreaFreightCommand(1, null, new ulong[] { 1 }, null, null, null, null).Validate(), Is.Not.Null);
            Terminal();
            RestoreAreaFreightCommand restore = RestoreAreaFreightCommand.Of(Em, Only<LoadingPlace>());
            Assert.That(restore.Validate(), Is.Null);
            Assert.That(restore.PlacesIn(Em).Count(), Is.EqualTo(1));
            Assert.That(RestoreAreaFreightCommand.Of(Em, Only<FreightTerminal>()), Is.Null);
        }
    }
}
