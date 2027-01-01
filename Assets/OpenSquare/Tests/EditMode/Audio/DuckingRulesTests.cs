using NUnit.Framework;
using OpenSquare.Presentation.Audio;

namespace OpenSquare.Tests
{
    /// <summary>Music and city sounds make room for a warning and come back (#1933).</summary>
    public class DuckingRulesTests
    {
        const float Frame = 1f / 60f;

        static void Run(DuckingRules rules, float seconds, float siren = 0f, bool enabled = true)
        {
            for (float t = 0f; t < seconds; t += Frame) rules.Step(Frame, siren, enabled);
        }

        static void AssertNothingLowered(DuckingRules rules)
        {
            Assert.That(rules.Music, Is.EqualTo(0f).Within(1e-5f));
            Assert.That(rules.World, Is.EqualTo(0f).Within(1e-5f));
            Assert.That(rules.Ambience, Is.EqualTo(0f).Within(1e-5f));
        }

        [Test]
        public void ACriticalAlertLowersMusicAndCityForAboutTwoSeconds()
        {
            var rules = new DuckingRules();
            Run(rules, 1f);
            AssertNothingLowered(rules);

            rules.CriticalAlert();
            Run(rules, 0.3f);
            Assert.That(rules.Music, Is.EqualTo(-DuckingRules.Depth).Within(0.01f));
            Assert.That(rules.World, Is.EqualTo(-DuckingRules.Depth).Within(0.01f));
            Assert.That(rules.Ambience, Is.EqualTo(0f).Within(0.01f), "the background is part of the city: not lowered twice");
            Run(rules, 1.5f);
            Assert.That(rules.Music, Is.EqualTo(-DuckingRules.Depth).Within(0.01f));
            Run(rules, 1.5f);
            AssertNothingLowered(rules);
        }

        [Test]
        public void AWarningSirenLowersMusicAndBackgroundButNotItself()
        {
            var rules = new DuckingRules();
            Run(rules, 30f, siren: 0.5f);
            Assert.That(rules.Music, Is.EqualTo(-DuckingRules.Depth).Within(0.01f));
            Assert.That(rules.Ambience, Is.EqualTo(-DuckingRules.Depth).Within(0.01f));
            Assert.That(rules.World, Is.EqualTo(0f).Within(0.01f), "the siren is a city sound");
            Run(rules, 1.2f);
            AssertNothingLowered(rules);
        }

        [Test]
        public void AFaintSirenLowersLittleOrNothing()
        {
            Assert.That(DuckingRules.SirenShare(0f), Is.EqualTo(0f));
            Assert.That(DuckingRules.SirenShare(DuckingRules.SirenFaint), Is.EqualTo(0f));
            Assert.That(DuckingRules.SirenShare(0.06f), Is.EqualTo(0.5f).Within(0.01f));
            Assert.That(DuckingRules.SirenShare(0.9f), Is.EqualTo(1f));
        }

        [Test]
        public void TheBackgroundIsNeverLoweredTwice()
        {
            var rules = new DuckingRules();
            Run(rules, 1f, siren: 1f);
            rules.CriticalAlert();
            for (float t = 0f; t < 5f; t += Frame)
            {
                rules.Step(Frame, 1f, true);
                Assert.That(rules.World + rules.Ambience, Is.EqualTo(-DuckingRules.Depth).Within(0.01f));
                Assert.That(rules.Music, Is.EqualTo(-DuckingRules.Depth).Within(0.01f));
            }
        }

        [Test]
        public void ItGoesDownAndComesBackWithoutAJump()
        {
            var rules = new DuckingRules();
            rules.CriticalAlert();
            float before = 0f;
            bool rising = false;
            for (float t = 0f; t < 4f; t += Frame)
            {
                rules.Step(Frame, 0f, true);
                float change = rules.Music - before;
                Assert.That(System.Math.Abs(change), Is.LessThan(DuckingRules.Depth * 0.2f), $"a jump after {t} s");
                if (change > 1e-5f) rising = true;
                if (rising) Assert.That(change, Is.GreaterThanOrEqualTo(-1e-5f), "once it comes back it does not go down again");
                before = rules.Music;
            }

            AssertNothingLowered(rules);
        }

        [Test]
        public void ItNeverSticks()
        {
            // A new game: one very long frame while it loads.
            var rules = new DuckingRules();
            rules.CriticalAlert();
            rules.Step(20f, 1f, true);
            rules.Step(20f, 0f, true);
            AssertNothingLowered(rules);

            // Frames without time change nothing, and the count goes on after them.
            rules.CriticalAlert();
            Run(rules, 0.5f);
            for (int i = 0; i < 100; i++) rules.Step(0f, 0f, true);
            Assert.That(rules.Music, Is.EqualTo(-DuckingRules.Depth).Within(0.01f));
            Run(rules, 3f);
            AssertNothingLowered(rules);

            rules.CriticalAlert();
            Run(rules, 0.5f);
            rules.Reset();
            AssertNothingLowered(rules);
        }

        [Test]
        public void SwitchedOffItDoesNothing()
        {
            var rules = new DuckingRules();
            rules.CriticalAlert();
            Run(rules, 1f, siren: 1f, enabled: false);
            AssertNothingLowered(rules);
            Run(rules, 1f);
            AssertNothingLowered(rules);

            // Switched off in the middle of an alert: back up, and it stays there.
            rules.CriticalAlert();
            Run(rules, 0.5f);
            Run(rules, 1.2f, siren: 1f, enabled: false);
            AssertNothingLowered(rules);
        }

        [Test]
        public void UrgentSoundsAreKeptLongest()
        {
            var order = new[]
            {
                SoundPriorities.Music, SoundPriorities.Interface, SoundPriorities.WarningSirens, SoundPriorities.Sirens,
                SoundPriorities.Vehicles, SoundPriorities.BuildingSites, SoundPriorities.OneShots,
            };
            Assert.That(order, Is.EqualTo(new[] { 0, 16, 32, 64, 128, 192, 200 }));
            Assert.That(SoundPriorities.Bells, Is.EqualTo(SoundPriorities.Vehicles));
            Assert.That(SoundPriorities.Ambience, Is.EqualTo(SoundPriorities.Vehicles));
        }
    }
}
