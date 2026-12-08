using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using OpenSquare.Core.Saving;

namespace OpenSquare.Core.Modding
{
    /// <summary>
    /// The commit each git-installed package was at when a city was saved
    /// (#586): its id, repository address and commit. Saved with the city
    /// (the <c>content.git</c> section, written by <c>GitContentSaveSection</c>),
    /// so the content pre-flight (#410) can say when a package installed from
    /// git has moved on since, and offer to check out the commit the city was
    /// made with. Information only: nothing in the simulation reads it.
    /// </summary>
    public sealed class ModGitRecord
    {
        public const string ChunkId = "content.git";
        public const int Version = 1;

        /// <summary>Most entries kept; a save naming more is read up to this many.</summary>
        public const int MaxEntries = 4096;

        public readonly List<(string Id, string Url, string Commit)> Entries = new List<(string, string, string)>();

        public string CommitOf(string id) => Entries.FirstOrDefault(e => e.Id == id).Commit;

        /// <summary>
        /// The git packages among <paramref name="loadOrder"/>: those that lie
        /// in a clone in <paramref name="modsFolder"/> that <paramref name="registry"/>
        /// lists, with the commit it recorded. A repository holding several
        /// packages (#921) gives each its own entry, with the same address and commit.
        /// </summary>
        public static ModGitRecord From(IEnumerable<ModPackage> loadOrder, GitSourceRegistry registry, string modsFolder)
        {
            var record = new ModGitRecord();
            if (loadOrder == null || registry == null || string.IsNullOrEmpty(modsFolder)) return record;
            foreach (ModPackage p in loadOrder)
            {
                string folder = GitInstaller.SourceFolderOf(modsFolder, p.Location);
                if (folder == null) continue;
                GitSource source = registry.Find(folder);
                if (source == null || !GitAddress.IsValidCommit(source.Commit)) continue;
                if (record.Entries.Any(e => e.Id == p.Id) || record.Entries.Count >= MaxEntries) continue;
                record.Entries.Add((p.Id, source.Url, source.Commit));
            }

            return record;
        }

        public void Write(BinaryWriter w)
        {
            w.Write(Entries.Count);
            foreach ((string id, string url, string commit) in Entries)
            {
                w.Write(id);
                w.Write(url);
                w.Write(commit);
            }
        }

        /// <summary>Reads what <see cref="Write"/> wrote; an entry that fails the address or commit checks is refused (<see cref="IOException"/>).</summary>
        public static ModGitRecord Read(BinaryReader r)
        {
            var record = new ModGitRecord();
            int count = r.ReadInt32();
            if (count < 0 || count > MaxEntries) throw new IOException($"git record: {count} entries");
            for (int i = 0; i < count; i++)
            {
                string id = r.ReadString();
                string url = r.ReadString();
                string commit = r.ReadString();
                if (!ModManifest.IsValidId(id) || !GitAddress.IsValidUrl(url, out _) || !GitAddress.IsValidCommit(commit)) throw new IOException("git record: a bad entry");
                record.Entries.Add((id, url, commit));
            }

            return record;
        }

        /// <summary>The record in a save; null for a save made before it was recorded, or when it cannot be read.</summary>
        public static ModGitRecord FromSave(SaveFile file)
        {
            SaveChunk chunk = file?.Find(ChunkId);
            if (chunk == null || chunk.Version > Version) return null;
            try
            {
                using (var r = new BinaryReader(new MemoryStream(chunk.Data)))
                {
                    return Read(r);
                }
            }
            catch (Exception e) when (e is IOException || e is EndOfStreamException || e is FormatException)
            {
                return null;
            }
        }
    }
}
