using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using LibGit2Sharp;
using LibGit2Sharp.Handlers;
using OpenSquare.Core.Localization;

namespace OpenSquare.Core.Modding
{
    /// <summary>
    /// The git client shipped with the game (#586): libgit2 through
    /// LibGit2Sharp (Assets/Plugins/LibGit2Sharp, licences in
    /// Assets/ThirdParty/LibGit2Sharp), so packages install from https
    /// repositories with no git on the computer. It does what
    /// <see cref="ProcessGitRunner"/>'s safety switches do, by construction:
    /// <list type="bullet">
    /// <item>no submodules, no hooks, no filters (Git LFS files stay pointers
    /// for <see cref="GitLfs"/>), no symbolic links (<c>core.symlinks</c> off
    /// in every clone it writes to);</item>
    /// <item>the player's and the system's git configuration are not read
    /// (no <c>insteadOf</c> rewrites, helpers or proxies from there): libgit2
    /// looks for them in an empty folder in the game's own data folder (#1052);</item>
    /// <item>a commit's files are counted and sized before any is written
    /// (<see cref="MaxBytes"/>, <see cref="MaxFiles"/>, #1057), and a fetch
    /// stops once it has received <see cref="MaxBytes"/>;</item>
    /// <item>a token from <see cref="GitAuth"/> is given only to its own
    /// origin, never to another host a server redirects to;</item>
    /// <item>one branch or tag is fetched, and an update only ever
    /// fast-forwards, refusing to overwrite changed files.</item>
    /// </list>
    /// It has no ssh and cannot ask the player's credential manager;
    /// <see cref="DefaultGitRunner"/> hands those to the system's git.
    /// Not in OpenSquare.Pure (LibGit2Sharp has no .NET Standard build): the
    /// Pure tests compile it on its own, with the LibGit2Sharp package.
    /// </summary>
    public sealed partial class LibGit2Runner : IGitRunner, IGitProgress
    {
        const string Origin = "origin";

        public TimeSpan Timeout = TimeSpan.FromMinutes(10);

        /// <summary>
        /// Most bytes a commit's files may hold, and most bytes one fetch may
        /// receive (#1057). Checked before anything is written to the working
        /// tree, so a small download that unpacks into a huge tree is refused
        /// instead of filling the disk.
        /// </summary>
        public long MaxBytes = GitPackageCheck.MaxBytes;

        /// <summary>Most files a commit may hold (#1057), counted before checkout.</summary>
        public int MaxFiles = GitPackageCheck.MaxFiles;

        /// <summary>Hears a clone's or update's progress: "Receiving objects" while downloading, "Updating files" while writing them.</summary>
        public Action<string, int> Progress { get; set; }

        static readonly object s_Lock = new object();
        static bool s_Started;
        static string s_Problem;
        static string s_DataFolder;
        static string s_NoConfigFolder;

        public LibGit2Runner()
        {
            // The game's own data folder, read here because Unity answers only on the main thread,
            // where the game makes its git clients; jobs then run on other threads.
            if (s_DataFolder != null) return;
            try
            {
                s_DataFolder = UnityEngine.Application.persistentDataPath ?? string.Empty;
            }
            catch (Exception e) when (!(e is OutOfMemoryException))
            {
                // Not on the main thread: Start falls back on a private folder of its own.
            }
        }

        /// <summary>
        /// The empty folder libgit2 looks in for every git configuration but a
        /// clone's own (#1052), once it has started; null before. It lies in
        /// the game's data folder, which only the player can write to, never
        /// at a fixed name in the shared temporary folder.
        /// </summary>
        public static string NoConfigFolder
        {
            get
            {
                lock (s_Lock)
                {
                    return s_NoConfigFolder;
                }
            }
        }

