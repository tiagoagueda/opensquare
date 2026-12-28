using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Disasters;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Notifications;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Shipping;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Underground;
using OpenSquare.Simulation.Disasters;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Transport;
using OpenSquare.Simulation.Underground;
using OpenSquare.Simulation.Utilities;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Vector2 = System.Numerics.Vector2;
using Vector3 = System.Numerics.Vector3;

namespace OpenSquare.Simulation.Shipping
{
    /// <summary>A canal carried on a bridge (#1765, <see cref="CanalBridges"/>); its line is in <see cref="CanalBridgePoint"/>, its spans in <see cref="CanalBridgeSpan"/>.</summary>
    public struct CanalBridge : IComponentData
    {
        /// <summary>Shown to the player: canal bridge 1, 2...</summary>
        public int Number;

        /// <summary>Its boats: an index into <see cref="TunnelLineProfiles.CanalBoats"/>.</summary>
        public byte Boat;

        public bool TwoWay, Towpath;

        /// <summary>Its design.</summary>
        public BridgeForm Form;

        /// <summary>Its water's height, the same from end to end.</summary>
        public float Level;

        /// <summary>Where the canal's own water ends, metres along the line.</summary>
        public float From, To;

        /// <summary>What building it costs, its approaches apart, cents: what its repairs are reckoned from, also where it was built free.</summary>
        public long ValueCents;

        /// <summary>What the city paid for it, its approaches included, cents: what comes back when it is undone or soon taken down.</summary>
        public long PaidCents;

        /// <summary>When it was ordered, calendar ms; -1 where that is not known.</summary>
        public long BuiltMs;

        /// <summary>Days building it takes at the ordinary pace.</summary>
        public int Days;

        public long WorksStartMs;

        /// <summary>Days its works take; 0 once it is built.</summary>
        public int WorksDays;

        /// <summary>Its works take it down: it carries no water, and is gone when they end.</summary>
        public bool ComingDown;

        /// <summary>The day it was finished.</summary>
        public long OpenedDay;

        /// <summary>The stop gates at its ends are shut and the trough is drained.</summary>
        public bool Shut;

        public readonly bool UnderConstruction => WorksDays > 0 && !ComingDown;

        /// <summary>When its works end, calendar ms.</summary>
        public readonly long WorksEndMs => WorksStartMs + WorksDays * GameCalendar.MsPerDay;
    }

    [InternalBufferCapacity(0)]
    public struct CanalBridgePoint : IBufferElementData
    {
        public float2 At;
    }

    [InternalBufferCapacity(0)]
    public struct CanalBridgeSpan : IBufferElementData
    {
        public float From, To;
        public BridgeType Type;
        public byte Above;
        public BridgeForm Form;
        public BridgePierForm Pier;
    }

    /// <summary>A canal bridge as it would be built.</summary>
    public sealed class CanalBridgePlan
    {
        public CanalBridgeShape Shape;
        public BridgeForm Form;

        /// <summary>The bridge and its gates, and with the digging of its approaches.</summary>
        public long ValueCents, CostCents;

        public int Days;

        /// <summary>Metres on spans, and the longest of them.</summary>
        public float Length, LongestSpan;
    }

    /// <summary>
    /// Canal bridges: checked, built, put on the boats' network once they are open and taken off it while they are dry.
    /// Main thread.
    /// </summary>
    public static class CanalBridgeLines
    {
        /// <summary>Budget line of their upkeep.</summary>
        public const string UpkeepId = "waterworks.canal-bridges";

        /// <summary>Changes whenever one is built, opened, shut, broken, mended, taken out or loaded.</summary>
        public static uint Version { get; private set; }

        public static void Touch() => Version++;

        /// <summary>Every canal bridge, by number.</summary>
        public static List<(Entity entity, CanalBridge bridge)> All(EntityManager em)
        {
            var list = new List<(Entity, CanalBridge)>();
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<CanalBridge>());
            if (query.IsEmpty) return list;
            using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
            foreach (Entity e in entities) list.Add((e, em.GetComponentData<CanalBridge>(e)));
            list.Sort((a, b) => a.Item2.Number.CompareTo(b.Item2.Number));
            return list;
        }

