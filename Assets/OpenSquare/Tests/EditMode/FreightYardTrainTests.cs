using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Modding;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Transport;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The player picks the train a freight yard sends out (#919):
    /// <see cref="SetFreightYardTrainCommand"/> checks the stock against the
    /// yard's track and sets <see cref="FreightYardTrain"/>, the yard sends
    /// that train, and the choice is saved with the facilities; the player
    /// sets the yard's gauge and power (<see cref="SetFreightYardTrackCommand"/>).
    /// </summary>
    public class FreightYardTrainTests
    {
        const string Diesel = "core.vehicles-germany/de-freight-diesel";
        const string Electric = "core.vehicles-germany/de-freight-electric";
        const string Hopper = "core.vehicles-germany/de-hopper-wagon";
        const string Tank = "core.vehicles-germany/de-tank-wagon";

        static readonly float3 YardAt = new float3(100f, 0f, 50f);

        readonly List<World> m_Worlds = new List<World>();
        ModPackage m_Germany;

        [SetUp]
        public void SetUp()
        {
            CommandQueue.Clear();
            RailRules.Current = null;
            FreightTrains.Clear();
            m_Germany = ModPackage.Open(Path.Combine(Application.streamingAssetsPath, "Packages", "core.vehicles-germany"));
            var errors = new List<string>();
            AssetCatalog.Use(AssetCatalog.Build(new[] { m_Germany }, errors));
            Assert.That(errors, Is.Empty, string.Join("\n", errors));
        }

        [TearDown]
        public void TearDown()
        {
            CommandQueue.Clear();
            foreach (World w in m_Worlds) w.Dispose();
            m_Worlds.Clear();
            AssetCatalog.Use(null);
            FreightTrains.Clear();
            RailRules.Current = null;
            m_Germany?.Dispose();
            m_Germany = null;
        }

        /// <summary>A world with one freight yard (four sidings) at <see cref="YardAt"/>, and no track near it: unwired main-line track.</summary>
        EntityManager NewWorld(out Entity yard)
        {
            var world = new World("Freight yard train " + m_Worlds.Count);
            m_Worlds.Add(world);
            EntityManager em = world.EntityManager;
            TransportEditor.GetOrCreateNetworks(em);
            yard = em.CreateEntity();
            em.AddComponentData(yard, new TransportFacility { Type = new FixedString64Bytes("rail.freight.sidings"), Position = YardAt, Yaw = 0f });
            return em;
        }

        static string Apply(EntityManager em, SetFreightYardTrainCommand command)
        {
            Assert.That(command.Validate(), Is.Null);
            command.Apply(em, 0);
            return command.Reason;
        }

        [Test]
        public void TheCommandSetsAndClearsTheYardsTrain()
        {
            EntityManager em = NewWorld(out Entity yard);
            uint version = TransportEditor.Version(em);

            Assert.That(Apply(em, new SetFreightYardTrainCommand(YardAt.xz, Diesel, Hopper)), Is.Null);
            Assert.That(em.HasComponent<FreightYardTrain>(yard), Is.True);
            FreightYardTrain train = em.GetComponentData<FreightYardTrain>(yard);
            Assert.That(train.Locomotive.ToString(), Is.EqualTo(Diesel));
            Assert.That(train.Wagons.ToString(), Is.EqualTo(Hopper));
            Assert.That(TransportEditor.Version(em), Is.Not.EqualTo(version), "the freight services are made again");

            // The yard now sends that train; the sidings hold it if it fits.
            TransitVehicleType sent = TransportSystem.YardTrain(em, yard);
            Assert.That(sent.Id, Is.EqualTo(FreightTrains.TypeIdOf(Diesel, Hopper)));
            Assert.That(sent.MiddleAssetId, Is.EqualTo(Hopper));

            Assert.That(Apply(em, new SetFreightYardTrainCommand(YardAt.xz, Diesel, Tank)), Is.Null, "other wagons");
            Assert.That(em.GetComponentData<FreightYardTrain>(yard).Wagons.ToString(), Is.EqualTo(Tank));

            Assert.That(Apply(em, new SetFreightYardTrainCommand(YardAt.xz, string.Empty, string.Empty)), Is.Null, "back to the container train");
            Assert.That(em.HasComponent<FreightYardTrain>(yard), Is.False);
            Assert.That(TransportSystem.YardTrain(em, yard), Is.SameAs(RailFreight.Train));
        }

        [Test]
        public void StockThatDoesNotFitTheYardIsRefused()
        {
            EntityManager em = NewWorld(out Entity yard);

            // No wires reach the yard: an electric locomotive cannot work it.
            Assert.That(Apply(em, new SetFreightYardTrainCommand(YardAt.xz, Electric, Hopper)), Is.Not.Null);
            Assert.That(em.HasComponent<FreightYardTrain>(yard), Is.False);

            Assert.That(Apply(em, new SetFreightYardTrainCommand(YardAt.xz, Hopper, Diesel)), Is.Not.Null, "the wrong way round");
            Assert.That(Apply(em, new SetFreightYardTrainCommand(YardAt.xz, "someone.trains/ghost", Hopper)), Is.Not.Null, "not loaded");
            Assert.That(Apply(em, new SetFreightYardTrainCommand(new float2(900f, 900f), Diesel, Hopper)), Is.Not.Null, "no yard there");
            Assert.That(em.HasComponent<FreightYardTrain>(yard), Is.False);

            // Malformed commands are stopped before they are applied.
            Assert.That(new SetFreightYardTrainCommand(YardAt.xz, Diesel, string.Empty).Validate(), Is.Not.Null, "both or neither");
            Assert.That(new SetFreightYardTrainCommand(YardAt.xz, new string('x', 400), Hopper).Validate(), Is.Not.Null);
            Assert.That(new SetFreightYardTrainCommand(new float2(float.NaN, 0f), Diesel, Hopper).Validate(), Is.Not.Null);

            // A choice whose stock is no longer loaded sends the container train.
            em.AddComponentData(yard, new FreightYardTrain { Locomotive = "someone.trains/ghost", Wagons = Hopper });
            Assert.That(TransportSystem.YardTrain(em, yard), Is.SameAs(RailFreight.Train));
        }

        [Test]
        public void TheChoiceIsSavedWithTheYard()
        {
            EntityManager em = NewWorld(out Entity yard);
            Entity other = em.CreateEntity();
            em.AddComponentData(other, new TransportFacility { Type = new FixedString64Bytes("rail.goods.shed"), Position = new float3(-300f, 0f, 0f) });
            Assert.That(Apply(em, new SetFreightYardTrainCommand(YardAt.xz, Diesel, Tank)), Is.Null);

            var sections = new SaveSection[] { new TransportSaveSection() };
            var warnings = new List<string>();
            List<SaveChunk> chunks = WorldSaver.Capture(em, sections, warnings);
            ulong hash = WorldSaver.StateHash(em, sections);

            EntityManager loaded = NewWorld(out Entity _);
            WorldSaver.Restore(loaded, chunks, sections, warnings);
            Assert.That(warnings, Is.Empty, string.Join("\n", warnings));

            int yards = 0, chosen = 0;
            foreach ((Entity e, TransportFacility f) in TransportEditor.Facilities(loaded))
            {
                yards++;
                if (!loaded.HasComponent<FreightYardTrain>(e)) continue;
                chosen++;
                Assert.That(f.Type.ToString(), Is.EqualTo("rail.freight.sidings"));
                FreightYardTrain train = loaded.GetComponentData<FreightYardTrain>(e);
                Assert.That(train.Locomotive.ToString(), Is.EqualTo(Diesel));
                Assert.That(train.Wagons.ToString(), Is.EqualTo(Tank));
                Assert.That(TransportSystem.YardTrain(loaded, e).Id, Is.EqualTo(FreightTrains.TypeIdOf(Diesel, Tank)));
            }

            Assert.That(yards, Is.EqualTo(2));
            Assert.That(chosen, Is.EqualTo(1), "the goods shed kept the container train");

            Assert.That(WorldSaver.StateHash(loaded, sections), Is.EqualTo(hash), "the loaded yards are the saved ones");
        }

        [Test]
        public void ThePlayerSetsTheYardsGaugeAndPower()
        {
            EntityManager em = NewWorld(out Entity yard);
            int standard = RailRules.StandardGaugeMm;

            // Wired by the player: an electric locomotive may now be chosen.
            var wire = new SetFreightYardTrackCommand(YardAt.xz, false, standard, true, false);
            Assert.That(wire.Validate(), Is.Null);
            wire.Apply(em, 0);
            Assert.That(wire.Reason, Is.Null);
            Assert.That(em.GetComponentData<FreightYardTrack>(yard).Track, Is.EqualTo(new YardTrack(standard, true, false)));
            Assert.That(TransportSystem.TrackOf(em, yard, null), Is.EqualTo(new YardTrack(standard, true, false)));
            Assert.That(Apply(em, new SetFreightYardTrainCommand(YardAt.xz, Electric, Hopper)), Is.Null);

            // Taking the wires away clears the electric train, which no longer fits: the container train again.
            var unwire = new SetFreightYardTrackCommand(YardAt.xz, false, standard, false, false);
            unwire.Apply(em, 0);
            Assert.That(unwire.Reason, Is.Null);
            Assert.That(unwire.ClearedTrain, Is.True);
            Assert.That(em.HasComponent<FreightYardTrain>(yard), Is.False);

            // A diesel train stays when the wires come back.
            Assert.That(Apply(em, new SetFreightYardTrainCommand(YardAt.xz, Diesel, Hopper)), Is.Null);
            wire.Apply(em, 0);
            Assert.That(em.HasComponent<FreightYardTrain>(yard), Is.True);

            // Saved and read back with the yard.
            var sections = new SaveSection[] { new TransportSaveSection() };
            var warnings = new List<string>();
            List<SaveChunk> chunks = WorldSaver.Capture(em, sections, warnings);
            EntityManager loaded = NewWorld(out Entity _);
            WorldSaver.Restore(loaded, chunks, sections, warnings);
            Assert.That(warnings, Is.Empty, string.Join("\n", warnings));
            int set = 0;
            foreach ((Entity e, TransportFacility _) in TransportEditor.Facilities(loaded))
            {
                if (!loaded.HasComponent<FreightYardTrack>(e)) continue;
                set++;
                Assert.That(loaded.GetComponentData<FreightYardTrack>(e).Track, Is.EqualTo(new YardTrack(standard, true, false)));
            }

            Assert.That(set, Is.EqualTo(1));
            Assert.That(WorldSaver.StateHash(loaded, sections), Is.EqualTo(WorldSaver.StateHash(em, sections)));

            // Back to the track nearest it: none here, so unwired main line, and the diesel stays.
            var nearest = SetFreightYardTrackCommand.ToNearest(YardAt.xz);
            Assert.That(nearest.Validate(), Is.Null);
            nearest.Apply(em, 0);
            Assert.That(em.HasComponent<FreightYardTrack>(yard), Is.False);
            Assert.That(nearest.ClearedTrain, Is.False);

            // A gauge the rules do not have, or no number at all, is refused.
            var odd = new SetFreightYardTrackCommand(YardAt.xz, false, 1234, false, false);
            Assert.That(odd.Validate(), Is.Null);
            odd.Apply(em, 0);
            Assert.That(odd.Reason, Is.Not.Null);
            Assert.That(em.HasComponent<FreightYardTrack>(yard), Is.False);
            Assert.That(new SetFreightYardTrackCommand(YardAt.xz, false, 10, false, false).Validate(), Is.Not.Null);
            Assert.That(new SetFreightYardTrackCommand(new float2(float.NaN, 0f), true, 0, false, false).Validate(), Is.Not.Null);
            var nowhere = new SetFreightYardTrackCommand(new float2(900f, 900f), false, standard, true, false);
            nowhere.Apply(em, 0);
            Assert.That(nowhere.Reason, Is.Not.Null);
        }
    }
}