        /// <summary>
        /// Makes <paramref name="folder"/> an empty folder: created when
        /// missing, anything inside deleted. Null when it is empty now, else why not.
        /// </summary>
        public static string MakeEmptyFolder(string folder)
        {
            try
            {
                if (File.Exists(folder)) File.Delete(folder);
                var dir = new DirectoryInfo(folder);
                if (dir.Exists && (dir.Attributes & FileAttributes.ReparsePoint) != 0)
                {
                    // A link to somewhere else: the link goes, never what it points at.
                    dir.Delete();
                    dir = new DirectoryInfo(folder);
                }

                dir.Create();
                foreach (FileSystemInfo entry in dir.GetFileSystemInfos())
                {
                    if (entry is DirectoryInfo sub && (sub.Attributes & FileAttributes.ReparsePoint) == 0) sub.Delete(true);
                    else entry.Delete();
                }

                return Directory.EnumerateFileSystemEntries(folder).Any() ? "the folder " + folder + " could not be emptied" : null;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException || e is NotSupportedException)
            {
                return e.Message;
            }
        }

        /// <summary>The folder for <see cref="NoConfigFolder"/>: in the game's data folder, else a new one of our own in the temporary folder.</summary>
        static string ChooseNoConfigFolder(out string problem)
        {
            if (!string.IsNullOrEmpty(s_DataFolder))
            {
                string folder = Path.Combine(s_DataFolder, "Git", "no-config");
                problem = MakeEmptyFolder(folder);
                return folder;
            }

            // A random name, made now and checked to be new: nobody else can have put anything in it.
            for (int i = 0; i < 5; i++)
            {
                string folder = Path.Combine(Path.GetTempPath(), "OpenSquare-git-" + Guid.NewGuid().ToString("N"));
                if (Directory.Exists(folder) || File.Exists(folder)) continue;
                Directory.CreateDirectory(folder);
                problem = Directory.EnumerateFileSystemEntries(folder).Any() ? "the folder " + folder + " is not empty" : null;
                return folder;
            }

            problem = "no empty folder for git's settings could be made";
            return null;
        }

        /// <summary>Loads libgit2 once and points it away from every git configuration but the clone's own.</summary>
        static bool Start(out string problem)
        {
            lock (s_Lock)
            {
                if (!s_Started)
                {
                    s_Started = true;
                    try
                    {
                        // An empty folder of the game's own (#1052): neither the player's, the system's nor anyone else's settings are read.
                        string none = ChooseNoConfigFolder(out string folderProblem);
                        if (folderProblem != null)
                        {
                            s_Problem = "git's settings folder: " + folderProblem;
                            problem = s_Problem;
                            return false;
                        }

                        foreach (ConfigurationLevel level in new[] { ConfigurationLevel.ProgramData, ConfigurationLevel.System, ConfigurationLevel.Xdg, ConfigurationLevel.Global })
                        {
                            GlobalSettings.SetConfigSearchPaths(level, none);
                        }

                        s_NoConfigFolder = none;

                        // https through the game's own reading of the connection, which a given-up operation can stop (#1093).
                        RegisterHttp();

                        // The content folder is the player's own; libgit2 runs nothing from a clone's settings.
                        GlobalSettings.SetOwnerValidation(false);
                        if ((GlobalSettings.Version.Features & BuiltInFeatures.Https) == 0)
                        {
                            s_Problem = "libgit2 was built without https";
                        }
                    }
                    catch (Exception e) when (IsLoadFailure(e))
                    {
                        s_Problem = e.GetBaseException().Message;
                    }
                }

                problem = s_Problem;
                return problem == null;
            }
        }

        static bool IsLoadFailure(Exception e) =>
            e is DllNotFoundException || e is TypeInitializationException || e is EntryPointNotFoundException || e is BadImageFormatException
            || e is TypeLoadException || e is LibGit2SharpException || e is InvalidOperationException || e is IOException;

        public bool IsAvailable(out string detail)
        {
            if (!Start(out string problem))
            {
                // TRANSLATORS: A text in the lib git2 runner. {0} is the problem
                detail = Translations.T("the git client shipped with the game could not start: {0}", problem);
                return false;
            }

            detail = "LibGit2Sharp " + GlobalSettings.Version;
            return true;
        }