        public static Entity Find(EntityManager em, int number)
        {
            foreach ((Entity e, CanalBridge b) in All(em))
            {
                if (b.Number == number) return e;
            }

            return Entity.Null;
        }

        public static List<Vector2> Line(EntityManager em, Entity e)
        {
            var line = new List<Vector2>();
            foreach (CanalBridgePoint p in em.GetBuffer<CanalBridgePoint>(e, true)) line.Add(new Vector2(p.At.x, p.At.y));
            return line;
        }

        // ------------------------------------------------------------------ as they stand

        static readonly List<CanalBridgeShape> s_Shapes = new List<CanalBridgeShape>();
        static (ulong world, uint version, BridgeRules rules) s_ShapesKey;

        /// <summary>Every canal bridge as it stands, by number; kept until one changes. Shared: do not change it.</summary>
        public static List<CanalBridgeShape> Shapes(EntityManager em)
        {
            (ulong, uint, BridgeRules) key = (em.World.SequenceNumber, Version, BridgeRules.Current);
            if (s_ShapesKey.Equals(key)) return s_Shapes;
            s_ShapesKey = key;
            s_Shapes.Clear();
            foreach ((Entity e, CanalBridge _) in All(em))
            {
                if (Shape(em, e) is CanalBridgeShape shape) s_Shapes.Add(shape);
            }

            return s_Shapes;
        }

        /// <summary>One canal bridge as it stands, or null.</summary>
        public static CanalBridgeShape Shape(EntityManager em, Entity e)
        {
            CanalBridge b = em.GetComponentData<CanalBridge>(e);
            DynamicBuffer<CanalBridgePoint> line = em.GetBuffer<CanalBridgePoint>(e, true);
            if (!CanalBridges.IsClass(b.Boat) || line.Length < 2) return null;
            var shape = new CanalBridgeShape
            {
                Number = b.Number, Boat = b.Boat, From = b.From, To = b.To, Rules = CanalBridges.Rules(b.Boat),
                Path = CanalBridgeShape.Line(line[0].At, line[line.Length - 1].At, b.Level),
                Section = CanalBridges.Section(b.Boat, b.TwoWay, b.Towpath, b.Form),
            };
            foreach (CanalBridgeSpan s in em.GetBuffer<CanalBridgeSpan>(e, true)) shape.Spans.Add(new BridgeSpan(s.From, s.To, s.Type, s.Above != 0, s.Form, s.Pier));
            return shape;
        }

        /// <summary>The canal bridges that reach into a box (min.x, min.z, max.x, max.z).</summary>
        public static List<CanalBridgeShape> Near(EntityManager em, float4 box)
        {
            var near = new List<CanalBridgeShape>();
            foreach (CanalBridgeShape s in Shapes(em))
            {
                float2 a = s.Path.PositionAt(s.From).xz, b = s.Path.PositionAt(s.To).xz;
                float2 min = math.min(a, b) - s.HalfWidth, max = math.max(a, b) + s.HalfWidth;
                if (max.x >= box.x && min.x <= box.z && max.y >= box.y && min.y <= box.w) near.Add(s);
            }

            return near;
        }

        /// <summary>The foundations under their piers, for the underground index.</summary>
        public static void AddFoundations(EntityManager em, List<UndergroundVolume> into)
        {
            if (PlacedUnderground.Unlisted) return;
            foreach ((Entity e, CanalBridge _) in All(em)) Shape(em, e)?.AddFoundations((long)PersistentIds.Of(em, e), into);
        }

        // ------------------------------------------------------------------ building

