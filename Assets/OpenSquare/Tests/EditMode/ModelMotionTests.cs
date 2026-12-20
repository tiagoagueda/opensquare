using System;
using NUnit.Framework;
using OpenSquare.Core.Assets;

namespace OpenSquare.Tests
{
    /// <summary>Moving parts of models: which nodes move, how far wheels turn and when doors open.</summary>
    public class ModelMotionTests
    {
        [Test]
        public void NodesAreRecognisedByName()
        {
            Assert.That(ModelMotion.FromNodeName("wheel"), Is.EqualTo(PartMotion.Wheel));
            Assert.That(ModelMotion.FromNodeName("Wheel.001"), Is.EqualTo(PartMotion.Wheel), "Blender's duplicates");
            Assert.That(ModelMotion.FromNodeName("wheel_front_left"), Is.EqualTo(PartMotion.Wheel));
            Assert.That(ModelMotion.FromNodeName("door+z"), Is.EqualTo(PartMotion.DoorPlusZ));
            Assert.That(ModelMotion.FromNodeName("door-z.2"), Is.EqualTo(PartMotion.DoorMinusZ));
            Assert.That(ModelMotion.FromNodeName("wheelhouse"), Is.EqualTo(PartMotion.None), "a word that only starts like it");
            Assert.That(ModelMotion.FromNodeName("body"), Is.EqualTo(PartMotion.None));
            Assert.That(ModelMotion.FromNodeName(null), Is.EqualTo(PartMotion.None));
            Assert.That(ModelMotion.FromNodeName("leg-l"), Is.EqualTo(PartMotion.LegLeft));
            Assert.That(ModelMotion.FromNodeName("Leg-R.001"), Is.EqualTo(PartMotion.LegRight));
            Assert.That(ModelMotion.FromNodeName("arm-l"), Is.EqualTo(PartMotion.ArmLeft));
            Assert.That(ModelMotion.FromNodeName("arm-r"), Is.EqualTo(PartMotion.ArmRight));
            Assert.That(ModelMotion.FromNodeName("pedal-l"), Is.EqualTo(PartMotion.PedalLeft));
            Assert.That(ModelMotion.FromNodeName("pedal-r"), Is.EqualTo(PartMotion.PedalRight));
            Assert.That(ModelMotion.FromNodeName("legend"), Is.EqualTo(PartMotion.None));
        }

        [Test]
        public void LimbsSwingInStepWithTheDistanceWalked()
        {
            float stride = ModelMotion.StrideMetres;
            Assert.That(ModelMotion.SwingDegrees(PartMotion.LegLeft, 0, 1f), Is.EqualTo(0f).Within(1e-4f), "feet together at the start");
            Assert.That(ModelMotion.SwingDegrees(PartMotion.LegLeft, stride / 4, 1f), Is.EqualTo(ModelMotion.LegSwingDegrees).Within(1e-3f), "full swing a quarter stride on");
            Assert.That(ModelMotion.SwingDegrees(PartMotion.LegRight, stride / 4, 1f), Is.EqualTo(-ModelMotion.LegSwingDegrees).Within(1e-3f), "the other leg the other way");
            Assert.That(ModelMotion.SwingDegrees(PartMotion.ArmLeft, stride / 4, 1f), Is.EqualTo(-ModelMotion.ArmSwingDegrees).Within(1e-3f), "each arm against the leg on its side");
            Assert.That(ModelMotion.SwingDegrees(PartMotion.ArmRight, stride / 4, 1f), Is.EqualTo(ModelMotion.ArmSwingDegrees).Within(1e-3f));
            Assert.That(ModelMotion.SwingDegrees(PartMotion.LegLeft, stride * 1000 + stride / 4, 1f), Is.EqualTo(ModelMotion.LegSwingDegrees).Within(0.05f), "far along, still in step");
            Assert.That(ModelMotion.SwingDegrees(PartMotion.LegLeft, stride / 4, 0.5f), Is.EqualTo(ModelMotion.LegSwingDegrees / 2).Within(1e-3f), "a slow walk swings less");
            Assert.That(ModelMotion.SwingDegrees(PartMotion.LegLeft, stride / 4, 0f), Is.EqualTo(0f), "standing still");
            Assert.That(ModelMotion.SwingDegrees(PartMotion.PedalLeft, ModelMotion.PedalStrokeMetres / 4, 1f), Is.EqualTo(ModelMotion.PedalSwingDegrees).Within(1e-3f), "a cyclist's legs follow the pedals");
            Assert.That(ModelMotion.SwingDegrees(PartMotion.Wheel, 1, 1f), Is.EqualTo(0f), "wheels turn, they do not swing");

            Assert.That(ModelMotion.Gait(0f), Is.EqualTo(0f));
            Assert.That(ModelMotion.Gait(ModelMotion.FullGaitSpeed / 2), Is.EqualTo(0.5f).Within(1e-4f));
            Assert.That(ModelMotion.Gait(5f), Is.EqualTo(1f), "a cyclist at speed");
        }

