using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Core.Saving
{
    /// <summary>
    /// Handed to <see cref="SaveSection.Write"/>. Plain values go through
    /// <see cref="Out"/> (a BinaryWriter) or the helpers; entity references
    /// through <see cref="WriteEntity"/>.
    /// </summary>
    public sealed class SaveWriter
    {
        public readonly EntityManager EntityManager;
        public readonly BinaryWriter Out;

        /// <summary>Problems worth telling the player about; the save still goes ahead.</summary>
        public readonly List<string> Warnings;

        /// <summary>The id of the section writing, named in a warning about a dropped reference.</summary>
        internal string Section;

        /// <summary>When set, the only entities <see cref="Owned"/> gives: a few written on their own (<see cref="PieceSave"/>, #1580).</summary>
        internal HashSet<Entity> Only;

        internal SaveWriter(EntityManager em, Stream stream, List<string> warnings)
        {
            EntityManager = em;
            Out = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true);
            Warnings = warnings;
        }

        /// <summary>
        /// Writes a reference to an entity as its persistent id (0 for
        /// <see cref="Entity.Null"/>). An entity that no section owns has no
        /// id and is written as 0, with a warning.
        /// </summary>
        public void WriteEntity(Entity entity)
        {
            ulong id = PersistentIds.Of(EntityManager, entity);
            if (id == 0 && entity != Entity.Null)
            {
                Warnings.Add($"A reference to {entity} was dropped: no save section owns that entity ({Section ?? "?"} writing; {Describe(EntityManager, entity)}).");
            }

            Out.Write(id);
        }

        /// <summary>
        /// Writes a reference that may outlive its entity, as
        /// <see cref="WriteEntity"/> does, but with no warning when the entity
        /// no longer exists: a trip's household that moved away, or whose home
        /// was pulled down, while the trip was on its way. The trip keeps the
        /// household's id beside it, and what reads the trip back checks that id,
        /// so the reference is 0 and nothing is lost. A living entity that no
        /// section owns is still written as 0 with the warning, for that is a
        /// section missing.
        /// </summary>
        public void WriteEntityOrGone(Entity entity)
        {
            if (entity != Entity.Null && !EntityManager.Exists(entity))
            {
                Out.Write(0UL);
                return;
            }

            WriteEntity(entity);
        }

        /// <summary>What an entity is, for a warning: gone, or its components (at most eight).</summary>
        internal static string Describe(EntityManager em, Entity entity)
        {
            if (!em.Exists(entity)) return "it no longer exists";
            using NativeArray<ComponentType> types = em.GetComponentTypes(entity, Allocator.Temp);
            var names = new List<string>();
            for (int i = 0; i < types.Length && i < 8; i++) names.Add(types[i].GetManagedType()?.Name ?? types[i].ToString());
            if (types.Length > 8) names.Add($"and {types.Length - 8} more");
            return "it has " + string.Join(", ", names);
        }

        /// <summary>
        /// Entities that have all of <paramref name="components"/>, sorted by
        /// persistent id: the order to write them in so a city always saves the
        /// same. Every one has an id by the time a section writes.
        /// </summary>
        public List<Entity> Owned(params ComponentType[] components)
        {
            var all = new ComponentType[components.Length + 1];
            Array.Copy(components, all, components.Length);
            all[components.Length] = ComponentType.ReadOnly<PersistentId>();
            using EntityQuery query = EntityManager.CreateEntityQuery(all);
            using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
            using NativeArray<PersistentId> ids = query.ToComponentDataArray<PersistentId>(Allocator.Temp);
            var order = new List<(ulong Id, Entity Entity)>(entities.Length);
            for (int i = 0; i < entities.Length; i++)
            {
                if (Only != null && !Only.Contains(entities[i])) continue;
                order.Add((ids[i].Value, entities[i]));
            }

            order.Sort((a, b) => a.Id.CompareTo(b.Id));
            return order.ConvertAll(o => o.Entity);
        }

        /// <summary>
        /// Writes the persistent id of an entity this section owns, as the key
        /// of its record. Read it back with <see cref="SaveReader.ReadEntity"/>.
        /// </summary>
        public void WriteOwned(Entity entity) => Out.Write(PersistentIds.Of(EntityManager, entity));

        /// <summary>
        /// Writes an unmanaged value as its raw bytes. Quick for plain structs
        /// without <see cref="Entity"/> fields, but the layout of the struct becomes
        /// part of the save: change the struct, bump the section version.
        /// </summary>
        public void WriteRaw<T>(in T value) where T : unmanaged
        {
            T copy = value;
            Out.Write(MemoryMarshal.AsBytes(MemoryMarshal.CreateSpan(ref copy, 1)));
        }

        public void Write(float3 v)
        {
            Out.Write(v.x);
            Out.Write(v.y);
            Out.Write(v.z);
        }

        public void Write(float2 v)
        {
            Out.Write(v.x);
            Out.Write(v.y);
        }

        public void Write(int2 v)
        {
            Out.Write(v.x);
            Out.Write(v.y);
        }

        /// <summary>Writes a string that may be null.</summary>
        public void WriteNullable(string s)
        {
            Out.Write(s != null);
            if (s != null) Out.Write(s);
        }
    }

    /// <summary>
    /// Handed to <see cref="SaveSection.Read"/>. <see cref="Version"/> is the
    /// layout the bytes were written in (after any registered migrations).
    ///
    /// <para>The bytes may be hostile (a joiner loads the save another player
    /// sent): <see cref="In"/> bounds every string and byte block, and every
    /// count that sizes an allocation or a loop must be read with
    /// <see cref="ReadCount"/> (or checked with <see cref="CheckCount"/>).
    /// See docs/SAVES.md "Reading untrusted saves".</para>
    /// </summary>
    public sealed class SaveReader
    {
        public readonly EntityManager EntityManager;
        public readonly BinaryReader In;
        public readonly int Version;

        /// <summary>Problems found while loading; the load still goes ahead.</summary>
        public readonly List<string> Warnings;

        /// <summary>
        /// True when a few entities are read into a city that runs (<see cref="PieceSave"/>), not a whole save into an empty one:
        /// a section then leaves what the city keeps besides its entities as it is.
        /// </summary>
        public bool Piece { get; internal set; }

        readonly IReadOnlyDictionary<ulong, Entity> m_Entities;

        internal SaveReader(EntityManager em, Stream stream, int version, IReadOnlyDictionary<ulong, Entity> entities, List<string> warnings)
        {
            EntityManager = em;
            In = new BoundedBinaryReader(stream ?? new MemoryStream(Array.Empty<byte>()));
            Version = version;
            m_Entities = entities;
            Warnings = warnings;
        }

        /// <summary>True when every byte of the section has been read.</summary>
        public bool AtEnd => In.BaseStream.Position >= In.BaseStream.Length;

        /// <summary>Bytes of the section not read yet.</summary>
        public long Remaining => BoundedRead.Remaining(In);

        /// <summary>
        /// Reads an int32 count of items that each take at least
        /// <paramref name="minBytesEach"/> bytes in what follows; throws
        /// <see cref="InvalidDataException"/> for a negative count, one above
        /// <paramref name="max"/>, or one the bytes left cannot hold.
        /// </summary>
        public int ReadCount(int minBytesEach, int max = BoundedRead.MaxItems, string what = "a list") =>
            BoundedRead.Count(In, minBytesEach, max, what);

        /// <summary>A <see cref="ReadCount"/> for a list of values read with <see cref="ReadRaw{T}"/>.</summary>
        public int ReadRawCount<T>(int max = BoundedRead.MaxItems, string what = "a list") where T : unmanaged =>
            BoundedRead.Count(In, SizeOf<T>(), max, what);

        static int SizeOf<T>() where T : unmanaged
        {
            T value = default;
            return MemoryMarshal.AsBytes(MemoryMarshal.CreateSpan(ref value, 1)).Length;
        }

        /// <summary>Checks a count read some other way, as <see cref="ReadCount"/> does.</summary>
        public void CheckCount(long count, int minBytesEach, int max = BoundedRead.MaxItems, string what = "a list") =>
            BoundedRead.Check(In, count, minBytesEach, max, what);

        /// <summary>
        /// Reads an entity written with <see cref="SaveWriter.WriteEntity"/> or
        /// <see cref="SaveWriter.WriteOwned"/>. The entity already exists (with its
        /// <see cref="PersistentId"/>); add your components to it.
        /// </summary>
        public Entity ReadEntity() => Find(In.ReadUInt64());

        /// <summary>
        /// The entity of a persistent id, for a section that reads its records whole before it uses them; as
        /// <see cref="ReadEntity"/>, <see cref="Entity.Null"/> for 0, and with a warning for one the save does not have.
        /// </summary>
        public Entity Find(ulong id)
        {
            if (id == 0)
            {
                return Entity.Null;
            }

            if (m_Entities.TryGetValue(id, out Entity e))
            {
                return e;
            }

            Warnings.Add($"The save refers to entity {id}, which it does not contain.");
            return Entity.Null;
        }

        public T ReadRaw<T>() where T : unmanaged
        {
            T value = default;
            Span<byte> bytes = MemoryMarshal.AsBytes(MemoryMarshal.CreateSpan(ref value, 1));
            if (In.Read(bytes) != bytes.Length)
            {
                throw new EndOfStreamException();
            }

            return value;
        }

        public float3 ReadFloat3() => new float3(In.ReadSingle(), In.ReadSingle(), In.ReadSingle());
        public float2 ReadFloat2() => new float2(In.ReadSingle(), In.ReadSingle());
        public int2 ReadInt2() => new int2(In.ReadInt32(), In.ReadInt32());
        public string ReadNullable() => In.ReadBoolean() ? In.ReadString() : null;
    }
}