        /// <summary>
        /// Why a canal bridge cannot be built along a line (English, marked for translation, or translated where it holds a
        /// figure), or null; <paramref name="plan"/> is the bridge as it would be. <paramref name="form"/> is the design asked
        /// for, or <see cref="BridgeForm.Standard"/> for the cheapest that can be built there.
        /// </summary>
        public static string Check(EntityManager em, IReadOnlyList<float2> points, int boat, bool twoWay, bool towpath, BridgeForm form, bool editor, out CanalBridgePlan plan)
        {
            plan = null;
            if (!MapSession.HasMap) return Translations.Mark("No map is open.");
            TerrainMap map = MapSession.Current;
            var line = new List<Vector2>();
            foreach (float2 p in points)
            {
                if (!map.Definition.Contains(p)) return Translations.Mark("Outside the map.");
                line.Add(new Vector2(p.x, p.y));
            }

            float a = points.Count > 0 ? StillWater(map, points[0]) : float.NaN, b = points.Count > 0 ? StillWater(map, points[points.Count - 1]) : float.NaN;
            string no = CanalBridges.Refusal(line, boat, a, b);
            if (no != null) return no;
            if (map.Definition.IsTidal(a) || map.Definition.IsTidal(b))
            {
                // TRANSLATORS: Why a canal bridge (an aqueduct for boats) cannot be built.
                return Translations.Mark("The tide would rise and fall on the canal bridge: join it to still water.");
            }

            BridgeRules rules = CanalBridges.Rules(boat);
            if (form != BridgeForm.Standard && !CanalBridges.IsDesign(rules.FormOf(BridgeType.Girder, form))) return Translations.Mark("This bridge design does not carry a canal.");
            float level = (a + b) * 0.5f;
            BridgePath path = CanalBridgeShape.Line(points[0], points[1], level);
            BridgeStation[] stations = path.Stations(map);
            if (!CanalBridges.Dry(stations, level, out int first, out int last)) return Translations.Mark("There is no valley, road or water to cross here: dig an open canal.");
            var dry = new List<BridgeStation>();
            for (int i = first; i <= last; i++) dry.Add(stations[i]);
            int year = editor ? 0 : UtilityEditor.GameYear(em) ?? 0;
            BridgeDesign design = CanalBridges.Design(dry, half => RoadNetworkEditor.CanalBridgeObstacles(em, path, half), boat, twoWay, towpath, form, year, rules, out BridgeForm used);
            if (!design.Valid) return Sentence(RoadNetworkEditor.CanalBridgeIssue(design));
            float from = stations[first].Along, to = stations[last].Along;
            no = CanalBridges.Refusal(design, from, to, twoWay);
            if (no != null) return no;

            var shape = new CanalBridgeShape { Boat = boat, Path = path, From = from, To = to, Rules = rules, Section = CanalBridges.Section(boat, twoWay, towpath, used) };
            float longest = 0f;
            foreach (BridgeStructure s in design.Structures)
            {
                shape.Spans.AddRange(s.Spans);
                foreach (BridgeSpan span in s.Spans) longest = math.max(longest, span.Length);
            }

            // The other lines and the roads, by the checks a monorail or a funicular has; then the underground and the height limits.
            no = OtherLines.RoadRefusal(em, shape.Parts()) ?? OtherLines.RoadRefusal(em, shape.Solids(overGround: true)) ?? OtherLines.LineRefusal(em, shape) ?? UndergroundRefusal(em, map, shape);
            if (no != null) return no;
            float3 start = path.PositionAt(from), end = path.PositionAt(to);
            no = OverheadStructures.LineHeightRefusal(new[] { (start.x, start.z, level), (end.x, end.z, level) }, shape.HalfWidth);
            if (no != null) return no;

            plan = new CanalBridgePlan
            {
                Shape = shape, Form = used, ValueCents = CanalBridges.CostCents(design, shape.Section), Length = (float)design.Length, LongestSpan = longest,
                Days = (int)math.ceil(RoadWorksRules.Current.StructureDays(design.Quantities)),
            };
            plan.CostCents = plan.ValueCents + Dig(map, shape, editor, apply: false);
            return null;
        }

        static float StillWater(TerrainMap map, float2 at) => map.WaterDepthAt(at) > 0.05f ? map.WaterSurfaceAt(at) : float.NaN;

        static string Sentence(in BridgeIssue issue) => issue.Kind == BridgeIssueKind.LowClearance && issue.Over != ObstacleKind.Support
            // TRANSLATORS: Why a canal bridge (an aqueduct for boats) cannot be built. {0} is what it crosses (the water, a road); {1} is a length
            ? Translations.T("The canal's trough would be too low over {0}: {1} short of the room it needs.", BuildProblemText.ObstacleName(issue.Over), DisplayUnits.Length(issue.Short))
            : BuildProblemText.BridgeSentence(issue, false, null);

