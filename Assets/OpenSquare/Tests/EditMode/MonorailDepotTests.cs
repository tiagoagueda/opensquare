using System;
using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Transit;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Monorail depots (issue #1145): a switch on the line's beam, an access beam
    /// bending off and ramping down at the type's steepest grade, and a yard on
    /// the ground with a traverser (straddle) or a fan of switches (suspended);
    /// lines run only the trains their depots have room for, save those built
    /// before depots.
    /// </summary>
    public class MonorailDepotTests
    {
        static MonorailType Straddle => MonorailCatalog.Type(MonorailCatalog.Straddle);
        static MonorailType Suspended => MonorailCatalog.Type(MonorailCatalog.Suspended);

        static float Flat(float x, float z) => 0f;

        static MonorailWaypoint S(float x, float z) => new MonorailWaypoint(x, z, true);

        // Three stations along +Z, at 0, 1000 and 2000.
        static List<MonorailSupport> Host(MonorailType type)
        {
            MonorailLayout host = MonorailLayout.Plan(type, new[] { S(0f, 0f), S(0f, 1000f), S(0f, 2000f) }, Flat);
            Assert.That(host.Ok, Is.True, host.Problem);
            return host.Supports;
        }

        static MonorailDepotLayout Plan(MonorailType type, float qx, float qz, Func<float, float, float> ground = null) =>
            MonorailDepots.Plan(type, Host(type), 0, 0f, 500f, qx, qz, null, ground ?? Flat);

        [Test]
        public void EachTypeHasItsDepotForm()
        {
            Assert.That(Straddle.DepotFormOf, Is.EqualTo(MonorailDepotForm.Traverser));
            Assert.That(Suspended.DepotFormOf, Is.EqualTo(MonorailDepotForm.Fan));
            foreach (MonorailType type in new[] { Straddle, Suspended })
            {
                Assert.That(type.DepotBays, Is.InRange(4, 20));
                Assert.That(type.DepotCents / 100.0, Is.InRange(5e6, 50e6), "a depot costs tens of millions of euros");
                Assert.That(type.DepotUpkeepYearCents, Is.GreaterThan(0));
                Assert.That(MonorailDepots.YardWidth(type), Is.EqualTo(type.DepotBays * MonorailDepots.BayPitch(type) + 2f * MonorailDepots.YardMargin).Within(1e-4f));
                Assert.That(MonorailDepots.YardLength(type), Is.GreaterThan(type.TrainLengthM * 2f), "an approach and a stabling beam");
            }

            Assert.That(Suspended.DepotRunningHeightM, Is.GreaterThan(Straddle.DepotRunningHeightM), "a suspended train hangs under its rail");
        }

        [Test]
        public void ADepotLeavesAtASwitchAndRampsDownToAYardOnTheGround()
        {
            MonorailType type = Straddle;
            MonorailDepotLayout d = Plan(type, 300f, 700f);
            Assert.That(d.Ok, Is.True, d.Problem);
            Assert.That(d.Switch, Is.True);
            Assert.That(d.Side, Is.EqualTo(1f), "the yard lies to the right of the way north");
            Assert.That(d.SwitchZ, Is.EqualTo(500f).Within(1f));
            Assert.That(d.Bays, Is.EqualTo(type.DepotBays));

            // Level at the beam's height round the bend, then down at the steepest grade.
            Assert.That(d.Access[0].Y, Is.EqualTo(d.SwitchY).Within(1e-3f));
            Assert.That(d.Access[d.Access.Count - 1].Y, Is.EqualTo(d.YardY).Within(1e-3f));
            Assert.That(d.YardY, Is.EqualTo(type.DepotRunningHeightM).Within(1e-3f));
            Assert.That(d.RampMetres, Is.EqualTo((d.SwitchY - d.YardY) / type.MaxGradient).Within(0.5f));
            Assert.That(d.RampMetres, Is.InRange(100f, 250f), "about 170 m, as Tiago chose");
            for (int i = 1; i < d.Access.Count; i++)
            {
                float dx = d.Access[i].X - d.Access[i - 1].X, dz = d.Access[i].Z - d.Access[i - 1].Z;
                float run = (float)Math.Sqrt(dx * dx + dz * dz);
                Assert.That(run, Is.GreaterThan(0f));
                Assert.That(Math.Abs(d.Access[i].Y - d.Access[i - 1].Y) / run, Is.LessThanOrEqualTo(type.MaxGradient + 1e-3f), "never steeper than the type allows");
            }

            Assert.That(d.Piers, Is.GreaterThan(0));
            Assert.That(d.AccessMetres, Is.GreaterThan(d.RampMetres));

            // The yard beyond the ramp's foot, along its way.
            MonorailSupport foot = d.Access[d.Access.Count - 1];
            Assert.That((d.YardX - foot.X) * d.YardDirX + (d.YardZ - foot.Z) * d.YardDirZ, Is.EqualTo(d.YardLength * 0.5f).Within(0.01f));
            Assert.That(MonorailDepots.YardCorners(d).Length, Is.EqualTo(4));
            MonorailDepots.BayLine(type, d.YardX, d.YardZ, d.YardDirX, d.YardDirZ, d.YardLength, d.Bays, 0, out float x0, out float z0, out float x1, out float z1);
            float bay = (float)Math.Sqrt((x1 - x0) * (x1 - x0) + (z1 - z0) * (z1 - z0));
            Assert.That(bay, Is.EqualTo(MonorailDepots.BayLength(type)).Within(0.01f));

            // It costs its switch, its beam, its piers and the depot.
            long cents = d.BuildCents(type);
            Assert.That(cents, Is.GreaterThan(type.DepotCents + type.SwitchCents));
            Assert.That(d.UpkeepYearCents(type), Is.GreaterThan(type.DepotUpkeepYearCents));
        }

        [Test]
        public void ASuspendedLinesDepotIsReachedTheSameWay()
        {
            MonorailType type = Suspended;
            MonorailDepotLayout d = Plan(type, -300f, 700f);
            Assert.That(d.Ok, Is.True, d.Problem);
            Assert.That(d.Side, Is.EqualTo(-1f));
            Assert.That(d.YardY, Is.EqualTo(type.DepotRunningHeightM).Within(1e-3f));
            Assert.That(d.RampMetres, Is.EqualTo((d.SwitchY - d.YardY) / type.MaxGradient).Within(0.5f));
        }

        [Test]
        public void ItIsRefusedWhereItCannotBeBuilt()
        {
            MonorailType type = Straddle;

            // The yard clicked before the ramp could reach the ground.
            MonorailDepotLayout close = Plan(type, 150f, 620f);
            Assert.That(close.Ok, Is.False);
            Assert.That(close.Problem, Does.Contain("too close").Or.Contain("bend"));

            // Ground over the beam.
            Assert.That(Plan(type, 300f, 700f, (x, z) => x > 50f ? 100f : 0f).Ok, Is.False);

            // Ground that rises and falls over the yard.
            MonorailDepotLayout uneven = Plan(type, 300f, 700f, (x, z) => x > 150f ? (float)Math.Sin(z * 0.1) * 3f : 0f);
            Assert.That(uneven.Ok, Is.False);

            // Clicked at a station: the switch stands clear past its platforms, as a branch's does.
            MonorailDepotLayout atStation = MonorailDepots.Plan(type, Host(type), 0, 0f, 1000f, 300f, 1300f, null, Flat);
            Assert.That(atStation.Ok, Is.True, atStation.Problem);
            Assert.That(atStation.SwitchZ - 1000f, Is.GreaterThanOrEqualTo(type.StationLength * 0.5f + type.SwitchLengthM));

            // No beam.
            Assert.That(MonorailDepots.Plan(type, null, 0, 0f, 500f, 300f, 700f, null, Flat).Ok, Is.False);
        }

        [Test]
        public void LinesRunOnlyTheTrainsTheirDepotsHaveRoomFor()
        {
            Assert.That(MonorailDepots.InService(new[] { 3, 5, 4 }, new[] { false, true, false }, 6), Is.EqualTo(new[] { 3, 5, 3 }),
                "the line from before depots runs all its trains; the others share six bays in turn");
            Assert.That(MonorailDepots.InService(new[] { 3, 2 }, new[] { false, false }, 0), Is.EqualTo(new[] { 0, 0 }), "no depot, no trains");
            Assert.That(MonorailDepots.InService(new[] { 3 }, null, 10), Is.EqualTo(new[] { 3 }));
            Assert.That(MonorailDepots.InService(null, null, 4), Is.Empty);
        }
    }
}
