using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Utilities;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Utilities
{
    /// <summary>
    /// Changes a drawn pipe, cable or wire to another type where it lies
    /// (issue #435): a bigger water main, a smaller sewer, another cable of the
    /// same voltage, or a power line of another voltage. The line keeps its
    /// route; only its type changes, so what it can carry, loses and costs to
    /// run change with it. A change of voltage takes the lines' joints with it
    /// where only changed lines meet, and gives them joints of their own where
    /// they met anything else (a transformer, a line left at the old voltage):
    /// there a transformer joins them again. Which types may follow which is
    /// <see cref="LineTypeChanges"/>. Called by the commands that change
    /// lines (<c>ChangeUtilityLineTypeCommand</c>, <c>ChangeUtilityLinesCommand</c>)
    /// and their undo, never by the UI directly.
    /// </summary>
    public static class UtilityLineChange
    {
        /// <summary>The types the line may become now, in its family's order; empty for a landmark's line or one of no family.</summary>
        public static List<LineType> Options(EntityManager em, Entity line)
        {
            if (line == Entity.Null || !em.Exists(line) || !em.HasComponent<UtilityLine>(line) || em.HasComponent<OpenSquare.Simulation.Roads.LandmarkUtilityRun>(line))
            {
                return new List<LineType>();
            }

            string typeId = em.GetComponentData<UtilityLine>(line).Type.ToString();
            var family = new List<LineType>();
            foreach (string id in UtilityFamilies.Members(UtilityFamilies.FamilyOfType(typeId)))
            {
                if (UtilityCatalog.Line(id) is LineType member) family.Add(member);
            }

            return LineTypeChanges.Options(UtilityCatalog.Line(typeId), family);
        }

        /// <summary>One type for each other voltage the line may take, lowest first; empty for a landmark's line or a line that is not power.</summary>
        public static List<LineType> VoltageOptions(EntityManager em, Entity line)
        {
            if (line == Entity.Null || !em.Exists(line) || !em.HasComponent<UtilityLine>(line) || em.HasComponent<OpenSquare.Simulation.Roads.LandmarkUtilityRun>(line))
            {
                return new List<LineType>();
            }

            return LineTypeChanges.VoltageOptions(UtilityCatalog.Line(em.GetComponentData<UtilityLine>(line).Type.ToString()), UtilityCatalog.Lines);
        }

        /// <summary>
        /// Why <paramref name="line"/> cannot become <paramref name="to"/>
        /// (marked English), or null when it can: a landmark's line, a type
        /// that would not join its ends, or one the municipality may not build
        /// or take out (another level's, not unlocked, not in service this
        /// year). The scenario editor (<paramref name="editor"/>) and the
        /// state's own work (<paramref name="asState"/>) skip who builds it.
        /// </summary>
        public static string Check(EntityManager em, Entity line, LineType to, bool editor, bool asState)
        {
            if (line == Entity.Null || !em.Exists(line) || !em.HasComponent<UtilityLine>(line))
            {
                return Translations.Mark("There is no utility line there.");
            }

            if (em.HasComponent<OpenSquare.Simulation.Roads.LandmarkUtilityRun>(line))
            {
                return Translations.Mark("This line belongs to a landmark: it goes only with the landmark.");
            }

            if (TelecomCompanies.OwnerOf(em, line) != null)
            {
                return Translations.Mark("A telecom company's cable: the company lays a new one instead.");
            }

            if (PowerLinkCompanies.OwnerOf(em, line) != null)
            {
                // TRANSLATORS: Why a direct-current power cable a private company owns cannot be changed into another type
                return Translations.Mark("A private company's cable: the company lays a new one instead.");
            }

            LineType from = UtilityCatalog.Line(em.GetComponentData<UtilityLine>(line).Type.ToString());
            if (to == null || from == null)
            {
                return Translations.Mark("Unknown line type.");
            }

            if (!LineTypeChanges.MayBecome(from, to))
            {
                return Translations.Mark("This line cannot become that type where it lies.");
            }

            // The old line is taken out and the new one laid: both must be the municipality's to do.
            return UtilityEditor.TypeRefusal(em, from, editor, asState) ?? UtilityEditor.TypeRefusal(em, to, editor, asState) ??
                   (to.Overhead && Ends(em, line, out float3 a, out float3 b) ? UtilityEditor.OverheadLineHeightRefusal(to, a, b) : null);
        }

        /// <summary>What changing the line to <paramref name="to"/> costs, cents: the new type laid along it, in its gallery's price when it runs in one.</summary>
        public static long CostCents(EntityManager em, Entity line, LineType to)
        {
            if (to == null || !Ends(em, line, out float3 a, out float3 b)) return 0;
            long cost = UtilityEditor.LineCostCents(to, a, b);
            return em.HasComponent<OpenSquare.Simulation.Underground.InGallery>(line) ? OpenSquare.Core.Underground.UtilityGalleries.LineCostCents((long)(to.CostCentsPerKm * (double)math.distance(a.xz, b.xz) / 1000.0)) : cost;
        }

        /// <summary>Changes the line's type (checked first by <see cref="Check"/>); the networks solve again.</summary>
        public static void Apply(EntityManager em, Entity line, LineType to) => ApplyAll(em, new List<Entity> { line }, to);

        /// <summary>
        /// Changes every line of <paramref name="lines"/> to <paramref name="to"/>
        /// (each checked first by <see cref="Check"/>), in one go so a run
        /// changing voltage keeps its joints between its own lines; the
        /// networks solve again. Also undoes a change: the lines go back to
        /// their old type, and to the joints of the old voltage still there.
        /// </summary>
        public static void ApplyAll(EntityManager em, IReadOnlyList<Entity> lines, LineType to)
        {
            if (lines == null || lines.Count == 0 || to == null) return;
            var set = new HashSet<Entity>(lines);
            bool power = to.Kind == UtilityKind.Power;
            ushort key = LineTypeChanges.JoinKey(to);
            Dictionary<Entity, List<Entity>> at = power ? LinesAtPoints(em) : null;
            var moved = new Dictionary<Entity, Entity>();
            var done = new HashSet<Entity>();
            foreach (Entity line in lines)
            {
                if (!done.Add(line) || !em.Exists(line) || !em.HasComponent<UtilityLine>(line)) continue;
                UtilityLine data = em.GetComponentData<UtilityLine>(line);
                data.Type = new FixedString64Bytes(to.Id);
                if (power)
                {
                    data.A = Rejoin(em, data.A, key, set, at, moved);
                    data.B = Rejoin(em, data.B, key, set, at, moved);
                }

                em.SetComponentData(line, data);
            }

            // Joints the lines left with nothing else at them go.
            if (moved.Count > 0)
            {
                Dictionary<Entity, List<Entity>> now = LinesAtPoints(em);
                foreach (Entity left in Left(moved))
                {
                    if (!em.Exists(left) || now.ContainsKey(left)) continue;
                    if (em.GetComponentData<UtilityPoint>(left).Facility == Entity.Null) em.DestroyEntity(left);
                }
            }

            // What UtilityEditor does after any change: the solve and the meshes follow the version.
            Entity networks = UtilityEditor.GetOrCreateNetworks(em);
            UtilityNetworks n = em.GetComponentData<UtilityNetworks>(networks);
            n.Version++;
            em.SetComponentData(networks, n);
        }

        /// <summary>The joint a changed power line's end takes at voltage <paramref name="key"/>: one of that voltage already there, the same one where only changed lines meet, or a new one.</summary>
        static Entity Rejoin(EntityManager em, Entity point, ushort key, HashSet<Entity> changing, Dictionary<Entity, List<Entity>> at,
            Dictionary<Entity, Entity> moved)
        {
            if (!em.HasComponent<UtilityPoint>(point)) return point;
            UtilityPoint p = em.GetComponentData<UtilityPoint>(point);
            if (p.Rating == key) return point;
            if (moved.TryGetValue(point, out Entity already)) return already;

            // A joint or a transformer of that voltage on the spot (the one it came loose from, when undone).
            Entity there = UtilityEditor.FindPoint(em, p.Position, UtilityKind.Power, key, JointReach);
            if (there != Entity.Null)
            {
                moved[point] = there;
                return there;
            }

            bool alone = p.Facility == Entity.Null && at.TryGetValue(point, out List<Entity> meeting) && meeting.TrueForAll(changing.Contains);
            if (alone)
            {
                p.Rating = key;
                em.SetComponentData(point, p);
                moved[point] = point;
                return point;
            }

            // Shared with a facility or with lines staying at the old voltage: a joint of its own, where a transformer joins it again.
            Entity joint = em.CreateEntity(typeof(UtilityPoint));
            PersistentIds.Assign(em, joint);
            em.SetComponentData(joint, new UtilityPoint
            {
                Position = p.Position,
                Kind = UtilityKind.Power,
                Rating = key,
                RoadNode = p.Facility == Entity.Null ? p.RoadNode : Entity.Null,
                Facility = Entity.Null,
                Side = 0,
            });
            moved[point] = joint;
            return joint;
        }

        /// <summary>The joints lines moved away from, in the order they were met (every machine alike).</summary>
        static List<Entity> Left(Dictionary<Entity, Entity> moved)
        {
            var left = new List<Entity>();
            foreach (KeyValuePair<Entity, Entity> m in moved)
            {
                if (m.Key != m.Value) left.Add(m.Key);
            }

            return left;
        }

        /// <summary>How near a line's end a joint of the new voltage is taken as the same spot, metres.</summary>
        const float JointReach = 0.05f;

        /// <summary>The lines meeting at each point.</summary>
        static Dictionary<Entity, List<Entity>> LinesAtPoints(EntityManager em)
        {
            var at = new Dictionary<Entity, List<Entity>>();
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<UtilityLine>());
            using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
            using NativeArray<UtilityLine> lines = query.ToComponentDataArray<UtilityLine>(Allocator.Temp);
            for (int i = 0; i < lines.Length; i++)
            {
                Add(lines[i].A, entities[i]);
                if (lines[i].B != lines[i].A) Add(lines[i].B, entities[i]);
            }

            return at;

            void Add(Entity point, Entity line)
            {
                if (!at.TryGetValue(point, out List<Entity> list)) at[point] = list = new List<Entity>();
                list.Add(line);
            }
        }

        /// <summary>
        /// The run through <paramref name="line"/> (<see cref="NetworkRuns"/>),
        /// in order: the lines of its type joined end to end through plain
        /// joints, up to a facility, a road junction, a branch or another type.
        /// Just the line for a landmark's.
        /// </summary>
        public static List<Entity> RunOf(EntityManager em, Entity line)
        {
            if (line == Entity.Null || !em.Exists(line) || !em.HasComponent<UtilityLine>(line)) return new List<Entity>();
            if (em.HasComponent<OpenSquare.Simulation.Roads.LandmarkUtilityRun>(line)) return new List<Entity> { line };
            FixedString64Bytes type = em.GetComponentData<UtilityLine>(line).Type;
            Dictionary<Entity, List<Entity>> at = LinesAtPoints(em);
            return NetworkRuns.Run<Entity, Entity>(line,
                l =>
                {
                    UtilityLine d = em.GetComponentData<UtilityLine>(l);
                    return (d.A, d.B);
                },
                point =>
                {
                    if (!em.HasComponent<UtilityPoint>(point)) return null;
                    UtilityPoint p = em.GetComponentData<UtilityPoint>(point);
                    return p.Facility == Entity.Null && p.RoadNode == Entity.Null && at.TryGetValue(point, out List<Entity> list) ? list : null;
                },
                l => em.GetComponentData<UtilityLine>(l).Type == type && !em.HasComponent<OpenSquare.Simulation.Roads.LandmarkUtilityRun>(l));
        }

        /// <summary>A line's middle, where the commands aim at it.</summary>
        public static float3 Middle(EntityManager em, Entity line) => Ends(em, line, out float3 a, out float3 b) ? (a + b) * 0.5f : default;

        /// <summary>The line's two ends.</summary>
        public static bool Ends(EntityManager em, Entity line, out float3 a, out float3 b)
        {
            a = b = default;
            if (line == Entity.Null || !em.Exists(line) || !em.HasComponent<UtilityLine>(line)) return false;
            UtilityLine data = em.GetComponentData<UtilityLine>(line);
            if (!em.HasComponent<UtilityPoint>(data.A) || !em.HasComponent<UtilityPoint>(data.B)) return false;
            a = em.GetComponentData<UtilityPoint>(data.A).Position;
            b = em.GetComponentData<UtilityPoint>(data.B).Position;
            return true;
        }
    }
}
