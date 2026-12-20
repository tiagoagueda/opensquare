using System;
using System.Collections.Generic;
using System.Numerics;
using NUnit.Framework;
using OpenSquare.Core.Rail;

namespace OpenSquare.Tests
{
    /// <summary>
    /// A maglev's guideway (issue #1178): a slim beam with a T top the
    /// vehicle wraps round, on single piers about every 25 to 31 m with the
    /// ground under it free, banked into curves up to 12 degrees.
    /// </summary>
    public class MaglevGuidewayTests
    {
        [Test]
        public void TheBeamIsASlimBoxWithATTopAtTheRunningHeight()
        {
            (float X, float Y)[] up = MaglevGuideway.Outline(elevated: true);
            (float X, float Y)[] low = MaglevGuideway.Outline(elevated: false);
            float top = float.MinValue, bottom = float.MaxValue, wide = 0f;
            foreach ((float x, float y) in up)
            {
                top = Math.Max(top, y);
                bottom = Math.Min(bottom, y);
                wide = Math.Max(wide, Math.Abs(x));
            }

            Assert.That(2f * wide, Is.EqualTo(2.8f).Within(1e-4f), "2.8 m across the top");
            Assert.That(top - bottom, Is.InRange(1.5f, 2f), "1.5 to 2 m deep in the air");
            Assert.That(top, Is.EqualTo(MaglevGuideway.RunningHeight), "the running surface where the trains already sit");

            // The same top on the ground, standing on the formation; narrower below than at the top, with lips the stators hang under.
            float lowTop = float.MinValue, lowBottom = float.MaxValue;
            foreach ((float _, float y) in low)
            {
                lowTop = Math.Max(lowTop, y);
                lowBottom = Math.Min(lowBottom, y);
            }

            Assert.That(lowTop, Is.EqualTo(top));
            Assert.That(lowBottom, Is.EqualTo(0f));
            Assert.That(Math.Abs(up[0].X), Is.LessThan(MaglevGuideway.TopHalfWidth));
            Assert.That(MaglevGuideway.StatorOuter, Is.LessThanOrEqualTo(MaglevGuideway.TopHalfWidth));
            Assert.That(MaglevGuideway.StatorInner, Is.GreaterThanOrEqualTo(MaglevGuideway.WebHalfWidth));
        }

        [Test]
        public void PiersStandEvenlyNeverMoreThan31MetresApart()
        {
            Assert.That(MaglevGuideway.PierCount(5f), Is.EqualTo(0), "none on a joint's short piece");
            for (float length = 20f; length <= 3000f; length += 7.3f)
            {
                int n = MaglevGuideway.PierCount(length);
                Assert.That(n, Is.GreaterThanOrEqualTo(1));
                float spacing = length / n;
                Assert.That(spacing, Is.LessThanOrEqualTo(MaglevGuideway.MaxPierSpacing + 1e-3f), "at " + length);
                Assert.That(MaglevGuideway.PierAlong(0, n, length), Is.EqualTo(spacing * 0.5f).Within(1e-3f), "half a span in");
                Assert.That(MaglevGuideway.PierAlong(n - 1, n, length), Is.EqualTo(length - spacing * 0.5f).Within(1e-2f));
            }

            // On a long line most spans are the usual 25 to 31 m.
            float far = 1000f / MaglevGuideway.PierCount(1000f);
            Assert.That(far, Is.InRange(MaglevGuideway.UsualPierSpacing, MaglevGuideway.MaxPierSpacing));
        }

