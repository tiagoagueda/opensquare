using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Roads;

namespace OpenSquare.Tests
{
    /// <summary>Where a city import's time goes (issue #1100): steps add up only while timing is on.</summary>
    public class ImportPhasesTests
    {
        [TearDown]
        public void Off()
        {
            ImportPhases.On = false;
            ImportPhases.Reset();
        }

        [Test]
        public void OffNothingIsTimed()
        {
            ImportPhases.Reset();
            ImportPhases.On = false;
            long started = ImportPhases.Start();
            Assert.That(started, Is.Zero);
            ImportPhases.Stop("plan", started);
            ImportPhases.Add("grading", 1.0);
            Assert.That(ImportPhases.Snapshot(), Is.Empty);
        }

        [Test]
        public void StepsAddUpAndWhatCameSinceIsMostFirst()
        {
            ImportPhases.Reset();
            ImportPhases.On = true;
            ImportPhases.Add("plan", 0.5);
            ImportPhases.Add("grading", 0.25);
            List<ImportPhases.Total> before = ImportPhases.Snapshot();
            ImportPhases.Add("plan", 0.1);
            ImportPhases.Add("grading", 2.0);
            ImportPhases.Add("grading", 1.0);
            ImportPhases.Add("junctions", 0.2);

            List<ImportPhases.Total> since = ImportPhases.Since(before);
            Assert.That(since.Count, Is.EqualTo(3));
            Assert.That(since[0].Phase, Is.EqualTo("grading"));
            Assert.That(since[0].Seconds, Is.EqualTo(3.0).Within(1e-9));
            Assert.That(since[0].Count, Is.EqualTo(2));
            Assert.That(since[1].Phase, Is.EqualTo("junctions"));
            Assert.That(since[2].Phase, Is.EqualTo("plan"));
            Assert.That(since[2].Seconds, Is.EqualTo(0.1).Within(1e-9));

            List<ImportPhases.Total> all = ImportPhases.Since(null);
            Assert.That(all[0].Seconds, Is.EqualTo(3.25).Within(1e-9));
            Assert.That(all[0].Count, Is.EqualTo(3));
        }

        [Test]
        public void ARailwayPiecesStepsAreAlsoAddedUpApart()
        {
            ImportPhases.Reset();
            ImportPhases.On = true;
            ImportPhases.Add("plan", 0.5);
            ImportPhases.Kind = "rail";
            ImportPhases.Add("plan", 2.0);
            ImportPhases.Kind = null;

            List<ImportPhases.Total> all = ImportPhases.Since(null);
            Assert.That(all.Count, Is.EqualTo(2));
            Assert.That(all[0].Phase, Is.EqualTo("plan"));
            Assert.That(all[0].Seconds, Is.EqualTo(2.5).Within(1e-9), "streets and railways together");
            Assert.That(all[1].Phase, Is.EqualTo("rail: plan"));
            Assert.That(all[1].Seconds, Is.EqualTo(2.0).Within(1e-9));
            Assert.That(all[1].Count, Is.EqualTo(1));

            ImportPhases.Kind = "rail";
            ImportPhases.Reset();
            Assert.That(ImportPhases.Kind, Is.Null, "a reset forgets the kind too");
        }

        [Test]
        public void ATimedStepCountsOnce()
        {
            ImportPhases.Reset();
            ImportPhases.On = true;
            long started = ImportPhases.Start();
            Assert.That(started, Is.Not.Zero);
            ImportPhases.Stop("plan", started);
            List<ImportPhases.Total> all = ImportPhases.Snapshot();
            Assert.That(all.Count, Is.EqualTo(1));
            Assert.That(all[0].Count, Is.EqualTo(1));
            Assert.That(all[0].Seconds, Is.GreaterThanOrEqualTo(0.0));
        }
    }
}
