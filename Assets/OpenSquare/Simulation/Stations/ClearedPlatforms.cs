using System.Collections.Generic;
using System.IO;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Saving;
using OpenSquare.Simulation.Roads;
using Unity.Entities;

namespace OpenSquare.Simulation.Stations
{
    /// <summary>
    /// Drawn platforms taken with their track by the area bulldozer (#1580), kept whole so its undo brings them back as
    /// they were: the track (<see cref="RoadNetworkEditor.WriteTaken"/>), the stations that went with their last platform, the
    /// platforms, the parts on them and between them, and the links other parts had to them, all as the save writes them
    /// and with their persistent ids.
    /// </summary>
    public static class ClearedPlatforms
    {
        static readonly SaveSection s_Stations = new StationSaveSection(), s_Platforms = new PlatformSaveSection(), s_Parts = new StationPartSaveSection();

        // TRANSLATORS: why undoing an area bulldoze that took station platforms is refused: the track they stood beside, which stayed, has been cut or removed since.
        public static readonly string TrackChanged = Translations.Mark("The track the platforms stood beside has changed.");

        /// <summary>Writes <paramref name="platforms"/> and <paramref name="track"/>, all about to be removed.</summary>
        public static byte[] Write(EntityManager em, IReadOnlyCollection<Entity> platforms, IReadOnlyList<Entity> track)
        {
            var going = new HashSet<Entity>(platforms);
            var stations = new List<Entity>();
            var emptied = new HashSet<Entity>();
            foreach (Entity p in platforms)
            {
                Entity station = em.GetComponentData<Platform>(p).Station;
                if (station == Entity.Null || !em.Exists(station) || stations.Contains(station)) continue;
                stations.Add(station);
                if (StationQueries.PlatformsOf(em, station).TrueForAll(going.Contains)) emptied.Add(station);
            }

            var parts = new List<Entity>();
            foreach (Entity station in stations)
            {
                foreach (Entity part in StationQueries.PartsOf(em, station))
                {
                    if (emptied.Contains(station) || going.Contains(em.GetComponentData<StationPart>(part).Platform)) parts.Add(part);
                }
            }

            going.UnionWith(parts);
            var cut = new List<(ulong part, ulong target)>();
            foreach (Entity station in StationQueries.Stations(em))
            {
                foreach (Entity part in StationQueries.PartsOf(em, station))
                {
                    if (going.Contains(part)) continue;
                    foreach (Entity target in StationEditor.LinksOf(em, part))
                    {
                        if (going.Contains(target)) cut.Add((PersistentIds.Of(em, part), PersistentIds.Of(em, target)));
                    }
                }
            }

            using var stream = new MemoryStream();
            using var to = new BinaryWriter(stream);

            // The track that stays: without it a platform has nothing to stand beside.
            var stays = new List<(ulong track, Platform platform)>();
            foreach (Entity p in platforms)
            {
                Platform platform = em.GetComponentData<Platform>(p);
                Entity beside = platform.Segment;
                bool goes = false;
                for (int i = 0; i < track.Count && !goes; i++) goes = track[i] == beside;
                if (!goes) stays.Add((PersistentIds.Of(em, beside), platform));
            }

            to.Write(stays.Count);
            foreach ((ulong id, Platform platform) in stays)
            {
                to.Write(id);
                to.Write(platform.Side);
                to.Write(platform.From);
                to.Write(platform.To);
            }

            RoadNetworkEditor.WriteTaken(em, track, to);
            Put(to, em, s_Stations, stations);
            Put(to, em, s_Platforms, platforms);
            Put(to, em, s_Parts, parts);
            to.Write(cut.Count);
            foreach ((ulong part, ulong target) in cut)
            {
                to.Write(part);
                to.Write(target);
            }

            to.Flush();
            return stream.ToArray();
        }

        /// <summary>
        /// Brings back what <see cref="Write"/> wrote; null when done, else why nothing was (marked for translation).
        /// <paramref name="track"/> gets the segments laid, in the order they were written (null for one that still stood);
        /// <paramref name="platforms"/> how many platforms came back.
        /// </summary>
        public static string PutBack(EntityManager em, byte[] data, List<Entity> track, out int platforms)
        {
            platforms = 0;
            using var stream = new MemoryStream(data);
            using var from = new BinaryReader(stream);
            Dictionary<ulong, Entity> standing = PieceSave.Known(em);
            int stays = from.ReadInt32();
            for (int i = 0; i < stays; i++)
            {
                ulong id = from.ReadUInt64();
                int side = from.ReadSByte();
                float start = from.ReadSingle(), end = from.ReadSingle();
                if (!standing.TryGetValue(id, out Entity beside)) return TrackChanged;
                if (Freight.FreightGuard.PlatformRefusal(em, beside, side, start, end) is string goods) return goods;   // #1363: built there since
            }

            string refusal = RoadNetworkEditor.LayAgain(em, from, track);
            if (refusal != null) return refusal;

            Dictionary<ulong, Entity> known = PieceSave.Known(em);
            Get(from, em, s_Stations, known);
            platforms = Get(from, em, s_Platforms, known);
            Get(from, em, s_Parts, known);
            int cut = from.ReadInt32();
            for (int i = 0; i < cut; i++)
            {
                ulong part = from.ReadUInt64(), target = from.ReadUInt64();
                if (known.TryGetValue(part, out Entity p) && em.HasComponent<StationPart>(p) && known.TryGetValue(target, out Entity t)) StationEditor.Link(em, p, t);
            }

            foreach (Entity station in StationQueries.Stations(em)) StationEditor.RefreshKinds(em, station);
            Transport.TransportEditor.Bump(em);   // the lines and the journeys look at the station again
            return null;
        }

        static void Put(BinaryWriter to, EntityManager em, SaveSection section, IReadOnlyCollection<Entity> entities)
        {
            to.Write(entities.Count);
            foreach (Entity e in entities) to.Write(PersistentIds.Of(em, e));
            byte[] data = PieceSave.Write(em, section, entities);
            to.Write(data.Length);
            to.Write(data);
        }

        /// <summary>Makes the entities written that are gone and reads the section onto them; those still there are left as they are now.</summary>
        static int Get(BinaryReader from, EntityManager em, SaveSection section, Dictionary<ulong, Entity> known)
        {
            int count = from.ReadInt32();
            var still = new Dictionary<ulong, Entity>();
            var made = new List<Entity>();
            for (int i = 0; i < count; i++)
            {
                ulong id = from.ReadUInt64();
                if (known.TryGetValue(id, out Entity there))
                {
                    still[id] = there;
                    known.Remove(id);
                    continue;
                }

                Entity e = em.CreateEntity(typeof(PersistentId));
                em.SetComponentData(e, new PersistentId { Value = id });
                known[id] = e;
                made.Add(e);
            }

            byte[] data = from.ReadBytes(from.ReadInt32());
            if (made.Count > 0) PieceSave.Read(em, section, data, known);
            foreach (KeyValuePair<ulong, Entity> s in still) known[s.Key] = s.Value;

            // What did not fit any more (a platform whose track is not there) leaves nothing behind.
            int back = 0;
            foreach (Entity e in made)
            {
                if (em.HasComponent(e, section.OwnedComponents[0]))
                {
                    back++;
                    continue;
                }

                known.Remove(PersistentIds.Of(em, e));
                em.DestroyEntity(e);
            }

            return back;
        }
    }
}