        /// <summary>Whether a place along the line is on a span.</summary>
        static bool OnSpan(CanalBridgeShape shape, float along)
        {
            foreach (BridgeSpan s in shape.Spans)
            {
                if (along >= s.From && along <= s.To) return true;
            }

            return false;
        }

        /// <summary>The canal's bed between its water and the bridge, where it lies below the ground: what is dug there costs, cents, dug when <paramref name="apply"/>.</summary>
        static long Dig(TerrainMap map, CanalBridgeShape shape, bool editor, bool apply)
        {
            (float3[] bed, bool[] leave) = Bed(map, shape, out bool any);
            if (!any) return 0;
            TerraformResult dug = RoadGrading.GradeOutsideTunnels(map, bed, null, leave, shape.HalfWidth, editor ? TerraformContext.ScenarioEditor : TerraformContext.Game, apply);
            return (long)math.round(dug.Cost * 100.0);
        }

        static (float3[] bed, bool[] leave) Bed(TerrainMap map, CanalBridgeShape shape, out bool any)
        {
            float3[] points = shape.Path.Points;
            var bed = new float3[points.Length];
            var leave = new bool[points.Length];
            any = false;
            for (int i = 0; i < points.Length; i++)
            {
                float along = shape.Path.Along[i];
                bed[i] = points[i] - new float3(0f, shape.Section.Depth, 0f);
                // Up to one point into the canal's own water, so that no bank is left between the two.
                leave[i] = along < shape.From - CanalBridges.Step - 0.01f || along > shape.To + CanalBridges.Step + 0.01f || OnSpan(shape, along) || bed[i].y >= map.HeightAt(bed[i].xz);
                any |= !leave[i];
            }

            return (bed, leave);
        }

        /// <summary>Why the bridge's foundations and cuttings cannot go into the ground there, or null. Pipes and cables are led round them, as under a road's bridge.</summary>
        static string UndergroundRefusal(EntityManager em, TerrainMap map, CanalBridgeShape shape)
        {
            var own = new List<UndergroundVolume>();
            shape.AddFoundations(0, own);
            (float3[] bed, bool[] leave) = Bed(map, shape, out bool _);
            for (int i = 1; i < bed.Length; i++)
            {
                if (leave[i] || leave[i - 1]) continue;
                float top = math.max(map.HeightAt(bed[i].xz), map.HeightAt(bed[i - 1].xz)), middle = (top + bed[i].y) * 0.5f;
                own.Add(new UndergroundVolume(new UndergroundOwner(UndergroundKind.Foundation, 0, BridgeUnderground.BuiltDetail),
                    new Vector3(bed[i - 1].x, middle, bed[i - 1].z), new Vector3(bed[i].x, middle, bed[i].z), shape.HalfWidth, top - middle));
            }

            float2 a = shape.Path.PositionAt(shape.From).xz, b = shape.Path.PositionAt(shape.To).xz;
            foreach (Clash c in ClashCheck.Find(own, UndergroundIndex.CollectNear(em, new float4(math.min(a, b), math.max(a, b)), shape.HalfWidth + 20f)))
            {
                if (c.Owner.Kind != UndergroundKind.UtilityLine) return UndergroundIndex.BlockedText(c.Owner);
            }

            return null;
        }

