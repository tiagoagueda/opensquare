using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;

namespace OpenSquare.Core.Modding
{
    /// <summary>
    /// Local git work on a repository the player owns (M13 w2 B3): no network, so
    /// no login. The git client shipped with the game does it (<c>LibGit2Runner</c>);
    /// <see cref="GitLocal.Of"/> finds it behind the game's <see cref="IGitRunner"/>.
    /// </summary>
    public interface IGitLocal
    {
        /// <summary>Makes <paramref name="folder"/> a git repository on a branch named main; nothing when it is one already.</summary>
        GitResult Init(string folder);

        /// <summary>
        /// Stages every change in the repository at <paramref name="folder"/> (new, changed and removed files) and
        /// commits it with <paramref name="message"/>. Output: the new commit's hash, or empty when nothing changed.
        /// </summary>
        GitResult CommitAll(string folder, string message);
    }

    /// <summary>Finds the local git work behind a git runner.</summary>
    public static class GitLocal
    {
        /// <summary>The runner itself when it does local work, else the game's shipped client behind it when that starts; null when neither.</summary>
        public static IGitLocal Of(IGitRunner runner) => runner switch
        {
            IGitLocal local => local,
            DefaultGitRunner game when game.BundledWorks => game.Bundled as IGitLocal,
            _ => null,
        };
    }

    /// <summary>What saving a road into the player's own package did.</summary>
    public sealed class SavedRoad
    {
        /// <summary>The preset's id, "player.&lt;name&gt;"; the one saved before when <see cref="AlreadySaved"/>.</summary>
        public string Id;

        /// <summary>Its name, as saved (a number added when another of the package's roads had it).</summary>
        public string Name;

        /// <summary>The road alone, as a preset file: what goes on the clipboard.</summary>
        public string PresetText;

        /// <summary>The package's whole roads file, as written; load it to have every road of the package.</summary>
        public string FileText;

        /// <summary>The package was made by this save (its folder, manifest and repository).</summary>
        public bool Created;

        /// <summary>The same road was in the package already: nothing was written.</summary>
        public bool AlreadySaved;

        /// <summary>The commit made, or empty.</summary>
        public string Commit = string.Empty;

        /// <summary>Why the road was saved but not committed (no git client, git's error), or null when it was.</summary>
        public string GitProblem;
    }

    /// <summary>
    /// The player's own package (M13 w2 B3): <c>player.&lt;player&gt;.my-content</c> in the
    /// content folder (<see cref="ModPaths.UserModsFolder"/>), a plain package
    /// folder that is also a git repository. The lane editor saves roads into
    /// it (<see cref="SaveRoad"/>): the first save makes the folder, its
    /// <c>manifest.toml</c>, a short README and the repository; each save adds
    /// the road to <c>roads/roads.toml</c> and commits it. To share it, the
    /// player pushes the repository anywhere git reaches, and others add its
    /// address as git content (docs/MODDING.md, "Your own content").
    /// </summary>
    public sealed class PlayerContent
    {
        /// <summary>
        /// The id the package had before each player's own (M13 w3 B4): a folder of this name keeps it, so old saves and
        /// presets still load. New packages are "player.&lt;player&gt;.my-content" (<see cref="Id"/>).
        /// </summary>
        public const string PackageId = "player.my-content";

        /// <summary>The end of every player's own package id.</summary>
        const string IdSuffix = ".my-content";

        /// <summary>The file in the content folder that remembers which folder is the player's own package.</summary>
        public const string MarkerFile = "player-content.id";

        /// <summary>Whether <paramref name="packageId"/> is a player's own content package, this player's or another's.</summary>
        public static bool IsOwnPackage(string packageId) =>
            packageId == PackageId || (packageId != null && packageId.StartsWith(OwnPrefix, StringComparison.Ordinal) && packageId.EndsWith(IdSuffix, StringComparison.Ordinal));

