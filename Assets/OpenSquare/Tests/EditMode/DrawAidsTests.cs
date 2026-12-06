using System;
using NUnit.Framework;
using OpenSquare.Core.Draw;
using OpenSquare.Core.Setup;

namespace OpenSquare.Tests
{
    /// <summary>Precision building (issue #598) and the cost label by the cursor (issue #463).</summary>
    public class DrawAidsTests
    {
        const double Tolerance = 1e-6;

        [Test]
        public void WithNothingHeldTheEndPointStaysWhereTheCursorIs()
        {
            Aim aim = DrawAids.Resolve(0, 0, 30, 40, false, 0, 0, snap: false, straight: false, 15);
            Assert.That(aim.X, Is.EqualTo(30).Within(Tolerance));
            Assert.That(aim.Z, Is.EqualTo(40).Within(Tolerance));
            Assert.That(aim.Length, Is.EqualTo(50).Within(Tolerance));
            Assert.That(aim.Snapped, Is.False);
            Assert.That(aim.HasAngle, Is.False);
            Assert.That(aim.Degrees, Is.EqualTo(DrawAids.Bearing(30, 40)).Within(Tolerance), "no line before: the bearing from north");
        }

        [Test]
        public void ShiftWithNoLineBeforeRoundsTheBearingAndKeepsTheLength()
        {
            // 37 degrees east of north snaps to 30 with a 15 degree step.
            double r = 37.0 * Math.PI / 180.0;
            Aim aim = DrawAids.Resolve(100, 100, 100 + Math.Sin(r) * 80, 100 + Math.Cos(r) * 80, false, 0, 0, snap: true, straight: false, 15);
            Assert.That(aim.Degrees, Is.EqualTo(30).Within(Tolerance));
            Assert.That(aim.Length, Is.EqualTo(80).Within(Tolerance));
            Assert.That(aim.X, Is.EqualTo(100 + Math.Sin(30 * Math.PI / 180.0) * 80).Within(Tolerance));
            Assert.That(aim.Snapped, Is.True);
        }

        [Test]
        public void ShiftSnapsTheTurnOffTheLineBefore()
        {
            // The line before runs north. The cursor is 50 degrees to its right: 45 with a step of 15.
            double r = 50.0 * Math.PI / 180.0;
            Aim aim = DrawAids.Resolve(0, 0, Math.Sin(r) * 100, Math.Cos(r) * 100, true, 0, 1, snap: true, straight: false, 15);
            Assert.That(aim.HasAngle, Is.True);
            Assert.That(aim.Degrees, Is.EqualTo(45).Within(Tolerance));
            Assert.That(aim.X, Is.EqualTo(Math.Sin(Math.PI / 4) * 100).Within(1e-6));
            Assert.That(aim.Z, Is.EqualTo(Math.Cos(Math.PI / 4) * 100).Within(1e-6));
        }

        [Test]
        public void ATurnToTheLeftAndOneAcrossNorthAreMeasuredTheSame()
        {
            // The line before runs a little west of north; the cursor is 87 degrees round to the left of it: 90 snapped.
            double reference = 350.0 * Math.PI / 180.0;
            double cursor = (350.0 - 87.0) * Math.PI / 180.0;
            Aim aim = DrawAids.Resolve(5, 5, 5 + Math.Sin(cursor) * 60, 5 + Math.Cos(cursor) * 60, true, Math.Sin(reference), Math.Cos(reference),
                snap: true, straight: false, 45);
            Assert.That(aim.Degrees, Is.EqualTo(90).Within(Tolerance));
            Assert.That(DrawAids.Bearing(aim.X - 5, aim.Z - 5), Is.EqualTo(260).Within(1e-4));
        }

        [Test]
        public void AltKeepsTheLineStraightOnWhateverTheCursorDoes()
        {
            Aim aim = DrawAids.Resolve(0, 0, 70, 30, true, 1, 0, snap: false, straight: true, 15);
            Assert.That(aim.Degrees, Is.EqualTo(0).Within(Tolerance));
            Assert.That(aim.Z, Is.EqualTo(0).Within(1e-6), "the line before ran east, so this one does");
            Assert.That(aim.X, Is.EqualTo(Math.Sqrt(70 * 70 + 30 * 30)).Within(1e-6));
            Assert.That(aim.Snapped, Is.True);
        }

        [Test]
        public void TheCursorOnTheAnchorGivesNothingToMeasure()
        {
            Aim aim = DrawAids.Resolve(10, 10, 10, 10, true, 0, 1, snap: true, straight: false, 15);
            Assert.That(aim.Length, Is.EqualTo(0));
            Assert.That(aim.Snapped, Is.False);
        }

