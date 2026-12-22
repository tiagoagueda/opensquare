using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Net;

namespace OpenSquare.Tests
{
    /// <summary>The kept hash lines (#1024): bounded, oldest dropped, written into the desync report. Plain C#.</summary>
    public class HashTraceTests
    {
        [SetUp]
        public void SetUp()
        {
            HashTrace.Clear();
            HashTrace.Verbose = false;
        }

        [TearDown]
        public void TearDown() => HashTrace.Clear();

        [Test]
        public void KeepsOnlyTheLastLines()
        {
            for (int i = 0; i < HashTrace.Capacity + 50; i++)
            {
                HashTrace.Local(i, (ulong)i * 3, 0xABCUL);
            }

            string[] lines = HashTrace.Snapshot();
            Assert.AreEqual(HashTrace.Capacity, lines.Length);
            StringAssert.StartsWith("turn 50 ", lines[0]);
            StringAssert.StartsWith("turn " + (HashTrace.Capacity + 49) + " ", lines[lines.Length - 1]);
        }

        [Test]
        public void IsSilentUnlessVerbose()
        {
            int logged = 0;
            void Count(string _) => logged++;
            HashTrace.Logged += Count;
            try
            {
                HashTrace.Reported(2, 7, 0x1234UL);
                Assert.AreEqual(0, logged);
                HashTrace.Verbose = true;
                HashTrace.Reported(2, 8, 0x1234UL);
                Assert.AreEqual(1, logged);
            }
            finally
            {
                HashTrace.Logged -= Count;
            }

            Assert.AreEqual(2, HashTrace.Count);
        }

        [Test]
        public void LinesUseFixedWidthHexOnAnyCulture()
        {
            HashTrace.Reported(3, 12, 0xFUL);
            Assert.AreEqual("player 3 reports turn 12 hash 000000000000000f", HashTrace.Snapshot().Single());
        }
    }
}