        /// <summary>The id made for a player called <paramref name="playerName"/>: "player.&lt;slug&gt;.my-content"; null or a name with no letters gets a short random suffix.</summary>
        public static string IdFor(string playerName, Func<string> random = null)
        {
            string slug = RoadSlug(playerName);
            if (slug.Length == 0) slug = "p" + (random != null ? random() : Guid.NewGuid().ToString("N").Substring(0, 6));
            return OwnPrefix + slug + IdSuffix;
        }

        static string RoadSlug(string name)
        {
            var sb = new StringBuilder();
            string folded = (name ?? string.Empty).Normalize(NormalizationForm.FormD);
            foreach (char c in folded)
            {
                if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) == System.Globalization.UnicodeCategory.NonSpacingMark) continue;
                char l = char.ToLowerInvariant(c);
                if ((l >= 'a' && l <= 'z') || (l >= '0' && l <= '9')) sb.Append(l);
                else if (sb.Length > 0 && sb[sb.Length - 1] != '-') sb.Append('-');
            }

            string text = sb.ToString().Trim('-');
            return text.Length > 32 ? text.Substring(0, 32).Trim('-') : text;
        }

        /// <summary>The start of a road id a player made (<c>RoadPresetExport.IdPrefix</c>).</summary>
        const string OwnPrefix = "player.";

        // TRANSLATORS: A name or label in the player content. Short text: keep the translation short too
        /// <summary>The package's name as the manifest gives it, translated when shown.</summary>
        public static readonly string EnglishName = Translations.Mark("My content");

        /// <summary>The roads file, inside the package, that the manifest lists under <c>roads</c>.</summary>
        public const string RoadsPath = "roads/roads.toml";

        /// <summary>The readme the first save writes, beside the manifest.</summary>
        public const string ReadmePath = "README.md";

        readonly IGitLocal m_Git;
        readonly string m_Mods;

        /// <param name="modsFolder">The content folder (<see cref="ModPaths.UserModsFolder"/>; a temporary one in tests).</param>
        /// <param name="git">The local git work; null: roads are saved, not committed.</param>
        /// <param name="playerName">
        /// Names the package when it is first made (<see cref="IdFor"/>); ignored once the player has one. A folder
        /// called <c>player.my-content</c> (made before packages were named for players) is kept as it is.
        /// </param>
        public PlayerContent(string modsFolder, IGitLocal git, string playerName = null)
        {
            if (string.IsNullOrEmpty(modsFolder)) throw new ArgumentException("needs the content folder", nameof(modsFolder));
            m_Mods = modsFolder;
            m_Git = git;
            Id = Existing(modsFolder) ?? IdFor(playerName);
            Folder = Path.Combine(modsFolder, Id);
        }

        /// <summary>The package's id, and its folder's name: "player.&lt;player&gt;.my-content", or <see cref="PackageId"/> for one made before.</summary>
        public string Id { get; }

        /// <summary>The package's folder.</summary>
        public string Folder { get; }

        /// <summary>Whether the player's package is named already (or is an old one that keeps its id): the player is asked for a name only when not.</summary>
        public static bool IsNamed(string modsFolder) => !string.IsNullOrEmpty(modsFolder) && Existing(modsFolder) != null;

        static string Existing(string modsFolder) =>
            Remembered(modsFolder) ?? (Directory.Exists(Path.Combine(modsFolder, PackageId)) ? PackageId : null);

        static string Remembered(string modsFolder)
        {
            try
            {
                string path = Path.Combine(modsFolder, MarkerFile);
                if (!File.Exists(path)) return null;
                string id = File.ReadAllText(path).Trim();
                return IsOwnPackage(id) ? id : null;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                return null;
            }
        }

        string ManifestPath => Path.Combine(Folder, ModManifest.FileName);

        string RoadsFile => Path.Combine(Folder, RoadsPath.Replace('/', Path.DirectorySeparatorChar));

        /// <summary>The manifest the first save writes.</summary>
        public static string ManifestText() => ManifestText(PackageId);

        /// <summary>The manifest the first save writes, for the package <paramref name="id"/>.</summary>
        public static string ManifestText(string id) =>
            "# Your own content: roads saved from the lane editor (OpenSquare).\n" +
            "# To share it, push this folder's git repository; others add its address as git content.\n" +
            "id = \"" + id + "\"\n" +
            "name = \"" + EnglishName + "\"\n" +
            "version = \"1.0.0\"\n" +
            "game = \"*\"\n" +
            "description = \"Roads saved from the lane editor.\"\n" +
            "roads = [\"" + RoadsPath + "\"]\n";

        /// <summary>The readme the first save writes: what the folder is and how to share it.</summary>
        public static string ReadmeText() =>
            "# My content\n\n" +
            "Roads saved from OpenSquare's lane editor. Each road saved is one commit.\n\n" +
            "To share them:\n\n" +
            "1. Make an empty repository on any git host (Codeberg, GitHub, GitLab, your own Forgejo...).\n" +
            "2. In this folder: `git remote add origin <its address>` and `git push -u origin main`.\n" +
            "3. Others add that address in the game: the Content page, Git tab, Add from git.\n\n" +
            "The id in manifest.toml is made from your name, so yours is not another player's. You can change\n" +
            "`name` (what players see) freely; leave `id` as it is, since saved roads use it.\n";

        /// <summary>
        /// Saves a road into the package and commits it: it is added to the roads file, under a name and id of its
        /// own (a number is added when another road of the package has them), unless the same road is there already.
        /// Null, with the reasons in <paramref name="problems"/>, when nothing could be saved; a road saved but not
        /// committed says why in <see cref="SavedRoad.GitProblem"/>.
        /// </summary>
        public SavedRoad SaveRoad(RoadPresetData road, List<string> problems)
        {
            if (road == null) throw new ArgumentNullException(nameof(road));
            if (problems == null) throw new ArgumentNullException(nameof(problems));
            var saved = new SavedRoad();
            int before = problems.Count;
            List<RoadPresetData> roads;
            try
            {
                saved.Created = !File.Exists(ManifestPath);
                Directory.CreateDirectory(Folder);
                if (saved.Created)
                {
                    File.WriteAllText(ManifestPath, ManifestText(Id));
                    File.WriteAllText(Path.Combine(m_Mods, MarkerFile), Id);
                    if (!File.Exists(Path.Combine(Folder, ReadmePath))) File.WriteAllText(Path.Combine(Folder, ReadmePath), ReadmeText());
                }
                else if (!ListsRoadsFile(problems))
                {
                    return null;
                }

                roads = ReadRoads(problems);
                if (roads == null) return null;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                problems.Add(e.Message);
                return null;
            }

            // The same road saved before: nothing new to write or commit.
            string body = Body(road);
            foreach (RoadPresetData old in roads)
            {
                if (Body(old) == body)
                {
                    saved.Id = old.Id;
                    saved.Name = old.Name;
                    saved.AlreadySaved = true;
                    saved.PresetText = RoadPresetFile.Write(new[] { old });
                    saved.FileText = RoadPresetFile.Write(roads);
                    return saved;
                }
            }

            road.Id = Qualified(road.Id, Id);
            MakeUnique(road, roads);
            roads.Add(road);
            string text = RoadPresetFile.Write(roads);
            if (!ReadsBack(text, roads.Count, problems)) return null;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(RoadsFile));
                File.WriteAllText(RoadsFile, text);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                problems.Add(e.Message);
                return null;
            }

            saved.Id = road.Id;
            saved.Name = road.Name;
            saved.PresetText = RoadPresetFile.Write(new[] { road });
            saved.FileText = text;
            Commit(saved, (saved.Created ? "Start my content: " : "Add road ") + road.Name);
            return problems.Count == before ? saved : null;
        }

        /// <summary>Makes the folder a repository when it is not one, then commits everything in it.</summary>
        void Commit(SavedRoad saved, string message)
        {
            if (m_Git == null)
            {
                saved.GitProblem = Translations.T("the git client shipped with the game could not start");
                return;
            }

            if (!Directory.Exists(Path.Combine(Folder, ".git")))
            {
                GitResult init = m_Git.Init(Folder);
                if (!init.Ok)
                {
                    saved.GitProblem = init.Error;
                    return;
                }
            }

            GitResult commit = m_Git.CommitAll(Folder, message);
            if (commit.Ok) saved.Commit = commit.Output;
            else saved.GitProblem = commit.Error;
        }

        /// <summary>Whether the manifest there lists the roads file; a manifest the player changed may not.</summary>
        bool ListsRoadsFile(List<string> problems)
        {
            ModManifest manifest;
            try
            {
                manifest = ModManifest.Parse(File.ReadAllText(ManifestPath));
            }
            catch (ModException e)
            {
                problems.Add($"{Id}: {e.Message}");
                return false;
            }

            foreach (string path in manifest.Roads)
            {
                if (path.Replace('\\', '/') == RoadsPath) return true;
            }

            problems.Add($"{Id}: its manifest does not list {RoadsPath} under roads");
            return false;
        }

        /// <summary>The package's roads so far (none when there is no file yet); null, with the problems, when the file has a broken road.</summary>
        List<RoadPresetData> ReadRoads(List<string> problems)
        {
            var roads = new List<RoadPresetData>();
            if (!File.Exists(RoadsFile)) return roads;
            int before = problems.Count;
            RoadPresetFile.Parse(Id + ": " + RoadsPath, File.ReadAllText(RoadsFile), roads, new List<RailCrossSection>(), problems);
            return problems.Count == before ? roads : null;
        }

        /// <summary>
        /// A road id made for this package (M13 w3 B4): "player.avenue" becomes "player.my-content.avenue", so another
        /// player's own road of the same name does not take its place when both are installed. An id that has the
        /// package's id in front already stays; ids saved before this load as they were.
        /// </summary>
        public static string Qualified(string id, string packageId = PackageId)
        {
            if (string.IsNullOrEmpty(id) || id.StartsWith(packageId + ".", StringComparison.Ordinal)) return id;
            string slug = id.StartsWith(OwnPrefix, StringComparison.Ordinal) ? id.Substring(OwnPrefix.Length) : id;
            return packageId + "." + slug;
        }

        /// <summary>Gives the road an id and a name no other road of the package has: "player.my-content.avenue-2", "Avenue 2".</summary>
        static void MakeUnique(RoadPresetData road, List<RoadPresetData> roads)
        {
            var ids = new HashSet<string>(StringComparer.Ordinal);
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (RoadPresetData r in roads)
            {
                ids.Add(r.Id);
                if (r.Name != null) names.Add(r.Name);
            }

            string id = road.Id, name = road.Name ?? road.Id;
            for (int n = 2; ids.Contains(id) || names.Contains(name); n++)
            {
                id = road.Id + "-" + n.ToString(System.Globalization.CultureInfo.InvariantCulture);
                name = (road.Name ?? road.Id) + " " + n.ToString(System.Globalization.CultureInfo.InvariantCulture);
            }

            road.Id = id;
            road.Name = name;
        }

        /// <summary>The file reads back to every road (the caller checks first that the new one is a road the game builds: <c>RoadPresetExport.ToFile</c>).</summary>
        bool ReadsBack(string text, int count, List<string> problems)
        {
            var roads = new List<RoadPresetData>();
            int before = problems.Count;
            RoadPresetFile.Parse(Id + ": " + RoadsPath, text, roads, new List<RailCrossSection>(), problems);
            if (problems.Count == before && roads.Count != count) problems.Add($"{Id}: {RoadsPath} does not read back");
            return problems.Count == before;
        }

        /// <summary>A road as written, without its id and name: two roads alike in all else are the same road.</summary>
        static string Body(RoadPresetData road)
        {
            string text = RoadPresetFile.Write(new[] { road });
            var sb = new StringBuilder();
            string[] lines = text.Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                if (lines[i].StartsWith("[", StringComparison.Ordinal) || lines[i].StartsWith("name = ", StringComparison.Ordinal)) continue;
                sb.Append(lines[i]).Append('\n');
            }

            return sb.ToString();
        }
    }
}
