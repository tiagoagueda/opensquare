using System.Linq;
using NUnit.Framework;
using OpenSquare.Presentation.Audio;

namespace OpenSquare.Tests
{
    /// <summary>The sirens of disaster and dam warnings (issue #793).</summary>
    public sealed class WarningSirenSoundsTests
    {
        [Test]
        public void SirensSoundOnlyWhileAWarningIsOutOrHasStruck()
        {
            Assert.That(WarningSirenRules.Sounding(0, false), Is.False, "pending");
            Assert.That(WarningSirenRules.Sounding(1, true), Is.True, "out");
            Assert.That(WarningSirenRules.Sounding(2, true), Is.True, "struck");
            Assert.That(WarningSirenRules.Sounding(3, true), Is.False, "all clear");
            Assert.That(WarningSirenRules.Sounding(1, false), Is.False, "never went out");
        }

        [Test]
        public void ASirenIsLoudNearAndFadesToNothingAtItsReach()
        {
            Assert.That(WarningSirenRules.Volume(10f, 1500f), Is.EqualTo(WarningSirenRules.Loudness).Within(0.01f));
            Assert.That(WarningSirenRules.Volume(300f, 1500f), Is.LessThan(WarningSirenRules.Volume(100f, 1500f)));
            Assert.That(WarningSirenRules.Volume(1500f, 1500f), Is.EqualTo(0f));
            Assert.That(WarningSirenRules.Volume(5000f, 20000f), Is.EqualTo(0f), "never beyond the maximum range");
        }

        [Test]
        public void TheWailSoundsInBurstsWithRestsBetween()
        {
            Assert.That(WarningSirenRules.InBurst(0), Is.True);
            Assert.That(WarningSirenRules.InBurst(WarningSirenRules.OnSeconds - 1), Is.True);
            Assert.That(WarningSirenRules.InBurst(WarningSirenRules.OnSeconds + 1), Is.False);
            Assert.That(WarningSirenRules.InBurst(WarningSirenRules.OnSeconds + WarningSirenRules.OffSeconds + 1), Is.True);
        }

        [Test]
        public void TheSynthesisedLoopIsDeterministicSeamlessAndInRange()
        {
            float[] a = WarningSirenSynth.Render(8000), b = WarningSirenSynth.Render(8000);
            Assert.That(a.Length, Is.EqualTo(64000));
            Assert.That(a.SequenceEqual(b), Is.True);
            Assert.That(a.Max(), Is.LessThanOrEqualTo(0.81f));
            Assert.That(a.Min(), Is.GreaterThanOrEqualTo(-0.81f));
            Assert.That(a.Max(), Is.GreaterThan(0.5f));
            float widest = 0f;
            for (int i = 1; i < a.Length; i++) widest = System.Math.Max(widest, System.Math.Abs(a[i] - a[i - 1]));
            Assert.That(System.Math.Abs(a[0] - a[a.Length - 1]), Is.LessThanOrEqualTo(widest * 1.05f), "the loop joins without a jump");
        }
    }
}
