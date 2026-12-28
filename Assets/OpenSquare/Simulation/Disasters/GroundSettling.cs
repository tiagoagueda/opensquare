using System;
using System.Collections.Generic;
using OpenSquare.Core.Disasters;
using OpenSquare.Core.Forestry;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Utilities;
using OpenSquare.Core.Zoning;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Services;
using OpenSquare.Simulation.Utilities;
using OpenSquare.Simulation.Zoning;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Disasters
{
    /// <summary>What the ground moving did to what stood on it (<see cref="GroundSettling.Settle"/>).</summary>
    public struct GroundSettled
    {
        /// <summary>The damage of what it wrecked, for the toll.</summary>
        public DamageSummary Damage;

        /// <summary>Things re-seated on the new ground, wrecked (destroyed, their ruins on the new ground), and removed (trees, or dug out).</summary>
        public int Reseated, Wrecked, Removed;
    }

    /// <summary>
    /// Ground that moves (issues #838, #839): after a disaster changes the
    /// ground (<see cref="Terraformer.Deposit"/> hands back a
    /// <see cref="GroundChange"/>), whatever stands on it follows. By how far
    /// its ground moved (<see cref="GroundMoveRules"/>), each thing is left,
    /// re-seated at its new height, or wrecked as well (destroyed through
    /// <see cref="DisasterDamage"/>, to be rebuilt where it now stands); a tree
    /// is uprooted. Buildings, service buildings, road and rail (their nodes
    /// and curves re-graded), poles and pylons (their lines brought down when
    /// they move too far), utility and transport facilities, placed assets and
    /// the forest stands, each in persistent-id order: it runs in the lockstep
    /// simulation, and every machine settles the same way. And a meteor's
    /// crater removes everything in its bowl (<see cref="ClearBowl"/>).
    /// Main thread only.
    /// </summary>
    public static class GroundSettling
    {
        /// <summary>Half the side of the square a service building's ground is sampled over, metres.</summary>
        public const float ServiceHalfM = 10f;

        static readonly List<(float x, float z)> s_Points = new List<(float x, float z)>();

        /// <summary>Re-seats or wrecks everything standing where the ground moved by <paramref name="change"/>.</summary>
        public static GroundSettled Settle(EntityManager em, GroundChange change, DisasterHazard cause, int disasterId = 0)
        {
            var settled = new GroundSettled();
            if (change == null || change.None) return settled;
            Buildings(em, change, cause, disasterId, ref settled);
            Services(em, change, cause, disasterId, ref settled);
            foreach (DamageTargetKind kind in DamageTargetKind.All) Kind(em, kind, change, cause, disasterId, ref settled);
            Roads(em, change, cause, disasterId, ref settled);
            Poles(em, change, cause, disasterId, ref settled);
            Forest(change, ref settled);
            return settled;
        }

        static GroundMove MoveOf(GroundChange change, List<(float x, float z)> points)
        {
            var span = new (float x, float z)[points.Count];
            points.CopyTo(span);
            return GroundMove.Of(change, span);
        }

        /// <summary><paramref name="broken"/>: of a road, the stretches to rebuild; null for all of the thing.</summary>
        static void Wreck(EntityManager em, Entity e, DisasterHazard cause, int disasterId, ref GroundSettled settled, LengthSpans broken = null)
        {
            DamageOutcome o = DisasterDamage.HitLength(em, e, 1000, broken, cause, disasterId, raise: true);
            settled.Damage.Add(o);
            if (o.Worse) settled.Wrecked++;
        }

        // ------------------------------------------------------------------ things on sites

        static void Buildings(EntityManager em, GroundChange change, DisasterHazard cause, int disasterId, ref GroundSettled settled)
        {
            List<(ulong id, Entity e)> order = Ordered(em, ComponentType.ReadOnly<Building>());
            bool moved = false;
            Span<float2> corners = stackalloc float2[4];
            foreach ((ulong _, Entity e) in order)
            {
                Building b = em.GetComponentData<Building>(e);
                float reach = math.cmax(b.Footprint.HalfSize) * 1.5f;
                if (!change.Covers(b.Footprint.Centre.x, b.Footprint.Centre.y, reach + change.Cell)) continue;
                s_Points.Clear();
                s_Points.Add((b.Footprint.Centre.x, b.Footprint.Centre.y));
                b.Footprint.Corners(corners);
                foreach (float2 c in corners) s_Points.Add((c.x, c.y));
                GroundMove move = MoveOf(change, s_Points);
                GroundOutcome outcome = GroundMoveRules.Decide(GroundThing.Structure, move);
                if (outcome == GroundOutcome.Stays) continue;
                b.GroundLevel += move.Mean;
                em.SetComponentData(e, b);
                if (em.HasComponent<UtilityConsumer>(e))
                {
                    UtilityConsumer c = em.GetComponentData<UtilityConsumer>(e);
                    c.Position.y += move.Mean;
                    c.Front.y += move.Mean;
                    em.SetComponentData(e, c);
                }

                moved = true;
                settled.Reseated++;
                if (outcome == GroundOutcome.Wrecked) Wreck(em, e, cause, disasterId, ref settled);
            }

            if (moved) BuildingPlacement.Bump(em);
        }

        static void Services(EntityManager em, GroundChange change, DisasterHazard cause, int disasterId, ref GroundSettled settled)
        {
            List<(ulong id, Entity e)> order = Ordered(em, ComponentType.ReadOnly<ServiceBuilding>());
            bool moved = false;
            foreach ((ulong _, Entity e) in order)
            {
                ServiceBuilding s = em.GetComponentData<ServiceBuilding>(e);
                if (!change.Covers(s.Position.x, s.Position.y, ServiceHalfM * 1.5f + change.Cell)) continue;
                s_Points.Clear();
                s_Points.Add((s.Position.x, s.Position.y));
                for (int k = 0; k < 4; k++) s_Points.Add((s.Position.x + ((k & 1) == 0 ? -ServiceHalfM : ServiceHalfM), s.Position.y + ((k & 2) == 0 ? -ServiceHalfM : ServiceHalfM)));
                GroundMove move = MoveOf(change, s_Points);
                GroundOutcome outcome = GroundMoveRules.Decide(GroundThing.Structure, move);
                if (outcome == GroundOutcome.Stays) continue;
                // It keeps only its map position: it stands wherever the ground is.
                moved = true;
                settled.Reseated++;
                if (outcome == GroundOutcome.Wrecked) Wreck(em, e, cause, disasterId, ref settled);
            }

            if (moved) ServiceBuildings.Bump(em);
        }

        static void Kind(EntityManager em, DamageTargetKind kind, GroundChange change, DisasterHazard cause, int disasterId, ref GroundSettled settled)
        {
            var order = new List<(ulong id, Entity e)>();
            using (EntityQuery q = em.CreateEntityQuery(kind.Component))
            using (NativeArray<Entity> entities = q.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity e in entities) order.Add((kind.OrderOf(em, e), e));
            }

            order.Sort((a, b) => a.id.CompareTo(b.id));
            bool changed = false;
            foreach ((ulong _, Entity e) in order)
            {
                if (!em.Exists(e)) continue;
                s_Points.Clear();
                kind.Footprint(em, e, s_Points);
                if (s_Points.Count == 0 || !AnyCovered(change, s_Points)) continue;
                bool spared = AlongLength.StationSpared(em, e, change.At(s_Points[0].x, s_Points[0].z));
                if (spared)
                {
                    Entrances(em, e, change); // an underground station is hurt at its stair heads (#1818)
                    changed = true;
                }

                GroundMove move = MoveOf(change, s_Points);
                if (spared || !kind.Rigid(em, e)) move.Uneven = 0f;
                if (spared) move.Mean = 0f; // it followed the ground already
                bool tree = kind.Target == DamageTarget.Asset && AssetDamage.IsTree(em, e);
                GroundOutcome outcome = GroundMoveRules.Decide(tree ? GroundThing.Tree : GroundThing.Structure, move);
                if (outcome == GroundOutcome.Stays) continue;
                changed = true;
                if (outcome == GroundOutcome.Removed)
                {
                    DisasterDamage.Going(em, e);
                    kind.Remove(em, e);
                    settled.Removed++;
                    continue;
                }

                kind.Reseat(em, e, move.Mean);
                settled.Reseated++;
                if (outcome == GroundOutcome.Wrecked) Wreck(em, e, cause, disasterId, ref settled);
            }

            if (changed) kind.Changed(em);
        }

        static bool AnyCovered(GroundChange change, List<(float x, float z)> points)
        {
            foreach ((float x, float z) in points)
            {
                if (change.Covers(x, z, change.Cell)) return true;
            }

            return false;
        }

        // ------------------------------------------------------------------ networks

        /// <summary>Road and rail: nodes and curves follow the ground; a segment that moved too far, or unevenly, is wrecked (closed for rebuilding).</summary>
        static void Roads(EntityManager em, GroundChange change, DisasterHazard cause, int disasterId, ref GroundSettled settled)
        {
            // How each segment's points stand on the ground that moved (#1818): ends deep in a tunnel or on a bridge keep their height.
            var near = new List<(Entity seg, List<GroundPoint> points)>();
            var held = new HashSet<Entity>();
            foreach ((ulong _, Entity seg) in Ordered(em, ComponentType.ReadOnly<RoadSegment>()))
            {
                RoadSegment s = em.GetComponentData<RoadSegment>(seg);
                float4 box = AlongLength.Box(s.Curve);
                if (box.x > change.MaxX + change.Cell || box.z < change.MinX - change.Cell || box.y > change.MaxZ + change.Cell || box.w < change.MinZ - change.Cell) continue;
                List<GroundPoint> points = AlongLength.Points(em, seg, s, change);
                near.Add((seg, points));
                if (GroundReach.Held(points[0])) held.Add(s.Start);
                if (GroundReach.Held(points[points.Count - 1])) held.Add(s.End);
            }

            var touched = new HashSet<Entity>();
            foreach ((ulong _, Entity node) in Ordered(em, ComponentType.ReadOnly<RoadNode>()))
            {
                if (held.Contains(node)) continue;
                RoadNode n = em.GetComponentData<RoadNode>(node);
                float c = change.At(n.Position.x, n.Position.z);
                if (!(math.abs(c) >= GroundMoveRules.StaysBelowM)) continue;
                n.Position.y += c;
                em.SetComponentData(node, n);
                touched.Add(node);
            }

            var wreck = new List<(Entity seg, LengthSpans broken)>();
            foreach ((Entity seg, List<GroundPoint> points) in near)
            {
                RoadSegment s = em.GetComponentData<RoadSegment>(seg);
                Bezier3 curve = s.Curve;
                GroundMove move = GroundReach.Move(points);
                GroundOutcome outcome = GroundMoveRules.Decide(GroundThing.Road, move);
                bool endsMoved = touched.Contains(s.Start) || touched.Contains(s.End);
                if (outcome == GroundOutcome.Stays && !endsMoved) continue;
                if (em.Exists(s.Start)) curve.A = em.GetComponentData<RoadNode>(s.Start).Position;
                if (em.Exists(s.End)) curve.D = em.GetComponentData<RoadNode>(s.End).Position;
                int last = points.Count - 1;
                if (!GroundReach.Held(points[last / 3])) curve.B.y += change.At(curve.B.x, curve.B.z);
                if (!GroundReach.Held(points[last - last / 3])) curve.C.y += change.At(curve.C.x, curve.C.z);
                s.Curve = curve;
                s.Length = curve.Length();
                em.SetComponentData(seg, s);
                touched.Add(s.Start);
                touched.Add(s.End);
                settled.Reseated++;
                if (outcome == GroundOutcome.Wrecked) wreck.Add((seg, GroundReach.Broken(points)));
            }

            touched.Remove(Entity.Null);
            if (touched.Count > 0) RoadNetworkEditor.Touch(em, touched);
            foreach ((Entity seg, LengthSpans broken) in wreck) Wreck(em, seg, cause, disasterId, ref settled, broken); // only what moved is charged (#1818)
        }

        /// <summary>Poles, pylons and joints follow the ground; one that moved too far brings its lines down.</summary>
        static void Poles(EntityManager em, GroundChange change, DisasterHazard cause, int disasterId, ref GroundSettled settled)
        {
            bool moved = false;
            var fallen = new HashSet<Entity>();
            HashSet<Entity> joints = BuriedJoints(em);
            foreach ((ulong _, Entity e) in Ordered(em, ComponentType.ReadOnly<UtilityPoint>()))
            {
                UtilityPoint p = em.GetComponentData<UtilityPoint>(e);
                // A facility's own points go with it (FacilityDamage.Reseat).
                if (p.Facility != Entity.Null && em.Exists(p.Facility)) continue;
                GroundMove move = GroundMove.At(change, p.Position.x, p.Position.z);
                GroundOutcome outcome = GroundMoveRules.Decide(GroundThing.Pole, move);
                if (outcome == GroundOutcome.Stays) continue;
                p.Position.y += move.Mean;
                em.SetComponentData(e, p);
                moved = true;
                settled.Reseated++;
                if (outcome == GroundOutcome.Wrecked && !joints.Contains(e)) fallen.Add(e);
            }

            // Lines go with their poles; a buried one breaks where the ground is cut down to its trench, and lies safe under what is laid over it (#1818).
            foreach ((ulong _, Entity line) in Ordered(em, ComponentType.ReadOnly<UtilityLine>()))
            {
                UtilityLine l = em.GetComponentData<UtilityLine>(line);
                if (fallen.Contains(l.A) || fallen.Contains(l.B) || DugUp(em, l, (x, z) => change.At(x, z))) Wreck(em, line, cause, disasterId, ref settled);
            }

            if (moved) BumpUtilities(em);
        }

        /// <summary>Points where only buried lines meet: joints in the ground, not poles.</summary>
        static HashSet<Entity> BuriedJoints(EntityManager em)
        {
            var joints = new HashSet<Entity>();
            var poles = new HashSet<Entity>();
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<UtilityLine>());
            using NativeArray<UtilityLine> lines = q.ToComponentDataArray<UtilityLine>(Allocator.Temp);
            foreach (UtilityLine l in lines)
            {
                HashSet<Entity> into = AlongLength.TrenchOf(l) > 0f ? joints : poles;
                into.Add(l.A);
                into.Add(l.B);
            }

            joints.ExceptWith(poles);
            return joints;
        }

        /// <summary>Whether the ground over a buried line is cut down to its trench anywhere along it.</summary>
        static bool DugUp(EntityManager em, in UtilityLine l, Func<float, float, float> changeAt)
        {
            float trench = AlongLength.TrenchOf(l);
            return trench > 0f && AlongLength.Ends(em, l, out float3 a, out float3 b)
                && !AlongLength.OnLine(a, b, l.Length, (x, z) => GroundReach.CutsTrench(changeAt(x, z), trench) ? 1 : 0).None;
        }

        /// <summary>
        /// The points an underground station left in place is judged by: its stair heads. They follow the ground, and so does the
        /// ground level it keeps; its rails do not.
        /// </summary>
        static void Entrances(EntityManager em, Entity station, GroundChange change)
        {
            Transport.TransportFacility f = em.GetComponentData<Transport.TransportFacility>(station);
            f.Position.y += change.At(f.Position.x, f.Position.z);
            em.SetComponentData(station, f);
            if (!em.HasBuffer<Underground.StationEntrance>(station)) return;
            DynamicBuffer<Underground.StationEntrance> ways = em.GetBuffer<Underground.StationEntrance>(station);
            if (ways.Length == 0) return;
            s_Points.Clear();
            for (int i = 0; i < ways.Length; i++)
            {
                Underground.StationEntrance way = ways[i];
                s_Points.Add((way.Position.x, way.Position.z));
                way.Position.y += change.At(way.Position.x, way.Position.z);
                ways[i] = way;
            }
        }

        /// <summary>Trees in the forest stands uprooted or buried where the ground moved more than a tree takes.</summary>
        static void Forest(GroundChange change, ref GroundSettled settled)
        {
            ForestStands stands = ForestrySession.Current;
            if (stands == null) return;
            bool any = false;
            for (int j = 0; j < stands.CellsZ; j++)
            {
                float z = stands.CentreZ(j);
                if (z < change.MinZ || z > change.MaxZ) continue;
                for (int i = 0; i < stands.CellsX; i++)
                {
                    float x = stands.CentreX(i);
                    if (!change.Covers(x, z)) continue;
                    if (GroundMoveRules.Decide(GroundThing.Tree, GroundMove.At(change, x, z)) != GroundOutcome.Removed) continue;
                    if (stands.BurnAt(x, z, 1.0) > 0)
                    {
                        any = true;
                        settled.Removed++;
                    }
                }
            }

            if (any) stands.CanopyChanged();
        }

        // ------------------------------------------------------------------ a crater's bowl

        /// <summary>
        /// Removes everything standing within <paramref name="radiusM"/> of (x, z), a meteor's bowl (#839):
        /// buildings, service buildings, utility and transport facilities, placed assets, lines and poles,
        /// road and rail with their nodes, the forest. What can be damaged is first destroyed, so the toll
        /// counts it, then its record settled and it is taken away. Returns what it removed.
        /// With <paramref name="moved"/>, how far the ground went down, what lies deeper than that stays (#1818): tunnels,
        /// underground stations, buried pipes.
        /// </summary>
        public static GroundSettled ClearBowl(EntityManager em, float x, float z, float radiusM, DisasterHazard cause, int disasterId, GroundChange moved = null)
        {
            var settled = new GroundSettled();
            if (!(radiusM > 0f)) return settled;
            float r2 = radiusM * radiusM;
            bool In(float px, float pz) => (px - x) * (px - x) + (pz - z) * (pz - z) <= r2;

            // Buildings, by the centre of their footprint (as before).
            int buildings = 0;
            foreach ((ulong _, Entity e) in Ordered(em, ComponentType.ReadOnly<Building>()))
            {
                Building b = em.GetComponentData<Building>(e);
                if (!In(b.Footprint.Centre.x, b.Footprint.Centre.y)) continue;
                settled.Damage.Add(DisasterDamage.Hit(em, e, 1000, cause, disasterId, raise: true));
                DisasterDamage.BuildingGoing(em, e);
                em.DestroyEntity(e);
                buildings++;
            }

            if (buildings > 0) BuildingPlacement.Bump(em);
            settled.Removed += buildings;

            foreach ((ulong _, Entity e) in Ordered(em, ComponentType.ReadOnly<ServiceBuilding>()))
            {
                ServiceBuilding s = em.GetComponentData<ServiceBuilding>(e);
                if (!In(s.Position.x, s.Position.y)) continue;
                settled.Damage.Add(DisasterDamage.Hit(em, e, 1000, cause, disasterId, raise: true));
                DisasterDamage.Going(em, e);
                if (!ServiceBuildings.Remove(em, s.Id) && em.Exists(e)) em.DestroyEntity(e);
                settled.Removed++;
            }

            foreach (DamageTargetKind kind in DamageTargetKind.All)
            {
                var order = new List<(ulong id, Entity e)>();
                using (EntityQuery q = em.CreateEntityQuery(kind.Component))
                using (NativeArray<Entity> entities = q.ToEntityArray(Allocator.Temp))
                {
                    foreach (Entity e in entities) order.Add((kind.OrderOf(em, e), e));
                }

                order.Sort((a, b) => a.id.CompareTo(b.id));
                bool removed = false;
                foreach ((ulong _, Entity e) in order)
                {
                    if (!em.Exists(e)) continue;
                    s_Points.Clear();
                    kind.Footprint(em, e, s_Points);
                    if (s_Points.Count == 0 || !In(s_Points[0].x, s_Points[0].z)) continue;
                    if (moved != null && AlongLength.StationSpared(em, e, moved.At(s_Points[0].x, s_Points[0].z))) continue;
                    settled.Damage.Add(DisasterDamage.Hit(em, e, 1000, cause, disasterId, raise: true));
                    DisasterDamage.Going(em, e);
                    if (em.Exists(e)) kind.Remove(em, e); // a tree is uprooted by the blow itself
                    settled.Removed++;
                    removed = true;
                }

                if (removed) kind.Changed(em);
            }

            // Lines with an end in the bowl, then the poles and joints in it; of the buried ones, those dug up.
            var points = new HashSet<Entity>();
            HashSet<Entity> joints = moved != null ? BuriedJoints(em) : new HashSet<Entity>();
            var dugUp = new HashSet<Entity>();
            var pipesLeft = new HashSet<Entity>();
            foreach ((ulong _, Entity e) in Ordered(em, ComponentType.ReadOnly<UtilityPoint>()))
            {
                UtilityPoint p = em.GetComponentData<UtilityPoint>(e);
                if (In(p.Position.x, p.Position.z) && !joints.Contains(e)) points.Add(e);
            }

            bool lines = false;
            foreach ((ulong _, Entity e) in Ordered(em, ComponentType.ReadOnly<UtilityLine>()))
            {
                UtilityLine l = em.GetComponentData<UtilityLine>(e);
                bool dug = moved != null && DugUp(em, l, (px, pz) => In(px, pz) ? moved.At(px, pz) : 0f);
                if (!dug && !points.Contains(l.A) && !points.Contains(l.B))
                {
                    pipesLeft.Add(l.A);
                    pipesLeft.Add(l.B);
                    continue;
                }

                if (dug)
                {
                    dugUp.Add(l.A);
                    dugUp.Add(l.B);
                }

                settled.Damage.Add(DisasterDamage.Hit(em, e, 1000, cause, disasterId, raise: true));
                DisasterDamage.Going(em, e);
                em.DestroyEntity(e);
                lines = true;
            }

            foreach (Entity p in points)
            {
                if (em.Exists(p)) em.DestroyEntity(p);
            }

            // Joints in the bowl whose lines are all dug up go with them.
            foreach (Entity p in dugUp)
            {
                if (!joints.Contains(p) || pipesLeft.Contains(p) || !em.Exists(p)) continue;
                UtilityPoint joint = em.GetComponentData<UtilityPoint>(p);
                bool ofFacility = joint.Facility != Entity.Null && em.Exists(joint.Facility);
                if (In(joint.Position.x, joint.Position.z) && !ofFacility) em.DestroyEntity(p);
            }

            if (lines || points.Count > 0) BumpUtilities(em);

            // Road and rail with any of it in the bowl; their nodes go when nothing is left at them.
            foreach ((ulong _, Entity seg) in Ordered(em, ComponentType.ReadOnly<RoadSegment>()))
            {
                if (!em.Exists(seg)) continue;
                RoadSegment s = em.GetComponentData<RoadSegment>(seg);
                if (!Dug(em, seg, s, In, moved)) continue;
                settled.Damage.Add(DisasterDamage.Hit(em, seg, 1000, cause, disasterId, raise: true));
                DisasterDamage.Going(em, seg);
                RoadNetworkEditor.Bulldoze(em, seg);
            }

            // The forest in it.
            ForestStands stands = ForestrySession.Current;
            if (stands != null)
            {
                bool any = false;
                for (int j = 0; j < stands.CellsZ; j++)
                {
                    for (int i = 0; i < stands.CellsX; i++)
                    {
                        float sx = stands.CentreX(i), sz = stands.CentreZ(j);
                        if (In(sx, sz) && stands.BurnAt(sx, sz, 1.0) > 0) any = true;
                    }
                }

                if (any) stands.CanopyChanged();
            }

            return settled;
        }

        /// <summary>Whether any of a road or track in the bowl is dug out with it: not where it lies deep under the crater's floor.</summary>
        static bool Dug(EntityManager em, Entity seg, in RoadSegment s, Func<float, float, bool> inBowl, GroundChange moved)
        {
            Bezier3 curve = s.Curve;
            if (LengthHit.Along(s.Length, t =>
                {
                    float3 p = curve.Position(t);
                    return inBowl(p.x, p.z) ? 1 : 0;
                }).None) return false;
            if (moved == null || !s.Vertical.Tunnels()) return true;
            List<GroundPoint> points = AlongLength.Points(em, seg, s, moved);
            for (int k = 0; k < points.Count; k++)
            {
                float3 p = curve.Position(k / (float)(points.Count - 1));
                if (inBowl(p.x, p.z) && !(points[k].CoverM == points[k].CoverM && GroundReach.Held(points[k]))) return true;
            }

            return false;
        }

        // ------------------------------------------------------------------ helpers

        /// <summary>Entities with the component and a persistent id, in persistent-id order.</summary>
        static List<(ulong id, Entity e)> Ordered(EntityManager em, ComponentType type)
        {
            var order = new List<(ulong id, Entity e)>();
            using EntityQuery q = em.CreateEntityQuery(type, ComponentType.ReadOnly<PersistentId>());
            using NativeArray<Entity> entities = q.ToEntityArray(Allocator.Temp);
            using NativeArray<PersistentId> ids = q.ToComponentDataArray<PersistentId>(Allocator.Temp);
            for (int i = 0; i < entities.Length; i++) order.Add((ids[i].Value, entities[i]));
            order.Sort((a, b) => a.id.CompareTo(b.id));
            return order;
        }

        /// <summary>Tells the utility views and the network solve that the drawn networks changed.</summary>
        public static void BumpUtilities(EntityManager em)
        {
            Entity e = UtilityEditor.GetOrCreateNetworks(em);
            UtilityNetworks n = em.GetComponentData<UtilityNetworks>(e);
            n.Version++;
            em.SetComponentData(e, n);
        }
    }
}