        [Test]
        public void TheBeamBanksIntoCurvesUpTo12Degrees()
        {
            float v = 500f / 3.6f;
            Assert.That(MaglevGuideway.BankRadians(0f, v), Is.EqualTo(0f), "straight");
            float twelve = (float)(12.0 * Math.PI / 180.0);

            // 6.6 km curves at 500 km/h: the full 12 degrees; a tighter curve no more.
            Assert.That(MaglevGuideway.BankRadians(1f / 6600f, v), Is.EqualTo(twelve).Within(1e-5f));
            Assert.That(MaglevGuideway.BankRadians(1f / 500f, v), Is.EqualTo(twelve).Within(1e-5f));
            Assert.That(MaglevGuideway.BankRadians(-1f / 500f, v), Is.EqualTo(-twelve).Within(1e-5f), "the other way into a left-hand curve");

            // A very gentle curve banks a little: tan a = v² / (g r).
            float gentle = MaglevGuideway.BankRadians(1f / 200000f, v);
            Assert.That(gentle, Is.EqualTo((float)Math.Atan(v * v / 200000.0 / 9.81)).Within(1e-5f));
            Assert.That(gentle, Is.LessThan(twelve));

            // Turning right is positive: the right of (x, z) is (z, -x), so heading +Z a bend toward +X turns right.
            Assert.That(MaglevGuideway.Curvature(0f, 1f, 1f, 0f), Is.GreaterThan(0f));
            Assert.That(MaglevGuideway.Curvature(0f, 1f, -1f, 0f), Is.LessThan(0f));
            Assert.That(MaglevGuideway.Curvature(0f, 100f, 0f, 0f), Is.EqualTo(0f));
            // A circle of radius 400 m: |curvature| = 1/400.
            Assert.That(Math.Abs(MaglevGuideway.Curvature(400f, 0f, 0f, -400f)), Is.EqualTo(1f / 400f).Within(1e-7f));

            // Banked to the right, the right edge of the top goes down and the left up, about the running surface's middle.
            MaglevGuideway.Bank(MaglevGuideway.TopHalfWidth, MaglevGuideway.RunningHeight, twelve, out float rx, out float ry);
            MaglevGuideway.Bank(-MaglevGuideway.TopHalfWidth, MaglevGuideway.RunningHeight, twelve, out float lx, out float ly);
            Assert.That(ry, Is.LessThan(MaglevGuideway.RunningHeight));
            Assert.That(ly, Is.GreaterThan(MaglevGuideway.RunningHeight));
            Assert.That(Math.Sqrt(rx * rx + (ry - MaglevGuideway.RunningHeight) * (ry - MaglevGuideway.RunningHeight)), Is.EqualTo(MaglevGuideway.TopHalfWidth).Within(1e-4f));
            MaglevGuideway.Bank(0f, MaglevGuideway.RunningHeight, twelve, out float cx, out float cy);
            Assert.That(cx, Is.EqualTo(0f).Within(1e-6f));
            Assert.That(cy, Is.EqualTo(MaglevGuideway.RunningHeight).Within(1e-6f));
        }

        [Test]
        public void OverUnevenGroundThePiersFollowTheGroundAndTheBeamItsGrade()
        {
            // A line laid with the default ends (10 m up at each end, one even grade between), 1.2 km over rolling ground.
            const float length = 1200f;
            static float Ground(float d) => 30f + 1.2f * (float)Math.Sin(d / 90.0) + 0.6f * (float)Math.Sin(d / 23.0 + 1.0);
            float start = Ground(0f) + MaglevGuideway.DefaultElevation, end = Ground(length) + MaglevGuideway.DefaultElevation;
            int n = MaglevGuideway.PierCount(length);
            float previous = start;
            for (int i = 0; i < n; i++)
            {
                float d = MaglevGuideway.PierAlong(i, n, length);
                float formation = start + (end - start) * d / length;
                float underside = formation + MaglevGuideway.UndersideHeight;
                float pier = MaglevGuideway.PierHeight(underside, Ground(d));
                Assert.That(pier, Is.InRange(MaglevGuideway.UsualLowest, MaglevGuideway.UsualHighest), "pier " + i + " at " + d + " m");
                Assert.That(Ground(d) + pier, Is.EqualTo(underside).Within(1e-3f), "it meets the beam's underside");
                Assert.That(Math.Abs(formation - previous), Is.LessThanOrEqualTo(Math.Abs(end - start) + 1e-3f), "the beam keeps its grade");
                previous = formation;
            }

            // Where the beam comes down to the ground there is no pier: it rests on the ground.
            Assert.That(MaglevGuideway.PierHeight(10.5f, 10f), Is.EqualTo(0f));
            Assert.That(MaglevGuideway.PierHeight(9f, 10f), Is.EqualTo(0f));
            Assert.That(MaglevGuideway.PierHeight(16f, 10f), Is.EqualTo(6f));
        }
    