        public GitResult Clone(string url, string reference, string destination, GitAuth auth)
        {
            bool existed = Directory.Exists(destination);
            if (existed && Directory.EnumerateFileSystemEntries(destination).Any())
            {
                return GitResult.Failure($"destination path '{destination}' already exists and is not an empty directory");
            }

            GitResult result = Run(auth, op =>
            {
                Repository.Init(destination);
                using (var repo = new Repository(destination))
                {
                    Harden(repo);
                    repo.Network.Remotes.Add(Origin, url);
                    RemoteTarget target = Resolve(repo, reference, op);
                    Commit commit = Fetch(repo, target, op);
                    CheckSize(repo, commit);
                    op.BeginWriting();
                    if (target.IsBranch)
                    {
                        Branch local = repo.Branches.Add(target.Name, commit);
                        LibGit2Sharp.Commands.Checkout(repo, local, op.ForCheckout(force: true));
                    }
                    else
                    {
                        LibGit2Sharp.Commands.Checkout(repo, commit, op.ForCheckout(force: true));
                    }

                    return GitResult.Success();
                }
            });

            // As git does: a clone that failed leaves nothing behind.
            if (!result.Ok && !existed) TryDelete(destination);
            return result;
        }

        public GitResult Pull(string folder, string reference, GitAuth auth) => Run(auth, op =>
        {
            using (var repo = new Repository(folder))
            {
                Harden(repo);
                if (repo.Network.Remotes[Origin] == null) throw new Stop("the clone has no remote named origin");
                RemoteTarget target = Resolve(repo, reference, op);
                Commit theirs = Fetch(repo, target, op);
                Commit ours = repo.Head.Tip;
                if (ours == null) throw new Stop("the clone has no commit checked out");
                if (ours.Id == theirs.Id) return GitResult.Success();
                CheckSize(repo, theirs);

                // merge --ff-only: the branch (or the detached HEAD of a tag) moves on, or nothing happens.
                var options = new MergeOptions
                {
                    FastForwardStrategy = FastForwardStrategy.FastForwardOnly,
                    FileConflictStrategy = CheckoutFileConflictStrategy.Normal,
                    OnCheckoutProgress = op.OnCheckout,
                    OnCheckoutNotify = op.OnCheckoutNotify,
                    CheckoutNotifyFlags = CheckoutNotifyFlags.Updated,
                };
                op.BeginWriting();
                repo.Merge(theirs, Merger(), options);
                return GitResult.Success();
            }
        });

        public GitResult Head(string folder) => Run(GitAuth.None, op =>
        {
            using (var repo = new Repository(folder))
            {
                Commit tip = repo.Head.Tip;
                return tip == null ? GitResult.Failure("fatal: ambiguous argument 'HEAD': unknown revision") : GitResult.Success(tip.Sha);
            }
        });

        public GitResult ResetHard(string folder, string commit) => Run(GitAuth.None, op =>
        {
            using (var repo = new Repository(folder))
            {
                Commit target = GitAddress.IsValidCommit(commit) ? repo.Lookup<Commit>(commit) : null;
                if (target == null) return GitResult.Failure($"fatal: Could not parse object '{commit}'.");
                CheckSize(repo, target);
                Harden(repo);
                op.BeginWriting();
                repo.Reset(ResetMode.Hard, target, op.ForCheckout(force: true));
                return GitResult.Success();
            }
        });

        /// <summary>The clone's own settings that keep checkouts safe: no symbolic links, no names Windows or macOS would read as something else.</summary>
        static void Harden(Repository repo)
        {
            repo.Config.Set("core.symlinks", false);
            repo.Config.Set("core.protectNTFS", true);
            repo.Config.Set("core.protectHFS", true);
        }

