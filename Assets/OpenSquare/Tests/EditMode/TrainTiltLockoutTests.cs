using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Assets;

namespace OpenSquare.Tests
{
    /// <summary>
    /// A train of coupled units leans into curves only where every unit tilts (#933): a tilting unit
    /// coupled to one that does not has its tilt locked out for the whole train.
    /// </summary>
    public class TrainTiltLockoutTests
    {
        [Test]
        public void EveryUnitTilting_Leans() =>
            Assert.That(BodyTilt.TrainLeans(new List<bool> { true, true }), Is.True);

        [Test]
        public void OneTiltingUnit_Leans() =>
            Assert.That(BodyTilt.TrainLeans(new List<bool> { true }), Is.True);

        [Test]
        public void TiltingBehindUpright_IsLockedOut() =>
            Assert.That(BodyTilt.TrainLeans(new List<bool> { false, true }), Is.False);

        [Test]
        public void TiltingInFrontOfUpright_IsLockedOut() =>
            Assert.That(BodyTilt.TrainLeans(new List<bool> { true, true, false }), Is.False);

        [Test]
        public void NoUnits_DoNotLean()
        {
            Assert.That(BodyTilt.TrainLeans(null), Is.False);
            Assert.That(BodyTilt.TrainLeans(new List<bool>()), Is.False);
        }
    }
}
