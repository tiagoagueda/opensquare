using System.Collections.Generic;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using Unity.Collections;
using Unity.Entities;

namespace OpenSquare.Simulation.Roads
{
    /// <summary>
    /// Reads and sets lane controls (issue #926, <see cref="LaneControlRules"/>): reversible lanes
    /// and roads taken in turns, kept on the road segment (<see cref="LaneControlEntry"/>). A lane
    /// is its segment and its strip index in the segment's cross-section, as lane L's lanes are.
    /// The lane network is built with each reversible lane the way it runs now
    /// (<see cref="WithAppliedDirections"/>), and rebuilt whenever a control or a lane's way
    /// changes (<see cref="Stamp"/>); <see cref="LaneControlSystem"/> runs them.
    /// </summary>
    public static class LaneControlEditor
    {
        /// <summary>A cross-section's strips as the rules read them: kind and drawn way.</summary>
        public static List<(LaneType Type, LaneDirection Direction)> Strips(CrossSection section)
        {
            var strips = new List<(LaneType, LaneDirection)>();
            if (section?.Lanes == null) return strips;
            foreach (LaneSpec lane in section.Lanes) strips.Add((lane.Type, lane.Direction));
            return strips;
        }

        /// <summary>A segment's lane controls; empty for none.</summary>
        public static List<LaneControlEntry> Get(EntityManager em, Entity segment)
        {
            var entries = new List<LaneControlEntry>();
            if (segment == Entity.Null || !em.Exists(segment) || !em.HasBuffer<LaneControlEntry>(segment)) return entries;
            DynamicBuffer<LaneControlEntry> buffer = em.GetBuffer<LaneControlEntry>(segment, isReadOnly: true);
            for (int i = 0; i < buffer.Length; i++) entries.Add(buffer[i]);
            return entries;
        }

        /// <summary>Whether the segment is a road taken in turns.</summary>
        public static bool IsAlternating(EntityManager em, Entity segment)
        {
            foreach (LaneControlEntry e in Get(em, segment))
            {
                if (e.Kind == LaneControlKind.Alternating) return true;
            }

            return false;
        }

        /// <summary>The reversible control of strip <paramref name="strip"/>, if it has one.</summary>
        public static bool TryReversible(EntityManager em, Entity segment, int strip, out LaneControlEntry entry)
        {
            foreach (LaneControlEntry e in Get(em, segment))
            {
                if (e.Kind == LaneControlKind.Reversible && e.Strip == strip)
                {
                    entry = e;
                    return true;
                }
            }

            entry = default;
            return false;
        }

        /// <summary>
        /// Sets a lane control on a segment. <see cref="LaneControlKind.None"/> takes strip
        /// <paramref name="strip"/>'s away (a negative strip: all of them, a road taken in turns
        /// too); <see cref="LaneControlKind.Alternating"/> makes the whole road one lane taken in
        /// turns (its reversible lanes go); <see cref="LaneControlKind.Reversible"/> makes the strip
        /// a reversible lane running the other way in <paramref name="window"/> (the road stops being
        /// taken in turns). A lane already reversible keeps the way it runs now: it changes, after
        /// clearing, when its new hours say. Refused, with the reason, where the road cannot take it.
        /// It runs its drawn way the rest of the day; the overload below sets those hours too.
        /// </summary>
        public static bool Set(EntityManager em, Entity segment, LaneControlKind kind, int strip, ReversibleGear gear, LaneWindow window,
            out LaneControlProblem problem) =>
            Set(em, segment, kind, strip, gear, window, default, 0, 0, out problem);

