using System;
using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Rules;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Underground;
using OpenSquare.Core.Utilities;
using OpenSquare.Core.Zoning;
using OpenSquare.Simulation.Freight;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Underground;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Utilities
{
    /// <summary>
    /// Opens a scenario's power link (<see cref="ScenarioPowerLink"/>, issue #1414), finished and paid for by nobody: the cable
    /// in the tunnel, a converter station at each end, the cables from them to the tunnel's entrances and, where the scenario
    /// draws one, each station's line to the grid. All of it or nothing.
    /// </summary>
    public static class PowerLinkOpening
    {
        /// <summary>How far from its place a station may stand when something is there, metres, in rings this far apart.</summary>
        public const float Farthest = 600f, Ring = 75f;

        /// <summary>
        /// Opens <paramref name="link"/> now. Returns why it cannot be yet, in English for the UI to translate, and changes nothing; or
        /// null when it opened, with <paramref name="opened"/> false when both of the tunnel's places for a link are taken: nothing is left to do.
        /// </summary>
        public static string Open(EntityManager em, ScenarioPowerLink link, float radius, out bool opened)
        {
            opened = false;
            if (!MapSession.HasMap) return Translations.Mark("There is no map.");
            TunnelOperationsSystem.Tunnel tunnel = TunnelOperationsSystem.FindTunnel(em, At(link.Tunnel), radius);
            if (tunnel == null) return Translations.Mark("There is no tunnel there.");
            if (tunnel.UnderConstruction) return Translations.Mark("The tunnel is still being built.");
            tunnel = tunnel.Whole ?? tunnel;

            // The first bore's place, or the second's when the player was quicker.
            BoreLineSet there = TunnelOperationsSystem.LinesOf(em, tunnel) | TunnelOperationsSystem.LinesBeingLaid(em, tunnel);
            BoreLine line = there.Has(BoreLine.DirectCurrent) ? BoreLine.SecondDirectCurrent : BoreLine.DirectCurrent;
            if (there.Has(line)) return null;
            if (TunnelOperationsSystem.PriceLine(em, tunnel, line, true, TunnelRules.Current, out _, out _) is string noRoom) return noRoom;

            (UtilityKind kind, ushort rating) = BoreLines.Module(line);
            LineType cable = UtilityCatalog.ForModule(kind, rating);
            if (!Entrances(em, tunnel, link, out float3[] mouths))
            {
                // TRANSLATORS: Why a direct-current power link cannot open through a tunnel: its cables have no way into it at two ends. In a notice
                return Translations.Mark("The tunnel does not have an entrance at each end.");
            }

            var built = new Built();
            string problem = null;
            for (int i = 0; i < 2 && problem == null; i++) problem = Side(em, link.Stations[i], mouths[i], cable, built);
            if (problem == null && !TunnelOperationsSystem.SetLine(em, tunnel, line, true, 0, TerraformContext.ScenarioEditor))
            {
                problem = Translations.Mark("The road or track in the tunnel has no place for that line.");
            }

            if (problem != null)
            {
                built.TakeDown(em);
                return problem;
            }

            // A company this game does not have leaves it to the national grid's owner.
            if (PowerLinkCompanies.CompanyOf(link.Company) != null)
            {
                foreach (Entity e in built.Stations) PowerLinkCompanies.Give(em, e, link.Company);
                foreach (Entity e in built.Cables) PowerLinkCompanies.Give(em, e, link.Company);
            }

            UtilityEditor.Bump(em);
            RoadNetworkEditor.Touch(em, em.GetComponentData<RoadSegment>(tunnel.Segments[0]).Start);
            opened = true;
            return null;
        }

        static float3 At(ScenarioPlace p) => new float3(p.X, MapSession.GroundHeight(p.X, p.Z), p.Z);

        /// <summary>What was built so far, to take down again when the rest cannot be.</summary>
        sealed class Built
        {
            public readonly List<Entity> Stations = new List<Entity>();

            /// <summary>The direct-current cables, which are the link's owner's, and the lines to the grid, which are not.</summary>
            public readonly List<Entity> Cables = new List<Entity>(), GridLines = new List<Entity>();

            public void TakeDown(EntityManager em)
            {
                foreach (Entity e in GridLines) UtilityEditor.RemoveLine(em, e);
                foreach (Entity e in Cables) UtilityEditor.RemoveLine(em, e);
                foreach (Entity e in Stations) UtilityEditor.Remove(em, em.GetComponentData<UtilityFacility>(e).Position, 0f);
            }
        }

        /// <summary>The road nodes at the tunnel's entrances the two stations' cables go to: two different ones, by the shortest ways.</summary>
        static bool Entrances(EntityManager em, TunnelOperationsSystem.Tunnel tunnel, ScenarioPowerLink link, out float3[] mouths)
        {
            var at = new List<float3>();
            foreach (TunnelOperationsSystem.Entrance e in TunnelOperationsSystem.Entrances(em, new List<TunnelOperationsSystem.Tunnel> { tunnel }, TunnelRules.Current, slowOnly: false))
            {
                RoadSegment s = em.GetComponentData<RoadSegment>(e.Segment);
                at.Add(em.GetComponentData<RoadNode>(e.AtEnd ? s.End : s.Start).Position);
            }

            mouths = null;
            float best = float.PositiveInfinity;
            for (int a = 0; a < at.Count; a++)
            {
                for (int b = 0; b < at.Count; b++)
                {
                    if (a == b) continue;
                    float d = math.distance(LastBend(link.Stations[0]), at[a].xz) + math.distance(LastBend(link.Stations[1]), at[b].xz);
                    if (d >= best) continue;
                    best = d;
                    mouths = new[] { at[a], at[b] };
                }
            }

            return mouths != null;
        }

        static float2 LastBend(ScenarioPowerStation s)
        {
            ScenarioPlace p = s.Cable.Length > 0 ? s.Cable[s.Cable.Length - 1] : s.At;
            return new float2(p.X, p.Z);
        }

        /// <summary>One end: its station, its cable to the entrance and its line to the grid.</summary>
        static string Side(EntityManager em, ScenarioPowerStation asked, float3 mouth, LineType cable, Built built)
        {
            FacilityType type = UtilityCatalog.Facility(asked.Type);
            if (type?.Role != FacilityRole.Converter || type.LowRating != cable.Rating) return Translations.Mark("Unknown facility type.");
            Entity station = Place(em, type, asked, asked.Cable.Length > 0 ? At(asked.Cable[0]) : mouth, out string problem);
            if (station == Entity.Null) return problem;
            built.Stations.Add(station);

            UtilityFacility f = em.GetComponentData<UtilityFacility>(station);
            var way = new List<float3> { em.GetComponentData<UtilityPoint>(f.PointB).Position };
            foreach (ScenarioPlace p in asked.Cable) way.Add(At(p));
            way.Add(mouth);
            problem = Draw(em, cable, way, built.Cables);
            if (problem != null || asked.Grid.Length == 0) return problem;

            LineType overhead = null;
            foreach (LineType l in UtilityCatalog.Lines)
            {
                if (overhead == null && l.Kind == UtilityKind.Power && l.Overhead && l.Rating == type.Rating) overhead = l;
            }

            way.Clear();
            way.Add(em.GetComponentData<UtilityPoint>(f.PointA).Position);
            foreach (ScenarioPlace p in asked.Grid) way.Add(At(p));
            return Draw(em, overhead, way, built.GridLines);
        }

        static string Draw(EntityManager em, LineType type, List<float3> way, List<Entity> made)
        {
            for (int i = 1; i < way.Count; i++)
            {
                Entity line = UtilityEditor.BuildLine(em, type, way[i - 1], way[i], editor: true, out string problem, out _);
                if (line == Entity.Null) return problem;
                made.Add(line);
            }

            return null;
        }

        /// <summary>
        /// Places a station where the scenario says, or on the nearest free ground: the town has grown for years by the time it opens.
        /// </summary>
        static Entity Place(EntityManager em, FacilityType type, ScenarioPowerStation asked, float3 towards, out string problem)
        {
            float3 middle = At(asked.At);
            float reach = Farthest + type.Size;
            var box = new float4(middle.xz - reach, middle.xz + reach);
            List<Rect2> buildings = FreightSurroundings.BuildingsIn(em, box);
            List<(float2 at, float half)> roads = RoadsIn(em, box);
            problem = null;
            for (int ring = 0; ring * Ring <= Farthest; ring++)
            {
                int places = ring == 0 ? 1 : 8 * ring;
                for (int k = 0; k < places; k++)
                {
                    math.sincos(2f * math.PI * k / places, out float sin, out float cos);
                    float3 p = middle + new float3(sin, 0f, cos) * (ring * Ring);
                    p.y = MapSession.GroundHeight(p.x, p.z);
                    float yaw = asked.Turn >= 0f ? math.radians(asked.Turn) : math.atan2(towards.x - p.x, towards.z - p.z);
                    var ground = new Rect2(p.xz, new float2(math.sin(yaw), math.cos(yaw)), new float2(type.Size, type.Size) * 0.5f);
                    if (buildings.Exists(b => Rect2.Overlap(ground, b)) || roads.Exists(r => ground.Contains(r.at, r.half))) continue;
                    if (UtilityEditor.CheckFacility(em, type, p, editor: true) is string refused)
                    {
                        if (ring == 0) problem = refused;   // of the place asked for, not of the last one tried
                        continue;
                    }

                    return UtilityEditor.PlaceFacility(em, type, p, yaw, editor: true, 0, out problem, out _);
                }
            }

            // TRANSLATORS: Why a direct-current power link cannot open: a converter station needs a large piece of ground. In a notice
            problem ??= Translations.Mark("There is no free ground for its converter station.");
            return Entity.Null;
        }

        /// <summary>Points along the roads and tracks above ground in a box, no more than 10 m apart, with half the width of each.</summary>
        static List<(float2 at, float half)> RoadsIn(EntityManager em, float4 box)
        {
            var points = new List<(float2, float)>();
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<RoadSegment>());
            using NativeArray<Entity> all = query.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all)
            {
                if (UndergroundTunnels.IsTunnel(em, e)) continue;
                RoadSegment s = em.GetComponentData<RoadSegment>(e);
                float2 min = math.min(math.min(s.Curve.A.xz, s.Curve.B.xz), math.min(s.Curve.C.xz, s.Curve.D.xz));
                float2 max = math.max(math.max(s.Curve.A.xz, s.Curve.B.xz), math.max(s.Curve.C.xz, s.Curve.D.xz));
                if (max.x < box.x || min.x > box.z || max.y < box.y || min.y > box.w) continue;
                float half = SegmentCrossSection.Read(em, e).HalfWidth;
                int steps = math.max(1, (int)math.ceil(s.Length / 10f));
                for (int i = 0; i <= steps; i++) points.Add((s.Curve.Position(i / (float)steps).xz, half));
            }

            return points;
        }
    }
}