        [Test]
        public void AWheelTurnsOnceForEachCircumferenceRolled()
        {
            const float r = 0.5f;
            double circumference = 2 * Math.PI * r;
            Assert.That(ModelMotion.WheelAngle(0, r), Is.EqualTo(0f));
            Assert.That(ModelMotion.WheelAngle(circumference / 4, r), Is.EqualTo((float)(Math.PI / 2)).Within(1e-4f), "a quarter turn");
            Assert.That(ModelMotion.WheelAngle(circumference * 1000 + circumference / 2, r), Is.EqualTo((float)Math.PI).Within(1e-3f), "far along, still exact");
            Assert.That(ModelMotion.WheelAngle(5, 0f), Is.EqualTo(0f), "no radius, no turning");
        }

        [Test]
        public void DoorsOpenAfterStoppingAndAreShutBeforeLeaving()
        {
            const int tps = 30;
            ulong arrived = 1000, leaves = arrived + 20 * tps;
            Assert.That(ModelMotion.DoorOpening(arrived - 1, arrived, leaves, tps), Is.EqualTo(0f), "still moving");
            Assert.That(ModelMotion.DoorOpening(arrived, arrived, leaves, tps), Is.EqualTo(0f), "just stopped");
            Assert.That(ModelMotion.DoorOpening(arrived + 18, arrived, leaves, tps), Is.EqualTo(0.4f).Within(0.01f), "opening: 0.6 s of 1.5 s");
            Assert.That(ModelMotion.DoorOpening(arrived + 10 * tps, arrived, leaves, tps), Is.EqualTo(1f), "open while people get on");
            Assert.That(ModelMotion.DoorOpening(leaves - 15, arrived, leaves, tps), Is.EqualTo(1f / 3f).Within(0.01f), "closing");
            Assert.That(ModelMotion.DoorOpening(leaves, arrived, leaves, tps), Is.EqualTo(0f), "shut as it leaves");

            ulong brief = arrived + 2 * tps;
            Assert.That(ModelMotion.DoorOpening(arrived + tps, arrived, brief, tps), Is.EqualTo(1f / ModelMotion.DoorSeconds).Within(0.01f), "a short stop opens them part way");
        }