        /// <summary>
        /// Refuses a commit whose files are more than <see cref="MaxFiles"/>
        /// entries (files and folders) or <see cref="MaxBytes"/> (#1057),
        /// before any of them is written. Reads the trees and each file's
        /// size from its object header, and stops at the first limit passed,
        /// so a tree that names one file a million times costs no more than
        /// <see cref="MaxFiles"/> steps.
        /// </summary>
        void CheckSize(Repository repo, Commit commit)
        {
            long bytes = 0;
            int entries = 0;
            var pending = new Stack<Tree>();
            pending.Push(commit.Tree);
            while (pending.Count > 0)
            {
                foreach (TreeEntry entry in pending.Pop())
                {
                    if (++entries > MaxFiles)
                    {
                        // TRANSLATORS: A text in the lib git2 runner. {0} is the max files
                        throw new Stop(Translations.T("The repository has more than {0} files.", MaxFiles));
                    }

                    if (entry.TargetType == TreeEntryTargetType.Tree)
                    {
                        pending.Push((Tree)entry.Target);
                    }
                    else if (entry.TargetType == TreeEntryTargetType.Blob)
                    {
                        bytes += repo.ObjectDatabase.RetrieveObjectMetadata(entry.Target.Id).Size;
                        if (bytes > MaxBytes)
                        {
                            // TRANSLATORS: A text in the lib git2 runner. {0} is the max bytes
                            throw new Stop(Translations.T("The repository is larger than {0} MB.", MaxBytes / (1024 * 1024)));
                        }
                    }
                }
            }
        }

        /// <summary>Fast-forwards make no commit; libgit2 still asks who merges.</summary>
        static Signature Merger() => new Signature("OpenSquare", "opensquare@localhost", DateTimeOffset.UtcNow);

        /// <summary>A branch or tag on the server: its name there and where the fetch puts it.</summary>
        readonly struct RemoteTarget
        {
            public readonly string Name;
            public readonly bool IsBranch;

            public RemoteTarget(string name, bool isBranch)
            {
                Name = name;
                IsBranch = isBranch;
            }

            public string RemoteRef => (IsBranch ? "refs/heads/" : "refs/tags/") + Name;

            public string LocalRef => IsBranch ? "refs/remotes/" + Origin + "/" + Name : "refs/tags/" + Name;
        }

        /// <summary>The branch or tag <paramref name="reference"/> names on the server; empty: the server's default branch.</summary>
        static RemoteTarget Resolve(Repository repo, string reference, Operation op)
        {
            Remote remote = repo.Network.Remotes[Origin];
            CredentialsHandler credentials = op.Credentials;
            List<Reference> refs = (credentials == null ? repo.Network.ListReferences(remote) : repo.Network.ListReferences(remote, credentials)).ToList();
            if (string.IsNullOrEmpty(reference))
            {
                Reference head = refs.FirstOrDefault(r => r.CanonicalName == "HEAD");
                string name = head is SymbolicReference ? head.TargetIdentifier : null;
                if (name == null && head != null)
                {
                    // The server did not say which branch HEAD is: the branch at the same commit, main or master first.
                    name = refs.Where(r => r.CanonicalName.StartsWith("refs/heads/", StringComparison.Ordinal) && r.TargetIdentifier == head.TargetIdentifier)
                        .Select(r => r.CanonicalName)
                        .OrderBy(n => n == "refs/heads/main" ? 0 : n == "refs/heads/master" ? 1 : 2)
                        .ThenBy(n => n, StringComparer.Ordinal)
                        .FirstOrDefault();
                }

                if (name == null || !name.StartsWith("refs/heads/", StringComparison.Ordinal))
                {
                    throw new Stop("the repository has no default branch (it may be empty)");
                }

                return new RemoteTarget(name.Substring("refs/heads/".Length), true);
            }

            if (refs.Any(r => r.CanonicalName == "refs/heads/" + reference)) return new RemoteTarget(reference, true);
            if (refs.Any(r => r.CanonicalName == "refs/tags/" + reference)) return new RemoteTarget(reference, false);
            throw new Stop($"Remote branch {reference} not found in upstream origin");
        }

