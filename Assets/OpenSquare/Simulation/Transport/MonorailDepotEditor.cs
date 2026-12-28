using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Rules;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Zoning;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Transport
{
    /// <summary>
    /// Builds and takes down monorail depots (issue #1145, <see cref="MonorailDepots"/>):
    /// the player clicks the line's beam where the switch goes, then where the yard
    /// goes. A line runs only the trains the depots on its beams (or on the beams of
    /// the lines it shares them with) have room for, save a line from before depots
    /// (<see cref="MonorailLine.NoDepot"/>). Every change bumps
    /// <see cref="MonorailNetwork.Version"/>.
    /// </summary>
    public static class MonorailDepotEditor
    {
        /// <summary>Every monorail depot, by number.</summary>
        public static List<(Entity entity, MonorailDepot depot)> Depots(EntityManager em)
        {
            var list = new List<(Entity, MonorailDepot)>();
            using (var query = em.CreateEntityQuery(typeof(MonorailDepot)))
            using (NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity e in entities)
                {
                    list.Add((e, em.GetComponentData<MonorailDepot>(e)));
                }
            }

            list.Sort((a, b) => a.Item2.Number.CompareTo(b.Item2.Number));
            return list;
        }

        /// <summary>A depot as built, as <see cref="MonorailDepots.Plan"/> laid it out.</summary>
        public static MonorailDepotLayout Built(EntityManager em, Entity e)
        {
            MonorailDepot d = em.GetComponentData<MonorailDepot>(e);
            var layout = new MonorailDepotLayout
            {
                Switch = d.Switch,
                SwitchX = d.SwitchPosition.x, SwitchY = d.SwitchPosition.y, SwitchZ = d.SwitchPosition.z,
                SwitchDirX = d.SwitchDirection.x, SwitchDirZ = d.SwitchDirection.y, Side = d.Side,
                YardX = d.Yard.x, YardGround = d.Yard.y, YardZ = d.Yard.z, YardY = d.YardY,
                YardDirX = d.YardDirection.x, YardDirZ = d.YardDirection.y, YardLength = d.YardLength, YardWidth = d.YardWidth,
                Bays = d.Bays, AccessMetres = d.AccessMetres, RampMetres = d.RampMetres,
            };
            if (em.HasBuffer<MonorailDepotPoint>(e))
            {
                foreach (MonorailDepotPoint p in em.GetBuffer<MonorailDepotPoint>(e, true))
                {
                    layout.Access.Add(new MonorailSupport(p.Position.x, p.Position.y, p.Position.z, false, p.Pier));
                    if (p.Pier) layout.Piers++;
                }
            }

            return layout;
        }

        /// <summary>The depots' switches on line <paramref name="number"/>'s beam, as branches' are, so nothing else is built at them.</summary>
        public static void AddSwitchesOn(EntityManager em, int number, List<MonorailSwitchAt> list)
        {
            foreach ((Entity _, MonorailDepot d) in Depots(em))
            {
                if (d.Line != number || !d.Switch) continue;
                float dx = d.SwitchDirection.x, dz = d.SwitchDirection.y;
                // Taken as three-way: no branch shares a depot's switch.
                list.Add(new MonorailSwitchAt
                {
                    X = d.SwitchPosition.x, Z = d.SwitchPosition.z, DirX = dx, DirZ = dz, SideX = d.Side * dz, SideZ = -d.Side * dx, ThreeWay = true,
                });
            }
        }

        /// <summary>Why line <paramref name="number"/> may not be taken down because a depot leaves its beam, or null.</summary>
        public static string RemoveRefusal(EntityManager em, int number)
        {
            foreach ((Entity _, MonorailDepot d) in Depots(em))
            {
                if (d.Line == number)
                {
                    // TRANSLATORS: refusal when taking down a monorail line that a depot's access beam leaves from.
                    return Translations.Mark("A depot is reached from this line's beams: take the depot down first.");
                }
            }

            return null;
        }

        /// <summary>
        /// The bays of the depots on the beams of line <paramref name="number"/> and the lines
        /// it shares beams with (<see cref="MonorailEditor.Family"/>).
        /// </summary>
        public static int FamilyBays(EntityManager em, int number)
        {
            var family = new HashSet<int> { number };
            foreach ((Entity _, MonorailLine l) in MonorailEditor.Family(em, number)) family.Add(l.Number);
            int bays = 0;
            foreach ((Entity _, MonorailDepot d) in Depots(em))
            {
                if (family.Contains(d.Line)) bays += math.max(0, d.Bays);
            }

            return bays;
        }

        /// <summary>
        /// How many of line <paramref name="number"/>'s trains run (issue #1145,
        /// <see cref="MonorailDepots.InService"/>): all of them for a line from before
        /// depots; else those its family's depots have room for, the lines taking their
        /// bays in order of number.
        /// </summary>
        public static int InService(EntityManager em, int number)
        {
            var lines = MonorailEditor.Family(em, number);
            Entity self = MonorailEditor.FindLine(em, number);
            if (self == Entity.Null) return 0;
            if (BeingDug(em, self)) return 0;   // its tunnels, or those of a line it runs on (#1679)
            lines.Add((self, em.GetComponentData<MonorailLine>(self)));
            lines.Sort((a, b) => a.line.Number.CompareTo(b.line.Number));
            var trains = new List<int>(lines.Count);
            var kept = new List<bool>(lines.Count);
            int at = 0;
            for (int i = 0; i < lines.Count; i++)
            {
                MonorailLine l = lines[i].line;
                MonorailType type = MonorailCatalog.Type(l.TypeId);
                trains.Add(type == null ? 0 : Monorails.ClampTrains(type, MonorailEditor.Built(em, lines[i].entity).CycleSeconds(type), l.Trains));
                kept.Add(l.NoDepot);
                if (l.Number == number) at = i;
            }

            return MonorailDepots.InService(trains, kept, FamilyBays(em, number))[at];
        }

        static bool BeingDug(EntityManager em, Entity line)
        {
            if (Underground.LineTunnels.UnderConstruction(em, line)) return true;
            MonorailLine l = em.GetComponentData<MonorailLine>(line);
            foreach (int host in new[] { l.Shared > 0 ? l.Host : 0, l.EndShared > 0 ? l.EndHost : 0 })
            {
                Entity e = host == 0 ? Entity.Null : MonorailEditor.FindLine(em, host);
                if (e != Entity.Null && Underground.LineTunnels.UnderConstruction(em, e)) return true;
            }

            return false;
        }

        /// <summary>
        /// Lays out a depot whose switch is where the player clicked on a line's beam
        /// (<paramref name="click"/>) and whose yard lies toward <paramref name="yard"/>;
        /// <paramref name="line"/> is that line's number (0 when the click is on none).
        /// </summary>
        public static MonorailDepotLayout Plan(EntityManager em, float3 click, float3 yard, out int line, out MonorailType type)
        {
            type = null;
            line = MonorailEditor.LineNear(em, click, MonorailJunctions.SnapMetres);
            Entity e = line == 0 ? Entity.Null : MonorailEditor.FindLine(em, line);
            if (e == Entity.Null)
            {
                // TRANSLATORS: in the monorail depot tool, when the first click is not on a monorail's beam.
                return new MonorailDepotLayout { Problem = Translations.Mark("Click on a monorail's beam to place the depot's switch.") };
            }

            MonorailLine l = em.GetComponentData<MonorailLine>(e);
            type = MonorailCatalog.Type(l.TypeId);
            if (MonorailEditor.BelowGround(em, e, l, new MonorailWaypoint(click.x, click.z, false))) return new MonorailDepotLayout { Problem = MonorailEditor.NoSwitchBelow };
            List<MonorailSupport> beam = MonorailEditor.OwnBeam(em, e, l);
            return MonorailDepots.Plan(type, beam, l.Shared, click.x, click.z, yard.x, yard.z, MonorailEditor.SwitchesOn(em, line), MonorailEditor.Ground);
        }

        /// <summary>
        /// Why a depot may not be built so (translated wording, marked), or null with its
        /// layout: on a monorail of the kind asked (<paramref name="typeId"/>, or any when
        /// null), its access beam and yard on the map, the yard on dry land outside
        /// protected land, and clear of buildings, roads, other monorails and other depots.
        /// </summary>
        public static string Check(EntityManager em, string typeId, float3 click, float3 yard, bool editor, out MonorailDepotLayout layout, out int line)
        {
            line = 0;
            layout = null;
            if (FeatureGate.Refusal(em, MonorailEditor.Feature, editor) is string locked)
            {
                return locked;
            }

            layout = Plan(em, click, yard, out line, out MonorailType type);
            if (!layout.Ok)
            {
                return layout.Problem;
            }

            if (!string.IsNullOrEmpty(typeId) && type.Id != typeId)
            {
                // TRANSLATORS: in the monorail depot tool, when the depot's kind (straddle or suspended) is not the line's.
                return Translations.Mark("A depot serves monorails of its own kind.");
            }

            Rect2 yardRect = YardRect(layout);
            if (MapSession.HasMap)
            {
                TerrainMap map = MapSession.Current;
                foreach (MonorailSupport p in layout.Access)
                {
                    if (!map.Definition.Contains(new float2(p.X, p.Z))) return Translations.Mark("Outside the map.");
                }

                foreach ((float X, float Z) c in MonorailDepots.YardCorners(layout))
                {
                    if (!map.Definition.Contains(new float2(c.X, c.Z))) return Translations.Mark("Outside the map.");
                    if (map.IsWater(new float2(c.X, c.Z)))
                    {
                        // TRANSLATORS: in the monorail depot tool.
                        return Translations.Mark("A depot's yard cannot stand in water.");
                    }
                }

                string refusal = Core.Terrain.Layers.ProtectedAreas.BuildingRefusal(map, yardRect.Centre, Core.Terrain.Layers.ProtectedBuilding.Transport, editor);
                if (refusal != null) return refusal;
                if (map.IsWater(yardRect.Centre)) return Translations.Mark("A depot's yard cannot stand in water.");
            }

            if (TransportEditor.OverlapsBuilding(em, yardRect)) return Translations.Mark("Buildings are in the way.");
            if (TransportEditor.OverlapsRoad(em, yardRect)) return Translations.Mark("A road or railway runs through it.");
            if (TransportEditor.OverlapsUtility(em, yardRect)) return Translations.Mark("Buildings are in the way.");
            if (Freight.FreightZones.BuildingRefusal(em, yardRect) is string goods) return goods; // #1363

            // The access beam: its piers and spans clear of buildings (it may cross roads, as a line's beam does).
            MonorailType t = type;
            for (int i = 1; i < layout.Access.Count; i++)
            {
                MonorailSupport a = layout.Access[i - 1], b = layout.Access[i];
                float2 pa = new float2(a.X, a.Z), pb = new float2(b.X, b.Z);
                float2 d = pb - pa;
                float len = math.length(d);
                if (len < 1e-3f) continue;
                var span = new Rect2((pa + pb) * 0.5f, d / len, new float2(t.BeamGaugeM * 0.25f + MonorailEditor.BeamClearance, len * 0.5f));
                if (TransportEditor.OverlapsBuilding(em, span)) return Translations.Mark("Buildings are in the way of the beam.");
                if (i >= layout.Access.Count - 2 && TransportEditor.OverlapsRoad(em, span))
                {
                    // TRANSLATORS: in the monorail depot tool, where the ramp's foot would land on a road.
                    return Translations.Mark("The ramp down to the depot would come down on a road.");
                }
            }

            // Over or under the roads and bridges it crosses with room to spare, as a line's beam (#1765).
            if (Roads.OtherLines.RoadRefusal(em, Roads.OtherLines.Of(t, layout.Access, null)) is string road) return road;

            // Other monorails' beams (not the one it leaves, where it leaves it) and other depots.
            foreach ((Entity e, MonorailLine other) in MonorailEditor.Lines(em))
            {
                List<MonorailSupport> o = MonorailEditor.Supports(em, e);
                MonorailType ot = MonorailCatalog.Type(other.TypeId);
                float clearance = ((ot?.BeamGaugeM ?? 4f) + t.BeamGaugeM) * 0.5f + 2f;
                // What a line shares with the ones it starts and ends on is theirs, checked with them.
                for (int j = other.Shared + 1; j < o.Count - other.EndShared; j++)
                {
                    float2 oa = new float2(o[j - 1].X, o[j - 1].Z), ob = new float2(o[j].X, o[j].Z);
                    // Its own line's beam it leaves: only the yard is checked against it, past the switch.
                    int from = other.Number == line ? layout.Access.Count : 0;
                    for (int i = math.max(1, from); i < layout.Access.Count; i++)
                    {
                        if (SegmentsNear(new float2(layout.Access[i - 1].X, layout.Access[i - 1].Z), new float2(layout.Access[i].X, layout.Access[i].Z), oa, ob, clearance))
                        {
                            return Translations.Mark("Another monorail is in the way.");
                        }
                    }

                    if (FunicularLines.DistanceToSegment(yardRect.Centre, oa, ob) < math.length(yardRect.HalfSize) + clearance
                        && Rect2.Overlap(yardRect, new Rect2((oa + ob) * 0.5f, ob - oa, new float2(clearance * 0.5f, math.length(ob - oa) * 0.5f))))
                    {
                        return Translations.Mark("Another monorail is in the way.");
                    }
                }
            }

            foreach ((Entity e, MonorailDepot _) in Depots(em))
            {
                if (Rect2.Overlap(yardRect, YardRect(Built(em, e))))
                {
                    // TRANSLATORS: in the monorail depot tool.
                    return Translations.Mark("Another depot is in the way.");
                }
            }

            return null;
        }

        /// <summary>The yard's footprint on the map.</summary>
        public static Rect2 YardRect(MonorailDepotLayout d) =>
            new Rect2(new float2(d.YardX, d.YardZ), new float2(d.YardDirX, d.YardDirZ), new float2(d.YardWidth * 0.5f, d.YardLength * 0.5f));

        static bool SegmentsNear(float2 a, float2 b, float2 c, float2 d, float clearance) =>
            FunicularLines.DistanceToSegment(a, c, d) < clearance || FunicularLines.DistanceToSegment(b, c, d) < clearance
            || FunicularLines.DistanceToSegment(c, a, b) < clearance || FunicularLines.DistanceToSegment(d, a, b) < clearance
            || Cross(a, b, c, d);

        static bool Cross(float2 a, float2 b, float2 c, float2 d)
        {
            float2 r = b - a, s = d - c;
            float den = r.x * s.y - r.y * s.x;
            if (math.abs(den) < 1e-6f) return false;
            float2 q = c - a;
            float t = (q.x * s.y - q.y * s.x) / den, u = (q.x * r.y - q.y * r.x) / den;
            return t > 0f && t < 1f && u > 0f && u < 1f;
        }

        /// <summary>
        /// Builds a depot (see <see cref="Check"/>); returns it, or Entity.Null with the
        /// reason. <paramref name="costCents"/> is what it cost (0 in the scenario editor).
        /// </summary>
        public static Entity AddDepot(EntityManager em, string typeId, float3 click, float3 yard, bool editor, out string reason, out long costCents)
        {
            costCents = 0;
            reason = Check(em, typeId, click, yard, editor, out MonorailDepotLayout layout, out int line);
            if (reason != null)
            {
                return Entity.Null;
            }

            Entity lineEntity = MonorailEditor.FindLine(em, line);
            MonorailType type = MonorailCatalog.Type(em.GetComponentData<MonorailLine>(lineEntity).TypeId);
            Entity networkEntity = MonorailEditor.GetOrCreateNetwork(em);
            MonorailNetwork network = em.GetComponentData<MonorailNetwork>(networkEntity);
            int number = math.max(1, network.NextDepot);
            network.NextDepot = number + 1;
            em.SetComponentData(networkEntity, network);

            costCents = editor ? 0 : layout.BuildCents(type);
            Entity e = em.CreateEntity(typeof(MonorailDepot));
            PersistentIds.Assign(em, e);
            em.SetComponentData(e, new MonorailDepot
            {
                Number = number, Type = new FixedString32Bytes(type.Id), Line = line,
                Switch = layout.Switch, SwitchPosition = new float3(layout.SwitchX, layout.SwitchY, layout.SwitchZ),
                SwitchDirection = new float2(layout.SwitchDirX, layout.SwitchDirZ), Side = layout.Side,
                Yard = new float3(layout.YardX, layout.YardGround, layout.YardZ), YardY = layout.YardY,
                YardDirection = new float2(layout.YardDirX, layout.YardDirZ), YardLength = layout.YardLength, YardWidth = layout.YardWidth,
                Bays = layout.Bays, AccessMetres = layout.AccessMetres, RampMetres = layout.RampMetres, CostCents = costCents,
            });
            DynamicBuffer<MonorailDepotPoint> access = em.AddBuffer<MonorailDepotPoint>(e);
            foreach (MonorailSupport s in layout.Access)
            {
                access.Add(new MonorailDepotPoint { Position = new float3(s.X, s.Y, s.Z), Pier = s.Pier });
            }

            MonorailEditor.Touch(em);
            return e;
        }

        public static Entity FindDepot(EntityManager em, int number)
        {
            foreach ((Entity e, MonorailDepot d) in Depots(em))
            {
                if (d.Number == number) return e;
            }

            return Entity.Null;
        }

        /// <summary>The depot whose yard or access beam is within <paramref name="radius"/> of a point (the nearest), or 0.</summary>
        public static int DepotNear(EntityManager em, float3 p, float radius)
        {
            int best = 0;
            float bestDistance = radius;
            foreach ((Entity e, MonorailDepot d) in Depots(em))
            {
                MonorailDepotLayout l = Built(em, e);
                Rect2 yard = YardRect(l);
                float2 local = new float2(math.dot(p.xz - yard.Centre, yard.Right), math.dot(p.xz - yard.Centre, yard.Forward));
                float2 outside = math.max(math.abs(local) - yard.HalfSize, 0f);
                float dist = math.length(outside);
                for (int i = 1; i < l.Access.Count; i++)
                {
                    dist = math.min(dist, FunicularLines.DistanceToSegment(p.xz, new float2(l.Access[i - 1].X, l.Access[i - 1].Z), new float2(l.Access[i].X, l.Access[i].Z)));
                }

                if (dist < bestDistance)
                {
                    bestDistance = dist;
                    best = d.Number;
                }
            }

            return best;
        }

        /// <summary>Takes a depot down. Returns whether there was one.</summary>
        public static bool RemoveDepot(EntityManager em, int number)
        {
            Entity e = FindDepot(em, number);
            if (e == Entity.Null) return false;
            em.DestroyEntity(e);
            MonorailEditor.Touch(em);
            return true;
        }

        /// <summary>What the city pays a year to keep every monorail depot (its switch, access beam and yard), cents.</summary>
        public static long UpkeepYearCents(EntityManager em)
        {
            long total = 0;
            foreach ((Entity e, MonorailDepot d) in Depots(em))
            {
                MonorailType type = MonorailCatalog.Type(d.TypeId);
                if (type != null) total += Built(em, e).UpkeepYearCents(type);
            }

            return total;
        }
    }
}