        [Test]
        public void ParkPartsMoveWithTheClockAndRestAtNight()
        {
            Assert.That(ModelMotion.FromNodeName("door+y"), Is.EqualTo(PartMotion.DoorPlusY));
            Assert.That(ModelMotion.FromNodeName("swing_2"), Is.EqualTo(PartMotion.Swing));
            Assert.That(ModelMotion.FromNodeName("spin"), Is.EqualTo(PartMotion.Spin));
            Assert.That(ModelMotion.FromNodeName("gate-left"), Is.EqualTo(PartMotion.GateLeft));
            Assert.That(ModelMotion.FromNodeName("gate-right"), Is.EqualTo(PartMotion.GateRight));
            Assert.That(ModelMotion.FromNodeName("rotor"), Is.EqualTo(PartMotion.Rotor));

            const long hour = 3_600_000, day = 24 * hour;
            Assert.That(ModelMotion.PlaceOpen(3 * day + 12 * hour), Is.EqualTo(1f), "open at noon");
            Assert.That(ModelMotion.PlaceOpen(3 * day + 23 * hour), Is.EqualTo(0f), "shut at night");
            Assert.That(ModelMotion.PlaceOpen(3 * day + 7 * hour + 30_000), Is.EqualTo(0.5f).Within(0.01f), "gates half way, half a minute after opening");
            Assert.That(ModelMotion.PlaceOpen(-day + 12 * hour), Is.EqualTo(1f), "before the epoch too");

            float quarter = ModelMotion.SwingPeriod / 4f;
            Assert.That(ModelMotion.TurnDegrees(PartMotion.Swing, quarter, 1f), Is.EqualTo(ModelMotion.SwingDegreesMax).Within(0.01f), "a swing at the top of its arc");
            Assert.That(ModelMotion.TurnDegrees(PartMotion.Swing, quarter, 0f), Is.EqualTo(0f), "and still when the park is shut");
            Assert.That(ModelMotion.TurnDegrees(PartMotion.Spin, ModelMotion.SpinSeconds / 2, 1f), Is.EqualTo(180f).Within(0.01f));
            Assert.That(ModelMotion.TurnDegrees(PartMotion.Spin, ModelMotion.SpinSeconds / 2, 0f), Is.EqualTo(0f));
            Assert.That(ModelMotion.TurnDegrees(PartMotion.Rotor, 60.0 / ModelMotion.RotorRpm / 4, 0f), Is.EqualTo(90f).Within(0.01f), "sails turn day and night");
            Assert.That(ModelMotion.TurnDegrees(PartMotion.GateLeft, 0, 1f), Is.EqualTo(90f));
            Assert.That(ModelMotion.TurnDegrees(PartMotion.GateRight, 0, 1f), Is.EqualTo(-90f), "the other leaf the other way");
        }

