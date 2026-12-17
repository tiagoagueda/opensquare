using NUnit.Framework;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Politics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// A save whose politics cannot be read starts politics afresh, and the
    /// player is told so once, with the reason on mouse-over (issue #1095).
    /// Plain C#; runs in Unity and with <c>dotnet test DotNet/OpenSquare.Pure.sln</c>.
    /// </summary>
    public class PoliticsLoadNoticeTests
    {
        static readonly long Start = GameCalendar.ToMilliseconds(2026, 1, 1);

        [SetUp]
        public void SetUp() => PoliticsSession.Reset();

        [TearDown]
        public void TearDown() => PoliticsSession.Reset();

        /// <summary>A game's politics as a save keeps them.</summary>
        static byte[] Saved()
        {
            PoliticsWorld world = PoliticsSession.Start(new SimpleRules(), 42, Start);
            using var m = new System.IO.MemoryStream();
            using (var w = new System.IO.BinaryWriter(m, System.Text.Encoding.UTF8, leaveOpen: true)) world.Write(w);
            PoliticsSession.EndGame();
            return m.ToArray();
        }

        /// <summary>A save's politics cut short: the reader runs out partway.</summary>
        static byte[] Damaged()
        {
            byte[] all = Saved();
            Assert.That(all.Length, Is.GreaterThan(4));
            byte[] cut = new byte[all.Length / 2];
            System.Array.Copy(all, cut, cut.Length);
            return cut;
        }

        [Test]
        public void DamagedPoliticsAreToldOnceWithTheReason()
        {
            PoliticsSession.PendingLoad = Damaged();
            PoliticsWorld world = PoliticsSession.Start(new SimpleRules(), 42, Start);
            Assert.That(world, Is.Not.Null, "politics starts afresh");
            Assert.That(PoliticsSession.LoadError, Is.Not.Null);

            Assert.That(PoliticsSession.TakeLoadNotice(out LocalText title, out LocalText reason), Is.True);
            Assert.That(title.English, Is.EqualTo("Politics started afresh"));
            Assert.That(reason.English, Does.Contain("could not be read"));
            Assert.That(reason.Args, Has.Length.EqualTo(1));
            Assert.That(reason.Args[0], Is.EqualTo(PoliticsSession.LoadErrorDetail));
            Assert.That(PoliticsSession.LoadErrorDetail, Is.Not.Empty, "the reader's own words, on mouse-over");

            Assert.That(PoliticsSession.TakeLoadNotice(out _, out _), Is.False, "once");
            Assert.That(PoliticsSession.LoadError, Is.Not.Null, "the reason is still kept");
        }

        [Test]
        public void ANewGameOrAGoodLoadSaysNothing()
        {
            PoliticsSession.Start(new SimpleRules(), 42, Start);
            Assert.That(PoliticsSession.TakeLoadNotice(out _, out _), Is.False, "a new game");

            PoliticsSession.PendingLoad = Saved();
            PoliticsSession.Start(new SimpleRules(), 42, Start);
            Assert.That(PoliticsSession.LoadError, Is.Null);
            Assert.That(PoliticsSession.TakeLoadNotice(out _, out _), Is.False, "a good load");
        }

        [Test]
        public void EachDamagedLoadIsToldAgain()
        {
            PoliticsSession.PendingLoad = Damaged();
            PoliticsSession.Start(new SimpleRules(), 42, Start);
            Assert.That(PoliticsSession.TakeLoadNotice(out _, out _), Is.True);

            // Politics started again without a load (the ruleset changed): nothing new to tell.
            PoliticsSession.Start(new SimpleRules(), 42, Start);
            Assert.That(PoliticsSession.TakeLoadNotice(out _, out _), Is.False);

            PoliticsSession.PendingLoad = Damaged();
            PoliticsSession.Start(new SimpleRules(), 42, Start);
            Assert.That(PoliticsSession.TakeLoadNotice(out _, out _), Is.True, "another load, another notice");
        }
    }
}
