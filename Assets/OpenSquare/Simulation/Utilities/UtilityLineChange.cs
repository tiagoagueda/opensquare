using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Utilities;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Utilities
{
    /// <summary>
    /// Changes a drawn pipe, cable or wire to another type where it lies
    /// (issue #435): a bigger water main, a smaller sewer, another cable of the
    /// same voltage. The line keeps its ends and its route; only its type
    /// changes, so what it can carry, loses and costs to run change with it.
    /// Which types may follow which is <see cref="LineTypeChanges"/>. Called by
    /// <c>ChangeUtilityLineTypeCommand</c>, never by the UI directly.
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

            LineType from = UtilityCatalog.Line(em.GetComponentData<UtilityLine>(line).Type.ToString());
            if (to == null || from == null)
            {
                return Translations.Mark("Unknown line type.");
            }

            if (!LineTypeChanges.May(from, to))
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
        public static void Apply(EntityManager em, Entity line, LineType to)
        {
            UtilityLine data = em.GetComponentData<UtilityLine>(line);
            data.Type = new Unity.Collections.FixedString64Bytes(to.Id);
            em.SetComponentData(line, data);

            // What UtilityEditor does after any change: the solve and the meshes follow the version.
            Entity networks = UtilityEditor.GetOrCreateNetworks(em);
            UtilityNetworks n = em.GetComponentData<UtilityNetworks>(networks);
            n.Version++;
            em.SetComponentData(networks, n);
        }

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
