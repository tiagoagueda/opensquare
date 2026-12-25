using System.Collections.Generic;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Transit;
using Unity.Collections;
using Unity.Entities;
using OpenSquare.Core.Saving;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Stations
{
    /// <summary>
    /// Makes, joins and removes platforms, stations and parts (#1388), and keeps platforms on their track through track
    /// edits (split: <see cref="CarryOverSplit"/>; join: <see cref="CarryOverTo"/>; a segment removed:
    /// <see cref="SegmentGone"/>). Plain changes with no price and no undo: commands (<c>DrawPlatformCommand</c>,
    /// <c>RemovePlatformCommand</c>, the tool lane's and the parts lane's) check first with
    /// <see cref="StationQueries.Check"/> and call these. Stations (A2): each platform starts as its own; one drawn
    /// within the merge distance of another (50 m, <see cref="PlatformRules.MergeDistance"/>), or linked to it by a
    /// joining part (<see cref="StationPartKinds.Joins"/>), merges their stations into the one with the lower number.
    /// A station left with no platforms goes, with its parts.
    /// </summary>
    public static class StationEditor
    {
        // ---- stations -------------------------------------------------------------------------------------------

        /// <summary>The number the next station gets: one more than the highest.</summary>
        public static int NextNumber(EntityManager em)
        {
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<Station>());
            using NativeArray<Station> all = q.ToComponentDataArray<Station>(Allocator.Temp);
            int highest = 0;
            foreach (Station s in all) highest = math.max(highest, s.Number);
            return highest + 1;
        }

        /// <summary>A new, empty station, with a persistent id unless <paramref name="assignId"/> is false (while a save loads: the id counter is not restored yet, and the next save gives it one).</summary>
        public static Entity CreateStation(EntityManager em, string name = null, Entity facility = default, bool assignId = true)
        {
            Entity e = em.CreateEntity();
            var station = new Station { Number = NextNumber(em), Facility = facility };
            if (!string.IsNullOrEmpty(name)) station.Name = new FixedString128Bytes(Clip(name));
            em.AddComponentData(e, station);
            em.AddBuffer<StationLineFare>(e);
            if (assignId) PersistentIds.Assign(em, e);
            return e;
        }

        /// <summary>Renames a station (empty takes the name off).</summary>
        public static void Rename(EntityManager em, Entity station, string name)
        {
            Station s = em.GetComponentData<Station>(station);
            s.Name = new FixedString128Bytes(Clip(Core.Roads.StreetNames.Clean(name ?? string.Empty)));
            em.SetComponentData(station, s);
        }

        /// <summary>A name cut to what the station keeps (120 bytes of UTF-8, never inside a character).</summary>
        static string Clip(string name)
        {
            while (System.Text.Encoding.UTF8.GetByteCount(name) > 120) name = name.Substring(0, name.Length - 1);
            if (name.Length > 0 && char.IsHighSurrogate(name[name.Length - 1])) name = name.Substring(0, name.Length - 1);
            return name;
        }

        /// <summary>
        /// Merges two stations into the one with the lower number (A2): the other's platforms and parts move to it, its
        /// name is kept when the survivor has none, its lines' fare modes join the survivor's; the other goes. Returns the survivor.
        /// </summary>
        public static Entity Merge(EntityManager em, Entity a, Entity b)
        {
            if (a == Entity.Null || !em.Exists(a)) return b;
            if (b == Entity.Null || !em.Exists(b) || a == b) return a;
            Station sa = em.GetComponentData<Station>(a), sb = em.GetComponentData<Station>(b);
            Entity keep = sa.Number <= sb.Number ? a : b, gone = keep == a ? b : a;
            Station kept = keep == a ? sa : sb, other = keep == a ? sb : sa;
            if (kept.Name.Length == 0 && other.Name.Length > 0) kept.Name = other.Name;
            if (kept.Facility == Entity.Null) kept.Facility = other.Facility;
            kept.KindMask |= other.KindMask;
            em.SetComponentData(keep, kept);

            foreach (Entity p in StationQueries.PlatformsOf(em, gone))
            {
                Platform data = em.GetComponentData<Platform>(p);
                data.Station = keep;
                em.SetComponentData(p, data);
            }

            foreach (Entity part in StationQueries.PartsOf(em, gone))
            {
                StationPart data = em.GetComponentData<StationPart>(part);
                data.Station = keep;
                em.SetComponentData(part, data);
            }

            if (em.HasBuffer<StationLineFare>(gone))
            {
                var moved = new List<StationLineFare>();
                foreach (StationLineFare f in em.GetBuffer<StationLineFare>(gone, true)) moved.Add(f);
                DynamicBuffer<StationLineFare> into = em.HasBuffer<StationLineFare>(keep) ? em.GetBuffer<StationLineFare>(keep) : em.AddBuffer<StationLineFare>(keep);
                foreach (StationLineFare f in moved)
                {
                    bool has = false;
                    for (int i = 0; i < into.Length; i++) has |= into[i].Line == f.Line;
                    if (!has) into.Add(f);
                }
            }

            em.DestroyEntity(gone);
            return keep;
        }

        /// <summary>Merges every station of the list into one (the lowest number); returns it, or null for an empty list.</summary>
        public static Entity MergeAll(EntityManager em, IReadOnlyList<Entity> stations)
        {
            Entity keep = Entity.Null;
            foreach (Entity s in stations) keep = keep == Entity.Null ? s : Merge(em, keep, s);
            return keep;
        }

        /// <summary>Sets a station's kinds from its platforms.</summary>
        public static void RefreshKinds(EntityManager em, Entity station)
        {
            if (station == Entity.Null || !em.Exists(station)) return;
            StationKindSet kinds = StationKindSet.None;
            foreach (Entity p in StationQueries.PlatformsOf(em, station)) kinds = kinds.With(em.GetComponentData<Platform>(p).Kind);
            Station s = em.GetComponentData<Station>(station);
            s.KindMask = kinds.Mask;
            em.SetComponentData(station, s);
        }

        /// <summary>A station with no platforms left goes, with its parts.</summary>
        public static void RemoveStationIfEmpty(EntityManager em, Entity station)
        {
            if (station == Entity.Null || !em.Exists(station) || !em.HasComponent<Station>(station)) return;
            if (StationQueries.PlatformsOf(em, station).Count > 0)
            {
                RefreshKinds(em, station);
                return;
            }

            foreach (Entity part in StationQueries.PartsOf(em, station)) em.DestroyEntity(part);
            em.DestroyEntity(station);
        }

        /// <summary>The way a line's riders pay at a station (B4); <see cref="StationFare.Unset"/> takes it off.</summary>
        public static void SetFare(EntityManager em, Entity station, Entity line, StationFare mode)
        {
            DynamicBuffer<StationLineFare> fares = em.HasBuffer<StationLineFare>(station) ? em.GetBuffer<StationLineFare>(station) : em.AddBuffer<StationLineFare>(station);
            for (int i = fares.Length - 1; i >= 0; i--)
            {
                if (fares[i].Line == line) fares.RemoveAt(i);
            }

            if (mode != StationFare.Unset) fares.Add(new StationLineFare { Line = line, Mode = mode });
        }

        // ---- platforms ------------------------------------------------------------------------------------------

        /// <summary>
        /// A new platform beside <paramref name="segment"/> (checked by the caller), in <paramref name="station"/> or in a
        /// station of its own; with <paramref name="merge"/> the stations with a platform within the merge distance join
        /// its station (A2). Returns the platform.
        /// </summary>
        public static Entity CreatePlatform(EntityManager em, Entity segment, float from, float to, int side, float width, PlatformKind kind,
            in PlatformOptions options = default, long costCents = 0, Entity station = default, bool merge = true)
        {
            var platform = new Platform
            {
                Segment = segment,
                From = math.min(from, to),
                To = math.max(from, to),
                Side = (sbyte)(side < 0 ? -1 : 1),
                Kind = kind,
                Width = width,
                EndWidth = options.EndWidth > 0f ? math.min(options.EndWidth, width) : 0f,
                HeightMm = (ushort)math.clamp(options.HeightMm, 0, ushort.MaxValue),
                Flags = (options.Exempt ? PlatformFlags.Exempt : PlatformFlags.None) | (options.Legacy ? PlatformFlags.Legacy : PlatformFlags.None),
                CostCents = costCents,
            };

            if (station == Entity.Null || !em.Exists(station)) station = CreateStation(em);
            platform.Station = station;
            Entity e = em.CreateEntity();
            em.AddComponentData(e, platform);
            PersistentIds.Assign(em, e);

            if (merge)
            {
                List<Entity> near = StationQueries.StationsNear(em, StationQueries.Outline(em, e), PlatformRules.Current.MergeDistance, e);
                if (near.Count > 0)
                {
                    near.Add(station);
                    station = MergeAll(em, near);
                }
            }

            RefreshKinds(em, station);
            StationBoxes.Fit(em, e);   // #1390: a platform on tunnel track brings its box
            Changed(em);
            return e;
        }

        /// <summary>
        /// A new island platform (#1397; checked and priced by the caller): two faces, one beside each track, each half the
        /// island wide, in one station (the near face's, merged as any platform is, A2), naming each other
        /// (<see cref="Platform.Island"/>). The near face carries the cost. Returns the near face.
        /// </summary>
        public static Entity CreateIsland(EntityManager em, Entity nearSegment, float nearFrom, float nearTo, int nearSide,
            Entity farSegment, float farFrom, float farTo, int farSide, float faceWidth, PlatformKind kind, in PlatformOptions options = default, long costCents = 0)
        {
            PlatformOptions face = options;
            face.Island = true;
            Entity near = CreatePlatform(em, nearSegment, nearFrom, nearTo, nearSide, faceWidth, kind, face, costCents);
            Entity station = em.GetComponentData<Platform>(near).Station;
            Entity far = CreatePlatform(em, farSegment, farFrom, farTo, farSide, faceWidth, kind, face, 0, station);
            IslandFaces.Link(em, near, far);
            Changed(em);
            return near;
        }

        /// <summary>
        /// Puts an island's face (#1397, resizing; checked by the caller) beside <paramref name="segment"/> from
        /// <paramref name="from"/> to <paramref name="to"/> on <paramref name="side"/>, <paramref name="width"/> wide (half
        /// the island), <paramref name="made"/> saying how its track came to be there. A null segment takes it off its track
        /// while the track under it is laid again, so the track's removal leaves it (<see cref="SegmentGone"/>).
        /// </summary>
        public static void PlaceFace(EntityManager em, Entity platform, Entity segment, float from, float to, int side, float width, byte made)
        {
            Platform p = em.GetComponentData<Platform>(platform);
            p.Segment = segment;
            p.From = math.min(from, to);
            p.To = math.max(from, to);
            p.Side = (sbyte)(side < 0 ? -1 : 1);
            p.Width = width;
            p.EndWidth = 0f;
            p.IslandMade = made;
            em.SetComponentData(platform, p);
            if (segment != Entity.Null) StationBoxes.Fit(em, platform);
            Changed(em);
        }

        /// <summary>Moves or reshapes a platform (the tool's resize; checked by the caller).</summary>
        public static void Reshape(EntityManager em, Entity platform, float from, float to, float width, float endWidth)
        {
            Platform p = em.GetComponentData<Platform>(platform);
            p.From = math.min(from, to);
            p.To = math.max(from, to);
            p.Width = width;
            p.EndWidth = endWidth > 0f ? math.min(endWidth, width) : 0f;
            em.SetComponentData(platform, p);
            StationBoxes.Fit(em, platform);   // #1390
            Changed(em);
        }

        /// <summary>
        /// Removes a platform: the parts standing on or along it go, links to it from other parts are cut, and its
        /// station goes when it has no platform left.
        /// </summary>
        public static void RemovePlatform(EntityManager em, Entity platform)
        {
            if (platform == Entity.Null || !em.Exists(platform) || !em.HasComponent<Platform>(platform)) return;
            Entity station = em.GetComponentData<Platform>(platform).Station;
            // An island goes whole (#1397): its other face too.
            Entity otherFace = IslandFaces.Other(em, platform);
            if (otherFace != Entity.Null)
            {
                Platform o = em.GetComponentData<Platform>(otherFace);
                o.Island = Entity.Null;
                em.SetComponentData(otherFace, o);
                RemovePlatform(em, otherFace);
            }

            foreach (Entity part in AllParts(em))
            {
                if (em.GetComponentData<StationPart>(part).Platform == platform)
                {
                    RemovePart(em, part);
                }
                else
                {
                    Unlink(em, part, platform);
                }
            }

            em.DestroyEntity(platform);
            RemoveStationIfEmpty(em, station);
            Changed(em);
        }

        // ---- parts ---------------------------------------------------------------------------------------------

        /// <summary>
        /// A new part (checked and priced by the caller), linking <paramref name="links"/> (platforms or parts). Its station is
        /// <see cref="StationPart.Station"/>, else that of its platform or of its first link; a joining part merges the
        /// stations of everything it links (A2). Returns the part.
        /// </summary>
        public static Entity AddPart(EntityManager em, StationPart part, IReadOnlyList<Entity> links = null)
        {
            Entity station = part.Station;
            if (station == Entity.Null || !em.Exists(station)) station = StationQueries.StationOf(em, part.Platform);
            if (station == Entity.Null && links != null)
            {
                foreach (Entity l in links)
                {
                    station = StationQueries.StationOf(em, l);
                    if (station != Entity.Null) break;
                }
            }

            if (station == Entity.Null) station = CreateStation(em);
            part.Station = station;
            Entity e = em.CreateEntity();
            em.AddComponentData(e, part);
            PersistentIds.Assign(em, e);
            DynamicBuffer<StationPartLink> buffer = em.AddBuffer<StationPartLink>(e);
            if (links != null)
            {
                foreach (Entity l in links)
                {
                    if (l != Entity.Null && l != e) buffer.Add(new StationPartLink { Target = l });
                }

                if (StationPartKinds.Joins(part.Kind)) JoinStationsOf(em, e);
            }

            Changed(em);
            return e;
        }

        /// <summary>Links a part to a platform or another part; a joining part merges their stations (A2).</summary>
        public static void Link(EntityManager em, Entity part, Entity target)
        {
            if (part == Entity.Null || target == Entity.Null || part == target) return;
            DynamicBuffer<StationPartLink> buffer = em.HasBuffer<StationPartLink>(part) ? em.GetBuffer<StationPartLink>(part) : em.AddBuffer<StationPartLink>(part);
            for (int i = 0; i < buffer.Length; i++)
            {
                if (buffer[i].Target == target) return;
            }

            buffer.Add(new StationPartLink { Target = target });
            if (StationPartKinds.Joins(em.GetComponentData<StationPart>(part).Kind)) JoinStationsOf(em, part);
            Changed(em);
        }

        /// <summary>Removes a part and every link to it.</summary>
        public static void RemovePart(EntityManager em, Entity part)
        {
            if (part == Entity.Null || !em.Exists(part)) return;
            foreach (Entity other in AllParts(em))
            {
                if (other != part) Unlink(em, other, part);
            }

            em.DestroyEntity(part);
            Changed(em);
        }

        /// <summary>
        /// A platform or part came, went, moved or was linked (#1391, #1390): the lines and the journey planner are built
        /// again, so the stations' walk graphs, their access marks and whether they are open follow.
        /// </summary>
        static void Changed(EntityManager em) => OpenSquare.Simulation.Transport.TransportEditor.Bump(em);

        /// <summary>What a part links, in order.</summary>
        public static List<Entity> LinksOf(EntityManager em, Entity part)
        {
            var list = new List<Entity>();
            if (!em.HasBuffer<StationPartLink>(part)) return list;
            foreach (StationPartLink l in em.GetBuffer<StationPartLink>(part, true)) list.Add(l.Target);
            return list;
        }

        static void Unlink(EntityManager em, Entity part, Entity target)
        {
            if (!em.HasBuffer<StationPartLink>(part)) return;
            DynamicBuffer<StationPartLink> buffer = em.GetBuffer<StationPartLink>(part);
            for (int i = buffer.Length - 1; i >= 0; i--)
            {
                if (buffer[i].Target == target) buffer.RemoveAt(i);
            }
        }

        static void JoinStationsOf(EntityManager em, Entity part)
        {
            var stations = new List<Entity> { em.GetComponentData<StationPart>(part).Station };
            foreach (Entity l in LinksOf(em, part))
            {
                Entity s = StationQueries.StationOf(em, l);
                if (s != Entity.Null && !stations.Contains(s)) stations.Add(s);
            }

            if (stations.Count > 1) MergeAll(em, stations);
        }

        static List<Entity> AllParts(EntityManager em)
        {
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<StationPart>());
            using NativeArray<Entity> all = q.ToEntityArray(Allocator.Temp);
            var list = new List<Entity>(all.Length);
            foreach (Entity e in all) list.Add(e);
            return list;
        }

        // ---- track edits ----------------------------------------------------------------------------------------

        /// <summary>A platform taken off a segment that is being rebuilt, with its stretch on that segment.</summary>
        public struct Taken
        {
            public Entity Platform;
            public float From, To;
        }

        /// <summary>
        /// Takes the platforms (and their along-platform parts' stretches) off a segment about to be removed and rebuilt
        /// (a split or a join), so <see cref="SegmentGone"/> leaves them; give them to the new pieces with
        /// <see cref="CarryOverSplit"/>, <see cref="CarryOverJoin"/> or <see cref="CarryOverTo"/>. Empty (and free) in a city without platforms.
        /// </summary>
        public static List<Taken> TakeFrom(EntityManager em, Entity segment)
        {
            var taken = new List<Taken>();
            if (!StationQueries.Any(em)) return taken;
            foreach (Entity p in StationQueries.PlatformsOn(em, segment))
            {
                Platform data = em.GetComponentData<Platform>(p);
                taken.Add(new Taken { Platform = p, From = data.From, To = data.To });
                data.Segment = Entity.Null;
                em.SetComponentData(p, data);
            }

            return taken;
        }

        /// <summary>
        /// Puts taken platforms on the pieces of a segment split <paramref name="at"/> metres from its start
        /// (<see cref="PlatformSpans.Split"/>), with their along-platform parts. A platform the cut ran through (only a cut
        /// no guard covers) keeps its longer part.
        /// </summary>
        public static void CarryOverSplit(EntityManager em, List<Taken> taken, float at, float oldLength, Entity left, float leftLength, Entity right, float rightLength)
        {
            if (taken == null) return;
            foreach (Taken t in taken)
            {
                if (!em.Exists(t.Platform)) continue;
                SplitSpan span = PlatformSpans.Split(t.From, t.To, at, oldLength, leftLength, rightLength);
                Platform p = em.GetComponentData<Platform>(t.Platform);
                p.Segment = span.OnLeft ? left : right;
                p.From = span.From;
                p.To = span.To;
                em.SetComponentData(t.Platform, p);
                foreach (Entity part in AlongParts(em, t.Platform))
                {
                    StationPart sp = em.GetComponentData<StationPart>(part);
                    SplitSpan ps = PlatformSpans.Split(sp.From, sp.To, at, oldLength, leftLength, rightLength);
                    sp.From = ps.OnLeft == span.OnLeft ? math.clamp(ps.From, p.From, p.To) : p.From;
                    sp.To = ps.OnLeft == span.OnLeft ? math.clamp(ps.To, p.From, p.To) : p.From;
                    em.SetComponentData(part, sp);
                }

                StationBoxes.Fit(em, t.Platform);   // #1390
            }
        }

        /// <summary>
        /// Puts the platforms taken off two segments onto the one they were joined into: <paramref name="firstLength"/> of
        /// the first (run backwards when <paramref name="firstReversed"/>) then the second (<see cref="PlatformSpans.Join"/>).
        /// A platform whose piece ran backwards changes side.
        /// </summary>
        public static void CarryOverJoin(EntityManager em, List<Taken> fromFirst, List<Taken> fromSecond, Entity joined,
            bool firstReversed, bool secondReversed, float firstLength, float secondLength, float joinedLength)
        {
            void Carry(List<Taken> taken, bool onFirst)
            {
                if (taken == null) return;
                foreach (Taken t in taken)
                {
                    if (!em.Exists(t.Platform)) continue;
                    Platform p = em.GetComponentData<Platform>(t.Platform);
                    int side = p.Side;
                    float2 span = PlatformSpans.Join(t.From, t.To, onFirst, firstReversed, secondReversed, firstLength, secondLength, joinedLength, ref side);
                    p.Segment = joined;
                    p.From = span.x;
                    p.To = span.y;
                    p.Side = (sbyte)side;
                    em.SetComponentData(t.Platform, p);
                    foreach (Entity part in AlongParts(em, t.Platform))
                    {
                        StationPart sp = em.GetComponentData<StationPart>(part);
                        int ignored = 1;
                        float2 ps = PlatformSpans.Join(sp.From, sp.To, onFirst, firstReversed, secondReversed, firstLength, secondLength, joinedLength, ref ignored);
                        sp.From = ps.x;
                        sp.To = ps.y;
                        em.SetComponentData(part, sp);
                    }

                    StationBoxes.Fit(em, t.Platform);   // #1390
                }
            }

            Carry(fromFirst, true);
            Carry(fromSecond, false);
        }

        /// <summary>
        /// Puts the platforms taken off <paramref name="old"/>, track laid again, onto what was laid in its place (#1553):
        /// several pieces joined into one segment, or one moved to a new line. Each goes to the piece nearest its middle, its
        /// stretch and its parts' seen on it (<see cref="PlatformSpans.Onto"/>), and changes side where that piece runs the
        /// other way. A platform with no piece left goes, as when its track does.
        /// </summary>
        public static void CarryOverTo(EntityManager em, List<Taken> taken, in Bezier3 old, IReadOnlyList<Entity> laid)
        {
            if (taken == null || taken.Count == 0) return;
            var arc = new ArcLength(old);
            foreach (Taken t in taken)
            {
                if (!em.Exists(t.Platform)) continue;
                Entity on = NearestOf(em, laid, old.Position(arc.TAt((t.From + t.To) * 0.5f)));
                if (on == Entity.Null)
                {
                    RemovePlatform(em, t.Platform);
                    continue;
                }

                Bezier3 curve = em.GetComponentData<RoadSegment>(on).Curve;
                float2 span = PlatformSpans.Onto(old, t.From, t.To, curve, out bool reversed);
                Platform p = em.GetComponentData<Platform>(t.Platform);
                p.Segment = on;
                p.From = span.x;
                p.To = span.y;
                if (reversed) p.Side = (sbyte)-p.Side;
                em.SetComponentData(t.Platform, p);
                foreach (Entity part in AlongParts(em, t.Platform))
                {
                    StationPart sp = em.GetComponentData<StationPart>(part);
                    float2 ps = PlatformSpans.Onto(old, sp.From, sp.To, curve, out _);
                    sp.From = math.clamp(ps.x, p.From, p.To);
                    sp.To = math.clamp(ps.y, p.From, p.To);
                    em.SetComponentData(part, sp);
                }

                StationBoxes.Fit(em, t.Platform);   // #1390
            }

            Changed(em);
        }

        /// <summary>The segment of <paramref name="segments"/> whose line passes nearest <paramref name="p"/>, the first of two as near; null when none is left.</summary>
        internal static Entity NearestOf(EntityManager em, IReadOnlyList<Entity> segments, float3 p)
        {
            Entity best = Entity.Null;
            float nearest = float.PositiveInfinity;
            foreach (Entity e in segments)
            {
                if (e == Entity.Null || !em.Exists(e) || !em.HasComponent<RoadSegment>(e)) continue;
                float d = em.GetComponentData<RoadSegment>(e).Curve.DistanceXZ(p);
                if (d >= nearest) continue;
                nearest = d;
                best = e;
            }

            return best;
        }

        /// <summary>A segment removed: the platforms still beside it go (the guards refuse this for an edit the player makes).</summary>
        public static void SegmentGone(EntityManager em, Entity segment)
        {
            if (segment == Entity.Null || !StationQueries.Any(em)) return;
            foreach (Entity p in StationQueries.PlatformsOn(em, segment)) RemovePlatform(em, p);
        }

        static List<Entity> AlongParts(EntityManager em, Entity platform)
        {
            var list = new List<Entity>();
            foreach (Entity part in AllParts(em))
            {
                StationPart sp = em.GetComponentData<StationPart>(part);
                if (sp.Platform == platform && StationPartKinds.IsAlongPlatform(sp.Kind)) list.Add(part);
            }

            return list;
        }
    }
}