        static SleeperTrack Track(float x0, float z0, float x1, float z1, bool diverging = false)
        {
            var path = new List<Vector3>();
            for (int i = 0; i <= 8; i++)
            {
                float f = i / 8f;
                path.Add(new Vector3(x0 + (x1 - x0) * f, 0f, z0 + (z1 - z0) * f));
            }

            return new SleeperTrack { Path = path, Diverging = diverging, GaugeMetres = 1.435f };
        }

        [Test]
        public void ASwitchIsOneBendingBeamNotTwoLyingOverEachOther()
        {
            // A switch: the straight road and the diverging one leave from the same end; drawn once, as the switch's beam on the straight road.
            List<MaglevGuideway.ThroughBeam> beams = MaglevGuideway.BeamsThrough(new[] { Track(0f, 0f, 3f, 60f, diverging: true), Track(0f, 0f, 0f, 60f) });
            Assert.That(beams.Count, Is.EqualTo(1));
            Assert.That(beams[0].Track, Is.EqualTo(1), "the straight road");
            Assert.That(beams[0].Switch, Is.True);

            // The same where the two meet (a trailing switch), and where one track is run both ways.
            beams = MaglevGuideway.BeamsThrough(new[] { Track(0f, 0f, 0f, 60f), Track(3f, 0f, 0f, 60f, diverging: true), Track(0f, 60f, 0f, 0f) });
            Assert.That(beams.Count, Is.EqualTo(1));
            Assert.That(beams[0].Switch, Is.True);

            // A crossover between the two tracks of a double line, 5.1 m apart: a switch beam on each track, the crossing road not drawn.
            beams = MaglevGuideway.BeamsThrough(new[] { Track(0f, 0f, 0f, 80f), Track(5.1f, 0f, 5.1f, 80f), Track(0f, 0f, 5.1f, 80f, diverging: true) });
            Assert.That(beams.Count, Is.EqualTo(2));
            Assert.That(beams[0].Switch && beams[1].Switch, Is.True);

            // Two tracks side by side, and a plain joint, are beams of their own with no switch.
            beams = MaglevGuideway.BeamsThrough(new[] { Track(0f, 0f, 0f, 20f), Track(5.1f, 0f, 5.1f, 20f) });
            Assert.That(beams.Count, Is.EqualTo(2));
            Assert.That(beams[0].Switch || beams[1].Switch, Is.False);
            Assert.That(MaglevGuideway.BeamsThrough(null), Is.Empty);
        }

        [Test]
        public void ASwitchBeamStandsOnDrivesEvenlyAlongIt()
        {
            Assert.That(MaglevGuideway.SwitchDrives(10f), Is.EqualTo(MaglevGuideway.MinSwitchDrives));
            Assert.That(MaglevGuideway.SwitchDrives(78f), Is.InRange(5, 6), "Transrapid's shortest switch");
            Assert.That(MaglevGuideway.SwitchDrives(148f), Is.InRange(9, 11), "and its longest");
            int n = MaglevGuideway.SwitchDrives(90f);
            Assert.That(MaglevGuideway.DriveAlong(0, n, 90f), Is.EqualTo(45f / n).Within(1e-4f), "half a step in");
            Assert.That(MaglevGuideway.DriveAlong(n - 1, n, 90f), Is.EqualTo(90f - 45f / n).Within(1e-3f));

            // A dead end's block stands over the running surface and wider than the beam's top.
            Assert.That(MaglevGuideway.EndBlockRise, Is.GreaterThan(0f));
            Assert.That(MaglevGuideway.EndBlockOverhang, Is.GreaterThan(0f));
            Assert.That(MaglevGuideway.EndBlockLength, Is.InRange(1f, 6f));
        }
            // ------------------------------------------------------------ the trough, platforms and levels of detail (#1178)

