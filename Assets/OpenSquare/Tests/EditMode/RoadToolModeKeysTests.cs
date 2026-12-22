using NUnit.Framework;
using OpenSquare.Core.Keys;
using OpenSquare.Presentation.Tools;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The road tool's mode keys act only while it is in hand or no tool is: with a service building in hand, O faces
    /// it to the road and no longer takes up the roundabout tool (wave 12 checks, #1348).
    /// </summary>
    public class RoadToolModeKeysTests
    {
        [Test]
        public void ModeKeysTakeUpTheRoadToolWhenNoToolIsInHand() =>
            Assert.That(RoadTool.TakesModeKeys(roadInHand: false, toolInHand: false), Is.True);

        [Test]
        public void ModeKeysActWhileTheRoadToolIsInHand() =>
            Assert.That(RoadTool.TakesModeKeys(roadInHand: true, toolInHand: true), Is.True);

        [Test]
        public void ModeKeysWaitWhileAnotherToolIsInHand() =>
            Assert.That(RoadTool.TakesModeKeys(roadInHand: false, toolInHand: true), Is.False);

        [Test]
        public void TheServiceToolsFaceTheRoadKeyIsTheRoundaboutKey()
        {
            // Why the wait matters: the two share O, and the key map lets them, as two tools are never in hand together.
            KeyAction face = KeyMap.Find(KeyIds.FaceRoad), roundabout = KeyMap.Find(KeyIds.RoadRoundabout);
            Assert.That(face.Default.Key, Is.EqualTo(roundabout.Default.Key));
            Assert.That(KeyContexts.Overlap(face.Context, roundabout.Context), Is.False);
        }
    }
}
