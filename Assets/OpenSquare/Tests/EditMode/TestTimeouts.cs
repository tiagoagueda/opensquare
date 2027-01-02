namespace OpenSquare.Tests
{
    /// <summary>
    /// Time limits for tests that run long on a slow machine (issue #873).
    /// Unity's test framework stops any test after 180 s unless the test
    /// method itself carries <c>[Timeout]</c>: on a class or the assembly the
    /// attribute is ignored. The CI's slower Unity runner (frigg, a 2-core
    /// laptop) takes about three times as long as pegasus, so a test that takes
    /// more than a minute on pegasus needs <c>[Timeout(TestTimeouts.Slow)]</c>.
    /// </summary>
    public static class TestTimeouts
    {
        /// <summary>15 minutes: room for the slowest runner, still a stop for a test that hangs.</summary>
        public const int Slow = 15 * 60 * 1000;
    }
    /// <summary>
    /// Which CI runs play a test (issue #1303; docs/CI.md, "Test tiers"):
    /// <c>[Category(TestCategories.Slow)]</c> on the method or the class.
    /// </summary>
    public static class TestCategories
    {
        /// <summary>
        /// Takes more than about 3 s on pegasus. Left out on a push to a branch with no open
        /// pull request, or one marked WIP; every other run plays it. Tools/ci/slow_tests.py says when a mark is wrong.
        /// </summary>
        public const string Slow = "Slow";

        /// <summary>Reads the language files. Pushes of translations alone skip Unity, so main is where these find a fault.</summary>
        public const string Text = "Text";
    }
}