        /// <summary>
        /// As above, with the player's hours (issue #926): a reversible lane runs the other way in
        /// <paramref name="window"/> and its drawn way in <paramref name="drawnWay"/> (empty: the rest
        /// of the day), closed outside both; a road taken in turns has a green of
        /// <paramref name="greenForward"/> seconds along the segment as drawn and
        /// <paramref name="greenBackward"/> against it (0: <see cref="LaneControlRules.GreenSeconds"/>).
        /// </summary>
        public static bool Set(EntityManager em, Entity segment, LaneControlKind kind, int strip, ReversibleGear gear, LaneWindow window,
            LaneWindow drawnWay, int greenForward, int greenBackward, out LaneControlProblem problem)
        {
            if (drawnWay.IsEmpty) drawnWay = window.Complement;
            greenForward = greenForward <= 0 ? LaneControlRules.GreenSeconds : greenForward;
            greenBackward = greenBackward <= 0 ? LaneControlRules.GreenSeconds : greenBackward;
            problem = LaneControlProblem.NoRoad;
            if (segment == Entity.Null || !em.Exists(segment) || !em.HasComponent<RoadSegment>(segment)) return false;
            CrossSection section = SegmentCrossSection.Read(em, segment);
            if (section == null || section.Network != TrackNetwork.Road) return false;
            List<(LaneType Type, LaneDirection Direction)> strips = Strips(section);
            problem = LaneControlRules.Problem(strips, kind, strip, window, drawnWay, greenForward, greenBackward);
            if (problem != LaneControlProblem.None) return false;

            List<LaneControlEntry> entries = Get(em, segment);
            switch (kind)
            {
                case LaneControlKind.None:
                    if (strip < 0) entries.Clear();
                    else entries.RemoveAll(e => e.Kind == LaneControlKind.Reversible && e.Strip == strip);
                    break;
                case LaneControlKind.Alternating:
                    entries.Clear();
                    entries.Add(new LaneControlEntry
                    {
                        Kind = LaneControlKind.Alternating, Strip = LaneControlEntry.WholeRoad, ClearingSince = -1,
                        GreenForward = (ushort)greenForward, GreenBackward = (ushort)greenBackward,
                    });
                    break;
                case LaneControlKind.Reversible:
                    entries.RemoveAll(e => e.Kind == LaneControlKind.Alternating);
                    int at = entries.FindIndex(e => e.Kind == LaneControlKind.Reversible && e.Strip == strip);
                    LaneControlEntry entry = at >= 0
                        ? entries[at]
                        : new LaneControlEntry { Kind = LaneControlKind.Reversible, Strip = (byte)strip, Applied = strips[strip].Direction, ClearingSince = -1 };
                    entry.Gear = gear;
                    entry.From = window.From;
                    entry.To = window.To;
                    entry.DrawnFrom = drawnWay.From;
                    entry.DrawnTo = drawnWay.To;
                    if (at >= 0) entries[at] = entry;
                    else entries.Add(entry);
                    break;
            }

            // A road's reversible lanes share one gear: there is one barrier or one row of gantries.
            for (int i = 0; i < entries.Count; i++)
            {
                if (entries[i].Kind != LaneControlKind.Reversible || entries[i].Gear == gear || kind != LaneControlKind.Reversible) continue;
                LaneControlEntry e = entries[i];
                e.Gear = gear;
                entries[i] = e;
            }

            Write(em, segment, entries);
            return true;
        }

        /// <summary>Stores a segment's controls in strip order: the buffer goes when there is none.</summary>
        public static void Write(EntityManager em, Entity segment, List<LaneControlEntry> entries)
        {
            bool has = em.HasBuffer<LaneControlEntry>(segment);
            if (entries == null || entries.Count == 0)
            {
                if (has) em.RemoveComponent<LaneControlEntry>(segment);
                return;
            }

            entries.Sort((a, b) => a.Strip.CompareTo(b.Strip));
            DynamicBuffer<LaneControlEntry> buffer = has ? em.GetBuffer<LaneControlEntry>(segment) : em.AddBuffer<LaneControlEntry>(segment);
            buffer.Clear();
            foreach (LaneControlEntry e in entries) buffer.Add(e);
        }

        /// <summary>
        /// The lane controls a landmark deck or an imported street declares (<see cref="LaneControlSpec"/>),
        /// set on a segment just built from it. Lanes it names that the road does not have are left out.
        /// <paramref name="drawn"/>, when given, is the section the lanes are named against (an import's
        /// before <see cref="ForImport"/> made its shared middle lane a driving lane; the same strips).
        /// </summary>
        public static void Apply(EntityManager em, Entity segment, LaneControlSpec spec, CrossSection drawn = null)
        {
            if (spec == null || spec.IsEmpty || segment == Entity.Null || !em.Exists(segment)) return;
            CrossSection section = drawn ?? SegmentCrossSection.Read(em, segment);
            if (spec.Alternating)
            {
                Set(em, segment, LaneControlKind.Alternating, LaneControlEntry.WholeRoad, ReversibleGear.Signals, default, out _);
                return;
            }

            bool otherWay = drawn != null && SegmentSides.LaidOtherWay(em, segment);   // #1729: the section drawn is laid out for the map
            foreach ((int strip, LaneWindow window) in spec.Resolve(Strips(section)))
            {
                Set(em, segment, LaneControlKind.Reversible, otherWay ? section.Lanes.Count - 1 - strip : strip, spec.Gear, window, out _);
            }
        }

