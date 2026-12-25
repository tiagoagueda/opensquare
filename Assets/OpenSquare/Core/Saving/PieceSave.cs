using System.Collections.Generic;
using System.IO;
using Unity.Collections;
using Unity.Entities;

namespace OpenSquare.Core.Saving
{
    /// <summary>
    /// A few entities written as their save sections write them, and read back into the running city (#1580): what an undo
    /// needs to bring back something removed exactly as it was, with everything any section keeps of it. The bytes stay
    /// within one build of the game (an undo command's), so they carry no versions. Entities keep their persistent ids.
    /// </summary>
    public static class PieceSave
    {
        /// <summary>Writes <paramref name="only"/> as <paramref name="section"/> saves them (what they refer to by persistent id).</summary>
        public static byte[] Write(EntityManager em, SaveSection section, IEnumerable<Entity> only)
        {
            using var stream = new MemoryStream();
            var writer = new SaveWriter(em, stream, new List<string>()) { Section = section.Id, Only = new HashSet<Entity>(only) };
            section.Write(writer);
            writer.Out.Flush();
            return stream.ToArray();
        }

        /// <summary>Reads what <see cref="Write"/> wrote onto the entities <paramref name="known"/> names; what it does not name is left out.</summary>
        public static void Read(EntityManager em, SaveSection section, byte[] data, IReadOnlyDictionary<ulong, Entity> known)
        {
            using var stream = new MemoryStream(data ?? System.Array.Empty<byte>());
            section.Read(new SaveReader(em, stream, section.Version, known, new List<string>()) { Piece = true });
        }

        /// <summary>Every entity of the city with a persistent id, by it.</summary>
        public static Dictionary<ulong, Entity> Known(EntityManager em)
        {
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<PersistentId>());
            using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
            using NativeArray<PersistentId> ids = query.ToComponentDataArray<PersistentId>(Allocator.Temp);
            var known = new Dictionary<ulong, Entity>(entities.Length);
            for (int i = 0; i < entities.Length; i++) known[ids[i].Value] = entities[i];
            return known;
        }
    }
}