        [Test]
        public void BeamPumpsNodDayAndNightEachAtItsOwnPhase()
        {
            Assert.That(ModelMotion.FromNodeName("beam-pump"), Is.EqualTo(PartMotion.BeamPump));
            Assert.That(ModelMotion.FromNodeName("Beam-Pump.002"), Is.EqualTo(PartMotion.BeamPump));
            Assert.That(ModelMotion.FromNodeName("pump-crank"), Is.EqualTo(PartMotion.PumpCrank));
            Assert.That(ModelMotion.FromNodeName("pump-crank_left"), Is.EqualTo(PartMotion.PumpCrank));
            Assert.That(ModelMotion.FromNodeName("beam"), Is.EqualTo(PartMotion.None));
            Assert.That(AssetAnimation.TryParsePart("beam-pump:clock", out AnimatedPart part, out _), Is.True);
            Assert.That(part.Node, Is.EqualTo("beam-pump"));
            Assert.That(part.Driver, Is.EqualTo(AnimationDriver.Clock), "they pump day and night, not in opening hours");

            double stroke = 60.0 / ModelMotion.PumpStrokesPerMinute;
            Assert.That(stroke, Is.InRange(6.0, 10.0), "a real beam pump's slow stroke, seconds");
            Assert.That(ModelMotion.PumpBeamDegrees, Is.InRange(15f, 20f));
            Assert.That(ModelMotion.PumpDegrees(PartMotion.BeamPump, 0), Is.EqualTo(0f).Within(1e-4f), "level at the start of a stroke");
            Assert.That(ModelMotion.PumpDegrees(PartMotion.BeamPump, stroke / 4), Is.EqualTo(ModelMotion.PumpBeamDegrees).Within(1e-3f), "the head up a quarter stroke on");
            Assert.That(ModelMotion.PumpDegrees(PartMotion.BeamPump, stroke * 3 / 4), Is.EqualTo(-ModelMotion.PumpBeamDegrees).Within(1e-3f), "and down three quarters on");
            Assert.That(ModelMotion.PumpDegrees(PartMotion.BeamPump, stroke * 10000 + stroke / 4), Is.EqualTo(ModelMotion.PumpBeamDegrees).Within(0.05f), "hours later, still in time");

            // The cranks turn once a stroke; pointing up from the shaft (cos of the angle) when the beam's +Z end is up (-sin of the beam).
            Assert.That(ModelMotion.PumpDegrees(PartMotion.PumpCrank, 0), Is.EqualTo(90f).Within(1e-3f), "level towards +Z when the beam is level");
            for (int i = 0; i < 16; i++)
            {
                double t = stroke * i / 16;
                double crankUp = Math.Cos(ModelMotion.PumpDegrees(PartMotion.PumpCrank, t) * Math.PI / 180);
                double backEndUp = -Math.Sin(ModelMotion.PumpDegrees(PartMotion.BeamPump, t) * Math.PI / 180) / Math.Sin(ModelMotion.PumpBeamDegrees * Math.PI / 180);
                Assert.That(crankUp, Is.EqualTo(backEndUp).Within(0.05), $"the counterweights rise as the head goes down ({i}/16 of a stroke)");
                Assert.That(ModelMotion.PumpDegrees(PartMotion.PumpCrank, t), Is.InRange(0f, 360f));
            }

            // Night or day, the same: TurnDegrees ignores the opening.
            Assert.That(ModelMotion.TurnDegrees(PartMotion.BeamPump, stroke / 4, 0f), Is.EqualTo(ModelMotion.PumpBeamDegrees).Within(1e-3f), "nodding at night");

            // Pumps side by side do not nod in step; a pump's beam and cranks share its X and so its phase.
            double a = ModelMotion.PumpPhase(-16f), b = ModelMotion.PumpPhase(0f), c = ModelMotion.PumpPhase(16f);
            Assert.That(a, Is.InRange(0.0, 1.0));
            Assert.That(Math.Abs(a - b) > 0.02 && Math.Abs(b - c) > 0.02 && Math.Abs(a - c) > 0.02, Is.True, $"phases {a}, {b}, {c}");
            Assert.That(ModelMotion.PumpPhase(16.00002f), Is.EqualTo(c), "float noise in a node's matrix keeps the phase");
            Assert.That(ModelMotion.PumpDegrees(PartMotion.BeamPump, stroke / 4, 0.5), Is.EqualTo(-ModelMotion.PumpBeamDegrees).Within(1e-3f), "half a stroke out of step");
        }

        [Test]
        public void DoorsOpenTowardsTheStopOnTheirSide()
        {
            // Facing north (+Z): a stop to the east is on the right, one to the west on the left.
            Assert.That(ModelMotion.SideOf(0, 0, 0, 1, 3, 1), Is.EqualTo(1));
            Assert.That(ModelMotion.SideOf(0, 0, 0, 1, -3, 1), Is.EqualTo(-1));
            // Facing east (+X): its right is south.
            Assert.That(ModelMotion.SideOf(0, 0, 1, 0, 2, -3), Is.EqualTo(1));
            Assert.That(ModelMotion.SideOf(0, 0, 0, 1, 0, 5), Is.EqualTo(0), "straight ahead is neither side");
        }

        [Test]
        public void ATrainOpensOnItsPlatformAwayFromTheOtherTrack()
        {
            // Northbound on the west track of a double line: the other track is to the east, so the platform is west.
            Assert.That(ModelMotion.PlatformSide(0, 0, 0, 1, true, 4.2f, 0), Is.EqualTo(-1));
            // Southbound on the east track: the other track is west of it, its right; the platform is on its left, the east.
            Assert.That(ModelMotion.PlatformSide(4.2f, 0, 0, -1, true, 0, 0), Is.EqualTo(-1));
            // A single track with platforms on either hand opens both sides.
            Assert.That(ModelMotion.PlatformSide(0, 0, 0, 1, false, 0, 0), Is.EqualTo(0));
        }

