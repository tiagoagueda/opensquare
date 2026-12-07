using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.UI;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Transit systems as data (issue #434), where Unity is needed: a line
    /// proposal kept in a save names its system by id, so a package's system
    /// comes back whatever number it has after the load, and an older save's
    /// kind number maps to the built-in system with that number; the HUD's
    /// pictograms and the vehicle card's kinds come from the systems.
    /// </summary>
    public class TransitSystemsSaveTests
    {
        [TearDown]
        public void BackToTheBuiltInSystems() => TransitSystems.Use(null);

        static readonly float3[] s_Stops = { new float3(10, 0, 0), new float3(20, 0, 0) };

        static AddBusLineCommand RoundTrip(AddBusLineCommand command)
        {
            var bytes = new MemoryStream();
            using (var o = new BinaryWriter(bytes, System.Text.Encoding.UTF8, true))
            {
                command.WritePayload(o);
            }

            bytes.Position = 0;
            return (AddBusLineCommand)ProposalPayloads.Reader("transport.line")(new BinaryReader(bytes));
        }

        static List<TransitSystem> Systems(params string[] ids)
        {
            var errors = new List<string>();
            var c = new TransportContent();
            foreach (string id in ids)
            {
                c.AddFile($"{id}.toml", $"catalog = \"systems\"\n[{id}]\nname = \"{id} line\"\nguideway = \"rail\"\ntrack_kind = \"heavy\"\n" +
                    "depots = [\"rail-depot\"]\nline_tool = true\n", errors);
            }

            Assert.That(errors, Is.Empty, string.Join("\n", errors));
            return new List<TransitSystem>(c.Systems.All);
        }

        [Test]
        public void ALineProposalKeepsItsSystemById()
        {
            foreach (TransitMode builtIn in (TransitMode[])System.Enum.GetValues(typeof(TransitMode)))
            {
                AddBusLineCommand back = RoundTrip(new AddBusLineCommand(float3.zero, s_Stops, 2, 15f, false, kind: builtIn));
                Assert.That(back.Kind, Is.EqualTo(builtIn), builtIn.ToString());
            }

            Assert.That(RoundTrip(new AddBusLineCommand(float3.zero, s_Stops, 2, 15f, false)).Kind, Is.Null, "automatic stays automatic");

            // Saved with two packages' systems; loaded with the second package alone, so its system has another number.
            TransitSystems.Use(Systems("first_express", "second_express"));
            TransitMode saved = TransitSystems.Find("second_express").Mode;
            var bytes = new MemoryStream();
            using (var o = new BinaryWriter(bytes, System.Text.Encoding.UTF8, true))
            {
                new AddBusLineCommand(float3.zero, s_Stops, 2, 15f, false, kind: saved).WritePayload(o);
            }

            TransitSystems.Use(Systems("second_express"));
            TransitMode now = TransitSystems.Find("second_express").Mode;
            Assert.That(now, Is.Not.EqualTo(saved), "the test needs the number to change");
            bytes.Position = 0;
            var back2 = (AddBusLineCommand)ProposalPayloads.Reader("transport.line")(new BinaryReader(bytes));
            Assert.That(back2.Kind, Is.EqualTo(now), "found by id, not by number");

            TransitSystems.Use(null);
            bytes.Position = 0;
            var gone = (AddBusLineCommand)ProposalPayloads.Reader("transport.line")(new BinaryReader(bytes));
            Assert.That(gone.Kind, Is.Null, "a system no package has any more: automatic");
        }

        /// <summary>Layout 2 (before #434's ids) wrote the kind's number + 1: the built-in system with that number, as it was.</summary>
        [Test]
        public void AnOlderSavesKindNumberIsTheBuiltInSystem()
        {
            foreach (TransitMode builtIn in (TransitMode[])System.Enum.GetValues(typeof(TransitMode)))
            {
                var bytes = new MemoryStream();
                using (var o = new BinaryWriter(bytes, System.Text.Encoding.UTF8, true))
                {
                    foreach (float v in new[] { 1f, 0f, 2f }) o.Write(v);
                    o.Write(2);
                    foreach (float v in new[] { 10f, 0f, 0f, 20f, 0f, 0f }) o.Write(v);
                    o.Write(3);
                    o.Write(15f);
                    o.Write(false);
                    o.Write(false);
                    o.Write((byte)((byte)builtIn + 1));
                }

                bytes.Position = 0;
                var back = (AddBusLineCommand)ProposalPayloads.Reader("transport.line")(new BinaryReader(bytes));
                Assert.That(back.Kind, Is.EqualTo(builtIn), builtIn.ToString());
                Assert.That(TransitSystems.Of(back.Kind.Value).Mode, Is.EqualTo(builtIn));
            }
        }

        [Test]
        public void TheHudsPictogramsComeFromTheSystems()
        {
            foreach (TransitSystem s in TransitSystems.BuiltIn())
            {
                IconKind icon = TransitSystemIcons.Of(s.Mode);
                Assert.That(icon == IconKind.Transport, Is.EqualTo(s.Icon == "transport"), $"{s.Id}: \"{s.Icon}\" names an icon");
            }

            Assert.That(TransitSystemIcons.Parse("tram"), Is.EqualTo(IconKind.Tram));
            Assert.That(TransitSystemIcons.Parse("bus-line"), Is.EqualTo(IconKind.BusLine));
            Assert.That(TransitSystemIcons.Parse("no-such-glyph"), Is.EqualTo(IconKind.Transport));
            Assert.That(TransitSystemIcons.Parse(null), Is.EqualTo(IconKind.Transport));

            Assert.That(VehicleFacts.OfTransit(TransitMode.Metro), Is.EqualTo(VehicleKind.Train));
            Assert.That(VehicleFacts.OfTransit(TransitMode.RackRailway), Is.EqualTo(VehicleKind.Train), "a rack train is a train");
            Assert.That(VehicleFacts.OfTransit(TransitMode.Coach), Is.EqualTo(VehicleKind.Coach));
            Assert.That(VehicleFacts.OfTransit(TransitMode.Ferry), Is.EqualTo(VehicleKind.Bus), "no kind of its own yet");
        }
    }
}