        /// <summary>Fetches one branch or tag, no other tags; the commit it is at.</summary>
        static Commit Fetch(Repository repo, RemoteTarget target, Operation op)
        {
            LibGit2Sharp.Commands.Fetch(repo, Origin, new[] { "+" + target.RemoteRef + ":" + target.LocalRef }, op.ForFetch(), null);
            Reference fetched = repo.Refs[target.LocalRef];
            GitObject obj = fetched?.ResolveToDirectReference()?.Target;
            while (obj is TagAnnotation tag) obj = tag.Target;
            return obj as Commit ?? throw new Stop($"{target.RemoteRef} is not a commit");
        }

        /// <summary>How long past <see cref="Timeout"/> an operation is still awaited, so libgit2's own stop (a callback saying no) comes first when it can.</summary>
        public TimeSpan Grace = TimeSpan.FromSeconds(15);

        /// <summary>Tests: the job of the last operation this client gave up (its caller stopped waiting); null when it gave up none. Done once the job is through.</summary>
        internal Task GivenUp { get; private set; }

        /// <summary>
        /// Runs one operation; libgit2's errors come back as git's would, with
        /// no secret in them. The time limit holds whatever the server does
        /// (#1066): libgit2 looks at it only when data arrives, and it sets no
        /// socket time-out, so a server that accepts the connection and then
        /// sends nothing would block it for ever. The operation runs on a
        /// thread of its own; past <see cref="Timeout"/> and <see cref="Grace"/>
        /// it is given up and the caller gets "took too long". A given-up
        /// operation writes no file of the working tree from then on
        /// (<see cref="Operation.BeginWriting"/>), and ends when the server
        /// closes the connection.
        /// </summary>
        GitResult Run(GitAuth auth, Func<Operation, GitResult> body)
        {
            auth ??= GitAuth.None;
            if (!Start(out string problem))
            {
                // TRANSLATORS: A text in the lib git2 runner. {0} is the problem
                return GitResult.Failure(Translations.T("the git client shipped with the game could not start: {0}", problem));
            }

            var op = new Operation(auth, Timeout, Progress, MaxBytes, MaxListingBytes);
            Task<GitResult> work = Task.Factory.StartNew(() => Guarded(auth, op, body), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
            TimeSpan limit = Timeout + Grace;
            int wait = limit < TimeSpan.Zero ? 0 : (int)Math.Min(int.MaxValue, limit.TotalMilliseconds);
            if (!((IAsyncResult)work).AsyncWaitHandle.WaitOne(wait))
            {
                if (op.Abandon())
                {
                    work.ContinueWith(t => { _ = t.Exception; }, TaskContinuationOptions.OnlyOnFaulted);
                    GivenUp = work;
                    return GitResult.Failure(Translations.T("git took too long and was stopped."));
                }

                // It is writing files: past the limit, the checkout stops at the next file (OnCheckoutNotify), so this is short.
            }

            return work.GetAwaiter().GetResult();
        }

        GitResult Guarded(GitAuth auth, Operation op, Func<Operation, GitResult> body)
        {
            t_Current = op;
            try
            {
                return body(op);
            }
            catch (Stop e)
            {
                return GitResult.Failure(GitRedact.Clean(e.Message, auth.Credential));
            }
            catch (Exception e) when (e is LibGit2SharpException || e is IOException || e is UnauthorizedAccessException || e is ArgumentException)
            {
                // TRANSLATORS: A text in the lib git2 runner. {0} is the max bytes
                if (op.TooLarge) return GitResult.Failure(Translations.T("The repository is larger than {0} MB.", MaxBytes / (1024 * 1024)));
                if (op.TimedOut || op.StopRequested) return GitResult.Failure(Translations.T("git took too long and was stopped."));

                // libgit2 may report an older error of its own in place of the one the connection gave it.
                return GitResult.Failure(Describe(op.ConnectionError != null ? new IOException(op.ConnectionError) : e, auth.Credential));
            }
            finally
            {
                t_Current = null;
                op.End();
            }
        }

        /// <summary>libgit2's error in the words <see cref="GitInstaller"/> and <see cref="DefaultGitRunner"/> look for.</summary>
        static string Describe(Exception e, GitCredential credential)
        {
            string message = GitRedact.Clean(e.Message, credential);
            if (e is NonFastForwardException) return "fatal: Not possible to fast-forward, aborting. " + message;
            if (e is CheckoutConflictException) return "error: Your local changes would be overwritten: " + message;
            if (message.IndexOf("Authentication failed", StringComparison.OrdinalIgnoreCase) < 0
                && (message.IndexOf("401", StringComparison.Ordinal) >= 0 || message.IndexOf("403", StringComparison.Ordinal) >= 0
                    || message.IndexOf("authentication", StringComparison.OrdinalIgnoreCase) >= 0 || message.IndexOf("credentials", StringComparison.OrdinalIgnoreCase) >= 0))
            {
                return "Authentication failed: " + message;
            }

            return message;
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
                // The installer clears its staging folder again on the next install (#518).
            }
        }

