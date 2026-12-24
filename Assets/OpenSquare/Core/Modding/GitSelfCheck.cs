using System;
using System.IO;
using System.Text;
using LibGit2Sharp;

namespace OpenSquare.Core.Modding
{
    /// <summary>
    /// Shows that the git client shipped with the game (#586) loads and works in
    /// a built player: LibGit2Sharp is a net472 build with a native libgit2 next
    /// to it, and only a player can say whether both load. It makes a small
    /// repository in the temporary folder, clones it through
    /// <see cref="LibGit2Runner"/> over a <c>file://</c> address and reads the
    /// commit back, so it needs no network and no git on the computer. The
    /// HUD script step <c>git-check</c> (Tools/hudrun/screens/git.hud) runs it,
    /// and CI's screenshot run plays that script.
    /// </summary>
    public static class GitSelfCheck
    {
        /// <summary>The line the player log and the run's report carry; CI looks for it.</summary>
        public const string LogPrefix = "OpenSquare: git self-check ";

        /// <summary>Runs the check; <paramref name="line"/> is the log line, starting with <see cref="LogPrefix"/> and then "ok" or "FAILED".</summary>
        public static bool Run(out string line) => Run(Path.GetTempPath(), out line);

        /// <summary>The same check, making its folder in <paramref name="temp"/> and not in the computer's temporary folder: the tests give each run its own (#1477).</summary>
        internal static bool Run(string temp, out string line)
        {
            string root = Path.Combine(temp, "os-git-selfcheck-" + Guid.NewGuid().ToString("N"));
            try
            {
                var git = new LibGit2Runner();
                if (!git.IsAvailable(out string detail))
                {
                    line = LogPrefix + "FAILED: " + detail;
                    return false;
                }

                string origin = Path.Combine(root, "origin.git");
                Repository.Init(origin, true);
                string sha = MakeCommit(origin);
                string clone = Path.Combine(root, "clone");
                GitResult cloned = git.Clone(new Uri(origin).AbsoluteUri, null, clone, GitAuth.None);
                if (!cloned.Ok)
                {
                    line = LogPrefix + "FAILED: " + detail + ", the clone failed: " + cloned.Error;
                    return false;
                }

                GitResult head = git.Head(clone);
                if (!head.Ok || head.Output != sha || !File.Exists(Path.Combine(clone, "check.txt")))
                {
                    line = LogPrefix + "FAILED: " + detail + ", the clone is not at the commit made (" + (head.Ok ? head.Output : head.Error) + ")";
                    return false;
                }

                line = LogPrefix + "ok: " + detail + ", cloned a local repository at commit " + sha.Substring(0, 7);
                return true;
            }
            catch (Exception e)
            {
                // A native library that does not load can surface as several exception types; the check never throws.
                line = LogPrefix + "FAILED: " + e.GetType().Name + ": " + e.Message;
                return false;
            }
            finally
            {
                TryDelete(root);
            }
        }

        static string MakeCommit(string bare)
        {
            var me = new Signature("OpenSquare", "opensquare@localhost", new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero));
            using (var repo = new Repository(bare))
            {
                Blob blob = repo.ObjectDatabase.CreateBlob(new MemoryStream(Encoding.UTF8.GetBytes("git works")));
                var tree = new TreeDefinition();
                tree.Add("check.txt", blob, Mode.NonExecutableFile);
                Commit commit = repo.ObjectDatabase.CreateCommit(me, me, "check", repo.ObjectDatabase.CreateTree(tree), Array.Empty<Commit>(), false);
                repo.Refs.Add("refs/heads/main", commit.Id, true);
                repo.Refs.UpdateTarget(repo.Refs["HEAD"], repo.Refs["refs/heads/main"]);
                return commit.Sha;
            }
        }

        static void TryDelete(string folder)
        {
            try
            {
                if (!Directory.Exists(folder)) return;
                foreach (string f in Directory.GetFiles(folder, "*", SearchOption.AllDirectories)) File.SetAttributes(f, FileAttributes.Normal);
                Directory.Delete(folder, true);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                // Left in the temporary folder.
            }
        }
    }
}
