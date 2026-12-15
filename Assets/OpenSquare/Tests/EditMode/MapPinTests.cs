using System.IO;
using NUnit.Framework;
using OpenSquare.Core.Pins;

namespace OpenSquare.Tests
{
    /// <summary>The map pins' book (#806): clean text, limits, who sees and removes, saving and hostile saves. Plain C#.</summary>
    public class MapPinTests
    {
        [Test]
        public void TextIsCleanedAndCut()
        {
            Assert.That(MapPinBook.CleanText("  Meet\there\r\nat   noon \u0007 "), Is.EqualTo("Meet here at noon"));
            Assert.That(MapPinBook.CleanText("fine\u202Eelbat\u200B"), Is.EqualTo("fineelbat"), "a right-to-left override is dropped");
            Assert.That(MapPinBook.CleanText(null), Is.EqualTo(""));
            Assert.That(MapPinBook.CleanText("   "), Is.EqualTo(""));
            Assert.That(MapPinBook.CleanText(new string('a', 500)).Length, Is.EqualTo(MapPinBook.MaxTextChars));

            // A pair of surrogates is never cut in half.
            string cut = MapPinBook.CleanText(new string('a', MapPinBook.MaxTextChars - 1) + "\U0001F4CD");
            Assert.That(cut.Length, Is.EqualTo(MapPinBook.MaxTextChars - 1));

            // Markup stays as typed: showing it as plain text is the interface's part.
            Assert.That(MapPinBook.CleanText("<b>big</b>"), Is.EqualTo("<b>big</b>"));
        }

        [Test]
        public void APinNeedsAPlaceAndWords()
        {
            var book = new MapPinBook();
            Assert.That(book.Add(1, 10, 20, "Bridge here", true, 2, out string problem), Is.Not.Null, problem);
            Assert.That(book.Add(1, float.NaN, 0, "x", false, 0, out problem), Is.Null);
            Assert.That(problem, Is.Not.Null);
            Assert.That(book.Add(1, float.PositiveInfinity, 0, "x", false, 0, out _), Is.Null);
            Assert.That(book.Add(1, 2500, 0, "off the map", false, 0, out _), Is.Null);
            Assert.That(book.Add(1, 0, 0, " \n ", false, 0, out _), Is.Null, "no words");
            Assert.That(book.Add(1, 0, 0, "x", false, MapPinBook.Colours, out _), Is.Null, "no such colour");
            Assert.That(book.Pins.Count, Is.EqualTo(1));
        }

        [Test]
        public void TheBookAndEachPlayerAreBounded()
        {
            var book = new MapPinBook();
            for (int i = 0; i < MapPinBook.MaxPerOwner; i++)
            {
                Assert.That(book.Add(1, i, 0, "n", false, 0, out _), Is.Not.Null);
            }

            Assert.That(book.Add(1, 0, 0, "one more", false, 0, out string problem), Is.Null);
            Assert.That(problem, Is.Not.Null.And.Not.Empty);
            for (int owner = 2; book.Pins.Count < MapPinBook.MaxPins; owner++)
            {
                book.Add(owner, 0, 0, "n", true, 0, out _);
            }

            Assert.That(book.Add(99, 0, 0, "full", true, 0, out _), Is.Null);
            Assert.That(book.Pins.Count, Is.EqualTo(MapPinBook.MaxPins));
        }

        [Test]
        public void OnlyTheOwnerSeesAPrivatePinAndTakesAnyDown()
        {
            var book = new MapPinBook();
            MapPin mine = book.Add(1, 0, 0, "mine", false, 0, out _);
            MapPin shared = book.Add(1, 5, 5, "for all", true, 1, out _);
            Assert.That(MapPinBook.IsVisibleTo(mine, 1), Is.True);
            Assert.That(MapPinBook.IsVisibleTo(mine, 2), Is.False);
            Assert.That(MapPinBook.IsVisibleTo(shared, 2), Is.True);
            Assert.That(book.Nearest(0, 0, 10, 2), Is.SameAs(shared), "the private one is not offered to another player");
            Assert.That(book.Nearest(0, 0, 10, 1), Is.SameAs(mine));

            Assert.That(book.Remove(shared.Id, 2, false), Is.Not.Null, "not theirs");
            Assert.That(book.Remove(shared.Id, 1, false), Is.Null);
            Assert.That(book.Remove(shared.Id, 1, false), Is.Not.Null, "already gone");
            Assert.That(book.Pins.Count, Is.EqualTo(1));
        }

