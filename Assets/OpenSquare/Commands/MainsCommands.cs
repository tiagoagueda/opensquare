using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Utilities;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Utilities;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    /// <summary>
    /// The streets of the city as the mains plans see them (<see cref="MainsFill"/>, <see cref="ConnectPlan"/>):
    /// read from the road segments, ordered by their persistent keys so every machine plans alike.
    /// </summary>
    internal sealed class MainsStreets
    {
        public readonly List<StreetPiece> Pieces = new List<StreetPiece>();
        public readonly Dictionary<ulong, Entity> EntityOf = new Dictionary<ulong, Entity>();
        public readonly Dictionary<ulong, float3> MiddleOf = new Dictionary<ulong, float3>();

        /// <summary>Every road segment, or those whose curve comes within <paramref name="box"/> (minX, minZ, maxX, maxZ) when given.</summary>
        public static MainsStreets Read(EntityManager em, float4? box = null)
        {
            var read = new MainsStreets();
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<RoadSegment>());
            using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
            using NativeArray<RoadSegment> segments = query.ToComponentDataArray<RoadSegment>(Allocator.Temp);
            var order = new List<(ulong key, int index)>(entities.Length);
            for (int i = 0; i < entities.Length; i++)
            {
                if (box is float4 b)
                {
                    float4 bounds = segments[i].Curve.BoundsXZ();
                    if (bounds.z < b.x || bounds.x > b.z || bounds.w < b.y || bounds.y > b.w) continue;
                }

                order.Add((RoadNetworkEditor.OrderKey(em, entities[i]), i));
            }

            order.Sort((a, c) => a.key.CompareTo(c.key));
            var nodeNumber = new Dictionary<Entity, int>();
            foreach ((ulong key, int index) in order)
            {
                Entity entity = entities[index];
                RoadSegment road = segments[index];
                CrossSection section = SegmentCrossSection.Read(em, entity);
                var piece = new StreetPiece
                {
                    Key = key,
                    NodeA = Number(nodeNumber, road.Start),
                    NodeB = Number(nodeNumber, road.End),
                    Length = road.Length,
                    Xs = new float[5],
                    Zs = new float[5],
                    Eligible = section.Network == TrackNetwork.Road && !RoadNetworkEditor.IsLandmarkDeck(em, entity),
                };
                for (int k = 0; k < 5; k++)
                {
                    float3 p = road.Curve.Position(k / 4f);
                    piece.Xs[k] = p.x;
                    piece.Zs[k] = p.z;
                }

                foreach (UndergroundModule m in section.Modules)
                {
                    piece.Modules.Add(new StreetModule(m.Kind, m.Rating));
                }

                read.Pieces.Add(piece);
                read.EntityOf[key] = entity;
                read.MiddleOf[key] = road.Curve.Position(0.5f);
            }

            return read;
        }

        static int Number(Dictionary<Entity, int> numbers, Entity node)
        {
            if (!numbers.TryGetValue(node, out int n))
            {
                numbers[node] = n = numbers.Count;
            }

            return n;
        }
    }

    /// <summary>
    /// Lays power cables and water mains (or any cable or main under roads) along every street wholly inside a
    /// drawn rectangle in one action (issue #739). Each street is laid, priced, charged and refused exactly as
    /// <see cref="LayRoadUtilityCommand"/> would do it for that street by hand: a street that already has the
    /// utility (at any size) is left alone, so a bigger main stays; one that is the state's, or that the city
    /// may not build, is skipped and the first reason kept. At most <see cref="MainsFill.MaxStreets"/> a go;
    /// the rest take another drag. With <see cref="Add"/> false it takes the utility out instead.
    /// Streets are taken in persistent-key order, so the city runs out of money at the same street on every machine.
    /// </summary>
    public sealed class FillAreaMainsCommand : ISimCommand, IWorldGovernedCommand, IValidatedCommand
    {
        /// <summary>The most utilities one drag lays (power, water, sewers, drains).</summary>
        public const int MaxKinds = 6;

        public readonly float FromX, FromZ, ToX, ToZ;
        public readonly float AngleDegrees;
        public readonly UtilityKind[] Kinds;
        public readonly ushort[] Ratings;
        public readonly bool Add;
        [Net.RulesOnly] public readonly bool Editor;

        /// <summary>Asked of the state (see <see cref="PlaceUtilityFacilityCommand.AsState"/>).</summary>
        public bool AsState { get; set; }

        /// <summary>Streets laid (or cleared).</summary>
        public int Laid { get; private set; }

        /// <summary>Streets left alone because a rule or the budget refused them.</summary>
        public int Skipped { get; private set; }

        /// <summary>Streets over what one go does.</summary>
        public int LeftOut { get; private set; }

        public long CostCents { get; private set; }

        /// <summary>Why nothing was laid, or null; also null when some streets were laid.</summary>
        public string Reason { get; private set; }

        public FillAreaMainsCommand(float fromX, float fromZ, float toX, float toZ, float angleDegrees, UtilityKind[] kinds, ushort[] ratings, bool add = true)
            : this(fromX, fromZ, toX, toZ, angleDegrees, kinds, ratings, add, GameSession.IsScenarioEditor)
        {
        }

        public FillAreaMainsCommand(float fromX, float fromZ, float toX, float toZ, float angleDegrees, UtilityKind[] kinds, ushort[] ratings, bool add, bool editor)
        {
            FromX = fromX;
            FromZ = fromZ;
            ToX = toX;
            ToZ = toZ;
            AngleDegrees = angleDegrees;
            Kinds = kinds ?? System.Array.Empty<UtilityKind>();
            Ratings = ratings ?? System.Array.Empty<ushort>();
            Add = add;
            Editor = editor;
        }

        public string Validate()
        {
            string coordinates = CommandLimits.First(
                CommandLimits.Range("FromX", FromX, -1e6f, 1e6f), CommandLimits.Range("FromZ", FromZ, -1e6f, 1e6f),
                CommandLimits.Range("ToX", ToX, -1e6f, 1e6f), CommandLimits.Range("ToZ", ToZ, -1e6f, 1e6f),
                CommandLimits.Range("AngleDegrees", AngleDegrees, -3600f, 3600f));
            return CommandLimits.First(
                coordinates,
                CommandLimits.Count("Kinds", Kinds, MaxKinds, nullable: false),
                CommandLimits.Count("Ratings", Ratings, MaxKinds, nullable: false),
                Kinds == null || Ratings == null || Kinds.Length == Ratings.Length ? null : "Kinds and Ratings are not the same length");
        }

        /// <summary><c>state.grid</c> when asked of the state, else the municipality's <c>utilities.build</c>; each street is checked on its own as for one street.</summary>
        public string PermissionIn(EntityManager em) => AsState ? Permissions.StateGrid : Permissions.UtilitiesBuild;

        public void Apply(EntityManager entityManager, ulong tick)
        {
            if (Validate() != null || Kinds.Length == 0)
            {
                Reason = Translations.Mark("There is nothing to lay.");
                return;
            }

            AreaSelection area = AreaSelection.Drag(FromX, FromZ, ToX, ToZ, AngleDegrees);
            MainsStreets streets = MainsStreets.Read(entityManager, new float4(area.MinX, area.MinZ, area.MaxX, area.MaxZ));
            var wanted = new List<MainsWanted>();
            for (int i = 0; i < Kinds.Length; i++)
            {
                wanted.Add(new MainsWanted(Kinds[i], Ratings[i]));
            }

            List<MainsLay> plan = MainsFill.Plan(streets.Pieces, area, wanted, Add, out int leftOut);
            LeftOut = leftOut;
            string firstReason = null;
            var spent = new Dictionary<UtilityLayer, long>();
            var free = new Dictionary<UtilityLayer, bool>();
            var laidAt = new Dictionary<UtilityLayer, List<float3>>();
            foreach (MainsLay lay in plan)
            {
                LineType type = UtilityCatalog.ForModule(lay.Kind, lay.Rating);
                float3 middle = streets.MiddleOf[lay.Key];
                string why = UtilityEditor.CheckRoadModule(entityManager, middle, lay.Kind, lay.Rating, Add, Editor, AsState);
                if (why != null)
                {
                    Skipped++;
                    firstReason ??= why;
                    continue;
                }

                bool state = type != null && Transmission.IsStateWork(UtilityRules.Current, AsState, Editor, type);
                bool noCharge = Editor || state;
                if (Add && type != null)
                {
                    RoadSegment road = entityManager.GetComponentData<RoadSegment>(streets.EntityOf[lay.Key]);
                    long price = UtilityEditor.LineCostCents(type, road.Curve, road.Length);
                    spent.TryGetValue(type.Layer, out long so_far);
                    if (PlaceUtilityFacilityCommand.CannotAfford(entityManager, type.Layer, so_far + price, noCharge) is string poor)
                    {
                        Skipped++;
                        firstReason ??= poor;
                        continue;
                    }
                }

                if (!UtilityEditor.SetRoadModule(entityManager, middle, lay.Kind, lay.Rating, Add, GameSession.TerraformContext, out long cost))
                {
                    Skipped++;
                    continue;
                }

                Laid++;
                if (type != null)
                {
                    spent.TryGetValue(type.Layer, out long before);
                    spent[type.Layer] = before + cost;
                    free[type.Layer] = noCharge;
                    if (!laidAt.TryGetValue(type.Layer, out List<float3> at)) laidAt[type.Layer] = at = new List<float3>();
                    at.Add(middle);
                }
            }

            // One bill per layer, as the run of single streets would have made in all, at the middle one of its streets.
            foreach (KeyValuePair<UtilityLayer, long> kv in spent)
            {
                CostCents += PlaceUtilityFacilityCommand.Charge(entityManager, kv.Key, kv.Value, free[kv.Key],
                    laidAt.TryGetValue(kv.Key, out List<float3> at) ? RoadCharges.SiteAt(at[at.Count / 2]) : default);
            }

            if (Laid == 0)
            {
                Reason = firstReason ?? (plan.Count == 0
                    ? (Add ? Translations.Mark("Every street in the area has it already, or there is none to lay it under.")
                           : Translations.Mark("No street in the area has it."))
                    : Translations.Mark("Nothing could be laid."));
            }
        }
    }

    /// <summary>
    /// Links a building to the nearest network in one click (issue #697): for each utility asked, it lays a cable
    /// or main under the street the building fronts and on, street by street, to the nearest street that
    /// already carries it (<see cref="ConnectPlan"/>). The size is that of the nearest cable or main (the
    /// low-voltage one for power, which is what buildings join). Each street is checked, priced and refused as
    /// <see cref="LayRoadUtilityCommand"/> does; all or nothing for one utility, so no cable is left going nowhere.
    /// </summary>
    public sealed class ConnectToNetworkCommand : ISimCommand, IWorldGovernedCommand, IValidatedCommand, Core.Notifications.ICommandOutcome
    {
        /// <summary>How far from the point the street it fronts may be, metres.</summary>
        public const float FrontReach = 60f;

        public readonly float3 Point;
        public readonly UtilityKind[] Kinds;
        [Net.RulesOnly] public readonly bool Editor;

        /// <summary>Asked of the state (see <see cref="PlaceUtilityFacilityCommand.AsState"/>).</summary>
        public bool AsState { get; set; }

        /// <summary>Streets laid under, over all the utilities asked.</summary>
        public int Laid { get; private set; }

        /// <summary>Utilities that are now joined to a network (or already were).</summary>
        public int Joined { get; private set; }

        public long CostCents { get; private set; }

        /// <summary>Why a utility could not be joined, or null; the first one when several.</summary>
        public string Reason { get; private set; }

        public bool DidSomething => Laid > 0;

        public ConnectToNetworkCommand(float3 point, UtilityKind[] kinds) : this(point, kinds, GameSession.IsScenarioEditor)
        {
        }

        public ConnectToNetworkCommand(float3 point, UtilityKind[] kinds, bool editor)
        {
            Point = point;
            Kinds = kinds ?? System.Array.Empty<UtilityKind>();
            Editor = editor;
        }

        public string Validate() => CommandLimits.First(
            CommandLimits.Range("Point.x", Point.x, -1e6f, 1e6f),
            CommandLimits.Range("Point.z", Point.z, -1e6f, 1e6f),
            CommandLimits.Count("Kinds", Kinds, FillAreaMainsCommand.MaxKinds, nullable: false));

        public string PermissionIn(EntityManager em) => AsState ? Permissions.StateGrid : Permissions.UtilitiesBuild;

        public void Apply(EntityManager entityManager, ulong tick)
        {
            if (Validate() != null || Kinds.Length == 0)
            {
                Reason = Translations.Mark("There is nothing to connect.");
                return;
            }

            Entity front = RoadNetworkEditor.FindSegment(entityManager, Point, FrontReach, out _, TrackNetwork.Road);
            if (front == Entity.Null)
            {
                Reason = Translations.Mark("No street near enough to lay it under.");
                return;
            }

            ulong start = RoadNetworkEditor.OrderKey(entityManager, front);
            foreach (UtilityKind kind in Kinds)
            {
                // Re-read each time: the street laid for the last kind changes nothing for this one, but the cost and budget have moved.
                MainsStreets streets = MainsStreets.Read(entityManager);
                ConnectOne(entityManager, streets, start, kind);
            }
        }

        void ConnectOne(EntityManager em, MainsStreets streets, ulong start, UtilityKind kind)
        {
            ushort rating = RatingToJoin(streets, kind);
            if (rating == 0)
            {
                Reason ??= Translations.Mark("There is nothing of it in the city to join.");
                return;
            }

            List<ulong> route = ConnectPlan.Route(streets.Pieces, start, kind, kind == UtilityKind.Power ? rating : (ushort)0, out string refusal);
            if (route == null)
            {
                Reason ??= refusal;
                return;
            }

            if (route.Count == 0)
            {
                Joined++;
                Reason ??= Translations.Mark("Its street already has it: see the card for what stops it working.");
                return;
            }

            LineType type = UtilityCatalog.ForModule(kind, rating);
            bool free = Editor || (type != null && Transmission.IsStateWork(UtilityRules.Current, AsState, Editor, type));
            long total = 0;
            foreach (ulong key in route)
            {
                float3 middle = streets.MiddleOf[key];
                if (UtilityEditor.CheckRoadModule(em, middle, kind, rating, true, Editor, AsState) is string why)
                {
                    Reason ??= why;
                    return;
                }

                RoadSegment road = em.GetComponentData<RoadSegment>(streets.EntityOf[key]);
                total += type == null ? 0 : UtilityEditor.LineCostCents(type, road.Curve, road.Length);
            }

            if (type != null && PlaceUtilityFacilityCommand.CannotAfford(em, type.Layer, total, free) is string poor)
            {
                Reason ??= poor;
                return;
            }

            long cost = 0;
            foreach (ulong key in route)
            {
                if (UtilityEditor.SetRoadModule(em, streets.MiddleOf[key], kind, rating, true, GameSession.TerraformContext, out long one))
                {
                    Laid++;
                    cost += one;
                }
            }

            if (type != null)
            {
                CostCents += PlaceUtilityFacilityCommand.Charge(em, type.Layer, cost, free, RoadCharges.SiteAt(streets.MiddleOf[route[route.Count / 2]]));
            }

            Joined++;
        }

        /// <summary>The size to lay: low voltage for power (what buildings join); for the rest, that of the nearest street that has the utility. 0 when none has.</summary>
        ushort RatingToJoin(MainsStreets streets, UtilityKind kind)
        {
            if (kind == UtilityKind.Power)
            {
                return UtilitySystem.ServiceRating;
            }

            ushort best = 0;
            float bestD = float.MaxValue;
            ulong bestKey = 0;
            foreach (StreetPiece piece in streets.Pieces)
            {
                foreach (StreetModule m in piece.Modules)
                {
                    if (m.Kind != kind) continue;
                    float3 middle = streets.MiddleOf[piece.Key];
                    float d = math.distancesq(middle.xz, Point.xz);
                    if (d < bestD || (d == bestD && piece.Key < bestKey))
                    {
                        best = m.Rating;
                        bestD = d;
                        bestKey = piece.Key;
                    }
                }
            }

            return best;
        }
    }
}