        [Test]
        public void TheTroughIsAUWithItsFloorAtTheRunningHeight()
        {
            (float X, float Y)[] u = MaglevGuideway.TroughOutline(elevated: true);
            Assert.That(u.Length, Is.EqualTo(8));
            for (int i = 0; i < u.Length; i++)
            {
                Assert.That(u[i].X, Is.EqualTo(-u[u.Length - 1 - i].X).Within(1e-5f), "the same either side");
                Assert.That(u[i].Y, Is.EqualTo(u[u.Length - 1 - i].Y).Within(1e-5f));
            }

            Assert.That(u[3].Y, Is.EqualTo(MaglevGuideway.RunningHeight), "the floor where the beam's top is");
            Assert.That(u[1].Y, Is.EqualTo(MaglevGuideway.TroughWallTop));
            Assert.That(u[0].Y, Is.EqualTo(MaglevGuideway.RunningHeight - MaglevGuideway.BeamDepth), "a box beam under it in the air");
            Assert.That(MaglevGuideway.TroughOutline(elevated: false)[0].Y, Is.EqualTo(0f), "on the formation on the ground");

            // About 4.2 m across over its walls, which rise about a metre over the floor (Yamanashi's is so).
            Assert.That(2f * MaglevGuideway.TroughOuterHalfWidth, Is.InRange(3.8f, 4.6f));
            Assert.That(MaglevGuideway.TroughWallRise, Is.InRange(0.8f, 1.4f));
            Assert.That(MaglevGuideway.HalfWidth(true), Is.EqualTo(MaglevGuideway.TroughOuterHalfWidth));
            Assert.That(MaglevGuideway.HalfWidth(false), Is.EqualTo(MaglevGuideway.TopHalfWidth));

            // The coils face into the trough on each wall, within its height.
            foreach (int side in new[] { -1, 1 })
            {
                (float X, float Y)[] coil = MaglevGuideway.CoilPanel(side);
                Assert.That(coil.Length, Is.EqualTo(2));
                Assert.That(Math.Abs(coil[0].X), Is.LessThan(MaglevGuideway.TroughInnerHalfWidth));
                Assert.That(Math.Sign(coil[0].X), Is.EqualTo(side));
                foreach ((float _, float y) in coil) Assert.That(y, Is.InRange(MaglevGuideway.RunningHeight, MaglevGuideway.TroughWallTop));
            }
        }

        [Test]
        public void FarOffABeamIsOnePlainBoxAsWideAsItsWidestPart()
        {
            foreach (bool trough in new[] { false, true })
            {
                (float X, float Y)[] box = MaglevGuideway.CoarseOutline(elevated: true, trough);
                Assert.That(box.Length, Is.EqualTo(4));
                Assert.That(box[2].X, Is.EqualTo(MaglevGuideway.HalfWidth(trough)));
                Assert.That(box[1].Y, Is.EqualTo(trough ? MaglevGuideway.TroughWallTop : MaglevGuideway.RunningHeight));
                Assert.That(box[0].Y, Is.EqualTo(MaglevGuideway.RunningHeight - MaglevGuideway.BeamDepth));
                Assert.That(MaglevGuideway.CoarseOutline(elevated: false, trough)[0].Y, Is.EqualTo(0f));
            }

            Assert.That(MaglevGuideway.CoarseStep, Is.GreaterThan(3f), "coarser than the near sweep");
        }

        [Test]
        public void PlatformsStandAtTheCarsFloorClearOfTheGuideway()
        {
            // A railway platform is 0.55 m over the track's line; a maglev's stands at its cars' floor.
            Assert.That(MaglevGuideway.PlatformLift(0.55f), Is.EqualTo(MaglevGuideway.CarFloorHeight - 0.55f).Within(1e-5f));
            Assert.That(MaglevGuideway.PlatformLift(5f), Is.EqualTo(0f), "never lowered");
            Assert.That(MaglevGuideway.CarFloorHeight, Is.GreaterThan(MaglevGuideway.FormationOverLine + MaglevGuideway.RunningHeight),
                "the floor is over the running surface");
            Assert.That(MaglevGuideway.PlatformEdgeOffset(true), Is.GreaterThan(MaglevGuideway.TroughOuterHalfWidth));
            Assert.That(MaglevGuideway.PlatformEdgeOffset(false), Is.GreaterThan(MaglevGuideway.TopHalfWidth));
        }

