using System;
using System.IO;
using LibGit2Sharp;

namespace OpenSquare.Core.Modding
{
    /// <summary>
    /// Local work on the player's own repository (M13 w2 B3, <see cref="PlayerContent"/>): making it and committing
    /// what the lane editor saves. No network. Like the rest of this client it reads no git configuration but the
    /// repository's own, so commits are signed by the repository's <c>user.name</c> and <c>user.email</c> when the
    /// player set them there, else by "OpenSquare".
    /// </summary>
    public sealed partial class LibGit2Runner : IGitLocal
    {
        /// <summary>The branch a new repository starts on.</summary>
        public const string MainBranch = "main";

        public GitResult Init(string folder) => Run(GitAuth.None, op =>
        {
            if (Repository.IsValid(folder)) return GitResult.Success();
            Directory.CreateDirectory(folder);
            Repository.Init(folder);

            // libgit2 starts on master; the branch is unborn until the first commit, so HEAD is simply pointed at main.
            File.WriteAllText(Path.Combine(folder, ".git", "HEAD"), "ref: refs/heads/" + MainBranch + "\n");
            using (var repo = new Repository(folder))
            {
                Harden(repo);
            }

            return GitResult.Success();
        });

        public GitResult CommitAll(string folder, string message) => Run(GitAuth.None, op =>
        {
            using (var repo = new Repository(folder))
            {
                LibGit2Sharp.Commands.Stage(repo, "*");
                if (!repo.RetrieveStatus(new StatusOptions()).IsDirty) return GitResult.Success();
                Signature me = repo.Config.BuildSignature(DateTimeOffset.Now) ?? new Signature("OpenSquare", "opensquare@localhost", DateTimeOffset.Now);
                Commit commit = repo.Commit(message, me, me, new CommitOptions());
                return GitResult.Success(commit.Sha);
            }
        });
    }
}
