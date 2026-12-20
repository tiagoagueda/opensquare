using NUnit.Framework;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Transit;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Wagons' loads (#939): load parts found by their node's name and shown from
    /// the share of a full load they name (<see cref="ModelMotion.LoadShare"/>), and
    /// how full each wagon of a freight train is, running and while it is worked at
    /// a call (<see cref="WagonLoads"/>).
    /// </summary>
    public class WagonLoadsTests
    {
        const long Wagon = 60_000;
        const int Shunt = RailFreight.ShuntMinutes * 60;

        [Test]
        public void LoadPartsAreFoundByNameAndShowFromTheirShare()
        {
            Assert.That(ModelMotion.FromNodeName("load-25"), Is.EqualTo(PartMotion.Load));
            Assert.That(ModelMotion.FromNodeName("Load-Full"), Is.EqualTo(PartMotion.Load));
            Assert.That(ModelMotion.FromNodeName("load"), Is.EqualTo(PartMotion.Load));
            Assert.That(ModelMotion.FromNodeName("loader"), Is.EqualTo(PartMotion.None), "a word that only starts like it");
            Assert.That(ModelMotion.FromNodeName("headlight+z"), Is.EqualTo(PartMotion.HeadlightPlusZ), "the lamps are still lamps");

            Assert.That(ModelMotion.LoadShare("load-25"), Is.EqualTo(0.25f));
            Assert.That(ModelMotion.LoadShare("load-100"), Is.EqualTo(1f));
            Assert.That(ModelMotion.LoadShare("load-50.001"), Is.EqualTo(0.5f), "Blender's duplicates");
            Assert.That(ModelMotion.LoadShare("load_75"), Is.EqualTo(0.75f));
            Assert.That(ModelMotion.LoadShare("load-half"), Is.EqualTo(0.5f));
            Assert.That(ModelMotion.LoadShare("load-full"), Is.EqualTo(1f));
            Assert.That(ModelMotion.LoadShare("load"), Is.EqualTo(1f), "a bare load node: only when full");
            Assert.That(ModelMotion.LoadShare("load-250"), Is.EqualTo(1f), "over 100: only when full");
            Assert.That(ModelMotion.LoadShare("wheel"), Is.EqualTo(1f), "not a load part");

            Assert.That(ModelMotion.LoadShown(0.25f, 0f), Is.False, "empty");
            Assert.That(ModelMotion.LoadShown(0.25f, 0.25f), Is.True);
            Assert.That(ModelMotion.LoadShown(0.5f, 0.49f), Is.False);
            Assert.That(ModelMotion.LoadShown(1f, 1f), Is.True, "full");
        }

        [Test]
        public void GoodsAboardFillTheWagonsInOrder()
        {
            Assert.That(WagonLoads.Filled(0, Wagon, 0), Is.EqualTo(0f));
            Assert.That(WagonLoads.Filled(150_000, Wagon, 0), Is.EqualTo(1f));
            Assert.That(WagonLoads.Filled(150_000, Wagon, 1), Is.EqualTo(1f));
            Assert.That(WagonLoads.Filled(150_000, Wagon, 2), Is.EqualTo(0.5f), "the third half full");
            Assert.That(WagonLoads.Filled(150_000, Wagon, 3), Is.EqualTo(0f));
            Assert.That(WagonLoads.Filled(150_000, 0, 0), Is.EqualTo(0f), "no payload");
            Assert.That(WagonLoads.Filled(150_000, Wagon, -1), Is.EqualTo(0f), "the locomotive");

            // A locomotive and four wagons: going out the first wagon is behind the locomotive; coming back, the last.
            Assert.That(WagonLoads.WagonOf(0, 5, false), Is.EqualTo(-1));
            Assert.That(WagonLoads.WagonOf(1, 5, false), Is.EqualTo(0));
            Assert.That(WagonLoads.WagonOf(4, 5, false), Is.EqualTo(3));
            Assert.That(WagonLoads.WagonOf(1, 5, true), Is.EqualTo(3));
            Assert.That(WagonLoads.WagonOf(4, 5, true), Is.EqualTo(0));
            Assert.That(WagonLoads.WagonOf(5, 5, true), Is.EqualTo(-1), "beyond the train");
        }

        [Test]
        public void AtTheYardTheWagonsAreLoadedOneByOne()
        {
            // An empty train of four wagons takes on three wagons' worth, one wagon at a time, 600 s each.
            var call = new FreightCall(1000, 0, 0, 3 * Wagon, Wagon, 600, 1, 0);
            Assert.That(call.IsSet, Is.True);
            Assert.That(call.AfterKg, Is.EqualTo(3 * Wagon));
            Assert.That(WagonLoads.AtCall(call, 0, 0), Is.EqualTo(0f), "empty as it came in");
            Assert.That(WagonLoads.AtCall(call, 0, Shunt), Is.EqualTo(0f), "nothing until the locomotive is off and the papers done");
            Assert.That(WagonLoads.AtCall(call, 0, Shunt + 300), Is.EqualTo(0.5f).Within(1e-5f), "the first wagon half loaded");
            Assert.That(WagonLoads.AtCall(call, 1, Shunt + 300), Is.EqualTo(0f), "the second not yet");
            Assert.That(WagonLoads.AtCall(call, 0, Shunt + 600), Is.EqualTo(1f), "the first full");
            Assert.That(WagonLoads.AtCall(call, 1, Shunt + 900), Is.EqualTo(0.5f).Within(1e-5f), "then the second");
            Assert.That(WagonLoads.AtCall(call, 2, Shunt + 1800), Is.EqualTo(1f), "all three full");
            Assert.That(WagonLoads.AtCall(call, 3, Shunt + 1800), Is.EqualTo(0f), "the fourth stays empty");
            Assert.That(WagonLoads.AtCall(call, 2, 1e6), Is.EqualTo(WagonLoads.Filled(call.AfterKg, Wagon, 2)), "as it leaves, as running");

            // Two positions work two wagons at once.
            var two = new FreightCall(1000, 0, 0, 3 * Wagon, Wagon, 600, 2, 0);
            Assert.That(WagonLoads.AtCall(two, 1, Shunt + 300), Is.EqualTo(0.5f).Within(1e-5f), "the second with the first");
            Assert.That(WagonLoads.AtCall(two, 2, Shunt + 300), Is.EqualTo(0f), "the third after them");
            Assert.That(WagonLoads.AtCall(two, 2, Shunt + 900), Is.EqualTo(0.5f).Within(1e-5f));
        }

        [Test]
        public void AtTheEndTheWagonsAreEmptiedThenLoadedAgain()
        {
            // Two and a half wagons come off, from the back; then one wagon's worth goes on, from the front.
            const int perWagon = 400;
            long off = 150_000;
            int offSeconds = RailFreight.HandlingSeconds(off, perWagon, Wagon, 1);
            var call = new FreightCall(0, off, off, Wagon, Wagon, perWagon, 1, offSeconds);
            Assert.That(offSeconds, Is.EqualTo(Shunt + 3 * perWagon));
            Assert.That(WagonLoads.AtCall(call, 2, 0), Is.EqualTo(0.5f), "as it came in");
            Assert.That(WagonLoads.AtCall(call, 2, Shunt + 200), Is.EqualTo(0.25f).Within(1e-5f), "the last loaded one emptied first");
            Assert.That(WagonLoads.AtCall(call, 0, Shunt + 200), Is.EqualTo(1f), "the first still full");
            Assert.That(WagonLoads.AtCall(call, 1, Shunt + 600), Is.EqualTo(0.5f).Within(1e-5f), "then the one before it");
            Assert.That(WagonLoads.AtCall(call, 0, offSeconds - 1), Is.GreaterThan(0f));
            Assert.That(WagonLoads.AtCall(call, 0, offSeconds), Is.EqualTo(0f), "all off");
            Assert.That(WagonLoads.AtCall(call, 0, offSeconds + Shunt + 200), Is.EqualTo(0.5f).Within(1e-5f), "loading after its own shunting");
            Assert.That(WagonLoads.AtCall(call, 0, offSeconds + Shunt + perWagon), Is.EqualTo(1f));
            Assert.That(WagonLoads.AtCall(call, 1, offSeconds + Shunt + perWagon), Is.EqualTo(0f), "one wagon's worth");

            // Nothing to work: as it came in.
            var none = new FreightCall(0, 90_000, 0, 0, Wagon, perWagon, 1, 0);
            Assert.That(WagonLoads.AtCall(none, 1, 500), Is.EqualTo(0.5f));
            Assert.That(WagonLoads.AtCall(default, 0, 500), Is.EqualTo(0f), "no call known");
            Assert.That(default(FreightCall).IsSet, Is.False);
        }

        [Test]
        public void ADoorOpensForTheWagonBeingWorkedAndShutsAfterIt()
        {
            // As above: the last loaded wagon is emptied first (each over 400 s after the shunting), then the one before it, then the first.
            const int perWagon = 400;
            long off = 150_000;
            var call = new FreightCall(0, off, off, 0, Wagon, perWagon, 1, 0);
            Assert.That(WagonLoads.Working(call, 2, Shunt + 200), Is.EqualTo(1f), "worked now");
            Assert.That(WagonLoads.Working(call, 0, Shunt + 200), Is.EqualTo(0f), "its turn is not yet");
            Assert.That(WagonLoads.Working(call, 0, Shunt + 800 + 200), Is.EqualTo(1f), "the first one, last");
            Assert.That(WagonLoads.Working(call, 2, Shunt - WagonLoads.DoorEaseSeconds / 2), Is.EqualTo(0.5f).Within(1e-5f), "opening before the yard starts on it");
            Assert.That(WagonLoads.Working(call, 2, Shunt + perWagon + WagonLoads.DoorEaseSeconds / 2), Is.EqualTo(0.5f).Within(1e-5f), "shutting after it");
            Assert.That(WagonLoads.Working(call, 2, Shunt + perWagon + 10), Is.EqualTo(0f), "shut once done");
            Assert.That(WagonLoads.Working(call, 3, Shunt + 200), Is.EqualTo(0f), "a wagon beyond the load is not worked");

            // Nothing to work, no call known, the locomotive: shut.
            var none = new FreightCall(0, 90_000, 0, 0, Wagon, perWagon, 1, 0);
            Assert.That(WagonLoads.Working(none, 0, Shunt + 10), Is.EqualTo(0f));
            Assert.That(WagonLoads.Working(default, 0, 500), Is.EqualTo(0f));
            Assert.That(WagonLoads.Working(call, -1, Shunt + 200), Is.EqualTo(0f));
        }
    }
}