        [Test]
        public void MaglevTrackComesAsATroughAndTroughTrainsKeepToIt()
        {
            RailRules rules = RailRules.Default();
            RailRules.Current = rules;
            try
            {
                Assert.That(RailPresets.OffersTrough(RailKind.Maglev, rules), Is.True);
                Assert.That(RailPresets.OffersTrough(RailKind.HighSpeed, rules), Is.False);
                Assert.That(RailPresets.OffersTrough(RailKind.Metro, rules), Is.False);

                RailCrossSection beam = RailPresets.Compose(RailKind.Maglev, 2, Electrification.None, rules);
                RailCrossSection trough = RailPresets.Compose(RailKind.Maglev, 2, Electrification.None, rules, trough: true);
                Assert.That(beam.Trough, Is.False);
                Assert.That(trough.Trough, Is.True);
                Assert.That(trough.Id, Is.EqualTo(beam.Id + "-" + RailPresets.TroughWord));
                Assert.That(trough.Clone().Trough, Is.True);
                Assert.That(RailPresets.Compose(RailKind.HighSpeed, 2, Electrification.Overhead, rules, trough: true).Trough, Is.False, "only maglev");

                RailPresets.ResetToBuiltIn();
                Assert.That(RailPresets.Get(trough.Id)?.Trough, Is.True, "a preset, so a segment keeps it through its id");
                Assert.That(RailPicker.With(beam, rules, trough: true), Is.EqualTo(trough.Id));
                Assert.That(RailPicker.With(trough, rules, trough: false), Is.EqualTo(beam.Id));
                Assert.That(RailPicker.With(trough, rules, tracks: 1), Does.EndWith("-" + RailPresets.TroughWord), "a change of tracks keeps it");

                OpenSquare.Core.Transit.TransitVehicleType onBeam = new OpenSquare.Core.Transit.TransitVehicleType { Id = "test.beam", Mode = OpenSquare.Core.Transit.TransitMode.Maglev, GaugeMm = RailRules.StandardGaugeMm };
                Assert.That(onBeam.Trough, Is.False);
                byte lane = (byte)(RailKind.Maglev + 1);
                int g = RailRules.StandardGaugeMm;
                Assert.That(OpenSquare.Core.Transit.TrainRoutes.CanRun(onBeam, g, lane, g, false, false, false), Is.True);
                Assert.That(OpenSquare.Core.Transit.TrainRoutes.CanRun(onBeam, g, lane, g, false, false, false, default, false, troughTrack: true), Is.False, "a T-beam train cannot wrap round a trough");
                var inTrough = new OpenSquare.Core.Transit.TransitVehicleType
                {
                    Id = "test.trough", Mode = OpenSquare.Core.Transit.TransitMode.Maglev, GaugeMm = g,
                    Spec = new OpenSquare.Core.Assets.VehicleSpec { RunningGear = OpenSquare.Core.Assets.RunningGear.Trough },
                };
                Assert.That(inTrough.Trough, Is.True);
                Assert.That(OpenSquare.Core.Transit.TrainRoutes.CanRun(inTrough, g, lane, g, false, false, false, default, false, troughTrack: true), Is.True);
                Assert.That(OpenSquare.Core.Transit.TrainRoutes.CanRun(inTrough, g, lane, g, false, false, false), Is.False, "nor a trough train on a T-beam");
                Assert.That(OpenSquare.Core.Assets.AssetDefinition.Parse("id = \"jp\"\ntype = \"vehicle\"\nmodel = \"m.glb\"\nwidth_m = 2.9\ndepth_m = 24.0\nheight_m = 4.5\n"
                    + "[vehicle]\nmode = \"rail\"\nmax_speed_kmh = 500\npassengers = 80\nrole = \"train\"\nrunning_gear = \"trough\"\n").Spec.RunningGear,
                    Is.EqualTo(OpenSquare.Core.Assets.RunningGear.Trough), "the key a vehicle's file names it by");
            }
            finally
            {
                RailRules.Current = null;
                RailPresets.ResetToBuiltIn();
            }
        }
    }
}