        // A 60 m train standing with its front at the origin facing north (+Z): its right is east (+X), and its body runs south to z = -60.
        // Southbound, it stands over the same stretch with its front at z = -60.
        static sbyte StandNorth(sbyte fallback, params (float x, float z)[] platforms) =>
            ModelMotion.PlatformSideAt(0, 0, 0, 1, 60f, platforms, fallback);

        static sbyte StandSouth(sbyte fallback, params (float x, float z)[] platforms) =>
            ModelMotion.PlatformSideAt(0, -60, 0, -1, 60f, platforms, fallback);

        [Test]
        public void ASideStationOpensOnItsOnePlatformSideInBothDirections()
        {
            // The platform lies 4.7 m east, along the whole train.
            var east = new (float x, float z)[] { (4.7f, -10f), (4.7f, -30f), (4.7f, -50f) };
            Assert.That(StandNorth(0, east), Is.EqualTo(1), "northbound: east is its right");
            Assert.That(StandSouth(0, east), Is.EqualTo(-1), "southbound: east is its left");
        }

        [Test]
        public void AnIslandPlatformIsOnTheInnerSideOfEachOfItsTwoTracks()
        {
            // Tracks at x = 0 and x = 8.4; the island between them has a section beside each (at x = 4.2).
            var island = new (float x, float z)[] { (4.2f, -20f), (4.2f, -40f) };
            Assert.That(StandNorth(0, island), Is.EqualTo(1), "the west track's train: platform on its right");
            Assert.That(ModelMotion.PlatformSideAt(8.4f, 0, 0, 1, 60f, island, 0), Is.EqualTo(-1), "the east track's train, same direction: platform on its left");
            Assert.That(ModelMotion.PlatformSideAt(8.4f, -60f, 0, -1, 60f, island, 0), Is.EqualTo(1), "and the other way round");
        }

        [Test]
        public void ASingleTrackWithPlatformsOnBothSidesOpensBoth()
        {
            var both = new (float x, float z)[] { (-4.7f, -20f), (4.7f, -20f) };
            Assert.That(StandNorth(1, both), Is.EqualTo(0));
            Assert.That(StandSouth(1, both), Is.EqualTo(0));
        }

        [Test]
        public void ThePlatformOfTheNextTrackOrAnotherStationIsNotThisTrains()
        {
            // An outer platform of the track 4.2 m to the east lies 8.9 m from this one: too far to be its own.
            Assert.That(StandNorth(-1, (8.9f, -20f)), Is.EqualTo(-1), "fallback kept");
            // A platform of a station down the line, ahead or far behind the train.
            Assert.That(StandNorth(-1, (4.7f, 40f), (4.7f, -200f)), Is.EqualTo(-1), "fallback kept");
            // Straight under the train is not a platform beside it.
            Assert.That(StandNorth(-1, (0.2f, -20f)), Is.EqualTo(-1), "fallback kept");
        }

        [Test]
        public void WithNoPlatformKnownTheGuessFromTheNextTrackStands()
        {
            Assert.That(ModelMotion.PlatformSideAt(0, 0, 0, 1, 60f, null, -1), Is.EqualTo(-1));
            Assert.That(ModelMotion.PlatformSideAt(0, 0, 0, 1, 60f, Array.Empty<(float x, float z)>(), 0), Is.EqualTo(0));
            Assert.That(ModelMotion.PlatformSideAt(0, 0, 0, 0, 60f, new (float x, float z)[] { (4.7f, -20f) }, 1), Is.EqualTo(1), "no direction, no side");
        }

        [Test]
        public void ThePlatformSideFollowsADiagonalTrain()
        {
            // Facing north-east, its right is south-east: a platform to the south-east, a little behind the front.
            float s = (float)Math.Sqrt(0.5);
            Assert.That(ModelMotion.PlatformSideAt(0, 0, 3, 3, 40f, new (float x, float z)[] { (4.7f * s - 10f * s, -4.7f * s - 10f * s) }, 0), Is.EqualTo(1));
        }

