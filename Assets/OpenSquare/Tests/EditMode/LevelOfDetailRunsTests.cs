using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Rendering;

namespace OpenSquare.Tests
{
    /// <summary>What of a road's mesh is drawn near and far off (#1178), its runs walked once (#1765).</summary>
    public class LevelOfDetailRunsTests
    {
        static List<(int, int)> Drawn(IReadOnlyList<(int, int, int, bool)> runs, int subMesh, int count, bool far)
        {
            var into = new List<(int Start, int End)> { (7, 9) };
            LevelOfDetailRuns.Drawn(runs, subMesh, count, far, into);
            return into;
        }

        [Test]
        public void WithoutRunsAllOfItIsDrawnAtBothLevels()
        {
            var none = new List<(int, int, int, bool)>();
            Assert.That(Drawn(none, 0, 30, false), Is.EqualTo(new[] { (0, 30) }));
            Assert.That(Drawn(none, 0, 30, true), Is.EqualTo(new[] { (0, 30) }));
            Assert.That(Drawn(none, 0, 0, false), Is.Empty);
        }

        [Test]
        public void ARunIsLeftOutAtTheOtherLevelOnlyAndInItsOwnSubmeshOnly()
        {
            var runs = new List<(int, int, int, bool)> { (0, 6, 12, false), (1, 0, 9, false), (0, 12, 15, true), (0, 21, 30, false) };
            Assert.That(Drawn(runs, 0, 30, false), Is.EqualTo(new[] { (0, 12), (15, 30) }));
            Assert.That(Drawn(runs, 0, 30, true), Is.EqualTo(new[] { (0, 6), (12, 21) }));
            Assert.That(Drawn(runs, 1, 9, true), Is.Empty);
            Assert.That(Drawn(runs, 2, 9, true), Is.EqualTo(new[] { (0, 9) }));
        }

        [Test]
        public void ItIsWhatAskingForEveryIndexGives()
        {
            var random = new System.Random(3);
            var runs = new List<(int SubMesh, int Start, int End, bool Far)>();
            int[] at = new int[3];
            for (int i = 0; i < 400; i++)
            {
                int s = random.Next(3), start = at[s] + 3 * random.Next(4), end = start + 3 * random.Next(1, 5);
                runs.Add((s, start, end, random.Next(2) == 0));
                at[s] = end;
            }

            for (int s = 0; s < 3; s++)
            foreach (bool far in new[] { false, true })
            {
                var asked = new List<int>();
                for (int i = 0; i < at[s] + 6; i++)
                {
                    bool drawn = true;
                    foreach ((int subMesh, int start, int end, bool runFar) in runs)
                    {
                        if (subMesh == s && i >= start && i < end) drawn = runFar == far;
                    }

                    if (drawn) asked.Add(i);
                }

                var walked = new List<int>();
                foreach ((int start, int end) in Drawn(runs, s, at[s] + 6, far))
                {
                    for (int i = start; i < end; i++) walked.Add(i);
                }

                Assert.That(walked, Is.EqualTo(asked));
            }
        }
    }
}