        /// <summary>Builds one; Entity.Null and the reason when it cannot be. <paramref name="cents"/> is what it cost (0 in the scenario editor, where it stands at once).</summary>
        public static Entity Build(EntityManager em, IReadOnlyList<float2> points, int boat, bool twoWay, bool towpath, BridgeForm form, bool editor, out string reason, out long cents)
        {
            cents = 0;
            reason = Check(em, points, boat, twoWay, towpath, form, editor, out CanalBridgePlan plan);
            if (reason != null) return Entity.Null;
            if (!editor) cents = plan.CostCents;
            int number = 1;
            foreach ((Entity _, CanalBridge b) in All(em)) number = math.max(number, b.Number + 1);
            TunnelConstructionSystem.Schedule(em, editor ? TerraformContext.ScenarioEditor : TerraformContext.Game, plan.Days, out long start, out int days);
            Entity e = em.CreateEntity();
            PersistentIds.Assign(em, e);
            CanalBridgeShape shape = plan.Shape;
            em.AddComponentData(e, new CanalBridge
            {
                Number = number, Boat = (byte)boat, TwoWay = twoWay, Towpath = towpath, Form = plan.Form, Level = shape.Level, From = shape.From, To = shape.To,
                ValueCents = plan.ValueCents, PaidCents = cents, BuiltMs = NowMs(em), Days = plan.Days, WorksStartMs = start, WorksDays = days, OpenedDay = days > 0 ? 0 : BridgeOperations.Today(em),
            });
            DynamicBuffer<CanalBridgePoint> line = em.AddBuffer<CanalBridgePoint>(e);
            foreach (float2 p in points) line.Add(new CanalBridgePoint { At = p });
            DynamicBuffer<CanalBridgeSpan> spans = em.AddBuffer<CanalBridgeSpan>(e);
            foreach (BridgeSpan s in shape.Spans) spans.Add(new CanalBridgeSpan { From = s.From, To = s.To, Type = s.Type, Above = s.Above ? (byte)1 : (byte)0, Form = s.Form, Pier = s.Pier });
            Dig(MapSession.Current, shape, editor, apply: true);
            Touch();
            return e;
        }