        [Test]
        public void PantographsAreUpUnderWiresAndOnlyTheTrailingOne()
        {
            Assert.That(ModelMotion.FromNodeName("pantograph"), Is.EqualTo(PartMotion.Pantograph));
            Assert.That(ModelMotion.FromNodeName("Pantograph.001"), Is.EqualTo(PartMotion.Pantograph));
            Assert.That(ModelMotion.FromNodeName("pantograph-z"), Is.EqualTo(PartMotion.PantographMinusZ), "not the bare stem and a suffix");
            Assert.That(ModelMotion.FromNodeName("pantograph+z"), Is.EqualTo(PartMotion.PantographPlusZ));
            Assert.That(ModelMotion.FromNodeName("pantograph+z.001"), Is.EqualTo(PartMotion.PantographPlusZ));
            Assert.That(ModelMotion.IsPantograph(PartMotion.Wheel), Is.False);
            Assert.That(ModelMotion.IsPantograph(PartMotion.PantographPlusZ), Is.True);

            // Away from wires, all down.
            foreach (PartMotion p in new[] { PartMotion.Pantograph, PartMotion.PantographMinusZ, PartMotion.PantographPlusZ })
            {
                Assert.That(ModelMotion.PantographRaised(p, false, false), Is.False, p.ToString());
                Assert.That(ModelMotion.PantographRaised(p, false, true), Is.False, p.ToString());
            }

            // Under wires, a lone one is up whichever way it goes.
            Assert.That(ModelMotion.PantographRaised(PartMotion.Pantograph, true, false), Is.True);
            Assert.That(ModelMotion.PantographRaised(PartMotion.Pantograph, true, true), Is.True);

            // Of two, the one at the back for the way it goes; it switches when the vehicle reverses.
            Assert.That(ModelMotion.PantographRaised(PartMotion.PantographMinusZ, true, false), Is.True, "forwards: the back one trails");
            Assert.That(ModelMotion.PantographRaised(PartMotion.PantographPlusZ, true, false), Is.False);
            Assert.That(ModelMotion.PantographRaised(PartMotion.PantographMinusZ, true, true), Is.False);
            Assert.That(ModelMotion.PantographRaised(PartMotion.PantographPlusZ, true, true), Is.True, "backwards: the front one trails");
            Assert.That(ModelMotion.PantographRaised(PartMotion.Wheel, true, false), Is.False);
        }

        /// <summary>The single-arm pantograph the base game's generators draw (Tools/assets/europe_vehicles.py hinged_pantograph): 0.7 m high on a 4 m roof.</summary>
        static readonly PantographRig Rig = new PantographRig(4.12f, -0.55f, 4.12f + 0.55f * (0.64f - 0.12f), 0.55f, 4.64f, -0.15f, PartMotion.PantographMinusZ);

