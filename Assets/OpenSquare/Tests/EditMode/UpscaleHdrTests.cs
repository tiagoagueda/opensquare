using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Setup;

namespace OpenSquare.Tests.EditMode
{
    /// <summary>
    /// The upscaler and HDR output choices (issue #1268): what a machine offers, what the pipeline
    /// gets, and when the rows show.
    /// </summary>
    public class UpscaleHdrTests
    {
        static readonly UpscaleMachine Both = new UpscaleMachine { FsrSupported = true, StpSupported = true };
        static readonly UpscaleMachine NoCompute = new UpscaleMachine { FsrSupported = true, StpSupported = false };
        static readonly UpscaleMachine Old = new UpscaleMachine { FsrSupported = false, StpSupported = false };

        [TestCase(0.5f, true)]
        [TestCase(0.9f, true)]
        [TestCase(0.95f, true)]
        [TestCase(0.96f, false)]
        [TestCase(1f, false)]
        [TestCase(1.5f, false)]
        public void OnlyALowerRenderScaleUpscales(float scale, bool upscales)
        {
            Assert.That(UpscaleHdr.Upscales(scale), Is.EqualTo(upscales));
            Assert.That(UpscaleHdr.ShowsUpscaling(scale), Is.EqualTo(upscales));
        }

        [Test]
        public void TheChoicesFollowTheMachine()
        {
            Assert.That(UpscaleHdr.Choices(Both), Is.EqualTo(new[] { Upscaler.Automatic, Upscaler.Bilinear, Upscaler.Fsr, Upscaler.Stp }));
            Assert.That(UpscaleHdr.Choices(NoCompute), Is.EqualTo(new[] { Upscaler.Automatic, Upscaler.Bilinear, Upscaler.Fsr }));
            Assert.That(UpscaleHdr.Choices(Old), Is.EqualTo(new[] { Upscaler.Automatic, Upscaler.Bilinear }));
        }

        [TestCase(Upscaler.Automatic)]
        [TestCase(Upscaler.Bilinear)]
        [TestCase(Upscaler.Fsr)]
        [TestCase(Upscaler.Stp)]
        public void AtFullScaleThePipelineGetsAutomatic(Upscaler chosen)
        {
            Assert.That(UpscaleHdr.Effective(chosen, 1f, Both), Is.EqualTo(Upscaler.Automatic));
            Assert.That(UpscaleHdr.Effective(chosen, 1.25f, Both), Is.EqualTo(Upscaler.Automatic));
        }

        [Test]
        public void BelowFullScaleThePipelineGetsTheChoice()
        {
            foreach (Upscaler u in UpscaleHdr.Choices(Both))
            {
                Assert.That(UpscaleHdr.Effective(u, 0.75f, Both), Is.EqualTo(u));
            }
        }

        [Test]
        public void AChoiceTheMachineCannotRunFallsBackToAutomatic()
        {
            Assert.That(UpscaleHdr.Effective(Upscaler.Stp, 0.75f, NoCompute), Is.EqualTo(Upscaler.Automatic));
            Assert.That(UpscaleHdr.Effective(Upscaler.Fsr, 0.75f, Old), Is.EqualTo(Upscaler.Automatic));
            Assert.That(UpscaleHdr.Effective((Upscaler)42, 0.75f, Both), Is.EqualTo(Upscaler.Automatic));
        }

        [Test]
        public void FsrAndStpNeedPostProcessing()
        {
            Assert.That(UpscaleHdr.NeedsPostProcessing(Upscaler.Fsr), Is.True);
            Assert.That(UpscaleHdr.NeedsPostProcessing(Upscaler.Stp), Is.True);
            Assert.That(UpscaleHdr.NeedsPostProcessing(Upscaler.Automatic), Is.False);
            Assert.That(UpscaleHdr.NeedsPostProcessing(Upscaler.Bilinear), Is.False);
        }

        [Test]
        public void StpTurnsMsaaOffAndTheOthersKeepIt()
        {
            Assert.That(UpscaleHdr.MsaaWith(4, Upscaler.Stp), Is.EqualTo(1));
            Assert.That(UpscaleHdr.MsaaWith(4, Upscaler.Fsr), Is.EqualTo(4));
            Assert.That(UpscaleHdr.MsaaWith(2, Upscaler.Automatic), Is.EqualTo(2));
        }

