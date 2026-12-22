using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Commands.Net;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Transport;
using Unity.Entities;

namespace OpenSquare.Tests
{
    /// <summary>The player's park-and-ride ticket price (issue #720): set with the other fares, sent, saved, and kept in proposals saved before it.</summary>
    public class ParkAndRideFaresTests
    {
        readonly List<World> m_Worlds = new List<World>();
        TransitRules m_Rules;

        [SetUp]
        public void SetUp()
        {
            m_Rules = TransitRules.Current;
            TransitRules.Current = TransitRules.Default();
            TransitRules.Current.Fares.ParkAndRideTicketCents = 800;
        }

        [TearDown]
        public void TearDown()
        {
            foreach (World w in m_Worlds) w.Dispose();
            m_Worlds.Clear();
            TransitRules.Current = m_Rules;
        }

        EntityManager NewWorld()
        {
            var world = new World("Park-and-ride fares " + m_Worlds.Count);
            m_Worlds.Add(world);
            TransportEditor.GetOrCreateNetworks(world.EntityManager);
            return world.EntityManager;
        }

        static FarePolicy Policy(long ticket) =>
            new FarePolicy { Custom = true, SingleCents = 180, MonthlyPassCents = 4_000, ParkAndRideTicketCents = ticket };

        [Test]
        public void TheCommandSetsTheTicketWithTheOtherFares()
        {
            EntityManager em = NewWorld();
            var set = new SetTransitFaresCommand(Policy(600), editor: true);
            set.Apply(em, 0);
            Assert.That(set.Reason, Is.Null);
            Assert.That(FareState.Policy(em).ParkAndRideTicketCents, Is.EqualTo(600));
            Assert.That(FareState.Effective(em, TransitRules.Current.Fares).ParkAndRideTicketCents, Is.EqualTo(600));

            var none = new SetTransitFaresCommand(Policy(0), editor: true);
            none.Apply(em, 0);
            Assert.That(FareState.Effective(em, TransitRules.Current.Fares).ParkAndRideTicketCents, Is.EqualTo(0), "0: no ticket");

            var dear = new SetTransitFaresCommand(Policy(FarePolicy.MaxParkAndRideTicketCents + 1), editor: true);
            dear.Apply(em, 0);
            Assert.That(dear.Reason, Is.Not.Null, "out of range, refused with its reason");
            Assert.That(FareState.Policy(em).ParkAndRideTicketCents, Is.EqualTo(0));

            // Back to the ruleset's prices: the ruleset's ticket again.
            var back = new SetTransitFaresCommand(new FarePolicy { Custom = false }, editor: true);
            back.Apply(em, 0);
            Assert.That(FareState.Effective(em, TransitRules.Current.Fares).ParkAndRideTicketCents, Is.EqualTo(800));
        }

        [Test]
        public void TheTicketTravelsAndIsKeptInTheApprovedCopy()
        {
            var set = new SetTransitFaresCommand(Policy(650), editor: false);
            var sent = (SetTransitFaresCommand)CommandCodec.Decode(CommandCodec.Encode(set));
            Assert.That(sent.ParkAndRideTicketCents, Is.EqualTo(650));
            Assert.That(sent.Policy().ParkAndRideTicketCents, Is.EqualTo(650));
            Assert.That(set.AsApproved().ParkAndRideTicketCents, Is.EqualTo(650));
            Assert.That(set.AsApproved().Approved, Is.True);
        }

        [Test]
        public void ProposalPayloadsKeepTheTicketAndOldOnesLoadWithTheRulesets()
        {
            var set = new SetTransitFaresCommand(Policy(650), editor: false).AsApproved();
            var bytes = new MemoryStream();
            using (var o = new BinaryWriter(bytes, System.Text.Encoding.UTF8, true)) set.WritePayload(o);
            bytes.Position = 0;
            var back = (SetTransitFaresCommand)ProposalPayloads.Reader("transport.fares")(new BinaryReader(bytes));
            Assert.That(back.ParkAndRideTicketCents, Is.EqualTo(650));
            Assert.That(back.SingleCents, Is.EqualTo(180));
            Assert.That(back.Approved, Is.True);

            // The first layout: no ticket after the editor and approved flags.
            var old = new MemoryStream();
            using (var o = new BinaryWriter(old, System.Text.Encoding.UTF8, true))
            {
                o.Write(true);
                o.Write(150L);
                o.Write(3_500L);
                o.Write(20L);
                o.Write(100f);
                o.Write(200f);
                o.Write(1);
                o.Write(1_500f);
                o.Write(false);
                o.Write(true);
            }

            old.Position = 0;
            var read = (SetTransitFaresCommand)ProposalPayloads.Reader("transport.fares")(new BinaryReader(old));
            Assert.That(read.SingleCents, Is.EqualTo(150));
            Assert.That(read.Rings, Is.EqualTo(new[] { 1_500f }));
            Assert.That(read.Approved, Is.True);
            Assert.That(read.ParkAndRideTicketCents, Is.EqualTo(FarePolicy.RulesetTicket));
            Assert.That(read.Policy().Apply(TransitRules.Current.Fares).ParkAndRideTicketCents, Is.EqualTo(800), "the ruleset's ticket");
        }

        [Test]
        public void TheTicketIsSavedWithTheFares()
        {
            EntityManager em = NewWorld();
            new SetTransitFaresCommand(Policy(450), editor: true).Apply(em, 0);

            var sections = new SaveSection[] { new TransportSaveSection() };
            var warnings = new List<string>();
            List<SaveChunk> chunks = WorldSaver.Capture(em, sections, warnings);
            EntityManager loaded = NewWorld();
            WorldSaver.Restore(loaded, chunks, sections, warnings);
            Assert.That(warnings, Is.Empty, string.Join("\n", warnings));
            Assert.That(FareState.Policy(loaded).ParkAndRideTicketCents, Is.EqualTo(450));
            Assert.That(FareState.Effective(loaded, TransitRules.Current.Fares).ParkAndRideTicketCents, Is.EqualTo(450));
            Assert.That(WorldSaver.StateHash(loaded, sections), Is.EqualTo(WorldSaver.StateHash(em, sections)));
        }
    }
}