        [Test]
        public void PantographArmsFoldOnTheirHinges()
        {
            Assert.That(ModelMotion.FromNodeName("pan-lower"), Is.EqualTo(PartMotion.PantographLower));
            Assert.That(ModelMotion.FromNodeName("pan-upper.001"), Is.EqualTo(PartMotion.PantographUpper));
            Assert.That(ModelMotion.FromNodeName("pan-head"), Is.EqualTo(PartMotion.PantographHead));
            Assert.That(ModelMotion.IsPantographArm(PartMotion.PantographHead), Is.True);
            Assert.That(ModelMotion.IsPantograph(PartMotion.PantographLower), Is.False, "an arm is not a frame");
            Assert.That(Rig.IsValid, Is.True);
            Assert.That(default(PantographRig).IsValid, Is.False);

            // Raised: as modelled.
            PantographFold up = ModelMotion.FoldPantograph(Rig, 1f);
            Assert.That(up.LowerDegrees, Is.EqualTo(0f).Within(0.01f));
            Assert.That(up.UpperDegrees, Is.EqualTo(0f).Within(0.01f));
            Assert.That(up.HeadDrop, Is.EqualTo(0f).Within(1e-4f));
            Assert.That(up.KneeY, Is.EqualTo(Rig.Ky).Within(1e-3f));
            Assert.That(up.KneeZ, Is.EqualTo(Rig.Kz).Within(1e-3f));

            float l1 = Length(Rig.Ky - Rig.By, Rig.Kz - Rig.Bz), l2 = Length(Rig.Hy - Rig.Ky, Rig.Hz - Rig.Kz);
            float lastDrop = -1f;
            foreach (float f in new[] { 0f, 0.25f, 0.5f, 0.75f })
            {
                PantographFold fold = ModelMotion.FoldPantograph(Rig, 1f - f);
                // The lower arm turned about its hinge ends at the knee.
                (float ky, float kz) = ModelMotion.TurnAboutX(Rig.Ky, Rig.Kz, Rig.By, Rig.Bz, fold.LowerDegrees);
                Assert.That(ky, Is.EqualTo(fold.KneeY).Within(1e-3f), $"{f}");
                Assert.That(kz, Is.EqualTo(fold.KneeZ).Within(1e-3f), $"{f}");
                // The upper arm turned about the knee and moved with it holds the head, come straight down.
                (float hy, float hz) = ModelMotion.TurnAboutX(Rig.Hy, Rig.Hz, Rig.Ky, Rig.Kz, fold.UpperDegrees);
                hy += fold.KneeY - Rig.Ky;
                hz += fold.KneeZ - Rig.Kz;
                Assert.That(hy, Is.EqualTo(Rig.Hy - fold.HeadDrop).Within(1e-3f), $"{f}");
                Assert.That(hz, Is.EqualTo(Rig.Hz).Within(1e-3f), $"{f}: straight down");
                Assert.That(Length(fold.KneeY - Rig.By, fold.KneeZ - Rig.Bz), Is.EqualTo(l1).Within(1e-3f), "the arms keep their length");
                Assert.That(Length(hy - fold.KneeY, hz - fold.KneeZ), Is.EqualTo(l2).Within(1e-3f));
                if (lastDrop >= 0f) Assert.That(fold.HeadDrop, Is.GreaterThan(lastDrop), "lower the more it is folded");
                lastDrop = fold.HeadDrop;
                Assert.That(fold.KneeZ, Is.GreaterThan(Rig.Bz), "the knee stays on the side it was modelled");
            }

            PantographFold folded = ModelMotion.FoldPantograph(Rig, 0f);
            Assert.That(Rig.Hy - folded.HeadDrop - Rig.By, Is.EqualTo(ModelMotion.PantographFoldedMetres).Within(1e-3f), "folded flat on the frame");
            Assert.That(ModelMotion.FoldPantograph(default, 0f).HeadDrop, Is.EqualTo(0f), "no rig, no motion");
        }

        [Test]
        public void PantographsRiseAndFoldOverAFewSeconds()
        {
            Assert.That(ModelMotion.PantographStep(0f, true, ModelMotion.PantographSeconds / 2), Is.EqualTo(0.5f).Within(1e-5f));
            Assert.That(ModelMotion.PantographStep(0.5f, true, ModelMotion.PantographSeconds), Is.EqualTo(1f), "and stop at the top");
            Assert.That(ModelMotion.PantographStep(1f, false, ModelMotion.PantographSeconds / 3), Is.EqualTo(2f / 3f).Within(1e-5f));
            Assert.That(ModelMotion.PantographStep(0.1f, false, 10f), Is.EqualTo(0f));
            Assert.That(ModelMotion.PantographStep(0.4f, true, 0f), Is.EqualTo(0.4f), "paused, they stay");
            Assert.That(ModelMotion.PantographSeconds, Is.EqualTo(3f));
        }

