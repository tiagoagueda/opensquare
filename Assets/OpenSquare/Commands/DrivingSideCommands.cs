using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Territory;
using OpenSquare.Core.Undo;
using OpenSquare.Simulation.Roads;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    /// <summary>One segment the driving-side brush changed (issue #1729): its middle, and the sides it had and got.</summary>
    public readonly struct SidesEdit
    {
        public readonly float3 Point;
        public readonly TrafficSides Was, Became;

        public SidesEdit(float3 point, TrafficSides was, TrafficSides became)
        {
            Point = point;
            Was = was;
            Became = became;
        }
    }

    /// <summary>
    /// The driving-side brush (issue #1729; docs/ROADS.md, "Sides by place"): traffic keeps to <see cref="Side"/> on every
    /// road and track within a radius (<see cref="RoadNetworkEditor.SetSides"/>). What the brush takes is what the speed zone
    /// brush would (<see cref="SpeedZones.Covers"/>). Only in the scenario editor and in a game with god mode: checked here as
    /// it applies, so no tool, console, replay or peer gets round it. Undone within the minute like a build.
    /// </summary>
    public sealed class PaintDrivingSideCommand : ISimCommand, IValidatedCommand
    {
        /// <summary>The limits its constructor keeps to, checked again for a peer's copy, which none made (issue #500).</summary>
        public string Validate() => CommandLimits.First(
            CommandLimits.Range("Radius", Radius, 1f, SpeedZones.MaxRadius),
            CommandLimits.Range("Side", (long)Side, 0L, (long)DrivingSide.Reverse));

        public readonly float2 Centre;
        public readonly float Radius;
        public readonly DrivingSide Side;

        /// <summary>Whether it was made in the scenario editor, captured when the command was made so replays agree.</summary>
        [Net.RulesOnly] public readonly bool InScenarioEditor;

        /// <summary>Segments whose side changed; -1 when refused.</summary>
        public int Changed { get; private set; }

        /// <summary>Why nothing changed (English, marked for translation), or null.</summary>
        public string Reason { get; private set; }

        /// <summary>What changed, for its undo; null when too much did for one.</summary>
        public IReadOnlyList<SidesEdit> Edits { get; private set; }

        public PaintDrivingSideCommand(float2 centre, float radius, DrivingSide side) : this(centre, radius, side, GameSession.IsScenarioEditor)
        {
        }

        public PaintDrivingSideCommand(float2 centre, float radius, DrivingSide side, bool inScenarioEditor)
        {
            Centre = centre;
            Radius = math.clamp(radius, 1f, SpeedZones.MaxRadius);
            Side = side;
            InScenarioEditor = inScenarioEditor;
        }

        public void Apply(EntityManager entityManager, ulong tick)
        {
            Reason = null;
            Edits = null;
            if (!DrivingSideEdits.Allowed(InScenarioEditor))
            {
                Changed = -1;
                Reason = DrivingSideUndo.NotAllowed;
                return;
            }

            var segments = new List<Entity>();
            Find(entityManager, Centre, Radius, Side, segments, out int kept);
            var was = new List<TrafficSides>(segments.Count);
            var points = new List<float3>(segments.Count);
            foreach (Entity segment in segments)
            {
                was.Add(SegmentSides.Of(entityManager, segment));
                points.Add(entityManager.GetComponentData<RoadSegment>(segment).Curve.Position(0.5f));
            }

            Changed = segments.Count == 0 ? 0 : RoadNetworkEditor.SetSides(entityManager, segments, Side);
            if (Changed == 0 && kept > 0) Reason = Translations.Mark("The decks of landmarks keep the side they were built for.");

            var edits = new List<SidesEdit>();
            for (int i = 0; i < segments.Count; i++)
            {
                if (!entityManager.Exists(segments[i])) continue;
                TrafficSides now = SegmentSides.Of(entityManager, segments[i]);
                if (!now.Equals(was[i])) edits.Add(new SidesEdit(points[i], was[i], now));
            }

            if (edits.Count > 0 && edits.Count <= UndoDrivingSidesCommand.MaxSegments) Edits = edits;
        }

        /// <summary>
        /// The roads and tracks under the brush whose traffic would change sides; <paramref name="kept"/> counts the landmark
        /// decks it leaves alone. Footpaths have no side. The command applies it and the tool previews it.
        /// </summary>
        public static void Find(EntityManager em, float2 centre, float radius, DrivingSide side, List<Entity> segments, out int kept)
        {
            segments.Clear();
            kept = 0;
            TrafficSides painted = DrivingSides.All(side).Over(SegmentSides.OfMap);
            using EntityQuery query = em.CreateEntityQuery(typeof(RoadSegment));
            using Unity.Collections.NativeArray<Entity> entities = query.ToEntityArray(Unity.Collections.Allocator.Temp);
            foreach (Entity segment in entities)
            {
                RoadSegment data = em.GetComponentData<RoadSegment>(segment);
                float halfWidth = SegmentCrossSection.HalfWidth(em, segment);
                // The curve lies within its control points: far roads cost four comparisons.
                float reach = radius + halfWidth;
                float2 lo = math.min(math.min(data.Curve.A.xz, data.Curve.B.xz), math.min(data.Curve.C.xz, data.Curve.D.xz)) - reach;
                float2 hi = math.max(math.max(data.Curve.A.xz, data.Curve.B.xz), math.max(data.Curve.C.xz, data.Curve.D.xz)) + reach;
                if (math.any(centre < lo) || math.any(centre > hi)) continue;

                int pieces = math.clamp((int)math.ceil(data.Length / 4f), 2, 2000);
                float toRoad = float.MaxValue;
                float2 previous = data.Curve.Position(0f).xz;
                for (int k = 1; k <= pieces; k++)
                {
                    float2 next = data.Curve.Position(k / (float)pieces).xz;
                    float2 along = next - previous;
                    float t = math.saturate(math.dot(centre - previous, along) / math.max(1e-6f, math.lengthsq(along)));
                    toRoad = math.min(toRoad, math.distance(centre, previous + along * t));
                    previous = next;
                }

                if (!SpeedZones.Covers(radius, math.distance(centre, data.Curve.Position(0.5f).xz), toRoad, halfWidth)) continue;

                CrossSection section = SegmentCrossSection.Read(em, segment);
                if (section == null || section.Class == RoadClass.Footway) continue;
                if (RoadNetworkEditor.IsLandmarkDeck(em, segment))
                {
                    kept++;
                    continue;
                }

                if (Differ(section, SegmentSides.Of(em, segment), painted)) segments.Add(segment);
            }
        }

        /// <summary>Whether two sets of sides put traffic on different sides of a road or track: its own, or that of the trams in it.</summary>
        public static bool Differ(CrossSection section, TrafficSides a, TrafficSides b)
        {
            if (SegmentSides.LaidFor(section, a) != SegmentSides.LaidFor(section, b)) return true;
            if (a.Tram == b.Tram) return false;
            foreach (LaneSpec lane in section.Lanes)
            {
                if (lane.Type == LaneType.LightRail) return true;
            }

            return false;
        }
    }

    /// <summary>
    /// Sets the sides an administrative area asks for, per kind of network (issue #1729, <see cref="Municipality.Sides"/>):
    /// what is built in it from now on is laid out for them, a player's included; what stands keeps its own. Only in the
    /// scenario editor and in a game with god mode, checked as the brush is (<see cref="PaintDrivingSideCommand"/>). No undo,
    /// as redrawing the boundary has none: setting it back is the same click.
    /// </summary>
    public sealed class SetAreaSidesCommand : ISimCommand, IValidatedCommand
    {
        /// <summary>Checked for a peer's copy too (issue #500).</summary>
        public string Validate() => CommandLimits.First(
            CommandLimits.Range("Area", (long)Area, TerritorySet.Governed, TerritorySet.LastNeighbour),
            DrivingSideEdits.IsValid(Sides) ? null : "Sides holds a side that does not exist");

        /// <summary>The area's number on the territory layer: <see cref="TerritorySet.Governed"/> or a neighbour's.</summary>
        public readonly byte Area;
        public readonly DrivingSides Sides;

        /// <summary>Whether it was made in the scenario editor, captured when the command was made so replays agree.</summary>
        [Net.RulesOnly] public readonly bool InScenarioEditor;

        /// <summary>Whether the area has the sides asked for now.</summary>
        public bool Done { get; private set; }

        /// <summary>Why it was refused (English, marked for translation), or null.</summary>
        public string Reason { get; private set; }

        public SetAreaSidesCommand(byte area, DrivingSides sides) : this(area, sides, GameSession.IsScenarioEditor)
        {
        }

        public SetAreaSidesCommand(byte area, DrivingSides sides, bool inScenarioEditor)
        {
            Area = area;
            Sides = sides;
            InScenarioEditor = inScenarioEditor;
        }

        public void Apply(EntityManager entityManager, ulong tick)
        {
            Done = false;
            Reason = null;
            if (!DrivingSideEdits.Allowed(InScenarioEditor))
            {
                Reason = DrivingSideUndo.NotAllowed;
                return;
            }

            Municipality area = MapSession.Current?.Territory.Find(Area);
            if (area == null)
            {
                Reason = Translations.Mark("There is no such municipality on this map.");
                return;
            }

            area.Sides = Sides;
            Done = true;
        }
    }

    /// <summary>The undo of the driving-side brush (issue #1729), kept for the undo minute like a build's (<see cref="BuildUndo"/>).</summary>
    public static class DrivingSideUndo
    {
        /// <summary>What a normal game answers (English, marked for translation).</summary>
        public static readonly string NotAllowed = Translations.Mark("The side of the road can only be changed in the scenario editor or in god mode.");

        /// <summary>The undo of a dab of the brush, or null when the command is another or changed nothing.</summary>
        public static UndoEntry<ISimCommand> EntryFor(ISimCommand command, long builtMs, ulong builtTick, double now) =>
            command is PaintDrivingSideCommand paint && paint.Edits != null
                ? new UndoEntry<ISimCommand>(UndoKind.DrivingSides, paint.Edits.Count, now, 0, UndoDrivingSidesCommand.For(builtTick, paint.Edits, paint.InScenarioEditor))
                : null;
    }

    /// <summary>
    /// Takes back a dab of the driving-side brush (issue #1729): each road and track goes back to the sides it had. One
    /// changed again since, or gone, stays as it is. Allowed where the brush is, so it can do nothing the brush could not:
    /// it needs no proof (<see cref="UndoLedger"/>). Addressed by position, so replays do not depend on entity ids.
    /// </summary>
    public sealed class UndoDrivingSidesCommand : ISimCommand, IValidatedCommand
    {
        /// <summary>The most segments one undo names; a dab that changed more has none.</summary>
        public const int MaxSegments = 2000;

        /// <summary>How far from a segment's middle it is looked for, metres.</summary>
        const float Reach = 2f;

        public readonly ulong BuiltTick;

        /// <summary>Each segment's middle.</summary>
        public readonly float3[] Points;

        /// <summary>Each segment's sides before and after the brush, a bit for each kind of network kept left (<see cref="Bits"/>).</summary>
        public readonly byte[] Was, Became;

        /// <summary>Whether the brush was the scenario editor's.</summary>
        [Net.RulesOnly] public readonly bool InScenarioEditor;

        /// <summary>Segments put back.</summary>
        public int Undone { get; private set; }

        /// <summary>Why nothing was undone (English, marked for translation), or null.</summary>
        public string Reason { get; private set; }

        UndoDrivingSidesCommand(ulong builtTick, float3[] points, byte[] was, byte[] became, bool inScenarioEditor)
        {
            BuiltTick = builtTick;
            Points = points;
            Was = was;
            Became = became;
            InScenarioEditor = inScenarioEditor;
        }

        public static UndoDrivingSidesCommand For(ulong builtTick, IReadOnlyList<SidesEdit> edits, bool inScenarioEditor)
        {
            var points = new float3[edits.Count];
            var was = new byte[edits.Count];
            var became = new byte[edits.Count];
            for (int i = 0; i < edits.Count; i++)
            {
                points[i] = edits[i].Point;
                was[i] = Bits(edits[i].Was);
                became[i] = Bits(edits[i].Became);
            }

            return new UndoDrivingSidesCommand(builtTick, points, was, became, inScenarioEditor);
        }

        /// <summary>The limits a peer's copy must keep to (issue #500).</summary>
        public string Validate() => CommandLimits.First(
            CommandLimits.Count("Points", Points, MaxSegments, nullable: false),
            CommandLimits.Given("Was", Was), CommandLimits.Given("Became", Became),
            Points?.Length == Was?.Length && Points?.Length == Became?.Length ? null : "The segments' sides before and after differ in length");

        public void Apply(EntityManager entityManager, ulong tick)
        {
            Undone = 0;
            Reason = null;
            if (!DrivingSideEdits.Allowed(InScenarioEditor))
            {
                Reason = DrivingSideUndo.NotAllowed;
                return;
            }

            // The minute is the sender's to check (real time differs between machines); the tick is the same everywhere.
            if (tick < BuiltTick || tick - BuiltTick > UndoBuildCommand.MaxTicks)
            {
                Reason = Translations.Mark("Too late to undo: it was built too long ago.");
                return;
            }

            // Back to the map's sides, to the right and to the left: each lot laid out again at once.
            var lots = new Dictionary<DrivingSide, List<Entity>>
            {
                { DrivingSide.Default, new List<Entity>() }, { DrivingSide.Right, new List<Entity>() }, { DrivingSide.Left, new List<Entity>() },
            };
            var back = new List<(Entity segment, TrafficSides sides)>();
            var seen = new HashSet<Entity>();
            RoadNetworkEditor.WithSpatialIndex(entityManager, () =>
            {
                for (int i = 0; i < Points.Length; i++)
                {
                    Entity segment = RoadNetworkEditor.FindSegment(entityManager, Points[i], Reach, out _);
                    if (segment == Entity.Null || !SegmentSides.Of(entityManager, segment).Equals(SidesOf(Became[i])) || !seen.Add(segment)) continue;
                    TrafficSides was = SidesOf(Was[i]);
                    DrivingSide side = was.Equals(SegmentSides.OfMap) ? DrivingSide.Default
                        : SegmentSides.LaidFor(SegmentCrossSection.Read(entityManager, segment), was) == TrafficSide.Left ? DrivingSide.Left : DrivingSide.Right;
                    lots[side].Add(segment);
                    back.Add((segment, was));
                }

                return true;
            });

            foreach (DrivingSide side in new[] { DrivingSide.Default, DrivingSide.Right, DrivingSide.Left })
            {
                if (lots[side].Count > 0) RoadNetworkEditor.SetSides(entityManager, lots[side], side);
            }

            // The brush sets a street's trams with its road; one that had them on different sides gets both back. Its layout is the road's already.
            foreach ((Entity segment, TrafficSides sides) in back)
            {
                if (!entityManager.Exists(segment)) continue;
                if (!SegmentSides.Of(entityManager, segment).Equals(sides)) SegmentSides.Set(entityManager, segment, sides);
                Undone++;
            }

            if (Undone == 0) Reason = Translations.Mark("Nothing of it is left to undo.");
        }

        /// <summary>Sides as bits, one for each kind of network that keeps left.</summary>
        public static byte Bits(TrafficSides sides) => (byte)(
            (sides.Road == TrafficSide.Left ? 1 : 0) | (sides.HeavyRail == TrafficSide.Left ? 2 : 0) | (sides.LightRail == TrafficSide.Left ? 4 : 0) |
            (sides.Tram == TrafficSide.Left ? 8 : 0) | (sides.Metro == TrafficSide.Left ? 16 : 0));

        /// <summary>See <see cref="Bits"/>.</summary>
        public static TrafficSides SidesOf(byte bits)
        {
            TrafficSide Side(int bit) => (bits & bit) != 0 ? TrafficSide.Left : TrafficSide.Right;
            return new TrafficSides { Road = Side(1), HeavyRail = Side(2), LightRail = Side(4), Tram = Side(8), Metro = Side(16) };
        }
    }
}
