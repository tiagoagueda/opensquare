using System.Collections.Generic;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Roads
{
    /// <summary>
    /// An end of a placed landmark's deck as it stands in the network (issue
    /// #925): its node, at the deck's height, and which way the deck runs out of
    /// it. The road, rail and path tools snap to it and carry the deck on.
    /// </summary>
    public struct LandmarkDeckEnd
    {
        public Entity Node;

        /// <summary>The deck's segment that ends there.</summary>
        public Entity Segment;

        public float3 Position;

        /// <summary>Unit direction across the ground, out of the deck.</summary>
        public float3 Heading;

        public TrackNetwork Network;

        /// <summary>The deck is a path (a footway or cycle track), not a road.</summary>
        public bool Path;

        public int AssetId;
        public byte Deck;

        /// <summary>Nothing is joined to it yet: only the deck's own segment ends there.</summary>
        public bool Free;

        /// <summary>The deck's network as <see cref="DeckNetwork"/> (road, rail or path).</summary>
        public DeckNetwork DeckNetwork => Network == TrackNetwork.Rail ? DeckNetwork.Rail : Path ? DeckNetwork.Path : DeckNetwork.Road;

        /// <summary>The same end for the Unity-free rules (<see cref="DeckEnds"/>).</summary>
        public DeckEnd ToDeckEnd() => new DeckEnd(Deck, false, DeckNetwork, Position.x, Position.y, Position.z, Heading.x, Heading.z, 0);
    }

    public static partial class RoadNetworkEditor
    {
        /// <summary>
        /// The ends of every placed landmark's road, rail and path decks (issue #925):
        /// a node where one of its deck's segments ends and no other segment of that
        /// deck goes on. Ordered by node, so every machine lists them alike.
        /// </summary>
        public static List<LandmarkDeckEnd> LandmarkDeckEnds(EntityManager em)
        {
            var ends = new List<LandmarkDeckEnd>();
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<LandmarkDeck>(), ComponentType.ReadOnly<RoadSegment>());
            if (query.IsEmpty) return ends;
            using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
            var seen = new HashSet<Entity>();
            foreach (Entity segment in entities)
            {
                LandmarkDeck owner = em.GetComponentData<LandmarkDeck>(segment);
                RoadSegment data = em.GetComponentData<RoadSegment>(segment);
                for (int side = 0; side < 2; side++)
                {
                    Entity node = side == 0 ? data.Start : data.End;
                    if (node == Entity.Null || !em.Exists(node) || seen.Contains(node) || !em.HasBuffer<NodeSegment>(node)) continue;
                    if (DeckGoesOn(em, node, segment, owner)) continue;
                    seen.Add(node);
                    float3 heading = side == 0 ? -data.Curve.Direction(0f) : data.Curve.Direction(1f);
                    CrossSection section = SegmentCrossSection.Read(em, segment);
                    ends.Add(new LandmarkDeckEnd
                    {
                        Node = node,
                        Segment = segment,
                        Position = em.GetComponentData<RoadNode>(node).Position,
                        Heading = heading,
                        Network = section.Network,
                        Path = section.Network == TrackNetwork.Road && !section.Has(LaneType.Driving) && !section.Has(LaneType.Bus),
                        AssetId = owner.AssetId,
                        Deck = owner.Deck,
                        Free = em.GetBuffer<NodeSegment>(node, isReadOnly: true).Length == 1,
                    });
                }
            }

            ends.Sort((a, b) => CompareOrder(em, a.Node, b.Node)); // persistent ids: the same on every machine (#1017)
            return ends;
        }

        /// <summary>Whether another segment of the same deck meets the node: it is the deck's middle, not its end.</summary>
        static bool DeckGoesOn(EntityManager em, Entity node, Entity segment, LandmarkDeck owner)
        {
            DynamicBuffer<NodeSegment> buffer = em.GetBuffer<NodeSegment>(node, isReadOnly: true);
            for (int i = 0; i < buffer.Length; i++)
            {
                Entity other = buffer[i].Segment;
                if (other == segment || !em.Exists(other) || !em.HasComponent<LandmarkDeck>(other)) continue;
                LandmarkDeck o = em.GetComponentData<LandmarkDeck>(other);
                if (o.AssetId == owner.AssetId && o.Deck == owner.Deck) return true;
            }

            return false;
        }

        /// <summary>
        /// The cross-section an approach built on from a deck's end is offered
        /// (issue #925): the deck's own preset, as the game's rules give it now
        /// (its lanes and their limits and classes, so what the preset carries comes
        /// with it), with the deck's driving lanes, gauge and power, for the game's
        /// traffic sides; not the structure's limit nor the lines along the deck.
        /// The deck's own cross-section when its asset is not in the catalogue.
        /// </summary>
        public static CrossSection DeckApproachSection(EntityManager em, in LandmarkDeckEnd end)
        {
            TrafficSides sides = GameSetup.Current.TrafficSides;
            if (FindDeck(em, end.AssetId, end.Deck) is StructureDeck deck && DeckApproachSection(deck, sides) is CrossSection made)
            {
                return made;
            }

            if (end.Segment == Entity.Null || !em.Exists(end.Segment)) return null;
            CrossSection built = InHand(em, end.Segment).Clone();   // for the map's sides too: it is laid out for its area's when it is built (#1729)
            built.Modules.Clear();
            return built;
        }

        /// <summary>
        /// <see cref="DeckApproachSection(EntityManager, in LandmarkDeckEnd)"/> from the deck itself:
        /// as <see cref="LandmarkDeckSection"/> builds the deck, without the structure's limit and the lines along it. Null when it cannot be made.
        /// </summary>
        public static CrossSection DeckApproachSection(StructureDeck deck, TrafficSides sides)
        {
            if (deck == null || deck.Network == DeckNetwork.Utility || deck.Network == DeckNetwork.Monorail) return null;
            CrossSection section;
            if (deck.Network == DeckNetwork.Rail)
            {
                section = LandmarkRailSection(deck, sides);
            }
            else
            {
                section = RoadPresets.Get(deck.Preset);
                if (section == null || section.Network == TrackNetwork.Rail) return null;
                if (deck.Network == DeckNetwork.Road)
                {
                    section = WithDrivingLanes(section, deck.LanesForward, deck.LanesBackward, (float)deck.LaneWidthM);
                    if (section == null) return null;
                }
                else
                {
                    section = section.Clone();
                }

                if (sides.Road == TrafficSide.Left) section = section.Mirrored();
            }

            return section != null && section.Validate().Count == 0 ? section : null;
        }

        /// <summary>The placed asset's deck, from the catalogue; null when the asset or its deck is not there.</summary>
        static StructureDeck FindDeck(EntityManager em, int assetId, int deck)
        {
            if (assetId == 0 || AssetCatalog.Current == null) return null;
            foreach (Assets.PlacedAsset placed in Assets.PlacedAssets.All(em))
            {
                if (placed.Id != assetId) continue;
                AssetDefinition d = AssetCatalog.Current.Find(placed.AssetKey)?.Definition;
                return d != null && d.Decks != null && deck >= 0 && deck < d.Decks.Count ? d.Decks[deck] : null;
            }

            return null;
        }

        /// <summary>
        /// Whether a section is the one a deck end offers (issue #925): the same network,
        /// preset, gauge, wires and driving lanes each way. The tools take the deck's
        /// when the one in hand is not.
        /// </summary>
        public static bool SameApproach(CrossSection a, CrossSection b)
        {
            if (a == null || b == null) return false;
            return a.Network == b.Network && a.Id == b.Id && a.TrackGaugeMm == b.TrackGaugeMm && a.Overhead == b.Overhead &&
                   a.Count(LaneType.Driving, LaneDirection.Forward) == b.Count(LaneType.Driving, LaneDirection.Forward) &&
                   a.Count(LaneType.Driving, LaneDirection.Backward) == b.Count(LaneType.Driving, LaneDirection.Backward);
        }

        /// <summary>
        /// Whether the node a new road's end joins is a landmark deck's end under the
        /// ground (<see cref="DeckEnds.Buried"/>): the road comes out of a tunnel there
        /// (issue #925), as a ramp up to a deck in the air goes on a viaduct.
        /// </summary>
        static bool BuriedDeckEnd(EntityManager em, Entity node)
        {
            if (node == Entity.Null || !em.Exists(node) || !em.HasBuffer<NodeSegment>(node)) return false;
            bool deck = false;
            DynamicBuffer<NodeSegment> buffer = em.GetBuffer<NodeSegment>(node, isReadOnly: true);
            for (int i = 0; i < buffer.Length && !deck; i++)
            {
                deck = em.Exists(buffer[i].Segment) && em.HasComponent<LandmarkDeck>(buffer[i].Segment);
            }

            if (!deck) return false;
            float3 at = em.GetComponentData<RoadNode>(node).Position;
            float ground = MapSession.HasMap ? MapSession.Current.HeightAt(at.xz) : 0f;
            return DeckEnds.Buried(at.y, ground);
        }

        /// <summary>
        /// Whether a road planned in <paramref name="mode"/> with an end joining <paramref name="startNode"/>
        /// or <paramref name="endNode"/> (Entity.Null for a free end) must tunnel where deep, an end being a
        /// deck's end under the ground (<see cref="DeckEnds.MustTunnel"/>).
        /// </summary>
        static bool MustTunnelToDeck(EntityManager em, RoadVerticalMode mode, Entity startNode, Entity endNode) =>
            DeckEnds.MustTunnel(mode.Tunnels(), BuriedDeckEnd(em, startNode), BuriedDeckEnd(em, endNode));

        /// <summary>How near across the ground a new end must be to a deck's end to take it by its height (stacked decks: a road over a railway).</summary>
        const float DeckEndPin = 0.05f;

        /// <summary>
        /// The deck end a new road's end at <paramref name="p"/> takes (issue #925), or
        /// Entity.Null: where decks stand one over another (a road over a railway,
        /// their ends at one point across the ground), the one at the end's own height
        /// (<paramref name="p"/>.y, as the tools and the import give it, within
        /// <see cref="LandmarkDeckJoinHeight"/>), else the one at <paramref name="level"/>.
        /// Only deck nodes right at p and at one of those heights are considered; elsewhere,
        /// and at other heights, the nearest node is joined as before.
        /// </summary>
        static Entity DeckEndAt(EntityManager em, float3 p, float level)
        {
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<LandmarkDeck>(), ComponentType.ReadOnly<RoadSegment>());
            if (query.IsEmpty) return Entity.Null;
            using NativeArray<RoadSegment> segments = query.ToComponentDataArray<RoadSegment>(Allocator.Temp);
            Entity best = Entity.Null;
            float bestScore = float.MaxValue;
            for (int i = 0; i < segments.Length; i++)
            {
                for (int side = 0; side < 2; side++)
                {
                    Entity node = side == 0 ? segments[i].Start : segments[i].End;
                    if (node == Entity.Null || !em.Exists(node)) continue;
                    float3 at = em.GetComponentData<RoadNode>(node).Position;
                    if (Bezier3.DistanceSqXZ(at, p) > DeckEndPin * DeckEndPin) continue;
                    float own = math.abs(at.y - p.y), byLevel = math.abs(at.y - level);
                    if (own > LandmarkDeckJoinHeight && byLevel > LandmarkDeckJoinHeight) continue; // not this end's height: as before
                    float score = own <= LandmarkDeckJoinHeight ? own : 1000f + byLevel;
                    if (score < bestScore || (score == bestScore && OrderKey(em, node) < OrderKey(em, best)))
                    {
                        best = node;
                        bestScore = score;
                    }
                }
            }

            return best;
        }
    }
}