        [Test]
        public void ATrainUnderWiresRaisesTheTrailingEndOfEachCar()
        {
            var train = new TrainPantographs();
            // Three cars going +x, front at 100, back at 40; under wires from the first sight.
            train.Update(3, 100f, 0f, 40f, 0f, true, 0, 30);
            Assert.That(train.Cars, Is.EqualTo(3));
            Assert.That(train.Reversed, Is.False);
            train.Car(0, false, out float single, out float plusZ, out float minusZ);
            Assert.That((single, plusZ, minusZ), Is.EqualTo((1f, 0f, 1f)), "the -z end trails and is up from the first sight");
            train.Car(2, true, out _, out plusZ, out minusZ);
            Assert.That((plusZ, minusZ), Is.EqualTo((1f, 0f)), "the far end car, drawn turned round, raises its +z one");

            // Away from wires every pantograph folds over 3 s.
            train.Update(3, 101f, 0f, 41f, 0f, false, 45, 30);
            train.Car(0, false, out single, out _, out minusZ);
            Assert.That(minusZ, Is.EqualTo(0.5f).Within(1e-5f));
            Assert.That(single, Is.EqualTo(0.5f).Within(1e-5f));

            // Further in a frame than it is long (a high game speed): still going the same way.
            train.Update(3, 300f, 0f, 240f, 0f, false, 46, 30);
            Assert.That(train.Reversed, Is.False);
        }

        [Test]
        public void AReversalFoldsOnePantographAndRaisesTheOtherOfEveryCar()
        {
            var train = new TrainPantographs();
            train.Update(2, 100f, 0f, 60f, 0f, true, 0, 30);
            // It reverses: the front is now where the back was.
            train.Update(2, 60f, 0f, 100f, 0f, true, 30, 30);
            Assert.That(train.Reversed, Is.True);
            // The car drawn first is the one that was last.
            train.Car(0, false, out _, out float plusZ, out float minusZ);
            Assert.That(minusZ, Is.EqualTo(1f / 3f).Within(1e-5f), "its trailing end rises over 3 s");
            Assert.That(plusZ, Is.EqualTo(2f / 3f).Within(1e-5f), "the end that trailed folds as it does");
            for (ulong tick = 60; tick <= 90; tick += 30) train.Update(2, 60f - tick / 30f, 0f, 100f - tick / 30f, 0f, true, tick, 30);
            Assert.That(train.Reversed, Is.True, "still going the new way");
            train.Car(0, false, out _, out plusZ, out minusZ);
            Assert.That((plusZ, minusZ), Is.EqualTo((0f, 1f)));
            train.Car(1, true, out _, out plusZ, out minusZ);
            Assert.That((plusZ, minusZ), Is.EqualTo((1f, 0f)), "the car now at the back, drawn turned round");

            // Back again: each car's state is its own and carries on from where it was.
            train.Update(2, 100f, 0f, 60f, 0f, true, 120, 30);
            Assert.That(train.Reversed, Is.False);
            train.Car(0, false, out _, out plusZ, out minusZ);
            Assert.That(minusZ, Is.EqualTo(1f / 3f).Within(1e-5f));
            Assert.That(plusZ, Is.EqualTo(2f / 3f).Within(1e-5f));
        }

        [Test]
        public void ATrainOfAnotherLengthStartsAgain()
        {
            var train = new TrainPantographs();
            train.Update(2, 100f, 0f, 60f, 0f, false, 0, 30);
            train.Update(4, 100f, 0f, 20f, 0f, true, 30, 30);
            Assert.That(train.Cars, Is.EqualTo(4));
            train.Car(3, false, out float single, out _, out float minusZ);
            Assert.That((single, minusZ), Is.EqualTo((1f, 1f)), "where they should be at once");
            new TrainPantographs().Car(0, false, out single, out float plusZ, out minusZ);
            Assert.That((single, plusZ, minusZ), Is.EqualTo((0f, 0f, 0f)), "never seen: all down");
        }

        static float Length(float y, float z) => (float)Math.Sqrt(y * y + z * z);
    }
}
