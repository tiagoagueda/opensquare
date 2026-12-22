using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core.Pins;
using Unity.Entities;

namespace OpenSquare.Tests
{
    /// <summary>The map pin commands (#806): applying (neither command touches the entity world), and the hostile copy a peer could send.</summary>
    public class MapPinCommandTests
    {
        [SetUp]
        public void SetUp()
        {
            MapPins.Reset();
        }

        [TearDown]
        public void TearDown()
        {
            MapPins.Reset();
        }

        [Test]
        public void APlacedPinIsOwnedByTheIssuerAndCleaned()
        {
            var place = new PlaceMapPinCommand(100f, -50f, "  Park\nhere ", true, 2) { Issuer = 3 };
            Assert.That(place.Validate(), Is.Null);
            place.Apply(default(EntityManager), 1);
            Assert.That(place.Applied, Is.True);
            MapPin pin = MapPins.Current.Pins[0];
            Assert.That(pin.Owner, Is.EqualTo(3));
            Assert.That(pin.Text, Is.EqualTo("Park here"));
            Assert.That(pin.Shared, Is.True);
        }

        [Test]
        public void AnotherPlayersPinIsNotTakenDown()
        {
            new PlaceMapPinCommand(0f, 0f, "mine", true, 0) { Issuer = 1 }.Apply(default(EntityManager), 1);
            int id = MapPins.Current.Pins[0].Id;
            var theirs = new RemoveMapPinCommand(id) { Issuer = 2 };
            theirs.Apply(default(EntityManager), 2);
            Assert.That(theirs.Applied, Is.False);
            Assert.That(theirs.Reason, Is.Not.Null);
            Assert.That(MapPins.Current.Pins.Count, Is.EqualTo(1));
            var mine = new RemoveMapPinCommand(id) { Issuer = 1 };
            mine.Apply(default(EntityManager), 3);
            Assert.That(mine.Applied, Is.True);
            Assert.That(MapPins.Current.Pins.Count, Is.EqualTo(0));
        }

        [Test]
        public void ATextOrPlaceAPeerCouldSendIsRefused()
        {
            // A peer's copy is made without the constructor: build the fields as a decoder would.
            Assert.That(Peer(float.NaN, 0f, "x", 0).Validate(), Is.Not.Null);
            Assert.That(Peer(0f, 9000f, "x", 0).Validate(), Is.Not.Null);
            Assert.That(Peer(0f, 0f, new string('a', 5000), 0).Validate(), Is.Not.Null);
            Assert.That(Peer(0f, 0f, "line\nbreak", 0).Validate(), Is.Not.Null);
            Assert.That(Peer(0f, 0f, "x", 200).Validate(), Is.Not.Null);
            Assert.That(Peer(0f, 0f, "fine", 1).Validate(), Is.Null);
        }

        static PlaceMapPinCommand Peer(float x, float z, string text, byte colour)
        {
            var c = (PlaceMapPinCommand)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(PlaceMapPinCommand));
            Set(c, "X", x);
            Set(c, "Z", z);
            Set(c, "Text", text);
            Set(c, "Colour", colour);
            return c;
        }

        static void Set(object target, string field, object value) =>
            typeof(PlaceMapPinCommand).GetField(field).SetValue(target, value);
    }
}