        [Test]
        public void TheStepsTheSettingsOfferAreFiveFifteenAndFortyFive()
        {
            Assert.That(DrawAids.ClampStep(5), Is.EqualTo(5));
            Assert.That(DrawAids.ClampStep(45), Is.EqualTo(45));
            Assert.That(DrawAids.ClampStep(7), Is.EqualTo(DrawAids.DefaultStep));
            Assert.That(DrawAids.ClampStep(0), Is.EqualTo(DrawAids.DefaultStep));
        }

        [Test]
        public void AReadoutOnlyLastsWhileTheToolRenewsIt()
        {
            DrawAids.ShowReadout = true;
            DrawAids.Show(DrawAids.Resolve(0, 0, 10, 0, false, 0, 0, false, false, 15), 10, frame: 100);
            Assert.That(DrawAids.TryGet(100, out DrawAids.Readout now), Is.True);
            Assert.That(now.Length, Is.EqualTo(10));
            Assert.That(DrawAids.TryGet(101, out _), Is.True);
            Assert.That(DrawAids.TryGet(105, out _), Is.False);
            DrawAids.ShowReadout = false;
            Assert.That(DrawAids.TryGet(100, out _), Is.False, "the setting switches the readout off");
            DrawAids.ShowReadout = true;
            DrawAids.Clear();
            Assert.That(DrawAids.TryGet(100, out _), Is.False);
        }

        [Test]
        public void TheReadoutNamesLengthAndAngleInThePlayersUnits()
        {
            UnitSystem was = DisplayUnits.System;
            try
            {
                DisplayUnits.System = UnitSystem.Metric;
                var withAngle = new DrawAids.Readout { Length = 850, HasAngle = true, Degrees = 45 };
                Assert.That(DrawAids.Lines(withAngle), Is.EqualTo(new[] { DisplayUnits.Length(850), DisplayUnits.Angle(45) }));
                Assert.That(DisplayUnits.Angle(45), Does.Contain("45").And.Contain("°"));
                DisplayUnits.System = UnitSystem.Imperial;
                Assert.That(DrawAids.Lines(withAngle)[0], Is.EqualTo(DisplayUnits.Length(850)));
                Assert.That(DrawAids.Lines(new DrawAids.Readout { Length = 10, Degrees = 90 })[1], Does.Contain("90"));
            }
            finally
            {
                DisplayUnits.System = was;
            }
        }

        [Test]
        public void ACostQuoteSaysCostRefundAndWhetherItCanBePaid()
        {
            var cost = new CostQuote { CostCents = 123_400 };
            Assert.That(CostPreview.Lines(cost, true), Is.EqualTo(new[] { DisplayUnits.Money(1234.0) }));
            CollectionAssert.Contains(CostPreview.Lines(cost, false), DisplayUnits.Money(1234.0));
            Assert.That(CostPreview.Lines(cost, false).Count, Is.EqualTo(2), "the price, then plainly that it cannot be paid");

            var refund = new CostQuote { RefundCents = 50_000 };
            Assert.That(CostPreview.Lines(refund, true).Count, Is.EqualTo(1));
            Assert.That(CostPreview.Lines(refund, true)[0], Does.Contain(DisplayUnits.Money(500.0)));

            var demolition = new CostQuote { RefundCents = -20_000 };
            Assert.That(CostPreview.Lines(demolition, true), Is.EqualTo(new[] { DisplayUnits.Money(200.0) }), "what demolishing costs is shown as a price");

            var refused = new CostQuote { CostCents = 100, Refusal = "Water is in the way." };
            Assert.That(CostPreview.Lines(refused, false), Is.EqualTo(new[] { "Water is in the way." }), "a refusal says only why");
            Assert.That(CostPreview.HasSomethingToShow(default), Is.False);
            Assert.That(CostPreview.HasSomethingToShow(refund), Is.True);
        }

        [Test]
        public void MoneyDecidesWhetherAPriceCanBePaid()
        {
            Assert.That(CostPreview.CanPay(500, 1000, false), Is.True);
            Assert.That(CostPreview.CanPay(1500, 1000, false), Is.False);
            Assert.That(CostPreview.CanPay(1500, 1000, true), Is.True, "unlimited money");
            Assert.That(CostPreview.CanPay(0, -50, false), Is.True, "something free can always be built");
            Assert.That(CostPreview.CanPay(500, 1000, false, budgetAllows: false), Is.False);
        }

        [Test]
        public void AQuoteNobodyRenewsGoesAway()
        {
            CostPreview.Show(new CostQuote { CostCents = 100 }, 10);
            Assert.That(CostPreview.TryGet(11, out CostQuote q), Is.True);
            Assert.That(q.CostCents, Is.EqualTo(100));
            Assert.That(CostPreview.TryGet(20, out _), Is.False);
            CostPreview.Clear();
            Assert.That(CostPreview.TryGet(10, out _), Is.False);
        }
    }
}
