using System.Collections.Generic;
using System.IO;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Blueprints;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Terrain;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Assets
{
    /// <summary>
    /// A blueprint remembered where it was put down (#1590, docs/design/BLUEPRINTS.md section 8.1; #1623): a landmark
    /// whose units stand as one. Its units are in its <see cref="PlacedBlueprintUnit"/> buffer. Part of the save.
    /// </summary>
    public struct PlacedBlueprint : IComponentData
    {
        /// <summary>Never reused, so commands, the card and the console can name it.</summary>
        public int Id;

        /// <summary>The blueprint's key in the catalogue (<see cref="BlueprintEntry.Key"/>): its package and file.</summary>
        public FixedString512Bytes Key;

        /// <summary>The version of the package it was put down from.</summary>
        public FixedString64Bytes Version;
    }

    /// <summary>One unit of a placed blueprint: its name in the file and the placed asset that is it.</summary>
    [InternalBufferCapacity(0)]
    public struct PlacedBlueprintUnit : IBufferElementData
    {
        /// <summary>The unit's <c>id</c> in the file; empty when the file gives none.</summary>
        public FixedString64Bytes Unit;

        /// <summary><see cref="PlacedAsset.Id"/> of the asset standing for it.</summary>
        public int AssetId;
    }

    /// <summary>Singleton: <see cref="Version"/> changes whenever a placed blueprint is added, removed or loses a unit.</summary>
    public struct PlacedBlueprintRegistry : IComponentData
    {
        public uint Version;
        public int NextId;
    }

    /// <summary>
    /// The placed blueprints of a city. A unit of one is a placed asset like any other, and stays whole with the rest:
    /// the commands that move or remove single assets leave units alone, and the whole goes by its own command. Only
    /// commands, the save and <see cref="PlacedAssets"/> call these.
    /// </summary>
    public static class PlacedBlueprints
    {
        /// <summary>Characters of a blueprint key a record keeps at most (what <see cref="PlacedBlueprint.Key"/> holds with room to spare).</summary>
        public const int MaxKeyChars = 200;

        /// <summary>Units one record holds at most (<see cref="Blueprint.MaxUnits"/>).</summary>
        public const int MaxUnits = Blueprint.MaxUnits;

        /// <summary>How far, metres, a loose piece of an old save may stand from its place and still be taken as the blueprint's unit.</summary>
        public const float GroupWithin = 1f;

        /// <summary>One placed blueprint as code reads it.</summary>
        public sealed class Record
        {
            public int Id;
            public string Key = string.Empty;
            public string Version = string.Empty;
            public readonly List<(string Unit, int AssetId)> Units = new List<(string, int)>();

            public bool Holds(int assetId)
            {
                foreach ((string _, int id) in Units)
                {
                    if (id == assetId) return true;
                }

                return false;
            }

            /// <summary>
            /// Whether it is a landmark in one piece (#1656): its asset is the whole, so the tools that move, remove or
            /// replace single assets take it as any other, and the record goes or stays with it.
            /// </summary>
            public bool OnePiece => Units.Count == 1 && (Entry?.Blueprint?.Units.Count ?? 1) == 1;

            /// <summary>The blueprint's entry in the loaded packages; null when its package is missing.</summary>
            public BlueprintEntry Entry => BlueprintCatalog.Current?.Find(Key);

            /// <summary>Its name: the blueprint's, or its key when the package is missing.</summary>
            public string Name
            {
                get
                {
                    string name = Entry?.Blueprint?.Name;
                    return string.IsNullOrEmpty(name) ? Key : name;
                }
            }
        }

        public static uint Version(EntityManager em)
        {
            using EntityQuery q = em.CreateEntityQuery(typeof(PlacedBlueprintRegistry));
            return q.TryGetSingleton(out PlacedBlueprintRegistry r) ? r.Version : 0u;
        }

        static Entity Registry(EntityManager em)
        {
            using EntityQuery q = em.CreateEntityQuery(typeof(PlacedBlueprintRegistry));
            if (q.TryGetSingletonEntity<PlacedBlueprintRegistry>(out Entity e)) return e;
            e = em.CreateEntity(typeof(PlacedBlueprintRegistry));
            em.SetName(e, "PlacedBlueprintRegistry");
            em.SetComponentData(e, new PlacedBlueprintRegistry { NextId = 1 });
            return e;
        }

        static void Bump(EntityManager em)
        {
            Entity e = Registry(em);
            PlacedBlueprintRegistry r = em.GetComponentData<PlacedBlueprintRegistry>(e);
            r.Version++;
            em.SetComponentData(e, r);
        }

        /// <summary>Bytes of UTF-8 a record's key and a unit's name hold at most (what their fixed strings take).</summary>
        public const int MaxKeyBytes = 500, MaxUnitBytes = 60;

        /// <summary>A text cut to at most <paramref name="maxBytes"/> of UTF-8, never in the middle of a character.</summary>
        public static string Fit(string text, int maxBytes)
        {
            string s = text ?? string.Empty;
            while (s.Length > 0 && (System.Text.Encoding.UTF8.GetByteCount(s) > maxBytes || char.IsHighSurrogate(s[s.Length - 1]))) s = s.Substring(0, s.Length - 1);
            return s;
        }

        internal static FixedString64Bytes Short(string text) => new FixedString64Bytes(Fit(text, MaxUnitBytes));

        internal static FixedString512Bytes Long(string text) => new FixedString512Bytes(Fit(text, MaxKeyBytes));

        /// <summary>Whether a blueprint key can be remembered whole: not empty, and within <see cref="MaxKeyChars"/> and <see cref="MaxKeyBytes"/>.</summary>
        public static bool KeyFits(string key) =>
            !string.IsNullOrEmpty(key) && key.Length <= MaxKeyChars && System.Text.Encoding.UTF8.GetByteCount(key) <= MaxKeyBytes;

        /// <summary>
        /// Remembers a blueprint put down: its key, the version of its package and the placed assets that are its units.
        /// Returns its number; 0 when the key is empty or too long, or it has no units.
        /// </summary>
        public static int Add(EntityManager em, string key, string version, IReadOnlyList<(string Unit, int AssetId)> units)
        {
            if (!KeyFits(key) || units == null || units.Count == 0 || units.Count > MaxUnits) return 0;
            Entity reg = Registry(em);
            PlacedBlueprintRegistry r = em.GetComponentData<PlacedBlueprintRegistry>(reg);
            int id = math.max(1, r.NextId);
            Entity e = em.CreateEntity(typeof(PlacedBlueprint));
            em.SetComponentData(e, new PlacedBlueprint { Id = id, Key = Long(key), Version = Short(version) });
            DynamicBuffer<PlacedBlueprintUnit> buffer = em.AddBuffer<PlacedBlueprintUnit>(e);
            foreach ((string unit, int assetId) in units) buffer.Add(new PlacedBlueprintUnit { Unit = Short(unit), AssetId = assetId });
            r.NextId = id + 1;
            r.Version++;
            em.SetComponentData(reg, r);
            return id;
        }

        static Record Read(EntityManager em, Entity e)
        {
            PlacedBlueprint b = em.GetComponentData<PlacedBlueprint>(e);
            var record = new Record { Id = b.Id, Key = b.Key.ToString(), Version = b.Version.ToString() };
            if (em.HasBuffer<PlacedBlueprintUnit>(e))
            {
                DynamicBuffer<PlacedBlueprintUnit> buffer = em.GetBuffer<PlacedBlueprintUnit>(e, isReadOnly: true);
                for (int i = 0; i < buffer.Length; i++) record.Units.Add((buffer[i].Unit.ToString(), buffer[i].AssetId));
            }

            return record;
        }

        /// <summary>Every placed blueprint, by number.</summary>
        public static List<Record> All(EntityManager em)
        {
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<PlacedBlueprint>());
            using NativeArray<Entity> entities = q.ToEntityArray(Allocator.Temp);
            var list = new List<Record>(entities.Length);
            foreach (Entity e in entities) list.Add(Read(em, e));
            list.Sort((a, b) => a.Id.CompareTo(b.Id));
            return list;
        }

        /// <summary>The placed blueprint with this number, or null.</summary>
        public static Record Find(EntityManager em, int id)
        {
            foreach (Record r in All(em))
            {
                if (r.Id == id) return r;
            }

            return null;
        }

        /// <summary>The placed blueprint a placed asset is a unit of, or null when it stands by itself.</summary>
        public static Record OfAsset(EntityManager em, int assetId)
        {
            foreach (Record r in All(em))
            {
                if (r.Holds(assetId)) return r;
            }

            return null;
        }

        /// <summary>
        /// The ids of the placed assets that go only with their whole: every unit of a placed blueprint in several pieces.
        /// A landmark in one piece is not among them (<see cref="Record.OnePiece"/>), but with <paramref name="onePiece"/>.
        /// </summary>
        public static HashSet<int> UnitIds(EntityManager em, bool onePiece = false)
        {
            var ids = new HashSet<int>();
            if (!onePiece)
            {
                foreach (Record r in All(em))
                {
                    if (r.OnePiece) continue;
                    foreach ((string _, int id) in r.Units) ids.Add(id);
                }

                return ids;
            }

            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<PlacedBlueprintUnit>());
            using NativeArray<Entity> entities = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in entities)
            {
                DynamicBuffer<PlacedBlueprintUnit> buffer = em.GetBuffer<PlacedBlueprintUnit>(e, isReadOnly: true);
                for (int i = 0; i < buffer.Length; i++) ids.Add(buffer[i].AssetId);
            }

            return ids;
        }

        /// <summary>Whether a blueprint with this key already stands in the city.</summary>
        public static bool IsOnMap(EntityManager em, string key)
        {
            foreach (Record r in All(em))
            {
                if (r.Key == key) return true;
            }

            return false;
        }

        /// <summary>
        /// Takes placed assets that are gone out of the records (<see cref="PlacedAssets"/> calls it as it removes them),
        /// and a record with them when none of its units is left. Returns how many records went.
        /// </summary>
        public static int Forget(EntityManager em, ICollection<int> assetIds)
        {
            if (assetIds == null || assetIds.Count == 0) return 0;
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<PlacedBlueprint>());
            if (q.IsEmptyIgnoreFilter) return 0;
            using NativeArray<Entity> entities = q.ToEntityArray(Allocator.Temp);
            int gone = 0;
            bool changed = false;
            foreach (Entity e in entities)
            {
                bool empty = true;
                if (em.HasBuffer<PlacedBlueprintUnit>(e))
                {
                    DynamicBuffer<PlacedBlueprintUnit> buffer = em.GetBuffer<PlacedBlueprintUnit>(e);
                    for (int i = buffer.Length - 1; i >= 0; i--)
                    {
                        if (!assetIds.Contains(buffer[i].AssetId)) continue;
                        buffer.RemoveAt(i);
                        changed = true;
                    }

                    empty = buffer.Length == 0;
                }

                if (!empty) continue;
                em.DestroyEntity(e);
                changed = true;
                gone++;
            }

            if (changed) Bump(em);
            return gone;
        }

        /// <summary>Forgets every placed blueprint (the assets themselves are the caller's).</summary>
        public static void Clear(EntityManager em)
        {
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<PlacedBlueprint>());
            if (q.IsEmptyIgnoreFilter) return;
            em.DestroyEntity(q);
            Bump(em);
        }

        /// <summary>
        /// Groups the loose pieces of a city into the blueprints they are units of (decision 27 of #1590: a save from
        /// before a landmark became one blueprint holds its pieces as separate assets). A located blueprint of the loaded
        /// packages is taken as standing when the map is a real one and every unit it would have here stands, once,
        /// within <see cref="GroupWithin"/> of its place, and belongs to no blueprint yet. Nothing moves; the pieces are
        /// only remembered as one. Returns how many blueprints were grouped; their names go to
        /// <paramref name="said"/>.
        /// </summary>
        public static int GroupLoose(EntityManager em, List<string> said = null)
        {
            BlueprintCatalog blueprints = BlueprintCatalog.Current;
            AssetCatalog assets = AssetCatalog.Current;
            if (blueprints == null || assets == null || !MapSession.HasMap) return 0;
            MapDefinition d = MapSession.Current.Definition;
            if (!d.IsGeographic) return 0;
            List<PlacedAsset> placed = PlacedAssets.All(em);
            if (placed.Count == 0) return 0;
            HashSet<int> taken = UnitIds(em, onePiece: true);
            int grouped = 0;
            foreach (BlueprintEntry entry in blueprints.Entries)
            {
                Blueprint b = entry.Blueprint;
                if (b == null || !b.StandsOnRealMaps || !KeyFits(entry.Key) || IsOnMap(em, entry.Key)) continue;
                List<UnitPlace> places = b.UnitsOnMap(assets, d.CentreLatitude, d.CentreLongitude, d.Width, d.Length, out _, out _);
                if (places == null) continue;
                var units = new List<(string, int)>();
                foreach (UnitPlace place in places)
                {
                    int found = 0;
                    var at = new float2((float)place.X, (float)place.Z);
                    foreach (PlacedAsset a in placed)
                    {
                        if (a.AssetKey != place.Asset.Key || taken.Contains(a.Id) || math.distance(a.Position, at) > GroupWithin) continue;
                        found = found == 0 ? a.Id : -1; // two at one place: not a bridge anyone built once
                    }

                    if (found <= 0) break;
                    units.Add((place.Id, found));
                }

                if (units.Count != places.Count) continue;
                if (Add(em, entry.Key, entry.PackageVersion, units) == 0) continue;
                foreach ((string _, int id) in units) taken.Add(id);
                said?.Add(entry.Blueprint.Name);
                grouped++;
            }

            return grouped;
        }
    }

    /// <summary>
    /// Saves the placed blueprints (section <c>blueprints.placed</c>, docs/SAVES.md): each one's number, key, package
    /// version and units (name in the file and placed asset). Read after the placed assets. A save from before the
    /// section has its landmarks' loose pieces grouped (<see cref="PlacedBlueprints.GroupLoose"/>).
    /// </summary>
    [SaveSection]
    public sealed class PlacedBlueprintSaveSection : SaveSection
    {
        public override string Id => "blueprints.placed";
        public override int Version => 1;
        public override int Order => 122;
        public override ComponentType[] OwnedComponents => new[] { ComponentType.ReadOnly<PlacedBlueprint>() };

        public override void Write(SaveWriter w)
        {
            BinaryWriter o = w.Out;
            EntityManager em = w.EntityManager;
            using EntityQuery reg = em.CreateEntityQuery(typeof(PlacedBlueprintRegistry));
            o.Write(reg.TryGetSingleton(out PlacedBlueprintRegistry r) ? math.max(1, r.NextId) : 1);
            List<Entity> owned = w.Owned(ComponentType.ReadOnly<PlacedBlueprint>());
            o.Write(owned.Count);
            foreach (Entity e in owned)
            {
                PlacedBlueprint b = em.GetComponentData<PlacedBlueprint>(e);
                w.WriteOwned(e);
                o.Write(b.Id);
                o.Write(b.Key.ToString());
                o.Write(b.Version.ToString());
                int count = em.HasBuffer<PlacedBlueprintUnit>(e) ? math.min(em.GetBuffer<PlacedBlueprintUnit>(e, isReadOnly: true).Length, PlacedBlueprints.MaxUnits) : 0;
                o.Write(count);
                for (int i = 0; i < count; i++)
                {
                    PlacedBlueprintUnit u = em.GetBuffer<PlacedBlueprintUnit>(e, isReadOnly: true)[i];
                    o.Write(u.Unit.ToString());
                    o.Write(u.AssetId);
                }
            }
        }

        public override void Read(SaveReader r)
        {
            BinaryReader i = r.In;
            EntityManager em = r.EntityManager;
            int nextId = i.ReadInt32();
            int count = BoundedRead.Count(i, 16, what: "placed blueprints");
            var standing = new HashSet<int>();
            foreach (PlacedAsset a in PlacedAssets.All(em)) standing.Add(a.Id);
            int highest = 0;
            for (int k = 0; k < count; k++)
            {
                Entity e = r.ReadEntity();
                int id = i.ReadInt32();
                string key = BoundedRead.String(i, 1024);
                string version = BoundedRead.String(i, 256);
                int units = BoundedRead.Count(i, 5, PlacedBlueprints.MaxUnits, "a placed blueprint's units");
                var kept = new List<(string, int)>();
                for (int u = 0; u < units; u++)
                {
                    string unit = BoundedRead.String(i, 256);
                    int assetId = i.ReadInt32();
                    // A unit whose asset the save does not hold is dropped: a record never names what does not stand.
                    if (standing.Contains(assetId)) kept.Add((unit, assetId));
                }

                if (id <= 0 || !PlacedBlueprints.KeyFits(key) || kept.Count == 0)
                {
                    r.Warnings.Add($"placed blueprint '{key}' is left out: it has no number, no key or no unit standing");
                    if (e != Entity.Null) em.DestroyEntity(e);
                    continue;
                }

                if (e == Entity.Null) e = em.CreateEntity();
                em.AddComponentData(e, new PlacedBlueprint { Id = id, Key = PlacedBlueprints.Long(key), Version = PlacedBlueprints.Short(version) });
                DynamicBuffer<PlacedBlueprintUnit> buffer = em.AddBuffer<PlacedBlueprintUnit>(e);
                foreach ((string unit, int assetId) in kept) buffer.Add(new PlacedBlueprintUnit { Unit = PlacedBlueprints.Short(unit), AssetId = assetId });

                highest = math.max(highest, id);
            }

            SetNext(em, math.max(nextId, highest + 1));
        }

        /// <summary>A save from before placed blueprints: none is remembered, and a landmark's loose pieces are grouped.</summary>
        public override void ReadMissing(SaveReader r)
        {
            SetNext(r.EntityManager, 1);
            var said = new List<string>();
            PlacedBlueprints.GroupLoose(r.EntityManager, said);
        }

        static void SetNext(EntityManager em, int nextId)
        {
            using EntityQuery q = em.CreateEntityQuery(typeof(PlacedBlueprintRegistry));
            Entity e = q.TryGetSingletonEntity<PlacedBlueprintRegistry>(out Entity found) ? found : em.CreateEntity(typeof(PlacedBlueprintRegistry));
            PlacedBlueprintRegistry reg = em.GetComponentData<PlacedBlueprintRegistry>(e);
            reg.NextId = math.max(1, nextId);
            reg.Version++;
            em.SetComponentData(e, reg);
        }
    }
}