        static long NowMs(EntityManager em)
        {
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<SimClock>());
            return q.CalculateEntityCount() == 1 ? q.GetSingleton<SimClock>().CalendarMs : -1;
        }

        /// <summary>
        /// What taking one down does to the city's money, cents (more than nothing comes back, less is paid), and the days it
        /// takes. As for a road's bridge: within the days of refund (<see cref="RoadCostRules.RefundDays"/>) it goes at once
        /// and what was paid comes back; later it is works, priced and timed by its deck.
        /// </summary>
        public static long RemovalCents(EntityManager em, Entity e, out int days)
        {
            days = 0;
            CanalBridge b = em.GetComponentData<CanalBridge>(e);
            RoadCostRules money = RoadCostRules.Current;
            long now = NowMs(em), age = now < 0 || b.BuiltMs < 0 ? -1 : now - b.BuiltMs, back = money.DemolitionCents(0, age, b.PaidCents);
            if (age >= 0 && age < money.RefundDays * GameCalendar.MsPerDay || Shape(em, e) is not CanalBridgeShape s) return back;
            double area = 0.0, wet = 0.0;
            foreach (BridgeSpan span in s.Spans)
            {
                double deck = span.Length * 2.0 * s.HalfWidth;
                int steps = math.clamp((int)math.ceil(span.Length / 10f), 2, 200), water = 0;
                for (int i = 0; MapSession.HasMap && i <= steps; i++) water += MapSession.Current.IsWater(s.Path.PositionAt(math.lerp(span.From, span.To, i / (float)steps)).xz) ? 1 : 0;
                area += deck;
                wet += deck * water / (steps + 1);
            }

            BridgeUpkeep rules = BridgeUpkeep.Current;
            days = ConstructionSpeeds.NowDays(rules.RemovalDays(area));
            return back - rules.RemovalCents(area, wet);
        }

        /// <summary>Drains one and takes it down over <paramref name="days"/> (<see cref="Open"/> ends the works); at once when that takes no time. Whether works began.</summary>
        public static bool TakeDown(EntityManager em, int number, int days)
        {
            Entity e = Find(em, number);
            if (e == Entity.Null) return false;
            RoadWorksSystem.Schedule(em, TerraformContext.Game, days, out long start, out int takes);
            if (takes <= 0)
            {
                Remove(em, number);
                return false;
            }

            CanalBridge b = em.GetComponentData<CanalBridge>(e);
            b.WorksStartMs = start;
            b.WorksDays = takes;
            b.ComingDown = true;
            em.SetComponentData(e, b);
            Touch();
            return true;
        }

        /// <summary>Takes one down at once; what was dug on its approaches stays. Boats under way over it are sent another way by the network's change.</summary>
        public static bool Remove(EntityManager em, int number)
        {
            Entity e = Find(em, number);
            if (e == Entity.Null) return false;
            DisasterDamage.Going(em, e);
            em.DestroyEntity(e);
            if (ShippingSession.HasNetwork) ShippingSession.Network.RemoveAdded(CanalBridges.ShippingKey(number));
            Touch();
            return true;
        }

        /// <summary>Shuts the stop gates at its ends and drains the trough, or lets the water in again.</summary>
        public static bool SetGates(EntityManager em, int number, bool shut)
        {
            Entity e = Find(em, number);
            if (e == Entity.Null) return false;
            CanalBridge b = em.GetComponentData<CanalBridge>(e);
            if (b.ComingDown) return false;
            if (b.Shut == shut) return true;
            b.Shut = shut;
            em.SetComponentData(e, b);
            Touch();
            return true;
        }

        // ------------------------------------------------------------------ in use

        /// <summary>Whether the trough is broken: too damaged to hold its water.</summary>
        public static bool Broken(EntityManager em, Entity e) => DisasterDamage.IsCut(e) || DisasterDamage.RecordOf(em, e)?.State >= DamageState.Unusable;

        /// <summary>Whether there is water in the trough: it is built, whole, not being taken down and its gates are open.</summary>
        public static bool Holds(EntityManager em, Entity e, in CanalBridge b) => !b.UnderConstruction && !b.ComingDown && !b.Shut && !Broken(em, e);

        /// <summary>
        /// Puts the bridges with water in them on the boats' network, and again where the water outside was dug anew, and takes
        /// off those without: a broken trough runs dry, and the stop gates at its ends keep the canal's water.
        /// </summary>
        public static void Sync(EntityManager em)
        {
            List<(Entity entity, CanalBridge bridge)> all = All(em);
            if (all.Count == 0) return;
            WaterwayNetwork net = ShippingSession.Network;
            if (net == null) return;
            bool changed = false;
            foreach ((Entity e, CanalBridge b) in all)
            {
                if (!CanalBridges.IsClass(b.Boat)) continue;
                if (!Holds(em, e, b))
                {
                    changed |= net.RemoveAdded(CanalBridges.ShippingKey(b.Number)) > 0;
                }
                else if (!CanalBridges.Joined(net, b.Number) && CanalBridges.CanJoin(net, b.Number, Line(em, e), b.Boat))
                {
                    CanalBridges.Link(net, b.Number, Line(em, e), b.Boat, b.TwoWay);
                    changed = true;
                }
            }

            if (changed) ShippingSession.RefreshCrossings(em, force: true);
        }

        /// <summary>
        /// The height of the water a boat is on when it is on one of these bridges, or NaN: it is on the bridge when its course
        /// runs from one end of it to the other and it is between them. One passing below has no such course.
        /// </summary>
        public static float WaterUnder(List<CanalBridgeShape> bridges, Boat boat)
        {
            if (bridges.Count == 0) return float.NaN;
            var at = new float2(boat.Position.X, boat.Position.Y);
            foreach (CanalBridgeShape s in bridges)
            {
                float2 a = s.Path.Points[0].xz, b = s.Path.Points[s.Path.Points.Length - 1].xz;
                if (FunicularLines.DistanceToSegment(at, a, b) > s.HalfWidth) continue;
                float along = 0f, atA = float.NaN, atB = float.NaN;
                for (int i = 0; i < boat.Path.Count; i++)
                {
                    if (i > 0) along += Vector2.Distance(boat.Path[i - 1], boat.Path[i]);
                    var p = new float2(boat.Path[i].X, boat.Path[i].Y);
                    if (math.distance(p, a) < 0.1f) atA = along;
                    if (math.distance(p, b) < 0.1f) atB = along;
                }

                if (boat.Along >= math.min(atA, atB) && boat.Along <= math.max(atA, atB)) return s.Level;
            }

            return float.NaN;
        }

        /// <summary>Opens the bridges whose works are done, and removes those whose works took them down; all of them when <paramref name="atOnce"/> (the instant-construction cheat). Returns how many.</summary>
        public static int Open(EntityManager em, long nowMs, bool atOnce = false)
        {
            int opened = 0;
            foreach ((Entity e, CanalBridge found) in All(em))
            {
                CanalBridge b = found;
                if (b.WorksDays <= 0 || !atOnce && nowMs < b.WorksEndMs) continue;
                float3? at = Shape(em, e) is CanalBridgeShape s ? s.Path.PositionAt((s.From + s.To) * 0.5f) : (float3?)null;
                opened++;
                if (b.ComingDown)
                {
                    Remove(em, b.Number);
                    NotificationFeed.Post(nowMs, NotificationArea.Transport, Importance.Info, Translations.T("Bridge taken down"),
                        Translations.T("The works are done and the bridge is gone."), at);
                    continue;
                }

                b.WorksDays = 0;
                b.OpenedDay = GameCalendar.DayNumber(nowMs);
                em.SetComponentData(e, b);
                NotificationFeed.Post(nowMs, NotificationArea.Transport, Importance.Info,
                    // TRANSLATORS: Title of a message: a bridge that carries a canal is finished.
                    Translations.T("Canal bridge finished"),
                    // TRANSLATORS: Message: a bridge that carries a canal is finished.
                    Translations.T("The water is let in, and boats can cross."), at);
            }

            if (opened > 0) Touch();
            return opened;
        }

        /// <summary>What one costs to keep a year, cents: nothing before it is built and once it is being taken down.</summary>
        public static long YearCents(EntityManager em, Entity e, long today)
        {
            CanalBridge b = em.GetComponentData<CanalBridge>(e);
            CanalBridgeShape shape = b.UnderConstruction || b.ComingDown ? null : Shape(em, e);
            return shape == null ? 0 : CanalBridges.UpkeepCentsPerYear(shape.Spans, shape.HalfWidth, math.max(0L, today - b.OpenedDay) / (double)BridgeUpkeep.DaysPerYear);
        }

        /// <summary>What they cost the city a month, cents.</summary>
        public static long MonthlyUpkeepCents(EntityManager em, long today)
        {
            long year = 0;
            foreach ((Entity e, CanalBridge _) in All(em)) year += YearCents(em, e, today);
            return year / 12;
        }
    }

    /// <summary>Opens the canal bridges when their works end (at once with the instant-construction cheat), takes the old ones away, and keeps them on the boats' network and in the budget.</summary>
    [UpdateInGroup(typeof(SimulationTickGroup))]
    [UpdateBefore(typeof(ShippingSystem))]
    public sealed partial class CanalBridgeSystem : SystemBase
    {
        uint m_Version = uint.MaxValue, m_Revision = uint.MaxValue;
        MunicipalBudget m_Budget;

        protected override void OnCreate() => RequireForUpdate<SimClock>();

        protected override void OnUpdate()
        {
            SimClock clock = SystemAPI.GetSingleton<SimClock>();
            if (clock.StartedNewDay || clock.Tick % SimConstants.TicksPerSecond == 0)
            {
                CompleteDependency();
                CanalBridgeLines.Open(EntityManager, clock.CalendarMs, GameSetup.Current.Has(Cheats.InstantConstruction));
            }

            uint version = CanalBridgeLines.Version, revision = ShippingSession.HasNetwork ? ShippingSession.Network.Revision : 0u;
            MunicipalBudget budget = EconomySession.Current?.Budget;
            if (version == m_Version && revision == m_Revision && budget == m_Budget && !clock.StartedNewDay) return;
            CompleteDependency();
            if (version != m_Version || revision != m_Revision) CanalBridgeLines.Sync(EntityManager);
            m_Version = version;
            m_Revision = ShippingSession.HasNetwork ? ShippingSession.Network.Revision : 0u;
            long upkeep = CanalBridgeLines.MonthlyUpkeepCents(EntityManager, GameCalendar.DayNumber(clock.CalendarMs));
            // TRANSLATORS: A line of the city's budget: the upkeep of the bridges that carry canals. Short text: keep the translation short too
            if (upkeep > 0 || m_Budget == budget) budget?.SetRecurring(CanalBridgeLines.UpkeepId, Translations.Mark("Canal bridges"), upkeep);
            m_Budget = budget;
        }
    }

    /// <summary>
    /// Canal bridges (#1765): every one by persistent id with its number, class of boats, whether two pass, its towpath,
    /// design, water level, where its water starts and ends, value, what was paid and when, works, gates, line and spans as built. Its lane on the
    /// boats' network is saved with the boats, and made again when it is missing. A save without the section opens with none.
    /// </summary>
    [SaveSection]
    public sealed class CanalBridgeSaveSection : SaveSection
    {
        public override string Id => "water.canal-bridges";
        public override int Version => 1;

        /// <summary>Before the boats (175), whose routes run over them.</summary>
        public override int Order => 174;

        public override ComponentType[] OwnedComponents => new[] { ComponentType.ReadOnly<CanalBridge>() };

        public override void Write(SaveWriter w)
        {
            EntityManager em = w.EntityManager;
            List<Entity> all = w.Owned(ComponentType.ReadOnly<CanalBridge>());
            w.Out.Write(all.Count);
            foreach (Entity e in all)
            {
                CanalBridge b = em.GetComponentData<CanalBridge>(e);
                w.WriteOwned(e);
                w.Out.Write(b.Number);
                w.Out.Write(b.Boat);
                w.Out.Write(b.TwoWay);
                w.Out.Write(b.Towpath);
                w.Out.Write((byte)b.Form);
                w.Out.Write(b.Level);
                w.Out.Write(b.From);
                w.Out.Write(b.To);
                w.Out.Write(b.ValueCents);
                w.Out.Write(b.Days);
                w.Out.Write(b.WorksStartMs);
                w.Out.Write(b.WorksDays);
                w.Out.Write(b.OpenedDay);
                w.Out.Write(b.Shut);
                w.Out.Write(b.PaidCents);
                w.Out.Write(b.BuiltMs);
                w.Out.Write(b.ComingDown);
                DynamicBuffer<CanalBridgePoint> line = em.GetBuffer<CanalBridgePoint>(e, true);
                w.Out.Write(line.Length);
                foreach (CanalBridgePoint p in line) w.Write(p.At);
                DynamicBuffer<CanalBridgeSpan> spans = em.GetBuffer<CanalBridgeSpan>(e, true);
                w.Out.Write(spans.Length);
                foreach (CanalBridgeSpan s in spans)
                {
                    w.Out.Write(s.From);
                    w.Out.Write(s.To);
                    w.Out.Write((byte)s.Type);
                    w.Out.Write(s.Above);
                    w.Out.Write((byte)s.Form);
                    w.Out.Write((byte)s.Pier);
                }
            }
        }

        public override void Read(SaveReader r)
        {
            EntityManager em = r.EntityManager;
            int count = r.In.ReadInt32();
            for (int i = 0; i < count; i++)
            {
                Entity e = r.ReadEntity();
                em.AddComponentData(e, new CanalBridge
                {
                    Number = r.In.ReadInt32(), Boat = r.In.ReadByte(), TwoWay = r.In.ReadBoolean(), Towpath = r.In.ReadBoolean(), Form = (BridgeForm)r.In.ReadByte(),
                    Level = r.In.ReadSingle(), From = r.In.ReadSingle(), To = r.In.ReadSingle(), ValueCents = r.In.ReadInt64(), Days = r.In.ReadInt32(),
                    WorksStartMs = r.In.ReadInt64(), WorksDays = r.In.ReadInt32(), OpenedDay = r.In.ReadInt64(), Shut = r.In.ReadBoolean(),
                    PaidCents = r.In.ReadInt64(), BuiltMs = r.In.ReadInt64(), ComingDown = r.In.ReadBoolean(),
                });
                int points = r.In.ReadInt32();
                DynamicBuffer<CanalBridgePoint> line = em.AddBuffer<CanalBridgePoint>(e);
                for (int k = 0; k < points; k++) line.Add(new CanalBridgePoint { At = r.ReadFloat2() });
                int count2 = r.In.ReadInt32();
                DynamicBuffer<CanalBridgeSpan> spans = em.AddBuffer<CanalBridgeSpan>(e);
                for (int k = 0; k < count2; k++)
                {
                    spans.Add(new CanalBridgeSpan
                    {
                        From = r.In.ReadSingle(), To = r.In.ReadSingle(), Type = (BridgeType)r.In.ReadByte(), Above = r.In.ReadByte(), Form = (BridgeForm)r.In.ReadByte(), Pier = (BridgePierForm)r.In.ReadByte(),
                    });
                }
            }

            CanalBridgeLines.Touch();
        }

        public override void ReadMissing(SaveReader r) => CanalBridgeLines.Touch();
    }
}