        [Test]
        public void SharpnessAndTheStpLineShowOnlyForTheirUpscaler()
        {
            Assert.That(UpscaleHdr.ShowsSharpness(Upscaler.Fsr, 0.75f, Both), Is.True);
            Assert.That(UpscaleHdr.ShowsSharpness(Upscaler.Fsr, 1f, Both), Is.False);
            Assert.That(UpscaleHdr.ShowsSharpness(Upscaler.Stp, 0.75f, Both), Is.False);
            Assert.That(UpscaleHdr.ShowsStpNote(Upscaler.Stp, 0.75f, Both), Is.True);
            Assert.That(UpscaleHdr.ShowsStpNote(Upscaler.Stp, 0.75f, NoCompute), Is.False);
        }

        [Test]
        public void DamagedValuesAreBroughtBack()
        {
            Assert.That(UpscaleHdr.CleanSharpness(float.NaN), Is.EqualTo(UpscaleHdr.DefaultSharpness));
            Assert.That(UpscaleHdr.CleanSharpness(3f), Is.EqualTo(1f));
            Assert.That(UpscaleHdr.CleanSharpness(-1f), Is.EqualTo(0f));
            Assert.That(UpscaleHdr.CleanPaperWhite(0f), Is.EqualTo(UpscaleHdr.DefaultPaperWhite));
            Assert.That(UpscaleHdr.CleanPaperWhite(float.PositiveInfinity), Is.EqualTo(UpscaleHdr.DefaultPaperWhite));
            Assert.That(UpscaleHdr.CleanPaperWhite(10f), Is.EqualTo(UpscaleHdr.MinPaperWhite));
            Assert.That(UpscaleHdr.CleanPaperWhite(10000f), Is.EqualTo(UpscaleHdr.MaxPaperWhite));
            Assert.That(UpscaleHdr.CleanPaperWhite(250f), Is.EqualTo(250f));
        }

        static HdrDisplay Display(bool available, bool active, bool switchable) =>
            new HdrDisplay { Available = available, Active = active, RuntimeSwitchable = switchable };

        [Test]
        public void TheHdrRowShowsOnlyOnASwitchableHdrDisplay()
        {
            Assert.That(UpscaleHdr.ShowsHdr(Display(false, false, true)), Is.False);
            Assert.That(UpscaleHdr.ShowsHdr(Display(true, false, true)), Is.True);
            Assert.That(UpscaleHdr.ShowsHdr(Display(true, false, false)), Is.False);
            Assert.That(UpscaleHdr.ShowsHdr(Display(true, true, false)), Is.True);
        }

        [Test]
        public void TheBrightnessShowsWithHdrChosenOrOn()
        {
            Assert.That(UpscaleHdr.ShowsPaperWhite(false, Display(true, false, true)), Is.False);
            Assert.That(UpscaleHdr.ShowsPaperWhite(true, Display(true, false, true)), Is.True);
            Assert.That(UpscaleHdr.ShowsPaperWhite(false, Display(true, true, true)), Is.True);
            Assert.That(UpscaleHdr.ShowsPaperWhite(true, Display(false, false, true)), Is.False);
        }

        [Test]
        public void HdrIsRequestedOnlyWhenItChangesAndMay()
        {
            Assert.That(UpscaleHdr.HdrRequest(true, Display(true, false, true), true), Is.EqualTo(true));
            Assert.That(UpscaleHdr.HdrRequest(false, Display(true, true, true), true), Is.EqualTo(false));
            Assert.That(UpscaleHdr.HdrRequest(true, Display(true, true, true), true), Is.Null);
            Assert.That(UpscaleHdr.HdrRequest(false, Display(true, false, true), true), Is.Null);
            Assert.That(UpscaleHdr.HdrRequest(true, Display(false, false, true), true), Is.Null);
            Assert.That(UpscaleHdr.HdrRequest(true, Display(true, false, false), true), Is.Null);
            Assert.That(UpscaleHdr.HdrRequest(true, Display(true, false, true), false), Is.Null);
        }

        [Test]
        public void ScriptedAndBatchRunsLeaveTheDisplay()
        {
            Assert.That(UpscaleHdr.MayChangeDisplay(new[] { "OpenSquare.exe" }, false), Is.True);
            Assert.That(UpscaleHdr.MayChangeDisplay(new[] { "OpenSquare.exe" }, true), Is.False);
            Assert.That(UpscaleHdr.MayChangeDisplay(new[] { "OpenSquare.exe", "-osscreenshot", "x.png" }, false), Is.False);
            Assert.That(UpscaleHdr.MayChangeDisplay(null, false), Is.True);
        }

        [Test]
        public void EveryUpscalerHasAChoiceOnAFullMachine()
        {
            Assert.That(UpscaleHdr.Choices(Both).Distinct().Count(), Is.EqualTo(System.Enum.GetValues(typeof(Upscaler)).Length));
        }
    }
}
