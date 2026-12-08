using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using OpenSquare.Core.Saving;

namespace OpenSquare.Core.Modding
{
    /// <summary>
    /// How much of a city comes from each package (#410): buildings and
    /// placed assets (props, landmarks) by the package their asset belongs
    /// to. Saved with the city (the <c>content.usage</c> section, written by
    /// <c>ContentUsageSaveSection</c>), so the content pre-flight can say
    /// what a missing package means for this city ("142 buildings from
    /// city.props will be missing") before anything loads. Since version 2
    /// (#921) it also keeps the keys of every asset the city has (buildings,
    /// service buildings, placed assets), so the pre-flight can tell which
    /// packages that <c>replace</c> a missing one hold assets the city uses.
    /// Information only: nothing in the simulation reads it back.
    /// </summary>
    public sealed class ModContentUsage
    {
        public const string ChunkId = "content.usage";

        /// <summary>1: counts per package. 2 (#921): and the asset keys the city uses.</summary>
        public const int Version = 2;

        /// <summary>Most packages kept; a save naming more is read up to this many.</summary>
        public const int MaxPackages = 4096;

        /// <summary>Most asset keys kept: far more kinds of asset than a city has.</summary>
        public const int MaxAssetKeys = 65_536;

        readonly SortedSet<uint> m_AssetKeys = new SortedSet<uint>();

        /// <summary>The asset keys (<c>AssetCatalog.KeyOf</c>) the city uses, sorted; empty for a save of version 1.</summary>
        public IReadOnlyCollection<uint> AssetKeys => m_AssetKeys;

        /// <summary>Whether the save said which assets the city uses (version 2 on).</summary>
        public bool HasAssetKeys { get; private set; }

        /// <summary>Notes an asset the city uses, by key; 0 (no asset) is ignored.</summary>
        public void AddAsset(uint key)
        {
            HasAssetKeys = true;
            if (key != 0 && m_AssetKeys.Count < MaxAssetKeys) m_AssetKeys.Add(key);
        }

        readonly SortedDictionary<string, (int Buildings, int Placed)> m_Counts = new SortedDictionary<string, (int, int)>(StringComparer.Ordinal);

        public IReadOnlyCollection<string> Packages => m_Counts.Keys;

        /// <summary>The package part of an asset's full id (<c>package/asset</c>); null when it has none.</summary>
        public static string PackageOf(string fullId)
        {
            if (string.IsNullOrEmpty(fullId)) return null;
            int slash = fullId.IndexOf('/');
            return slash > 0 ? fullId.Substring(0, slash) : null;
        }

        public void AddBuilding(string packageId) => Add(packageId, 1, 0);

        public void AddPlaced(string packageId) => Add(packageId, 0, 1);

        void Add(string packageId, int buildings, int placed)
        {
            if (string.IsNullOrEmpty(packageId)) return;
            if (!m_Counts.TryGetValue(packageId, out (int Buildings, int Placed) c))
            {
                if (m_Counts.Count >= MaxPackages) return;
                c = (0, 0);
            }

            m_Counts[packageId] = (c.Buildings + buildings, c.Placed + placed);
        }

        /// <summary>Buildings and placed assets from a package; zeros when the city has none from it.</summary>
        public (int Buildings, int Placed) Of(string packageId) =>
            packageId != null && m_Counts.TryGetValue(packageId, out (int Buildings, int Placed) c) ? c : (0, 0);

        public void Write(BinaryWriter w)
        {
            w.Write(m_Counts.Count);
            foreach (KeyValuePair<string, (int Buildings, int Placed)> kv in m_Counts)
            {
                w.Write(kv.Key);
                w.Write(kv.Value.Buildings);
                w.Write(kv.Value.Placed);
            }

            w.Write(m_AssetKeys.Count);
            foreach (uint key in m_AssetKeys) w.Write(key);
        }

        /// <summary>Reads what <see cref="Write"/> wrote, at a section <paramref name="version"/>. Throws <see cref="IOException"/> on a bad count or id.</summary>
        public static ModContentUsage Read(BinaryReader r, int version = Version)
        {
            var usage = new ModContentUsage();
            int count = r.ReadInt32();
            if (count < 0 || count > MaxPackages) throw new IOException($"content usage: {count} packages");
            for (int i = 0; i < count; i++)
            {
                string id = r.ReadString();
                int buildings = r.ReadInt32();
                int placed = r.ReadInt32();
                if (!ModManifest.IsValidId(id) || buildings < 0 || placed < 0) throw new IOException("content usage: a bad entry");
                usage.m_Counts[id] = (buildings, placed);
            }

            if (version >= 2)
            {
                int keys = r.ReadInt32();
                if (keys < 0 || keys > MaxAssetKeys) throw new IOException($"content usage: {keys} asset keys");
                usage.HasAssetKeys = true;
                for (int i = 0; i < keys; i++) usage.m_AssetKeys.Add(r.ReadUInt32());
            }

            return usage;
        }

        /// <summary>The usage recorded in a save; null for a save made before it was recorded, or when it cannot be read.</summary>
        public static ModContentUsage FromSave(SaveFile file)
        {
            SaveChunk chunk = file?.Find(ChunkId);
            if (chunk == null || chunk.Version > Version) return null;
            try
            {
                using (var r = new BinaryReader(new MemoryStream(chunk.Data)))
                {
                    return Read(r, chunk.Version);
                }
            }
            catch (Exception e) when (e is IOException || e is EndOfStreamException || e is FormatException)
            {
                return null;
            }
        }

        /// <summary>The chunk of placed assets (<c>PlacedAssetSaveSection</c>) and the version this reads.</summary>
        public const string PlacedChunkId = "assets.placed";
        const int PlacedChunkVersion = 1;

        /// <summary>
        /// The asset keys a save's city uses (#921): those this record kept
        /// (version 2), else, for an older save, those of its placed assets
        /// (landmarks, props), read from their own section without loading
        /// it; null when the save says neither.
        /// </summary>
        public static IReadOnlyCollection<uint> AssetKeysOf(SaveFile file)
        {
            ModContentUsage usage = FromSave(file);
            if (usage != null && usage.HasAssetKeys) return usage.AssetKeys;
            return PlacedKeysOf(file);
        }

        /// <summary>The keys of a save's placed assets, from the <c>assets.placed</c> chunk; null when it has none or it cannot be read.</summary>
        public static IReadOnlyCollection<uint> PlacedKeysOf(SaveFile file)
        {
            SaveChunk chunk = file?.Find(PlacedChunkId);
            if (chunk == null || chunk.Version != PlacedChunkVersion) return null;
            try
            {
                using (var r = new BinaryReader(new MemoryStream(chunk.Data)))
                {
                    var keys = new SortedSet<uint>();
                    r.ReadInt32(); // next id
                    int count = r.ReadInt32();
                    // Each entry: entity (8), id (4), key (4), full id (at least 1), position and heading (12).
                    if (count < 0 || count > (chunk.Data.Length - 8) / 29) throw new IOException($"placed assets: {count} entries");
                    for (int i = 0; i < count; i++)
                    {
                        r.ReadUInt64();
                        r.ReadInt32();
                        uint key = r.ReadUInt32();
                        r.ReadString();
                        r.ReadSingle();
                        r.ReadSingle();
                        r.ReadSingle();
                        if (key != 0 && keys.Count < MaxAssetKeys) keys.Add(key);
                    }

                    return keys;
                }
            }
            catch (Exception e) when (e is IOException || e is EndOfStreamException || e is FormatException)
            {
                return null;
            }
        }
    }
}