        [Test]
        public void IdsAreNeverGivenTwiceAndTheBookIsTheSameOnEveryMachine()
        {
            byte[] Run()
            {
                var book = new MapPinBook();
                book.Add(1, 1, 2, "a", true, 0, out _);
                MapPin b = book.Add(2, 3, 4, "b", false, 1, out _);
                book.Add(1, 5, 6, "c", true, 2, out _);
                book.Remove(b.Id, 2, false);
                book.Add(2, 7, 8, "d", true, 3, out _);
                using (var ms = new MemoryStream())
                using (var w = new BinaryWriter(ms))
                {
                    book.Write(w);
                    w.Flush();
                    return ms.ToArray();
                }
            }

            Assert.That(Run(), Is.EqualTo(Run()));
            var again = new MapPinBook();
            again.Add(1, 0, 0, "x", true, 0, out _);
            int first = again.Pins[0].Id;
            again.Remove(first, 1, false);
            Assert.That(again.Add(1, 0, 0, "y", true, 0, out _).Id, Is.Not.EqualTo(first));
        }

        [Test]
        public void ASaveReadsBack()
        {
            var book = new MapPinBook();
            book.Add(3, -120.5f, 800.25f, "Café stop", true, 4, out _);
            book.Add(1, 10, 10, "private", false, 0, out _);
            byte[] bytes = Save(book);
            var back = new MapPinBook();
            using (var r = new BinaryReader(new MemoryStream(bytes)))
            {
                back.Read(r, 1);
            }

            Assert.That(back.Pins.Count, Is.EqualTo(2));
            Assert.That(back.Pins[0].Text, Is.EqualTo("Café stop"));
            Assert.That(back.Pins[0].X, Is.EqualTo(-120.5f));
            Assert.That(back.Pins[0].Shared, Is.True);
            Assert.That(back.Pins[0].Owner, Is.EqualTo(3));
            Assert.That(back.Pins[1].Shared, Is.False);
            Assert.That(back.NextId, Is.EqualTo(book.NextId));
        }

        [Test]
        public void AHostileSaveIsRefusedAndChangesNothing()
        {
            var book = new MapPinBook();
            book.Add(1, 0, 0, "keep me", true, 0, out _);

            // A count of two million pins.
            Assert.Throws<InvalidDataException>(() => Read(book, w => { w.Write(5); w.Write(2_000_000); }));

            // A pin off the map, one whose number was never given out, and a negative count.
            Assert.Throws<InvalidDataException>(() => Read(book, w => { w.Write(5); w.Write(1); Pin(w, 1, 9e9f, 0, "x"); }));
            Assert.Throws<InvalidDataException>(() => Read(book, w => { w.Write(5); w.Write(1); Pin(w, 77, 0, 0, "x"); }));
            Assert.Throws<InvalidDataException>(() => Read(book, w => { w.Write(5); w.Write(-1); }));

            Assert.That(book.Pins.Count, Is.EqualTo(1));
            Assert.That(book.Pins[0].Text, Is.EqualTo("keep me"));

            // A saved text with line breaks and a huge length comes back cleaned and cut.
            var ok = new MapPinBook();
            using (var r = new BinaryReader(new MemoryStream(Build(w => { w.Write(5); w.Write(1); Pin(w, 1, 0, 0, "a\nb" + new string('z', 1000)); }))))
            {
                ok.Read(r, 1);
            }

            Assert.That(ok.Pins[0].Text.Length, Is.EqualTo(MapPinBook.MaxTextChars));
            Assert.That(ok.Pins[0].Text, Does.StartWith("a b"));
        }

        static void Pin(BinaryWriter w, int id, float x, float z, string text)
        {
            w.Write(id);
            w.Write(x);
            w.Write(z);
            w.Write(1);
            w.Write(true);
            w.Write((byte)200); // a colour that does not exist
            w.Write(text);
        }

        static byte[] Save(MapPinBook book) => Build(book.Write);

        static byte[] Build(System.Action<BinaryWriter> write)
        {
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                write(w);
                w.Flush();
                return ms.ToArray();
            }
        }

        static void Read(MapPinBook into, System.Action<BinaryWriter> write)
        {
            using (var r = new BinaryReader(new MemoryStream(Build(write))))
            {
                into.Read(r, 1);
            }
        }
    }
}
