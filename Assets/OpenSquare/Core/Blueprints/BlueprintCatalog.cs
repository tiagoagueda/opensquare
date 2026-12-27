using System;
using System.Collections.Generic;
using OpenSquare.Core.Modding;

namespace OpenSquare.Core.Blueprints
{
    /// <summary>One blueprint a package holds: where it is, what it holds and its picture.</summary>
    public sealed class BlueprintEntry
    {
        /// <summary>Unique in the game: the package's id and the file's path without the extension (<c>player.ana.my-content/blueprints/corner-cafe</c>).</summary>
        public string Key = string.Empty;

        public string PackageId = string.Empty;

        /// <summary>The version of the package it was read from (<c>1.0.0</c>); empty when not known. A placed blueprint remembers it (#1623).</summary>
        public string PackageVersion = string.Empty;

        /// <summary>The file inside the package (<c>blueprints/corner-cafe.json</c>).</summary>
        public string Path = string.Empty;

        public Blueprint Blueprint;

        /// <summary>The picture's bytes (PNG or JPEG), or null for none.</summary>
        public byte[] Picture;

        /// <summary>Whether it comes from the player's own content package (shown first, and the only ones the player deletes).</summary>
        public bool Own => PlayerContent.IsOwnPackage(PackageId);
    }

    /// <summary>
    /// Every blueprint of the loaded packages (issue #688, the Blueprints row of the props
    /// menu): those each package lists under <c>blueprints</c> in its manifest, a file
    /// (<c>blueprints/corner-cafe.json</c>) or a folder whose <c>.json</c> files are all
    /// blueprints (<c>blueprints</c>, as the player's own package lists it). A broken file is
    /// left out and reported, never the package. The player's own come first, then the rest
    /// by package and name. Unity-free, tested in .NET (<c>BlueprintFileTests</c>).
    /// </summary>
    public sealed class BlueprintCatalog
    {
        /// <summary>The most blueprints one package may hold.</summary>
        public const int MaxPerPackage = 500;

        /// <summary>The game's catalogue, made as packages load (<c>GameContent</c>); empty until then.</summary>
        public static BlueprintCatalog Current
        {
            get => s_Current;
            set
            {
                s_Current = value ?? new BlueprintCatalog();
                Generation++;
            }
        }

        static BlueprintCatalog s_Current = new BlueprintCatalog();

        /// <summary>Counts up each time the catalogue changes (loaded again, a blueprint saved or deleted): the menu lists again.</summary>
        public static int Generation { get; private set; }

        /// <summary>Raised when an entry is added or removed after loading (a blueprint saved or deleted), for the menu.</summary>
        public static event Action Changed;

        static void Say()
        {
            Generation++;
            Changed?.Invoke();
        }

        readonly List<BlueprintEntry> m_Entries = new List<BlueprintEntry>();

        public IReadOnlyList<BlueprintEntry> Entries => m_Entries;

        /// <summary>Reads every package's blueprints, in load order; problems go to <paramref name="errors"/>.</summary>
        public static BlueprintCatalog Load(IEnumerable<ModPackage> loadOrder, List<string> errors)
        {
            var catalog = new BlueprintCatalog();
            if (loadOrder == null) return catalog;
            foreach (ModPackage package in loadOrder)
            {
                if (package.Manifest.Blueprints.Count == 0) continue;
                int count = 0;
                foreach (string path in Files(package, errors))
                {
                    if (count >= MaxPerPackage)
                    {
                        errors?.Add($"{package.Id}: more than {MaxPerPackage} blueprints; the rest are left out");
                        break;
                    }

                    BlueprintEntry entry = Read(package, path, errors);
                    if (entry == null) continue;
                    catalog.Put(entry);
                    count++;
                }
            }

            return catalog;
        }

        /// <summary>The blueprint files a package lists: each file named, and each <c>.json</c> file in a folder named, sorted, once each.</summary>
        public static List<string> Files(ModPackage package, List<string> errors)
        {
            var files = new List<string>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            IReadOnlyList<string> all = null;
            foreach (string listed in package.Manifest.Blueprints)
            {
                if (listed.EndsWith(Blueprint.Extension, StringComparison.OrdinalIgnoreCase))
                {
                    if (!package.Exists(listed)) errors?.Add($"{package.Id}: {listed} is listed under blueprints but is not in the package");
                    else if (seen.Add(listed)) files.Add(listed);
                    continue;
                }

                all ??= package.ListFiles();
                string prefix = listed.TrimEnd('/') + "/";
                foreach (string file in all)
                {
                    if (!file.StartsWith(prefix, StringComparison.Ordinal) || !file.EndsWith(Blueprint.Extension, StringComparison.OrdinalIgnoreCase)) continue;
                    if (file.IndexOf('/', prefix.Length) >= 0) continue; // the folder's own files, not its sub-folders'
                    if (seen.Add(file)) files.Add(file);
                }
            }

            return files;
        }