        /// <summary>
        /// An imported street's cross-section with its shared middle lane made a driving lane running
        /// forward, when OpenStreetMap says it is reversible (<see cref="LaneControlSpec.Centre"/>);
        /// otherwise the same section. Never changes the section it is given (imports share them).
        /// </summary>
        public static CrossSection ForImport(CrossSection section, LaneControlSpec spec)
        {
            if (section == null || spec == null || !spec.Centre) return section;
            int centre = LaneControlSpec.CentreStrip(Strips(section));
            if (centre < 0) return section;
            CrossSection copy = section.Clone();
            LaneSpec lane = copy.Lanes[centre];
            lane.Type = LaneType.Driving;
            lane.Direction = LaneDirection.Forward;
            lane.Turns = TurnMask.None;
            copy.Lanes[centre] = lane;
            return copy;
        }

        /// <summary>
        /// A segment split in two (<see cref="RoadNetworkEditor"/>): both pieces keep the road's lane
        /// controls, each reversible lane running the way it runs now.
        /// </summary>
        public static void CarryOverSplit(EntityManager em, List<LaneControlEntry> entries, Entity startPiece, Entity endPiece)
        {
            if (entries == null || entries.Count == 0) return;
            foreach (Entity piece in new[] { startPiece, endPiece })
            {
                if (piece != Entity.Null && em.Exists(piece)) Write(em, piece, new List<LaneControlEntry>(entries));
            }
        }

        /// <summary>
        /// A segment's cross-section for the lane network builder: each of its reversible lanes running
        /// the way it runs now (its turn arrows and lane-change lines dropped while it runs against its
        /// drawn way). The same section when it has none, or none running against its drawn way.
        /// </summary>
        public static CrossSection WithAppliedDirections(EntityManager em, Entity segment, CrossSection section)
        {
            if (section?.Lanes == null || !em.HasBuffer<LaneControlEntry>(segment)) return section;
            DynamicBuffer<LaneControlEntry> buffer = em.GetBuffer<LaneControlEntry>(segment, isReadOnly: true);
            CrossSection copy = null;
            for (int i = 0; i < buffer.Length; i++)
            {
                LaneControlEntry e = buffer[i];
                if (e.Kind != LaneControlKind.Reversible || e.Strip >= section.Lanes.Count) continue;
                LaneSpec lane = section.Lanes[e.Strip];
                if (!LaneControlRules.CanReverse(lane.Type, lane.Direction) || e.Applied == LaneDirection.Both || e.Applied == lane.Direction) continue;
                copy ??= section.Clone();
                lane.Direction = e.Applied;
                lane.Turns = TurnMask.None;
                lane.Change = LaneChangeBan.None;
                copy.Lanes[e.Strip] = lane;
            }

            return copy ?? section;
        }

        /// <summary>Every segment with lane controls, in saved order (persistent id, then entity index).</summary>
        public static List<Entity> Segments(EntityManager em)
        {
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<LaneControlEntry>(), ComponentType.ReadOnly<RoadSegment>());
            using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
            var keyed = new List<(ulong Key, Entity Segment)>(entities.Length);
            foreach (Entity e in entities) keyed.Add((LaneNetworkSystem.SegmentKey(em, e), e));
            keyed.Sort((a, b) => a.Key.CompareTo(b.Key));
            return keyed.ConvertAll(k => k.Segment);
        }

        /// <summary>
        /// What the lanes depend on of the lane controls: each controlled segment's key and its controls,
        /// the way each reversible lane runs included, summed so the order does not count. 0 when no road
        /// has one, so a city without them never rebuilds its lanes for them.
        /// </summary>
        public static ulong Stamp(EntityManager em)
        {
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<LaneControlEntry>());
            if (query.IsEmpty) return 0;
            using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
            ulong stamp = 0;
            foreach (Entity e in entities)
            {
                ulong key = LaneNetworkSystem.SegmentKey(em, e);
                DynamicBuffer<LaneControlEntry> buffer = em.GetBuffer<LaneControlEntry>(e, isReadOnly: true);
                for (int i = 0; i < buffer.Length; i++)
                {
                    LaneControlEntry c = buffer[i];
                    ulong value = (ulong)c.Kind | (ulong)c.Strip << 8 | (ulong)c.Gear << 16 | (ulong)c.Applied << 24 | (ulong)c.From << 32 | (ulong)c.To << 48;
                    ulong more = (ulong)c.DrawnFrom | (ulong)c.DrawnTo << 16 | (ulong)c.GreenForward << 32 | (ulong)c.GreenBackward << 48;
                    stamp = unchecked(stamp + Mix(key ^ Mix(unchecked(value + (ulong)i)) ^ Mix(more)));
                }
            }

            return stamp == 0 ? 1 : stamp;
        }

        static ulong Mix(ulong x)
        {
            unchecked
            {
                x += 0x9E3779B97F4A7C15UL;
                x = (x ^ (x >> 30)) * 0xBF58476D1CE4E5B9UL;
                x = (x ^ (x >> 27)) * 0x94D049BB133111EBUL;
                return x ^ (x >> 31);
            }
        }
    }
}
