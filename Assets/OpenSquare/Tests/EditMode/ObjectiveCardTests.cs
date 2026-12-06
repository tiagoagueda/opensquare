using System.Linq;
using NUnit.Framework;
using OpenSquare.UI;

namespace OpenSquare.Tests
{
    /// <summary>The scenario objectives card's model (issue #477): order, progress and days left. Unity-free.</summary>
    public class ObjectiveCardTests
    {
        const long Day = 86_400_000L;

        static ObjectiveLine Line(string id, ObjectiveState state = ObjectiveState.Open, bool optional = false, long by = long.MaxValue) =>
            new ObjectiveLine { Id = id, Text = id, State = state, Optional = optional, DeadlineMs = by };

        [Test]
        public void OpenRequiredComesFirstThenOptionalThenMetThenMissed()
        {
            var order = ObjectiveCard.Order(new[]
            {
                Line("missed", ObjectiveState.Failed), Line("met", ObjectiveState.Met), Line("extra", optional: true), Line("must"),
            }).Select(l => l.Id).ToArray();
            CollectionAssert.AreEqual(new[] { "must", "extra", "met", "missed" }, order);
        }

        [Test]
        public void OpenObjectivesGoByDeadlineAndTiesKeepTheScenarioOrder()
        {
            var order = ObjectiveCard.Order(new[] { Line("a"), Line("b", by: 5 * Day), Line("c", by: 2 * Day), Line("d") })
                .Select(l => l.Id).ToArray();
            CollectionAssert.AreEqual(new[] { "c", "b", "a", "d" }, order);
        }

        [Test]
        public void ProgressCountsOnlyTheRequiredObjectives()
        {
            var (met, required) = ObjectiveCard.Progress(new[]
            {
                Line("a", ObjectiveState.Met), Line("b"), Line("c", ObjectiveState.Met, optional: true), Line("d", optional: true),
            });
            Assert.AreEqual(1, met);
            Assert.AreEqual(2, required);
        }

        [Test]
        public void TheRecordSaysMetFailedOrOpen()
        {
            Assert.AreEqual(ObjectiveState.Open, ObjectiveCard.StateOf(null));
            Assert.AreEqual(ObjectiveState.Met, ObjectiveCard.StateOf(false));
            Assert.AreEqual(ObjectiveState.Failed, ObjectiveCard.StateOf(true));
        }

        [Test]
        public void DaysLeftOnlyForAnOpenObjectiveWithADeadline()
        {
            Assert.AreEqual(3, ObjectiveCard.DaysLeft(Line("a", by: 13 * Day + 5), 10 * Day, Day));
            Assert.AreEqual(0, ObjectiveCard.DaysLeft(Line("a", by: 9 * Day), 10 * Day, Day));
            Assert.IsNull(ObjectiveCard.DaysLeft(Line("a"), 10 * Day, Day));
            Assert.IsNull(ObjectiveCard.DaysLeft(Line("a", ObjectiveState.Met, by: 20 * Day), 10 * Day, Day));
        }
    }
}