        /// <summary>One file of a package as an entry, or null (said in <paramref name="errors"/>) when it cannot be read.</summary>
        public static BlueprintEntry Read(ModPackage package, string path, List<string> errors)
        {
            string where = $"{package.Id}: {path}";
            var problems = new List<string>();
            Blueprint blueprint;
            try
            {
                byte[] bytes = package.ReadBytes(path);
                if (bytes.Length > Blueprint.MaxChars * 2)
                {
                    errors?.Add($"{where}: the file is too large");
                    return null;
                }

                blueprint = Blueprint.Parse(package.ReadText(path), problems, fromPackage: true);
            }
            catch (ModException e)
            {
                errors?.Add($"{where}: {e.Message}");
                return null;
            }

            foreach (string p in problems) errors?.Add($"{where}: {p}");
            if (blueprint == null) return null;
            ReadGroundFiles(package, path, blueprint, errors);
            BlueprintEntry entry = Entry(package.Id, path, blueprint, ReadPicture(package, path, blueprint, errors));
            entry.PackageVersion = package.Manifest.Version.ToString();
            return entry;
        }

        /// <summary>An entry for a blueprint of <paramref name="packageId"/> at <paramref name="path"/>.</summary>
        public static BlueprintEntry Entry(string packageId, string path, Blueprint blueprint, byte[] picture) => new BlueprintEntry
        {
            Key = KeyOf(packageId, path),
            PackageId = packageId,
            Path = path,
            Blueprint = blueprint,
            Picture = picture,
        };

        /// <summary>The key of a package's file: its id, a slash, and the path without the extension.</summary>
        public static string KeyOf(string packageId, string path)
        {
            string p = path ?? string.Empty;
            if (p.EndsWith(Blueprint.Extension, StringComparison.OrdinalIgnoreCase)) p = p.Substring(0, p.Length - Blueprint.Extension.Length);
            return packageId + "/" + p;
        }

        /// <summary>Reads the heights its ground patches keep in files beside it (#1656); a patch whose file is missing or wrong is left out and said.</summary>
        static void ReadGroundFiles(ModPackage package, string path, Blueprint blueprint, List<string> errors)
        {
            int slash = path.LastIndexOf('/');
            string folder = slash >= 0 ? path.Substring(0, slash + 1) : string.Empty;
            blueprint.Ground.RemoveAll(g =>
            {
                if (g.File.Length == 0) return false;
                string why;
                try
                {
                    if (!package.Exists(folder + g.File)) why = "it is not in the package";
                    else g.Heights = GroundPatch.Decode(package.ReadBytes(folder + g.File), g.Columns * g.Rows, Blueprint.HeightLimit(g), out why);
                }
                catch (ModException e)
                {
                    why = e.Message;
                }

                if (why == null) return false;
                errors?.Add($"{package.Id}: {path}: a ground patch is left out: {g.File}: {why}");
                return true;
            });
        }

        static byte[] ReadPicture(ModPackage package, string path, Blueprint blueprint, List<string> errors)
        {
            if (blueprint.Picture.Length == 0) return null;
            int slash = path.LastIndexOf('/');
            string picture = (slash >= 0 ? path.Substring(0, slash + 1) : string.Empty) + blueprint.Picture;
            try
            {
                if (!package.Exists(picture)) return null;
                byte[] bytes = package.ReadBytes(picture);
                if (bytes.Length <= Blueprint.MaxPictureBytes) return bytes;
                errors?.Add($"{package.Id}: {picture} is larger than {Blueprint.MaxPictureBytes / (1024 * 1024)} MB and is not shown");
                return null;
            }
            catch (ModException e)
            {
                errors?.Add($"{package.Id}: {picture}: {e.Message}");
                return null;
            }
        }

        /// <summary>The entry with this key, or null.</summary>
        public BlueprintEntry Find(string key)
        {
            foreach (BlueprintEntry e in m_Entries)
            {
                if (e.Key == key) return e;
            }

            return null;
        }

        /// <summary>
        /// The landmark blueprint whose one and only unit is this asset (#1656): a landmark in one piece, with the ground
        /// it stands on. Null for an asset that stands by itself, or that is one piece of several. The first in the
        /// catalogue's order when there are more.
        /// </summary>
        public BlueprintEntry OnePieceOf(string assetId)
        {
            foreach (BlueprintEntry e in m_Entries)
            {
                Blueprint b = e.Blueprint;
                if (b?.Landmark != null && b.Units.Count == 1 && b.Units[0].Asset == assetId) return e;
            }

            return null;
        }

        /// <summary>Adds an entry, in place of one with the same key, keeping the order: the player's own first, then by package, then by name.</summary>
        public void Put(BlueprintEntry entry)
        {
            if (entry == null) return;
            m_Entries.RemoveAll(e => e.Key == entry.Key);
            m_Entries.Add(entry);
            m_Entries.Sort(Compare);
        }

        /// <summary>Adds or replaces an entry after loading, and says so (<see cref="Changed"/>).</summary>
        public void Add(BlueprintEntry entry)
        {
            Put(entry);
            Say();
        }

        /// <summary>Takes the entry with this key out; false when there was none.</summary>
        public bool Remove(string key)
        {
            bool removed = m_Entries.RemoveAll(e => e.Key == key) > 0;
            if (removed) Say();
            return removed;
        }

        static int Compare(BlueprintEntry a, BlueprintEntry b)
        {
            if (a.Own != b.Own) return a.Own ? -1 : 1;
            int c = string.CompareOrdinal(a.PackageId, b.PackageId);
            if (c != 0) return c;
            c = string.Compare(a.Blueprint?.Name, b.Blueprint?.Name, StringComparison.OrdinalIgnoreCase);
            return c != 0 ? c : string.CompareOrdinal(a.Key, b.Key);
        }
    }
}