        /// <summary>Our own reasons to stop an operation, as git would word them.</summary>
        sealed class Stop : Exception
        {
            public Stop(string message) : base(message)
            {
            }
        }

        /// <summary>
        /// One operation's login, time limit and progress. Its handlers are
        /// called from inside libgit2, so they never throw: a time limit
        /// passed stops the transfer by returning false.
        /// </summary>
        sealed class Operation
        {
            readonly GitAuth m_Auth;
            readonly TimeSpan m_Timeout;
            readonly Action<string, int> m_Progress;
            readonly Stopwatch m_Clock = Stopwatch.StartNew();
            string m_Phase;
            int m_Percent = -1;

            readonly long m_MaxBytes;
            readonly long m_MaxListingBytes;
            long m_Received;

            bool m_TimedOut;
            readonly object m_Gate = new object();
            bool m_Abandoned;
            bool m_Writing;
            bool m_Ended;

            /// <summary>Cancelled at the time limit or when the caller gives up: closes the operation's connection (#1093).</summary>
            readonly CancellationTokenSource m_Stop = new CancellationTokenSource();

            public bool TimedOut => Volatile.Read(ref m_TimedOut);

            /// <summary>True when the fetch was stopped for receiving more than the limit.</summary>
            public bool TooLarge { get; private set; }

            public long MaxBytes => m_MaxBytes;

            public long MaxListingBytes => m_MaxListingBytes;

            /// <summary>Cancelled when the operation must stop reading from the server.</summary>
            public CancellationToken Stopping { get; }

            public Operation(GitAuth auth, TimeSpan timeout, Action<string, int> progress, long maxBytes, long maxListingBytes)
            {
                m_Auth = auth;
                m_Timeout = timeout;
                m_Progress = progress;
                m_MaxBytes = maxBytes;
                m_MaxListingBytes = maxListingBytes;
                Stopping = m_Stop.Token;
                if (timeout <= TimeSpan.Zero) m_Stop.Cancel();
                else if (timeout.TotalMilliseconds < int.MaxValue) m_Stop.CancelAfter(timeout);
            }

            /// <summary>Counts bytes received from the server; false once they pass <see cref="MaxBytes"/> (#1057).</summary>
            public bool Received(int bytes)
            {
                m_Received += bytes;
                if (m_Received <= m_MaxBytes) return true;
                TooLarge = true;
                return false;
            }

            /// <summary>Why <see cref="HttpStream"/> failed, in its own words; null when it did not.</summary>
            public string ConnectionError { get; set; }

            /// <summary>The stop was asked for (the time limit passed or the job was given up), whether or not a read saw it (#1190).</summary>
            public bool StopRequested
            {
                get
                {
                    lock (m_Gate)
                    {
                        return !m_Ended && m_Stop.IsCancellationRequested;
                    }
                }
            }

            /// <summary>The connection was closed by the stop: the operation took too long or was given up.</summary>
            public void MarkStopped() => Volatile.Write(ref m_TimedOut, true);

            /// <summary>The operation has returned: its stop is let go.</summary>
            public void End()
            {
                lock (m_Gate)
                {
                    m_Ended = true;
                    m_Stop.Dispose();
                }
            }

            /// <summary>The token for its own origin only; any other host asking gets an empty login, never the token.</summary>
            public CredentialsHandler Credentials => m_Auth.Credential == null ? null : (CredentialsHandler)((url, user, types) =>
                GitAuth.OriginOf(url) == m_Auth.Origin
                    ? new UsernamePasswordCredentials { Username = m_Auth.Credential.Username, Password = m_Auth.Credential.Secret }
                    : new UsernamePasswordCredentials { Username = string.Empty, Password = string.Empty });

            /// <summary>The token for <paramref name="url"/>, the address libgit2 was given, when it is on the token's own origin; else null.</summary>
            public GitCredential LoginFor(string url) =>
                m_Auth.Credential != null && !m_Auth.Credential.IsEmpty && GitAuth.OriginOf(url) == m_Auth.Origin ? m_Auth.Credential : null;

            public FetchOptions ForFetch() => new FetchOptions
            {
                TagFetchMode = TagFetchMode.None,
                Prune = false,
                CredentialsProvider = Credentials,
                OnTransferProgress = OnTransfer,
                OnProgress = OnServerText,
            };

            public CheckoutOptions ForCheckout(bool force) => new CheckoutOptions
            {
                CheckoutModifiers = force ? CheckoutModifiers.Force : CheckoutModifiers.None,
                OnCheckoutProgress = OnCheckout,
                OnCheckoutNotify = OnCheckoutNotify,
                CheckoutNotifyFlags = CheckoutNotifyFlags.Updated,
            };

            bool Expired()
            {
                if (m_Clock.Elapsed > m_Timeout || Volatile.Read(ref m_Abandoned)) Volatile.Write(ref m_TimedOut, true);
                return TimedOut;
            }

            /// <summary>
            /// The caller stopped waiting (#1066): from now on the operation
            /// stops at its next callback and writes no working-tree file. False
            /// when it is already writing them; it then stops at the next file.
            /// </summary>
            public bool Abandon()
            {
                lock (m_Gate)
                {
                    m_Abandoned = true;
                    Volatile.Write(ref m_TimedOut, true);

                    // Closes its connection: a server sending without end no longer keeps the thread (#1093).
                    if (!m_Ended) m_Stop.Cancel();
                    return !m_Writing;
                }
            }

            /// <summary>Called before the working tree is written (checkout, fast-forward, reset): stops a given-up operation there.</summary>
            public void BeginWriting()
            {
                lock (m_Gate)
                {
                    if (m_Abandoned) throw new Stop(Translations.T("git took too long and was stopped."));
                    m_Writing = true;
                }
            }

            bool OnTransfer(TransferProgress p)
            {
                if (Expired()) return false;
                // A download larger than a whole repository may be is stopped as it arrives (#1057).
                if (p.ReceivedBytes > m_MaxBytes)
                {
                    TooLarge = true;
                    return false;
                }

                if (p.TotalObjects > 0) Report("Receiving objects", (int)(100L * p.ReceivedObjects / p.TotalObjects));
                return true;
            }

            bool OnServerText(string text) => !Expired();

            public void OnCheckout(string path, int completed, int total)
            {
                if (total > 0) Report("Updating files", (int)(100L * completed / total));
            }

            /// <summary>Asked before each file is written: past the time limit, the checkout stops (#1057).</summary>
            public bool OnCheckoutNotify(string path, CheckoutNotifyFlags flags) => !Expired();

            void Report(string phase, int percent)
            {
                if (m_Progress == null || (phase == m_Phase && percent == m_Percent)) return;
                m_Phase = phase;
                m_Percent = percent;
                try
                {
                    m_Progress(phase, Math.Max(0, Math.Min(100, percent)));
                }
                catch (Exception)
                {
                    // Whoever listens must not break the download from inside libgit2.
                }
            }
        }
    }
}
